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
}
