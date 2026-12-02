using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Contabilidad.Plantillas;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Contabilidad.UI.Plantillas;

/// <summary>Diálogos de Parámetros y tablas › Plantillas de asiento: «Nueva plantilla…» / «Duplicar…» y «Copiar de un asiento real…».</summary>
public sealed class DialogosPlantillas(Func<Window?> propietario) : IDialogosPlantillas
{
    private sealed record Opcion<T>(T Valor, string Texto, string Ayuda)
    {
        public override string ToString() => Texto;
    }

    private static readonly Opcion<OrigenPlantilla>[] _origenes =
    [
        new(OrigenPlantilla.Apunte, "Apunte", "Parte del apunte elegido en el Mayor"),
        new(OrigenPlantilla.Asiento, "Asiento", "Parte del asiento entero del apunte elegido (anular, rehacer)"),
        new(OrigenPlantilla.Subcuenta, "Subcuenta", "Parte de una subcuenta con su saldo"),
    ];

    public DatosNuevaPlantilla? PedirNueva(string titulo, string textoAceptar, DatosNuevaPlantilla propuesta, IReadOnlyList<PlantillaAsiento> bases, Func<string, string?> errorNombre)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 520, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        TextBlock Etiqueta(string t) => new() { Text = t, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 3) };

        panel.Children.Add(Etiqueta("Nombre"));
        var nombre = new TextBox { Text = propuesta.Nombre, MaxLength = 100, ToolTip = "Cómo aparece en las listas del asiento manual o del asistente de corrección (p. ej. Pago con la tarjeta de la empresa)" };
        if (d.TryFindResource("Campo") is Style campo) nombre.Style = campo;
        panel.Children.Add(nombre);

        var fila = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        fila.ColumnDefinitions.Add(new ColumnDefinition());
        fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        fila.ColumnDefinitions.Add(new ColumnDefinition());
        var colClase = new StackPanel();
        colClase.Children.Add(Etiqueta("Clase"));
        var clase = new ComboBox
        {
            ItemsSource = new[]
            {
                new Opcion<ClasePlantilla>(ClasePlantilla.Guia, "Guía (asiento manual)", "Se elige en el asiento manual: propone un asiento con los datos que pide"),
                new Opcion<ClasePlantilla>(ClasePlantilla.Correccion, "Corrección (Mayor)", "Se elige en el asistente de corrección del Mayor: parte de un asiento, un apunte o una subcuenta"),
            },
            ToolTip = "Guía: para el asiento manual, sin origen. Corrección: para el asistente de corrección del Mayor",
        };
        colClase.Children.Add(clase);
        var colOrigen = new StackPanel();
        colOrigen.Children.Add(Etiqueta("Origen"));
        var origen = new ComboBox { ItemsSource = _origenes, ToolTip = "Lo que hay que seleccionar en el Mayor para que se ofrezca (una guía no tiene)" };
        colOrigen.Children.Add(origen);
        Grid.SetColumn(colOrigen, 2);
        fila.Children.Add(colClase);
        fila.Children.Add(colOrigen);
        panel.Children.Add(fila);

        panel.Children.Add(Etiqueta("Partir de"));
        var opcionesBase = new List<Opcion<int?>> { new(null, "En blanco", "Una línea al Debe y otra al Haber vacías") };
        opcionesBase.AddRange(bases.Select(b => new Opcion<int?>(b.IdPlantilla, $"Copia de «{b.Nombre}»", b.Descripcion ?? "")));
        var base_ = new ComboBox { ItemsSource = opcionesBase, ToolTip = "La copia se lleva la descripción, los datos, las líneas y el ejemplo; la editas después" };
        panel.Children.Add(base_);
        panel.Children.Add(new TextBlock { Text = "La copia se lleva la descripción, los datos, las líneas y el ejemplo; la editas después. No se guarda hasta que pulses Guardar.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Foreground = Brushes.DimGray });
        var aviso = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(aviso);

        void PonerOrigen()
        {
            var esGuia = clase.SelectedItem is Opcion<ClasePlantilla> { Valor: ClasePlantilla.Guia };
            origen.IsEnabled = !esGuia;
            if (esGuia) origen.SelectedIndex = -1;
            else if (origen.SelectedIndex < 0) origen.SelectedIndex = 0;
        }
        clase.SelectionChanged += (_, _) => PonerOrigen();
        base_.SelectionChanged += (_, _) =>
        {
            if (base_.SelectedItem is not Opcion<int?> { Valor: int id } || bases.FirstOrDefault(b => b.IdPlantilla == id) is not { } b) return;
            clase.SelectedIndex = b.Clase == ClasePlantilla.Correccion ? 1 : 0;
            if (b.Clase == ClasePlantilla.Correccion) origen.SelectedItem = _origenes.FirstOrDefault(o => o.Valor == b.Origen) ?? _origenes[0];
        };
        clase.SelectedIndex = propuesta.Clase == ClasePlantilla.Correccion ? 1 : 0;
        origen.SelectedItem = _origenes.FirstOrDefault(o => o.Valor == propuesta.Origen);
        PonerOrigen();
        base_.SelectedItem = opcionesBase.FirstOrDefault(o => o.Valor == propuesta.IdBase) ?? opcionesBase[0];
        d.Content = panel;

        DatosNuevaPlantilla? resultado = null;
        var aceptar = new Button { Content = textoAceptar, Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Crea la plantilla sin guardar, para que la completes" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No crea nada" };
        aceptar.Click += (_, _) =>
        {
            if (errorNombre(nombre.Text) is { } error) { aviso.Text = error; nombre.Focus(); return; }
            var c = (clase.SelectedItem as Opcion<ClasePlantilla>)?.Valor ?? ClasePlantilla.Guia;
            var o = c == ClasePlantilla.Guia ? OrigenPlantilla.Ninguno : (origen.SelectedItem as Opcion<OrigenPlantilla>)?.Valor ?? OrigenPlantilla.Apunte;
            resultado = new DatosNuevaPlantilla(nombre.Text.Trim(), c, o, (base_.SelectedItem as Opcion<int?>)?.Valor);
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { nombre.Focus(); nombre.SelectAll(); };
        return d.ShowDialog() == true ? resultado : null;
    }

    public async Task<int?> ElegirAsientoAsync(Func<string, Task<IReadOnlyList<AsientoParaEjemplo>>> buscar)
    {
        var inicial = await buscar("");
        var d = new DialogoProConta { Title = "Copiar de un asiento real", Owner = propietario(), Width = 640, Height = 480, Redimensionable = true };
        var panel = new DockPanel();
        var texto = new TextBlock
        {
            Text = "Elige un asiento del ejercicio de trabajo: se copia como ejemplo (fecha, descripción, apuntes y nombre de sus cuentas) y lo puedes retocar. No cambia la contabilidad.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        };
        DockPanel.SetDock(texto, Dock.Top);
        panel.Children.Add(texto);
        var busca = new TextBox { ToolTip = "Busca por número de asiento o por texto de la descripción", Margin = new Thickness(0, 0, 0, 8) };
        if (d.TryFindResource("Campo") is Style campo) busca.Style = campo;
        DockPanel.SetDock(busca, Dock.Top);
        panel.Children.Add(busca);
        var lista = new ListBox { ItemsSource = Filas(inicial), ToolTip = "Doble clic o Intro para copiarlo" };
        panel.Children.Add(lista);
        d.Content = panel;

        var temporizador = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        temporizador.Tick += async (_, _) =>
        {
            temporizador.Stop();
            lista.ItemsSource = Filas(await buscar(busca.Text));
            if (lista.Items.Count > 0) lista.SelectedIndex = 0;
        };
        busca.TextChanged += (_, _) => { temporizador.Stop(); temporizador.Start(); };
        if (lista.Items.Count > 0) lista.SelectedIndex = 0;

        var aceptar = new Button { Content = "Copiar como ejemplo", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Copia el asiento elegido en el ejemplo de la plantilla" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No copia nada" };
        aceptar.Click += (_, _) => { if (lista.SelectedItem is not null) d.DialogResult = true; };
        cancelar.Click += (_, _) => d.DialogResult = false;
        lista.MouseDoubleClick += (_, _) => { if (lista.SelectedItem is not null) d.DialogResult = true; };
        lista.KeyDown += (_, e) => { if (e.Key == Key.Enter && lista.SelectedItem is not null) d.DialogResult = true; };
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => busca.Focus();
        var ok = d.ShowDialog() == true;
        temporizador.Stop();
        return ok && lista.SelectedItem is Opcion<int> elegido ? elegido.Valor : null;

        static List<Opcion<int>> Filas(IReadOnlyList<AsientoParaEjemplo> asientos) =>
            asientos.Select(a => new Opcion<int>(a.IdAsiento, $"Nº {a.IdAsiento} · {Formatos.Fecha(a.Fecha)} · {a.Descripcion} · {Formatos.Plural(a.Apuntes, "apunte", "apuntes")}", a.Descripcion)).ToList();
    }
}
