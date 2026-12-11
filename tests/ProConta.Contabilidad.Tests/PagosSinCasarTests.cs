using ProConta.Contabilidad.Mayor.Numeracion;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Pagos de proveedores sin casar con una factura (compras/facturas-pendientes-desde-banco 2026-12-11), con datos inventados: casado es el pago
/// que lleva o recibiría el número de una factura de la subcuenta; a los demás se les dice qué facturas sin pagar los cubren.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class PagosSinCasarTests
{
    private int _id;

    private MovimientoNumeracion Factura(string fecha, decimal importe, string numero) =>
        new(++_id, D(fecha), importe, numero, false, false, null, null, null, $"Fact: {numero}");

    private MovimientoNumeracion Pago(string fecha, decimal importe, string? numero = null, int? linea = null, string? concepto = null) =>
        new(++_id, D(fecha), -importe, numero, false, true, concepto ?? "RECIBO PROVEEDOR INVENTADO", null, null, "Pago desde BANCO", linea ?? 1000 + _id);

    private static SubcuentaNumeracion Subcuenta(string codigo, params MovimientoNumeracion[] movs) => new(codigo, "Proveedor inventado", false, movs);

    private static DateTime D(string s) => DateTime.ParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void ElPagoQueLaNumeracionCasariaNoSale()
    {
        var f = Factura("2026-03-01", 120m, "F-1");
        var p = Pago("2026-03-05", 120m);
        Assert.Empty(PagosSinCasar.Buscar(Subcuenta("4100001", f, p)));
    }

    [Fact]
    public void UnPagoSinFacturasEnLaSubcuentaSaleSinCubrir()
    {
        var f = Factura("2026-01-01", 50m, "F-1");
        var pagoF = Pago("2026-01-03", 50m, "F-1");
        var p = Pago("2026-04-10", 44.89m, linea: 77);
        var r = Assert.Single(PagosSinCasar.Buscar(Subcuenta("4100001", f, pagoF, p)));
        Assert.Equal((77, 44.89m, 0m, false), (r.IdLineaN43, r.Importe, r.Cubierto, r.CubiertoDelTodo));
        Assert.Empty(r.Facturas);
        Assert.Null(r.Numero);
    }

    [Fact]
    public void UnPagoDeVariasFacturasQuedaCubiertoPorEllas()
    {
        // Dos facturas iguales: la numeración no sabe cuál es y deja el pago de las dos en blanco.
        var f1 = Factura("2026-02-01", 100m, "F-1");
        var f2 = Factura("2026-02-15", 100m, "F-2");
        var p = Pago("2026-03-01", 200m);
        var r = Assert.Single(PagosSinCasar.Buscar(Subcuenta("4000001", f1, f2, p)));
        Assert.True(r.CubiertoDelTodo);
        Assert.Equal(["F-1", "F-2"], r.Facturas.Select(x => x.Numero));
    }

    [Fact]
    public void LasFacturasSinPagarSeRepartenEntreLosPagosPorOrdenDeFecha()
    {
        // Una factura de 100 y tres pagos de 60 sin número: el primero lo cubre del todo, el segundo en parte y el tercero nada.
        var f = Factura("2026-02-01", 100m, "F-1");
        var p1 = Pago("2026-02-10", 60m, linea: 1);
        var p2 = Pago("2026-03-10", 60m, linea: 2);
        var p3 = Pago("2026-04-10", 60m, linea: 3);
        var r = PagosSinCasar.Buscar(Subcuenta("4100001", f, p1, p2, p3)).ToDictionary(x => x.IdLineaN43);
        Assert.Equal((60m, true), (r[1].Cubierto, r[1].CubiertoDelTodo));
        Assert.Equal((40m, false), (r[2].Cubierto, r[2].CubiertoDelTodo));
        Assert.Equal(0m, r[3].Cubierto);
    }

    [Fact]
    public void UnNumeroQueNoEsDeNingunaFacturaNoCasaElPago()
    {
        var p = Pago("2026-05-02", 27.87m, numero: "82283");
        var r = Assert.Single(PagosSinCasar.Buscar(Subcuenta("4100001", p)));
        Assert.Equal("82283", r.Numero);
    }

    [Fact]
    public void UnaFacturaDeHaceMasDeUnAnioNiUnaMuyPosteriorCubrenElPago()
    {
        var vieja = Factura("2024-02-19", 47.90m, "PR-1");
        var futura = Factura("2026-09-01", 47.90m, "F-9");
        var p = Pago("2026-04-30", 47.90m);
        var r = Assert.Single(PagosSinCasar.Buscar(Subcuenta("4100001", vieja, futura, p)));
        Assert.Equal(0m, r.Cubierto);
    }

    [Fact]
    public void SoloSubcuentasDeProveedoresYNuncaPlataformasNiPagosSinLineaN43()
    {
        var f = Factura("2026-01-01", 10m, "F-1");
        Assert.Empty(PagosSinCasar.Buscar(Subcuenta("4300001", Pago("2026-02-01", 30m))));
        Assert.Empty(PagosSinCasar.Buscar(new SubcuentaNumeracion("4100002", "Plataforma", true, [Pago("2026-02-01", 30m)])));
        // Un pago de ContaSol sin línea N43 no sale, pero consume la factura que cubre.
        var contasol = new MovimientoNumeracion(++_id, D("2026-01-02"), -10m, null, false, true, null, null, null, "Pago desde BANCO");
        var otro = Pago("2026-01-03", 10m, numero: "XX");
        var r = Assert.Single(PagosSinCasar.Buscar(Subcuenta("4100001", f, contasol, otro)));
        Assert.Equal(0m, r.Cubierto);
    }
}
