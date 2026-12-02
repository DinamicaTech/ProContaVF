using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.UI.Base.Atajos;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Pestaña Ventas de la ficha del tercero (terceros/pantallas 2026-12-01).</summary>
public partial class VistaVentasTercero : UserControl
{
    public VistaVentasTercero() => InitializeComponent();

    private VentasTerceroVM? Vm => DataContext as VentasTerceroVM;

    private void TablaProgramadas_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.Programadas.CambiarSeleccion(TablaProgramadas.SelectedItems.OfType<FilaProgramadaVM>().ToList());

    private void TablaProgramadas_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && EsDeFila(d) && Vm?.Programadas.AbrirCommand.CanExecute(null) == true) Vm.Programadas.AbrirCommand.Execute(null);
    }

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.Facturas.CambiarSeleccion(Tabla.SelectedItems.OfType<FilaFacturaVM>().ToList());

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && EsDeFila(d) && Vm?.Facturas.AbrirCommand.CanExecute(null) == true) Vm.Facturas.AbrirCommand.Execute(null);
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (CatalogoAtajos.Actual.Coincide(OperativasPlataforma.AbrirSeleccion, e) && Vm?.Facturas.AbrirCommand.CanExecute(null) == true)
        {
            Vm.Facturas.AbrirCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>«Ver todas»: quita la programada elegida arriba, y con ella el filtro de las facturas.</summary>
    private void VerTodas_Click(object sender, RoutedEventArgs e)
    {
        TablaProgramadas.UnselectAll();
        if (Vm?.Facturas.VerTodasCommand.CanExecute(null) == true) Vm.Facturas.VerTodasCommand.Execute(null);
    }

    /// <summary>
    /// El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una ya seleccionada conserva la
    /// selección, para que el menú contextual actúe sobre todas.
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
