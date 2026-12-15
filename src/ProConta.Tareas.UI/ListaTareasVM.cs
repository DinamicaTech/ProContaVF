using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.Tareas.UI;

/// <summary>Una tarea en la tabla, con sus textos de ese día.</summary>
public sealed class FilaTareaVM(Tarea tarea, DateTime hoy)
{
    public Tarea Tarea { get; } = tarea;
    public int Id => Tarea.Id;
    public EstadoTarea Estado { get; } = tarea.Estado(hoy);
    public string Vence { get; } = ReglasTareas.Fecha(tarea.Vencimiento);
    public DateTime VenceOrden => Tarea.Vencimiento;
    public string Titulo => Tarea.Titulo;
    public string? Notas => Tarea.Notas;
    public string TipoVinculo => Tarea.Vinculo?.NombreTipo ?? "Sin vínculo";
    public string NombreVinculo => Tarea.Vinculo?.Nombre ?? "";
    public string TextoVinculo => $"{TipoVinculo} {NombreVinculo}".Trim();
    public string TextoEstado { get; } = tarea.Estado(hoy) switch { EstadoTarea.Hecha => "✓ ", EstadoTarea.Vencida => "✕ ", EstadoTarea.EnAviso => "! ", _ => "" } + ReglasTareas.TextoEstado(tarea, hoy);
    public string Aviso => $"{ReglasTareas.Dias(Tarea.DiasAviso)} antes";
    public int AvisoOrden => Tarea.DiasAviso;
    public string Repite => ReglasTareas.TextoRepeticion(Tarea.CadaMeses);
    public int RepiteOrden => Tarea.CadaMeses ?? 0;
    public bool TieneDocumento => Tarea.IdDocumento is not null;
    public string TextoDocumento => TieneDocumento ? "Sí" : "";
    public string? AyudaDocumento => TieneDocumento ? Tarea.TituloDocumento : null;
}

/// <summary>
/// Lista de tareas con sus acciones: el apartado «Tareas» de una ficha (<see cref="Ficha"/>) y la base de la pantalla Tareas. Las acciones actúan sobre
/// la selección y las hace <see cref="ModuloTareas"/>.
/// </summary>
public class ListaTareasVM : ModeloVista
{
    private readonly ModuloTareas _modulo;
    private IReadOnlyList<Tarea> _todas = [];
    private IReadOnlyList<FilaTareaVM> _filas = [];
    private IReadOnlyList<FilaTareaVM> _seleccion = [];
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _tituloEstado = "", _mensajeEstado = "";
    private bool _verHechas;
    private int _carga;
    private int? _enfocar;

    internal ListaTareasVM(ModuloTareas modulo, VinculoTarea? ficha)
    {
        _modulo = modulo;
        Ficha = ficha;
        NuevaCommand = new ComandoDelegado(() => _ = _modulo.NuevaAsync(Ficha));
        RefrescarCommand = new ComandoDelegado(() => _ = _modulo.RefrescarAsync());
        EditarCommand = new ComandoDelegado(() => _ = _modulo.EditarAsync(Elegidas[0]), () => _seleccion.Count == 1);
        HechaCommand = new ComandoDelegado(() => _ = _modulo.HechasAsync(Elegidas), () => SonPendientes);
        AplazarSemanaCommand = new ComandoDelegado(() => _ = _modulo.AplazarSemanaAsync(Elegidas), () => SonPendientes);
        AplazarMesCommand = new ComandoDelegado(() => _ = _modulo.AplazarMesAsync(Elegidas), () => SonPendientes);
        AplazarFechaCommand = new ComandoDelegado(() => _ = _modulo.AplazarFechaAsync(Elegidas), () => SonPendientes);
        PendienteCommand = new ComandoDelegado(() => _ = _modulo.PendientesAsync(Elegidas), () => _seleccion.Count > 0 && _seleccion.All(f => f.Estado == EstadoTarea.Hecha));
        AbrirVinculoCommand = new ComandoDelegado(() => _modulo.AbrirVinculo(Elegidas[0]), () => _seleccion.Count == 1 && _seleccion[0].Tarea.Vinculo is { } v && v.Tipo != Ficha?.Tipo);
        AbrirDocumentoCommand = new ComandoDelegado(() => _ = _modulo.AbrirDocumentoAsync(Elegidas[0]), () => _seleccion.Count == 1 && _seleccion[0].TieneDocumento);
        EliminarCommand = new ComandoDelegado(() => _ = _modulo.EliminarAsync(Elegidas), () => _seleccion.Count > 0);
        DeshacerCommand = new ComandoDelegado(() => _ = _modulo.DeshacerAsync(), () => _modulo.PuedeDeshacer);
    }

