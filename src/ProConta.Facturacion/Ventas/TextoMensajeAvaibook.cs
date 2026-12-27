using System.Net;
using System.Text.RegularExpressions;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// El texto de un mensaje de Avaibook para leerlo (integraciones/whatsapp E5): Avaibook da muchos mensajes en HTML, a veces páginas enteras
/// (los de check-in rápido, con &lt;!DOCTYPE&gt;, &lt;head&gt; y estilos). Se guarda el original y se limpia al enseñarlo.
/// </summary>
public static partial class TextoMensajeAvaibook
{
    /// <summary>
    /// Texto plano: quita los comentarios y lo que no se lee (head, style, script, title), pasa los saltos y los bloques (br, p, div, li, tr, h1-h6)
    /// a líneas, quita las demás etiquetas, decodifica las entidades (&amp;nbsp;, &amp;aacute;…), junta los espacios y quita las líneas vacías
    /// (en un texto sin etiquetas deja como mucho una seguida).
    /// Un texto sin etiquetas solo se recorta. Vacío si no queda nada.
    /// </summary>
    public static string Plano(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var html = false;
        var t = texto.Replace("\r\n", "\n").Replace('\r', '\n');
        if (EsHtml().IsMatch(t))
        {
            html = true;
            t = Comentarios().Replace(t, "");
            t = NoSeLee().Replace(t, "");
            t = Salto().Replace(t, "\n");
            t = FinBloque().Replace(t, "\n");
            t = Vineta().Replace(t, "\n• ");
            t = Etiqueta().Replace(t, "");
            t = WebUtility.HtmlDecode(t);
        }
        t = t.Replace('\u00A0', ' ');
        var lineas = t.Split('\n').Select(l => Espacios().Replace(l, " ").Trim()).ToList();
        var salida = new List<string>();
        foreach (var l in lineas)
        {
            // En HTML los saltos los dan las etiquetas (un div tras otro): sin líneas vacías. En texto, como mucho una seguida.
            if (l.Length == 0 && (html || salida.Count == 0 || salida[^1].Length == 0)) continue;
            salida.Add(l);
        }
        while (salida.Count > 0 && salida[^1].Length == 0) salida.RemoveAt(salida.Count - 1);
        return string.Join("\n", salida);
    }

    [GeneratedRegex(@"<\s*(/?\s*[a-zA-Z][a-zA-Z0-9]*\b[^>]*|!--|!DOCTYPE[^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex EsHtml();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comentarios();

    [GeneratedRegex(@"<\s*(head|style|script|title)\b[^>]*>.*?<\s*/\s*\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NoSeLee();

    [GeneratedRegex(@"<\s*br\s*/?\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex Salto();

    [GeneratedRegex(@"<\s*/\s*(p|div|tr|h[1-6]|ul|ol|table|li)\s*>|<\s*(p|div|tr|h[1-6]|table)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex FinBloque();

    [GeneratedRegex(@"<\s*li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex Vineta();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Etiqueta();

    [GeneratedRegex(@"[ \t\f\v]+")]
    private static partial Regex Espacios();
}
