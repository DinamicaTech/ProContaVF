using System.Net;
using System.Text.Json.Nodes;
using ProConta.Compras.FacturasCorreo;
using ProConta.Compras.Integraciones;

namespace ProConta.Compras.Tests;

/// <summary>
/// Cliente MCP de Eudora QuickMail y reglas sin BD de Facturas en el correo (integraciones/eudora-quickmail 2026-12-07): respuestas SSE, isError,
/// paginación, errores de conexión explicados sin texto técnico y la clave de «Posible duplicada».
/// </summary>
[Trait("Area", "Compras")]
public sealed class FacturasCorreoTests
{
    private static (ClienteMcpQuickMail Cliente, ServidorQuickMailFalso Servidor) Cliente()
    {
        var servidor = new ServidorQuickMailFalso();
        return (new ClienteMcpQuickMail(ClienteMcpQuickMail.DireccionPorDefecto, "token-de-prueba", new HttpClient(servidor)), servidor);
    }

    [Fact]
    public async Task Inicia_una_vez_con_el_token_y_lee_las_cuentas_de_la_respuesta_sse()
    {
        var (cliente, servidor) = Cliente();
        servidor.Herramientas["list_accounts"] = _ => new JsonObject
        {
            ["accounts"] = new JsonArray(new JsonObject { ["accountId"] = "a1", ["email"] = "facturas@ficticio.test", ["name"] = "Facturas" },
                new JsonObject { ["accountId"] = "a2", ["email"] = "", ["name"] = "Personal" }),
        };
        var cuentas = await cliente.CuentasAsync();
        await cliente.CuentasAsync();

        Assert.Equal(["facturas@ficticio.test", "Personal"], cuentas.Select(c => c.Texto));
        Assert.Equal(1, servidor.Llamadas("initialize"));
        Assert.Equal(1, servidor.Llamadas("notifications/initialized"));
        Assert.Equal(2, servidor.Llamadas("tools/call", "list_accounts"));
        Assert.Equal("EudoraQM 0.8.89.0", cliente.Servidor);
        Assert.All(servidor.Tokens, t => Assert.Equal("token-de-prueba", t));
        Assert.All(servidor.Accepts, a => { Assert.Contains("application/json", a); Assert.Contains("text/event-stream", a); });
    }

    [Fact]
    public async Task La_busqueda_manda_fechas_extension_y_pagina_y_lee_hasMore_y_nextOffset()
    {
        var (cliente, servidor) = Cliente();
        JsonObject? args = null;
        servidor.Herramientas["search_messages"] = a =>
        {
            args = a;
            return new JsonObject
            {
                ["messages"] = new JsonArray(ServidorQuickMailFalso.Correo("a1", "7", "\"Emisor\" <Facturas@Ficticio.test>", "Factura", new DateTime(2026, 3, 2, 9, 30, 0), "f.pdf", "logo.jpg")),
                ["hasMore"] = true, ["nextOffset"] = 100,
            };
        };
        var pagina = await cliente.BuscarAsync("a1", new DateTime(2026, 1, 1), new DateTime(2026, 12, 31), "pdf", 0, "I");

        Assert.Equal(("2026-01-01", "2026-12-31", "pdf", "I", 0, 100, "a1"),
            ((string?)args!["dateFrom"], (string?)args["dateTo"], (string?)args["attachmentExtension"], (string?)args["query"], (int)args["offset"]!, (int)args["limit"]!, (string?)args["accountId"]));
        Assert.True(pagina.HayMas);
        Assert.Equal(100, pagina.Siguiente);
        var correo = Assert.Single(pagina.Correos);
        Assert.Equal("facturas@ficticio.test", correo.Remitente);
        Assert.Equal("mid:<7@ficticio.test>", correo.Clave);
        Assert.Equal(["f.pdf"], correo.Adjuntos.Where(ServicioFacturasCorreo.EsPdf).Select(a => a.Nombre));
    }

    [Fact]
    public async Task Un_isError_de_la_herramienta_lanza_ErrorHerramienta_con_su_texto()
    {
        var (cliente, servidor) = Cliente();
        servidor.Errores["get_attachment"] = "Attachment not found.";
        var ex = await Assert.ThrowsAsync<ExcepcionQuickMail>(() => cliente.AdjuntoAsync("a1", "In", "7", 3));
        Assert.Equal(FalloQuickMail.ErrorHerramienta, ex.Fallo);
        Assert.Equal("Attachment not found.", ex.Message);
    }

