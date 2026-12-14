using System.IO;
using System.Windows;
using System.Windows.Controls;
using ProConta.Contabilidad.Legalizacion;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Legalizacion;

/// <summary>
/// «Añadir acta…» de la pantalla de legalización (contabilidad/procesos/libro-de-actas 2026-12-13 19:30): elegir el PDF firmado de un acta y
/// pedir la fecha de la junta y el título, que deciden en qué libro de actas entra.
/// </summary>
public static class DialogoActa
{
    /// <summary>El PDF del acta; null si se cancela.</summary>
    public static string? ElegirPdf(Window? propietario)
    {
        var d = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Acta firmada para el libro de actas", Filter = "PDF (*.pdf)|*.pdf", CheckFileExists = true,
        };
        return d.ShowDialog(propietario) == true ? d.FileName : null;
    }

    /// <summary>La fecha de la junta y el título del acta; null si se cancela.</summary>
    public static (DateTime Fecha, string Titulo)? Pedir(Window? propietario, string rutaPdf, int ejercicio)
    {
        var d = new DialogoProConta { Title = "Añadir acta", Owner = propietario, Width = 520, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"Se guardará una copia de «{Path.GetFileName(rutaPdf)}» en Datos maestros › Documentos como Acta firmada; el fichero original no se mueve. " +
                   "La fecha de la junta decide en qué libro de actas entra.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });
        panel.Children.Add(new TextBlock { Text = "Fecha de la junta", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        var fecha = new DatePicker
        {
            Width = 140, HorizontalAlignment = HorizontalAlignment.Left, DisplayDate = new DateTime(ejercicio, 6, 30),
            ToolTip = "Día en que se celebró la junta, como dice el acta (no la fecha de las cuentas que aprueba)",
        };
        panel.Children.Add(fecha);
        panel.Children.Add(new TextBlock { Text = "Título", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
        var titulo = new TextBox
        {
            MaxLength = 200, Text = Path.GetFileNameWithoutExtension(rutaPdf),
            ToolTip = "Cómo se verá el acta en el índice del libro, por ejemplo «Junta ordinaria: cuentas anuales 2025»",
        };
        panel.Children.Add(titulo);
        var error = new TextBlock { Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(error);
        d.Content = panel;
        var aceptar = new Button { Content = "Añadir", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Guarda el acta en Documentos y la incluye en el libro de actas de su ejercicio" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin añadir nada" };
        fecha.SelectedDateChanged += (_, _) =>
        {
            if (fecha.SelectedDate is { } f && (titulo.Text.Trim().Length == 0 || titulo.Text == Path.GetFileNameWithoutExtension(rutaPdf)))
                titulo.Text = LibroActasReglas.TituloPropuesto(f);
        };
        aceptar.Click += (_, _) =>
        {
            if (fecha.SelectedDate is null) { error.Text = "Falta la fecha de la junta: elígela en el calendario."; fecha.Focus(); return; }
            if (titulo.Text.Trim().Length == 0) { error.Text = "Falta el título del acta."; titulo.Focus(); return; }
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => fecha.Focus();
        return d.ShowDialog() == true ? (fecha.SelectedDate!.Value.Date, titulo.Text.Trim()) : null;
    }
}
