using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Datos.Persistencia;
using ProConta.Implantacion.ContaSol;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Tablas;

namespace ProConta.App;

/// <summary>Una empresa de ContaSol en la lista de la izquierda.</summary>
internal sealed class FilaEmpresaContaSol(EmpresaListadaContaSol empresa) : INotifyPropertyChanged
{
    private string _importados = "";
    public EmpresaListadaContaSol Empresa { get; } = empresa;
    public string Codigo => Empresa.Codigo;
    public string Nombre => Empresa.Nombre.Length > 0 ? Empresa.Nombre : Empresa.EnGeneral ? "(sin nombre)" : "(no está en F_EMP)";
    public string Nif => Empresa.Nif.Length > 0 ? Empresa.Nif : "sin NIF";
    public string Ejercicios => Empresa.Ejercicios.Count == 0 ? "ninguno"
        : $"{Empresa.Ejercicios[0].Ejercicio}–{Empresa.Ejercicios[^1].Ejercicio} ({Empresa.Ejercicios.Count})";
    public string Importados { get => _importados; set { _importados = value; Cambio(); } }
    public string Ayuda => Empresa.Importable ? "Clic para ver sus ejercicios" : "No tiene ninguna BD de ejercicio en Datos\\CS: no hay nada que importar";
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Cambio([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}

/// <summary>Un ejercicio de la empresa elegida: su BD de ContaSol y su situación en ProContaVF.</summary>
internal sealed class FilaEjercicioContaSol(FicheroEjercicioContaSol fichero) : INotifyPropertyChanged
{
    private SituacionEjercicioContaSol? _situacion;
    private ImportacionRegistrada? _ultima;
    private int? _asientosContaSol;
    private bool _importando;

    public FicheroEjercicioContaSol Fichero { get; } = fichero;
    public int Ejercicio => Fichero.Ejercicio;
    public string Nombre => Fichero.Nombre;
    public string Modificada => Fichero.Modificado.ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture);
    public ImportacionRegistrada? Ultima { get => _ultima; set { _ultima = value; Todo(); } }
    public SituacionEjercicioContaSol? Situacion { get => _situacion; set { _situacion = value; Todo(); } }
    public bool Importando { get => _importando; set { _importando = value; Todo(); } }
    public int? AsientosContaSolNumero { get => _asientosContaSol; set { _asientosContaSol = value; Todo(); } }

    public string SituacionTexto => Importando ? "Importando…" : Situacion is { } s ? ExploradorContaSol.Texto(s) : "Comprobando…";
    public string SituacionAyuda => Situacion is { } s ? ExploradorContaSol.Explicacion(s, Fichero) : "Comparando la BD de ContaSol con la última importación…";
    public string UltimaImportacion => Ultima is null ? "—" : Ultima.Inicio.ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture);
    public string AsientosContaSol => AsientosContaSolNumero?.ToString("N0", CultureInfo.CurrentCulture) ?? "…";
    public string EnProConta => Ultima is null ? "—" : Ultima.Asientos.ToString("N0", CultureInfo.CurrentCulture);
    public string Incidencias => Ultima is null || Ultima.Incidencias == 0 ? "—"
        : Ultima.Bloqueantes > 0 ? $"{Ultima.Incidencias} ({Ultima.Bloqueantes} bloq.)" : Ultima.Incidencias.ToString(CultureInfo.CurrentCulture);
    public string IncidenciasAyuda => Ultima is null ? "Sin importaciones" :
        $"Última importación: {Ultima.Bloqueantes} bloqueantes, {Ultima.Advertencias} advertencias y {Ultima.Informativas} informativas. Selecciona el ejercicio para verlas abajo.";

    /// <summary>Clave de color de la situación (Verde, Ambar, Rojo o Apagado), para la pastilla.</summary>
    public string Tono => Importando ? "Azul" : Situacion switch
    {
        SituacionEjercicioContaSol.Importado => "Verde",
        SituacionEjercicioContaSol.ImportadoConIncidencias or SituacionEjercicioContaSol.CambiadoEnContaSol or SituacionEjercicioContaSol.Interrumpida => "Ambar",
        SituacionEjercicioContaSol.Fallida or SituacionEjercicioContaSol.OtraVersion => "Rojo",
        _ => "Apagado",
    };

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Todo() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}

/// <summary>Una incidencia para la tabla de la pantalla.</summary>
internal sealed record FilaIncidenciaContaSol(int Ejercicio, string Gravedad, string Fase, string Tabla, string? Clave, string Explicacion, string Codigo);

/// <summary>
/// Pestaña «Importar ContaSol» (implantacion/importador-contasol 2026-11-29, maqueta v2): la primera vez pide dónde está contasol.exe y lo
/// guarda en la BD; desde ahí lee las empresas de ContaSol (F_EMP de General.accdb) y sus BD de ejercicio (Datos\CS), enseña la situación de
/// cada ejercicio en ProContaVF e importa los seleccionados (clic derecho: Simular, Importar, Ver incidencias, Abrir la carpeta), en orden de
/// ejercicio y sin duplicar.
/// </summary>
internal sealed class PestanaImportarContaSol : IPestanaTrabajo
{
    private readonly ImportadorContaSol _importador;
    private readonly ExploradorContaSol _explorador;
    private readonly Actor _actor;
    private readonly Func<Task<bool>> _puedeImportar;
    private readonly Func<Window?> _ventana;
    private readonly Action<string> _avisar;

