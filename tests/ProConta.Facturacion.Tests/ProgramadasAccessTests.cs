using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>Programadas y lotes contra una copia de pruebas con datos sintéticos (RF-PRO-01..06).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class ProgramadasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly RelojFijo _reloj = new(new DateTime(2026, 3, 10, 10, 0, 0));
    private int _idCliente;

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private ServicioRoles Roles => new(Bd, Cuentas);

    private ServicioFacturas Facturas()
    {
        var sociedades = new ServicioSociedadesAccess(Bd);
        var contabilizador = new ContabilizadorVentas(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), Cuentas, Roles, sociedades, _reloj);
        return new ServicioFacturas(Bd, sociedades, new RepositorioTercerosAccess(Bd, _reloj), Roles, Cuentas, contabilizador, reloj: _reloj);
    }

    private ServicioProgramadas Servicio() => new(Bd, new ServicioSociedadesAccess(Bd), Facturas(), reloj: _reloj);

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    private async Task EjercicioAsync(int id, int anio)
    {
        await DatosSinteticos.EjercicioAsync(Bd, id, "T01", anio);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE SociedadesEjercicios SET Nombre = ?, CuentaSuplido = ? WHERE IdSociedadEjercicio = ?",
            $"Sociedad sintética SL ({anio})", "5550001", id));
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
            id, $"Facturas {anio}", 1, 99999, $"F{anio}", false, true));
        var ctx = new ContextoSociedadEjercicio("T01", id, anio);
        foreach (var (codigo, nombre) in new[] { ("4300001", "Cliente sintético"), ("7520001", "Ingresos por arrendamientos"), ("4770021", "IVA repercutido 21") })
            if (!(await Cuentas.ResolverAsync(ctx, codigo)).EsCorrecto)
            {
                // Una cuenta que ya existe en otro ejercicio se da de alta en este con su misma identidad.
                var previa = await Cuentas.ResolverAsync(_ctx, codigo);
                var alta = previa.EsCorrecto ? await Cuentas.AltaEnEjercicioAsync(ctx, previa.Valor.IdIdentidadContable) : await Cuentas.AltaAsync(ctx, new AltaCuenta(codigo, nombre));
                Assert.True(alta.EsCorrecto, alta.Error?.ToString());
            }
    }

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ? WHERE IdSociedad = ?", "Calle Sintética 1", "08001", "Barcelona", "T01"));
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (tipo, descripcion, rect) in new[] { ("F1", "Factura", false), ("R4", "Rectificativa (resto)", true) })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = ?", tipo)) == 0)
                    await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES (?, ?, ?)", tipo, descripcion, rect);
            foreach (var (id, nombre) in new[] { ((byte)0, "Pendiente de validar"), ((byte)1, "Validada"), ((byte)2, "Rectificada"), ((byte)3, "Borrador"), ((byte)4, "Rectificación pendiente") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", id)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", id, nombre, id == 3, id == 2);
            return 0;
        });
        await EjercicioAsync(9001, 2026);

        var t = await new RepositorioTercerosAccess(Bd, _reloj).GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Inquilina Sintética SL", Nif = "B87654323", Direccion = "Calle Mayor 1", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724" }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        _idCliente = (await Roles.AsegurarClienteAsync(t.Valor.IdTercero)).Valor;
        var cuenta = (await Cuentas.ResolverAsync(_ctx, "4300001")).Valor;
        Assert.True((await Roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, _idCliente, "T01", cuenta.IdIdentidadContable)).EsCorrecto);
    }

    /// <summary>Programada mensual de alquiler (1.000 + IVA 21 %) desde el 1 de enero, emisión el 31 (último día del mes).</summary>
    private async Task<FacturaProgramada> ProgramadaAsync(ServicioProgramadas servicio, AlGenerar alGenerar = AlGenerar.Borrador, int? repeticiones = null)
    {
        var p = (await servicio.NuevaAsync(_ctx)).Valor;
        p.FechaInicio = new DateTime(2026, 1, 1);
        p.DiaEmision = 31;
        p.NumeroRepeticiones = repeticiones;
        p.AlGenerar = alGenerar;
        p.Plantilla.IdCliente = _idCliente;
        p.Plantilla.Descripcion = "Alquiler mensual del local %FECHAINICIO% - %FECHAFIN%";
        p.Plantilla.FechaInicioValidez = new DateTime(2026, 1, 1);
        p.Plantilla.FechaFinValidez = new DateTime(2026, 1, 31);
        var l = new LineaFacturaVenta { Nombre = "Renta", PrecioUnitario = 1000m, CuentaContable = "7520001" };
        l.Recalcular();
        p.Plantilla.AnadirLinea(l);
        var r = await servicio.GuardarAsync(p, _actor);
        Assert.True(r.Guardada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        return r.Programada!;
    }

    [Fact]
    public async Task GuardarYLeerConservaPlantillaYProgramacion()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio, AlGenerar.Validar, repeticiones: 12);
        var leida = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(Periodicidad.Mensual, leida.Periodicidad);
        Assert.Equal((byte)31, leida.DiaEmision);
        Assert.Equal(12, leida.NumeroRepeticiones);
        Assert.Equal(AlGenerar.Validar, leida.AlGenerar);
        Assert.Equal(new DateTime(2026, 1, 31), leida.ProximaFechaEmision);
        Assert.Equal(_idCliente, leida.Plantilla.IdCliente);
        Assert.Single(leida.Plantilla.Lineas);
        Assert.Equal(1210m, leida.Plantilla.Totales.ImporteTotal.Valor);
        Assert.Contains(leida.LineasHistorial, h => h.Contains("Programada creada"));

        leida.Periodicidad = Periodicidad.Cuatrimestral;
        var cambio = await servicio.GuardarAsync(leida, _actor);
        Assert.True(cambio.Guardada, string.Join(" | ", cambio.Incidencias.Select(i => i.Codigo + ": " + i.Mensaje)));
        Assert.Equal(Periodicidad.Cuatrimestral, (await servicio.ObtenerAsync(p.IdFacturaProgramada))!.Periodicidad);
        // La versión leída ya no vale: otro guardado con ella es un conflicto.
        Assert.False((await servicio.GuardarAsync(leida, _actor)).Guardada);
    }

    [Fact]
    public async Task ActivaIncompletaNoSeGuardaPeroPausadaSi()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = (await servicio.NuevaAsync(_ctx)).Valor;
        var r = await servicio.GuardarAsync(p, _actor);
        Assert.False(r.Guardada);
        Assert.Contains(r.Incidencias, i => i.Codigo == "Facturas.SinCliente");
        p.Activa = false;
        Assert.True((await servicio.GuardarAsync(p, _actor)).Guardada);
    }

    [Fact]
    public async Task GenerarCreaUnaFacturaPorVencimientoAvanzaYNoDuplica()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);

        // Hoy es 10/03/2026: vencen el 31/01 y el 28/02 (31 = último día del mes).
        var pendientes = await servicio.PendientesAsync("T01", _reloj.Ahora.Date);
        Assert.Equal([new DateTime(2026, 1, 31), new DateTime(2026, 2, 28)], Assert.Single(pendientes).Vencimientos);
        // Completa y con su ejercicio abierto: el diálogo de generar no le pone ningún problema.
        Assert.True(pendientes[0].Generable, pendientes[0].Problema);

        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal(2, r.Valor.Facturas.Count);

        var facturas = await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdFactura, FechaProgramadaOrigen, IdLoteFacturaProgramada FROM Facturas WHERE IdFacturaProgramada = ? ORDER BY FechaProgramadaOrigen",
            f => (Id: f.Entero("IdFactura"), Origen: f.Fecha("FechaProgramadaOrigen"), Lote: f.Entero("IdLoteFacturaProgramada")), p.IdFacturaProgramada));
        Assert.Equal([new DateTime(2026, 1, 31), new DateTime(2026, 2, 28)], facturas.Select(f => f.Origen));
        Assert.All(facturas, f => Assert.Equal(r.Valor.IdLote, f.Lote));

        var facturas2 = Facturas();
        var febrero = (await facturas2.ObtenerAsync(facturas[1].Id))!;
        Assert.Equal(EstadoFactura.Borrador, febrero.Estado);
        Assert.Null(febrero.NumeroFactura);
        Assert.Equal(p.IdFacturaProgramada, febrero.IdFacturaProgramada);
        Assert.Equal(new DateTime(2026, 3, 10), febrero.FechaFactura); // vencida: se expide hoy
        Assert.Equal(new DateTime(2026, 2, 1), febrero.FechaInicioValidez);
        Assert.Equal(new DateTime(2026, 2, 28), febrero.FechaFinValidez);
        Assert.Equal(1210m, febrero.Totales.ImporteTotal.Valor);
        Assert.Equal("Alquiler mensual del local 01/02/2026 - 28/02/2026", febrero.Descripcion);
        Invariantes.Factura(febrero);

        var avanzada = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(2, avanzada.FacturasGeneradas);
        Assert.Equal(new DateTime(2026, 3, 31), avanzada.ProximaFechaEmision);
        Assert.Equal("COMPLETADO", await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT Estado FROM LotesFacturasProgramadas WHERE IdLoteFacturaProgramada = ?", r.Valor.IdLote)));

        // Repetir el lote no crea nada: no le queda ningún vencimiento hasta hoy.
        var otra = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.Empty(otra.Valor.Facturas);
        Assert.Single(otra.Valor.Incidencias);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Facturas WHERE IdFacturaProgramada = ?", p.IdFacturaProgramada));
        Assert.Empty(await servicio.PendientesAsync("T01", _reloj.Ahora.Date));
    }

    [Fact]
    public async Task EliminarElBorradorHaceRetrocederSuProgramadaYSePuedeVolverAGenerar()
    {
        // facturacion/programadas 2027-01-01 10:42. Hoy es 10/03/2026: se generan el 31/01 y el 28/02.
        await PrepararAsync();
        var servicio = Servicio();
        var facturas = Facturas();
        var p = await ProgramadaAsync(servicio);
        var lote = (await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor)).Valor;
        Assert.Equal(2, lote.Facturas.Count);

        async Task<GeneracionDeshecha> EliminarAsync(int id)
        {
            var r = await facturas.EliminarBorradorAsync(id, (await facturas.ObtenerAsync(id))!.Version, _actor);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            Assert.Null(await facturas.ObtenerAsync(id));
            return Assert.IsType<GeneracionDeshecha>(r.Valor.Programada);
        }

        // La última (febrero): retrocede un vencimiento, con su periodo y anotado.
        Assert.True((await EliminarAsync(lote.Facturas[1].IdFactura)).Retrocede);
        var leida = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(1, leida.FacturasGeneradas);
        Assert.Equal(new DateTime(2026, 2, 28), leida.ProximaFechaEmision);
        Assert.Equal((new DateTime(2026, 2, 1), new DateTime(2026, 2, 28)), leida.PeriodoProximo);
        Assert.Contains(leida.LineasHistorial, h => h.Contains("Se deshace la generación del vencimiento del 28/02/2026"));

        // Se vuelve a generar el mismo vencimiento, con su periodo.
        var otra = (await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor)).Valor;
        Assert.True(otra.SinIncidencias, string.Join(" | ", otra.Incidencias));
        var febrero = Assert.Single(otra.Facturas);
        Assert.Equal(new DateTime(2026, 2, 28), febrero.Vencimiento);
        Assert.Equal(new DateTime(2026, 2, 1), (await facturas.ObtenerAsync(febrero.IdFactura))!.FechaInicioValidez);

        // La de enero no es la última: se elimina sin que la programada retroceda (repetiría febrero).
        var enero = await EliminarAsync(lote.Facturas[0].IdFactura);
        Assert.False(enero.Retrocede);
        Assert.Contains("no retrocede", enero.Texto);
        leida = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(2, leida.FacturasGeneradas);
        Assert.Equal(new DateTime(2026, 3, 31), leida.ProximaFechaEmision);
        Assert.Contains(leida.LineasHistorial, h => h.Contains("no retrocede"));
    }

    [Fact]
    public async Task EliminarTodosLosBorradoresDejaLaProgramadaComoAntesDeGenerar()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var facturas = Facturas();
        // Con dos repeticiones la programada queda finalizada al generarlas y vuelve a tener sus vencimientos al eliminarlas.
        var p = await ProgramadaAsync(servicio, repeticiones: 2);
        var lote = (await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor)).Valor;
        Assert.True((await servicio.ObtenerAsync(p.IdFacturaProgramada))!.Finalizada);
        foreach (var g in lote.Facturas.Reverse())
            Assert.True((await facturas.EliminarBorradorAsync(g.IdFactura, (await facturas.ObtenerAsync(g.IdFactura))!.Version, _actor)).Valor.Programada!.Retrocede);
        var leida = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(0, leida.FacturasGeneradas);
        Assert.False(leida.Finalizada);
        Assert.Equal(new DateTime(2026, 1, 31), leida.ProximaFechaEmision);
    }

    [Fact]
    public async Task GenerarSeleccionadasEmiteLoVencidoOElProximoYAvisaDeLosLejanos()
    {
        // facturacion/programadas 2026-12-03 19:35: sin diálogo; de cada programada, lo vencido hasta hoy o, si no tiene nada vencido,
        // su próximo vencimiento aunque sea futuro; aviso si alguno vence a más de 15 días de hoy (10/03/2026 → después del 25/03).
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);

        // Con vencidos (31/01 y 28/02), solo esos: el 31/03 no se adelanta y no hay aviso.
        Assert.Empty(await servicio.VencimientosLejanosAsync([p.IdFacturaProgramada]));
        var r = await servicio.GenerarSeleccionadasAsync(_ctx, [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal([new DateTime(2026, 1, 31), new DateTime(2026, 2, 28)], r.Valor.Facturas.Select(f => f.Vencimiento));

        // Sin nada vencido, el próximo (31/03, a 21 días): se avisa y se emite solo ese, con la fecha de hoy.
        var lejanos = Assert.Single(await servicio.VencimientosLejanosAsync([p.IdFacturaProgramada]));
        Assert.Equal([new DateTime(2026, 3, 31)], lejanos.Vencimientos);
        r = await servicio.GenerarSeleccionadasAsync(_ctx, [p.IdFacturaProgramada], _actor);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        var marzo = Assert.Single(r.Valor.Facturas);
        Assert.Equal(new DateTime(2026, 3, 31), marzo.Vencimiento);
        var factura = (await Facturas().ObtenerAsync(marzo.IdFactura))!;
        Assert.Equal(new DateTime(2026, 3, 10), factura.FechaFactura);
        Assert.Equal(new DateTime(2026, 3, 1), factura.FechaInicioValidez);
        Invariantes.Factura(factura);
        Assert.Equal(3, (await servicio.ObtenerAsync(p.IdFacturaProgramada))!.FacturasGeneradas);
    }

    [Fact]
    public async Task UnVencimientoAQuinceDiasONoAvisa()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        // Vencimiento el 25/03/2026, justo a 15 días de hoy (10/03): no avisa; el siguiente, 25/04, sí.
        p.FechaInicio = new DateTime(2026, 3, 25);
        p.DiaEmision = 25;
        var g = await servicio.GuardarAsync(p, _actor);
        Assert.True(g.Guardada, string.Join(" | ", g.Incidencias.Select(i => i.Mensaje)));
        Assert.Empty(await servicio.VencimientosLejanosAsync([p.IdFacturaProgramada]));
        Assert.Single((await servicio.GenerarSeleccionadasAsync(_ctx, [p.IdFacturaProgramada], _actor)).Valor.Facturas);
        Assert.Equal([new DateTime(2026, 4, 25)], Assert.Single(await servicio.VencimientosLejanosAsync([p.IdFacturaProgramada])).Vencimientos);
    }

    [Fact]
    public async Task GenerarPorAdelantadoExpideConLaFechaDeHoy()
    {
        // facturacion/programadas 2026-12-03 09:19: la factura se expide siempre hoy, también la de un vencimiento futuro.
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);

        var r = await servicio.GenerarAsync(_ctx, new DateTime(2026, 3, 31), [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal(3, r.Valor.Facturas.Count);
        var fechas = await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT FechaProgramadaOrigen, FechaFactura, FechaFinValidez FROM Facturas WHERE IdFacturaProgramada = ? ORDER BY FechaProgramadaOrigen",
            f => (Origen: f.Fecha("FechaProgramadaOrigen"), Fecha: f.Fecha("FechaFactura"), Fin: f.Fecha("FechaFinValidez")), p.IdFacturaProgramada));
        Assert.Equal(new DateTime(2026, 3, 31), fechas[2].Origen);
        Assert.Equal(new DateTime(2026, 3, 31), fechas[2].Fin); // el periodo sigue siendo el del vencimiento
        Assert.All(fechas, f => Assert.Equal(new DateTime(2026, 3, 10), f.Fecha));
    }

    [Fact]
    public async Task CambiarLaProximaEmisionLaGuardaAnotadaYNoDejaIrAntesDeLaUltimaGenerada()
    {
        // facturacion/programadas 2026-12-26 10:50: la próxima y las siguientes pasan al nuevo día; el periodo no cambia.
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        var lote = await servicio.GenerarAsync(_ctx, new DateTime(2026, 3, 31), [p.IdFacturaProgramada], _actor);
        Assert.Equal(3, lote.Valor.Facturas.Count);
        p = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(new DateTime(2026, 4, 30), p.ProximaCalculada);

        var rechazada = await servicio.CambiarProximaEmisionAsync(p.IdFacturaProgramada, new DateTime(2026, 3, 31), p.Version, _actor);
        Assert.False(rechazada.Guardada);
        Assert.Contains("31/03/2026", rechazada.Incidencias[0].Mensaje);

        var r = await servicio.CambiarProximaEmisionAsync(p.IdFacturaProgramada, new DateTime(2026, 4, 15), p.Version, _actor);
        Assert.True(r.Guardada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        var leida = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal([new DateTime(2026, 4, 15), new DateTime(2026, 5, 15)], leida.ProximasEmisiones(2));
        Assert.Equal((new DateTime(2026, 4, 1), new DateTime(2026, 4, 30)), leida.PeriodoProximo);
        Assert.Contains("Próxima emisión cambiada del 30/04/2026 al 15/04/2026", leida.Historial);

        var conflicto = await servicio.CambiarProximaEmisionAsync(p.IdFacturaProgramada, new DateTime(2026, 4, 1), p.Version, _actor);
        Assert.False(conflicto.Guardada);

        var siguiente = await servicio.GenerarAsync(_ctx, new DateTime(2026, 4, 15), [p.IdFacturaProgramada], _actor);
        Assert.True(siguiente.Valor.SinIncidencias, string.Join(" | ", siguiente.Valor.Incidencias));
        Assert.Equal(new DateTime(2026, 4, 15), Assert.Single(siguiente.Valor.Facturas).Vencimiento);
    }

    [Fact]
    public async Task ElActivoDeLasLineasSeGuardaYPasaALasFacturasGeneradas()
    {
        // activos 2026-11-17 20:35: la línea de la programada guarda su activo y las facturas generadas lo copian.
        await PrepararAsync();
        var tipo = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MIN(IdTipoActivo) FROM TiposActivo")));
        var idActivo = await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
                "ValorContable, EstadoCalculo, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", tipo, "LOCAL1", "Local sintético", new DateTime(2026, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, false, 0);
            return await s.UltimoIdAsync();
        });
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        p.Plantilla.Lineas[0].IdActivo = idActivo;
        Assert.True((await servicio.GuardarAsync(p, _actor)).Guardada);
        Assert.Equal(idActivo, (await servicio.ObtenerAsync(p.IdFacturaProgramada))!.Plantilla.Lineas[0].IdActivo);
        Assert.Equal(idActivo, (await servicio.ListarAsync("T01")).Single(x => x.IdFacturaProgramada == p.IdFacturaProgramada).Plantilla.Lineas[0].IdActivo);

        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.NotEmpty(r.Valor.Facturas);
        foreach (var f in r.Valor.Facturas)
            Assert.Equal(idActivo, (await Facturas().ObtenerAsync(f.IdFactura))!.Lineas.Single().IdActivo);
        Assert.Equal(r.Valor.Facturas.Count, await Contar("SELECT COUNT(*) FROM LineasFactura WHERE IdActivo = ?", idActivo));
    }

    [Fact]
    public async Task LaDescripcionAbreviadaPasaALaFacturaGeneradaConSuPeriodo()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        p.Plantilla.DescripcionAbreviada = "  Período: %FECHAINICIO% - %FECHAFIN%  ";
        Assert.True((await servicio.GuardarAsync(p, _actor)).Guardada);
        var leida = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal("Período: %FECHAINICIO% - %FECHAFIN%", leida.Plantilla.DescripcionAbreviada);

        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var abreviadas = await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT DescripcionAbreviada FROM Facturas WHERE IdFacturaProgramada = ? ORDER BY FechaProgramadaOrigen", f => f.Texto("DescripcionAbreviada"), p.IdFacturaProgramada));
        Assert.Equal(["Período: 01/01/2026 - 31/01/2026", "Período: 01/02/2026 - 28/02/2026"], abreviadas);

        // «Programar…» desde una de ellas la copia tal cual.
        var desde = await servicio.DesdeFacturaAsync(r.Valor.Facturas[0].IdFactura, _ctx);
        Assert.Equal("Período: 01/01/2026 - 31/01/2026", desde.Valor.Plantilla.DescripcionAbreviada);
    }

    [Fact]
    public async Task UnaActivaQueDejaDeEstarCompletaSaleEnPendientesConSuProblema()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        // Se queda sin líneas por fuera del editor (p. ej., datos traídos del ERP): sigue activa y vencida.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM LineasFacturasProgramadas WHERE IdFacturaProgramada = ?", p.IdFacturaProgramada));

        var pendiente = Assert.Single(await servicio.PendientesAsync("T01", _reloj.Ahora.Date));
        Assert.Equal(p.IdFacturaProgramada, pendiente.Programada.IdFacturaProgramada);
        Assert.NotNull(pendiente.Problema);
        Assert.False(pendiente.Generable);
    }

    [Fact]
    public async Task GenerarValidandoNumeraContabilizaYRespetaLasRepeticiones()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio, AlGenerar.Validar, repeticiones: 1);
        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        var generada = Assert.Single(r.Valor.Facturas);
        Assert.True(generada.Validada);
        var f = (await Facturas().ObtenerAsync(generada.IdFactura))!;
        Assert.Equal("F20260001", f.NumeroFactura);
        Assert.Equal(EstadoFactura.Validada, f.Estado);
        Assert.NotNull(f.IdAsientoContable);
        Assert.True((await servicio.ObtenerAsync(p.IdFacturaProgramada))!.Finalizada);
        await Invariantes.EnBaseDeDatosAsync(Bd, Facturas());
    }

    [Fact]
    public async Task DosLotesALaVezNoDuplicanFacturas()
    {
        await PrepararAsync();
        var p = await ProgramadaAsync(Servicio());
        var resultados = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() => Servicio().GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor))));
        Assert.All(resultados, r => Assert.True(r.EsCorrecto));
        Assert.Equal(2, resultados.Sum(r => r.Valor.Facturas.Count));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Facturas WHERE IdFacturaProgramada = ?", p.IdFacturaProgramada));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM (SELECT DISTINCT FechaProgramadaOrigen FROM Facturas WHERE IdFacturaProgramada = ?)", p.IdFacturaProgramada));
        Assert.Equal(2, (await Servicio().ObtenerAsync(p.IdFacturaProgramada))!.FacturasGeneradas);
    }

    [Fact]
    public async Task ConElEjercicioAnteriorActivoVanAlTreintaYUnoDeDiciembreYConElDeHoyAHoy()
    {
        // facturacion/programadas 2026-12-03 13:51: manda el ejercicio de trabajo. Caso 3: E anterior al año de hoy → 31/12/E en su serie;
        // caso 1: E = año de hoy → hoy.
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        _reloj.Ahora = new DateTime(2027, 1, 5, 9, 0, 0);
        var ctx2027 = new ContextoSociedadEjercicio("T01", 9002, 2027);

        // Con 2026 activo, aunque hoy sea 2027: a 2026 y su serie, con fecha 31/12/2026.
        var r = await servicio.GenerarAsync(_ctx, new DateTime(2026, 2, 28), [p.IdFacturaProgramada], _actor);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal(2, r.Valor.Facturas.Count);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Facturas AS f INNER JOIN SeriesFacturacion AS s ON f.IdSerie = s.IdSerie " +
            "WHERE f.IdFacturaProgramada = ? AND f.IdSociedadEjercicio = 9001 AND s.Prefijo = 'F2026' AND f.FechaFactura = ?", p.IdFacturaProgramada, new DateTime(2026, 12, 31)));

        // Con 2027 activo y sin crearlo todavía, el diálogo ya lo dice.
        var pendiente = Assert.Single(await servicio.PendientesAsync("T01", new DateTime(2026, 12, 31), 2027));
        Assert.Contains("no tiene el ejercicio 2027", pendiente.Problema);

        await EjercicioAsync(9002, 2027);
        r = await Servicio().GenerarAsync(ctx2027, new DateTime(2026, 12, 31), [p.IdFacturaProgramada], _actor);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal(10, r.Valor.Facturas.Count);
        Assert.Equal(10, await Contar("SELECT COUNT(*) FROM Facturas AS f INNER JOIN SeriesFacturacion AS s ON f.IdSerie = s.IdSerie " +
            "WHERE f.IdFacturaProgramada = ? AND f.IdSociedadEjercicio = 9002 AND s.Prefijo = 'F2027' AND f.FechaFactura = ?", p.IdFacturaProgramada, new DateTime(2027, 1, 5)));
    }

    [Fact]
    public async Task ConElEjercicioSiguienteActivoVanAlPrimeroDeEneroEnSuSerie()
    {
        // facturacion/programadas 2026-12-03 13:51, caso 2: el 10/03/2026 con 2027 activo, la factura es de 2027 (su serie) con la primera
        // fecha posible: 01/01/2027 o la de la última de la serie.
        await PrepararAsync();
        await EjercicioAsync(9002, 2027);
        var ctx2027 = new ContextoSociedadEjercicio("T01", 9002, 2027);
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio, AlGenerar.Validar);

        Assert.True(Assert.Single(await servicio.PendientesAsync("T01", _reloj.Ahora.Date, 2027)).Generable);
        var r = await servicio.GenerarAsync(ctx2027, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal(2, r.Valor.Facturas.Count);
        Assert.All(r.Valor.Facturas, f => Assert.True(f.Validada));
        var facturas = await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT NumeroFactura, FechaFactura, IdSociedadEjercicio FROM Facturas WHERE IdFacturaProgramada = ? ORDER BY NumeroFactura",
            f => (Numero: f.Texto("NumeroFactura"), Fecha: f.Fecha("FechaFactura"), Ejercicio: f.Entero("IdSociedadEjercicio")), p.IdFacturaProgramada));
        Assert.Equal(["F20270001", "F20270002"], facturas.Select(f => f.Numero));
        Assert.All(facturas, f => Assert.Equal(new DateTime(2027, 1, 1), f.Fecha));
        Assert.All(facturas, f => Assert.Equal(9002, f.Ejercicio));
    }

    [Fact]
    public async Task UnBorradorDeOtroEjercicioSeValidaEnElDeTrabajoConAviso()
    {
        // facturacion/factura-venta 2026-12-03 13:51: el borrador de 2026 validado con 2027 activo pasa a 2027 y a su serie, con aviso.
        await PrepararAsync();
        await EjercicioAsync(9002, 2027);
        var ctx2027 = new ContextoSociedadEjercicio("T01", 9002, 2027);
        var facturas = Facturas();
        var b = (await facturas.NuevoBorradorAsync(_ctx)).Valor;
        b.IdCliente = _idCliente;
        b.Descripcion = "Alquiler del local";
        b.FechaFactura = new DateTime(2026, 3, 10);
        var l = new LineaFacturaVenta { Nombre = "Renta", PrecioUnitario = 1000m, CuentaContable = "7520001" };
        l.Recalcular();
        b.AnadirLinea(l);
        b = (await facturas.GuardarBorradorAsync(b, _actor)).Valor;

        var sinAceptar = await facturas.ValidarAsync(b.IdFactura, b.Version, _actor, trabajo: ctx2027);
        Assert.False(sinAceptar.Validada);
        var aviso = Assert.Single(sinAceptar.Incidencias);
        Assert.Equal("Facturas.CambiaDeEjercicio", aviso.Codigo);
        Assert.True(aviso.EsAviso);
        Assert.Equal(9001, (await facturas.ObtenerAsync(b.IdFactura))!.IdSociedadEjercicio);

        var v = await facturas.ValidarAsync(b.IdFactura, b.Version, _actor, aceptarAvisos: true, trabajo: ctx2027);
        Assert.True(v.Validada && v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)) + string.Join(" ", (v.ErrorContabilizacion ?? []).Select(e => e.Mensaje)));
        Assert.Equal(9002, v.Factura!.IdSociedadEjercicio);
        Assert.Equal("F20270001", v.Factura.NumeroFactura);
        Assert.Equal(new DateTime(2027, 1, 1), v.Factura.FechaFactura);
        Assert.Contains(v.Factura.LineasHistorial, h => h.Contains("Pasa del ejercicio 2026 al 2027"));
        Assert.Equal(new DateTime(2027, 1, 1), (DateTime)await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT FechaContable FROM Asientos WHERE IdAsiento = ?", v.Factura.IdAsientoContable)));
    }

    [Fact]
    public async Task ConVeriFactuSoloSeEmiteEnElEjercicioDelAnioDeHoy()
    {
        // facturacion/verifactu 2026-12-03 13:51: con VeriFactu la fecha es siempre la de hoy y no se valida ni genera en otro ejercicio.
        await PrepararAsync();
        await EjercicioAsync(9002, 2027);
        await Bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, VeriFactuActivo) VALUES (?, ?)", (byte)1, true);
            await s.EjecutarAsync("UPDATE Configuracion SET VeriFactuActivo = ?", true);
            return 0;
        });
        var ctx2027 = new ContextoSociedadEjercicio("T01", 9002, 2027);
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        var pendiente = Assert.Single(await servicio.PendientesAsync("T01", _reloj.Ahora.Date, 2027));
        Assert.Contains("Cambia al ejercicio 2026", pendiente.Problema);
        var r = await servicio.GenerarAsync(ctx2027, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.Empty(r.Valor.Facturas);
        Assert.Contains(r.Valor.Incidencias, i => i.Contains("Con VeriFactu activado"));

        var facturas = Facturas();
        var b = (await facturas.NuevoBorradorAsync(ctx2027)).Valor;
        b.IdCliente = _idCliente;
        b.Descripcion = "Alquiler del local";
        var l = new LineaFacturaVenta { Nombre = "Renta", PrecioUnitario = 1000m, CuentaContable = "7520001" };
        l.Recalcular();
        b.AnadirLinea(l);
        b = (await facturas.GuardarBorradorAsync(b, _actor)).Valor;
        var v = await facturas.ValidarAsync(b.IdFactura, b.Version, _actor, aceptarAvisos: true, trabajo: ctx2027);
        Assert.False(v.Validada);
        Assert.Contains(v.Incidencias, i => i.Codigo == "Facturas.VeriFactuOtroEjercicio" && i.Mensaje.Contains("Cambia al ejercicio 2026"));
        Assert.DoesNotContain(v.Incidencias, i => i.Codigo == "Facturas.FechaFueraDeEjercicio");
    }

    [Fact]
    public async Task PausadaNoGeneraDuplicarQuedaPausadaYEliminarConFacturasNo()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio);
        var pausa = await servicio.CambiarActivaAsync(p.IdFacturaProgramada, false, p.Version, _actor);
        Assert.True(pausa.Guardada);
        Assert.Equal("Pausada", pausa.Programada!.TextoEstado);
        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.Empty(r.Valor.Facturas);
        Assert.Contains(r.Valor.Incidencias, i => i.Contains("pausada"));

        var reanudada = await servicio.CambiarActivaAsync(p.IdFacturaProgramada, true, pausa.Programada.Version, _actor);
        Assert.True(reanudada.Guardada);
        Assert.Equal(2, (await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor)).Valor.Facturas.Count);

        var d = await servicio.DuplicarAsync(p.IdFacturaProgramada, _actor);
        Assert.True(d.Guardada, string.Join(" | ", d.Incidencias.Select(i => i.Mensaje)));
        Assert.False(d.Programada!.Activa);
        Assert.Equal(0, d.Programada.FacturasGeneradas);
        Assert.Single(d.Programada.LineasHistorial);
        Assert.Single(d.Programada.Plantilla.Lineas);

        var actual = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        var e = await servicio.EliminarAsync(p.IdFacturaProgramada, actual.Version);
        Assert.False(e.EsCorrecto);
        Assert.Equal("Programadas.ConFacturas", e.Error!.Codigo);
        Assert.True((await servicio.EliminarAsync(d.Programada.IdFacturaProgramada, d.Programada.Version)).EsCorrecto);
        Assert.Null(await servicio.ObtenerAsync(d.Programada.IdFacturaProgramada));
    }

    [Fact]
    public async Task ProgramarDesdeUnaFacturaCopiaSuContenido()
    {
        await PrepararAsync();
        var facturas = Facturas();
        var b = (await facturas.NuevoBorradorAsync(_ctx)).Valor;
        b.IdCliente = _idCliente;
        b.Descripcion = "Mantenimiento";
        b.TipoRetencion = 19m;
        var l = new LineaFacturaVenta { Nombre = "Cuota", PrecioUnitario = 50m, CuentaContable = "7520001", Fecha = new DateTime(2026, 3, 1) };
        l.Recalcular();
        b.AnadirLinea(l);
        var guardado = (await facturas.GuardarBorradorAsync(b, _actor)).Valor;
        var p = await Servicio().DesdeFacturaAsync(guardado.IdFactura, _ctx);
        Assert.True(p.EsCorrecto);
        Assert.True(p.Valor.EsNueva);
        Assert.Equal(_idCliente, p.Valor.Plantilla.IdCliente);
        Assert.Equal(19m, p.Valor.Plantilla.TipoRetencion);
        Assert.Null(Assert.Single(p.Valor.Plantilla.Lineas).Fecha);
        Assert.True((await Servicio().GuardarAsync(p.Valor, _actor)).Guardada);
    }

    /// <summary>
    /// Ajustes de una factura que el banco cobró por más (norma43/remesas 2026-11-16 12:08): la factura de diferencia, validada, con el
    /// mismo cliente e IVA, y la programada al importe cobrado.
    /// </summary>
    [Fact]
    public async Task CobradaPorMasEmiteLaDiferenciaYActualizaLaProgramada()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio, AlGenerar.Validar);
        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var idFactura = r.Valor.Facturas[0].IdFactura;
        var ajustes = new AjustesCobroFacturas(Facturas(), servicio);

        // 1.210 € de factura; el banco cobró 1.234,20 (con el IPC del 2 %): diferencia de 24,20 = 20,00 + 21 %.
        var plan = (await ajustes.PlanAsync(idFactura, 1234.20m))!;
        Assert.True(plan.CobraMas);
        Assert.True(plan.PuedeDiferencia, plan.MotivoSinDiferencia);
        Assert.True(plan.PuedeProgramada, plan.MotivoSinProgramada);
        Assert.Equal((20m, 24.20m), (plan.TotalesDiferencia!.BaseImponible.Valor, plan.TotalesDiferencia.ImporteTotal.Valor));

        var d = await ajustes.EmitirDiferenciaAsync(idFactura, 1234.20m, _ctx, _actor);
        Assert.True(d.EsCorrecto, d.Error?.ToString());
        Assert.NotNull(d.Valor.NumeroFactura);
        Assert.Equal((EstadoFactura.Validada, 24.20m, _idCliente), (d.Valor.Estado, d.Valor.Totales.ImporteTotal.Valor, d.Valor.IdCliente!.Value));
        Assert.Equal(21m, Assert.Single(d.Valor.Lineas).TipoIva);

        var a = await ajustes.ActualizarProgramadaAsync(idFactura, 1234.20m, _actor);
        Assert.True(a.EsCorrecto, a.Error?.ToString());
        Assert.Equal(1234.20m, (await servicio.ObtenerAsync(p.IdFacturaProgramada))!.Plantilla.Totales.ImporteTotal.Valor);

        // Cobrada por menos no hay factura de diferencia.
        Assert.False((await ajustes.PlanAsync(idFactura, 1200m))!.PuedeDiferencia);
    }

    /// <summary>Asumir lo que el banco cobró de menos (propietario 2026-11-16 13:02): rectificativa completa y factura nueva por lo cobrado.</summary>
    [Fact]
    public async Task CobradaPorMenosSeAnulaConRectificativaYSeEmiteOtraPorLoCobrado()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
            9001, "Rectificativas 2026", 1, 99999, "R2026", true, false));
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio, AlGenerar.Validar);
        var r = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        var idFactura = r.Valor.Facturas[0].IdFactura;
        var ajustes = new AjustesCobroFacturas(Facturas(), servicio);

        // 1.210 € de factura; el banco cobró 1.185,80 (la renta de antes): 980,00 + 21 %.
        var plan = (await ajustes.PlanAsync(idFactura, 1185.80m))!;
        Assert.True(plan.PuedeSustituir, plan.MotivoSinSustitucion);
        var s = await ajustes.SustituirAsync(idFactura, 1185.80m, _ctx, _actor);
        Assert.True(s.EsCorrecto, s.Error?.ToString());
        Assert.Equal((-1210m, EstadoFactura.Validada), (s.Valor.Rectificativa.Totales.ImporteTotal.Valor, s.Valor.Rectificativa.Estado));
        Assert.Equal((1185.80m, EstadoFactura.Validada, 980m), (s.Valor.Nueva.Totales.ImporteTotal.Valor, s.Valor.Nueva.Estado, s.Valor.Nueva.Totales.BaseImponible.Valor));
        Assert.Equal(EstadoFactura.Rectificada, (await Facturas().ObtenerAsync(idFactura))!.Estado);
        // Ya rectificada, no se vuelve a sustituir.
        Assert.False((await ajustes.PlanAsync(idFactura, 1185.80m))!.PuedeSustituir);
    }

    [Fact]
    public void LaBaseDeLaDiferenciaSeCalculaHaciaAtrasConIvaYRetencion()
    {
        var conRetencion = AjustesCobroFacturas.LineaPorTotal(new LineaFacturaVenta { TipoIva = 21m }, 100m, 19m)!;
        Assert.Equal(98.04m, conRetencion.BaseImponible.Valor);
        Assert.Equal(100m, CalculoFactura.Totales([conRetencion], 19m).ImporteTotal.Valor);
        Assert.Equal(55.5m, AjustesCobroFacturas.LineaPorTotal(new LineaFacturaVenta { TipoIva = 0m }, 55.5m, 0m)!.BaseImponible.Valor);
        // Con el 21 % no se llega a 10,00 (8,26 da 9,99 y 8,27 da 10,01): se queda a un céntimo, por arriba.
        var aproximada = AjustesCobroFacturas.LineaPorTotal(new LineaFacturaVenta { TipoIva = 21m }, 10m, 0m)!;
        Assert.Equal(10.01m, CalculoFactura.Totales([aproximada], 0m).ImporteTotal.Valor);
        Assert.Null(AjustesCobroFacturas.LineaPorTotal(new LineaFacturaVenta { TipoIva = 21m }, 0m, 0m));
    }
}
