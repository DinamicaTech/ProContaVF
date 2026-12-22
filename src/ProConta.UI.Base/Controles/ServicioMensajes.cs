using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.Nucleo.Resultados;

namespace ProConta.UI.Base.Controles;

/// <summary>Botón de un mensaje: el texto nombra la acción real (docs/plataforma/ui-base/mensajes.md).</summary>
/// <param name="Texto">Verbo de la acción real («Guardar y cerrar», «Recargar la ficha»).</param>
/// <param name="Ayuda">Tooltip: qué hace exactamente.</param>
/// <param name="Principal">Botón principal (Intro); una acción destructiva nunca lo es.</param>
/// <param name="Peligro">Acción destructiva (descartar, borrar), en rojo.</param>
/// <param name="Cancelar">La elige Esc o el aspa.</param>
public sealed record OpcionMensaje(string Texto, string Ayuda, bool Principal = false, bool Peligro = false, bool Cancelar = false);

/// <summary>
/// Servicio común de mensajes que bloquean y piden una decisión: título breve, explicación, lista opcional de
/// detalles y botones con verbos. Devuelve el índice de la opción elegida (la de cancelar si se cierra con Esc).
/// </summary>
public static class ServicioMensajes
{
    public static int Preguntar(Window? propietario, string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones)
    {
        var dialogo = Nuevo(propietario, titulo);
        var cuerpo = new StackPanel();
        cuerpo.Children.Add(new TextBlock { Text = mensaje, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        if (detalles is { Count: > 0 })
        {
            var lista = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var d in detalles.Take(12))
                lista.Children.Add(new TextBlock { Text = "· " + d, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)dialogo.FindResource("Pincel.Texto2"), Margin = new Thickness(0, 2, 0, 0) });
            if (detalles.Count > 12)
                lista.Children.Add(new TextBlock { Text = $"· y {detalles.Count - 12} más", Foreground = (Brush)dialogo.FindResource("Pincel.Apagado") });
            cuerpo.Children.Add(new Border
            {
                Child = lista, Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 6, 0, 0), CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1), BorderBrush = (Brush)dialogo.FindResource("Pincel.Linea"), Background = (Brush)dialogo.FindResource("Pincel.Fondo")
            });
        }
        // Un aviso con detalles se puede copiar entero (también lo que no cabe en la lista), para pegarlo en un correo o una nota.
        return Mostrar(dialogo, cuerpo, detalles is { Count: > 0 } ? TextoCopiable(titulo, mensaje, detalles) : null, opciones);
    }

    /// <summary>
    /// Aviso común de errores (usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida): cada error con su mensaje, el
    /// registro afectado, la causa y «Qué hacer», y el desplegable «Detalle técnico» con «Copiar el detalle» cuando lo tiene;
    /// «Copiar» lleva todo el aviso al portapapeles. Sin opciones, un «Entendido». Devuelve el índice de la opción elegida.
    /// Los errores de validación de un campo no van aquí: se señalan en su campo (borde rojo, tooltip y resumen).
    /// </summary>
    public static int MostrarErrores(Window? propietario, string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones)
    {
        var dialogo = Nuevo(propietario, titulo);
        var cuerpo = AvisoErrores.Cuerpo(dialogo, errores, explicacion);
        var desplazable = new ScrollViewer
        {
            Content = cuerpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = SystemParameters.WorkArea.Height * 0.6,
        };
        return Mostrar(dialogo, desplazable, AvisoErrores.TextoCopiable(titulo, errores, explicacion), AvisoErrores.Opciones(opciones));
    }

    private static DialogoProConta Nuevo(Window? propietario, string titulo)
    {
        var dialogo = new DialogoProConta { Title = titulo, Width = 640 };
        // Al arrancar aún no hay ventana principal y WPF toma como tal la primera que se crea, este mismo diálogo:
        // ser su propio dueño lanzaba una excepción y el aviso de error no salía (el programa se cerraba sin decir nada).
        var dueno = propietario ?? Application.Current?.MainWindow;
        if (dueno is not null && !ReferenceEquals(dueno, dialogo) && dueno.IsLoaded) dialogo.Owner = dueno;
        else dialogo.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return dialogo;
    }

    private static int Mostrar(DialogoProConta dialogo, UIElement cuerpo, string? copiable, OpcionMensaje[] opciones)
    {
        dialogo.Content = cuerpo;
        var elegida = Array.FindIndex(opciones, o => o.Cancelar);
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        if (copiable is not null)
        {
            var copiar = new Button { Content = "Copiar", ToolTip = "Copia al portapapeles el aviso entero, para pegarlo en un correo o una nota", Style = (Style)dialogo.FindResource("Boton.Enlace"), Margin = new Thickness(0, 0, 8, 0) };
            copiar.Click += (_, _) =>
            {
                try
                {
                    Clipboard.SetText(copiable);
                    copiar.Content = "Copiado";
                }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    copiar.Content = "No he podido copiar: otro programa tiene ocupado el portapapeles";
                }
            };
            botones.Children.Add(copiar);
        }
        for (var i = 0; i < opciones.Length; i++)
        {
            var o = opciones[i];
            var indice = i;
            var boton = new Button
            {
                Content = o.Texto, ToolTip = o.Ayuda, Margin = new Thickness(8, 0, 0, 0), IsDefault = o.Principal, IsCancel = o.Cancelar,
                Style = (Style)dialogo.FindResource(o.Principal ? "Boton.Primario" : o.Peligro ? "Boton.Peligro" : "Boton")
            };
            boton.Click += (_, _) => { elegida = indice; dialogo.DialogResult = true; };
            botones.Children.Add(boton);
        }
        dialogo.Botones = botones;
        return dialogo.ShowDialog() == true ? elegida : Array.FindIndex(opciones, o => o.Cancelar);
    }

    /// <summary>Texto de un mensaje para el portapapeles: título, mensaje y todos sus detalles, uno por línea.</summary>
    public static string TextoCopiable(string titulo, string mensaje, IReadOnlyList<string>? detalles) =>
        string.Join(Environment.NewLine, new[] { titulo, mensaje }.Concat((detalles ?? []).Select(d => "· " + d)));
}