    /// <summary>La ficha de la que es el apartado; null en la pantalla Tareas.</summary>
    public VinculoTarea? Ficha { get; }

    public ICommand NuevaCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand EditarCommand { get; }
    public ICommand HechaCommand { get; }
    public ICommand AplazarSemanaCommand { get; }
    public ICommand AplazarMesCommand { get; }
    public ICommand AplazarFechaCommand { get; }
    public ICommand PendienteCommand { get; }
    public ICommand AbrirVinculoCommand { get; }
    public ICommand AbrirDocumentoCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand DeshacerCommand { get; }

    protected IReadOnlyList<Tarea> Todas => _todas;
    protected DateTime Hoy => _modulo.Contexto.Servicio.Hoy;
    private IReadOnlyList<Tarea> Elegidas => [.. _seleccion.Select(f => f.Tarea)];
    private bool SonPendientes => _seleccion.Count > 0 && _seleccion.All(f => f.Estado != EstadoTarea.Hecha);

    public IReadOnlyList<FilaTareaVM> Filas { get => _filas; private set => Fijar(ref _filas, value); }

    /// <summary>Las que la vista deja seleccionadas al cambiar <see cref="Filas"/>: las que ya lo estaban o la que se quiere enseñar.</summary>
    public IReadOnlySet<int> ASeleccionar { get; private set; } = new HashSet<int>();

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado { get => _tituloEstado; private set => Fijar(ref _tituloEstado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }

    /// <summary>Aviso del último cambio, con su «Deshacer».</summary>
    public string Aviso => _modulo.TextoUltimo;
    public bool PuedeDeshacer => _modulo.PuedeDeshacer;

    public int NumeroPendientes => _todas.Count(t => t.FechaHecha is null);
    public int NumeroHechas => _todas.Count - NumeroPendientes;

    /// <summary>Cabecera de la pestaña de la ficha: «Tareas» y cuántas hay pendientes.</summary>
    public string TituloPestana => NumeroPendientes > 0 ? $"Tareas {NumeroPendientes}" : "Tareas";

    public bool VerHechas { get => _verHechas; set { if (Fijar(ref _verHechas, value)) Filtrar(); } }
    public bool HayHechas => NumeroHechas > 0;
    public string TextoVerHechas => $"Ver también las hechas ({NumeroHechas})";

    public void CambiarSeleccion(IReadOnlyList<FilaTareaVM> filas)
    {
        _seleccion = filas;
        CommandManager.InvalidateRequerySuggested();
    }

    public ContextMenu? CrearMenu() => _modulo.CrearMenu(Elegidas, ficha: Ficha);

    public async Task CargarAsync()
    {
        var mia = ++_carga;
        try
        {
            var (s, sociedad) = (_modulo.Contexto.Servicio, _modulo.Contexto.IdSociedad);
            var leidas = Ficha is { } f ? await s.DeAsync(sociedad, f.Tipo, f.Id) : await s.ListarAsync(sociedad);
            if (mia != _carga) return;
            _todas = leidas;
            Filtrar();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (mia != _carga) return;
            _todas = [];
            Filas = [];
            TituloEstado = "No he podido leer las tareas";
            MensajeEstado = ErrorDeExcepcion.Texto(ex, "La lista está vacía porque la lectura ha fallado.",
                "Suele pasar si la base de datos no está disponible en este momento (red o disco).", "Pulsa Actualizar (F5) para volver a intentarlo.");
            Estado = EstadoVista.Error;
        }
        AlCargar();
        Avisar(nameof(NumeroPendientes), nameof(NumeroHechas), nameof(TituloPestana), nameof(HayHechas), nameof(TextoVerHechas), nameof(Aviso), nameof(PuedeDeshacer));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Se ha leído la lista: la pantalla avisa de sus recuentos.</summary>
    protected virtual void AlCargar() { }

    /// <summary>Las que se enseñan con los filtros puestos.</summary>
    protected virtual IEnumerable<Tarea> Visibles() => _todas.Where(t => _verHechas || t.FechaHecha is null);

    /// <summary>Hay tareas, pero el filtro puesto las esconde (para el texto de la lista vacía).</summary>
    protected virtual bool Filtrada => false;

    /// <summary>La próxima vez que se llene la lista, deja seleccionada esa tarea.</summary>
    protected void Elegir(int id) => _enfocar = id;

    protected void Filtrar()
    {
        var hoy = Hoy;
        ASeleccionar = _enfocar is int id ? new HashSet<int> { id } : _seleccion.Select(f => f.Id).ToHashSet();
        _enfocar = null;
        Filas = [.. Visibles().Select(t => new FilaTareaVM(t, hoy))];
        (TituloEstado, MensajeEstado) = Filtrada && _todas.Count > 0
            ? ("Ninguna tarea cumple el filtro", "Quita el filtro o la búsqueda para ver las demás.")
            : ("No hay tareas pendientes", Ficha is null ? "Apunta la primera con «Nueva tarea…»: saldrá en Inicio cuando empiece su aviso."
                : "Apunta una con «Nueva tarea…»: quedará vinculada a esta ficha y saldrá en Inicio cuando empiece su aviso.");
        Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
    }
}

/// <summary>Opción del filtro de vínculo; sin tipo, todas.</summary>
public sealed record OpcionVinculo(string Texto, TipoVinculoTarea? Tipo)
{
    public override string ToString() => Texto;
}

/// <summary>Filtro por estado de la pantalla Tareas.</summary>
public enum FiltroTareas { Pendientes, Vencidas, EnAviso, Hechas, Todas }

/// <summary>Pestaña Tareas: todas las de la sociedad, de todos los ejercicios, con filtros por estado y vínculo y un buscador.</summary>
public sealed class PantallaTareasVM : ListaTareasVM, IPestanaTrabajo
{
    private static readonly CompareInfo Comparador = CultureInfo.GetCultureInfo("es-ES").CompareInfo;

    private readonly ModuloTareas _modulo;
    private object? _vista;
    private FiltroTareas _filtro;
    private string _busqueda = "";
    private OpcionVinculo _vinculo = OpcionesVinculo[0];

    internal PantallaTareasVM(ModuloTareas modulo) : base(modulo, null)
    {
        _modulo = modulo;
        LimpiarCommand = new ComandoDelegado(() => { QuitarBusqueda(); Filtrar(); });
    }

    public static IReadOnlyList<OpcionVinculo> OpcionesVinculo { get; } =
    [
        new("Cualquier vínculo", null), new("De activos", TipoVinculoTarea.Activo), new("De terceros", TipoVinculoTarea.Tercero),
        new("De contratos", TipoVinculoTarea.Contrato), new("Sin vínculo", TipoVinculoTarea.Ninguno),
    ];

    // ---------- pestaña ----------
    public string Titulo => "Tareas";
    public string Ayuda => $"Tareas y recordatorios de {_modulo.Contexto.RazonSocial}, de todos los ejercicios";
    public string Icono => "check";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaTareas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.PantallaCerrada();

    // ---------- filtros ----------
    public ICommand LimpiarCommand { get; }
    public string Busqueda { get => _busqueda; set { if (Fijar(ref _busqueda, value ?? "")) { Avisar(nameof(HayFiltros)); Filtrar(); } } }
    public OpcionVinculo Vinculo { get => _vinculo; set { if (Fijar(ref _vinculo, value ?? OpcionesVinculo[0])) { Avisar(nameof(HayFiltros)); Filtrar(); } } }

    public bool VerPendientes { get => _filtro == FiltroTareas.Pendientes; set => PonerFiltro(FiltroTareas.Pendientes, value); }
    public bool VerVencidas { get => _filtro == FiltroTareas.Vencidas; set => PonerFiltro(FiltroTareas.Vencidas, value); }
    public bool VerEnAviso { get => _filtro == FiltroTareas.EnAviso; set => PonerFiltro(FiltroTareas.EnAviso, value); }
    public bool VerSoloHechas { get => _filtro == FiltroTareas.Hechas; set => PonerFiltro(FiltroTareas.Hechas, value); }
    public bool VerTodas { get => _filtro == FiltroTareas.Todas; set => PonerFiltro(FiltroTareas.Todas, value); }

    public string TextoPendientes => $"Pendientes {Cuantas(FiltroTareas.Pendientes)}";
    public string TextoVencidas => $"Vencidas {Cuantas(FiltroTareas.Vencidas)}";
    public string TextoEnAviso => $"En aviso {Cuantas(FiltroTareas.EnAviso)}";
    public string TextoHechas => $"Hechas {Cuantas(FiltroTareas.Hechas)}";
    public string TextoTodas => $"Todas {Cuantas(FiltroTareas.Todas)}";

    /// <summary>Hay búsqueda o filtro de vínculo: enseña «Limpiar».</summary>
    public bool HayFiltros => _busqueda.Trim().Length > 0 || _vinculo.Tipo is not null;
    protected override bool Filtrada => HayFiltros || _filtro != FiltroTareas.Pendientes;

    private void PonerFiltro(FiltroTareas filtro, bool valor)
    {
        if (!valor || _filtro == filtro) return;
        _filtro = filtro;
        AvisarFiltro();
        Filtrar();
    }

    private void AvisarFiltro() => Avisar(nameof(VerPendientes), nameof(VerVencidas), nameof(VerEnAviso), nameof(VerSoloHechas), nameof(VerTodas));

    private void QuitarBusqueda()
    {
        _busqueda = "";
        _vinculo = OpcionesVinculo[0];
        Avisar(nameof(Busqueda), nameof(Vinculo), nameof(HayFiltros));
    }

    protected override void AlCargar() => Avisar(nameof(TextoPendientes), nameof(TextoVencidas), nameof(TextoEnAviso), nameof(TextoHechas), nameof(TextoTodas));

    /// <summary>Quita los filtros para que se vea esa tarea y la deja seleccionada al cargar.</summary>
    internal void Enfocar(int id)
    {
        _filtro = FiltroTareas.Pendientes;
        AvisarFiltro();
        QuitarBusqueda();
        Elegir(id);
    }

    private static bool Cumple(Tarea t, FiltroTareas filtro, DateTime hoy) => filtro switch
    {
        FiltroTareas.Pendientes => t.FechaHecha is null,
        FiltroTareas.Vencidas => t.Estado(hoy) == EstadoTarea.Vencida,
        FiltroTareas.EnAviso => t.Estado(hoy) == EstadoTarea.EnAviso,
        FiltroTareas.Hechas => t.FechaHecha is not null,
        _ => true,
    };

    private int Cuantas(FiltroTareas filtro) => Todas.Count(t => Cumple(t, filtro, Hoy));

    protected override IEnumerable<Tarea> Visibles()
    {
        var hoy = Hoy;
        var palabras = _busqueda.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Todas.Where(t => Cumple(t, _filtro, hoy))
            .Where(t => _vinculo.Tipo is not { } v || (t.Vinculo?.Tipo ?? TipoVinculoTarea.Ninguno) == v)
            .Where(t => palabras.All(p => Comparador.IndexOf($"{t.Titulo} {t.Vinculo?.Nombre} {t.Notas}", p, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0));
    }
}