    [Fact]
    public async Task El_adjunto_llega_en_base64_o_con_su_ruta_local()
    {
        var (cliente, servidor) = Cliente();
        servidor.Herramientas["get_attachment"] = _ => new JsonObject
        {
            ["name"] = "f.pdf", ["size"] = 5, ["localPath"] = @"C:\QM\f.pdf", ["sha256"] = "abc", ["contentBase64"] = Convert.ToBase64String("%PDF-"u8.ToArray()), ["contentTruncated"] = false,
        };
        var f = await cliente.AdjuntoAsync("a1", "In", "7", 0);
        Assert.Equal((@"C:\QM\f.pdf", "%PDF-", false), (f.RutaLocal, System.Text.Encoding.ASCII.GetString(f.Contenido!), f.Truncado));
    }

    [Fact]
    public async Task Token_rechazado_y_servidor_parado_se_explican_sin_texto_tecnico()
    {
        var (cliente, servidor) = Cliente();
        servidor.Estado = HttpStatusCode.Unauthorized;
        var token = await Assert.ThrowsAsync<ExcepcionQuickMail>(() => cliente.CuentasAsync());
        Assert.Equal(FalloQuickMail.TokenNoValido, token.Fallo);

        var parado = new ClienteMcpQuickMail(ClienteMcpQuickMail.DireccionPorDefecto, "t", new HttpClient(new Caido()));
        var sin = await Assert.ThrowsAsync<ExcepcionQuickMail>(() => parado.CuentasAsync());
        Assert.Equal(FalloQuickMail.SinConexion, sin.Fallo);

        var error = ErroresQuickMail.Explicar(sin, "Facturas en el correo");
        Assert.Equal("No puedo hablar con Eudora QuickMail.", error.Mensaje);
        Assert.False(string.IsNullOrWhiteSpace(error.AccionCorrectora));
        Assert.DoesNotContain("Exception", error.Mensaje + error.Causa + error.AccionCorrectora);
        Assert.Contains("ExcepcionQuickMail", error.DetalleTecnico);
        Assert.NotEqual(error.Mensaje, ErroresQuickMail.Explicar(token, "Facturas en el correo").Mensaje);
    }

    private sealed class Caido : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No connection could be made because the target machine actively refused it.");
    }

    [Fact]
    public void Lee_la_respuesta_con_su_id_entre_varios_eventos_sse_o_como_json()
    {
        const string sse = "event: message\r\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\"}\r\n\r\n" +
                           "event: message\r\ndata: {\"jsonrpc\":\"2.0\",\"id\":4,\r\ndata: \"result\":{\"ok\":true}}\r\n\r\n";
        Assert.True((bool)ClienteMcpQuickMail.LeerRespuesta("text/event-stream", sse, 4)!["result"]!["ok"]!);
        Assert.Null(ClienteMcpQuickMail.LeerRespuesta("text/event-stream", sse, 5));
        Assert.NotNull(ClienteMcpQuickMail.LeerRespuesta("application/json", "{\"jsonrpc\":\"2.0\",\"id\":\"2\",\"result\":{}}", 2));
        Assert.Throws<ExcepcionQuickMail>(() => ClienteMcpQuickMail.LeerRespuesta("application/json", "<html>", 1));
    }

    [Theory]
    [InlineData("\"Emisor, S.L.\" <Facturas@Ficticio.TEST>", "facturas@ficticio.test")]
    [InlineData("facturas@ficticio.test", "facturas@ficticio.test")]
    public void El_remitente_es_la_direccion_en_minusculas(string de, string esperado) => Assert.Equal(esperado, ClienteMcpQuickMail.Direccion(de));

    [Fact]
    public void La_clave_de_duplicada_ignora_el_prefijo_ES_y_los_separadores()
    {
        Assert.Equal(ServicioFacturasCorreo.ClaveNumero("B61465332", "FV-26/0001"), ServicioFacturasCorreo.ClaveNumero("ESB61465332", "fv 26 0001"));
        Assert.NotEqual(ServicioFacturasCorreo.ClaveNumero("B61465332", "FV260001"), ServicioFacturasCorreo.ClaveNumero("B61465332", "FV260002"));
    }
}
