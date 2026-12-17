using System.Globalization;
using System.Windows.Input;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.ListaAsientos;
using ProConta.Contabilidad.UI.Asientos;
using ProConta.Contabilidad.UI.Diario;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.ListaAsientos;

/// <summary>Una vista rápida con su recuento (contabilidad/pantalla-de-asientos 2026-12-04 10:57).</summary>
public sealed class VistaRapidaVM(VistaAsientos vista, string texto, string ayuda, ICommand elegir) : ModeloVista
{
    private int _recuento;
    private bool _elegida;
    public VistaAsientos Vista { get; } = vista;
    public string Texto { get; } = texto;
    public string Ayuda { get; } = ayuda;
    public ICommand Elegir { get; } = elegir;
    public int Recuento { get => _recuento; set => Fijar(ref _recuento, value); }
    public bool Elegida { get => _elegida; set => Fijar(ref _elegida, value); }
}

/// <summary>Una fila de la lista: un asiento o, si se agrupa, la cabecera de un grupo con su subtotal.</summary>
public sealed class FilaAsientoVM
{
    private FilaAsientoVM(AsientoDiario? asiento, GrupoAsientos? grupo) { Asiento = asiento; Grupo = grupo; }
    public static FilaAsientoVM De(AsientoDiario a) => new(a, null);
    public static FilaAsientoVM DeGrupo(GrupoAsientos g) => new(null, g);

    public AsientoDiario? Asiento { get; }
    public GrupoAsientos? Grupo { get; }
    public bool EsGrupo => Grupo is not null;
    /// <summary>Clave estable para conservar la selección al rehacer las filas.</summary>
    public string Clave => Asiento is { } a ? $"a{a.IdAsiento}" : $"g{Grupo!.Clave}";

    private string Col(string clave) => Asiento is { } a ? ColumnasAsientos.Todas.First(c => c.Clave == clave).Texto(a) : "";
    public string Numero => Col(ColumnasAsientos.Numero);
    public string Fecha => Col(ColumnasAsientos.Fecha);
    public string Tipo => Col(ColumnasAsientos.Tipo);
    public string Descripcion => Asiento is not null ? Col(ColumnasAsientos.Descripcion) : $"{Grupo!.Titulo} · {Formatos.Plural(Grupo.Numero, "asiento", "asientos")}";
    public string Importe => Asiento is { } a ? Formatos.Numero(a.TotalDebe) : Formatos.Numero(Grupo!.Importe);
    public string Apuntes => Col(ColumnasAsientos.Apuntes);
    public string Grabado => Col(ColumnasAsientos.Grabado);
    public string Operador => Col(ColumnasAsientos.Operador);
    public string Marcas => Col(ColumnasAsientos.Marcas);
    public string Revision => Col(ColumnasAsientos.Revision);
    public string Modificado => Col(ColumnasAsientos.Modificado);
    public string Lote => Col(ColumnasAsientos.Lote);
    public string Ejercicio => Col(ColumnasAsientos.Ejercicio);
    public string AyudaMarcas => Asiento is { } a ? CalculadoraAsientos.TextoRevision(a)
        + (a.CorregidoAMano ? " · corregido a mano" : a.ModificadoAMano ? " · modificado a mano" : "")
        + (a.BloqueoPeriodo is { } b ? $" · {b}" : "")
        + (CalculadoraAsientos.FechaEnOtroTrimestre(a) ? " · fecha contable de un trimestre anterior al de grabación" : "") : "";

    // Orden de las columnas (clic en el título): por valor, no por texto.
    public int NumeroOrden => Asiento?.IdAsiento ?? 0;
    public DateTime FechaOrden => Asiento?.Fecha ?? DateTime.MinValue;
    public decimal ImporteOrden => Asiento?.TotalDebe ?? 0m;
    public int ApuntesOrden => Asiento?.Apuntes.Count ?? 0;
    public DateTime GrabadoOrden => Asiento?.GrabadoEl ?? DateTime.MinValue;
}

/// <summary>Un tipo con su recuento e importe en el resumen de varios asientos.</summary>
public sealed record ResumenTipoVM(string Tipo, string Asientos, string Importe);

/// <summary>
/// Pantalla Contabilidad › Asientos (contabilidad/pantalla-de-asientos): una fila por asiento del ejercicio de trabajo y del anterior,
/// vistas rápidas con su recuento, filtros, grupos con subtotal, el asiento elegido debajo y el menú contextual con la revisión, el
/// origen y lo demás. Lee con la fuente del Diario y escribe con el motor de asientos.
/// </summary>
public sealed class ListaAsientosVM : ModeloVista
{
    public const string TodosLosEjercicios = "Los dos";
    private const string TodosTexto = "Todos";

    private readonly ContextoDiario _ctx;
    private readonly IDialogosDiario _dialogos;
    private readonly Func<DateTimeOffset> _ahora;
    private readonly HashSet<string> _claves = [];

    private DatosDiario _datos = DatosDiario.Vacio;
    private IReadOnlyList<AsientoDiario> _lista = [];
    private IReadOnlyList<FilaAsientoVM> _filas = [];
    private IReadOnlyList<AsientoDiario> _sel = [];
    private IReadOnlyList<CambioFichaDiario> _historial = [];
    private int _historialDe;
    private bool _cargando;
    private bool _iniciada;
    private string? _error;

    private VistaAsientos _vista = VistaAsientos.Todos;
    private string _texto = "";
    private string _tipo = TodosTexto;
    private string _operador = TodosTexto;
    private string _ejercicio = TodosLosEjercicios;
    private string _fechaDesde = "", _fechaHasta = "", _grabadoDesde = "", _grabadoHasta = "";
    private string? _errorFechas;
    private AgrupacionAsientos _agrupacion = AgrupacionAsientos.Ninguna;
    private AsientoDiario? _lote;
    private HashSet<int>? _ids;
    private string? _textoIds;

