using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Contexto;

namespace ProConta.Facturacion.Tests;

/// <summary>«Eliminar factura…», «Deshacer última facturación…» y borradores sin ejercicio (propietario 2027-01-01 10:42 y 10:47).</summary>
public sealed partial class ProgramadasAccessTests
{
    private Task SerieRectificativaAsync(int hasta = 99999) => Bd.EjecutarAsync(s => s.EjecutarAsync(
        "INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
        9001, "Rectificativas 2026", 1, hasta, "R2026", true, false));

    private async Task<FacturaVenta> BorradorAsync(ServicioFacturas facturas, string descripcion = "Alquiler del local")
    {
        var b = (await facturas.NuevoBorradorAsync(_ctx)).Valor;
        b.IdCliente = _idCliente;
        b.Descripcion = descripcion;
        b.FechaFactura = new DateTime(2026, 3, 10);
        var l = new LineaFacturaVenta { Nombre = "Renta", PrecioUnitario = 1000m, CuentaContable = "7520001" };
        l.Recalcular();
        b.AnadirLinea(l);
        var r = await facturas.GuardarBorradorAsync(b, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    private async Task<FacturaVenta> ValidadaAsync(ServicioFacturas facturas, FacturaVenta? borrador = null)
    {
        var b = borrador ?? await BorradorAsync(facturas);
        var v = await facturas.ValidarAsync(b.IdFactura, b.Version, _actor, aceptarAvisos: true);
        Assert.True(v.Validada && v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)) + string.Join(" ", (v.ErrorContabilizacion ?? []).Select(e => e.Mensaje)));
        return v.Factura!;
    }

