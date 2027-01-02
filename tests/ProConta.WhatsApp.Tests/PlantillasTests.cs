using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json;
using ProConta.WhatsApp;
using ProConta.WhatsApp.UI;
using ProConta.WhatsApp.UI.Vistas;

namespace ProConta.WhatsApp.Tests;

/// <summary>Meta falsa: guarda cada petición y contesta lo que diga la prueba.</summary>
internal sealed class MetaFalsa(Func<HttpRequestMessage, string?, (HttpStatusCode, string)> responder) : HttpMessageHandler
{
    public List<(HttpRequestMessage Peticion, string? Cuerpo)> Peticiones { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Peticiones.Add((request, cuerpo));
        var (estado, texto) = responder(request, cuerpo);
        return new HttpResponseMessage(estado) { Content = new StringContent(texto, Encoding.UTF8, "application/json") };
    }
}

/// <summary>Plantillas sintéticas con la forma que da la Graph API.</summary>
internal static class Plantillas
{
    public const string Lista = """
        {"data":[
          {"name":"aviso_cobro","language":"es","status":"APPROVED","category":"UTILITY","id":"111","parameter_format":"POSITIONAL","components":[
            {"type":"HEADER","format":"TEXT","text":"Recibo de {{1}}","example":{"header_text":["noviembre"]}},
            {"type":"BODY","text":"Hola {{1}}, el recibo de {{2}} € se cargará el {{3}}.","example":{"body_text":[["Ana","650,00","1/12"]]}},
            {"type":"FOOTER","text":"Sociedad de prueba"},
            {"type":"BUTTONS","buttons":[{"type":"URL","text":"Ver recibo","url":"https://ejemplo.test/r/{{1}}","example":["abc"]},{"type":"QUICK_REPLY","text":"Gracias"}]}]},
          {"name":"aviso_cobro","language":"en","status":"APPROVED","category":"UTILITY","id":"112","components":[{"type":"BODY","text":"Hi {{1}}"}]},
          {"name":"bienvenida","language":"es","status":"APPROVED","category":"UTILITY","id":"113","parameter_format":"NAMED","components":[
            {"type":"BODY","text":"Hola {{nombre}}, tu código es *{{codigo}}*.","example":{"body_text_named_params":[{"param_name":"nombre","example":"Ana"},{"param_name":"codigo","example":"1234"}]}}]},
          {"name":"factura","language":"es","status":"APPROVED","category":"UTILITY","id":"114","components":[{"type":"HEADER","format":"DOCUMENT"},{"type":"BODY","text":"Te enviamos la factura {{1}}."}]},
          {"name":"pendiente","language":"es","status":"PENDING","category":"UTILITY","id":"115","components":[{"type":"BODY","text":"Hola"}]}
        ],"paging":{"cursors":{"before":"a","after":"b"}}}
        """;

    public static IReadOnlyList<PlantillaWhatsApp> Todas() => PlantillaWhatsApp.DeRespuesta(Lista);
    public static PlantillaWhatsApp Una(string nombre, string idioma = "es") => Todas().Single(p => p.Nombre == nombre && p.Idioma == idioma);
}

/// <summary>
/// WhatsApp, entrega 2 (integraciones/whatsapp), sin BD: plantillas leídas de Meta (huecos, ejemplos, cabecera con fichero), el mensaje compuesto,
/// la petición de envío, el idioma por el prefijo, los avisos de estado del intermediario, el orden de los estados y las burbujas.
/// </summary>
[Trait("Area", "WhatsApp")]
public sealed class PlantillasTests
{
    [Fact]
    public void Lee_las_plantillas_con_sus_huecos_ejemplos_y_botones()
    {
        var todas = Plantillas.Todas();
        Assert.Equal(5, todas.Count);
        var p = Plantillas.Una("aviso_cobro");
        Assert.True(p.Aprobada);
        Assert.Equal("TEXT", p.FormatoCabecera);
        Assert.Equal("Sociedad de prueba", p.Pie);
        Assert.Equal(["cabecera:1", "cuerpo:1", "cuerpo:2", "cuerpo:3", "boton0:1"], p.Huecos.Select(h => h.Clave));
        Assert.Equal(["noviembre", "Ana", "650,00", "1/12", "abc"], p.Huecos.Select(h => h.Ejemplo));
        Assert.Equal(2, p.Botones.Count);
        Assert.Null(p.MotivoNoEnviable);
    }

