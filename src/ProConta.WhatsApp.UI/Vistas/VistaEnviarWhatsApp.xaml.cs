using System.Windows.Controls;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>Campos de la ventana «Enviar WhatsApp…».</summary>
public partial class VistaEnviarWhatsApp : UserControl
{
    public VistaEnviarWhatsApp()
    {
        InitializeComponent();
        Loaded += (_, _) => CampoMovil.Focus();
    }
}
