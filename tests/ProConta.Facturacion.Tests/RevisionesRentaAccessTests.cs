using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Facturacion.Programadas.Revision;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Revisiones de renta IPC/IRAV contra una copia con datos sintéticos (facturacion/contratos 2026-12-04 19:12): preparación
/// idempotente, aplicación en la generación, aplazar un año o un mes, modificar el incremento y la marca «Revisa».
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class RevisionesRentaAccessTests : IDisposable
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

    /// <summary>El INE de mentira: IPC de febrero de 2026 al 3 % e IRAV al 2,5 %.</summary>
    private sealed class IndicesFijos : IClienteIndices
    {
        public int Consultas;
        public Task<DatoIndice?> UltimoAsync(string indice, CancellationToken c = default)
        {
            Consultas++;
            return Task.FromResult<DatoIndice?>(indice == IndicesRevision.Irav
                ? new DatoIndice(indice, new DateTime(2026, 2, 1), 2.5m, ClienteIndicesIne.SerieIrav)
                : new DatoIndice(indice, new DateTime(2026, 2, 1), 3m, ClienteIndicesIne.SerieIpc));
        }
    }

    private readonly IndicesFijos _ine = new();

    private ServicioFacturas Facturas()
    {
        var sociedades = new ServicioSociedadesAccess(Bd);
        var contabilizador = new ContabilizadorVentas(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), Cuentas, Roles, sociedades, _reloj);
        return new ServicioFacturas(Bd, sociedades, new RepositorioTercerosAccess(Bd, _reloj), Roles, Cuentas, contabilizador, reloj: _reloj);
    }

    private ServicioProgramadas Programadas() => new(Bd, new ServicioSociedadesAccess(Bd), Facturas(), reloj: _reloj);
    private ServicioRevisionesRenta Revisiones() => new(Bd, Facturas(), null, _reloj, _ine);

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
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET Nombre = ?, CuentaSuplido = ? WHERE IdSociedadEjercicio = ?", "Sociedad sintética SL (2026)", "5550001", 9001));
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
            9001, "Facturas 2026", 1, 99999, "F2026", false, true));
        foreach (var (codigo, nombre) in new[] { ("4300001", "Cliente sintético"), ("7520001", "Ingresos por arrendamientos"), ("4770021", "IVA repercutido 21") })
            if (!(await Cuentas.ResolverAsync(_ctx, codigo)).EsCorrecto)
                Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);

        var t = await new RepositorioTercerosAccess(Bd, _reloj).GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Inquilina Sintética SL", Nif = "B87654323", Direccion = "Calle Mayor 1", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724" }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        _idCliente = (await Roles.AsegurarClienteAsync(t.Valor.IdTercero)).Valor;
        var cuenta = (await Cuentas.ResolverAsync(_ctx, "4300001")).Valor;
        Assert.True((await Roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, _idCliente, "T01", cuenta.IdIdentidadContable)).EsCorrecto);
    }

    /// <summary>Local en alquiler (1.000 + garaje 100 sin revisar) desde el 1 de enero, revisión IPC el 1 de abril de 2026.</summary>
    private async Task<FacturaProgramada> ProgramadaAsync(ServicioProgramadas servicio, DateTime revision)
    {
        var p = (await servicio.NuevaAsync(_ctx)).Valor;
        p.FechaInicio = new DateTime(2026, 1, 1);
        p.DiaEmision = 1;
        p.AlGenerar = AlGenerar.Borrador;
        p.IndiceRevision = IndicesRevision.Ipc;
        p.FechaProximaRevision = revision;
        p.Plantilla.IdCliente = _idCliente;
        p.Plantilla.Descripcion = "Alquiler del local %FECHAINICIO% - %FECHAFIN%";
        p.Plantilla.FechaInicioValidez = new DateTime(2026, 1, 1);
        p.Plantilla.FechaFinValidez = new DateTime(2026, 1, 31);
        foreach (var (nombre, precio, revisa) in new[] { ("Renta", 1000m, true), ("Garaje", 100m, false) })
        {
            var l = new LineaFacturaVenta { Nombre = nombre, PrecioUnitario = precio, CuentaContable = "7520001", RevisaIndice = revisa };
            l.Recalcular();
            p.Plantilla.AnadirLinea(l);
        }
        var r = await servicio.GuardarAsync(p, _actor);
        Assert.True(r.Guardada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        return r.Programada!;
    }

    private async Task<decimal> PrecioRentaAsync(int idProgramada) =>
        (await Programadas().ObtenerAsync(idProgramada))!.Plantilla.Lineas.Single(l => l.Nombre == "Renta").PrecioUnitario;

    private async Task<IReadOnlyList<(DateTime Desde, decimal Base)>> FacturasAsync(int idProgramada) =>
        await Bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT f.FechaInicioValidez, SUM(l.BaseImponible) AS Base FROM Facturas AS f INNER JOIN LineasFactura AS l ON l.IdFactura = f.IdFactura " +
            "WHERE f.IdFacturaProgramada = ? GROUP BY f.FechaInicioValidez ORDER BY f.FechaInicioValidez",
            f => (f.Fecha("FechaInicioValidez"), f.Decimal("Base")), idProgramada));

    [Fact]
    public async Task PrepararCreaUnaRevisionPorAvisarSoloUnaVez()
    {
        await PrepararAsync();
        var p = await ProgramadaAsync(Programadas(), new DateTime(2026, 4, 1));
        var lejana = await ProgramadaAsync(Programadas(), new DateTime(2026, 9, 1)); // fuera de los 50 días
        var servicio = Revisiones();

        var indices = await servicio.ConsultarIndicesAsync(forzar: false);
        Assert.Null(indices.Error);
        Assert.Equal(3m, indices.Ipc!.Porcentaje);
        await servicio.ConsultarIndicesAsync(forzar: false);
        Assert.Equal(2, _ine.Consultas); // una vez al día: la segunda no vuelve a preguntar

        await servicio.PrepararAsync("T01", _actor);
        await servicio.PrepararAsync("T01", _actor);
        var filas = await servicio.ListarAsync("T01");
        var f = Assert.Single(filas);
        Assert.Equal(p.IdFacturaProgramada, f.Revision.IdFacturaProgramada);
        Assert.Equal(EstadosRevision.PorAvisar, f.Revision.Estado);
        Assert.Equal(new DateTime(2026, 4, 1), f.Revision.FechaEfecto);
        Assert.Equal(3m, f.Revision.Porcentaje);
        Assert.Equal(new DateTime(2026, 2, 1), f.Revision.MesIndice);
        Assert.Equal(1100m, f.RentaActual);
        Assert.Equal(1130m, f.RentaNueva); // el garaje no se revisa
        Assert.Equal(new DateTime(2026, 3, 2), f.AvisarAntesDel);
        Assert.True(f.FueraDePlazo); // hoy es 10/03: el plazo legal ya ha pasado
        Assert.Empty(await servicio.DeProgramadaAsync(lejana.IdFacturaProgramada));

        var resumen = await servicio.ResumenAsync("T01");
        Assert.Equal(1, resumen.PorAvisar);
        Assert.Equal(1, resumen.FueraDePlazo);
    }

    [Fact]
    public async Task LaGeneracionAplicaElIncrementoEnLaPrimeraFacturaDesdeLaFechaDeEfecto()
    {
        await PrepararAsync();
        var programadas = Programadas();
        var p = await ProgramadaAsync(programadas, new DateTime(2026, 4, 1));
        var servicio = Revisiones();
        await servicio.ConsultarIndicesAsync(forzar: true);
        await servicio.PrepararAsync("T01", _actor);

        var r = await programadas.GenerarAsync(_ctx, new DateTime(2026, 5, 1), [p.IdFacturaProgramada], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));

        var facturas = await FacturasAsync(p.IdFacturaProgramada);
        Assert.Equal([1100m, 1100m, 1100m, 1130m, 1130m], facturas.Select(f => f.Base));
        Assert.Equal(1030m, await PrecioRentaAsync(p.IdFacturaProgramada));
        var leida = (await programadas.ObtenerAsync(p.IdFacturaProgramada))!;
        Assert.Equal(new DateTime(2027, 4, 1), leida.FechaProximaRevision);
        Assert.Contains(leida.LineasHistorial, h => h.Contains("IPC"));

        var revision = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).Revision;
        Assert.Equal(EstadosRevision.Aplicada, revision.Estado);
        Assert.NotNull(revision.IdFacturaAplicada);

        // Ya aplicada, volver a preparar no crea otra hasta la del año que viene.
        await servicio.PrepararAsync("T01", _actor);
        Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada));
    }

    [Fact]
    public async Task AplazarUnAnioAplicadaVuelveAlPrecioAnteriorYListaLasFacturas()
    {
        await PrepararAsync();
        var programadas = Programadas();
        var p = await ProgramadaAsync(programadas, new DateTime(2026, 4, 1));
        var servicio = Revisiones();
        await servicio.ConsultarIndicesAsync(forzar: true);
        await servicio.PrepararAsync("T01", _actor);
        Assert.True((await programadas.GenerarAsync(_ctx, new DateTime(2026, 4, 1), [p.IdFacturaProgramada], _actor)).EsCorrecto);
        var id = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).IdRevisionRenta;

        var r = await servicio.AplazarUnAnioAsync([id], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(1, r.Valor.Cambiadas);
        Assert.Single(r.Valor.FacturasConPrecioNuevo);
        Assert.Equal(1000m, await PrecioRentaAsync(p.IdFacturaProgramada));
        Assert.Equal(EstadosRevision.Aplazada, Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).Revision.Estado);
        Assert.Equal(new DateTime(2027, 4, 1), (await programadas.ObtenerAsync(p.IdFacturaProgramada))!.FechaProximaRevision);
    }

    [Fact]
    public async Task AplazarUnMesMueveLaFechaDeEfectoYLaRevisionDelAnioSiguienteNo()
    {
        await PrepararAsync();
        var programadas = Programadas();
        var p = await ProgramadaAsync(programadas, new DateTime(2026, 4, 1));
        var servicio = Revisiones();
        await servicio.ConsultarIndicesAsync(forzar: true);
        await servicio.PrepararAsync("T01", _actor);
        var id = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).IdRevisionRenta;

        var r = await servicio.AplazarUnMesAsync([id], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(new DateTime(2026, 5, 1), Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).Revision.FechaEfecto);

        Assert.True((await programadas.GenerarAsync(_ctx, new DateTime(2026, 5, 1), [p.IdFacturaProgramada], _actor)).EsCorrecto);
        var facturas = await FacturasAsync(p.IdFacturaProgramada);
        Assert.Equal([1100m, 1100m, 1100m, 1100m, 1130m], facturas.Select(f => f.Base));
        Assert.Equal(new DateTime(2027, 4, 1), (await programadas.ObtenerAsync(p.IdFacturaProgramada))!.FechaProximaRevision);
    }

    [Fact]
    public async Task ModificarElIncrementoYLaMarcaRevisaRecalculanLaRentaNueva()
    {
        await PrepararAsync();
        var p = await ProgramadaAsync(Programadas(), new DateTime(2026, 4, 1));
        var servicio = Revisiones();
        await servicio.ConsultarIndicesAsync(forzar: true);
        await servicio.PrepararAsync("T01", _actor);
        var id = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).IdRevisionRenta;

        Assert.True((await servicio.ModificarIncrementoAsync([id], 2.5m, _actor)).EsCorrecto);
        var f = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada));
        Assert.Equal(2.5m, f.Revision.Porcentaje);
        Assert.True(f.Revision.PorcentajeManual);
        Assert.Equal(1125m, f.RentaNueva);

        // Escrito a mano, otro índice publicado no lo sustituye.
        await servicio.PrepararAsync("T01", _actor);
        Assert.Equal(2.5m, Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).Revision.Porcentaje);

        var garaje = f.Lineas.Single(l => l.Concepto == "Garaje").NumeroLinea;
        Assert.True((await servicio.CambiarRevisaAsync(id, garaje, true, _actor)).EsCorrecto);
        Assert.Equal(1127.5m, Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).RentaNueva);

        Assert.True((await servicio.MarcarAvisadaAsync([id], new DateTime(2026, 3, 10), "Teléfono", _actor)).EsCorrecto);
        var avisada = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).Revision;
        Assert.Equal(EstadosRevision.Avisada, avisada.Estado);
        Assert.Equal("Teléfono", avisada.MedioAviso);
    }

    [Fact]
    public async Task TextosDelAvisoConLaPlantillaPredeterminada()
    {
        await PrepararAsync();
        var p = await ProgramadaAsync(Programadas(), new DateTime(2026, 4, 1));
        var servicio = Revisiones();
        await servicio.ConsultarIndicesAsync(forzar: true);
        await servicio.PrepararAsync("T01", _actor);
        var id = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).IdRevisionRenta;
        var t = await servicio.TextosAsync("T01", id);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        Assert.Contains("1.130,00 €", t.Valor.Cuerpo);
        Assert.Contains("01/04/2026", t.Valor.TextoCorto);
        Assert.DoesNotMatch("%[A-Z]+%", t.Valor.Asunto + t.Valor.Cuerpo + t.Valor.TextoCorto);
    }

    [Fact]
    public async Task ElAvisoPorWhatsAppSigueElCanalDelClienteConLosHuecosEnOrdenYLaDejaAvisada()
    {
        await PrepararAsync();
        var p = await ProgramadaAsync(Programadas(), new DateTime(2026, 4, 1));
        var servicio = Revisiones();
        await servicio.ConsultarIndicesAsync(forzar: true);
        await servicio.PrepararAsync("T01", _actor);
        var id = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada)).IdRevisionRenta;

        Assert.False((await servicio.CanalesAsync([id]))[id].PorWhatsApp);
        var tercero = await Bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync("SELECT IdTercero FROM Clientes WHERE IdCliente = ?", _idCliente)));
        var cambiadas = await Bd.EnTransaccionAsync(s => s.EjecutarAsync("UPDATE Terceros SET AvisosPor = ? WHERE IdTercero = ?", "WhatsApp", tercero));
        var canal = (await servicio.CanalesAsync([id]))[id];
        Assert.True(canal.PorWhatsApp, $"filas {cambiadas}, canal {canal}");
        Assert.Equal("Inquilina Sintética SL", canal.Nombre);

        var v = await servicio.ValoresWhatsAppAsync("T01", id);
        Assert.True(v.EsCorrecto, v.EsCorrecto ? "" : v.Errores[0].Mensaje);
        Assert.Equal(8, v.Valor.Count);
        Assert.Equal("Inquilina Sintética SL", v.Valor[0]);
        Assert.Contains("IPC", v.Valor[2]);
        Assert.Equal(["3,0 %", "01/04/2026", "1.130,00 €", "1.100,00 €", "Sociedad sintética SL"], v.Valor.Skip(3));

        var r = await servicio.RegistrarWhatsAppAsync(id, "WhatsApp a +34600000001", _actor);
        Assert.True(r.EsCorrecto);
        var f = Assert.Single(await servicio.DeProgramadaAsync(p.IdFacturaProgramada));
        Assert.Equal(EstadosRevision.Avisada, f.Revision.Estado);
        Assert.Equal("WhatsApp a +34600000001", f.Revision.MedioAviso);
        Assert.Equal("Canal del cliente", FormasAviso.Texto(f.Revision.FormaAviso));
    }
}
