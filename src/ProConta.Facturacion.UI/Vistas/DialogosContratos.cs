using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using ProConta.Facturacion.Contratos;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Diálogos de las plantillas de contrato: editor de cláusula, pedir un texto y tipo nuevo (facturacion/contratos/plantillas-de-contrato).</summary>
public sealed partial class DialogosFacturacion
{
    public bool EditarClausula(EditorClausulaVM vm)
    {
        var d = new DialogoProConta { Title = vm.Titulo, Owner = Propietario, Width = 1100, Height = 720, SizeToContent = SizeToContent.Manual, DataContext = vm };
        Brush Pincel(string clave) => (Brush)d.FindResource(clave);
        TextBlock Etiqueta(string t) => new() { Text = t, Style = (Style)d.FindResource("Etiqueta.Campo"), Margin = new Thickness(0, 8, 0, 2) };

        // Izquierda: datos y texto. Derecha: campos para insertar. Abajo: vista previa.
        var izquierda = new StackPanel();
        izquierda.Children.Add(new TextBlock { Text = vm.Aviso, TextWrapping = TextWrapping.Wrap, Foreground = Pincel("Pincel.Apagado"), Margin = new Thickness(0, 0, 0, 4) });
        izquierda.Children.Add(Etiqueta("Nombre (para reconocerla en la lista; no sale en el documento)"));
        var nombre = new TextBox { MaxLength = 120, ToolTip = "Nombre corto de la cláusula. En una propia, si lo dejas vacío, se toman las primeras palabras del texto" };
        nombre.SetBinding(TextBox.TextProperty, new Binding(nameof(vm.Nombre)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        izquierda.Children.Add(nombre);
        izquierda.Children.Add(Etiqueta("Sección"));
        var seccion = new ComboBox { ItemsSource = vm.Secciones, DisplayMemberPath = nameof(BloqueContrato.Titulo), Width = 420, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Sección del tipo donde sale la cláusula; al cambiarla, pasa al final de la nueva" };
        seccion.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(vm.Seccion)));
        izquierda.Children.Add(seccion);

        if (vm.EsDelTipo)
        {
            izquierda.Children.Add(Etiqueta("Clase"));
            var fila = new WrapPanel();
            var clase = new ComboBox { ItemsSource = vm.Clases, Width = 330, ToolTip = "Fija: sale siempre. Opcional: casilla en cada contrato. Automática: sale sola según un dato del contrato" };
            clase.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(vm.Clase)));
            fila.Children.Add(clase);
            var marcada = new CheckBox { Content = "Marcada por defecto", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "En los contratos nuevos nace marcada; en cada contrato se puede desmarcar" };
            marcada.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(vm.MarcadaPorDefecto)));
            marcada.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(vm.EsOpcional)) { Converter = new BooleanToVisibilityConverter() });
            fila.Children.Add(marcada);
            var condicion = new ComboBox { ItemsSource = vm.Condiciones, Width = 330, Margin = new Thickness(12, 0, 0, 0), ToolTip = "Sale cuando: el dato del contrato del que depende" };
            condicion.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(vm.Condicion)));
            condicion.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(vm.EsAutomatica)) { Converter = new BooleanToVisibilityConverter() });
            fila.Children.Add(condicion);
            izquierda.Children.Add(fila);
        }
        else
        {
            var enTipo = new CheckBox { Content = $"Guardar también en el tipo «{vm.NombreTipo}»", Margin = new Thickness(0, 10, 0, 0),
                ToolTip = "Además de este contrato, la añade al tipo como cláusula fija para los contratos siguientes" };
            enTipo.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(vm.TambienEnTipo)));
            izquierda.Children.Add(enTipo);
        }

        izquierda.Children.Add(Etiqueta("Texto (los campos van entre llaves; **así** sale en negrita)"));
        var texto = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 170, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "Texto tal como sale en el contrato. Inserta los datos del contrato con la lista de la derecha" };
        texto.SetBinding(TextBox.TextProperty, new Binding(nameof(vm.Texto)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, Delay = 250 });
        izquierda.Children.Add(texto);
        var repeticion = new TextBlock { Foreground = Pincel("Pincel.Apagado"), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        repeticion.SetBinding(TextBlock.TextProperty, new Binding(nameof(vm.TextoRepeticion)));
        izquierda.Children.Add(repeticion);
        var error = new TextBlock { Foreground = Pincel("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        error.SetBinding(TextBlock.TextProperty, new Binding(nameof(vm.Error)));
        izquierda.Children.Add(error);

        // Campos: buscar y doble clic (o «Insertar») en la posición del cursor.
        var derecha = new DockPanel { Margin = new Thickness(14, 0, 0, 0) };
        var cabecera = new StackPanel();
        cabecera.Children.Add(new TextBlock { Text = "Insertar campo", Style = (Style)d.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        var filtro = new TextBox { ToolTip = "Escribe para buscar un campo por su nombre o su explicación" };
        cabecera.Children.Add(filtro);
        DockPanel.SetDock(cabecera, Dock.Top);
        derecha.Children.Add(cabecera);
        var insertar = new Button { Content = "Insertar en el texto", Margin = new Thickness(0, 6, 0, 0), ToolTip = "Escribe el campo elegido donde está el cursor del texto (también con doble clic)" };
        DockPanel.SetDock(insertar, Dock.Bottom);
        derecha.Children.Add(insertar);
        var lista = new ListBox { ItemsSource = vm.Campos, Margin = new Thickness(0, 6, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        lista.ItemTemplate = PlantillaCodigo.Crear(o =>
        {
            var c = (CampoContrato)o!;
            var p = new StackPanel { Margin = new Thickness(0, 2, 0, 2), ToolTip = c.Descripcion };
            p.Children.Add(new TextBlock { Text = c.Marcador, FontWeight = FontWeights.SemiBold });
            p.Children.Add(new TextBlock { Text = $"{c.Grupo} · {c.Descripcion}", Foreground = Pincel("Pincel.Apagado"), TextWrapping = TextWrapping.Wrap, FontSize = 11 });
            return p;
        });
        derecha.Children.Add(lista);
        filtro.TextChanged += (_, _) =>
        {
            var f = filtro.Text.Trim();
            lista.ItemsSource = f.Length == 0 ? vm.Campos
                : vm.Campos.Where(c => c.Nombre.Contains(f, StringComparison.OrdinalIgnoreCase) || c.Descripcion.Contains(f, StringComparison.OrdinalIgnoreCase) || c.Grupo.Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
        };
        void Insertar()
        {
            if (lista.SelectedItem is not CampoContrato c) return;
            var pos = texto.SelectionStart;
            texto.SelectedText = c.Marcador;
            texto.SelectionStart = pos + c.Marcador.Length;
            texto.SelectionLength = 0;
            texto.Focus();
        }
        insertar.Click += (_, _) => Insertar();
        lista.MouseDoubleClick += (_, _) => Insertar();

        var arriba = new Grid();
        arriba.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        arriba.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = izquierda };
        arriba.Children.Add(scroll);
        Grid.SetColumn(derecha, 1);
        arriba.Children.Add(derecha);

        // Vista previa con los datos del contrato abierto.
        var previa = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Georgia"), FontSize = 13 };
        void Pintar()
        {
            previa.Inlines.Clear();
            var parrafos = vm.Previa;
            for (var i = 0; i < parrafos.Count; i++)
            {
                if (i > 0) { previa.Inlines.Add(new LineBreak()); previa.Inlines.Add(new LineBreak()); }
                foreach (var s in parrafos[i])
                {
                    var trozos = (s.Falta is not null ? "[" + s.Texto + "]" : s.Texto).Split('\n');
                    for (var k = 0; k < trozos.Length; k++)
                    {
                        if (k > 0) previa.Inlines.Add(new LineBreak());
                        var run = new Run(trozos[k]);
                        if (s.Negrita) run.FontWeight = FontWeights.Bold;
                        if (s.Falta is not null) run.Background = Pincel("Pincel.Ambar");
                        else if (s.EsDato) run.Foreground = Pincel("Pincel.Acento");
                        previa.Inlines.Add(run);
                    }
                }
            }
            if (parrafos.Count == 0) previa.Inlines.Add(new Run("Sin firmantes ni avalistas a quien aplicarla, o sin texto: no sale nada.") { Foreground = Pincel("Pincel.Apagado") });
        }
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Previa)) Pintar(); };
        Pintar();
        var cajaPrevia = new Border { BorderBrush = Pincel("Pincel.Linea"), BorderThickness = new Thickness(1), Padding = new Thickness(10), Margin = new Thickness(0, 10, 0, 0),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = previa, MaxHeight = 170 } };
        var cabPrevia = new TextBlock { Text = "Vista previa con los datos de este contrato (en ámbar, lo que falta)", Style = (Style)d.FindResource("Texto.Seccion"), Margin = new Thickness(0, 10, 0, 0) };

        var cuerpo = new DockPanel();
        DockPanel.SetDock(cajaPrevia, Dock.Bottom);
        DockPanel.SetDock(cabPrevia, Dock.Bottom);
        cuerpo.Children.Add(cajaPrevia);
        cuerpo.Children.Add(cabPrevia);
        cuerpo.Children.Add(arriba);
        d.Content = cuerpo;

        var aceptar = new Button { Content = vm.EsPropia ? "Aceptar" : "Guardar en el tipo", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = vm.EsPropia ? "Deja la cláusula en este contrato (se guarda al guardar el contrato)" : "Guarda la cláusula en el tipo de contrato, para siempre" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        if (vm.PuedeQuitar)
        {
            var quitar = new Button { Content = "Quitar del tipo", Margin = new Thickness(0, 0, 24, 0), ToolTip = "Deja de salir en los contratos en borrador de este tipo; los ya generados no cambian" };
            quitar.Click += (_, _) =>
            {
                var o = Preguntar("Quitar la cláusula", $"¿Quito «{vm.Nombre}» del tipo «{vm.NombreTipo}»?", ["Deja de salir en los contratos en borrador; los ya generados no cambian."],
                    new OpcionMensaje("Quitar", "La quita del tipo", Peligro: true), new OpcionMensaje("Cancelar", "No la quita", Cancelar: true));
                if (o != 0) return;
                vm.Quitar = true;
                d.DialogResult = true;
            };
            botones.Children.Add(quitar);
        }
        aceptar.Click += (_, _) => { if (vm.Validar()) d.DialogResult = true; };
        cancelar.Click += (_, _) => d.DialogResult = false;
        botones.Children.Add(cancelar);
        botones.Children.Add(aceptar);
        d.Botones = botones;
        d.Loaded += (_, _) => (vm.Texto.Length == 0 ? texto : (Control)nombre).Focus();
        return d.ShowDialog() == true;
    }

    public string? PedirTexto(string titulo, string explicacion, string etiqueta, string actual, string textoAceptar, int maximo)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)d.FindResource("Etiqueta.Campo") });
        var caja = new TextBox { Text = actual, MaxLength = maximo, ToolTip = etiqueta };
        panel.Children.Add(caja);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError"),
            Text = $"Escribe {etiqueta.ToLowerInvariant()}." };
        panel.Children.Add(error);
        d.Content = panel;
        var aceptar = new Button { Content = textoAceptar, Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = textoAceptar };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (caja.Text.Trim().Length > 0) { d.DialogResult = true; return; }
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { caja.Focus(); caja.SelectAll(); };
        return d.ShowDialog() == true ? caja.Text.Trim() : null;
    }

    public (string Nombre, int? IdBase)? PedirTipoNuevo(IReadOnlyList<TipoContrato> tipos, TipoContrato? actual)
    {
        var d = new DialogoProConta { Title = "Tipo de contrato nuevo", Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 520 };
        panel.Children.Add(new TextBlock { Text = "Un tipo de contrato tiene sus propias secciones, cláusulas y valores por defecto. Después se cambian en la pestaña Cláusulas de un contrato de ese tipo.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Nombre", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var nombre = new TextBox { MaxLength = 60, ToolTip = "Cómo se elige el tipo, por ejemplo «Alquiler de plaza de garaje»" };
        panel.Children.Add(nombre);
        var basado = new RadioButton { Content = "Basado en un tipo existente: copia todas sus secciones, cláusulas y valores por defecto", IsChecked = true, Margin = new Thickness(0, 12, 0, 4),
            ToolTip = "La copia es independiente: cambiarla no cambia el original" };
        var tipo = new ComboBox { ItemsSource = tipos, DisplayMemberPath = nameof(TipoContrato.Nombre), SelectedItem = actual ?? tipos.FirstOrDefault(), Width = 300,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(22, 0, 0, 0), ToolTip = "Tipo del que se copian las secciones y cláusulas" };
        var vacio = new RadioButton { Content = "Solo con las secciones Título, Reunidos y Manifiestan", Margin = new Thickness(0, 10, 0, 0),
            ToolTip = "Empieza con el título, las partes y el manifiestan; las demás secciones y cláusulas se añaden después (o pegando un contrato)" };
        tipo.SetBinding(UIElement.IsEnabledProperty, new Binding("IsChecked") { Source = basado });
        panel.Children.Add(basado);
        panel.Children.Add(tipo);
        panel.Children.Add(vacio);
        var error = new TextBlock { Text = "Escribe el nombre del tipo.", Foreground = (Brush)d.FindResource("Pincel.RojoError"), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(error);
        d.Content = panel;
        var aceptar = new Button { Content = "Crear el tipo", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Crea el tipo de contrato" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin crear nada" };
        aceptar.Click += (_, _) =>
        {
            if (nombre.Text.Trim().Length > 0) { d.DialogResult = true; return; }
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => nombre.Focus();
        if (d.ShowDialog() != true) return null;
        return (nombre.Text.Trim(), basado.IsChecked == true ? (tipo.SelectedItem as TipoContrato)?.Id : null);
    }
}
