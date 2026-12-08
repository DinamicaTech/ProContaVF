using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace ProConta.Compras.Tests;

/// <summary>
/// Servidor MCP de QuickMail falso (integraciones/eudora-quickmail): responde como el real (0.8.89), con eventos SSE, 202 a la notificación y el
/// resultado de cada herramienta como texto JSON en content[0]. Cada herramienta la resuelve una función; si devuelve null, responde isError.
/// </summary>
internal sealed class ServidorQuickMailFalso : HttpMessageHandler
{
    public List<JsonObject> Peticiones { get; } = [];
    public List<string?> Tokens { get; } = [];
    public List<string> Accepts { get; } = [];
    public Dictionary<string, Func<JsonObject, JsonNode?>> Herramientas { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Errores { get; } = new(StringComparer.Ordinal);
    public HttpStatusCode? Estado { get; set; }

    public int Llamadas(string metodo, string? herramienta = null) =>
        Peticiones.Count(p => (string?)p["method"] == metodo && (herramienta is null || (string?)p["params"]?["name"] == herramienta));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var cuerpo = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
        Peticiones.Add(cuerpo);
        Tokens.Add(request.Headers.Authorization?.Parameter);
        Accepts.Add(request.Headers.Accept.ToString());
        if (Estado is { } e) return new HttpResponseMessage(e);
        var metodo = (string?)cuerpo["method"];
        if (cuerpo["id"] is null) return new HttpResponseMessage(HttpStatusCode.Accepted);
        JsonNode resultado;
        if (metodo == "initialize")
            resultado = new JsonObject { ["protocolVersion"] = "2025-06-18", ["serverInfo"] = new JsonObject { ["name"] = "EudoraQM", ["version"] = "0.8.89.0" } };
        else
        {
            var nombre = (string)cuerpo["params"]!["name"]!;
            var args = cuerpo["params"]!["arguments"]!.AsObject();
            var datos = Herramientas.TryGetValue(nombre, out var f) ? f(args) : null;
            resultado = datos is null
                ? new JsonObject { ["content"] = new JsonArray(Texto(new JsonObject { ["error"] = Errores.GetValueOrDefault(nombre, "Attachment is not materialized in a local file.") }.ToJsonString())), ["isError"] = true }
                : new JsonObject { ["content"] = new JsonArray(Texto(datos.ToJsonString())), ["isError"] = false };
        }
        var rpc = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = cuerpo["id"]!.DeepClone(), ["result"] = resultado };
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($"event: message\ndata: {rpc.ToJsonString()}\n\n", Encoding.UTF8, "text/event-stream"),
        };
    }

    private static JsonObject Texto(string texto) => new() { ["type"] = "text", ["text"] = texto };

    /// <summary>Un correo de search_messages con sus adjuntos (nombre).</summary>
    public static JsonObject Correo(string cuenta, string id, string de, string asunto, DateTime fecha, params string[] adjuntos) => new()
    {
        ["accountId"] = cuenta, ["folder"] = "In", ["id"] = id, ["messageId"] = $"<{id}@ficticio.test>", ["from"] = de, ["to"] = "compras@sociedad.test",
        ["subject"] = asunto, ["date"] = fecha.ToString("yyyy-MM-ddTHH:mm:ss") + "+01:00", ["unread"] = false, ["preview"] = "Adjuntamos la factura.",
        ["hasAttachments"] = true,
        ["attachments"] = new JsonArray(adjuntos.Select((a, i) => (JsonNode)new JsonObject
        {
            ["attachmentId"] = i, ["name"] = a, ["mimeType"] = a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "image/jpeg", ["size"] = 1000,
        }).ToArray()),
    };
}
