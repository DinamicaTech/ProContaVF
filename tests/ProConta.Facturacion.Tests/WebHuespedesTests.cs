using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Enlace para el huésped sin BD (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, entrega 2): el enlace firmado es el que espera la web
/// de huéspedes (mismo token que su función firmar), sus datos salen de la venta y la tarifa, el mensaje lleva el enlace, y los cobros de la web se leen
/// de los movimientos de PayPal y se llevan a la venta. Datos inventados.
/// </summary>
[Trait("Area", "Facturacion")]
public sealed class WebHuespedesTests
{
    private static readonly ParametrosImpuestoTuristico Parametros = new(
    [
        new(1, "Castelldefels", "ET4", new DateTime(2026, 4, 1), 1.75m, 0m, "Ley"),
        new(2, "Castelldefels", "ET4", new DateTime(2026, 10, 1), 1.75m, 1.75m, "Recargo"),
    ]);

    private static readonly IReadOnlyDictionary<int, (string Nombre, string? Municipio)> Pisos = new Dictionary<int, (string, string?)>
    {
        [10] = ("Àtic Castelldefels", "CASTELLDEFELS"),
        [12] = ("Piso de Madrid", "Madrid"),
    };

    private static VentaPorFacturar Venta(int id = 7, int activo = 10, int? personas = 3, int? menores = 1) => new()
    {
        IdVentaPorFacturar = id, IdSociedad = "T01", IdOrigenVenta = 1, IdActivo = activo, FechaReferencia = new DateTime(2026, 12, 28), FechaFin = new DateTime(2027, 1, 3),
        Cantidad = 6, Personas = personas, Menores = menores, Referencia = "HM4JR5TNCD", IdAvaibook = "1a2b3c4d5e", Titular = "Ana Prueba",
    };

    [Fact]
    public void ElTokenEsElMismoQueFirmaLaWebDeHuespedes()
    {
        // Generado con src/enlace.js (firmar) de DinamicaTech/web-huespedes con la misma clave y los mismos datos.
        const string esperado =
            "eyJ2IjoxLCJyIjoiMUEyQjNDNEQ1RSIsImMiOiJITTRKUjVUTkNEIiwicCI6IsOAdGljIENhc3RlbGxkZWZlbHMiLCJtdSI6IkNhc3RlbGxkZWZlbHMiLCJlIjoiMjAyNi0xMi0yOCIsInMiOiIyMDI3LTAxLTAzIiwiYSI6MiwibSI6MSwidGciOjE3NSwidG0iOjE3NSwiaSI6MTAsIngiOiIyMDI3LTAyLTAyIn0" +
            ".kNEKqQDInAj7okwd_rmR1ZJNoyITRS9PukWYZXNTTEI";
        var datos = ServicioWebHuespedes.Datos(Venta(), Pisos, Parametros, 10, new DateTime(2026, 12, 23));
        Assert.True(datos.EsCorrecto);
        Assert.Equal(esperado, ServicioWebHuespedes.Token(datos.Valor, "clave-de-prueba-123456"));
        Assert.Equal("https://tasa.dinamica.tech/?t=" + esperado, ServicioWebHuespedes.Url("https://tasa.dinamica.tech", esperado));
    }

    [Fact]
    public void LosDatosSalenDeLaVentaYDeLaTarifaDelDiaDeEntrada()
    {
        var d = ServicioWebHuespedes.Datos(Venta(), Pisos, Parametros, 10, new DateTime(2026, 12, 23)).Valor;
        Assert.Equal("1A2B3C4D5E", d.Reserva);
        Assert.Equal("HM4JR5TNCD", d.Codigo);
        Assert.Equal("Castelldefels", d.Municipio);
        Assert.Equal(2, d.Adultos);
        Assert.Equal(1, d.Menores);
        Assert.Equal(175, d.TarifaGeneralCentimos);
        Assert.Equal(175, d.RecargoCentimos);
        Assert.Equal(new DateTime(2027, 2, 2), d.Caducidad);

        // Sin código de Avaibook, «V» y el número de la venta; sin personas, adultos 0 (la web pone 1 como mínimo).
        var sinCodigo = Venta(personas: null, menores: null);
        sinCodigo.IdAvaibook = null;
        var d2 = ServicioWebHuespedes.Datos(sinCodigo, Pisos, Parametros, 10, new DateTime(2026, 12, 23)).Valor;
        Assert.Equal("V7", d2.Reserva);
        Assert.Equal(0, d2.Adultos);
        Assert.True(ServicioWebHuespedes.EsDeLaVenta(Venta(), "V7"));
        Assert.True(ServicioWebHuespedes.EsDeLaVenta(Venta(), "1A2B3C4D5E"));
        Assert.False(ServicioWebHuespedes.EsDeLaVenta(Venta(), "V8"));
    }

