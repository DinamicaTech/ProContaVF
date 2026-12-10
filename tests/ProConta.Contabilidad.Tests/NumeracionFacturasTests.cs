using ProConta.Contabilidad.Mayor.Numeracion;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Numeración automática de facturas (contabilidad/mayor 2026-12-10): una prueba por cada casuística del análisis de las subcuentas 40, 41 y 43,
/// con datos inventados. El importe va con el signo de la factura: positivo la factura, negativo el cobro o pago.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class NumeracionFacturasTests
{
    private int _id;

    private MovimientoNumeracion Factura(string fecha, decimal importe, string numero, string? fechaFactura = null) =>
        new(++_id, D(fecha), importe, numero, false, false, null, null, fechaFactura is null ? null : D(fechaFactura), $"Fact: {numero}");

    private MovimientoNumeracion Pago(string fecha, decimal importe, string? concepto = null, string? numero = null, bool manual = false, string? enlazada = null, string? apunte = null) =>
        new(++_id, D(fecha), -importe, numero, manual, true, concepto, enlazada, null, apunte ?? "Pago desde BANCO");

    private MovimientoNumeracion Devolucion(string fecha, decimal importe) => new(++_id, D(fecha), importe, null, false, true, "DEVOLUCION RECIBO", null, null, "Recibo devuelto BANCO");

    private static DateTime D(string s) => DateTime.ParseExact(s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string? NumeroDe(ResultadoEmparejamiento r, MovimientoNumeracion m) => r.Asignaciones.SingleOrDefault(a => a.IdApunte == m.IdApunte)?.Numero;
    private static PasoNumeracion? PasoDe(ResultadoEmparejamiento r, MovimientoNumeracion m) => r.Asignaciones.SingleOrDefault(a => a.IdApunte == m.IdApunte)?.Paso;

    [Fact]
    public void LaReferenciaDelBancoConPrefijoDeAnioDaElNumeroAunqueLosImportesSeRepitan()
    {
        // Cuota mensual del mismo importe; el banco trae «1/0003277» de la factura 263277 y «1/0003387» de la 263387.
        var f1 = Factura("2026-09-09", 439.23m, "263277");
        var f2 = Factura("2026-09-30", 439.23m, "263387");
        var p1 = Pago("2026-09-15", 439.23m, "COBRO DE NUESTRA MINUTA no 1/0003277 0006446");
        var p2 = Pago("2026-09-30", 439.23m, "COBRO DE NUESTRA MINUTA no 1/0003387 0006446");
        var r = EmparejadorFacturas.Emparejar([f1, f2, p1, p2]);
        Assert.Equal("263277", NumeroDe(r, p1));
        Assert.Equal("263387", NumeroDe(r, p2));
        Assert.Equal(PasoNumeracion.Referencia, PasoDe(r, p1));
    }

    [Fact]
    public void LaReferenciaConCerosALaIzquierdaEsLaMismaFactura()
    {
        var f1 = Factura("2026-01-05", 2856m, "83016");
        var f2 = Factura("2026-01-05", 2856m, "83022");
        var p = Pago("2026-01-08", 2856m, "EMPRESA CLIENTE, S.L. FACTURA 083022 DESTINATARIO");
        var r = EmparejadorFacturas.Emparejar([f1, f2, p]);
        Assert.Equal("83022", NumeroDe(r, p));
    }

    [Fact]
    public void ElImporteUnicoAdmiteDosCentimosYNoMasDeUnPago()
    {
        var f = Factura("2026-01-22", 11.39m, "034332526000229");
        var otra = Factura("2026-01-27", 32.39m, "034332526000271");
        var p = Pago("2026-01-22", 11.38m);
        var lejos = Pago("2026-01-27", 32.45m);
        var r = EmparejadorFacturas.Emparejar([f, otra, p, lejos]);
        Assert.Equal("034332526000229", NumeroDe(r, p));
        Assert.Equal(PasoNumeracion.ImporteUnico, PasoDe(r, p));
        Assert.Null(NumeroDe(r, lejos));
        Assert.Equal(1, r.EnBlanco);
    }

    [Fact]
    public void LaFechaRealDeLaFacturaPermiteNumerarFacturasContabilizadasTarde()
    {
        // Facturas de enero y febrero contabilizadas el 1 de abril; los pagos llegaron antes.
        var f1 = Factura("2026-04-01", 85.87m, "61077941712", fechaFactura: "2026-01-30");
        var f2 = Factura("2026-04-01", 47.78m, "61079536020", fechaFactura: "2026-02-27");
        var p1 = Pago("2026-02-02", 85.87m);
        var p2 = Pago("2026-03-02", 47.78m);
        var r = EmparejadorFacturas.Emparejar([f1, f2, p1, p2]);
        Assert.Equal("61077941712", NumeroDe(r, p1));
        Assert.Equal("61079536020", NumeroDe(r, p2));
    }

    [Fact]
    public void LaSecuenciaUsaLaVentanaDeLasParejasAseguradasYAnteLaDudaDejaEnBlanco()
    {
        // Dos parejas aseguradas por referencia (pago 0 o 1 día después); la tercera cuota, sin referencia, cae en la ventana.
        var f1 = Factura("2026-01-30", 439.23m, "261098");
        var f2 = Factura("2026-02-28", 439.23m, "261455");
        var f3 = Factura("2026-03-30", 439.23m, "261791");
        var f4 = Factura("2026-04-30", 439.23m, "261217");
        var f5 = Factura("2026-05-30", 439.23m, "261717");
        var p1 = Pago("2026-01-30", 439.23m, "MINUTA 1/0001098");
        var p2 = Pago("2026-03-01", 439.23m, "MINUTA 1/0001455");
        var p3 = Pago("2026-03-31", 439.23m, "SIN REFERENCIA");
        // Un pago entre dos facturas pendientes del mismo importe, lejos de las dos (20 días después de una y 10 antes de la otra): en blanco.
        var p4 = Pago("2026-05-20", 439.23m, "SIN REFERENCIA");
        var r = EmparejadorFacturas.Emparejar([f1, f2, f3, f4, f5, p1, p2, p3, p4]);
        Assert.Equal("261791", NumeroDe(r, p3));
        Assert.Equal(PasoNumeracion.Secuencia, PasoDe(r, p3));
        Assert.Null(NumeroDe(r, p4));
    }

    [Fact]
    public void SinParejasYConDosFacturasIgualesEnLaVentanaSeQuedaEnBlanco()
    {
        var f1 = Factura("2026-03-01", 45m, "OM4V1");
        var f2 = Factura("2026-03-03", 45m, "OM4V2");
        var p = Pago("2026-03-02", 45m);
        var r = EmparejadorFacturas.Emparejar([f1, f2, p]);
        Assert.Empty(r.Asignaciones);
        Assert.Equal(1, r.EnBlanco);
    }

    [Fact]
    public void ElReciboDevueltoYSuCobroLlevanElNumeroSinDarLaFacturaPorCobrada()
    {
        var f = Factura("2025-02-03", 1160m, "82655");
        var cobro = Pago("2025-02-04", 1160m, "Recibo SEPA Contrato Alquiler", apunte: "Ingreso en LA CAIXA REMESA");
        var dev = Devolucion("2025-02-04", 1160m);
        var recobro = Pago("2025-02-24", 1160m, "TRANSFERENCIA INQUILINO");
        var r = EmparejadorFacturas.Emparejar([f, cobro, dev, recobro]);
        Assert.Equal("82655", NumeroDe(r, cobro));
        Assert.Equal("82655", NumeroDe(r, dev));
        Assert.Equal(PasoNumeracion.Devolucion, PasoDe(r, dev));
        Assert.Equal("82655", NumeroDe(r, recobro));
    }

    [Fact]
    public void EnUnaPlataformaSoloNumeraElEnlaceConLaLineaN43()
    {
        var f1 = Factura("2026-11-30", 577m, "83299");
        var f2 = Factura("2026-11-30", 647m, "83300");
        var enlazado = Pago("2026-12-02", 577m, "AIRBNB PAYMENTS G-ABC", enlazada: "83299");
        var igual = Pago("2026-12-03", 647m, "AIRBNB PAYMENTS G-DEF");
        var r = EmparejadorFacturas.Emparejar([f1, f2, enlazado, igual], esPlataforma: true);
        Assert.Equal("83299", NumeroDe(r, enlazado));
        Assert.Equal(PasoNumeracion.Enlace, PasoDe(r, enlazado));
        Assert.Null(NumeroDe(r, igual));
    }

    [Fact]
    public void LosCerosCuentanComoVacioYLoQueElOperadorDejoVacioNoSeToca()
    {
        var f1 = Factura("2026-06-01", 41.82m, "61084758576");
        var f2 = Factura("2026-06-01", 126.05m, "61084758577");
        var ceros = Pago("2026-06-02", 41.82m, numero: "0000000000");
        var aMano = Pago("2026-06-02", 126.05m, manual: true);
        var r = EmparejadorFacturas.Emparejar([f1, f2, ceros, aMano]);
        Assert.Equal("61084758576", NumeroDe(r, ceros));
        Assert.Null(NumeroDe(r, aMano));
        Assert.Equal(0, r.EnBlanco);
    }

    [Fact]
    public void UnPagoDeVariasFacturasSeQuedaEnBlanco()
    {
        var f1 = Factura("2026-02-13", 25.75m, "MMDV1");
        var f2 = Factura("2026-02-13", 111.64m, "FMDV1");
        var p = Pago("2026-02-14", 137.39m);
        var r = EmparejadorFacturas.Emparejar([f1, f2, p]);
        Assert.Empty(r.Asignaciones);
    }

    [Fact]
    public void LasFacturasYaPagadasNoSeVuelvenAUsarYLosNumerosIncoherentesSeListan()
    {
        var f1 = Factura("2026-03-13", 109.35m, "FMDVACJ0011263");
        var pagado = Pago("2026-03-13", 109.35m, numero: "FMDVACJ0011263");
        var repetido = Pago("2026-05-13", 109.35m, numero: "FMDVACJ0011263");
        var huerfano = Pago("2026-05-14", 50m, numero: "NOEXISTE1");
        var nuevo = Pago("2026-06-15", 109.35m);
        var r = EmparejadorFacturas.Emparejar([f1, pagado, repetido, huerfano, nuevo]);
        Assert.Null(NumeroDe(r, nuevo));
        Assert.Contains(r.Incoherencias, i => i.IdApunte == huerfano.IdApunte);
        Assert.Contains(r.Incoherencias, i => i.IdApunte == repetido.IdApunte && i.Motivo.Contains("más pagado"));
        Assert.DoesNotContain(r.Asignaciones, a => a.IdApunte == pagado.IdApunte || a.IdApunte == repetido.IdApunte);
    }

    [Fact]
    public void LaFacturaPagadaEnDosPlazosNoSeConfundeConLaSiguiente()
    {
        var f1 = Factura("2026-01-10", 200m, "A-1");
        var plazo1 = Pago("2026-01-15", 100m, numero: "A-1");
        var f2 = Factura("2026-02-10", 100m, "A-2");
        var p = Pago("2026-02-12", 100m);
        var r = EmparejadorFacturas.Emparejar([f1, plazo1, f2, p]);
        // Quedan pendientes 100 € de A-1 y la A-2 de 100 €: dos candidatas a 120 días; la secuencia sin parejas (±5 días) elige la A-2.
        Assert.Equal("A-2", NumeroDe(r, p));
    }

    [Theory]
    [InlineData("F2024001", "2024001")]
    [InlineData("F-000123", "123")]
    [InlineData("0000000000", "")]
    [InlineData("  ", "")]
    public void LaClaveComparaLosNumerosSinFNiCeros(string numero, string clave) => Assert.Equal(clave, EmparejadorFacturas.Clave(numero));
}
