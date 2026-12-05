using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ProConta.UI.Base.Tablas;

/// <summary>
/// Separadores de la cabecera para un DataGrid normal con el estilo «Tabla» (rejillas de edición que no son <see cref="TablaProConta"/>): la
/// cabecera común dibuja las asas «PinzaIzquierda» y «PinzaDerecha», que el DataGrid de WPF no reconoce (busca PART_LeftHeaderGripper), así que
/// sin esto sus columnas no se redimensionan. Con <c>pc:SeparadoresColumnas.Activos="True"</c> arrastrar el separador cambia solo esa columna,
/// sin anchos mínimos por debajo de 8 px (si no caben, barra horizontal), y el doble clic la ajusta a su contenido; igual que en
/// <see cref="TablaProConta"/> (plataforma/ui-base 2026-11-12 10:45). No se guardan los anchos.
/// </summary>
public static class SeparadoresColumnas
{
    public static readonly DependencyProperty ActivosProperty = DependencyProperty.RegisterAttached("Activos", typeof(bool), typeof(SeparadoresColumnas),
        new PropertyMetadata(false, AlCambiar));

    public static bool GetActivos(DependencyObject d) => (bool)d.GetValue(ActivosProperty);
    public static void SetActivos(DependencyObject d, bool valor) => d.SetValue(ActivosProperty, valor);

    private static readonly DependencyProperty ArrastreProperty = DependencyProperty.RegisterAttached("Arrastre", typeof(Arrastre), typeof(SeparadoresColumnas));

    private sealed record Arrastre(DataGridColumn Columna, double Ancho, double X);

    private static void AlCambiar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid tabla || e.NewValue is not true) return;
        tabla.CanUserResizeColumns = true;
        tabla.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(Empezar));
        tabla.AddHandler(Thumb.DragDeltaEvent, new DragDeltaEventHandler(Mover));
        tabla.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((s, a) =>
        {
            if (Columna((DataGrid)s, a.OriginalSource) is not null) ((DataGrid)s).ClearValue(ArrastreProperty);
        }));
        tabla.AddHandler(Control.MouseDoubleClickEvent, new MouseButtonEventHandler(DobleClic));
    }

    /// <summary>La columna cuyo borde derecho es el separador (el izquierdo de una cabecera es el derecho de la columna anterior visible).</summary>
    internal static DataGridColumn? Columna(DataGrid tabla, object origen)
    {
        if (origen is not Thumb { TemplatedParent: DataGridColumnHeader { Column: { } col } } pinza) return null;
        if (pinza.Name == "PinzaDerecha") return col;
        if (pinza.Name != "PinzaIzquierda") return null;
        return tabla.Columns.Where(c => c.Visibility == Visibility.Visible && c.DisplayIndex < col.DisplayIndex).OrderByDescending(c => c.DisplayIndex).FirstOrDefault();
    }

    private static void Empezar(object sender, DragStartedEventArgs e)
    {
        var tabla = (DataGrid)sender;
        if (Columna(tabla, e.OriginalSource) is not { } col) return;
        e.Handled = true;
        tabla.SetValue(ArrastreProperty, new Arrastre(col, col.ActualWidth, Mouse.GetPosition(tabla).X));
    }

    private static void Mover(object sender, DragDeltaEventArgs e)
    {
        var tabla = (DataGrid)sender;
        if (Columna(tabla, e.OriginalSource) is null || tabla.GetValue(ArrastreProperty) is not Arrastre a) return;
        e.Handled = true;
        var nuevo = Math.Max(TablaProConta.AnchoMinimo, a.Ancho + Mouse.GetPosition(tabla).X - a.X);
        a.Columna.MinWidth = Math.Min(a.Columna.MinWidth, nuevo);
        a.Columna.Width = new DataGridLength(nuevo);
    }

    /// <summary>Doble clic en el separador: la columna al ancho de su contenido (el DataGrid mide sus celdas con el ancho automático).</summary>
    private static void DobleClic(object sender, MouseButtonEventArgs e)
    {
        var tabla = (DataGrid)sender;
        if (Columna(tabla, e.OriginalSource) is not { } col) return;
        e.Handled = true;
        col.MinWidth = Math.Min(col.MinWidth, TablaProConta.AnchoMinimo);
        col.Width = new DataGridLength(1, DataGridLengthUnitType.Auto);
    }
}
