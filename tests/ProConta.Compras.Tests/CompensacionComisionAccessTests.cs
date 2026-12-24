using ProConta.Compras.Facturas;
using ProConta.Compras.Proveedores;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;
using static ProConta.Compras.Tests.Documentos;

namespace ProConta.Compras.Tests;

/// <summary>
/// Compensación de la comisión de las plataformas (facturacion/reservas/compensacion-comision y su pantalla) contra una copia con datos sintéticos:
/// exportar la factura de comisión ya no la compensa; la pantalla la reparte entre las facturas de venta de la plataforma y graba un asiento con un
/// apunte de la 410 (documento: la factura de compra) y uno de la 430 por factura de venta (documento: su número). Deshacer, re-exportar con otro
/// importe y deshacer la exportación la quitan; un trimestre cerrado no se toca (contra-asiento en el lote siguiente); las compensaciones antiguas
/// (sin reparto) se sustituyen en un solo paso.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class CompensacionComisionAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("Pruebas");
    private readonly RelojFijo _reloj = new(new DateTime(2026, 8, 20, 10, 0, 0));

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private sealed class RelojFijo(DateTime ahora) : IReloj
    {
        public DateTime Ahora => ahora;
    }

    private ContabilizadorCompras Servicio()
    {
        var cuentas = new CatalogoCuentasAccess(Bd);
        return new ContabilizadorCompras(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), cuentas, new ServicioRoles(Bd, cuentas), _reloj);
    }

    private CompensacionComision Compensacion() => new(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), _reloj);
    private int _serie;
    private int _origen;

    private Task TrimestreAsync(int trimestre) =>
        Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET TrimestreActivo = ? WHERE IdSociedadEjercicio = ?", trimestre, 9001));

    private async Task EmpresaAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética", NifSociedad);
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await DatosSinteticos.TiposIvaAsync(Bd, 21m);
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE SociedadesEjercicios SET TrimestreActivo = ?, CuentaRedondeoGastos = ?, CuentaRedondeoIngresos = ?, CuentaIVAInversionSujetoPasivoSoportado = ?, CuentaIVAInversionSujetoPasivoRepercutido = ? " +
            "WHERE IdSociedadEjercicio = ?", 3, "6690000", "7690000", "4720021", "4770021", 9001));
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var (codigo, nombre, imputable) in new[]
        {
            ("400", "Proveedores", false), ("410", "Acreedores", false), ("430", "Clientes", false), ("6230000", "Comisiones", true),
            ("4720021", "IVA soportado 21 %", true), ("4770021", "IVA repercutido 21 %", true), ("6690000", "Redondeo negativo", true), ("7690000", "Redondeo positivo", true),
            ("4300001", "Plataforma Ficticia Ltd.", true),
        })
            Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre, EsImputable: imputable))).EsCorrecto);
    }

    /// <summary>
    /// Acreedor sintético (410) y, si se pide, el rol de cliente del mismo tercero con la 4300001 y una regla de venta que lo usa: una plataforma.
    /// </summary>
    private async Task<ProveedorCreado> PlataformaAsync(bool esPlataforma = true, bool reglaActiva = true)
    {
        var cuentas = new CatalogoCuentasAccess(Bd);
        var roles = new ServicioRoles(Bd, cuentas);
        var alta = new ServicioAltaProveedorCompra(Bd, new RepositorioTercerosAccess(Bd), roles, cuentas, null, _actor);
        var prov = await alta.AltaAsync(_ctx, new DatosAltaProveedor(NifProveedor, "Plataforma Ficticia Ltd."));
        Assert.True(prov.EsCorrecto, prov.Error?.ToString());
        if (!esPlataforma) return prov.Valor;
        var cliente = await roles.AsegurarClienteAsync(prov.Valor.IdTercero);
        Assert.True(cliente.EsCorrecto, cliente.Error?.ToString());
        var identidad = (await cuentas.ResolverAsync(_ctx, "4300001")).Valor.IdIdentidadContable;
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM CuentasClientesSociedad WHERE IdCliente = ? AND IdSociedad = ?", cliente.Valor, "T01");
            await s.EjecutarAsync("INSERT INTO CuentasClientesSociedad (IdCliente, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)", cliente.Valor, "T01", "CLIENTE", identidad);
            await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, TextosImportacion, EsDirecta, Activo) VALUES (?, ?, ?, ?, ?, ?)",
                "T01", "FICTICIA", "Ficticia", "Ficticia", false, true);
            var origen = _origen = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta"));
            await s.EjecutarAsync("INSERT INTO ReglasVenta (IdSociedad, IdOrigenVenta, IdCliente, Activa, Agrupar, AlFacturar) VALUES (?, ?, ?, ?, ?, ?)",
                "T01", origen, cliente.Valor, reglaActiva, "MENSUAL", "BORRADOR");
            return true;
        });
        return prov.Valor;
    }

    /// <summary>Factura de comisión con inversión del sujeto pasivo, como las de las plataformas: a la 410 va el total.</summary>
    private async Task<FacturaCompra> FacturaAsync(ProveedorCreado prov, decimal total = 66.19m, string letra = "a", DateTime? fecha = null)
    {
        var f = new FacturaCompra
        {
            Ejercicio = _ctx, RutaPdf = @$"X:\Soc\2026\Proveedores\Ficticia\{letra}.pdf", Md5 = new string(letra[0], 32), Carpeta = "Ficticia",
            IdProveedor = prov.IdProveedor, CuentaContableProveedor = prov.Cuenta, NifProveedor = NifProveedor, NumeroFactura = "COM-" + letra,
            Fecha = fecha ?? new DateTime(2026, 7, 25), Concepto = "Comisión", BaseImponible = total, CuotaIva = 0m, ImporteTotal = total,
            CuentaGasto = "6230000", Producto = ProductoCompra.Servicios, InversionSujetoPasivo = true,
        };
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, total, 0m));
        var id = await Bd.EnTransaccionAsync(s => RepositorioFacturasCompra.InsertarAsync(s, f, _reloj.Ahora));
        Assert.True(id.EsCorrecto, id.Error?.ToString());
        return (await Bd.EjecutarAsync(s => RepositorioFacturasCompra.CargarAsync(s, id.Valor)))!;
    }

    private Task<FacturaCompra> RecargarAsync(int id) => Bd.EjecutarAsync(async s => (await RepositorioFacturasCompra.CargarAsync(s, id))!);

    private async Task<decimal> SaldoAsync(string cuenta) => Convert.ToDecimal(await Bd.EjecutarAsync(s => s.EscalarAsync(
        "SELECT IIf(IsNull(SUM(p.ImporteDebe)), 0, SUM(p.ImporteDebe)) - IIf(IsNull(SUM(p.ImporteHaber)), 0, SUM(p.ImporteHaber)) FROM Apuntes AS p INNER JOIN Asientos AS a " +
        "ON a.IdAsiento = p.IdAsiento WHERE a.IdSociedadEjercicio = ? AND p.CuentaContable = ?", 9001, cuenta)));

    private async Task<IReadOnlyList<int>> CompensacionesAsync(int idRegistro) => await Bd.EjecutarAsync(s => s.ConsultarAsync(
        "SELECT IdAsiento FROM Asientos WHERE MotorPropietario = ? AND CodigoProceso = ? AND (ClaveEjecucion = ? OR ClaveEjecucion LIKE ?) ORDER BY IdAsiento",
        f => f.Entero("IdAsiento"), AsientoCompra.MotorPropietario, CompensacionComision.CodigoProceso, idRegistro.ToString(), idRegistro + ".%"));

    private async Task<FacturaCompra> ExportarAsync(FacturaCompra f, string? contiene = null)
    {
        var r = await Servicio().ExportarAsync(f, _actor, new OpcionesExportacion(EsProveedor: false));
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        if (contiene is not null) Assert.Contains(contiene, r.Valor.Aviso, StringComparison.Ordinal);
        return await RecargarAsync(f.IdRegistro);
    }


    /// <summary>Serie, estado validado y tipo F1 para las facturas de venta sintéticas.</summary>
    private Task SerieVentasAsync() => Bd.EjecutarAsync(async s =>
    {
        if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = 1")) == 0)
            await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", (byte)1, "Validada", false, false);
        if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = 'F1'")) == 0)
            await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES ('F1', 'Factura', False)");
        await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
            9001, "Facturas 2026", 1, 99999, "V", false, true);
        _serie = await s.UltimoIdAsync();
        return 0;
    });

    /// <summary>Factura de venta validada de la plataforma (cliente de la regla) con una reserva de la comisión y las fechas dadas.</summary>
    private Task<int> VentaAsync(string numero, decimal total, decimal comision, DateTime entrada, DateTime salida) => Bd.EjecutarAsync(async s =>
    {
        var cliente = Convert.ToInt32(await s.EscalarAsync("SELECT TOP 1 IdCliente FROM ReglasVenta ORDER BY IdReglaVenta"));
        await s.EjecutarAsync("INSERT INTO Facturas (IdSociedadEjercicio, IdSerie, NumeroFactura, Nombre, Descripcion, EstadoFactura, TipoFactura, FechaCreacion, FechaFactura, ImporteTotal, IdCliente) " +
            "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", 9001, _serie, numero, "Huésped sintético", "Reserva", (byte)1, "F1", salida, salida, total, cliente);
        var id = await s.UltimoIdAsync();
        await s.EjecutarAsync("INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, IdActivo, FechaReferencia, FechaFin, Cantidad, Importe, Comision, Referencia, Anulada, FacturadaFuera, IdFactura, Fuente, IdExterno, FechaAlta, Version) " +
            "VALUES ('T01', ?, ?, ?, ?, 1, ?, ?, ?, False, False, ?, 'MANUAL', ?, ?, 0)", _origen, DBNull.Value, entrada, salida, total, comision, "R-" + numero, id, "X" + numero, _reloj.Ahora);
        return id;
    });

    private Task<IReadOnlyList<RepartoComision>> RepartoAsync(int idRegistro) => Bd.EjecutarAsync(s => s.ConsultarAsync(
        "SELECT IdRegistro, IdFactura, Importe FROM RepartosComision WHERE IdRegistro = ? ORDER BY IdFactura",
        f => new RepartoComision(f.Entero("IdRegistro"), f.Entero("IdFactura"), f.Decimal("Importe")), idRegistro));

    private async Task<DatosCompensacionPlataforma> LeerAsync(ProveedorCreado prov) => (await Compensacion().LeerAsync(_ctx, prov.IdProveedor))!;

    /// <summary>Compensación grabada antes de la pantalla: un asiento 410/430 con la factura de compra en los dos apuntes y sin reparto.</summary>
    private async Task<int> CompensacionAntiguaAsync(FacturaCompra f, ProveedorCreado prov, DateTime fecha)
    {
        var a = new Asiento(_ctx, fecha, "Compensación comisión Plataforma Ficticia Ltd. fra. " + f.NumeroFactura);
        var d = Apunte.AlDebe(prov.Cuenta, f.ImporteTotal ?? 0m, a.Descripcion);
        d.NumeroDocumento = f.NumeroFactura;
        var h = Apunte.AlHaber("4300001", f.ImporteTotal ?? 0m, a.Descripcion);
        h.NumeroDocumento = f.NumeroFactura;
        a.Apuntes.Add(d);
        a.Apuntes.Add(h);
        var r = await new MotorAsientosAccess(Bd, reloj: _reloj).ReemplazarLoteAsync(_ctx, CompensacionComision.Lote(f.IdRegistro, 0), [a], _actor, "Compensación antigua");
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor[0];
    }

    [Fact]
    public async Task Una_reserva_de_la_plataforma_facturada_a_su_propio_cliente_sale_y_se_compensa_contra_su_430()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 300m, 45m, new DateTime(2026, 6, 2), new DateTime(2026, 6, 5));
        // La reserva 2 es de la misma plataforma (su origen de venta), pero facturada a un cliente propio con la 4300002.
        var v2 = await VentaAsync("2", 200m, 21.19m, new DateTime(2026, 6, 10), new DateTime(2026, 6, 12));
        var cuentas = new CatalogoCuentasAccess(Bd);
        Assert.True((await cuentas.AltaAsync(_ctx, new AltaCuenta("4300002", "Cliente propio ficticio", EsImputable: true))).EsCorrecto);
        var identidad = (await cuentas.ResolverAsync(_ctx, "4300002")).Valor.IdIdentidadContable;
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO Terceros (Nombre, Activo, Version) VALUES (?, ?, ?)", "Cliente propio ficticio", true, 0);
            var t = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo) VALUES (?, ?, ?)", t, t, true);
            await s.EjecutarAsync("INSERT INTO CuentasClientesSociedad (IdCliente, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)", t, "T01", "CLIENTE", identidad);
            await s.EjecutarAsync("UPDATE Facturas SET IdCliente = ? WHERE IdFactura = ?", t, v2);
            return 0;
        });
        var f = await ExportarAsync(await FacturaAsync(prov));

        var datos = await LeerAsync(prov);
        Assert.Equal("4300002", datos.Ventas.Single(v => v.IdFactura == v2).Cuenta430);
        Assert.Equal("4300001", datos.Ventas.Single(v => v.IdFactura == v1).Cuenta430);

        var r = await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 45m), new LineaCruce(v2, 21.19m)], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(-45m, await SaldoAsync("4300001"));
        Assert.Equal(-21.19m, await SaldoAsync("4300002"));
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
    }

    [Fact]
    public async Task Exportar_la_comision_ya_no_la_compensa_y_queda_como_propuesta_segura()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var venta = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));

        Assert.Empty(await CompensacionesAsync(f.IdRegistro));
        Assert.Equal(-66.19m, await SaldoAsync(prov.Cuenta));
        var pendiente = Assert.Single(await Compensacion().PendientesAsync("T01", 9001));
        Assert.Equal(66.19m, pendiente.Importe);
        Assert.False(pendiente.Antigua);

        var datos = await LeerAsync(prov);
        var comision = Assert.Single(datos.Comisiones);
        Assert.Equal(EstadoComision.SinCompensar, comision.Estado);
        Assert.Equal(66.19m, comision.Importe);
        var v = Assert.Single(datos.Ventas);
        Assert.Equal("V1", v.Numero);
        Assert.Equal(66.19m, v.Prevista);
        Assert.Equal(EstadoVenta.SinCobroNiComision, v.Estado);
        var propuesta = Assert.Single(ReglasPropuestaComision.Proponer(datos));
        Assert.Equal(ConfianzaCruce.Segura, propuesta.Confianza);
        Assert.Equal(venta, Assert.Single(propuesta.Lineas).IdFactura);
    }

    [Fact]
    public async Task Compensar_graba_un_apunte_de_la_410_y_uno_de_la_430_por_factura_de_venta_con_su_numero()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 300m, 45m, new DateTime(2026, 6, 2), new DateTime(2026, 6, 5));
        var v2 = await VentaAsync("2", 200m, 21.19m, new DateTime(2026, 6, 10), new DateTime(2026, 6, 12));
        var f = await ExportarAsync(await FacturaAsync(prov));

        var r = await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 45m), new LineaCruce(v2, 21.19m)], _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var asiento = (await new MotorAsientosAccess(Bd).ObtenerAsync(Assert.Single(await CompensacionesAsync(f.IdRegistro))))!;
        Assert.Equal(asiento.TotalDebe, asiento.TotalHaber);
        Assert.Equal(new DateTime(2026, 7, 25), asiento.FechaContable);
        Assert.Equal("Compensación comisión Plataforma Ficticia Ltd. fra. COM-a", asiento.Descripcion);
        var a410 = Assert.Single(asiento.Apuntes, a => a.CodigoCuenta == prov.Cuenta);
        Assert.Equal(66.19m, a410.Debe.Valor);
        Assert.Equal("COM-a", a410.NumeroDocumento);
        var a430 = asiento.Apuntes.Where(a => a.CodigoCuenta == "4300001").OrderBy(a => a.NumeroDocumento).ToList();
        Assert.Equal(["V1", "V2"], a430.Select(a => a.NumeroDocumento));
        Assert.Equal([45m, 21.19m], a430.Select(a => a.Haber.Valor));
        Assert.NotNull(asiento.IdPlantilla);
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(-66.19m, await SaldoAsync("4300001"));
        Assert.Equal([45m, 21.19m], (await RepartoAsync(f.IdRegistro)).Select(x => x.Importe));
        Assert.Empty(await Compensacion().PendientesAsync("T01", 9001));

        var datos = await LeerAsync(prov);
        Assert.Equal(EstadoComision.Compensada, Assert.Single(datos.Comisiones).Estado);
        Assert.Equal(45m, datos.Ventas.Single(v => v.IdFactura == v1).Compensado);
        Assert.Empty(ReglasPropuestaComision.Proponer(datos));

        // Compensarla otra vez no duplica: hay que deshacerla antes.
        var otra = await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 10m)], _actor);
        Assert.False(otra.EsCorrecto);
        Assert.Equal("Compensacion.YaCompensada", otra.Errores[0].Codigo);
        Assert.Single(await CompensacionesAsync(f.IdRegistro));
    }

    [Fact]
    public async Task Un_reparto_parcial_deja_el_resto_en_la_410_y_no_se_puede_repartir_de_mas()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 300m, 45m, new DateTime(2026, 6, 2), new DateTime(2026, 6, 5));
        var f = await ExportarAsync(await FacturaAsync(prov));

        var demas = await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 70m)], _actor);
        Assert.False(demas.EsCorrecto);
        Assert.Equal("Compensacion.Excede", demas.Errores[0].Codigo);

        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 45m)], _actor)).EsCorrecto);
        Assert.Equal(-21.19m, await SaldoAsync(prov.Cuenta));
        var c = Assert.Single((await LeerAsync(prov)).Comisiones);
        Assert.Equal(EstadoComision.Parcial, c.Estado);
        Assert.Equal(21.19m, c.SinCompensar);
    }

    [Fact]
    public async Task Deshacer_la_compensacion_borra_el_asiento_y_el_reparto()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor)).EsCorrecto);

        var r = await Compensacion().DeshacerAsync(f.IdRegistro, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Empty(await CompensacionesAsync(f.IdRegistro));
        Assert.Empty(await RepartoAsync(f.IdRegistro));
        Assert.Equal(-66.19m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(0m, await SaldoAsync("4300001"));
        Assert.Single(await Compensacion().PendientesAsync("T01", 9001));
    }

    [Fact]
    public async Task Deshacer_en_un_trimestre_cerrado_anula_con_contra_asiento()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor)).EsCorrecto);
        var primera = Assert.Single(await CompensacionesAsync(f.IdRegistro));

        await TrimestreAsync(4);
        var r = await Compensacion().DeshacerAsync(f.IdRegistro, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("contra-asiento", r.Valor, StringComparison.Ordinal);
        var ids = await CompensacionesAsync(f.IdRegistro);
        Assert.Equal(2, ids.Count);
        Assert.Equal(primera, ids[0]);
        var contra = (await new MotorAsientosAccess(Bd).ObtenerAsync(ids[1]))!;
        Assert.StartsWith(CompensacionComision.PrefijoAnulacion, contra.Descripcion, StringComparison.Ordinal);
        Assert.Equal(new DateTime(2026, 10, 1), contra.FechaContable);
        Assert.Equal("V1", contra.Apuntes.Single(a => a.CodigoCuenta == "4300001").NumeroDocumento);
        Assert.Empty(await RepartoAsync(f.IdRegistro));
        Assert.Equal(-66.19m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(EstadoComision.SinCompensar, Assert.Single((await LeerAsync(prov)).Comisiones).Estado);

        // Compensarla de nuevo va en la misma generación del lote, después del contra-asiento (el día 1 del trimestre activo).
        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor)).EsCorrecto);
        ids = await CompensacionesAsync(f.IdRegistro);
        Assert.Equal(3, ids.Count);
        Assert.Equal(new DateTime(2026, 10, 1), (await new MotorAsientosAccess(Bd).ObtenerAsync(ids[2]))!.FechaContable);
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
    }

    [Fact]
    public async Task Una_compensacion_antigua_sale_sin_factura_de_venta_y_se_sustituye_en_un_solo_paso()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        var antigua = await CompensacionAntiguaAsync(f, prov, new DateTime(2026, 7, 25));

        var datos = await LeerAsync(prov);
        var c = Assert.Single(datos.Comisiones);
        Assert.Equal(EstadoComision.SinFacturaVenta, c.Estado);
        Assert.Equal(66.19m, c.SinCompensar);
        Assert.Equal(antigua, c.IdAsientoCompensacion);
        Assert.True(Assert.Single(await Compensacion().PendientesAsync("T01", 9001)).Antigua);
        var propuesta = Assert.Single(ReglasPropuestaComision.Proponer(datos));
        Assert.Equal(ConfianzaCruce.Segura, propuesta.Confianza);

        var r = await Compensacion().CompensarAsync(f.IdRegistro, propuesta.Lineas, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains($"sustituye a su compensación antigua (asiento {antigua})", r.Valor, StringComparison.Ordinal);
        var nuevo = (await new MotorAsientosAccess(Bd).ObtenerAsync(Assert.Single(await CompensacionesAsync(f.IdRegistro))))!;
        Assert.Equal("V1", nuevo.Apuntes.Single(a => a.CodigoCuenta == "4300001").NumeroDocumento);
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(-66.19m, await SaldoAsync("4300001"));
        Assert.Equal(EstadoComision.Compensada, Assert.Single((await LeerAsync(prov)).Comisiones).Estado);
        Assert.Empty(await Compensacion().PendientesAsync("T01", 9001));
        _ = v1;
    }

    [Fact]
    public async Task Una_compensacion_antigua_de_un_trimestre_cerrado_se_anula_y_se_rehace_en_el_lote_siguiente()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        var antigua = await CompensacionAntiguaAsync(f, prov, new DateTime(2026, 7, 25));
        await TrimestreAsync(4);

        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor)).EsCorrecto);
        var ids = await CompensacionesAsync(f.IdRegistro);
        Assert.Equal(3, ids.Count);
        Assert.Equal(antigua, ids[0]);
        var motor = new MotorAsientosAccess(Bd);
        Assert.StartsWith(CompensacionComision.PrefijoAnulacion, (await motor.ObtenerAsync(ids[1]))!.Descripcion, StringComparison.Ordinal);
        var nuevo = (await motor.ObtenerAsync(ids[2]))!;
        Assert.Equal(new DateTime(2026, 10, 1), nuevo.FechaContable);
        Assert.Equal("V1", nuevo.Apuntes.Single(a => a.CodigoCuenta == "4300001").NumeroDocumento);
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(-66.19m, await SaldoAsync("4300001"));
        Assert.Equal(EstadoComision.Compensada, Assert.Single((await LeerAsync(prov)).Comisiones).Estado);
    }

    [Fact]
    public async Task Re_exportar_con_el_mismo_importe_la_conserva_y_con_otro_la_quita()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor)).EsCorrecto);
        var primera = Assert.Single(await CompensacionesAsync(f.IdRegistro));

        f = await ExportarAsync(f);
        Assert.Equal(primera, Assert.Single(await CompensacionesAsync(f.IdRegistro)));
        Assert.Single(await RepartoAsync(f.IdRegistro));

        f.BaseImponible = f.ImporteTotal = 70m;
        f.Desgloses.Clear();
        f.Desgloses.Add(new DesgloseFacturaCompra(1, 21m, 70m, 0m));
        f = await ExportarAsync(f, "Vuelve a compensarla en Ventas › Compensar comisiones");
        Assert.Empty(await CompensacionesAsync(f.IdRegistro));
        Assert.Empty(await RepartoAsync(f.IdRegistro));
        Assert.Equal(-70m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(70m, Assert.Single(await Compensacion().PendientesAsync("T01", 9001)).Importe);
    }

    [Fact]
    public async Task Deshacer_la_exportacion_quita_la_compensacion_y_su_reparto()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor)).EsCorrecto);

        var r = await Servicio().DeshacerAsync(f, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Contains("He borrado su asiento de compensación", r.Valor.Aviso, StringComparison.Ordinal);
        Assert.Empty(await CompensacionesAsync(f.IdRegistro));
        Assert.Empty(await RepartoAsync(f.IdRegistro));
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(0m, await SaldoAsync("4300001"));
        Assert.Empty(await Compensacion().PendientesAsync("T01", 9001));
    }

    [Fact]
    public async Task Un_proveedor_que_no_es_plataforma_no_sale_ni_se_compensa()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync(esPlataforma: false);
        var f = await ExportarAsync(await FacturaAsync(prov));
        Assert.Empty(await CompensacionesAsync(f.IdRegistro));
        Assert.Empty(await Compensacion().PlataformasAsync(_ctx));
        Assert.Empty(await Compensacion().PendientesAsync("T01", 9001));
        Assert.False((await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(1, 10m)], _actor)).EsCorrecto);
    }

    [Fact]
    public async Task Sin_cuenta_430_en_el_ejercicio_no_compensa_y_dice_que_corregir()
    {
        await EmpresaAsync();
        var prov = await PlataformaAsync();
        await SerieVentasAsync();
        var v1 = await VentaAsync("1", 441.27m, 66.19m, new DateTime(2026, 7, 20), new DateTime(2026, 7, 23));
        var f = await ExportarAsync(await FacturaAsync(prov));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM CuentasClientesSociedad"));
        var r = await Compensacion().CompensarAsync(f.IdRegistro, [new LineaCruce(v1, 66.19m)], _actor);
        Assert.False(r.EsCorrecto);
        Assert.Equal("Compensacion.SinCuentaCliente", r.Errores[0].Codigo);
        Assert.Contains("dale su cuenta de cliente", r.Errores[0].AccionCorrectora, StringComparison.Ordinal);
        Assert.Empty(await CompensacionesAsync(f.IdRegistro));
        Assert.Single(await Compensacion().PendientesAsync("T01", 9001));
    }

    [Fact]
    public async Task Con_el_acreedor_en_la_regla_sale_la_plataforma_aunque_cliente_y_acreedor_sean_terceros_distintos()
    {
        // facturacion/reservas 2026-11-25 14:13: el cliente de la regla («clientes varios», sin NIF) y el acreedor que factura la comisión son fichas distintas.
        await EmpresaAsync();
        var prov = await PlataformaAsync(esPlataforma: false);
        var cuentas = new CatalogoCuentasAccess(Bd);
        var roles = new ServicioRoles(Bd, cuentas);
        var varios = await new RepositorioTercerosAccess(Bd).GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Clientes varios Ficticia" }, _actor);
        Assert.True(varios.EsCorrecto, varios.Error?.ToString());
        var cliente = (await roles.AsegurarClienteAsync(varios.Valor.IdTercero)).Valor;
        var identidad = (await cuentas.ResolverAsync(_ctx, "4300001")).Valor.IdIdentidadContable;
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM CuentasClientesSociedad WHERE IdCliente = ? AND IdSociedad = ?", cliente, "T01");
            await s.EjecutarAsync("INSERT INTO CuentasClientesSociedad (IdCliente, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)", cliente, "T01", "CLIENTE", identidad);
            await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, TextosImportacion, EsDirecta, Activo, CargoCobroPorcentaje, ReferenciaCobro) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", "FICTICIA", "Ficticia", "Ficticia", false, true, 1.3m, "SALIDA");
            var origen = _origen = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta"));
            await s.EjecutarAsync("INSERT INTO ReglasVenta (IdSociedad, IdOrigenVenta, IdCliente, Activa, Agrupar, AlFacturar, FacturaAlHuesped, IdAcreedor) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                "T01", origen, cliente, true, "MENSUAL", "BORRADOR", true, prov.IdProveedor);
            return true;
        });
        await SerieVentasAsync();
        // Comisión mensual con el cargo por cobro del 1,3 %: 30 + 3,90 y 20 + 2,60.
        var v1 = await VentaAsync("1", 300m, 30m, new DateTime(2026, 6, 2), new DateTime(2026, 6, 5));
        var v2 = await VentaAsync("2", 200m, 20m, new DateTime(2026, 6, 20), new DateTime(2026, 6, 25));
        var f = await ExportarAsync(await FacturaAsync(prov, 56.50m));

        var plataforma = Assert.Single(await Compensacion().PlataformasAsync(_ctx));
        Assert.Equal("4300001", plataforma.Cuenta430);
        Assert.True(plataforma.CobroTrasSalida);
        var datos = await LeerAsync(prov);
        Assert.Equal([33.90m, 22.60m], datos.Ventas.Select(v => v.Prevista));
        var propuesta = Assert.Single(ReglasPropuestaComision.Proponer(datos));
        Assert.Equal(ConfianzaCruce.Segura, propuesta.Confianza);
        Assert.Equal([v1, v2], propuesta.Lineas.Select(l => l.IdFactura));
        Assert.True((await Compensacion().CompensarAsync(f.IdRegistro, propuesta.Lineas, _actor)).EsCorrecto);
        Assert.Equal(0m, await SaldoAsync(prov.Cuenta));
        Assert.Equal(-56.50m, await SaldoAsync("4300001"));
    }
}
