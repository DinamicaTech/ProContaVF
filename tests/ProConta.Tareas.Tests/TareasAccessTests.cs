using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Pruebas.Access;

namespace ProConta.Tareas.Tests;

/// <summary>Criterios de aceptación de las tareas (docs/tareas.md) sobre una copia de pruebas actualizada al esquema del programa, con datos sintéticos.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Tareas")]
public sealed class TareasAccessTests : IDisposable
{
    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora { get; set; } = ahora; }

    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly RelojFijo _reloj = new(new DateTime(2026, 12, 15, 9, 30, 0));

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioTareas Servicio => new(Bd, "operador.prueba", _reloj);
    private Task<int> Contar(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    private Task SociedadAsync() => DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");

    private async Task<int> ActivoAsync(string codigo)
    {
        var tipo = await Contar("SELECT MIN(IdTipoActivo) FROM TiposActivo");
        return await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, FechaAdquisicion, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, " +
                "DeterioroAcumulado, ValorContable, EstadoCalculo, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", tipo, codigo, "Activo " + codigo, new DateTime(2025, 1, 1), new DateTime(2025, 1, 1), (byte)1, false, 0m, 0m, 0m, 0m, (byte)0, false, 0);
            return await s.UltimoIdAsync();
        });
    }

    private Task<int> DocumentoAsync() => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO Documentos (IdSociedad, Titulo, Estado, Origen, FechaAlta, OperadorAlta) VALUES ('T01', 'Póliza inventada', 'ARCHIVADO', 'MANUAL', ?, 'Pruebas')", _reloj.Ahora);
        return await s.UltimoIdAsync();
    });

    private async Task<Tarea> AltaAsync(string titulo, DateTime vence, int aviso = 30, int? meses = null, VinculoTarea? vinculo = null, int? documento = null, string? notas = null)
    {
        var r = await Servicio.GuardarAsync(new Tarea { IdSociedad = "T01", Titulo = titulo, Vencimiento = vence, DiasAviso = aviso, CadaMeses = meses, Vinculo = vinculo, IdDocumento = documento, Notas = notas });
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return (await Servicio.LeerAsync(r.Valor.Creadas.Single().Id))!;
    }

    [Fact]
    public async Task SaleEnLaAgendaCuandoEmpiezaSuAntelacion()
    {
        await SociedadAsync();
        await AltaAsync("Renovar el seguro", _reloj.Ahora.Date.AddDays(40));
        Assert.Empty(await Servicio.AgendaAsync("T01"));
        _reloj.Ahora = _reloj.Ahora.AddDays(10);
        var t = Assert.Single(await Servicio.AgendaAsync("T01"));
        Assert.Null(t.Vinculo);
        Assert.Single(await Servicio.ListarAsync("T01"));
        Assert.Empty(await Servicio.ListarAsync("T02"));
    }

    [Fact]
    public async Task HacerLaAnualCreaLaDelAnoSiguienteConSuAntelacionYSuVinculoYSePuedeDeshacer()
    {
        await SociedadAsync();
        var (uno, otro) = (await ActivoAsync("A1"), await ActivoAsync("A2"));
        var documento = await DocumentoAsync();
        var t = await AltaAsync("Revisar la caldera", new DateTime(2026, 12, 20), 15, 12, new VinculoTarea(TipoVinculoTarea.Activo, uno, ""), documento, "Llamar antes");
        Assert.Equal("Activo A1", t.Vinculo!.Nombre);
        Assert.Equal("Póliza inventada", t.TituloDocumento);

        var r = await Servicio.HechasAsync([t]);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Empty(await Servicio.AgendaAsync("T01"));
        var de = await Servicio.DeAsync("T01", TipoVinculoTarea.Activo, uno);
        Assert.Equal(2, de.Count);
        var siguiente = de[0];
        Assert.Equal((new DateTime(2027, 12, 20), 15, (int?)12, "Llamar antes", (int?)null), (siguiente.Vencimiento, siguiente.DiasAviso, siguiente.CadaMeses, siguiente.Notas, siguiente.IdDocumento));
        Assert.Equal(t.Id, siguiente.IdTareaAnterior);
        Assert.Equal(new DateTime(2026, 12, 15), de[1].FechaHecha);
        Assert.Empty(await Servicio.DeAsync("T01", TipoVinculoTarea.Activo, otro));

        Assert.True((await Servicio.DeshacerAsync(r.Valor)).EsCorrecto);
        var vuelta = Assert.Single(await Servicio.ListarAsync("T01"));
        Assert.Equal((t.Id, (DateTime?)null, (int?)documento), (vuelta.Id, vuelta.FechaHecha, vuelta.IdDocumento));
    }

    [Fact]
    public async Task VolverAPendienteQuitaLaSiguienteSiNadieLaHaTocado()
    {
        await SociedadAsync();
        var t = await AltaAsync("Pasar la ITV", new DateTime(2026, 12, 20), meses: 12);
        Assert.True((await Servicio.HechasAsync([t])).EsCorrecto);
        var hecha = (await Servicio.LeerAsync(t.Id))!;
        Assert.True((await Servicio.PendientesAsync([hecha])).EsCorrecto);
        Assert.Null(Assert.Single(await Servicio.ListarAsync("T01")).FechaHecha);

        // Cambiada la siguiente, ya no se quita.
        Assert.True((await Servicio.HechasAsync([(await Servicio.LeerAsync(t.Id))!])).EsCorrecto);
        var siguiente = (await Servicio.ListarAsync("T01")).Single(x => x.FechaHecha is null);
        Assert.True((await Servicio.GuardarAsync(siguiente with { Notas = "Pedir cita" })).EsCorrecto);
        Assert.True((await Servicio.PendientesAsync([(await Servicio.LeerAsync(t.Id))!])).EsCorrecto);
        Assert.Equal(2, (await Servicio.ListarAsync("T01")).Count);
    }

    [Fact]
    public async Task AplazarMueveSoloEsaVezYEditarElVencimientoCambiaLaCadencia()
    {
        await SociedadAsync();
        var t = await AltaAsync("Revisar extintores", new DateTime(2026, 12, 20), meses: 12);
        var r = await Servicio.AplazarAsync([t], x => ReglasTareas.AplazarUnMes(x, Servicio.Hoy));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var aplazada = (await Servicio.LeerAsync(t.Id))!;
        Assert.Equal((new DateTime(2027, 1, 20), new DateTime(2026, 12, 20)), (aplazada.Vencimiento, aplazada.VencimientoOriginal));
        // Cambiar otra cosa no mueve la cadencia; cambiar el vencimiento, sí.
        Assert.True((await Servicio.GuardarAsync(aplazada with { Notas = "Nueva nota" })).EsCorrecto);
        Assert.Equal(new DateTime(2026, 12, 20), (await Servicio.LeerAsync(t.Id))!.VencimientoOriginal);
        Assert.True((await Servicio.GuardarAsync((await Servicio.LeerAsync(t.Id))! with { Vencimiento = new DateTime(2027, 2, 3) })).EsCorrecto);
        Assert.Equal((new DateTime(2027, 2, 3), 3), ((await Servicio.LeerAsync(t.Id))!.VencimientoOriginal, (await Servicio.LeerAsync(t.Id))!.DiaCadencia));
    }

    [Fact]
    public async Task EliminarSeDeshaceYElDocumentoSeQueda()
    {
        await SociedadAsync();
        var documento = await DocumentoAsync();
        var t = await AltaAsync("Archivar la póliza", new DateTime(2026, 12, 20), documento: documento);
        var r = await Servicio.EliminarAsync([t]);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Empty(await Servicio.ListarAsync("T01"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Documentos WHERE IdDocumento = ?", documento));
        Assert.True((await Servicio.DeshacerAsync(r.Valor)).EsCorrecto);
        Assert.Equal("Archivar la póliza", Assert.Single(await Servicio.ListarAsync("T01")).Titulo);
    }

    [Fact]
    public async Task SiOtroOperadorLaHaCambiadoNoSePisa()
    {
        await SociedadAsync();
        var t = await AltaAsync("Renovar dominio", new DateTime(2026, 12, 20));
        Assert.True((await Servicio.GuardarAsync(t with { Notas = "Otro operador" })).EsCorrecto);
        foreach (var r in new[] { await Servicio.GuardarAsync(t with { Notas = "Yo" }), await Servicio.HechasAsync([t]), await Servicio.EliminarAsync([t]) })
            Assert.Equal("Tareas.Cambiada", r.Error?.Codigo);
        Assert.Equal("Otro operador", (await Servicio.LeerAsync(t.Id))!.Notas);
    }

    [Fact]
    public async Task SinTituloOConAvisoImposibleNoSeGuarda()
    {
        await SociedadAsync();
        var r = await Servicio.GuardarAsync(new Tarea { IdSociedad = "T01", Titulo = " ", Vencimiento = new DateTime(2026, 12, 20), DiasAviso = -1 });
        Assert.False(r.EsCorrecto);
        Assert.Empty(await Servicio.ListarAsync("T01"));
    }

    [Fact]
    public async Task SeVinculaAUnTerceroYAUnContrato()
    {
        await SociedadAsync();
        var tercero = await DatosSinteticos.TerceroPersonaAsync(Bd, "Inquilina", "Inventada");
        var activo = await ActivoAsync("A1");
        var contrato = await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO TiposContrato (Codigo, Nombre, Titulo, ElInmueble, ConIva, Orden, EstaActivo) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "PRUEBA-TA", "Tipo inventado", "Contrato inventado", "la vivienda", false, (short)99, true);
            var tipo = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO ContratosAlquiler (IdSociedad, IdTipoContrato, IdActivo, Estado, ConIva, CrearProgramada, GeneradoComoBorrador, FechaAlta, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", tipo, activo, "BORRADOR", false, false, false, _reloj.Ahora.Date, 1);
            var id = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO ContratosAlquilerPersonas (IdContratoAlquiler, Papel, Orden, IdTercero) VALUES (?, ?, ?, ?)", id, "ARRENDATARIO", (short)1, tercero);
            return id;
        });
        await AltaAsync("Llamar", new DateTime(2026, 12, 20), vinculo: new VinculoTarea(TipoVinculoTarea.Tercero, tercero, ""));
        await AltaAsync("Avisar de la prórroga", new DateTime(2026, 12, 20), vinculo: new VinculoTarea(TipoVinculoTarea.Contrato, contrato, ""));
        Assert.Contains("Inquilina", Assert.Single(await Servicio.DeAsync("T01", TipoVinculoTarea.Tercero, tercero)).Vinculo!.Nombre);
        var nombre = Assert.Single(await Servicio.DeAsync("T01", TipoVinculoTarea.Contrato, contrato)).Vinculo!.Nombre;
        Assert.Contains("Inquilina", nombre);
        Assert.Contains("Activo A1", nombre);
        Assert.Equal(nombre, Assert.Single(await Servicio.ContratosAsync("T01")).Nombre);
        Assert.Equal("Activo A1", Assert.Single(await Servicio.ActivosAsync("T01")).Nombre);
    }
}
