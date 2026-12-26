using System.Windows;
using System.Windows.Controls;
using ProConta.Inicio.CierreMensual;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Inicio.UI.CierreMensual;

/// <summary>Diálogos del cierre mensual con <see cref="DialogoProConta"/> y <see cref="ServicioMensajes"/>.</summary>
public sealed class DialogosCierreMensual(Func<Window?> propietario) : IDialogosCierreMensual
{
    public int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    /// <summary>«Dar por bueno con una nota»: el motivo es obligatorio (hasta 200 caracteres) y solo vale para ese mes.</summary>
    public string? PedirNota(string titulo, string explicacion)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 520, SizeToContent = SizeToContent.Height };
        var motivo = new TextBox
        {
            MaxLength = ServicioCierreMensual.MaximoNota, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, Height = 64, VerticalContentAlignment = VerticalAlignment.Top,
            ToolTip = $"Por qué se da por bueno sin estar hecho (hasta {ServicioCierreMensual.MaximoNota} caracteres)",
        };
        System.Windows.Automation.AutomationProperties.SetName(motivo, "Motivo");
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoSaldo"), Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
        d.Content = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) },
                new TextBlock { Text = "Motivo", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) },
                motivo,
                error,
                new TextBlock { Text = "Solo vale para este mes. La nota queda guardada con tu nombre y la fecha.", Style = (Style)d.FindResource("Texto.Apagado"),
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) },
            },
        };
        var dar = new Button { Content = "Dar por bueno", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Guarda la nota: el punto deja de contar como pendiente en este mes" };
        dar.Click += (_, _) =>
        {
            if (ServicioCierreMensual.ComprobarNota(motivo.Text) is string mal)
            {
                error.Text = mal;
                error.Visibility = Visibility.Visible;
                motivo.Focus();
                return;
            }
            d.DialogResult = true;
        };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin guardar nada" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, dar } };
        d.BotonGuardar = dar;
        d.Loaded += (_, _) => motivo.Focus();
        return d.ShowDialog() == true ? motivo.Text.Trim() : null;
    }
}
