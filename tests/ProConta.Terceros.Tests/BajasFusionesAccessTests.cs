using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros.Roles;

namespace ProConta.Terceros.Tests;

/// <summary>Eliminar y fusionar fichas de terceros (terceros/tercero 2026-11-30), contra una copia de pruebas con datos inventados.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Terceros")]
public sealed class BajasFusionesAccessTests : IDisposable
{
    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    private static readonly RelojFijo Reloj = new(new DateTime(2026, 11, 30, 18, 0, 0));
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Dictionary<string, int> _identidades = [];

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private BajasFusionesTerceros Servicio(Func<Task<bool>>? autorizado = null) =>
        new(Bd, Cuentas, new CambioSubcuentaTercero(Bd, Cuentas, new MotorAsientosAccess(Bd, reloj: Reloj), reloj: Reloj), autorizado, Reloj);

    private Task<int> Contar(string sql, params object?[] p) => Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(sql, p), CultureInfo.InvariantCulture));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        foreach (var (codigo, nombre) in new[] { ("4300001", "Huéspedes Plataforma Inventada"), ("4300002", "Cliente inventado"), ("4300003", "Cliente inventado repetido"),
                     ("4100001", "Acreedor inventado"), ("5720001", "Banco ficticio") })
        {
            var c = await Cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre));
            Assert.True(c.EsCorrecto, c.Error?.ToString());
            _identidades[codigo] = c.Valor.IdIdentidadContable;
        }
    }

    /// <summary>Tercero inventado; con <paramref name="cuentaCliente"/> es cliente de T01 con esa subcuenta. Devuelve el IdTercero (= IdCliente).</summary>
    private Task<int> TerceroAsync(string nombre, string? cuentaCliente = null, string? nif = null, string tipo = "FISICA") => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync("INSERT INTO Terceros (TipoPersona, Nombre, NombrePersona, RazonSocial, NIF, Activo, Version) VALUES (?, ?, ?, ?, ?, ?, ?)",
            tipo, nombre, tipo == "FISICA" ? nombre : null, tipo == "FISICA" ? null : nombre, nif, true, 0);
        var tercero = await s.UltimoIdAsync();
        if (cuentaCliente is not null)
        {
            await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo) VALUES (?, ?, ?)", tercero, tercero, true);
            await s.EjecutarAsync("INSERT INTO CuentasClientesSociedad (IdCliente, IdSociedad, IdIdentidadContable, Clase) VALUES (?, ?, ?, ?)",
                tercero, "T01", _identidades[cuentaCliente], "CLIENTE");
        }
        return tercero;
    });

    private Task EmailAsync(int idTercero, string email) => Bd.EjecutarAsync(s => s.EjecutarAsync(
        "INSERT INTO DatosContacto (IdTercero, Tipo, Valor, Activo, EnvioFacturas, EnviosAdministrativos) VALUES (?, ?, ?, ?, ?, ?)", idTercero, "EMAIL", email, true, false, false));

    /// <summary>Asiento sintético de 100 € entre la cuenta y el banco; el apunte de la cuenta lleva el cliente si se da.</summary>
    private Task<int> ApunteAsync(string cuenta, int? idCliente = null) => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync(
            "INSERT INTO Asientos (IdSociedadEjercicio, FechaContable, Descripcion, TipoAsiento, EstadoAsiento, OperadorCreacion, FechaHoraCreacion, TotalDebe, TotalHaber, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            9001, new DateTime(2026, 11, 2), "Asiento sintético", (byte)1, (byte)1, "prueba", DateTime.Now, 100m, 100m, 1);
        var asiento = await s.UltimoIdAsync();
        await s.EjecutarAsync("INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente, IdCliente) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            asiento, (short)1, cuenta, 100m, null, (byte)0, false, idCliente);
        await s.EjecutarAsync("INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente) VALUES (?, ?, ?, ?, ?, ?, ?)",
            asiento, (short)2, "5720001", null, 100m, (byte)0, false);
        return asiento;
    });

    [Fact]
    public async Task LasReferenciasCubrenTodasLasRelacionesYColumnasDeTercerosYRoles()
    {
        // Si aparece una tabla nueva que apunta a un tercero o a uno de sus roles, eliminar y fusionar deben tratarla.
        var esquema = await Bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        var cubiertas = BajasFusionesTerceros.Referencias.Select(r => $"{r.Tabla}.{r.Columna}".ToUpperInvariant()).ToHashSet();
        string[] apuntadas = ["Terceros", "Clientes", "Proveedores", "Contactos", "Empleados", "Socios", "OperadoresSeguridad"];
        var faltan = new List<string>();
        foreach (var t in esquema.Tablas.Where(t => !t.EsVinculada))
        {
            foreach (var r in t.Relaciones.Where(r => apuntadas.Contains(r.TablaReferenciada, StringComparer.OrdinalIgnoreCase)))
                foreach (var c in r.Columnas)
                    if (!cubiertas.Contains($"{t.Nombre}.{c}".ToUpperInvariant())) faltan.Add($"{t.Nombre}.{c} → {r.TablaReferenciada}");
            foreach (var c in t.Columnas.Where(c => c.Nombre is "IdTercero" or "IdCliente" or "IdProveedor" or "IdEmpleado" or "IdSocio" or "IdContacto" or "IdAcreedor" or "IdTerceroOrganizacion"))
                if (!apuntadas.Contains(t.Nombre, StringComparer.OrdinalIgnoreCase) && !cubiertas.Contains($"{t.Nombre}.{c.Nombre}".ToUpperInvariant()))
                    faltan.Add($"{t.Nombre}.{c.Nombre}");
        }
        Assert.True(faltan.Count == 0, "Columnas que apuntan a terceros sin tratar al eliminar y fusionar: " + string.Join(", ", faltan.Distinct()));
    }

    [Fact]
    public async Task EliminaLaFichaSinUsosConSuSubcuentaVaciaYNoLaQueTieneApuntes()
    {
        await PrepararAsync();
        var vacia = await TerceroAsync("Huésped inventado sin uso", "4300002");
        await EmailAsync(vacia, "huesped.inventado@ejemplo.invalid");
        var enUso = await TerceroAsync("Cliente inventado con apuntes", "4300003");
        await ApunteAsync("4300003");

        var diags = await Servicio().DiagnosticarAsync([vacia, enUso]);
        Assert.True(diags[0].SePuedeEliminar);
        Assert.False(diags[1].SePuedeEliminar);
        Assert.Contains("4300003", string.Join(" ", diags[1].Impedimentos));

        var r = await Servicio().EliminarAsync([vacia, enUso], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal([vacia], r.Valor.Eliminadas);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", vacia));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Clientes WHERE IdTercero = ?", vacia));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM DatosContacto WHERE IdTercero = ?", vacia));
        // Su subcuenta sin apuntes se borra del plan; la del otro sigue, igual que su ficha.
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300002'"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", enUso));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300003'"));
        // El historial de la eliminada se conserva con su línea de baja.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM HistorialTerceros WHERE IdTercero = ? AND Operacion = 'BAJA'", vacia));
    }

    [Fact]
    public async Task UnaSubcuentaCompartidaNoImpideEliminarNiSeBorra()
    {
        // Los huéspedes de una plataforma comparten la 430 de su regla de venta: eliminar uno no la toca.
        await PrepararAsync();
        var uno = await TerceroAsync("Huésped inventado uno", "4300001");
        await TerceroAsync("Huésped inventado dos", "4300001");
        await ApunteAsync("4300001");
        var r = await Servicio().EliminarAsync([uno], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal([uno], r.Valor.Eliminadas);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300001'"));
    }

    [Fact]
    public async Task SinPermisoNoEliminaNiFusiona()
    {
        await PrepararAsync();
        var a = await TerceroAsync("Inventado A");
        var b = await TerceroAsync("Inventado B");
        var servicio = Servicio(() => Task.FromResult(false));
        Assert.Equal("Terceros.SinPermiso", (await servicio.EliminarAsync([a], _actor)).Error!.Codigo);
        Assert.Equal("Terceros.SinPermiso", (await servicio.FusionarAsync(a, [b], _actor, _ctx)).Error!.Codigo);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Terceros"));
    }

    [Fact]
    public async Task FusionarHuespedRepetidoPasaApuntesContactosYCompletaLaFicha()
    {
        await PrepararAsync();
        var buena = await TerceroAsync("Lucía Inventada Pérez", "4300001");
        var repetida = await TerceroAsync("Lucía Inventada Pérez", "4300001", nif: "12345678Z");
        await EmailAsync(buena, "lucia.1234@guest.ejemplo.invalid");
        await EmailAsync(repetida, "lucia.9876@guest.ejemplo.invalid");
        await EmailAsync(repetida, "LUCIA.1234@guest.ejemplo.invalid");
        var asiento = await ApunteAsync("4300001", repetida);

        var p = await Servicio().ProponerFusionAsync(buena, [repetida]);
        Assert.True(p.EsCorrecto, p.Error?.ToString());
        Assert.True(p.Valor.SePuedeFusionar);

        var r = await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", repetida));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Clientes WHERE IdCliente = ?", repetida));
        // El apunte con el código de la repetida pasa a la buena; la subcuenta común no cambia.
        Assert.Equal(buena, await Contar("SELECT IdCliente FROM Apuntes WHERE IdAsiento = ? AND Orden = 1", asiento));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300001'"));
        // Emails sin repetir (el repetido solo cambia de mayúsculas) y NIF completado.
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM DatosContacto WHERE IdTercero = ?", buena));
        Assert.Equal("12345678Z", await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT NIF FROM Terceros WHERE IdTercero = ?", buena)) as string);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM HistorialTerceros WHERE IdTercero = ? AND Operacion = 'FUSION'", buena));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasClientesSociedad WHERE IdCliente = ?", buena));
    }

    [Fact]
    public async Task FusionarConSubcuentasDistintasPasaLosApuntesYBorraLaSobrante()
    {
        await PrepararAsync();
        var buena = await TerceroAsync("Cliente inventado", "4300002");
        var repetida = await TerceroAsync("Cliente inventado (repetido)", "4300003");
        var asiento = await ApunteAsync("4300003", repetida);

        var r = await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("4300002", (await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT CuentaContable FROM Apuntes WHERE IdAsiento = ? AND Orden = 1", asiento)) as string)?.Trim());
        Assert.Equal(buena, await Contar("SELECT IdCliente FROM Apuntes WHERE IdAsiento = ? AND Orden = 1", asiento));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300003'"));
        // Debe = Haber sigue cuadrando en el asiento.
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM (SELECT IdAsiento FROM Apuntes WHERE IdAsiento = ? GROUP BY IdAsiento HAVING SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) <> SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)))", asiento));
    }

    /// <summary>Forma y día de pago por defecto del cliente (terceros/roles 2026-12-02): la buena conserva los suyos; sin ninguno, toma los de la repetida.</summary>
    [Fact]
    public async Task FusionarConservaLaFormaDePagoDeLaBuenaOTomaLaDeLaRepetida()
    {
        await PrepararAsync();
        var (forma1, forma2) = await Bd.EjecutarAsync(async s => (Convert.ToByte(await s.EscalarAsync("SELECT MIN(Id) FROM FormasPago"), CultureInfo.InvariantCulture),
            Convert.ToByte(await s.EscalarAsync("SELECT MAX(Id) FROM FormasPago"), CultureInfo.InvariantCulture)));
        Task Pago(int cliente, byte forma, byte dia) => Bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE CuentasClientesSociedad SET IdFormaPagoDefecto = ?, DiaPagoDefecto = ? WHERE IdCliente = ?", forma, dia, cliente));

        var buena = await TerceroAsync("Cliente inventado", "4300002");
        var repetida = await TerceroAsync("Cliente inventado (repetido)", "4300003");
        await Pago(repetida, forma2, 5);
        Assert.True((await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx)).EsCorrecto);
        Assert.Equal(forma2, await Contar("SELECT IdFormaPagoDefecto FROM CuentasClientesSociedad WHERE IdCliente = ?", buena));
        Assert.Equal(5, await Contar("SELECT DiaPagoDefecto FROM CuentasClientesSociedad WHERE IdCliente = ?", buena));

        var otra = await TerceroAsync("Cliente inventado (otra vez)", "4300001");
        await Pago(buena, forma1, 10);
        await Pago(otra, forma2, 25);
        Assert.True((await Servicio().FusionarAsync(buena, [otra], _actor, _ctx)).EsCorrecto);
        Assert.Equal(forma1, await Contar("SELECT IdFormaPagoDefecto FROM CuentasClientesSociedad WHERE IdCliente = ?", buena));
        Assert.Equal(10, await Contar("SELECT DiaPagoDefecto FROM CuentasClientesSociedad WHERE IdCliente = ?", buena));
    }

    [Fact]
    public async Task ElRolQueSoloTieneLaRepetidaPasaEntero()
    {
        await PrepararAsync();
        var buena = await TerceroAsync("Empresa Inventada SL", tipo: "JURIDICA");
        var repetida = await TerceroAsync("Empresa Inventada SL", "4300002", tipo: "JURIDICA");
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO Proveedores (Activo, IdTercero) VALUES (?, ?)", true, repetida);
            var idProveedor = await s.UltimoIdAsync();
            return await s.EjecutarAsync("INSERT INTO CuentasProveedoresSociedad (IdProveedor, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)",
                idProveedor, "T01", "ACREEDOR", _identidades["4100001"]);
        });
        var r = await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Clientes WHERE IdTercero = ? AND IdCliente = ?", buena, repetida));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Proveedores WHERE IdTercero = ?", buena));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300002'"));
    }

    /// <summary>Contrato de alquiler sintético de T01 con sus firmantes (papel, tercero, representante). Devuelve el IdContratoAlquiler.</summary>
    private Task<int> ContratoAsync(params (string Papel, int Tercero, int? Representante)[] personas) => Bd.EjecutarAsync(async s =>
    {
        if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposContrato WHERE Codigo = 'PRUEBA-BF'"), CultureInfo.InvariantCulture) == 0)
            await s.EjecutarAsync("INSERT INTO TiposContrato (Codigo, Nombre, Titulo, ElInmueble, ConIva, Orden, EstaActivo) VALUES (?, ?, ?, ?, ?, ?, ?)",
                "PRUEBA-BF", "Tipo inventado", "Contrato inventado", "la vivienda", false, (short)99, true);
        var tipo = Convert.ToInt32(await s.EscalarAsync("SELECT MIN(IdTipoContrato) FROM TiposContrato WHERE Codigo = 'PRUEBA-BF'"), CultureInfo.InvariantCulture);
        await s.EjecutarAsync("INSERT INTO ContratosAlquiler (IdSociedad, IdTipoContrato, Estado, ConIva, CrearProgramada, GeneradoComoBorrador, FechaAlta, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", tipo, "BORRADOR", false, false, false, new DateTime(2026, 11, 2), 1);
        var contrato = await s.UltimoIdAsync();
        short orden = 0;
        foreach (var (papel, tercero, representante) in personas)
            await s.EjecutarAsync("INSERT INTO ContratosAlquilerPersonas (IdContratoAlquiler, Papel, Orden, IdTercero, IdTerceroRepresentante) VALUES (?, ?, ?, ?, ?)",
                contrato, papel, ++orden, tercero, representante);
        return contrato;
    });

    [Fact]
    public async Task QuienFirmaUnContratoDeAlquilerNoSeElimina()
    {
        await PrepararAsync();
        var empresa = await TerceroAsync("Empresa arrendataria inventada SL", tipo: "JURIDICA");
        var representante = await TerceroAsync("Representante inventado");
        var avalista = await TerceroAsync("Avalista inventado");
        await ContratoAsync(("ARRENDATARIO", empresa, representante), ("AVALISTA", avalista, null));

        var diags = await Servicio().DiagnosticarAsync([empresa, representante, avalista]);
        Assert.All(diags, d => Assert.False(d.SePuedeEliminar));
        Assert.Contains("contrato de alquiler", string.Join(" ", diags[1].Impedimentos));
        var r = await Servicio().EliminarAsync([empresa, representante, avalista], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Empty(r.Valor.Eliminadas);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM ContratosAlquilerPersonas")); // dos filas: el arrendatario (con su representante) y el avalista
    }

    [Fact]
    public async Task FusionarPasaLosFirmantesDeLosContratosDeAlquilerSinRepetirlos()
    {
        await PrepararAsync();
        var buena = await TerceroAsync("Avalista inventado");
        var repetida = await TerceroAsync("Avalista inventado");
        var empresa = await TerceroAsync("Empresa arrendataria inventada SL", tipo: "JURIDICA");
        // En el primero firman las dos como avalistas (la repetida sobra); en el segundo la repetida representa a la empresa.
        var uno = await ContratoAsync(("ARRENDATARIO", empresa, null), ("AVALISTA", buena, null), ("AVALISTA", repetida, null));
        var dos = await ContratoAsync(("ARRENDATARIO", empresa, repetida));

        var r = await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM ContratosAlquilerPersonas WHERE IdTercero = ? OR IdTerceroRepresentante = ?", repetida, repetida));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ? AND Papel = 'AVALISTA' AND IdTercero = ?", uno, buena));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ?", uno));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM ContratosAlquilerPersonas WHERE IdContratoAlquiler = ? AND IdTercero = ? AND IdTerceroRepresentante = ?", dos, empresa, buena));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", repetida));
    }

    [Fact]
    public async Task LasTareasImpidenEliminarYPasanALaFichaBuenaAlFusionar()
    {
        await PrepararAsync();
        var buena = await TerceroAsync("Fontanero inventado");
        var repetida = await TerceroAsync("Fontanero inventado");
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO Tareas (IdSociedad, Titulo, Vencimiento, VencimientoOriginal, DiaCadencia, DiasAviso, IdTercero, FechaAlta, OperadorAlta, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", "Revisar la caldera", new DateTime(2026, 12, 1), new DateTime(2026, 12, 1), (short)1, 30, repetida, new DateTime(2026, 11, 2), "prueba", 0));
        var d = Assert.Single(await Servicio().DiagnosticarAsync([repetida]));
        Assert.False(d.SePuedeEliminar);
        Assert.Contains("tarea vinculada", string.Join(" ", d.Impedimentos));
        var r = await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Tareas WHERE IdTercero = ?", buena));
    }

    [Fact]
    public async Task LosCertificadosImpidenEliminarYPasanALaFichaBuenaAlFusionar()
    {
        // Propietario 2026-12-16, Q1 a: un certificado generado es un documento fiscal emitido a la ficha.
        await PrepararAsync();
        var buena = await TerceroAsync("Arrendador inventado");
        var repetida = await TerceroAsync("Arrendador inventado");
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO CertificadosTerceros (IdSociedadEjercicio, Tipo, Nif, Clave, IdTercero, Nombre, Definitivo, FechaGeneracion, Operador, Importe, Retencion, Huella) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            9001, (byte)4, "00000000T", "", repetida, "Arrendador inventado", true, new DateTime(2026, 1, 20), "prueba", 1200m, 228m, new string('0', 64)));
        var d = Assert.Single(await Servicio().DiagnosticarAsync([repetida]));
        Assert.False(d.SePuedeEliminar);
        Assert.Contains("certificado generado", string.Join(" ", d.Impedimentos));
        var baja = await Servicio().EliminarAsync([repetida], _actor);
        Assert.True(baja.EsCorrecto, baja.Error?.ToString());
        Assert.Empty(baja.Valor.Eliminadas);
        var r = await Servicio().FusionarAsync(buena, [repetida], _actor, _ctx);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CertificadosTerceros WHERE IdTercero = ? AND Nif = '00000000T'", buena));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", repetida));
    }

    [Fact]
    public async Task DosEmpleadosNoSeFusionanSolos()
    {
        await PrepararAsync();
        var a = await TerceroAsync("Empleado inventado");
        var b = await TerceroAsync("Empleado inventado");
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var t in new[] { a, b })
                await s.EjecutarAsync("INSERT INTO Empleados (IdTercero, Activo, FechaAlta, MovilidadGeografica) VALUES (?, ?, ?, ?)", t, true, new DateTime(2026, 1, 1), false);
            return 0;
        });
        var p = await Servicio().ProponerFusionAsync(a, [b]);
        Assert.True(p.EsCorrecto, p.Error?.ToString());
        Assert.False(p.Valor.SePuedeFusionar);
        Assert.Contains("empleados", string.Join(" ", p.Valor.Impedimentos));
        var r = await Servicio().FusionarAsync(a, [b], _actor, _ctx);
        Assert.False(r.EsCorrecto);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Terceros"));
    }
}