    [Fact]
    public void SinTasaQueCobrarNoHayEnlace()
    {
        var hoy = new DateTime(2026, 12, 23);
        var anulada = Venta();
        anulada.Anulada = true;
        var exenta = Venta();
        exenta.EstanciaExenta = true;
        var vieja = Venta();
        vieja.FechaReferencia = new DateTime(2026, 10, 1);
        vieja.FechaFin = new DateTime(2026, 10, 5);
        Assert.False(ServicioWebHuespedes.Datos(anulada, Pisos, Parametros, 10, hoy).EsCorrecto);
        Assert.False(ServicioWebHuespedes.Datos(exenta, Pisos, Parametros, 10, hoy).EsCorrecto);
        Assert.False(ServicioWebHuespedes.Datos(Venta(activo: 12), Pisos, Parametros, 10, hoy).EsCorrecto);
        Assert.False(ServicioWebHuespedes.Datos(Venta(activo: 99), Pisos, Parametros, 10, hoy).EsCorrecto);
        var r = ServicioWebHuespedes.Datos(vieja, Pisos, Parametros, 10, hoy);
        Assert.False(r.EsCorrecto);
        Assert.Contains("caducado", r.Errores[0].Mensaje);
    }

    [Fact]
    public void ElMensajeLlevaElEnlaceAunqueLaPlantillaNoLoPida()
    {
        var d = ServicioWebHuespedes.Datos(Venta(), Pisos, Parametros, 10, new DateTime(2026, 12, 23)).Valor;
        var porDefecto = ServicioWebHuespedes.Mensaje(null, "https://x/?t=1", d);
        Assert.EndsWith("\n\nhttps://x/?t=1", porDefecto);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(porDefecto, "https://x/").Cast<System.Text.RegularExpressions.Match>());
        Assert.Contains("Esperamos que disfrutes de tu estancia", porDefecto);
        Assert.True(porDefecto.Length < ServicioWebHuespedes.LongitudMaximaMensaje);
        Assert.Equal("Hola Ana Prueba\nhttps://x/?t=1", ServicioWebHuespedes.Mensaje("Hola {huesped}", "https://x/?t=1", d, "Ana Prueba"));
    }

    private sealed class WebFalsa(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public string? Cuerpo { get; private set; }
        public Uri? Direccion { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken cancelacion)
        {
            Direccion = peticion.RequestUri;
            Cuerpo = peticion.Content is null ? null : await peticion.Content.ReadAsStringAsync(cancelacion);
            return responder(peticion);
        }
    }

    [Fact]
    public async Task ElAcortadorPideElEnlaceCortoALaWeb()
    {
        var web = new WebFalsa(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"url\":\"https://tasa.example/k/AbCdEfGhIj\"}") });
        var r = await new AcortadorEnlacesHttp(new HttpClient(web)).AcortarAsync("https://tasa.example/", "datos.firma");
        Assert.True(r.EsCorrecto);
        Assert.Equal("https://tasa.example/k/AbCdEfGhIj", r.Valor);
        Assert.Equal("https://tasa.example/api/corto", web.Direccion!.ToString());
        Assert.Equal("{\"t\":\"datos.firma\"}", web.Cuerpo);
    }

    [Fact]
    public async Task SiLaWebNoAcortaDiceElMotivo()
    {
        var rechazo = await new AcortadorEnlacesHttp(new HttpClient(new WebFalsa(_ => new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":\"invalido\"}") })))
            .AcortarAsync("https://tasa.example", "datos.firma");
        Assert.False(rechazo.EsCorrecto);
        Assert.Contains("clave", rechazo.Errores[0].Causa ?? rechazo.Errores[0].Mensaje);
        var caida = await new AcortadorEnlacesHttp(new HttpClient(new WebFalsa(_ => throw new HttpRequestException("sin red"))))
            .AcortarAsync("https://tasa.example", "datos.firma");
        Assert.False(caida.EsCorrecto);
        Assert.Equal("WebHuespedes.SinRespuesta", caida.Errores[0].Codigo);
    }

    private static string Json(string invoice, string custom) =>
        "{\"transaction_info\":{\"transaction_id\":\"X\",\"invoice_id\":\"" + invoice + "\",\"custom_field\":\"" + custom + "\"}}";

    [Fact]
    public void LosCobrosDeLaWebSeLeenPorReservaYRestanLasDevoluciones()
    {
        var cobros = ServicioWebHuespedes.LeerCobros(
        [
            ("T1", new DateTime(2026, 12, 23, 10, 0, 0), "S", 23.10m, "EUR", "TT-1A2B3C4D5E", Json("TT-1A2B3C4D5E", "r=1A2B3C4D5E;a=3;m=1")),
            ("T2", new DateTime(2026, 12, 23, 11, 0, 0), "S", 15.40m, "EUR", "TT-V8", Json("TT-V8", "r=V8;a=2;m=0")),
            ("T3", new DateTime(2026, 12, 24, 9, 0, 0), "S", -15.40m, "EUR", "TT-V8", null),
            ("T4", new DateTime(2026, 12, 24, 9, 0, 0), "P", 7.70m, "EUR", "TT-V9", Json("TT-V9", "r=V9;a=1;m=0")),
        ]);
        Assert.Equal(2, cobros.Count);
        var a = Assert.Single(cobros, c => c.Reserva == "1A2B3C4D5E");
        Assert.Equal(23.10m, a.Importe);
        Assert.Equal("T1", a.IdTransaccion);
        Assert.Equal(3, a.Adultos);
        Assert.Equal(1, a.Menores);
        Assert.Equal(0m, Assert.Single(cobros, c => c.Reserva == "V8").Importe);
        Assert.Equal(((string?)"V8", (int?)2, (int?)0), ServicioWebHuespedes.LeerCustom("r=V8;a=2;m=0"));
        Assert.Equal(((string?)null, (int?)null, (int?)null), ServicioWebHuespedes.LeerCustom(null));
    }

    [Fact]
    public void ElEnlaceParaConfirmarLasPersonasEsElQueEsperaLaWeb()
    {
        // Generado con src/enlace.js (firmar) de DinamicaTech/web-huespedes, rama claude/confirmar-personas, con f, pl, cu y ma.
        const string esperado =
            "eyJ2IjoxLCJyIjoiMUEyQjNDNEQ1RSIsImMiOiJITTRKUjVUTkNEIiwicCI6IsOAdGljIENhc3RlbGxkZWZlbHMiLCJtdSI6IkNhc3RlbGxkZWZlbHMiLCJlIjoiMjAyNi0xMi0yOCIsInMiOiIyMDI3LTAxLTAzIiwiYSI6MiwibSI6MSwidGciOjE3NSwidG0iOjE3NSwiaSI6MTAsIngiOiIyMDI3LTAyLTAyIiwiZiI6InAiLCJwbCI6NCwiY3UiOjEsIm1hIjoxfQ" +
            ".al8V3au3FFS7ILFSM9pviK-ZEuqA8Ja3lPTK1vE3kJU";
        var datos = ServicioWebHuespedes.Datos(Venta(), Pisos, Parametros, 10, new DateTime(2026, 12, 23));
        Assert.True(datos.EsCorrecto);
        var conexion = new ConexionWebHuespedes("T01", true, "https://tasa.dinamica.tech/", "clave", null, 0, null, 10);
        Assert.Equal(esperado, ServicioWebHuespedes.Token(ServicioWebHuespedes.ParaPersonas(datos.Valor, conexion), "clave-de-prueba-123456"));
        var mensaje = ServicioWebHuespedes.Mensaje(ServicioWebHuespedes.MensajePersonasPorDefecto, "https://tasa.dinamica.tech/k/abc", datos.Valor);
        Assert.EndsWith("https://tasa.dinamica.tech/k/abc", mensaje);
        Assert.DoesNotContain("tax", mensaje, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LoConfirmadoEnLaWebSeLeeYSeApuntaSinContarLosBebesNiPisarLoEscritoAMano()
    {
        var leidas = ServicioWebHuespedes.LeerPersonas("""
            {"pagadas": {}, "personas": {"1A2B3C4D5E": {"a": 2, "n": 1, "b": 1, "m": 2, "cuna": true, "fecha": "2026-12-28T19:30:05Z"},
             "MAL": {"a": 0, "n": 0, "b": 0, "m": 0}, "OTRA": "x"}}
            """);
        var p = Assert.Single(leidas);
        Assert.Equal(new PersonasWeb("1A2B3C4D5E", 2, 1, 1, 2, true, new DateTime(2026, 12, 28, 19, 30, 5, DateTimeKind.Utc)), p);
        Assert.Empty(ServicioWebHuespedes.LeerPersonas("""{"pagadas": {}}"""));

        var v = Venta(personas: 2, menores: null);
        v.OrigenPersonas = OrigenOcupacion.Avaibook;
        Assert.Equal("", ServicioWebHuespedes.AplicarConfirmadas(v, p));
        Assert.Equal(3, v.Personas);
        Assert.Equal(1, v.Menores);
        Assert.Equal(1, v.Bebes);
        Assert.Equal(2, v.Mascotas);
        Assert.True(v.Cuna);
        Assert.Equal(new DateTime(2026, 12, 28, 20, 30, 5), v.PersonasConfirmadas);
        Assert.Equal(OrigenOcupacion.Web, v.OrigenPersonas);
        Assert.Null(ServicioWebHuespedes.AplicarConfirmadas(v, p));

        var mano = Venta(personas: 5, menores: 2);
        mano.OrigenPersonas = OrigenOcupacion.Mano;
        mano.OrigenMenores = OrigenOcupacion.Mano;
        Assert.Contains("a mano", ServicioWebHuespedes.AplicarConfirmadas(mano, p));
        Assert.Equal(5, mano.Personas);
        Assert.Equal(2, mano.Menores);
        Assert.Equal(1, mano.Bebes);
    }

    [Fact]
    public void LasPersonasDeLaWebNoPisanLasApuntadasAMano()
    {
        var v = Venta(personas: 2, menores: null);
        v.OrigenPersonas = OrigenOcupacion.Avaibook;
        Assert.Equal("", ServicioWebHuespedes.AplicarPersonas(v, 3, 1));
        Assert.Equal(4, v.Personas);
        Assert.Equal(1, v.Menores);
        Assert.Equal(OrigenOcupacion.Web, v.OrigenPersonas);
        Assert.Equal(OrigenOcupacion.Web, v.OrigenMenores);
        Assert.Null(ServicioWebHuespedes.AplicarPersonas(v, 3, 1));

        var mano = Venta(personas: 5, menores: 2);
        mano.OrigenPersonas = OrigenOcupacion.Mano;
        mano.OrigenMenores = OrigenOcupacion.Mano;
        Assert.Contains("a mano", ServicioWebHuespedes.AplicarPersonas(mano, 3, 1));
        Assert.Equal(5, mano.Personas);
        Assert.Equal(2, mano.Menores);
    }

    [Fact]
    public void ElInformeSeparaLoCobradoEnLaWebDeLoPendiente()
    {
        var pagada = Venta(id: 1);
        pagada.TasaCobrada = 23.10m;
        var pendiente = Venta(id: 2, personas: 2, menores: 0);
        var semestre = SemestreTuristico.De(pagada.FechaReferencia);
        var informe = ServicioImpuestoTuristico.Calcular(semestre, [pagada, pendiente], Pisos, new Dictionary<int, string> { [1] = "Airbnb" }, Parametros);
        Assert.Equal(23.10m, informe.Cobrado);
        Assert.Equal(1, informe.ReservasCobradas);
        Assert.Equal(1, informe.ReservasPendientesCobro);
        // 2 adultos × 6 noches × 3,50 = 42,00 de tasa sin IVA.
        Assert.Equal(42.00m, informe.PendienteCobro);
        // Lo cobrado no cambia lo que se declara.
        Assert.Equal(2 * 6 * 3.50m + 2 * 6 * 3.50m, informe.Total);
    }

    [Theory]
    // Entrada 28/12, salida 03/01. Con −1, desde el 29/12 (la primera mañana en el piso); con 0, desde el 28/12; con 2, desde el 26/12; siempre hasta la salida.
    [InlineData(-1, "2026-12-28", false)]
    [InlineData(-1, "2026-12-29", true)]
    [InlineData(0, "2026-12-28", true)]
    [InlineData(0, "2026-12-27", false)]
    [InlineData(2, "2026-12-26", true)]
    [InlineData(2, "2026-12-25", false)]
    [InlineData(0, "2027-01-03", true)]
    [InlineData(0, "2027-01-04", false)]
    public void ElEnvioAutomaticoVaDesdeLosDiasAntesHastaLaSalida(int diasAntes, string hoy, bool toca)
    {
        var v = Venta();
        v.IdApiAvaibook = "12345";
        var d = ServicioWebHuespedes.Datos(v, Pisos, Parametros, 10, new DateTime(2026, 12, 20)).Valor;
        Assert.Equal(toca, ServicioWebHuespedes.TocaEnviar(v, d, diasAntes, DateTime.Parse(hoy, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void NoSeEnviaDosVecesNiAQuienPagoNiSinElIdDelApi()
    {
        var hoy = new DateTime(2026, 12, 29);
        var v = Venta();
        var d = ServicioWebHuespedes.Datos(v, Pisos, Parametros, 10, hoy).Valor;
        Assert.False(ServicioWebHuespedes.TocaEnviar(v, d, 0, hoy));
        v.IdApiAvaibook = "12345";
        Assert.True(ServicioWebHuespedes.TocaEnviar(v, d, 0, hoy));
        v.EnlaceTasaEnviado = new DateTime(2026, 12, 28, 10, 0, 0);
        Assert.False(ServicioWebHuespedes.TocaEnviar(v, d, 0, hoy));
        v.EnlaceTasaEnviado = null;
        v.TasaCobrada = 46.20m;
        Assert.False(ServicioWebHuespedes.TocaEnviar(v, d, 0, hoy));
    }

    [Fact]
    public void LaAccionEmpiezaPreparandoCadaDiaALasDiez()
    {
        var a = new AccionEnlaceTasa(new ServicioWebHuespedes(null!), null);
        Assert.Equal("TASAWEB", a.Codigo);
        Assert.True(a.EmiteOEnvia(null));
        Assert.Equal(ProConta.Automatizaciones.NivelAutomatizacion.PrepararYAvisar, a.PorDefecto.Nivel);
        Assert.Equal(ProConta.Automatizaciones.TipoHorario.CadaDia, a.PorDefecto.Horario.Tipo);
        Assert.Equal(new TimeSpan(10, 0, 0), a.PorDefecto.Horario.Hora);
        var v = Venta();
        var d = ServicioWebHuespedes.Datos(v, Pisos, Parametros, 10, new DateTime(2026, 12, 20)).Valor;
        Assert.Equal("Venta 7 · Àtic Castelldefels · 28/12–03/01 · Ana Prueba", AccionEnlaceTasa.Linea(v, d));
    }

    [Fact]
    public void ElAvisoEnsenaPersonasImporteYElMensaje()
    {
        var v = Venta();
        var d = ServicioWebHuespedes.Datos(v, Pisos, Parametros, 10, new DateTime(2026, 12, 20)).Valor;
        var (noches, pagan, cuota, iva, total) = ServicioWebHuespedes.Importe(d);
        Assert.Equal(6, noches);
        Assert.Equal(6, pagan);
        Assert.Equal(d.Adultos * 6 * (d.TarifaGeneralCentimos + d.RecargoCentimos), cuota);
        Assert.Equal((cuota * 10 + 50) / 100, iva);
        Assert.Equal(cuota + iva, total);
        var ficha = AccionEnlaceTasa.Ficha(v, d, "Hello!\nhttps://tasa.example.invalid/k/abc", null).Split('\n');
        Assert.Equal("Venta 7 · Àtic Castelldefels · 28/12–03/01 · Ana Prueba", ficha[0]);
        Assert.Contains("6 noches", ficha[1]);
        Assert.EndsWith($"= {(total / 100m).ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("es-ES"))} €", ficha[1]);
        Assert.Equal("Mensaje que recibirá:", ficha[2]);
        Assert.Equal("https://tasa.example.invalid/k/abc", ficha[^1]);
    }

    [Fact]
    public void PasadasSieteNochesSoloPaganSiete()
    {
        var d = ServicioWebHuespedes.Datos(Venta(), Pisos, Parametros, 10, new DateTime(2026, 12, 20)).Valor with { Salida = new DateTime(2027, 1, 10), Adultos = 2 };
        var (noches, pagan, cuota, _, _) = ServicioWebHuespedes.Importe(d);
        Assert.Equal(13, noches);
        Assert.Equal(7, pagan);
        Assert.Equal(2 * 7 * (d.TarifaGeneralCentimos + d.RecargoCentimos), cuota);
    }
}