    private async Task<(ServicioProgramadas Servicio, FacturaProgramada Programada)> ProgramadaConDosValidadasAsync()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var p = await ProgramadaAsync(servicio, AlGenerar.Validar);
        var g = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        Assert.True(g.EsCorrecto && g.Valor.SinIncidencias, g.Error?.ToString());
        return (servicio, p);
    }

    private Task CerrarPrimerTrimestreAsync() => Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = ? WHERE IdSociedadEjercicio = 9001", (byte)2));

    [Fact]
    public async Task DeshacerLaUltimaValidadaLaEliminaConSuAsientoYLiberaElNumero()
    {
        var (servicio, p) = await ProgramadaConDosValidadasAsync();
        var facturas = Facturas();
        var x = Assert.Single(await facturas.ExaminarUltimasProgramadasAsync([p.IdFacturaProgramada]));
        Assert.Equal((DestinoFactura.Eliminar, "F20260002"), (x.Factura!.Destino, x.Factura.Factura.NumeroFactura));
        Assert.Empty(x.Factura.Enlaces);
        var f = x.Factura.Factura;

        var r = await facturas.EliminarValidadaAsync(f.IdFactura, f.Version, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.Programada!.Retrocede);
        Assert.Null(await facturas.ObtenerAsync(f.IdFactura));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos WHERE IdAsiento = ?", f.IdAsientoContable));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM IVARepercutido WHERE IdFactura = ?", f.IdFactura));
        await Invariantes.EnBaseDeDatosAsync(Bd, facturas);
        var tras = (await servicio.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal((1, new DateTime(2026, 2, 28)), (tras.FacturasGeneradas, tras.ProximaFechaEmision));

        // Generar otra vez da la misma factura, con el mismo número y el mismo periodo.
        var g = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
        var nueva = (await facturas.ObtenerAsync(Assert.Single(g.Valor.Facturas).IdFactura))!;
        Assert.Equal(("F20260002", f.FechaInicioValidez), (nueva.NumeroFactura, nueva.FechaInicioValidez));
        await Invariantes.EnBaseDeDatosAsync(Bd, facturas);
    }

    [Fact]
    public async Task VariasSeEliminanPorNumeroDescendenteAunqueElIdVayaAlReves()
    {
        await PrepararAsync();
        var facturas = Facturas();
        var a = await BorradorAsync(facturas);
        var b = await BorradorAsync(facturas);
        b = await ValidadaAsync(facturas, b);
        a = await ValidadaAsync(facturas, a);
        Assert.Equal(("F20260001", "F20260002"), (b.NumeroFactura, a.NumeroFactura));
        Assert.True(a.IdFactura < b.IdFactura);

        // La primera sola dejaría un hueco; las dos juntas, no.
        var sola = Assert.Single(await facturas.ExaminarEliminarAsync([b.IdFactura]));
        Assert.Equal(DestinoFactura.Rectificar, sola.Destino);
        Assert.Contains("F20260002", sola.Explicacion);
        var juntas = await facturas.ExaminarEliminarAsync([b.IdFactura, a.IdFactura]);
        Assert.Equal([a.IdFactura, b.IdFactura], juntas.Select(e => e.Factura.IdFactura));
        Assert.All(juntas, e => Assert.Equal(DestinoFactura.Eliminar, e.Destino));

        // Saltarse el orden no abre un hueco: el servicio lo vuelve a comprobar.
        Assert.Equal("Facturas.NoEliminable", (await facturas.EliminarValidadaAsync(b.IdFactura, b.Version, _actor)).Error!.Codigo);
        foreach (var e in juntas)
        {
            var r = await facturas.EliminarValidadaAsync(e.Factura.IdFactura, e.Factura.Version, _actor);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            await Invariantes.EnBaseDeDatosAsync(Bd, facturas);
        }
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Facturas"));
        Assert.Equal("F20260001", (await ValidadaAsync(facturas)).NumeroFactura);
    }

    [Fact]
    public async Task ConElTrimestreCerradoSeRectificaYLaProgramadaRetrocedeLasVecesQueHagaFalta()
    {
        var (servicio, p) = await ProgramadaConDosValidadasAsync();
        await SerieRectificativaAsync();
        await CerrarPrimerTrimestreAsync();
        var facturas = Facturas();
        for (var vez = 1; vez <= 2; vez++)
        {
            var e = Assert.Single(await facturas.ExaminarUltimasProgramadasAsync([p.IdFacturaProgramada])).Factura!;
            if (vez == 1)
            {
                Assert.Equal(DestinoFactura.Rectificar, e.Destino);
                Assert.Contains("trimestre cerrado", e.Explicacion);
                Assert.False((await facturas.EliminarValidadaAsync(e.Factura.IdFactura, e.Factura.Version, _actor)).EsCorrecto);
            }
            var r = await facturas.AnularConRectificativaAsync(e.Factura.IdFactura, "Facturada por error", null, _ctx, _actor);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
            Assert.Null(r.Valor.Aviso);
            Assert.Equal((EstadoFactura.Validada, $"R2026000{vez}"), (r.Valor.Rectificativa.Estado, r.Valor.Rectificativa.NumeroFactura));
            Assert.NotNull(r.Valor.Rectificativa.IdAsientoContable);
            Assert.Equal(-1210m, r.Valor.Rectificativa.Totales.ImporteTotal.Valor);
            Assert.Equal(EstadoFactura.Rectificada, (await facturas.ObtenerAsync(e.Factura.IdFactura))!.Estado);
            Assert.True(r.Valor.Programada!.Retrocede);
            Assert.Equal(new DateTime(2026, 2, 28), (await servicio.ObtenerAsync(p.IdFacturaProgramada))!.ProximaFechaEmision);
            await Invariantes.EnBaseDeDatosAsync(Bd, facturas);

            var g = await servicio.GenerarAsync(_ctx, _reloj.Ahora.Date, [p.IdFacturaProgramada], _actor);
            Assert.Equal(new DateTime(2026, 2, 1), (await facturas.ObtenerAsync(Assert.Single(g.Valor.Facturas).IdFactura))!.FechaInicioValidez);
        }
    }

    [Fact]
    public async Task UnaYaRectificadaSoloHaceRetrocederSuProgramada()
    {
        var (servicio, p) = await ProgramadaConDosValidadasAsync();
        await SerieRectificativaAsync();
        var facturas = Facturas();
        var f = Assert.Single(await facturas.ExaminarUltimasProgramadasAsync([p.IdFacturaProgramada])).Factura!.Factura;
        var borrador = (await facturas.CrearRectificativaAsync(f.IdFactura, "Error", _ctx, _actor)).Valor;
        Assert.Equal(DestinoFactura.Nada, Assert.Single(await facturas.ExaminarUltimasProgramadasAsync([p.IdFacturaProgramada])).Factura!.Destino);
        var rectificativa = await ValidadaAsync(facturas, borrador);
        Assert.Equal(DestinoFactura.SoloProgramada, Assert.Single(await facturas.ExaminarUltimasProgramadasAsync([p.IdFacturaProgramada])).Factura!.Destino);
        Assert.Equal(DestinoFactura.Nada, Assert.Single(await facturas.ExaminarEliminarAsync([f.IdFactura])).Destino);
        Assert.True((await facturas.DeshacerProgramadaDeRectificadaAsync(f.IdFactura, _actor)).Valor!.Retrocede);
        Assert.Equal(1, (await servicio.ObtenerAsync(p.IdFacturaProgramada))!.FacturasGeneradas);

        // Eliminar la rectificativa, la última de su serie, devuelve la original a Validada y avisa de que puede facturarse dos veces.
        var r = await facturas.EliminarValidadaAsync(rectificativa.IdFactura, rectificativa.Version, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("dos veces", Assert.Single(r.Valor.Avisos));
        Assert.Equal(EstadoFactura.Validada, (await facturas.ObtenerAsync(f.IdFactura))!.Estado);
        await Invariantes.EnBaseDeDatosAsync(Bd, facturas);
    }

    [Fact]
    public async Task SiLaRectificativaNoSePuedeValidarTodoQuedaComoEstaba()
    {
        await PrepararAsync();
        var facturas = Facturas();
        var f = await ValidadaAsync(facturas);
        Assert.Equal("Facturas.SinSerieRectificativa", (await facturas.AnularConRectificativaAsync(f.IdFactura, "Error", null, _ctx, _actor)).Error!.Codigo);

        await SerieRectificativaAsync(hasta: 1);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SeriesFacturacion SET UltimoNumero = 1 WHERE EsRectificativa = True"));
        var r = await facturas.AnularConRectificativaAsync(f.IdFactura, "Error", null, _ctx, _actor);
        Assert.Equal("Facturas.RectificativaNoValidada", r.Error!.Codigo);
        Assert.Equal(EstadoFactura.Validada, (await facturas.ObtenerAsync(f.IdFactura))!.Estado);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Facturas"));
    }

    [Fact]
    public async Task UnaEnviadaAVeriFactuSeRectifica()
    {
        await PrepararAsync();
        var facturas = Facturas();
        var f = await ValidadaAsync(facturas);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO VeriFactuEnvios (IdFactura, TipoRegistro, NumeroIntento, Entorno) VALUES (?, ?, ?, ?)", f.IdFactura, "ALTA", (short)1, "PRUEBAS"));
        var e = Assert.Single(await facturas.ExaminarEliminarAsync([f.IdFactura]));
        Assert.Equal(DestinoFactura.Rectificar, e.Destino);
        Assert.Contains("VeriFactu", e.Explicacion);
        Assert.Equal("Facturas.NoEliminable", (await facturas.EliminarValidadaAsync(f.IdFactura, f.Version, _actor)).Error!.Codigo);
        Assert.NotNull(await facturas.ObtenerAsync(f.IdFactura));
    }

    [Fact]
    public async Task UnaEnviadaAlClienteAvisaYAlEliminarlaQuedaDesenlazada()
    {
        await PrepararAsync();
        var facturas = Facturas();
        var f = await ValidadaAsync(facturas);
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO MensajesWhatsApp (IdSociedad, Movil, Sentido, Tipo, Estado, FechaMensaje, TipoOrigen, IdOrigen) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", "600000000", "Enviado", "Documento", "Entregado", new DateTime(2026, 3, 10), "Factura", f.IdFactura);
            return await s.EjecutarAsync("INSERT INTO FacturasMarcadasCobradas (IdFactura, FechaMarca, Operador) VALUES (?, ?, ?)", f.IdFactura, new DateTime(2026, 3, 10), "x");
        });
        var e = Assert.Single(await facturas.ExaminarEliminarAsync([f.IdFactura]));
        Assert.Equal(DestinoFactura.Eliminar, e.Destino);
        Assert.Contains(e.Enlaces, x => x.Contains("marcada a mano"));
        Assert.Contains(e.Enlaces, x => x.Contains("WhatsApp el 10/03/2026"));
        var r = await facturas.EliminarValidadaAsync(f.IdFactura, f.Version, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM FacturasMarcadasCobradas"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM MensajesWhatsApp WHERE IdOrigen IS NULL"));
    }

    [Fact]
    public async Task UnBorradorSeVeEnTodosLosEjerciciosYSeGuardaEnElDeTrabajo()
    {
        await PrepararAsync();
        await EjercicioAsync(9002, 2027);
        var ctx2027 = new ContextoSociedadEjercicio("T01", 9002, 2027);
        var facturas = Facturas();
        var numerada = await ValidadaAsync(facturas);
        var b = await BorradorAsync(facturas);
        var consulta = new ConsultaFacturas(Bd);
        Assert.Equal(b.IdFactura, Assert.Single(await consulta.ListarAsync(9002)).IdFactura);
        Assert.Equal(b.IdFactura, Assert.Single(await consulta.ListarAsync(9002, _idCliente)).IdFactura);
        Assert.Equal([b.IdFactura, numerada.IdFactura], (await consulta.ListarAsync(9001)).Select(f => f.IdFactura));

        // Con 2026 cerrado, el borrador se sigue pudiendo corregir trabajando en 2027.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET EjercicioCerrado = True WHERE IdSociedadEjercicio = 9001"));
        // El diálogo de validar enseña la fecha con que saldrá, no la que traía el borrador.
        Assert.Equal(new DateTime(2027, 1, 1), await facturas.FechaAlValidarAsync(b, ctx2027));
        Assert.Equal(new DateTime(2026, 3, 10), await facturas.FechaAlValidarAsync(b, _ctx));
        var (movida, error) = await facturas.EnEjercicioDeTrabajoAsync(b, ctx2027);
        Assert.Null(error);
        movida.Descripcion = "Corregida en 2027";
        var g = await facturas.GuardarBorradorAsync(movida, _actor);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        Assert.Equal((9002, "Corregida en 2027"), (g.Valor.IdSociedadEjercicio, g.Valor.Descripcion));
        Assert.Equal(movida.IdSerie, g.Valor.IdSerie);
        Assert.Single(await consulta.ListarAsync(9002));
    }
}