    public ListaAsientosVM(ContextoDiario contexto, IDialogosDiario dialogos, Func<DateTimeOffset>? ahora = null)
    {
        _ctx = contexto;
        _dialogos = dialogos;
        _ahora = ahora ?? (() => DateTimeOffset.Now);
        var elegir = new ComandoDelegado(p => { if (p is VistaAsientos v) Vista = v; });
        VistasGrabados =
        [
            new(VistaAsientos.Hoy, "Hoy", "Grabados hoy (hora de Madrid)", elegir),
            new(VistaAsientos.Ayer, "Ayer", "Grabados ayer", elegir),
            new(VistaAsientos.EstaSemana, "Esta semana", "Grabados desde el lunes", elegir),
            new(VistaAsientos.EsteMes, "Este mes", "Grabados este mes", elegir),
            new(VistaAsientos.Todos, "Todos", "Todos los asientos de los ejercicios cargados", elegir),
        ];
        VistasParaRevisar =
        [
            new(VistaAsientos.MarcadosParaRevisar, "Marcados para revisar", "Marcados con «Marcar para revisar…», con su nota", elegir),
            new(VistaAsientos.Modificados, "Modificados", "Sin revisar y cambiados a mano después de grabarse", elegir),
            new(VistaAsientos.CorregidosAMano, "Corregidos a mano", "Automáticos sin revisar corregidos a mano (CorregidoAMano)", elegir),
            new(VistaAsientos.FechaEnOtroTrimestre, "Fecha en otro trimestre", "Sin revisar, con la fecha contable en un trimestre anterior al día en que se grabaron", elegir),
            new(VistaAsientos.Manuales, "Manuales", "Asientos manuales sin revisar", elegir),
        ];
        VistasRevision =
        [
            new(VistaAsientos.SinRevisar, "Sin revisar", "Manuales y automáticos tocados a mano que nadie ha marcado como revisados (también los marcados para revisar)", elegir),
            new(VistaAsientos.Revisados, "Revisados", "Marcados como revisados (F4). Los automáticos sin tocar cuentan como revisados pero no salen aquí", elegir),
        ];

        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        QuitarFiltrosCommand = new ComandoDelegado(QuitarFiltros);
        NuevoAsientoCommand = new ComandoDelegado(() => NuevoAsiento?.Invoke(), () => NuevoAsiento is not null);
        BorradosCommand = new ComandoDelegado(() => _ = VerBorradosAsync());
        ExportarCommand = new ComandoDelegado(() => _ = ExportarAsync(), () => _lista.Count > 0);
        QuitarLoteCommand = new ComandoDelegado(() => { _lote = null; _ids = null; _textoIds = null; Filtrar(); });

        AccionVer = new("Ver el asiento", "Abre el asiento en la pantalla de asiento, en una pestaña (doble clic)", () => Abrir(modificar: false));
        AccionModificar = new("Modificar el asiento…", "Abre el asiento para cambiarlo: pide el motivo y solo guarda si cuadra", () => Abrir(modificar: true));
        AccionBase = new("Usar como base de uno nuevo…", "Abre un asiento nuevo con las mismas cuentas e importes, sin guardar hasta que lo confirmes", () => { if (Uno is { } a) UsarComoBase?.Invoke(a); });
        AccionRevisado = new("Marcar como revisado", "Marca los asientos seleccionados como revisados; quita «para revisar». No cambia el asiento", () => _ = MarcarAsync(MarcaRevision.Revisado));
        AccionParaRevisar = new("Marcar para revisar…", "Marca los asientos seleccionados para revisarlos, con una nota opcional; quita el revisado", () => _ = MarcarAsync(MarcaRevision.ParaRevisar));
        AccionQuitarMarca = new("Quitar la marca de revisión", "Quita el revisado o «para revisar» de los asientos seleccionados", () => _ = MarcarAsync(MarcaRevision.Ninguna));
        AccionDiario = new("Ver en el Diario", "Abre el Diario con solo este asiento", () => { if (Uno is { } a) VerEnDiario?.Invoke(a); });
        AccionLote = new("Ver los demás asientos del lote", "Deja en la lista solo los asientos del mismo proceso y ejecución", VerLote);
        AccionCentro = new("Asignar centro de coste…", "Pone o quita el centro de coste de los apuntes que marques de los asientos seleccionados; pide el motivo", () => _ = AsignarCentroAsync());
        AccionCopiar = new("Copiar", "Copia los asientos seleccionados al portapapeles, con las columnas que se ven, para pegarlos en Excel", Copiar);
        AccionAnular = new("Anular el asiento…", "Graba el asiento inverso (Debe y Haber cambiados) con la plantilla «Anular asiento»; pide la fecha y el motivo", () => _ = AnularAsync());
        AccionEliminar = new("Eliminar el asiento…", "Borra el asiento manual completo; pide el motivo y deja una copia en «Asientos borrados…»", () => _ = EliminarAsync());
        ActualizarAcciones();
    }

    // ---------- lo que abre fuera de la pantalla (lo conecta el módulo) ----------

    public Action? NuevoAsiento { get; set; }
    /// <summary>Abre un asiento en la pantalla de asiento; true para modificarlo (un automático, con sus bloqueos).</summary>
    public Action<AsientoDiario, bool>? AbrirAsiento { get; set; }
    public Action<AsientoDiario>? UsarComoBase { get; set; }
    public Action<AsientoDiario>? VerEnDiario { get; set; }
    public EnlacesOrigenAsiento? Enlaces { get; set; }
    public Func<int, DateTime, string, Task<Resultado<int>>>? Anular { get; set; }
    public Func<string, byte[]>? HtmlAPdf { get; set; }
    public Action<string>? AbrirFichero { get; set; }
    /// <summary>Claves de las columnas visibles en su orden (la vista lo da; para copiar y exportar).</summary>
    public Func<IReadOnlyList<string>>? ColumnasVisibles { get; set; }
    /// <summary>La vista vuelve a seleccionar las filas de <see cref="ClavesSeleccion"/> tras rehacer las filas.</summary>
    public IReadOnlyCollection<string> ClavesSeleccion => _claves;
    public bool Restaurando { get; set; }

