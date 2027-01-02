using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProConta.Nucleo.Resultados;

namespace ProConta.WhatsApp;

/// <summary>Una plantilla para crear o cambiar en Meta: nombre, idioma, si lleva un documento en la cabecera, cuerpo y ejemplos de sus huecos.</summary>
/// <summary>Plantilla para crear o cambiar en Meta. Categoría UTILITY salvo que Meta ya tenga otra para ese nombre (todos sus idiomas deben coincidir).</summary>
public sealed record PlantillaParaMeta(string Nombre, string Idioma, bool CabeceraDocumento, string Cuerpo, IReadOnlyList<string> Ejemplos, string Categoria = "UTILITY");

/// <summary>Lo que contesta Meta al crear una plantilla: su identificador y el estado en que queda (PENDING, APPROVED o REJECTED).</summary>
public sealed record PlantillaCreadaMeta(string IdMeta, string Estado);

/// <summary>
/// Gestión de plantillas en Meta (integraciones/whatsapp E7b, propietario 2026-12-31 09:58 «A»): crear una plantilla en un idioma, cambiar el texto de
/// una que ya existe y borrar una propia. Siempre categoría Utilidad y huecos numerados ({{1}}, {{2}}…) con su ejemplo. Las que llevan un documento en
/// la cabecera necesitan un PDF de ejemplo subido con la subida reanudable de la app: se sube uno de una página que genera el programa.
/// </summary>
public sealed partial class ClienteWhatsApp
{
    /// <summary>Plantilla de Autenticación: el texto lo pone Meta; se pide sin aviso de seguridad ni caducidad y con el botón «Copiar código».</summary>
    internal static bool EsAutenticacion(PlantillaParaMeta p) => string.Equals(p.Categoria, CatalogoPlantillasWhatsApp.CategoriaAutenticacion, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tiempo que Meta intenta entregar un código (30 a 900 s; 10 min si no se dice): el máximo, porque el código de la puerta vale días
    /// (propietario 2027-01-02 11:57, sin aviso de seguridad ni pie de caducidad).
    /// </summary>
    internal const int TtlAutenticacion = 900;

    internal static object Componentes(PlantillaParaMeta p, string? manejadorDocumento)
    {
        if (EsAutenticacion(p))
            return new List<object>
            {
                new Dictionary<string, object> { ["type"] = "BODY", ["add_security_recommendation"] = false },
                new Dictionary<string, object> { ["type"] = "BUTTONS", ["buttons"] = new[] { new Dictionary<string, object> { ["type"] = "OTP", ["otp_type"] = "COPY_CODE" } } },
            };
        var lista = new List<object>();
        if (p.CabeceraDocumento)
            lista.Add(new Dictionary<string, object>
            {
                ["type"] = "HEADER",
                ["format"] = "DOCUMENT",
                ["example"] = new Dictionary<string, object> { ["header_handle"] = new[] { manejadorDocumento ?? "" } },
            });
        var cuerpo = new Dictionary<string, object> { ["type"] = "BODY", ["text"] = p.Cuerpo };
        if (p.Ejemplos.Count > 0) cuerpo["example"] = new Dictionary<string, object> { ["body_text"] = new[] { p.Ejemplos.ToArray() } };
        lista.Add(cuerpo);
        return lista;
    }

    internal static HttpRequestMessage PeticionCrearPlantilla(string idCuenta, string token, PlantillaParaMeta p, string? manejadorDocumento)
    {
        var campos = new Dictionary<string, object>
        {
            ["name"] = p.Nombre,
            ["language"] = p.Idioma,
            ["category"] = string.IsNullOrWhiteSpace(p.Categoria) ? "UTILITY" : p.Categoria,
        };
        if (EsAutenticacion(p)) campos["message_send_ttl_seconds"] = TtlAutenticacion;
        else campos["parameter_format"] = "POSITIONAL";
        campos["components"] = Componentes(p, manejadorDocumento);
        var cuerpo = JsonSerializer.Serialize(campos);
        return Json(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idCuenta.Trim())}/message_templates", token, cuerpo);
    }

