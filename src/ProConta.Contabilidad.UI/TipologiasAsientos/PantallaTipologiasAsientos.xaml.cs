using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Comandos;

namespace ProConta.Contabilidad.UI.TipologiasAsientos;

/// <summary>Vista de la pantalla Tipologías de asientos: la selección va por el modelo (FilaSeleccionada); aquí solo el doble clic y Ctrl+C.</summary>
public partial class PantallaTipologiasAsientos : UserControl
{
    public PantallaTipologiasAsientos()
    {
        EnfocarBusquedaCommand = new ComandoDelegado(() => { CajaBusqueda.Focus(); CajaBusqueda.SelectAll(); });
        InitializeComponent();
        Tabla.Aviso += (_, texto) => Vm?.AvisarDesdeLaVista(texto);
    }

    public ICommand EnfocarBusquedaCommand { get; }

    private TipologiasAsientosVM? Vm => DataContext as TipologiasAsientosVM;

    /// <summary>Doble clic en una forma (no en la cabecera de la tabla): abre su asiento de muestra.</summary>
    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { } vm) return;
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
        {
            if (x is System.Windows.Controls.Primitives.DataGridColumnHeader or Button) return;
            if (x is DataGridRow { Item: FilaFormaVM { EsGrupo: false } })
            {
                vm.VerMuestra();
                e.Handled = true;
                return;
            }
        }
    }

    /// <summary>Ctrl+C copia la firma de la forma elegida.</summary>
    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && Vm is { } vm && vm.AccionCopiarFirma.Comando.CanExecute(null))
        {
            vm.AccionCopiarFirma.Comando.Execute(null);
            e.Handled = true;
        }
    }
}
