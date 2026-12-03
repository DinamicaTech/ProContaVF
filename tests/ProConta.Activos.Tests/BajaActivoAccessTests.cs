using System.Globalization;
using ProConta.Activos.Baja;
using ProConta.Activos.Gestion;
using ProConta.Contabilidad.Amortizacion;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Activos.Tests;

/// <summary>
/// Baja o venta de un activo contra una copia de pruebas con datos sintéticos (activos 2026-12-02): graba la amortización hasta la fecha y la baja en
/// un lote, deja a cero sus subcuentas de balance, pone la fecha de baja, el proceso de amortización ya no lo amortiza y deshacer lo deja como estaba.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Activos")]
public sealed class BajaActivoAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private ServicioActivos Servicio => new(Bd, Cuentas);

    private async Task<decimal> SaldoAsync(string cuenta) => Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync(
        "SELECT SUM(IIF(p.ImporteDebe IS NULL, 0, p.ImporteDebe)) - SUM(IIF(p.ImporteHaber IS NULL, 0, p.ImporteHaber)) FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND p.CuentaContable = ?",
        _ctx.IdSociedadEjercicio, cuenta)) is { } v and not DBNull ? v : 0m, CultureInfo.InvariantCulture);

    /// <summary>Sociedad T01 con 2026; plantilla de vivienda con valor (2210), amortización acumulada (2820) y gasto (6820); un piso comprado el 1/7/2026 por 200.000.</summary>
    private async Task<int> PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        foreach (var (codigo, nombre) in new[] { ("572", "Bancos"), ("430", "Clientes"), ("2210", "Construcciones"), ("2820", "Amortización acumulada"), ("6820", "Amortización"),
                     ("671", "Pérdidas del inmovilizado"), ("771", "Beneficios del inmovilizado") })
            Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: false))).EsCorrecto);
        foreach (var (codigo, nombre) in new[] { ("5720001", "Banco sintético"), ("4300001", "Cliente sintético"), ("6710000", "Pérdidas"), ("7710000", "Beneficios") })
            Assert.True((await Cuentas.AltaSubcuentaAsync(_ctx, codigo, nombre)).EsCorrecto);
        int vivienda = 0, centro = 0;
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO CentrosCoste (IdSociedad, IdCentroCostePadre, Codigo, Nombre, EsImputable, EstaActivo, Orden, Nivel, RutaJerarquica, RutaOrden) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", null, "300", "Piso Roble", true, true, (short)1, (byte)1, "300", "0300");
            centro = await s.UltimoIdAsync();
            vivienda = Convert.ToInt32(await s.EscalarAsync("SELECT IdTipoActivo FROM TiposActivo WHERE Codigo = 'VIVIENDA'"), CultureInfo.InvariantCulture);
            async Task Linea(string nombre, string rol, string prefijo, short orden)
            {
                await s.EjecutarAsync("INSERT INTO TiposSubcuentaActivo (Nombre, Descripcion, Rol, EstaActivo) VALUES (?, ?, ?, ?)", nombre, nombre, rol, true);
                var tipoSub = await s.UltimoIdAsync();
                await s.EjecutarAsync("INSERT INTO PlantillasSubcuentasActivo (IdTipoActivo, IdTipoSubcuentaActivo, Prefijo, Orden, EstaActiva) VALUES (?, ?, ?, ?, ?)", vivienda, tipoSub, prefijo, orden, true);
            }
            await Linea("Valor [TOKEN]", RolesSubcuentaActivo.Activo, "2210", 1);
            await Linea("Amort. acumulada [TOKEN]", RolesSubcuentaActivo.AmortizacionAcumulada, "2820", 2);
            await Linea("Amortización [TOKEN]", RolesSubcuentaActivo.GastoAmortizacion, "6820", 3);
            return 0;
        });
        var alta = await Servicio.AltaAsync(_ctx, new AltaActivo(new DatosActivo
        {
            Codigo = "PisoRoble", IdCentroCoste = centro, Nombre = "Piso Calle del Roble 14", NombreCorto = "Roble 14", IdTipoActivo = vivienda, CodigoTipo = TiposActivoPgc.Vivienda,
            FechaCompra = new DateTime(2026, 7, 1), Coste = 200_000m,
            Inmueble = new DatosInmueble("1234567DF1234A0001AA", 60_000m, 40_000m, 0.4m, 900m, new DateTime(2026, 8, 1), 50m),
            SeAmortiza = true, InicioAmortizacion = new DateTime(2026, 7, 1), BaseAmortizable = 80_000m, PorcentajeAnual = 0.03m,
        }, null));
        Assert.True(alta.EsCorrecto, alta.Error?.ToString());
        Assert.True((await Servicio.GenerarSubcuentasAsync(_ctx, [alta.Valor])).EsCorrecto);
        var compra = new Asiento(_ctx, new DateTime(2026, 7, 1), "Compra sintética");
        compra.Apuntes.AddRange([Apunte.AlDebe("2210001", 200_000m), Apunte.AlHaber("5720001", 200_000m)]);
        Assert.True((await new MotorAsientosAccess(Bd).GuardarManualesAsync([compra], _actor, "Datos sintéticos")).EsCorrecto);
        return alta.Valor;
    }

    [Fact]
    public async Task Venta_con_perdida_graba_dos_asientos_pone_la_baja_y_deshacer_lo_devuelve_todo()
    {
        var id = await PrepararAsync();
        var datos = await Servicio.DatosBajaAsync(_ctx, id);
        Assert.True(datos.EsCorrecto, datos.Error?.ToString());
        var entrada = new EntradaBaja(new DateTime(2026, 10, 15), 190_000m, "4300001", null, null);
        var vista = CalculoBajaActivo.Proponer(datos.Valor, entrada);
        Assert.True(vista.Valida, string.Join(" ", vista.Errores));

        var r = await Servicio.DarDeBajaAsync(_ctx, id, entrada, vista, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(2, r.Valor.Count);
        // 2.400 × 107 / 365 = 703,56 de amortización; 190.000 + 703,56 − 200.000 = −9.296,44 de pérdida.
        Assert.Equal(703.56m, await SaldoAsync("6820001"));
        Assert.Equal(0m, await SaldoAsync("2210001"));
        Assert.Equal(0m, await SaldoAsync("2820001"));
        Assert.Equal(9_296.44m, await SaldoAsync("6710000"));
        Assert.Equal(190_000m, await SaldoAsync("4300001"));
        Assert.Equal(new DateTime(2026, 10, 15), await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaBaja FROM Activos WHERE IdActivo = ?", id)));
        Assert.Equal(r.Valor, await Servicio.AsientosBajaAsync("T01", id));

        // Ya de baja: no se puede repetir y el proceso de amortización no lo amortiza más.
        Assert.Equal("Activos.YaDeBaja", (await Servicio.DatosBajaAsync(_ctx, id)).Error!.Codigo);
        var anual = await new ServicioAmortizacion(Bd, new MotorAsientosAccess(Bd)).ProponerAsync(_ctx, PeriodoAmortizacion.DelEjercicio(2026, PeriodicidadAmortizacion.Anual)[0]);
        Assert.Empty(anual.Lineas);

        var deshecha = await Servicio.DeshacerBajaAsync("T01", id, "Fecha equivocada", _actor);
        Assert.True(deshecha.EsCorrecto, deshecha.Error?.ToString());
        Assert.Equal(2, deshecha.Valor);
        Assert.Null(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaBaja FROM Activos WHERE IdActivo = ?", id)));
        Assert.Equal(200_000m, await SaldoAsync("2210001"));
        Assert.Equal(0m, await SaldoAsync("6710000"));
        Assert.Empty(await Servicio.AsientosBajaAsync("T01", id));
    }

    [Fact]
    public async Task La_baja_no_se_deshace_si_un_bien_de_inversion_del_activo_tiene_su_venta_registrada()
    {
        // contabilidad/procesos/regularizacion-bienes-inversion/venta-bien-inversion: la venta del bien lleva su propio asiento de regularización.
        var id = await PrepararAsync();
        var datos = await Servicio.DatosBajaAsync(_ctx, id);
        var entrada = new EntradaBaja(new DateTime(2026, 10, 15), 190_000m, "4300001", null, null);
        var r = await Servicio.DarDeBajaAsync(_ctx, id, entrada, CalculoBajaActivo.Proponer(datos.Valor, entrada), _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO BienesInversion (IdSociedad, FechaCompra, CuentaContable, Descripcion, IdActivo, EsInmueble, AnoInicioUso, BaseImponible, " +
            "CuotaSoportada, PorcentajeInicial, EsBienInversion, FechaTransmision, TipoTransmision, Operador, FechaHoraAlta) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            "T01", new DateTime(2024, 3, 1), "2210001", "Reforma sintética", id, true, (short)2024, 20_000m, 4_200m, 14m, true, new DateTime(2026, 10, 15), "SUJETA",
            "operador.prueba", new DateTime(2026, 3, 1)));
        var deshecha = await Servicio.DeshacerBajaAsync("T01", id, "Fecha equivocada", _actor);
        Assert.Equal("Activos.BienesVendidos", deshecha.Error!.Codigo);
        Assert.Equal(new DateTime(2026, 10, 15), await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaBaja FROM Activos WHERE IdActivo = ?", id)));
    }

    [Fact]
    public async Task Si_la_propuesta_cambia_mientras_se_revisa_no_se_graba()
    {
        var id = await PrepararAsync();
        var entrada = new EntradaBaja(new DateTime(2026, 10, 15), 0m, null, null, null);
        var vista = CalculoBajaActivo.Proponer((await Servicio.DatosBajaAsync(_ctx, id)).Valor, entrada);
        var mejora = new Asiento(_ctx, new DateTime(2026, 9, 1), "Mejora sintética");
        mejora.Apuntes.AddRange([Apunte.AlDebe("2210001", 1_000m), Apunte.AlHaber("5720001", 1_000m)]);
        Assert.True((await new MotorAsientosAccess(Bd).GuardarManualesAsync([mejora], _actor, "Datos sintéticos")).EsCorrecto);

        var r = await Servicio.DarDeBajaAsync(_ctx, id, entrada, vista, _actor);
        Assert.Equal("Activos.BajaCambiada", r.Error!.Codigo);
        Assert.Null(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaBaja FROM Activos WHERE IdActivo = ?", id)));
    }
}
