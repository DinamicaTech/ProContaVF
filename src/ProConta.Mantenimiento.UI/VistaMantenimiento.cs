using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Mantenimiento.UI.Atajos;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Tablas;

namespace ProConta.Mantenimiento.UI;

/// <summary>
/// Vista de la pantalla genérica (plataforma/mantenimiento 2026-11-29 14:20, maqueta v2 de Parámetros y tablas): navegación por áreas plegables
/// con búsqueda (Ctrl+F), cabecera con ámbito y «Nuevo…», y debajo uno de los tres patrones: registro único (formulario), lista con ficha
/// (formulario y sus tablas hijas) o tabla editable. «Guardar» y «Descartar» van en el pie, que cruza todo el cuerpo.
/// El formulario es alineado: la etiqueta en una columna a la izquierda y el campo con el ancho que pide su contenido.
/// </summary>
public sealed class VistaMantenimiento : UserControl
{
    /// <summary>Ancho del campo en el formulario según <see cref="CampoMantenimiento.Ancho"/> («f»: todo el que quede).</summary>
    private static readonly Dictionary<string, double> Anchos = new() { ["xs"] = 96, ["s"] = 170, ["m"] = 280, ["l"] = 440, ["f"] = 720 };
    /// <summary>Ancho de la columna en una tabla editable («f»: el que quede).</summary>
    private static readonly Dictionary<string, double> AnchosTabla = new() { ["xs"] = 80, ["s"] = 130, ["m"] = 200, ["l"] = 300, ["f"] = double.PositiveInfinity };
    private const double ColumnaEtiquetas = 200;

    private readonly PantallaMantenimientoVM _vm;
    private readonly TextBox _busqueda;
    private readonly TablaProConta _tabla;
    private readonly StackPanel _editor = new() { Margin = new Thickness(18, 4, 18, 18) };
    private readonly Button _botonAcciones;
    private readonly ColumnDefinition _columnaLista = new() { Width = new GridLength(520), MinWidth = 260 };
    private readonly ColumnDefinition _columnaDivisor = new() { Width = new GridLength(6) };
    private readonly Dictionary<string, Control> _controles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<InputBinding> _atajosAcciones = [];
    private readonly ContentControl _zonaTablaPrincipal = new() { Focusable = false };
    private FrameworkElement _cuerpo = null!;
    private FrameworkElement _zonaTabla = null!;
    private FrameworkElement _pie = null!;
    private StackPanel _pestanasFicha = null!;
    private bool _reconstruirPendiente;
    private ScrollViewer? _desplazamientoFicha;

    /// <summary>Las tablas editables pintadas: su sitio, la primera celda de cada fila (para enfocar la fila añadida) y los avisos a los que se ha suscrito.</summary>
    private readonly Dictionary<TablaEditableVM, TablaPintada> _tablas = [];

    private sealed class TablaPintada(ContentControl sitio, EventHandler recompuesta, EventHandler<FilaEditableVM> anadida)
    {
        public ContentControl Sitio { get; } = sitio;
        public EventHandler Recompuesta { get; } = recompuesta;
        public EventHandler<FilaEditableVM> Anadida { get; } = anadida;
        public Dictionary<FilaEditableVM, Control> PrimeraCelda { get; } = [];
    }