    public ICommand RefrescarCommand { get; }
    public ICommand QuitarFiltrosCommand { get; }
    public ICommand NuevoAsientoCommand { get; }
    public ICommand BorradosCommand { get; }
    public ICommand ExportarCommand { get; }
    public ICommand QuitarLoteCommand { get; }

    // ---------- carga ----------

    public async Task IniciarAsync()
    {
        if (_iniciada) return;
        _iniciada = true;
        await CargarAsync();
    }

    public async Task CargarAsync()
    {
        _cargando = true;
        _error = null;
        AvisarEstado();
        try
        {
            var ejercicios = await _ctx.Fuente.EjerciciosAsync(_ctx.Trabajo.IdSociedad);
            var trabajo = ejercicios.FirstOrDefault(e => e.IdSociedadEjercicio == _ctx.Trabajo.IdSociedadEjercicio)
                          ?? new EjercicioDiario(_ctx.Trabajo.IdSociedadEjercicio, _ctx.Trabajo.Ejercicio, false, null);
            var anterior = ejercicios.FirstOrDefault(e => e.Ejercicio == trabajo.Ejercicio - 1);
            _datos = await _ctx.Fuente.CargarAsync(_ctx.Trabajo.IdSociedad, anterior is null ? [trabajo] : [anterior, trabajo]);
            if (Enlaces is { } enlaces) await enlaces.ActualizarAsync();
        }
        catch (Exception ex)
        {
            _error = FallosLectura.Leer(ex, "leer los asientos", "F5");
            _datos = DatosDiario.Vacio;
        }
        finally { _cargando = false; }
        Tipos = [TodosTexto, .. CalculadoraAsientos.Tipos(_datos.Asientos)];
        Operadores = [TodosTexto, .. _datos.Asientos.Select(a => a.OperadorCreacion?.Trim()).OfType<string>().Where(o => o.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCulture)];
        Ejercicios = [TodosLosEjercicios, .. _datos.Ejercicios.OrderByDescending(e => e.Ejercicio).Select(e => e.Ejercicio.ToString(CultureInfo.InvariantCulture))];
        if (!Tipos.Contains(_tipo)) _tipo = TodosTexto;
        if (!Operadores.Contains(_operador)) _operador = TodosTexto;
        if (!Ejercicios.Contains(_ejercicio)) _ejercicio = TodosLosEjercicios;
        Avisar(nameof(Tipos), nameof(Operadores), nameof(Ejercicios), nameof(Tipo), nameof(Operador), nameof(Ejercicio), nameof(Subtitulo));
        Filtrar();
    }

    public string Subtitulo => _datos.Ejercicios.Count == 0 ? _ctx.RazonSocial
        : $"{_ctx.RazonSocial} · {string.Join(" y ", _datos.Ejercicios.OrderBy(e => e.Ejercicio).Select(e => e.Ejercicio))} · una fila por asiento";

    // ---------- vistas rápidas y filtros ----------

    public IReadOnlyList<VistaRapidaVM> VistasGrabados { get; }
    public IReadOnlyList<VistaRapidaVM> VistasParaRevisar { get; }
    public IReadOnlyList<VistaRapidaVM> VistasRevision { get; }
    private IEnumerable<VistaRapidaVM> TodasLasVistas => VistasGrabados.Concat(VistasParaRevisar).Concat(VistasRevision);

