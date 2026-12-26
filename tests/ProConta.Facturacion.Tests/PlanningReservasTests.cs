using System.Text;
using System.Text.Json;
using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Pestaña «Planning» de Ventas por facturar sin pantalla (facturacion/reservas/planilla-de-reservas/planning, entrega 2): lo que queda por hacer en cada
/// reserva con «hoy» inyectado, el rango de reservas, la lectura del código y de la hora escritos en la celda, la consulta firmada a la web de huéspedes y
/// la planilla impresa. Datos inventados.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class PlanningReservasTests
{
    private static readonly DateTime Hoy = new(2026, 12, 26);

    private static VentaPorFacturar Reserva(DateTime entrada, DateTime salida, string? codigo = null, DateTime? enviado = null, bool anulada = false) => new()
    {
        IdVentaPorFacturar = 7, IdSociedad = "T01", IdOrigenVenta = 1, IdActivo = 10, FechaReferencia = entrada, FechaFin = salida, Cantidad = (salida - entrada).Days,
        Importe = 500m, Titular = "Huésped de prueba", Anulada = anulada, Personas = 2, CodigoAcceso = codigo, CodigoAccesoEnviado = enviado,
    };

    private static string[] Textos(IReadOnlyList<TareaReserva> t) => t.Select(x => x.Texto).ToArray();

    [Fact]
    public void A_mas_de_una_semana_de_la_entrada_no_hay_nada_que_hacer()
    {
        var v = Reserva(Hoy.AddDays(8), Hoy.AddDays(12));
        Assert.Empty(PlanningReservas.PorHacer(v, ClaseTasa.Pendiente, Hoy));
    }

    [Fact]
    public void A_una_semana_toca_apuntar_el_codigo_y_a_tres_dias_enviarlo()
    {
        Assert.Equal(["Apuntar el código"], Textos(PlanningReservas.PorHacer(Reserva(Hoy.AddDays(7), Hoy.AddDays(10)), ClaseTasa.Pendiente, Hoy)));
        Assert.Empty(PlanningReservas.PorHacer(Reserva(Hoy.AddDays(4), Hoy.AddDays(8), "418822"), ClaseTasa.Pendiente, Hoy));
        Assert.Equal(["Enviar el código"], Textos(PlanningReservas.PorHacer(Reserva(Hoy.AddDays(3), Hoy.AddDays(8), "418822"), ClaseTasa.Pendiente, Hoy)));
        Assert.Empty(PlanningReservas.PorHacer(Reserva(Hoy.AddDays(3), Hoy.AddDays(8), "418822", Hoy.AddDays(-1)), ClaseTasa.Pendiente, Hoy));
    }

    [Fact]
    public void La_vispera_toca_enviar_el_enlace_si_la_tasa_esta_pendiente()
    {
        var v = Reserva(Hoy.AddDays(1), Hoy.AddDays(4), "418822", Hoy);
        Assert.Equal(["Enviar el enlace"], Textos(PlanningReservas.PorHacer(v, ClaseTasa.Pendiente, Hoy)));
        Assert.Empty(PlanningReservas.PorHacer(v, ClaseTasa.EnlaceEnviado, Hoy));
        Assert.Empty(PlanningReservas.PorHacer(v, ClaseTasa.Exenta, Hoy));
    }

    [Fact]
    public void En_curso_sin_pagar_toca_cobrar_la_tasa()
    {
        var v = Reserva(Hoy.AddDays(-2), Hoy.AddDays(2), "418822", Hoy.AddDays(-3));
        var t = Assert.Single(PlanningReservas.PorHacer(v, ClaseTasa.EnlaceEnviado, Hoy));
        Assert.Equal(new TareaReserva(NivelTareaReserva.EnCurso, "Cobrar la tasa"), t);
        Assert.Empty(PlanningReservas.PorHacer(v, ClaseTasa.Cobrada, Hoy));
    }

    [Fact]
    public void Finalizada_avisa_de_la_tasa_sin_cobrar_y_de_facturar()
    {
        var v = Reserva(Hoy.AddDays(-6), Hoy.AddDays(-2), "418822", Hoy.AddDays(-7));
        var t = PlanningReservas.PorHacer(v, ClaseTasa.SinCobrarTrasSalida, Hoy);
        Assert.Equal(["Tasa sin cobrar", "Facturar"], Textos(t));
        Assert.Equal(NivelTareaReserva.Alerta, t[0].Nivel);
        // Ya cobrada y facturada (o en un borrador): nada.
        v.IdFactura = 3;
        Assert.Empty(PlanningReservas.PorHacer(v, ClaseTasa.Cobrada, Hoy));
    }

    [Fact]
    public void Una_anulada_no_tiene_nada_que_hacer()
    {
        Assert.Empty(PlanningReservas.PorHacer(Reserva(Hoy.AddDays(1), Hoy.AddDays(3), anulada: true), ClaseTasa.Pendiente, Hoy));
    }

    [Fact]
    public void Por_atender_deja_fuera_las_finalizadas_al_dia()
    {
        var pasada = Reserva(Hoy.AddDays(-6), Hoy.AddDays(-2));
        var futura = Reserva(Hoy.AddDays(20), Hoy.AddDays(25));
        Assert.False(PlanningReservas.EnRango(pasada, RangoPlanning.PorAtender, false, Hoy, 2026));
        Assert.True(PlanningReservas.EnRango(pasada, RangoPlanning.PorAtender, true, Hoy, 2026));
        Assert.True(PlanningReservas.EnRango(futura, RangoPlanning.PorAtender, false, Hoy, 2026));
        Assert.True(PlanningReservas.EnRango(pasada, RangoPlanning.MesEnCurso, false, Hoy, 2026));
        Assert.False(PlanningReservas.EnRango(futura, RangoPlanning.MesEnCurso, false, Hoy, 2026));
        Assert.False(PlanningReservas.EnRango(futura, RangoPlanning.Ejercicio, false, Hoy, 2026));
        Assert.True(PlanningReservas.EnRango(futura, RangoPlanning.Ejercicio, false, Hoy, 2027));
    }

    [Theory]
    [InlineData("418822", "418822")]
    [InlineData(" 418 822 ", "418822")]
    [InlineData("41-88-22", "41-88-22")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void El_codigo_admite_cifras_espacios_y_guiones(string? texto, string? esperado)
    {
        Assert.True(PlanningReservas.LeerCodigo(texto, out var codigo));
        Assert.Equal(esperado?.Replace("-", ""), codigo);
    }

    [Theory]
    [InlineData("41882A")]
    [InlineData("12345678901")]
    [InlineData("#418822")]
    public void El_codigo_con_letras_o_demasiado_largo_no_vale(string texto) =>
        Assert.False(PlanningReservas.LeerCodigo(texto, out _));

    [Theory]
    [InlineData("18", "18:00")]
    [InlineData("18:30", "18:30")]
    [InlineData("18.30", "18:30")]
    [InlineData("18,30", "18:30")]
    [InlineData("18h", "18:00")]
    [InlineData("18h30", "18:30")]
    [InlineData("1830", "18:30")]
    [InlineData("930", "09:30")]
    [InlineData("9:05", "09:05")]
    [InlineData(" ", null)]
    public void La_hora_de_llegada_se_escribe_como_se_quiera_y_se_guarda_HH_mm(string texto, string? esperada)
    {
        Assert.True(PlanningReservas.LeerHora(texto, out var hora));
        Assert.Equal(esperada, hora);
    }

    [Theory]
    [InlineData("25")]
    [InlineData("18:75")]
    [InlineData("tarde")]
    [InlineData("18:3")]
    public void Lo_que_no_es_una_hora_no_vale(string texto) => Assert.False(PlanningReservas.LeerHora(texto, out _));

    [Fact]
    public void La_consulta_de_pagadas_va_firmada_con_la_clave_y_lleva_su_hora()
    {
        const string clave = "clave-de-pruebas-que-no-se-usa-en-produccion";
        var token = ServicioWebHuespedes.TokenConsulta(["12345678", "V77"], new DateTime(2026, 12, 26, 13, 40, 5, DateTimeKind.Utc), clave);
        var partes = token.Split('.');
        Assert.Equal(2, partes.Length);
        static byte[] De64(string t) => Convert.FromBase64String(t.Replace('-', '+').Replace('_', '/').PadRight(t.Length + (4 - t.Length % 4) % 4, '='));
        using var doc = JsonDocument.Parse(De64(partes[0]));
        Assert.Equal(1, doc.RootElement.GetProperty("v").GetInt32());
        Assert.Equal("pagadas", doc.RootElement.GetProperty("q").GetString());
        Assert.Equal(["12345678", "V77"], doc.RootElement.GetProperty("r").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Equal("2026-12-26T13:40:05Z", doc.RootElement.GetProperty("h").GetString());
        var firma = System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(clave), Encoding.ASCII.GetBytes(partes[0]));
        Assert.Equal(firma, De64(partes[1]));
    }

    [Fact]
    public void De_la_respuesta_de_la_web_se_toman_solo_los_cobros_con_importe_en_euros()
    {
        var pagos = ServicioWebHuespedes.LeerPagadas("""
            {"pagadas":{
              "12345678":{"adultos":3,"menores":1,"importe":"46.20","moneda":"EUR","captura":"CAP1","pedido":"PED1","fecha":"2026-12-24"},
              "V77":{"sinDetalle":true},
              "V78":{"importe":"10.00","moneda":"USD","fecha":"2026-12-24"},
              "V79":"raro"}}
            """);
        var p = Assert.Single(pagos);
        Assert.Equal(new PagoTasaWeb("12345678", 46.20m, new DateTime(2026, 12, 24), "CAP1", 3, 1), p);
        Assert.Empty(ServicioWebHuespedes.LeerPagadas("""{"error":"invalido"}"""));
    }

    [Fact]
    public void Se_pregunta_por_las_reservas_sin_cobrar_y_no_anuladas_ni_exentas()
    {
        Assert.True(ServicioWebHuespedes.SePregunta(Reserva(Hoy.AddDays(3), Hoy.AddDays(6)), Hoy));
        Assert.False(ServicioWebHuespedes.SePregunta(Reserva(Hoy.AddDays(3), Hoy.AddDays(6), anulada: true), Hoy));
        var cobrada = Reserva(Hoy.AddDays(-3), Hoy.AddDays(1));
        cobrada.TasaCobrada = 23.10m;
        Assert.False(ServicioWebHuespedes.SePregunta(cobrada, Hoy));
        var exenta = Reserva(Hoy.AddDays(3), Hoy.AddDays(6));
        exenta.EstanciaExenta = true;
        Assert.False(ServicioWebHuespedes.SePregunta(exenta, Hoy));
        // Salida hace más de un mes: el enlace ya no vale, no se pregunta.
        Assert.False(ServicioWebHuespedes.SePregunta(Reserva(Hoy.AddDays(-60), Hoy.AddDays(-55)), Hoy));
    }

    [Fact]
    public void La_planilla_impresa_escapa_lo_escrito_y_marca_lo_hecho()
    {
        var fila = new FilaPlanillaImpresa("28/12 – 3/1", "6", "<b>Ana</b> & Co", "3 (1 menor)", "+34 600 000 000", "418822", true, "46,20 €", true, "web", "18:30",
            "Llega \"tarde\"", false, false, false);
        var hueco = new FilaPlanillaImpresa("3/1 – 5/1", "2", "libre · 2 noches", "", "", "", false, "", false, "", "", "", false, false, false, EsHueco: true);
        var html = ImpresionPlanilla.Html("Planilla de reservas", "Reservas por atender", [new PisoPlanillaImpreso("Piso Playa", "1 reserva · nada por hacer", [fila, hueco])]);
        Assert.Contains("size:A4 landscape", html);
        Assert.Contains("Piso Playa", html);
        Assert.Contains("&lt;b&gt;Ana&lt;/b&gt; &amp; Co", html);
        Assert.DoesNotContain("<b>Ana</b>", html);
        Assert.Contains("Llega &quot;tarde&quot;", html);
        Assert.Contains("<tr class=\"hueco\"><td>3/1 ", html);
    }
}
