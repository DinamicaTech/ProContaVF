using System.Windows.Controls;
using System.Windows.Input;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Vista de «Remesas SEPA»: «Nueva remesa» (facturas a girar) y «Remesas» (emitidas, con sus recibos).</summary>
public partial class VistaRemesasSepa : UserControl
{
    public VistaRemesasSepa() => InitializeComponent();

    /// <summary>El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una ya seleccionada conserva la selección.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not DataGrid tabla) return;
        for (var x = e.OriginalSource as System.Windows.DependencyObject; x is not null; x = System.Windows.Media.VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow fila) continue;
            if (!fila.IsSelected) tabla.SelectedItem = fila.Item;
            return;
        }
    }
}
