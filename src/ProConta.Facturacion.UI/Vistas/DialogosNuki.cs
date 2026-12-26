using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.Facturacion.Ventas;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Diálogos de la pestaña «Cerraduras» (integraciones/nuki/gestion-cerraduras): código nuevo sin reserva y cambiar las fechas de un código.</summary>
public sealed partial class DialogosFacturacion
{
    private static readonly string[] FormatosFechaHora = ["d/M/yyyy H:mm", "d/M/yyyy HH:mm", "d/M/yy H:mm", "d/M/yyyy", "d/M/yy"];

    private static bool LeerFechaHora(string? texto, out DateTime fecha) =>
        DateTime.TryParseExact((texto ?? "").Trim(), FormatosFechaHora, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha);

    private static TextBlock Etiqueta(Window d, string texto, double arriba = 10) =>
        new() { Text = texto, Style = (Style)d.FindResource("Etiqueta.Campo"), Margin = new Thickness(0, arriba, 0, 0) };

    public CodigoLibreNuki? PedirCodigoNuki(IReadOnlyList<(string Id, string Nombre)> cerraduras, string codigo, Func<IReadOnlyList<string>, string> otroAlAzar,
        Func<CodigoLibreNuki, IReadOnlyList<ProConta.Nucleo.Resultados.Error>> validar, DateTime hoy)
    {
        var d = new DialogoProConta { Title = "Código nuevo sin reserva", Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 440 };
        panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4),
            Text = "Un código del teclado que no es de ninguna reserva (limpieza, mantenimiento, propietario…). Se crea en Nuki al pulsar «Crear en Nuki»; las horas son de Madrid." });

        panel.Children.Add(Etiqueta(d, "Cerradura"));
        var opciones = cerraduras.Select(c => c.Nombre).ToList();
        if (cerraduras.Count > 1) opciones.Add(cerraduras.Count == 2 ? "Las dos" : "Todas");
        var cerradura = new ComboBox { ItemsSource = opciones, SelectedIndex = 0, Width = 220, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "En qué cerradura se crea; con «Las dos», el mismo código en cada una" };
        panel.Children.Add(cerradura);

        panel.Children.Add(Etiqueta(d, $"Nombre en Nuki (hasta {ServicioNuki.LongitudNombre} caracteres)"));
        var nombre = new TextBox { Text = "Limpieza", MaxLength = ServicioNuki.LongitudNombre, Width = 220, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Para quién es: es lo que sale en la aplicación de Nuki y en el registro de accesos" };
        panel.Children.Add(nombre);

        var fechas = new Grid { Margin = new Thickness(0, 0, 0, 0) };
        fechas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fechas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var colDesde = new StackPanel();
        colDesde.Children.Add(Etiqueta(d, "Válido desde"));
        var desde = new TextBox { Text = Formatos.Fecha(hoy.AddDays(1)), Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Primer día en que vale (día/mes/año), desde las 00:00" };
        colDesde.Children.Add(desde);
        var colHasta = new StackPanel();
        colHasta.Children.Add(Etiqueta(d, "Hasta (vacío, sin fin)"));
        var hasta = new TextBox { Text = "", Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Último día en que vale (día/mes/año), hasta las 23:59; vacío, vale sin fin" };
        colHasta.Children.Add(hasta);
        Grid.SetColumn(colHasta, 1);
        fechas.Children.Add(colDesde);
        fechas.Children.Add(colHasta);
        panel.Children.Add(fechas);

        var dh = new Grid();
        dh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dh.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var colDias = new StackPanel();
        colDias.Children.Add(Etiqueta(d, "Días"));
        var dias = new ComboBox { ItemsSource = new[] { "Todos", "Lunes a viernes" }, SelectedIndex = 0, Width = 150, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Qué días de la semana abre" };
        colDias.Children.Add(dias);
        var colHoras = new StackPanel();
        colHoras.Children.Add(Etiqueta(d, "Horas (vacío, todo el día)"));
        var horas = new TextBox { Text = "", Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "De qué hora a qué hora abre, como 10:00–14:00; vacío, a cualquier hora" };
        colHoras.Children.Add(horas);
        Grid.SetColumn(colHoras, 1);
        dh.Children.Add(colDias);
        dh.Children.Add(colHoras);
        panel.Children.Add(dh);

        panel.Children.Add(Etiqueta(d, "Código"));
        var filaCodigo = new StackPanel { Orientation = Orientation.Horizontal };
        var cod = new TextBox { Text = codigo, MaxLength = 6, Width = 90, FontFamily = new FontFamily("Consolas"), Style = (Style)d.FindResource("Campo"),
            ToolTip = "Al azar: 6 cifras del 1 al 9, sin empezar por 12 y distinto de los demás de la cerradura. Puedes cambiarlo" };
        filaCodigo.Children.Add(cod);
        IReadOnlyList<string> Elegidas() => cerradura.SelectedIndex >= 0 && cerradura.SelectedIndex < cerraduras.Count ? [cerraduras[cerradura.SelectedIndex].Id] : cerraduras.Select(c => c.Id).ToList();
        var otro = new Button { Content = "Otro al azar", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Elige otro código al azar que no tengan las cerraduras elegidas" };
        otro.Click += (_, _) => cod.Text = otroAlAzar(Elegidas());
        filaCodigo.Children.Add(otro);
        panel.Children.Add(filaCodigo);

        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;

        CodigoLibreNuki? leido = null;
        var aceptar = new Button { Content = "Crear en Nuki", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Crea el código en la cerradura o cerraduras elegidas" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin crear nada" };
        aceptar.Click += (_, _) =>
        {
            var problemas = new List<string>();
            if (!LeerFechaHora(desde.Text, out var de)) problemas.Add("Escribe «Válido desde» como día/mes/año, por ejemplo 27/12/2026.");
            DateTime? ha = null;
            if (!string.IsNullOrWhiteSpace(hasta.Text))
            {
                if (LeerFechaHora(hasta.Text, out var h)) ha = h;
                else problemas.Add("Escribe «Hasta» como día/mes/año, o déjalo vacío para que valga sin fin.");
            }
            if (!ServicioCerradurasNuki.LeerHoras(horas.Text, out var hd, out var hh)) problemas.Add("Escribe las horas como 10:00–14:00 (la segunda, después de la primera), o déjalas vacías.");
            if (problemas.Count == 0)
            {
                var c = new CodigoLibreNuki(Elegidas(), nombre.Text.Trim(), de.Date, ha?.Date, dias.SelectedIndex == 1 ? ServicioCerradurasNuki.LunesAViernes : ClienteNukiHttp.TodosLosDias,
                    hd, hh, cod.Text.Trim());
                var errores = validar(c);
                if (errores.Count == 0) { leido = c; d.DialogResult = true; return; }
                problemas.AddRange(errores.Select(e => string.Join(" ", new[] { e.Mensaje, e.AccionCorrectora }.Where(t => !string.IsNullOrWhiteSpace(t)))));
            }
            error.Text = string.Join("\n", problemas);
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { nombre.Focus(); nombre.SelectAll(); };
        return d.ShowDialog() == true ? leido : null;
    }

    public (DateTime Desde, DateTime? Hasta)? PedirFechasCodigoNuki(string titulo, string explicacion, DateTime desde, DateTime? hasta, bool permiteSinFin)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 440 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        static string Texto(DateTime f) => f.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        panel.Children.Add(Etiqueta(d, "Válido desde"));
        var cajaDesde = new TextBox { Text = Texto(desde), Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Día y hora desde los que abre (día/mes/año hora:minutos), hora de Madrid" };
        panel.Children.Add(cajaDesde);
        panel.Children.Add(Etiqueta(d, permiteSinFin ? "Hasta (vacío, sin fin)" : "Hasta"));
        var cajaHasta = new TextBox { Text = hasta is DateTime h ? Texto(h) : "", Width = 140, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = permiteSinFin ? "Día y hora hasta los que abre; vacío, sin fin" : "Día y hora hasta los que abre (día/mes/año hora:minutos)" };
        panel.Children.Add(cajaHasta);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        DateTime de = desde;
        DateTime? ha = hasta;
        var aceptar = new Button { Content = "Cambiar en Nuki", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Cambia las fechas del código en la cerradura" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            string? problema = null;
            if (!LeerFechaHora(cajaDesde.Text, out de)) problema = "Escribe «Válido desde» como día/mes/año hora:minutos, por ejemplo 15/03/2027 15:00.";
            else if (string.IsNullOrWhiteSpace(cajaHasta.Text))
            {
                if (permiteSinFin) ha = null;
                else problema = "Escribe «Hasta»: el código de una reserva necesita un final.";
            }
            else if (!LeerFechaHora(cajaHasta.Text, out var x)) problema = "Escribe «Hasta» como día/mes/año hora:minutos, por ejemplo 16/03/2027 12:00.";
            else if (x <= de) problema = "«Hasta» tiene que ser después de «Válido desde».";
            else ha = x;
            if (problema is null) { d.DialogResult = true; return; }
            error.Text = problema;
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { cajaDesde.Focus(); cajaDesde.SelectAll(); };
        return d.ShowDialog() == true ? (de, ha) : null;
    }
}
