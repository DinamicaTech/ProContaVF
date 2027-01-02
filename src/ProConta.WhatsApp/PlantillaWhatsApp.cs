using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProConta.WhatsApp;

/// <summary>Dónde está un hueco de una plantilla: la cabecera, el cuerpo o el botón con enlace de ese índice.</summary>
public enum ParteHueco { Cabecera, Cuerpo, Boton }

/// <summary>
/// Un hueco de una plantilla ({{1}} o {{nombre}}) con el ejemplo que se dio a Meta al darla de alta. <see cref="Indice"/> es el del botón
/// (solo para <see cref="ParteHueco.Boton"/>).
/// </summary>
public sealed record HuecoPlantilla(ParteHueco Parte, string Nombre, string? Ejemplo, int Indice = 0)
{
    /// <summary>Clave única del hueco dentro de la plantilla (cuerpo:1, cabecera:nombre, boton0:1).</summary>
    public string Clave => Parte switch { ParteHueco.Cabecera => "cabecera:", ParteHueco.Cuerpo => "cuerpo:", _ => $"boton{Indice}:" } + Nombre;

    /// <summary>Rótulo para el operador.</summary>
    public string Rotulo => Parte switch
    {
        ParteHueco.Cabecera => $"Cabecera · {Nombre}",
        ParteHueco.Boton => $"Enlace del botón · {Nombre}",
        _ => Nombre.All(char.IsAsciiDigit) ? $"Hueco {Nombre}" : Nombre,
    };
}

/// <summary>Un botón de la plantilla: su tipo en Meta (URL, QUICK_REPLY, PHONE_NUMBER…), su texto y, si es un enlace, la dirección.</summary>
public sealed record BotonPlantilla(string Tipo, string Texto, string? Url);

/// <summary>
/// Una plantilla de mensaje dada de alta a mano en el Administrador de WhatsApp de Meta y leída por el programa (integraciones/whatsapp
/// 2026-12-27 09:20): nombre, idioma, categoría, estado de aprobación y sus componentes tal como los da la Graph API. De los componentes salen
/// los textos, los huecos y si la cabecera lleva un documento.
/// </summary>
public sealed partial class PlantillaWhatsApp
{
    public PlantillaWhatsApp(string nombre, string idioma, string categoria, string estado, string? idMeta, string componentesJson, bool huecosConNombre = false, string? motivo = null)
    {
        Motivo = string.IsNullOrWhiteSpace(motivo) || motivo.Equals("NONE", StringComparison.OrdinalIgnoreCase) ? null : motivo.Trim();
        Nombre = nombre;
        Idioma = idioma;
        Categoria = categoria;
        Estado = estado;
        IdMeta = idMeta;
        ComponentesJson = string.IsNullOrWhiteSpace(componentesJson) ? "[]" : componentesJson;
        HuecosConNombre = huecosConNombre;
        Leer();
    }

    public string Nombre { get; }
    public string Idioma { get; }
    public string Categoria { get; }
    public string Estado { get; }
    public string? IdMeta { get; }
    public string ComponentesJson { get; }

    /// <summary>Motivo del rechazo que da Meta (rejected_reason), o null si no está rechazada.</summary>
    public string? Motivo { get; }

    /// <summary>Huecos con nombre ({{nombre}}, parameter_format NAMED) en vez de numerados ({{1}}).</summary>
    public bool HuecosConNombre { get; }

    /// <summary>Formato de la cabecera según Meta (TEXT, DOCUMENT, IMAGE, VIDEO, LOCATION) o null si no tiene.</summary>
    public string? FormatoCabecera { get; private set; }
    public string? TextoCabecera { get; private set; }
    public string TextoCuerpo { get; private set; } = "";
    public string? Pie { get; private set; }
    public IReadOnlyList<BotonPlantilla> Botones { get; private set; } = [];
    public IReadOnlyList<HuecoPlantilla> Huecos { get; private set; } = [];

