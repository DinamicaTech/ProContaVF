using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Recorte de una reserva o un hueco del calendario con los extremos en diagonal: se entra por la tarde y se sale por la mañana, de modo que el día de cambio
/// de huésped las dos reservas encajan. El lado por el que la reserva sigue en otra semana queda recto
/// (planilla-de-reservas/afinar-calendario, maqueta v3). Valores: ancho, alto, cortada por la izquierda y cortada por la derecha.
/// </summary>
public sealed class FormaReservaConverter : IMultiValueConverter
{
    /// <summary>Lo que se mete la diagonal en horizontal, en píxeles.</summary>
    public double Diagonal { get; set; } = 10;

    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[0] is not double ancho || values[1] is not double alto || ancho <= 0 || alto <= 0) return null;
        var cortadaIzquierda = values[2] is true;
        var cortadaDerecha = values[3] is true;
        var d = Math.Min(Diagonal, ancho / 3);
        var figura = new PathFigure { StartPoint = new Point(cortadaIzquierda ? 0 : d, 0), IsClosed = true, IsFilled = true };
        figura.Segments.Add(new LineSegment(new Point(ancho, 0), false));
        figura.Segments.Add(new LineSegment(new Point(cortadaDerecha ? ancho : ancho - d, alto), false));
        figura.Segments.Add(new LineSegment(new Point(0, alto), false));
        var g = new PathGeometry([figura]);
        g.Freeze();
        return g;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
