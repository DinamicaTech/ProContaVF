using System.Windows;
using System.Windows.Controls;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>Diálogos de WhatsApp con <see cref="DialogoProConta"/> y <see cref="ServicioMensajes"/>.</summary>
public sealed class DialogosWhatsApp(Func<Window?> propietario) : IDialogosWhatsApp
{
    public int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public bool Enviar(EnviarWhatsAppVM envio)
    {
        var d = new DialogoProConta { Title = envio.TituloVentana, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight, Content = new VistaEnviarWhatsApp { DataContext = envio } };
        var enviar = new Button { Content = "Enviar", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), Command = envio.EnviarCommand };
        enviar.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding(nameof(EnviarWhatsAppVM.AyudaEnviar)) { Source = envio });
        ToolTipService.SetShowOnDisabled(enviar, true);
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin enviar nada" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, enviar } };
        envio.Enviado += (_, _) => d.DialogResult = true;
        return d.ShowDialog() == true;
    }
}
