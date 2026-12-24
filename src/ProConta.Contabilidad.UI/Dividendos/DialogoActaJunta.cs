using System.Windows;
using System.Windows.Controls;
using ProConta.Contabilidad.Dividendos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Contabilidad.UI.Dividendos;

/// <summary>
/// Diálogo de «Generar el acta…» de la junta ordinaria (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria): fecha y hora de la
/// junta, fecha de formulación de las cuentas y las cuentas formuladas de las que salen las hojas y la huella (las de Documentos, u otro PDF).
/// </summary>
public static class DialogoActaJunta
{
    public static PeticionActaJunta? Pedir(Window? propietario, PropuestaActaJunta p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var d = new DialogoProConta { Title = "Acta de la junta general ordinaria", Owner = propietario, Width = 560, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"Acta de la junta que aprueba las cuentas anuales de {p.EjercicioCuentas}, la gestión del administrador y la aplicación del resultado grabada. " +
                   "Se guarda en Documentos como Acta, con la fecha de la junta, y entra en el libro de actas de ese año.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });

        var rejilla = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        TextBox Campo(int fila, string etiqueta, string valor, double ancho, int max, string ayuda)
        {
            rejilla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var e = new TextBlock { Text = etiqueta, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 6) };
            var t = new TextBox { Text = valor, Width = ancho, MaxLength = max, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), ToolTip = ayuda };
            Grid.SetRow(e, fila); Grid.SetRow(t, fila); Grid.SetColumn(t, 1);
            rejilla.Children.Add(e); rejilla.Children.Add(t);
            return t;
        }
        var fecha = Campo(0, "Fecha de la junta", Formatos.Fecha(p.Fecha), 100, 10,
            "Día de la junta (día/mes/año). Propone la fecha de la aplicación del resultado, que es la de la junta que la aprueba");
        var hora = Campo(1, "Hora", p.Hora, 60, 5, "Hora a la que se reúne la junta (hh:mm), por ejemplo 11:00; en el acta sale como «11,00 horas»");
        var formulacion = Campo(2, "Fecha de formulación", Formatos.Fecha(p.Formulacion), 100, 10,
            "Día en que el administrador formuló y firmó las cuentas anuales (día/mes/año), como mucho el 31/03 del año siguiente al cierre. Propone la fecha del PDF de las cuentas en Documentos");
        panel.Children.Add(rejilla);

        panel.Children.Add(new TextBlock { Text = "Cuentas formuladas", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
        var cuentas = p.Cuentas;
        var texto = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        void Pintar() => texto.Text = cuentas is null
            ? $"No hay PDF de las cuentas anuales de {p.EjercicioCuentas} en Documentos: el acta saldría sin el número de hojas ni la huella. " +
              "Genéralo en Fin de ejercicio › Cuentas anuales › «Generar PDF…», o elige aquí el PDF de las cuentas formuladas."
            : $"{cuentas.Titulo}{(cuentas.Hojas is int n ? $" · {n} {(n == 1 ? "hoja" : "hojas")}" : " · no he podido contar sus páginas")}\nHuella SHA-256: {cuentas.Huella}";
        Pintar();
        panel.Children.Add(texto);
        var elegir = new Button { Content = "Elegir otro PDF…", Style = (Style)d.FindResource("Boton"), HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Elige el PDF de las cuentas formuladas (por ejemplo, las que hizo la gestoría): el acta toma sus páginas y su huella. No se guarda en Documentos" };
        panel.Children.Add(elegir);
        var error = new TextBlock { Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
            Visibility = Visibility.Collapsed };
        panel.Children.Add(error);
        d.Content = panel;

        elegir.Click += async (_, _) =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = $"Cuentas anuales formuladas de {p.EjercicioCuentas}", Filter = "PDF (*.pdf)|*.pdf", CheckFileExists = true };
            if (dlg.ShowDialog(d) != true) return;
            var leidas = await p.LeerPdf(dlg.FileName);
            if (leidas is null)
            {
                error.Text = $"No he podido leer {System.IO.Path.GetFileName(dlg.FileName)}: puede que esté abierto en otro programa. Ciérralo y vuelve a elegirlo.";
                error.Visibility = Visibility.Visible;
                return;
            }
            cuentas = leidas;
            error.Visibility = Visibility.Collapsed;
            Pintar();
        };

        PeticionActaJunta? resultado = null;
        var aceptar = new Button { Content = "Generar el acta", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Genera el PDF del acta con estos datos, lo guarda en Documentos y lo abre" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin generar nada" };
        aceptar.Click += (_, _) =>
        {
            string? fallo = null;
            if (!Formatos.LeerFecha(fecha.Text, out var f, p.EjercicioCuentas + 1)) fallo = "Escribe la fecha de la junta como día/mes/año, por ejemplo 30/06/" + (p.EjercicioCuentas + 1) + ".";
            else if (!ActaDividendos.HoraValida(hora.Text)) fallo = "Escribe la hora como hh:mm, por ejemplo 11:00.";
            else if (!Formatos.LeerFecha(formulacion.Text, out var fo, p.EjercicioCuentas + 1)) fallo = "Escribe la fecha de formulación como día/mes/año, por ejemplo 31/03/" + (p.EjercicioCuentas + 1) + ".";
            else { resultado = new PeticionActaJunta(f, hora.Text.Trim(), fo, cuentas); d.DialogResult = true; return; }
            error.Text = fallo;
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { fecha.Focus(); fecha.SelectAll(); };
        return d.ShowDialog() == true ? resultado : null;
    }
}
