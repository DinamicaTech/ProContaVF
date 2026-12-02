using System.Windows.Controls;

namespace ProConta.Activos.UI.Vistas;

/// <summary>«Dar de baja o vender…» de un activo físico.</summary>
public partial class VistaBajaActivo : UserControl
{
    public VistaBajaActivo()
    {
        InitializeComponent();
        IsVisibleChanged += (_, e) => { if (e.NewValue is true) Dispatcher.BeginInvoke(() => CampoFecha.Focus(), System.Windows.Threading.DispatcherPriority.Input); };
    }
}
