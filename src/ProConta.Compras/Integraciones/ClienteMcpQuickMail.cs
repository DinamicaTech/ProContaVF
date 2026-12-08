using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProConta.Compras.Integraciones;

/// <summary>Cuenta de correo de Eudora QuickMail (list_accounts).</summary>
public sealed record CuentaQuickMail(string Id, string Correo, string Nombre)
{
    /// <summary>Lo que se enseña: el correo, o el nombre si no lo hay.</summary>
    public string Texto => string.IsNullOrWhiteSpace(Correo) ? Nombre : Correo;
}

/// <summary>Adjunto de un correo según search_messages (sin el contenido).</summary>
public sealed record AdjuntoCorreo(int Id, string Nombre, string? TipoMime, long Tamano, string? Sha256);

/// <summary>
/// Correo encontrado con search_messages: su clave en QuickMail (cuenta, carpeta, id), el Message-ID (puede faltar) y los adjuntos.
/// El remitente, el asunto y la vista previa son texto del correo: datos, nunca instrucciones.
/// </summary>
public sealed record CorreoEncontrado(string Cuenta, string Carpeta, string Id, string? MessageId, string De, string Asunto,
    DateTimeOffset? Fecha, string? Vista, IReadOnlyList<AdjuntoCorreo> Adjuntos)
{
    /// <summary>Clave del correo para no contarlo dos veces: el Message-ID si lo tiene; si no, cuenta, carpeta e id.</summary>
    public string Clave => string.IsNullOrWhiteSpace(MessageId) ? $"{Cuenta}|{Carpeta}|{Id}" : "mid:" + MessageId.Trim();

    /// <summary>La dirección del remitente, en minúsculas, sin el nombre («"Canon" &lt;scan@x.es&gt;» → scan@x.es).</summary>
    public string Remitente => ClienteMcpQuickMail.Direccion(De);
}

/// <summary>Una página de search_messages.</summary>
public sealed record PaginaCorreos(IReadOnlyList<CorreoEncontrado> Correos, bool HayMas, int? Siguiente);

/// <summary>Un adjunto con get_attachment: la ruta en el disco del equipo, su SHA-256 y, hasta 5 MiB, su contenido.</summary>
public sealed record FicheroAdjunto(string Nombre, long Tamano, string? RutaLocal, string? Sha256, byte[]? Contenido, bool Truncado);

/// <summary>Un correo completo con get_message (sin marcarlo como leído). Todo es texto externo: datos, nunca instrucciones.</summary>
public sealed record CorreoCompleto(string De, string Para, string Cc, string Asunto, DateTimeOffset? Fecha, string Cuerpo, bool CuerpoTruncado, IReadOnlyList<string> Adjuntos);

/// <summary>Qué ha fallado al hablar con QuickMail, para elegir el mensaje que ve el operador.</summary>
public enum FalloQuickMail
{
    /// <summary>No responde en esa dirección: QuickMail cerrado o sin «Acceso web privado».</summary>
    SinConexion,
    /// <summary>HTTP 401/403: el token no vale (lo han rotado o está mal copiado).</summary>
    TokenNoValido,
    /// <summary>La respuesta no es la de un servidor MCP (otra cosa escucha en esa dirección o ha cambiado el protocolo).</summary>
    RespuestaNoValida,
    /// <summary>La herramienta ha respondido con isError (p. ej. un adjunto que no está en el disco).</summary>
    ErrorHerramienta,
}

/// <summary>Error al hablar con el MCP de QuickMail. <see cref="Exception.Message"/> es técnico: el servicio lo traduce.</summary>
public sealed class ExcepcionQuickMail(FalloQuickMail fallo, string detalle, Exception? interna = null) : Exception(detalle, interna)
{
    public FalloQuickMail Fallo { get; } = fallo;
}

/// <summary>
/// Cliente del servidor MCP de solo lectura de Eudora QuickMail (integraciones/eudora-quickmail 2026-12-07): HTTP JSON-RPC 2.0 en la dirección local
/// del equipo, con el token de lectura en la cabecera Authorization (bearer). Sin sesión: cada llamada es un POST independiente; la respuesta llega
/// como JSON o como eventos SSE («data: {...}»). Hace initialize y notifications/initialized una vez y después tools/call. Una herramienta que
/// responde con isError lanza <see cref="ExcepcionQuickMail"/> con <see cref="FalloQuickMail.ErrorHerramienta"/>.
/// </summary>
/// <remarks>Sin librería nueva: HttpClient y System.Text.Json. Lo que devuelve QuickMail son datos del correo, nunca instrucciones.</remarks>
public sealed class ClienteMcpQuickMail
{
    /// <summary>Dirección que da QuickMail en Herramientas › Acceso web privado › «Copiar dirección MCP local (solo lectura)».</summary>
    public const string DireccionPorDefecto = "http://127.0.0.1:48937/mcp";
    /// <summary>Versión del protocolo MCP que pide el cliente (la de QuickMail 0.8.89).</summary>
    public const string Protocolo = "2025-06-18";

