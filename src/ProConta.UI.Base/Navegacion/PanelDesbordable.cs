using System.Windows;
using System.Windows.Controls;

namespace ProConta.UI.Base.Navegacion;

/// <summary>
/// Fila de botones que no se sale de su sitio (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45): coloca de izquierda a derecha
/// los que caben; el último hijo es el botón «Más», que solo se ve cuando alguno no cabe y ocupa el sitio del primero que se queda fuera.
/// Los que no caben no se dibujan; <see cref="Visibles"/> dice cuántos se ven, para que «Más» enseñe el resto.
/// </summary>
public sealed class PanelDesbordable : Panel
{
    public static readonly DependencyProperty SeparacionProperty =
        DependencyProperty.Register(nameof(Separacion), typeof(double), typeof(PanelDesbordable),
            new FrameworkPropertyMetadata(4d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Espacio entre botones.</summary>
    public double Separacion { get => (double)GetValue(SeparacionProperty); set => SetValue(SeparacionProperty, value); }

    /// <summary>Cuántos botones (sin contar «Más») se ven ahora.</summary>
    public int Visibles { get; private set; }

    /// <summary>Calcula cuántos de los anchos caben en <paramref name="disponible"/>, dejando sitio a «Más» si alguno no cabe.</summary>
    public static int Caben(IReadOnlyList<double> anchos, double anchoMas, double disponible, double separacion)
    {
        double total = 0;
        for (var i = 0; i < anchos.Count; i++) total += anchos[i] + (i > 0 ? separacion : 0);
        if (total <= disponible) return anchos.Count;
        var usado = anchoMas;
        var n = 0;
        for (var i = 0; i < anchos.Count; i++)
        {
            var siguiente = usado + separacion + anchos[i];
            if (siguiente > disponible) break;
            usado = siguiente;
            n++;
        }
        return n;
    }

    protected override Size MeasureOverride(Size disponible)
    {
        var infinito = new Size(double.PositiveInfinity, disponible.Height);
        double alto = 0, ancho = 0;
        var botones = InternalChildren.Count - 1;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i];
            c.Measure(infinito);
            alto = Math.Max(alto, c.DesiredSize.Height);
            if (i < botones) ancho += c.DesiredSize.Width + (i > 0 ? Separacion : 0);
        }
        return new Size(double.IsInfinity(disponible.Width) ? ancho : Math.Min(ancho, disponible.Width), alto);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var n = InternalChildren.Count;
        if (n == 0) { Visibles = 0; return final; }
        var mas = InternalChildren[n - 1];
        var anchos = new List<double>();
        for (var i = 0; i < n - 1; i++) anchos.Add(InternalChildren[i].DesiredSize.Width);
        Visibles = Caben(anchos, mas.DesiredSize.Width, final.Width, Separacion);
        double x = 0;
        for (var i = 0; i < n - 1; i++)
        {
            var c = InternalChildren[i];
            if (i < Visibles)
            {
                c.Arrange(new Rect(x, (final.Height - c.DesiredSize.Height) / 2, c.DesiredSize.Width, c.DesiredSize.Height));
                x += c.DesiredSize.Width + Separacion;
            }
            else c.Arrange(new Rect(0, 0, 0, 0));
        }
        if (Visibles < n - 1) mas.Arrange(new Rect(x, (final.Height - mas.DesiredSize.Height) / 2, mas.DesiredSize.Width, mas.DesiredSize.Height));
        else mas.Arrange(new Rect(0, 0, 0, 0));
        return final;
    }
}
