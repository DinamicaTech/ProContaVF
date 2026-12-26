using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Pestaña «Calendario» de Ventas por facturar sin pantalla (facturacion/reservas/planilla-de-reservas, entrega 1): semanas del mes, tramos de cada reserva
/// por semana con medio día de desfase, huecos libres, estado con «hoy» inyectado, ocupación del mes y las clases de la tasa. Datos inventados.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class CalendarioReservasTests
{
    private static readonly DateTime Hoy = new(2026, 12, 26);

    private static VentaPorFacturar Reserva(DateTime entrada, DateTime salida, int activo = 10, bool anulada = false) => new()
    {
        IdSociedad = "T01", IdOrigenVenta = 1, IdActivo = activo, FechaReferencia = entrada, FechaFin = salida, Cantidad = (salida - entrada).Days,
        Importe = 500m, Titular = "Huésped de prueba", Anulada = anulada, Personas = 2,
    };

    [Fact]
    public void Diciembre_de_2026_va_del_lunes_30_de_noviembre_al_domingo_3_de_enero()
    {
        var s = CalendarioReservas.Semanas(2026, 12);
        Assert.Equal(5, s.Count);
        Assert.Equal(new DateTime(2026, 11, 30), s[0]);
        Assert.Equal(new DateTime(2026, 12, 28), s[^1]);
        Assert.All(s, l => Assert.Equal(DayOfWeek.Monday, l.DayOfWeek));
    }

    [Fact]
    public void Un_mes_que_empieza_en_lunes_no_enseña_la_semana_anterior()
    {
        // Febrero de 2027 empieza en lunes y acaba en domingo: cuatro semanas justas.
        var s = CalendarioReservas.Semanas(2027, 2);
        Assert.Equal([new DateTime(2027, 2, 1), new DateTime(2027, 2, 8), new DateTime(2027, 2, 15), new DateTime(2027, 2, 22)], s);
    }

    [Fact]
    public void La_reserva_que_cruza_de_semana_y_de_mes_se_corta_en_cada_semana()
    {
        // Del miércoles 30/12/2026 al martes 5/1/2027: en diciembre se ve en la semana del 28; en enero, también en la del 4.
        var v = Reserva(new DateTime(2026, 12, 30), new DateTime(2027, 1, 5));
        var diciembre = CalendarioReservas.Tramos(v, CalendarioReservas.Semanas(2026, 12));
        var t = Assert.Single(diciembre);
        Assert.Equal(new DateTime(2026, 12, 28), t.Lunes);
        Assert.Equal(2.5m, t.Desde);
        Assert.Equal(7m, t.Hasta);
        Assert.False(t.CortadaIzquierda);
        Assert.True(t.CortadaDerecha);

        var enero = CalendarioReservas.Tramos(v, CalendarioReservas.Semanas(2027, 1));
        Assert.Equal(2, enero.Count);
        Assert.Equal((2.5m, 7m, true), (enero[0].Desde, enero[0].Hasta, enero[0].CortadaDerecha));
        Assert.Equal((0m, 1.5m, true, false), (enero[1].Desde, enero[1].Hasta, enero[1].CortadaIzquierda, enero[1].CortadaDerecha));
        Assert.Equal(0, enero[1].MedioDiaInicio);
        Assert.Equal(3, enero[1].MediosDias);
    }

    [Fact]
    public void El_dia_de_cambio_de_huesped_se_ven_las_dos_reservas()
    {
        var semanas = CalendarioReservas.Semanas(2026, 12);
        var sale = Assert.Single(CalendarioReservas.Tramos(Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 23)), semanas.Where(l => l == new DateTime(2026, 12, 21)).ToList()));
        var entra = Assert.Single(CalendarioReservas.Tramos(Reserva(new DateTime(2026, 12, 23), new DateTime(2026, 12, 25)), semanas.Where(l => l == new DateTime(2026, 12, 21)).ToList()));
        // La que sale acaba la mañana del miércoles (2,5) y la que entra empieza esa tarde (2,5): comparten el día sin solaparse.
        Assert.Equal(2.5m, sale.Hasta);
        Assert.Equal(2.5m, entra.Desde);
        // Ese día enseña una salida y una entrada.
        var (entradas, salidas) = CalendarioReservas.Movimientos([Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 23)), Reserva(new DateTime(2026, 12, 23), new DateTime(2026, 12, 25))],
            new DateTime(2026, 12, 23));
        Assert.Equal((1, 1), (entradas, salidas));
    }

    [Fact]
    public void La_salida_en_lunes_ocupa_solo_la_mañana_de_la_semana_siguiente()
    {
        // Del viernes 18 al lunes 21/12/2026: en la semana del 21 queda medio día (la mañana del lunes).
        var tramos = CalendarioReservas.Tramos(Reserva(new DateTime(2026, 12, 18), new DateTime(2026, 12, 21)), CalendarioReservas.Semanas(2026, 12));
        Assert.Equal(2, tramos.Count);
        Assert.Equal((4.5m, 7m), (tramos[0].Desde, tramos[0].Hasta));
        Assert.Equal(new DateTime(2026, 12, 21), tramos[1].Lunes);
        Assert.Equal((0m, 0.5m, true), (tramos[1].Desde, tramos[1].Hasta, tramos[1].CortadaIzquierda));
        Assert.Equal(1, tramos[1].MediosDias);
    }

    [Fact]
    public void El_hueco_libre_va_de_la_salida_a_la_siguiente_entrada_sin_contar_anuladas()
    {
        var ventas = new[]
        {
            Reserva(new DateTime(2026, 12, 1), new DateTime(2026, 12, 5)),
            Reserva(new DateTime(2026, 12, 5), new DateTime(2026, 12, 8)),   // cambio el mismo día: sin hueco
            Reserva(new DateTime(2026, 12, 9), new DateTime(2026, 12, 10), anulada: true),
            Reserva(new DateTime(2026, 12, 11), new DateTime(2026, 12, 14)),
        };
        var h = Assert.Single(CalendarioReservas.Huecos(ventas));
        Assert.Equal(new DateTime(2026, 12, 8), h.Desde);
        Assert.Equal(new DateTime(2026, 12, 11), h.Hasta);
        Assert.Equal(3, h.Noches);
    }

    [Fact]
    public void Una_reserva_dentro_de_otra_no_abre_un_hueco_falso()
    {
        var ventas = new[]
        {
            Reserva(new DateTime(2026, 12, 1), new DateTime(2026, 12, 10)),
            Reserva(new DateTime(2026, 12, 3), new DateTime(2026, 12, 5)),
            Reserva(new DateTime(2026, 12, 10), new DateTime(2026, 12, 12)),
        };
        Assert.Empty(CalendarioReservas.Huecos(ventas));
    }

    [Theory]
    [InlineData(2026, 12, 20, 2026, 12, 25, EstadoReserva.Finalizada)]
    [InlineData(2026, 12, 20, 2026, 12, 26, EstadoReserva.EnCurso)]  // sale hoy: aún en curso
    [InlineData(2026, 12, 26, 2026, 12, 28, EstadoReserva.EnCurso)]  // entra hoy
    [InlineData(2026, 12, 27, 2026, 12, 30, EstadoReserva.Futura)]
    public void El_estado_sale_de_las_fechas_y_de_hoy(int a1, int m1, int d1, int a2, int m2, int d2, EstadoReserva esperado) =>
        Assert.Equal(esperado, CalendarioReservas.Estado(Reserva(new DateTime(a1, m1, d1), new DateTime(a2, m2, d2)), Hoy));

    [Fact]
    public void La_anulada_es_anulada_sea_cual_sea_su_fecha() =>
        Assert.Equal(EstadoReserva.Anulada, CalendarioReservas.Estado(Reserva(new DateTime(2026, 12, 27), new DateTime(2026, 12, 30), anulada: true), Hoy));

    [Fact]
    public void Sin_fecha_de_salida_cuenta_las_noches()
    {
        var v = Reserva(new DateTime(2026, 12, 28), new DateTime(2026, 12, 28));
        v.FechaFin = null;
        v.Cantidad = 3;
        Assert.Equal(new DateTime(2026, 12, 31), CalendarioReservas.Salida(v));
    }

    [Fact]
    public void La_ocupacion_del_mes_cuenta_las_noches_que_caen_en_el_mes()
    {
        var ventas = new[]
        {
            Reserva(new DateTime(2026, 11, 28), new DateTime(2026, 12, 3)), // 2 noches de diciembre (1 y 2)
            Reserva(new DateTime(2026, 12, 10), new DateTime(2026, 12, 15)), // 5
            Reserva(new DateTime(2026, 12, 12), new DateTime(2026, 12, 14)), // solapada: no suma
            Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 22), anulada: true),
            Reserva(new DateTime(2026, 12, 30), new DateTime(2027, 1, 4)),  // 2 (30 y 31)
        };
        var o = CalendarioReservas.Ocupacion(10, ventas, 2026, 12);
        Assert.Equal(9, o.NochesOcupadas);
        Assert.Equal(31, o.NochesMes);
        Assert.Equal(22, o.NochesLibres);
        Assert.Equal(29, o.Porcentaje);
        Assert.Equal(2, CalendarioReservas.NochesEnMes(ventas[^1], 2026, 12));
        Assert.Equal(3, CalendarioReservas.NochesEnMes(ventas[^1], 2027, 1));
    }

    [Fact]
    public void Las_cinco_clases_de_la_tasa()
    {
        var futura = Reserva(new DateTime(2026, 12, 27), new DateTime(2026, 12, 30));
        Assert.Equal(ClaseTasa.Pendiente, CalendarioReservas.Tasa(futura, 23.10m, true, Hoy));

        var enviada = Reserva(new DateTime(2026, 12, 24), new DateTime(2026, 12, 28));
        enviada.EnlaceTasaEnviado = new DateTime(2026, 12, 24, 10, 0, 0);
        Assert.Equal(ClaseTasa.EnlaceEnviado, CalendarioReservas.Tasa(enviada, 30.80m, true, Hoy));

        var cobrada = Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 24));
        cobrada.EnlaceTasaEnviado = new DateTime(2026, 12, 20);
        cobrada.TasaCobrada = 30.80m;
        Assert.Equal(ClaseTasa.Cobrada, CalendarioReservas.Tasa(cobrada, 30.80m, true, Hoy));

        var deuda = Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 24));
        deuda.EnlaceTasaEnviado = new DateTime(2026, 12, 20);
        Assert.Equal(ClaseTasa.SinCobrarTrasSalida, CalendarioReservas.Tasa(deuda, 30.80m, true, Hoy));

        var exenta = Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 24));
        exenta.EstanciaExenta = true;
        Assert.Equal(ClaseTasa.Exenta, CalendarioReservas.Tasa(exenta, 0m, true, Hoy));

        // Sin nadie que pague (todos menores) también es exenta; en un piso sin tarifa no hay tasa.
        Assert.Equal(ClaseTasa.Exenta, CalendarioReservas.Tasa(Reserva(new DateTime(2026, 12, 27), new DateTime(2026, 12, 30)), 0m, true, Hoy));
        Assert.Equal(ClaseTasa.SinTasa, CalendarioReservas.Tasa(Reserva(new DateTime(2026, 12, 20), new DateTime(2026, 12, 24)), null, false, Hoy));
    }

    [Fact]
    public void La_tasa_con_iva_redondea_a_centimos_como_la_web()
    {
        // 2 adultos × 3 noches × 3,50 € = 21,00 € + 10 % = 23,10 €; 1,75 € + 10 % = 1,925 → 1,93 €.
        Assert.Equal(23.10m, CalendarioReservas.ConIva(21.00m, 10));
        Assert.Equal(1.93m, CalendarioReservas.ConIva(1.75m, 10));
        Assert.Equal(ServicioWebHuespedes.Importe(new DatosEnlaceTasa("r", "c", "p", "m", new DateTime(2026, 12, 1), new DateTime(2026, 12, 2), 1, 0, 175, 0, 10, new DateTime(2027, 1, 1))).Total,
            (int)(CalendarioReservas.ConIva(1.75m, 10) * 100));
    }
}
