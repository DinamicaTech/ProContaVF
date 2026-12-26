using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>Ventas por facturar contra una copia de pruebas con datos sintéticos (facturacion/reservas 2026-11-14).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed partial class VentasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly RelojFijo _reloj = new(new DateTime(2026, 2, 10, 10, 0, 0));
    private int _idPlataforma;
    private int _idHuesped;
    private int _idConcepto;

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

    private ServicioVentas Servicio() => new(Bd, new ServicioSociedadesAccess(Bd), Facturas(), new CatalogoConceptos(Bd, Cuentas), reloj: _reloj);

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    private async Task<int> ClienteAsync(string nombre, string nif, string cuenta)
    {
        var t = await new RepositorioTercerosAccess(Bd, _reloj).GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = nombre, Nif = nif, Direccion = "Calle 1", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724" }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        var id = (await Roles.AsegurarClienteAsync(t.Valor.IdTercero)).Valor;
        if (!(await Cuentas.ResolverAsync(_ctx, cuenta)).EsCorrecto) Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta(cuenta, nombre))).EsCorrecto);
        Assert.True((await Roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, id, "T01", (await Cuentas.ResolverAsync(_ctx, cuenta)).Valor.IdIdentidadContable)).EsCorrecto);
        return id;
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
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET Nombre = ?, CuentaSuplido = ? WHERE IdSociedadEjercicio = ?", "Sociedad sintética SL (2026)", "5550001", 9001));
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
            9001, "Facturas 2026", 1, 99999, "F2026", false, true));
        Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta("7520002", "Ingresos por alquiler turístico"))).EsCorrecto);
        _idPlataforma = await ClienteAsync("Plataforma Sintética SL", "B87654323", "4300080");
        _idHuesped = await ClienteAsync("Huésped Sintético SL", "B12345674", "4300090");
        var c = await new CatalogoConceptos(Bd, Cuentas).GuardarAsync(new Concepto(0, "T01", null, "Alquiler turístico", null, null, null, null, false, null, null, 0m, 0m, true, null), "7520002", _ctx);
        Assert.True(c.EsCorrecto, c.Error?.ToString());
        _idConcepto = c.Valor.IdConcepto;
    }

    private async Task<OrigenVenta> OrigenAsync(ServicioVentas servicio, string codigo, bool conCliente = true)
    {
        var origen = (await servicio.OrigenesAsync("T01")).Single(o => o.Codigo == codigo);
        // La regla general del origen: concepto, exenta E1 y la plataforma como cliente.
        if (conCliente)
            await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO ReglasVenta (IdSociedad, IdOrigenVenta, IdConcepto, CausaExencion, IdCliente, Activa, Agrupar, SepararPorActivo, AlFacturar) VALUES ('T01', ?, ?, 'E1', ?, True, 'MENSUAL', True, 'BORRADOR')",
                origen.IdOrigenVenta, _idConcepto, _idPlataforma));
        return origen;
    }

    private async Task<VentaPorFacturar> VentaAsync(ServicioVentas servicio, OrigenVenta origen, DateTime entrada, decimal importe, int noches = 3, int? cliente = null)
    {
        var v = servicio.Nueva("T01", origen);
        v.FechaReferencia = entrada;
        v.FechaFin = entrada.AddDays(noches);
        v.Cantidad = noches;
        v.Importe = importe;
        v.Comision = Math.Round(importe * 0.155m, 2);
        v.IdCliente = cliente;
        var r = await servicio.GuardarAsync(v, _actor);
        Assert.True(r.Guardada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        return r.Venta!;
    }

    /// <summary>
    /// Forma y día de pago por defecto del cliente (terceros/roles 2026-12-02 08:47): «Facturar todo» propone los de la ficha del cliente de
    /// la regla antes que los de su última factura y los del ejercicio; sin ficha, vuelve a los de la última factura.
    /// </summary>
    [Fact]
    public async Task FacturarTodoProponeLaFormaDePagoDeLaFichaDelCliente()
    {
        await PrepararAsync();
        var (ficha, otra) = await Bd.EjecutarAsync(async s => (Convert.ToByte(await s.EscalarAsync("SELECT MIN(Id) FROM FormasPago")), Convert.ToByte(await s.EscalarAsync("SELECT MAX(Id) FROM FormasPago"))));
        Assert.NotEqual(ficha, otra);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET FormaPagoDefecto = ? WHERE IdSociedadEjercicio = 9001", otra));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasClientesSociedad SET IdFormaPagoDefecto = ?, DiaPagoDefecto = 20 WHERE IdCliente = ? AND Clase = 'CLIENTE'", ficha, _idPlataforma));
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 2), 500m);

        var propuesta = await Facturas().PropuestaClienteAsync(_idPlataforma, "T01");
        Assert.Equal((ficha, (byte?)20), (propuesta!.FormaDePago!.Value, propuesta.DiaDePago));
        var r = await servicio.FacturarAsync("T01", _actor, hasta: new DateTime(2026, 1, 31));
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        var f = (await Facturas().ObtenerAsync(Assert.Single(r.Valor.Facturas).IdFactura))!;
        Assert.Equal((byte?)ficha, f.FormaDePago);
        Assert.Equal((byte?)20, f.DiaDePago);

        // Sin forma ni día en la ficha, los de su última factura numerada.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Facturas SET NumeroFactura = 1, FormaDePago = ?, DiaDePago = 7 WHERE IdFactura = ?", otra, f.IdFactura));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasClientesSociedad SET IdFormaPagoDefecto = NULL, DiaPagoDefecto = NULL WHERE IdCliente = ?", _idPlataforma));
        propuesta = await Facturas().PropuestaClienteAsync(_idPlataforma, "T01");
        Assert.Equal((otra, (byte?)7), (propuesta!.FormaDePago!.Value, propuesta.DiaDePago));
    }

    [Theory]
    [InlineData(1, 20, 2, 7, 1, 20)]       // la ficha manda
    [InlineData(1, null, 2, 7, 1, null)]   // forma de la ficha sin día: el día no se toma de otra forma
    [InlineData(null, 15, 2, 7, 2, 15)]    // solo día en la ficha: forma de la última factura
    [InlineData(null, null, 2, 7, 2, 7)]   // sin ficha: la última factura
    [InlineData(null, null, null, null, null, null)]
    public void PagoPropuestoPrefiereLaFichaDelCliente(int? formaFicha, int? diaFicha, int? formaUltima, int? diaUltima, int? forma, int? dia)
    {
        static byte? B(int? v) => v is int x ? (byte)x : null;
        Assert.Equal((B(forma), B(dia)), ServicioFacturas.PagoPropuesto((B(formaFicha), B(diaFicha)), (B(formaUltima), B(diaUltima))));
    }

    [Fact]
    public async Task CreaLosOrigenesHabitualesUnaSolaVez()
    {
        await PrepararAsync();
        var servicio = Servicio();
        Assert.Equal(3, (await servicio.OrigenesAsync("T01")).Count);
        Assert.Equal(3, (await servicio.OrigenesAsync("T01")).Count);
        Assert.Contains(await servicio.OrigenesAsync("T01"), o => o.EsDirecta);
    }

    [Fact]
    public async Task FacturarCreaUnaFacturaPorClienteMesYPisoYNoDuplica()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 2), 1391m, 11);
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 13), 822m, 7);
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 30), 238m, 2);
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 25), 450m, 2, cliente: _idHuesped);
        await VentaAsync(servicio, airbnb, new DateTime(2026, 2, 3), 500m);   // mes en curso: no entra hasta el 31/01

        var enero = new DateTime(2026, 1, 31);
        var previa = await servicio.PrevisualizarAsync("T01", hasta: enero);
        Assert.Equal(2, previa.Count);
        Assert.Equal(3, (await servicio.PrevisualizarAsync("T01")).Count);

        var r = await servicio.FacturarAsync("T01", _actor, hasta: enero);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.Equal(2, r.Valor.Facturas.Count);
        var plataforma = r.Valor.Facturas.Single(f => f.Ventas == 3);
        Assert.Equal(2451m, plataforma.Total);

        var f = (await Facturas().ObtenerAsync(plataforma.IdFactura))!;
        Assert.Equal(EstadoFactura.Borrador, f.Estado);
        Assert.Equal(_idPlataforma, f.IdCliente);
        Assert.Equal(new DateTime(2026, 2, 10), f.FechaFactura);
        Assert.Equal(new DateTime(2026, 1, 31), f.FechaOperacion);
        Assert.Equal(new DateTime(2026, 1, 1), f.FechaInicioValidez);
        Assert.Equal(3, f.Lineas.Count);
        Assert.Equal(2451m, f.Totales.ImporteTotal.Valor);
        Assert.All(f.Lineas, l => Assert.Equal("E1", l.CausaExencion));
        Assert.All(f.Lineas, l => Assert.Equal(_idConcepto, l.IdConcepto));
        Assert.Equal(4, await Contar("SELECT COUNT(*) FROM VentasPorFacturar WHERE IdFactura IS NOT NULL"));

        // Repetir no crea nada más.
        var otra = await servicio.FacturarAsync("T01", _actor, hasta: enero);
        Assert.Empty(otra.Valor.Facturas);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Facturas"));
        Assert.Equal(EstadoVenta.EnBorrador, (await servicio.ListarAsync("T01")).First(v => v.Importe == 1391m).Estado);
    }

    [Fact]
    public async Task ElListadoDeFacturasMarcaComoVentaLaQueVieneDeVentasPorFacturar()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 2), 1391m, 11);
        var r = await servicio.FacturarAsync("T01", _actor);
        var idDeVentas = Assert.Single(r.Valor.Facturas).IdFactura;

        // Una factura manual del mismo ejercicio, para ver que no se marca como venta.
        var manual = (await Facturas().NuevoBorradorAsync(_ctx)).Valor;
        manual.IdCliente = _idHuesped;
        manual.Descripcion = "Factura manual sintética";
        var guardada = await Facturas().GuardarBorradorAsync(manual, _actor);
        Assert.True(guardada.EsCorrecto, guardada.Error?.ToString());

        var filas = await new ConsultaFacturas(Bd).ListarAsync(9001);
        Assert.Equal("Venta", filas.Single(f => f.IdFactura == idDeVentas).Origen);
        Assert.Equal("Manual", filas.Single(f => f.IdFactura != idDeVentas).Origen);
        Assert.True((await new ConsultaFacturas(Bd).FilaAsync(idDeVentas))!.DeVentas);
    }

    [Fact]
    public async Task BorrarElBorradorDevuelveLasVentasAPendientes()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 2), 1391m, 11);
        var r = await servicio.FacturarAsync("T01", _actor);
        var factura = (await Facturas().ObtenerAsync(r.Valor.Facturas[0].IdFactura))!;
        Assert.True((await Facturas().EliminarBorradorAsync(factura.IdFactura, factura.Version, _actor)).EsCorrecto);
        var venta = (await servicio.ListarAsync("T01")).Single();
        Assert.Equal(EstadoVenta.Pendiente, venta.Estado);
        Assert.Single((await servicio.FacturarAsync("T01", _actor)).Valor.Facturas);
    }

    [Fact]
    public async Task ValidarNumeraYContabilizaYLaVentaQuedaFacturada()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        var v = await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 2), 1391m, 11);
        // La regla pide «facturar y exportar»: «Facturar todo» valida y contabiliza sin preguntar.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET AlFacturar = 'VALIDAR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var r = await servicio.FacturarAsync("T01", _actor);
        Assert.True(r.Valor.Facturas[0].Validada, string.Join(" | ", r.Valor.Incidencias));
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        Assert.NotNull((await Facturas().ObtenerAsync(r.Valor.Facturas[0].IdFactura))!.IdAsientoContable);
        Assert.StartsWith("F2026", r.Valor.Facturas[0].Rotulo);
        var leida = (await servicio.ObtenerAsync(v.IdVentaPorFacturar))!;
        Assert.Equal(EstadoVenta.Facturada, leida.Estado);
        // Una venta facturada ya no se edita ni se anula.
        leida.Importe = 1.0m;
        Assert.False((await servicio.GuardarAsync(leida, _actor)).Guardada);
        Assert.False((await servicio.AnularAsync(leida.IdVentaPorFacturar, leida.Version, null, _actor)).EsCorrecto);
    }

    [Fact]
    public async Task CambiarLaCuentaDeIngresoEnElAsientoLaCambiaEnLasLineasDeLaFactura()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await VentaAsync(servicio, airbnb, new DateTime(2026, 1, 2), 1391m, 11);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET AlFacturar = 'VALIDAR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var r = await servicio.FacturarAsync("T01", _actor);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        var idFactura = r.Valor.Facturas[0].IdFactura;
        var idAsiento = (await Facturas().ObtenerAsync(idFactura))!.IdAsientoContable!.Value;
        Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta("7520003", "Alquiler turístico del piso"))).EsCorrecto);
        var motor = new MotorAsientosAccess(Bd, reloj: _reloj, origenes: [new OrigenAsientoVentas()]);
        var ingreso = (await motor.ObtenerAsync(idAsiento))!.Apuntes.Where(a => a.CodigoCuenta == "7520002").Select(a => a.IdApunte).ToList();
        Assert.NotEmpty(ingreso);

        var cambio = await motor.CambiarCuentaApuntesAsync(_ctx, ingreso, "7520003", _actor, "Es del piso");
        Assert.True(cambio.EsCorrecto, cambio.Error?.ToString());
        var factura = (await Facturas().ObtenerAsync(idFactura))!;
        Assert.All(factura.Lineas.Where(l => !l.EsSuplido), l => Assert.Equal("7520003", l.CuentaContable));
        Assert.Contains("Cuenta cambiada desde el asiento", factura.Historial);
        Assert.Contains("Es del piso", factura.Historial);
        Assert.False((await motor.ObtenerAsync(idAsiento))!.CorregidoAMano);
    }

    [Fact]
    public async Task SinClienteSeQuedaPendienteYLoExplica()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var directa = await OrigenAsync(servicio, "DIRECTA", conCliente: false);
        var v = servicio.Nueva("T01", directa);
        v.FechaReferencia = new DateTime(2026, 1, 10);
        v.Importe = 2000m;
        var r = await servicio.GuardarAsync(v, _actor);
        Assert.False(r.Guardada);
        Assert.Contains(r.Incidencias, i => i.Codigo == "Ventas.SinCliente");
        Assert.Contains(r.Incidencias, i => i.Codigo == "Ventas.SinConcepto");
        // Con cliente y concepto propios se guarda aunque su origen no tenga regla.
        v.IdCliente = _idHuesped;
        v.IdConcepto = _idConcepto;
        Assert.True((await servicio.GuardarAsync(v, _actor)).Guardada);
    }

    [Fact]
    public async Task ConReglaAlHuespedSeGuardaSinClientePropioSiTieneHuesped()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET FacturaAlHuesped = True, Agrupar = 'NO' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var v = servicio.Nueva("T01", airbnb);
        v.FechaReferencia = new DateTime(2026, 1, 10);
        v.Importe = 500m;
        // Sin nombre del huésped no hay a quién facturar.
        var sinHuesped = await servicio.GuardarAsync(v, _actor);
        Assert.False(sinHuesped.Guardada);
        Assert.Contains(sinHuesped.Incidencias, i => i.Codigo == "Ventas.SinHuesped");
        Assert.DoesNotContain(sinHuesped.Incidencias, i => i.Codigo == "Ventas.SinCliente");
        // Con el huésped se guarda sin cliente propio: se le da de alta al facturar.
        v.Titular = "Huésped Sintético";
        var r = await servicio.GuardarAsync(v, _actor);
        Assert.True(r.Guardada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
    }

    private static ReservaAvaibook Reserva(string clave, string partner, DateTime entrada, int noches, decimal total, string estado = "CONFIRMED", string alojamiento = "377813") =>
        new(clave, clave, estado, "PARTNER", partner, entrada, entrada.AddDays(noches), alojamiento, "Apartamento sintético", total, Math.Round(total * 0.155m, 2), "Huésped");

    private sealed class SinRed : IClienteAvaibook
    {
        public Task<Resultado<IReadOnlyList<ReservaAvaibook>>> ReservasAsync(string direccion, string token, DateTime d, DateTime h, CancellationToken c = default) =>
            throw new InvalidOperationException("La prueba no usa la red.");
    }

    [Fact]
    public async Task ImportarDeAvaibookNoDuplicaAnulaCanceladasYProtegeLasFacturadas()
    {
        await PrepararAsync();
        var servicio = Servicio();
        await OrigenAsync(servicio, "AIRBNB");
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);

        // Primera vez: el alojamiento no tiene piso; sus reservas se quedan fuera y el alojamiento queda dado de alta.
        var primera = await importador.AplicarAsync("T01", [Reserva("A1", "Airbnb", new DateTime(2026, 1, 2), 11, 1391m)], _actor);
        Assert.Equal(0, primera.Nuevas);
        Assert.Contains(primera.Incidencias, i => i.Contains("no tiene activo relacionado"));
        Assert.True(primera.FaltanAlojamientos);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM AlojamientosAvaibook WHERE IdExterno = '377813'"));

        // Con el alojamiento asignado (activo sintético) entra pendiente.
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AlojamientosAvaibook SET IdActivo = ? WHERE IdExterno = '377813'", idActivo));
        var reservas = new[] { Reserva("A1", "Airbnb", new DateTime(2026, 1, 2), 11, 1391m), Reserva("A2", "Airbnb", new DateTime(2026, 1, 13), 7, 822m) };
        var segunda = await importador.AplicarAsync("T01", reservas, _actor);
        Assert.Equal(2, segunda.Nuevas);
        Assert.False(segunda.FaltanAlojamientos);
        Assert.False(segunda.FaltanReglas);
        Assert.Empty(segunda.Incidencias);
        var tercera = await importador.AplicarAsync("T01", reservas, _actor);
        Assert.Equal(0, tercera.Nuevas);
        Assert.Equal(2, tercera.SinCambios);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM VentasPorFacturar"));

        // Cancelada en Avaibook y pendiente: se anula.
        var cancelada = await importador.AplicarAsync("T01", [reservas[1] with { Status = "CANCELLED" }], _actor);
        Assert.Equal(1, cancelada.Anuladas);
        Assert.Equal(EstadoVenta.Anulada, (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "A2").Estado);

        // Facturada y cambia en Avaibook: no se toca, queda la incidencia.
        var f = await servicio.FacturarAsync("T01", _actor);
        Assert.Single(f.Valor.Facturas);
        var cambio = await importador.AplicarAsync("T01", [reservas[0] with { TotalAmount = 1500m }], _actor);
        Assert.Single(cambio.Incidencias);
        var venta = (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "A1");
        Assert.Equal(1391m, venta.Importe);
        Assert.NotNull(venta.Incidencia);
    }

    [Fact]
    public async Task CambiarElIvaDeLaReglaAfectaALoImportadoYPendiente()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, IdActivo, Activo) VALUES ('T01', '377813', ?, True)", idActivo));
        await DatosSinteticos.TiposIvaAsync(Bd, 10m);
        if (!(await Cuentas.ResolverAsync(_ctx, "4770010")).EsCorrecto) Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta("4770010", "IVA repercutido 10"))).EsCorrecto);
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);
        var r = await importador.AplicarAsync("T01", [Reserva("A1", "Airbnb", new DateTime(2026, 1, 2), 4, 1100m)], _actor);
        Assert.Equal(1, r.Nuevas);
        var venta = (await servicio.ListarAsync("T01")).Single();
        Assert.Null(venta.IdConcepto);
        Assert.Null(venta.CausaExencion);
        Assert.Equal(idActivo, venta.IdActivo);

        // La regla pasa de exenta al 10 %: la venta ya importada se factura al 10 % sin tocarla.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET CausaExencion = NULL, TipoIva = 10 WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var f = await servicio.FacturarAsync("T01", _actor);
        Assert.True(f.Valor.SinIncidencias, string.Join(" | ", f.Valor.Incidencias));
        var factura = (await Facturas().ObtenerAsync(f.Valor.Facturas[0].IdFactura))!;
        Assert.Equal(1100m, factura.Totales.ImporteTotal.Valor);
        Assert.Equal(1000m, factura.Totales.BaseImponible.Valor);
        Assert.Equal(100m, factura.Totales.Iva.Valor);
        Assert.Null(factura.Lineas[0].CausaExencion);
        // «Facturar ventas…» pasa el activo de la venta a la línea (activos 2026-11-17 20:35), y se guarda y se lee.
        Assert.Equal(idActivo, factura.Lineas[0].IdActivo);
    }

    [Fact]
    public async Task UnPortalNuevoEntraSoloYQuedaAFaltaDeSuRegla()
    {
        await PrepararAsync();
        var servicio = Servicio();
        await OrigenAsync(servicio, "AIRBNB");
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, IdActivo, Activo) VALUES ('T01', '377813', ?, True)", idActivo));
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);
        var reservas = new[]
        {
            Reserva("V1", "Vrbo [XML]", new DateTime(2026, 1, 12), 3, 400m), Reserva("V2", "Vrbo [XML]", new DateTime(2026, 1, 22), 2, 250m),
            Reserva("A1", "Airbnb", new DateTime(2026, 1, 2), 11, 1391m), Reserva("P1", "Airbnb", new DateTime(2026, 3, 2), 2, 100m, estado: "PENDING_PAYMENT"),
        };
        var r = await importador.AplicarAsync("T01", reservas, _actor);
        Assert.Equal(3, r.Nuevas);
        Assert.Equal(["Vrbo"], r.OrigenesNuevos);
        Assert.Empty(r.Incidencias);
        Assert.True(r.FaltanReglas);
        Assert.Contains(r.SinRegla, t => t.StartsWith("Vrbo · Piso sintético: 2 ventas pendientes sin cliente y concepto"));
        Assert.Contains(r.Informacion, t => t.Contains("aún no está confirmada"));
        Assert.Contains(await servicio.OrigenesAsync("T01"), o => o.Codigo == "VRBO" && o.TextosImportacion == "Vrbo [XML]");

        // Repetir no crea otro origen ni duplica; sin regla, las de Vrbo se quedan pendientes y las de Airbnb se facturan.
        var otra = await importador.AplicarAsync("T01", reservas, _actor);
        Assert.Empty(otra.OrigenesNuevos);
        Assert.Equal(0, otra.Nuevas);
        var f = await servicio.FacturarAsync("T01", _actor);
        Assert.Single(f.Valor.Facturas);
        Assert.Equal(2, f.Valor.Incidencias.Count);
        Assert.All(f.Valor.Incidencias, i => Assert.Contains("Reglas de venta", i));
    }

    [Fact]
    public async Task UnaReservaYaCargadaDelErpNoSeVuelveAImportar()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, FechaReferencia, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, IdExterno, FechaAlta, Version) VALUES (?, ?, ?, 11, 1391, False, True, 'ERP', '900', ?, 0)",
            "T01", airbnb.IdOrigenVenta, new DateTime(2026, 1, 2), _reloj.Ahora));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, IdActivo, Activo) VALUES ('T01', '377813', ?, True)", idActivo));
        var r = await new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj).AplicarAsync("T01", [Reserva("A1", "Airbnb", new DateTime(2026, 1, 2), 11, 1391m)], _actor);
        Assert.Equal(0, r.Nuevas);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM VentasPorFacturar"));
    }

    private async Task<int> ActivoAsync()
    {
        var tipo = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MIN(IdTipoActivo) FROM TiposActivo")));
        return await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync(
                "INSERT INTO Activos (IdSociedad, IdTipoActivo, Codigo, Nombre, FechaAlta, Estado, EsAmortizable, CosteAdquisicionActual, AmortizacionAcumulada, DeterioroAcumulado, " +
                "ValorContable, EstadoCalculo, IdCentroCoste, EsAjeno, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", tipo, "PISO1", "Piso sintético", new DateTime(2026, 1, 1), (byte)1, true, 0m, 0m, 0m, 0m, (byte)0, null, false, 0);
            return await s.UltimoIdAsync();
        });
    }

    // ---------- factura nominal al huésped (facturacion/reservas 2026-11-25 14:13) ----------

    private ServicioVentas ServicioConHuespedes() => new(Bd, new ServicioSociedadesAccess(Bd), Facturas(), new CatalogoConceptos(Bd, Cuentas), reloj: _reloj,
        terceros: new RepositorioTercerosAccess(Bd, _reloj), roles: Roles);

    private async Task<int?> IdentidadClienteAsync(int idCliente) => await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
        "SELECT IdIdentidadContable FROM CuentasClientesSociedad WHERE IdCliente = ? AND IdSociedad = 'T01' AND Clase = 'CLIENTE'", f => (int?)f.Entero("IdIdentidadContable"), idCliente));

    [Fact]
    public async Task FacturaNominalAlHuespedDaDeAltaAlClienteConLa430DeLaReglaYEligeCompletaOSimplificada()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F2'")) == 0)
                await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F2', 'Factura simplificada', False)");
            return 0;
        });
        var servicio = ServicioConHuespedes();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET FacturaAlHuesped = True, AlFacturar = 'VALIDAR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);
        await importador.AplicarAsync("T01", [Reserva("H0", "Airbnb", new DateTime(2026, 1, 2), 2, 100m)], _actor);
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AlojamientosAvaibook SET IdActivo = ? WHERE IdExterno = '377813'", idActivo));

        // Dos reservas de la misma huésped (mismo email) y una de otro huésped que pasa de 400 €.
        var reservas = new[]
        {
            Reserva("H1", "Airbnb", new DateTime(2026, 1, 5), 2, 300m) with { TravellerName = "Ana Sintética", TravellerEmail = "ana@ejemplo.test", TravellerPhone = "+34 600 000 001" },
            Reserva("H2", "Airbnb", new DateTime(2026, 1, 12), 3, 350m) with { TravellerName = "Ana Sintética", TravellerEmail = "ana@ejemplo.test" },
            Reserva("H3", "Airbnb", new DateTime(2026, 1, 20), 6, 900m) with { TravellerName = "Luis Sintético", TravellerEmail = "luis@ejemplo.test" },
        };
        var imp = await importador.AplicarAsync("T01", reservas, _actor);
        Assert.Equal(3, imp.Nuevas);
        Assert.Contains(imp.Informacion, i => i.Contains("2 huéspedes"));
        var ventas = (await servicio.ListarAsync("T01")).Where(v => v.IdExterno is "H1" or "H2" or "H3").OrderBy(v => v.IdExterno).ToList();
        Assert.All(ventas, v => Assert.NotNull(v.IdCliente));
        Assert.Equal(ventas[0].IdCliente, ventas[1].IdCliente);
        Assert.NotEqual(ventas[0].IdCliente, ventas[2].IdCliente);
        Assert.Equal("ana@ejemplo.test", ventas[0].EmailTitular);
        // Los huéspedes comparten la 430 del cliente de la regla (la plataforma) y no tienen NIF.
        var identidadPlataforma = await IdentidadClienteAsync(_idPlataforma);
        Assert.Equal(identidadPlataforma, await IdentidadClienteAsync(ventas[0].IdCliente!.Value));
        Assert.Equal(identidadPlataforma, await IdentidadClienteAsync(ventas[2].IdCliente!.Value));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Terceros WHERE Email IN ('ana@ejemplo.test', 'luis@ejemplo.test') AND NIF IS NULL"));
        Assert.Equal("+34 600 000 001", await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT Telefono FROM Terceros WHERE Email = 'ana@ejemplo.test'")));
        // También en su lista de contactos, para que la migración del contacto de la ficha antigua no parezca a medias.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM DatosContacto WHERE Tipo = 'EMAIL' AND Valor = 'ana@ejemplo.test'"));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM DatosContacto WHERE Tipo = 'TELEFONO' AND Valor = '+34 600 000 001'"));
        // Repetir la importación no da de alta a nadie más.
        await importador.AplicarAsync("T01", reservas, _actor);
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM Terceros WHERE Email IN ('ana@ejemplo.test', 'luis@ejemplo.test')"));

        // Una factura por reserva: sin NIF, simplificada y validada, también la de 900 € (facturacion/reservas 2026-11-27 14:38).
        var r = await servicio.FacturarAsync("T01", _actor, ventas.Select(v => v.IdVentaPorFacturar).ToHashSet());
        Assert.Equal(3, r.Valor.Facturas.Count);
        Assert.True(r.Valor.SinIncidencias, string.Join(" | ", r.Valor.Incidencias));
        var tipos = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT f.TipoFactura, f.ImporteTotal FROM Facturas AS f ORDER BY f.ImporteTotal",
            x => (Tipo: x.Texto("TipoFactura")!.Trim(), Total: x.Decimal("ImporteTotal"))));
        Assert.Equal([("F2", 300m), ("F2", 350m), ("F2", 900m)], tipos.ToArray());
        Assert.All(r.Valor.Facturas, x => Assert.True(x.Validada));

        // Un borrador completo de antes de ese cambio, con el huésped aún sin NIF, pasa a simplificada en la siguiente importación o facturación.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET AlFacturar = 'BORRADOR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var forma = Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(Id) FROM FormasPago")));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Facturas SET IdCliente = ?, FormaDePago = ?, DiaDePago = 7 WHERE ImporteTotal = 300", _idPlataforma, forma));
        var h4 = Reserva("H4", "Airbnb", new DateTime(2026, 2, 2), 5, 800m) with { TravellerName = "Luis Sintético", TravellerEmail = "luis@ejemplo.test" };
        await importador.AplicarAsync("T01", [h4], _actor);
        var b4 = Assert.Single((await servicio.FacturarAsync("T01", _actor)).Valor.Facturas);
        Assert.False(b4.Validada);
        // Paga la plataforma: forma y día de pago de la última factura del cliente de la regla (2026-11-30 18:45).
        Assert.Equal((byte?)7, (await Facturas().ObtenerAsync(b4.IdFactura))!.DiaDePago);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Facturas SET TipoFactura = 'F1' WHERE IdFactura = ?", b4.IdFactura));
        await servicio.AsegurarClientesHuespedAsync("T01", _actor);
        Assert.Equal("F2", (await Facturas().ObtenerAsync(b4.IdFactura))!.TipoFactura);

        // Con el NIF en la ficha del huésped, sus facturas nuevas salen completas.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Terceros SET NIF = '12345678Z' WHERE Email = 'luis@ejemplo.test'"));
        await importador.AplicarAsync("T01", [h4 with { ExternalId = "H5", Id = "H5", CheckIn = new DateTime(2026, 3, 2), CheckOut = new DateTime(2026, 3, 4) }], _actor);
        var b5 = Assert.Single((await servicio.FacturarAsync("T01", _actor)).Valor.Facturas);
        Assert.Equal("F1", (await Facturas().ObtenerAsync(b5.IdFactura))!.TipoFactura);

        // La huésped repite con el email que inventa Booking para la reserva: se la reconoce por el nombre y no se duplica su ficha
        // (facturacion/reservas 2026-11-30 17:50).
        var h6 = Reserva("H6", "Airbnb", new DateTime(2026, 4, 2), 2, 200m) with { TravellerName = "Ana  Sintética", TravellerEmail = "anasin.123456@guest.booking.com" };
        await importador.AplicarAsync("T01", [h6], _actor);
        var v6 = (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "H6");
        Assert.Equal(ventas[0].IdCliente, v6.IdCliente);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM Terceros WHERE Nombre = 'Ana Sintética'"));

        // Con solo el nombre de pila y sin email no se identifica a nadie: cada reserva tiene su ficha (2026-11-30 18:04).
        var h7 = Reserva("H7", "Airbnb", new DateTime(2026, 4, 10), 2, 200m) with { TravellerName = "Marta", TravellerEmail = null };
        var h8 = Reserva("H8", "Airbnb", new DateTime(2026, 4, 20), 2, 200m) with { TravellerName = "Marta", TravellerEmail = null };
        await importador.AplicarAsync("T01", [h7, h8], _actor);
        var martas = (await servicio.ListarAsync("T01")).Where(v => v.IdExterno is "H7" or "H8").ToList();
        Assert.Equal(2, martas.Select(v => v.IdCliente).Distinct().Count());
        Assert.All(martas, v => Assert.NotNull(v.IdCliente));

        // Airbnb no da el email: Avaibook pone el mismo ficticio a todas sus reservas, que no junta a huéspedes distintos ni se
        // guarda en la venta ni en la ficha (facturacion/reservas 2026-12-04 13:40).
        const string ficticio = "no_email_from_airbnb@guest.airbnb.com";
        var h9 = Reserva("H9", "Airbnb", new DateTime(2026, 5, 2), 2, 200m) with { TravellerName = "Elena Inventada", TravellerEmail = ficticio };
        var h10 = Reserva("H10", "Airbnb", new DateTime(2026, 5, 10), 2, 200m) with { TravellerName = "Pablo Ficticio", TravellerEmail = ficticio };
        await importador.AplicarAsync("T01", [h9, h10], _actor);
        var sinEmail = (await servicio.ListarAsync("T01")).Where(v => v.IdExterno is "H9" or "H10").ToList();
        Assert.Equal(2, sinEmail.Select(v => v.IdCliente).Distinct().Count());
        Assert.All(sinEmail, v => Assert.Null(v.EmailTitular));
        Assert.Equal(0, await Contar($"SELECT COUNT(*) FROM Terceros WHERE Email = '{ficticio}'"));
        Assert.Equal(0, await Contar($"SELECT COUNT(*) FROM DatosContacto WHERE Valor = '{ficticio}'"));
        // Una venta importada antes con el email ficticio (como las de producción) tampoco lo usa para reconocer al huésped.
        var h11 = Reserva("H11", "Airbnb", new DateTime(2026, 5, 20), 2, 200m) with { TravellerName = "Sara Supuesta" };
        await importador.AplicarAsync("T01", [h11], _actor);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Terceros SET Email = ? WHERE Nombre = 'Elena Inventada'", ficticio));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE VentasPorFacturar SET EmailTitular = ?, IdCliente = NULL WHERE IdExterno = 'H11'", ficticio));
        await servicio.AsegurarClientesHuespedAsync("T01", _actor);
        var v11 = (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "H11");
        Assert.NotNull(v11.IdCliente);
        Assert.DoesNotContain(v11.IdCliente, sinEmail.Select(v => v.IdCliente));

        // Un email real que coincide con la ficha de otra persona tampoco la reutiliza: solo con el mismo nombre.
        var h12 = Reserva("H12", "Airbnb", new DateTime(2026, 6, 2), 2, 200m) with { TravellerName = "Jorge Sintético", TravellerEmail = "ana@ejemplo.test" };
        await importador.AplicarAsync("T01", [h12], _actor);
        var v12 = (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "H12");
        Assert.NotNull(v12.IdCliente);
        Assert.NotEqual(ventas[0].IdCliente, v12.IdCliente);
    }

    /// <summary>
    /// Parte de viajeros de Avaibook (facturacion/reservas 2026-12-14 09:38): cada reserva se cruza con su venta por fechas y nombre del
    /// titular; el documento va a la ficha del huésped; las facturas emitidas sin VeriFactu reciben el documento (la de más de 400 €
    /// pasa a completa) sin cambiar importes; la registrada con VeriFactu no se toca; un borrador de más de 400 € pasa a completa;
    /// una segunda pasada no cambia nada.
    /// </summary>
    [Fact]
    public async Task ElParteDeViajerosCompletaLasFichasYLasFacturasDeLosHuespedes()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F2'")) == 0)
                await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F2', 'Factura simplificada', False)");
            return 0;
        });
        var servicio = ServicioConHuespedes();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET FacturaAlHuesped = True, AlFacturar = 'VALIDAR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);
        await importador.AplicarAsync("T01", [Reserva("V0", "Airbnb", new DateTime(2026, 1, 2), 2, 100m)], _actor);
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AlojamientosAvaibook SET IdActivo = ? WHERE IdExterno = '377813'", idActivo));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM VentasPorFacturar WHERE IdExterno = 'V0'"));

        var reservas = new[]
        {
            Reserva("V1", "Airbnb", new DateTime(2026, 1, 5), 2, 300m) with { TravellerName = "Ana Sintética" },
            Reserva("V2", "Airbnb", new DateTime(2026, 1, 20), 6, 900m) with { TravellerName = "Luis Sintético" },
            Reserva("V4", "Airbnb", new DateTime(2026, 1, 28), 2, 200m) with { TravellerName = "Pia Prueba" },
        };
        await importador.AplicarAsync("T01", reservas, _actor);
        var emitidas = await servicio.FacturarAsync("T01", _actor);
        Assert.Equal(3, emitidas.Valor.Facturas.Count);
        Assert.All(emitidas.Valor.Facturas, x => Assert.True(x.Validada));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Facturas SET SinVeriFactu = (ImporteTotal <> 200)"));
        // Una reserva más, que queda en borrador, de 500 €.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET AlFacturar = 'BORRADOR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        await importador.AplicarAsync("T01", [Reserva("V3", "Airbnb", new DateTime(2026, 2, 2), 3, 500m) with { TravellerName = "Eva Supuesta" }], _actor);
        var borrador = Assert.Single((await servicio.FacturarAsync("T01", _actor)).Valor.Facturas);
        Assert.Equal("F2", (await Facturas().ObtenerAsync(borrador.IdFactura))!.TipoFactura);
        var totales = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdFactura, ImporteTotal, NumeroFactura FROM Facturas ORDER BY IdFactura",
            x => (x.Entero("IdFactura"), x.Decimal("ImporteTotal"), x.Texto("NumeroFactura"))));

        static ViajeroAvaibook Viajero(string nombre, string apellido, string? esp, string? ext, string? pais, string? nacimiento = null, string? municipio = null, string? cp = null) =>
            new(nombre, apellido, null, nacimiento is null ? null : DateTime.ParseExact(nacimiento, "yyyyMMdd", null), esp, ext, pais, municipio, cp);
        var parte = new[]
        {
            new ReservaViajerosAvaibook("AAAAAAAAA1", new DateTime(2026, 1, 5), new DateTime(2026, 1, 7),
                [Viajero("Ana", "Sintética", "12345678Z", null, "ESP", "19800101", "Castelldefels", "08860"), Viajero("Leo", "Sintético", null, null, null, "20150101")]),
            new ReservaViajerosAvaibook("AAAAAAAAA2", new DateTime(2026, 1, 20), new DateTime(2026, 1, 26), [Viajero("LUIS", "SINTETICO", null, "P1234567", "GBR")]),
            new ReservaViajerosAvaibook("AAAAAAAAA3", new DateTime(2026, 2, 2), new DateTime(2026, 2, 5), [Viajero("Eva", "Supuesta", null, "C7654321", "FRA")]),
            new ReservaViajerosAvaibook("AAAAAAAAA4", new DateTime(2026, 1, 28), new DateTime(2026, 1, 30), [Viajero("Pia", "Prueba", "87654321X", null, "ESP")]),
            new ReservaViajerosAvaibook("AAAAAAAAA5", new DateTime(2026, 3, 1), new DateTime(2026, 3, 3), [Viajero("Nadie", "Conocido", "11111111H", null, "ESP")]),
        };
        var r = await servicio.CompletarConViajerosAsync("T01", parte, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var c = r.Valor;
        Assert.Equal(5, c.Reservas);
        Assert.Equal(4, c.Cruzadas);
        Assert.Equal(4, c.Fichas);
        Assert.Equal(2, c.Facturas);
        Assert.Equal(1, c.PasanACompleta);
        Assert.Equal(1, c.Borradores);
        Assert.Contains("AAAAAAAAA5", Assert.Single(c.SinCruzar));
        Assert.Contains(c.Incidencias, i => i.Contains("VeriFactu"));

        // Fichas: documento, clase, país y población del titular; nada del niño.
        var ana = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT NIF, TipoIdentificacion, Pais, Poblacion, CodigoPostal FROM Terceros WHERE Nombre = 'Ana Sintética'",
            x => (x.Texto("NIF"), x.Texto("TipoIdentificacion"), x.Texto("Pais"), x.Texto("Poblacion"), x.Texto("CodigoPostal"))));
        Assert.Equal(("12345678Z", "NIF", "ESP", "Castelldefels", "08860"), ana);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Terceros WHERE Nombre LIKE 'Leo%'"));

        // Facturas emitidas: la de 300 € sigue simplificada con el documento; la de 900 € pasa a completa con el pasaporte y su país.
        async Task<(string? Tipo, string? Cif, string? Pais, int? TipoId, string? Poblacion, string? Historial, string? Libro)> FacturaDe(decimal total) =>
            await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
                "SELECT f.TipoFactura, f.CIF, f.PaisCliente, f.TipoIdentificacionCliente, f.PoblacionCliente, f.Historial, r.IdentificacionFiscalCliente FROM Facturas AS f " +
                "LEFT JOIN IVARepercutido AS r ON r.IdFactura = f.IdFactura WHERE f.ImporteTotal = ?",
                x => (x.Texto("TipoFactura")?.Trim(), x.Texto("CIF"), x.Texto("PaisCliente"), x.EnteroNulo("TipoIdentificacionCliente"), x.Texto("PoblacionCliente"), x.Texto("Historial"),
                    x.Texto("IdentificacionFiscalCliente")), total));
        var f300 = await FacturaDe(300m);
        Assert.Equal(("F2", "12345678Z", "ES", "Castelldefels", "12345678Z"), (f300.Tipo, f300.Cif, f300.Pais, f300.Poblacion, f300.Libro));
        Assert.Contains("parte de viajeros", f300.Historial);
        var f900 = await FacturaDe(900m);
        Assert.Equal(("F1", "P1234567", "GB", (int?)3, "P1234567"), (f900.Tipo, f900.Cif, f900.Pais, f900.TipoId, f900.Libro));
        Assert.Contains("pasa de simplificada a completa", f900.Historial);
        // La registrada con VeriFactu no se toca; el borrador de 500 € pasa a completo.
        Assert.Null((await FacturaDe(200m)).Cif);
        Assert.Equal("F1", (await Facturas().ObtenerAsync(borrador.IdFactura))!.TipoFactura);
        // Ni números ni importes cambian.
        Assert.Equal(totales, await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdFactura, ImporteTotal, NumeroFactura FROM Facturas ORDER BY IdFactura",
            x => (x.Entero("IdFactura"), x.Decimal("ImporteTotal"), x.Texto("NumeroFactura")))));

        var otra = (await servicio.CompletarConViajerosAsync("T01", parte, _actor)).Valor;
        Assert.Equal((4, 0, 0, 0), (otra.Cruzadas, otra.Fichas, otra.Facturas, otra.Borradores));

        // Con el código de Avaibook en la venta se cruza aunque las fechas no coincidan y del titular solo case el nombre de pila
        // (facturacion/reservas 2026-12-15 18:22).
        await importador.AplicarAsync("T01", [Reserva("V5", "Airbnb", new DateTime(2026, 3, 10), 2, 250m) with { TravellerName = "Rosa Sintética" }], _actor);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE VentasPorFacturar SET IdAvaibook = 'BBBBBBBBB1' WHERE IdExterno = 'V5'"));
        var porCodigo = (await servicio.CompletarConViajerosAsync("T01",
            [new ReservaViajerosAvaibook("bbbbbbbbb1", new DateTime(2026, 3, 11), new DateTime(2026, 3, 13), [Viajero("Rosa", "Ejemplo", null, "R1112223", "ITA"), Viajero("Tom", "Ejemplo", null, null, null)])],
            _actor)).Valor;
        Assert.Equal((1, 1), (porCodigo.Cruzadas, porCodigo.Fichas));
        Assert.Equal("R1112223", await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT NIF FROM Terceros WHERE Nombre = 'Rosa Sintética'")));
    }

    /// <summary>
    /// Corrección de las ventas que el email ficticio de Airbnb juntó en la ficha del primer huésped (facturacion/reservas
    /// 2026-12-04 13:40): cada venta, su factura simplificada sin VeriFactu y los apuntes de su asiento pasan a su huésped, sin
    /// cambiar importes ni cuenta; el email ficticio desaparece; una segunda pasada no hace nada.
    /// </summary>
    [Fact]
    public async Task CorregirHuespedesConEmailFicticioDevuelveCadaFacturaASuHuesped()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F2'")) == 0)
                await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F2', 'Factura simplificada', False)");
            return 0;
        });
        var servicio = ServicioConHuespedes();
        var airbnb = await OrigenAsync(servicio, "AIRBNB");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ReglasVenta SET FacturaAlHuesped = True, AlFacturar = 'VALIDAR' WHERE IdOrigenVenta = ?", airbnb.IdOrigenVenta));
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);
        await importador.AplicarAsync("T01", [Reserva("C0", "Airbnb", new DateTime(2026, 1, 2), 2, 100m)], _actor);
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AlojamientosAvaibook SET IdActivo = ? WHERE IdExterno = '377813'", idActivo));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM VentasPorFacturar WHERE IdExterno = 'C0'"));

        const string ficticio = "no_email_from_airbnb@guest.airbnb.com";
        var reservas = new[]
        {
            Reserva("C1", "Airbnb", new DateTime(2026, 1, 5), 2, 300m) with { TravellerName = "Meli Inventada", TravellerEmail = ficticio },
            Reserva("C2", "Airbnb", new DateTime(2026, 1, 12), 3, 350m) with { TravellerName = "Tim Ficticio", TravellerEmail = ficticio },
            Reserva("C3", "Airbnb", new DateTime(2026, 1, 20), 6, 900m) with { TravellerName = "Amina Supuesta", TravellerEmail = ficticio },
        };
        await importador.AplicarAsync("T01", reservas, _actor);
        var facturado = await servicio.FacturarAsync("T01", _actor, (await servicio.ListarAsync("T01")).Where(v => v.IdExterno is "C1" or "C2" or "C3").Select(v => v.IdVentaPorFacturar).ToHashSet());
        Assert.True(facturado.Valor.SinIncidencias, string.Join(" | ", facturado.Valor.Incidencias));
        Assert.All(facturado.Valor.Facturas, x => Assert.True(x.Validada));
        var ventas = (await servicio.ListarAsync("T01")).Where(v => v.IdExterno is "C1" or "C2" or "C3").OrderBy(v => v.IdExterno).ToList();
        var idMeli = ventas[0].IdCliente!.Value;
        Assert.All(ventas, v => Assert.NotNull(v.IdFactura));

        // Lo que hizo el programa antes del arreglo: todas en la ficha de Meli, con su nombre en la factura y en los apuntes.
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Terceros SET Email = ? WHERE IdTercero = (SELECT IdTercero FROM Clientes WHERE IdCliente = ?)", ficticio, idMeli);
            foreach (var v in ventas.Skip(1))
            {
                var nombre = v.Titular!;
                await s.EjecutarAsync("UPDATE VentasPorFacturar SET IdCliente = ?, EmailTitular = ? WHERE IdVentaPorFacturar = ?", idMeli, ficticio, v.IdVentaPorFacturar);
                await s.EjecutarAsync("UPDATE Facturas SET IdCliente = ?, Nombre = 'Meli Inventada', RazonSocial = 'Meli Inventada', EmailCliente = ?, SinVeriFactu = True WHERE IdFactura = ?", idMeli, ficticio, v.IdFactura);
                var asiento = Convert.ToInt32(await s.EscalarAsync("SELECT IdAsientoContable FROM Facturas WHERE IdFactura = ?", v.IdFactura));
                await s.EjecutarAsync("UPDATE Apuntes SET Descripcion = Descripcion & ' - Meli Inventada' WHERE IdAsiento = ?", asiento);
                await s.EjecutarAsync("UPDATE Apuntes SET IdCliente = ? WHERE IdAsiento = ? AND IdCliente IS NOT NULL", idMeli, asiento);
                await s.EjecutarAsync("UPDATE IVARepercutido SET IdCliente = ?, NombreCliente = 'Meli Inventada' WHERE IdFactura = ?", idMeli, v.IdFactura);
            }
            await s.EjecutarAsync("UPDATE VentasPorFacturar SET EmailTitular = ? WHERE IdVentaPorFacturar = ?", ficticio, ventas[0].IdVentaPorFacturar);
            await s.EjecutarAsync("UPDATE Facturas SET SinVeriFactu = True WHERE IdFactura = ?", ventas[0].IdFactura);
            return 0;
        });
        var totales = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdFactura, ImporteTotal FROM Facturas ORDER BY IdFactura", x => (x.Entero("IdFactura"), x.Decimal("ImporteTotal"))));
        var sumas = await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) AS D, SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)) AS H, CuentaContable FROM Apuntes GROUP BY CuentaContable ORDER BY CuentaContable",
            x => (x.Texto("CuentaContable"), x.Decimal("D"), x.Decimal("H"))));

        var r = await servicio.CorregirHuespedesConEmailFicticioAsync("T01", _actor);
        Assert.Empty(r.Incidencias);
        Assert.Equal(2, r.Ventas);
        Assert.Equal(2, r.Facturas);
        // Sus fichas ya existían (las dio de alta la importación con el arreglo): se reutilizan por el nombre completo.
        Assert.Equal(0, r.Altas);
        Assert.True(r.Apuntes >= 2);

        var despues = (await servicio.ListarAsync("T01")).Where(v => v.IdExterno is "C1" or "C2" or "C3").OrderBy(v => v.IdExterno).ToList();
        Assert.Equal(3, despues.Select(v => v.IdCliente).Distinct().Count());
        Assert.Equal(ventas.Select(v => v.IdCliente), despues.Select(v => v.IdCliente));
        Assert.All(despues, v => Assert.Null(v.EmailTitular));
        foreach (var v in despues)
        {
            var fac = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT IdCliente, Nombre, RazonSocial, EmailCliente, IdAsientoContable, Historial FROM Facturas WHERE IdFactura = ?",
                x => (Cliente: x.EnteroNulo("IdCliente"), Nombre: x.Texto("Nombre"), Razon: x.Texto("RazonSocial"), Email: x.Texto("EmailCliente"), Asiento: x.Entero("IdAsientoContable"), Historial: x.Texto("Historial")), v.IdFactura));
            Assert.Equal(v.IdCliente, fac.Cliente);
            Assert.Equal(v.Titular, fac.Nombre);
            Assert.Equal(v.Titular, fac.Razon);
            Assert.Null(fac.Email);
            if (v.IdExterno == "C1") continue;
            Assert.Contains("Destinatario corregido: Meli Inventada → " + v.Titular, fac.Historial);
            Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Apuntes WHERE IdAsiento = ? AND Descripcion LIKE '%Meli Inventada%'", fac.Asiento));
            Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Apuntes WHERE IdAsiento = ? AND IdCliente = ?", fac.Asiento, idMeli));
            Assert.True(await Contar("SELECT COUNT(*) FROM RegistroCambiosApuntes WHERE IdAsiento = ?", fac.Asiento) > 0);
            // El libro de IVA repercutido también pasa al huésped (propietario 2026-12-16 18:44).
            Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVARepercutido WHERE IdFactura = ? AND IdCliente = ? AND NombreCliente = ?", v.IdFactura, v.IdCliente, v.Titular));
        }
        // Ni importes ni cuentas cambian: cada factura suma lo mismo y cada cuenta tiene el mismo debe y haber.
        Assert.Equal(totales, await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdFactura, ImporteTotal FROM Facturas ORDER BY IdFactura", x => (x.Entero("IdFactura"), x.Decimal("ImporteTotal")))));
        Assert.Equal(sumas, await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT SUM(IIF(ImporteDebe IS NULL, 0, ImporteDebe)) AS D, SUM(IIF(ImporteHaber IS NULL, 0, ImporteHaber)) AS H, CuentaContable FROM Apuntes GROUP BY CuentaContable ORDER BY CuentaContable",
            x => (x.Texto("CuentaContable"), x.Decimal("D"), x.Decimal("H")))));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Terceros WHERE Email = ?", ficticio));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Facturas WHERE EmailCliente = ?", ficticio));

        var otra = await servicio.CorregirHuespedesConEmailFicticioAsync("T01", _actor);
        Assert.Equal(0, otra.Ventas);
        Assert.Equal(0, otra.EmailsQuitados);

        // Los que se corrigieron antes del arreglo: la migración del esquema 124 pone en el libro el cliente y el nombre de la factura, una sola vez.
        var c2 = despues[1];
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE IVARepercutido SET IdCliente = ?, NombreCliente = 'Meli Inventada' WHERE IdFactura = ?", idMeli, c2.IdFactura));
        var paso = ProConta.Datos.Esquema.Migraciones.MigracionesVentas.ClienteLibroIva.Pasos.Single();
        Assert.Single(await Bd.EjecutarAsync(ProConta.Datos.Esquema.Migraciones.CorreccionNombreLibro.CalcularAsync));
        Assert.False(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await Bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ProConta.Datos.Esquema.Migraciones.ContextoMigracion.Vacio); return true; });
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM IVARepercutido WHERE IdFactura = ? AND IdCliente = ? AND NombreCliente = ?", c2.IdFactura, c2.IdCliente, c2.Titular));
        Assert.True(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
    }

    // ------------------------------------------------------------ impuesto turístico (facturacion/reservas/impuesto-turistico 2026-12-14)

    [Fact]
    public async Task ReimportarDelApiTraeLasPersonasSinTocarImportesNiMenoresNiLoApuntadoAMano()
    {
        await PrepararAsync();
        var servicio = Servicio();
        await OrigenAsync(servicio, "AIRBNB");
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO AlojamientosAvaibook (IdSociedad, IdExterno, IdActivo, Activo) VALUES ('T01', '377813', ?, True)", idActivo));
        var importador = new ImportadorAvaibook(Bd, servicio, new SinRed(), reloj: _reloj);

        // Importadas antes de leer numberOfguests: sin personas.
        var a1 = Reserva("A1", "Airbnb", new DateTime(2026, 1, 2), 4, 1100m);
        var a2 = Reserva("A2", "Airbnb", new DateTime(2026, 1, 13), 3, 600m);
        Assert.Equal(2, (await importador.AplicarAsync("T01", [a1, a2], _actor)).Nuevas);
        var f = await servicio.FacturarAsync("T01", _actor);
        Assert.True(f.EsCorrecto, f.Error?.ToString());
        var antes = (await servicio.ListarAsync("T01")).ToDictionary(v => v.IdExterno!);
        Assert.All(antes.Values, v => Assert.Null(v.Personas));

        // Menores y personas apuntadas a mano en A2.
        var g = await servicio.GuardarOcupacionAsync(antes["A2"].IdVentaPorFacturar, 2, 1, false, null, _actor);
        Assert.True(g.EsCorrecto, g.Error?.ToString());

        // Reimportación con numberOfguests: A1 (facturada) las recibe sin contar como cambio; A2 conserva lo suyo.
        var r = await importador.AplicarAsync("T01", [a1 with { NumberOfGuests = 3 }, a2 with { NumberOfGuests = 2 }], _actor);
        Assert.Equal(0, r.Nuevas);
        Assert.Empty(r.Incidencias);
        var despues = (await servicio.ListarAsync("T01")).ToDictionary(v => v.IdExterno!);
        Assert.Equal(3, despues["A1"].Personas);
        Assert.Equal(OrigenOcupacion.Avaibook, despues["A1"].OrigenPersonas);
        Assert.Null(despues["A1"].Menores);
        Assert.Equal(antes["A1"].Importe, despues["A1"].Importe);
        Assert.Equal(antes["A1"].Huella, despues["A1"].Huella);
        Assert.Equal(antes["A1"].IdFactura, despues["A1"].IdFactura);
        Assert.Equal(2, despues["A2"].Personas);
        Assert.Equal(OrigenOcupacion.Mano, despues["A2"].OrigenPersonas);
        Assert.Equal(1, despues["A2"].Menores);
        Assert.Equal(OrigenOcupacion.Mano, despues["A2"].OrigenMenores);

        // Si Avaibook cambia después el número de A2, no se pisa lo apuntado a mano: queda la incidencia.
        r = await importador.AplicarAsync("T01", [a1 with { NumberOfGuests = 3 }, a2 with { NumberOfGuests = 4 }], _actor);
        var a2Final = (await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "A2");
        Assert.Equal(2, a2Final.Personas);
        Assert.Equal(4, a2Final.PersonasAvaibook);
        Assert.Contains(ServicioVentas.TextoIncidenciaPersonas, a2Final.Incidencia);
        Assert.Contains(r.Incidencias, i => i.Contains(ServicioVentas.TextoIncidenciaPersonas));
        // Al revisarla en la ficha, la incidencia se va.
        Assert.True((await servicio.GuardarOcupacionAsync(a2Final.IdVentaPorFacturar, 4, 1, false, null, _actor)).EsCorrecto);
        Assert.Null((await servicio.ListarAsync("T01")).Single(v => v.IdExterno == "A2").Incidencia);
    }

    [Fact]
    public async Task ElInformeDelSemestreLeeLasTarifasYElMunicipioDelPisoYSeMarcaPresentado()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var origen = await OrigenAsync(servicio, "AIRBNB");
        var idActivo = await ActivoAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO ActivosInmuebles (IdActivo, Municipio) VALUES (?, ?)", idActivo, "CASTELLDEFELS"));
        // Las tarifas sembradas por la migración: 1,75 desde el 1/4/2026 y 1,75 + 1,75 desde el 1/10/2026.
        Assert.True(await Contar("SELECT COUNT(*) FROM ImpuestoTuristicoTarifas") >= 2);
        foreach (var (entrada, noches, personas, menores) in new[] { (new DateTime(2026, 10, 3), 10, 3, 1), (new DateTime(2026, 11, 20), 2, 2, 0) })
        {
            var v = new VentaPorFacturar
            {
                IdSociedad = "T01", IdOrigenVenta = origen.IdOrigenVenta, IdActivo = idActivo, FechaReferencia = entrada, FechaFin = entrada.AddDays(noches), Cantidad = noches,
                Importe = 100m, Titular = "Huésped Sintético",
            };
            var g = await servicio.GuardarAsync(v, _actor);
            Assert.True(g.Guardada, string.Join(" | ", g.Incidencias.Select(i => i.Mensaje)));
            Assert.True((await servicio.GuardarOcupacionAsync(g.Venta!.IdVentaPorFacturar, personas, menores, false, null, _actor)).EsCorrecto);
        }
        var reloj = new RelojFijo(new DateTime(2027, 4, 5, 10, 0, 0));
        var impuesto = new ServicioImpuestoTuristico(Bd, reloj: reloj);
        var semestre = SemestreTuristico.De(new DateTime(2026, 10, 1));
        var informe = (await impuesto.InformeAsync("T01", semestre)).Valor;
        Assert.Equal(2, informe.Reservas);
        Assert.Equal(18, informe.Estancias);
        Assert.Equal(31.50m, informe.Cuota);
        Assert.Equal(31.50m, informe.Recargo);
        Assert.Equal("Castelldefels", informe.Pisos.Single().Municipio);

        // Dentro del plazo avisa; marcado como presentado, deja de avisar; desmarcado, vuelve.
        Assert.Equal(63.00m, (await impuesto.AvisoAsync("T01"))!.Total);
        Assert.True((await impuesto.MarcarPresentadoAsync("T01", semestre, new DateTime(2027, 4, 2), informe.Total, _actor)).EsCorrecto);
        Assert.True((await impuesto.InformeAsync("T01", semestre)).Valor.Presentado);
        Assert.Null(await impuesto.AvisoAsync("T01"));
        Assert.False((await impuesto.MarcarPresentadoAsync("T01", semestre, new DateTime(2027, 5, 1), informe.Total, _actor)).EsCorrecto);
        Assert.True((await impuesto.MarcarPresentadoAsync("T01", semestre, null, null, _actor)).EsCorrecto);
        Assert.NotNull(await impuesto.AvisoAsync("T01"));
    }
}
