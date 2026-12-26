using System.Windows;
using System.Windows.Controls;
using ProConta.Facturacion.UI.VistaModelos;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Panel de la barra de un indicador del calendario: pone los tramos uno tras otro, cada uno con el ancho de su parte del total (<see cref="TramoBarraVM.Parte"/>).
/// </summary>
public sealed class FilaProporcional : Panel
{
    private static double Parte(UIElement e) => e is FrameworkElement { DataContext: TramoBarraVM t } ? Math.Max(0, t.Parte) : 0;

    protected override Size MeasureOverride(Size disponible)
    {
        var alto = 0d;
        foreach (UIElement e in InternalChildren)
        {
            e.Measure(disponible);
            alto = Math.Max(alto, e.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(disponible.Width) ? 0 : disponible.Width, double.IsInfinity(disponible.Height) ? alto : disponible.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var total = InternalChildren.Cast<UIElement>().Sum(Parte);
        var x = 0d;
        foreach (UIElement e in InternalChildren)
        {
            var ancho = total <= 0 ? 0 : final.Width * Parte(e) / total;
            e.Arrange(new Rect(x, 0, ancho, final.Height));
            x += ancho;
        }
        return final;
    }
}
