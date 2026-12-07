using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using ProConta.Contabilidad.Plantillas;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Plantillas;

/// <summary>Lo que pide el diálogo «Nueva plantilla…» o «Duplicar…».</summary>
/// <param name="IdBase">«Partir de»: la plantilla que se copia; null, en blanco.</param>
public sealed record DatosNuevaPlantilla(string Nombre, ClasePlantilla Clase, OrigenPlantilla Origen, int? IdBase = null);

/// <summary>Diálogos de la pantalla de plantillas (en las pruebas, sustituibles).</summary>
public interface IDialogosPlantillas
{
    /// <summary>Nombre, clase y origen de la plantilla nueva o de la copia; null si se cancela.</summary>
    DatosNuevaPlantilla? PedirNueva(string titulo, string textoAceptar, DatosNuevaPlantilla propuesta, IReadOnlyList<PlantillaAsiento> bases, Func<string, string?> errorNombre);

    /// <summary>Busca y elige un asiento real del ejercicio de trabajo para el ejemplo; null si se cancela.</summary>
    Task<int?> ElegirAsientoAsync(Func<string, Task<IReadOnlyList<AsientoParaEjemplo>>> buscar);

    /// <summary>Buscador común de cuentas en el ejercicio de trabajo: el código de la subcuenta elegida; null si se cancela.</summary>
    Task<string?> ElegirCuentaAsync(ProConta.Nucleo.Contexto.ContextoSociedadEjercicio trabajo, string? texto) => Task.FromResult<string?>(null);

    /// <summary>Selector de centros de coste activos e imputables de la sociedad: el código del elegido; null si se cancela.</summary>
    Task<string?> ElegirCentroAsync(string idSociedad, string? actual) => Task.FromResult<string?>(null);
}

/// <summary>Lo que la pantalla abre fuera de Parámetros y tablas (lo pone el programa).</summary>
public sealed class AccionesPlantillas
{
    /// <summary>Abre un asiento manual nuevo con esta plantilla elegida.</summary>
    public Func<int, Task>? Probar { get; set; }

