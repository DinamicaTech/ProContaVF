using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Datos.Persistencia;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.Vistas;

/// <summary>
/// Ventana «Buscar tercero» (terceros/pantallas 2026-12-15, maqueta Tareas v2): la búsqueda rápida con la que todas las pantallas eligen un
/// tercero. Una caja arriba que busca en todos sus datos y una línea por tercero con su nombre, NIF, roles y población. Se maneja entera con
/// el teclado: se escribe, ↑ y ↓ cambian de fila sin salir de la caja e Intro elige; también doble clic.
/// </summary>
public sealed class SelectorTerceros(IBuscadorTerceros buscador, Func<Window?> propietario) : ISelectorTerceros
{
    public TerceroEncontrado? Elegir(PeticionTercero peticion)
    {
        var dialogo = new DialogoProConta
        {
            Title = peticion.Titulo, Owner = propietario(), Width = 900, Height = 600, MinWidth = 520, MinHeight = 320,
            SizeToContent = SizeToContent.Manual, Redimensionable = true,
        };
        var apagado = (Brush)dialogo.FindResource("Pincel.Apagado");
        var mono = (FontFamily)dialogo.FindResource("Fuente.Mono");
        var busqueda = new TextBox
        {
            Text = peticion.Filtro.Texto ?? "",
            ToolTip = "Nombre, nombre comercial, NIF, teléfono, email o población; varias palabras afinan más. ↑ y ↓ cambian de fila, Intro elige",
        };
        AutomationProperties.SetName(busqueda, "Buscar por nombre, nombre comercial, NIF o teléfono");
        var estado = new TextBlock { Margin = new Thickness(0, 8, 0, 8), Foreground = apagado, TextWrapping = TextWrapping.Wrap, Text = "Leyendo los terceros…" };
        var lista = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(lista, "Terceros encontrados");
        ScrollViewer.SetHorizontalScrollBarVisibility(lista, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(lista, ScrollBarVisibility.Visible);
        lista.ItemTemplate = PlantillaCodigo.Crear(o => o is TerceroEncontrado t ? Fila(t, peticion.EsBaja(t), apagado, mono) : new Grid());

        var cuerpo = new DockPanel();
        void Arriba(UIElement e) { DockPanel.SetDock(e, Dock.Top); cuerpo.Children.Add(e); }
        if (peticion.Explicacion is { Length: > 0 } explicacion) Arriba(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        Arriba(busqueda);
        Arriba(estado);
        Arriba(Cabecera(apagado));
        cuerpo.Children.Add(lista);
        dialogo.Content = cuerpo;

        TerceroEncontrado? elegido = null;
        var buscando = true;
        var elegir = new Button { Content = "Elegir", IsEnabled = false, Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Elige el tercero seleccionado (también doble clic o Intro)" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar lo que había" };
        void Aceptar()
        {
            if (buscando || lista.SelectedItem is not TerceroEncontrado t) return;
            elegido = t;
            dialogo.DialogResult = true;
        }
        elegir.Click += (_, _) => Aceptar();
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        lista.SelectionChanged += (_, _) => elegir.IsEnabled = lista.SelectedItem is not null;
        lista.MouseDoubleClick += (_, e) =>
        {
            // Solo sobre una fila: el doble clic en la barra de desplazamiento no elige.
            if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(lista, d) is ListBoxItem) Aceptar();
        };
        lista.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Aceptar(); e.Handled = true; } };
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, elegir } };

        var version = 0;
        async Task BuscarAsync()
        {
            var v = ++version;
            buscando = true;
            try
            {
                var r = await SeleccionTerceros.BuscarAsync(buscador, peticion, busqueda.Text);
                if (v != version) return;
                lista.ItemsSource = r.Filas;
                if (r.Filas.Count > 0) { lista.SelectedIndex = 0; lista.ScrollIntoView(r.Filas[0]); }
                estado.Text = r.Estado;
                buscando = false;
            }
            catch (Exception ex)
            {
                if (v != version || !dialogo.IsVisible) return;
                estado.Text = "No he podido leer los terceros.";
                ServicioMensajes.MostrarErrores(dialogo, "No he podido leer los terceros", [ErrorDeExcepcion.Explicar(ex, "Terceros.Selector",
                    "La búsqueda de terceros no ha terminado.", "La base de datos no ha respondido.",
                    "Comprueba que la carpeta de la base de datos está conectada, cierra esta ventana y vuelve a abrirla.")]);
            }
        }
        busqueda.TextChanged += (_, _) => _ = BuscarAsync();
        busqueda.PreviewKeyDown += (_, e) =>
        {
            var salto = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => 10, Key.PageUp => -10, _ => 0 };
            if (salto != 0 && lista.Items.Count > 0)
            {
                lista.SelectedIndex = Math.Clamp(lista.SelectedIndex + salto, 0, lista.Items.Count - 1);
                lista.ScrollIntoView(lista.SelectedItem);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter) { Aceptar(); e.Handled = true; }
        };
        dialogo.Loaded += (_, _) =>
        {
            busqueda.Focus();
            busqueda.SelectAll();
            // Lo que se acaba de dar de alta en otra pantalla tiene que salir.
            buscador.Invalidar();
            _ = BuscarAsync();
        };
        return dialogo.ShowDialog() == true ? elegido : null;
    }

    private static Grid Columnas()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        return g;
    }

    private static Grid Cabecera(Brush apagado)
    {
        var g = Columnas();
        g.Margin = new Thickness(11, 0, 21, 4); // lo que añaden la fila y la barra de desplazamiento, siempre visible
        foreach (var (texto, i) in new[] { "Tercero", "NIF", "Roles", "Población" }.Select((t, i) => (t, i)))
        {
            var t = new TextBlock { Text = texto, Foreground = apagado, FontWeight = FontWeights.SemiBold };
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        return g;
    }

    private static Grid Fila(TerceroEncontrado t, bool baja, Brush apagado, FontFamily mono)
    {
        var g = Columnas();
        g.Margin = new Thickness(0, 2, 0, 2);
        g.Opacity = baja ? 0.55 : 1;
        var nombre = new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        nombre.Children.Add(new TextBlock { Text = t.Nombre + (baja ? " (baja)" : ""), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = t.Nombre });
        if (!string.IsNullOrWhiteSpace(t.NombreComercial) && !string.Equals(t.NombreComercial.Trim(), t.Nombre.Trim(), StringComparison.OrdinalIgnoreCase))
            nombre.Children.Add(new TextBlock { Text = t.NombreComercial.Trim(), Foreground = apagado, TextTrimming = TextTrimming.CharacterEllipsis });
        g.Children.Add(nombre);
        var roles = string.Join(", ", t.Roles.Where(r => r.Activo).Select(r => r.Nombre).Distinct());
        foreach (var (texto, i, letra) in new[] { (t.Nif ?? "", 1, mono), (roles, 2, null), (t.Poblacion ?? "", 3, (FontFamily?)null) })
        {
            var celda = new TextBlock { Text = texto, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
                ToolTip = texto.Length > 0 ? texto : null };
            if (letra is not null) celda.FontFamily = letra;
            Grid.SetColumn(celda, i);
            g.Children.Add(celda);
        }
        return g;
    }
}
