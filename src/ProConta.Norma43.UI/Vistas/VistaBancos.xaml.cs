using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Norma43.UI.VistaModelos;

namespace ProConta.Norma43.UI.Vistas;

/// <summary>Pantalla Bancos.</summary>
public partial class VistaBancos : UserControl
{
    public VistaBancos() => InitializeComponent();

    /// <summary>Doble clic en una cuenta: «Editar cuenta…» (norma43/bancos 2026-12-05 19:19). En la cabecera no hace nada.</summary>
    private void Cuentas_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not BancosVM vm) return;
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
        {
            if (x is System.Windows.Controls.Primitives.DataGridColumnHeader) return;
            if (x is DataGridRow)
            {
                if (vm.EditarCuentaCommand.CanExecute(null)) vm.EditarCuentaCommand.Execute(null);
                e.Handled = true;
                return;
            }
        }
    }
}
