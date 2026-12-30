using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.Contabilidad.Mayor;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>
/// Diálogo de Informes › Mayor en Excel… (informes/informe-gestoria/mayor-en-excel): las fechas del ejercicio de trabajo, por defecto del 1 de enero al
/// último día del último trimestre terminado. Valida antes de cerrar y dice qué corregir. Recuerda lo último elegido mientras el programa está abierto.
/// </summary>
public static class DialogoMayorExcel
{
    private static ParametrosMayorCompleto? _ultimo;

    public static ParametrosMayorCompleto? Pedir(Window? propietario, int ejercicio, string razonSocial, DateTime hoy)
    {
        var previo = _ultimo is { } u && u.Desde.Year == ejercicio ? u : ParametrosMayorCompleto.PorDefecto(ejercicio, hoy);
        var d = new DialogoProConta { Title = "Mayor en Excel", Owner = propietario, Width = 520, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"{razonSocial} · ejercicio {ejercicio}. Libro Excel para la gestoría con el mayor de todas las subcuentas: portada con controles, " +
                   "sumas y saldos, una sección plegable por subcuenta y una tabla de apuntes con filtros. Sin el asiento de cierre; la apertura y lo anterior " +
                   "a «Desde» van como saldo anterior. Se guarda en la carpeta de documentos de la empresa (Gestoria del año), vinculado al ejercicio, y se abre.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });

        var fechas = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        DatePicker Fecha(string etiqueta, DateTime valor, string ayuda)
        {
            var bloque = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            bloque.Children.Add(new TextBlock { Text = etiqueta, Margin = new Thickness(0, 0, 0, 3) });
            var dp = new DatePicker { SelectedDate = valor, Width = 140, ToolTip = ayuda,
                DisplayDateStart = new DateTime(ejercicio, 1, 1), DisplayDateEnd = new DateTime(ejercicio, 12, 31) };
            bloque.Children.Add(dp);
            fechas.Children.Add(bloque);
            return dp;
        }
        var desde = Fecha("Desde", previo.Desde, $"Primer día de los movimientos (fecha contable). La apertura y lo anterior a esta fecha forman el saldo anterior de cada subcuenta");
        var hasta = Fecha("Hasta", previo.Hasta, "Último día que entra, incluido. Por defecto, el último día del último trimestre terminado");
        panel.Children.Add(fechas);

        var aviso = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(aviso);
        d.Content = panel;

        ParametrosMayorCompleto Leer() => new(desde.SelectedDate ?? DateTime.MinValue, hasta.SelectedDate ?? DateTime.MinValue);

        var generar = new Button { Content = "Generar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Calcula el mayor, lo guarda en la carpeta de documentos de la empresa y lo abre en Excel" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin generar nada" };
        generar.Click += (_, _) =>
        {
            if (desde.SelectedDate is null || hasta.SelectedDate is null) { aviso.Text = "Falta " + (desde.SelectedDate is null ? "la fecha «Desde»." : "la fecha «Hasta»."); return; }
            if (Leer().Error(ejercicio) is { } error) { aviso.Text = error; return; }
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, generar } };
        if (d.ShowDialog() != true) return null;
        _ultimo = Leer();
        return _ultimo;
    }
}
