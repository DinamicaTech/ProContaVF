using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Facturacion.Programadas.Revision;
using ProConta.Seguridad.Permisos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Fila del listado de programadas: la programada, su cliente y cuántas facturas ha generado en el ejercicio.</summary>
public sealed class FilaProgramadaVM(FacturaProgramada datos, string cliente, int generadasEjercicio, string? formaPago = null) : ModeloVista
{
    public FacturaProgramada Datos { get; } = datos;
    public int Id => Datos.IdFacturaProgramada;
    public string Codigo => Datos.Rotulo;
    public string Cliente { get; } = cliente;
    public string Descripcion => Datos.Plantilla.Descripcion;
    public string Periodicidad => Datos.Periodicidad.EsPuntual ? "Una vez" : Datos.Periodicidad.Codigo[..1] + Datos.Periodicidad.Codigo[1..].ToLowerInvariant();
    public DateTime? ProximaOrden => Datos.ProximaCalculada;
    public string Proxima => Datos.ProximaCalculada is { } d ? Formatos.Fecha(d) : "—";
    /// <summary>Periodo que facturará la próxima emisión («01/12/2026 – 31/12/2026»), o «—» sin próxima o sin periodo.</summary>
    public string PeriodoProximo => ReglasProgramada.TextoPeriodo(Datos.PeriodoProximo.Desde, Datos.PeriodoProximo.Hasta) is { Length: > 0 } t ? t : "—";
    public DateTime? PeriodoProximoOrden => Datos.PeriodoProximo.Desde ?? Datos.PeriodoProximo.Hasta;
    /// <summary>Activa con la próxima emisión hoy o antes: toca facturarla (se destaca en la tabla).</summary>
    public bool Vencida => Grupo == 0 && Datos.ProximaCalculada is { } d && d <= DateTime.Today;
    public string Final => ReglasProgramada.TextoFinal(Datos);
    public int Generadas { get; } = generadasEjercicio;
    public string TextoGeneradas => Generadas.ToString(Formatos.Cultura);
    public decimal Total => Datos.Plantilla.Totales.ImporteTotal.Valor;
    public string TextoTotal => Formatos.Importe(Total);
    public string AlGenerar => Datos.AlGenerar == Programadas.AlGenerar.Validar ? "Validada" : "Borrador";
    public string Estado => Datos.TextoEstado;
    /// <summary>Forma de pago que llevarán las facturas que genere, o «—» si no tiene.</summary>
    public string FormaPago { get; } = string.IsNullOrWhiteSpace(formaPago) ? "—" : formaPago.Trim();
    /// <summary>Día de pago de las facturas que genere, vacío si no tiene.</summary>
    public string DiaPago => Datos.Plantilla.DiaDePago?.ToString(Formatos.Cultura) ?? "";

    /// <summary>Índice con que se revisa la renta (IPC, IRAV) o «—» sin revisión.</summary>
    public string Indice => Datos.IndiceRevision ?? "—";
    public DateTime? ProximaRevisionOrden => Datos.IndiceRevision is null ? null : Datos.FechaProximaRevision;
    public string ProximaRevision => Datos.IndiceRevision is not null && Datos.FechaProximaRevision is { } d ? Formatos.Fecha(d) : "—";
    /// <summary>Estado de su revisión vigente (por avisar, avisada, aplicada, aplazada) o «—».</summary>
    public string EstadoRevision { get; set; } = "—";

    /// <summary>Orden por defecto: activas, pausadas y finalizadas; dentro de cada grupo, por próxima emisión.</summary>
    public int Grupo => Datos.Finalizada ? 2 : Datos.Activa ? 0 : 1;

    public bool Contiene(string texto) =>
        string.IsNullOrWhiteSpace(texto) || new[] { Codigo, Cliente, Descripcion, Datos.Plantilla.NotasInternas, FormaPago == "—" ? null : FormaPago }
            .Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>
/// Pantalla Facturas programadas (facturacion/pantallas 2026-11-04): listado filtrable de las programadas de la sociedad
/// y, a la derecha, el detalle de la activa con su programación, líneas, totales, notas e historial. Admite selección
/// múltiple; las acciones sobre las seleccionadas están en el menú contextual (unas son de una sola programada: Abrir,
/// Ver sus facturas) y las generales, «Generar vencidas (n)» y «Nueva programada», en la cabecera (2026-11-15).
/// </summary>
public sealed class ListadoProgramadasVM : ModeloVista, IPestanaTrabajo
{
    /// <summary>Valor del filtro «Activas vencidas»: activas con la próxima emisión hoy o antes, las que toca facturar.</summary>
    private const string Vencidas = "Vencida";

    private readonly ModuloFacturacion _modulo;
    private readonly ServiciosFacturacion _s;
    private List<FilaProgramadaVM> _todas = [];
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private FilaProgramadaVM? _activa;
    private IReadOnlyList<FilaProgramadaVM> _seleccion = [];
    private ClienteElegible? _cliente;
    private string _texto = "";
    private OpcionFiltro _filtroEstado;
    private bool _puedeEditar;
    private int _cargas;
    private readonly FuenteProgramadasTercero? _tercero;

    internal ListadoProgramadasVM(ModuloFacturacion modulo) : this(modulo, null) { }

