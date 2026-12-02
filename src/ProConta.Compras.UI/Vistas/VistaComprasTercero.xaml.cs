using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Compras.UI.VistaModelos;
using ProConta.UI.Base.Atajos;

namespace ProConta.Compras.UI.Vistas;

/// <summary>Pestaña Compras de la ficha del tercero (terceros/pantallas 2026-12-01).</summary>
public partial class VistaComprasTercero : UserControl
{
    public VistaComprasTercero() => InitializeComponent();

    private ComprasTerceroVM? Vm => DataContext as ComprasTerceroVM;

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.CambiarSeleccion(Tabla.SelectedItems.OfType<FilaCompraTerceroVM>().ToList());

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && EsDeFila(d) && Vm?.AbrirCommand.CanExecute(null) == true) Vm.AbrirCommand.Execute(null);
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (CatalogoAtajos.Actual.Coincide(OperativasPlataforma.AbrirSeleccion, e) && Vm?.AbrirCommand.CanExecute(null) == true)
        {
            Vm.AbrirCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una ya seleccionada conserva la selección.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow fila) continue;
            if (!fila.IsSelected) Tabla.SelectedItem = fila.Item;
            return;
        }
    }

    private static bool EsDeFila(DependencyObject d)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is DataGridRow) return true;
            if (x is System.Windows.Controls.Primitives.DataGridColumnHeader) return false;
        }
        return false;
    }
}