    public VistaAsientos Vista { get => _vista; set { if (Fijar(ref _vista, value)) Filtrar(); } }
    public string TextoFiltro { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public IReadOnlyList<string> Tipos { get; private set; } = [TodosTexto];
    public string Tipo { get => _tipo; set { if (Fijar(ref _tipo, value ?? TodosTexto)) Filtrar(); } }
    public IReadOnlyList<string> Operadores { get; private set; } = [TodosTexto];
    public string Operador { get => _operador; set { if (Fijar(ref _operador, value ?? TodosTexto)) Filtrar(); } }
    public IReadOnlyList<string> Ejercicios { get; private set; } = [TodosLosEjercicios];
    public string Ejercicio { get => _ejercicio; set { if (Fijar(ref _ejercicio, value ?? TodosLosEjercicios)) Filtrar(); } }
    public string FechaDesde { get => _fechaDesde; set { if (Fijar(ref _fechaDesde, value ?? "")) Filtrar(); } }
    public string FechaHasta { get => _fechaHasta; set { if (Fijar(ref _fechaHasta, value ?? "")) Filtrar(); } }
    public string GrabadoDesde { get => _grabadoDesde; set { if (Fijar(ref _grabadoDesde, value ?? "")) Filtrar(); } }
    public string GrabadoHasta { get => _grabadoHasta; set { if (Fijar(ref _grabadoHasta, value ?? "")) Filtrar(); } }
    public string? ErrorFechas => _errorFechas;

    public static IReadOnlyList<OpcionDiario<AgrupacionAsientos>> Agrupaciones { get; } =
    [
        new(AgrupacionAsientos.Ninguna, "Sin agrupar", "Una fila por asiento, del último grabado al primero"),
        new(AgrupacionAsientos.DiaGrabacion, "Por día de grabación", "Un grupo por día en que se grabaron, con su subtotal"),
        new(AgrupacionAsientos.Tipo, "Por tipo", "Un grupo por tipo de asiento, con su subtotal"),
        new(AgrupacionAsientos.Lote, "Por lote", "Un grupo por proceso y ejecución; los manuales, cada uno en el suyo"),
    ];
    public OpcionDiario<AgrupacionAsientos> Agrupacion
    {
        get => Agrupaciones.First(a => a.Valor == _agrupacion);
        set { if (value is not null && value.Valor != _agrupacion) { _agrupacion = value.Valor; Avisar(nameof(Agrupacion), nameof(Agrupado), nameof(PuedeOrdenar)); Filtrar(); } }
    }
    public bool Agrupado => _agrupacion != AgrupacionAsientos.Ninguna;
    /// <summary>Con grupos, la lista no se ordena por columnas (las filas de grupo van con sus asientos).</summary>
    public bool PuedeOrdenar => !Agrupado;

    /// <summary>«Ver los demás asientos del lote» puesto: su texto (null si no).</summary>
    public string? FiltroLote => _lote is { } l ? $"Lote: {CalculadoraAsientos.Tipo(l)} · {CalculadoraAsientos.Lote(l)}" : _textoIds;
    public bool HayFiltroLote => _lote is not null || _ids is not null;

    /// <summary>
    /// Deja en la lista solo estos asientos (la pantalla Tipologías de asientos, «Ver los asientos en la pantalla Asientos»), con la
    /// etiqueta que se quita con ✕. Quita la vista rápida y el ejercicio para que salgan todos.
    /// </summary>
    public void FiltrarPorAsientos(IReadOnlyCollection<int> ids, string texto)
    {
        _lote = null;
        _ids = ids.ToHashSet();
        _textoIds = $"{texto} · {Formatos.Plural(_ids.Count, "asiento", "asientos")}";
        _vista = VistaAsientos.Todos;
        _ejercicio = TodosLosEjercicios;
        Avisar(nameof(Vista), nameof(Ejercicio));
        Filtrar();
    }

    private static bool LeerFecha(string texto, out DateTime? fecha)
    {
        fecha = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!DateTime.TryParseExact(texto.Trim(), ["d/M/yyyy", "d/M/yy", "d-M-yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)) return false;
        fecha = f.Date;
        return true;
    }

    /// <summary>Filtro actual (sin la vista rápida); null si alguna fecha no se entiende.</summary>
    public FiltroAsientos? Filtro()
    {
        if (!LeerFecha(_fechaDesde, out var fd) || !LeerFecha(_fechaHasta, out var fh) || !LeerFecha(_grabadoDesde, out var gd) || !LeerFecha(_grabadoHasta, out var gh)) return null;
        return new FiltroAsientos
        {
            Vista = _vista,
            Texto = string.IsNullOrWhiteSpace(_texto) ? null : _texto,
            Tipo = _tipo == TodosTexto ? null : _tipo,
            Operador = _operador == TodosTexto ? null : _operador,
            IdSociedadEjercicio = _ejercicio == TodosLosEjercicios ? null : _datos.Ejercicios.FirstOrDefault(e => e.Ejercicio.ToString(CultureInfo.InvariantCulture) == _ejercicio)?.IdSociedadEjercicio,
            FechaDesde = fd, FechaHasta = fh, GrabadoDesde = gd, GrabadoHasta = gh,
        };
    }

    public DateTime Hoy => CalculadoraAsientos.HoyEnMadrid(_ahora());

    private void Filtrar()
    {
        var filtro = Filtro();
        _errorFechas = filtro is null ? "Fecha no válida: escribe dd/mm/aaaa" : null;
        filtro ??= new FiltroAsientos { Vista = _vista };
        var hoy = Hoy;
        var base_ = _lote is { } l ? _datos.Asientos.Where(a => a.IdAsiento == l.IdAsiento || CalculadoraAsientos.MismoLote(a, l))
            : _ids is { } ids ? _datos.Asientos.Where(a => ids.Contains(a.IdAsiento)) : _datos.Asientos;
        var recuentos = CalculadoraAsientos.Recuentos(base_, filtro, hoy);
        foreach (var v in TodasLasVistas)
        {
            v.Recuento = recuentos[v.Vista];
            v.Elegida = v.Vista == _vista;
        }
        _lista = CalculadoraAsientos.Filtrar(base_, filtro, hoy);
        var grupos = CalculadoraAsientos.Agrupar(_lista, _agrupacion);
        var filas = new List<FilaAsientoVM>();
        foreach (var g in grupos)
        {
            if (Agrupado) filas.Add(FilaAsientoVM.DeGrupo(g));
            filas.AddRange(g.Asientos.Select(FilaAsientoVM.De));
        }
        _filas = filas;
        Avisar(nameof(Filas), nameof(ErrorFechas), nameof(Resumen), nameof(HayFiltros), nameof(FiltroLote), nameof(HayFiltroLote));
        AvisarEstado();
        // La selección sigue con los asientos que quedan.
        var visibles = _lista.Select(a => a.IdAsiento).ToHashSet();
        CambiarSeleccionInterna(_sel.Where(a => visibles.Contains(a.IdAsiento)).ToList());
    }

    public bool HayFiltros => !string.IsNullOrWhiteSpace(_texto) || _tipo != TodosTexto || _operador != TodosTexto || _ejercicio != TodosLosEjercicios
        || _fechaDesde.Length + _fechaHasta.Length + _grabadoDesde.Length + _grabadoHasta.Length > 0 || _lote is not null || _ids is not null || _vista != VistaAsientos.Todos;

    private void QuitarFiltros()
    {
        _texto = ""; _tipo = TodosTexto; _operador = TodosTexto; _ejercicio = TodosLosEjercicios;
        _fechaDesde = _fechaHasta = _grabadoDesde = _grabadoHasta = "";
        _lote = null; _ids = null; _textoIds = null; _vista = VistaAsientos.Todos;
        Avisar(nameof(TextoFiltro), nameof(Tipo), nameof(Operador), nameof(Ejercicio), nameof(FechaDesde), nameof(FechaHasta), nameof(GrabadoDesde), nameof(GrabadoHasta), nameof(Vista));
        Filtrar();
    }

    // ---------- lista, estado y pie ----------

    public IReadOnlyList<FilaAsientoVM> Filas => _filas;
    /// <summary>Asientos de la lista, en su orden (sin las filas de grupo).</summary>
    public IReadOnlyList<AsientoDiario> Asientos => _lista;

    public EstadoVista Estado => _cargando && _filas.Count == 0 ? EstadoVista.Cargando : _error is not null ? EstadoVista.Error : _filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
    public string TituloEstado => Estado switch
    {
        EstadoVista.Cargando => "Leyendo los asientos…",
        EstadoVista.Error => "No he podido leer los asientos",
        _ => _datos.Asientos.Count == 0 ? "Aún no hay asientos" : "Ningún asiento cumple la vista y los filtros",
    };
    public string? MensajeEstado => Estado switch
    {
        EstadoVista.Error => _error,
        EstadoVista.Vacio when _datos.Asientos.Count == 0 => "Crea el primero con «+ Nuevo asiento».",
        EstadoVista.Vacio => "Elige otra vista rápida o quita los filtros.",
        _ => null,
    };
    public string? TextoAccionEstado => Estado == EstadoVista.Vacio && _datos.Asientos.Count > 0 ? "Quitar los filtros" : null;
    private void AvisarEstado() => Avisar(nameof(Estado), nameof(TituloEstado), nameof(MensajeEstado), nameof(TextoAccionEstado));

    public string Resumen => $"{Formatos.Plural(_lista.Count, "asiento", "asientos")} · {Formatos.Importe(_lista.Sum(a => a.TotalDebe))}"
        + (_lista.Count > 0 ? $" · {Formatos.Plural(_lista.Sum(a => a.Apuntes.Count), "apunte", "apuntes")}" : "");
    public string ResumenSeleccion => _sel.Count == 0 ? "" : $"Seleccionados: {Formatos.Plural(_sel.Count, "asiento", "asientos")} · {Formatos.Importe(_sel.Sum(a => a.TotalDebe))}";

    // ---------- selección y detalle ----------

    public IReadOnlyList<AsientoDiario> Seleccion => _sel;
    private AsientoDiario? Uno => _sel.Count == 1 ? _sel[0] : null;

    public void CambiarSeleccion(IReadOnlyList<FilaAsientoVM> filas)
    {
        if (Restaurando) return;
        CambiarSeleccionInterna(filas.Where(f => f.Asiento is not null).Select(f => f.Asiento!).ToList());
    }

    private void CambiarSeleccionInterna(IReadOnlyList<AsientoDiario> asientos)
    {
        _sel = asientos;
        _claves.Clear();
        foreach (var x in asientos) _claves.Add($"a{x.IdAsiento}");
        ActualizarAcciones();
        Avisar(nameof(Seleccion), nameof(ResumenSeleccion), nameof(DetalleVacio), nameof(DetalleUno), nameof(DetalleVarios), nameof(TituloDetalle), nameof(VistaDetalle),
            nameof(ResumenTipos));
        if (Uno is { } a && a.IdAsiento != _historialDe) _ = CargarHistorialAsync(a.IdAsiento);
        else if (Uno is null) { _historial = []; _historialDe = 0; Avisar(nameof(Historial), nameof(HayHistorial), nameof(VistaDetalle)); }
    }

    public bool DetalleVacio => _sel.Count == 0;
    public bool DetalleUno => _sel.Count == 1;
    public bool DetalleVarios => _sel.Count > 1;
    public string TituloDetalle => Uno is { } a ? $"Asiento {a.IdAsiento} · {a.Descripcion}" : _sel.Count > 1 ? $"{Formatos.Plural(_sel.Count, "asiento", "asientos")} seleccionados" : "";

    /// <summary>
    /// El asiento elegido con la vista común «Debe y Haber enfrentados» (contabilidad/pantalla-de-asientos 2026-12-05 09:28), con sus cambios
    /// en cuanto se leen; null con ninguno o varios elegidos.
    /// </summary>
    public VistaAsientoVM? VistaDetalle => Uno is { } a
        ? VistaAsientoVM.De(a, _historialDe == a.IdAsiento ? _historial : [], a.EsAutomatico ? VerLote : null)
        : null;
    public IReadOnlyList<ResumenTipoVM> ResumenTipos => _sel.Count < 2 ? []
        : CalculadoraAsientos.ResumenPorTipo(_sel).Select(r => new ResumenTipoVM(r.Tipo, Formatos.Recuento(r.Asientos), Formatos.Numero(r.Importe))).ToList();

    public IReadOnlyList<CambioFichaDiario> Historial => _historial;
    public bool HayHistorial => _historial.Count > 0;

    private async Task CargarHistorialAsync(int idAsiento)
    {
        _historialDe = idAsiento;
        try
        {
            var cambios = await _ctx.Motor.RegistroCambiosAsync(idAsiento);
            if (_historialDe != idAsiento) return;
            _historial = DiarioVM.AgruparHistorial(cambios);
        }
        catch (Exception ex)
        {
            _historial = [new CambioFichaDiario(DateTime.Now, "", "No he podido leer el historial", FallosLectura.Leer(ex, "leer los cambios de este asiento", "F5"))];
        }
        Avisar(nameof(Historial), nameof(HayHistorial), nameof(VistaDetalle));
    }

    // ---------- menú contextual ----------

    public AccionDiarioVM AccionVer { get; }
    public AccionDiarioVM AccionModificar { get; }
    public AccionDiarioVM AccionBase { get; }
    public AccionDiarioVM AccionRevisado { get; }
    public AccionDiarioVM AccionParaRevisar { get; }
    public AccionDiarioVM AccionQuitarMarca { get; }
    public OpcionesOrigenVM Origen { get; } = new();
    public AccionDiarioVM AccionDiario { get; }
    public AccionDiarioVM AccionLote { get; }
    public AccionDiarioVM AccionCentro { get; }
    public AccionDiarioVM AccionCopiar { get; }
    public AccionDiarioVM AccionAnular { get; }
    public AccionDiarioVM AccionEliminar { get; }

    public string TituloMenu => _sel.Count == 0 ? "Nada seleccionado" : Uno is { } a ? $"Asiento {a.IdAsiento} · {CalculadoraAsientos.Tipo(a)}" : $"{Formatos.Plural(_sel.Count, "asiento", "asientos")}";

    private void ActualizarAcciones()
    {
        var a1 = Uno;
        var nada = _sel.Count == 0 ? "Selecciona algún asiento" : null;
        var uno = nada ?? (a1 is null ? "Solo con un asiento" : null);
        AccionVer.Poner(a1 is null ? "Ver el asiento" : $"Ver el asiento {a1.IdAsiento}", uno ?? (AbrirAsiento is null ? "No disponible aquí" : null));
        AccionModificar.Poner("Modificar el asiento…", uno ?? (AbrirAsiento is null ? "No disponible aquí" : null)
            ?? (a1!.Ejercicio.Cerrado ? $"El ejercicio {a1.Ejercicio.Ejercicio} está cerrado" : null));
        AccionBase.Poner("Usar como base de uno nuevo…", uno ?? (UsarComoBase is null ? "No disponible aquí" : null));
        var varios = _sel.Count > 1 ? $" ({_sel.Count})" : "";
        AccionRevisado.Poner("Marcar como revisado" + varios, nada ?? (_sel.All(a => a.Revision == EstadoRevision.Revisado) ? "Ya están marcados como revisados" : null));
        AccionParaRevisar.Poner("Marcar para revisar…" + varios, nada);
        AccionQuitarMarca.Poner("Quitar la marca de revisión" + varios, nada ?? (_sel.All(a => a.RevisadoPor is null && a.ParaRevisarPor is null) ? "No tienen ninguna marca puesta a mano" : null));
        Origen.Poner(Enlaces, a1?.IdAsiento);
        AccionDiario.Poner("Ver en el Diario", uno ?? (VerEnDiario is null ? "No disponible aquí" : null));
        AccionLote.Poner("Ver los demás asientos del lote", uno ?? (!a1!.EsAutomatico ? "Asiento manual: no es de ningún lote" : null));
        AccionCentro.Poner("Asignar centro de coste…" + varios, nada
            ?? (_sel.FirstOrDefault(a => a.Ejercicio.Cerrado) is { } cerrado ? $"El ejercicio {cerrado.Ejercicio.Ejercicio} está cerrado: sus apuntes son de solo consulta" : null));
        AccionCopiar.Poner("Copiar", nada);
        AccionAnular.Poner(a1 is null ? "Anular el asiento…" : $"Anular el asiento {a1.IdAsiento}…", uno ?? DiarioVM.MotivoNoAnular(a1!, Anular is not null));
        AccionEliminar.Poner(_sel.Count == 1 ? $"Eliminar el asiento {_sel[0].IdAsiento}…" : _sel.Count > 1 ? $"Eliminar los {_sel.Count} asientos…" : "Eliminar el asiento…",
            nada ?? (_sel.Any(a => a.EsAutomatico) ? "Los asientos automáticos se borran desde su origen" : null) ?? _sel.Select(a => a.BloqueoPeriodo).FirstOrDefault(b => b is not null));
        Avisar(nameof(TituloMenu));
    }

    public void Abrir(bool modificar)
    {
        if (Uno is { } a && (modificar ? AccionModificar : AccionVer).Habilitada) AbrirAsiento?.Invoke(a, modificar);
    }

    public void AbrirFila(FilaAsientoVM fila)
    {
        if (fila.Asiento is { } a) AbrirAsiento?.Invoke(a, false);
    }

    /// <summary>Pone la marca de revisión en lo seleccionado; no relee: cambia los asientos en memoria.</summary>
    public async Task MarcarAsync(MarcaRevision marca)
    {
        var asientos = _sel.ToList();
        if (asientos.Count == 0) return;
        string? nota = null;
        if (marca == MarcaRevision.ParaRevisar)
        {
            var notaPrevia = asientos.Count == 1 ? asientos[0].NotaParaRevisar : null;
            if (_dialogos.PedirTexto(asientos.Count == 1 ? $"Marcar para revisar el asiento {asientos[0].IdAsiento}" : $"Marcar para revisar {asientos.Count} asientos",
                    "Quedan en «Marcados para revisar» hasta que alguien los marque como revisados o quite la marca. La nota es opcional.",
                    "Nota (qué hay que mirar)", notaPrevia, 255, pideMotivo: false, valorObligatorio: false) is not { } r) return;
            nota = r.Valor;
        }
        try
        {
            var hecho = await _ctx.Motor.MarcarRevisionAsync(asientos.Select(a => a.IdAsiento).ToList(), marca, _ctx.Actor, nota);
            if (!hecho.EsCorrecto) { _dialogos.MostrarErrores("No he podido marcar los asientos", hecho.Errores); return; }
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido marcar los asientos",
                [FallosLectura.Grabar(ex, "Asientos.Revision", "No he podido guardar la marca de revisión.", "Vuelve a intentarlo en un momento; si se repite, pulsa F5.")]);
            return;
        }
        var ahora = _ahora().LocalDateTime;
        foreach (var a in asientos) a.Marcar(marca, _ctx.Actor.ToString(), ahora, nota);
        _ctx.Avisar(marca switch
        {
            MarcaRevision.Revisado => $"{Formatos.Plural(asientos.Count, "asiento marcado", "asientos marcados")} como revisado{(asientos.Count == 1 ? "" : "s")}",
            MarcaRevision.ParaRevisar => $"{Formatos.Plural(asientos.Count, "asiento marcado", "asientos marcados")} para revisar",
            _ => $"Marca quitada de {Formatos.Plural(asientos.Count, "asiento", "asientos")}",
        });
        Filtrar();
        CambiarSeleccionInterna(asientos.Where(a => _lista.Contains(a)).ToList());
    }

    /// <summary>
    /// «Asignar centro de coste…» (contabilidad/mayor 2026-12-16 20:41, Q3 «el diálogo»): cada fila es un asiento, así que el diálogo lista
    /// sus apuntes con una casilla; de entrada van marcados los de gastos e ingresos (grupos 6 y 7). Escribe con el motor, que no deja
    /// cambiar la actividad de IVA de una factura.
    /// </summary>
    public async Task AsignarCentroAsync()
    {
        var asientos = _sel.ToList();
        if (asientos.Count == 0 || !AccionCentro.Habilitada) return;
        IReadOnlyList<CentroDiario> centros;
        try
        {
            centros = [new CentroDiario(null), .. (await _ctx.Centros.ListarAsync(_ctx.Trabajo.IdSociedad))
                .Where(c => c.EstaActivo && c.EsImputable).OrderBy(c => c.RutaJerarquica, StringComparer.Ordinal).Select(c => new CentroDiario(c))];
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido leer los centros de coste",
                [FallosLectura.Grabar(ex, "Asientos.Centros", "No he podido leer los centros de coste de la sociedad.", "Vuelve a intentarlo en un momento; si se repite, pulsa F5.")]);
            return;
        }
        var apuntes = asientos.SelectMany(a => a.Apuntes.Select(l => new ApunteCentroVM(l.IdApunte,
            $"{(asientos.Count > 1 ? $"Asiento {a.IdAsiento} · " : "")}{l.Cuenta} {l.NombreCuenta} · {(l.Debe != 0 ? $"Debe {Formatos.Numero(l.Debe)}" : $"Haber {Formatos.Numero(l.Haber)}")}" +
                (l.CentroCoste.Length > 0 ? $" · {l.CentroCoste}" : ""),
            $"{l.Concepto}{(l.CentroCoste.Length > 0 ? $" · centro actual {l.CentroCoste}" : " · sin centro")}",
            l.Cuenta.StartsWith('6') || l.Cuenta.StartsWith('7')))).ToList();
        var explicacion = $"Marca los apuntes de {(asientos.Count == 1 ? $"el asiento {asientos[0].IdAsiento}" : $"los {asientos.Count} asientos")} que reciben el centro " +
                          "(de entrada, los de gastos e ingresos). " + DiarioVM.ReglasCentro;
        if (_dialogos.ElegirCentroApuntes(centros, explicacion, apuntes) is not { } r) return;
        var ids = apuntes.Where(a => a.Marcado).Select(a => a.IdApunte).ToList();
        if (ids.Count == 0) return;
        try
        {
            var hecho = await _ctx.Motor.CambiarDatosApuntesAsync(ids, new CambioDatosApunte { CambiaCentro = true, IdCentroCoste = r.Centro.Id }, _ctx.Actor, r.Motivo);
            if (!hecho.EsCorrecto) { _dialogos.MostrarErrores("No he podido asignar el centro de coste", hecho.Errores); return; }
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido asignar el centro de coste",
                [FallosLectura.Grabar(ex, "Asientos.Centro", "No he podido guardar el centro de coste de los apuntes.", "Pulsa F5 para ver si se guardó y vuelve a intentarlo.")]);
            return;
        }
        await CargarAsync();
        var elegidos = asientos.Select(a => a.IdAsiento).ToHashSet();
        CambiarSeleccionInterna(_lista.Where(a => elegidos.Contains(a.IdAsiento)).ToList());
        _ctx.Avisar($"Centro de coste «{r.Centro.Texto}» en {Formatos.Plural(ids.Count, "apunte", "apuntes")}");
    }

