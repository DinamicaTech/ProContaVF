using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Contratos;
using ProConta.Nucleo.Auditoria;
using ProConta.Pruebas.Access;
using ProConta.Terceros;

namespace ProConta.Conector.Tests;

/// <summary>
/// Contratos firmados y datos de terceros por el conector (facturacion/contratos/generacion/generar-contratos-a-partir-de-pdf): proponer no
/// graba nada y grabar hace exactamente lo propuesto.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Conector")]
public sealed class ContratosConectorAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "ProContaConectorContratos-" + Guid.NewGuid().ToString("N"));
    private int _idPersona;
    private int _idActivo;

    public void Dispose()
    {
        _copia.Dispose();
        try { if (Directory.Exists(_carpeta)) Directory.Delete(_carpeta, true); } catch (IOException) { }
    }

    private IBaseDatos Bd => _copia.Bd();
    private ServicioConector Servicio() => new(Bd, "operador.prueba", () => new DateTime(2026, 12, 28));

    private Task<int> ContarAsync(string sql, params object?[] p) =>
        Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        Directory.CreateDirectory(_carpeta);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET RutaDocumentos = ? WHERE IdSociedad = ?", _carpeta, "T01"));
        var t = await new RepositorioTercerosAccess(Bd).GuardarAsync(new Tercero
        {
            TipoPersona = TipoPersona.Fisica, NombrePersona = "Lucía", PrimerApellido = "Sintétika", Nif = "PX1234567", TipoIdentificacion = "PASAPORTE", Telefono = "Calle Falsa 1", Pais = "076",
        }, new Actor("operador.prueba"));
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        _idPersona = t.Valor.IdTercero;
        _idActivo = await Bd.EjecutarAsync(async s =>
        {
            var vivienda = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = 'VIVIENDA'"));
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
                "ValorContable, EstadoCalculo, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", vivienda, "PisoS", "Piso sintético", new DateTime(2020, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, false, 0);
            return await s.UltimoIdAsync();
        });
    }

    private string Pdf()
    {
        var ruta = Path.Combine(_carpeta, "entrada-firmado.pdf");
        File.WriteAllBytes(ruta, "%PDF-1.4\n% sintético\n%%EOF\n"u8.ToArray());
        return ruta;
    }

    private PeticionContrato Peticion(string? pdf, int? idProgramada = null) => new("T01", "vivienda", _idActivo, [new FirmantePedido(_idPersona)], null, "Castelldefels",
        new DateTime(2023, 7, 10), new DateTime(2023, 7, 11), 7, 6, 60, 120, 1090m, null, "IPC", 2, 0, ["Tasa de basuras", "Suministros"], 5, "Gavà", null,
        "Primera mensualidad de 545 € en la firma", idProgramada, pdf);

    [Fact]
    public async Task Proponer_un_contrato_no_graba_y_grabarlo_lo_deja_firmado_con_su_pdf()
    {
        await PrepararAsync();
        var s = Servicio();
        var p = await s.ProponerContratoAsync(Peticion(Pdf()));
        Assert.True(p.EsCorrecto, string.Join(" | ", p.Errores));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM ContratosAlquiler"));
        Assert.Equal(new DateTime(2030, 7, 11), p.Valor.Vencimiento);
        Assert.Contains(p.Valor.Avisos, a => a.Contains("Sin factura programada", StringComparison.Ordinal));

        var g = await s.GrabarContratoAsync(p.Valor.Numero);
        Assert.True(g.EsCorrecto, string.Join(" | ", g.Errores));
        Assert.Empty(g.Valor.Pendiente);
        Assert.Equal(EstadosContrato.Firmado, g.Valor.Estado);
        Assert.True(File.Exists(g.Valor.PdfFirmado));
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM FacturasProgramadas"));
        var c = await s.VerContratoAsync(g.Valor.Id);
        Assert.True(c.EsCorrecto);
        Assert.Equal(1090m, c.Valor.Renta);
        Assert.Equal("IPC", c.Valor.Indice);
        Assert.Equal(["Tasa de basuras", "Suministros"], c.Valor.GastosArrendatario);
        Assert.Contains("asistente IA", c.Valor.Notas, StringComparison.Ordinal);
        Assert.Single(c.Valor.Documentos);

        // Una propuesta solo se graba una vez.
        Assert.False((await s.GrabarContratoAsync(p.Valor.Numero)).EsCorrecto);
    }

    [Fact]
    public async Task Proponer_un_contrato_rechaza_lo_que_no_existe()
    {
        await PrepararAsync();
        var r = await Servicio().ProponerContratoAsync(Peticion(Path.Combine(_carpeta, "no-existe.pdf"), idProgramada: 999) with { Arrendatarios = [new FirmantePedido(99999)], Indice = "EURIBOR" });
        Assert.False(r.EsCorrecto);
        var codigos = r.Errores.Select(e => e.Codigo).ToList();
        Assert.Contains("Conector.TerceroNoExiste", codigos);
        Assert.Contains("Conector.ProgramadaNoExiste", codigos);
        Assert.Contains("Conector.Indice", codigos);
        Assert.Contains("Contratos.FirmadoNoEncontrado", codigos);
        Assert.Equal(0, await ContarAsync("SELECT COUNT(*) FROM ContratosAlquiler"));
    }

    [Fact]
    public async Task El_cambio_de_un_tercero_se_propone_y_se_graba_solo_si_la_ficha_no_ha_cambiado()
    {
        await PrepararAsync();
        var s = Servicio();
        var p = await s.ProponerCambioTerceroAsync(new PeticionCambioTercero(_idPersona, "Nombre del contrato firmado", PrimerApellido: "Sintética", Telefono: ""));
        Assert.True(p.EsCorrecto, string.Join(" | ", p.Errores));
        Assert.Contains(p.Valor.Cambios, x => x.Campo == "Nombre" && x.Despues == "Lucía Sintética");
        Assert.Contains(p.Valor.Cambios, x => x.Campo == "Teléfono" && x.Despues is null);
        Assert.Equal("Lucía Sintétika", (await s.VerTerceroAsync(_idPersona)).Valor.Nombre);

        var g = await s.GrabarCambioTerceroAsync(p.Valor.Numero);
        Assert.True(g.EsCorrecto, string.Join(" | ", g.Errores));
        Assert.Equal("Lucía Sintética", g.Valor.Nombre);
        Assert.Null(g.Valor.Telefono);
        Assert.Equal("PX1234567", g.Valor.Nif);

        // Otra propuesta sobre la versión anterior no se graba si alguien ha cambiado la ficha.
        var q = await s.ProponerCambioTerceroAsync(new PeticionCambioTercero(_idPersona, "Teléfono del contrato", Telefono: "600000000"));
        Assert.True(q.EsCorrecto);
        var otro = await s.ProponerCambioTerceroAsync(new PeticionCambioTercero(_idPersona, "Email del contrato", Email: "lucia@example.com"));
        Assert.True((await s.GrabarCambioTerceroAsync(otro.Valor.Numero)).EsCorrecto);
        var tarde = await s.GrabarCambioTerceroAsync(q.Valor.Numero);
        Assert.Equal("Conector.TerceroCambiado", tarde.Errores[0].Codigo);

        // Un NIF español mal escrito no pasa.
        var mal = await s.ProponerCambioTerceroAsync(new PeticionCambioTercero(_idPersona, "DNI del contrato", Nif: "12345678A", TipoIdentificacion: "NIF"));
        Assert.False(mal.EsCorrecto);
    }
}