    internal static HttpRequestMessage PeticionCambiarPlantilla(string idMeta, string token, PlantillaParaMeta p, string? manejadorDocumento) =>
        Json(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idMeta.Trim())}", token,
            JsonSerializer.Serialize(new Dictionary<string, object> { ["components"] = Componentes(p, manejadorDocumento) }));

    internal static HttpRequestMessage PeticionBorrarPlantilla(string idCuenta, string token, string nombre)
    {
        var p = new HttpRequestMessage(HttpMethod.Delete,
            $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idCuenta.Trim())}/message_templates?name={Uri.EscapeDataString(nombre)}");
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    private static HttpRequestMessage Json(HttpMethod metodo, string url, string token, string cuerpo)
    {
        var p = new HttpRequestMessage(metodo, url) { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") };
        p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        return p;
    }

    /// <summary>Crea la plantilla en Meta y devuelve su id y estado. Si lleva documento, antes sube el PDF de ejemplo.</summary>
    public async Task<Resultado<PlantillaCreadaMeta>> CrearPlantillaAsync(string idCuenta, string token, PlantillaParaMeta p, CancellationToken ct = default)
    {
        string? manejador = null;
        if (p.CabeceraDocumento)
        {
            var m = await SubirEjemploDocumentoAsync(token, ct);
            if (!m.EsCorrecto) return Resultado<PlantillaCreadaMeta>.Fallo(m.Errores);
            manejador = m.Valor;
        }
        var (ok, cuerpo, error) = await EnviarAsync(PeticionCrearPlantilla(idCuenta, token, p, manejador), $"crear la plantilla «{p.Nombre}»", ct);
        if (!ok) return Resultado<PlantillaCreadaMeta>.Fallo(error!);
        try
        {
            using var json = JsonDocument.Parse(cuerpo);
            if (Texto(json.RootElement, "id") is { Length: > 0 } id)
                return Resultado<PlantillaCreadaMeta>.Correcto(new PlantillaCreadaMeta(id, Texto(json.RootElement, "status") ?? "PENDING"));
        }
        catch (JsonException) { }
        return Resultado<PlantillaCreadaMeta>.Fallo(new Error("WhatsApp.SinIdPlantilla", "Meta ha recibido la plantilla, pero no ha dado su identificador.", Titulo,
            "Puede ser un cambio en la respuesta de Meta.", "Pulsa «Leer plantillas de Meta» para ver si se ha creado antes de volver a crearla.", cuerpo));
    }

    /// <summary>Cambia el texto (y los ejemplos) de una plantilla que ya está en Meta; vuelve a revisión.</summary>
    public async Task<Resultado> CambiarPlantillaAsync(string idMeta, string token, PlantillaParaMeta p, CancellationToken ct = default)
    {
        string? manejador = null;
        if (p.CabeceraDocumento)
        {
            var m = await SubirEjemploDocumentoAsync(token, ct);
            if (!m.EsCorrecto) return Resultado.Fallo(m.Errores);
            manejador = m.Valor;
        }
        var (ok, _, error) = await EnviarAsync(PeticionCambiarPlantilla(idMeta, token, p, manejador), $"cambiar la plantilla «{p.Nombre}»", ct);
        return ok ? Resultado.Correcto() : Resultado.Fallo(error!);
    }

    /// <summary>Borra en Meta la plantilla de ese nombre en todos sus idiomas.</summary>
    public async Task<Resultado> BorrarPlantillaAsync(string idCuenta, string token, string nombre, CancellationToken ct = default)
    {
        var (ok, _, error) = await EnviarAsync(PeticionBorrarPlantilla(idCuenta, token, nombre), $"borrar la plantilla «{nombre}»", ct);
        return ok ? Resultado.Correcto() : Resultado.Fallo(error!);
    }

    /// <summary>
    /// Sube a Meta el PDF de ejemplo de la cabecera con la subida reanudable de la app del token (GET /app para su id, POST /{app}/uploads y POST
    /// del fichero) y devuelve el manejador («h») que pide la plantilla.
    /// </summary>
    private async Task<Resultado<string>> SubirEjemploDocumentoAsync(string token, CancellationToken ct)
    {
        var app = new HttpRequestMessage(HttpMethod.Get, $"{UrlGraph}/{VersionGraph}/app");
        app.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        var (ok, cuerpo, error) = await EnviarAsync(app, "saber la app del token para subir el PDF de ejemplo", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        string? idApp;
        try { using var j = JsonDocument.Parse(cuerpo); idApp = Texto(j.RootElement, "id"); } catch (JsonException) { idApp = null; }
        if (string.IsNullOrEmpty(idApp)) return Resultado<string>.Fallo(ErrorEjemplo("Meta no ha dicho a qué app pertenece el token.", cuerpo));

        var pdf = PdfEjemplo;
        var sesion = new HttpRequestMessage(HttpMethod.Post,
            $"{UrlGraph}/{VersionGraph}/{Uri.EscapeDataString(idApp)}/uploads?file_name=ejemplo.pdf&file_length={pdf.Length}&file_type=application/pdf");
        sesion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        (ok, cuerpo, error) = await EnviarAsync(sesion, "preparar la subida del PDF de ejemplo", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        string? idSesion;
        try { using var j = JsonDocument.Parse(cuerpo); idSesion = Texto(j.RootElement, "id"); } catch (JsonException) { idSesion = null; }
        if (string.IsNullOrEmpty(idSesion)) return Resultado<string>.Fallo(ErrorEjemplo("Meta no ha abierto la subida del PDF de ejemplo.", cuerpo));

        var subida = new HttpRequestMessage(HttpMethod.Post, $"{UrlGraph}/{VersionGraph}/{idSesion}") { Content = new ByteArrayContent(pdf) };
        subida.Headers.TryAddWithoutValidation("Authorization", $"OAuth {token.Trim()}");
        subida.Headers.TryAddWithoutValidation("file_offset", "0");
        (ok, cuerpo, error) = await EnviarAsync(subida, "subir el PDF de ejemplo", ct);
        if (!ok) return Resultado<string>.Fallo(error!);
        try { using var j = JsonDocument.Parse(cuerpo); if (Texto(j.RootElement, "h") is { Length: > 0 } h) return Resultado<string>.Correcto(h); } catch (JsonException) { }
        return Resultado<string>.Fallo(ErrorEjemplo("Meta ha recibido el PDF de ejemplo, pero no ha dado su manejador.", cuerpo));
    }

    private static Error ErrorEjemplo(string mensaje, string cuerpo) => new("WhatsApp.EjemploDocumento", mensaje, Titulo,
        "Las plantillas con un documento en la cabecera necesitan un PDF de ejemplo, y Meta no lo ha aceptado.",
        "Crea esta plantilla en el Administrador de WhatsApp: copia nombre, texto y ejemplos, elige cabecera «Documento» y sube cualquier PDF. Después pulsa «Leer plantillas de Meta».",
        cuerpo);

    /// <summary>PDF de una página en blanco con el texto «Documento de ejemplo», para la revisión de Meta.</summary>
    internal static byte[] PdfEjemplo { get; } = CrearPdfEjemplo();

    private static byte[] CrearPdfEjemplo()
    {
        var contenido = "BT /F1 18 Tf 72 760 Td (Documento de ejemplo) Tj ET";
        var objetos = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {contenido.Length} >>\nstream\n{contenido}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var sb = new StringBuilder("%PDF-1.4\n");
        var posiciones = new List<int>();
        for (var i = 0; i < objetos.Length; i++)
        {
            posiciones.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objetos[i]}\nendobj\n");
        }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objetos.Length + 1}\n0000000000 65535 f \n");
        foreach (var p in posiciones) sb.Append($"{p:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objetos.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
