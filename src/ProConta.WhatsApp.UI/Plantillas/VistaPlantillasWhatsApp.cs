using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ProConta.WhatsApp.UI.Plantillas;

/// <summary>
/// Vista de la pestaña «Plantillas» de WhatsApp (maqueta v3 en sources/maquetas/PlantillasWhatsApp): arriba el recuento y el filtro; a la izquierda la matriz
/// de plantillas por idioma con un punto de color por estado; a la derecha el detalle con el texto editable, los huecos y la vista previa como
/// burbuja de WhatsApp. Hecha en código, como el resto de vistas de WhatsApp construidas a mano.
/// </summary>
public sealed class VistaPlantillasWhatsApp : UserControl
{
    private static readonly Brush Tinta = Pincel("#1F1D1A"), Apagado = Pincel("#6B665E"), Linea = Pincel("#E4E0D8"), FondoGrupo = Pincel("#F6F4EF"),
        Seleccion = Pincel("#E3ECF7"), BordeSeleccion = Pincel("#2F5D8C"), FondoWa = Pincel("#EFEAE2"), BurbujaWa = Pincel("#D9FDD3"), HoraWa = Pincel("#667781"),
        Aviso = Pincel("#8A5A00"), FondoAviso = Pincel("#FFF4DB"), Error = Pincel("#B42318"), FondoError = Pincel("#FDECEA");

    private readonly EditorPlantillasWhatsAppVM _vm;

    public VistaPlantillasWhatsApp(EditorPlantillasWhatsAppVM vm)
    {
        _vm = vm;
        DataContext = vm;
        Background = Brushes.White;
        vm.Copiar = texto => { try { Clipboard.SetText(texto); } catch (System.Runtime.InteropServices.ExternalException) { } };
        vm.AbrirEnlace = url => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { } };
        vm.PedirPlantillaPropia = actual => DialogoPlantillaPropia.Pedir(Window.GetWindow(this), actual);

