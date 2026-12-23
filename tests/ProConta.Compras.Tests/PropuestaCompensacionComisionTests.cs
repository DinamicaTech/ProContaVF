using ProConta.Compras.Facturas;

namespace ProConta.Compras.Tests;

/// <summary>
/// Propuesta del cruce de las comisiones de las plataformas con sus facturas de venta (facturacion/reservas/compensacion-comision/pantalla, punto 6),
/// sin BD, con datos inventados que imitan a Airbnb (una factura por alojamiento y mes de entrada) y a Booking (por mes de salida, con el 1,3 %).
/// </summary>
[Trait("Area", "Compras")]
public sealed class PropuestaCompensacionComisionTests
{
    private static readonly PlataformaComision Airbnb = new(1, "Plataforma A", 10, "4300001", 0m, false);
    private static readonly PlataformaComision Booking = new(2, "Plataforma B", 20, "4300002", 1.3m, true);

    private static ComisionPlataforma Comision(int id, DateTime fecha, decimal importe, bool antigua = false) =>
        new(id, "C" + id, fecha, "4100001", importe, 0m, antigua ? 999 : null, antigua, 1);

    private static VentaPlataforma Venta(int id, DateTime referencia, decimal prevista, int activo = 1, decimal total = 500m, decimal cobrado = 0m, decimal compensado = 0m) =>
        new(id, "V" + id, new DateTime(2026, 11, 30), "Huésped", "R" + id, activo, referencia, referencia.AddDays(3), referencia, total, cobrado, prevista, compensado, []);

    private static IReadOnlyList<PropuestaCruce> Proponer(PlataformaComision p, IReadOnlyList<ComisionPlataforma> c, IReadOnlyList<VentaPlataforma> v) =>
        ReglasPropuestaComision.Proponer(new DatosCompensacionPlataforma(p, c, v, []));

