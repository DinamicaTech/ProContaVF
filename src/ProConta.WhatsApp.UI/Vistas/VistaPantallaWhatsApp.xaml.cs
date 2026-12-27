using System.Windows.Controls;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>Pantalla de WhatsApp: baja al último mensaje cada vez que se pinta el chat.</summary>
public partial class VistaPantallaWhatsApp : UserControl
{
    public VistaPantallaWhatsApp()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is PantallaWhatsAppVM antes) antes.Pintado -= AlPintar;
            if (e.NewValue is PantallaWhatsAppVM vm) vm.Pintado += AlPintar;
        };
    }

    private void AlPintar(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => Desplazamiento.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Loaded);
}