    private readonly ObservableCollection<FilaEmpresaContaSol> _empresas = [];
    private readonly ObservableCollection<FilaEjercicioContaSol> _ejercicios = [];
    private readonly ObservableCollection<FilaIncidenciaContaSol> _incidencias = [];
    private readonly Dictionary<string, (DateTime Modificado, int? Asientos)> _cacheAsientos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime Modificado, string Huella)> _cacheHuellas = new(StringComparer.OrdinalIgnoreCase);
    private List<EmpresaListadaContaSol> _todas = [];
    private UbicacionContaSol? _ubicacion;
    private CancellationTokenSource? _cancelacion;
    private int _cargaEmpresa;
    private bool _empresaBloqueada;

    private readonly Grid _vista;
    private readonly Button _botonCambiar;
    private readonly Border _banda;
    private readonly TextBlock _rutaTexto = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _rutaResumen = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Grid _cuerpo;
    private readonly StackPanel _primera;
    private readonly Border _errorUbicacion;
    private readonly TextBlock _errorTexto = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _primeraTitulo = new();
    private readonly TextBox _rutaEntrada = new() { MinWidth = 380 };
    private readonly TablaProConta _tablaEmpresas;
    private readonly CheckBox _mostrarTodas;
    private readonly TextBlock _empresaTitulo = new();
    private readonly TextBlock _empresaResumen = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Border _destino;
    private readonly TextBlock _destinoTexto = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _seleccionTexto = new();
    private readonly TablaProConta _tablaEjercicios;
    private readonly TextBlock _incidenciasTitulo = new() { Text = "Incidencias" };
    private readonly TextBlock _avance = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly ProgressBar _barra = new() { Height = 6, Minimum = 0, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
    private readonly Button _botonCancelar;

    public PestanaImportarContaSol(ImportadorContaSol importador, ExploradorContaSol explorador, Actor actor, Func<Task<bool>> puedeImportar, Func<Window?> ventana,
        Action<string> avisar)
    {
        (_importador, _explorador, _actor, _puedeImportar, _ventana, _avisar) = (importador, explorador, actor, puedeImportar, ventana, avisar);
        _vista = new Grid { Margin = new Thickness(20, 16, 20, 12) };
        foreach (var alto in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            _vista.RowDefinitions.Add(new RowDefinition { Height = alto });

        // Cabecera: título y la acción general.
        var cabecera = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        _botonCambiar = Boton("Cambiar ubicación…", OperativasImportarContaSol.CambiarUbicacion,
            "Elige otro contasol.exe; la nueva ubicación se guarda en la BD para las próximas veces", () => MostrarPrimera(null));
        DockPanel.SetDock(_botonCambiar, Dock.Right);
        _botonCambiar.VerticalAlignment = VerticalAlignment.Top;
        cabecera.Children.Add(_botonCambiar);
        var titulos = new StackPanel();
        titulos.Children.Add(new TextBlock { Text = "Importar ContaSol", Style = Estilo("Texto.TituloPantalla") });
        titulos.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Style = Estilo("Texto.Apagado"), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left,
            Text = "Trae a ProContaVF la contabilidad de las empresas y ejercicios de ContaSol. Reimportar un ejercicio sustituye lo importado antes, sin duplicar. No se escribe nada en ContaSol.",
        });
        cabecera.Children.Add(titulos);
        _vista.Children.Add(cabecera);

        // Banda de la ubicación.
        var banda = new DockPanel();
        var releer = Boton("Volver a leer", OperativasImportarContaSol.VolverALeer,
            "Vuelve a leer las empresas y las BD de ContaSol, por ejemplo después de crear un ejercicio en ContaSol", () => _ = LeerContaSolAsync());
        releer.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(releer, Dock.Right);
        banda.Children.Add(releer);
        var textosBanda = new StackPanel();
        textosBanda.Children.Add(new TextBlock { Text = "Ubicación de ContaSol", Style = Estilo("Texto.Apagado") });
        _rutaTexto.Style = Estilo("Texto.Mono");
        textosBanda.Children.Add(_rutaTexto);
        _rutaResumen.Style = Estilo("Texto.Apagado");
        textosBanda.Children.Add(_rutaResumen);
        banda.Children.Add(textosBanda);
        _banda = new Border
        {
            Child = banda, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = Pincel("Pincel.Fondo"), BorderBrush = Pincel("Pincel.Linea"),
        };
        Grid.SetRow(_banda, 1);
        _vista.Children.Add(_banda);

        // Cuerpo: empresas a la izquierda; ejercicios e incidencias a la derecha.
        _cuerpo = new Grid();
        _cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400), MinWidth = 260 });
        _cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _cuerpo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 400 });

        var izquierda = new DockPanel { Margin = new Thickness(0, 0, 8, 0) };
        var tituloEmpresas = new TextBlock { Text = "Empresas de ContaSol", Style = Estilo("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(tituloEmpresas, Dock.Top);
        izquierda.Children.Add(tituloEmpresas);
        _mostrarTodas = new CheckBox
        {
            Content = "Mostrar también las que no tienen ejercicios", Margin = new Thickness(0, 8, 0, 0),
            ToolTip = "Muestra las empresas de F_EMP que no tienen ninguna BD de ejercicio en Datos\\CS",
        };
        _mostrarTodas.Click += (_, _) => FiltrarEmpresas(Seleccionada()?.Codigo);
        DockPanel.SetDock(_mostrarTodas, Dock.Bottom);
        izquierda.Children.Add(_mostrarTodas);
        _tablaEmpresas = Tabla("implantacion.contasol.empresas", "Empresas de ContaSol", _empresas, DataGridSelectionMode.Single,
            ("Código", nameof(FilaEmpresaContaSol.Codigo), 60, null), ("Empresa", nameof(FilaEmpresaContaSol.Nombre), 170, null),
            ("NIF", nameof(FilaEmpresaContaSol.Nif), 90, null), ("Ejercicios", nameof(FilaEmpresaContaSol.Ejercicios), 120, null),
            ("Importados", nameof(FilaEmpresaContaSol.Importados), 150, null));
        _tablaEmpresas.ToolTip = "Elige una empresa para ver sus ejercicios";
        _tablaEmpresas.SelectionChanged += (_, _) => { if (Seleccionada() is { } e) _ = CargarEmpresaAsync(e.Empresa); };
        izquierda.Children.Add(_tablaEmpresas);
        _cuerpo.Children.Add(izquierda);

        var divisor = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ToolTip = "Arrastra para cambiar el ancho" };
        Grid.SetColumn(divisor, 1);
        _cuerpo.Children.Add(divisor);

        var derecha = new Grid { Margin = new Thickness(8, 0, 0, 0) };
        foreach (var alto in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(3, GridUnitType.Star), GridLength.Auto, new GridLength(2, GridUnitType.Star) })
            derecha.RowDefinitions.Add(new RowDefinition { Height = alto });
        var cabEmpresa = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        _empresaTitulo.Style = Estilo("Texto.Titulo");
        cabEmpresa.Children.Add(_empresaTitulo);
        _empresaResumen.Style = Estilo("Texto.Apagado");
        cabEmpresa.Children.Add(_empresaResumen);
        derecha.Children.Add(cabEmpresa);
        _destino = new Border { Child = _destinoTexto, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8) };
        Grid.SetRow(_destino, 1);
        derecha.Children.Add(_destino);
        var cabEjercicios = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        cabEjercicios.Children.Add(new TextBlock { Text = "Ejercicios", Style = Estilo("Texto.Seccion"), Margin = new Thickness(0, 0, 10, 0) });
        _seleccionTexto.Style = Estilo("Texto.Apagado");
        _seleccionTexto.VerticalAlignment = VerticalAlignment.Bottom;
        cabEjercicios.Children.Add(_seleccionTexto);
        Grid.SetRow(cabEjercicios, 2);
        derecha.Children.Add(cabEjercicios);

        _tablaEjercicios = Tabla("implantacion.contasol.ejercicios", "Ejercicios de ContaSol", _ejercicios, DataGridSelectionMode.Extended,
            ("Ejercicio", nameof(FilaEjercicioContaSol.Ejercicio), 70, null), ("BD de ContaSol", nameof(FilaEjercicioContaSol.Nombre), 130, null),
            ("Modificada", nameof(FilaEjercicioContaSol.Modificada), 120, null));
        _tablaEjercicios.Columns.Add(ColumnaSituacion());
        foreach (var (t, campo, ancho, ayuda) in new (string, string, double, string?)[]
                 {
                     ("Última importación", nameof(FilaEjercicioContaSol.UltimaImportacion), 130, null),
                     ("Asientos ContaSol", nameof(FilaEjercicioContaSol.AsientosContaSol), 110, null),
                     ("En ProContaVF", nameof(FilaEjercicioContaSol.EnProConta), 100, null),
                     ("Incidencias", nameof(FilaEjercicioContaSol.Incidencias), 100, nameof(FilaEjercicioContaSol.IncidenciasAyuda)),
                 })
            _tablaEjercicios.Columns.Add(Columna(t, campo, ancho, ayuda, derecha: campo is nameof(FilaEjercicioContaSol.AsientosContaSol) or nameof(FilaEjercicioContaSol.EnProConta)));
        _tablaEjercicios.ToolTip = "Clic derecho sobre los ejercicios seleccionados para simular o importar. Ctrl+A los selecciona todos.";
        _tablaEjercicios.ContextMenu = MenuEjercicios();
        _tablaEjercicios.SelectionChanged += (_, _) => { ActualizarSeleccion(); _ = MostrarIncidenciasGuardadasAsync(); };
        _tablaEjercicios.InputBindings.Add(new Atajo(OperativasImportarContaSol.Simular, new ComandoDelegado(() => _ = SimularAsync(), PuedeSimularOImportar)));
        _tablaEjercicios.InputBindings.Add(new Atajo(OperativasImportarContaSol.Importar, new ComandoDelegado(() => _ = ImportarAsync(), PuedeSimularOImportar)));
        _tablaEjercicios.InputBindings.Add(new Atajo(OperativasImportarContaSol.VerIncidencias, new ComandoDelegado(() => _ = MostrarIncidenciasGuardadasAsync(), () => SeleccionUna() is not null)));
        _tablaEjercicios.InputBindings.Add(new Atajo(OperativasImportarContaSol.AbrirCarpeta, new ComandoDelegado(AbrirCarpeta, () => SeleccionUna() is not null)));
        Grid.SetRow(_tablaEjercicios, 3);
        derecha.Children.Add(_tablaEjercicios);

        _incidenciasTitulo.Style = Estilo("Texto.Seccion");
        _incidenciasTitulo.Margin = new Thickness(0, 10, 0, 6);
        Grid.SetRow(_incidenciasTitulo, 4);
        derecha.Children.Add(_incidenciasTitulo);
        var tablaIncidencias = Tabla("implantacion.contasol.incidencias", "Incidencias de la importación de ContaSol", _incidencias, DataGridSelectionMode.Extended,
            ("Ejercicio", nameof(FilaIncidenciaContaSol.Ejercicio), 70, null), ("Gravedad", nameof(FilaIncidenciaContaSol.Gravedad), 100, null),
            ("Fase", nameof(FilaIncidenciaContaSol.Fase), 90, null), ("Tabla", nameof(FilaIncidenciaContaSol.Tabla), 90, null),
            ("Clave", nameof(FilaIncidenciaContaSol.Clave), 110, null), ("Explicación", nameof(FilaIncidenciaContaSol.Explicacion), 700, null));
        tablaIncidencias.ToolTip = "Bloqueante: el registro no se ha importado. Advertencia: se ha importado con un ajuste. Informativa: solo para saberlo.";
        Grid.SetRow(tablaIncidencias, 5);
        derecha.Children.Add(tablaIncidencias);
        Grid.SetColumn(derecha, 2);
        _cuerpo.Children.Add(derecha);
        Grid.SetRow(_cuerpo, 2);
        _vista.Children.Add(_cuerpo);

        // Primera apertura o ubicación que ya no sirve.
        _primera = new StackPanel { MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 24), Visibility = Visibility.Collapsed };
        _errorUbicacion = new Border
        {
            Child = _errorTexto, Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 14),
            Background = Pincel("Pincel.RojoSuave"), BorderBrush = Pincel("Pincel.RojoBorde"), Visibility = Visibility.Collapsed,
        };
        _errorTexto.Foreground = Pincel("Pincel.Rojo");
        _primera.Children.Add(_errorUbicacion);
        _primeraTitulo.Style = Estilo("Texto.Titulo");
        _primera.Children.Add(_primeraTitulo);
        _primera.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10),
            Text = "Elige el fichero contasol.exe. A partir de su carpeta leo las empresas y las BD de cada ejercicio; no escribo nada en ContaSol. " +
                   "La ubicación se guarda en la BD para las próximas veces.",
        });
        _primera.Children.Add(new Border
        {
            Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12),
            Background = Pincel("Pincel.Fondo"), BorderBrush = Pincel("Pincel.Linea"),
            Child = new TextBlock
            {
                Style = Estilo("Texto.Mono"),
                Text = "<carpeta de contasol.exe>\n├─ contasol.exe\n└─ Datos\n   ├─ Datos generales\\General.accdb   (empresas: tabla F_EMP)\n   └─ CS\\0022025.accdb, 0022026.accdb…  (empresa + ejercicio)",
            },
        });
        var filaRuta = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var examinar = Boton("Examinar…", null, "Abre el diálogo de Windows para elegir contasol.exe", Examinar);
        examinar.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(examinar, Dock.Right);
        filaRuta.Children.Add(examinar);
        _rutaEntrada.ToolTip = "Ruta completa de contasol.exe (o de su carpeta)";
        _rutaEntrada.VerticalContentAlignment = VerticalAlignment.Center;
        filaRuta.Children.Add(_rutaEntrada);
        _primera.Children.Add(filaRuta);
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        var usar = Boton("Usar esta ubicación", null, "Comprueba la carpeta, guarda la ubicación en la BD y muestra las empresas", () => _ = UsarUbicacionAsync(_rutaEntrada.Text));
        usar.Style = Estilo("Boton.Primario");
        botones.Children.Add(usar);
        var buscar = Boton("Buscar en las carpetas habituales", null, "Busca contasol.exe en las carpetas de instalación habituales de Windows", BuscarHabituales);
        buscar.Margin = new Thickness(8, 0, 0, 0);
        botones.Children.Add(buscar);
        _primera.Children.Add(botones);
        var scroll = new ScrollViewer { Content = _primera, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed };
        Grid.SetRow(scroll, 1);
        Grid.SetRowSpan(scroll, 2);
        _vista.Children.Add(scroll);
        _primeraContenedor = scroll;

        // Pie: avance y cancelar.
        var pie = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        _botonCancelar = Boton("Cancelar", OperativasImportarContaSol.Cancelar,
            "Detiene la importación al acabar el paso en curso; lo grabado se conserva y la siguiente importación sigue sin duplicar", () => _cancelacion?.Cancel());
        _botonCancelar.Visibility = Visibility.Collapsed;
        _botonCancelar.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(_botonCancelar, Dock.Right);
        pie.Children.Add(_botonCancelar);
        var avance = new StackPanel();
        _avance.Style = Estilo("Texto.Apagado");
        avance.Children.Add(_avance);
        avance.Children.Add(_barra);
        pie.Children.Add(avance);
        Grid.SetRow(pie, 3);
        _vista.Children.Add(pie);

        _vista.InputBindings.Add(new Atajo(OperativasImportarContaSol.CambiarUbicacion, new ComandoDelegado(() => MostrarPrimera(null), () => _cancelacion is null)));
        _vista.InputBindings.Add(new Atajo(OperativasImportarContaSol.VolverALeer, new ComandoDelegado(() => _ = LeerContaSolAsync(), () => _cancelacion is null && _ubicacion is not null)));
        _vista.InputBindings.Add(new Atajo(OperativasImportarContaSol.Cancelar, new ComandoDelegado(() => _cancelacion?.Cancel(), () => _cancelacion is not null)));

        _avance.Text = "Importar necesita el permiso de editar Parámetros y tablas. Se importa siempre en orden de ejercicio.";
        _ = IniciarAsync();
    }

    private readonly ScrollViewer _primeraContenedor;

    public string Titulo => "Importar ContaSol";
    public string Ayuda => "Importación de la contabilidad de ContaSol por empresas y ejercicios";
    public string Icono => "dl";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista;
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _cancelacion?.Cancel();
#pragma warning disable CS0067 // la pestaña no tiene cambios pendientes
    public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067

    // =====================================================================================================================
    // Ubicación de ContaSol
    // =====================================================================================================================

    private async Task IniciarAsync()
    {
        try
        {
            var guardada = await _explorador.LeerUbicacionAsync();
            if (string.IsNullOrWhiteSpace(guardada)) { MostrarPrimera(null); return; }
            var u = UbicacionContaSol.Comprobar(guardada);
            if (!u.EsCorrecto)
            {
                _rutaEntrada.Text = guardada;
                MostrarPrimera("No encuentro los datos de ContaSol en la ubicación guardada. " + u.Errores[0].TextoOperador());
                return;
            }
            _ubicacion = u.Valor;
            await LeerContaSolAsync();
        }
        catch (Exception ex)
        {
            MostrarPrimera(ErrorDeExcepcion.Texto(ex, "No he podido leer la ubicación guardada de ContaSol.",
                "La carpeta guardada ya no está disponible o la base de datos de ProContaVF no ha respondido.", "Elige otra vez dónde está contasol.exe."));
        }
    }

    /// <summary>Enseña el panel que pide contasol.exe, con el motivo si la ubicación guardada ya no sirve.</summary>
    private void MostrarPrimera(string? error)
    {
        if (_cancelacion is not null) return;
        _errorTexto.Text = error ?? "";
        _errorUbicacion.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
        _primeraTitulo.Text = _ubicacion is null && error is null ? "¿Dónde está ContaSol?" : "Indica dónde está ContaSol";
        if (_ubicacion is not null && _rutaEntrada.Text.Length == 0) _rutaEntrada.Text = _ubicacion.Ejecutable;
        _primera.Visibility = Visibility.Visible;
        _primeraContenedor.Visibility = Visibility.Visible;
        _banda.Visibility = Visibility.Collapsed;
        _cuerpo.Visibility = Visibility.Collapsed;
        _botonCambiar.Visibility = Visibility.Collapsed;
        _rutaEntrada.Focus();
    }

    private void MostrarCuerpo()
    {
        _primeraContenedor.Visibility = Visibility.Collapsed;
        _banda.Visibility = Visibility.Visible;
        _cuerpo.Visibility = Visibility.Visible;
        _botonCambiar.Visibility = Visibility.Visible;
    }

    private void Examinar()
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Dónde está ContaSol", Filter = "ContaSol (contasol.exe)|contasol.exe|Programas (*.exe)|*.exe", CheckFileExists = true, FileName = "contasol.exe",
        };
        if (_rutaEntrada.Text.Trim() is { Length: > 0 } actual && Path.GetDirectoryName(actual) is { } carpeta && Directory.Exists(carpeta)) dialogo.InitialDirectory = carpeta;
        if (dialogo.ShowDialog(_ventana()) == true) _rutaEntrada.Text = dialogo.FileName;
    }

    private void BuscarHabituales()
    {
        if (UbicacionContaSol.BuscarEnCarpetasHabituales() is { } ruta)
        {
            _rutaEntrada.Text = ruta;
            _errorUbicacion.Visibility = Visibility.Collapsed;
            _avisar($"He encontrado ContaSol en {ruta}. Pulsa «Usar esta ubicación».");
        }
        else
        {
            _errorTexto.Text = "No he encontrado contasol.exe en las carpetas habituales (Archivos de programa, C:\\ y D:\\). Elígelo con «Examinar…».";
            _errorUbicacion.Visibility = Visibility.Visible;
        }
    }

    private async Task UsarUbicacionAsync(string ruta)
    {
        var u = UbicacionContaSol.Comprobar(ruta);
        if (!u.EsCorrecto)
        {
            _errorTexto.Text = u.Errores[0].TextoOperador();
            _errorUbicacion.Visibility = Visibility.Visible;
            return;
        }
        try
        {
            await _explorador.GuardarUbicacionAsync(u.Valor.Ejecutable);
        }
        catch (Exception ex)
        {
            _errorTexto.Text = ErrorDeExcepcion.Texto(ex, "No he podido guardar la ubicación de ContaSol en la base de datos.",
                "La base de datos está abierta en solo lectura, otro programa la tiene ocupada o su carpeta no está disponible.",
                "Comprueba que la base de datos no está en solo lectura y vuelve a pulsar «Usar esta ubicación».");
            _errorUbicacion.Visibility = Visibility.Visible;
            return;
        }
        _ubicacion = u.Valor;
        _cacheAsientos.Clear();
        _cacheHuellas.Clear();
        await LeerContaSolAsync();
        if (_cuerpo.Visibility == Visibility.Visible) _avisar("Ubicación de ContaSol guardada.");
    }

    // =====================================================================================================================
    // Empresas y ejercicios
    // =====================================================================================================================

    private async Task LeerContaSolAsync()
    {
        if (_ubicacion is null || _cancelacion is not null) return;
        var comprobada = UbicacionContaSol.Comprobar(_ubicacion.Ejecutable);
        if (!comprobada.EsCorrecto) { MostrarPrimera("La ubicación de ContaSol ya no sirve. " + comprobada.Errores[0].TextoOperador()); return; }
        _rutaTexto.Text = _ubicacion.Ejecutable;
        _rutaResumen.Text = "Leyendo las empresas…";
        var r = await ExploradorContaSol.LeerEmpresasAsync(_ubicacion);
        if (!r.EsCorrecto) { MostrarPrimera(r.Errores[0].TextoOperador()); return; }
        MostrarCuerpo();
        _todas = [.. r.Valor];
        var importables = _todas.Count(e => e.Importable);
        _rutaResumen.Text = $"{importables} empresas con ejercicios · {_todas.Sum(e => e.Ejercicios.Count)} BD en Datos\\CS · leído a las {DateTime.Now:HH:mm}";
        var sinEjercicios = _todas.Count - importables;
        _mostrarTodas.Content = $"Mostrar también las que no tienen ejercicios ({sinEjercicios})";
        _mostrarTodas.Visibility = sinEjercicios > 0 ? Visibility.Visible : Visibility.Collapsed;
        FiltrarEmpresas(Seleccionada()?.Codigo);
    }

    private void FiltrarEmpresas(string? elegir)
    {
        _empresas.Clear();
        foreach (var e in _todas.Where(e => e.Importable || _mostrarTodas.IsChecked == true)) _empresas.Add(new FilaEmpresaContaSol(e));
        _ = ResumirEmpresasAsync();
        var fila = _empresas.FirstOrDefault(e => e.Codigo == elegir) ?? _empresas.FirstOrDefault();
        if (fila is null)
        {
            _empresaTitulo.Text = "No hay empresas";
            _empresaResumen.Text = "No he encontrado ninguna empresa con BD de ejercicio en Datos\\CS.";
            _ejercicios.Clear();
            return;
        }
        _tablaEmpresas.SelectedItem = fila;
        if (Seleccionada() == fila) _ = CargarEmpresaAsync(fila.Empresa);
    }

    /// <summary>«n de m» importados de cada empresa de la lista.</summary>
    private async Task ResumirEmpresasAsync()
    {
        foreach (var fila in _empresas.ToList())
        {
            if (!fila.Empresa.Importable) { fila.Importados = "—"; continue; }
            try
            {
                var importaciones = await _explorador.LeerImportacionesAsync(fila.Codigo);
                var hechos = fila.Empresa.Ejercicios.Count(f => importaciones.ContainsKey(f.Ejercicio));
                fila.Importados = $"{hechos} de {fila.Empresa.Ejercicios.Count}";
            }
            catch (Exception)
            {
                fila.Importados = "?";
            }
        }
    }

    private FilaEmpresaContaSol? Seleccionada() => _tablaEmpresas.SelectedItem as FilaEmpresaContaSol;

    private async Task CargarEmpresaAsync(EmpresaListadaContaSol empresa, IReadOnlyCollection<int>? seleccionar = null)
    {
        var carga = ++_cargaEmpresa;
        _empresaTitulo.Text = $"{empresa.Codigo} · {(empresa.Nombre.Length > 0 ? empresa.Nombre : "(sin nombre)")}";
        _incidencias.Clear();
        _incidenciasTitulo.Text = "Incidencias";
        _ejercicios.Clear();
        if (!empresa.Importable)
        {
            _empresaResumen.Text = "Esta empresa está en F_EMP pero no tiene ninguna BD de ejercicio en Datos\\CS, así que no hay nada que importar.";
            _destino.Visibility = Visibility.Collapsed;
            _empresaBloqueada = true;
            ActualizarSeleccion();
            return;
        }
        DestinoEmpresa destino;
        IReadOnlyDictionary<int, ImportacionRegistrada> importaciones;
        try
        {
            destino = await _explorador.LeerDestinoAsync(empresa.Codigo);
            importaciones = await _explorador.LeerImportacionesAsync(empresa.Codigo);
        }
        catch (Exception ex)
        {
            _empresaResumen.Text = ErrorDeExcepcion.Texto(ex, "No he podido leer lo importado de esta empresa en ProContaVF.", "La base de datos de ProContaVF no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.", "Pulsa «Volver a leer».");
            return;
        }
        if (carga != _cargaEmpresa) return;
        MostrarDestino(empresa, destino);
        foreach (var f in empresa.Ejercicios.OrderByDescending(f => f.Ejercicio))
            _ejercicios.Add(new FilaEjercicioContaSol(f) { Ultima = importaciones.GetValueOrDefault(f.Ejercicio) });
        if (seleccionar is not null)
            foreach (var fila in _ejercicios.Where(f => seleccionar.Contains(f.Ejercicio))) _tablaEjercicios.SelectedItems.Add(fila);
        ResumirEmpresa();
        ActualizarSeleccion();

        // Asientos de cada BD de ContaSol y situación (huella solo si la BD es posterior a la importación), fila a fila y sin bloquear.
        foreach (var fila in _ejercicios.ToList())
        {
            if (carga != _cargaEmpresa) return;
            var f = fila.Fichero;
            fila.AsientosContaSolNumero = await Task.Run(() => AsientosDe(f));
            fila.Situacion = await Task.Run(() => ExploradorContaSol.Situacion(f, fila.Ultima, HuellaDe));
            if (carga == _cargaEmpresa) ResumirEmpresa();
        }
    }

    private int? AsientosDe(FicheroEjercicioContaSol f)
    {
        lock (_cacheAsientos)
            if (_cacheAsientos.TryGetValue(f.Ruta, out var c) && c.Modificado == f.Modificado) return c.Asientos;
        var n = ExploradorContaSol.ContarAsientosAsync(f.Ruta).GetAwaiter().GetResult();
        lock (_cacheAsientos) _cacheAsientos[f.Ruta] = (f.Modificado, n);
        return n;
    }

    private string HuellaDe(string ruta)
    {
        var modificado = File.GetLastWriteTime(ruta);
        lock (_cacheHuellas)
            if (_cacheHuellas.TryGetValue(ruta, out var c) && c.Modificado == modificado) return c.Huella;
        string huella;
        try { huella = LectorContaSol.Huella(ruta); }
        catch (IOException) { huella = ""; }
        lock (_cacheHuellas) _cacheHuellas[ruta] = (modificado, huella);
        return huella;
    }

    private void MostrarDestino(EmpresaListadaContaSol empresa, DestinoEmpresa destino)
    {
        _destino.Visibility = Visibility.Visible;
        string tono;
        _empresaBloqueada = destino.Choca(empresa.Nif);
        if (_empresaBloqueada)
        {
            tono = "Rojo";
            _destinoTexto.Text = $"No se puede importar: en ProContaVF la empresa {destino.Codigo} es «{destino.Nombre}» con CIF {destino.Cif?.Trim()}, distinto del de ContaSol ({empresa.Nif}). " +
                                 "Corrige el CIF en Parámetros y tablas › Empresas si son la misma.";
        }
        else if (destino.Existe)
        {
            tono = "Verde";
            _destinoTexto.Text = $"Se importa en la empresa {destino.Codigo} · {destino.Nombre} de ProContaVF" +
                                 ((destino.Cif ?? "").Trim().Length > 0 ? $" (mismo NIF {destino.Cif!.Trim()})." : ".");
        }
        else if (empresa.Nif.Trim().Length == 0)
        {
            tono = "Ambar";
            _destinoTexto.Text = $"La empresa {empresa.Codigo} no existe en ProContaVF y ContaSol no tiene su NIF: al importar se toma el de otro ejercicio de esta empresa que lo tenga; " +
                                 "si ninguno lo tiene, la simulación lo avisa.";
        }
        else
        {
            tono = "Apagado";
            _destinoTexto.Text = $"No hay ninguna empresa {empresa.Codigo} en ProContaVF: se dará de alta (NIF {empresa.Nif}) al importar el primer ejercicio.";
        }
        _destino.Background = Pincel(tono == "Apagado" ? "Pincel.Fondo" : $"Pincel.{tono}Suave");
        _destino.BorderBrush = Pincel(tono == "Apagado" ? "Pincel.Linea" : tono == "Ambar" ? "Pincel.AvisoBorde" : $"Pincel.{tono}Borde");
        _destinoTexto.Foreground = Pincel(tono == "Apagado" ? "Pincel.Tinta" : $"Pincel.{tono}");
    }

    private void ResumirEmpresa()
    {
        int Con(params SituacionEjercicioContaSol[] s) => _ejercicios.Count(f => f.Situacion is { } x && s.Contains(x));
        var importados = Con(SituacionEjercicioContaSol.Importado, SituacionEjercicioContaSol.ImportadoConIncidencias);
        var cambiados = Con(SituacionEjercicioContaSol.CambiadoEnContaSol);
        var conError = Con(SituacionEjercicioContaSol.Fallida, SituacionEjercicioContaSol.Interrumpida, SituacionEjercicioContaSol.OtraVersion);
        var sin = Con(SituacionEjercicioContaSol.SinImportar);
        var pendientes = _ejercicios.Count(f => f.Situacion is null);
        _empresaResumen.Text = $"{_ejercicios.Count} ejercicios en ContaSol: {importados} importados, {cambiados} cambiados en ContaSol desde la importación, " +
                               $"{conError} con error, {sin} sin importar" + (pendientes > 0 ? $" ({pendientes} por comprobar)." : ".");
        if (Seleccionada() is { } e && e.Empresa.Importable)
            e.Importados = $"{importados + cambiados} de {_ejercicios.Count}" + (cambiados > 0 ? $" · {cambiados} cambiados" : "");
    }

    // =====================================================================================================================
    // Selección, menú contextual e incidencias
    // =====================================================================================================================

    private List<FilaEjercicioContaSol> SeleccionEjercicios() => [.. _tablaEjercicios.SelectedItems.Cast<FilaEjercicioContaSol>().OrderBy(f => f.Ejercicio)];

    private FilaEjercicioContaSol? SeleccionUna() => _tablaEjercicios.SelectedItems.Count == 1 ? _tablaEjercicios.SelectedItem as FilaEjercicioContaSol : null;

    private bool PuedeSimularOImportar() => _cancelacion is null && _tablaEjercicios.SelectedItems.Count > 0;

    private void ActualizarSeleccion()
    {
        var n = _tablaEjercicios.SelectedItems.Count;
        _seleccionTexto.Text = n == 0 ? "Clic derecho para simular o importar · Ctrl+A selecciona todos"
            : $"{n} seleccionado{(n > 1 ? "s" : "")} · clic derecho para simular o importar";
    }

    private ContextMenu MenuEjercicios()
    {
        var menu = new ContextMenu();
        var cabecera = new MenuItem { IsEnabled = false, FontSize = 11.5 };
        menu.Items.Add(cabecera);
        var simular = Opcion("Simular", OperativasImportarContaSol.Simular, "Lee y comprueba los ejercicios seleccionados sin escribir nada en ProContaVF",
            () => _ = SimularAsync());
        var importar = Opcion("Importar", OperativasImportarContaSol.Importar,
            "Graba en ProContaVF los ejercicios seleccionados, en orden; los ya importados se sustituyen sin duplicar", () => _ = ImportarAsync());
        var ver = Opcion("Ver incidencias", OperativasImportarContaSol.VerIncidencias, "Muestra las incidencias de la última importación de este ejercicio",
            () => _ = MostrarIncidenciasGuardadasAsync());
        var carpeta = Opcion("Abrir la carpeta de la BD", OperativasImportarContaSol.AbrirCarpeta, "Abre en el Explorador la carpeta Datos\\CS con la BD seleccionada", AbrirCarpeta);
        menu.Items.Add(simular);
        menu.Items.Add(importar);
        menu.Items.Add(new Separator());
        menu.Items.Add(ver);
        menu.Items.Add(carpeta);
        menu.Opened += (_, _) =>
        {
            var sel = SeleccionEjercicios();
            cabecera.Header = sel.Count switch
            {
                0 => "Ningún ejercicio seleccionado",
                1 => $"Ejercicio {sel[0].Ejercicio}",
                <= 4 => $"{sel.Count} ejercicios: {string.Join(", ", sel.Select(f => f.Ejercicio))}",
                _ => $"{sel.Count} ejercicios ({sel[0].Ejercicio}–{sel[^1].Ejercicio})",
            };
            var bloqueada = _empresaBloqueada;
            simular.IsEnabled = importar.IsEnabled = PuedeSimularOImportar() && !bloqueada;
            importar.Header = sel.Count > 1 ? $"Importar ({sel.Count})" : "Importar";
            ver.IsEnabled = carpeta.IsEnabled = sel.Count == 1;
            if (bloqueada) simular.ToolTip = importar.ToolTip = "No se puede: el CIF de la empresa en ProContaVF no es el de ContaSol (lo explica el recuadro rojo).";
        };
        return menu;
    }

    private static MenuItem Opcion(string texto, string id, string ayuda, Action accion)
    {
        var item = new MenuItem { Header = texto, ToolTip = ayuda };
        item.SetBinding(MenuItem.InputGestureTextProperty, TeclaExtension.Enlace(id));
        ToolTipService.SetShowOnDisabled(item, true);
        item.Click += (_, _) => accion();
        return item;
    }

    private void AbrirCarpeta()
    {
        if (SeleccionUna() is not { } fila) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{fila.Fichero.Ruta}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _avisar(ErrorDeExcepcion.Texto(ex, "No he podido abrir el Explorador de Windows.", "Windows no lo ha podido arrancar.",
                $"Ábrelo tú y ve a {fila.Fichero.Ruta}."));
        }
    }

    /// <summary>Incidencias guardadas de la última importación del ejercicio seleccionado (si hay uno solo).</summary>
    private async Task MostrarIncidenciasGuardadasAsync()
    {
        if (_cancelacion is not null || SeleccionUna() is not { } fila) return;
        _incidenciasTitulo.Text = $"Incidencias de {fila.Ejercicio}";
        _incidencias.Clear();
        if (fila.Ultima is null) { _incidenciasTitulo.Text += " · sin importaciones"; return; }
        try
        {
            var lista = await _explorador.LeerIncidenciasAsync(fila.Ultima.Id);
            if (SeleccionUna() != fila) return;
            foreach (var i in lista.OrderByDescending(i => Gravedad(i.Severidad)))
                _incidencias.Add(new FilaIncidenciaContaSol(fila.Ejercicio, TextoGravedad(i.Severidad), i.Fase, i.Tabla, i.Clave, i.Explicacion, i.Codigo));
            _incidenciasTitulo.Text += lista.Count == 0 ? " · sin incidencias" : $" · {lista.Count} de la última importación ({fila.UltimaImportacion})";
        }
        catch (Exception ex)
        {
            _incidenciasTitulo.Text += " · " + ErrorDeExcepcion.Texto(ex, "No he podido leer las incidencias.", "La base de datos de ProContaVF no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Vuelve a elegir «Ver incidencias».");
        }
    }

    private static int Gravedad(string severidad) => severidad.ToUpperInvariant() switch { "BLOQUEANTE" => 2, "ADVERTENCIA" => 1, _ => 0 };

    private static string TextoGravedad(string severidad) => Gravedad(severidad) switch { 2 => "Bloqueante", 1 => "Advertencia", _ => "Informativa" };

    // =====================================================================================================================
    // Simular e importar
    // =====================================================================================================================

    private IProgress<ProgresoImportacion> Progreso() => new Progress<ProgresoImportacion>(p =>
    {
        _avance.Text = p.Texto;
        _barra.Visibility = Visibility.Visible;
        _barra.IsIndeterminate = p.Total == 0;
        _barra.Value = p.Total == 0 ? 0 : (double)p.Hechos / p.Total;
        foreach (var f in _ejercicios) f.Importando = f.Ejercicio == p.Ejercicio && p.Fase != "fin" && _importandoAhora;
    });

    private bool _importandoAhora;

    private void MostrarIncidencias(IEnumerable<(int Ejercicio, Incidencia Incidencia)> incidencias, string titulo)
    {
        _incidencias.Clear();
        foreach (var (ejercicio, i) in incidencias.OrderByDescending(x => x.Incidencia.Severidad).ThenBy(x => x.Ejercicio))
            _incidencias.Add(new FilaIncidenciaContaSol(ejercicio, i.Severidad switch { Severidad.Bloqueante => "Bloqueante", Severidad.Advertencia => "Advertencia", _ => "Informativa" },
                i.Fase, i.Tabla, i.Clave, i.Explicacion, i.Codigo));
        _incidenciasTitulo.Text = titulo;
    }

    /// <summary>Lee y planifica las BD seleccionadas sin escribir nada. Devuelve los planes, o null si alguna BD no se puede leer.</summary>
    private async Task<IReadOnlyList<PlanEjercicio>?> AnalizarAsync(IReadOnlyList<FilaEjercicioContaSol> filas, CancellationToken cancelacion)
    {
        var r = await _importador.AnalizarAsync(filas.Select(f => f.Fichero.Ruta).ToList(), Progreso(), cancelacion);
        if (r.EsCorrecto) return r.Valor;
        _avance.Text = "No he podido leer todas las BD: " + string.Join(" ", r.Errores.Select(e => e.TextoOperador()));
        return null;
    }

    private async Task EjecutarAsync(Func<CancellationToken, Task> trabajo)
    {
        _cancelacion = new CancellationTokenSource();
        _botonCancelar.Visibility = Visibility.Visible;
        _tablaEmpresas.IsEnabled = false;
        _botonCambiar.IsEnabled = false;
        try
        {
            await trabajo(_cancelacion.Token);
        }
        catch (OperationCanceledException)
        {
            _avance.Text = "Cancelado. Lo grabado se conserva y la siguiente importación sigue sin duplicar.";
        }
        catch (Exception ex)
        {
            var error = ErrorDeExcepcion.Explicar(ex, "ContaSol.Detenida", "La importación de ContaSol se ha detenido por un error.",
                "No he podido leer un dato de ContaSol o grabarlo en ProContaVF.",
                "Lo grabado se conserva y la siguiente importación sigue sin duplicar: vuelve a importar. Si se repite, pulsa «Copiar» y envíaselo a quien te da soporte.");
            _avance.Text = error.Mensaje + " " + error.AccionCorrectora;
            ServicioMensajes.MostrarErrores(_ventana(), "Importar ContaSol", [error]);
        }
        finally
        {
            _cancelacion.Dispose();
            _cancelacion = null;
            _importandoAhora = false;
            foreach (var f in _ejercicios) f.Importando = false;
            _barra.Visibility = Visibility.Collapsed;
            _botonCancelar.Visibility = Visibility.Collapsed;
            _tablaEmpresas.IsEnabled = true;
            _botonCambiar.IsEnabled = true;
        }
    }

    private Task SimularAsync()
    {
        var filas = SeleccionEjercicios();
        if (filas.Count == 0 || _cancelacion is not null) return Task.CompletedTask;
        return EjecutarAsync(async c =>
        {
            var planes = await AnalizarAsync(filas, c);
            if (planes is null) return;
            MostrarIncidencias(planes.SelectMany(p => p.Incidencias.Select(i => (p.Ejercicio, i))), $"Incidencias de la simulación de {string.Join(", ", planes.Select(p => p.Ejercicio))}");
            var bloqueantes = _incidencias.Count(i => i.Gravedad == "Bloqueante");
            _avance.Text = $"Simulación terminada: {planes.Count} ejercicios, {planes.Sum(p => p.Asientos.Count):N0} asientos, {bloqueantes} incidencias bloqueantes y " +
                           $"{_incidencias.Count(i => i.Gravedad == "Advertencia")} advertencias. No se ha escrito nada.";
        });
    }

    private Task ImportarAsync()
    {
        var filas = SeleccionEjercicios();
        if (filas.Count == 0 || _cancelacion is not null || Seleccionada()?.Empresa is not { } empresa) return Task.CompletedTask;
        return EjecutarAsync(async c =>
        {
            if (!await _puedeImportar())
            {
                _avisar("No tienes permiso para importar: hace falta el de editar Parámetros y tablas.");
                return;
            }
            var planes = await AnalizarAsync(filas, c);
            if (planes is null) return;
            var bloqueantes = planes.Sum(p => p.Incidencias.Count(i => i.Severidad == Severidad.Bloqueante));
            var yaImportados = filas.Where(f => f.Ultima is not null).Select(f => f.Ejercicio).ToList();
            var detalles = new List<string> { $"Ejercicios, en este orden: {string.Join(", ", planes.Select(p => p.Ejercicio))}." };
            if (yaImportados.Count > 0)
                detalles.Add($"{string.Join(", ", yaImportados)} {(yaImportados.Count > 1 ? "ya están importados" : "ya está importado")}: se sustituye lo importado antes; los asientos sin cambios se conservan.");
            detalles.AddRange(planes.Select(p => $"{p.Ejercicio}: {p.Asientos.Count:N0} asientos, {p.Incidencias.Count(i => i.Severidad == Severidad.Bloqueante)} incidencias bloqueantes"));
            var opcion = ServicioMensajes.Preguntar(_ventana(), "Importar ContaSol",
                $"¿Importar {planes.Count} ejercicio{(planes.Count > 1 ? "s" : "")} de {empresa.Codigo} · {empresa.Nombre}? No se escribe nada en ContaSol y puedes cancelar en cualquier momento." +
                (bloqueantes > 0 ? $" Hay {bloqueantes} incidencias bloqueantes: esos registros no se importan." : ""),
                detalles,
                new OpcionMensaje("Importar", "Graba los ejercicios en ProContaVF", Principal: true),
                new OpcionMensaje("No importar", "Vuelve a la pantalla sin escribir nada", Cancelar: true));
            if (opcion != 0) return;
            _importandoAhora = true;
            var resumenes = await _importador.ImportarAsync(planes, _actor, Progreso(), c);
            _importandoAhora = false;
            MostrarIncidencias(resumenes.SelectMany(r => r.Incidencias.Select(i => (r.Ejercicio, i))), $"Incidencias de la importación de {string.Join(", ", resumenes.Select(r => r.Ejercicio))}");
            _avance.Text = $"Importación terminada: {resumenes.Count(r => r.Estado == EstadosImportacion.Completada)} de {resumenes.Count} ejercicios sin incidencias bloqueantes. " +
                           string.Join(" ", resumenes.Select(r => r.Texto));
            _avisar("Importación de ContaSol terminada.");
        }).ContinueWith(_ => CargarEmpresaDespues(empresa, filas.Select(f => f.Ejercicio).ToList()), TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// <summary>Vuelve a leer la situación de la empresa tras importar, sin perder las incidencias de la importación.</summary>
    private void CargarEmpresaDespues(EmpresaListadaContaSol empresa, IReadOnlyCollection<int> ejercicios)
    {
        var incidencias = _incidencias.ToList();
        var titulo = _incidenciasTitulo.Text;
        _ = CargarEmpresaAsync(empresa, ejercicios).ContinueWith(_ =>
        {
            _incidencias.Clear();
            foreach (var i in incidencias) _incidencias.Add(i);
            _incidenciasTitulo.Text = titulo;
        }, TaskScheduler.FromCurrentSynchronizationContext());
        _ = ResumirEmpresasAsync();
    }

    // =====================================================================================================================
    // Piezas
    // =====================================================================================================================

    private static Style Estilo(string clave) => (Style)Application.Current.FindResource(clave);

    private static Brush Pincel(string clave) => (Brush)Application.Current.FindResource(clave);

    private static Button Boton(string texto, string? id, string ayuda, Action accion)
    {
        var b = new Button { Content = texto, Style = Estilo("Boton"), ToolTip = ayuda };
        if (id is not null) b.SetBinding(FrameworkElement.ToolTipProperty, TeclaExtension.Enlace(id, ayuda));
        b.Click += (_, _) => accion();
        return b;
    }

    private static TablaProConta Tabla<T>(string clave, string titulo, ObservableCollection<T> filas, DataGridSelectionMode seleccion,
        params (string Titulo, string Campo, double Ancho, string? Ayuda)[] columnas)
    {
        var tabla = new TablaProConta { ClavePreferencias = clave, TituloExportacion = titulo, IsReadOnly = true, AutoGenerateColumns = false, SelectionMode = seleccion, ItemsSource = filas };
        foreach (var (t, campo, ancho, ayuda) in columnas) tabla.Columns.Add(Columna(t, campo, ancho, ayuda));
        return tabla;
    }

    private static DataGridTextColumn Columna(string titulo, string campo, double ancho, string? ayuda, bool derecha = false)
    {
        var col = new DataGridTextColumn { Header = titulo, Binding = new Binding(campo), Width = ancho, SortMemberPath = campo };
        if (ayuda is not null || derecha)
        {
            var estilo = new Style(typeof(TextBlock));
            if (ayuda is not null) estilo.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(ayuda)));
            if (derecha) estilo.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            col.ElementStyle = estilo;
        }
        return col;
    }

    /// <summary>Columna «Situación»: una pastilla con el color de la situación y su explicación en el tooltip.</summary>
    private static DataGridTemplateColumn ColumnaSituacion()
    {
        var borde = new FrameworkElementFactory(typeof(Border));
        borde.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        borde.SetValue(Border.PaddingProperty, new Thickness(8, 1, 8, 1));
        borde.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        borde.SetBinding(Border.BackgroundProperty, new Binding(nameof(FilaEjercicioContaSol.Tono)) { Converter = new TonoConverter(fondo: true) });
        borde.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(FilaEjercicioContaSol.SituacionAyuda)));
        var texto = new FrameworkElementFactory(typeof(TextBlock));
        texto.SetBinding(TextBlock.TextProperty, new Binding(nameof(FilaEjercicioContaSol.SituacionTexto)));
        texto.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(FilaEjercicioContaSol.Tono)) { Converter = new TonoConverter(fondo: false) });
        texto.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        texto.SetValue(TextBlock.FontSizeProperty, 11.5);
        borde.AppendChild(texto);
        return new DataGridTemplateColumn
        {
            Header = "Situación", Width = 190, SortMemberPath = nameof(FilaEjercicioContaSol.SituacionTexto),
            CellTemplate = new DataTemplate { VisualTree = borde },
        };
    }

    private sealed class TonoConverter(bool fondo) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (value as string) switch
        {
            "Verde" => Pincel(fondo ? "Pincel.VerdeSuave" : "Pincel.Verde"),
            "Ambar" => Pincel(fondo ? "Pincel.AmbarSuave" : "Pincel.Ambar"),
            "Rojo" => Pincel(fondo ? "Pincel.RojoSuave" : "Pincel.Rojo"),
            "Azul" => Pincel(fondo ? "Pincel.AzulSuave" : "Pincel.Azul"),
            _ => fondo ? Pincel("Pincel.Hover") : Pincel("Pincel.Apagado"),
        };

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