    private void VerLote()
    {
        if (Uno is not { EsAutomatico: true } a) return;
        _lote = a;
        _ids = null; _textoIds = null;
        _vista = VistaAsientos.Todos;
        Avisar(nameof(Vista));
        Filtrar();
    }

    private IReadOnlyList<ColumnaAsientos> ColumnasExportacion()
    {
        var claves = ColumnasVisibles?.Invoke() ?? ColumnasAsientos.Todas.Where(c => !c.OcultaDeFabrica).Select(c => c.Clave).ToList();
        var columnas = claves.Select(k => ColumnasAsientos.Todas.FirstOrDefault(c => c.Clave == k)).OfType<ColumnaAsientos>().ToList();
        return columnas.Count > 0 ? columnas : ColumnasAsientos.Todas.Where(c => !c.OcultaDeFabrica).ToList();
    }

    /// <summary>Texto para el portapapeles: cabecera y una línea por asiento, separadas por tabuladores.</summary>
    public string TextoCopia()
    {
        var columnas = ColumnasExportacion();
        var orden = _lista.Where(_sel.Contains).ToList();
        return string.Join(Environment.NewLine, new[] { string.Join("\t", columnas.Select(c => c.Titulo)) }
            .Concat(orden.Select(a => string.Join("\t", columnas.Select(c => c.Texto(a).Replace('\t', ' ').Replace('\n', ' '))))));
    }