    public VistaMantenimiento(PantallaMantenimientoVM vm)
    {
        _vm = vm;
        DataContext = vm;
        Background = Brushes.White;

        _busqueda = new TextBox { Margin = new Thickness(0) };
        _busqueda.SetBinding(ToolTipProperty, TeclaExtension.Enlace(OperativasPlataforma.Buscar, "Busca un mantenimiento o un ajuste por su nombre. Intro abre el primero."));
        AutomationPropertiesNombre(_busqueda, "Buscar un ajuste");
        _busqueda.SetBinding(TextBox.TextProperty, new Binding(nameof(vm.Busqueda)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        _busqueda.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && vm.ResultadosBusqueda.FirstOrDefault() is { } r) { vm.AbrirResultadoCommand.Execute(r); e.Handled = true; }
            if (e.Key == Key.Escape) { vm.Busqueda = ""; e.Handled = true; }
        };

        _tabla = new TablaProConta
        {
            IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, AutoGenerateColumns = false, ClavePreferencias = null, TituloExportacion = "Mantenimiento"
        };
        _tabla.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(vm.Registros)));
        _tabla.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(vm.Seleccionada)) { Mode = BindingMode.TwoWay });
        _tabla.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { if (vm.ModoSeleccion) FilaActivada?.Invoke(this, EventArgs.Empty); else EnfocarPrimerCampo(); e.Handled = true; } };
        _tabla.MouseDoubleClick += (_, e) => { if (vm.ModoSeleccion && e.OriginalSource is FrameworkElement { DataContext: FilaRegistro }) FilaActivada?.Invoke(this, EventArgs.Empty); };
        // Menú contextual de la lista: solo acciones sobre el registro seleccionado (criterio de UI del propietario 2026-11-05), con «Borrar».
        _tabla.ContextMenu = new ContextMenu();
        _tabla.ContextMenuOpening += (_, e) =>
        {
            var menu = MenuAcciones();
            if (menu.Items.Count == 0) { e.Handled = true; return; }
            _tabla.ContextMenu = menu;
        };
        vm.ElegirRegistro ??= ElegirRegistroAsync;

        _botonAcciones = new Button { Content = "Acciones ▾", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        _botonAcciones.SetBinding(ToolTipProperty, TeclaExtension.Enlace(OperativasMantenimiento.Acciones, "Acciones sobre este registro y «Borrar»"));
        _botonAcciones.Click += (_, _) => AbrirMenuAcciones();

        Content = Componer();
        // Ir a la búsqueda con la tecla del catálogo (Ctrl+F; antes Ctrl+K: plataforma/atajos-de-teclado 2026-11-29 10:30).
        InputBindings.Add(new Atajo(OperativasPlataforma.Buscar, new ComandoDelegado(() => { _busqueda.Focus(); _busqueda.SelectAll(); })));
        // Operativas de la pantalla, sin tecla salvo las del catálogo común: el operador se la puede dar en Atajos de teclado (Ronald 2026-11-29 14:20).
        InputBindings.Add(new Atajo(OperativasMantenimiento.Nuevo, vm.NuevoCommand));
        InputBindings.Add(new Atajo(OperativasMantenimiento.Descartar, vm.DescartarCommand));
        InputBindings.Add(new Atajo(OperativasMantenimiento.Borrar, vm.EliminarCommand));
        InputBindings.Add(new Atajo(OperativasMantenimiento.Acciones, new ComandoDelegado(AbrirMenuAcciones, () => _botonAcciones.IsVisible)));
        InputBindings.Add(new Atajo(OperativasMantenimiento.AnadirFila, new ComandoDelegado(() => { if (TablaActiva() is { } t) _ = t.AnadirAsync(); }, () => TablaActiva() is { PuedeAnadir: true })));
        InputBindings.Add(new Atajo(OperativasMantenimiento.QuitarFila, new ComandoDelegado(() => { if (FilaConFoco() is { } f) f.Tabla.Quitar(f); }, () => FilaConFoco() is { Tabla.PuedeQuitar: true })));
        if (!vm.ModoSeleccion)
            CatalogoAtajos.Actual.Registrar(OperativasMantenimiento.DeAcciones(vm.Servicio.Proveedores.Select(p => (p.Clave, vm.Servicio.TituloDe(p), p.Acciones))));

        vm.PropertyChanged += AlCambiar;
        vm.Grupos.CollectionChanged += (_, _) => ProgramarReconstruccion();
        vm.Hijas.CollectionChanged += (_, _) => ProgramarReconstruccion();
        ReconstruirColumnas();
        ReconstruirAcciones();
        PintarTablaPrincipal();
        ActualizarZonas();
        ProgramarReconstruccion();
    }

    private static void AutomationPropertiesNombre(DependencyObject o, string nombre) => System.Windows.Automation.AutomationProperties.SetName(o, nombre);

    private UIElement Componer()
    {
        var raiz = new DockPanel();

        // ----- navegación por áreas -----
        var nav = new DockPanel { Width = 250, Background = (Brush)FindResource("Pincel.Fondo") };
        var caja = ConMarca(_busqueda, "Buscar un ajuste");
        caja.Margin = new Thickness(12, 12, 12, 8);
        nav.Children.Add(caja);
        DockPanel.SetDock(caja, Dock.Top);
        var resultados = new ListBox { ToolTip = "Resultados de la búsqueda: Intro o clic abre el mantenimiento y enfoca el ajuste" };
        resultados.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(_vm.ResultadosBusqueda)));
        resultados.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayBusqueda)) { Converter = new VisibleSiConverterLocal() });
        resultados.ItemTemplate = Plantilla(f =>
        {
            var p = new StackPanel();
            var t = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetBinding(TextBlock.TextProperty, nameof(ResultadoBusqueda.Texto));
            var r = new TextBlock { Foreground = (Brush)FindResource("Pincel.Apagado"), FontSize = (double)FindResource("Letra.Pequena"), TextTrimming = TextTrimming.CharacterEllipsis };
            r.SetBinding(TextBlock.TextProperty, nameof(ResultadoBusqueda.Ruta));
            p.Children.Add(t);
            p.Children.Add(r);
            return p;
        });
        resultados.SelectionChanged += (_, _) => { if (resultados.SelectedItem is ResultadoBusqueda r) { _vm.AbrirResultadoCommand.Execute(r); resultados.SelectedItem = null; } };
        var lista = new ListBox();
        lista.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(_vm.Navegacion)));
        lista.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(_vm.EntradaElegida)) { Mode = BindingMode.TwoWay });
        lista.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayBusqueda)) { Converter = new VisibleSiConverterLocal(invertir: true) });
        var contenedor = new Style(typeof(ListBoxItem), lista.ItemContainerStyle ?? TryFindResource(typeof(ListBoxItem)) as Style);
        contenedor.Setters.Add(new Setter(VisibilityProperty, new Binding(nameof(EntradaNavegacion.Visible)) { Converter = new VisibleSiConverterLocal() }));
        contenedor.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        lista.ItemContainerStyle = contenedor;
        lista.ItemTemplate = Plantilla(dato => dato is EntradaNavegacion { EsCategoria: true } ? EntradaArea() : EntradaMantenimiento());
        var contenedorNav = new Grid();
        contenedorNav.Children.Add(lista);
        contenedorNav.Children.Add(resultados);
        nav.Children.Add(contenedorNav);
        var bordeNav = new Border { BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(0, 0, 1, 0), Child = nav };
        DockPanel.SetDock(bordeNav, Dock.Left);
        if (_vm.ModoSeleccion) bordeNav.Visibility = Visibility.Collapsed;
        raiz.Children.Add(bordeNav);

        // ----- cabecera: título, ámbito, finalidad y «Nuevo…» arriba a la derecha -----
        var cabeceraPanel = new DockPanel { Margin = new Thickness(18, 12, 18, 8) };
        var nuevo = new Button { Style = (Style)FindResource("Boton.Primario"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        nuevo.SetBinding(ContentProperty, nameof(_vm.TextoNuevo));
        nuevo.SetBinding(ToolTipProperty, TeclaExtension.Enlace(OperativasMantenimiento.Nuevo, "Crea un registro nuevo en este mantenimiento (en una tabla, una fila nueva al final)"));
        nuevo.SetBinding(Button.CommandProperty, nameof(_vm.NuevoCommand));
        nuevo.SetBinding(VisibilityProperty, new Binding(nameof(_vm.PuedeCrear)) { Converter = new VisibleSiConverterLocal() });
        DockPanel.SetDock(nuevo, Dock.Right);
        cabeceraPanel.Children.Add(nuevo);
        var cabecera = new StackPanel();
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        var titulo = new TextBlock { Style = (Style)FindResource("Texto.TituloPantalla"), VerticalAlignment = VerticalAlignment.Center };
        titulo.SetBinding(TextBlock.TextProperty, nameof(_vm.TituloProveedor));
        var ambito = new Border
        {
            Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(8, 2, 8, 2), CornerRadius = (CornerRadius)FindResource("Radio.Pastilla"), VerticalAlignment = VerticalAlignment.Center,
            Background = (Brush)FindResource("Pincel.AzulSuave"), BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(1)
        };
        var textoAmbito = new TextBlock { FontSize = (double)FindResource("Letra.Pequena") };
        textoAmbito.SetBinding(TextBlock.TextProperty, nameof(_vm.TextoAmbito));
        ambito.Child = textoAmbito;
        ambito.SetBinding(ToolTipProperty, nameof(_vm.AyudaAmbito));
        fila.Children.Add(titulo);
        fila.Children.Add(ambito);
        cabecera.Children.Add(fila);
        var finalidad = new TextBlock { Style = (Style)FindResource("Texto.Apagado"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap };
        finalidad.SetBinding(TextBlock.TextProperty, nameof(_vm.FinalidadProveedor));
        cabecera.Children.Add(finalidad);
        var bandaLectura = new Border
        {
            Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(10, 6, 10, 6), CornerRadius = (CornerRadius)FindResource("Radio.Panel"),
            Background = (Brush)FindResource("Pincel.AvisoSuave"), BorderBrush = (Brush)FindResource("Pincel.AvisoBorde"), BorderThickness = new Thickness(1)
        };
        var textoLectura = new TextBlock { TextWrapping = TextWrapping.Wrap };
        textoLectura.SetBinding(TextBlock.TextProperty, new Binding(nameof(_vm.MotivoSoloLectura)) { StringFormat = "Solo consulta: {0}" });
        bandaLectura.Child = textoLectura;
        bandaLectura.SetBinding(VisibilityProperty, new Binding(nameof(_vm.SoloLectura)) { Converter = new VisibleSiConverterLocal() });
        cabecera.Children.Add(bandaLectura);
        cabeceraPanel.Children.Add(cabecera);
        var bordeCabecera = new Border { BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(0, 0, 0, 1), Child = cabeceraPanel };
        DockPanel.SetDock(bordeCabecera, Dock.Top);
        raiz.Children.Add(bordeCabecera);

        // ----- pie: cruza todo el cuerpo (Guardar y Descartar valen para la ficha con sus tablas o para la tabla editable) -----
        var pie = new Border { Style = (Style)FindResource("Barra.Pie") };
        var piePanel = new DockPanel();
        var guardar = new Button { Content = "Guardar", Style = (Style)FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0) };
        TeclaEnBoton.SetOperativa(guardar, OperativasPlataforma.Guardar);
        guardar.SetBinding(ToolTipProperty, TeclaExtension.Enlace(OperativasPlataforma.Guardar, "Guarda los cambios: los del registro y los de sus tablas, o todas las filas de la tabla"));
        guardar.SetBinding(Button.CommandProperty, nameof(_vm.GuardarCommand));
        var descartar = new Button { Content = "Cancelar", Margin = new Thickness(8, 0, 0, 0) };
        descartar.SetBinding(ToolTipProperty, TeclaExtension.Enlace(OperativasMantenimiento.Descartar, "Vuelve a los valores guardados"));
        descartar.SetBinding(Button.CommandProperty, nameof(_vm.DescartarCommand));
        DockPanel.SetDock(guardar, Dock.Right);
        DockPanel.SetDock(descartar, Dock.Right);
        piePanel.Children.Add(guardar);
        piePanel.Children.Add(descartar);
        // «Auto» actúa sobre los campos en edición: va en el pie con Guardar (criterio de UI del propietario; plataforma/mantenimiento 2026-11-18).
        var auto = new Button { Content = "Auto", Margin = new Thickness(0, 0, 12, 0) };
        auto.SetBinding(Button.CommandProperty, nameof(_vm.AutoCommand));
        auto.SetBinding(ToolTipProperty, nameof(_vm.AyudaAuto));
        ToolTipService.SetShowOnDisabled(auto, true);
        auto.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayAuto)) { Converter = new VisibleSiConverterLocal() });
        DockPanel.SetDock(auto, Dock.Left);
        piePanel.Children.Add(auto);
        var cambios = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold };
        cambios.SetBinding(TextBlock.TextProperty, nameof(_vm.TextoCambios));
        piePanel.Children.Add(cambios);
        pie.Child = piePanel;
        DockPanel.SetDock(pie, Dock.Bottom);
        _pie = pie;
        raiz.Children.Add(pie);

        // ----- lista y ficha -----
        var cuerpo = new Grid();
        cuerpo.ColumnDefinitions.Add(_columnaLista);
        cuerpo.ColumnDefinitions.Add(_columnaDivisor);
        cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 360 });

        var panelLista = new DockPanel();
        var barraLista = new DockPanel { Margin = new Thickness(12, 10, 12, 8) };
        var recuento = new TextBlock { Style = (Style)FindResource("Texto.Apagado"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        recuento.SetBinding(TextBlock.TextProperty, nameof(_vm.Recuento));
        DockPanel.SetDock(recuento, Dock.Right);
        barraLista.Children.Add(recuento);
        var filtro = new TextBox { ToolTip = "Filtra la lista por cualquiera de sus columnas" };
        filtro.SetBinding(TextBox.TextProperty, new Binding(nameof(_vm.Filtro)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        barraLista.Children.Add(ConMarca(filtro, "Filtrar"));
        DockPanel.SetDock(barraLista, Dock.Top);
        panelLista.Children.Add(barraLista);
        var estado = new VistaEstado { Content = _tabla, Titulo = "No se han podido leer los datos" };
        estado.SetBinding(VistaEstado.EstadoProperty, nameof(_vm.Estado));
        estado.SetBinding(VistaEstado.MensajeProperty, nameof(_vm.MensajeEstado));
        estado.TextoAccion = "Reintentar";
        estado.SetBinding(VistaEstado.ComandoAccionProperty, nameof(_vm.ReintentarCommand));
        panelLista.Children.Add(estado);
        var bordeLista = new Border { BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(0, 0, 1, 0), Child = panelLista };
        Grid.SetColumn(bordeLista, 0);
        cuerpo.Children.Add(bordeLista);
        var divisor = new GridSplitter { Width = 6, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ToolTip = "Arrastra para repartir el ancho entre la lista y la ficha (← → con el teclado)" };
        Grid.SetColumn(divisor, 1);
        cuerpo.Children.Add(divisor);

        var panelEditor = new DockPanel();
        var cabEditor = new DockPanel { Margin = new Thickness(18, 12, 18, 6) };
        DockPanel.SetDock(_botonAcciones, Dock.Right);
        cabEditor.Children.Add(_botonAcciones);
        var titulos = new StackPanel();
        var tituloRegistro = new TextBlock { Style = (Style)FindResource("Texto.Titulo"), TextTrimming = TextTrimming.CharacterEllipsis };
        tituloRegistro.SetBinding(TextBlock.TextProperty, nameof(_vm.TituloRegistro));
        var subtitulo = new TextBlock { Style = (Style)FindResource("Texto.Apagado") };
        subtitulo.SetBinding(TextBlock.TextProperty, nameof(_vm.SubtituloRegistro));
        titulos.Children.Add(tituloRegistro);
        titulos.Children.Add(subtitulo);
        cabEditor.Children.Add(titulos);
        DockPanel.SetDock(cabEditor, Dock.Top);
        panelEditor.Children.Add(cabEditor);
        var resumen = ResumenErrores();
        DockPanel.SetDock(resumen, Dock.Top);
        panelEditor.Children.Add(resumen);
        _desplazamientoFicha = new ScrollViewer { Content = _editor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        panelEditor.Children.Add(_desplazamientoFicha);
        panelEditor.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayRegistro)) { Converter = new VisibleSiConverterLocal() });
        Grid.SetColumn(panelEditor, 2);
        cuerpo.Children.Add(panelEditor);
        _cuerpo = cuerpo;

        // ----- tabla editable: ocupa el sitio de la lista y la ficha -----
        var zonaTabla = new DockPanel();
        var resumenTabla = ResumenErrores();
        DockPanel.SetDock(resumenTabla, Dock.Top);
        zonaTabla.Children.Add(resumenTabla);
        var estadoTabla = new VistaEstado { Content = _zonaTablaPrincipal, Titulo = "No se han podido leer los datos" };
        estadoTabla.SetBinding(VistaEstado.EstadoProperty, nameof(_vm.Estado));
        estadoTabla.SetBinding(VistaEstado.MensajeProperty, nameof(_vm.MensajeEstado));
        estadoTabla.TextoAccion = "Reintentar";
        estadoTabla.SetBinding(VistaEstado.ComandoAccionProperty, nameof(_vm.ReintentarCommand));
        zonaTabla.Children.Add(estadoTabla);
        _zonaTabla = zonaTabla;

        // Proveedor con vista propia (Atajos de teclado): su vista ocupa el sitio de la lista y la ficha.
        var propia = new ContentControl { Focusable = false };
        propia.SetBinding(ContentProperty, nameof(_vm.VistaPropia));
        propia.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayVistaPropia)) { Converter = new VisibleSiConverterLocal() });
        // Pestañas de la ficha (propietario 2026-12-31): la ficha de siempre y, detrás, los mantenimientos con vista propia que se ven en ella.
        var pestanasFicha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 4, 12, 0) };
        AutomationPropertiesNombre(pestanasFicha, "Pestañas de la ficha");
        _pestanasFicha = pestanasFicha;
        _vm.PestanasFicha.CollectionChanged += (_, _) => PintarPestanasFicha();
        var bordePestanas = new Border { BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(0, 0, 0, 1), Child = pestanasFicha };
        bordePestanas.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayPestanasFicha)) { Converter = new VisibleSiConverterLocal() });
        DockPanel.SetDock(bordePestanas, Dock.Top);
        raiz.Children.Add(bordePestanas);
        var propiaPestana = new ContentControl { Focusable = false };
        propiaPestana.SetBinding(ContentProperty, nameof(_vm.VistaPestana));
        propiaPestana.SetBinding(VisibilityProperty, new Binding(nameof(_vm.EnPestanaPropia)) { Converter = new VisibleSiConverterLocal() });

        var zona = new Grid();
        zona.Children.Add(cuerpo);
        zona.Children.Add(zonaTabla);
        zona.Children.Add(propia);
        zona.Children.Add(propiaPestana);
        raiz.Children.Add(zona);
        return raiz;
    }

    /// <summary>Rótulo de un área: flecha de plegar, nombre y cuántas entradas tiene.</summary>
    private FrameworkElement EntradaArea()
    {
        var panel = new DockPanel { Margin = new Thickness(0, 6, 0, 0), Background = Brushes.Transparent };
        panel.SetBinding(ToolTipProperty, nameof(EntradaNavegacion.Ayuda));
        var flecha = new TextBlock { Width = 14, Foreground = (Brush)FindResource("Pincel.Apagado"), VerticalAlignment = VerticalAlignment.Center };
        flecha.SetBinding(TextBlock.TextProperty, new Binding(nameof(EntradaNavegacion.Plegada)) { Converter = new TextoSiConverterLocal("▸", "▾") });
        DockPanel.SetDock(flecha, Dock.Left);
        panel.Children.Add(flecha);
        var recuento = new TextBlock { Foreground = (Brush)FindResource("Pincel.Apagado"), FontSize = (double)FindResource("Letra.Pequena"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        recuento.SetBinding(TextBlock.TextProperty, nameof(EntradaNavegacion.Recuento));
        DockPanel.SetDock(recuento, Dock.Right);
        panel.Children.Add(recuento);
        var texto = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pincel.Texto2"), TextTrimming = TextTrimming.CharacterEllipsis };
        texto.SetBinding(TextBlock.TextProperty, nameof(EntradaNavegacion.Texto));
        panel.Children.Add(texto);
        return panel;
    }

    /// <summary>Un mantenimiento del área, sangrado, con la marca «consulta» si es de solo consulta.</summary>
    private FrameworkElement EntradaMantenimiento()
    {
        var panel = new DockPanel { Margin = new Thickness(14, 0, 0, 0) };
        panel.SetBinding(ToolTipProperty, nameof(EntradaNavegacion.Ayuda));
        var marca = new Border
        {
            Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(6, 0, 6, 0), CornerRadius = (CornerRadius)FindResource("Radio.Pastilla"),
            Background = (Brush)FindResource("Pincel.Fondo2"), VerticalAlignment = VerticalAlignment.Center,
        };
        var textoMarca = new TextBlock { FontSize = (double)FindResource("Letra.Pequena"), Foreground = (Brush)FindResource("Pincel.Apagado") };
        textoMarca.SetBinding(TextBlock.TextProperty, nameof(EntradaNavegacion.Etiqueta));
        marca.Child = textoMarca;
        marca.SetBinding(VisibilityProperty, new Binding(nameof(EntradaNavegacion.Etiqueta)) { Converter = new VisibleSiConverterLocal() });
        DockPanel.SetDock(marca, Dock.Right);
        panel.Children.Add(marca);
        var texto = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        texto.SetBinding(TextBlock.TextProperty, nameof(EntradaNavegacion.Texto));
        panel.Children.Add(texto);
        return panel;
    }

    private Border ResumenErrores()
    {
        var resumen = new Border
        {
            Margin = new Thickness(18, 4, 18, 4), Padding = new Thickness(10, 6, 10, 6), CornerRadius = (CornerRadius)FindResource("Radio.Panel"),
            Background = (Brush)FindResource("Pincel.RojoSuave"), BorderBrush = (Brush)FindResource("Pincel.RojoBorde"), BorderThickness = new Thickness(1)
        };
        var erroresLista = new ItemsControl();
        erroresLista.SetBinding(ItemsControl.ItemsSourceProperty, nameof(_vm.ResumenErrores));
        erroresLista.ItemTemplate = Plantilla(_ =>
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Pincel.RojoError") };
            t.SetBinding(TextBlock.TextProperty, new Binding());
            return t;
        });
        resumen.Child = erroresLista;
        resumen.SetBinding(VisibilityProperty, new Binding(nameof(_vm.HayErrores)) { Converter = new VisibleSiConverterLocal() });
        return resumen;
    }

    /// <summary>Texto de ayuda dentro de una caja vacía (la marca de agua de la maqueta): desaparece en cuanto se escribe.</summary>
    private FrameworkElement ConMarca(TextBox caja, string? marca, bool derecha = false)
    {
        if (string.IsNullOrWhiteSpace(marca)) return caja;
        var rejilla = new Grid();
        rejilla.Children.Add(caja);
        var texto = new TextBlock
        {
            Text = marca, IsHitTestVisible = false, Foreground = (Brush)FindResource("Pincel.Apagado2"), Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = derecha ? HorizontalAlignment.Right : HorizontalAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        texto.SetBinding(VisibilityProperty, new Binding(nameof(TextBox.Text)) { Source = caja, Converter = new VisibleSiConverterLocal(invertir: true) });
        rejilla.Children.Add(texto);
        return rejilla;
    }

    private static DataTemplate Plantilla(Func<object?, FrameworkElement> crear) => PlantillaCodigo.Crear(crear);

    /// <summary>
    /// Fila de pestañas de la ficha: una tecla por pestaña; la elegida va en negrita y subrayada, tenga o no el foco (una lista dejaba de marcarla al
    /// cambiar de mantenimiento).
    /// </summary>
    private void PintarPestanasFicha()
    {
        _pestanasFicha.Children.Clear();
        for (var i = 0; i < _vm.PestanasFicha.Count; i++)
        {
            var (indice, pestana, elegida) = (i, _vm.PestanasFicha[i], i == _vm.PestanaFicha);
            var rotulo = new TextBlock { Text = pestana.Titulo, FontWeight = elegida ? FontWeights.Bold : FontWeights.Normal, Foreground = (Brush)FindResource(elegida ? "Pincel.Tinta" : "Pincel.Apagado") };
            var borde = new Border
            {
                Child = rotulo, Padding = new Thickness(8, 6, 8, 5), Margin = new Thickness(0, 0, 6, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true,
                BorderThickness = new Thickness(0, 0, 0, 3), BorderBrush = elegida ? (Brush)FindResource("Pincel.Marino") : Brushes.Transparent, ToolTip = pestana.Ayuda,
            };
            AutomationPropertiesNombre(borde, pestana.Titulo);
            borde.MouseLeftButtonUp += (_, _) => _vm.PestanaFicha = indice;
            borde.KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { _vm.PestanaFicha = indice; e.Handled = true; } };
            _pestanasFicha.Children.Add(borde);
        }
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(PantallaMantenimientoVM.Columnas):
                ReconstruirColumnas();
                break;
            case nameof(PantallaMantenimientoVM.Acciones):
            case nameof(PantallaMantenimientoVM.HayRegistro):
            case nameof(PantallaMantenimientoVM.PuedeBorrar):
                ReconstruirAcciones();
                ActualizarZonas();
                break;
            case nameof(PantallaMantenimientoVM.EsLista):
                // La lista toma el ancho que piden sus columnas (las de ancho libre, 200), entre 420 y 640 (entre 360 y 420 con tablas hijas): con 420
                // fijos, Nombre se quedaba en 60 px.
                _columnaLista.Width = _vm.EsLista ? new GridLength(Math.Clamp(_vm.Columnas.Sum(c => c.Ancho > 0 ? c.Ancho + 12 : 200) + 24, Math.Min(420, ListaMaxima() - 60), ListaMaxima())) : new GridLength(0);
                _columnaLista.MinWidth = _vm.EsLista ? 260 : 0;
                _columnaDivisor.Width = new GridLength(_vm.EsLista ? 6 : 0);
                break;
            case nameof(PantallaMantenimientoVM.Conexion):
                RefrescarBanda();
                break;
            case nameof(PantallaMantenimientoVM.Proveedor):
                // Otro mantenimiento empieza arriba, no donde se quedó la ficha anterior.
                _desplazamientoFicha?.ScrollToTop();
                break;
            case nameof(PantallaMantenimientoVM.EsTablaEditable):
            case nameof(PantallaMantenimientoVM.HayVistaPropia):
            case nameof(PantallaMantenimientoVM.EnPestanaPropia):
                ActualizarZonas();
                break;
            case nameof(PantallaMantenimientoVM.TablaPrincipal):
                PintarTablaPrincipal();
                ActualizarZonas();
                break;
            case nameof(PantallaMantenimientoVM.CampoEnfocado):
                if (_vm.CampoEnfocado is string c) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (_controles.TryGetValue(c, out var ctl)) ctl.Focus(); });
                break;
            case nameof(PantallaMantenimientoVM.SoloLectura):
            case nameof(PantallaMantenimientoVM.TablaDePestana):
                ProgramarReconstruccion();
                break;
            case nameof(PantallaMantenimientoVM.PestanaFicha):
            case nameof(PantallaMantenimientoVM.HayPestanasFicha):
                PintarPestanasFicha();
                break;
            case nameof(PantallaMantenimientoVM.CuentasSinAsignar):
                RefrescarRotulosPestana();
                break;
        }
    }

    /// <summary>
    /// Con tablas hijas en la ficha, la lista no pasa de 420 px para que quepan: con 640 la plantilla de Tipos de activo se salía y con 520 sus
    /// desplegables se quedaban en 72 px (ensayos del 2026-11-29). La lista se ensancha con el divisor.
    /// </summary>
    private double ListaMaxima() => _vm.Proveedor is { } p && _vm.Servicio.HijasDe(p).Count > 0 ? 420 : 640;

    /// <summary>Qué se ve: la lista con la ficha, la tabla editable o la vista propia; el pie, si hay algo que guardar.</summary>
    private void ActualizarZonas()
    {
        var propia = _vm.HayVistaPropia || _vm.EnPestanaPropia;
        var tabla = !propia && _vm.EsTablaEditable;
        var cuerpoVisible = !propia && !tabla;
        // Una DataGrid que estuvo oculta reparte mal las columnas en estrella al volver (quedaban de 10 px en Tipos de activo): se rehacen.
        if (cuerpoVisible && _cuerpo.Visibility != Visibility.Visible) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ReconstruirColumnas);
        _cuerpo.Visibility = cuerpoVisible ? Visibility.Visible : Visibility.Collapsed;
        _zonaTabla.Visibility = tabla ? Visibility.Visible : Visibility.Collapsed;
        _pie.Visibility = !propia && (tabla || _vm.HayRegistro) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ReconstruirColumnas()
    {
        _tabla.Columns.Clear();
        var enProporcion = ListaMaxima() < 640;
        for (var i = 0; i < _vm.Columnas.Count; i++)
        {
            var c = _vm.Columnas[i];
            var col = new DataGridTextColumn
            {
                Header = c.Titulo,
                Binding = new Binding($"{nameof(FilaRegistro.Celdas)}[{i}]"),
                // Las de ancho propio, a la medida de su contenido (con ese ancho como mínimo); las demás se reparten lo que queda.
                // Se reparten el ancho de la lista en proporción al que pide cada una (las de ancho libre, como 200): caben siempre, sin barra horizontal.
                // Sin tablas hijas, las de ancho propio van a la medida de su contenido y las demás se reparten lo que queda; con tablas hijas (lista
                // de 420 px como mucho) todas se reparten el ancho en proporción al que piden, para que no salga barra horizontal.
                Width = enProporcion ? new DataGridLength(c.Ancho > 0 ? c.Ancho : 200, DataGridLengthUnitType.Star)
                    : c.Ancho > 0 ? new DataGridLength(1, DataGridLengthUnitType.Auto) : new DataGridLength(1, DataGridLengthUnitType.Star),
                MinWidth = enProporcion ? 44 : c.Ancho > 0 ? c.Ancho : 120,
                ElementStyle = (Style)FindResource(c.Derecha ? "Texto.Celda.Importe" : "Texto.Celda"),
                SortMemberPath = $"{nameof(FilaRegistro.Celdas)}[{i}]"
            };
            TablaProConta.SetClave(col, c.Clave);
            _tabla.Columns.Add(col);
        }
    }

    /// <summary>
    /// «Acciones ▾» de la ficha (con las acciones del mantenimiento y «Borrar») y la tecla de cada acción, que el operador puede asignar en
    /// Atajos de teclado (plataforma/mantenimiento 2026-11-29 14:20).
    /// </summary>
    private void ReconstruirAcciones()
    {
        _botonAcciones.Visibility = _vm.HayRegistro && (_vm.Acciones.Count > 0 || _vm.PuedeBorrar) ? Visibility.Visible : Visibility.Collapsed;
        foreach (var a in _atajosAcciones) InputBindings.Remove(a);
        _atajosAcciones.Clear();
        if (_vm.Proveedor is not { } p || _vm.ModoSeleccion) return;
        foreach (var a in _vm.Acciones)
        {
            var atajo = new Atajo(OperativasMantenimiento.IdAccion(p.Clave, a.Clave), new ComandoDelegado(() => EjecutarAccion(a.Clave), () => PuedeEjecutarAccion(a.Clave)));
            _atajosAcciones.Add(atajo);
            InputBindings.Add(atajo);
        }
    }

    /// <summary>Una acción con su tecla: sobre el registro de la ficha o, en una tabla editable, sobre la fila con el foco.</summary>
    private void EjecutarAccion(string clave)
    {
        if (_vm.EsTablaEditable) { if (FilaConFoco() is { } f) _ = _vm.AccionFilaAsync(f, clave); }
        else _vm.AccionCommand.Execute(clave);
    }

    private bool PuedeEjecutarAccion(string clave) => _vm.EsTablaEditable ? FilaConFoco() is { EsNueva: false } : _vm.AccionCommand.CanExecute(clave);

    private ContextMenu MenuAcciones()
    {
        var menu = new ContextMenu();
        if (!_vm.HayRegistro) return menu;
        var proveedor = _vm.Proveedor?.Clave ?? "";
        foreach (var a in _vm.Acciones)
            menu.Items.Add(new MenuItem
            {
                Header = a.Texto, ToolTip = a.Ayuda, Command = _vm.AccionCommand, CommandParameter = a.Clave,
                InputGestureText = CatalogoAtajos.Actual.Tecla(OperativasMantenimiento.IdAccion(proveedor, a.Clave)),
            });
        if (_vm.PuedeBorrar)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem
            {
                Header = "Borrar", ToolTip = "Borra el registro si nada lo usa", Command = _vm.EliminarCommand,
                InputGestureText = CatalogoAtajos.Actual.Tecla(OperativasMantenimiento.Borrar),
            });
        }
        return menu;
    }

    private void AbrirMenuAcciones()
    {
        var menu = MenuAcciones();
        if (menu.Items.Count == 0) return;
        menu.PlacementTarget = _botonAcciones;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void ProgramarReconstruccion()
    {
        if (_reconstruirPendiente) return;
        _reconstruirPendiente = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { _reconstruirPendiente = false; ReconstruirEditor(); });
    }

    private readonly List<(TextBlock Rotulo, GrupoEdicion Grupo)> _rotulosPestana = [];

    /// <summary>
    /// Compone la ficha (plataforma/mantenimiento 2026-11-18 y 2026-11-29 14:20): un grupo es el formulario directo; de dos a tres, secciones
    /// plegables; con cuatro o más, pestañas. En cada grupo, los parámetros alineados y las cuentas en una tabla con su nombre y su estado.
    /// Debajo, las tablas hijas del registro.
    /// </summary>
    private void ReconstruirEditor()
    {
        _editor.Children.Clear();
        _controles.Clear();
        _rotulosPestana.Clear();
        Soltar(_tablas.Keys.Where(t => t != _vm.TablaPrincipal).ToList());
        var varios = _vm.Grupos.Count > 1;
        _banda = null;
        if (_vm.Conexion is not null) { _banda = new Border(); RefrescarBanda(); _editor.Children.Add(_banda); }
        TabControl? pestanas = null;
        if (_vm.UsaPestanas)
        {
            pestanas = new TabControl { Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(0, 1, 0, 0), Template = PlantillaPestanas() };
            _editor.Children.Add(pestanas);
        }
        foreach (var g in _vm.Grupos)
        {
            var contenido = Contenido(g);
            if (pestanas is not null)
            {
                var rotulo = new TextBlock { Text = RotuloPestana(g) };
                _rotulosPestana.Add((rotulo, g));
                pestanas.Items.Add(new TabItem { Header = rotulo, Content = contenido, ToolTip = AyudaPestana(g) });
            }
            else if (g.Definicion is { Plegado: false } d && (_vm.SoloApartados || d.Acciones.Count > 0))
                _editor.Children.Add(Apartado(g, contenido));
            else if (varios || g.Definicion is { Plegado: true })
                _editor.Children.Add(new Expander
                {
                    Header = CabeceraApartado(g, plegable: true), IsExpanded = g.Definicion is not { Plegado: true }, Content = ConDescripcion(g, contenido),
                    Margin = new Thickness(0, g.Definicion is { Plegado: true } ? 18 : 6, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                });
            else
                _editor.Children.Add(contenido);
        }
        if (pestanas is not null)
        {
            pestanas.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, new Binding(nameof(_vm.Pestana)) { Mode = BindingMode.TwoWay });
            if (pestanas.SelectedIndex < 0) pestanas.SelectedIndex = 0;
        }
        // Con pestañas en la ficha: la de siempre lleva el formulario y sus tablas hijas; la de una tabla, solo esa tabla.
        if (_vm.TablaDePestana is { } clavePestana)
        {
            _editor.Children.Clear();
            foreach (var hija in _vm.Hijas.Where(h => h.Proveedor.Clave == clavePestana)) _editor.Children.Add(SeccionHija(hija));
        }
        else
            foreach (var hija in _vm.Hijas.Where(h => !_vm.EsTablaDePestana(h))) _editor.Children.Add(SeccionHija(hija));
        if (_vm.CampoEnfocado is string enfocar && _controles.TryGetValue(enfocar, out var ctl)) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ctl.Focus());
    }

    /// <summary>
    /// Como la del tema, pero los rótulos pasan a otra fila si no caben: con el contador «(n)» la última pestaña se cortaba en un panel
    /// estrecho (ensayo del 2026-11-18).
    /// </summary>
    private static ControlTemplate PlantillaPestanas() => (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate TargetType=\"TabControl\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
        "<DockPanel><Border DockPanel.Dock=\"Top\" BorderBrush=\"{DynamicResource Pincel.Linea}\" BorderThickness=\"0,0,0,1\">" +
        "<WrapPanel IsItemsHost=\"True\" Margin=\"0\" /></Border>" +
        "<ContentPresenter ContentSource=\"SelectedContent\" Margin=\"{TemplateBinding Padding}\" /></DockPanel></ControlTemplate>");

    private Border? _banda;

    /// <summary>
    /// Banda del estado de la conexión, arriba de la ficha de una integración (plataforma/mantenimiento/estado-conexion-integraciones 2026-11-29 16:52, como
    /// Avaibook en la maqueta de Parámetros y tablas): un punto del color del estado, el estado, su detalle y «Probar la conexión».
    /// </summary>
    private void RefrescarBanda()
    {
        if (_banda is null || _vm.Conexion is not { } estado) return;
        var (color, fondo, borde) = estado.Nivel switch
        {
            NivelConexion.Correcta => ("Pincel.Verde", "Pincel.VerdeSuave", "Pincel.VerdeBorde"),
            NivelConexion.Fallida => ("Pincel.Rojo", "Pincel.RojoSuave", "Pincel.RojoBorde"),
            NivelConexion.SinProbar => ("Pincel.Ambar", "Pincel.AmbarSuave", "Pincel.Linea"),
            _ => ("Pincel.Apagado", "Pincel.Fondo2", "Pincel.Linea"),
        };
        _banda.Background = (Brush)FindResource(fondo);
        _banda.BorderBrush = (Brush)FindResource(borde);
        _banda.BorderThickness = new Thickness(1);
        _banda.CornerRadius = new CornerRadius(6);
        _banda.Padding = new Thickness(12, 10, 12, 10);
        _banda.Margin = new Thickness(0, 8, 0, 6);
        var rejilla = new Grid();
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rejilla.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 10, Height = 10, Fill = (Brush)FindResource(color), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 10, 0),
        });
        var textos = new StackPanel();
        textos.Children.Add(new TextBlock { Text = estado.Titulo, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pincel.Tinta") });
        textos.Children.Add(new TextBox
        {
            // Se puede seleccionar y copiar (criterio de UI: un mensaje de resultado deja copiar su contenido).
            // Estilo vacío: sin él, el del tema le pone fondo y borde de campo.
            Style = new Style(typeof(TextBox)),
            Text = estado.Detalle, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),

            TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Pincel.Texto2"), FontSize = (double)FindResource("Letra.Pequena"), Margin = new Thickness(-2, 2, 0, 0),
        });
        Grid.SetColumn(textos, 1);
        rejilla.Children.Add(textos);
        if (_vm.AccionConexion is { } accion)
        {
            var boton = new Button
            {
                Content = accion.Texto, ToolTip = accion.Ayuda, Command = _vm.AccionCommand, CommandParameter = accion.Clave, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
            };
            AutomationPropertiesNombre(boton, accion.Texto);
            Grid.SetColumn(boton, 2);
            rejilla.Children.Add(boton);
        }
        AutomationPropertiesNombre(_banda, $"Estado de la conexión: {estado.Titulo}");
        _banda.Child = rejilla;
    }

    /// <summary>Apartado con su título siempre a la vista (Configuración general por temas, Cuenta de correo): no se pliega.</summary>
    private FrameworkElement Apartado(GrupoEdicion g, FrameworkElement contenido)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        panel.Children.Add(new Border
        {
            BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 6),
            Child = CabeceraApartado(g, plegable: false),
        });
        panel.Children.Add(ConDescripcion(g, contenido));
        return panel;
    }

    /// <summary>
    /// Cabecera de un apartado: el título; en uno plegado, su resumen en gris; y a la derecha los botones de sus acciones (p. ej. «Probar envío»), que siguen
    /// también en «Acciones ▾».
    /// </summary>
    private FrameworkElement CabeceraApartado(GrupoEdicion g, bool plegable)
    {
        var rejilla = new Grid();
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rejilla.Children.Add(new TextBlock { Text = g.Titulo, Style = (Style)FindResource("Texto.Seccion"), VerticalAlignment = VerticalAlignment.Center });
        if (plegable && g.Definicion is { Plegado: true, Resumen: { } resumir } && _vm.RegistroEnEdicion is { } r && resumir(r) is { Length: > 0 } resumen)
        {
            var hint = new TextBlock
            {
                Text = resumen, Foreground = (Brush)FindResource("Pincel.Apagado"), FontSize = (double)FindResource("Letra.Pequena"), Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = "Haz clic en el título para ver y cambiar estos datos",
            };
            Grid.SetColumn(hint, 1);
            rejilla.Children.Add(hint);
        }
        if (g.Definicion is { Acciones.Count: > 0 } def)
        {
            var botones = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var clave in def.Acciones)
                if (_vm.Acciones.FirstOrDefault(a => a.Clave == clave) is { } accion)
                {
                    var b = new Button
                    {
                        Content = accion.Texto, ToolTip = accion.Ayuda, Command = _vm.AccionCommand, CommandParameter = accion.Clave, Style = (Style)FindResource("Boton.Pequeno"),
                        Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    };
                    AutomationPropertiesNombre(b, accion.Texto);
                    botones.Children.Add(b);
                }
            Grid.SetColumn(botones, 2);
            rejilla.Children.Add(botones);
        }
        return rejilla;
    }

    /// <summary>El contenido del apartado con su texto explicativo encima, si lo tiene.</summary>
    private FrameworkElement ConDescripcion(GrupoEdicion g, FrameworkElement contenido)
    {
        if (g.Definicion?.Descripcion is not { Length: > 0 } texto) return contenido;
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = texto, Foreground = (Brush)FindResource("Pincel.Texto2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), MaxWidth = 720,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        panel.Children.Add(contenido);
        return panel;
    }

    private static string RotuloPestana(GrupoEdicion g)
 => g.CuentasSinAsignar > 0 ? $"{g.Titulo} ({g.CuentasSinAsignar})" : g.Titulo;
    private static string AyudaPestana(GrupoEdicion g) => g.CuentasSinAsignar > 0
        ? $"{g.Titulo}: {(g.CuentasSinAsignar == 1 ? "1 cuenta sin asignar" : $"{g.CuentasSinAsignar} cuentas sin asignar")}. «Auto» propone las habituales."
        : $"Parámetros y cuentas de {g.Titulo.ToLowerInvariant()}";

    private void RefrescarRotulosPestana()
    {
        foreach (var (rotulo, g) in _rotulosPestana) { rotulo.Text = RotuloPestana(g); if (rotulo.Parent is TabItem t) t.ToolTip = AyudaPestana(g); }
    }

    /// <summary>Un grupo: sus parámetros (formulario alineado) y, debajo, la tabla de sus cuentas.</summary>
    private FrameworkElement Contenido(GrupoEdicion g)
    {
        var panel = new StackPanel();
        var parametros = g.Parametros;
        var cuentas = g.Cuentas;
        var ambos = parametros.Count > 0 && cuentas.Count > 0;
        if (parametros.Count > 0)
        {
            if (ambos) panel.Children.Add(Rotulo("Parámetros"));
            panel.Children.Add(Formulario(parametros));
        }
        if (cuentas.Count > 0)
        {
            if (ambos) panel.Children.Add(Rotulo("Cuentas"));
            panel.Children.Add(TablaCuentas(cuentas));
        }
        return panel;
    }

    /// <summary>
    /// Formulario alineado (maqueta v2, plataforma/mantenimiento 2026-11-29 14:20): una línea por campo, con la etiqueta en una columna fija a la
    /// izquierda y el campo con su ancho. Un campo con <see cref="CampoMantenimiento.NuevaFila"/> empieza un bloque nuevo: deja un poco más de aire
    /// encima (en Empresas, el domicilio fiscal, el certificado y el IBAN). Antes juntaba en una fila los campos entre dos «NuevaFila», pero con la
    /// etiqueta a la izquierda las del medio quedaban sueltas entre los campos (ensayo del 2026-11-29 en Empresas).
    /// </summary>
    private FrameworkElement Formulario(IReadOnlyList<CampoEdicionVM> parametros)
    {
        var rejilla = new Grid { Margin = new Thickness(0, 8, 0, 6) };
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColumnaEtiquetas) });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
        foreach (var c in parametros)
        {
            var fila = rejilla.RowDefinitions.Count;
            rejilla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var arriba = fila > 0 && c.Definicion.NuevaFila ? 12 : 0;
            if (c.Tipo != TipoCampo.Logico)
            {
                var etiqueta = Etiqueta(c);
                etiqueta.Margin = new Thickness(0, 6 + arriba, 12, 8);
                Grid.SetRow(etiqueta, fila);
                rejilla.Children.Add(etiqueta);
            }
            var campo = Bloque(c, ajustable: true);
            campo.Margin = new Thickness(0, arriba, 0, 10);
            Grid.SetRow(campo, fila);
            Grid.SetColumn(campo, 1);
            rejilla.Children.Add(campo);
        }
        return rejilla;
    }

    /// <summary>Etiqueta de la columna izquierda: en varias líneas si hace falta; la ayuda, al pasar el ratón, y la explicación, al hacer clic.</summary>
    private TextBlock Etiqueta(CampoEdicionVM c)
    {
        var etiqueta = new TextBlock
        {
            Text = c.Etiqueta, Foreground = (Brush)FindResource("Pincel.Texto2"), Margin = new Thickness(0, 6, 12, 8), TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top, DataContext = c,
        };
        etiqueta.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.AyudaEtiqueta));
        if (c.TieneExplicacion) HacerExplicable(etiqueta, c);
        return etiqueta;
    }

    /// <summary>
    /// El campo con su ancho (<paramref name="ajustable"/>: estrecha si no cabe), el botón de su acción al lado (<see cref="CampoMantenimiento.AccionJunto"/>)
    /// y, debajo, su nota (valor por defecto, bloqueo o significado pendiente).
    /// </summary>
    private FrameworkElement Bloque(CampoEdicionVM c, bool ajustable)
    {
        var ancho = Anchos.TryGetValue(c.Definicion.Ancho, out var a) ? a : Anchos["m"];
        var control = CrearControl(c, enTabla: false);
        _controles[c.Clave] = control;
        // Una marca de agua que no cabe en el campo se corta («las cuentas…»): entonces va en la nota, debajo.
        var marcaCabe = CabeMarca(c.Marca, ancho);
        var campo = Envolver(c, control, marcaCabe);
        Button? boton = null;
        // Acción del mantenimiento junto al campo (p. ej. «Probar el certificado con la AEAT»), además de en «Acciones».
        if (c.Definicion.AccionJunto is { } clave && _vm.Acciones.FirstOrDefault(x => x.Clave == clave) is { } accion)
            boton = new Button
            {
                Content = accion.Texto, ToolTip = accion.Ayuda, Command = _vm.AccionCommand, CommandParameter = accion.Clave, Style = (Style)FindResource("Boton.Pequeno"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            };
        var linea = new Grid();
        // El campo crece hasta su ancho y no más; si no cabe, estrecha (columna en estrella con máximo; la última recoge lo que sobra).
        linea.ColumnDefinitions.Add(ajustable
            ? new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = ancho }
            : new ColumnDefinition { Width = double.IsInfinity(ancho) ? new GridLength(Anchos["l"]) : new GridLength(ancho) });
        linea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (ajustable) linea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        linea.Children.Add(campo);
        if (boton is not null) { Grid.SetColumn(boton, 1); linea.Children.Add(boton); }
        var nota = string.Join(" ", new[] { c.Nota, !marcaCabe && c.Marca is { } m ? $"Vacío: {m}." : null }.Where(x => x is not null));
        if (nota.Length == 0) return linea;
        var bloque = new StackPanel { DataContext = c };
        bloque.Children.Add(linea);
        bloque.Children.Add(new TextBlock
        {
            Text = nota, FontSize = (double)FindResource("Letra.Pequena"), Foreground = (Brush)FindResource("Pincel.Apagado"), TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0), MaxWidth = ajustable ? 640 : Math.Min(ancho, 440), HorizontalAlignment = HorizontalAlignment.Left,
        });
        return bloque;
    }

    /// <summary>El control que edita el valor, el mismo en el formulario y en las celdas de una tabla editable.</summary>
    private Control CrearControl(CampoEdicionVM c, bool enTabla)
    {
        Control control;
        switch (c.Tipo)
        {
            case TipoCampo.Logico:
                var cb = new CheckBox { IsEnabled = !c.SoloLectura, VerticalAlignment = VerticalAlignment.Center };
                if (enTabla) cb.HorizontalAlignment = HorizontalAlignment.Center;
                else cb.Content = new TextBlock { Text = c.Etiqueta, TextWrapping = TextWrapping.Wrap };
                cb.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(CampoEdicionVM.Marcado)) { Mode = BindingMode.TwoWay, ValidatesOnNotifyDataErrors = true });
                if (!enTabla && c.TieneExplicacion && cb.Content is TextBlock textoCb) HacerExplicable(textoCb, c);
                control = cb;
                break;
            case TipoCampo.Secreto:
                // Sin enlace al texto: lo escrito pasa al modelo y lo guardado nunca vuelve a la pantalla.
                var pb = new PasswordBox { IsEnabled = !c.SoloLectura };
                if (c.Definicion.Longitud is int lp) pb.MaxLength = lp;
                pb.PasswordChanged += (_, _) => c.Texto = pb.Password;
                control = pb;
                break;
            case TipoCampo.Lista when c.EligeTercero:
                var campoTercero = new CampoBuscador { BuscarCommand = c.ElegirTerceroCommand, IsEnabled = !c.SoloLectura };
                campoTercero.SetBinding(CampoBuscador.TextoProperty, new Binding(nameof(CampoEdicionVM.TextoOpcion)) { Mode = BindingMode.OneWay, ValidatesOnNotifyDataErrors = true });
                control = campoTercero;
                break;
            case TipoCampo.Lista:
                var combo = new ComboBox { ItemsSource = c.Opciones, DisplayMemberPath = nameof(OpcionCampo.Texto), IsEnabled = !c.SoloLectura };
                combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(CampoEdicionVM.Opcion)) { Mode = BindingMode.TwoWay, ValidatesOnNotifyDataErrors = true });
                control = combo;
                break;
            case TipoCampo.ListaAbierta:
                // Se elige una opción o se escribe una nueva: el texto pasa al modelo, que lo convierte en la opción que coincide.
                var abierta = new ComboBox { ItemsSource = c.Opciones, DisplayMemberPath = nameof(OpcionCampo.Texto), IsEditable = true, IsTextSearchEnabled = true, IsEnabled = !c.SoloLectura };
                abierta.SetBinding(ComboBox.TextProperty, new Binding(nameof(CampoEdicionVM.Texto)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, ValidatesOnNotifyDataErrors = true });
                // Listas largas (los municipios de la AEAT, más de 8.000): el desplegable solo crea las filas que se ven.
                if (c.Opciones.Count > 200) abierta.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
                control = abierta;
                break;
            default:
                var estilo = c.Tipo switch
                {
                    TipoCampo.TextoLargo when !enTabla => "Campo.Multilinea",
                    TipoCampo.Codigo or TipoCampo.Cuenta => "Campo.Mono",
                    TipoCampo.Importe => "Campo.Importe",
                    // Campo.Importe formatea en euros: los demás números van a la derecha sin moneda.
                    TipoCampo.Entero or TipoCampo.Decimal or TipoCampo.Porcentaje => "Campo.Numero",
                    _ => "Campo"
                };
                var tb = new TextBox { Style = (Style)FindResource(estilo), IsReadOnly = c.SoloLectura };
                if (c.Tipo == TipoCampo.TextoLargo && !enTabla) { tb.AcceptsReturn = true; tb.TextWrapping = TextWrapping.Wrap; }
                if (c.Definicion.Longitud is int l && c.Tipo is not (TipoCampo.Entero or TipoCampo.Decimal or TipoCampo.Porcentaje or TipoCampo.Importe)) tb.MaxLength = l;
                if (c.SoloLectura) tb.Background = (Brush)FindResource("Pincel.Fondo2");
                tb.SetBinding(TextBox.TextProperty, new Binding(nameof(CampoEdicionVM.Texto)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, ValidatesOnNotifyDataErrors = true });
                control = tb;
                break;
        }
        control.DataContext = c;
        control.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.Ayuda));
        System.Windows.Automation.AutomationProperties.SetName(control, c.Definicion.Etiqueta);
        return control;
    }

    /// <summary>El control con lo que lo acompaña: la lupa de las cuentas y las referencias, o la marca de agua del valor por defecto.</summary>
    /// <summary>Si el texto de la marca cabe en un campo de ese ancho (unos 7 px por letra más el margen).</summary>
    private static bool CabeMarca(string? marca, double ancho) => marca is null || marca.Length * 7 + 24 <= ancho;

    private FrameworkElement Envolver(CampoEdicionVM c, Control control, bool conMarca = true)
    {
        FrameworkElement resultado;
        if (c.EsCuenta && control is TextBox cuenta)
            resultado = CampoSelector(c, cuenta, c.BuscarCuentaCommand, nameof(CampoEdicionVM.AyudaBuscarCuenta), c.PuedeBuscarCuenta, c.BuscarCuentaAsync, c.VaciarCuenta);
        else if (c.EsReferencia && control is TextBox referencia)
            resultado = CampoSelector(c, referencia, c.ElegirReferenciaCommand, nameof(CampoEdicionVM.AyudaElegirReferencia), c.PuedeElegirReferencia, c.ElegirReferenciaAsync, c.VaciarReferencia);
        else if (control is TextBox caja && c.Tipo != TipoCampo.TextoLargo)
            resultado = ConMarca(caja, conMarca ? c.Marca : null, derecha: c.Tipo is TipoCampo.Entero or TipoCampo.Decimal or TipoCampo.Porcentaje or TipoCampo.Importe);
        else resultado = control;
        resultado.DataContext = c;
        return resultado;
    }

    // ---------- tablas editables ----------

    /// <summary>Pinta la tabla editable del mantenimiento (patrón tabla): filtro y recuento arriba, y las filas en una tabla que se escribe.</summary>
    private void PintarTablaPrincipal()
    {
        Soltar(_tablas.Keys.Where(t => !_vm.Hijas.Contains(t)).ToList());
        if (_vm.TablaPrincipal is not { } tabla) { _zonaTablaPrincipal.Content = null; return; }
        var panel = new DockPanel();
        var barra = new DockPanel { Margin = new Thickness(18, 10, 18, 8) };
        var recuento = new TextBlock { Style = (Style)FindResource("Texto.Apagado"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        recuento.SetBinding(TextBlock.TextProperty, new Binding(nameof(TablaEditableVM.Recuento)) { Source = tabla });
        DockPanel.SetDock(recuento, Dock.Right);
        barra.Children.Add(recuento);
        var filtro = new TextBox { ToolTip = "Filtra las filas por cualquiera de sus columnas (las nuevas siempre se ven)", MaxWidth = 360, HorizontalAlignment = HorizontalAlignment.Left };
        filtro.SetBinding(TextBox.TextProperty, new Binding(nameof(TablaEditableVM.Filtro)) { Source = tabla, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        var cajaFiltro = ConMarca(filtro, "Filtrar las filas");
        cajaFiltro.HorizontalAlignment = HorizontalAlignment.Left;
        cajaFiltro.Width = 360;
        barra.Children.Add(cajaFiltro);
        DockPanel.SetDock(barra, Dock.Top);
        panel.Children.Add(barra);
        var contenido = new StackPanel { Margin = new Thickness(18, 0, 18, 18) };
        contenido.Children.Add(SitioTabla(tabla));
        if (tabla.PuedeAnadir) contenido.Children.Add(BotonAnadir(tabla));
        panel.Children.Add(new ScrollViewer { Content = contenido, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        _zonaTablaPrincipal.Content = panel;
    }

    /// <summary>Una tabla hija en la ficha: título, para qué sirve, sus filas y «Añadir…».</summary>
    private FrameworkElement SeccionHija(TablaEditableVM tabla)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        var cab = new DockPanel();
        var recuento = new TextBlock { Style = (Style)FindResource("Texto.Apagado"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 0) };
        recuento.SetBinding(TextBlock.TextProperty, new Binding(nameof(TablaEditableVM.Recuento)) { Source = tabla });
        DockPanel.SetDock(recuento, Dock.Right);
        cab.Children.Add(recuento);
        cab.Children.Add(new TextBlock { Text = tabla.Titulo, Style = (Style)FindResource("Texto.Seccion") });
        panel.Children.Add(cab);
        if (!string.IsNullOrWhiteSpace(tabla.Ayuda))
            panel.Children.Add(new TextBlock { Text = tabla.Ayuda, Style = (Style)FindResource("Texto.Apagado"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6) });
        if (tabla.Filas.Count > 10)
        {
            var filtro = new TextBox { ToolTip = "Filtra las filas por cualquiera de sus columnas" };
            filtro.SetBinding(TextBox.TextProperty, new Binding(nameof(TablaEditableVM.Filtro)) { Source = tabla, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            var caja = ConMarca(filtro, "Filtrar las filas");
            caja.Width = 300;
            caja.HorizontalAlignment = HorizontalAlignment.Left;
            caja.Margin = new Thickness(0, 0, 0, 6);
            panel.Children.Add(caja);
        }
        // Sin desplazamiento horizontal: dentro de uno, las columnas en estrella se quedaban en su mínimo (ensayo del 2026-11-29). La lista se limita
        // a 420 px cuando hay tablas hijas para que quepan.
        panel.Children.Add(SitioTabla(tabla));
        if (tabla.PuedeAnadir) panel.Children.Add(BotonAnadir(tabla));
        return panel;
    }

    private Button BotonAnadir(TablaEditableVM tabla)
    {
        var boton = new Button
        {
            Content = tabla.TextoAnadir, Style = (Style)FindResource("Boton.Pequeno"), Command = _vm.AnadirFilaCommand, CommandParameter = tabla,
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0),
        };
        boton.SetBinding(ToolTipProperty, TeclaExtension.Enlace(OperativasMantenimiento.AnadirFila, tabla.AyudaAnadir));
        return boton;
    }

    /// <summary>El sitio de una tabla: se vuelve a pintar cuando cambian sus filas (añadir, quitar, filtrar).</summary>
    private ContentControl SitioTabla(TablaEditableVM tabla)
    {
        // HorizontalContentAlignment: sin él, ContentControl deja la tabla a su ancho mínimo y las columnas en estrella no se reparten nada.
        var sitio = new ContentControl { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        TablaPintada? pintada = null;
        void Recompuesta(object? s, EventArgs e) => sitio.Content = PintarFilas(tabla, pintada!);
        void Anadida(object? s, FilaEditableVM f) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (pintada!.PrimeraCelda.TryGetValue(f, out var ctl)) { ctl.Focus(); ctl.BringIntoView(); } });
        pintada = new TablaPintada(sitio, Recompuesta, Anadida);
        Soltar([tabla]);
        _tablas[tabla] = pintada;
        tabla.Recompuesta += pintada.Recompuesta;
        tabla.FilaAnadida += pintada.Anadida;
        sitio.Content = PintarFilas(tabla, pintada);
        return sitio;
    }

    private void Soltar(IReadOnlyList<TablaEditableVM> tablas)
    {
        foreach (var t in tablas)
        {
            if (!_tablas.Remove(t, out var p)) continue;
            t.Recompuesta -= p.Recompuesta;
            t.FilaAnadida -= p.Anadida;
        }
    }

    /// <summary>
    /// Las filas de una tabla editable (plataforma/mantenimiento 2026-11-29 14:20): cabecera con las columnas y una fila de controles por
    /// registro; el menú «⋯» y el menú contextual de la fila llevan las acciones del mantenimiento y «Borrar la fila» (o «Quitar de aquí»).
    /// </summary>
    private FrameworkElement PintarFilas(TablaEditableVM tabla, TablaPintada pintada)
    {
        pintada.PrimeraCelda.Clear();
        var rejilla = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        // Columnas en estrella con el peso de su ancho: la tabla cabe en la ficha (antes, con anchos fijos, se salía por la derecha y el «⋯» no
        // se veía; ensayo del 2026-11-29); cada columna estrecha hasta un mínimo y crece hasta vez y media su ancho.
        var minimoTotal = 0.0;
        foreach (var col in tabla.Columnas)
        {
            var ancho = AnchosTabla.TryGetValue(col.Ancho, out var a) ? a : AnchosTabla["m"];
            if (double.IsInfinity(ancho)) ancho = 320;
            if (col.Tipo == TipoCampo.Cuenta || col.Referencia is not null) ancho += 28;
            if (col.Tipo == TipoCampo.Logico)
            {
                // 64 px: con 90, la casilla dejaba huecos a los lados que les faltaban a los desplegables.
                rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                minimoTotal += 64;
                continue;
            }
            // Los números pueden estrechar más que los textos y los desplegables, que se cortaban («VALOI», «Otra cu€»).
            var minimo = Math.Min(ancho, col.Tipo == TipoCampo.Cuenta || col.Referencia is not null ? 120
                : col.Tipo is TipoCampo.Entero or TipoCampo.Decimal or TipoCampo.Porcentaje ? 56 : 80);
            // Los desplegables y los textos se llevan más parte que los números (en la plantilla, el tipo de subcuenta se quedaba en 99 px).
            if (col.Tipo is TipoCampo.Lista or TipoCampo.ListaAbierta) ancho *= 1.6;
            else if (col.Tipo is TipoCampo.Entero or TipoCampo.Decimal or TipoCampo.Porcentaje) ancho *= 0.6;
            rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ancho, GridUnitType.Star), MinWidth = minimo });
            minimoTotal += minimo;
        }
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        rejilla.MinWidth = minimoTotal + 34;
        var columnas = tabla.Columnas.Count;

        rejilla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < columnas; i++)
        {
            var col = tabla.Columnas[i];
            var cabecera = new TextBlock
            {
                Text = col.Etiqueta + (col.Obligatorio ? " *" : ""), FontSize = (double)FindResource("Letra.Pequena"), FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("Pincel.Apagado"), Margin = new Thickness(2, 0, 8, 4), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 34, VerticalAlignment = VerticalAlignment.Bottom,
                ToolTip = string.IsNullOrWhiteSpace(col.Ayuda) ? col.Etiqueta : col.Etiqueta + Environment.NewLine + col.Ayuda,
                HorizontalAlignment = col.Tipo == TipoCampo.Logico ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            };
            Grid.SetColumn(cabecera, i);
            rejilla.Children.Add(cabecera);
        }
        var linea = new Border { BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(0, 0, 0, 1), IsHitTestVisible = false };
        Grid.SetColumnSpan(linea, columnas + 1);
        rejilla.Children.Add(linea);

        var visibles = tabla.Filas.Where(f => f.Visible).ToList();
        if (visibles.Count == 0)
        {
            rejilla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var vacia = new TextBlock
            {
                Text = tabla.Filas.Count == 0 ? (tabla.PuedeAnadir ? $"Sin filas. «{tabla.TextoAnadir}» para crear la primera." : "Sin filas.") : "Ninguna fila coincide con el filtro.",
                Style = (Style)FindResource("Texto.Apagado"), Margin = new Thickness(2, 8, 0, 8),
            };
            Grid.SetRow(vacia, 1);
            Grid.SetColumnSpan(vacia, columnas + 1);
            rejilla.Children.Add(vacia);
        }
        foreach (var fila in visibles)
        {
            var r = rejilla.RowDefinitions.Count;
            rejilla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            // Fondo de la fila: recoge el clic derecho entre celdas y marca las filas nuevas.
            var fondo = new Border { Background = fila.EsNueva ? (Brush)FindResource("Pincel.AzulSuave") : Brushes.Transparent, Tag = fila, ContextMenu = MenuFila(tabla, fila) };
            if (fila.MotivoSoloLectura is { } motivo) fondo.ToolTip = motivo;
            Grid.SetRow(fondo, r);
            Grid.SetColumnSpan(fondo, columnas + 1);
            rejilla.Children.Add(fondo);
            for (var i = 0; i < columnas; i++)
            {
                var celda = fila.Celdas[i];
                if (tabla.SoloLectura)
                {
                    // Tabla de consulta: texto, no cajas que parecen editables.
                    var texto = new TextBlock
                    {
                        Text = celda.Tipo switch { TipoCampo.Logico => celda.Marcado ? "Sí" : "", TipoCampo.Lista => celda.Opcion?.Texto ?? "", _ => celda.Texto },
                        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 4, 8, 4), Tag = fila,
                        HorizontalAlignment = celda.Tipo == TipoCampo.Logico ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
                    };
                    texto.ToolTip = texto.Text.Length > 0 ? texto.Text : null;
                    Grid.SetRow(texto, r);
                    Grid.SetColumn(texto, i);
                    rejilla.Children.Add(texto);
                    continue;
                }
                var control = CrearControl(celda, enTabla: true);
                control.Tag = fila;
                var elemento = Envolver(celda, control, CabeMarca(celda.Marca, 120));
                elemento.Tag = fila;
                elemento.Margin = new Thickness(0, 2, 8, 2);
                Grid.SetRow(elemento, r);
                Grid.SetColumn(elemento, i);
                rejilla.Children.Add(elemento);
                if (!pintada.PrimeraCelda.ContainsKey(fila) && !celda.SoloLectura) pintada.PrimeraCelda[fila] = control;
            }
            var mas = new Button { Content = "⋯", Style = (Style)FindResource("Boton.Pequeno"), Tag = fila, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Acciones de la fila" };
            mas.Click += (_, _) =>
            {
                var menu = MenuFila(tabla, fila);
                if (menu.Items.Count == 0) return;
                menu.PlacementTarget = mas;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
            };
            mas.Visibility = MenuFila(tabla, fila).Items.Count > 0 ? Visibility.Visible : Visibility.Hidden;
            Grid.SetRow(mas, r);
            Grid.SetColumn(mas, columnas);
            rejilla.Children.Add(mas);
        }
        return rejilla;
    }

    /// <summary>Menú de una fila: las acciones del mantenimiento (solo en la tabla del mantenimiento, sobre filas ya guardadas) y borrar o quitar.</summary>
    private ContextMenu MenuFila(TablaEditableVM tabla, FilaEditableVM fila)
    {
        var menu = new ContextMenu();
        if (tabla == _vm.TablaPrincipal && !fila.EsNueva)
            foreach (var a in tabla.Proveedor.Acciones)
            {
                var item = new MenuItem { Header = a.Texto, ToolTip = a.Ayuda, InputGestureText = CatalogoAtajos.Actual.Tecla(OperativasMantenimiento.IdAccion(tabla.Proveedor.Clave, a.Clave)) };
                item.Click += (_, _) => _ = _vm.AccionFilaAsync(fila, a.Clave);
                menu.Items.Add(item);
            }
        if (tabla.PuedeQuitar)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem
            {
                Header = tabla.TextoQuitar, Command = _vm.QuitarFilaCommand, CommandParameter = fila, InputGestureText = CatalogoAtajos.Actual.Tecla(OperativasMantenimiento.QuitarFila),
                ToolTip = tabla.Vincular ? "La quita de esta tabla (no la borra). Se guarda con «Guardar»." : "La fila se borra al guardar, si nada la usa. «Descartar» la recupera.",
            });
        }
        return menu;
    }

    /// <summary>La fila de una tabla editable que tiene el foco (las celdas llevan su fila en <c>Tag</c>).</summary>
    private FilaEditableVM? FilaConFoco()
    {
        for (var e = Keyboard.FocusedElement as DependencyObject; e is not null; e = VisualTreeHelper.GetParent(e) ?? LogicalTreeHelper.GetParent(e))
        {
            if (e is FrameworkElement { Tag: FilaEditableVM f }) return f;
            if (e == this) break;
        }
        return null;
    }

    /// <summary>Tabla donde añadir con la tecla: la de la fila con el foco, la del mantenimiento o la primera tabla hija.</summary>
    private TablaEditableVM? TablaActiva() => FilaConFoco()?.Tabla ?? _vm.TablaPrincipal ?? _vm.Hijas.FirstOrDefault(t => t.PuedeAnadir);
    private TextBlock Rotulo(string texto) => new()
    {
        Text = texto.ToUpperInvariant(), FontSize = (double)FindResource("Letra.Pequena"), FontWeight = FontWeights.SemiBold,
        Foreground = (Brush)FindResource("Pincel.Apagado"), Margin = new Thickness(0, 10, 0, 2),
    };

    /// <summary>
    /// Las cuentas en tabla (propietario 2026-11-18 04:59): concepto (clic: explicación), código con su lupa, nombre de la subcuenta en el
    /// plan del ejercicio y estado. Los subgrupos (<see cref="CampoMantenimiento.Subgrupo"/>) son filas de cabecera.
    /// </summary>
    private FrameworkElement TablaCuentas(IReadOnlyList<CampoEdicionVM> cuentas)
    {
        var grid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
        // Concepto con ancho fijo (igual en todas las pestañas, en dos líneas si hace falta), Estado con el ancho de su pastilla más larga
        // y Nombre con todo lo que sobra: así el estado nunca se corta en un panel estrecho (ensayo del 2026-11-18).
        var colConcepto = new ColumnDefinition { Width = new GridLength(210) };
        var colSubcuenta = new ColumnDefinition { Width = new GridLength(140) };
        var colNombre = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 60 };
        grid.ColumnDefinitions.Add(colConcepto);
        grid.ColumnDefinitions.Add(colSubcuenta);
        grid.ColumnDefinitions.Add(colNombre);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        // Panel estrecho (menos de 500 px, p. ej. a 1180 de ancho con el menú lateral): la columna Nombre desaparece y el nombre de la
        // subcuenta pasa debajo del concepto, en pequeño; así Estado sigue visible (ensayo del 2026-11-18).
        var nombresAnchos = new List<UIElement>();
        var nombresEstrechos = new List<UIElement>();
        bool? estrecho = null;
        void Ajustar(double ancho)
        {
            var ahora = ancho > 0 && ancho < 500;
            if (ahora == estrecho) return;
            estrecho = ahora;
            // Estrecho: Concepto en estrella (lo que quede tras Subcuenta y Estado), porque con un ancho fijo la pastilla se cortaba a 337 px.
            colConcepto.Width = ahora ? new GridLength(1, GridUnitType.Star) : new GridLength(210);
            colSubcuenta.Width = new GridLength(ahora ? 128 : 140);
            colNombre.MinWidth = ahora ? 0 : 60;
            colNombre.Width = ahora ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            foreach (var n in nombresAnchos) n.Visibility = ahora ? Visibility.Collapsed : Visibility.Visible;
            foreach (var n in nombresEstrechos) n.Visibility = ahora ? Visibility.Visible : Visibility.Collapsed;
        }
        // Se mide el contenedor, no la tabla: con sus columnas fijas la tabla nunca baja de unos 500 px aunque no quepa (ensayo del 2026-11-18).
        FrameworkElement? contenedor = null;
        grid.Loaded += (_, _) =>
        {
            if (contenedor is null && grid.Parent is FrameworkElement padre)
            {
                contenedor = padre;
                padre.SizeChanged += (_, e) => { if (e.WidthChanged) Ajustar(e.NewSize.Width); };
            }
            if (contenedor is not null) Ajustar(contenedor.ActualWidth);
        };
        var fila = 0;
        void Fila(UIElement e, int columna, int span = 1)
        {
            Grid.SetRow(e, fila);
            Grid.SetColumn(e, columna);
            Grid.SetColumnSpan(e, span);
            grid.Children.Add(e);
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (titulo, col) in new[] { ("Concepto", 0), ("Subcuenta", 1), ("Nombre", 2), ("Estado", 3) })
        {
            var cabecera = new TextBlock { Text = titulo, FontSize = (double)FindResource("Letra.Pequena"), FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pincel.Apagado"), Margin = new Thickness(0, 0, 12, 4) };
            if (col == 2) nombresAnchos.Add(cabecera);
            Fila(cabecera, col);
        }
        fila++;
        string? subgrupo = null;
        foreach (var c in cuentas)
        {
            if (c.Definicion.Subgrupo is string sg && sg != subgrupo)
            {
                subgrupo = sg;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Fila(new Border
                {
                    Background = (Brush)FindResource("Pincel.Fondo"), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 6, 0, 2),
                    Child = new TextBlock { Text = sg, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pincel.Texto2") },
                }, 0, 4);
                fila++;
            }
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var nombreEstrecho = new TextBlock
            {
                FontSize = (double)FindResource("Letra.Pequena"), Foreground = (Brush)FindResource("Pincel.Apagado"), TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 2), Visibility = Visibility.Collapsed, DataContext = c,
            };
            nombreEstrecho.SetBinding(TextBlock.TextProperty, nameof(CampoEdicionVM.NombreCuenta));
            nombreEstrecho.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.NombreCuenta));
            nombresEstrechos.Add(nombreEstrecho);
            var celda = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            celda.Children.Add(Concepto(c));
            celda.Children.Add(nombreEstrecho);
            Fila(celda, 0);

            var tb = new TextBox { Style = (Style)FindResource("Campo.Mono"), IsReadOnly = c.SoloLectura, DataContext = c };
            if (c.Definicion.Longitud is int l) tb.MaxLength = l;
            tb.SetBinding(TextBox.TextProperty, new Binding(nameof(CampoEdicionVM.Texto)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, ValidatesOnNotifyDataErrors = true });
            tb.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.Ayuda));
            System.Windows.Automation.AutomationProperties.SetName(tb, c.Definicion.Etiqueta);
            _controles[c.Clave] = tb;
            var selector = CampoSelector(c, tb, c.BuscarCuentaCommand, nameof(CampoEdicionVM.AyudaBuscarCuenta), c.PuedeBuscarCuenta, c.BuscarCuentaAsync, c.VaciarCuenta);
            if (selector is FrameworkElement fe) { fe.Margin = new Thickness(0, 2, 12, 2); fe.DataContext = c; }
            Fila(selector, 1);

            var nombre = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 12, 0), DataContext = c };
            nombre.SetBinding(TextBlock.TextProperty, nameof(CampoEdicionVM.NombreCuenta));
            nombre.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.NombreCuenta));
            var estiloNombre = new Style(typeof(TextBlock));
            var vacia = new DataTrigger { Binding = new Binding(nameof(CampoEdicionVM.EstadoCorrecto)), Value = false };
            vacia.Setters.Add(new Setter(TextBlock.ForegroundProperty, FindResource("Pincel.Apagado")));
            vacia.Setters.Add(new Setter(TextBlock.FontStyleProperty, FontStyles.Italic));
            estiloNombre.Triggers.Add(vacia);
            nombre.Style = estiloNombre;
            nombresAnchos.Add(nombre);
            Fila(nombre, 2);

            Fila(Estado(c), 3);
            fila++;
        }
        return grid;
    }

    /// <summary>Etiqueta de la cuenta: tooltip con la ayuda y, al hacer clic, la explicación detallada (propietario 2026-11-18 05:13).</summary>
    private FrameworkElement Concepto(CampoEdicionVM c)
    {
        var texto = new TextBlock { Text = c.Definicion.Etiqueta, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 12, 2), TextWrapping = TextWrapping.Wrap, DataContext = c };
        texto.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.AyudaEtiqueta));
        if (c.TieneExplicacion) HacerExplicable(texto, c);
        return texto;
    }

    private void HacerExplicable(TextBlock texto, CampoEdicionVM c)
    {
        texto.TextDecorations = new TextDecorationCollection([new TextDecoration { Location = TextDecorationLocation.Underline, Pen = new Pen((Brush)FindResource("Pincel.Apagado2"), 1) { DashStyle = DashStyles.Dot }, PenOffset = 2 }]);
        texto.Cursor = Cursors.Help;
        texto.MouseLeftButtonUp += (_, e) => { e.Handled = true; MostrarExplicacion(texto, c); };
    }

    private void MostrarExplicacion(FrameworkElement destino, CampoEdicionVM c)
    {
        // El Popup no está en el árbol de la ventana: no hereda letra ni color, así que se fijan aquí (ensayo del 2026-11-18).
        var panel = new StackPanel { MaxWidth = 520 };
        TextElement.SetFontFamily(panel, (FontFamily)FindResource("Fuente.Texto"));
        TextElement.SetFontSize(panel, (double)FindResource("Letra.Normal"));
        TextElement.SetFontWeight(panel, FontWeights.Normal);
        TextElement.SetForeground(panel, (Brush)FindResource("Pincel.Tinta"));
        panel.Children.Add(new TextBlock { Text = c.Definicion.Etiqueta, Style = (Style)FindResource("Texto.Titulo"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
        foreach (var a in c.Explicacion)
        {
            panel.Children.Add(new TextBlock { Text = a.Titulo.ToUpperInvariant(), FontSize = (double)FindResource("Letra.Pequena"), FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Pincel.Texto2"), Margin = new Thickness(0, 10, 0, 2) });
            panel.Children.Add(new TextBlock { Text = a.Texto, TextWrapping = TextWrapping.Wrap });
            if (a.Copiable is { } copiable)
            {
                var copiar = new Button { Content = a.TextoCopiar, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0),
                    ToolTip = "Copia el texto al portapapeles para pegarlo tal cual." };
                copiar.Click += (_, _) =>
                {
                    try { Clipboard.SetText(copiable); copiar.Content = "Copiada"; }
                    catch (System.Runtime.InteropServices.COMException) { copiar.Content = "No se ha podido copiar: vuelve a pulsar"; }
                };
                panel.Children.Add(copiar);
            }
        }
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = destino, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            Child = new Border
            {
                Background = (Brush)FindResource("Pincel.Blanco"), BorderBrush = (Brush)FindResource("Pincel.Linea"), BorderThickness = new Thickness(1),
                CornerRadius = (CornerRadius)FindResource("Radio.Panel"), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 4, 8, 8), Child = panel,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.18 },
            },
        };
        popup.Child.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) popup.IsOpen = false; };
        popup.IsOpen = true;
    }

    private Border Estado(CampoEdicionVM c)
    {
        var t = new TextBlock { FontSize = (double)FindResource("Letra.Pequena"), FontWeight = FontWeights.SemiBold };
        t.SetBinding(TextBlock.TextProperty, nameof(CampoEdicionVM.EstadoCuenta));
        var b = new Border { CornerRadius = (CornerRadius)FindResource("Radio.Pastilla"), Padding = new Thickness(8, 1, 8, 1), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Child = t, DataContext = c };
        b.SetBinding(ToolTipProperty, nameof(CampoEdicionVM.AyudaEstadoCuenta));
        var estilo = new Style(typeof(Border));
        estilo.Setters.Add(new Setter(Border.BackgroundProperty, FindResource("Pincel.VerdeSuave")));
        estilo.Setters.Add(new Setter(TextElement.ForegroundProperty, FindResource("Pincel.Verde")));
        var mal = new DataTrigger { Binding = new Binding(nameof(CampoEdicionVM.EstadoCorrecto)), Value = false };
        mal.Setters.Add(new Setter(Border.BackgroundProperty, FindResource("Pincel.AmbarSuave")));
        mal.Setters.Add(new Setter(TextElement.ForegroundProperty, FindResource("Pincel.Ambar")));
        estilo.Triggers.Add(mal);
        b.Style = estilo;
        return b;
    }

    /// <summary>
    /// Campo que no se escribe y se elige en un selector (plataforma/mantenimiento 2026-11-12, propietario 12:16): las cuentas
    /// en el buscador de cuentas del ejercicio (con «Crear subcuenta») y las referencias a otra tabla 1:N en esa tabla (con
    /// su alta). Lo abren la lupa, el clic en el campo, Intro, Espacio y la tecla «Abrir el buscador del campo» del catálogo (F4); «Vaciar el campo» (Supr) y Retroceso lo vacían.
    /// </summary>
    private FrameworkElement CampoSelector(CampoEdicionVM c, TextBox texto, ICommand abrir, string propiedadAyuda, bool editable, Func<Task> abrirAsync, Action vaciar)
    {
        var buscar = new Button { Style = (Style)FindResource("Boton.Icono"), Margin = new Thickness(4, 0, 0, 0), Command = abrir, Focusable = false };
        Iconos.SetIcono(buscar, (Geometry)FindResource("Icono.search"));
        buscar.SetBinding(ToolTipProperty, propiedadAyuda);
        System.Windows.Automation.AutomationProperties.SetName(buscar, $"Elegir {c.Definicion.Etiqueta}");
        DockPanel.SetDock(buscar, Dock.Right);
        texto.IsReadOnly = true;
        if (editable)
        {
            texto.Cursor = Cursors.Hand;
            texto.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; _ = abrirAsync(); };
            // F4 (abrir el buscador) y Supr (vaciar) salen del catálogo de atajos (Campos con lupa); Intro, Espacio y Retroceso son del propio campo.
            texto.InputBindings.Add(new Atajo(OperativasPlataforma.AbrirBuscador, new ComandoDelegado(() => _ = abrirAsync())));
            texto.InputBindings.Add(new Atajo(OperativasPlataforma.Vaciar, new ComandoDelegado(vaciar)));
            texto.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space) { e.Handled = true; _ = abrirAsync(); }
                else if (e.Key is Key.Back) { e.Handled = true; vaciar(); }
            };
        }
        var fila = new DockPanel { LastChildFill = true };
        fila.Children.Add(buscar);
        fila.Children.Add(ConMarca(texto, c.Marca));
        return fila;
    }

    /// <summary>En modo selección: doble clic o Intro en una fila de la lista.</summary>
    public event EventHandler? FilaActivada;

    /// <summary>
    /// Selector de un registro de otra tabla 1:N (plataforma/mantenimiento 2026-11-12): la misma pantalla con solo ese
    /// mantenimiento, donde también se crea o se corrige el registro, y «Elegir» (o doble clic) para llevarlo al campo.
    /// </summary>
    private async Task<RegistroMantenimiento?> ElegirRegistroAsync(IProveedorMantenimiento proveedor, object? clave)
    {
        var vm = new PantallaMantenimientoVM(new ServicioMantenimiento([proveedor], _vm.Servicio.PuedeEditarAsync), _vm.Contexto, _vm.Preguntar, _vm.AvisarOperador, x => new VistaMantenimiento(x))
            { ModoSeleccion = true, Cuentas = _vm.Cuentas };
        var vista = new VistaMantenimiento(vm);
        var dialogo = new DialogoProConta
        {
            Title = $"Elegir en «{proveedor.Titulo}»", Owner = Window.GetWindow(this), Width = 1180, Height = 700, MinWidth = 700, MinHeight = 400,
            SizeToContent = SizeToContent.Manual, Redimensionable = true, Content = vista,
        };
        RegistroMantenimiento? elegido = null;
        async Task Elegir()
        {
            if (await vm.RegistroElegidoAsync() is not { } r) return;
            elegido = r;
            dialogo.DialogResult = true;
        }
        var elegir = new Button { Content = "Elegir", Style = (Style)FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = $"Lleva al campo el registro seleccionado (también doble clic o Intro en la lista). Para uno nuevo, «Nuevo», rellénalo y «Guardar»" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar el campo" };
        elegir.Click += async (_, _) => await Elegir();
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        vista.FilaActivada += async (_, _) => await Elegir();
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, elegir } };
        dialogo.Loaded += async (_, _) => await vm.IniciarSeleccionAsync(clave);
        var aceptado = dialogo.ShowDialog() == true;
        _vm.OlvidarReferencias();
        return aceptado ? elegido : null;
    }

    private void EnfocarPrimerCampo()
    {
        var primero = _controles.Values.FirstOrDefault(c => c is TextBox { IsReadOnly: false } || c.IsEnabled);
        primero?.Focus();
    }
}

/// <summary>Visible si el valor es true (o, con <c>invertir</c>, si es false); también acepta texto o colección no vacíos.</summary>
internal sealed class VisibleSiConverterLocal(bool invertir = false) : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        var si = value switch { bool b => b, string s => s.Length > 0, null => false, _ => true };
        return si ^ invertir ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Un texto si el valor es true y otro si es false (la flecha de plegar de las áreas).</summary>
internal sealed class TextoSiConverterLocal(string si, string no) : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is true ? si : no;
    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