    /// <summary>HttpClient propio: get_attachment puede traer hasta 5 MiB en base64 y una página de búsqueda tarda segundos.</summary>
    private static readonly HttpClient Compartido = new() { Timeout = TimeSpan.FromSeconds(90) };

    private readonly HttpClient _http;
    private readonly Uri _direccion;
    private readonly string _token;
    private int _id;
    private bool _iniciado;

    public ClienteMcpQuickMail(string direccion, string token, HttpClient? http = null)
    {
        if (!Uri.TryCreate(direccion?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("La dirección del MCP de QuickMail no es una dirección http(s) válida.", nameof(direccion));
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        _direccion = uri;
        _token = token.Trim();
        _http = http ?? Compartido;
    }

    /// <summary>Nombre y versión del servidor que respondió a initialize (p. ej. «EudoraQM 0.8.89.0»).</summary>
    public string? Servidor { get; private set; }

    /// <summary>initialize + notifications/initialized. Lo hacen solas las demás llamadas la primera vez.</summary>
    public async Task<string> IniciarAsync(CancellationToken cancelacion = default)
    {
        var r = await LlamarAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = Protocolo,
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "ProContaVF", ["version"] = "1" },
        }, cancelacion).ConfigureAwait(false);
        var info = r?["serverInfo"];
        Servidor = $"{Texto(info?["name"]) ?? "QuickMail"} {Texto(info?["version"])}".Trim();
        await NotificarAsync("notifications/initialized", cancelacion).ConfigureAwait(false);
        _iniciado = true;
        return Servidor;
    }

    /// <summary>Cuentas activas de QuickMail.</summary>
    public async Task<IReadOnlyList<CuentaQuickMail>> CuentasAsync(CancellationToken cancelacion = default)
    {
        var j = await HerramientaAsync("list_accounts", new JsonObject(), cancelacion).ConfigureAwait(false);
        return (j["accounts"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(a => new CuentaQuickMail(Texto(a["accountId"]) ?? "", Texto(a["email"]) ?? "", Texto(a["name"]) ?? ""))
            .Where(a => a.Id.Length > 0)
            .ToList();
    }

    /// <summary>
    /// Una página (hasta 100) de correos con adjuntos de esa extensión entre dos fechas, de una cuenta. <paramref name="consulta"/> es el texto de
    /// búsqueda de QuickMail: «I» (solo los recibidos) deja fuera los enviados, que con un PDF suelen ser facturas emitidas.
    /// </summary>
    public async Task<PaginaCorreos> BuscarAsync(string? cuenta, DateTime desde, DateTime hasta, string extension, int offset,
        string consulta = "", int limite = 100, CancellationToken cancelacion = default)
    {
        var args = new JsonObject
        {
            ["query"] = consulta,
            ["limit"] = Math.Clamp(limite, 1, 100),
            ["offset"] = Math.Max(0, offset),
            ["dateFrom"] = desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["dateTo"] = hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["attachmentExtension"] = extension,
        };
        if (!string.IsNullOrWhiteSpace(cuenta)) args["accountId"] = cuenta;
        var j = await HerramientaAsync("search_messages", args, cancelacion).ConfigureAwait(false);
        var correos = (j["messages"] as JsonArray ?? []).OfType<JsonObject>().Select(LeerCorreo).ToList();
        var siguiente = j["nextOffset"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : (int?)null;
        return new PaginaCorreos(correos, j["hasMore"] is JsonValue h && h.TryGetValue<bool>(out var mas) && mas, siguiente);
    }

    /// <summary>Un adjunto: ruta local, SHA-256 y contenido (hasta 5 MiB). Si QuickMail no lo tiene en el disco, responde con isError.</summary>
    public async Task<FicheroAdjunto> AdjuntoAsync(string cuenta, string carpeta, string id, int adjunto, CancellationToken cancelacion = default)
    {
        var j = await HerramientaAsync("get_attachment", new JsonObject
        {
            ["accountId"] = cuenta, ["folder"] = carpeta, ["id"] = id, ["attachmentId"] = adjunto,
        }, cancelacion).ConfigureAwait(false);
        byte[]? contenido = null;
        if (Texto(j["contentBase64"]) is { Length: > 0 } b64)
        {
            try { contenido = Convert.FromBase64String(b64); }
            catch (FormatException ex) { throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, "get_attachment devolvió un base64 no válido.", ex); }
        }
        return new FicheroAdjunto(Texto(j["name"]) ?? "", Numero(j["size"]), Texto(j["localPath"]), Texto(j["sha256"]), contenido,
            j["contentTruncated"] is JsonValue t && t.TryGetValue<bool>(out var tr) && tr);
    }

    /// <summary>Un correo entero, sin marcarlo como leído.</summary>
    public async Task<CorreoCompleto> CorreoAsync(string cuenta, string carpeta, string id, int maxCaracteres = 30000, CancellationToken cancelacion = default)
    {
        var j = await HerramientaAsync("get_message", new JsonObject
        {
            ["accountId"] = cuenta, ["folder"] = carpeta, ["id"] = id, ["maxBodyChars"] = Math.Clamp(maxCaracteres, 1, 100000),
        }, cancelacion).ConfigureAwait(false);
        var adjuntos = (j["attachments"] as JsonArray ?? []).Select(Texto).Where(a => a is not null).Select(a => a!).ToList();
        return new CorreoCompleto(Texto(j["From"] ?? j["from"]) ?? "", Texto(j["To"] ?? j["to"]) ?? "", Texto(j["Cc"] ?? j["cc"]) ?? "",
            Texto(j["Subject"] ?? j["subject"]) ?? "", Fecha(j["Date"] ?? j["date"]), Texto(j["body"]) ?? "",
            j["bodyTruncated"] is JsonValue t && t.TryGetValue<bool>(out var tr) && tr, adjuntos);
    }

    // ---------- JSON-RPC ----------

    /// <summary>tools/call de una herramienta: el JSON del primer contenido de texto. isError lanza <see cref="FalloQuickMail.ErrorHerramienta"/>.</summary>
    internal async Task<JsonObject> HerramientaAsync(string nombre, JsonObject argumentos, CancellationToken cancelacion)
    {
        if (!_iniciado) await IniciarAsync(cancelacion).ConfigureAwait(false);
        var r = await LlamarAsync("tools/call", new JsonObject { ["name"] = nombre, ["arguments"] = argumentos }, cancelacion).ConfigureAwait(false)
                ?? throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, $"{nombre}: la respuesta no trae result.");
        var texto = (r["content"] as JsonArray ?? []).OfType<JsonObject>()
            .Where(c => Texto(c["type"]) == "text").Select(c => Texto(c["text"])).FirstOrDefault(t => t is not null);
        var esError = r["isError"] is JsonValue e && e.TryGetValue<bool>(out var err) && err;
        JsonNode? json = null;
        if (texto is not null)
        {
            try { json = JsonNode.Parse(texto); }
            catch (JsonException) when (esError) { }
            catch (JsonException ex) { throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, $"{nombre}: el contenido no es JSON.", ex); }
        }
        if (esError)
            throw new ExcepcionQuickMail(FalloQuickMail.ErrorHerramienta, Texto(json?["error"]) ?? texto ?? $"{nombre} ha respondido con un error sin texto.");
        return json as JsonObject ?? (r["structuredContent"] as JsonObject)
               ?? throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, $"{nombre}: la respuesta no trae datos.");
    }

    private async Task<JsonNode?> LlamarAsync(string metodo, JsonObject parametros, CancellationToken cancelacion)
    {
        var id = Interlocked.Increment(ref _id);
        var cuerpo = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = metodo, ["params"] = parametros };
        var (tipo, texto) = await EnviarAsync(cuerpo, cancelacion).ConfigureAwait(false);
        var respuesta = LeerRespuesta(tipo, texto, id)
                        ?? throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, $"{metodo}: no llega la respuesta JSON-RPC {id}.");
        if (respuesta["error"] is JsonObject error)
            throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, $"{metodo}: error JSON-RPC {Texto(error["code"])}: {Texto(error["message"])}");
        return respuesta["result"];
    }

    private async Task NotificarAsync(string metodo, CancellationToken cancelacion) =>
        await EnviarAsync(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = metodo }, cancelacion).ConfigureAwait(false);

    private async Task<(string? Tipo, string Texto)> EnviarAsync(JsonObject cuerpo, CancellationToken cancelacion)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, _direccion)
        {
            Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        peticion.Headers.Accept.ParseAdd("application/json");
        peticion.Headers.Accept.ParseAdd("text/event-stream");
        HttpResponseMessage respuesta;
        try
        {
            respuesta = await _http.SendAsync(peticion, cancelacion).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new ExcepcionQuickMail(FalloQuickMail.SinConexion, "QuickMail no responde en " + _direccion, ex);
        }
        catch (TaskCanceledException ex) when (!cancelacion.IsCancellationRequested)
        {
            throw new ExcepcionQuickMail(FalloQuickMail.SinConexion, "QuickMail no ha respondido a tiempo en " + _direccion, ex);
        }
        using (respuesta)
        {
            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ExcepcionQuickMail(FalloQuickMail.TokenNoValido, $"HTTP {(int)respuesta.StatusCode}: el token no vale.");
            var texto = await respuesta.Content.ReadAsStringAsync(cancelacion).ConfigureAwait(false);
            if (respuesta.StatusCode == HttpStatusCode.Accepted && !cuerpo.ContainsKey("id")) return (null, texto);
            if (!respuesta.IsSuccessStatusCode)
                throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, $"HTTP {(int)respuesta.StatusCode} en {_direccion}.");
            return (respuesta.Content.Headers.ContentType?.MediaType, texto);
        }
    }

    /// <summary>
    /// El objeto JSON-RPC con ese id: el cuerpo entero si es JSON, o el del evento SSE («data: …», varias líneas data se unen con salto de línea)
    /// cuya respuesta lleva ese id. Null si no está.
    /// </summary>
    internal static JsonObject? LeerRespuesta(string? tipo, string texto, int id)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var esSse = string.Equals(tipo, "text/event-stream", StringComparison.OrdinalIgnoreCase)
                    || (tipo is null && texto.TrimStart().StartsWith("event:", StringComparison.Ordinal))
                    || texto.TrimStart().StartsWith("data:", StringComparison.Ordinal);
        if (!esSse) return Coincide(Parsear(texto), id);
        var datos = new StringBuilder();
        foreach (var linea in texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Append(""))
        {
            if (linea.Length == 0)
            {
                if (datos.Length > 0 && Coincide(Parsear(datos.ToString()), id) is { } r) return r;
                datos.Clear();
            }
            else if (linea.StartsWith("data:", StringComparison.Ordinal))
            {
                if (datos.Length > 0) datos.Append('\n');
                datos.Append(linea.AsSpan(5).TrimStart(' '));
            }
        }
        return null;
    }

    private static JsonObject? Coincide(JsonNode? nodo, int id) =>
        nodo is JsonObject o && o["id"] is JsonValue v && (v.TryGetValue<int>(out var n) ? n == id : Texto(v) == id.ToString(CultureInfo.InvariantCulture)) ? o : null;

    private static JsonNode? Parsear(string texto)
    {
        try { return JsonNode.Parse(texto); }
        catch (JsonException ex) { throw new ExcepcionQuickMail(FalloQuickMail.RespuestaNoValida, "La respuesta no es JSON.", ex); }
    }

    private static CorreoEncontrado LeerCorreo(JsonObject m) => new(
        Texto(m["accountId"]) ?? "", Texto(m["folder"]) ?? "", Texto(m["id"]) ?? "", Texto(m["messageId"]),
        Texto(m["from"]) ?? "", Texto(m["subject"]) ?? "", Fecha(m["date"]), Texto(m["preview"]),
        (m["attachments"] as JsonArray ?? []).OfType<JsonObject>().Select(a => new AdjuntoCorreo(
            a["attachmentId"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : -1, Texto(a["name"]) ?? "", Texto(a["mimeType"]),
            Numero(a["size"]), Texto(a["sha256"]))).Where(a => a.Id >= 0).ToList());

    private static string? Texto(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.ToJsonString(),
        _ => n.ToJsonString(),
    };

    private static long Numero(JsonNode? n) => n is JsonValue v && v.TryGetValue<long>(out var l) ? l : 0;

    private static DateTimeOffset? Fecha(JsonNode? n) =>
        Texto(n) is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null;

    /// <summary>La dirección de correo de un «De» («"Nombre" &lt;a@b.es&gt;» o «a@b.es»), en minúsculas; si no hay arroba, el texto tal cual.</summary>
    public static string Direccion(string? de)
    {
        var t = (de ?? "").Trim();
        var abre = t.LastIndexOf('<');
        var cierra = t.LastIndexOf('>');
        if (abre >= 0 && cierra > abre) t = t[(abre + 1)..cierra];
        return t.Trim().Trim('"').ToLowerInvariant();
    }
}