    private void Copiar()
    {
        if (_sel.Count == 0) return;
        _dialogos.Copiar(TextoCopia());
        _ctx.Avisar($"{Formatos.Plural(_sel.Count, "asiento copiado", "asientos copiados")}");
    }

    private async Task AnularAsync()
    {
        if (Uno is not { } a || !AccionAnular.Habilitada || Anular is null) return;
        if (_dialogos.PedirAnulacion(a, DiarioVM.FechaAnulacion(a)) is not { } r) return;
        try
        {
            var hecho = await Anular(a.IdAsiento, r.Fecha, r.Motivo);
            if (!hecho.EsCorrecto) { _dialogos.MostrarErrores($"No he podido anular el asiento {a.IdAsiento}", hecho.Errores); return; }
            await CargarAsync();
            _ctx.Avisar($"Asiento {a.IdAsiento} anulado con el asiento {hecho.Valor}");
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores($"No he podido anular el asiento {a.IdAsiento}",
                [FallosLectura.Grabar(ex, "Asientos.Anular", $"Asiento {a.IdAsiento}: no lo he podido anular.", "Pulsa F5 para ver si se grabó y vuelve a intentarlo.")]);
        }
    }

    private async Task EliminarAsync()
    {
        var asientos = _sel.ToList();
        if (asientos.Count == 0 || !AccionEliminar.Habilitada) return;
        if (_dialogos.ConfirmarBorrado(asientos) is not { } motivo) return;
        var borrados = 0;
        var errores = new List<Error>();
        foreach (var a in asientos)
        {
            try
            {
                var r = await _ctx.Motor.EliminarManualAsync(a.IdAsiento, a.Version, _ctx.Actor, motivo);
                if (r.EsCorrecto) borrados++;
                else errores.AddRange(r.Errores.Select(e => e with { Mensaje = $"Asiento {a.IdAsiento}: {e.Mensaje}" }));
            }
            catch (Exception ex)
            {
                errores.Add(FallosLectura.Grabar(ex, "Asientos.Eliminar", $"Asiento {a.IdAsiento}: no lo he podido eliminar.", "Pulsa F5 para ver qué asientos quedan y vuelve a eliminar los que falten."));
            }
        }
        await CargarAsync();
        if (errores.Count > 0)
            _dialogos.MostrarErrores(borrados == 0 ? "No he eliminado ningún asiento" : $"He eliminado {Formatos.Plural(borrados, "asiento", "asientos")}, pero no todos", errores);
        if (borrados > 0) _ctx.Avisar($"{Formatos.Plural(borrados, "asiento eliminado", "asientos eliminados")}: su copia está en «Asientos borrados…»");
    }