    [Fact]
    public void Una_sola_reserva_con_la_misma_comision_prevista_es_segura()
    {
        var p = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 1, 25), 66.19m)], [Venta(1, new(2026, 2, 3), 66.19m), Venta(2, new(2026, 2, 10), 70m)]));
        Assert.Equal(ConfianzaCruce.Segura, p.Confianza);
        Assert.Equal(1, Assert.Single(p.Lineas).IdFactura);
        Assert.Equal(66.19m, p.Repartido);
    }

    [Fact]
    public void La_comision_mensual_de_un_alojamiento_se_reparte_entre_sus_reservas_del_mes()
    {
        var ventas = new[]
        {
            Venta(1, new(2026, 1, 2), 215.61m), Venta(2, new(2026, 1, 13), 127.41m), Venta(3, new(2026, 1, 21), 52.39m), Venta(4, new(2026, 1, 30), 36.89m),
            Venta(5, new(2026, 1, 10), 80m, activo: 2),
        };
        var p = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 1, 29), 432.30m)], ventas));
        Assert.Equal(ConfianzaCruce.Segura, p.Confianza);
        Assert.Equal([1, 2, 3, 4], p.Lineas.Select(l => l.IdFactura));
        Assert.Equal([215.61m, 127.41m, 52.39m, 36.89m], p.Lineas.Select(l => l.Importe));
    }

    [Fact]
    public void Con_el_cargo_de_cobro_la_prevista_de_booking_cuadra_por_mes_de_salida()
    {
        // 40,92 + 1,3 % de 272,80 (3,55) y 123,57 + 1,3 % de 823,80 (10,71): 178,75.
        var p = Assert.Single(Proponer(Booking, [Comision(1, new(2026, 2, 16), 178.75m)], [Venta(1, new(2026, 1, 20), 44.47m), Venta(2, new(2026, 1, 27), 134.28m)]));
        Assert.Equal(ConfianzaCruce.Segura, p.Confianza);
        Assert.Equal(178.75m, p.Repartido);
        Assert.Contains("cargo por cobro", p.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Dos_combinaciones_posibles_es_dudosa()
    {
        var p = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 6, 18), 100m)], [Venta(1, new(2026, 6, 2), 60m), Venta(2, new(2026, 6, 5), 40m), Venta(3, new(2026, 6, 9), 30m), Venta(4, new(2026, 6, 12), 70m)]));
        Assert.Equal(ConfianzaCruce.Dudosa, p.Confianza);
        Assert.Contains("2 combinaciones", p.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Si_la_prevista_no_cuadra_pero_si_lo_que_falta_por_cobrar_es_segura_con_su_nota()
    {
        var v = Venta(1, new(2026, 7, 1), 55.80m, total: 372m, cobrado: 313.95m);
        var p = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 12, 9), 58.05m)], [v]));
        Assert.Equal(ConfianzaCruce.Segura, p.Confianza);
        Assert.Contains("lo que falta por cobrar", p.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void La_mas_parecida_con_poca_diferencia_es_dudosa_y_sin_nada_parecido_queda_sin_cruce()
    {
        var dudosa = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 12, 12), 39.90m)], [Venta(1, new(2026, 12, 12), 39.75m)]));
        Assert.Equal(ConfianzaCruce.Dudosa, dudosa.Confianza);
        Assert.Equal(39.90m, dudosa.Repartido);
        var sin = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 3, 16), 86.26m)], [Venta(1, new(2026, 2, 2), 61.32m)]));
        Assert.Equal(ConfianzaCruce.SinCruce, sin.Confianza);
        Assert.Empty(sin.Lineas);
        var lejos = Assert.Single(Proponer(Airbnb, [Comision(1, new(2026, 12, 1), 66.19m)], [Venta(1, new(2026, 2, 3), 66.19m)]));
        Assert.Equal(ConfianzaCruce.SinCruce, lejos.Confianza);
    }

    [Fact]
    public void Una_reserva_no_se_propone_a_dos_comisiones_y_las_seguras_van_primero()
    {
        // La primera comisión (dudosa con la reserva 1) no se queda la reserva que cuadra exacta con la segunda.
        var ps = Proponer(Booking, [Comision(1, new(2026, 5, 16), 154.07m), Comision(2, new(2026, 6, 16), 155.67m)], [Venta(1, new(2026, 5, 29), 155.67m)]);
        Assert.Equal(ConfianzaCruce.SinCruce, ps[0].Confianza);
        Assert.Equal(ConfianzaCruce.Segura, ps[1].Confianza);
        var dos = Proponer(Airbnb, [Comision(1, new(2026, 2, 1), 50m), Comision(2, new(2026, 2, 2), 50m)], [Venta(1, new(2026, 2, 3), 50m)]);
        Assert.Single(dos, x => x.Lineas.Count > 0);
    }

    [Fact]
    public void Las_compensadas_no_se_proponen_y_las_antiguas_si()
    {
        var compensada = new ComisionPlataforma(1, "C1", new(2026, 1, 25), "4100001", 66.19m, 66.19m, 5, false, 1);
        Assert.Equal(EstadoComision.Compensada, compensada.Estado);
        var antigua = Comision(2, new(2026, 1, 25), 66.19m, antigua: true);
        Assert.Equal(EstadoComision.SinFacturaVenta, antigua.Estado);
        Assert.Equal(66.19m, antigua.SinCompensar);
        var p = Assert.Single(Proponer(Airbnb, [compensada, antigua], [Venta(1, new(2026, 2, 3), 66.19m, compensado: 0m)]));
        Assert.Equal(2, p.IdRegistro);
        Assert.Equal(ConfianzaCruce.Segura, p.Confianza);
    }

    [Fact]
    public void Estados_de_la_factura_de_venta()
    {
        Assert.Equal(EstadoVenta.Cuadrada, Venta(1, new(2026, 1, 1), 50m, total: 500m, cobrado: 450m, compensado: 50m).Estado);
        Assert.Equal(EstadoVenta.FaltaComision, Venta(1, new(2026, 1, 1), 50m, total: 500m, cobrado: 450m).Estado);
        Assert.Equal(EstadoVenta.FaltaCobro, Venta(1, new(2026, 1, 1), 50m, total: 500m, compensado: 50m).Estado);
        Assert.Equal(EstadoVenta.SinCobroNiComision, Venta(1, new(2026, 1, 1), 50m).Estado);
        Assert.Equal(EstadoVenta.CompensadaDeMas, Venta(1, new(2026, 1, 1), 50m, total: 500m, cobrado: 450m, compensado: 60m).Estado);
        Assert.Equal(EstadoVenta.ComisionAMedias, Venta(1, new(2026, 1, 1), 50m, total: 500m, cobrado: 450m, compensado: 20m).Estado);
    }
    // ---------- Airbnb: cruce por código de reserva con las líneas del PDF (2026-12-23) ----------

    private const string PdfAntiguo = """
        NÚMERO DE
        FACTURA
        FECHA DEL
        SERVICIO
        CÓDIGO DE
        CONFIRMACIÓN
        DE LA RESERVA
        AIUC-10000001-ES-
        2000001
        2026-03-04 HMAAAA0001 60,06 € 0,00 € 60,06 €
        AIUC-10000002-ES-
        2000002-CN-1
        2026-04-02 HMAAAA0002 -84,94 € 0,00 € -84,94 €
        AIUC-10000003-ES-
        2000003
        2026-04-05 HMAAAA0003 1.068,05 € 0,00 € 1.068,05 €
        """;

    private const string PdfNuevo = """
        NÚMERO DE FACTURA FECHA DEL SERVICIO CÓDIGO DE
        AIUC-99767970-ES-5920593 2026-07-01 HMBBBB0001 Factura 2026-07-01 51,62 € 0,00 € 51,62 €
        AIUC-62041753-ES-3753930 2026-04-13 HMBBBB0002 Factura 2026-07-12 222,43 € 0,00 € 222,43 €
        AIUC-62041753-ES-3753930-
        CN-1
        2026-04-13 HMBBBB0002 Nota de crédito 2026-07-12 -222,43 € 0,00 € -222,43 €
        """;

    [Fact]
    public void El_lector_de_airbnb_lee_el_formato_antiguo_y_el_nuevo()
    {
        var antiguo = LectorComisionAirbnb.Leer(PdfAntiguo);
        Assert.Equal(["HMAAAA0001", "HMAAAA0002", "HMAAAA0003"], antiguo.Select(l => l.Codigo));
        Assert.Equal([60.06m, -84.94m, 1068.05m], antiguo.Select(l => l.Importe));
        Assert.Equal("AIUC-10000002-ES-2000002-CN-1", antiguo[1].Documento);
        Assert.True(antiguo[1].Abono);

        var nuevo = LectorComisionAirbnb.Leer(PdfNuevo);
        Assert.Equal(["HMBBBB0001", "HMBBBB0002", "HMBBBB0002"], nuevo.Select(l => l.Codigo));
        Assert.Equal([51.62m, 222.43m, -222.43m], nuevo.Select(l => l.Importe));
        Assert.Equal([false, false, true], nuevo.Select(l => l.Abono));
        Assert.Empty(LectorComisionAirbnb.Leer("Factura de Booking.com B.V. Importe total pendiente EUR 178,75"));
    }

    private static VentaPlataforma VentaCodigo(int id, string codigo, decimal prevista, DateTime? entrada = null) =>
        Venta(id, entrada ?? new DateTime(2026, 7, 1).AddDays(id), prevista) with { Reservas = codigo };

    private static ComisionPlataforma ComisionPdf(int id, decimal importe, params (string Documento, string Codigo, decimal Importe)[] lineas) =>
        Comision(id, new DateTime(2026, 7, 25), importe) with { Reservas = lineas.Select(l => new LineaComisionReserva(l.Documento, l.Codigo, l.Importe)).ToList() };

    [Fact]
    public void Con_el_pdf_cada_reserva_se_cruza_con_su_factura_de_venta_y_las_anuladas_no_cuentan()
    {
        var c = ComisionPdf(1, 51.62m + 95.02m,
            ("AIUC-1-ES-1", "HMBBBB0001", 51.62m), ("AIUC-2-ES-2", "HMBBBB0002", 222.43m), ("AIUC-2-ES-2-CN-1", "HMBBBB0002", -222.43m), ("AIUC-3-ES-3", "HMBBBB0003", 95.02m));
        // Una venta con la misma comisión pero otro código no se toca: manda el código, no el importe.
        var p = Assert.Single(Proponer(Airbnb, [c], [VentaCodigo(1, "HMBBBB0001", 51.63m), VentaCodigo(2, "HMOTRA0001", 95.02m), VentaCodigo(3, "HMBBBB0003", 95.02m)]));
        Assert.Equal(ConfianzaCruce.Segura, p.Confianza);
        Assert.Equal([1, 3], p.Lineas.Select(l => l.IdFactura));
        Assert.Equal([51.62m, 95.02m], p.Lineas.Select(l => l.Importe));
        Assert.Contains("1 anulada", p.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_reserva_sin_factura_de_venta_se_queda_en_la_410_y_la_propuesta_es_dudosa()
    {
        var c = ComisionPdf(1, 51.62m + 60.06m, ("AIUC-1-ES-1", "HMBBBB0001", 51.62m), ("AIUC-4-ES-4", "HMSINVENTA", 60.06m));
        var p = Assert.Single(Proponer(Airbnb, [c], [VentaCodigo(1, "HMBBBB0001", 51.62m)]));
        Assert.Equal(ConfianzaCruce.Dudosa, p.Confianza);
        Assert.Equal(51.62m, p.Repartido);
        Assert.Contains("HMSINVENTA (60,06 €) no tiene factura de venta", p.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Las_reservas_del_pdf_sin_factura_de_venta_salen_con_su_neto_y_las_anuladas_no()
    {
        var c = ComisionPdf(1, 0m, ("AIUC-1-ES-1", "HMBBBB0001", 51.62m), ("AIUC-4-ES-4", "HMSINVENTA", 19.53m),
            ("AIUC-5-ES-5", "HMANULADA0", 30m), ("AIUC-5-ES-5-CN-1", "HMANULADA0", -30m), ("AIUC-9-ES-9-CN-1", "HMABONO000", -84.94m));
        var r = ReglasPropuestaComision.SinFacturaDeVenta(c, [VentaCodigo(1, "HMBBBB0001", 51.62m)]);
        Assert.Equal([("HMSINVENTA", 19.53m), ("HMABONO000", -84.94m)], r);
        Assert.Empty(ReglasPropuestaComision.SinFacturaDeVenta(Comision(2, new(2026, 7, 25), 10m), []));
    }

    [Fact]
    public void Con_un_abono_suelto_no_se_compensa_mas_que_la_factura()
    {
        var c = ComisionPdf(1, 200m - 84.94m, ("AIUC-1-ES-1", "HMBBBB0001", 120m), ("AIUC-3-ES-3", "HMBBBB0003", 80m), ("AIUC-9-ES-9-CN-1", "HMANULADA0", -84.94m));
        var p = Assert.Single(Proponer(Airbnb, [c], [VentaCodigo(1, "HMBBBB0001", 120m), VentaCodigo(3, "HMBBBB0003", 80m)]));
        Assert.Equal(ConfianzaCruce.Dudosa, p.Confianza);
        Assert.Equal(115.06m, p.Repartido);
        Assert.Equal(115.06m, Assert.Single(p.Lineas).Importe);
        Assert.Contains("HMANULADA0 (-84,94 €) es el abono de una reserva anulada cuya factura original (AIUC-9-ES-9) no está registrada", p.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Si_airbnb_factura_otra_comision_que_avaibook_manda_el_pdf_pero_es_dudosa()
    {
        var c = ComisionPdf(1, 194.22m, ("AIUC-5-ES-5", "HMBBBB0005", 194.22m));
        var p = Assert.Single(Proponer(Airbnb, [c], [VentaCodigo(5, "HMBBBB0005", 37.59m)]));
        Assert.Equal(ConfianzaCruce.Dudosa, p.Confianza);
        Assert.Equal(194.22m, Assert.Single(p.Lineas).Importe);
        Assert.Contains("Airbnb factura 194,22 € y la comisión prevista de Avaibook es 37,59 €", p.Motivo, StringComparison.Ordinal);
    }

    private static ComisionPlataforma CargoSinTexto(int id, string documento, decimal importe, DateTime? fecha = null) =>
        Comision(id, fecha ?? new DateTime(2026, 2, 24), importe) with { Numero = documento, Documento = documento, PdfSinReservas = true };

    [Fact]
    public void El_cargo_original_registrado_aparte_cubre_lo_que_el_abono_deja_sin_compensar()
    {
        // La factura mensual lleva 120 + 80 + 32,86 (sin factura de venta) − 149,73 (abono de una anulada): 83,13. El cargo original (149,73) va aparte.
        var mensual = ComisionPdf(1, 83.13m, ("AIUC-1-ES-1", "HMBBBB0001", 120m), ("AIUC-3-ES-3", "HMBBBB0003", 80m), ("AIUC-8-ES-8", "HMSINVENTA", 32.86m),
            ("AIUC-9-ES-9-CN-1", "HMANULADA0", -149.73m));
        var original = CargoSinTexto(2, "AIUC-9-ES-9", 149.73m);
        var ventas = new[] { VentaCodigo(1, "HMBBBB0001", 120m), VentaCodigo(3, "HMBBBB0003", 80m), Venta(4, new(2026, 2, 26), 149.73m) };
        var r = Proponer(Airbnb, [original, mensual], ventas);
        var pm = r.Single(x => x.IdRegistro == 1);
        var po = r.Single(x => x.IdRegistro == 2);
        // La mensual compensa 200 − 149,73 = 50,27 y deja los 32,86 de la reserva sin factura de venta en la 410 (por eso es dudosa).
        Assert.Equal(ConfianzaCruce.Dudosa, pm.Confianza);
        Assert.Equal(50.27m, pm.Repartido);
        Assert.Contains("anula la factura AIUC-9-ES-9, registrada aparte", pm.Motivo, StringComparison.Ordinal);
        // El cargo original cubre el resto de esas reservas, no la venta que casualmente tiene la misma comisión.
        Assert.Equal(ConfianzaCruce.Segura, po.Confianza);
        Assert.Equal(149.73m, po.Repartido);
        Assert.DoesNotContain(po.Lineas, l => l.IdFactura == 4);
        var porVenta = r.SelectMany(x => x.Lineas).GroupBy(l => l.IdFactura).ToDictionary(g => g.Key, g => g.Sum(l => l.Importe));
        Assert.Equal(120m, porVenta[1]);
        Assert.Equal(80m, porVenta[3]);
    }

    [Fact]
    public void Una_factura_de_airbnb_con_el_pdf_sin_texto_no_se_cruza_por_fechas()
    {
        var p = Assert.Single(Proponer(Airbnb, [CargoSinTexto(1, "AIUC-5-ES-5", 42.78m)], [Venta(1, new(2026, 2, 20), 42.78m)]));
        Assert.Equal(ConfianzaCruce.SinCruce, p.Confianza);
        Assert.Empty(p.Lineas);
        Assert.Contains("no trae texto", p.Motivo, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AIUC-38731471-ES-2324551", "AIUC-38731471-ES-2324551")]
    [InlineData(@"Airbnb\PlayaAIUC-57152699-ES-3460959.pdf", "AIUC-57152699-ES-3460959")]
    [InlineData("aiuc-1-es-2-cn-1", "AIUC-1-ES-2-CN-1")]
    [InlineData("AIUC52067818ES3152662", "AIUC-52067818-ES-3152662")]
    [InlineData("F-2026/15", null)]
    public void El_numero_de_airbnb_sale_del_numero_o_del_nombre_del_pdf(string texto, string? esperado) =>
        Assert.Equal(esperado, CompensacionComision.DocumentoAirbnb(texto));
    [Fact]
    public void Un_cobro_que_completa_dos_reservas_se_reparte_por_lo_que_les_falta_del_cobro_esperado()
    {
        // Reserva A (1.000,00 − 150,00 = 850,00; ya tiene 700,00) y B (300,00 − 50,00 = 250,00) con un cobro de 400,00: 150,00 y 250,00.
        Assert.Equal([150m, 250m], CompensacionComision.RepartirResto(400m, [850m - 700m, 250m]));
        Assert.Equal([10m, 0m], CompensacionComision.RepartirResto(10m, [0m, -5m]));
        Assert.Equal([33.33m, 33.33m, 33.34m], CompensacionComision.RepartirResto(100m, [1m, 1m, 1m]));
    }
}
