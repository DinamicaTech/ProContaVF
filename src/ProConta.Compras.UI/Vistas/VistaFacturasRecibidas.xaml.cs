using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Compras.UI.VistaModelos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Preferencias;

namespace ProConta.Compras.UI.Vistas;

/// <summary>Anchos de la lista y de la ficha guardados por operador (null: ancho de fábrica).</summary>
/// <summary>Anchos guardados por operador. <paramref name="Version"/> 2 desde el 2026-12-11: los de antes pierden el ancho de la ficha una vez, para que vuelva a abrirse a dos columnas.</summary>
public sealed record AnchosCompras(double? Lista, double? Ficha, int? Version = null);

/// <summary>
/// Vista de Facturas recibidas (prototipo sources/maquetas/Contenedor, escenario «compras», versión 26): lista, ficha y
/// visor con dos separadores que dan o quitan ancho al visor, visor desacoplable a otra ventana y captura de campos
/// seleccionando texto en el PDF.
/// </summary>
public partial class VistaFacturasRecibidas : UserControl
{
    private const string ClaveAnchos = "compras.recibidas.anchos";
    private const double MinLista = 260, MinFicha = 420, MinVisor = 320, Paso = 40;
    private TextBox? _campoCaptura;

    /// <summary>«cuenta» o «centro» si el último campo con el foco es la cuenta de gasto o el centro de coste.</summary>
    private string? _campoClave;
    private FichaCompraVM? _fichaObservada;
    private VentanaVisor? _ventanaVisor;
    private bool _listaOculta;
    private double? _lista, _ficha;

