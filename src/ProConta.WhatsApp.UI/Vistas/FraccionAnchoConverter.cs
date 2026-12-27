using System.Globalization;
using System.Windows.Data;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>
/// Una fracción de un ancho (el parámetro, con punto decimal; 0,75 si no se da): el ancho máximo de las burbujas, el 75 % del de la conversación
/// (propietario 2026-12-27 20:41), que crece al ensanchar la ventana.
/// </summary>
public sealed class FraccionAnchoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var fraccion = parameter is string p && double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0.75;
        return value is double ancho && ancho > 0 && !double.IsInfinity(ancho) ? Math.Max(90, ancho * fraccion) : double.PositiveInfinity;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
