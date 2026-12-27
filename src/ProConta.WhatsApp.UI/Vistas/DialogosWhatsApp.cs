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

    public ReservaWhatsApp? ElegirReserva(string titulo, IReadOnlyList<ReservaWhatsApp> reservas)
    {
        var filtro = new TextBox { Margin = new Thickness(0, 0, 0, 8), ToolTip = "Escribe parte del titular, el piso, la referencia o una fecha (dd/mm/aaaa)" };
        var lista = new ListBox { Height = 360, Width = 560, ItemsSource = reservas, DisplayMemberPath = nameof(ReservaWhatsApp.Descripcion) };
        filtro.TextChanged += (_, _) =>
        {
            var q = filtro.Text.Trim();
            lista.ItemsSource = q.Length == 0 ? reservas : reservas.Where(r => r.Descripcion.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        };
        var cuerpo = new StackPanel { Margin = new Thickness(4) };
        cuerpo.Children.Add(new TextBlock { Text = "Reservas con entrada desde dos meses antes hasta dos meses después de hoy.", Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
        cuerpo.Children.Add(filtro);
        cuerpo.Children.Add(lista);
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight, Content = cuerpo };
        var asignar = new Button { Content = "Asignar", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Asigna la conversación a la reserva elegida" };
        asignar.SetBinding(UIElement.IsEnabledProperty, new System.Windows.Data.Binding(nameof(ListBox.SelectedItem)) { Source = lista, Converter = new NoNulo() });
        asignar.Click += (_, _) => d.DialogResult = true;
        lista.MouseDoubleClick += (_, _) => { if (lista.SelectedItem is not null) d.DialogResult = true; };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin asignar" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, asignar } };
        d.Loaded += (_, _) => filtro.Focus();
        return d.ShowDialog() == true ? lista.SelectedItem as ReservaWhatsApp : null;
    }

    public void AbrirFichero(string ruta)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex)
        {
            MostrarErrores("Abrir el fichero de WhatsApp", [new Error("WhatsApp.SinProgramaFichero", $"Windows no ha podido abrir {System.IO.Path.GetFileName(ruta)}.", "WhatsApp",
                "Puede que no haya ningún programa para ese tipo de fichero.", $"Está guardado en {ruta}: ábrelo desde el Explorador.", ex.Message)]);
        }
    }

    private sealed class NoNulo : System.Windows.Data.IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is not null;
        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
    }
}