    [Fact]
    public void La_plantilla_con_documento_lleva_el_pdf_en_la_cabecera()
    {
        var f = Plantillas.Una("factura");
        Assert.NotNull(f.MotivoNoEnviablePara(false));
        Assert.Null(f.MotivoNoEnviablePara(true));
        Assert.Contains("Documento", Plantillas.Una("bienvenida").MotivoNoEnviablePara(true));
        var valores = new Dictionary<string, string> { ["cuerpo:1"] = "F1-7" };
        Assert.Equal("[Documento] Factura F1-7.pdf\nTe enviamos la factura F1-7.", f.Componer(valores, "Factura F1-7.pdf"));
        var json = JsonSerializer.Serialize(f.ComponentesEnvio(valores, new FicheroWhatsApp("media.UNO", "Factura F1-7.pdf")));
        Assert.Contains("\"type\":\"header\"", json);
        Assert.Contains("\"document\":{\"id\":\"media.UNO\",\"filename\":\"Factura F1-7.pdf\"}", json);
    }

    [Fact]
    public async Task La_subida_del_pdf_va_en_multipart_al_numero()
    {
        var p = ClienteWhatsApp.PeticionSubida("1000001", "EAAprueba", [1, 2, 3], "Factura.pdf", "application/pdf");
        Assert.Equal(HttpMethod.Post, p.Method);
        Assert.EndsWith("/1000001/media", p.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer", p.Headers.Authorization!.Scheme);
        var cuerpo = await p.Content!.ReadAsStringAsync();
        Assert.Contains("name=messaging_product", cuerpo);
        Assert.Contains("whatsapp", cuerpo);
        Assert.Contains("filename=Factura.pdf", cuerpo);
    }

    [Fact]
    public void Los_huecos_con_nombre_y_las_plantillas_que_no_se_mandan_a_mano()
    {
        var b = Plantillas.Una("bienvenida");
        Assert.True(b.HuecosConNombre);
        Assert.Equal(["nombre", "codigo"], b.Huecos.Select(h => h.Nombre));
        Assert.Equal("1234", b.Huecos[1].Ejemplo);

        var f = Plantillas.Una("factura");
        Assert.True(f.CabeceraConFichero);
        Assert.False(f.SeEnviaSinFichero);
        Assert.Contains("fichero", f.MotivoNoEnviable);

        Assert.Contains("aprobado", Plantillas.Una("pendiente").MotivoNoEnviable);
    }

    [Fact]
    public void Compone_el_mensaje_como_lo_vera_el_cliente()
    {
        var p = Plantillas.Una("aviso_cobro");
        var valores = new Dictionary<string, string> { ["cabecera:1"] = "diciembre", ["cuerpo:1"] = "Ana", ["cuerpo:2"] = "650,00", ["cuerpo:3"] = "1/12", ["boton0:1"] = "x9" };
        Assert.Equal("*Recibo de diciembre*\nHola Ana, el recibo de 650,00 € se cargará el 1/12.\n\nSociedad de prueba\n[Ver recibo] https://ejemplo.test/r/x9\n[Gracias]", p.Componer(valores));
        Assert.Contains("{{2}}", p.Componer(new Dictionary<string, string> { ["cuerpo:1"] = "Ana" }));
        Assert.Equal(4, p.HuecosVacios(new Dictionary<string, string> { ["cuerpo:1"] = "Ana" }).Count);
    }

    [Fact]
    public void La_peticion_de_envio_lleva_los_huecos_en_su_orden_y_el_boton()
    {
        var p = Plantillas.Una("aviso_cobro");
        var valores = new Dictionary<string, string> { ["cabecera:1"] = "diciembre", ["cuerpo:3"] = "1/12", ["cuerpo:1"] = "Ana", ["cuerpo:2"] = "650,00", ["boton0:1"] = "x9" };
        using var peticion = ClienteWhatsApp.PeticionPlantilla("123", "tok", "34600000001", p, valores);
        Assert.Equal("https://graph.facebook.com/v23.0/123/messages", peticion.RequestUri!.ToString());
        using var json = JsonDocument.Parse(peticion.Content!.ReadAsStringAsync().Result);
        var t = json.RootElement.GetProperty("template");
        Assert.Equal("34600000001", json.RootElement.GetProperty("to").GetString());
        Assert.Equal("aviso_cobro", t.GetProperty("name").GetString());
        Assert.Equal("es", t.GetProperty("language").GetProperty("code").GetString());
        var c = t.GetProperty("components");
        Assert.Equal("header", c[0].GetProperty("type").GetString());
        Assert.Equal(["Ana", "650,00", "1/12"], c[1].GetProperty("parameters").EnumerateArray().Select(x => x.GetProperty("text").GetString()));
        Assert.Equal("button", c[2].GetProperty("type").GetString());
        Assert.Equal("url", c[2].GetProperty("sub_type").GetString());
        Assert.Equal("0", c[2].GetProperty("index").GetString());
    }

    [Fact]
    public void Con_huecos_con_nombre_cada_parametro_lleva_su_nombre()
    {
        var p = Plantillas.Una("bienvenida");
        using var peticion = ClienteWhatsApp.PeticionPlantilla("123", "tok", "34600000001", p, new Dictionary<string, string> { ["cuerpo:nombre"] = "Ana", ["cuerpo:codigo"] = "1234" });
        using var json = JsonDocument.Parse(peticion.Content!.ReadAsStringAsync().Result);
        var parametros = json.RootElement.GetProperty("template").GetProperty("components")[0].GetProperty("parameters");
        Assert.Equal("nombre", parametros[0].GetProperty("parameter_name").GetString());
        Assert.Equal("1234", parametros[1].GetProperty("text").GetString());
    }

    [Fact]
    public async Task Lee_todas_las_paginas_de_plantillas()
    {
        var segunda = """{"data":[{"name":"otra","language":"en_US","status":"APPROVED","category":"UTILITY","components":[]}]}""";
        var meta = new MetaFalsa((p, _) => (HttpStatusCode.OK, p.RequestUri!.Query.Contains("after=b") ? segunda
            : Plantillas.Lista.Replace("\"cursors\":{\"before\":\"a\",\"after\":\"b\"}", "\"next\":\"https://graph.facebook.com/v23.0/999/message_templates?after=b\"")));
        var r = await new ClienteWhatsApp(new HttpClient(meta)).LeerPlantillasAsync("999", "tok");
        Assert.True(r.EsCorrecto);
        Assert.Equal(6, r.Valor.Count);
        Assert.Contains("/999/message_templates?fields=", meta.Peticiones[0].Peticion.RequestUri!.ToString());
        Assert.Equal("Bearer", meta.Peticiones[0].Peticion.Headers.Authorization!.Scheme);
    }

    [Theory]
    [InlineData("630 101 125", "es")]
    [InlineData("+34 699 000 000", "es")]
    [InlineData("+44 7700 900123", "en")]
    [InlineData("0033 612345678", "fr")]
    [InlineData("+49 151 1234567", "de")]
    [InlineData("+43 664 1234567", "de")]
    [InlineData("+39 333 1234567", "it")]
    [InlineData(null, "en")]
    public void El_idioma_se_elige_por_el_prefijo(string? movil, string idioma) =>
        Assert.Equal(idioma, PlantillaWhatsApp.IdiomaParaMovil(movil));

    [Fact]
    public void Lee_los_avisos_de_estado_que_guarda_el_intermediario()
    {
        var leido = ServicioWhatsApp.LeerAviso("""{"recibido":"2026-12-27T08:00:00+00:00","status":{"id":"wamid.A=","status":"read","timestamp":"1798358400","recipient_id":"34600000001"}}""");
        Assert.Equal("wamid.A=", leido!.IdMeta);
        Assert.Equal(EstadoMensajeWhatsApp.Leido, leido.Estado);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1798358400).LocalDateTime, leido.Fecha);

