using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Tablas;

namespace ProConta.App;

/// <summary>Base de las filas de la pantalla: avisa a WPF de los cambios.</summary>
internal abstract class FilaNotificable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Avisar([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    protected void AvisarTodo() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

/// <summary>Fila de la lista de grupos.</summary>
internal sealed class FilaGrupoPermisos(GrupoEdicion grupo) : FilaNotificable
{
    public GrupoEdicion Grupo { get; private set; } = grupo;
    public int Miembros { get; private set; }
    public bool Cambiado { get; private set; }
    public string Nombre => Grupo.Nombre + (Grupo.Tecnico ? "  🔒" : "");
    public string Codigo => Grupo.Codigo;
    public string Estado => Grupo.Activo ? "" : "Inactivo";
    public string Marca => Cambiado ? "●" : "";
    public string Ayuda => (Grupo.Descripcion ?? "") + (Grupo.Tecnico ? (Grupo.Descripcion is null ? "" : ". ") + "Grupo técnico: el programa lo reconoce por su código y no se puede desactivar." : "")
        + (Cambiado ? " Tiene cambios sin guardar." : "");
    public Brush Color => (Brush)Application.Current.FindResource(Grupo.Activo ? "Pincel.Tinta" : "Pincel.Apagado");

    public void Actualizar(GrupoEdicion g, int miembros, bool cambiado) { (Grupo, Miembros, Cambiado) = (g, miembros, cambiado); AvisarTodo(); }
}

/// <summary>Fila con casilla (una acción o una sociedad del grupo elegido).</summary>
internal sealed class FilaAsignacion(string clave, string area, string titulo, string detalle, string codigo, Action<FilaAsignacion, bool> alMarcar) : FilaNotificable
{
    private bool _marcada;
    public string Clave { get; } = clave;
    public string Area { get; } = area;
    public string Titulo { get; } = titulo;
    public string Detalle { get; } = detalle;
    public string Codigo { get; } = codigo;
    public string Quien { get; private set; } = "";
    public Brush ColorQuien { get; private set; } = Brushes.Gray;
    public bool Cambiada { get; private set; }
    public string Marca => Cambiada ? "●" : "";
    public string Ayuda { get; set; } = "";

    public bool Marcada
    {
        get => _marcada;
        set { if (_marcada != value) alMarcar(this, value); }
    }

    public void Actualizar(bool marcada, QuienPuede quien, bool cambiada)
    {
        (_marcada, Quien, Cambiada) = (marcada, quien.Texto, cambiada);
        ColorQuien = PestanaGruposPermisos.ColorDe(quien.Tipo);
        AvisarTodo();
    }
}

/// <summary>Miembro del grupo elegido.</summary>
internal sealed class FilaMiembro(OperadorEdicion op, string otros, bool cambiado, bool yo)
{
    public OperadorEdicion Operador { get; } = op;
    public string Nombre => Operador.Nombre + (yo ? " (tú)" : "");
    public string Tercero => $"{Operador.IdTercero} · {Operador.NombreTercero}";
    public string Otros { get; } = otros;
    public string Estado => Operador.Activo ? "Activo" : "Inactivo";
    public string Marca => cambiado ? "●" : "";
}

/// <summary>Casilla de la matriz (un grupo en una fila).</summary>
internal sealed class CeldaMatriz(int grupo, Action<CeldaMatriz, bool> alMarcar) : FilaNotificable
{
    private bool _marcada;
    public int Grupo { get; } = grupo;
    public FilaMatriz Fila { get; set; } = null!;
    public bool Cambiada { get; private set; }
    public Brush Fondo => Cambiada ? (Brush)Application.Current.FindResource("Pincel.AcentoSuave") : Brushes.Transparent;
    public bool Marcada { get => _marcada; set { if (_marcada != value) alMarcar(this, value); } }
    public void Actualizar(bool marcada, bool cambiada) { (_marcada, Cambiada) = (marcada, cambiada); AvisarTodo(); }
}

/// <summary>Fila de la matriz: una acción o una sociedad frente a todos los grupos.</summary>
internal sealed class FilaMatriz(string area, string clave, bool esSociedad, string titulo, string codigo, IReadOnlyList<CeldaMatriz> celdas) : FilaNotificable
{
    public string Area { get; } = area;
    public string Clave { get; } = clave;
    public bool EsSociedad { get; } = esSociedad;
    public string Titulo { get; } = titulo;
    public string Codigo { get; } = codigo;
    public IReadOnlyList<CeldaMatriz> Celdas { get; } = celdas;
    public string Quien { get; private set; } = "";
    public Brush ColorQuien { get; private set; } = Brushes.Gray;
    public void Actualizar(QuienPuede q) { (Quien, ColorQuien) = (q.Texto, PestanaGruposPermisos.ColorDe(q.Tipo)); Avisar(nameof(Quien)); Avisar(nameof(ColorQuien)); }
}

/// <summary>
/// Configuración › «Grupos y permisos» (seguridad/pantallas/grupos-y-permisos, maqueta v1 del 29/11): a la izquierda los grupos, a la derecha
/// el grupo elegido con sus acciones, sus sociedades y sus operadores; o la matriz de todas las acciones y sociedades frente a todos los grupos.
/// Los cambios se acumulan en pantalla y «Guardar» enseña antes quién gana o pierde cada permiso. Solo para quien tiene SEGURIDAD.OPERADORES.
/// </summary>
internal sealed class PestanaGruposPermisos : IPestanaTrabajo
{
    private readonly ServicioGruposPermisos _servicio;
    private readonly int _idOperador;
    private readonly Actor _actor;
    private readonly Action<int> _abrirFicha;
    private readonly Action<string> _avisar;
    private readonly Func<Window?> _ventana;

    private DatosGruposPermisos? _datos;
    private EstadoPermisos _original = new([], new HashSet<(string, int)>(), new HashSet<(string, int)>(), new HashSet<(int, int)>());
    private EstadoPermisos _actual;
    private int _seleccion;
    private int _siguienteNuevo = -1;
    private bool _guardadoFallido;
    private bool _cargando;

    private readonly ObservableCollection<FilaGrupoPermisos> _grupos = [];
    private readonly ObservableCollection<FilaAsignacion> _acciones = [];
    private readonly ObservableCollection<FilaAsignacion> _sociedades = [];
    private readonly ObservableCollection<FilaMiembro> _miembros = [];
    private readonly ObservableCollection<FilaMatriz> _matriz = [];

    private readonly DockPanel _vista = new();
    private readonly TablaProConta _tablaGrupos;
    private readonly TablaProConta _tablaMiembros;
    private readonly DataGrid _tablaMatriz;
    private readonly CheckBox _verInactivos = new() { Content = "Ver inactivos", IsChecked = true, VerticalAlignment = VerticalAlignment.Center,
        ToolTip = "Muestra también los grupos desactivados, que no dan ningún permiso a sus miembros" };
    private readonly TextBox _nombre = new() { Width = 260, ToolTip = "Nombre del grupo que ven los operadores. Se cambia aquí mismo (F2 en la lista)" };
    private readonly TextBox _codigo = new() { Width = 170, IsReadOnly = true, ToolTip = "Código estable del grupo; el programa lo usa para reconocer los grupos técnicos (ADMINISTRADORES). No se cambia una vez creado" };
    private readonly TextBox _descripcion = new() { MinWidth = 260, ToolTip = "Para qué sirve el grupo" };
    private readonly TextBlock _estadoGrupo = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly TabControl _pestanasGrupo = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _pie = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _guardar;
    private readonly Button _cancelar;
    private readonly Grid _porGrupo = new();
    private readonly RadioButton _vGrupo;
    private readonly RadioButton _vMatriz;
    private bool _pintando;

    public PestanaGruposPermisos(ServicioGruposPermisos servicio, int idOperador, Actor actor, Action<int> abrirFichaTercero, Action<string> avisar, Func<Window?> ventana)
    {
        (_servicio, _idOperador, _actor, _abrirFicha, _avisar, _ventana) = (servicio, idOperador, actor, abrirFichaTercero, avisar, ventana);
        _actual = _original;

        // Cabecera: título, explicación, vista y «Nuevo grupo…» (acción general).
        var cabecera = new DockPanel { Margin = new Thickness(20, 16, 20, 10) };
        var derecha = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(derecha, Dock.Right);
        var segmentado = new Border { Style = Estilo("Segmentado"), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Cómo ver los permisos" };
        var segs = new StackPanel { Orientation = Orientation.Horizontal };
        _vGrupo = new RadioButton { Content = "Por grupo", GroupName = "VistaGP", IsChecked = true, Style = Estilo("Segmento"), ToolTip = "Un grupo cada vez, con sus acciones, sus sociedades y sus operadores" };
        _vMatriz = new RadioButton { Content = "Matriz", GroupName = "VistaGP", Style = Estilo("Segmento"), ToolTip = "Todas las acciones y sociedades frente a todos los grupos en una sola tabla, para ver el reparto completo" };
        segs.Children.Add(_vGrupo);
        segs.Children.Add(_vMatriz);
        segmentado.Child = segs;
        derecha.Children.Add(segmentado);
        var nuevo = new Button { Content = "Nuevo grupo…", Style = Estilo("Boton"), ToolTip = "Crea un grupo nuevo, vacío o copiando las acciones y sociedades de otro" };
        nuevo.Click += (_, _) => NuevoGrupo(null);
        derecha.Children.Add(nuevo);
        cabecera.Children.Add(derecha);
        var textos = new StackPanel();
        textos.Children.Add(new TextBlock { Text = "Grupos y permisos", Style = Estilo("Texto.TituloPantalla") });
        textos.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Style = Estilo("Texto.Apagado"), MaxWidth = 820, HorizontalAlignment = HorizontalAlignment.Left,
            Text = "Qué puede hacer cada grupo de operadores: las acciones protegidas y las sociedades en las que entra. Los operadores se dan de alta en Terceros " +
                   "(rol «Operador ProConta»); aquí ves y cambias quién está en cada grupo.",
        });
        cabecera.Children.Add(textos);
        DockPanel.SetDock(cabecera, Dock.Top);
        _vista.Children.Add(cabecera);

        // Pie: estado de los cambios, Cancelar y Guardar.
        var pie = new Border { Style = Estilo("Barra.Pie") };
        var piePanel = new DockPanel();
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(botones, Dock.Right);
        _cancelar = new Button { Content = "Cancelar", Style = Estilo("Boton"), MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Descarta todos los cambios sin guardar de esta pantalla" };
        _cancelar.Click += (_, _) => { Descartar(); _avisar("Cambios de grupos y permisos descartados."); };
        _guardar = new Button { Content = "Guardar", Style = Estilo("Boton.Primario"), MinWidth = 80, ToolTip = CatalogoAtajos.Actual.ConTecla(OperativasPlataforma.Guardar, "Enseña lo que cambia para los operadores y guarda todos los cambios de todos los grupos") };
        TeclaEnBoton.SetOperativa(_guardar, OperativasPlataforma.Guardar);
        _guardar.Click += async (_, _) => await GuardarAsync();
        botones.Children.Add(_cancelar);
        botones.Children.Add(_guardar);
        piePanel.Children.Add(botones);
        piePanel.Children.Add(_pie);
        pie.Child = piePanel;
        DockPanel.SetDock(pie, Dock.Bottom);
        _vista.Children.Add(pie);

        // Vista por grupo: lista | separador | detalle.
        _porGrupo.Margin = new Thickness(20, 0, 20, 10);
        _porGrupo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(450), MinWidth = 240 });
        _porGrupo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        _porGrupo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 360 });

        var izquierda = new DockPanel();
        var cabLista = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(_verInactivos, Dock.Right);
        cabLista.Children.Add(_verInactivos);
        cabLista.Children.Add(new TextBlock { Text = "Grupos", Style = Estilo("Texto.Seccion"), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(cabLista, Dock.Top);
        izquierda.Children.Add(cabLista);
        _tablaGrupos = Tabla("seguridad.grupos", _grupos, "Clic derecho: renombrar, duplicar, desactivar o activar el grupo");
        _tablaGrupos.SelectionMode = DataGridSelectionMode.Single;
        _tablaGrupos.Columns.Add(ColumnaMarca());
        _tablaGrupos.Columns.Add(ColumnaTexto("Nombre", nameof(FilaGrupoPermisos.Nombre), 150, colorRuta: nameof(FilaGrupoPermisos.Color)));
        _tablaGrupos.Columns.Add(ColumnaTexto("Código", nameof(FilaGrupoPermisos.Codigo), 130, mono: true));
        _tablaGrupos.Columns.Add(ColumnaTexto("Miembros", nameof(FilaGrupoPermisos.Miembros), 74, derecha: true, ayuda: "Operadores activos del grupo"));
        _tablaGrupos.Columns.Add(ColumnaTexto("Estado", nameof(FilaGrupoPermisos.Estado), 64));
        _tablaGrupos.RowStyle = EstiloFila(nameof(FilaGrupoPermisos.Ayuda));
        _tablaGrupos.SelectionChanged += (_, _) =>
        {
            if (_pintando || _tablaGrupos.SelectedItem is not FilaGrupoPermisos f || f.Grupo.Id == _seleccion) return;
            _seleccion = f.Grupo.Id;
            PintarDetalle(reconstruir: true);
        };
        _tablaGrupos.PreviewKeyDown += (_, e) => { if (e.Key == Key.F2) { Renombrar(); e.Handled = true; } };
        _tablaGrupos.ContextMenu = MenuGrupos();
        izquierda.Children.Add(_tablaGrupos);
        _porGrupo.Children.Add(izquierda);

        var separador = new GridSplitter { Width = 8, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ToolTip = "Arrastra para cambiar el ancho de la lista" };
        Grid.SetColumn(separador, 1);
        _porGrupo.Children.Add(separador);

        var detalle = new DockPanel();
        var datos = new Grid { Margin = new Thickness(0, 0, 0, 0) };
        datos.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        datos.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        datos.RowDefinitions.Add(new RowDefinition());
        datos.RowDefinitions.Add(new RowDefinition());
        Etiqueta(datos, "Nombre", 0);
        var filaNombre = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        filaNombre.Children.Add(_nombre);
        filaNombre.Children.Add(new TextBlock { Text = "Código", Style = Estilo("Texto.Apagado"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        filaNombre.Children.Add(_codigo);
        filaNombre.Children.Add(_estadoGrupo);
        Grid.SetColumn(filaNombre, 1);
        datos.Children.Add(filaNombre);
        Etiqueta(datos, "Descripción", 1);
        Grid.SetColumn(_descripcion, 1);
        Grid.SetRow(_descripcion, 1);
        datos.Children.Add(_descripcion);
        _codigo.FontFamily = (FontFamily)Application.Current.FindResource("Fuente.Mono");
        _nombre.TextChanged += (_, _) => { if (!_pintando) CambiarGrupo(g => g with { Nombre = _nombre.Text }); };
        _descripcion.TextChanged += (_, _) => { if (!_pintando) CambiarGrupo(g => g with { Descripcion = _descripcion.Text }); };
        DockPanel.SetDock(datos, Dock.Top);
        detalle.Children.Add(datos);

        _pestanasGrupo.Items.Add(new TabItem { Header = "Acciones", ToolTip = "Acciones protegidas que puede hacer este grupo", Content = PanelAsignaciones(_acciones, "seguridad.grupos.acciones", "Acción", true,
            "Una acción sin ningún grupo la puede cualquier operador (o quien pueda la acción de la que depende). En cuanto la marcas para un grupo, solo la pueden los grupos marcados. " +
            "«Quién la puede ahora» lo calcula con lo que tienes en pantalla.") });
        _pestanasGrupo.Items.Add(new TabItem { Header = "Sociedades", ToolTip = "Sociedades en las que pueden entrar los miembros de este grupo", Content = PanelAsignaciones(_sociedades, "seguridad.grupos.sociedades", "Sociedad", false,
            "Si ningún grupo tiene sociedades asignadas, todos los operadores entran en todas. En cuanto alguna tiene un grupo, cada operador solo ve las sociedades de sus grupos activos.") });
        _tablaMiembros = Tabla("seguridad.grupos.miembros", _miembros, "Doble clic o Intro: abre la ficha del tercero en su pestaña Roles. Clic derecho: quitar del grupo");
        _tablaMiembros.SelectionMode = DataGridSelectionMode.Extended;
        _tablaMiembros.Columns.Add(ColumnaMarca());
        _tablaMiembros.Columns.Add(ColumnaTexto("Operador", nameof(FilaMiembro.Nombre), 160));
        _tablaMiembros.Columns.Add(ColumnaTexto("Tercero", nameof(FilaMiembro.Tercero), 260));
        _tablaMiembros.Columns.Add(ColumnaTexto("Otros grupos", nameof(FilaMiembro.Otros), 200));
        _tablaMiembros.Columns.Add(ColumnaTexto("Estado", nameof(FilaMiembro.Estado), 80));
        _tablaMiembros.MouseDoubleClick += (_, e) => { if (e.OriginalSource is DependencyObject d && FilaDe(d) is { Item: FilaMiembro m }) _abrirFicha(m.Operador.IdTercero); };
        _tablaMiembros.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _tablaMiembros.SelectedItem is FilaMiembro m) { _abrirFicha(m.Operador.IdTercero); e.Handled = true; }
            else if (e.Key == Key.Delete) { QuitarMiembros(); e.Handled = true; }
        };
        _tablaMiembros.ContextMenu = MenuMiembros();
        var panelMiembros = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var barraMiembros = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var anadir = new Button { Content = "Añadir operadores…", Style = Estilo("Boton"), ToolTip = "Elige operadores que ya existen para meterlos en este grupo. Los operadores nuevos se crean en Terceros" };
        anadir.Click += (_, _) => AnadirMiembros();
        DockPanel.SetDock(anadir, Dock.Right);
        barraMiembros.Children.Add(anadir);
        barraMiembros.Children.Add(new TextBlock { Text = "Doble clic o Intro abre la ficha del tercero en su pestaña Roles.", Style = Estilo("Texto.Apagado"), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(barraMiembros, Dock.Top);
        panelMiembros.Children.Add(barraMiembros);
        panelMiembros.Children.Add(_tablaMiembros);
        _pestanasGrupo.Items.Add(new TabItem { Header = "Operadores", ToolTip = "Operadores que pertenecen a este grupo", Content = panelMiembros });
        detalle.Children.Add(_pestanasGrupo);
        Grid.SetColumn(detalle, 2);
        _porGrupo.Children.Add(detalle);

        // Matriz.
        // La matriz cambia de columnas al crear grupos: tabla sencilla, sin la disposición guardada de TablaProConta.
        _tablaMatriz = new DataGrid
        {
            Style = Estilo("Tabla"), ItemsSource = _matriz, IsReadOnly = false, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserReorderColumns = false,
            HeadersVisibility = DataGridHeadersVisibility.Column, SelectionMode = DataGridSelectionMode.Single,
            ToolTip = "Marca las casillas para dar a cada grupo las acciones y sociedades",
        };
        _tablaMatriz.Margin = new Thickness(20, 0, 20, 10);
        _tablaMatriz.Visibility = Visibility.Collapsed;
        _tablaMatriz.FrozenColumnCount = 1;

        var cuerpo = new Grid();
        cuerpo.Children.Add(_porGrupo);
        cuerpo.Children.Add(_tablaMatriz);
        _vista.Children.Add(cuerpo);

        _vGrupo.Checked += (_, _) => { _porGrupo.Visibility = Visibility.Visible; _tablaMatriz.Visibility = Visibility.Collapsed; };
        _vMatriz.Checked += (_, _) =>
        {
            _porGrupo.Visibility = Visibility.Collapsed;
            _tablaMatriz.Visibility = Visibility.Visible;
            // Se construye al mostrarla: así tiene las columnas de los grupos de ahora y sus anchos se calculan con la tabla visible.
            ConstruirMatriz();
            PintarMatriz();
        };
        _verInactivos.Checked += (_, _) => PintarGrupos();
        _verInactivos.Unchecked += (_, _) => PintarGrupos();

        _ = CargarAsync();
    }

    public string Titulo => "Grupos y permisos";
    public string Ayuda => TieneCambios ? $"Grupos y permisos de los operadores · {string.Join(", ", DescribirCambios())}" : "Grupos y permisos de los operadores";
    public string Icono => "lock";
    public bool TieneCambios => ReglasGruposPermisos.Cambios(_original, _actual).Count > 0;
    public bool GuardadoFallido => _guardadoFallido;
    public object Vista => _vista;
    public IReadOnlyList<string> DescribirCambios() => ReglasGruposPermisos.Cambios(_original, _actual);
    public void AlCerrar() { }
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Descartar()
    {
        _actual = _original;
        if (_actual.Grupo(_seleccion) is null) _seleccion = _actual.Grupos.FirstOrDefault()?.Id ?? 0;
        Pintar(reconstruir: true);
    }

    internal static Brush ColorDe(TipoQuien t) => (Brush)Application.Current.FindResource(t switch
    {
        TipoQuien.Todos => "Pincel.Verde",
        TipoQuien.Nadie => "Pincel.RojoError",
        _ => "Pincel.Apagado",
    });

    private static Style Estilo(string clave) => (Style)Application.Current.FindResource(clave);

    // ---------------------------------------------------------------- carga y pintado

    /// <summary>Lee los grupos de la BD y descarta lo que hubiera en pantalla.</summary>
    internal async Task CargarAsync()
    {
        _cargando = true;
        _pie.Text = "Leyendo los grupos…";
        try
        {
            _datos = await _servicio.LeerAsync();
            _original = _actual = _datos.Estado;
            if (_actual.Grupo(_seleccion) is null) _seleccion = _actual.Grupos.FirstOrDefault()?.Id ?? 0;
            ConstruirMatriz();
            Pintar(reconstruir: true);
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
        {
            _pie.Text = $"No he podido leer los grupos: {ex.Message}. Cierra la pestaña y vuelve a abrirla; si sigue, mira Configuración › Registro de errores.";
        }
        finally { _cargando = false; }
    }

    /// <summary>Un cambio de la pantalla: nueva foto y repintado.</summary>
    private void Cambiar(EstadoPermisos nuevo, bool reconstruir = false, bool matriz = false)
    {
        if (_cargando || _datos is null) return;
        _actual = nuevo;
        if (matriz) ConstruirMatriz();
        Pintar(reconstruir);
    }

    private void CambiarGrupo(Func<GrupoEdicion, GrupoEdicion> cambio)
    {
        if (_actual.Grupo(_seleccion) is not { } g) return;
        Cambiar(_actual with { Grupos = _actual.Grupos.Select(x => x.Id == g.Id ? cambio(x) : x).ToList() }, matriz: false);
    }

    private void Pintar(bool reconstruir)
    {
        PintarGrupos();
        PintarDetalle(reconstruir);
        PintarMatriz();
        var cambios = DescribirCambios();
        _pie.Text = cambios.Count == 0 ? "Sin cambios." : $"Cambios sin guardar: {string.Join(", ", cambios)}.";
        _pie.ToolTip = _pie.Text;
        _guardar.IsEnabled = _cancelar.IsEnabled = cambios.Count > 0;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TieneCambios)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Ayuda)));
    }

    private int MiembrosActivos(int grupo) => _datos!.Operadores.Count(o => o.Activo && _actual.Miembros.Contains((o.IdOperador, grupo)));

    private void PintarGrupos()
    {
        if (_datos is null) return;
        _pintando = true;
        try
        {
            var visibles = _actual.Grupos.Where(g => _verInactivos.IsChecked == true || g.Activo || g.Id == _seleccion).ToList();
            if (_grupos.Select(f => f.Grupo.Id).SequenceEqual(visibles.Select(g => g.Id)))
            {
                foreach (var f in _grupos) f.Actualizar(_actual.Grupo(f.Grupo.Id)!, MiembrosActivos(f.Grupo.Id), ReglasGruposPermisos.GrupoCambiado(_original, _actual, f.Grupo.Id));
            }
            else
            {
                _grupos.Clear();
                foreach (var g in visibles)
                {
                    var f = new FilaGrupoPermisos(g);
                    f.Actualizar(g, MiembrosActivos(g.Id), ReglasGruposPermisos.GrupoCambiado(_original, _actual, g.Id));
                    _grupos.Add(f);
                }
            }
            _tablaGrupos.SelectedItem = _grupos.FirstOrDefault(f => f.Grupo.Id == _seleccion);
        }
        finally { _pintando = false; }
    }

    private void PintarDetalle(bool reconstruir)
    {
        if (_datos is null) return;
        var g = _actual.Grupo(_seleccion);
        _pintando = true;
        try
        {
            if (_nombre.Text != (g?.Nombre ?? "")) _nombre.Text = g?.Nombre ?? "";
            if (_descripcion.Text != (g?.Descripcion ?? "")) _descripcion.Text = g?.Descripcion ?? "";
            _codigo.Text = g?.Codigo ?? "";
            _nombre.IsEnabled = _descripcion.IsEnabled = _pestanasGrupo.IsEnabled = g is not null;
            _estadoGrupo.Text = g is { Activo: false } ? "Inactivo: no da permisos" : "";
            _estadoGrupo.Foreground = (Brush)Application.Current.FindResource("Pincel.Apagado");
        }
        finally { _pintando = false; }
        if (g is null) { _acciones.Clear(); _sociedades.Clear(); _miembros.Clear(); return; }

        if (reconstruir || _acciones.Count == 0)
        {
            _acciones.Clear();
            foreach (var a in CatalogoAcciones.Todas)
                _acciones.Add(new FilaAsignacion(a.Codigo, a.Area, a.Nombre, a.Descripcion, a.Codigo, MarcarAccion)
                {
                    Ayuda = a.Descripcion + (Acciones.Respaldo(a.Codigo) is { } r ? $". Mientras no tenga ningún grupo, la puede quien pueda «{CatalogoAcciones.Nombre(r)}»." : "")
                        + (Acciones.SoloAdministradores(a.Codigo) ? ". Mientras no tenga ningún grupo, solo los miembros activos de Administradores." : ""),
                });
            _sociedades.Clear();
            foreach (var s in _datos.Sociedades)
                _sociedades.Add(new FilaAsignacion(s.IdSociedad, "", s.Nombre, "", s.Nif, MarcarSociedad) { Ayuda = $"Sociedad {s.IdSociedad} · {s.Nombre}" });
        }
        foreach (var f in _acciones)
            f.Actualizar(_actual.Permisos.Contains((f.Clave, g.Id)), _actual.Quien(f.Clave), _actual.Permisos.Contains((f.Clave, g.Id)) != _original.Permisos.Contains((f.Clave, g.Id)));
        foreach (var f in _sociedades)
            f.Actualizar(_actual.Accesos.Contains((f.Clave, g.Id)), _actual.QuienEntra(f.Clave), _actual.Accesos.Contains((f.Clave, g.Id)) != _original.Accesos.Contains((f.Clave, g.Id)));

        _miembros.Clear();
        foreach (var o in _datos.Operadores.Where(o => _actual.Miembros.Contains((o.IdOperador, g.Id))))
        {
            var otros = string.Join(", ", _actual.Miembros.Where(m => m.Operador == o.IdOperador && m.Grupo != g.Id).Select(m => _actual.Grupo(m.Grupo)?.Nombre).OfType<string>());
            _miembros.Add(new FilaMiembro(o, otros.Length == 0 ? "—" : otros, !_original.Miembros.Contains((o.IdOperador, g.Id)), o.IdOperador == _idOperador));
        }
        ((TabItem)_pestanasGrupo.Items[0]).Header = $"Acciones {_actual.Permisos.Count(p => p.Grupo == g.Id)}";
        ((TabItem)_pestanasGrupo.Items[1]).Header = $"Sociedades {_actual.Accesos.Count(p => p.Grupo == g.Id)}";
        ((TabItem)_pestanasGrupo.Items[2]).Header = $"Operadores {MiembrosActivos(g.Id)}";
    }

    private void MarcarAccion(FilaAsignacion f, bool marcar)
    {
        var permisos = _actual.Permisos.ToHashSet();
        if (marcar) permisos.Add((f.Clave, _seleccion)); else permisos.Remove((f.Clave, _seleccion));
        Cambiar(_actual with { Permisos = permisos });
    }

    private void MarcarSociedad(FilaAsignacion f, bool marcar)
    {
        var accesos = _actual.Accesos.ToHashSet();
        if (marcar) accesos.Add((f.Clave, _seleccion)); else accesos.Remove((f.Clave, _seleccion));
        Cambiar(_actual with { Accesos = accesos });
    }

    // ---------------------------------------------------------------- matriz

    private void ConstruirMatriz()
    {
        if (_datos is null) return;
        while (_tablaMatriz.Columns.Count > 0) _tablaMatriz.Columns.RemoveAt(0);
        _matriz.Clear();
        var titulo = new DataGridTemplateColumn { Header = "Acción o sociedad", Width = 420, MinWidth = 200, CellTemplate = PlantillaTituloMatriz(), SortMemberPath = nameof(FilaMatriz.Titulo) };
        TablaProConta.SetClave(titulo, "titulo");
        _tablaMatriz.Columns.Add(titulo);
        var grupos = _actual.Grupos.ToList();
        for (var i = 0; i < grupos.Count; i++)
        {
            var g = grupos[i];
            var col = new DataGridTemplateColumn
            {
                Header = g.Activo ? g.Nombre : $"{g.Nombre} (inactivo)",
                Width = Math.Max(90, 8 * (g.Nombre.Length + (g.Activo ? 0 : 11))), MinWidth = 70, CellTemplate = PlantillaCasilla($"{nameof(FilaMatriz.Celdas)}[{i}].{nameof(CeldaMatriz.Marcada)}", $"{nameof(FilaMatriz.Celdas)}[{i}].{nameof(CeldaMatriz.Fondo)}"),
            };
            TablaProConta.SetClave(col, $"grupo{g.Id}");
            _tablaMatriz.Columns.Add(col);
        }
        _tablaMatriz.Columns.Add(ColumnaQuien(nameof(FilaMatriz.Quien), nameof(FilaMatriz.ColorQuien)));
        foreach (var a in CatalogoAcciones.Todas)
            _matriz.Add(FilaDeMatriz(a.Area, a.Codigo, false, a.Nombre, a.Codigo, grupos));
        foreach (var s in _datos.Sociedades)
            _matriz.Add(FilaDeMatriz("Sociedades en las que entra cada grupo", s.IdSociedad, true, s.Nombre, s.Nif, grupos));
        var vista = (ListCollectionView)CollectionViewSource.GetDefaultView(_matriz);
        vista.GroupDescriptions.Clear();
        vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaMatriz.Area)));
        _tablaMatriz.GroupStyle.Clear();
        _tablaMatriz.GroupStyle.Add(EstiloGrupo());
    }

    private FilaMatriz FilaDeMatriz(string area, string clave, bool sociedad, string titulo, string codigo, IReadOnlyList<GrupoEdicion> grupos)
    {
        var celdas = grupos.Select(g => new CeldaMatriz(g.Id, MarcarCelda)).ToList();
        var fila = new FilaMatriz(area, clave, sociedad, titulo, codigo, celdas);
        foreach (var c in celdas) c.Fila = fila;
        return fila;
    }

    private void MarcarCelda(CeldaMatriz c, bool marcar)
    {
        if (c.Fila.EsSociedad)
        {
            var accesos = _actual.Accesos.ToHashSet();
            if (marcar) accesos.Add((c.Fila.Clave, c.Grupo)); else accesos.Remove((c.Fila.Clave, c.Grupo));
            Cambiar(_actual with { Accesos = accesos });
        }
        else
        {
            var permisos = _actual.Permisos.ToHashSet();
            if (marcar) permisos.Add((c.Fila.Clave, c.Grupo)); else permisos.Remove((c.Fila.Clave, c.Grupo));
            Cambiar(_actual with { Permisos = permisos });
        }
    }

    private void PintarMatriz()
    {
        foreach (var f in _matriz)
        {
            foreach (var c in f.Celdas)
            {
                var k = f.EsSociedad ? _actual.Accesos.Contains((f.Clave, c.Grupo)) : _actual.Permisos.Contains((f.Clave, c.Grupo));
                var o = f.EsSociedad ? _original.Accesos.Contains((f.Clave, c.Grupo)) : _original.Permisos.Contains((f.Clave, c.Grupo));
                c.Actualizar(k, k != o);
            }
            f.Actualizar(f.EsSociedad ? _actual.QuienEntra(f.Clave) : _actual.Quien(f.Clave));
        }
    }

    // ---------------------------------------------------------------- acciones sobre grupos y miembros

    private ContextMenu MenuGrupos()
    {
        var renombrar = new MenuItem { Header = "Renombrar", InputGestureText = "F2", ToolTip = "Pone el foco en el nombre del grupo para cambiarlo" };
        renombrar.Click += (_, _) => Renombrar();
        var duplicar = new MenuItem { Header = "Duplicar como grupo nuevo…", ToolTip = "Crea un grupo nuevo con las mismas acciones y sociedades (sin operadores)" };
        duplicar.Click += (_, _) => NuevoGrupo(_seleccion);
        var activar = new MenuItem();
        activar.Click += (_, _) => CambiarGrupo(g => g with { Activo = !g.Activo });
        var menu = new ContextMenu { Items = { renombrar, duplicar, new Separator(), activar } };
        menu.Opened += (_, _) =>
        {
            var g = _actual.Grupo(_seleccion);
            renombrar.IsEnabled = duplicar.IsEnabled = activar.IsEnabled = g is not null;
            if (g is null) return;
            activar.Header = g.Activo ? "Desactivar" : "Activar";
            activar.IsEnabled = !(g.Tecnico && g.Activo);
            activar.ToolTip = g.Tecnico && g.Activo
                ? "Administradores es un grupo técnico y no se puede desactivar: sin él nadie podría gestionar la seguridad"
                : g.Activo ? "Sus miembros dejan de tener los permisos y sociedades de este grupo. No se borra nada y se puede volver a activar"
                : "Sus miembros vuelven a tener los permisos y sociedades de este grupo";
            ToolTipService.SetShowOnDisabled(activar, true);
        };
        return menu;
    }

    private ContextMenu MenuMiembros()
    {
        var abrir = new MenuItem { Header = "Abrir la ficha del tercero", InputGestureText = "Intro", ToolTip = "Abre Terceros con su ficha en la pestaña Roles: activo, contraseña y grupos" };
        abrir.Click += (_, _) => { if (_tablaMiembros.SelectedItem is FilaMiembro m) _abrirFicha(m.Operador.IdTercero); };
        var quitar = new MenuItem { Header = "Quitar del grupo", InputGestureText = "Supr" };
        quitar.Click += (_, _) => QuitarMiembros();
        var menu = new ContextMenu { Items = { abrir, new Separator(), quitar } };
        menu.Opened += (_, _) =>
        {
            var sel = _tablaMiembros.SelectedItems.OfType<FilaMiembro>().ToList();
            abrir.IsEnabled = sel.Count == 1;
            quitar.IsEnabled = sel.Count > 0;
            quitar.Header = sel.Count > 1 ? $"Quitar {sel.Count} operadores del grupo" : "Quitar del grupo";
            quitar.ToolTip = "Los saca de este grupo al guardar; siguen siendo operadores y conservan sus otros grupos";
        };
        return menu;
    }

    private void QuitarMiembros()
    {
        var sel = _tablaMiembros.SelectedItems.OfType<FilaMiembro>().Select(m => m.Operador.IdOperador).ToList();
        if (sel.Count == 0) return;
        var miembros = _actual.Miembros.ToHashSet();
        foreach (var id in sel) miembros.Remove((id, _seleccion));
        Cambiar(_actual with { Miembros = miembros });
    }

    private void Renombrar()
    {
        _vGrupo.IsChecked = true;
        _nombre.Focus();
        _nombre.SelectAll();
    }

    private void AnadirMiembros()
    {
        if (_datos is null || _actual.Grupo(_seleccion) is not { } g) return;
        var fuera = _datos.Operadores.Where(o => !_actual.Miembros.Contains((o.IdOperador, g.Id))).ToList();
        if (fuera.Count == 0) { _avisar($"Todos los operadores ya están en «{g.Nombre}»."); return; }
        var lista = new StackPanel();
        var casillas = fuera.Select(o => new CheckBox
        {
            Content = $"{o.Nombre}  ·  {o.IdTercero} {o.NombreTercero}{(o.Activo ? "" : "  (inactivo)")}", Tag = o.IdOperador, Margin = new Thickness(0, 3, 0, 3),
            ToolTip = "Marca para meterlo en el grupo",
        }).ToList();
        foreach (var c in casillas) lista.Children.Add(c);
        var contenido = new DockPanel();
        var texto = new TextBlock { Text = "Marca los operadores que quieres meter en el grupo. Para dar de alta un operador nuevo, dale el rol «Operador ProConta» en su ficha de Terceros.",
            TextWrapping = TextWrapping.Wrap, Style = Estilo("Texto.Apagado"), Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(texto, Dock.Top);
        contenido.Children.Add(texto);
        contenido.Children.Add(new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var v = new VentanaDialogo($"Añadir operadores a «{g.Nombre}»", contenido, 520, 380);
        v.Boton("Cancelar", false, "Cierra sin añadir a nadie", () => v.Close());
        v.Boton("Añadir", true, "Mete en el grupo a los operadores marcados; se graba con «Guardar»", () => { v.DialogResult = true; });
        if (v.Mostrar(_ventana()) != true) return;
        var miembros = _actual.Miembros.ToHashSet();
        foreach (var c in casillas.Where(c => c.IsChecked == true)) miembros.Add(((int)c.Tag, g.Id));
        Cambiar(_actual with { Miembros = miembros });
    }

    private void NuevoGrupo(int? copiarDe)
    {
        if (_datos is null) return;
        var nombre = new TextBox { Width = 300, ToolTip = "Nombre del grupo que verán los operadores", Text = copiarDe is int c0 && _actual.Grupo(c0) is { } o0 ? $"{o0.Nombre} (copia)" : "" };
        var codigo = new TextBox { Width = 300, ToolTip = "Código estable del grupo; se propone a partir del nombre y no se puede cambiar después", FontFamily = (FontFamily)Application.Current.FindResource("Fuente.Mono") };
        var descripcion = new TextBox { Width = 300, ToolTip = "Para qué sirve el grupo", Text = copiarDe is int c1 ? _actual.Grupo(c1)?.Descripcion ?? "" : "" };
        var copiar = new ComboBox { Width = 300, ToolTip = "Copia las acciones y las sociedades de otro grupo (no sus operadores)", DisplayMemberPath = "Nombre" };
        copiar.Items.Add(new GrupoEdicion(0, "", "— Ninguno: empieza vacío —", null, true));
        foreach (var g in _actual.Grupos) copiar.Items.Add(g);
        copiar.SelectedItem = copiar.Items.OfType<GrupoEdicion>().FirstOrDefault(g => g.Id == (copiarDe ?? 0));
        var error = new TextBlock { Foreground = (Brush)Application.Current.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
        var codigoTocado = false;
        nombre.TextChanged += (_, _) => { if (!codigoTocado) codigo.Text = ReglasGruposPermisos.CodigoDe(nombre.Text); };
        codigo.PreviewTextInput += (_, _) => codigoTocado = true;
        codigo.Text = ReglasGruposPermisos.CodigoDe(nombre.Text);

        var formulario = new Grid();
        formulario.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        formulario.ColumnDefinitions.Add(new ColumnDefinition());
        var fila = 0;
        void Campo(string etiqueta, FrameworkElement control, string? ayuda = null)
        {
            formulario.RowDefinitions.Add(new RowDefinition());
            Etiqueta(formulario, etiqueta, fila);
            var p = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            control.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(control);
            if (ayuda is not null) p.Children.Add(new TextBlock { Text = ayuda, Style = Estilo("Texto.Apagado"), Margin = new Thickness(0, 2, 0, 0) });
            Grid.SetColumn(p, 1);
            Grid.SetRow(p, fila++);
            formulario.Children.Add(p);
        }
        Campo("Nombre", nombre);
        Campo("Código", codigo, "Se propone a partir del nombre. Después no se puede cambiar.");
        Campo("Descripción", descripcion);
        Campo("Copiar permisos de", copiar);
        formulario.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(error, fila);
        Grid.SetColumn(error, 1);
        formulario.Children.Add(error);

        var v = new VentanaDialogo(copiarDe is null ? "Nuevo grupo" : "Duplicar como grupo nuevo", formulario, 560, 330);
        GrupoEdicion? creado = null;
        v.Boton("Cancelar", false, "Cierra sin crear el grupo", () => v.Close());
        v.Boton("Crear", true, "Crea el grupo en pantalla; se graba con «Guardar»", () =>
        {
            var g = new GrupoEdicion(_siguienteNuevo, codigo.Text.Trim().ToUpperInvariant(), nombre.Text.Trim(), string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim(), true);
            var prueba = _actual with { Grupos = [.. _actual.Grupos, g] };
            var errores = ReglasGruposPermisos.Comprobar(_actual, prueba, _datos.Operadores, _idOperador).Where(e => e.Codigo.StartsWith("Seguridad.Grupo", StringComparison.Ordinal)).ToList();
            if (errores.Count > 0) { error.Text = string.Join(Environment.NewLine, errores.Select(e => $"{e.Mensaje} {e.AccionCorrectora}")); return; }
            creado = g;
            v.DialogResult = true;
        });
        v.AlAbrir = () => nombre.Focus();
        if (v.Mostrar(_ventana()) != true || creado is null) return;
        _siguienteNuevo--;
        var permisos = _actual.Permisos.ToHashSet();
        var accesos = _actual.Accesos.ToHashSet();
        if (copiar.SelectedItem is GrupoEdicion { Id: not 0 } origen)
        {
            permisos.UnionWith(_actual.Permisos.Where(p => p.Grupo == origen.Id).Select(p => (p.Accion, creado.Id)));
            accesos.UnionWith(_actual.Accesos.Where(p => p.Grupo == origen.Id).Select(p => (p.Sociedad, creado.Id)));
        }
        _seleccion = creado.Id;
        _vGrupo.IsChecked = true;
        Cambiar(_actual with { Grupos = [.. _actual.Grupos, creado], Permisos = permisos, Accesos = accesos }, reconstruir: true, matriz: true);
    }

    // ---------------------------------------------------------------- guardar

    public async Task<bool> GuardarAsync()
    {
        if (_datos is null || !TieneCambios) return true;
        while (true)
        {
            var errores = ReglasGruposPermisos.Comprobar(_original, _actual, _datos.Operadores, _idOperador);
            var consecuencias = ReglasGruposPermisos.Consecuencias(_original, _actual, _datos.Operadores, _datos.Sociedades);
            var avisos = ReglasGruposPermisos.Avisos(_actual, _datos.Operadores, _datos.Sociedades);
            var decision = Revisar(errores, consecuencias, avisos);
            if (decision == Decision.Arreglar) { DarSeguridadAAdministradores(); continue; }
            if (decision != Decision.Guardar) return false;
            var r = await _servicio.GuardarAsync(_original, _actual, _idOperador, _actor);
            if (!r.EsCorrecto)
            {
                _guardadoFallido = true;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GuardadoFallido)));
                Mensaje("No se ha guardado", string.Join(Environment.NewLine + Environment.NewLine, r.Errores.Select(e => e.TextoOperador())));
                return false;
            }
            _guardadoFallido = false;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GuardadoFallido)));
            var seleccion = _actual.Grupo(_seleccion);
            await CargarAsync();
            if (seleccion is { EsNuevo: true }) _seleccion = _actual.Grupos.FirstOrDefault(g => g.Codigo == seleccion.Codigo)?.Id ?? _seleccion;
            Pintar(reconstruir: true);
            _avisar("Guardado: grupos, permisos y sociedades al día. Los operadores con el programa abierto lo notan en su próxima operación.");
            return true;
        }
    }

    private void DarSeguridadAAdministradores()
    {
        if (_actual.Administradores is not { } a) return;
        var permisos = _actual.Permisos.ToHashSet();
        permisos.Add((Acciones.Operadores, a.Id));
        var miembros = _actual.Miembros.ToHashSet();
        miembros.Add((_idOperador, a.Id));
        Cambiar(_actual with { Permisos = permisos, Miembros = miembros, Grupos = _actual.Grupos.Select(g => g.Id == a.Id ? g with { Activo = true } : g).ToList() });
    }

    private enum Decision { Volver, Guardar, Arreglar }

    /// <summary>Diálogo «Revisa antes de guardar»: errores (con su arreglo), avisos y lo que cambia para cada operador activo.</summary>
    private Decision Revisar(IReadOnlyList<Error> errores, IReadOnlyList<Consecuencia> consecuencias, IReadOnlyList<string> avisos)
    {
        var panel = new StackPanel();
        var decision = Decision.Volver;
        VentanaDialogo? v = null;
        var texto = new System.Text.StringBuilder();
        foreach (var e in errores)
        {
            var caja = new Border { Background = (Brush)Application.Current.FindResource("Pincel.RojoSuave"), BorderBrush = (Brush)Application.Current.FindResource("Pincel.RojoBorde"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 10) };
            var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = "✕ " + e.Mensaje, FontWeight = FontWeights.SemiBold, Foreground = (Brush)Application.Current.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap });
            p.Children.Add(new TextBlock { Text = $"{e.Causa} {e.AccionCorrectora}".Trim(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            texto.AppendLine($"✕ {e.TextoOperador()}");
            if (e.Codigo is "Seguridad.SinGestorSeguridad" or "Seguridad.QuitarsePermisoSeguridad" && _actual.Administradores is not null)
            {
                var arreglar = new Button { Content = "Dar la acción a Administradores", Style = Estilo("Boton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0),
                    ToolTip = "Marca «Gestionar operadores, grupos y permisos» para Administradores (y te deja en ese grupo) y vuelve a revisar" };
                arreglar.Click += (_, _) => { decision = Decision.Arreglar; v!.Close(); };
                p.Children.Add(arreglar);
            }
            caja.Child = p;
            panel.Children.Add(caja);
        }
        if (avisos.Count > 0)
        {
            var caja = new Border { Background = (Brush)Application.Current.FindResource("Pincel.AvisoSuave"), BorderBrush = (Brush)Application.Current.FindResource("Pincel.AvisoBorde"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 10) };
            caja.Child = new TextBlock { Text = "⚠ " + string.Join(Environment.NewLine + "⚠ ", avisos), TextWrapping = TextWrapping.Wrap };
            foreach (var a in avisos) texto.AppendLine($"⚠ {a}");
            panel.Children.Add(caja);
        }
        if (consecuencias.Count == 0)
        {
            var t = $"Los cambios no cambian lo que puede hacer ningún operador activo ({string.Join(", ", DescribirCambios())}).";
            panel.Children.Add(new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap });
            texto.AppendLine(t);
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = "Esto es lo que cambia para los operadores activos:", Margin = new Thickness(0, 0, 0, 6) });
            texto.AppendLine("Esto es lo que cambia para los operadores activos:");
            foreach (var c in consecuencias)
            {
                var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 3, 0, 3) };
                tb.Inlines.Add(new Run("• " + c.Que) { FontWeight = FontWeights.SemiBold });
                tb.Inlines.Add(new Run($": {c.Antes} → "));
                tb.Inlines.Add(new Run(c.Despues) { FontWeight = FontWeights.SemiBold });
                tb.Inlines.Add(new Run("."));
                if (c.Pierden.Count > 0) tb.Inlines.Add(new Run($" Dejan de poder: {string.Join(", ", c.Pierden)}.") { Foreground = (Brush)Application.Current.FindResource("Pincel.RojoError") });
                if (c.Ganan.Count > 0) tb.Inlines.Add(new Run($" Pasan a poder: {string.Join(", ", c.Ganan)}.") { Foreground = (Brush)Application.Current.FindResource("Pincel.Verde") });
                panel.Children.Add(tb);
                texto.AppendLine($"• {c.Que}: {c.Antes} → {c.Despues}." + (c.Pierden.Count > 0 ? $" Dejan de poder: {string.Join(", ", c.Pierden)}." : "") + (c.Ganan.Count > 0 ? $" Pasan a poder: {string.Join(", ", c.Ganan)}." : ""));
            }
        }
        panel.Children.Add(new TextBlock { Text = "Los operadores que tengan el programa abierto lo notan en su próxima operación. Queda anotado en la auditoría de seguridad.",
            Style = Estilo("Texto.Apagado"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });

        v = new VentanaDialogo(errores.Count > 0 ? "No se puede guardar todavía" : "Revisa antes de guardar", new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 680, 440);
        v.Boton("Copiar", false, "Copia este resumen al portapapeles", () =>
        {
            try { Clipboard.SetText(texto.ToString()); _avisar("Resumen copiado al portapapeles."); }
            catch (System.Runtime.InteropServices.ExternalException) { _avisar("No he podido copiar: otro programa tiene ocupado el portapapeles. Inténtalo otra vez."); }
        });
        v.Boton(errores.Count > 0 ? "Volver" : "Volver sin guardar", false, "Vuelve a la pantalla sin guardar", () => v.Close());
        var guardar = v.Boton("Guardar", true, errores.Count > 0 ? "Corrige antes lo que dice el recuadro rojo" : "Guarda todos los cambios", () => { decision = Decision.Guardar; v.Close(); });
        guardar.IsEnabled = errores.Count == 0;
        ToolTipService.SetShowOnDisabled(guardar, true);
        v.Mostrar(_ventana());
        return decision;
    }

    private void Mensaje(string titulo, string texto)
    {
        var tb = new TextBox { Text = texto, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            ToolTip = "Puedes seleccionar y copiar el texto" };
        var v = new VentanaDialogo(titulo, tb, 520, 260);
        v.Boton("Cerrar", true, "Cierra el mensaje", () => v.Close());
        v.Mostrar(_ventana());
    }

    // ---------------------------------------------------------------- piezas de la vista

    private static TablaProConta Tabla(string? clave, System.Collections.IEnumerable filas, string ayuda) => new()
    {
        ClavePreferencias = clave, ItemsSource = filas, AutoGenerateColumns = false, IsReadOnly = false, CanUserAddRows = false, CanUserDeleteRows = false,
        HeadersVisibility = DataGridHeadersVisibility.Column, ToolTip = ayuda,
    };

    private static DataGridTextColumn ColumnaTexto(string titulo, string campo, double ancho, bool mono = false, bool derecha = false, string? ayuda = null, string? colorRuta = null)
    {
        var estilo = new Style(typeof(TextBlock), (Style)Application.Current.FindResource(mono ? "Texto.Celda.Mono" : "Texto.Celda"));
        if (derecha) estilo.Setters.Add(new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right));
        if (colorRuta is not null) estilo.Setters.Add(new Setter(TextBlock.ForegroundProperty, new Binding(colorRuta)));
        if (ayuda is not null) estilo.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, ayuda));
        var c = new DataGridTextColumn
        {
            Header = titulo, Binding = new Binding(campo) { Mode = BindingMode.OneWay }, Width = ancho, IsReadOnly = true, ElementStyle = estilo, SortMemberPath = campo,
        };
        TablaProConta.SetClave(c, campo);
        return c;
    }

    /// <summary>Columna estrecha con el punto naranja de «cambio sin guardar».</summary>
    private static DataGridTextColumn ColumnaMarca()
    {
        var estilo = new Style(typeof(TextBlock));
        estilo.Setters.Add(new Setter(TextBlock.ForegroundProperty, Application.Current.FindResource("Pincel.Acento")));
        estilo.Setters.Add(new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center));
        estilo.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
        estilo.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, "Cambio sin guardar"));
        var c = new DataGridTextColumn { Header = "", Binding = new Binding("Marca") { Mode = BindingMode.OneWay }, Width = 22, MinWidth = 22, IsReadOnly = true, ElementStyle = estilo, CanUserResize = false };
        TablaProConta.SetClave(c, "marca");
        TablaProConta.SetSiempreVisible(c, true);
        return c;
    }

    private static DataGridTemplateColumn ColumnaQuien(string campo, string color)
    {
        var f = new FrameworkElementFactory(typeof(TextBlock));
        f.SetBinding(TextBlock.TextProperty, new Binding(campo) { Mode = BindingMode.OneWay });
        f.SetBinding(TextBlock.ForegroundProperty, new Binding(color) { Mode = BindingMode.OneWay });
        f.SetBinding(FrameworkElement.ToolTipProperty, new Binding(campo) { Mode = BindingMode.OneWay });
        f.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        f.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        f.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 6, 0));
        var c = new DataGridTemplateColumn
        {
            // Ancho fijo: una columna proporcional con mínimo encoge las demás (la casilla) cuando no caben; mejor la barra horizontal.
            Header = "Quién la puede ahora", Width = 320, MinWidth = 120, CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = campo,
        };
        TablaProConta.SetClave(c, "quien");
        return c;
    }

    /// <summary>Casilla que se marca con un solo clic (sin entrar antes en edición de la celda).</summary>
    private static DataTemplate PlantillaCasilla(string ruta, string? fondo = null)
    {
        var borde = new FrameworkElementFactory(typeof(Border));
        if (fondo is not null) borde.SetBinding(Border.BackgroundProperty, new Binding(fondo) { Mode = BindingMode.OneWay });
        var c = new FrameworkElementFactory(typeof(CheckBox));
        c.SetBinding(ToggleButton.IsCheckedProperty, new Binding(ruta) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        c.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        c.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        c.SetValue(UIElement.FocusableProperty, false);
        borde.AppendChild(c);
        return new DataTemplate { VisualTree = borde };
    }

    private static DataTemplate PlantillaTituloMatriz()
    {
        var p = new FrameworkElementFactory(typeof(StackPanel));
        p.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        p.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        p.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 6, 0));
        var t = new FrameworkElementFactory(typeof(TextBlock));
        t.SetBinding(TextBlock.TextProperty, new Binding(nameof(FilaMatriz.Titulo)) { Mode = BindingMode.OneWay });
        var c = new FrameworkElementFactory(typeof(TextBlock));
        c.SetBinding(TextBlock.TextProperty, new Binding(nameof(FilaMatriz.Codigo)) { Mode = BindingMode.OneWay });
        c.SetValue(TextBlock.ForegroundProperty, Application.Current.FindResource("Pincel.Apagado"));
        c.SetValue(TextBlock.FontFamilyProperty, Application.Current.FindResource("Fuente.Mono"));
        c.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
        p.AppendChild(t);
        p.AppendChild(c);
        return new DataTemplate { VisualTree = p };
    }

    private static GroupStyle EstiloGrupo()
    {
        var t = new FrameworkElementFactory(typeof(TextBlock));
        t.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        t.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        t.SetValue(TextBlock.ForegroundProperty, Application.Current.FindResource("Pincel.Apagado"));
        t.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 8, 0, 4));
        return new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = t } };
    }

    private static Style EstiloFila(string ayuda)
    {
        var baseFila = Application.Current.TryFindResource(typeof(DataGridRow)) as Style;
        var s = new Style(typeof(DataGridRow), baseFila);
        s.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(ayuda)));
        return s;
    }

    /// <summary>Lista de acciones o de sociedades con su casilla y «quién la puede ahora».</summary>
    private FrameworkElement PanelAsignaciones(ObservableCollection<FilaAsignacion> filas, string clave, string titulo, bool agrupar, string nota)
    {
        var panel = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var aviso = new Border { Background = (Brush)Application.Current.FindResource("Pincel.AzulSuave"), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8) };
        aviso.Child = new TextBlock { Text = "ⓘ  " + nota, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(aviso, Dock.Top);
        panel.Children.Add(aviso);
        var tabla = Tabla(clave, filas, "Marca la casilla para darle al grupo esta " + (agrupar ? "acción" : "sociedad"));
        tabla.SelectionMode = DataGridSelectionMode.Single;
        tabla.Columns.Add(ColumnaMarca());
        var casilla = new DataGridTemplateColumn { Header = "", Width = 44, MinWidth = 44, CellTemplate = PlantillaCasilla(nameof(FilaAsignacion.Marcada)), CanUserResize = false };
        TablaProConta.SetClave(casilla, "casilla");
        TablaProConta.SetSiempreVisible(casilla, true);
        tabla.Columns.Add(casilla);
        tabla.Columns.Add(ColumnaTexto(titulo, nameof(FilaAsignacion.Titulo), agrupar ? 290 : 320));
        // Qué permite cada acción va en el tooltip de la fila, para que «Quién la puede ahora» quepa sin barra.
        tabla.Columns.Add(ColumnaTexto(agrupar ? "Código" : "NIF", nameof(FilaAsignacion.Codigo), agrupar ? 230 : 110, mono: true));
        tabla.Columns.Add(ColumnaQuien(nameof(FilaAsignacion.Quien), nameof(FilaAsignacion.ColorQuien)));
        tabla.RowStyle = EstiloFila(nameof(FilaAsignacion.Ayuda));
        // Espacio alterna la casilla de la fila elegida, para trabajar con teclado.
        tabla.PreviewKeyDown += (_, e) => { if (e.Key == Key.Space && tabla.SelectedItem is FilaAsignacion f) { f.Marcada = !f.Marcada; e.Handled = true; } };
        if (agrupar)
        {
            var vista = (ListCollectionView)CollectionViewSource.GetDefaultView(filas);
            vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaAsignacion.Area)));
            tabla.GroupStyle.Add(EstiloGrupo());
        }
        panel.Children.Add(tabla);
        return panel;
    }

    private static void Etiqueta(Grid g, string texto, int fila)
    {
        var t = new TextBlock { Text = texto, Style = Estilo("Texto.Apagado"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 8) };
        Grid.SetRow(t, fila);
        g.Children.Add(t);
    }

    private static DataGridRow? FilaDe(DependencyObject? d)
    {
        while (d is not null and not DataGridRow) d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as DataGridRow;
    }
}

