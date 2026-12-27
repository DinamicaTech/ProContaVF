using System.Windows;
using System.Windows.Controls;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>Pestaña WhatsApp del tercero: se lee al hacerse visible (con los avisos de entrega) y baja al último mensaje.</summary>
public partial class VistaPanelWhatsApp : UserControl
{
    public VistaPanelWhatsApp()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is PanelWhatsAppVM antes) antes.Pintado -= AlPintar;
            if (e.NewValue is PanelWhatsAppVM vm) vm.Pintado += AlPintar;
        };
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true && DataContext is PanelWhatsAppVM vm) _ = vm.CargarAsync(conEstados: true);
        };
    }

    private void AlPintar(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => Desplazamiento.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Loaded);
}
