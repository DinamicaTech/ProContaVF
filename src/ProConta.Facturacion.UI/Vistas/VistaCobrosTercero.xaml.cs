using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Pestaña Cobros de la ficha del tercero (facturacion/cobros-cliente 2026-12-13).</summary>
public partial class VistaCobrosTercero : UserControl
{
    public VistaCobrosTercero() => InitializeComponent();

    private CobrosTerceroVM? Vm => DataContext as CobrosTerceroVM;

    private void TablaMovimientos_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.CambiarSeleccionMovimientos(TablaMovimientos.SelectedItems.OfType<FilaMovimientoCobroVM>().ToList());

    private void TablaRecibos_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.CambiarSeleccionRecibos(TablaRecibos.SelectedItems.OfType<FilaReciboClienteVM>().ToList());

    private void TablaMovimientos_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && EsDeFila(d) && Vm?.AbrirFacturaMovimientoCommand.CanExecute(null) == true) Vm.AbrirFacturaMovimientoCommand.Execute(null);
    }

    private void TablaRecibos_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && EsDeFila(d) && Vm?.AbrirFacturaReciboCommand.CanExecute(null) == true) Vm.AbrirFacturaReciboCommand.Execute(null);
    }

    /// <summary>
    /// El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una ya seleccionada conserva la selección.
    /// </summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid tabla) return;
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow fila) continue;
            if (!fila.IsSelected) tabla.SelectedItem = fila.Item;
            return;
        }
    }

    private static bool EsDeFila(DependencyObject d)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is DataGridRow) return true;
            if (x is System.Windows.Controls.Primitives.DataGridColumnHeader or CheckBox or System.Windows.Controls.Primitives.ToggleButton) return false;
        }
        return false;
    }
}
