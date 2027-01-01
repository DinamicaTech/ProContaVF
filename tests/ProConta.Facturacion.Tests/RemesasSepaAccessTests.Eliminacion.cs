using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Norma43.Remesas;
using ProConta.Norma43.Tests;
using ProConta.Organizacion.Sociedades;
using ProConta.Terceros;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.Tests;

/// <summary>Eliminar una factura que está en una remesa (propietario 2027-01-01 10:47, Q2): se avisa y se desenlaza antes.</summary>
public sealed partial class RemesasSepaAccessTests
{
    private ServicioFacturas FacturasVenta()
    {
        var cuentas = new CatalogoCuentasAccess(Bd);
        var roles = new ServicioRoles(Bd, cuentas);
        var sociedades = new ServicioSociedadesAccess(Bd);
        return new ServicioFacturas(Bd, sociedades, new RepositorioTercerosAccess(Bd), roles, cuentas, new ContabilizadorVentas(Bd, new MotorAsientosAccess(Bd), cuentas, roles, sociedades));
    }

    /// <summary>Elimina S0004 (sin remesa) y S0003, las dos últimas de la serie, y devuelve los enlaces de los que se avisó en S0003.</summary>
    private async Task<IReadOnlyList<string>> EliminarLasDosUltimasAsync()
    {
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (numero, id) in _facturas) await s.EjecutarAsync("UPDATE Facturas SET NumeroFactura = ? WHERE IdFactura = ?", "S" + numero, id);
            return await s.EjecutarAsync("UPDATE SeriesFacturacion SET UltimoNumero = 4 WHERE IdSociedadEjercicio = 9001");
        });
        var facturas = FacturasVenta();
        var examenes = await facturas.ExaminarEliminarAsync([_facturas["0003"], _facturas["0004"]]);
        Assert.Equal(["S0004", "S0003"], examenes.Select(e => e.Factura.NumeroFactura));
        foreach (var e in examenes)
        {
            Assert.True(e.Destino == DestinoFactura.Eliminar, e.Explicacion);
            var r = await facturas.EliminarValidadaAsync(e.Factura.IdFactura, e.Factura.Version, _actor);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
        }
        Assert.Equal(2, await ValorAsync<int>("SELECT UltimoNumero FROM SeriesFacturacion WHERE IdSociedadEjercicio = 9001"));
        Assert.Empty(examenes[0].Enlaces);
        return examenes[1].Enlaces;
    }

    [Fact]
    public async Task Eliminar_una_factura_de_una_remesa_generada_la_quita_y_la_remesa_vuelve_a_borrador()
    {
        await PrepararAsync();
        var repo = new RepositorioMandatosSepa(Bd);
        Assert.True((await repo.CrearInicialesAsync("T01", await repo.ProponerInicialesAsync("T01"), _actor)).EsCorrecto);
        var cargo = new DateTime(2026, 12, 4);
        var ids = (await Servicio.CandidatasAsync("T01", cargo, null)).Select(c => c.Factura.IdFactura).ToList();
        var remesa = await Servicio.GenerarAsync("T01", new PeticionRemesaSepa(null, _cuentaCobro, cargo, ids), Path.Combine(_carpeta, "remesa.xml"), _actor);
        Assert.True(remesa.EsCorrecto, remesa.Error?.ToString());

        Assert.Contains("vuelve a borrador", Assert.Single(await EliminarLasDosUltimasAsync()));
        Assert.Equal((EstadosRemesaSepa.Borrador, 2, 421.50m), await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT Estado, NumeroRecibos, Importe FROM RemesasSEPA WHERE IdRemesaSEPA = ?",
            f => (f.Texto("Estado")!.Trim(), Convert.ToInt32(f.Valor("NumeroRecibos")), f.Decimal("Importe")), remesa.Valor.Id)));
        Assert.Equal(2, await ValorAsync<int>("SELECT COUNT(*) FROM RecibosSEPA"));
    }

    [Fact]
    public async Task Eliminar_una_factura_de_una_remesa_enviada_conserva_el_recibo_sin_factura()
    {
        var remesa = await RemesaEnviadaAsync();
        Assert.Contains("el banco la cobrará igualmente", Assert.Single(await EliminarLasDosUltimasAsync()));
        Assert.Equal(-_facturas["0003"], await ValorAsync<int>("SELECT IdFactura FROM RecibosSEPA WHERE Importe = 78.5"));
        Assert.Equal((EstadosRemesaSepa.Enviada, 3), await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT Estado, NumeroRecibos FROM RemesasSEPA WHERE IdRemesaSEPA = ?",
            f => (f.Texto("Estado")!.Trim(), Convert.ToInt32(f.Valor("NumeroRecibos"))), remesa.Id)));

        // El abono del banco trae los 500 de los tres recibos: la propuesta marca las dos facturas que quedan, sin fallar por la eliminada.
        var abono = await ImportarN43Async(new Mov(new DateTime(2026, 12, 4), 500m, false, "REMESA RECIBOS SEPA"));
        var p = await new ServicioRemesasN43(Bd).ProponerRemesaAsync("T01", abono);
        Assert.Equal([_facturas["0001"], _facturas["0002"]], p!.Candidatas.Where(x => x.Marcada).Select(x => x.Factura.Id).Order());
    }
}
