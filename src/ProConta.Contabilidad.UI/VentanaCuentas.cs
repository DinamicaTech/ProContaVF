using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI;

/// <summary>
/// La ventana única de búsqueda de subcuentas (contabilidad/cuenta-contable/unificar-buscadores): cuadro de búsqueda, casillas de
/// filtro, línea de estado, tabla con columnas que se ordenan, se redimensionan y se recuerdan, y los botones del modo. Tiene dos
/// modos, que ponen sus filtros, sus columnas de saldos y sus botones: «apunte» (<see cref="DialogoCuentas"/>, elegir la cuenta de
/// un apunte en el plan del ejercicio de trabajo, con «Crear subcuenta») y «Mayor» (<see cref="Mayor.DialogosMayor"/>, consultar el
/// Mayor con los saldos de los ejercicios elegidos, sus filtros, el cuadre y «Rellenar recientes»). Las columnas comunes (cuenta,
/// nombre, descripción y centro de coste) y el manejo del teclado son los mismos en los dos.
/// </summary>
internal sealed class VentanaCuentas
{
    private readonly DockPanel _cuerpo;
    private readonly ImporteConverter _importe = new();
    private Action? _aceptar;

    /// <param name="modelo">El modelo de vista del modo (contexto de los enlaces).</param>
    /// <param name="rutaTexto">Propiedad del texto buscado en el modelo.</param>
    /// <param name="retrasoTexto">Milisegundos que espera el filtro tras cada tecla (0: al momento).</param>
    public VentanaCuentas(Window? propietario, string titulo, object modelo, string clavePreferencias, string ayudaBusqueda,
        string rutaTexto, int retrasoTexto, string rutaEstado, string rutaResultados)
    {
        Dialogo = new DialogoProConta
        {
            Title = titulo, Owner = propietario, Width = 1200, Height = 680, MinWidth = 640, MinHeight = 360, SizeToContent = SizeToContent.Manual,
            Redimensionable = true,
        };
        Busqueda = new TextBox { ToolTip = ayudaBusqueda };
        Busqueda.SetBinding(TextBox.TextProperty, new Binding(rutaTexto) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, Delay = retrasoTexto });
        Filtros = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        Estado = new TextBlock { Margin = new Thickness(0, 8, 0, 8), Foreground = (Brush)Dialogo.FindResource("Pincel.Apagado"), TextWrapping = TextWrapping.Wrap };
        Estado.SetBinding(TextBlock.TextProperty, new Binding(rutaEstado));
        Tabla = new TablaProConta { ClavePreferencias = clavePreferencias, TituloExportacion = "Cuentas", IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single };
        Tabla.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(rutaResultados));

        _cuerpo = new DockPanel { DataContext = modelo };
        foreach (var e in new UIElement[] { Busqueda, Filtros, Estado }) { DockPanel.SetDock(e, Dock.Top); _cuerpo.Children.Add(e); }
        _cuerpo.Children.Add(Tabla);
        Dialogo.Content = _cuerpo;

        Tabla.MouseDoubleClick += (_, e) => { if (DobleClicAcepta && Tabla.SelectedItem is not null && _aceptar is { } a) { a(); e.Handled = true; } };
        Tabla.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && _aceptar is { } a) { a(); e.Handled = true; } };
        Busqueda.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && Tabla.Items.Count > 0)
            {
                if (Tabla.SelectedIndex < 0) Tabla.SelectedIndex = 0;
                Tabla.UpdateLayout();
                Tabla.ScrollIntoView(Tabla.SelectedItem);
                (Tabla.ItemContainerGenerator.ContainerFromIndex(Tabla.SelectedIndex) as DataGridRow)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && _aceptar is { } a) { a(); e.Handled = true; }
        };
        Dialogo.Loaded += (_, _) =>
        {
            Busqueda.Focus();
            Busqueda.CaretIndex = Busqueda.Text.Length;
        };
    }

    public DialogoProConta Dialogo { get; }
    public TextBox Busqueda { get; }
    public WrapPanel Filtros { get; }
    public TextBlock Estado { get; }
    public TablaProConta Tabla { get; }

    /// <summary>Lo que hacen Intro (en la búsqueda o en la tabla) y el doble clic en una fila.</summary>
    public Action Aceptar { set => _aceptar = value; }

    /// <summary>Si el doble clic en una fila acepta (no al rellenar las recientes, que aceptan la lista entera).</summary>
    public bool DobleClicAcepta { get; set; } = true;

    /// <summary>Una casilla de filtro enlazada a una propiedad booleana del modelo.</summary>
    public CheckBox Casilla(string texto, string ruta, string ayuda, bool visible = true)
    {
        var c = new CheckBox
        {
            Content = texto, Margin = new Thickness(0, 0, 16, 0), ToolTip = ayuda, VerticalAlignment = VerticalAlignment.Center,
            Visibility = visible ? Visibility.Visible : Visibility.Collapsed,
        };
        c.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(ruta));
        Filtros.Children.Add(c);
        return c;
    }

    /// <summary>Un elemento entre la línea de estado y la tabla (el enlace del código corto en el modo Mayor).</summary>
    public void Encima(UIElement e)
    {
        DockPanel.SetDock(e, Dock.Top);
        _cuerpo.Children.Insert(_cuerpo.Children.IndexOf(Tabla), e);
    }

    /// <summary>
    /// Las columnas de los dos modos: cuenta, nombre (siempre visible), descripción (apagada, con el texto entero en la ayuda) y
    /// centro de coste por defecto. Las filas de los dos modos tienen Codigo, Nombre, Descripcion y CentroCoste.
    /// </summary>
    public void ColumnasComunes(string ayudaCentro)
    {
        Tabla.Columns.Add(Columna("Cuenta", "Codigo", 100, "cta", "Texto.Celda.Mono"));
        var nombre = Columna("Nombre", "Nombre", 0, "nom", "Texto.Celda");
        nombre.MinWidth = 220;
        nombre.ElementStyle = ConAyuda("Texto.Celda", "Nombre", apagado: false);
        TablaProConta.SetSiempreVisible(nombre, true);
        Tabla.Columns.Add(nombre);
        var desc = Columna("Descripción", "Descripcion", 0, "desc", "Texto.Celda");
        desc.MinWidth = 160;
        desc.ElementStyle = ConAyuda("Texto.Celda", "Descripcion", apagado: true);
        Tabla.Columns.Add(desc);
        var centro = Columna("Centro de coste", "CentroCoste", 170, "cc", "Texto.Celda");
        centro.ElementStyle = ConAyuda("Texto.Celda", "CentroCoste", apagado: false);
        TablaProConta.SetAyuda(centro, ayudaCentro);
        Tabla.Columns.Add(centro);
    }

    /// <summary>Una columna de importe, alineada a la derecha; con <paramref name="ceroVacio"/>, el cero no se escribe.</summary>
    public DataGridTextColumn Importe(string titulo, string ruta, double ancho, string clave, string? ayuda = null, bool ceroVacio = false)
    {
        var c = Columna(titulo, ruta, ancho, clave, "Texto.Celda.Importe", _importe, derecha: true);
        if (ceroVacio) ((Binding)c.Binding).ConverterParameter = "vacio";
        if (ayuda is not null) TablaProConta.SetAyuda(c, ayuda);
        Tabla.Columns.Add(c);
        return c;
    }

    /// <summary>Una columna de texto; no la añade a la tabla.</summary>
    public DataGridTextColumn Columna(string titulo, string ruta, double ancho, string clave, string estilo, IValueConverter? conv = null, bool derecha = false)
    {
        var c = new DataGridTextColumn
        {
            Header = titulo, Binding = new Binding(ruta) { Converter = conv }, SortMemberPath = ruta,
            Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star),
            ElementStyle = (Style)Dialogo.FindResource(estilo),
        };
        if (derecha) c.HeaderStyle = (Style)Dialogo.FindResource("Tabla.Cabecera.Derecha");
        TablaProConta.SetClave(c, clave);
        TablaProConta.SetRutaExportar(c, ruta);
        return c;
    }

    /// <summary>Estilo de celda recortado con puntos suspensivos y con el texto entero en la ayuda.</summary>
    public Style ConAyuda(string estiloBase, string rutaAyuda, bool apagado, bool recortar = true)
    {
        var s = new Style(typeof(TextBlock), (Style)Dialogo.FindResource(estiloBase));
        if (apagado) s.Setters.Add(new Setter(TextBlock.ForegroundProperty, Dialogo.FindResource("Pincel.Apagado")));
        if (recortar) s.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        s.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(rutaAyuda)));
        return s;
    }

    /// <summary>Los botones del pie, de izquierda a derecha.</summary>
    public void Botones(params Button[] botones)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var b in botones) p.Children.Add(b);
        Dialogo.Botones = p;
    }

    public bool Mostrar() => Dialogo.ShowDialog() == true;
}
