using System.Windows;
using System.Windows.Controls;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;

namespace ProConta.Tareas.UI.Vistas;

/// <summary>Diálogos de las tareas con <see cref="DialogoProConta"/> y <see cref="ServicioMensajes"/>.</summary>
public sealed class DialogosTareas(Func<Window?> propietario) : IDialogosTareas
{
    public int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public bool Editar(EdicionTareaVM edicion)
    {
        var d = new DialogoProConta { Title = edicion.TituloVentana, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight, Content = new VistaEdicionTarea { DataContext = edicion } };
        var guardar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            Command = edicion.GuardarCommand, ToolTip = "Guarda la tarea" };
        d.BotonGuardar = guardar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin guardar" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, guardar } };
        edicion.Guardada += (_, _) => d.DialogResult = true;
        return d.ShowDialog() == true;
    }

    public DateTime? PedirFecha(string explicacion, DateTime propuesta, DateTime minima)
    {
        var d = new DialogoProConta { Title = "Aplazar a otra fecha", Owner = propietario(), Width = 440, SizeToContent = SizeToContent.Height };
        var fecha = new DatePicker { DisplayDateStart = minima, SelectedDate = propuesta, Width = 150, Height = 34, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Nueva fecha de vencimiento" };
        d.Content = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) },
                fecha,
                new TextBlock { Text = "Solo se mueve esta vez: si la tarea se repite, la siguiente conserva su fecha de siempre.", Style = (Style)d.FindResource("Texto.Apagado"),
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) },
            },
        };
        var aplazar = new Button { Content = "Aplazar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Pasa el vencimiento a esa fecha" };
        ToolTipService.SetShowOnDisabled(aplazar, true);
        fecha.SelectedDateChanged += (_, _) => aplazar.IsEnabled = fecha.SelectedDate is not null;
        aplazar.Click += (_, _) => d.DialogResult = true;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin mover la fecha" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aplazar } };
        d.Loaded += (_, _) => fecha.Focus();
        return d.ShowDialog() == true ? fecha.SelectedDate : null;
    }
}
