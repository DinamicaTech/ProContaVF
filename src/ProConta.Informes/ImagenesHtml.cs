using System.Text.RegularExpressions;
using FastReport;

namespace ProConta.Informes;

/// <summary>
/// Imágenes con su resolución original en el HTML (y por tanto en el PDF) de un informe (facturacion/factura-venta 2026-12-04).
/// La exportación HTML de FastReport redibuja cada imagen a 96 ppp al tamaño exacto de su hueco (un logo de 74 mm sale con
/// unos 280 píxeles de ancho), sea cual sea la resolución del fichero. Para evitarlo, la imagen se marca en la plantilla
/// con un enlace propio que la exportación respeta, y en el HTML exportado su capa pasa a llevar el fichero original
/// con el mismo tamaño, posición y ajuste que le daba FastReport.
/// </summary>
public static class ImagenesHtml
{
    private const string Prefijo = "proconta-imagen-";

    // La capa de una imagen con enlace: <a  href="…"><div class="…" style="cursor:pointer;left:…;top:…;width:…;height:…">&nbsp;</div></a>
    private static readonly Regex Capa = new(
        "<a\\s[^>]*?href=\"" + Prefijo + "(?<nombre>[^\"]+)\"[^>]*>\\s*<div (?<antes>[^>]*?)style=\"(?:cursor:pointer;)?(?<estilo>[^\"]*)\"(?<despues>[^>]*)>.*?</div>\\s*</a>",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>
    /// Marca la imagen para que el HTML lleve su fichero original. Solo los ajustes «Zoom» y «StretchImage» sin giro, que
    /// no dependen del tamaño en píxeles de la imagen; con otro ajuste se queda como la dibuja FastReport.
    /// </summary>
    public static void Marcar(PictureObject imagen)
    {
        if (imagen.Angle != 0 || imagen.SizeMode is not (System.Windows.Forms.PictureBoxSizeMode.Zoom or System.Windows.Forms.PictureBoxSizeMode.StretchImage)) return;
        imagen.Hyperlink.Kind = HyperlinkKind.URL;
        imagen.Hyperlink.Value = Prefijo + imagen.Name + "|" + (imagen.SizeMode == System.Windows.Forms.PictureBoxSizeMode.Zoom ? "contain" : "fill") + "|" + Posicion(imagen.ImageAlign);
        imagen.Hyperlink.OpenLinkInNewTab = false;
    }

    /// <summary>
    /// Pone en cada capa marcada su imagen original, si está en <paramref name="originales"/> y es de un formato que el
    /// navegador sabe dibujar; si no, deja la de FastReport. En todo caso quita el enlace, que solo servía de marca.
    /// </summary>
    public static string Sustituir(string html, IReadOnlyDictionary<string, byte[]>? originales) =>
        Capa.Replace(html, m =>
        {
            var partes = m.Groups["nombre"].Value.Split('|');
            var (antes, estilo, despues) = (m.Groups["antes"].Value, m.Groups["estilo"].Value, m.Groups["despues"].Value);
            byte[]? bytes = null;
            var tipo = originales is not null && originales.TryGetValue(partes[0], out bytes) ? TipoMime(bytes!) : null;
            if (tipo is null || partes.Length < 3)
            {
                var original = Regex.Replace(m.Value, "^<a\\s[^>]*>\\s*", "");
                return Regex.Replace(original, "\\s*</a>$", "").Replace("style=\"cursor:pointer;", "style=\"");
            }
            var img = $"<img alt=\"\" src=\"data:{tipo};base64,{Convert.ToBase64String(bytes!)}\" " +
                      $"style=\"display:block;width:100%;height:100%;object-fit:{partes[1]};object-position:{partes[2]};image-orientation:none\">";
            return $"<div {antes}style=\"{estilo}background:none !important;\"{despues}>{img}</div>";
        });

    /// <summary>El tipo de la imagen por sus primeros bytes (JPG, PNG, GIF o BMP); null si no es ninguno.</summary>
    public static string? TipoMime(byte[] bytes) => bytes switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0x47, 0x49, 0x46, 0x38, ..] => "image/gif",
        [0x42, 0x4D, ..] => "image/bmp",
        _ => null
    };

    // Sin alineación, FastReport centra la imagen en su hueco.
    private static string Posicion(ImageAlign alineacion) => alineacion switch
    {
        ImageAlign.Top_Left => "left top",
        ImageAlign.Top_Center => "center top",
        ImageAlign.Top_Right => "right top",
        ImageAlign.Center_Left => "left center",
        ImageAlign.Center_Right => "right center",
        ImageAlign.Bottom_Left => "left bottom",
        ImageAlign.Bottom_Center => "center bottom",
        ImageAlign.Bottom_Right => "right bottom",
        _ => "center"
    };
}
