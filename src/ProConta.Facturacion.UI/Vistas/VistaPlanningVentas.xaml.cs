using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Pestaña «Planning» de Ventas por facturar: una tabla por piso. Solo hay una reserva elegida en toda la pestaña (al elegir en una tabla se quita la
/// elección de las demás); Intro guarda la celda que se escribe y Esc la deja como estaba; el doble clic fuera de una celda escribible abre la ficha.
/// </summary>
public partial class VistaPlanningVentas : UserControl
{
    private bool _eligiendo;

    public VistaPlanningVentas()
    {
        InitializeComponent();
        PreviewKeyDown += Teclas;
    }

    private PlanningVentasVM? Vm => DataContext as PlanningVentasVM;

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_eligiendo || sender is not TablaProConta tabla || Vm is not { } vm) return;
        if (tabla.SelectedItem is not FilaPlanningVM { EsReserva: true } fila)
        {
            // Un hueco libre no se elige.
            if (tabla.SelectedItem is FilaPlanningVM) tabla.SelectedItem = null;
            return;
        }
        _eligiendo = true;
        try
        {
            foreach (var otra in Tablas(this))
                if (!ReferenceEquals(otra, tabla)) otra.SelectedItem = null;
            vm.Seleccionada = fila;
        }
        finally { _eligiendo = false; }
    }

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { } vm || DentroDe<TextBox>(e.OriginalSource) || DentroDe<CheckBox>(e.OriginalSource)) return;
        if (DentroDe<DataGridRow>(e.OriginalSource) && vm.Seleccionada is { } f) vm.AbrirCommand.Execute(f);
    }

    /// <summary>Las tablas no se desplazan solas (enseñan todas sus filas): la rueda mueve la pestaña entera.</summary>
    private void Tabla_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        Desplazamiento.ScrollToVerticalOffset(Desplazamiento.VerticalOffset - e.Delta / 3.0);
    }

    private static void Teclas(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is not TextBox caja || caja.GetBindingExpression(TextBox.TextProperty) is not { } enlace) return;
        if (e.Key == Key.Enter)
        {
            enlace.UpdateSource();
            caja.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            enlace.UpdateTarget();
            caja.SelectAll();
            e.Handled = true;
        }
    }

    private static bool DentroDe<T>(object origen) where T : DependencyObject
    {
        for (var x = origen as DependencyObject; x is not null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
        {
            if (x is T) return true;
        }
        return false;
    }

    private static IEnumerable<TablaProConta> Tablas(DependencyObject raiz)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var hijo = VisualTreeHelper.GetChild(raiz, i);
            if (hijo is TablaProConta t) yield return t;
            else foreach (var n in Tablas(hijo)) yield return n;
        }
    }
}