    /// <summary>Así empieza en el historial el texto de un mensaje con documento: «[Documento] nombre.pdf».</summary>
    public const string PrefijoDocumento = "[Documento] ";

    public bool Aprobada => string.Equals(Estado, "APPROVED", StringComparison.OrdinalIgnoreCase);

    /// <summary>La cabecera es un fichero (documento, imagen o vídeo): se envía con él (facturas, contratos… en la entrega 4).</summary>
    public bool CabeceraConFichero => FormatoCabecera is "DOCUMENT" or "IMAGE" or "VIDEO";

    /// <summary>La cabecera es un documento (PDF): es la que sirve para mandar facturas, contratos y certificados (E4).</summary>
    public bool CabeceraDocumento => FormatoCabecera == "DOCUMENT";

    /// <summary>Por qué no sirve para mandar un documento, o null si sirve: aprobada y con cabecera «Documento».</summary>
    public string? MotivoNoEnviableConDocumento =>
        !Aprobada ? $"Meta aún no la ha aprobado (estado {TextoEstado(Estado)})."
        : !CabeceraDocumento ? "No lleva un documento en la cabecera: para mandar un PDF hace falta una plantilla con cabecera «Documento» (créala en el Administrador de WhatsApp de Meta)."
        : null;

    /// <summary>Por qué no se puede mandar, con documento o sin él.</summary>
    public string? MotivoNoEnviablePara(bool conDocumento) => conDocumento ? MotivoNoEnviableConDocumento : MotivoNoEnviable;

    /// <summary>Se puede mandar desde «Enviar WhatsApp…» con solo rellenar los huecos.</summary>
    public bool SeEnviaSinFichero => Aprobada && !CabeceraConFichero && FormatoCabecera is not "LOCATION";

    /// <summary>Por qué no se puede mandar a mano, o null si se puede.</summary>
    public string? MotivoNoEnviable =>
        !Aprobada ? $"Meta aún no la ha aprobado (estado {TextoEstado(Estado)})."
        : CabeceraConFichero ? "Lleva un fichero en la cabecera: se manda desde la factura, el contrato o el certificado, no desde aquí."
        : FormatoCabecera == "LOCATION" ? "Lleva una ubicación en la cabecera, que el programa no sabe rellenar."
        : null;

    /// <summary>Texto para el operador: nombre e idioma.</summary>
    public string Descripcion => $"{Nombre} · {TextoIdioma(Idioma)}";

    public override string ToString() => Descripcion;

    /// <summary>Estado de aprobación de Meta en palabras.</summary>
    public static string TextoEstado(string estado) => estado.ToUpperInvariant() switch
    {
        "APPROVED" => "aprobada",
        "PENDING" or "IN_APPEAL" => "pendiente de aprobar",
        "REJECTED" => "rechazada",
        "PAUSED" => "pausada por Meta",
        "DISABLED" => "desactivada por Meta",
        "PENDING_DELETION" or "DELETED" => "borrada",
        "LIMIT_EXCEEDED" => "sobre el límite de plantillas",
        _ => estado.ToLowerInvariant(),
    };

    /// <summary>Idioma de Meta (es, es_ES, en_US…) en palabras.</summary>
    public static string TextoIdioma(string idioma)
    {
        var raiz = idioma.Split('_', '-')[0].ToLowerInvariant();
        var nombre = raiz switch { "es" => "español", "en" => "inglés", "ca" => "catalán", "fr" => "francés", "de" => "alemán", "it" => "italiano", "pt" => "portugués", _ => idioma };
        return idioma.Contains('_') && raiz is "es" or "en" or "pt" ? $"{nombre} ({idioma.Split('_')[1]})" : nombre;
    }