    /// <summary>
    /// Con <paramref name="tercero"/>, las programadas de un cliente para la pestaña Ventas de su ficha (terceros/pantallas
    /// 2026-12-01): todas, sin filtro de estado ni fila activa por defecto; «Generadas» cuenta las de todos los ejercicios y
    /// «Ver sus facturas» filtra la lista de facturas de la misma pestaña.
    /// </summary>
    internal ListadoProgramadasVM(ModuloFacturacion modulo, FuenteProgramadasTercero? tercero)
    {
        _modulo = modulo;
        _s = modulo.Servicios;
        _tercero = tercero;
        OpcionesEstado = [new("Todos los estados", null), new("Activas", "Activa"), new("Activas vencidas", Vencidas), new("Pausadas", "Pausada"), new("Finalizadas", "Finalizada")];
        _filtroEstado = tercero is null ? OpcionesEstado[1] : OpcionesEstado[0];

        NuevaCommand = new ComandoDelegado(() => { if (_tercero is { IdCliente: int c }) _modulo.NuevaProgramada(c); else _modulo.NuevaProgramada(); },
            () => _puedeEditar && (_tercero is null || _tercero.IdCliente is not null));
        AbrirCommand = new ComandoDelegado(() => { if (Ambito.Count == 1) _modulo.AbrirProgramada(Ambito[0].Id); }, () => Ambito.Count == 1);
        VerFacturasCommand = new ComandoDelegado(() =>
        {
            if (Ambito.Count != 1) return;
            if (_tercero is not null) _tercero.VerFacturas(Ambito[0].Id);
            else _modulo.VerFacturasDeProgramada(Ambito[0].Id);
        }, () => Ambito.Count == 1);
        PausarCommand = new ComandoDelegado(() => _ = CambiarActivasAsync(false), () => _puedeEditar && APausar.Count > 0);
        ReanudarCommand = new ComandoDelegado(() => _ = CambiarActivasAsync(true), () => _puedeEditar && AReanudar.Count > 0);
        DuplicarCommand = new ComandoDelegado(() => _ = DuplicarAsync(), () => _puedeEditar && Ambito.Count > 0);
        CambiarProximaCommand = new ComandoDelegado(() => _ = CambiarProximaAsync(), () => _puedeEditar && ACambiarProxima.Count > 0);
        DeshacerUltimaCommand = new ComandoDelegado(() => _ = DeshacerUltimaAsync(), () => _puedeEditar && Ambito.Any(f => f.Datos.FacturasGeneradas > 0));
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => _puedeEditar && Ambito.Count > 0);
        GenerarSeleccionadasCommand = new ComandoDelegado(() => _ = GenerarAsync(AGenerar.Select(f => f.Id).ToList(), seleccionadas: true), () => _puedeEditar && AGenerar.Count > 0);
        GenerarCommand = new ComandoDelegado(() => _ = GenerarAsync(_todas.Where(p => p.Vencida).Select(p => p.Id).ToList(), seleccionadas: false), () => _puedeEditar);
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync());
        LimpiarFiltrosCommand = new ComandoDelegado(LimpiarFiltros, () => HayFiltros);
        VerTodasCommand = new ComandoDelegado(() => FiltroEstado = OpcionesEstado[0], () => _filtroEstado != OpcionesEstado[0]);
        RevisionesCommand = new ComandoDelegado(() => _modulo.AbrirRevisiones(), () => _s.Revisiones is not null);
        AplazarAnioRevisionCommand = new ComandoDelegado(() => _ = RevisionAsync((a, ids, f) => a.AplazarUnAnioAsync(ids, f.Count(x => x.Estado == EstadosRevision.Aplicada))), () => PuedeRevisar);
        AplazarMesRevisionCommand = new ComandoDelegado(() => _ = RevisionAsync((a, ids, _) => a.AplazarUnMesAsync(ids)), () => PuedeRevisar);
        ModificarRevisionCommand = new ComandoDelegado(() => _ = RevisionAsync((a, ids, f) => a.ModificarAsync(ids, f.Count == 1 ? f[0].Porcentaje : null,
            f.Count == 1 ? $"{Ambito[0].Cliente} · {f[0].Indice}: {(f[0].Porcentaje is decimal p ? CalculoRevision.TextoPorcentaje(p) : "sin porcentaje")}." : $"{f.Count} revisiones: se les pone a todas el mismo porcentaje.")), () => PuedeRevisar);
    }

    // ---------- pestaña ----------

    public string Titulo => "Facturas programadas";
    public string Ayuda => $"Facturas programadas de {_s.RazonSocial}";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaListadoProgramadas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.ProgramadasCerrado();

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? (_tercero is null ? "Aún no hay facturas programadas en esta sociedad" : "Este cliente no tiene facturas programadas") : _filtroEstado.Valor == Vencidas && _texto.Length == 0 ? "No hay programadas vencidas: hoy no toca facturar ninguna" : HayFiltros ? "Ninguna programada cumple los filtros" : "No hay programadas activas",
        EstadoVista.Error => "No he podido leer las facturas programadas",
        EstadoVista.Cargando => "Leyendo facturas programadas…",
        _ => ""
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => _puedeEditar ? "Nueva programada" : null,
        EstadoVista.Vacio when !HayFiltros => "Ver todas",
        EstadoVista.Vacio => "Quitar filtros",
        EstadoVista.Error => "Reintentar",
        _ => null
    };
    public ICommand? ComandoEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => NuevaCommand,
        EstadoVista.Vacio when !HayFiltros => VerTodasCommand,
        EstadoVista.Vacio => LimpiarFiltrosCommand,
        EstadoVista.Error => RefrescarCommand,
        _ => null
    };

    // ---------- filtros ----------

    public IReadOnlyList<OpcionFiltro> OpcionesEstado { get; }
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public OpcionFiltro FiltroEstado { get => _filtroEstado; set { if (value is not null && Fijar(ref _filtroEstado, value)) Filtrar(); } }

    /// <summary>Hay filtros si la vista no es la de partida: sin texto y solo las activas.</summary>
    public bool HayFiltros => _texto.Length > 0 || _filtroEstado != OpcionesEstado[1];

    private void LimpiarFiltros()
    {
        _texto = "";
        _filtroEstado = OpcionesEstado[1];
        Avisar(nameof(Texto), nameof(FiltroEstado));
        Filtrar();
    }

    private bool CumpleEstado(FilaProgramadaVM p) => _filtroEstado.Valor switch
    {
        null => true,
        Vencidas => p.Grupo == 0 && p.Datos.ProximaCalculada is { } d && d <= DateTime.Today,
        var e => p.Estado == e
    };

    private void Filtrar()
    {
        var id = _activa?.Id;
        Filas.Clear();
        foreach (var p in _todas.Where(p => p.Contiene(_texto) && CumpleEstado(p))) Filas.Add(p);
        Activa = _tercero is not null ? null : Filas.FirstOrDefault(p => p.Id == id) ?? Filas.FirstOrDefault();
        Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0 ? "Crea la primera con «Nueva programada», o con «Programar…» desde una factura." : HayFiltros ? "Cambia o quita los filtros para ver más programadas." : "Las demás están pausadas o finalizadas.";
        Avisar(nameof(HayFiltros), nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado), nameof(TextoGenerarVencidas));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- filas y activa ----------

    public ObservableCollection<FilaProgramadaVM> Filas { get; } = [];

    /// <summary>Programada activa: la del detalle y la de las acciones.</summary>
    public FilaProgramadaVM? Activa
    {
        get => _activa;
        set
        {
            if (!Fijar(ref _activa, value)) return;
            _ = CargarClienteAsync(value);
            AvisarDetalle();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Selección de la tabla (la mantiene la vista): el ámbito de las acciones del menú contextual.</summary>
    public void CambiarSeleccion(IReadOnlyList<FilaProgramadaVM> seleccion)
    {
        _seleccion = seleccion;
        SeleccionCambiada?.Invoke(seleccion);
        Avisar(nameof(Pie), nameof(AvisoSeleccion), nameof(TextoPausar), nameof(TextoReanudar), nameof(TextoDuplicar), nameof(TextoCambiarProxima), nameof(TextoEliminar), nameof(TextoDeshacerUltima), nameof(TextoGenerarSeleccionadas));
        Avisar(nameof(MostrarRevision));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Avisa de cada cambio de selección (la pestaña Ventas del tercero filtra con ella sus facturas).</summary>
    internal event Action<IReadOnlyList<FilaProgramadaVM>>? SeleccionCambiada;

    private IReadOnlyList<FilaProgramadaVM> Ambito => _seleccion.Count > 0 || _tercero is not null ? _seleccion : _activa is null ? [] : [_activa];
    private List<FilaProgramadaVM> APausar => Ambito.Where(f => f.Datos.Activa && !f.Datos.Finalizada).ToList();
    private List<FilaProgramadaVM> AReanudar => Ambito.Where(f => !f.Datos.Activa && !f.Datos.Finalizada).ToList();
    private List<FilaProgramadaVM> AGenerar => Ambito.Where(f => f.Datos.Activa && !f.Datos.Finalizada).ToList();
    private List<FilaProgramadaVM> ACambiarProxima => Ambito.Where(f => f.Datos.ProximaCalculada is not null).ToList();

    private static string ConCuenta(string texto, int n) => n > 1 ? $"{texto} ({n})" : texto;
    public string TextoPausar => ConCuenta("Pausar", APausar.Count);
    public string TextoReanudar => ConCuenta("Reanudar", AReanudar.Count);
    public string TextoDuplicar => ConCuenta("Duplicar", Ambito.Count);
    public string TextoCambiarProxima => ConCuenta("Cambiar la próxima emisión…", ACambiarProxima.Count);
    public string TextoDeshacerUltima => ConCuenta("Deshacer última facturación…", Ambito.Count(f => f.Datos.FacturasGeneradas > 0));
    public string TextoEliminar => ConCuenta("Eliminar", Ambito.Count);
    public string TextoGenerarSeleccionadas => ConCuenta("Generar las seleccionadas", AGenerar.Count);
    /// <summary>Las acciones de revisión salen en el menú si la pantalla las tiene (no en la ficha del tercero).</summary>
    public bool MostrarRevision => HayRevisiones;

    public string Pie
    {
        get
        {
            var activas = _todas.Count(p => p.Grupo == 0);
            var pendientes = Vencen;
            var texto = Filas.Count == _todas.Count ? Formatos.Plural(Filas.Count, "programada", "programadas") : $"{Formatos.Plural(Filas.Count, "programada", "programadas")} de {Formatos.Recuento(_todas.Count)}";
            if (_seleccion.Count > 1) texto += $" · {_seleccion.Count} seleccionadas · {Formatos.Importe(_seleccion.Sum(f => f.Total))}";
            texto += $" · {Formatos.Plural(activas, "activa", "activas")}";
            return pendientes > 0 ? $"{texto} · {Formatos.Plural(pendientes, "pendiente de generar", "pendientes de generar")} hoy" : texto;
        }
    }

    /// <summary>Programadas activas con la próxima emisión hoy o antes, con cualquier filtro: las que generará «Generar vencidas».</summary>
    private int Vencen => _todas.Count(p => p.Vencida);
    public string TextoGenerarVencidas => Vencen > 0 ? $"Generar vencidas ({Vencen})" : "Generar vencidas";

    /// <summary>Con varias seleccionadas, deja claro de cuál es el detalle.</summary>
    public string? AvisoSeleccion => _seleccion.Count > 1 && _activa is not null ? $"{_seleccion.Count} programadas seleccionadas. El detalle es de {_activa.Codigo}." : null;

    // ---------- detalle ----------

    private FacturaProgramada? D => _activa?.Datos;
    public bool HayDetalle => _activa is not null;
    public string DetalleTitulo => _activa?.Codigo ?? "";
    public string DetalleEstado => _activa?.Estado ?? "";
    public string DetalleCliente => _activa?.Cliente ?? "";
    public string DetalleNif => _cliente?.Nif ?? "";
    public string DetalleDomicilio => _cliente?.Domicilio ?? "";
    public string DetalleDescripcion => D?.Plantilla.Descripcion ?? "";
    public string DetallePeriodicidad => D?.Periodicidad.Texto ?? "";
    public string DetalleInicio => D?.FechaInicio is { } d ? Formatos.Fecha(d) : "";
    public string DetalleDia => D is null ? "" : D.DiaEmision is byte b ? b switch
    {
        31 => "31 (último día del mes)",
        30 => "30 (penúltimo día del mes)",
        29 => "29 (antepenúltimo día del mes)",
        _ => b.ToString(Formatos.Cultura)
    } : "El de la fecha de inicio";
    public string DetalleFinal => D is null ? "" : ReglasProgramada.TextoFinal(D);
    public string DetalleGenera => D is null ? "" : D.AlGenerar == AlGenerar.Validar ? "Una factura validada" : "Un borrador";
    public string DetalleEnvio => D is null ? "" : D.EnviarPorEmail ? "Por correo, al generarla validada (con su PDF)" : "No se envía";

    /// <summary>Las próximas cuatro emisiones, cada una con el periodo que facturará (facturacion/programadas 2026-12-21 10:50).</summary>
    public IReadOnlyList<VencimientoDetalle> DetalleProximas =>
        D?.ProximosVencimientos(4).Select(v => new VencimientoDetalle(v)).ToList() ?? [];

    public string DetalleSinProximas => D is null ? ""
        : D.ProximaCalculada is null ? "No le quedan facturas por emitir."
        : D.PeriodoProximo is (null, null) ? "Las facturas no llevarán periodo." : "";

    public string DetalleGeneradas => _activa is null ? "" : _activa.Generadas == 0
        ? $"Sin facturas generadas en {_s.Trabajo.Ejercicio}."
        : $"{Formatos.Plural(_activa.Generadas, "factura generada", "facturas generadas")} en {_s.Trabajo.Ejercicio}.";

    public IReadOnlyList<LineaDetalle> DetalleLineas => D?.Plantilla.Lineas.Select(l => new LineaDetalle(l)).ToList() ?? [];
    public string DetalleBase => D is null ? "" : Formatos.Importe(D.Plantilla.Totales.BaseImponible.Valor);

    public IReadOnlyList<FilaResumen> DetalleIvas
    {
        get
        {
            if (D is null) return [];
            var filas = CalculoFactura.Desglose(D.Plantilla.Lineas)
                .Select(x => new FilaResumen($"IVA {VistaModelos.Texto.Porcentaje(x.TipoIva)} %", Formatos.Importe((x.CuotaIva + x.CuotaRecargo).Valor))).ToList();
            return filas.Count > 0 ? filas : [new FilaResumen("IVA", Formatos.Importe(D.Plantilla.Totales.Iva.Valor))];
        }
    }

    public string DetalleTextoRetencion => D?.Plantilla is { TipoRetencion: > 0m } f ? $"Retención {VistaModelos.Texto.Porcentaje(f.TipoRetencion)} %" : "Retención";
    public string DetalleRetencion => D is null ? "" : Formatos.Importe(-D.Plantilla.Totales.Retencion.Valor);
    public string DetalleTotal => D is null ? "" : Formatos.Importe(D.Plantilla.Totales.ImporteTotal.Valor);
    public string? DetalleNotas => string.IsNullOrWhiteSpace(D?.Plantilla.NotasInternas) ? null : D!.Plantilla.NotasInternas;
    public IReadOnlyList<string> DetalleHistorial => D?.LineasHistorial.Reverse().Take(8).ToList() ?? [];

    private void AvisarDetalle() =>
        Avisar(nameof(HayDetalle), nameof(DetalleTitulo), nameof(DetalleEstado), nameof(DetalleCliente), nameof(DetalleNif), nameof(DetalleDomicilio), nameof(DetalleDescripcion),
            nameof(DetallePeriodicidad), nameof(DetalleInicio), nameof(DetalleDia), nameof(DetalleFinal), nameof(DetalleGenera), nameof(DetalleEnvio), nameof(DetalleProximas),
            nameof(DetalleSinProximas), nameof(DetalleGeneradas), nameof(DetalleLineas), nameof(DetalleBase), nameof(DetalleIvas), nameof(DetalleTextoRetencion), nameof(DetalleRetencion),
            nameof(DetalleTotal), nameof(DetalleNotas), nameof(DetalleHistorial), nameof(AvisoSeleccion));

    private async Task CargarClienteAsync(FilaProgramadaVM? fila)
    {
        _cliente = null;
        Avisar(nameof(DetalleNif), nameof(DetalleDomicilio));
        if (fila?.Datos.Plantilla.IdCliente is not int id) return;
        try
        {
            var c = await _s.Apoyo.ClienteAsync(id);
            if (!ReferenceEquals(_activa, fila)) return;
            _cliente = c;
            Avisar(nameof(DetalleNif), nameof(DetalleDomicilio));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            // El NIF y el domicilio son informativos: si fallan, el detalle sigue con el resto.
        }
    }

    // ---------- carga ----------

    public async Task CargarAsync(int? idActiva = null)
    {
        var carga = ++_cargas;
        if (_todas.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            _puedeEditar = await _s.Facturas.PuedeAsync(Acciones.FacturasEditar);
            var programadas = await _s.Programadas.ListarAsync(_s.Trabajo.IdSociedad);
            if (_tercero is not null) programadas = programadas.Where(p => _tercero.IdCliente is int c && p.Plantilla.IdCliente == c).ToList();
            var generadas = _tercero is not null ? await _tercero.GeneradasAsync() : await _s.Programadas.GeneradasEnEjercicioAsync(_s.Trabajo.IdSociedadEjercicio);
            var clientes = await _s.Programadas.NombresClientesAsync();
            var formas = (await _s.FormasPago.ListarAsync()).ToDictionary(f => f.Id, f => f.Descripcion);
            var revisiones = _s.Revisiones is null ? [] : await _s.Revisiones.ListarAsync(_s.Trabajo.IdSociedad);
            if (carga != _cargas) return;
            var activa = idActiva ?? _activa?.Id;
            _todas = programadas
                .Select(p => new FilaProgramadaVM(p, p.Plantilla.IdCliente is int c && clientes.TryGetValue(c, out var n) ? n : "Sin cliente", generadas.GetValueOrDefault(p.IdFacturaProgramada),
                    p.Plantilla.FormaDePago is byte fp && formas.TryGetValue(fp, out var forma) ? forma : null))
                .OrderBy(p => p.Grupo).ThenBy(p => p.ProximaOrden ?? DateTime.MaxValue).ThenBy(p => p.Id)
                .ToList();
            var porProgramada = revisiones.GroupBy(r => r.IdFacturaProgramada)
                .ToDictionary(g => g.Key, g => g.OrderBy(r => r.Revision.Pendiente ? 0 : 1).ThenByDescending(r => r.Revision.FechaRevision).First());
            foreach (var f in _todas)
                f.EstadoRevision = f.Datos.IndiceRevision is null ? "—" : porProgramada.TryGetValue(f.Id, out var r) ? r.TextoEstado : "Sin preparar";
            _porAvisar = revisiones.Count(r => r.Revision.Estado == EstadosRevision.PorAvisar);
            Avisar(nameof(TextoRevisiones), nameof(HayRevisiones));
            var conservada = _todas.FirstOrDefault(p => p.Id == activa);
            // Si se pide ver una programada que el filtro de estado oculta (una recién duplicada está pausada), se muestran todas.
            if (idActiva is not null && conservada is not null && !CumpleEstado(conservada))
            {
                _filtroEstado = OpcionesEstado[0];
                Avisar(nameof(FiltroEstado));
            }
            _activa = null;
            Filas.Clear();
            Activa = _tercero is null ? conservada : null;
            Filtrar();
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer las facturas programadas.", "Ha fallado algo inesperado al leerlas.", "Pulsa «Reintentar»; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        }
    }

    // ---------- acciones ----------

    public ICommand NuevaCommand { get; }
    public ICommand AbrirCommand { get; }
    public ICommand PausarCommand { get; }
    public ICommand ReanudarCommand { get; }
    public ICommand DuplicarCommand { get; }
    public ICommand CambiarProximaCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand DeshacerUltimaCommand { get; }
    public ICommand VerFacturasCommand { get; }
    public ICommand GenerarCommand { get; }
    public ICommand GenerarSeleccionadasCommand { get; }
    public ICommand VerTodasCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand LimpiarFiltrosCommand { get; }
    public ICommand RevisionesCommand { get; }
    public ICommand AplazarAnioRevisionCommand { get; }
    public ICommand AplazarMesRevisionCommand { get; }
    public ICommand ModificarRevisionCommand { get; }

    // ---------- revisión IPC/IRAV (facturacion/contratos 2026-12-04 19:12) ----------

    private int _porAvisar;
    public bool HayRevisiones => _s.Revisiones is not null && _tercero is null;
    public string TextoRevisiones => _porAvisar > 0 ? $"Revisiones IPC/IRAV ({_porAvisar})" : "Revisiones IPC/IRAV";
    private bool PuedeRevisar => _puedeEditar && _s.Revisiones is not null && Ambito.Any(f => f.Datos.IndiceRevision is not null);

    /// <summary>Aplazar o modificar desde las programadas: actúa sobre la revisión vigente de cada una (la crea si toca y aún no está preparada).</summary>
    private async Task RevisionAsync(Func<AccionesRevisiones, IReadOnlyList<int>, IReadOnlyList<RevisionRenta>, Task<bool>> accion)
    {
        if (_s.Revisiones is null) return;
        try
        {
            var (ids, incidencias) = await _s.Revisiones.VigentesAsync(Ambito.Select(f => f.Id).ToList(), _s.Actor);
            if (incidencias.Count > 0)
                _modulo.Dialogos.Preguntar(ids.Count == 0 ? "No hay ninguna revisión que cambiar" : "Algunas programadas no tienen revisión", "Revisa lo siguiente:", incidencias,
                    new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
            if (ids.Count == 0) return;
            var filas = (await _s.Revisiones.ListarAsync(_s.Trabajo.IdSociedad)).Where(f => ids.Contains(f.IdRevisionRenta)).Select(f => f.Revision).ToList();
            if (await accion(new AccionesRevisiones(_modulo), ids, filas)) _modulo.RevisionesCambiadas();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido cambiar la revisión", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Revisiones.AccionFallida",
                "Ha fallado la acción sobre la revisión IPC/IRAV.", "Ha fallado algo inesperado al guardar.", "Abre Facturación › Revisiones IPC/IRAV para ver cómo ha quedado; si se repite, pulsa «Copiar» y avisa a quien te da soporte.")]);
        }
    }

    private static string Motivos(ResultadoProgramada r) => string.Join(" ", r.Incidencias.Select(i => i.Mensaje));

    /// <summary>Pausa o reanuda las seleccionadas a las que aplique; las que no se pueden, se explican.</summary>
    private async Task CambiarActivasAsync(bool activa)
    {
        var filas = activa ? AReanudar : APausar;
        var hechas = new List<string>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _s.Programadas.CambiarActivaAsync(f.Id, activa, f.Datos.Version, _s.Actor);
            if (r.Guardada) hechas.Add(f.Codigo);
            else problemas.Add($"{f.Codigo}: {Motivos(r)}");
        }
        await CargarAsync();
        var verbo = activa ? (hechas.Count == 1 ? "reanudada" : "reanudadas") : (hechas.Count == 1 ? "pausada" : "pausadas");
        Informar(hechas.Count == 1 ? $"{hechas[0]} {verbo}." : $"{hechas.Count} programadas {verbo}.", activa ? "No se ha reanudado" : "No se ha pausado", hechas, problemas);
    }

    private async Task DuplicarAsync()
    {
        var filas = Ambito.ToList();
        var creadas = new List<FacturaProgramada>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _s.Programadas.DuplicarAsync(f.Id, _s.Actor);
            if (r.Guardada) creadas.Add(r.Programada!);
            else problemas.Add($"{f.Codigo}: {Motivos(r)}");
        }
        if (creadas.Count > 0) await CargarAsync(creadas[^1].IdFacturaProgramada);
        if (creadas.Count == 1 && problemas.Count == 0) { _modulo.AbrirProgramada(creadas[0].IdFacturaProgramada); return; }
        Informar($"{creadas.Count} programadas duplicadas, pausadas y sin facturas generadas.", "No se ha duplicado", creadas.Select(p => p.Rotulo).ToList(), problemas);
    }

    /// <summary>
    /// «Cambiar la próxima emisión…» (facturacion/programadas 2026-12-26 10:50): pide una fecha, enseña cómo quedará cada
    /// seleccionada y mueve su próxima emisión a esa fecha y las siguientes al mismo día. Las que no se pueden se explican.
    /// </summary>
    private async Task CambiarProximaAsync()
    {
        var filas = ACambiarProxima;
        if (filas.Count == 0) return;
        var propuesta = filas[0].Datos.ProximaCalculada!.Value;
        var titulo = filas.Count == 1 ? $"Cambiar la próxima emisión de {filas[0].Codigo}" : $"Cambiar la próxima emisión de {filas.Count} programadas";
        var nueva = _modulo.Dialogos.PedirProximaEmision(titulo,
            "Escribe la fecha de la próxima emisión. Las siguientes pasan a emitirse el mismo día, con la misma periodicidad. No cambia el periodo que factura cada emisión ni las facturas ya generadas.",
            propuesta, fecha => filas.Select(f => VistaPreviaProxima(f, fecha)).ToList());
        if (nueva is not DateTime d) return;
        var hechas = new List<string>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _s.Programadas.CambiarProximaEmisionAsync(f.Id, d, f.Datos.Version, _s.Actor);
            if (r.Guardada) hechas.Add(f.Codigo);
            else problemas.Add($"{f.Codigo}: {Motivos(r)}");
        }
        await CargarAsync();
        Informar(hechas.Count == 1 ? $"{hechas[0]}: próxima emisión el {Formatos.Fecha(d)}." : $"{hechas.Count} programadas con la próxima emisión el {Formatos.Fecha(d)}.",
            "No se ha cambiado la próxima emisión", hechas, problemas);
    }

    /// <summary>Línea de la vista previa: «P-0002 · Cliente: 05/01/2027 → 01/01/2027, luego 01/02/2027» o por qué no se puede.</summary>
    private static string VistaPreviaProxima(FilaProgramadaVM f, DateTime nueva)
    {
        var antes = f.Datos.ProximaCalculada is { } a ? Formatos.Fecha(a) : "—";
        if (ReglasProgramada.ProblemaProximaEmision(f.Datos, nueva, null) is { } problema) return $"⚠ {f.Codigo} · {f.Cliente}: {problema}";
        var p = f.Datos.Clonar();
        p.FijarProximaEmision(nueva);
        var siguientes = p.ProximasEmisiones(2);
        var luego = siguientes.Count > 1 ? $", luego {Formatos.Fecha(siguientes[1])}" : "";
        return $"{f.Codigo} · {f.Cliente}: {antes} → {Formatos.Fecha(nueva)}{luego}";
    }

    /// <summary>
    /// «Deshacer última facturación…» (propietario 2027-01-01 10:42): quita la última factura de cada seleccionada (la elimina o la rectifica) y la
    /// programada vuelve a tener pendiente ese vencimiento.
    /// </summary>
    private async Task DeshacerUltimaAsync()
    {
        var ids = Ambito.Where(f => f.Datos.FacturasGeneradas > 0).Select(f => f.Id).ToList();
        if (ids.Count == 0) return;
        var eliminacion = new EliminacionFacturas(_modulo);
        if (await eliminacion.DeshacerAsync(ids) is not { } resumen) return;
        await CargarAsync();
        _modulo.FacturaCambiada();
        eliminacion.Informar(resumen);
    }

    private async Task EliminarAsync()
    {
        var filas = Ambito.ToList();
        if (filas.Count == 0) return;
        var titulo = filas.Count == 1 ? $"Eliminar {filas[0].Codigo}" : $"Eliminar {filas.Count} programadas";
        if (_modulo.Dialogos.Preguntar(titulo, "Se borran las programadas y sus líneas. Solo se puede si aún no han generado ninguna factura; las que ya tengan se quedan y te lo indico para que las pauses.",
                filas.Count == 1 ? null : filas.Select(f => $"{f.Codigo} · {f.Cliente}").ToList(),
                new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true), new OpcionMensaje("Eliminar", "Borra las programadas sin facturas", Peligro: true)) != 1) return;
        var hechas = new List<string>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _s.Programadas.EliminarAsync(f.Id, f.Datos.Version);
            if (r.EsCorrecto) hechas.Add(f.Codigo);
            else problemas.Add($"{f.Codigo}: {string.Join(" ", r.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")))}");
        }
        await CargarAsync();
        Informar(hechas.Count == 1 ? $"{hechas[0]} eliminada." : $"{hechas.Count} programadas eliminadas.", "No se ha eliminado", hechas, problemas);
    }

    /// <summary>Sin problemas, un aviso; con alguno, un resumen con lo hecho y lo que necesita revisión.</summary>
    private void Informar(string aviso, string tituloFallo, IReadOnlyList<string> hechas, IReadOnlyList<string> problemas)
    {
        if (problemas.Count == 0) { _modulo.Avisar(aviso); return; }
        _modulo.Dialogos.Preguntar(hechas.Count == 0 ? tituloFallo : aviso,
            hechas.Count == 0 ? "Revisa lo siguiente:" : $"Hechas: {string.Join(", ", hechas)}. Las demás necesitan revisión:", problemas,
            new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
    }

    /// <summary>
    /// Emite sin paso intermedio (facturacion/programadas 2026-12-03 19:35). «Generar las seleccionadas» emite de cada
    /// programada lo vencido hasta hoy o, si no tiene nada vencido, su próximo vencimiento, y avisa antes si alguno vence a
    /// más de 15 días de hoy; «Generar vencidas» emite lo vencido hasta hoy de todas las activas. Al final resume el lote.
    /// </summary>
    private async Task GenerarAsync(IReadOnlyList<int> ids, bool seleccionadas)
    {
        try
        {
            if (ids.Count == 0)
            {
                Error("No hay nada que generar", [seleccionadas
                    ? "Ninguna de las programadas seleccionadas está activa con vencimientos pendientes. Reanuda las pausadas o elige otras."
                    : "Ninguna programada activa tiene vencimientos hasta hoy. Para adelantar una, selecciónala y usa «Generar las seleccionadas» en su menú contextual."]);
                return;
            }
            if (seleccionadas)
            {
                var lejanas = await _s.Programadas.VencimientosLejanosAsync(ids);
                if (lejanas.Count > 0)
                {
                    var detalle = lejanas.Select(x => $"{x.Programada.Rotulo} · {x.Cliente} · " +
                        (x.Vencimientos.Count == 1 ? $"vence el {Formatos.Fecha(x.Vencimientos[0])}" : $"vencimientos del {string.Join(", ", x.Vencimientos.Select(d => Formatos.Fecha(d)))}")).ToList();
                    var confirmacion = _modulo.Dialogos.Preguntar("Hay vencimientos a más de 15 días",
                        $"{Formatos.Plural(lejanas.Count, "programada seleccionada tiene", "programadas seleccionadas tienen")} el vencimiento a más de {ServicioProgramadas.DiasAvisoVencimientoLejano} días de hoy. " +
                        "Si las emites ahora, sus facturas salen con la fecha que toca hoy y el periodo de ese vencimiento.", detalle,
                        new OpcionMensaje("Cancelar", "No emite nada; puedes quitar esas programadas de la selección", Cancelar: true),
                        new OpcionMensaje("Emitir igualmente", "Emite todas las seleccionadas, también las que vencen más adelante", Principal: true));
                    if (confirmacion != 1) return;
                }
            }
            // Aviso de espera con el contador de programadas y el paso (usabilidad/splash-screen, fase 2); el envío por correo que sigue
            // va en el mismo aviso. Se cierra antes del resumen del lote.
            ResultadoLote lote;
            using (var proceso = ProConta.UI.Base.Espera.VigilanteEsperas.Proceso("Generando facturas programadas", ids.Count, "Programada", "Generar facturas programadas"))
            {
                void Avance(int n, string rotulo, string paso) { proceso.Elemento(n, rotulo); proceso.Paso(paso); }
                var r = seleccionadas
                    ? await _s.Programadas.GenerarSeleccionadasAsync(_s.Trabajo, ids, _s.Actor, Avance)
                    : await _s.Programadas.GenerarAsync(_s.Trabajo, DateTime.Today, ids, _s.Actor, Avance);
                if (!r.EsCorrecto) { proceso.Dispose(); Error("No se ha generado el lote", r.Errores.Select(x => x.Mensaje + (x.AccionCorrectora is { } a ? " " + a : "")).ToList()); return; }
                lote = r.Valor;
                proceso.Paso("Actualizando la lista");
                await CargarAsync();
                _modulo.FacturaCambiada();
                // Las validadas de programadas con «Enviar por email» salen en un lote de correo, con su resumen al final.
                var aEnviar = lote.Facturas.Where(f => f.Validada && f.EnviarPorEmail).Select(f => (f.IdFactura, f.Rotulo)).ToList();
                if (aEnviar.Count > 0 && _modulo.Correo is not null) await _modulo.EnviarPorCorreoAsync(aEnviar, $"Facturas programadas · lote {lote.IdLote}");
            }
            var creadas = lote.Facturas.Select(f => $"{f.Programada} · {Formatos.Fecha(f.Vencimiento)} → {(f.Validada ? f.Rotulo : f.PendienteAeat ? f.Rotulo + " (pendiente de la AEAT)" : f.Rotulo + " (borrador)")}").ToList();
            var titulo = lote.Facturas.Count == 0 ? "No se ha creado ninguna factura" : $"Lote {lote.IdLote}: {Formatos.Plural(lote.Facturas.Count, "factura creada", "facturas creadas")}";
            if (lote.Facturas.Count == 0)
            {
                _modulo.Dialogos.Preguntar(titulo, "Ninguna programada ha generado su factura. Revisa lo siguiente:", lote.Incidencias.Select(i => "⚠ " + i).ToList(),
                    new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
                return;
            }
            // El resumen del lote lleva a sus facturas (facturacion/pantallas 2026-11-15): Facturas se abre con solo esas.
            var pendientes = lote.Facturas.Count(f => f.PendienteAeat);
            var borradores = lote.Facturas.Count(f => !f.Validada && !f.PendienteAeat);
            var textoPendientes = pendientes == 0 ? "" : $" {Formatos.Plural(pendientes, "ha quedado numerada y pendiente de la AEAT", "han quedado numeradas y pendientes de la AEAT")}: no se envían por correo hasta que la AEAT las acepte; reinténtalo con «Enviar pendientes a VeriFactu» en Facturas.";
            var explicacion = (borradores == 0 && pendientes == 0 ? "Todas han quedado validadas y contabilizadas."
                                  : borradores == 0 ? textoPendientes.Trim()
                                  : borradores == lote.Facturas.Count ? "Han quedado como borradores: revísalas y valídalas desde Facturas."
                                  : $"{Formatos.Plural(borradores, "ha quedado como borrador", "han quedado como borradores")}: revísalas y valídalas desde Facturas." + textoPendientes) +
                              (lote.SinIncidencias ? "" : " Las demás programadas necesitan revisión; lo creado ya está guardado.");
            var opcion = _modulo.Dialogos.Preguntar(titulo, explicacion, [.. creadas, .. lote.Incidencias.Select(i => "⚠ " + i)],
                new OpcionMensaje("Cerrar", "Cierra el resumen y se queda en Facturas programadas", Cancelar: true),
                new OpcionMensaje("Ver las facturas del lote", "Abre Facturas con solo las facturas de este lote, para revisarlas, validarlas o enviarlas", Principal: true));
            if (opcion == 1) _modulo.VerFacturasCreadas($"Lote {lote.IdLote} de programadas: {Formatos.Plural(lote.Facturas.Count, "factura", "facturas")}", lote.Facturas.Select(f => f.IdFactura).ToHashSet());
        }
        catch (Exception ex)
        {
            // Un fallo inesperado no se pierde en silencio: se explica y se puede repetir.
            _modulo.Dialogos.MostrarErrores("No se ha podido generar", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Programadas.GeneracionFallida", "Ha fallado la generación de programadas.",
                "Ha fallado algo inesperado a mitad del lote; lo que ya se hubiera creado está guardado.",
                "Actualiza el listado de Facturas programadas y vuelve a generar las que falten; si se repite, pulsa «Copiar» y avisa a quien te da soporte.")]);
        }
    }

    private void Error(string titulo, IReadOnlyList<string> detalles) =>
        _modulo.Dialogos.Preguntar(titulo, detalles.Count == 1 ? detalles[0] : "Revisa lo siguiente:", detalles.Count == 1 ? null : detalles,
            new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
}

/// <summary>Una próxima emisión de una programada en pantalla: su fecha y el periodo que factura («sin periodo» si no lleva).</summary>
public sealed record VencimientoDetalle(VencimientoProgramada Vencimiento)
{
    public string Emision => Formatos.Fecha(Vencimiento.Emision);
    public string Periodo => ReglasProgramada.TextoPeriodo(Vencimiento.Desde, Vencimiento.Hasta) is { Length: > 0 } t ? t : "sin periodo";
}
