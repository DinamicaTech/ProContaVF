using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Contabilidad.Iva;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Libro registro de bienes de inversión contra Access (contabilidad/procesos/regularizacion-bienes-inversion): «Revisar compras del grupo 2»
/// propone las compras con IVA de una actividad en prorrata de 3.005,06 € o más; pasarlas al libro (una como bien y otra como «no es bien»);
/// el asiento del 31/12 con la definitiva del año, que va a la casilla 43 del 303 del 4T, deja la liquidación del 4T cuadrar con la 4729 y
/// se rehace o se borra al cambiar la definitiva. Datos sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class BienesInversionAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx2023 = new("T01", 9001, 2023);
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9004, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private int _centro;

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private ServicioBienesInversion Servicio() => new(Bd, new MotorAsientosAccess(Bd), new CatalogoCuentasAccess(Bd));
    private Task<object?> LeerAsync(string sql, params object?[] p) => Bd.EjecutarAsync(s => s.EscalarAsync(sql, p));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2023);
        await DatosSinteticos.EjercicioAsync(Bd, 9002, "T01", 2024);
        await DatosSinteticos.EjercicioAsync(Bd, 9003, "T01", 2025);
        await DatosSinteticos.EjercicioAsync(Bd, 9004, "T01", 2026);
        // La definitiva de 2023 (14 %) es la «prorrata del año anterior» de 2024; la de 2026, fijada: 30 %.
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE SociedadesEjercicios SET [PorcentajeProrrataAñoAnterior] = 14 WHERE IdSociedadEjercicio = 9002");
            await s.EjecutarAsync("UPDATE SociedadesEjercicios SET [PorcentajeProrrataAñoAnterior] = 15, PorcentajeProrrataDefinitiva = 30, TrimestreActivo = 4 WHERE IdSociedadEjercicio = 9004");
            await s.EjecutarAsync("INSERT INTO Actividades (IdSociedad, Codigo, Nombre, Deducible, SerieCuentaIva, Activa) VALUES (?, ?, ?, ?, ?, ?)", "T01", "GENERAL", "General", (byte)1, null, true);
            return 0;
        });
        var actividad = Convert.ToInt32(await LeerAsync("SELECT MAX(IdActividad) FROM Actividades"), CultureInfo.InvariantCulture);
        _centro = (await new CatalogoCentrosCosteAccess(Bd).AltaAsync("T01", "102", "Infraestructura sintética")).Valor.IdCentroCoste;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CentrosCoste SET IdActividad = ? WHERE IdCentroCoste = ?", actividad, _centro));
        await CompraAsync(new DateTime(2023, 2, 24), "F23-0412", "2180001", 6109m, 1282.89m);
        await CompraAsync(new DateTime(2023, 6, 17), "A-118", "2210005", 7200m, 1512m);
        await CompraAsync(new DateTime(2023, 3, 2), "OT-5521", "2160000", 162.57m, 34.14m);
    }

    /// <summary>Compra contabilizada en 2023 con su registro de IVA soportado: inmovilizado y 472 con el centro de la actividad en prorrata.</summary>
    private Task CompraAsync(DateTime fecha, string factura, string cuenta, decimal baseImponible, decimal cuota) => Bd.EnTransaccionAsync(async s =>
    {
        var total = baseImponible + cuota;
        await s.EjecutarAsync("INSERT INTO Asientos (IdSociedadEjercicio, FechaContable, Descripcion, TipoAsiento, EstadoAsiento, OperadorCreacion, FechaHoraCreacion, TotalDebe, TotalHaber, Version) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", 9001, fecha, "Compra sintética", (byte)0, (byte)1, "prueba", DateTime.Now, total, total, 1);
        var a = await s.UltimoIdAsync();
        const string apunte = "INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, IdCentroCoste, TipoApunte, GeneradoAutomaticamente) VALUES (?, ?, ?, ?, ?, ?, ?, ?)";
        await s.EjecutarAsync(apunte, a, (short)1, cuenta, baseImponible, null, _centro, (byte)0, false);
        await s.EjecutarAsync(apunte, a, (short)2, "4720021", cuota, null, _centro, (byte)0, false);
        await s.EjecutarAsync(apunte, a, (short)3, "4000001", null, total, null, (byte)0, false);
        var trimestre = (fecha.Month - 1) / 3 + 1;
        var periodo = await s.EscalarAsync("SELECT IdPeriodoIVA FROM PeriodosIVA WHERE IdSociedadEjercicio = ? AND Numero = ?", 9001, (byte)trimestre);
        if (periodo is null or DBNull)
        {
            var inicio = new DateTime(2023, (trimestre - 1) * 3 + 1, 1);
            await s.EjecutarAsync("INSERT INTO PeriodosIVA (IdSociedadEjercicio, Numero, FechaInicio, FechaFin, Estado) VALUES (?, ?, ?, ?, ?)",
                9001, (byte)trimestre, inicio, inicio.AddMonths(3).AddDays(-1), "ABIERTO");
            periodo = await s.UltimoIdAsync();
        }
        var tipo = await s.EscalarAsync("SELECT IdTipoOperacion FROM TiposOperacion WHERE Codigo = 'SOPORTADO_0'");
        await s.EjecutarAsync(
            "INSERT INTO IVASoportado (IdSociedadEjercicio, IdAsiento, IdPeriodoIVA, IdTipoOperacion, FechaExpedicion, FechaOperacion, FechaHoraRegistroContable, NumeroFactura, NombreProveedor, " +
            "IdentificacionFiscalProveedor, PaisProveedor, TipoBienServicio, InversionSujetoPasivo, ImporteTotalFactura, BaseImponibleTotal, CuotaSoportadaTotal, " +
            "CuotaDevengadaAutorrepercutidaTotal, CuotaDeducibleTotal, IncluidoModelo347, Estado, Descripcion, OperadorCreacion, FechaHoraCreacion) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            9001, a, Convert.ToInt32(periodo, CultureInfo.InvariantCulture), tipo, fecha, fecha, DateTime.Now, factura, "Proveedor sintético, SL", "B00000000", "ES", "BIENES", false, total, baseImponible, cuota, 0m, cuota, true,
            "REGISTRADO", "Compra sintética", "prueba", DateTime.Now);
        var libro = await s.UltimoIdAsync();
        await s.EjecutarAsync(
            "INSERT INTO DesglosesIVASoportado (IdIVASoportado, Orden, ClaveRegimen, CalificacionOperacion, BaseImponible, TipoIVA, CuotaSoportada, CuotaDevengadaAutorrepercutida, " +
            "PorcentajeDeducible, CuotaDeducible) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            libro, 1, "01", "S1", baseImponible, 21m, cuota, 0m, 100m, cuota);
        return 0;
    });

    [Fact]
    public async Task RevisarProponeLasComprasDeInmovilizadoConIvaEnProrrataYLasPasaAlLibro()
    {
        await PrepararAsync();
        var servicio = Servicio();
        Assert.True(await servicio.DisponibleAsync());
        var candidatas = await servicio.CandidatasAsync(_ctx);
        // La silla de 162,57 € no llega a 3.005,06 €: no es bien de inversión.
        Assert.Equal(["A-118", "F23-0412"], candidatas.Select(x => x.NumeroFactura).Order());
        var turismo = candidatas.Single(x => x.NumeroFactura == "F23-0412");
        Assert.Equal((14m, false, 1282.89m), (turismo.PorcentajeInicial!.Value, turismo.EsInmueble, turismo.Cuota));
        Assert.True(candidatas.Single(x => x.NumeroFactura == "A-118").EsInmueble);

        var comision = candidatas.Single(x => x.NumeroFactura == "A-118") with { EsBien = false };
        Assert.Equal("BienesInversion.SinMotivo", (await servicio.AltaAsync(_ctx, [comision], _actor)).Error!.Codigo);
        var alta = await servicio.AltaAsync(_ctx, [turismo, comision with { Motivo = "Comisión de intermediación: es un servicio" }], _actor);
        Assert.True(alta.EsCorrecto, alta.Error?.TextoOperador());
        Assert.Empty(await servicio.CandidatasAsync(_ctx));

        var libro = await servicio.LibroAsync(_ctx);
        Assert.Equal(30m, libro.Definitiva);
        var r = libro.Bienes.Single(b => b.Bien.NumeroFactura == "F23-0412");
        Assert.Equal((EstadoBienInversion.Regulariza, 4, 41.05m), (r.Estado, r.AnoDelPeriodo, r.Importe));
        Assert.Equal(EstadoBienInversion.NoEsBien, libro.Bienes.Single(b => b.Bien.NumeroFactura == "A-118").Estado);
        Assert.Equal(41.05m, libro.Calculada);
        Assert.False(libro.AlDia);
    }

    [Fact]
    public async Task ElAsientoVaALaCasilla43YSeRehaceAlCambiarLaDefinitiva()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var turismo = (await servicio.CandidatasAsync(_ctx)).Single(x => x.NumeroFactura == "F23-0412");
        Assert.True((await servicio.AltaAsync(_ctx, [turismo], _actor)).EsCorrecto);

        var vista = await servicio.LibroAsync(_ctx);
        var g = await servicio.GrabarAsync(_ctx, _actor, vista);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.NotNull(g.Valor);
        // Repetirlo no duplica.
        Assert.True((await servicio.GrabarAsync(_ctx, _actor)).EsCorrecto);
        Assert.Equal(1, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", CalculoBienesInversion.CodigoProceso), CultureInfo.InvariantCulture));
        var libro = await servicio.LibroAsync(_ctx);
        Assert.True(libro.AlDia);
        Assert.Equal(41.05m, libro.Grabada);
        Assert.Equal(41.05m, Convert.ToDecimal(await LeerAsync("SELECT SUM(Importe) FROM RegularizacionesBienesInversion WHERE IdSociedadEjercicio = 9004"), CultureInfo.InvariantCulture));
        Assert.Equal(41.05m, libro.Regularizado.Values.Single()[2026]);

        // El 303 del 4T lo declara en la casilla 43 y la liquidación del 4T acepta la 4729 (no hay regularización de la prorrata).
        var (_, _, _, iva) = await new LectorLineasIva(Bd).CalcularAsync(_ctx);
        Assert.Equal(41.05m, iva.Modelo303.Linea(Calculo303.ClaveRegularizacionBienesInversion).En(4).Cuota);
        var liquidacion = await new ServicioLiquidacionIva(Bd, new MotorAsientosAccess(Bd), new CatalogoCuentasAccess(Bd)).ProponerAsync(_ctx, 4);
        Assert.NotEqual("LiquidacionIva.ProrrataSinRegularizar", liquidacion.Error?.Codigo);

        // Con una definitiva del 20 % (6 puntos sobre el 14 %), ya no regulariza: rehacer borra el asiento.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET PorcentajeProrrataDefinitiva = 20 WHERE IdSociedadEjercicio = 9004"));
        Assert.NotNull(await servicio.RehacerSiGrabadoAsync(_ctx, _actor));
        Assert.Equal(0, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", CalculoBienesInversion.CodigoProceso), CultureInfo.InvariantCulture));
        Assert.Equal(0, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM RegularizacionesBienesInversion"), CultureInfo.InvariantCulture));
        Assert.Null(await servicio.RehacerSiGrabadoAsync(_ctx, _actor));
    }

    [Fact]
    public async Task SinDefinitivaNoSeGrabaYSePuedeMarcarComoNoEsBien()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET PorcentajeProrrataDefinitiva = NULL WHERE IdSociedadEjercicio = 9004"));
        var servicio = Servicio();
        var turismo = (await servicio.CandidatasAsync(_ctx)).Single(x => x.NumeroFactura == "F23-0412");
        Assert.True((await servicio.AltaAsync(_ctx, [turismo], _actor)).EsCorrecto);
        Assert.Equal("BienesInversion.SinDefinitiva", (await servicio.GrabarAsync(_ctx, _actor)).Error!.Codigo);
        var id = (await servicio.BienesAsync("T01")).Single().Id;
        Assert.Equal("BienesInversion.SinMotivo", (await servicio.CambiarAsync(id, new CambioBienInversion(EsBien: false), _actor)).Error!.Codigo);
        Assert.True((await servicio.CambiarAsync(id, new CambioBienInversion(EsBien: false, Motivo: "Prueba"), _actor)).EsCorrecto);
        Assert.True((await servicio.CambiarAsync(id, new CambioBienInversion(PorcentajeInicial: 12.5m, EsInmueble: true), _actor)).EsCorrecto);
        var b = (await servicio.BienesAsync("T01")).Single();
        Assert.Equal((false, "Prueba", 12.5m, true), (b.EsBienInversion, b.Motivo, b.PorcentajeInicial, b.EsInmueble));
    }

    [Fact]
    public async Task LaVentaGrabaSuRegularizacionUnicaEnSuTrimestreYSePuedeDeshacer()
    {
        // venta-bien-inversion: 1.282,89 € de IVA deducidos al 14 % (179,60 €), comprado en 2023 y vendido sujeto el 20/05/2026: quedan 2026 y
        // 2027: (1.282,89 − 179,60) × 2 / 5 = 441,32 a favor, contra la 4720021 de la compra, en el 303 del 2T.
        await PrepararAsync();
        var servicio = Servicio();
        var turismo = (await servicio.CandidatasAsync(_ctx)).Single(x => x.NumeroFactura == "F23-0412");
        Assert.True((await servicio.AltaAsync(_ctx, [turismo], _actor)).EsCorrecto);
        Assert.True((await servicio.GrabarAsync(_ctx, _actor)).EsCorrecto);
        var id = (await servicio.BienesAsync("T01")).Single().Id;

        var r = await servicio.RegistrarVentaAsync("T01", id, new DateTime(2026, 5, 20), TipoTransmisionBienInversion.VentaSujeta, _actor);
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        Assert.Equal((2, 441.32m, 2), (r.Valor.Regularizacion.AnosQueQuedan, r.Valor.Regularizacion.Importe, r.Valor.Regularizacion.Trimestre));
        Assert.NotNull(r.Valor.IdAsiento);
        // El bien ya no entra en la regularización anual de 2026: su asiento del 31/12 se ha borrado.
        Assert.Equal(0, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", CalculoBienesInversion.CodigoProceso), CultureInfo.InvariantCulture));
        Assert.Equal(441.32m, Convert.ToDecimal(await LeerAsync("SELECT ImporteDebe FROM Apuntes WHERE IdAsiento = ? AND CuentaContable = '4720021'", r.Valor.IdAsiento), CultureInfo.InvariantCulture));
        Assert.Equal(441.32m, Convert.ToDecimal(await LeerAsync("SELECT ImporteHaber FROM Apuntes WHERE IdAsiento = ? AND CuentaContable = '6391000'", r.Valor.IdAsiento), CultureInfo.InvariantCulture));
        Assert.Equal(new DateTime(2026, 5, 20), Convert.ToDateTime(await LeerAsync("SELECT FechaContable FROM Asientos WHERE IdAsiento = ?", r.Valor.IdAsiento), CultureInfo.InvariantCulture));
        Assert.Equal(1, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM RegularizacionesBienesInversion WHERE EsVenta = True AND Importe = 441.32"), CultureInfo.InvariantCulture));

        var (_, _, _, iva) = await new LectorLineasIva(Bd).CalcularAsync(_ctx);
        var c43 = iva.Modelo303.Linea(Calculo303.ClaveRegularizacionBienesInversion);
        Assert.Equal((441.32m, 0m), (c43.En(2).Cuota, c43.En(4).Cuota));

        var libro = await servicio.LibroAsync(_ctx);
        var b = libro.Bienes.Single();
        Assert.Equal((EstadoBienInversion.Transmitido, TipoTransmisionBienInversion.VentaSujeta), (b.Estado, b.Bien.Transmision!.Value));
        Assert.Equal(441.32m, libro.Ventas[id].Importe);
        Assert.Equal("BienesInversion.YaTransmitido", (await servicio.RegistrarVentaAsync("T01", id, new DateTime(2026, 6, 1), TipoTransmisionBienInversion.VentaExenta, _actor)).Error!.Codigo);
        Assert.Equal("BienesInversion.Transmitido", (await servicio.CambiarAnoInicioAsync(id, 2024, _actor)).Error!.Codigo);

        var d = await servicio.DeshacerVentaAsync("T01", id, "Prueba", _actor);
        Assert.True(d.EsCorrecto, d.Error?.TextoOperador());
        Assert.Equal(0, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", CalculoBienesInversion.CodigoProcesoVenta), CultureInfo.InvariantCulture));
        Assert.Equal(0, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM RegularizacionesBienesInversion"), CultureInfo.InvariantCulture));
        var vuelta = (await servicio.BienesAsync("T01")).Single();
        Assert.Null(vuelta.FechaTransmision);
        Assert.Null(vuelta.Transmision);

        // Exenta en el 4T: −179,60 × 2 / 5 = −71,84, en contra, contra la 6341.
        var e = await servicio.RegistrarVentaAsync("T01", id, new DateTime(2026, 11, 3), TipoTransmisionBienInversion.VentaExenta, _actor);
        Assert.True(e.EsCorrecto, e.Error?.TextoOperador());
        Assert.Equal(-71.84m, e.Valor.Regularizacion.Importe);
        Assert.Equal(71.84m, Convert.ToDecimal(await LeerAsync("SELECT ImporteDebe FROM Apuntes WHERE IdAsiento = ? AND CuentaContable = '6341000'", e.Valor.IdAsiento), CultureInfo.InvariantCulture));
        var (_, _, _, iva4) = await new LectorLineasIva(Bd).CalcularAsync(_ctx);
        Assert.Equal(-71.84m, iva4.Modelo303.Linea(Calculo303.ClaveRegularizacionBienesInversion).En(4).Cuota);
        // La 4729 no lleva la venta: la liquidación del 4T no se queja de la prorrata.
        var liquidacion = await new ServicioLiquidacionIva(Bd, new MotorAsientosAccess(Bd), new CatalogoCuentasAccess(Bd)).ProponerAsync(_ctx, 4);
        Assert.NotEqual("LiquidacionIva.ProrrataSinRegularizar", liquidacion.Error?.Codigo);
    }

    [Fact]
    public async Task LaBajaSinVentaSoloSacaElBienDelLibroYElAnoDeInicioNoCambiaConAnosGrabados()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var turismo = (await servicio.CandidatasAsync(_ctx)).Single(x => x.NumeroFactura == "F23-0412");
        Assert.True((await servicio.AltaAsync(_ctx, [turismo], _actor)).EsCorrecto);
        var id = (await servicio.BienesAsync("T01")).Single().Id;

        // Año de inicio de uso: con 2026 grabado no se cambia (P3 a); deshecho, sí.
        Assert.True((await servicio.GrabarAsync(_ctx, _actor)).EsCorrecto);
        var bloqueado = await servicio.CambiarAnoInicioAsync(id, 2024, _actor);
        Assert.Equal("BienesInversion.ConRegularizaciones", bloqueado.Error!.Codigo);
        Assert.Contains("2026", bloqueado.Error.Mensaje);
        Assert.Equal("BienesInversion.AnoInicio", (await servicio.CambiarAnoInicioAsync(id, 2022, _actor)).Error!.Codigo);
        Assert.True((await servicio.DeshacerAsync(_ctx, _actor, "Prueba")).EsCorrecto);
        Assert.True((await servicio.CambiarAnoInicioAsync(id, 2024, _actor)).EsCorrecto);
        var libro = await servicio.LibroAsync(_ctx);
        Assert.Equal((2024, 2028, 3), (libro.Bienes.Single().Bien.AnoInicioUso, libro.Bienes.Single().Bien.UltimoAno, libro.Bienes.Single().AnoDelPeriodo));

        // Baja sin venta (P4 a): sin asiento, el bien sale del libro.
        var r = await servicio.RegistrarVentaAsync("T01", id, new DateTime(2026, 7, 1), TipoTransmisionBienInversion.SinVenta, _actor);
        Assert.True(r.EsCorrecto, r.Error?.TextoOperador());
        Assert.Null(r.Valor.IdAsiento);
        Assert.Equal(0, Convert.ToInt32(await LeerAsync("SELECT COUNT(*) FROM Asientos WHERE CodigoProceso = ?", CalculoBienesInversion.CodigoProcesoVenta), CultureInfo.InvariantCulture));
        Assert.Equal(EstadoBienInversion.Transmitido, (await servicio.LibroAsync(_ctx)).Bienes.Single().Estado);
        Assert.True((await servicio.DeshacerVentaAsync("T01", id, "Prueba", _actor)).EsCorrecto);
        Assert.Null((await servicio.BienesAsync("T01")).Single().FechaTransmision);
    }
}