    public VistaFacturasRecibidas()
    {
        EnfocarBusquedaCommand = new ComandoDelegado(() => { CajaBusqueda.Focus(); CajaBusqueda.SelectAll(); });
        // Tecla fija hasta que exista el catálogo de atajos (plataforma/atajos-de-teclado), donde será «Compras.OcultarLista».
        AlternarListaCommand = new ComandoDelegado(AlternarLista);
        InitializeComponent();
        var guardados = Leer();
        // Un ancho de ficha guardado antes del 2026-12-11 se descarta una vez: podía dejar la ficha a una columna con scroll (compras/pantallas 2026-12-11).
        (_lista, _ficha) = (guardados?.Lista, guardados?.Version >= 2 ? guardados!.Ficha : null);
        Loaded += (_, _) => AplicarAnchos();
        Zonas.SizeChanged += (_, _) => AplicarAnchos();
        Visor.TextoSeleccionado += (_, s) => Capturar(s);
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is FacturasRecibidasVM viejo) viejo.PropertyChanged -= AlCambiarModelo;
            if (e.NewValue is FacturasRecibidasVM nuevo) nuevo.PropertyChanged += AlCambiarModelo;
            ObservarFicha();
        };
        Unloaded += (_, _) => _ventanaVisor?.Close();
    }

    public ICommand EnfocarBusquedaCommand { get; }
    public ICommand AlternarListaCommand { get; }

    private FacturasRecibidasVM? Vm => DataContext as FacturasRecibidasVM;

    /// <summary>
    /// Ruta de la cabecera del visor: un clic sin arrastrar abre el PDF con el lector de Windows (compras/pantallas 2026-12-11); arrastrar
    /// selecciona un trozo y, al soltar, abre «Añadir texto clave» con ese texto para el último campo elegido de la ficha (cuenta de gasto,
    /// centro de coste o abreviado; ninguno, todos los que tienen valor) (compras/pantallas 2026-12-22). La selección se mira cuando el
    /// cuadro ya la ha fijado.
    /// </summary>
    private void RotuloVisor_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox caja) return;
        Dispatcher.BeginInvoke(() =>
        {
            var seleccion = caja.SelectedText.Trim();
            if (seleccion.Length == 0)
            {
                if (Vm?.AbrirPdfCommand is { } abrir && abrir.CanExecute(null)) abrir.Execute(null);
                return;
            }
            caja.Select(caja.SelectionStart, 0);
            if (Vm?.EnviarAVentanaAbierta(seleccion) == true) return;
            if (Vm?.Ficha is { Editable: true } ficha) ficha.AnadirTextoClaveDesdePdf(seleccion, _campoClave);
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Doble clic en «Total del PDF»: lo rellena con el total calculado (compras/pantallas 2026-12-11).</summary>
    private void TotalPdf_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox { IsReadOnly: false, DataContext: FichaCompraVM ficha } caja)
        {
            ficha.Total = ficha.TextoTotalCalculado;
            caja.Text = ficha.Total;
            caja.SelectAll();
            e.Handled = true;
        }
    }

    // ---------- tabla ----------

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.CambiarSeleccion(Tabla.SelectedItems.OfType<FilaCompraVM>().ToList());

    /// <summary>El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una ya seleccionada conserva la selección.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow fila) continue;
            if (!fila.IsSelected) Tabla.SelectedItem = fila.Item;
            return;
        }
    }

    /// <summary>Doble clic en una fila: abre su PDF con el programa asociado de Windows.</summary>
    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow) continue;
            if (Vm?.AbrirPdfCommand is { } abrir && abrir.CanExecute(null)) abrir.Execute(null);
            e.Handled = true;
            return;
        }
    }

    private void BotonFiltro_Click(object sender, RoutedEventArgs e) => PopupFiltro.IsOpen = !PopupFiltro.IsOpen;

    /// <summary>
    /// La rueda baja la ficha hasta el final aunque el ratón esté sobre un campo de varias líneas o una lista: si ese
    /// control no puede desplazarse más en ese sentido, se desplaza la ficha.
    /// </summary>
    private void ZonaFicha_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null && !ReferenceEquals(d, ZonaFicha); d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is ScrollViewer interior && interior.ScrollableHeight > 0
                && (e.Delta > 0 ? interior.VerticalOffset > 0 : interior.VerticalOffset < interior.ScrollableHeight))
                return;
        }
        ZonaFicha.ScrollToVerticalOffset(ZonaFicha.VerticalOffset - e.Delta / 3.0);
        e.Handled = true;
    }

    // ---------- captura y resaltado ----------

    /// <summary>El último campo capturable con el foco recibe el texto que se selecciona en el PDF.</summary>
    private void Campo_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox t) return;
        _campoCaptura = t;
        _campoClave = null;
        Resaltar();
    }

    /// <summary>
    /// Foco en la cuenta de gasto o en el centro de coste (propietario 2026-11-07 19:55): el texto que se seleccione en el PDF
    /// abre «Añadir texto clave» con ese texto y ese campo marcado, en lugar de escribirse en el campo.
    /// </summary>
    private void CampoClave_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string campo }) return;
        _campoClave = campo;
        _campoCaptura = null;
        Resaltar();
    }

    private void Capturar(SeleccionPdf seleccion)
    {
        // Con «Añadir texto clave» o el alta del proveedor abiertos, lo seleccionado va a esa ventana y la ficha no cambia (compras/pantallas 2026-12-23 08:15).
        if (Vm is { HayVentanaAbierta: true } vm)
        {
            if (seleccion.Texto.Trim().Length > 0) vm.EnviarAVentanaAbierta(seleccion.Texto);
            return;
        }
        if (Vm?.Ficha is not { Editable: true } ficha) return;
        var activo = _campoCaptura is { IsLoaded: true } ? _campoCaptura.Tag as string : null;
        // Clic en un valor resaltado: de esa aparición aprenderá la plantilla al guardar (compras/pantallas 2026-11-06 12:10).
        if (seleccion.Texto.Length == 0)
        {
            var campo = activo is not null && seleccion.Campos.Contains(activo) ? activo : seleccion.Campos.Count == 1 ? seleccion.Campos[0] : null;
            if (campo is null || seleccion.Punto is not { } punto) return;
            ficha.Elegir(campo, punto);
            Vm.AvisarElegido(campo);
            return;
        }
        if (_campoClave is { } clave)
        {
            ficha.AnadirTextoClaveDesdePdf(seleccion.Texto, clave);
            return;
        }
        if (_campoCaptura is not { IsReadOnly: false, IsLoaded: true } caja) return;
        var texto = seleccion.Texto;
        var valor = activo switch
        {
            "nif" => new string(texto.Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant(),
            "base" or "cuota" or "total" or "totaltipo" => new string(texto.Where(c => char.IsDigit(c) || c is ',' or '.' or '-').ToArray()),
            _ => texto.Trim()
        };
        if (valor.Length == 0) return;
        caja.Text = valor;
        caja.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (activo is not null && seleccion.Punto is { } p) ficha.Elegir(activo, p);
        Resaltar();
    }

    private void AlCambiarModelo(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FacturasRecibidasVM.Ficha)) ObservarFicha();
        else if (e.PropertyName == nameof(FacturasRecibidasVM.HayVentanaAbierta)) AtajosSegunVentana();
    }

    private List<InputBinding>? _atajosApartados;

    /// <summary>
    /// Con «Añadir texto clave» o el alta del proveedor abiertos, los atajos de la pantalla (Ctrl+R, exportar, eliminar…) no hacen nada aunque
    /// el foco esté en el visor: se apartan hasta que se cierra la ventana.
    /// </summary>
    private void AtajosSegunVentana()
    {
        if (Vm?.HayVentanaAbierta == true)
        {
            if (_atajosApartados is not null) return;
            _atajosApartados = InputBindings.Cast<InputBinding>().ToList();
            InputBindings.Clear();
        }
        else if (_atajosApartados is not null)
        {
            foreach (var a in _atajosApartados) InputBindings.Add(a);
            _atajosApartados = null;
        }
    }

    private void ObservarFicha()
    {
        if (_fichaObservada is not null) _fichaObservada.PropertyChanged -= AlCambiarFicha;
        _fichaObservada = Vm?.Ficha;
        if (_fichaObservada is not null) _fichaObservada.PropertyChanged += AlCambiarFicha;
        _campoCaptura = null;
        _campoClave = null;
        Resaltar();
    }

    private void AlCambiarFicha(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FichaCompraVM.Nif) or nameof(FichaCompraVM.Numero) or nameof(FichaCompraVM.Fecha) or nameof(FichaCompraVM.Total)
            or nameof(FichaCompraVM.ConceptoFactura) or nameof(FichaCompraVM.PuntosPlantilla) or nameof(FichaCompraVM.Elegidos)) Resaltar();
        // Al guardar se olvidan los sitios elegidos en el visor: se quita su marca verde.
        else if (e.PropertyName == nameof(FichaCompraVM.TieneCambios) && sender is FichaCompraVM { TieneCambios: false }) Resaltar();
    }

    /// <summary>
    /// Al cambiar de ficha (también al cancelar) el desplegable de moneda conservaba la moneda elegida antes y no dejaba
    /// volver a elegirla: se quita esa selección y el texto vuelve a ser el de la ficha.
    /// </summary>
    private void Moneda_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not ComboBox c) return;
        c.SelectedIndex = -1;
        c.GetBindingExpression(ComboBox.TextProperty)?.UpdateTarget();
    }

    /// <summary>Envía al visor (o a la ventana desacoplada) los valores de la ficha para resaltar su origen en el PDF.</summary>
    private void Resaltar()
    {
        var f = Vm?.Ficha;
        IReadOnlyList<ValorResaltado> valores = f is null ? [] :
        [
            new("nif", f.Nif), new("numero", f.Numero), .. VariantesFecha(f.Fecha).Select(t => new ValorResaltado("fecha", t)), new("total", f.Total.Replace("€", "").Trim()),
            new("concepto", f.ConceptoFactura)
        ];
        var activo = _campoCaptura?.Tag as string;
        var puntos = f?.PuntosUsados;
        Visor.Resaltar(valores, activo, puntos);
        _ventanaVisor?.Visor.Resaltar(valores, activo, puntos);
    }

    private static readonly System.Globalization.CultureInfo[] CulturasFecha =
        [System.Globalization.CultureInfo.GetCultureInfo("es-ES"), System.Globalization.CultureInfo.GetCultureInfo("ca-ES"), System.Globalization.CultureInfo.GetCultureInfo("en-GB")];

    private static readonly string[] FormatosFecha =
        ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "dd-MMM-yyyy", "d-MMM-yyyy", "d 'de' MMMM 'de' yyyy", "d MMMM yyyy", "MMMM d, yyyy", "yyyy-MM-dd"];

    /// <summary>
    /// La fecha de la ficha escrita como suele aparecer en las facturas (10/07/2026, 10-jul-2026, 10 de julio de 2026…),
    /// para resaltarla en el PDF aunque no esté con barras.
    /// </summary>
    internal static IReadOnlyList<string> VariantesFecha(string? fecha)
    {
        if (string.IsNullOrWhiteSpace(fecha)) return [];
        if (!DateTime.TryParse(fecha, System.Globalization.CultureInfo.GetCultureInfo("es-ES"), System.Globalization.DateTimeStyles.None, out var d)) return [fecha];
        return CulturasFecha.SelectMany(c => FormatosFecha.Select(f => d.ToString(f, c))).Prepend(fecha).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------- anchos de la lista y la ficha ----------

    private static AnchosCompras? Leer()
    {
        try { return PreferenciasOperador.Actual.Leer<AnchosCompras>(ClaveAnchos); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) { return null; }
    }

    private void Guardar()
    {
        if (_lista is null && _ficha is null) PreferenciasOperador.Actual.Borrar(ClaveAnchos);
        else PreferenciasOperador.Actual.Guardar(ClaveAnchos, new AnchosCompras(_lista, _ficha, 2));
    }

    private bool VisorAcoplado => _ventanaVisor is null;

    /// <summary>
    /// Ancho de la ficha a dos columnas de 400 px con su separación de 12, los márgenes de 14 a cada lado y el hueco de la barra
    /// de desplazamiento: si aparece la barra, la ficha no salta a una columna (compras/pantallas 2026-12-11).
    /// </summary>
    private static double FichaDosColumnas => Math.Ceiling(400 + 12 + 400 + 2 * 14 + SystemParameters.VerticalScrollBarWidth + 4);

    /// <summary>
    /// De fábrica, la ficha a dos columnas siempre que quepa junto a la lista y al visor (antes solo a partir de 2000 px);
    /// si no cabe, a una. La lista, más ancha a partir de 2000 px.
    /// </summary>
    private double FichaFabrica => Zonas.ActualWidth - SepLista.ActualWidth - SepFicha.ActualWidth
        - (_listaOculta ? 0 : MinLista) - (VisorAcoplado ? MinVisor : 0) >= FichaDosColumnas ? FichaDosColumnas : 440;
    private double ListaFabrica => Zonas.ActualWidth >= 2000 ? 560 : 420;

    private void AplicarAnchos()
    {
        if (!IsLoaded || Zonas.ActualWidth <= 0) return;
        var total = Zonas.ActualWidth - SepLista.ActualWidth - SepFicha.ActualWidth;
        var ficha = Math.Max(MinFicha, _ficha ?? FichaFabrica);
        ColFicha.Width = new GridLength(ficha);
        if (_listaOculta)
        {
            ColLista.Width = new GridLength(0);
            ColSepLista.Width = new GridLength(0);
        }
        else
        {
            ColSepLista.Width = GridLength.Auto;
            if (VisorAcoplado)
            {
                var lista = Math.Max(MinLista, Math.Min(_lista ?? ListaFabrica, total - ficha - MinVisor));
                ColLista.Width = new GridLength(lista);
            }
            else ColLista.Width = new GridLength(1, GridUnitType.Star);
        }
        ColVisor.Width = VisorAcoplado ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ColSepFicha.Width = VisorAcoplado ? GridLength.Auto : new GridLength(0);
        ZonaVisor.Visibility = VisorAcoplado ? Visibility.Visible : Visibility.Collapsed;
        SepFicha.Visibility = VisorAcoplado ? Visibility.Visible : Visibility.Collapsed;
        SepLista.Visibility = _listaOculta || !VisorAcoplado ? Visibility.Collapsed : Visibility.Visible;
    }

    private double Limite(double ancho, bool esLista)
    {
        var total = Zonas.ActualWidth - SepLista.ActualWidth - SepFicha.ActualWidth;
        var otro = esLista ? ColFicha.ActualWidth : (_listaOculta ? 0 : ColLista.ActualWidth);
        var max = total - otro - (VisorAcoplado ? MinVisor : 0);
        return Math.Round(Math.Max(esLista ? MinLista : MinFicha, Math.Min(max, ancho)));
    }

    private void SepLista_DragDelta(object sender, DragDeltaEventArgs e)
    {
        _lista = Limite(ColLista.ActualWidth + e.HorizontalChange, esLista: true);
        AplicarAnchos();
    }

    private void SepFicha_DragDelta(object sender, DragDeltaEventArgs e)
    {
        _ficha = Limite(ColFicha.ActualWidth + e.HorizontalChange, esLista: false);
        AplicarAnchos();
    }

    private void Separador_DragCompleted(object sender, DragCompletedEventArgs e) => Guardar();

    private void SepLista_MouseDoubleClick(object sender, MouseButtonEventArgs e) { _lista = null; AplicarAnchos(); Guardar(); }
    private void SepFicha_MouseDoubleClick(object sender, MouseButtonEventArgs e) { _ficha = null; AplicarAnchos(); Guardar(); }

    private void SepLista_KeyDown(object sender, KeyEventArgs e) => Teclear(e, esLista: true);
    private void SepFicha_KeyDown(object sender, KeyEventArgs e) => Teclear(e, esLista: false);

    /// <summary>Con el foco en un separador: ← y → cambian el ancho 40 px; Inicio vuelve al de fábrica.</summary>
    private void Teclear(KeyEventArgs e, bool esLista)
    {
        double? nuevo = e.Key switch
        {
            Key.Left => Limite((esLista ? ColLista : ColFicha).ActualWidth - Paso, esLista),
            Key.Right => Limite((esLista ? ColLista : ColFicha).ActualWidth + Paso, esLista),
            Key.Home => null,
            _ => -1
        };
        if (nuevo == -1) return;
        if (esLista) _lista = nuevo; else _ficha = nuevo;
        AplicarAnchos();
        Guardar();
        e.Handled = true;
    }

    private void BotonLista_Click(object sender, RoutedEventArgs e) => AlternarLista();

    private void AlternarLista()
    {
        _listaOculta = !_listaOculta;
        BotonLista.Content = _listaOculta ? "Mostrar lista" : "Ocultar lista";
        AplicarAnchos();
    }

    // ---------- visor desacoplado ----------

    /// <summary>Lleva el visor a una ventana aparte: todo su hueco pasa a la lista; al cerrarla, vuelve a su sitio.</summary>
    private void Desacoplar_Click(object sender, RoutedEventArgs e)
    {
        if (_ventanaVisor is not null) { _ventanaVisor.Activate(); return; }
        _ventanaVisor = new VentanaVisor { DataContext = DataContext, Owner = Window.GetWindow(this) };
        _ventanaVisor.Visor.TextoSeleccionado += (_, s) => Capturar(s);
        _ventanaVisor.Closed += (_, _) => { _ventanaVisor = null; AplicarAnchos(); Resaltar(); };
        _ventanaVisor.Show();
        AplicarAnchos();
        Resaltar();
    }
}
