using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProConta.Nucleo.Resultados;

namespace ProConta.WhatsApp;

/// <summary>Lo que dice Meta del número de la sociedad (GET /&lt;phone_number_id&gt;).</summary>
public sealed record DatosNumeroWhatsApp(string NumeroVisible, string? NombreVerificado, string? Calidad);

/// <summary>Un fichero ya subido a Meta: su identificador y el nombre con que lo verá el cliente.</summary>
public sealed record FicheroWhatsApp(string IdMedia, string Nombre);

/// <summary>
/// Llamadas del programa a la API de WhatsApp Business en la nube de Meta (Graph API, integraciones/whatsapp entrega 1): leer el número, enviar la
/// plantilla de prueba hello_world y comprobar que la URL del intermediario responde a la verificación del webhook. Los errores de Meta salen
/// explicados con qué hacer (regla «Mensajes de error»).
/// </summary>
public sealed partial class ClienteWhatsApp(HttpClient http)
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

    internal static HttpRequestMessage PeticionPlantillas(string idCuenta, string token, string? siguiente = null)
    {
        var url = siguiente ?? $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idCuenta.Trim())}/message_templates" +
            "?fields=name,language,status,category,id,parameter_format,components&limit=100";
        var p = new HttpRequestMessage(HttpMethod.Get, url);
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    internal static HttpRequestMessage PeticionPlantilla(string idNumero, string token, string movil, PlantillaWhatsApp plantilla, IReadOnlyDictionary<string, string> valores,
        FicheroWhatsApp? fichero = null)
    {
        var componentes = plantilla.ComponentesEnvio(valores, fichero);
        var template = new Dictionary<string, object> { ["name"] = plantilla.Nombre, ["language"] = new { code = plantilla.Idioma } };
        if (componentes.Count > 0) template["components"] = componentes;
        var cuerpo = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = movil,
            ["type"] = "template",
            ["template"] = template,
        });
        var p = new HttpRequestMessage(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idNumero.Trim())}/messages")
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "application/json"),
        };
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    /// <summary>Sube un fichero a Meta (POST /&lt;id del número&gt;/media) para mandarlo después en la cabecera de una plantilla; Meta lo guarda 30 días.</summary>
    internal static HttpRequestMessage PeticionSubida(string idNumero, string token, byte[] contenido, string nombre, string tipo)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("whatsapp"), "messaging_product" },
            { new StringContent(tipo), "type" },
        };
        var fichero = new ByteArrayContent(contenido);
        fichero.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        form.Add(fichero, "file", nombre);
        var p = new HttpRequestMessage(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idNumero.Trim())}/media") { Content = form };
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    /// <summary>Mensaje de texto libre (solo dentro de las 24 horas desde el último mensaje del cliente), sin vista previa de enlaces.</summary>
    internal static HttpRequestMessage PeticionTexto(string idNumero, string token, string movil, string texto)
    {
        var cuerpo = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = movil,
            ["type"] = "text",
            ["text"] = new Dictionary<string, object> { ["preview_url"] = false, ["body"] = texto },
        });
        var p = new HttpRequestMessage(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idNumero.Trim())}/messages")
        {
            Content = new StringContent(cuerpo, Encoding.UTF8, "application/json"),
        };
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    /// <summary>
    /// Documento sin plantilla (integraciones/whatsapp E7c, solo dentro de las 24 horas desde el último mensaje del cliente): el fichero ya subido,
    /// con su nombre y, si se escribe, un texto al pie.
    /// </summary>
    internal static HttpRequestMessage PeticionDocumento(string idNumero, string token, string movil, FicheroWhatsApp fichero, string? pie)
    {
        var documento = new Dictionary<string, object> { ["id"] = fichero.IdMedia, ["filename"] = fichero.Nombre };
        if (!string.IsNullOrWhiteSpace(pie)) documento["caption"] = pie.Trim();
        var cuerpo = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["messaging_product"] = "whatsapp",
            ["recipient_type"] = "individual",
            ["to"] = movil,
            ["type"] = "document",
            ["document"] = documento,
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

    /// <summary>Lee todas las plantillas de la cuenta de WhatsApp Business (todas las páginas), aprobadas o no.</summary>
    public async Task<Resultado<IReadOnlyList<PlantillaWhatsApp>>> LeerPlantillasAsync(string idCuenta, string token, CancellationToken ct = default)
    {
        var todas = new List<PlantillaWhatsApp>();
        string? siguiente = null;
        for (var pagina = 0; pagina < 50; pagina++)
        {
            var (ok, cuerpo, error) = await EnviarAsync(PeticionPlantillas(idCuenta, token, siguiente), "leer las plantillas de WhatsApp", ct);
            if (!ok) return Resultado<IReadOnlyList<PlantillaWhatsApp>>.Fallo(error!);
            try
            {
                todas.AddRange(PlantillaWhatsApp.DeRespuesta(cuerpo));
                siguiente = PlantillaWhatsApp.SiguientePagina(cuerpo);
            }
            catch (JsonException e)
            {
                return Resultado<IReadOnlyList<PlantillaWhatsApp>>.Fallo(new Error("WhatsApp.PlantillasIlegibles", "Meta ha contestado, pero no entiendo la lista de plantillas.", Titulo,
                    "Puede ser un cambio en la respuesta de Meta.", "Vuelve a probar más tarde; si sigue, copia este mensaje para consultarlo.", e.Message));
            }
            if (siguiente is null) break;
        }
        return Resultado<IReadOnlyList<PlantillaWhatsApp>>.Correcto(todas);
    }

    /// <summary>Sube un PDF (u otro fichero) a Meta y devuelve su identificador para la cabecera de la plantilla.</summary>
    public async Task<Resultado<FicheroWhatsApp>> SubirFicheroAsync(string idNumero, string token, byte[] contenido, string nombre, string tipo = "application/pdf",
        CancellationToken ct = default)
    {
        var (ok, cuerpo, error) = await EnviarAsync(PeticionSubida(idNumero, token, contenido, nombre, tipo), "subir el documento a WhatsApp", ct);
        if (!ok) return Resultado<FicheroWhatsApp>.Fallo(error!);
        try
        {
            using var json = JsonDocument.Parse(cuerpo);
            if (Texto(json.RootElement, "id") is { Length: > 0 } id) return Resultado<FicheroWhatsApp>.Correcto(new FicheroWhatsApp(id, nombre));
        }
        catch (JsonException) { }
        return Resultado<FicheroWhatsApp>.Fallo(new Error("WhatsApp.SinIdFichero", "Meta ha recibido el documento, pero no ha dado su identificador.", Titulo,
            "Puede ser un cambio en la respuesta de Meta.", "Vuelve a probar dentro de un momento; si sigue, copia este mensaje para consultarlo.", cuerpo));
    }

    /// <summary>Envía una plantilla aprobada con sus huecos rellenos (y el documento de la cabecera, si lo lleva) y devuelve el id del mensaje (wamid).</summary>
    public async Task<Resultado<string>> EnviarPlantillaAsync(string idNumero, string token, string movil, PlantillaWhatsApp plantilla,
        IReadOnlyDictionary<string, string> valores, CancellationToken ct = default, FicheroWhatsApp? fichero = null)
    {
        var (ok, cuerpo, error) = await EnviarAsync(PeticionPlantilla(idNumero, token, movil, plantilla, valores, fichero), "enviar el WhatsApp", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        return IdMensaje(cuerpo) is { } id
            ? Resultado<string>.Correcto(id)
            : Resultado<string>.Fallo(new Error("WhatsApp.SinIdMensaje", "Meta ha aceptado el mensaje, pero no ha dado su identificador.", Titulo,
                "Puede ser un cambio en la respuesta de Meta.", "Comprueba con el cliente si le ha llegado antes de volver a enviarlo.", cuerpo));
    }

    /// <summary>Envía un documento ya subido, sin plantilla (dentro de las 24 horas), y devuelve el id del mensaje (wamid).</summary>
    public async Task<Resultado<string>> EnviarDocumentoAsync(string idNumero, string token, string movil, FicheroWhatsApp fichero, string? pie, CancellationToken ct = default)
    {
        var (ok, cuerpo, error) = await EnviarAsync(PeticionDocumento(idNumero, token, movil, fichero, pie), "enviar el documento por WhatsApp", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        return IdMensaje(cuerpo) is { } id
            ? Resultado<string>.Correcto(id)
            : Resultado<string>.Fallo(new Error("WhatsApp.SinIdMensaje", "Meta ha aceptado el documento, pero no ha dado el identificador del mensaje.", Titulo,
                "Puede ser un cambio en la respuesta de Meta.", "Comprueba con el cliente si le ha llegado antes de volver a enviarlo.", cuerpo));
    }

    /// <summary>Envía un texto libre y devuelve el id del mensaje (wamid).</summary>
    public async Task<Resultado<string>> EnviarTextoAsync(string idNumero, string token, string movil, string texto, CancellationToken ct = default)
    {
        var (ok, cuerpo, error) = await EnviarAsync(PeticionTexto(idNumero, token, movil, texto), "enviar el WhatsApp", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        return IdMensaje(cuerpo) is { } id
            ? Resultado<string>.Correcto(id)
            : Resultado<string>.Fallo(new Error("WhatsApp.SinIdMensaje", "Meta ha aceptado el mensaje, pero no ha dado su identificador.", Titulo,
                "Puede ser un cambio en la respuesta de Meta.", "Comprueba con el cliente si le ha llegado antes de volver a enviarlo.", cuerpo));
    }

    private static string? IdMensaje(string cuerpo)
    {
        try
        {
            using var json = JsonDocument.Parse(cuerpo);
            return json.RootElement.TryGetProperty("messages", out var m) && m.ValueKind == JsonValueKind.Array && m.GetArrayLength() > 0 ? Texto(m[0], "id") : null;
        }
        catch (JsonException)
        {
            return null;
        }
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
        int? codigo = null, subcodigo = null;
        string? mensaje = null, detalle = null, tituloUsuario = null, mensajeUsuario = null;
        try
        {
            using var json = JsonDocument.Parse(cuerpo);
            if (json.RootElement.TryGetProperty("error", out var e))
            {
                codigo = e.TryGetProperty("code", out var c) && c.TryGetInt32(out var n) ? n : null;
                mensaje = Texto(e, "message");
                detalle = e.TryGetProperty("error_data", out var d) ? Texto(d, "details") : null;
                // La explicación para personas (error_user_title/error_user_msg) y el subcódigo: es donde Meta dice qué regla falla (2027-01-01).
                subcodigo = e.TryGetProperty("error_subcode", out var sc) && sc.TryGetInt32(out var ns) ? ns : null;
                tituloUsuario = Texto(e, "error_user_title");
                mensajeUsuario = Texto(e, "error_user_msg");
            }
        }
        catch (JsonException)
        {
        }

        var (causa, hacer) = subcodigo switch
        {
            2388299 => ("Meta no admite huecos al principio ni al final del texto, y toma como final de frase un hueco seguido de «!» o «?» («¡Hola, {{1}}!»).",
                        "Cambia el texto en la pestaña «Plantillas»: pon una coma tras el hueco («Hola, {{1}}, …») y que el texto acabe en palabras o en un punto."),
            2388293 => ("La plantilla tiene demasiados huecos para su longitud.",
                        "Alarga el texto en la pestaña «Plantillas» con palabras fijas (unas 3 por hueco) o quita algún hueco."),
            >= 2388000 and < 2389000 => ("Meta no acepta el texto o el formato de la plantilla.",
                        "Corrige la plantilla en la pestaña «Plantillas» según lo que dice Meta y vuelve a crearla."),
            _ => codigo switch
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
            132001 => ("La plantilla no existe en esta cuenta de WhatsApp o no está en ese idioma.",
                    "En business.facebook.com › WhatsApp Manager › Plantillas de mensajes comprueba el nombre y el idioma, y pulsa «Leer plantillas de Meta» en el programa."),
            132000 or 132012 => ("Los datos de los huecos no casan con la plantilla: falta alguno, sobra alguno o tiene un formato que Meta no admite.",
                    "Pulsa «Leer plantillas de Meta» para traer la versión actual de la plantilla y rellena todos sus huecos."),
            132015 or 132016 => ("Meta ha pausado o desactivado la plantilla, normalmente por quejas o por baja calidad.",
                    "Revisa su estado en business.facebook.com › WhatsApp Manager › Plantillas de mensajes, o usa otra plantilla."),
            131049 => ("Meta no ha entregado este mensaje de marketing para no saturar al cliente.", "Prueba más adelante o usa una plantilla de categoría «Utilidad»."),
            131051 => ("Meta no admite ese tipo de mensaje.", "Usa una plantilla o un mensaje de texto."),
            133010 => ("El número de la sociedad aún no está registrado en la API de WhatsApp.",
                    "Termina de dar de alta el número en developers.facebook.com › tu app › WhatsApp › Configuración de la API (paso «Añadir número de teléfono»)."),
            131047 => ("Han pasado más de 24 horas desde el último mensaje del cliente: solo se le puede escribir con una plantilla aprobada.", "Usa una plantilla aprobada."),
            4 or 80007 or 130429 or 131056 => ("Se han hecho demasiadas peticiones seguidas a Meta.", "Espera unos minutos y vuelve a probar."),
            131031 => ("Meta ha bloqueado la cuenta de WhatsApp Business.", "Revisa los avisos de la cuenta en business.facebook.com › WhatsApp Manager."),
            _ => ("Meta ha rechazado la petición.", $"Revisa los datos de {Donde} y vuelve a probar; si sigue, copia este mensaje para consultarlo."),
        },
        };
        var explicacion = string.Join(": ", new[] { tituloUsuario, mensajeUsuario }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var texto = $"Meta no ha dejado {que} (HTTP {estado}{(codigo is null ? "" : $", error {codigo}")}{(subcodigo is null ? "" : $"/{subcodigo}")})" +
                    (explicacion.Length > 0 ? $": «{explicacion}»." : mensaje is null ? "." : $": «{mensaje}{(detalle is null ? "" : $" {detalle}")}».");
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
