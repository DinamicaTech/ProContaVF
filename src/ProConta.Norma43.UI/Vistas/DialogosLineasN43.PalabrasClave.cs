using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.UI.Vistas;

public sealed partial class DialogosLineasN43
{
    /// <summary>
    /// «Corregir…» de Palabras clave bancarias (norma43/asignacion-cuentas/mantenimiento): texto a mano, banco, movimientos y cuenta, con el
    /// recuento en vivo de las líneas en que encajaría. Devuelve si se guardó; la pantalla pregunta después a qué líneas aplicarla.
    /// </summary>
    public bool CorregirPalabra(CorregirPalabraN43VM vm) => CrearCorregirPalabra(vm, Activa()).ShowDialog() == true;

    /// <summary>Construye el diálogo «Corregir la palabra clave» sin abrirlo (también para capturas fuera de pantalla).</summary>
    public static DialogoProConta CrearCorregirPalabra(CorregirPalabraN43VM vm, Window? propietario)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var d = new DialogoProConta { Title = vm.Titulo, Owner = propietario, Width = 640, DataContext = vm };
        Style S(string k) => (Style)d.FindResource(k);
        var apagado = (Brush)d.FindResource("Pincel.Apagado");
        var mono = (FontFamily)d.FindResource("Fuente.Mono");

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Escribe el trozo literal del concepto que identifica estos movimientos. Mientras escribes ves con cuántas líneas encajaría; "
                + "guardar no cambia ninguna línea: luego te pregunto a cuáles aplicarla.",
            Foreground = apagado, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Fila(string etiqueta, FrameworkElement control, string ayuda)
        {
            var n = g.RowDefinitions.Count;
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var e = new TextBlock { Text = etiqueta, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4), ToolTip = ayuda };
            Grid.SetRow(e, n);
            Grid.SetRow(control, n);
            Grid.SetColumn(control, 1);
            control.Margin = new Thickness(0, 4, 0, 4);
            control.ToolTip ??= ayuda;
            g.Children.Add(e);
            g.Children.Add(control);
        }
        TextBox Texto(string ruta, string nombre)
        {
            var t = new TextBox { Style = S("Campo"), FontFamily = mono, MaxLength = 50 };
            t.SetBinding(TextBox.TextProperty, new Binding(ruta) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            System.Windows.Automation.AutomationProperties.SetName(t, nombre);
            return t;
        }
        ComboBox Lista(string ruta, IEnumerable<string> opciones, string nombre)
        {
            var c = new ComboBox { ItemsSource = opciones, Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
            c.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(ruta) { Mode = BindingMode.TwoWay });
            System.Windows.Automation.AutomationProperties.SetName(c, nombre);
            return c;
        }

        var palabra = Texto(nameof(CorregirPalabraN43VM.Palabra), "Palabra clave");
        Fila("Palabra clave", palabra, "Trozo literal del concepto del banco; no distingue mayúsculas");
        Fila("Segunda palabra", Texto(nameof(CorregirPalabraN43VM.Palabra2), "Segunda palabra"),
            "Opcional: si la escribes, el concepto tiene que contener las dos");
        Fila("Banco", Lista(nameof(CorregirPalabraN43VM.Banco), vm.Bancos, "Banco"), "«Cualquiera» vale para los movimientos de todos los bancos");
        Fila("Movimientos", Lista(nameof(CorregirPalabraN43VM.Movimientos), vm.OpcionesMovimientos, "Movimientos"), "Si vale para cargos, para abonos o para los dos");
        var cuenta = new DockPanel();
        var elegir = new Button { Content = "Elegir cuenta…", Style = S("Boton.Pequeno"), Margin = new Thickness(10, 0, 0, 0), ToolTip = "Abre el buscador de subcuentas" };
        elegir.Click += (_, _) => vm.ElegirCuenta();
        DockPanel.SetDock(elegir, Dock.Right);
        cuenta.Children.Add(elegir);
        var textoCuenta = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        textoCuenta.SetBinding(TextBlock.TextProperty, nameof(CorregirPalabraN43VM.TextoCuenta));
        cuenta.Children.Add(textoCuenta);
        Fila("Cuenta", cuenta, "Subcuenta de destino que pondrá a las líneas en que encaje");
        panel.Children.Add(g);

        // Recuento en vivo
        var tarjeta = new Border { Style = S("Tarjeta"), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 10, 0, 0) };
        var recuento = new StackPanel();
        recuento.Children.Add(new TextBlock { Text = "Encajaría con", Style = S("Texto.Seccion") });
        var texto = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Text = "Leyendo las líneas…" };
        texto.SetBinding(TextBlock.TextProperty, new Binding(nameof(CorregirPalabraN43VM.Recuento)) { TargetNullValue = "Leyendo las líneas…" });
        recuento.Children.Add(texto);
        var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)d.FindResource("Pincel.Ambar"), Margin = new Thickness(0, 4, 0, 0) };
        aviso.SetBinding(TextBlock.TextProperty, nameof(CorregirPalabraN43VM.AvisoRecuento));
        aviso.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(CorregirPalabraN43VM.RecuentoAlto)) { Converter = new BooleanToVisibilityConverter() });
        recuento.Children.Add(aviso);
        var ver = new Button
        {
            Content = "Ver las líneas en que encajaría", Style = S("Boton.Enlace"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0),
            ToolTip = "Enseña esas líneas con su cuenta de ahora, sin cambiar nada",
        };
        ver.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(CorregirPalabraN43VM.PuedeVerEncajes)) { Converter = new BooleanToVisibilityConverter() });
        ver.Click += async (_, _) => await vm.VerEncajesAsync();
        recuento.Children.Add(ver);
        tarjeta.Child = recuento;
        panel.Children.Add(tarjeta);

        var error = new TextBlock { Foreground = (Brush)d.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        error.SetBinding(TextBlock.TextProperty, nameof(CorregirPalabraN43VM.Error));
        error.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(CorregirPalabraN43VM.HayError)) { Converter = new BooleanToVisibilityConverter() });
        panel.Children.Add(error);
        d.Content = panel;

        var guardar = new Button { Content = "Guardar", Style = S("Boton.Primario"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Guarda la palabra clave; después te pregunto a qué líneas aplicarla" };
        guardar.Click += async (_, _) =>
        {
            guardar.IsEnabled = false;
            try { if (await vm.GuardarAsync()) d.DialogResult = true; }
            finally { guardar.IsEnabled = true; }
        };
        d.BotonGuardar = guardar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin guardar" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { guardar, cancelar } };
        d.Loaded += (_, _) =>
        {
            palabra.Focus();
            palabra.SelectAll();
        };
        return d;
    }
}
