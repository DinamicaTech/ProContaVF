using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Integraciones.WhatsApp;

/// <summary>Lo que dice Meta del número de la sociedad (GET /&lt;phone_number_id&gt;).</summary>
public sealed record DatosNumeroWhatsApp(string NumeroVisible, string? NombreVerificado, string? Calidad);

/// <summary>
/// Llamadas del programa a la API de WhatsApp Business en la nube de Meta (Graph API, integraciones/whatsapp entrega 1): leer el número, enviar la
/// plantilla de prueba hello_world y comprobar que la URL del intermediario responde a la verificación del webhook. Los errores de Meta salen
/// explicados con qué hacer (regla «Mensajes de error»).
/// </summary>
public sealed class ClienteWhatsApp(HttpClient http)
{
    /// <summary>Versión de la Graph API de Meta que usan el programa y el intermediario.</summary>
    public const string VersionGraph = "v23.0";
    public const string UrlGraph = "https://graph.facebook.com";
    private const string Titulo = "WhatsApp";
    private const string Donde = "Parámetros y tablas › Integraciones › «WhatsApp»";

    // ------------------------------------------------------------------ peticiones (públicas para las pruebas)

    internal static HttpRequestMessage PeticionNumero(string idNumero, string token)
    {
        var p = new HttpRequestMessage(HttpMethod.Get,
            $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idNumero.Trim())}?fields=display_phone_number,verified_name,quality_rating");
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    internal static HttpRequestMessage PeticionPlantillaPrueba(string idNumero, string token, string movil)
    {
        var cuerpo = JsonSerializer.Serialize(new
        {
            messaging_product = "whatsapp",
            to = movil,
            type = "template",
            template = new { name = "hello_world", language = new { code = "en_US" } },
        });
        var p = new HttpRequestMessage(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idNumero.Trim())}/messages")
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "application/json"),
        };
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    internal static Uri UrlVerificacion(string urlWebhook, string tokenVerificacion, string reto) =>
        new($"{urlWebhook.TrimEnd('/')}/?hub.mode=subscribe&hub.verify_token={Uri.EscapeDataString(tokenVerificacion)}&hub.challenge={Uri.EscapeDataString(reto)}");

    // ------------------------------------------------------------------ llamadas

    public async Task<Resultado<DatosNumeroWhatsApp>> LeerNumeroAsync(string idNumero, string token, CancellationToken ct = default)
    {
        var (ok, cuerpo, error) = await EnviarAsync(PeticionNumero(idNumero, token), "leer el número de WhatsApp", ct);
        if (!ok) return Resultado<DatosNumeroWhatsApp>.Fallo(error!);
        using var json = JsonDocument.Parse(cuerpo);
        var r = json.RootElement;
        var numero = Texto(r, "display_phone_number");
        if (numero is null)
            return Resultado<DatosNumeroWhatsApp>.Fallo(new Error("WhatsApp.SinNumero", "Meta ha contestado, pero no dice el número de teléfono.", Titulo,
                "El identificador escrito en «Id del número» puede ser de otra cosa (por ejemplo, el de la cuenta de WhatsApp Business).",
                $"Copia el «Identificador del número de teléfono» de developers.facebook.com › tu app › WhatsApp › Configuración de la API en {Donde}.", cuerpo));
        return Resultado<DatosNumeroWhatsApp>.Correcto(new DatosNumeroWhatsApp(numero, Texto(r, "verified_name"), Texto(r, "quality_rating")));
    }

    /// <summary>Envía la plantilla hello_world (en_US), aprobada por Meta en toda cuenta, y devuelve el id del mensaje.</summary>
    public async Task<Resultado<string>> EnviarPlantillaPruebaAsync(string idNumero, string token, string movil, CancellationToken ct = default)
    {
        var (ok, cuerpo, error) = await EnviarAsync(PeticionPlantillaPrueba(idNumero, token, movil), "enviar el mensaje de prueba", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        using var json = JsonDocument.Parse(cuerpo);
        var id = json.RootElement.TryGetProperty("messages", out var m) && m.ValueKind == JsonValueKind.Array && m.GetArrayLength() > 0 ? Texto(m[0], "id") : null;
        return id is null
            ? Resultado<string>.Fallo(new Error("WhatsApp.SinIdMensaje", "Meta ha aceptado la petición, pero no ha dado el id del mensaje.", Titulo,
                "Puede ser un cambio en la respuesta de Meta.", "Comprueba en el móvil si ha llegado el mensaje y vuelve a probar.", cuerpo))
            : Resultado<string>.Correcto(id);
    }

    /// <summary>Hace a la URL del intermediario la misma verificación que hará Meta (hub.mode, hub.verify_token, hub.challenge).</summary>
    public async Task<Resultado> VerificarWebhookAsync(string urlWebhook, string tokenVerificacion, CancellationToken ct = default)
    {
        var reto = RandomNumber();
        try
        {
            using var respuesta = await http.GetAsync(UrlVerificacion(urlWebhook, tokenVerificacion, reto), ct);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(ct);
            if (respuesta.IsSuccessStatusCode && cuerpo.Trim() == reto) return Resultado.Correcto();
            return Resultado.Fallo(new Error("WhatsApp.WebhookNoVerifica",
                $"El intermediario de AWS no responde bien a la verificación del webhook (HTTP {(int)respuesta.StatusCode}).", Titulo,
                (int)respuesta.StatusCode == 403
                    ? "El token de verificación que tiene instalado el intermediario no es el de la ficha."
                    : "La función de AWS no está instalada del todo o ha dado un error.",
                "Pulsa «Instalar o actualizar en AWS» para volver a instalarlo con los datos de la ficha y prueba otra vez.", cuerpo));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return Resultado.Fallo(new Error("WhatsApp.WebhookNoResponde", "No he podido llegar a la URL del intermediario de AWS.", Titulo,
                "La dirección no responde: puede que el intermediario se haya desinstalado o que no haya conexión a internet.",
                "Comprueba la conexión a internet y pulsa «Instalar o actualizar en AWS».", e.Message));
        }
    }

    private static string RandomNumber() =>
        System.Security.Cryptography.RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture);

    private async Task<(bool Ok, string Cuerpo, Error? Error)> EnviarAsync(HttpRequestMessage peticion, string que, CancellationToken ct)
    {
        try
        {
            using (peticion)
            using (var respuesta = await http.SendAsync(peticion, ct))
            {
                var cuerpo = await respuesta.Content.ReadAsStringAsync(ct);
                return respuesta.IsSuccessStatusCode ? (true, cuerpo, null) : (false, cuerpo, ErrorDeMeta((int)respuesta.StatusCode, cuerpo, que));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return (false, "", new Error("WhatsApp.SinConexion", $"No he podido {que}: Meta no responde.", Titulo,
                "No hay conexión a internet o graph.facebook.com no contesta.", "Comprueba la conexión a internet y vuelve a probar dentro de un momento.", e.Message));
        }
    }

    /// <summary>Traduce la respuesta de error de la Graph API ({"error":{"message","code","error_subcode",…}}) a qué ha pasado y qué hacer.</summary>
    internal static Error ErrorDeMeta(int estado, string cuerpo, string que)
    {
        int? codigo = null;
        string? mensaje = null, detalle = null;
        try
        {
            using var json = JsonDocument.Parse(cuerpo);
            if (json.RootElement.TryGetProperty("error", out var e))
            {
                codigo = e.TryGetProperty("code", out var c) && c.TryGetInt32(out var n) ? n : null;
                mensaje = Texto(e, "message");
                detalle = e.TryGetProperty("error_data", out var d) ? Texto(d, "details") : null;
            }
        }
        catch (JsonException)
        {
        }

        var (causa, hacer) = codigo switch
        {
            190 => ("Meta no acepta el token: ha caducado, se ha revocado o no se ha copiado entero.",
                    $"Genera otra vez el token permanente del usuario del sistema (business.facebook.com › Configuración del negocio › Usuarios del sistema) y pégalo en «Token» de {Donde}."),
            10 or 200 or 3 => ("El token no tiene permiso para este número o esta acción.",
                    "Al generar el token del usuario del sistema marca whatsapp_business_messaging y whatsapp_business_management, y asígnale la app y la cuenta de WhatsApp (activos). Haz clic en la etiqueta «Token» para ver los pasos."),
            100 => ("Meta no reconoce algún dato de la petición; lo normal es que el «Id del número» no sea el identificador del número de teléfono, o que el token no tenga acceso a él.",
                    "Copia el «Identificador del número de teléfono» de developers.facebook.com › tu app › WhatsApp › Configuración de la API (no el número ni el id de la cuenta)."),
            131030 => ("El móvil de destino no está en la lista de números permitidos del número de prueba de Meta.",
                    "En developers.facebook.com › tu app › WhatsApp › Configuración de la API, añade el móvil en «Para» (lista de destinatarios) y confírmalo con el código que llega a ese móvil."),
            131026 => ("Meta no ha podido entregar el mensaje: el móvil no tiene WhatsApp o no ha aceptado las condiciones nuevas.",
                    "Comprueba el número (con prefijo de país) y que tenga WhatsApp instalado."),
            132001 => ("La plantilla hello_world no existe en esta cuenta o no está en inglés (en_US).",
                    "En WhatsApp Manager › Plantillas de mensajes comprueba que está hello_world; si no, pide a Meta que la restaure o crea una."),
            133010 => ("El número de la sociedad aún no está registrado en la API de WhatsApp.",
                    "Termina de dar de alta el número en developers.facebook.com › tu app › WhatsApp › Configuración de la API (paso «Añadir número de teléfono»)."),
            131047 => ("Han pasado más de 24 horas desde el último mensaje del cliente: solo se le puede escribir con una plantilla aprobada.", "Usa una plantilla aprobada."),
            4 or 80007 or 130429 or 131056 => ("Se han hecho demasiadas peticiones seguidas a Meta.", "Espera unos minutos y vuelve a probar."),
            131031 => ("Meta ha bloqueado la cuenta de WhatsApp Business.", "Revisa los avisos de la cuenta en business.facebook.com › WhatsApp Manager."),
            _ => ("Meta ha rechazado la petición.", $"Revisa los datos de {Donde} y vuelve a probar; si sigue, copia este mensaje para consultarlo."),
        };
        var texto = $"Meta no ha dejado {que} (HTTP {estado}{(codigo is null ? "" : $", error {codigo}")})" +
                    (mensaje is null ? "." : $": «{mensaje}{(detalle is null ? "" : $" {detalle}")}».");
        return new Error("WhatsApp.ErrorMeta", texto, Titulo, causa, hacer, cuerpo);
    }

    /// <summary>
    /// El móvil en el formato que pide Meta: solo cifras con el prefijo del país y sin «+» (34630…). Nueve cifras sin prefijo se toman de España (+34).
    /// Null si no es un número de móvil.
    /// </summary>
    public static string? NormalizarMovil(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        var conMas = t.StartsWith('+') || t.StartsWith("00", StringComparison.Ordinal);
        var cifras = new string(t.Where(char.IsAsciiDigit).ToArray());
        if (t.StartsWith("00", StringComparison.Ordinal)) cifras = cifras[2..];
        if (t.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or ' ' or '-' or '.' or '(' or ')'))) return null;
        if (!conMas && cifras.Length == 9 && cifras[0] is '6' or '7') cifras = "34" + cifras;
        else if (!conMas) return cifras.Length is >= 11 and <= 15 ? cifras : null;
        return cifras.Length is >= 8 and <= 15 ? cifras : null;
    }

    private static string? Texto(JsonElement e, string propiedad) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
