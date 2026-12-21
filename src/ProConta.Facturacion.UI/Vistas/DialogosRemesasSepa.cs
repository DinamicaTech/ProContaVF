using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ProConta.Facturacion.RemesasSepa;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Diálogos de los recibos devueltos de las remesas SEPA: fecha y motivo de la devolución, elegir recibos y abrir el fichero del banco.</summary>
public sealed partial class DialogosFacturacion
{
    public (DateTime Fecha, string Motivo)? PedirDevolucion(string titulo, string explicacion, IReadOnlyList<string> recibos, DateTime hoy)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 560 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(new TextBlock { Text = string.Join(Environment.NewLine, recibos.Take(12)) + (recibos.Count > 12 ? $"{Environment.NewLine}… y {recibos.Count - 12} más" : ""),
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var fila = new WrapPanel();
        var pFecha = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        pFecha.Children.Add(new TextBlock { Text = "Fecha de la devolución", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var fecha = new TextBox { Text = VistaModelos.Texto.Fecha(hoy), Width = 110, Style = (Style)d.FindResource("Campo"), ToolTip = "Día en que el banco devolvió el recibo (día/mes/año)" };
        pFecha.Children.Add(fecha);
        fila.Children.Add(pFecha);
        var pMotivo = new StackPanel();
        pMotivo.Children.Add(new TextBlock { Text = "Motivo", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var motivo = new ComboBox { Width = 400, ItemsSource = MotivosDevolucionSepa.Todos, DisplayMemberPath = nameof(MotivoDevolucionSepa.TextoCompleto), SelectedIndex = 0,
            ToolTip = "Código de motivo que da el banco (ISO 20022): decide si conviene reintentar" };
        AutomationPropertiesNombre(motivo, "Motivo de la devolución");
        pMotivo.Children.Add(motivo);
        fila.Children.Add(pMotivo);
        panel.Children.Add(fila);
        var consejo = new Nota { Tipo = TipoNota.Info, Margin = new Thickness(0, 10, 0, 0) };
        var textoConsejo = new TextBlock { TextWrapping = TextWrapping.Wrap };
        consejo.Content = textoConsejo;
        void Consejo() => textoConsejo.Text = (motivo.SelectedItem as MotivoDevolucionSepa)?.Consejo ?? "";
        motivo.SelectionChanged += (_, _) => Consejo();
        Consejo();
        panel.Children.Add(consejo);
        panel.Children.Add(new TextBlock { Text = "No se hace ningún asiento: lo hace la línea N43 de la devolución al conciliarla («Conciliar facturas devueltas…»), y entonces este recibo saldrá ya elegido.",
            TextWrapping = TextWrapping.Wrap, Style = (Style)d.FindResource("Texto.Apagado"), Margin = new Thickness(0, 10, 0, 0) });
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        DateTime? leida = null;
        var aceptar = new Button { Content = "Marcar como devuelto", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Marca los recibos como devueltos; después decides si se reintentan o se cobran por otra vía" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (VistaModelos.Texto.LeerFecha(fecha.Text, out leida) && leida is DateTime x && x.Date <= hoy.Date && motivo.SelectedItem is MotivoDevolucionSepa) { d.DialogResult = true; return; }
            error.Text = "Escribe la fecha de la devolución como día/mes/año (por ejemplo 1/3/2027) (no posterior a hoy) y elige el motivo.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { fecha.Focus(); fecha.SelectAll(); };
        return d.ShowDialog() == true ? (leida!.Value, ((MotivoDevolucionSepa)motivo.SelectedItem).Codigo) : null;
    }

    public IReadOnlyList<int>? ElegirRecibosDevueltos(IReadOnlyList<ReciboParaDevolver> recibos)
    {
        var d = new DialogoProConta { Title = "Marcar una devolución", Owner = Propietario, Width = 900, Height = 560 };
        var raiz = new DockPanel();
        var cabecera = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        cabecera.Children.Add(new TextBlock { Text = "Elige el recibo o los recibos que te ha devuelto el banco (por correo, por teléfono o en su web). Salen los recibos pendientes del cargo o cobrados de las remesas emitidas. Clic, Ctrl y Mayús para elegir varios.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var buscar = new TextBox { Width = 280, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"), ToolTip = "Filtra por factura, cliente, remesa o importe" };
        AutomationPropertiesNombre(buscar, "Buscar recibos");
        cabecera.Children.Add(buscar);
        DockPanel.SetDock(cabecera, Dock.Top);
        raiz.Children.Add(cabecera);
        var resumen = new TextBlock { Margin = new Thickness(0, 8, 0, 0), FontWeight = FontWeights.SemiBold };
        DockPanel.SetDock(resumen, Dock.Bottom);
        raiz.Children.Add(resumen);
        var tabla = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Extended, SelectionUnit = DataGridSelectionUnit.FullRow,
            CanUserAddRows = false, HeadersVisibility = DataGridHeadersVisibility.Column };
        AutomationPropertiesNombre(tabla, "Recibos de las remesas");
        tabla.Columns.Add(new DataGridTextColumn { Header = "Remesa", Binding = new Binding(nameof(ReciboParaDevolver.Remesa)), Width = 110 });
        tabla.Columns.Add(new DataGridTextColumn { Header = "Cargo", Binding = new Binding(nameof(ReciboParaDevolver.FechaCargo)) { StringFormat = "dd/MM/yyyy" }, Width = 85 });
        tabla.Columns.Add(new DataGridTextColumn { Header = "Factura", Binding = new Binding(nameof(ReciboParaDevolver.Factura)), Width = 110 });
        tabla.Columns.Add(new DataGridTextColumn { Header = "Cliente", Binding = new Binding(nameof(ReciboParaDevolver.Cliente)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        tabla.Columns.Add(new DataGridTextColumn { Header = "Importe", Binding = new Binding(nameof(ReciboParaDevolver.Importe)) { StringFormat = "N2", ConverterCulture = Formatos.Cultura }, Width = 95,
            ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right) } } });
        tabla.Columns.Add(new DataGridTextColumn { Header = "Identificador", Binding = new Binding(nameof(ReciboParaDevolver.Identificador)), Width = 190 });
        raiz.Children.Add(tabla);
        void Filtrar()
        {
            var q = buscar.Text.Trim();
            tabla.ItemsSource = recibos.Where(r => q.Length == 0 || new[] { r.Remesa, r.Factura, r.Cliente, Formatos.Importe(r.Importe), r.Identificador }
                .Any(x => x.Contains(q, StringComparison.CurrentCultureIgnoreCase))).ToList();
        }
        var aceptar = new Button { Content = "Siguiente…", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, IsEnabled = false, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Pide la fecha y el motivo de la devolución" };
        tabla.SelectionChanged += (_, _) =>
        {
            var sel = tabla.SelectedItems.Cast<ReciboParaDevolver>().ToList();
            resumen.Text = sel.Count == 0 ? "" : $"{Formatos.Plural(sel.Count, "recibo", "recibos")} · {Formatos.Importe(sel.Sum(r => r.Importe))}";
            aceptar.IsEnabled = sel.Count > 0;
        };
        buscar.TextChanged += (_, _) => Filtrar();
        Filtrar();
        d.Content = raiz;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) => d.DialogResult = true;
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => buscar.Focus();
        return d.ShowDialog() == true ? tabla.SelectedItems.Cast<ReciboParaDevolver>().Select(r => r.IdRecibo).ToList() : null;
    }

    public string? PedirRutaAbrir(string titulo, string carpeta, string filtro)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = titulo, Filter = filtro, InitialDirectory = Directory.Exists(carpeta) ? carpeta : "", CheckFileExists = true };
        return d.ShowDialog(Propietario) == true ? d.FileName : null;
    }

    private static void AutomationPropertiesNombre(DependencyObject o, string nombre) => System.Windows.Automation.AutomationProperties.SetName(o, nombre);
}