        var fallo = ServicioWhatsApp.LeerAviso("""{"status":{"id":"wamid.B","status":"failed","timestamp":"1798358400","errors":[{"code":131026,"title":"Message undeliverable","error_data":{"details":"No tiene WhatsApp"}}]}}""");
        Assert.Equal(EstadoMensajeWhatsApp.Fallido, fallo!.Estado);
        Assert.Contains("131026", fallo.Error);
        Assert.Contains("No tiene WhatsApp", fallo.Error);

        Assert.Null(ServicioWhatsApp.LeerAviso("""{"status":{"id":"wamid.C","status":"deleted"}}"""));
        Assert.Null(ServicioWhatsApp.LeerAviso("no es json"));
    }

    [Theory]
    [InlineData(EstadoMensajeWhatsApp.Enviado, EstadoMensajeWhatsApp.Entregado, true)]
    [InlineData(EstadoMensajeWhatsApp.Entregado, EstadoMensajeWhatsApp.Leido, true)]
    [InlineData(EstadoMensajeWhatsApp.Leido, EstadoMensajeWhatsApp.Entregado, false)]
    [InlineData(EstadoMensajeWhatsApp.Entregado, EstadoMensajeWhatsApp.Fallido, true)]
    [InlineData(EstadoMensajeWhatsApp.Fallido, EstadoMensajeWhatsApp.Leido, false)]
    [InlineData(EstadoMensajeWhatsApp.Enviado, EstadoMensajeWhatsApp.Enviado, false)]
    public void El_estado_solo_avanza(EstadoMensajeWhatsApp actual, EstadoMensajeWhatsApp nuevo, bool avanza) =>
        Assert.Equal(avanza, RepositorioWhatsApp.Avanza(actual, nuevo));

    [Fact]
    public void Las_burbujas_van_con_separador_de_dia_y_sus_marcas()
    {
        var hoy = new DateTime(2026, 12, 27);
        MensajeWhatsApp M(int id, DateTime f, EstadoMensajeWhatsApp e) => new(id, 1, "34600000001", true, "Plantilla", "aviso", "es", "Hola", "w" + id, e, null, f, null, "Pruebas");
        var lista = PanelWhatsAppVM.ConSeparadores([M(3, hoy.AddHours(9), EstadoMensajeWhatsApp.Leido), M(1, hoy.AddDays(-1).AddHours(10), EstadoMensajeWhatsApp.Enviado),
            M(2, hoy.AddDays(-20), EstadoMensajeWhatsApp.Fallido)], hoy);
        Assert.Equal(["07/12/2026", "", "Ayer", "", "Hoy", ""], lista.Select(x => x is SeparadorDiaVM s ? s.Texto : ""));
        var burbujas = lista.OfType<BurbujaVM>().ToList();
        Assert.Equal(["!", "✓", "✓✓"], burbujas.Select(b => b.Marca));
        Assert.True(burbujas[2].Leido);
        Assert.Contains("Leído", burbujas[2].Ayuda);
        Assert.Equal("Lunes", PanelWhatsAppVM.TextoDia(new DateTime(2026, 12, 21), hoy));
    }

    [Fact]
    public void El_texto_lleva_el_formato_de_WhatsApp()
    {
        var trozos = TextoWhatsApp.Trozos("Hola *Ana*, tu código es _1234_ y ~no~ 2*3*4");
        Assert.Equal(["Hola ", "Ana", ", tu código es ", "1234", " y ", "no", " 2*3*4"], trozos.Select(t => t.Texto));
        Assert.True(trozos[1].Negrita);
        Assert.True(trozos[3].Cursiva);
        Assert.True(trozos[5].Tachado);
    }

    // El hueco que antes se llamaba «Empresa» es «Firma» en todas las plantillas a huéspedes y clientes, y siempre el último (propietario 2027-01-01 13:07).
    [Fact]
    public void El_hueco_de_la_firma_se_llama_Firma_y_va_al_final_de_las_plantillas_que_firman()
    {
        Assert.DoesNotContain(CatalogoPlantillasWhatsApp.Todas.SelectMany(p => p.Huecos), h => h.Descripcion == "Empresa");
        var firman = CatalogoPlantillasWhatsApp.Todas.Where(p => p.Grupo != CatalogoPlantillasWhatsApp.GrupoInternos && !p.Autenticacion).ToList();
        Assert.Equal(7, firman.Count);
        foreach (var p in firman) Assert.Equal(p.Huecos.Count - 1, CatalogoPlantillasWhatsApp.PosicionFirma(p.Nombre));
        Assert.Null(CatalogoPlantillasWhatsApp.PosicionFirma("aviso_llegada"));
        Assert.Equal(["Ana", "X", "Marta"], CatalogoPlantillasWhatsApp.ConFirma("envio_documento", ["Ana", "X", "Sociedad"], " Marta "));
        Assert.Equal(["Ana", "X", "Sociedad"], CatalogoPlantillasWhatsApp.ConFirma("envio_documento", ["Ana", "X", "Sociedad"], " "));
        Assert.Equal(["a", "b"], CatalogoPlantillasWhatsApp.ConFirma("aviso_llegada", ["a", "b"], "Marta"));
    }
}