    /// <summary>Abre el Diario con los asientos hechos con esta plantilla (por su nombre).</summary>
    public Action<string>? VerAsientos { get; set; }
}

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › «Plantillas de asiento» (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44, maqueta
/// v2): la lista agrupada en Guías, Correcciones y De sistema, con búsqueda, filtro Activas/Todas y selección normal de Windows; la ficha de la
/// elegida (<see cref="FichaPlantillaVM"/>) con Guardar y Cancelar al pie; el menú contextual de la lista; y la pregunta Guardar / Descartar /
/// Seguir editando al cambiar de plantilla con cambios.
/// </summary>
public sealed class EditorPlantillasVM : ModeloVista, IEditorMantenimiento, IEdicionEnCurso
{
    private readonly IAlmacenPlantillas _almacen;
    private readonly ContextoMantenimiento _contexto;
    private readonly Action<string> _avisar;
    private readonly Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> _preguntar;
    private readonly IDialogosPlantillas _dialogos;
    private readonly AccionesPlantillas _acciones;
    private readonly Func<EditorPlantillasVM, object> _crearVista;
    private readonly ObservableCollection<FilaPlantillaVM> _filas = [];
    private object? _vista;
    private IReadOnlyList<FilaPlantillaVM> _seleccion = [];
    private FichaPlantillaVM? _ficha;
    private string _busqueda = "";
    private bool _soloActivas = true;
    private bool _soloLectura;
    private bool _puedeEditar = true;
    private bool _puedeEditarSistema;
    private int? _pendiente;

    public EditorPlantillasVM(IAlmacenPlantillas almacen, ContextoMantenimiento contexto, Action<string> avisar,
        Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar, IDialogosPlantillas dialogos, AccionesPlantillas? acciones = null,
        Func<EditorPlantillasVM, object>? crearVista = null, TimeSpan? retardoVistaPrevia = null)
    {
        _almacen = almacen;
        _contexto = contexto;
        _avisar = avisar;
        _preguntar = preguntar;
        _dialogos = dialogos;
        _acciones = acciones ?? new AccionesPlantillas();
        _crearVista = crearVista ?? (vm => new VistaPlantillasAsiento(vm));
        RetardoVistaPrevia = retardoVistaPrevia ?? TimeSpan.FromMilliseconds(350);

        Filas = new ListCollectionView(_filas) { Filter = o => o is FilaPlantillaVM f && Pasa(f) };
        Filas.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaPlantillaVM.Grupo)));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaPlantillaVM.OrdenGrupo), ListSortDirection.Ascending));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaPlantillaVM.Orden), ListSortDirection.Ascending));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaPlantillaVM.Nombre), ListSortDirection.Ascending));

        NuevaCommand = new ComandoDelegado(() => _ = NuevaAsync(), () => PuedeEditar);
        DuplicarCommand = new ComandoDelegado(() => _ = DuplicarAsync(), () => PuedeEditar && Actual is not null);
        ProbarCommand = new ComandoDelegado(() => _ = ProbarAsync(), () => PuedeProbar);
        VerAsientosCommand = new ComandoDelegado(VerAsientos, () => PuedeVerAsientos);
        VolverASerieCommand = new ComandoDelegado(() => _ = VolverASerieAsync(), () => PuedeVolverASerie);
        ActivarCommand = new ComandoDelegado(() => _ = ActivarAsync(true), () => PuedeActivar(true));
        DesactivarCommand = new ComandoDelegado(() => _ = ActivarAsync(false), () => PuedeActivar(false));
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => PuedeEliminar);
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => PuedeEditar && TieneCambios);
        CancelarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
        QuitarBusquedaCommand = new ComandoDelegado(() => Busqueda = "", () => _busqueda.Length > 0);
    }

    public TimeSpan RetardoVistaPrevia { get; }

    // ================= lista =================

    public ListCollectionView Filas { get; }
    public IReadOnlyList<FilaPlantillaVM> Todas => _filas;

    public string Busqueda
    {
        get => _busqueda;
        set { if (Fijar(ref _busqueda, value ?? "")) { Filas.Refresh(); Avisar(nameof(Recuento)); } }
    }

    /// <summary>Filtro Activas (true) / Todas (false).</summary>
    public bool SoloActivas
    {
        get => _soloActivas;
        set { if (Fijar(ref _soloActivas, value)) { Avisar(nameof(VerTodas)); Filas.Refresh(); Avisar(nameof(Recuento)); } }
    }
    public bool VerTodas { get => !_soloActivas; set => SoloActivas = !value; }

    public string Recuento
    {
        get
        {
            var vistas = Filas.Cast<FilaPlantillaVM>().Count();
            var inactivas = _filas.Count(f => !f.Activa);
            return vistas == _filas.Count ? Formatos.Plural(vistas, "plantilla", "plantillas")
                : $"{Formatos.Recuento(vistas)} de {Formatos.Plural(_filas.Count, "plantilla", "plantillas")}" + (_soloActivas && inactivas > 0 ? $" ({Formatos.Recuento(inactivas)} desactivadas ocultas)" : "");
        }
    }

    private bool Pasa(FilaPlantillaVM f)
    {
        if (f == Actual || f.SinGuardar) return true;
        if (_soloActivas && !f.Activa) return false;
        var t = _busqueda.Trim();
        return t.Length == 0 || f.Nombre.Contains(t, StringComparison.CurrentCultureIgnoreCase)
            || (f.Plantilla.Descripcion ?? "").Contains(t, StringComparison.CurrentCultureIgnoreCase);
    }

    // ================= selección =================

    public IReadOnlyList<FilaPlantillaVM> Seleccion => _seleccion;
    public FilaPlantillaVM? Actual => _seleccion.Count == 1 ? _seleccion[0] : null;
    public FichaPlantillaVM? Ficha { get => _ficha; private set { if (Fijar(ref _ficha, value)) Avisar(nameof(HayFicha)); } }
    public bool HayFicha => _ficha is not null;
    public bool HayVarias => _seleccion.Count > 1;
    public bool NadaElegido => _seleccion.Count == 0;
    public string TextoVarias => $"{_seleccion.Count} plantillas seleccionadas. Clic derecho para activarlas, desactivarlas o eliminarlas a la vez.";

    /// <summary>La vista selecciona estas filas (al crear, al duplicar o al quedarse en la que tiene cambios).</summary>
    public event EventHandler<IReadOnlyList<FilaPlantillaVM>>? SeleccionPedida;

    /// <summary>
    /// La vista avisa del cambio de selección. Si la ficha abierta tiene cambios y se elige otra cosa, pregunta Guardar / Descartar / Seguir
    /// editando; con «Seguir editando» (o si guardar falla) devuelve false y vuelve a pedir la selección anterior.
    /// </summary>
    public async Task<bool> CambiarSeleccionAsync(IReadOnlyList<FilaPlantillaVM> filas)
    {
        filas ??= [];
        if (_seleccion.SequenceEqual(filas)) return true;
        var abierta = Actual;
        if (_ficha is { TieneCambios: true } && abierta is not null && !(filas.Count == 1 && filas[0] == abierta))
        {
            if (!await DejarFichaAsync()) { Pedir([abierta]); return false; }
        }
        PonerSeleccion(filas);
        return true;
    }

    /// <summary>
    /// Antes de dejar la ficha con cambios: Guardar, Descartar o Seguir editando. True si se puede dejar.
    /// </summary>
    private async Task<bool> DejarFichaAsync()
    {
        if (_ficha is not { TieneCambios: true } f) return true;
        var opcion = _preguntar("Cambios sin guardar", $"«{f.Titulo}» tiene cambios sin guardar. ¿Qué hago con ellos?", null,
        [
            new OpcionMensaje("Guardar", "Guarda la plantilla y sigue", Principal: true),
            new OpcionMensaje("Descartar", "Deja la plantilla como estaba guardada"),
            new OpcionMensaje("Seguir editando", "Vuelve a la plantilla sin hacer nada", Cancelar: true),
        ]);
        if (opcion == 0) return await GuardarAsync();
        if (opcion == 1) { Descartar(); return true; }
        return false;
    }

    private void PonerSeleccion(IReadOnlyList<FilaPlantillaVM> filas)
    {
        var anterior = Actual;
        _seleccion = filas;
        if (Actual != anterior || (Actual is not null && _ficha is null)) Ficha = Actual is { } a ? CrearFicha(a.Plantilla) : null;
        if (Actual is null) Ficha = null;
        Avisar(nameof(Seleccion), nameof(Actual), nameof(HayVarias), nameof(NadaElegido), nameof(TextoVarias), nameof(TextoEliminar), nameof(TextoActivar),
            nameof(TextoDesactivar), nameof(AyudaEliminar), nameof(AyudaVolverASerie), nameof(AyudaProbar), nameof(AyudaVerAsientos));
        CommandManager.InvalidateRequerySuggested();
    }

    private void Pedir(IReadOnlyList<FilaPlantillaVM> filas)
    {
        PonerSeleccion(filas);
        SeleccionPedida?.Invoke(this, filas);
    }

    private FichaPlantillaVM CrearFicha(PlantillaAsiento p)
    {
        var f = new FichaPlantillaVM(p, RetardoVistaPrevia, PuedeEditar, _contexto.Trabajo.IdSociedad, _contexto.RazonSocial, PuedeEditar && _puedeEditarSistema);
        f.CambiosAlterados += FichaCambiada;
        f.CopiarDeAsientoRealPedido += ficha => _ = CopiarDeAsientoRealAsync(ficha);
        return f;
    }

    private void FichaCambiada(FichaPlantillaVM f)
    {
        if (Actual is { } a && f == _ficha) a.SinGuardar = f.TieneCambios;
        Avisar(nameof(TieneCambios), nameof(TextoCambios));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Elige la plantilla de ese id (desde «Editar esta plantilla…»); si aún no está cargada, al cargar.</summary>
    public async Task ElegirPorIdAsync(int idPlantilla)
    {
        if (_filas.FirstOrDefault(f => f.Id == idPlantilla) is not { } fila) { _pendiente = idPlantilla; return; }
        _pendiente = null;
        if (Actual == fila) return;
        if (!await DejarFichaAsync()) return;
        if (!Pasa(fila)) { _busqueda = ""; _soloActivas = fila.Activa && _soloActivas; Avisar(nameof(Busqueda), nameof(SoloActivas), nameof(VerTodas)); }
        Filas.Refresh();
        Pedir([fila]);
    }

    // ================= permisos =================

    public bool SoloLectura { get => _soloLectura; private set { if (Fijar(ref _soloLectura, value)) Avisar(nameof(PuedeEditar)); } }
    public bool PuedeEditar => !_soloLectura && _puedeEditar;

    // ================= IEditorMantenimiento =================

    public object Vista => _vista ??= _crearVista(this);
    public bool TieneCambios => _ficha?.TieneCambios == true || _ficha is not null && _campoEnEdicion is not null;

    private string? _campoEnEdicion;

    /// <summary>Datos del ejemplo (ejercicio y cuentas de prueba): no son de la plantilla y no activan Guardar.</summary>
    private static readonly HashSet<string> CamposDelEjemplo = new(StringComparer.Ordinal)
        { nameof(FichaPlantillaVM.EjercicioEjemplo), nameof(FichaPlantillaVM.CuentaCuadres), nameof(FichaPlantillaVM.CuentaTesoreria) };

    /// <summary>Campo de la plantilla que se está escribiendo: cuenta como cambio desde la primera tecla (usabilidad/guardar-en-un-paso).</summary>
    public string? CampoEnEdicion
    {
        get => _campoEnEdicion;
        set
        {
            if (value is not null && CamposDelEjemplo.Contains(value)) value = null;
            if (_campoEnEdicion == value) return;
            _campoEnEdicion = value;
            Avisar(nameof(TieneCambios), nameof(TextoCambios));
        }
    }
    public string TextoCambios => TieneCambios ? $"«{_ficha!.Titulo}»: cambios sin guardar" : "Sin cambios";

    public IReadOnlyList<string> DescribirCambios() =>
        _ficha is { TieneCambios: true } f ? [f.EsNueva ? $"«{f.Titulo}»: plantilla nueva sin guardar" : $"«{f.Titulo}»: cambios sin guardar"] : [];

    public async Task CargarAsync(bool soloLectura)
    {
        _puedeEditar = await _almacen.PuedeEditarAsync();
        _puedeEditarSistema = await _almacen.PuedeEditarSistemaAsync();
        SoloLectura = soloLectura;
        Avisar(nameof(PuedeEditar));
        var resumenes = await _almacen.ListarAsync(_contexto.Trabajo.IdSociedad);

        // Si la ficha abierta tiene cambios, se conserva (con su fila) y solo se refresca el resto.
        var conservar = _ficha is { TieneCambios: true } ? Actual : null;
        var idAnterior = Actual?.Id;
        _filas.Clear();
        foreach (var r in resumenes)
            _filas.Add(conservar is not null && conservar.Id == r.Plantilla.IdPlantilla && conservar.Id != 0 ? conservar : new FilaPlantillaVM(r.Plantilla, r.Usos, r.Cambiada, empresa: _contexto.RazonSocial));
        if (conservar is { EsNueva: true }) _filas.Add(conservar);
        Filas.Refresh();
        Avisar(nameof(Recuento));

        if (conservar is not null && _filas.Contains(conservar)) { SeleccionPedida?.Invoke(this, [conservar]); }
        else
        {
            Ficha = null;
            _seleccion = [];
            var elegida = (_pendiente is int p ? _filas.FirstOrDefault(f => f.Id == p) : null)
                ?? _filas.FirstOrDefault(f => f.Id == idAnterior) ?? Filas.Cast<FilaPlantillaVM>().FirstOrDefault();
            if (elegida is not null && !Pasa(elegida)) { _soloActivas = false; Avisar(nameof(SoloActivas), nameof(VerTodas)); Filas.Refresh(); }
            Pedir(elegida is null ? [] : [elegida]);
        }
        if (_pendiente is int pendiente && conservar is not null && conservar.Id != pendiente) await ElegirPorIdAsync(pendiente);
        _pendiente = null;
        Avisar(nameof(TieneCambios), nameof(TextoCambios));
    }

    public async Task<bool> GuardarAsync()
    {
        if (_ficha is not { } f || !f.TieneCambios) return true;
        if (!PuedeEditar) { _avisar("Tu perfil no puede cambiar las plantillas de asiento."); return false; }
        f.RecalcularAhora();
        if (!f.SePuedeGuardar)
        {
            if (f.Comprobacion?.Errores.FirstOrDefault() is { } primero) f.IrA(primero);
            _avisar($"No he guardado «{f.Titulo}»: tiene {Formatos.Plural(f.NumeroErrores, "error", "errores")}. Están en la vista previa, cada uno con lo que hay que cambiar.");
            return false;
        }
        var r = await _almacen.GuardarAsync(f.Construir());
        if (!r.EsCorrecto || r.Valor is null)
        {
            _preguntar("No se ha guardado", $"No he guardado «{f.Titulo}».", [r.Error?.TextoOperador() ?? "No se ha podido guardar."],
                [new OpcionMensaje("Entendido", "Vuelve a la plantilla", Principal: true, Cancelar: true)]);
            return false;
        }
        var g = r.Valor;
        f.Guardada(g);
        if (Actual is { } fila)
        {
            fila.Actualizar(g, cambiada: CatalogoSerie.EstaCambiada(g));
            fila.SinGuardar = false;
        }
        Filas.Refresh();
        Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Recuento));
        CommandManager.InvalidateRequerySuggested();
        _avisar($"Guardada «{g.Nombre}».");
        return true;
    }

    public void Descartar()
    {
        if (_ficha is not { } f) return;
        if (Actual is { } fila && fila.EsNueva)
        {
            _filas.Remove(fila);
            Filas.Refresh();
            Ficha = null;
            _seleccion = [];
            Pedir(Filas.Cast<FilaPlantillaVM>().FirstOrDefault() is { } primera ? [primera] : []);
        }
        else if (Actual is { } a)
        {
            a.SinGuardar = false;
            Ficha = CrearFicha(a.Plantilla);
        }
        Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Recuento));
        CommandManager.InvalidateRequerySuggested();
    }

    // ================= comandos =================

    public ICommand NuevaCommand { get; }
    public ICommand DuplicarCommand { get; }
    public ICommand ProbarCommand { get; }
    public ICommand VerAsientosCommand { get; }
    public ICommand VolverASerieCommand { get; }
    public ICommand ActivarCommand { get; }
    public ICommand DesactivarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand CancelarCommand { get; }
    public ICommand QuitarBusquedaCommand { get; }

    private bool SinCambiosAbiertos => _ficha is not { TieneCambios: true };

    public bool PuedeProbar => Actual is { EsNueva: false, Activa: true } a && a.Plantilla.Clase is ClasePlantilla.Guia or ClasePlantilla.Asistente
        && a.Plantilla.Origen == OrigenPlantilla.Ninguno && SinCambiosAbiertos && _acciones.Probar is not null;
    public string AyudaProbar => Actual is not { } a ? "" : PuedeProbar ? "Abre un asiento manual nuevo con esta plantilla elegida, para ver cómo la usa el operador"
        : a.Plantilla.Origen != OrigenPlantilla.Ninguno ? "Solo las guías se usan en el asiento manual: las correcciones se prueban desde el Mayor"
        : !a.Activa ? "Está desactivada: actívala para probarla" : "Guarda antes los cambios";

    public bool PuedeVerAsientos => Actual is { Usos: > 0 } && _acciones.VerAsientos is not null;
    public string AyudaVerAsientos => Actual is { } a ? (a.Usos > 0 ? $"Abre el Diario con los {Formatos.Plural(a.Usos, "asiento hecho", "asientos hechos")} con ella" : "Aún no se ha hecho ningún asiento con ella") : "";

    public bool PuedeVolverASerie => PuedeEditar && Actual is { Cambiada: true } a && a.Plantilla.EsDeSerie && (!a.EsSistema || _puedeEditarSistema) && SinCambiosAbiertos;
    public string AyudaVolverASerie => Actual is not { } a ? "" : !a.Plantilla.EsDeSerie ? "Solo las plantillas que vienen con el programa tienen versión de serie"
        : a.EsSistema && !_puedeEditarSistema ? "Es una plantilla de sistema: solo un administrador puede devolverla a su versión de serie"
        : !a.Cambiada ? "Ya está como viene con el programa" : "Deshace tus cambios: la deja como viene con el programa (conserva si está activa)";

    private bool PuedeActivar(bool activa) => PuedeEditar && SinCambiosAbiertos && _seleccion.Count > 0
        && _seleccion.All(f => !f.EsNueva && !f.EsSistema) && _seleccion.Any(f => f.Activa != activa);
    public string TextoActivar => _seleccion.Count > 1 ? $"Activar las {_seleccion.Count}" : "Activar";
    public string TextoDesactivar => _seleccion.Count > 1 ? $"Desactivar las {_seleccion.Count}" : "Desactivar";

    public bool PuedeEliminar => PuedeEditar && SinCambiosAbiertos && _seleccion.Count > 0 && _seleccion.All(f => !f.EsSistema && (f.EsNueva || f.Usos == 0));
    public string TextoEliminar => _seleccion.Count > 1 ? $"Eliminar las {_seleccion.Count}…" : "Eliminar…";
    public string AyudaEliminar => _seleccion.FirstOrDefault(f => f.Usos > 0) is { } usada
        ? $"«{usada.Nombre}» se ha usado en {Formatos.Plural(usada.Usos, "asiento", "asientos")}: no se elimina; desactívala para que no se ofrezca"
        : _seleccion.Any(f => f.EsSistema) ? "Las plantillas de sistema no se eliminan: las necesita su proceso" : "Elimina la plantilla (ningún asiento la usa)";

    private int SiguienteOrden() => _filas.Count == 0 ? 10 : _filas.Max(f => f.Orden) + 10;

    private string? ErrorNombre(string nombre, int idPropio)
    {
        var n = nombre.Trim();
        if (n.Length == 0) return "Escribe el nombre: es lo que verás en las listas.";
        if (n.Length > 100) return "Caben 100 caracteres.";
        return _filas.Any(f => f.Id != idPropio && string.Equals(f.Plantilla.Nombre.Trim(), n, StringComparison.CurrentCultureIgnoreCase))
            ? "Ya hay una plantilla con ese nombre." : null;
    }

    private async Task NuevaAsync()
    {
        if (!PuedeEditar || !await DejarFichaAsync()) return;
        Crear(_dialogos.PedirNueva("Nueva plantilla", "Crear", new DatosNuevaPlantilla("", ClasePlantilla.Guia, OrigenPlantilla.Ninguno), Bases(), n => ErrorNombre(n, 0)));
    }

    private async Task DuplicarAsync()
    {
        if (Actual is not { } a || !PuedeEditar || !await DejarFichaAsync()) return;
        var base_ = a.Plantilla;
        var clase = base_.Clase is ClasePlantilla.Correccion ? ClasePlantilla.Correccion : ClasePlantilla.Guia;
        var origen = clase == ClasePlantilla.Guia ? OrigenPlantilla.Ninguno : base_.Origen;
        var nombre = $"Copia de {base_.Nombre}";
        for (var i = 2; ErrorNombre(nombre, 0) is not null && i < 100; i++) nombre = $"Copia {i} de {base_.Nombre}";
        Crear(_dialogos.PedirNueva("Duplicar plantilla", "Duplicar", new DatosNuevaPlantilla(nombre.Length > 100 ? nombre[..100] : nombre, clase, origen, base_.IdPlantilla),
            Bases(), n => ErrorNombre(n, 0)));
    }

    /// <summary>Las plantillas de las que se puede partir («Partir de»): todas las guardadas, también las de sistema.</summary>
    private IReadOnlyList<PlantillaAsiento> Bases() => _filas.Where(f => !f.EsNueva).Select(f => f.Plantilla).OrderBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();

    private void Crear(DatosNuevaPlantilla? datos)
    {
        if (datos is null) return;
        var base_ = datos.IdBase is int id ? _filas.FirstOrDefault(f => f.Id == id)?.Plantilla : null;
        Anadir(base_ is null
            ? ServicioMantenimientoPlantillas.Nueva(datos.Nombre, datos.Clase, datos.Origen, SiguienteOrden())
            : ServicioMantenimientoPlantillas.Duplicar(base_, datos.Nombre, datos.Clase, datos.Origen, SiguienteOrden()));
        if (base_ is not null && _ficha is not null) _ficha.Pestana = PestanaPlantilla.Lineas;
        _avisar("Creada sin guardar: revisa la vista previa y pulsa Guardar.");
    }

    private void Anadir(PlantillaAsiento p)
    {
        var fila = new FilaPlantillaVM(p, 0, false, nueva: true, empresa: _contexto.RazonSocial);
        _filas.Add(fila);
        Ficha = null;
        _seleccion = [];
        Pedir([fila]);
        fila.SinGuardar = true;
        Filas.Refresh();
        Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Recuento));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task ProbarAsync()
    {
        if (!PuedeProbar || Actual is not { } a || _acciones.Probar is not { } probar) return;
        await probar(a.Id);
    }

    private void VerAsientos()
    {
        if (Actual is { } a && _acciones.VerAsientos is { } ver) ver(a.Plantilla.Nombre);
    }

    private async Task VolverASerieAsync()
    {
        if (!PuedeVolverASerie || Actual is not { } a) return;
        var opcion = _preguntar("Volver a la versión de serie",
            $"¿Dejo «{a.Nombre}» como viene con el programa? Se pierden tus cambios en ella (nombre, datos, líneas y ejemplo); si está activa o desactivada, sigue igual. Los asientos ya hechos no cambian.",
            null,
            [
                new OpcionMensaje("Volver a la de serie", "Deshace tus cambios en esta plantilla", Principal: true, Peligro: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true),
            ]);
        if (opcion != 0) return;
        var r = await _almacen.VolverASerieAsync(a.Id);
        if (!r.EsCorrecto || r.Valor is null) { Fallo("Volver a la versión de serie", r.Error); return; }
        a.Actualizar(r.Valor, cambiada: false);
        Ficha = CrearFicha(r.Valor);
        Filas.Refresh();
        PonerSeleccion([a]);
        _avisar($"«{r.Valor.Nombre}» vuelve a estar como viene con el programa.");
    }

    private async Task ActivarAsync(bool activa)
    {
        if (!PuedeActivar(activa)) return;
        var elegidas = _seleccion.Where(f => f.Activa != activa).ToList();
        var r = await _almacen.ActivarAsync(elegidas.Select(f => f.Id).ToList(), activa);
        if (!r.EsCorrecto) { Fallo(activa ? "Activar" : "Desactivar", r.Error); return; }
        foreach (var f in elegidas) f.Actualizar(f.Plantilla with { Activa = activa }, cambiada: CatalogoSerie.EstaCambiada(f.Plantilla with { Activa = activa }));
        if (Actual is { } a && elegidas.Contains(a)) Ficha = CrearFicha(a.Plantilla);
        Filas.Refresh();
        PonerSeleccion(_seleccion);
        Avisar(nameof(Recuento));
        _avisar((activa ? "Activadas: " : "Desactivadas: ") + Formatos.Plural(elegidas.Count, "plantilla", "plantillas") +
            (activa ? "." : ". Ya no se ofrecen; los asientos hechos con ellas no cambian."));
    }

    private async Task EliminarAsync()
    {
        if (!PuedeEliminar) return;
        var elegidas = _seleccion.ToList();
        var opcion = _preguntar(elegidas.Count == 1 ? "Eliminar la plantilla" : $"Eliminar {elegidas.Count} plantillas",
            (elegidas.Count == 1 ? $"¿Elimino «{elegidas[0].Nombre}»?" : $"¿Elimino estas {elegidas.Count} plantillas?") + " Ningún asiento las usa. No se puede deshacer" +
            (elegidas.Any(f => f.Plantilla.EsDeSerie) ? "; las que vienen con el programa no vuelven a aparecer." : "."),
            elegidas.Count > 1 ? elegidas.Select(f => f.Nombre).ToList() : null,
            [
                new OpcionMensaje(elegidas.Count == 1 ? "Eliminar" : $"Eliminar las {elegidas.Count}", "Elimina las plantillas elegidas", Principal: true, Peligro: true),
                new OpcionMensaje("Cancelar", "No elimina nada", Cancelar: true),
            ]);
        if (opcion != 0) return;
        var guardadas = elegidas.Where(f => !f.EsNueva).Select(f => f.Id).ToList();
        if (guardadas.Count > 0)
        {
            var r = await _almacen.EliminarAsync(guardadas);
            if (!r.EsCorrecto) { Fallo("Eliminar", r.Error); return; }
        }
        foreach (var f in elegidas) _filas.Remove(f);
        Ficha = null;
        _seleccion = [];
        Filas.Refresh();
        Pedir(Filas.Cast<FilaPlantillaVM>().FirstOrDefault() is { } primera ? [primera] : []);
        Avisar(nameof(Recuento), nameof(TieneCambios), nameof(TextoCambios));
        _avisar($"Eliminadas: {Formatos.Plural(elegidas.Count, "plantilla", "plantillas")}.");
    }

    /// <summary>La lupa de la columna Cuenta: el buscador común de cuentas del ejercicio de trabajo.</summary>
    public Task<string?> ElegirCuentaAsync(string? texto) => _dialogos.ElegirCuentaAsync(_contexto.Trabajo, texto);

    /// <summary>La lupa de la columna Centro: los centros de coste activos e imputables de la empresa de trabajo.</summary>
    public Task<string?> ElegirCentroAsync(string? actual) => _dialogos.ElegirCentroAsync(_contexto.Trabajo.IdSociedad, actual);

    private async Task CopiarDeAsientoRealAsync(FichaPlantillaVM ficha)
    {
        if (ficha.SoloLectura) return;
        var id = await _dialogos.ElegirAsientoAsync(texto => _almacen.AsientosParaEjemploAsync(_contexto.Trabajo, texto));
        if (id is not int idAsiento) return;
        var r = await _almacen.CopiarAsientoEnEjemploAsync(ficha.Construir(), idAsiento);
        if (!r.EsCorrecto || r.Valor is null) { Fallo("Copiar de un asiento real", r.Error); return; }
        ficha.PonerEjemploDe(r.Valor);
    }

    private void Fallo(string titulo, ProConta.Nucleo.Resultados.Error? error) =>
        _preguntar(titulo, "No se ha podido hacer.", [error?.TextoOperador() ?? "Error desconocido."], [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
}
