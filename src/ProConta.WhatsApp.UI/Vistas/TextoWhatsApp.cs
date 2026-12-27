using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>
/// Pinta en un TextBlock el texto de un WhatsApp con el formato de WhatsApp: *negrita*, _cursiva_ y ~tachado~ (como lo verá el cliente).
/// </summary>
public static partial class TextoWhatsApp
{
    public static readonly DependencyProperty TextoProperty = DependencyProperty.RegisterAttached("Texto", typeof(string), typeof(TextoWhatsApp),
        new PropertyMetadata(null, (d, e) => { if (d is TextBlock t) Pintar(t, e.NewValue as string ?? ""); }));

    public static string? GetTexto(DependencyObject d) => (string?)d.GetValue(TextoProperty);
    public static void SetTexto(DependencyObject d, string? valor) => d.SetValue(TextoProperty, valor);

    [GeneratedRegex(@"(?<![\w*])\*(?=\S)([^*\n]+?)(?<=\S)\*(?![\w*])|(?<![\w_])_(?=\S)([^_\n]+?)(?<=\S)_(?![\w_])|(?<![\w~])~(?=\S)([^~\n]+?)(?<=\S)~(?![\w~])")]
    private static partial Regex Formato();

    /// <summary>Trozos del texto con su formato: (texto, negrita, cursiva, tachado).</summary>
    internal static IReadOnlyList<(string Texto, bool Negrita, bool Cursiva, bool Tachado)> Trozos(string texto)
    {
        var lista = new List<(string, bool, bool, bool)>();
        var desde = 0;
        foreach (Match m in Formato().Matches(texto))
        {
            if (m.Index > desde) lista.Add((texto[desde..m.Index], false, false, false));
            if (m.Groups[1].Success) lista.Add((m.Groups[1].Value, true, false, false));
            else if (m.Groups[2].Success) lista.Add((m.Groups[2].Value, false, true, false));
            else lista.Add((m.Groups[3].Value, false, false, true));
            desde = m.Index + m.Length;
        }
        if (desde < texto.Length) lista.Add((texto[desde..], false, false, false));
        return lista;
    }

    private static void Pintar(TextBlock t, string texto)
    {
        t.Inlines.Clear();
        foreach (var (trozo, negrita, cursiva, tachado) in Trozos(texto))
        {
            var r = new Run(trozo);
            if (negrita) r.FontWeight = FontWeights.SemiBold;
            if (cursiva) r.FontStyle = FontStyles.Italic;
            if (tachado) r.TextDecorations = TextDecorations.Strikethrough;
            t.Inlines.Add(r);
        }
    }
}