        var raiz = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        raiz.Children.Add(Cabecera());
        DockPanel.SetDock(raiz.Children[^1], Dock.Top);
        var cuerpo = new Grid();
        cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star), MinWidth = 380 });
        cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star), MinWidth = 560 });
        var matriz = Matriz();
        cuerpo.Children.Add(matriz);
        var detalle = Detalle();
        Grid.SetColumn(detalle, 2);
        cuerpo.Children.Add(detalle);
        raiz.Children.Add(cuerpo);
        Content = raiz;
    }

    // ---------- cabecera ----------
    private UIElement Cabecera()
    {
        var panel = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        var crear = new Button { Margin = new Thickness(8, 0, 0, 0), Command = _vm.CrearFaltanCommand, Style = TryFindResource("Boton.Primario") as Style,
            ToolTip = "Crea en Meta, con los textos guardados, las plantillas e idiomas que faltan y reenvía las rechazadas cuyo texto has cambiado. Pide confirmación con la lista." };
        crear.SetBinding(ContentProperty, nameof(EditorPlantillasWhatsAppVM.TextoCrearFaltan));
        var leer = new Button { Content = "Leer plantillas de Meta", Margin = new Thickness(8, 0, 0, 0), Command = _vm.LeerDeMetaCommand,
            ToolTip = "Trae de Meta el estado de todas las plantillas (aprobada, en revisión, rechazada)" };
        leer.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.HayLecturaMeta)) { Converter = new BooleanToVisibilityConverter() });
        botones.Children.Add(leer);
        var nueva = new Button { Content = "Nueva plantilla…", Margin = new Thickness(8, 0, 0, 0), Command = _vm.NuevaPlantillaCommand,
            ToolTip = "Crea una plantilla propia para enviar a mano a un cliente desde su ficha, una reserva o el chat" };
        var admin = new Button { Content = "Abrir el Administrador de WhatsApp", Margin = new Thickness(8, 0, 0, 0), Command = _vm.AbrirAdministradorCommand,
            ToolTip = "Abre en el navegador la página de plantillas de Meta, donde se crean y se ve su aprobación" };
        botones.Children.Add(admin);
        botones.Children.Add(nueva);
        botones.Children.Add(crear);
        DockPanel.SetDock(botones, Dock.Right);
        panel.Children.Add(botones);

        var izq = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var resumen = new TextBlock { Foreground = Apagado, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        resumen.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.Resumen));
        izq.Children.Add(resumen);
        foreach (var f in _vm.Filtros)
        {
            var b = new RadioButton { Content = f, GroupName = "FiltroPlantillasWa", Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(10, 3, 10, 3),
                Style = TryFindResource(typeof(ToggleButton)) as Style, IsChecked = f == _vm.Filtro };
            b.Checked += (_, _) => _vm.Filtro = f;
            izq.Children.Add(b);
        }
        panel.Children.Add(izq);
        return panel;
    }

    // ---------- matriz ----------
    private UIElement Matriz()
    {
        var borde = new Border { BorderBrush = Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6) };
        var dock = new DockPanel();
        var cab = FilaRejilla(new TextBlock { Text = "Plantilla", FontWeight = FontWeights.SemiBold, Foreground = Apagado },
            _vm.Idiomas.Select(i => (UIElement)new TextBlock { Text = i, FontWeight = FontWeights.SemiBold, Foreground = Apagado, HorizontalAlignment = HorizontalAlignment.Center }));
        cab.Background = FondoGrupo;
        DockPanel.SetDock(cab, Dock.Top);
        // Leyenda fija de los colores (propietario 2027-01-01 21:03: «Sería útil poder ver el estado de validación de cada mensaje»).
        var leyenda = new WrapPanel { Margin = new Thickness(10, 6, 10, 6) };
        foreach (var e in EditorPlantillasWhatsAppVM.EstadosLeyenda)
        {
            var punto = new Ellipse { Width = 9, Height = 9, Fill = (Brush)new ColorEstado().Convert(e, typeof(Brush), null!, CultureInfo.CurrentCulture), VerticalAlignment = VerticalAlignment.Center };
            leyenda.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0),
                Children = { punto, new TextBlock { Text = EditorPlantillasWhatsAppVM.NombreEstado(e), Margin = new Thickness(5, 0, 0, 0), Foreground = Apagado, FontSize = 12 } } });
        }
        DockPanel.SetDock(leyenda, Dock.Top);
        dock.Children.Add(leyenda);
        dock.Children.Add(cab);

        var vista = new CollectionViewSource { Source = _vm.Filas };
        vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaPlantillaVM.Grupo)));
        // Las filas se construyen en código: cada elemento se convierte en su rejilla.
        var lista = new ItemsControl { ItemsSource = vista.View, ItemTemplate = Construida(o => Fila((FilaPlantillaVM)o)) };
        lista.GroupStyle.Add(new GroupStyle { HeaderTemplate = PlantillaGrupo() });
        dock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = lista });
        borde.Child = dock;
        return borde;
    }

    private static DataTemplate PlantillaGrupo()
    {
        var t = new FrameworkElementFactory(typeof(TextBlock));
        t.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        t.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        t.SetValue(TextBlock.PaddingProperty, new Thickness(10, 8, 10, 6));
        t.SetValue(TextBlock.BackgroundProperty, FondoGrupo);
        t.SetValue(TextBlock.ForegroundProperty, Tinta);
        return new DataTemplate { VisualTree = t };
    }

    private Grid FilaRejilla(UIElement primera, IEnumerable<UIElement> celdas)
    {
        var g = new Grid { MinHeight = 30 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foreach (var _ in _vm.Idiomas) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        if (primera is FrameworkElement fe) { fe.Margin = new Thickness(10, 4, 6, 4); fe.VerticalAlignment = VerticalAlignment.Center; }
        g.Children.Add(primera);
        var i = 1;
        foreach (var c in celdas)
        {
            Grid.SetColumn(c, i++);
            if (c is FrameworkElement f) f.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(c);
        }
        return g;
    }

    internal UIElement Fila(FilaPlantillaVM f)
    {
        var textos = new StackPanel();
        textos.Children.Add(new TextBlock { Text = f.Nombre, FontFamily = new FontFamily("Consolas"), Foreground = Tinta });
        textos.Children.Add(new TextBlock { Text = f.Uso, FontSize = 11, Foreground = Apagado, TextTrimming = TextTrimming.CharacterEllipsis });
        var g = FilaRejilla(textos, f.Celdas.Select(Celda));
        return new Border { BorderBrush = Linea, BorderThickness = new Thickness(0, 1, 0, 0), Child = g };
    }

    private UIElement Celda(CeldaPlantillaVM c)
    {
        var punto = new Ellipse { Width = 9, Height = 9 };
        punto.SetBinding(Shape.FillProperty, new Binding(nameof(CeldaPlantillaVM.Estado)) { Source = c, Converter = new ColorEstado() });
        var boton = new Button { Content = punto, Width = 30, Height = 26, Padding = new Thickness(0), Command = _vm.SeleccionarCommand, CommandParameter = c,
            Background = Brushes.Transparent, BorderThickness = new Thickness(1), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Center };
        boton.SetBinding(ToolTipProperty, new Binding(nameof(CeldaPlantillaVM.Ayuda)) { Source = c });
        // Contextual de la celda: lo que se hace con la seleccionada (criterios de UI).
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Leer el estado de esta plantilla en Meta", Command = _vm.LeerEsteCommand });
        var enviar = new MenuItem { Command = _vm.EnviarAMetaCommand };
        enviar.SetBinding(HeaderedItemsControl.HeaderProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.TextoBotonMeta)) { Source = _vm });
        menu.Items.Add(enviar);
        menu.Opened += (_, _) => _vm.SeleccionarCommand.Execute(c);
        boton.ContextMenu = menu;
        boton.SetBinding(IsEnabledProperty, new Binding(nameof(CeldaPlantillaVM.HaceFalta)) { Source = c });
        boton.SetBinding(BorderBrushProperty, new Binding(nameof(CeldaPlantillaVM.Seleccionada)) { Source = c, Converter = new SiNo(BordeSeleccion, Brushes.Transparent) });
        boton.SetBinding(BackgroundProperty, new Binding(nameof(CeldaPlantillaVM.Seleccionada)) { Source = c, Converter = new SiNo(Seleccion, Brushes.Transparent) });
        boton.Template = PlantillaBotonPlano();
        return boton;
    }

    private static ControlTemplate PlantillaBotonPlano()
    {
        var borde = new FrameworkElementFactory(typeof(Border));
        borde.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        borde.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
        borde.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
        borde.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        var contenido = new FrameworkElementFactory(typeof(ContentPresenter));
        contenido.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contenido.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        borde.AppendChild(contenido);
        return new ControlTemplate(typeof(Button)) { VisualTree = borde };
    }

    // ---------- detalle ----------
    private UIElement Detalle()
    {
        var borde = new Border { BorderBrush = Linea, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14) };
        var panel = new DockPanel();
        borde.Child = panel;

        // Título, estado y botones de la propia.
        var titulo = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var propias = new StackPanel { Orientation = Orientation.Horizontal };
        propias.Children.Add(new Button { Content = "Cambiar…", Command = _vm.EditarPropiaCommand, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Cambia el nombre, el uso, los idiomas o los huecos de tu plantilla" });
        propias.Children.Add(new Button { Content = "Borrar…", Command = _vm.BorrarPropiaCommand, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Borra tu plantilla y sus textos (pide confirmación)" });
        propias.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.EsPropia)) { Converter = new BooleanToVisibilityConverter() });
        DockPanel.SetDock(propias, Dock.Right);
        titulo.Children.Add(propias);
        var nombre = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        nombre.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.Titulo));
        var estado = new TextBlock { Margin = new Thickness(6, 0, 0, 0), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        estado.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.TituloEstado));
        estado.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.EstadoActual)) { Converter = new ColorEstado(ParaTexto: true) });
        var puntoEstado = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        puntoEstado.SetBinding(Shape.FillProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.EstadoActual)) { Converter = new ColorEstado() });
        titulo.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { nombre, puntoEstado, estado } });
        DockPanel.SetDock(titulo, Dock.Top);
        panel.Children.Add(titulo);

        // Datos: para qué, desde dónde, categoría y cabecera.
        var datos = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        datos.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        datos.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Dato(string etiqueta, string propiedad)
        {
            datos.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var e = new TextBlock { Text = etiqueta, Foreground = Apagado, Margin = new Thickness(0, 1, 8, 1) };
            var v = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
            v.SetBinding(TextBlock.TextProperty, propiedad);
            Grid.SetRow(e, datos.RowDefinitions.Count - 1);
            Grid.SetRow(v, datos.RowDefinitions.Count - 1);
            Grid.SetColumn(v, 1);
            datos.Children.Add(e);
            datos.Children.Add(v);
        }
        Dato("Para qué", nameof(EditorPlantillasWhatsAppVM.Uso));
        Dato("Desde dónde", nameof(EditorPlantillasWhatsAppVM.Desde));
        Dato("Categoría", nameof(EditorPlantillasWhatsAppVM.Categoria));
        Dato("Cabecera", nameof(EditorPlantillasWhatsAppVM.Cabecera));
        DockPanel.SetDock(datos, Dock.Top);
        panel.Children.Add(datos);

        // Pestañas de idioma de la plantilla elegida.
        var idiomas = new ItemsControl { Margin = new Thickness(0, 0, 0, 8) };
        idiomas.SetBinding(ItemsControl.ItemsSourceProperty, nameof(EditorPlantillasWhatsAppVM.CeldasActuales));
        idiomas.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        idiomas.ItemTemplate = Construida(o => PestanaIdioma((CeldaPlantillaVM)o));
        DockPanel.SetDock(idiomas, Dock.Top);
        panel.Children.Add(idiomas);

        // Avisos (cambiada, propuesta) y lo que Meta rechazaría.
        var aviso = new Border { Background = FondoAviso, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 8) };
        var avisoTexto = new TextBlock { Foreground = Aviso, TextWrapping = TextWrapping.Wrap };
        avisoTexto.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.AvisoTexto));
        aviso.Child = avisoTexto;
        aviso.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.AvisoTexto)) { Converter = new VisibleSiTexto() });
        DockPanel.SetDock(aviso, Dock.Top);
        panel.Children.Add(aviso);
        var error = new Border { Background = FondoError, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 8) };
        var errorTexto = new TextBlock { Foreground = Error, TextWrapping = TextWrapping.Wrap };
        errorTexto.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.ErrorTexto));
        error.Child = errorTexto;
        error.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.HayError)) { Converter = new BooleanToVisibilityConverter() });
        DockPanel.SetDock(error, Dock.Top);
        panel.Children.Add(error);

        // Botones de copiar.
        var copiar = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        copiar.Children.Add(new Button { Content = "Copiar el nombre", Command = _vm.CopiarNombreCommand, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Copia el nombre para pegarlo en Meta" });
        copiar.Children.Add(new Button { Content = "Copiar el texto", Command = _vm.CopiarTextoCommand, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Copia el cuerpo con sus huecos {{1}}, {{2}}…" });
        copiar.Children.Add(new Button { Content = "Copiar los ejemplos", Command = _vm.CopiarEjemplosCommand, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Copia el ejemplo de cada hueco, uno por línea" });
        var crearIdioma = new Button { Command = _vm.EnviarAMetaCommand };
        crearIdioma.SetBinding(ContentProperty, nameof(EditorPlantillasWhatsAppVM.TextoBotonMeta));
        crearIdioma.SetBinding(ToolTipProperty, nameof(EditorPlantillasWhatsAppVM.AyudaBotonMeta));
        ToolTipService.SetShowOnDisabled(crearIdioma, true);
        copiar.Children.Add(crearIdioma);
        // Guardar y Cancelar de la pestaña: el pie común de la pantalla no sale con una vista propia.
        var guardarPie = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = true };
        var guardar = new Button { Content = "Guardar", Command = _vm.GuardarCommand, Style = TryFindResource("Boton.Primario") as Style, Margin = new Thickness(8, 0, 0, 0) };
        ProConta.UI.Base.Atajos.TeclaEnBoton.SetOperativa(guardar, ProConta.UI.Base.Atajos.OperativasPlataforma.Guardar);
        guardar.SetBinding(ToolTipProperty, ProConta.UI.Base.Atajos.TeclaExtension.Enlace(ProConta.UI.Base.Atajos.OperativasPlataforma.Guardar,
            "Guarda los textos cambiados en ProContaVF; después, «Enviar el cambio a Meta» o «Crear o reenviar en Meta» pide la aprobación"));
        ToolTipService.SetShowOnDisabled(guardar, true);
        var cancelar = new Button { Content = "Cancelar", Command = _vm.DescartarCommand, Margin = new Thickness(8, 0, 0, 0) };
        cancelar.SetBinding(ToolTipProperty, ProConta.UI.Base.Atajos.TeclaExtension.Enlace(ProConta.Mantenimiento.UI.Atajos.OperativasMantenimiento.Descartar,
            "Deja los textos como estaban guardados"));
        DockPanel.SetDock(guardar, Dock.Right);
        DockPanel.SetDock(cancelar, Dock.Right);
        guardarPie.Children.Add(guardar);
        guardarPie.Children.Add(cancelar);
        var cambios = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
        cambios.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.TextoCambios));
        guardarPie.Children.Add(cambios);
        DockPanel.SetDock(guardarPie, Dock.Bottom);
        panel.Children.Add(guardarPie);
        DockPanel.SetDock(copiar, Dock.Bottom);
        panel.Children.Add(copiar);

        // Texto + huecos a la izquierda, vista previa a la derecha (ocupa el alto de los dos).
        var zona = new Grid();
        zona.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 220 });
        zona.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        zona.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        var izq = new DockPanel();
        var cabTexto = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var restaurar = new Button { Content = "Restaurar el texto del programa", Command = _vm.RestaurarCommand, Padding = new Thickness(6, 1, 6, 1),
            ToolTip = "Vuelve al texto que trae ProContaVF en este idioma (se queda al guardar con Ctrl+G)" };
        DockPanel.SetDock(restaurar, Dock.Right);
        cabTexto.Children.Add(restaurar);
        var caracteres = new TextBlock { Foreground = Apagado, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        caracteres.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.Caracteres));
        DockPanel.SetDock(caracteres, Dock.Right);
        cabTexto.Children.Add(caracteres);
        cabTexto.Children.Add(new TextBlock { Text = "Cuerpo", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(cabTexto, Dock.Top);
        izq.Children.Add(cabTexto);
        var cuerpo = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 110, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "Texto de la plantilla. Los huecos van como {{1}}, {{2}}… seguidos, y no puede empezar ni acabar en un hueco." };
        cuerpo.SetBinding(TextBox.TextProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.Cuerpo)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        cuerpo.SetBinding(TextBoxBase.IsReadOnlyProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.PuedeEditarTexto)) { Converter = new SiNo(false, true) });
        DockPanel.SetDock(cuerpo, Dock.Top);
        izq.Children.Add(cuerpo);
        izq.Children.Add(Huecos());
        zona.Children.Add(izq);
        var previa = VistaPrevia();
        Grid.SetColumn(previa, 2);
        zona.Children.Add(previa);
        panel.Children.Add(zona);
        borde.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.HayActual)) { Converter = new BooleanToVisibilityConverter() });
        return borde;
    }

    internal UIElement PestanaIdioma(CeldaPlantillaVM c)
    {
        var punto = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        punto.SetBinding(Shape.FillProperty, new Binding(nameof(CeldaPlantillaVM.Estado)) { Source = c, Converter = new ColorEstado() });
        var texto = new TextBlock { Text = CatalogoPlantillasWhatsApp.NombreIdioma(c.Idioma), VerticalAlignment = VerticalAlignment.Center };
        var b = new Button { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { punto, texto } }, Command = _vm.SeleccionarCommand, CommandParameter = c,
            Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0), Template = PlantillaBotonPlano(), Cursor = Cursors.Hand, Height = 28 };
        b.SetBinding(BorderBrushProperty, new Binding(nameof(CeldaPlantillaVM.Seleccionada)) { Source = c, Converter = new SiNo(BordeSeleccion, Linea) });
        b.SetBinding(BackgroundProperty, new Binding(nameof(CeldaPlantillaVM.Seleccionada)) { Source = c, Converter = new SiNo(Seleccion, Brushes.White) });
        b.SetBinding(ToolTipProperty, new Binding(nameof(CeldaPlantillaVM.Ayuda)) { Source = c });
        return b;
    }

    private UIElement Huecos()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        panel.Children.Add(new TextBlock { Text = "Huecos y ejemplos para Meta", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        var lista = new ItemsControl { ItemsSource = _vm.Huecos, ItemTemplate = Construida(o => Hueco((HuecoPlantillaVM)o)) };
        panel.Children.Add(new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 260 });
        panel.Children.Add(Historial());
        return panel;
    }

    // Historial de la celda (propietario 2027-01-02 09:12: «un log del estado de esa plantilla (envíos realizados, respuesta a cada envío, etc.)»).
    private UIElement Historial()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var cab = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var copiar = new Button { Content = "Copiar", Command = _vm.CopiarHistorialCommand, Padding = new Thickness(6, 1, 6, 1), ToolTip = "Copia el historial, una línea por anotación" };
        DockPanel.SetDock(copiar, Dock.Right);
        cab.Children.Add(copiar);
        var leer = new Button { Content = "Leer su estado en Meta", Command = _vm.LeerEsteCommand, Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 6, 0),
            ToolTip = "Pregunta a Meta cómo está esta plantilla en este idioma y lo anota en el historial" };
        DockPanel.SetDock(leer, Dock.Right);
        cab.Children.Add(leer);
        cab.Children.Add(new TextBlock { Text = "Historial en Meta", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(cab);
        var vacio = new TextBlock { Text = "Sin anotaciones: se apuntan los envíos a Meta y las lecturas de su estado.", Foreground = Apagado, FontSize = 12 };
        vacio.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.HayHistorial)) { Converter = new SiNo(Visibility.Collapsed, Visibility.Visible) });
        panel.Children.Add(vacio);
        var lista = new ListBox { ItemsSource = _vm.Historial, DisplayMemberPath = nameof(AnotacionPlantilla.Texto), MaxHeight = 160, BorderBrush = Linea,
            ToolTip = "Lo más reciente arriba. Ctrl+C o «Copiar» para pegarlo en otro sitio." };
        ScrollViewer.SetHorizontalScrollBarVisibility(lista, ScrollBarVisibility.Disabled);
        lista.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.HayHistorial)) { Converter = new BooleanToVisibilityConverter() });
        lista.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) =>
        {
            if (lista.SelectedItem is AnotacionPlantilla a) { try { Clipboard.SetText(a.Texto); } catch (System.Runtime.InteropServices.COMException) { } }
        }));
        panel.Children.Add(lista);
        return panel;
    }

    private UIElement Hueco(HuecoPlantillaVM h)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        var marca = new TextBlock { Text = h.Marca, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center };
        var desc = new TextBlock { Text = h.Descripcion, Foreground = Apagado, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = h.Descripcion, Margin = new Thickness(0, 0, 6, 0) };
        var ej = new TextBox { ToolTip = "Ejemplo de este hueco para la revisión de Meta y la vista previa" };
        ej.SetBinding(TextBox.TextProperty, new Binding(nameof(HuecoPlantillaVM.Ejemplo)) { Source = h, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        ej.SetBinding(TextBoxBase.IsReadOnlyProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.PuedeEditarTexto)) { Source = _vm, Converter = new SiNo(false, true) });
        Grid.SetColumn(desc, 1);
        Grid.SetColumn(ej, 2);
        g.Children.Add(marca);
        g.Children.Add(desc);
        g.Children.Add(ej);
        return g;
    }

    /// <summary>Plantilla de elemento que construye su contenido en código a partir del dato.</summary>
    private static DataTemplate Construida(Func<object, UIElement> construir)
    {
        var f = new FrameworkElementFactory(typeof(ContentControl));
        f.SetBinding(ContentControl.ContentProperty, new Binding(".") { Converter = new Constructor(construir) });
        f.SetValue(IsTabStopProperty, false);
        f.SetValue(FocusableProperty, false);
        return new DataTemplate { VisualTree = f };
    }

    private sealed class Constructor(Func<object, UIElement> construir) : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is null ? null : construir(value);
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    private UIElement VistaPrevia()
    {
        var fondo = new Border { Background = FondoWa, CornerRadius = new CornerRadius(8), Padding = new Thickness(14) };
        var dock = new DockPanel();
        var etiqueta = new TextBlock { Text = "Vista previa con los ejemplos", Foreground = HoraWa, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(etiqueta, Dock.Top);
        dock.Children.Add(etiqueta);
        var burbuja = new Border { Background = BurbujaWa, CornerRadius = new CornerRadius(8, 0, 8, 8), Padding = new Thickness(10, 7, 10, 6),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 2, ShadowDepth = 1, Opacity = 0.15 } };
        var contenido = new StackPanel();
        var documento = new Border { Background = Pincel("#C8EBC2"), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 6) };
        documento.Child = new TextBlock { Text = "📄  documento.pdf", Foreground = Tinta };
        documento.SetBinding(VisibilityProperty, new Binding(nameof(EditorPlantillasWhatsAppVM.Cabecera)) { Converter = new VisibleSiDocumento() });
        contenido.Children.Add(documento);
        var texto = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Pincel("#111B21"), FontFamily = new FontFamily("Segoe UI"), FontSize = 13.5 };
        texto.SetBinding(TextBlock.TextProperty, nameof(EditorPlantillasWhatsAppVM.VistaPrevia));
        contenido.Children.Add(texto);
        contenido.Children.Add(new TextBlock { Text = DateTime.Now.ToString("HH:mm", CultureInfo.CurrentCulture) + "  ✓✓", Foreground = HoraWa, FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 3, 0, 0) });
        burbuja.Child = contenido;
        dock.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = burbuja });
        fondo.Child = dock;
        return fondo;
    }

    // ---------- conversores ----------
    private static SolidColorBrush Pincel(string hex)
    {
        var p = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        p.Freeze();
        return p;
    }

    private sealed class ColorEstado(bool ParaTexto = false) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
        {
            EstadoPlantillaIdioma.Falta or EstadoPlantillaIdioma.NoHaceFalta when ParaTexto => Apagado,
            EstadoPlantillaIdioma.Aprobada => Pincel("#1E7B4F"),
            EstadoPlantillaIdioma.EnRevision => Pincel("#2F5D8C"),
            EstadoPlantillaIdioma.Rechazada => Pincel("#B42318"),
            EstadoPlantillaIdioma.Cambiada => Pincel("#C98A00"),
            EstadoPlantillaIdioma.Falta => Pincel("#C9C4BA"),
            _ => Brushes.Transparent,
        };
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    private sealed class SiNo(object si, object no) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? si : no;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    private sealed class VisibleSiTexto : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    private sealed class VisibleSiDocumento : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (value as string ?? "").StartsWith("Documento") ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