/// <summary>Diálogo redimensionable con un contenido y botones al pie (Guardar/Cancelar a la derecha).</summary>
internal sealed class VentanaDialogo : Window
{
    private readonly StackPanel _botones = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    public Action? AlAbrir { get; set; }

    public VentanaDialogo(string titulo, UIElement contenido, double ancho, double alto)
    {
        Title = $"ProContaVF · {titulo}";
        Style = (Style)Application.Current.FindResource("Ventana.ProConta");
        Width = ancho;
        Height = alto;
        MinWidth = 360;
        MinHeight = 200;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var raiz = new DockPanel { Margin = new Thickness(20) };
        var cab = new TextBlock { Text = titulo, Style = (Style)FindResource("Texto.Titulo"), Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(cab, Dock.Top);
        raiz.Children.Add(cab);
        _botones.Margin = new Thickness(0, 14, 0, 0);
        DockPanel.SetDock(_botones, Dock.Bottom);
        raiz.Children.Add(_botones);
        raiz.Children.Add(contenido);
        Content = raiz;
        Loaded += (_, _) => AlAbrir?.Invoke();
    }

    public Button Boton(string texto, bool principal, string ayuda, Action accion)
    {
        var b = new Button { Content = texto, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), ToolTip = ayuda, IsDefault = principal,
            Style = (Style)FindResource(principal ? "Boton.Primario" : "Boton"), IsCancel = texto.StartsWith("Cancelar", StringComparison.Ordinal) || texto.StartsWith("Volver", StringComparison.Ordinal) };
        b.Click += (_, _) => accion();
        _botones.Children.Add(b);
        return b;
    }

    public bool? Mostrar(Window? propietario)
    {
        if (propietario is not null) Owner = propietario; else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return ShowDialog();
    }
}