    /// <summary>
    /// Idioma que toca a un móvil por su prefijo (integraciones/whatsapp 2026-12-27 09:20, ampliado en la E7b del 2026-12-31: Avaibook no da el
    /// idioma del huésped): +34 español, +49 y +43 alemán, +33 francés, +39 italiano y el resto inglés. Devuelve la raíz para compararla con la de
    /// la plantilla; si la plantilla no está en ese idioma, se usa la inglesa y después la española.
    /// </summary>
    public static string IdiomaParaMovil(string? movil) => ClienteWhatsApp.NormalizarMovil(movil) switch
    {
        { } m when m.StartsWith("34", StringComparison.Ordinal) => "es",
        { } m when m.StartsWith("49", StringComparison.Ordinal) || m.StartsWith("43", StringComparison.Ordinal) => "de",
        { } m when m.StartsWith("33", StringComparison.Ordinal) => "fr",
        { } m when m.StartsWith("39", StringComparison.Ordinal) => "it",
        _ => "en",
    };

    /// <summary>La plantilla está en el idioma que toca al móvil.</summary>
    public bool EsDelIdioma(string raiz) => Idioma.Split('_', '-')[0].Equals(raiz, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_]+)\s*\}\}")]
    private static partial Regex ExpresionHueco();

    /// <summary>Nombres de los huecos de un texto, en el orden en que salen y sin repetir.</summary>
    internal static IReadOnlyList<string> NombresHuecos(string? texto) =>
        texto is null ? [] : ExpresionHueco().Matches(texto).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();

    private void Leer()
    {
        var huecos = new List<HuecoPlantilla>();
        var botones = new List<BotonPlantilla>();
        using var json = JsonDocument.Parse(ComponentesJson);
        if (json.RootElement.ValueKind != JsonValueKind.Array) return;
        foreach (var c in json.RootElement.EnumerateArray())
        {
            switch (Texto(c, "type")?.ToUpperInvariant())
            {
                case "HEADER":
                    FormatoCabecera = Texto(c, "format")?.ToUpperInvariant() ?? "TEXT";
                    if (FormatoCabecera == "TEXT")
                    {
                        TextoCabecera = Texto(c, "text");
                        var ejemplos = Ejemplos(c, "header_text", "header_text_named_params");
                        huecos.AddRange(NombresHuecos(TextoCabecera).Select((n, i) => new HuecoPlantilla(ParteHueco.Cabecera, n, Ejemplo(ejemplos, n, i))));
                    }
                    break;
                case "BODY":
                    TextoCuerpo = Texto(c, "text") ?? "";
                    var ejemplosCuerpo = Ejemplos(c, "body_text", "body_text_named_params");
                    huecos.AddRange(NombresHuecos(TextoCuerpo).Select((n, i) => new HuecoPlantilla(ParteHueco.Cuerpo, n, Ejemplo(ejemplosCuerpo, n, i))));
                    break;
                case "FOOTER":
                    Pie = Texto(c, "text");
                    break;
                case "BUTTONS":
                    if (c.TryGetProperty("buttons", out var bs) && bs.ValueKind == JsonValueKind.Array)
                        foreach (var b in bs.EnumerateArray())
                        {
                            var tipo = Texto(b, "type")?.ToUpperInvariant() ?? "";
                            var url = Texto(b, "url");
                            var indice = botones.Count;
                            botones.Add(new BotonPlantilla(tipo, Texto(b, "text") ?? "", url));
                            if (tipo == "URL")
                            {
                                string? ejemplo = b.TryGetProperty("example", out var ej) && ej.ValueKind == JsonValueKind.Array && ej.GetArrayLength() > 0 && ej[0].ValueKind == JsonValueKind.String
                                    ? ej[0].GetString() : null;
                                huecos.AddRange(NombresHuecos(url).Select(n => new HuecoPlantilla(ParteHueco.Boton, n, ejemplo, indice)));
                            }
                        }
                    break;
            }
        }
        Botones = botones;
        Huecos = huecos;
    }

    /// <summary>Ejemplos de Meta: numerados ([["a","b"]] o ["a"]) o con nombre ([{"param_name","example"}]).</summary>
    private static (IReadOnlyList<string> Numerados, IReadOnlyDictionary<string, string> ConNombre) Ejemplos(JsonElement c, string numerados, string conNombre)
    {
        var lista = new List<string>();
        var nombres = new Dictionary<string, string>(StringComparer.Ordinal);
        if (c.TryGetProperty("example", out var ej) && ej.ValueKind == JsonValueKind.Object)
        {
            if (ej.TryGetProperty(numerados, out var n) && n.ValueKind == JsonValueKind.Array)
            {
                var fila = n.GetArrayLength() > 0 && n[0].ValueKind == JsonValueKind.Array ? n[0] : n;
                lista.AddRange(fila.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!));
            }
            if (ej.TryGetProperty(conNombre, out var cn) && cn.ValueKind == JsonValueKind.Array)
                foreach (var p in cn.EnumerateArray())
                    if (Texto(p, "param_name") is { } k && Texto(p, "example") is { } v) nombres[k] = v;
        }
        return (lista, nombres);
    }

    private static string? Ejemplo((IReadOnlyList<string> Numerados, IReadOnlyDictionary<string, string> ConNombre) ejemplos, string nombre, int posicion)
    {
        if (ejemplos.ConNombre.TryGetValue(nombre, out var v)) return v;
        if (int.TryParse(nombre, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= ejemplos.Numerados.Count) return ejemplos.Numerados[n - 1];
        return posicion < ejemplos.Numerados.Count ? ejemplos.Numerados[posicion] : null;
    }

    /// <summary>Huecos sin rellenar (o solo con espacios).</summary>
    public IReadOnlyList<HuecoPlantilla> HuecosVacios(IReadOnlyDictionary<string, string> valores) =>
        Huecos.Where(h => !(EsAutenticacion && h.Parte == ParteHueco.Boton) && (!valores.TryGetValue(h.Clave, out var v) || string.IsNullOrWhiteSpace(v))).ToList();

    /// <summary>Plantilla de Autenticación: solo lleva el código, que también va en el botón «Copiar código».</summary>
    public bool EsAutenticacion => string.Equals(Categoria, CatalogoPlantillasWhatsApp.CategoriaAutenticacion, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// El mensaje tal como lo verá el cliente: cabecera, cuerpo y pie con los huecos rellenos, y los botones debajo. Es lo que se guarda en el
    /// historial y se pinta en la burbuja. Un hueco sin valor se deja como está ({{1}}).
    /// </summary>
    public string Componer(IReadOnlyDictionary<string, string> valores, string? documento = null)
    {
        string Rellenar(string? texto, ParteHueco parte, int indice = 0) => texto is null ? "" : ExpresionHueco().Replace(texto, m =>
        {
            var clave = new HuecoPlantilla(parte, m.Groups[1].Value, null, indice).Clave;
            return valores.TryGetValue(clave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : m.Value;
        });
        var sb = new StringBuilder();
        if (FormatoCabecera == "TEXT" && TextoCabecera is not null) sb.Append('*').Append(Rellenar(TextoCabecera, ParteHueco.Cabecera)).Append("*\n");
        if (CabeceraDocumento && documento is not null) sb.Append(PrefijoDocumento).Append(documento).Append('\n');
        sb.Append(Rellenar(TextoCuerpo, ParteHueco.Cuerpo));
        if (!string.IsNullOrWhiteSpace(Pie)) sb.Append("\n\n").Append(Pie);
        for (var i = 0; i < Botones.Count; i++)
        {
            var b = Botones[i];
            sb.Append("\n[").Append(b.Texto).Append(']');
            if (b.Tipo == "URL" && b.Url is not null) sb.Append(' ').Append(Rellenar(b.Url, ParteHueco.Boton, i));
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Los componentes del envío (template.components de la Graph API) con los valores de los huecos.</summary>
    internal IReadOnlyList<object> ComponentesEnvio(IReadOnlyDictionary<string, string> valores, FicheroWhatsApp? fichero = null)
    {
        object Parametro(HuecoPlantilla h)
        {
            var texto = valores.TryGetValue(h.Clave, out var v) ? v.Trim() : "";
            return HuecosConNombre && h.Parte != ParteHueco.Boton
                ? new Dictionary<string, object> { ["type"] = "text", ["parameter_name"] = h.Nombre, ["text"] = texto }
                : new Dictionary<string, object> { ["type"] = "text", ["text"] = texto };
        }
        IEnumerable<HuecoPlantilla> Ordenados(ParteHueco parte) => Huecos.Where(h => h.Parte == parte)
            .OrderBy(h => int.TryParse(h.Nombre, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue);

        // Autenticación: el código va dos veces, en el cuerpo y en el botón «Copiar código» (que Meta guarda como botón URL con índice 0).
        if (EsAutenticacion)
        {
            var codigo = valores.TryGetValue(new HuecoPlantilla(ParteHueco.Cuerpo, "1", null).Clave, out var v1) ? v1.Trim() : "";
            object Codigo() => new List<object> { new Dictionary<string, object> { ["type"] = "text", ["text"] = codigo } };
            return
            [
                new Dictionary<string, object> { ["type"] = "body", ["parameters"] = Codigo() },
                new Dictionary<string, object> { ["type"] = "button", ["sub_type"] = "url", ["index"] = "0", ["parameters"] = Codigo() },
            ];
        }
        var componentes = new List<object>();
        if (CabeceraDocumento && fichero is not null)
            componentes.Add(new Dictionary<string, object>
            {
                ["type"] = "header",
                ["parameters"] = new List<object> { new Dictionary<string, object> { ["type"] = "document", ["document"] = new Dictionary<string, object> { ["id"] = fichero.IdMedia, ["filename"] = fichero.Nombre } } },
            });
        else if (Huecos.Any(h => h.Parte == ParteHueco.Cabecera))
            componentes.Add(new Dictionary<string, object> { ["type"] = "header", ["parameters"] = Ordenados(ParteHueco.Cabecera).Select(Parametro).ToList() });
        if (Huecos.Any(h => h.Parte == ParteHueco.Cuerpo))
            componentes.Add(new Dictionary<string, object> { ["type"] = "body", ["parameters"] = Ordenados(ParteHueco.Cuerpo).Select(Parametro).ToList() });
        foreach (var grupo in Huecos.Where(h => h.Parte == ParteHueco.Boton).GroupBy(h => h.Indice).OrderBy(g => g.Key))
            componentes.Add(new Dictionary<string, object>
            {
                ["type"] = "button", ["sub_type"] = "url", ["index"] = grupo.Key.ToString(CultureInfo.InvariantCulture),
                ["parameters"] = grupo.Select(Parametro).ToList(),
            });
        return componentes;
    }

    /// <summary>Lee la lista de plantillas de la Graph API (GET /&lt;WABA id&gt;/message_templates, campo data).</summary>
    internal static IReadOnlyList<PlantillaWhatsApp> DeRespuesta(string cuerpo)
    {
        var lista = new List<PlantillaWhatsApp>();
        using var json = JsonDocument.Parse(cuerpo);
        if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return lista;
        foreach (var p in data.EnumerateArray())
        {
            if (Texto(p, "name") is not { } nombre || Texto(p, "language") is not { } idioma) continue;
            var componentes = p.TryGetProperty("components", out var c) && c.ValueKind == JsonValueKind.Array ? c.GetRawText() : "[]";
            lista.Add(new PlantillaWhatsApp(nombre, idioma, Texto(p, "category") ?? "", Texto(p, "status") ?? "", Texto(p, "id"), componentes,
                string.Equals(Texto(p, "parameter_format"), "NAMED", StringComparison.OrdinalIgnoreCase), Texto(p, "rejected_reason")));
        }
        return lista;
    }

    /// <summary>Siguiente página de la lista de plantillas (paging.next), o null.</summary>
    internal static string? SiguientePagina(string cuerpo)
    {
        using var json = JsonDocument.Parse(cuerpo);
        return json.RootElement.TryGetProperty("paging", out var p) ? Texto(p, "next") : null;
    }

    private static string? Texto(JsonElement e, string propiedad) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(propiedad, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
