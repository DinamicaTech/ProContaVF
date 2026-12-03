using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ProConta.Nucleo.Resultados;

namespace ProConta.UI.Base.Controles;

/// <summary>
/// Diálogos que piden una decisión al operador y enseñan los errores que bloquean (plataforma/ui-base; usabilidad/mensajes-de-
/// error-que-no-lleven-a-callejon-sin-salida). Las interfaces de diálogos de cada módulo heredan de esta, así que todas las
/// pantallas enseñan los errores con el mismo aviso. Las implementaciones de prueba solo tienen que responder a
/// <see cref="Preguntar"/>: <see cref="MostrarErrores"/> cae en él con el texto completo de cada error.
/// </summary>
public interface IDialogosBase
{
    /// <summary>Mensaje que pide una decisión: devuelve el índice de la opción elegida.</summary>
    int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones);

    /// <summary>
    /// Aviso común de errores: cada error con su mensaje, el registro afectado, la causa, «Qué hacer» y, si lo tiene, su detalle
    /// técnico copiable. <paramref name="explicacion"/> va delante, para lo que tienen en común. Sin opciones, un «Entendido».
    /// Devuelve el índice de la opción elegida.
    /// </summary>
    int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones)
    {
        var (mensaje, detalles) = AvisoErrores.ComoTexto(errores, explicacion);
        return Preguntar(titulo, mensaje, detalles, AvisoErrores.Opciones(opciones));
    }
}

/// <summary>Piezas del aviso común de errores que no dependen de la ventana: textos, opciones por defecto y el texto copiable.</summary>
public static class AvisoErrores
{
    /// <summary>La opción de un aviso que solo informa.</summary>
    public static OpcionMensaje Entendido { get; } = new("Entendido", "Cierra el aviso", Principal: true, Cancelar: true);

    /// <summary>Las opciones dadas o, si no hay, «Entendido».</summary>
    public static OpcionMensaje[] Opciones(OpcionMensaje[]? opciones) => opciones is { Length: > 0 } ? opciones : [Entendido];

    /// <summary>
    /// El aviso en texto: con un error y sin explicación, su mensaje y como detalles el registro, la causa y «Qué hacer»; con
    /// varios, la explicación (o «Revisa lo siguiente:») y un detalle por error con todo su texto.
    /// </summary>
    public static (string Mensaje, IReadOnlyList<string>? Detalles) ComoTexto(IReadOnlyList<Error> errores, string? explicacion = null)
    {
        if (errores.Count == 1 && explicacion is null)
        {
            var e = errores[0];
            var partes = Partes(e).Select(p => p.Etiqueta + " " + p.Texto).ToList();
            return (e.Mensaje, partes.Count > 0 ? partes : null);
        }
        var mensaje = explicacion ?? (errores.Count == 0 ? "No se ha podido hacer." : "Revisa lo siguiente:");
        return (mensaje, errores.Count == 0 ? null : errores.Select(e => e.TextoOperador()).ToList());
    }

    /// <summary>Registro afectado, causa y qué hacer, con su etiqueta, en el orden en que se enseñan.</summary>
    public static IEnumerable<(string Etiqueta, string Texto)> Partes(Error e)
    {
        if (!string.IsNullOrWhiteSpace(e.RegistroAfectado)) yield return ("Afecta a:", e.RegistroAfectado!);
        if (!string.IsNullOrWhiteSpace(e.Causa)) yield return ("Causa:", e.Causa!);
        if (!string.IsNullOrWhiteSpace(e.AccionCorrectora)) yield return ("Qué hacer:", e.AccionCorrectora!);
    }

    /// <summary>Todo el aviso para el portapapeles: título, explicación y cada error con sus partes y su detalle técnico.</summary>
    public static string TextoCopiable(string titulo, IReadOnlyList<Error> errores, string? explicacion = null)
    {
        var lineas = new List<string> { titulo };
        if (explicacion is not null) lineas.Add(explicacion);
        foreach (var e in errores)
        {
            lineas.Add("");
            lineas.Add(e.Mensaje);
            lineas.AddRange(Partes(e).Select(p => p.Etiqueta + " " + p.Texto));
            if (!string.IsNullOrWhiteSpace(e.DetalleTecnico)) lineas.Add("Detalle técnico: " + e.DetalleTecnico);
            lineas.Add("Código: " + e.Codigo);
        }
        return string.Join(Environment.NewLine, lineas);
    }

    /// <summary>
    /// Cuerpo del aviso en WPF: un bloque por error con su mensaje, «Afecta a», «Causa», «Qué hacer» y un desplegable «Detalle
    /// técnico» con «Copiar el detalle». Lo usa <see cref="ServicioMensajes.MostrarErrores"/>.
    /// </summary>
    internal static StackPanel Cuerpo(FrameworkElement recursos, IReadOnlyList<Error> errores, string? explicacion)
    {
        var cuerpo = new StackPanel();
        if (explicacion is not null)
            cuerpo.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 0, 0, 4) });
        var varios = errores.Count > 1 || explicacion is not null;
        for (var i = 0; i < errores.Count; i++)
        {
            var e = errores[i];
            var bloque = new StackPanel { Margin = new Thickness(0, i == 0 && explicacion is null ? 0 : 10, 0, 0) };
            var titulo = new TextBlock { Text = e.Mensaje, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            if (varios) titulo.FontWeight = FontWeights.SemiBold;
            bloque.Children.Add(titulo);
            foreach (var (etiqueta, texto) in Partes(e))
            {
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 6, 0, 0) };
                t.Inlines.Add(new Run(etiqueta + " ") { FontWeight = FontWeights.SemiBold });
                t.Inlines.Add(new Run(texto));
                if (etiqueta == "Afecta a:") t.Foreground = (Brush)recursos.FindResource("Pincel.Texto2");
                bloque.Children.Add(t);
            }
            if (!string.IsNullOrWhiteSpace(e.DetalleTecnico)) bloque.Children.Add(Detalle(recursos, e.DetalleTecnico!));
            if (varios)
                cuerpo.Children.Add(new Border
                {
                    Child = bloque, Padding = new Thickness(12, 8, 12, 10), Margin = new Thickness(0, 8, 0, 0), CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1), BorderBrush = (Brush)recursos.FindResource("Pincel.Linea"), Background = (Brush)recursos.FindResource("Pincel.Fondo")
                });
            else cuerpo.Children.Add(bloque);
        }
        return cuerpo;
    }

    private static Expander Detalle(FrameworkElement recursos, string detalle)
    {
        var texto = new TextBox
        {
            Text = detalle, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 180, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"), ToolTip = "Se puede seleccionar y copiar",
        };
        var copiar = new Button
        {
            Content = "Copiar el detalle", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0),
            ToolTip = "Copia el detalle técnico al portapapeles, para enviarlo a quien te da soporte", Style = (Style)recursos.FindResource("Boton.Enlace"),
        };
        copiar.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(detalle);
                copiar.Content = "Copiado";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                copiar.Content = "No he podido copiar: otro programa tiene ocupado el portapapeles";
            }
        };
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(texto);
        panel.Children.Add(copiar);
        return new Expander
        {
            Header = "Detalle técnico", Margin = new Thickness(0, 8, 0, 0), Content = panel,
            ToolTip = "Información para quien te da soporte: qué ha respondido la base de datos o el programa",
        };
    }
}