    // ---------- cabecera: borrados y exportar ----------

    private async Task VerBorradosAsync()
    {
        if (_datos.Ejercicios.Count == 0) return;
        try
        {
            var borrados = await _ctx.Motor.AsientosBorradosAsync(_datos.Ejercicios.Select(e => e.IdSociedadEjercicio).ToList());
            var nombres = _datos.Asientos.SelectMany(a => a.Apuntes).GroupBy(l => (l.Asiento.Ejercicio.IdSociedadEjercicio, l.Cuenta)).ToDictionary(g => g.Key, g => g.First().NombreCuenta);
            _dialogos.VerBorrados(borrados, (b, p) => nombres.GetValueOrDefault((b.IdSociedadEjercicio, p.Cuenta), ""),
                string.Join(" y ", _datos.Ejercicios.OrderBy(e => e.Ejercicio).Select(e => e.Ejercicio)));
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido leer los asientos borrados", [FallosLectura.Grabar(ex, "Asientos.Borrados", "No he podido leer las copias de los asientos borrados.", "Vuelve a pulsar «Asientos borrados…» en un momento.")]);
        }
    }

    private string TextoVista => TodasLasVistas.First(v => v.Vista == _vista).Texto;

    public async Task ExportarAsync()
    {
        if (_lista.Count == 0) return;
        var ahora = DateTime.Now;
        var filtros = string.Join(" · ", new[]
        {
            $"vista «{TextoVista}»", _tipo != TodosTexto ? $"tipo {_tipo}" : null, _operador != TodosTexto ? $"operador {_operador}" : null,
            _ejercicio != TodosLosEjercicios ? $"ejercicio {_ejercicio}" : null, string.IsNullOrWhiteSpace(_texto) ? null : $"texto «{_texto}»", FiltroLote,
        }.Where(t => t is not null));
        if (_dialogos.ElegirExportacion($"Los {Formatos.Plural(_lista.Count, "asiento", "asientos")} de la lista ({filtros}), con las columnas que se ven y sus totales.", HtmlAPdf is not null) is not { } formato) return;
        var nombre = string.Concat($"Asientos {_ctx.RazonSocial} {ahora:yyyyMMdd-HHmm}".Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        var pdf = formato == FormatoExportacionDiario.Pdf;
        if (_dialogos.PedirRuta(pdf ? "Exportar los asientos a PDF" : "Exportar los asientos a Excel", nombre + (pdf ? ".pdf" : ".xlsx"), pdf ? "Documento PDF (*.pdf)|*.pdf" : "Libro de Excel (*.xlsx)|*.xlsx") is not { } ruta) return;
        var columnas = ColumnasExportacion();
        var grupos = CalculadoraAsientos.Agrupar(_lista, _agrupacion);
        var titulo = $"Asientos · {_ctx.RazonSocial}";
        var subtitulo = $"{filtros} · generado el {ahora:dd/MM/yyyy HH:mm}";
        try
        {
            if (pdf)
            {
                var html = ColumnasAsientos.Html(titulo, subtitulo, columnas, grupos);
                var bytes = await Task.Run(() => HtmlAPdf!(html));
                await System.IO.File.WriteAllBytesAsync(ruta, bytes);
            }
            else
            {
                var exportables = columnas.Select(c => new ColumnaExportable(c.Titulo, o => c.Valor((AsientoDiario)o))).ToList();
                var totales = columnas.Select((c, i) => (object?)(c.Clave == ColumnasAsientos.Importe ? _lista.Sum(a => a.TotalDebe) : i == 0 ? "Totales" : null)).ToList();
                await Task.Run(() => ExportadorExcel.Exportar(ruta, exportables, _lista, "Asientos", $"{titulo} · {subtitulo}", totales));
            }
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido generar el fichero", [FallosLectura.ErrorFichero(ex, "Asientos.Exportar", "No he podido exportar los asientos.", "vuelve a exportar, o elige otra carpeta", ruta)]);
            return;
        }
        _ctx.Avisar($"Asientos exportados a {System.IO.Path.GetFileName(ruta)} ({Formatos.Plural(_lista.Count, "asiento", "asientos")})");
        AbrirFichero?.Invoke(ruta);
    }

    /// <summary>Aviso que da la vista (p. ej. la tabla al exportar con F11).</summary>
    public void AvisarDesdeLaVista(string texto) => _ctx.Avisar(texto);
}
