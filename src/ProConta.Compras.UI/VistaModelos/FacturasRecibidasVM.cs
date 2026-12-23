using System.IO;
using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Compras.Facturas;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>Una fila del filtro de la lista (botón «Filtro»): los tipos de factura se suman entre sí; el resto se exige a la vez.</summary>
public sealed class CriterioFiltroVM(string texto, string clave, bool esOperacion, Action cambio) : ModeloVista
{
    private bool _marcado;
    public string Texto { get; } = texto;
    public string Clave { get; } = clave;
    public bool EsOperacion { get; } = esOperacion;
    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) cambio(); } }
    internal void Quitar() { _marcado = false; Avisar(nameof(Marcado)); }

    private bool _visible = true;
    /// <summary>Si se ofrece en la pestaña actual («Contabilizadas hoy» solo en Contabilizadas); oculto, no filtra.</summary>
    public bool Visible
    {
        get => _visible;
        internal set
        {
            if (!Fijar(ref _visible, value) || value || !_marcado) return;
            Quitar();
            cambio();
        }
    }
}

/// <summary>
/// Facturas recibidas (compras/pantallas, prototipo versión 26): lista con pestañas Pendientes y Contabilizadas, filtros
/// rápidos, búsqueda (con «f+» para el fichero) y filtro por tipo de operación, retención, suplidos, inversión del sujeto
/// pasivo y rectificativas; ficha central editable y visor del PDF. Todas las acciones están en el menú contextual. Al
/// cambiar de factura se guardan sus cambios sin preguntar.
/// En modo «Probar» (pestaña Reconocimiento de facturas) la misma pantalla vuelve a reconocer el PDF y compara cada campo
/// con lo grabado, sin escribir nada.
/// </summary>
public sealed class FacturasRecibidasVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloCompras _modulo;
    private readonly ServiciosCompras _s;
    private List<FilaCompraVM> _todas = [];
    private IReadOnlyList<FilaFacturaCompra> _datos = [];
    private IReadOnlyList<ProveedorFicha> _proveedores = [];
    private IReadOnlyList<OpcionFicha<string>> _cuentasGasto = [];
    private IReadOnlyList<CentroCoste> _centros = [];
    private IReadOnlyList<decimal> _tiposIva = [];
    private IReadOnlyList<(byte Id, string Descripcion)> _formasPago = [];
    private IReadOnlyList<TipoRetencionCompra> _tiposRetencion = [];
    private IReadOnlyDictionary<string, IReadOnlyList<ActivoDeCuenta>> _activosCuentas = new Dictionary<string, IReadOnlyList<ActivoDeCuenta>>();
    private IReadOnlyList<FilaCompraVM> _seleccion = [];
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "", _texto = "", _ocupado = "";
    private string _pestanaLista;
    private OpcionCompra _rapido;
    private FilaCompraVM? _activa;
    private FichaCompraVM? _ficha;
    private IReadOnlyList<ComparacionCampo> _comparacion = [];
    private int? _relacionadasDe;
    /// <summary>Con <see cref="_relacionadasDe"/>, la lista muestra sus posibles duplicadas en lugar de la original y sus rectificativas.</summary>
    private bool _soloDuplicadas;
    /// <summary>Facturas de los otros ejercicios de la empresa, para las posibles duplicadas (compras/factura-compra 2026-12-12).</summary>
    private IReadOnlyList<FacturaParaDuplicados> _otrosEjercicios = [];
    /// <summary>Actividad de IVA de cada centro de coste: cambiar de centro sin cambiar de actividad no es fiscal (compras/pantallas 2026-12-12).</summary>
    private IReadOnlyDictionary<int, string>? _actividades;
    /// <summary>Nombre de la subcuenta de gasto y «código · nombre» del centro, para las columnas de la lista (compras/pantallas 2026-12-12 13:26).</summary>
    private string? NombreCuenta(string codigo) =>
        _cuentasGasto.FirstOrDefault(o => o.Valor == codigo) is { } o && o.Texto.IndexOf(" · ", StringComparison.Ordinal) is var i and >= 0 ? o.Texto[(i + 3)..] : null;
    private string? TextoCentro(int id) => _centros.FirstOrDefault(c => c.IdCentroCoste == id) is { } c ? $"{c.Codigo} · {c.Nombre}" : null;
    private string? ActividadDe(int idCentro) => _actividades is { } a && a.TryGetValue(idCentro, out var c) ? c : null;
    private bool _puedeEditar;
    private string? _errorFicha;
    private int _cargaFicha;
    private bool _prueba;

    internal FacturasRecibidasVM(ModuloCompras modulo, bool prueba)
    {
        _modulo = modulo;
        _s = modulo.Servicios;
        _prueba = prueba;
        _pestanaLista = prueba ? "todas" : "pendientes";
        Filtros =
        [
            // Un filtro por tipo de factura (compras/factura-compra/tipo-de-operacion 2026-12-09); se suman entre sí.
            .. TiposFacturaCompra.Todos.Select(t => new CriterioFiltroVM(TiposFacturaCompra.Texto(t), ClaveTipo(t), true, Filtrar)),
            new("Marcadas como activo", "act", false, Filtrar),
            new("Con retención", "ret", false, Filtrar), new("Con suplidos", "sup", false, Filtrar), new("Con inversión del sujeto pasivo", "isp", false, Filtrar),
            new("Rectificativas y abonos", "rect", false, Filtrar), new("Recibidas por email", "email", false, Filtrar),
            new("Contabilizadas hoy", "hoy", false, Filtrar) { Visible = false }
        ];
        _rapido = OpcionesRapidas[0];

        BuscarPdfNuevosCommand = new ComandoDelegado(() => _ = BuscarPdfNuevosAsync(), () => !Prueba && _puedeEditar && !Ocupado);
        BuscarEnCorreoCommand = new ComandoDelegado(() => _modulo.AbrirFacturasCorreo(), () => !Prueba && _modulo.HayFacturasCorreo);
        ExportarCommand = new ComandoDelegado(() => _ = ExportarAsync(), () => PuedeExportar);
        GuardarYExportarCommand = new ComandoDelegado(() => _ = GuardarYExportarAsync(), () => PuedeContabilizar && _ficha is { Editable: true, TieneCambios: true } && !FichaExportada && !Ocupado);
        GuardarYReexportarCommand = new ComandoDelegado(() => _ = ExportarFichaAsync(guardarCambios: true), () => PuedeContabilizar && _ficha is { Editable: true, TieneCambios: true } && FichaExportada && !Ocupado);
        DeshacerExportacionCommand = new ComandoDelegado(() => _ = DeshacerExportacionAsync(), () => PuedeContabilizar && FichaExportada && _ficha is { TieneCambios: false } && _seleccion.Count <= 1 && !Ocupado);
        ReconocerCommand = new ComandoDelegado(() => _ = (_seleccion.Count > 1 && !Prueba ? ReconocerVariasAsync() : ReconocerDeNuevoAsync()),
            () => !Ocupado && (_seleccion.Count > 1 && !Prueba && _puedeEditar
                ? _seleccion.Any(f => !f.Datos.Contabilizada && f.PdfExiste)
                : _activa is { PdfExiste: true } && (Prueba || _ficha is { Editable: true })));
        CompararTodasCommand = new ComandoDelegado(() => _ = CompararTodasAsync(), () => Prueba && Filas.Count > 0 && !Ocupado);
        // Guardar sin cambios también vale: confirma lo leído y enseña las plantillas del proveedor (compras/reconocimiento 2026-11-05 18:42).
        GuardarCommand = new ComandoDelegado(() => _ = GuardarOEnsenarAsync(), () => (_ficha is { Editable: true } || PuedeEnsenar) && !Ocupado);
        DescartarCommand = new ComandoDelegado(() => { Descartar(); }, () => _ficha is { TieneCambios: true });
        AbrirPdfCommand = new ComandoDelegado(() => { if (_activa is { PdfExiste: true } a) _modulo.Dialogos.Abrir(a.Datos.RutaPdf); }, () => _activa is { PdfExiste: true });
        CopiarRutaCommand = new ComandoDelegado(CopiarRuta, () => _activa is not null && _activa.Datos.RutaPdf.Length > 0);
        SepararCommand = new ComandoDelegado(() => _ = SepararAsync(), () => !Prueba && _puedeEditar && _activa is { PdfExiste: true } && !_activa.Datos.Contabilizada && !Ocupado);
        AbrirCarpetaCommand = new ComandoDelegado(() => { if (_activa is { } a && Path.GetDirectoryName(a.Datos.RutaPdf) is { } d) _modulo.Dialogos.Abrir(d); }, () => _activa is not null);
        CambiarCarpetaCommand = new ComandoDelegado(() => _ = CambiarCarpetaAsync(),
            () => !Prueba && _puedeEditar && !Ocupado && (_seleccion.Count > 1 ? _seleccion.Any(f => f.PdfExiste) : _activa is { PdfExiste: true }));
        RenombrarCarpetaCommand = new ComandoDelegado(() => _ = RenombrarCarpetaAsync(), () => !Prueba && _puedeEditar && !Ocupado && _seleccion.Count <= 1 && _activa is { PdfExiste: true });
        VerRelacionadasCommand = new ComandoDelegado(VerRelacionadas, () => _activa is not null && (_activa.Datos.IdRegistroFacturaRectificada is not null || _datos.Any(d => d.IdRegistroFacturaRectificada == _activa.IdRegistro)));
        VerDuplicadasCommand = new ComandoDelegado(VerDuplicadas, () => _activa is not null && _activa.Duplicadas.Any(d => _datos.Any(x => x.IdRegistro == d.Otra.IdRegistro)));
        AnularDuplicadaCommand = new ComandoDelegado(() => _ = AnularDuplicadaAsync(), () => PuedeResolverDuplicada && (!_activa!.Datos.Contabilizada || PuedeContabilizar));
        SuprimirAvisoDuplicadaCommand = new ComandoDelegado(() => _ = SuprimirAvisoDuplicadaAsync(), () => PuedeResolverDuplicada);
        VerDuplicadaOtroEjercicioCommand = new ComandoDelegado(() => _ = VerDuplicadaOtroEjercicioAsync(), () => DeOtroEjercicio(_activa).Count > 0);
        QuitarRelacionadasCommand = new ComandoDelegado(() => { _relacionadasDe = null; Avisar(nameof(TextoRelacionadas), nameof(HayRelacionadas)); Filtrar(); }, () => _relacionadasDe is not null);
        AbrirProveedorCommand = new ComandoDelegado(() => { if (_ficha?.IdTerceroProveedor is int t) _modulo.AbrirFichaTercero(t); }, () => _ficha?.IdTerceroProveedor is not null);
        AnadirTipoCommand = new ComandoDelegado(() => _ficha?.AnadirTipo(), () => _ficha is { Editable: true });
        QuitarTipoCommand = new ComandoDelegado(p => { if (p is DesgloseVM d) _ficha?.QuitarTipo(d); }, _ => _ficha is { Editable: true, Desgloses.Count: > 1 });
        RefrescarCommand = new ComandoDelegado(() => _ = RefrescarAsync());
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => !Prueba && _puedeEditar && !Ocupado && (_seleccion.Count > 0 || _activa is not null));
        LimpiarFiltrosCommand = new ComandoDelegado(LimpiarFiltros, () => HayFiltros);
        VerPendientesCommand = new ComandoDelegado(() => PestanaLista = "pendientes");
        VerContabilizadasCommand = new ComandoDelegado(() => PestanaLista = "contabilizadas");
        VerTodasCommand = new ComandoDelegado(() => PestanaLista = "todas");
    }

    /// <summary>
    /// Modo prueba (casilla del menú contextual): al elegir una factura se reconoce de nuevo su PDF y se compara con lo
    /// grabado, sin guardar nada. Al entrar se guardan antes los cambios de la ficha.
    /// </summary>
    public bool Prueba
    {
        get => _prueba;
        set { if (value != _prueba) _ = CambiarModoAsync(value); }
    }

    private async Task CambiarModoAsync(bool prueba)
    {
        if (TieneCambios && !await GuardarFichaAsync())
        {
            Avisar(nameof(Prueba));
            return;
        }
        _prueba = prueba;
        _pestanaLista = prueba ? "todas" : "pendientes";
        _rapido = OpcionesRapidas[0];
        Avisar(nameof(Prueba), nameof(Ayuda), nameof(OpcionesRapidas), nameof(FiltroRapido), nameof(EnPendientes), nameof(EnContabilizadas), nameof(EnTodas));
        Filtrar();
        if (_activa is not null) await AbrirFichaAsync(_activa, guardarAntes: false);
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- pestaña del contenedor ----------

    public string Titulo => "Facturas de compra";
    public string Ayuda => Prueba
        ? $"Modo prueba: vuelve a reconocer los PDF de compras de {_s.RazonSocial} y compara con lo grabado, sin guardar nada"
        : $"Facturas de compra de {_s.RazonSocial} en {_s.Trabajo.Ejercicio}: revisión de lo reconocido en los PDF";
    public string Icono => "scan";
    public bool TieneCambios => _ficha?.TieneCambios == true;
    public bool GuardadoFallido => _errorFicha is not null;
    public object Vista => _vista ??= new Vistas.VistaFacturasRecibidas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => TieneCambios ? [$"Datos de {_ficha!.Factura.Rotulo}"] : [];
    public async Task<bool> GuardarAsync() => !TieneCambios || !AvisarVentanaAbierta() && await GuardarFichaAsync();

    public void Descartar()
    {
        if (_activa is not null) _ = AbrirFichaAsync(_activa, guardarAntes: false);
    }

    public void AlCerrar()
    {
        _ventanaAbierta?.Cerrar();
        _modulo.Cerrada(this);
    }

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set { if (Fijar(ref _estado, value)) Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado)); } }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? "Aún no hay facturas de compra en este ejercicio" : "Ninguna factura cumple los filtros",
        EstadoVista.Error => "No he podido leer las facturas de compra",
        EstadoVista.Cargando => "Leyendo facturas de compra…",
        _ => ""
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 && !Prueba => "Buscar PDF nuevos",
        EstadoVista.Vacio => "Quitar filtros",
        EstadoVista.Error => "Reintentar",
        _ => null
    };
    public ICommand? ComandoEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 && !Prueba => BuscarPdfNuevosCommand,
        EstadoVista.Vacio => LimpiarFiltrosCommand,
        EstadoVista.Error => RefrescarCommand,
        _ => null
    };

    /// <summary>Trabajo en curso (buscar PDF, reconocer, comparar): se ve en la cabecera y bloquea las demás acciones largas.</summary>
    public string TextoOcupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) { Avisar(nameof(Ocupado)); CommandManager.InvalidateRequerySuggested(); } } }
    public bool Ocupado => _ocupado.Length > 0;

    public string? ErrorFicha { get => _errorFicha; private set => Fijar(ref _errorFicha, value); }

    // ---------- carga ----------

    /// <summary>Al abrir: lee las facturas, los proveedores y los catálogos y, fuera del modo prueba, busca los PDF nuevos.</summary>
    internal async Task IniciarAsync()
    {
        _puedeEditar = await _s.PuedeEditar();
        try
        {
            _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
            _cuentasGasto = (await _s.Cuentas.ListarAsync(_s.Trabajo))
                .Where(c => c.EstaActiva && !c.EstaBloqueada && c.Codigo.Length >= 7 && FacturaCompra.EsCuentaGastoPermitida(c.Codigo))
                .OrderBy(c => c.Codigo, StringComparer.Ordinal)
                .Select(c => new OpcionFicha<string>($"{c.Codigo} · {c.Nombre}", c.Codigo)).ToList();
            _centros = await _s.CentrosCoste.ListarAsync(_s.Trabajo.IdSociedad);
            if (_s.TiposIva is { } tipos) _tiposIva = await tipos();
            if (_s.FormasPago is { } formas) _formasPago = await formas();
            if (_s.TiposRetencion is { } retenciones) _tiposRetencion = await retenciones();
            // Sin las tablas de activos (o si falla la lectura), la ficha funciona igual sin proponer el centro del activo.
            try { _activosCuentas = await _s.Facturas.ActivosDeCuentasAsync(_s.Trabajo); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _activosCuentas = new Dictionary<string, IReadOnlyList<ActivoDeCuenta>>(); }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _modulo.Avisar(ErrorDeExcepcion.Texto(ex, "No he podido leer los proveedores o las cuentas: la ficha no podrá proponerlos.", CausaBd, ReintentarSinCopiar));
        }
        // Carpeta de compras del ejercicio, para enseñar en el visor la ruta del PDF relativa a ella (compras/pantallas 2026-12-11).
        try { if (await _s.Facturas.CarpetaComprasAsync(_s.Trabajo) is { EsCorrecto: true } carpeta) _carpetaCompras = carpeta.Valor; }
        catch (Exception ex) when (ex is not OperationCanceledException) { _carpetaCompras = null; }
        await CargarAsync();
        if (!Prueba && _puedeEditar) await BuscarPdfNuevosAsync(silencioso: true);
        // Aviso si hoy no cae en el trimestre contable activo (compras/pantallas 2026-11-06 10:48).
        if (!Prueba && _s.ComprobarTrimestre is { } comprobar) await comprobar();
    }

    /// <summary>F5: vuelve a leer los proveedores (su forma de pago por defecto puede haber cambiado) y la lista.</summary>
    private async Task RefrescarAsync()
    {
        try { _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo); }
        catch (Exception ex) when (ex is not OperationCanceledException) { _modulo.Avisar(ErrorDeExcepcion.Texto(ex, "No he podido leer los proveedores.", CausaBd, ReintentarSinCopiar)); }
        await CargarAsync();
    }

    /// <summary>Vuelve a leer la lista, conservando la factura activa (sus cambios se guardan antes).</summary>
    internal async Task CargarAsync(int? idActiva = null, int? posicionSiFalta = null)
    {
        if (TieneCambios && !await GuardarFichaAsync()) return;
        var id = idActiva ?? _activa?.IdRegistro;
        Estado = EstadoVista.Cargando;
        try
        {
            _datos = await _s.Facturas.ListarAsync(_s.Trabajo);
            _todas = await Task.Run(() => _datos.Select(d => new FilaCompraVM(d) { NombreCuenta = NombreCuenta, TextoCentro = TextoCentro }).ToList());
            var ejercicio = _s.Trabajo.Ejercicio;
            _otrosEjercicios = (await _s.Facturas.ParaDuplicadosAsync(_s.Trabajo.IdSociedad)).Where(x => x.Ejercicio != ejercicio).ToList();
            MarcarDuplicadas();
            if (_s.Contabilizador is { } conta) _actividades = await conta.ActividadesPorCentroAsync(_s.Trabajo.IdSociedad);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MensajeEstado = ErrorDeExcepcion.Texto(ex, "No he podido leer las facturas recibidas.", CausaBd, ReintentarSinCopiar);
            Estado = EstadoVista.Error;
            return;
        }
        Avisar(nameof(TextoPendientes), nameof(TextoContabilizadas), nameof(TextoTodas));
        Filtrar(id, posicionSiFalta);
    }

    // ---------- pestañas de la lista, filtros y búsqueda ----------

    /// <summary>pendientes, contabilizadas o todas (esta solo en modo prueba).</summary>
    public string PestanaLista
    {
        get => _pestanaLista;
        set
        {
            if (!Fijar(ref _pestanaLista, value)) return;
            _rapido = OpcionesRapidas[0];
            Avisar(nameof(OpcionesRapidas), nameof(FiltroRapido), nameof(EnPendientes), nameof(EnContabilizadas), nameof(EnTodas));
            foreach (var x in Filtros.Where(x => x.Clave == "hoy")) x.Visible = EnContabilizadas;
            Filtrar();
        }
    }

    public bool EnPendientes => _pestanaLista == "pendientes";
    public bool EnContabilizadas => _pestanaLista == "contabilizadas";
    public bool EnTodas => _pestanaLista == "todas";
    // Los contadores de las pestañas cuentan lo que cumple los filtros (texto, rápido y criterios), sin la pestaña.
    // Las eliminadas no cuentan en Pendientes ni en Contabilizadas (compras/factura-compra 2026-12-23): solo se ven con «Eliminadas» en Pendientes
    // (propietario 17:26: la pestaña Todas solo está en el modo de prueba).
    public string TextoPendientes => $"Pendientes ({Formatos.Recuento(_todas.Count(f => !f.Datos.Contabilizada && !f.Datos.Duplicada && Cumple(f, conPestana: false)))})";
    public string TextoContabilizadas => $"Contabilizadas ({Formatos.Recuento(_todas.Count(f => f.Datos.Contabilizada && !f.Datos.Duplicada && Cumple(f, conPestana: false)))})";
    public string TextoTodas => $"Todas ({Formatos.Recuento(_todas.Count(f => Cumple(f, conPestana: false)))})";

    public IReadOnlyList<OpcionCompra> OpcionesRapidas => _pestanaLista switch
    {
        "contabilizadas" =>
        [
            new("Todas", "", "Todas las contabilizadas del ejercicio"), new("Sin centro de coste", "cc", "Sin cuenta de gasto o sin centro de coste"),
            // compras/factura-compra 2026-12-16: el mismo criterio de las posibles duplicadas del 2026-12-12.
            new("Posibles duplicadas", "dup", "Mismo proveedor y número (de este ejercicio o de otro), o misma fecha y total con otro número")
        ],
        "todas" =>
        [
            new("Todas", "", "Todos los PDF registrados, sin las eliminadas"), new("Pendientes", "pend", "Sin contabilizar"), new("Contabilizadas", "cont", "Contabilizadas: sirven para comparar el reconocimiento con lo grabado"),
            // compras/factura-compra 2026-12-23: el único sitio donde se ven las eliminadas.
            new("Eliminadas", "elim", "Las eliminadas: no se contabilizan ni cuentan en avisos; las que tuvieron asiento se quedan como constancia")
        ],
        _ =>
        [
            new("Todas", "", "Todas las facturas pendientes"), new("Sin rellenar", "vac", "Sin reconocer ni rellenar, o por revisar"),
            new("Listas", "com", "Con proveedor, número, fecha e importes que cuadran"), new("Sin centro de coste", "cc", "Sin cuenta de gasto o sin centro de coste"),
            new("PDF no encontrado", "fal", "El fichero ya no está en la carpeta"),
            // compras/factura-compra 2026-12-23 17:26: el sitio donde se ven las eliminadas, que no están contabilizadas.
            new("Eliminadas", "elim", "Las eliminadas: no se contabilizan ni cuentan en avisos; las que tuvieron asiento se quedan como constancia")
        ]
    };

    public OpcionCompra FiltroRapido { get => _rapido; set { if (value is not null && Fijar(ref _rapido, value)) Filtrar(); } }
    public string Busqueda { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public IReadOnlyList<CriterioFiltroVM> Filtros { get; }
    public string TextoBotonFiltro => Filtros.Count(f => f.Marcado) is var n and > 0 ? $"Filtro ({n})" : "Filtro";

    public bool HayFiltros => _texto.Length > 0 || _rapido.Clave.Length > 0 || Filtros.Any(f => f.Marcado) || _relacionadasDe is not null;

    private void LimpiarFiltros()
    {
        _texto = "";
        _rapido = OpcionesRapidas[0];
        _relacionadasDe = null;
        foreach (var f in Filtros) f.Quitar();
        Avisar(nameof(Busqueda), nameof(FiltroRapido), nameof(TextoRelacionadas), nameof(HayRelacionadas));
        Filtrar();
    }

    private bool Cumple(FilaCompraVM f) => Cumple(f, conPestana: true);

    private bool Cumple(FilaCompraVM f, bool conPestana)
    {
        var d = f.Datos;
        if (_relacionadasDe is int conDuplicadas && _soloDuplicadas)
            return d.IdRegistro == conDuplicadas || _todas.FirstOrDefault(x => x.IdRegistro == conDuplicadas)?.Duplicadas.Any(x => x.Otra.IdRegistro == d.IdRegistro) == true;
        if (_relacionadasDe is int rel)
        {
            var origen = _datos.FirstOrDefault(x => x.IdRegistro == rel);
            return d.IdRegistro == rel || d.IdRegistroFacturaRectificada == rel || origen?.IdRegistroFacturaRectificada == d.IdRegistro;
        }
        // Las eliminadas solo salen con «Eliminadas», en Pendientes (y en Todas, en el modo de prueba) (compras/factura-compra 2026-12-23 17:26).
        if (d.Duplicada != (_rapido.Clave == "elim")) return false;
        if (conPestana && _pestanaLista == "pendientes" && d.Contabilizada) return false;
        if (conPestana && _pestanaLista == "contabilizadas" && !d.Contabilizada) return false;
        if (!f.Contiene(_texto)) return false;
        var ok = _rapido.Clave switch
        {
            "vac" => f.Estado is "Sin rellenar" or "Por revisar",
            "com" => f.Estado == "Lista",
            "cc" => string.IsNullOrEmpty(d.CuentaGasto) || d.CuentaGasto == "6000000" || (_centros.Count > 0 && d.IdCentroCoste is null),
            "fal" => !f.PdfExiste,
            "pend" => !d.Contabilizada,
            "cont" => d.Contabilizada,
            "dup" => f.EsPosibleDuplicada,
            _ => true
        };
        if (!ok) return false;
        var ops = Filtros.Where(x => x.EsOperacion && x.Marcado).Select(x => x.Clave).ToList();
        if (ops.Count > 0 && !ops.Contains(ClaveTipo(d.TipoFactura))) return false;
        foreach (var x in Filtros.Where(x => !x.EsOperacion && x.Marcado && x.Visible))
        {
            var cumple = x.Clave switch
            {
                "ret" => d.TieneRetencion,
                "sup" => (d.Suplido ?? 0m) != 0m,
                "isp" => d.InversionSujetoPasivo,
                "act" => d.EsActivo,
                "rect" => d.EsRectificativa || _datos.Any(o => o.IdRegistroFacturaRectificada == d.IdRegistro),
                "email" => d.OrigenDocumento == OrigenesDocumento.Email,
                // Exportadas hoy desde ProContaVF (compras/pantallas 2026-11-07): las del ERP no tienen hora de exportación.
                "hoy" => d.Contabilizada && d.FechaHoraExportacion?.Date == DateTime.Today,
                _ => true
            };
            if (!cumple) return false;
        }
        return true;
    }

    private static string ClaveTipo(TipoFacturaCompra t) => "t" + ((byte)t).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void Filtrar() => Filtrar(null);

    /// <summary>
    /// Rellena la lista y elige la activa: la de <paramref name="id"/>; si ya no está en la pestaña (se acaba de exportar o
    /// de deshacer), la que ha ocupado su sitio, <paramref name="posicionSiFalta"/>; y si no, la primera.
    /// </summary>
    private void Filtrar(int? id, int? posicionSiFalta = null)
    {
        id ??= _activa?.IdRegistro;
        Filas.Clear();
        foreach (var f in _todas.Where(Cumple).OrderBy(f => f.Carpeta, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Fichero, StringComparer.CurrentCultureIgnoreCase))
            Filas.Add(f);
        var nueva = Filas.FirstOrDefault(f => f.IdRegistro == id)
            ?? (posicionSiFalta is int p && Filas.Count > 0 ? Filas[Math.Clamp(p, 0, Filas.Count - 1)] : Filas.FirstOrDefault());
        if (!ReferenceEquals(nueva, _activa)) Activa = nueva;
        Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0
            ? Prueba ? "Sal del modo prueba (clic derecho) y registra antes alguna factura." : "Pon los PDF en la carpeta de compras del ejercicio y pulsa «Buscar PDF nuevos» (clic derecho)."
            : "Cambia o quita los filtros para ver más facturas.";
        Avisar(nameof(HayFiltros), nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado), nameof(TextoBotonFiltro),
            nameof(TextoPendientes), nameof(TextoContabilizadas), nameof(TextoTodas));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Deja a la vista una factura concreta (la abren otras pantallas, como la búsqueda por importe de Norma 43): quita los filtros, pasa a
    /// su pestaña y la activa. Si no es del ejercicio de trabajo, lo avisa.
    /// </summary>
    internal void Mostrar(int idRegistro)
    {
        var d = _datos.FirstOrDefault(x => x.IdRegistro == idRegistro);
        if (d is null)
        {
            _modulo.Avisar($"La factura de compra (registro {idRegistro}) no es del ejercicio de trabajo: cambia de ejercicio en la barra de estado para verla.");
            return;
        }
        LimpiarFiltros();
        if (d.Duplicada)
        {
            // Una eliminada solo se ve con «Eliminadas» en Pendientes (compras/factura-compra 2026-12-23 17:26).
            if (!EnTodas) PestanaLista = "pendientes";
            FiltroRapido = OpcionesRapidas.First(o => o.Clave == "elim");
        }
        else if (!EnTodas) PestanaLista = d.Contabilizada ? "contabilizadas" : "pendientes";
        Filtrar(idRegistro);
    }

    // ---------- relacionadas ----------

    public bool HayRelacionadas => _relacionadasDe is not null;
    public string? TextoRelacionadas => _relacionadasDe is int id && _datos.FirstOrDefault(d => d.IdRegistro == id) is { } d
        ? _soloDuplicadas ? $"Solo la factura {(d.NumeroFactura.Length > 0 ? d.NumeroFactura : d.NombreFichero)} y sus posibles duplicadas del ejercicio."
        : $"Solo la factura {(d.NumeroFactura.Length > 0 ? d.NumeroFactura : d.NombreFichero)} y sus relacionadas (la original y sus rectificativas)." : null;

    private void VerRelacionadas()
    {
        if (_activa is null) return;
        _relacionadasDe = _activa.IdRegistro;
        _soloDuplicadas = false;
        Avisar(nameof(TextoRelacionadas), nameof(HayRelacionadas));
        Filtrar(_activa.IdRegistro);
    }

    // ---------- posibles duplicadas (compras/factura-compra 2026-12-12) ----------

    /// <summary>Las facturas de la empresa de todos los ejercicios con lo grabado: las de otros ejercicios y las de la lista.</summary>
    private IReadOnlyList<FacturaParaDuplicados> ParaDuplicados() =>
        _otrosEjercicios.Concat(_datos.Select(d => FacturaParaDuplicados.De(d, _s.Trabajo.Ejercicio))).ToList();

    /// <summary>Pone a cada fila sus posibles duplicadas (la «!» y su motivo).</summary>
    private void MarcarDuplicadas()
    {
        var ejercicio = _s.Trabajo.Ejercicio;
        var mias = _datos.Select(d => FacturaParaDuplicados.De(d, ejercicio)).ToList();
        var duplicadas = ValidacionesCompra.DuplicadasDeCada(mias, _otrosEjercicios.Concat(mias).ToList());
        foreach (var fila in _todas)
        {
            var nuevas = duplicadas.TryGetValue(fila.IdRegistro, out var d) ? d : [];
            if (nuevas.Count > 0 || fila.Duplicadas.Count > 0) fila.Duplicadas = nuevas;
        }
    }

    /// <summary>«Ver posibles duplicadas»: deja en la lista la factura activa y sus posibles duplicadas del ejercicio.</summary>
    private void VerDuplicadas()
    {
        if (_activa is null) return;
        _relacionadasDe = _activa.IdRegistro;
        _soloDuplicadas = true;
        Avisar(nameof(TextoRelacionadas), nameof(HayRelacionadas));
        Filtrar(_activa.IdRegistro);
    }

    public ICommand VerDuplicadasCommand { get; }
    public ICommand AnularDuplicadaCommand { get; }
    public ICommand SuprimirAvisoDuplicadaCommand { get; }
    public ICommand VerDuplicadaOtroEjercicioCommand { get; }

    /// <summary>Las posibles duplicadas de la fila que son de otro ejercicio (no están en la lista).</summary>
    private IReadOnlyList<PosibleDuplicada> DeOtroEjercicio(FilaCompraVM? fila) =>
        fila is null ? [] : fila.Duplicadas.Where(d => d.Otra.Ejercicio != _s.Trabajo.Ejercicio).ToList();

    /// <summary>
    /// «Ver la de otro ejercicio» (compras/factura-compra 2026-12-16, propietario: no puedo ver facturas de otro ejercicio para ver si realmente está
    /// duplicada): abre cada posible duplicada de otro ejercicio (hasta tres) en una ventana de solo lectura con su PDF, sin cambiar de ejercicio.
    /// </summary>
    private async Task VerDuplicadaOtroEjercicioAsync()
    {
        var otras = DeOtroEjercicio(_activa);
        foreach (var d in otras.Take(3))
        {
            FacturaCompra? f;
            try { f = await _s.Facturas.CargarAsync(d.Otra.IdRegistro); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MostrarErrores("No he podido abrir la factura", [ErrorDeExcepcion.Explicar(ex, "Compras.VerOtroEjercicioFallo",
                    $"No he podido leer la factura del registro {d.Otra.IdRegistro} ({d.Otra.Ejercicio}).", CausaBd,
                    "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, cambia a ese ejercicio en la barra de estado y búscala por su registro.", null)]);
                return;
            }
            if (f is null)
            {
                _modulo.Avisar($"La factura del registro {d.Otra.IdRegistro} ya no existe (quizá la han eliminado). Pulsa Actualizar (F5).");
                continue;
            }
            var proveedor = f.IdProveedor is int id ? _proveedores.FirstOrDefault(p => p.IdProveedor == id)?.Nombre : null;
            _modulo.Dialogos.VerFactura(FacturaSoloLecturaVM.De(f, proveedor, d));
        }
        if (otras.Count > 3) _modulo.Avisar($"He abierto 3 de las {otras.Count} posibles duplicadas de otros ejercicios: el resto, en su ejercicio.");
    }

    /// <summary>
    /// Una sola factura, la de la ficha, con posibles duplicadas y sin cambios por guardar: se puede resolver con «Es una factura duplicada, anular
    /// asiento» o «Es correcta. Suprimir aviso» (compras/factura-compra 2026-12-16).
    /// </summary>
    private bool PuedeResolverDuplicada => !Prueba && _puedeEditar && !Ocupado && _seleccion.Count <= 1 && _activa is { EsPosibleDuplicada: true } a
        && !a.Datos.Duplicada && _ficha is { TieneCambios: false } ficha && ficha.Factura.IdRegistro == a.IdRegistro;

    /// <summary>Las posibles duplicadas de la factura, en una frase («la factura X del dd/mm/aaaa (registro N)» y las demás).</summary>
    private static string ConQuien(FilaCompraVM fila) => string.Join("; ", fila.Duplicadas.Take(3).Select(d =>
        $"la {(d.Otra.NumeroFactura.Length > 0 ? d.Otra.NumeroFactura : "factura sin número")}" +
        (d.Otra.Fecha is { } f ? $" del {Formatos.Fecha(f)}" : "") +
        (d.Otra.Ejercicio != 0 ? $" ({d.Otra.Ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture)}, registro {d.Otra.IdRegistro.ToString(System.Globalization.CultureInfo.InvariantCulture)})" : ""))) +
        (fila.Duplicadas.Count > 3 ? $" y {fila.Duplicadas.Count - 3} más" : "");

    /// <summary>
    /// «Es una factura duplicada, anular asiento» (compras/factura-compra 2026-12-16, propietario 18:39): la factura sobra. Si está contabilizada,
    /// deshace su exportación como «Deshacer exportación» (de un trimestre cerrado o del ERP, contra-asiento en el trimestre activo, también del
    /// IVA; sin complementaria, el año acaba cuadrando) y, en la misma transacción, la marca como duplicada. Sin contabilizar, solo la marca.
    /// </summary>
    private async Task AnularDuplicadaAsync()
    {
        if (_activa is not { } fila || _ficha is not { } ficha) return;
        var f = ficha.Factura;
        var nombre = f.NumeroFactura.Length > 0 ? $"La factura {f.NumeroFactura}" : "Esta factura";
        try
        {
            string queHara;
            if (f.Contabilizada)
            {
                if (_s.Contabilizador is not { } conta) return;
                var estado = await conta.EstadoAsync(f.IdRegistro);
                var cerrado = await conta.TrimestreCerradoAsync(f);
                queHara = estado.DelErp
                    ? $"Se contabilizó en el ERP{(estado.IdAsiento is int erp ? $" (asiento {erp})" : "")}: ese asiento no se toca y haré un contra-asiento en el trimestre activo, también de su IVA."
                    : cerrado
                    ? $"Su asiento {f.IdAsientoContable} es de un trimestre cerrado y no se toca: haré un contra-asiento en el trimestre activo, también de su IVA, que restará en el 303 de este trimestre."
                    : $"Borraré su asiento {f.IdAsientoContable} y su registro del libro de IVA; es del trimestre activo, así que no tiene más consecuencias fiscales.";
            }
            else queHara = "No está contabilizada, así que no hay asiento que anular.";
            var buenas = fila.Duplicadas.Select(d => d.Otra.IdRegistro).ToList();
            queHara += " Si está conciliada con un movimiento del banco, lo pasaré a la factura buena cuando sea una sola y cuadre con su importe; si no, la desenlazaré.";
            var eleccion = _modulo.Dialogos.Preguntar("Es una factura duplicada",
                $"{nombre} es la misma que {ConQuien(fila)}, que se queda como está. {queHara} " +
                "Después quedará como «Eliminada»: no se podrá exportar ni contará en las posibles duplicadas ni en el aviso de Inicio, y solo se verá en la pestaña Pendientes con el filtro «Eliminadas».",
                null,
                new OpcionMensaje("Anular como duplicada", f.Contabilizada ? "Anula el asiento y la deja como eliminada" : "La deja como eliminada", Principal: true, Peligro: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
            if (eleccion != 0) return;
            TextoOcupado = "Anulando la factura duplicada…";
            string aviso;
            if (f.Contabilizada)
            {
                var r = await _s.Contabilizador!.DeshacerAsync(f, _s.Operador ?? new ProConta.Nucleo.Auditoria.Actor("ProContaVF"), comoDuplicada: true, buenas);
                if (!r.EsCorrecto)
                {
                    MostrarErrores("No he podido anular la factura duplicada", r.Errores);
                    return;
                }
                aviso = r.Valor.Aviso + " Queda como eliminada.";
            }
            else
            {
                var r = await _s.Facturas.MarcarDuplicadaAsync(f.IdRegistro, buenas);
                if (!r.EsCorrecto)
                {
                    MostrarErrores("No he podido marcar la factura como duplicada", r.Errores);
                    return;
                }
                aviso = $"{nombre} queda como eliminada." + r.Valor;
            }
            _modulo.Avisar(aviso);
            await RecargarTrasExportarAsync(f.IdRegistro);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he podido anular la factura duplicada", [ErrorDeExcepcion.Explicar(ex, "Compras.AnularDuplicadaFallo", "No he podido anular la factura como duplicada.", CausaBd,
                "Pulsa Actualizar (F5) y mira su estado: si sigue contabilizada, vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.", f.Rotulo)]);
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    /// <summary>
    /// «Es correcta. Suprimir aviso» (compras/factura-compra 2026-12-16, propietario 18:39: que ya no aparezca en S10): la factura y sus posibles
    /// duplicadas quedan revisadas como correctas y dejan de avisarse entre ellas.
    /// </summary>
    private async Task SuprimirAvisoDuplicadaAsync()
    {
        if (_activa is not { } fila) return;
        var ids = fila.Duplicadas.Select(d => d.Otra.IdRegistro).Append(fila.IdRegistro).Distinct().ToList();
        var eleccion = _modulo.Dialogos.Preguntar("Es correcta",
            $"Daré por buenas esta factura y {ConQuien(fila)}: dejarán de avisarse como posibles duplicadas entre ellas, en la lista y en el aviso de Inicio. " +
            "Si llega otra factura que se les parezca, volverá a avisar.",
            null,
            new OpcionMensaje("Suprimir el aviso", "Las marca como revisadas", Principal: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (eleccion != 0) return;
        try
        {
            TextoOcupado = "Guardando la revisión…";
            await _s.Facturas.MarcarCorrectasAsync(ids);
            _modulo.Avisar(ids.Count == 2 ? "Las dos facturas quedan revisadas como correctas: ya no se avisan como duplicadas." : $"Las {ids.Count} facturas quedan revisadas como correctas: ya no se avisan como duplicadas entre ellas.");
            await RecargarTrasExportarAsync(fila.IdRegistro);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he podido suprimir el aviso", [ErrorDeExcepcion.Explicar(ex, "Compras.SuprimirAvisoDuplicadaFallo", "No he podido guardar que las facturas son correctas.", CausaBd,
                "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.", null)]);
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    // ---------- filas, activa y selección ----------

    public ObservableCollection<FilaCompraVM> Filas { get; } = [];

    public FilaCompraVM? Activa
    {
        get => _activa;
        set
        {
            if (ReferenceEquals(_activa, value)) return;
            var anterior = _activa;
            _activa = value;
            Avisar(nameof(Activa), nameof(RutaPdf), nameof(HayPdf), nameof(TituloVisor), nameof(RotuloVisor));
            _ = CambiarActivaAsync(anterior, value);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Al cambiar de factura, la anterior se guarda sin preguntar (si no se puede, se queda en ella y se explica).</summary>
    private async Task CambiarActivaAsync(FilaCompraVM? anterior, FilaCompraVM? nueva)
    {
        if (_ficha is { TieneCambios: true } && anterior is not null)
        {
            var titulo = _ficha.Factura.Rotulo;
            if (await GuardarFichaAsync()) _modulo.Avisar($"Cambios de {titulo} guardados.");
        }
        if (nueva is null)
        {
            Ficha = null;
            return;
        }
        await AbrirFichaAsync(nueva, guardarAntes: false);
    }

    private async Task AbrirFichaAsync(FilaCompraVM fila, bool guardarAntes)
    {
        if (guardarAntes && TieneCambios && !await GuardarFichaAsync()) return;
        var carga = ++_cargaFicha;
        ErrorFicha = null;
        Comparacion = [];
        AsientoFicha = null;
        try
        {
            var factura = await _s.Facturas.CargarAsync(fila.IdRegistro);
            if (carga != _cargaFicha) return;
            if (factura is null)
            {
                Ficha = null;
                ErrorFicha = "La factura ya no existe: otro operador la ha borrado.";
                return;
            }
            if (factura.Contabilizada) _ = CargarAsientoAsync(factura, carga);
            else if (!Prueba) _ = CargarPropuestaAsync(factura, carga);
            if (!Prueba)
            {
                // Una contabilizada (aquí o en el ERP) se puede cambiar: lo que no toca el asiento se guarda; lo demás, al re-exportar
                // (compras/pantallas 2026-11-07).
                var soloLectura = !_puedeEditar || factura.Contabilizada && _s.Contabilizador is null;
                Ficha = new FichaCompraVM(factura, _proveedores, _cuentasGasto, _centros, _datos, soloLectura: soloLectura, tiposIva: _tiposIva, formasPago: _formasPago, tiposRetencion: _tiposRetencion, activosCuentas: _activosCuentas, paraDuplicados: ParaDuplicados());
                // El número del DUA se busca en el PDF cuando la parte sin IVA de un despacho pasa al DUA (tipo-de-operacion 2026-12-09 19:59).
                if (!soloLectura) { var ruta = factura.RutaPdf; Ficha.LeerTextoPdf = () => _s.Facturas.TextoPdfAsync(ruta); }
                _ = CargarPuntosPlantillaAsync(Ficha, carga);
                return;
            }
            // Modo prueba: se reconoce de nuevo el PDF y se compara con lo grabado; nada se guarda.
            Ficha = new FichaCompraVM(factura, _proveedores, _cuentasGasto, _centros, _datos, soloLectura: true, tiposIva: _tiposIva, formasPago: _formasPago, tiposRetencion: _tiposRetencion);
            if (fila.PdfExiste) await ProbarAsync(factura, carga);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (carga == _cargaFicha) ErrorFicha = ErrorDeExcepcion.Texto(ex, "No he podido abrir la factura.", CausaBd, "Vuelve a elegirla en la lista o pulsa Actualizar (F5); si se repite, avisa a quien te da soporte.");
        }
    }

    /// <summary>Dónde leen las plantillas cada campo, para marcar en verde esas apariciones en el visor; sin bloquear la ficha.</summary>
    private async Task CargarPuntosPlantillaAsync(FichaCompraVM ficha, int carga, FacturaCompra? valores = null)
    {
        try
        {
            var puntos = await _s.Facturas.PuntosPlantillaAsync(valores ?? ficha.Factura);
            if (carga == _cargaFicha && ReferenceEquals(Ficha, ficha)) ficha.PuntosPlantilla = puntos;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin puntos, el visor marca en ámbar como antes.
        }
    }

    /// <summary>
    /// Buscador de cuentas para la cuenta de gasto (contabilidad/cuenta-contable 2026-11-06): limitado al grupo 6, con la
    /// casilla para quitar el filtro. La subcuenta del grupo 6 que se crea pasa a la lista de las fichas siguientes.
    /// </summary>
    private Task<ProConta.Contabilidad.Cuentas.CuentaContable?> BuscarCuentaGastoAsync(string texto)
    {
        var buscador = new ProConta.Contabilidad.UI.BuscadorCuentasVM(_s.Cuentas, _s.Trabajo, FacturaCompra.GruposCuentaGasto, texto, _s.CentrosCoste,
            ampliados: FacturaCompra.OtrasCuentasGasto);
        var c = _modulo.Dialogos.ElegirCuenta(buscador, "Cuenta de gasto");
        if (c is not null && FacturaCompra.EsCuentaGastoPermitida(c.Codigo) && _cuentasGasto.All(o => o.Valor != c.Codigo))
            _cuentasGasto = [.. _cuentasGasto.Append(new OpcionFicha<string>($"{c.Codigo} · {c.Nombre}", c.Codigo)).OrderBy(o => o.Valor, StringComparer.Ordinal)];
        return Task.FromResult(c);
    }

    /// <summary>
    /// Alta del proveedor del NIF de la ficha (compras/pantallas 2026-11-06 12:10 y 13:16): con la razón social confirmada
    /// por la AEAT se crea directamente; si no, se piden los datos, con «Buscar en eInforma» si el PDF tampoco la trae.
    /// Queda como acreedor (410) y la ficha lo toma; se guarda en la factura con lo demás.
    /// </summary>
    private async Task DarDeAltaProveedorAsync(FichaCompraVM ficha)
    {
        // Como al guardar: se elige proveedor (400) o acreedor (410) (compras/pantallas 2026-11-07 19:42).
        var eleccion = PreguntarComoAlta(ficha, "¿Cómo lo doy de alta?", new OpcionMensaje("Cancelar", "No da de alta el proveedor.", Cancelar: true));
        if (eleccion is 0 or 1) await AltaProveedorAsync(ficha, comoProveedor: eleccion == 0);
    }

    /// <summary>Diálogo de alta con los datos del proveedor: 0 = proveedor (400), 1 = acreedor (410), otro = la tercera opción o cerrar.</summary>
    private int PreguntarComoAlta(FichaCompraVM ficha, string pregunta, OpcionMensaje tercera)
    {
        var nombre = ficha.RazonSocialAeat ?? ficha.NombreLeido;
        var datos = new List<string> { $"NIF: {ficha.Nif}" };
        datos.Add(ficha.RazonSocialAeat is { } r ? $"Razón social (AEAT): {r}" : nombre is { } n ? $"Nombre leído en la factura: {n}" : "Sin razón social: te la pediré al darlo de alta.");
        return _modulo.Dialogos.Preguntar("El proveedor no está dado de alta", pregunta, datos,
            new OpcionMensaje("Alta como proveedor", "Proveedor (cuenta 400): te vende lo que forma parte de tu actividad: mercaderías, materias primas o lo que revendes o transformas."),
            new OpcionMensaje("Alta como acreedor", "Acreedor (cuenta 410): te presta servicios o te vende otras cosas: suministros, alquileres, asesoría, reparaciones, publicidad.", Principal: true),
            tercera);
    }

    /// <summary>
    /// «Es proveedor (400)» o «Es acreedor (410)» de la tarjeta del proveedor (compras/pantallas 2026-12-06): queda confirmado y no se
    /// vuelve a preguntar al exportar; como proveedor, su 410 pasa a una 400 igual que al responder la pregunta de la exportación.
    /// </summary>
    private async Task ConfirmarClaseAsync(FichaCompraVM ficha, bool esProveedor)
    {
        if (_s.Contabilizador is not { } conta) return;
        try
        {
            var r = await conta.ConfirmarClaseAsync(ficha.Construir(), esProveedor);
            if (!r.EsCorrecto)
            {
                MostrarErrores("No he podido confirmar el proveedor", r.Errores);
                return;
            }
            _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
            if (!ReferenceEquals(_ficha, ficha)) return;
            if (r.Valor is { } nueva && ficha.ProveedorActual is { } p) ficha.ProveedorDadoDeAlta(_proveedores, p.IdProveedor, nueva);
            else ficha.ProveedoresRecargados(_proveedores);
            _modulo.Avisar(esProveedor
                ? $"Confirmado como proveedor{(r.Valor is { } c ? $": ahora usa la cuenta {c}" : "")}. No te lo volveré a preguntar al exportar."
                : "Confirmado como acreedor (410). No te lo volveré a preguntar al exportar.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he podido confirmar el proveedor", [ErrorDeExcepcion.Explicar(ex, "Compras.ConfirmarClase", "No he podido guardar si es proveedor o acreedor.", CausaBd,
                "Vuelve a intentarlo; si se repite, responde a la pregunta al exportar la factura.", ficha.Factura.Rotulo)]);
        }
    }

    /// <summary>Nombre comercial del proveedor de la ficha (compras/pantallas 2026-11-07 20:10): se guarda en su tercero.</summary>
    private async Task EditarNombreComercialAsync(FichaCompraVM ficha)
    {
        if (_s.AltaProveedor is not { } alta || ficha.ProveedorActual is not { } p) return;
        var razon = string.IsNullOrWhiteSpace(p.RazonSocial) ? p.Nombre : p.RazonSocial;
        var guardado = _modulo.Dialogos.PedirNombreComercial(razon, p.NombreComercial, async nombre =>
        {
            var r = await alta.NombreComercialAsync(p.IdTercero, nombre);
            return r.EsCorrecto ? null : r.Error!.Mensaje + (r.Error.AccionCorrectora is { } a ? " " + a : "");
        });
        if (!guardado) return;
        _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
        ficha.ProveedoresRecargados(_proveedores);
        _modulo.Avisar("Nombre comercial guardado en la ficha del proveedor.");
    }

    /// <summary>Zona fiscal del proveedor de la ficha (terceros/tercero/zona-fiscal): se guarda en su tercero, con su historial.</summary>
    private async Task CambiarZonaProveedorAsync(FichaCompraVM ficha, Nucleo.Identificacion.ZonaFiscal zona)
    {
        if (_s.AltaProveedor is not { } alta || ficha.ProveedorActual is not { } p) return;
        try
        {
            var r = await alta.ZonaFiscalAsync(p.IdTercero, zona);
            if (!r.EsCorrecto)
            {
                MostrarErrores("No he podido cambiar la zona fiscal del proveedor", r.Errores);
                return;
            }
            _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
            if (ReferenceEquals(_ficha, ficha)) ficha.ProveedoresRecargados(_proveedores);
            if (r.Valor) _modulo.Avisar($"Zona fiscal guardada en la ficha del proveedor: {Nucleo.Identificacion.ZonasFiscales.Texto(zona)}.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (ReferenceEquals(_ficha, ficha)) ficha.ProveedoresRecargados(_proveedores);
            MostrarErrores("No he podido cambiar la zona fiscal del proveedor", [ErrorDeExcepcion.Explicar(ex, "Compras.ZonaFiscal", "No he podido guardar la zona fiscal en la ficha del proveedor.", CausaBd,
                "Vuelve a intentarlo; si se repite, cámbiala en la ficha del tercero (Terceros › Identidad).", ficha.Factura.Rotulo)]);
        }
    }

    // ---------- ¿Es activo? (activos/alta-desde-compra 2026-12-09) ----------

    private decimal? _importeMinimo;

    private async Task PonerImporteMinimoAsync(FichaCompraVM ficha)
    {
        try
        {
            _importeMinimo ??= await _s.Facturas.ImporteMinimoActivarAsync(_s.Trabajo.IdSociedad);
            ficha.ImporteMinimoActivar = _importeMinimo.Value;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sin el importe de la empresa se queda el de siempre (300 €): solo cambia la propuesta de la casilla.
        }
    }

    private static Error ErrorExportada(FichaCompraVM ficha, string accion) => new("Compras.ActivoExportada",
        $"No puedo {accion} en una factura ya exportada.", ficha.Factura.Rotulo,
        "El activo cambia la cuenta de la factura, y con ella su asiento.",
        "Pulsa «Deshacer exportación», cambia la casilla «¿Es activo?» y vuelve a exportar la factura.");

    /// <summary>
    /// Marcar «¿Es activo?» o «Asistente…»: abre el asistente de tres pasos; al terminar, el activo (nuevo o el que mejora) queda enlazado a la factura y
    /// la factura toma su subcuenta de valor, guardado al momento.
    /// </summary>
    private async Task AbrirAsistenteActivoAsync(FichaCompraVM ficha)
    {
        if (_s.Activos is not { } activos) return;
        if (ficha.Factura.Contabilizada)
        {
            MostrarErrores("No he abierto el asistente del activo", [ErrorExportada(ficha, "dar de alta un activo")]);
            ficha.NoEsActivo();
            return;
        }
        if (ficha.IdActivo is not null)
        {
            _modulo.Avisar("Esta factura ya tiene su activo: para cambiarlo, desmarca «¿Es activo?» y vuelve a marcarla.");
            return;
        }
        AsistenteActivoCompraVM asistente;
        try
        {
            var tipos = await activos.TiposAsync();
            var centros = await activos.CentrosAsync(_s.Trabajo.IdSociedad);
            var lista = await activos.ActivosParaMejoraAsync(_s.Trabajo.IdSociedad);
            var nombre = ficha.ConceptoAbreviado.Length > 0 ? ficha.ConceptoAbreviado : ficha.ConceptoFactura.Length > 0 ? ficha.ConceptoFactura : ficha.NombreProveedor;
            asistente = new AsistenteActivoCompraVM(ficha.Factura.Rotulo, tipos, centros, lista, nombre.Trim(), Texto.LeerFechaHora(ficha.Fecha), ficha.BaseCalculada,
                ficha.CentroCoste?.Valor, ficha.CodigoCuentaGasto);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he abierto el asistente del activo", [ErrorDeExcepcion.Explicar(ex, "Compras.AsistenteActivo", "No he podido leer los tipos de activo y los centros de coste.", CausaBd,
                "Vuelve a marcar la casilla; si se repite, da de alta el activo en Activos y elige su subcuenta como cuenta de la factura.", ficha.Factura.Rotulo)]);
            return;
        }
        asistente.Confirmar = async a =>
        {
            try
            {
                if (a.QueEs == Activos.Gestion.QueEsLaCompra.NoEsActivo)
                {
                    ficha.NoEsActivo();
                    await _s.Facturas.EnlazarActivoAsync(ficha.Factura.IdRegistro, false, null, ficha.Factura.CuentaGasto);
                    return null;
                }
                var r = a.QueEs == Activos.Gestion.QueEsLaCompra.Mejora
                    ? await activos.MejoraDesdeCompraAsync(_s.Trabajo, a.ActivoMejora!.IdActivo)
                    : await activos.AltaDesdeCompraAsync(_s.Trabajo, a.Datos(ficha.Factura.IdRegistro));
                if (!r.EsCorrecto) return string.Join(" ", r.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } h ? " " + h : "")));
                await _s.Facturas.EnlazarActivoAsync(ficha.Factura.IdRegistro, true, r.Valor.IdActivo, r.Valor.Cuenta);
                ficha.ActivoCreado(r.Valor.IdActivo, r.Valor.Cuenta, r.Valor.NombreCuenta);
                _modulo.Avisar(a.QueEs == Activos.Gestion.QueEsLaCompra.Mejora
                    ? $"Factura enlazada al activo {a.ActivoMejora!.Codigo}: su cuenta es ahora {r.Valor.Cuenta}."
                    : $"Activo {a.Codigo} dado de alta con su plan y sus subcuentas: la cuenta de la factura es ahora {r.Valor.Cuenta}.");
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return ErrorDeExcepcion.Texto(ex, "No he podido terminar de enlazar la factura con el activo.",
                    "La base de datos no ha podido guardar el activo, su plan o sus subcuentas.",
                    "Vuelve a pulsar el botón; si se repite, copia este aviso y pásalo a quien te da soporte.");
            }
        };
        _modulo.Dialogos.AsistenteActivo(asistente);
    }

    /// <summary>
    /// Desmarcar «¿Es activo?» con el activo ya creado: pide confirmación y deshace el activo, su plan y sus subcuentas (si no tienen apuntes ni amortizaciones);
    /// la factura vuelve a su cuenta anterior. Exportada, primero hay que deshacer la exportación.
    /// </summary>
    private async Task DesmarcarActivoAsync(FichaCompraVM ficha)
    {
        if (_s.Activos is not { } activos || ficha.IdActivo is not { } idActivo) return;
        if (ficha.Factura.Contabilizada)
        {
            MostrarErrores("No he deshecho el activo", [ErrorExportada(ficha, "deshacer el activo")]);
            return;
        }
        var eleccion = _modulo.Dialogos.Preguntar("¿Deshacer el activo?",
            "Al desmarcar «¿Es activo?» se borra el activo que se dio de alta desde esta factura, con su plan de amortización y sus subcuentas propias, " +
            "y la factura vuelve a su cuenta de gasto. Si el activo ya tiene apuntes o amortizaciones, no se borra nada.", null,
            new OpcionMensaje("Deshacer el activo", "Borra el activo, su plan y sus subcuentas sin apuntes; la factura deja de ser un activo.", Peligro: true),
            new OpcionMensaje("Dejarlo como está", "No cambia nada: la factura sigue siendo un activo.", Principal: true, Cancelar: true));
        if (eleccion != 0) return;
        try
        {
            var r = await activos.DeshacerDesdeCompraAsync(_s.Trabajo, idActivo, ficha.Factura.IdRegistro);
            if (!r.EsCorrecto)
            {
                MostrarErrores("No he deshecho el activo", r.Errores);
                return;
            }
            ficha.ActivoDeshecho();
            var cuenta = ficha.CodigoCuentaGasto;
            await _s.Facturas.EnlazarActivoAsync(ficha.Factura.IdRegistro, false, null, cuenta);
            _modulo.Avisar(r.Valor
                ? "Activo deshecho: borrado con su plan y sus subcuentas; la factura vuelve a su cuenta de gasto."
                : "La factura ya no está enlazada al activo (era una mejora: el activo sigue dado de alta).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he deshecho el activo", [ErrorDeExcepcion.Explicar(ex, "Compras.DeshacerActivo", "No he podido borrar el activo.", CausaBd,
                "Vuelve a desmarcar la casilla; si se repite, bórralo desde Activos.", ficha.Factura.Rotulo)]);
        }
    }

    private readonly Dictionary<string, string?> _razonesAeat = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool?> _viesPorNif = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _viesSinRespuesta = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Al abrir una factura con un NIF sin proveedor y sin razón social de la AEAT (importada antes o sin certificado), la
    /// consulta en segundo plano y la pone bajo el NIF (compras/pantallas 2026-11-07 19:42). Una consulta por NIF y sesión.
    /// </summary>
    private async Task ConsultarRazonAeatAsync(FichaCompraVM ficha)
    {
        if (_s.AltaProveedor is not { } servicioAlta) return;
        var nif = ficha.Nif;
        if (nif.Length == 0) return;
        // Proveedor comunitario sin verificar en el VIES: se consulta y se guarda en su ficha (una vez por sesión si no responde).
        if (ficha.ProveedorActual is { EstadoVies: null } prov && ficha.MarcaVies is not null && _viesSinRespuesta.Add(nif))
        {
            try
            {
                if (await servicioAlta.VerificarViesAsync(prov.IdProveedor, nif) is not null)
                {
                    _viesSinRespuesta.Remove(nif);
                    _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
                    if (ReferenceEquals(_ficha, ficha)) ficha.ProveedoresRecargados(_proveedores);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
            return;
        }
        if (!ficha.PuedeDarDeAltaProveedor) return;
        if (!_razonesAeat.TryGetValue(nif, out var razon))
        {
            try
            {
                // Si la razón social está en el PDF, el proveedor se da de alta como acreedor, como al importar (Ronald, 2026-11-07 20:10).
                var (aeat, creado) = await _s.Facturas.RazonSocialYAltaAsync(_s.Trabajo, nif, ficha.Factura.RutaPdf, ficha.NombreLeido);
                razon = aeat.Identificado && !string.IsNullOrWhiteSpace(aeat.RazonSocial) ? aeat.RazonSocial.Trim() : null;
                // Sin certificado o sin conexión no se guarda: se vuelve a intentar al abrir otra vez la factura.
                if (aeat.Identificado || aeat.Consultado) _razonesAeat[nif] = razon;
                if (aeat.Consultado) _viesPorNif[nif] = aeat.Vies;
                if (creado is not null)
                {
                    _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
                    if (ReferenceEquals(_ficha, ficha)) ficha.ProveedorDadoDeAlta(_proveedores, creado.IdProveedor, creado.Cuenta);
                    _modulo.Avisar($"Proveedor {creado.Nombre} dado de alta como acreedor ({creado.Cuenta}): su razón social de la AEAT está en la factura. Se guarda en la factura con los demás cambios.");
                    return;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { return; }
        }
        if (!ReferenceEquals(_ficha, ficha)) return;
        if (_viesPorNif.TryGetValue(nif, out var vies)) ficha.ViesConsultado(nif, vies);
        if (razon is not null) ficha.RazonSocialConsultada(nif, razon);
    }

    /// <summary>
    /// Alta del proveedor de la ficha como acreedor (410) o, si el operador lo ha elegido al guardar, como proveedor (400).
    /// La razón social de la AEAT que ya trae la factura se usa sin volver a consultar. Devuelve si se ha dado de alta.
    /// </summary>
    private async Task<bool> AltaProveedorAsync(FichaCompraVM ficha, bool comoProveedor)
    {
        if (_s.AltaProveedor is not { } alta || !ficha.PuedeDarDeAltaProveedor) return false;
        if (AvisarVentanaAbierta()) return false;
        var nif = ficha.Nif;
        var leido = ficha.NombreLeido;
        ProConta.Compras.Proveedores.ResultadoNifAeat aeat;
        if (ficha.RazonSocialAeat is { } yaAeat) aeat = new(true, true, yaAeat, null, _viesPorNif.GetValueOrDefault(nif));
        else
        {
            _modulo.Avisar($"Comprobando el NIF {nif}…");
            aeat = await alta.ConsultarAsync(_s.Trabajo, nif, leido);
        }
        ProConta.Compras.Proveedores.ProveedorCreado? creado = null;
        async Task<string?> Crear(ProConta.Compras.Proveedores.DatosAltaProveedor datos)
        {
            // El operador ha elegido proveedor o acreedor: queda confirmado y no se vuelve a preguntar al exportar (compras/pantallas 2026-12-06).
            var r = await alta.AltaAsync(_s.Trabajo, datos, comoProveedor, confirmada: true);
            if (!r.EsCorrecto) return string.Join(" ", r.Errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje));
            creado = r.Valor;
            return null;
        }
        // Siempre con el formulario (compras/pantallas 2026-12-06): la razón social de la AEAT o del VIES ya puesta, y el nombre comercial
        // propuesto con la subcarpeta del PDF, para poder completarlo antes de crear. El botón de eInforma, solo si falta la razón social.
        var comercial = FacturaCompra.CarpetaDe(ficha.Factura.RutaPdf);
        var propuesta = new ProConta.Compras.Proveedores.DatosAltaProveedor(nif, aeat.Identificado ? aeat.RazonSocial! : leido ?? "", comercial.Length > 0 ? comercial : null);
        var url = aeat.Identificado ? null : "https://www.google.com/search?q=" + Uri.EscapeDataString($"{nif} site:einforma.com");
        var motivo = aeat.Identificado ? "Razón social confirmada con la AEAT o el VIES; el nombre comercial propuesto es el de la carpeta del PDF." : aeat.Motivo;
        var cuentaTexto = comoProveedor ? "Se crea como proveedor, con la siguiente subcuenta libre de la 400." : "Se crea como acreedor, con la siguiente subcuenta libre de la 410.";
        if (!await EsperarVentanaAsync(_modulo.Dialogos.AbrirDatosProveedor(propuesta, motivo, url, Crear, cuentaTexto))) return false;
        if (creado is null) return false;
        if (aeat.Vies is { } enVies) await alta.GuardarViesAsync(creado.IdProveedor, enVies);
        _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
        if (ReferenceEquals(_ficha, ficha)) ficha.ProveedorDadoDeAlta(_proveedores, creado.IdProveedor, creado.Cuenta);
        _modulo.Avisar((creado.TerceroExistente ? $"{creado.Nombre} ya estaba en Terceros: ahora es proveedor" : $"Proveedor {creado.Nombre} dado de alta")
            + $" con la cuenta {creado.Cuenta}{(aeat.Identificado ? ", con la razón social de la AEAT" : "")}. Se guarda en la factura con los demás cambios.");
        return true;
    }

    private enum RespuestaAlta { Seguir, NoPorAhora, Cancelar }

    /// <summary>
    /// Al pulsar «Guardar» o «Guardar y exportar» con un NIF sin proveedor (compras/pantallas 2026-11-07): alta como
    /// proveedor (400) o como acreedor (410), o «No por ahora», que guarda sin proveedor y no deja exportar. Al cambiar de
    /// factura no se pregunta.
    /// </summary>
    private async Task<RespuestaAlta> PreguntarAltaProveedorAsync(FichaCompraVM ficha)
    {
        if (_s.AltaProveedor is null || !ficha.PuedeDarDeAltaProveedor) return RespuestaAlta.Seguir;
        var eleccion = PreguntarComoAlta(ficha, "Para exportar la factura, su proveedor tiene que estar dado de alta en la empresa. ¿Lo doy de alta ahora?",
            new OpcionMensaje("No por ahora", "Guarda la factura sin proveedor: no se podrá exportar hasta darlo de alta.", Cancelar: true));
        if (eleccion is not (0 or 1)) return eleccion == 2 ? RespuestaAlta.NoPorAhora : RespuestaAlta.Cancelar;
        return await AltaProveedorAsync(ficha, comoProveedor: eleccion == 0) ? RespuestaAlta.Seguir : RespuestaAlta.Cancelar;
    }

    /// <summary>
    /// Pide un texto clave con la cuenta, el centro y el abreviado de la ficha y lo guarda para su proveedor (compras/pantallas 2026-11-06 17:02 y
    /// 2026-12-22): sin proveedor en la ficha no se puede, porque un texto clave solo se busca en las facturas de su proveedor.
    /// </summary>
    private async Task AnadirTextoClaveAsync(FichaCompraVM ficha, string? textoInicial, string? soloCampo)
    {
        if (_s.TextosClave is not { } catalogo || AvisarVentanaAbierta()) return;
        if (ficha.ProveedorActual is not { } proveedor)
        {
            _modulo.Avisar("Un texto clave es de un proveedor y esta factura aún no tiene. Elige o da de alta el proveedor y vuelve a añadir el texto clave.");
            return;
        }
        var cuenta = ficha.CuentaGastoActual;
        var centro = ficha.CentroCosteActual;
        var abreviado = ficha.AbreviadoActual;
        // Desde el PDF o la ruta, el campo elegido tiene que tener ya su valor.
        var falta = soloCampo switch
        {
            "cuenta" when cuenta is null => "Elige primero la cuenta de gasto",
            "centro" when centro is null => "Elige primero el centro de coste",
            "abreviado" when abreviado is null => "Escribe primero el concepto abreviado",
            _ => null,
        };
        if (falta is not null)
        {
            _modulo.Avisar($"{falta} y vuelve a seleccionar el texto en el PDF o en su ruta.");
            return;
        }
        var guardado = await EsperarVentanaAsync(_modulo.Dialogos.PedirTextoClave(proveedor.Nombre, cuenta?.Texto, centro?.Texto, abreviado, async (texto, conCuenta, conCentro, conAbreviado) =>
        {
            var r = await catalogo.GuardarAsync(_s.Trabajo, null, proveedor.IdProveedor, texto, conCuenta ? cuenta?.Codigo : null, conCentro ? centro?.Id : null,
                conAbreviado ? abreviado : null);
            return r.EsCorrecto ? null : r.Error!.Mensaje + (r.Error.AccionCorrectora is { } a ? " " + a : "");
        }, textoInicial, soloCampo));
        if (guardado)
        {
            _modulo.Avisar($"Texto clave guardado para {proveedor.Nombre}: se aplicará a sus PDF que se lean a partir de ahora y al volver a reconocerlos (Ctrl+R).");
            await CargarTextosClaveAsync(ficha);
        }
    }

    // ---------- ventanas que dejan usar el visor (compras/pantallas 2026-12-23 08:15) ----------

    private VentanaFlotante? _ventanaAbierta;

    /// <summary>
    /// «Añadir texto clave» o el alta del proveedor están abiertos: flotan sobre ProContaVF y la lista y la ficha quedan bloqueadas (solo se usa
    /// el visor del PDF y su ruta), para que no se cambie de factura ni se guarde a medias.
    /// </summary>
    public bool HayVentanaAbierta => _ventanaAbierta is not null;
    public bool SinVentanaAbierta => _ventanaAbierta is null;

    /// <summary>Texto seleccionado en el visor del PDF o en su ruta: si hay una de esas ventanas abierta, se lo lleva ella. True si se lo ha llevado.</summary>
    internal bool EnviarAVentanaAbierta(string texto)
    {
        if (_ventanaAbierta is not { } v) return false;
        v.Recibir(texto);
        return true;
    }

    /// <summary>Espera a que se cierre la ventana; mientras tanto la lista y la ficha quedan bloqueadas.</summary>
    private async Task<bool> EsperarVentanaAsync(VentanaFlotante ventana)
    {
        if (ventana.Cerrada.IsCompleted) return await ventana.Cerrada;
        _ventanaAbierta = ventana;
        Avisar(nameof(HayVentanaAbierta), nameof(SinVentanaAbierta));
        try
        {
            return await ventana.Cerrada;
        }
        finally
        {
            if (ReferenceEquals(_ventanaAbierta, ventana))
            {
                _ventanaAbierta = null;
                Avisar(nameof(HayVentanaAbierta), nameof(SinVentanaAbierta));
            }
        }
    }

    /// <summary>Con una de esas ventanas abierta no se abre otra ni se guarda: se pone delante y se dice qué hacer. True si estaba abierta.</summary>
    private bool AvisarVentanaAbierta()
    {
        if (_ventanaAbierta is not { } v) return false;
        v.Recibir("");
        _modulo.Avisar("Antes termina o cancela la ventana que tienes abierta («Añadir texto clave» o el alta del proveedor): mientras está abierta, la lista y la ficha esperan.");
        return true;
    }

    /// <summary>
    /// Lee los textos clave del proveedor de la ficha y lo que asignan a su PDF, para el enlace «Textos clave (n)» y las marcas «por texto
    /// clave» (compras/pantallas 2026-12-22). En segundo plano: si falla, la ficha se queda sin ellos y no molesta.
    /// </summary>
    private async Task CargarTextosClaveAsync(FichaCompraVM ficha)
    {
        if (_s.TextosClave is null) return;
        if (ficha.ProveedorActual is not { } proveedor) { ficha.PonerTextosClave(null); return; }
        try
        {
            var textos = await _s.Facturas.TextosClaveDeFacturaAsync(_s.Trabajo, proveedor.IdProveedor, ficha.Factura.RutaPdf);
            if (ReferenceEquals(_ficha, ficha) && ficha.ProveedorActual?.IdProveedor == proveedor.IdProveedor) ficha.PonerTextosClave(textos);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (ReferenceEquals(_ficha, ficha)) ficha.PonerTextosClave(null);
        }
    }

    /// <summary>
    /// «Textos clave (n)» de la ficha (compras/pantallas 2026-12-22): la ventana con los textos clave del proveedor, para verlos, cambiarlos,
    /// eliminarlos o añadir uno. Con <paramref name="campo"/> («cuenta», «centro» o «abreviado»), abre para cambiar el texto clave que ha
    /// puesto ese campo (la marca «por texto clave»).
    /// </summary>
    private async Task VerTextosClaveAsync(FichaCompraVM ficha, string? campo)
    {
        if (_s.TextosClave is not { } catalogo || ficha.ProveedorActual is not { } proveedor) return;
        try
        {
            var centros = await catalogo.CentrosAsync(_s.Trabajo.IdSociedad);
            bool Cambiar(TextoClaveCompra t) => _modulo.Dialogos.EditarTextoClave(proveedor.Nombre, t, centros, async (texto, cuenta, centro, abreviado) =>
            {
                var r = await catalogo.GuardarAsync(_s.Trabajo, t.IdTextoClave, proveedor.IdProveedor, texto, cuenta, centro, abreviado);
                return r.EsCorrecto ? null : r.Error!.Mensaje + (r.Error.AccionCorrectora is { } a ? " " + a : "");
            });
            if (campo is not null)
            {
                if (ficha.TextoClaveDe(campo) is { } suyo && Cambiar(suyo)) _modulo.Avisar("Texto clave cambiado: vuelve a reconocer la factura (Ctrl+R) para aplicarlo.");
            }
            else
                _modulo.Dialogos.VerTextosClaveProveedor(proveedor.Nombre,
                    async () =>
                    {
                        var t = await _s.Facturas.TextosClaveDeFacturaAsync(_s.Trabajo, proveedor.IdProveedor, ficha.Factura.RutaPdf);
                        return t.Textos.Select(x => (x, t.Asignacion.Coinciden.Contains(x.IdTextoClave))).ToList();
                    },
                    Cambiar,
                    async t =>
                    {
                        var r = await catalogo.EliminarAsync(_s.Trabajo, t.IdTextoClave);
                        return r.EsCorrecto ? null : r.Error!.Mensaje + (r.Error.AccionCorrectora is { } a ? " " + a : "");
                    },
                    () => AnadirTextoClaveAsync(ficha, null, null));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _modulo.Avisar(ErrorDeExcepcion.Texto(ex, "No he podido leer los textos clave del proveedor.", CausaBd, "Vuelve a intentarlo; también están en Parámetros y tablas › Catálogos › Textos clave de compras."));
        }
        await CargarTextosClaveAsync(ficha);
    }

    public FichaCompraVM? Ficha
    {
        get => _ficha;
        private set
        {
            if (_ficha is not null) _ficha.PropertyChanged -= AlCambiarFicha;
            if (!Fijar(ref _ficha, value)) return;
            if (value is not null)
            {
                value.PropertyChanged += AlCambiarFicha;
                value.BuscarCuenta = BuscarCuentaGastoAsync;
                value.ElegirProveedor = (lista, texto) => _modulo.Dialogos.ElegirProveedor(lista, texto);
                if (_s.TextosClave is not null && _puedeEditar && !Prueba)
                {
                    value.AnadirTextoClave = AnadirTextoClaveAsync;
                    value.VerTextosClave = VerTextosClaveAsync;
                    _ = CargarTextosClaveAsync(value);
                }
                if (_s.AltaProveedor is not null && _puedeEditar && !Prueba)
                {
                    value.DarDeAltaProveedor = DarDeAltaProveedorAsync;
                    value.EditarNombreComercial = EditarNombreComercialAsync;
                    value.CambiarZonaProveedor = CambiarZonaProveedorAsync;
                    _ = ConsultarRazonAeatAsync(value);
                }
                if (_s.Contabilizador is not null && _puedeEditar && !Prueba) value.ConfirmarClase = ConfirmarClaseAsync;
                if (_s.Activos is not null && _puedeEditar && !Prueba)
                {
                    value.AbrirAsistenteActivo = AbrirAsistenteActivoAsync;
                    value.DesmarcarActivo = DesmarcarActivoAsync;
                }
                _ = PonerImporteMinimoAsync(value);
            }
            Avisar(nameof(HayFicha), nameof(TieneCambios));
            AvisarBotonesFicha();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    // ---------- exportar a contabilidad ----------

    /// <summary>Exportar, re-exportar y deshacer: con el contabilizador, permiso de edición y fuera del modo prueba.</summary>
    public bool PuedeContabilizar => _s.Contabilizador is not null && _puedeEditar && !Prueba;

    /// <summary>La factura de la ficha está contabilizada (por ProContaVF o en el ERP).</summary>
    public bool FichaExportada => _ficha?.Factura.Contabilizada == true;

    /// <summary>
    /// Qué suponen los cambios de la ficha de una contabilizada (compras/pantallas 2026-12-12): solo guardar, actualizar el asiento en su
    /// sitio (los dos con «Guardar») o re-exportar. El campo que se está escribiendo cuenta desde la primera tecla (usabilidad/guardar-en-un-paso).
    /// </summary>
    private EfectoCambioCompra EfectoFicha => _ficha is { TieneCambios: true } f && FichaExportada ? f.EfectoCambios(ActividadDe) : EfectoCambioCompra.Ninguno;

    /// <summary>Los cambios de la ficha de una contabilizada tienen efectos fiscales: se guardan re-exportando.</summary>
    public bool CambiosAfectanAlAsiento => EfectoFicha == EfectoCambioCompra.Fiscal;

    /// <summary>Junto a «Guardar y re-exportar»: qué cambios lo piden (compras/pantallas 2026-12-12).</summary>
    public string AyudaReexportar => _ficha is { } f && CambiosAfectanAlAsiento && f.CamposCambiados(ActividadDe) is { Length: > 0 } campos
        ? $"Cambia: {campos}" : "";

    /// <summary>Pie de la ficha: los botones de los campos en edición y, sin cambios, Exportar o Deshacer exportación.</summary>
    public bool HayBotonesFicha => _ficha is { Editable: true } f && (f.TieneCambios || PuedeContabilizar);

    public bool MostrarGuardar => _ficha is { Editable: true, TieneCambios: true } && !CambiosAfectanAlAsiento;
    public bool MostrarGuardarYExportar => _ficha is { Editable: true, TieneCambios: true } && !FichaExportada && PuedeContabilizar;
    public bool MostrarGuardarYReexportar => _ficha is { Editable: true, TieneCambios: true } && CambiosAfectanAlAsiento && PuedeContabilizar;
    public bool MostrarExportar => _ficha is { Editable: true, TieneCambios: false } && !_ficha.Factura.Contabilizada && PuedeContabilizar;
    public bool MostrarDeshacer => _ficha is { Editable: true, TieneCambios: false } && FichaExportada && PuedeContabilizar;

    private void AvisarBotonesFicha() => Avisar(nameof(HayBotonesFicha), nameof(FichaExportada), nameof(CambiosAfectanAlAsiento), nameof(AyudaReexportar), nameof(MostrarGuardar), nameof(MostrarGuardarYExportar),
        nameof(MostrarGuardarYReexportar), nameof(MostrarExportar), nameof(MostrarDeshacer));

    private bool PuedeExportar => PuedeContabilizar && !Ocupado && (_seleccion.Count > 1
        ? _seleccion.Any(f => !f.Datos.Contabilizada)
        : _ficha is { Editable: true, TieneCambios: false } && !_ficha.Factura.Contabilizada);

    private async Task GuardarYExportarAsync()
    {
        if (_ficha is not { } ficha) return;
        var alta = await PreguntarAltaProveedorAsync(ficha);
        if (alta == RespuestaAlta.Cancelar) return;
        if (!await GuardarFichaAsync()) return;
        if (alta == RespuestaAlta.NoPorAhora)
        {
            _modulo.Avisar("Factura guardada sin proveedor: no se exporta hasta que lo des de alta.");
            return;
        }
        await ExportarFichaAsync(guardarCambios: false);
    }

    /// <summary>«Exportar» del contextual: la factura de la ficha o, con varias seleccionadas, todas las pendientes sin preguntar.</summary>
    private Task ExportarAsync() => _seleccion.Count > 1 ? ExportarVariasAsync() : ExportarFichaAsync(guardarCambios: false);

    /// <summary>
    /// Exporta (o re-exporta, guardando los cambios en la misma operación) la factura de la ficha. Pregunta lo que haga
    /// falta: proveedor o acreedor en la primera de un acreedor, el motivo de un descuadre de más de 0,03 € y, al
    /// re-exportar una de un trimestre cerrado, avisa del contra-asiento.
    /// </summary>
    /// <param name="factura">La factura que se exporta, si no es la que construye la ficha (la de los cambios sin efecto fiscal).</param>
    /// <param name="enSuSitio">
    /// Cambios sin efecto fiscal de una contabilizada (compras/pantallas 2026-12-12): se rehace el asiento con su número y su fecha, también en
    /// un trimestre cerrado, sin contra-asiento ni preguntas del trimestre.
    /// </param>
    private async Task<bool> ExportarFichaAsync(bool guardarCambios, FacturaCompra? factura = null, bool enSuSitio = false)
    {
        if (_s.Contabilizador is not { } conta || _ficha is not { Editable: true } ficha) return false;
        var f = factura ?? ficha.Construir();
        var opciones = new OpcionesExportacion(EnSuTrimestre: enSuSitio);
        var reexportar = f.Contabilizada;
        TextoOcupado = reexportar ? "Re-exportando la factura…" : "Exportando la factura…";
        try
        {
            for (var vuelta = 0; vuelta < 4; vuelta++)
            {
                var c = await conta.ComprobarAsync(f, opciones);
                if (!c.Lista)
                {
                    MostrarErrores("No he podido exportar la factura", c.Errores);
                    return false;
                }
                if (c.Pregunta == PreguntaExportacion.PosibleDuplicada)
                {
                    TextoOcupado = "";
                    var eleccion = _modulo.Dialogos.Preguntar("¿Es la misma factura?", c.Explicacion ?? "", null,
                        new OpcionMensaje("No exportar", "La deja sin contabilizar para que compares las dos", Principal: true, Cancelar: true),
                        new OpcionMensaje("Es otra: exportar", "La contabiliza igualmente"));
                    if (eleccion != 1) return false;
                    opciones = opciones with { NoEsDuplicada = true };
                    continue;
                }
                if (c.Pregunta == PreguntaExportacion.MotivoAjuste)
                {
                    TextoOcupado = "";
                    if (_modulo.Dialogos.PedirMotivoAjuste(c.Explicacion ?? "") is not { } motivo) return false;
                    opciones = opciones with { MotivoAjuste = motivo };
                    continue;
                }
                if (c.Pregunta == PreguntaExportacion.ProveedorOAcreedor)
                {
                    TextoOcupado = "";
                    var eleccion = _modulo.Dialogos.Preguntar("¿Proveedor o acreedor?", c.Explicacion ?? "", null,
                        new OpcionMensaje("Dejar como acreedor (410)", "Exporta con su cuenta 410", Principal: true),
                        new OpcionMensaje("Pasar a proveedor (400)", "Le crea una cuenta 400 con el mismo nombre y exporta con ella"),
                        new OpcionMensaje("Cancelar", "No exporta", Cancelar: true));
                    if (eleccion is not (0 or 1)) return false;
                    opciones = opciones with { EsProveedor = eleccion == 1 };
                    continue;
                }
                if (reexportar && c.TrimestreCerrado && !enSuSitio)
                {
                    TextoOcupado = "";
                    var seguir = _modulo.Dialogos.Preguntar(f.ExportadaEnErp ? "La factura se contabilizó en el ERP" : "El asiento es de un trimestre cerrado",
                        (f.ExportadaEnErp ? "Su asiento del ERP no se toca" : "El asiento actual no se toca") +
                        ": haré un contra-asiento con los datos anteriores y un asiento nuevo con los cambios, con la fecha de la factura o el día 1 del trimestre activo si es anterior.", null,
                        new OpcionMensaje("Re-exportar", "Hace el contra-asiento y el asiento nuevo en el trimestre activo", Principal: true),
                        // revision-incidencias 2026-12-04: cuando el 303 presentado ya recogía la factura como queda ahora.
                        new OpcionMensaje("Corregir en su trimestre", "Rehace el asiento actual en su trimestre cerrado, con su número y su fecha: " +
                            "úsalo si el 303 presentado ya la declaraba así. Después repite la liquidación del IVA de ese trimestre"),
                        new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
                    if (seguir is not (0 or 1)) return false;
                    if (seguir == 1) opciones = opciones with { EnSuTrimestre = true };
                }
                // Rehacer el asiento en su sitio en un trimestre liquidado: si cambia una cuenta de IVA, la liquidación deja de cuadrar
                // (compras/factura-compra/reexportar-trimestre-liquidado).
                if (reexportar && (opciones.EnSuTrimestre || !c.TrimestreCerrado) && await conta.CambioIvaEnLiquidadoAsync(f) is { } cambioIva)
                {
                    TextoOcupado = "";
                    var seguir = _modulo.Dialogos.Preguntar("Cambia el IVA de un trimestre liquidado", cambioIva, null,
                        new OpcionMensaje("Cancelar", "No cambia nada", Principal: true, Cancelar: true),
                        new OpcionMensaje("Re-exportar igualmente", "Cambia las cuentas de IVA; después hay que rehacer la liquidación de ese trimestre"));
                    if (seguir != 1) return false;
                }
                break;
            }
            TextoOcupado = reexportar ? "Re-exportando la factura…" : "Exportando la factura…";
            var r = await conta.ExportarAsync(f, _s.Operador ?? new ProConta.Nucleo.Auditoria.Actor("ProContaVF"), opciones, guardarCambios);
            if (!r.EsCorrecto)
            {
                MostrarErrores("No he podido exportar la factura", r.Errores);
                return false;
            }
            ErrorFicha = null;
            var aviso = enSuSitio
                ? $"Guardado. El asiento {r.Valor.IdAsiento} se ha actualizado en su sitio, con su número y su fecha: los cambios no tienen efectos fiscales."
                : r.Valor.Aviso;
            _modulo.Avisar(await AsientosBancoAsync(f.IdRegistro) is { } avisoBanco ? $"{aviso} {avisoBanco}" : aviso);
            if (r.Valor.CuentaProveedor is not null) _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
            // Lo guardado pasa a ser la referencia de la ficha: al recargar no se vuelve a guardar.
            if (enSuSitio) ficha.Guardada(f);
            await RecargarTrasExportarAsync(f.IdRegistro);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he podido exportar la factura", [ErrorDeExcepcion.Explicar(ex, "Compras.ExportarFallo", "No he podido exportar la factura: no se ha grabado ningún asiento.", CausaBd, "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.", f.Rotulo)]);
            return false;
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    /// <summary>Exportación masiva: no pregunta; la que necesita respuesta (400/410 o motivo) o tiene errores queda pendiente.</summary>
    private async Task ExportarVariasAsync()
    {
        if (_s.Contabilizador is not { } conta) return;
        if (TieneCambios && !await GuardarFichaAsync()) return;
        var filas = _seleccion.Where(x => !x.Datos.Contabilizada).ToList();
        var hechas = 0;
        var pendientes = new List<string>();
        try
        {
            for (var i = 0; i < filas.Count; i++)
            {
                TextoOcupado = $"Exportando {i + 1} de {filas.Count}…";
                var f = await _s.Facturas.CargarAsync(filas[i].IdRegistro);
                if (f is null) continue;
                var r = await conta.ExportarAsync(f, _s.Operador ?? new ProConta.Nucleo.Auditoria.Actor("ProContaVF"), new OpcionesExportacion(Masiva: true));
                if (r.EsCorrecto) hechas++;
                else pendientes.Add($"{f.Rotulo}: {string.Join(" ", r.Errores.Select(e => e.Mensaje))}");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            pendientes.Add("Me he parado por un error: " + ErrorDeExcepcion.Texto(ex, "no he podido seguir exportando.", CausaBd, "Pulsa Actualizar (F5) y vuelve a exportar las que quedan."));
        }
        finally
        {
            TextoOcupado = "";
        }
        var texto = $"{Formatos.Plural(hechas, "factura exportada", "facturas exportadas")}.";
        if (pendientes.Count == 0) _modulo.Avisar(texto);
        else _modulo.Dialogos.Preguntar("Exportación de varias facturas", $"{texto} {Formatos.Plural(pendientes.Count, "queda pendiente", "quedan pendientes")}:", pendientes,
            new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
        await RecargarTrasExportarAsync(_activa?.IdRegistro);
    }

    /// <summary>
    /// «Deshacer exportación»: del trimestre activo, borra el asiento (sin consecuencias fiscales); de uno cerrado, hace
    /// un contra-asiento en el trimestre activo. Avisa antes en los dos casos.
    /// </summary>
    private async Task DeshacerExportacionAsync()
    {
        if (_s.Contabilizador is not { } conta || _ficha is not { } ficha || !ficha.Factura.Contabilizada) return;
        var f = ficha.Factura;
        try
        {
            var cerrado = await conta.TrimestreCerradoAsync(f);
            var anulado = (await conta.EstadoAsync(f.IdRegistro)).IdAsientoAnulado;
            var estado = await conta.EstadoAsync(f.IdRegistro);
            var eleccion = _modulo.Dialogos.Preguntar("Deshacer la exportación",
                estado.DelErp
                    ? $"La factura se contabilizó en el ERP{(estado.IdAsiento is int erp ? $" (asiento {erp})" : "")}. Ese asiento no se toca: haré un contra-asiento y la factura volverá a Pendientes."
                    : cerrado
                    ? $"El asiento {f.IdAsientoContable} es de un trimestre cerrado y no se toca: haré un contra-asiento en el trimestre activo y la factura volverá a Pendientes."
                    : $"Borraré el asiento {f.IdAsientoContable} y su registro del libro de IVA; es del trimestre activo, así que no tiene consecuencias fiscales. La factura volverá a Pendientes."
                      + (anulado is int a ? $" Se queda el contra-asiento del asiento {a}, que es de un trimestre cerrado." : ""),
                null,
                new OpcionMensaje("Deshacer la exportación", cerrado ? "Hace el contra-asiento" : "Borra el asiento", Principal: true, Peligro: !cerrado),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
            if (eleccion != 0) return;
            TextoOcupado = "Deshaciendo la exportación…";
            var r = await conta.DeshacerAsync(f, _s.Operador ?? new ProConta.Nucleo.Auditoria.Actor("ProContaVF"));
            if (!r.EsCorrecto)
            {
                MostrarErrores("No he podido deshacer la exportación", r.Errores);
                return;
            }
            _modulo.Avisar(r.Valor.Aviso);
            await RecargarTrasExportarAsync(f.IdRegistro);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he podido deshacer la exportación", [ErrorDeExcepcion.Explicar(ex, "Compras.DeshacerFallo", "No he podido deshacer la exportación de la factura.", CausaBd, "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.", f.Rotulo)]);
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    /// <summary>
    /// «Eliminar factura…» (compras/pantallas 2026-11-25): las seleccionadas (o la de la ficha), tras confirmarlo. Las exportadas en el trimestre
    /// activo deshacen antes su exportación (se borran su asiento y su libro de IVA); las que no se pueden eliminar se dicen con qué hacer.
    /// El PDF de cada una va a la papelera de Windows.
    /// </summary>
    private async Task EliminarAsync()
    {
        var filas = _seleccion.Count > 0 ? _seleccion.ToList() : _activa is { } a ? [a] : [];
        if (filas.Count == 0) return;
        IReadOnlyList<ComprobacionEliminacion> comprobadas;
        try { comprobadas = await _s.Facturas.ComprobarEliminarAsync(filas.Select(f => f.IdRegistro).ToList()); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _modulo.Dialogos.MostrarErrores("No he podido eliminar", [ErrorDeExcepcion.Explicar(ex, "Compras.EliminarComprobar", "No he podido comprobar si las facturas se pueden eliminar: no he eliminado ninguna.", CausaBd, "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
            return;
        }
        // Ya anuladas con un contra-asiento de un trimestre cerrado y sin volver a contabilizar (compras/factura-compra 2026-12-23): no se borran,
        // se marcan como eliminadas, que deja de verlas y las desenlaza del banco.
        var marcables = comprobadas.Where(c => c.Marcable).ToList();
        // Sin el contabilizador no se puede deshacer la exportación: esas se quedan.
        var imposibles = comprobadas.Where(c => !c.Marcable && (c.Clase == ClaseEliminacion.Imposible || c.Clase == ClaseEliminacion.DeshacerAntes && _s.Contabilizador is null))
            .Select(c => c.Clase == ClaseEliminacion.Imposible ? c.Texto : $"{c.Rotulo}: está exportada y en este puesto no se puede deshacer la exportación.").ToList();
        var eliminables = comprobadas.Where(c => c.Clase == ClaseEliminacion.Directa || c.Clase == ClaseEliminacion.DeshacerAntes && _s.Contabilizador is not null).ToList();
        if (eliminables.Count == 0 && marcables.Count == 0)
        {
            _modulo.Dialogos.Preguntar(imposibles.Count == 1 ? "No se puede eliminar la factura" : "No se puede eliminar ninguna",
                "Estas facturas ya han dejado rastro en la contabilidad o las usa otra cosa:", imposibles, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
            return;
        }
        var deshacer = eliminables.Count(c => c.Clase == ClaseEliminacion.DeshacerAntes);
        // Conciliadas con un movimiento del banco (compras/pantallas 2026-12-20 19:34): se desenlaza la línea N43, que conserva su cuenta y su asiento.
        var conciliadas = eliminables.Where(c => c.Desenlazar).ToList();
        var mensaje = (conciliadas.Count == 0 ? "" : eliminables.Count == 1
                          ? $"Está conciliada con el {conciliadas[0].Movimiento}. ¿Quieres que desenlace la línea N43 y borre la factura? El movimiento conserva su cuenta y su asiento. "
                          : $"{Formatos.Plural(conciliadas.Count, "está conciliada", "están conciliadas")} con un movimiento del banco: desenlazaré antes la línea N43, que conserva su cuenta y su asiento. ") +
                      (eliminables.Count == 0 ? "" : (eliminables.Count == 1 ? "Se elimina la factura" : $"Se eliminan {eliminables.Count} facturas") +
                      " y su PDF va a la papelera de Windows (se puede recuperar de ahí).") +
                      (marcables.Count == 0 ? "" : (eliminables.Count == 0 ? "" : " ") + (marcables.Count == 1
                          ? "Ya está anulada con un contra-asiento de un trimestre cerrado, así que no se puede borrar: la marcaré como eliminada. Deja de verse (salvo en Pendientes › «Eliminadas»), se queda como constancia en el libro de recibidas y, si está conciliada con el banco, desenlazo el movimiento."
                          : $"{marcables.Count} ya están anuladas con un contra-asiento de un trimestre cerrado, así que no se pueden borrar: las marcaré como eliminadas. Dejan de verse (salvo en Pendientes › «Eliminadas»), se quedan como constancia en el libro de recibidas y, si están conciliadas con el banco, desenlazo el movimiento.")) +
                      (deshacer == 0 ? "" : deshacer == eliminables.Count && deshacer == 1
                          ? " Está exportada: antes borraré su asiento y su registro del libro de IVA; es del trimestre activo, así que no tiene consecuencias fiscales."
                          : $" {Formatos.Plural(deshacer, "está exportada", "están exportadas")}: antes borraré su asiento y su registro del libro de IVA; son del trimestre activo, así que no tiene consecuencias fiscales.") +
                      (imposibles.Count == 0 ? "" : $" {Formatos.Plural(imposibles.Count, "otra se queda", "otras se quedan")}: lo explico al terminar.");
        var detalle = eliminables.Select(c => c.Rotulo + string.Join("", new[]
            {
                c.Clase == ClaseEliminacion.DeshacerAntes ? " (exportada)" : null,
                c.Desenlazar ? $" (conciliada con el {c.Movimiento})" : null,
            }.Where(t => t is not null))).Concat(marcables.Select(c => c.Rotulo + " (se marca como eliminada)")).ToList();
        var boton = eliminables.Count == 0 ? "Marcar como eliminada" : deshacer > 0 ? "Deshacer exportación y eliminar" : conciliadas.Count > 0 ? "Desenlazar y eliminar" : "Eliminar";
        if (_modulo.Dialogos.Preguntar(eliminables.Count + marcables.Count == 1 ? "Eliminar la factura" : "Eliminar facturas", mensaje, detalle,
                new OpcionMensaje(boton, eliminables.Count == 0
                    ? "La deja como eliminada: no se borra, deja de verse y se desenlaza del banco"
                    : conciliadas.Count > 0
                    ? "Quita el enlace con el movimiento del banco (que conserva su cuenta y su asiento), elimina las facturas y manda sus PDF a la papelera"
                    : "Las elimina y manda sus PDF a la papelera", Principal: true, Peligro: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0)
            return;
        // Los cambios sin guardar de la ficha: si es una de las que se eliminan, se descartan; si no, se guardan antes.
        if (TieneCambios)
        {
            if (_ficha is { } fi && eliminables.Any(c => c.IdRegistro == fi.Factura.IdRegistro)) Ficha = null;
            else if (!await GuardarFichaAsync()) return;
        }

        var actor = _s.Operador ?? new ProConta.Nucleo.Auditoria.Actor("ProContaVF");
        var hechas = 0;
        var marcadas = 0;
        var problemas = new List<string>(imposibles);
        try
        {
            foreach (var c in marcables)
            {
                TextoOcupado = "Marcando como eliminada…";
                var m = await _s.Facturas.MarcarDuplicadaAsync(c.IdRegistro);
                if (!m.EsCorrecto)
                {
                    problemas.Add($"{c.Rotulo}: {string.Join(" ", m.Errores.Select(e => e.AccionCorrectora is { } x ? $"{e.Mensaje} {x}" : e.Mensaje))}");
                    continue;
                }
                marcadas++;
                if (m.Valor.Length > 0) problemas.Add($"{c.Rotulo}: marcada como eliminada.{m.Valor}");
            }
            for (var i = 0; i < eliminables.Count; i++)
            {
                var c = eliminables[i];
                TextoOcupado = eliminables.Count == 1 ? "Eliminando la factura…" : $"Eliminando {i + 1} de {eliminables.Count}…";
                if (c.Clase == ClaseEliminacion.DeshacerAntes)
                {
                    var f = await _s.Facturas.CargarAsync(c.IdRegistro);
                    if (f is null) continue;
                    var d = await _s.Contabilizador!.DeshacerAsync(f, actor);
                    if (!d.EsCorrecto)
                    {
                        problemas.Add($"{c.Rotulo}: no he podido deshacer su exportación. {string.Join(" ", d.Errores.Select(e => e.AccionCorrectora is { } x ? $"{e.Mensaje} {x}" : e.Mensaje))}");
                        continue;
                    }
                }
                var r = await _s.Facturas.EliminarAsync(c.IdRegistro, desenlazar: c.Desenlazar);
                if (!r.EsCorrecto)
                {
                    problemas.Add(c.Clase == ClaseEliminacion.DeshacerAntes
                        ? $"{string.Join(" ", r.Errores.Select(e => e.AccionCorrectora is { } x ? $"{e.Mensaje} {x}" : e.Mensaje))} Su exportación sí está deshecha: ha vuelto a Pendientes."
                        : string.Join(" ", r.Errores.Select(e => e.AccionCorrectora is { } x ? $"{e.Mensaje} {x}" : e.Mensaje)));
                    continue;
                }
                hechas++;
                if (r.Valor.AvisoPdf is { } aviso) problemas.Add($"{c.Rotulo}: eliminada. {aviso}");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            problemas.Add("Me he parado por un error: " + ErrorDeExcepcion.Texto(ex, "no he podido seguir eliminando.", CausaBd, "Pulsa Actualizar (F5) y vuelve a eliminar las que quedan."));
        }
        finally
        {
            TextoOcupado = "";
        }
        var texto = (eliminables.Count == 0 ? "" : $"{Formatos.Plural(hechas, "factura eliminada", "facturas eliminadas")}." + (hechas > 0 ? " Sus PDF están en la papelera de Windows." : "")) +
                    (marcables.Count == 0 ? "" : (eliminables.Count == 0 ? "" : " ") + $"{Formatos.Plural(marcadas, "factura marcada como eliminada", "facturas marcadas como eliminadas")}: se ven en Pendientes › «Eliminadas».");
        if (problemas.Count == 0) _modulo.Avisar(texto);
        else _modulo.Dialogos.Preguntar("Eliminar facturas", $"{texto} Revisa lo siguiente:", problemas, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
        // Si la activa se ha eliminado, se queda la que ocupa su sitio (como al exportar).
        var posicion = filas.Select(f => Filas.IndexOf(f)).Where(p => p >= 0).DefaultIfEmpty(0).Min();
        await CargarAsync(null, posicion);
        _modulo.FacturaCambiada(this);
    }

    /// <summary>Causa habitual de un fallo inesperado al leer o grabar (regla «Mensajes de error»: el texto técnico va al detalle).</summary>
    private const string CausaBd = "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.";
    private const string ReintentarSinCopiar = "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, avisa a quien te da soporte.";

    private void MostrarErrores(string titulo, IReadOnlyList<Error> errores)
    {
        TextoOcupado = "";
        ErrorFicha = string.Join(" ", errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje));
        _modulo.Dialogos.MostrarErrores(titulo, errores, errores.Count == 1 ? null : $"Hay {errores.Count} cosas que corregir:");
    }

    /// <summary>Tras exportar o deshacer: la lista (la factura cambia de pestaña) y la ficha, con su asiento.</summary>
    private async Task RecargarTrasExportarAsync(int? idRegistro)
    {
        // Si la factura sale de la pestaña, se queda la que ocupa su sitio, no la primera (compras/pantallas 2026-11-07).
        var fila = Filas.FirstOrDefault(f => f.IdRegistro == idRegistro);
        await CargarAsync(idRegistro, fila is null ? null : Filas.IndexOf(fila));
        if (_activa is not null) await AbrirFichaAsync(_activa, guardarAntes: false);
        _modulo.FacturaCambiada(this);
    }

    public bool HayFicha => _ficha is not null;

    // ---------- asiento de la factura ----------

    private AsientoFacturaVM? _asiento;

    /// <summary>Asiento de la factura contabilizada, en la pastilla de solo lectura al pie de la ficha.</summary>
    public AsientoFacturaVM? AsientoFicha { get => _asiento; private set { if (Fijar(ref _asiento, value)) Avisar(nameof(HayAsiento)); } }
    public bool HayAsiento => _asiento is not null;

    private async Task CargarAsientoAsync(FacturaCompra factura, int carga)
    {
        try
        {
            var asiento = await _s.Facturas.AsientoAsync(_s.Trabajo, factura);
            if (carga != _cargaFicha) return;
            AsientoFicha = asiento is null
                ? new AsientoFacturaVM("Asiento", "No he encontrado el asiento de esta factura en la contabilidad.", [])
                : AsientoFacturaVM.De(asiento);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (carga == _cargaFicha) AsientoFicha = new AsientoFacturaVM("Asiento", ErrorDeExcepcion.Texto(ex, "No he podido leer el asiento de esta factura.", CausaBd, "Vuelve a abrir la factura o búscalo en Contabilidad › Diario."), []);
        }
    }

    /// <summary>
    /// Propuesta de asiento de una factura sin contabilizar (compras/pantallas 2026-11-07): lo que generaría exportarla,
    /// con lo guardado; se recalcula al abrir la ficha y al guardar.
    /// </summary>
    private async Task CargarPropuestaAsync(FacturaCompra factura, int carga)
    {
        if (_s.Contabilizador is not { } conta) return;
        try
        {
            var (asiento, mensaje) = await conta.ProponerAsync(factura);
            if (carga == _cargaFicha) AsientoFicha = AsientoFacturaVM.Propuesta(asiento, mensaje);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (carga == _cargaFicha) AsientoFicha = new AsientoFacturaVM("Propuesta de asiento", ErrorDeExcepcion.Texto(ex, "No he podido calcular la propuesta de asiento.", CausaBd, "Guarda la factura o vuelve a abrirla para recalcularla."), []);
        }
    }

    private void AlCambiarFicha(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Otro proveedor en la ficha: sus textos clave (compras/pantallas 2026-12-22).
        if (e.PropertyName == nameof(FichaCompraVM.HayProveedor) && _ficha is { } conProveedor) _ = CargarTextosClaveAsync(conProveedor);
        if (e.PropertyName == nameof(FichaCompraVM.TieneCambios))
        {
            Avisar(nameof(TieneCambios));
            AvisarBotonesFicha();
            CommandManager.InvalidateRequerySuggested();
        }
        // En una contabilizada, cada cambio decide si basta «Guardar» o hace falta «Guardar y re-exportar».
        else if (FichaExportada && _ficha is { TieneCambios: true }) AvisarBotonesFicha();
    }

    /// <summary>Selección de la tabla (la mantiene la vista): el ámbito de las acciones del menú contextual.</summary>
    public void CambiarSeleccion(IReadOnlyList<FilaCompraVM> seleccion)
    {
        _seleccion = seleccion;
        Avisar(nameof(Pie));
        CommandManager.InvalidateRequerySuggested();
    }

    public string Pie
    {
        get
        {
            var total = Filas.Sum(f => f.TotalOrden);
            var texto = $"{Formatos.Plural(Filas.Count, "factura", "facturas")} · total {Formatos.Importe(total)}";
            if (Filas.Count != _todas.Count) texto += $" (de {Formatos.Recuento(_todas.Count)})";
            return _seleccion.Count > 1 ? $"{texto} · {_seleccion.Count} seleccionadas · {Formatos.Importe(_seleccion.Sum(f => f.TotalOrden))}" : texto;
        }
    }

    // ---------- visor ----------

    public string? RutaPdf => _activa is { PdfExiste: true } a ? a.Datos.RutaPdf : null;
    public bool HayPdf => RutaPdf is not null;
    public string TituloVisor => _activa is null ? "Visor del PDF" : _activa.PdfExiste ? _activa.Fichero : $"{_activa.Fichero} (no encontrado)";

    private string? _carpetaCompras;

    /// <summary>
    /// Cabecera del visor: la ruta del PDF relativa a la carpeta de compras del ejercicio (p. ej. «\AMAZON\Factura.pdf»);
    /// fuera de esa carpeta, la ruta completa. Un clic la abre con el lector de PDF de Windows (compras/pantallas 2026-12-11).
    /// </summary>
    public string RotuloVisor => _activa is null ? "Visor del PDF"
        : RutaRelativa(_activa.Datos.RutaPdf, _carpetaCompras) is { Length: > 0 } r ? (_activa.PdfExiste ? r : $"{r} (no encontrado)") : TituloVisor;

    /// <summary>Ruta relativa a la carpeta, empezando por «\»; la completa si no está dentro de ella.</summary>
    internal static string RutaRelativa(string ruta, string? carpeta)
    {
        if (string.IsNullOrWhiteSpace(ruta)) return "";
        if (string.IsNullOrWhiteSpace(carpeta)) return ruta;
        var raiz = carpeta.TrimEnd('\\', '/') + "\\";
        return ruta.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) ? "\\" + ruta[raiz.Length..] : ruta;
    }

    // ---------- guardar ----------

    /// <summary>Una contabilizada no se modifica desde aquí (hasta la entrega 3), pero «Guardar» sí enseña la plantilla con sus valores.</summary>
    private bool PuedeEnsenar => !Prueba && _puedeEditar && _ficha is { Factura.Contabilizada: true } && _activa is { PdfExiste: true };

    /// <summary>Tras un clic en un valor resaltado del visor.</summary>
    internal void AvisarElegido(string campo)
    {
        var nombre = campo switch { "nif" => "el NIF", "numero" => "el número", "fecha" => "la fecha", "total" => "el total", _ => campo };
        _modulo.Avisar($"Al guardar, la plantilla aprenderá {nombre} de ese sitio del PDF.");
    }

    private async Task GuardarOEnsenarAsync()
    {
        // Una contabilizada se guarda sola si el cambio no toca el asiento; si lo toca, va con «Guardar y re-exportar».
        if (_ficha is { Editable: true } && (!FichaExportada || _ficha.TieneCambios))
        {
            if (CambiosAfectanAlAsiento)
            {
                ErrorFicha = "Este cambio afecta al asiento de la factura, que ya está contabilizada: usa «Guardar y re-exportar».";
                return;
            }
            if (await PreguntarAltaProveedorAsync(_ficha) == RespuestaAlta.Cancelar) return;
            await GuardarFichaAsync(confirmar: true);
            return;
        }
        if (!PuedeEnsenar) return;
        TextoOcupado = "Aprendiendo de la factura…";
        try
        {
            await _s.Facturas.EnsenarAsync(_ficha!.Factura, _ficha.Elegidos);
            _modulo.Avisar("He aprendido dónde están los campos de esta factura. Sus datos no cambian porque está contabilizada.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MostrarErrores("No he podido aprender de la factura", [ErrorDeExcepcion.Explicar(ex, "Compras.EnsenarFallo", "No he podido guardar dónde están los campos de esta factura.", CausaBd, "Pulsa Actualizar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.", _ficha?.Factura.Rotulo)]);
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    // ---------- copiar ruta y separar facturas ----------

    private void CopiarRuta()
    {
        if (_activa is null) return;
        _modulo.Avisar(_modulo.Dialogos.Copiar(_activa.Datos.RutaPdf) ? $"Ruta copiada: {_activa.Datos.RutaPdf}" : "Windows no ha dejado copiar la ruta; vuelve a intentarlo.");
    }

    /// <summary>«Separar facturas»: el PDF trae dos facturas (pasa con algunas de Amazon).</summary>
    private async Task SepararAsync()
    {
        if (_activa is not { PdfExiste: true } fila) return;
        if (TieneCambios && !await GuardarFichaAsync()) return;
        var propuesto = Path.GetFileNameWithoutExtension(fila.Datos.RutaPdf) + "_2.pdf";
        if (_modulo.Dialogos.PedirSeparacion(fila.Fichero, propuesto) is not { } eleccion) return;
        var factura = await _s.Facturas.CargarAsync(fila.IdRegistro);
        if (factura is null) return;
        TextoOcupado = "Separando las facturas…";
        try
        {
            var r = await _s.Facturas.SepararAsync(_s.Trabajo, factura, eleccion.Pagina, eleccion.Nombre);
            if (!r.EsCorrecto)
            {
                var e = r.Error!;
                _modulo.Dialogos.MostrarErrores("No he podido separar las facturas", [e]);
                return;
            }
            var segunda = r.Valor;
            _modulo.Avisar(segunda.Registrada
                ? $"Facturas separadas: {fila.Fichero} y {Path.GetFileName(segunda.Ruta)}. El original queda como .BAK."
                : $"Facturas separadas, pero {Path.GetFileName(segunda.Ruta)} no se ha podido registrar: {segunda.Error?.Mensaje}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var (causa, accion) = ServicioFacturasCompra.CausaLecturaPdf(ex);
            _modulo.Dialogos.MostrarErrores("No he podido separar las facturas", [ErrorDeExcepcion.Explicar(ex, "Compras.SepararFallo", "No he podido separar las facturas del PDF.", causa, accion, fila.Fichero)]);
        }
        finally
        {
            TextoOcupado = "";
        }
        await CargarAsync(fila.IdRegistro);
        if (_activa is not null) await AbrirFichaAsync(_activa, guardarAntes: false);
    }

    // ---------- cambiar la carpeta del PDF y renombrar su carpeta (compras/pantallas 2026-12-12) ----------

    /// <summary>
    /// «Cambiar carpeta…»: pide la carpeta, relativa a la carpeta de compras del ejercicio, y mueve allí el PDF de las facturas seleccionadas
    /// (o de la activa). La ruta nueva se graba en todas las facturas que usan cada PDF.
    /// </summary>
    private async Task CambiarCarpetaAsync()
    {
        var filas = (_seleccion.Count > 1 ? _seleccion.ToList() : _activa is { } a ? [a] : []).Where(f => f.PdfExiste).ToList();
        if (filas.Count == 0) return;
        if (TieneCambios && !await GuardarFichaAsync()) return;
        var actual = RutaRelativa(Path.GetDirectoryName(filas[0].Datos.RutaPdf) ?? "", _carpetaCompras).TrimStart('\\');
        if (Path.IsPathFullyQualified(actual)) actual = "";
        var carpetaCompras = _carpetaCompras;
        IReadOnlyList<string> existentes = carpetaCompras is null ? [] : await Task.Run(() => ServicioFacturasCompra.Subcarpetas(carpetaCompras));
        if (_modulo.Dialogos.PedirCarpetaPdf(actual, existentes, filas.Count, t => ServicioFacturasCompra.CarpetaRelativa(t).Error is { } e ? TextoError(e) : null) is not { } carpeta)
            return;
        var idActiva = _activa?.IdRegistro;
        TextoOcupado = filas.Count == 1 ? "Moviendo el PDF…" : $"Moviendo {filas.Count} PDF…";
        try
        {
            var r = await _s.Facturas.CambiarCarpetaAsync(filas.Select(f => f.IdRegistro).ToList(), carpeta);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido cambiar la carpeta", r.Errores); return; }
            var hecho = r.Valor.Movidos.Count == 0 ? "No he movido ningún PDF."
                : $"{Formatos.Plural(r.Valor.Movidos.Count, "PDF movido", "PDF movidos")} a «{ServicioFacturasCompra.CarpetaRelativa(carpeta).Valor}»" +
                  (r.Valor.FacturasActualizadas > r.Valor.Movidos.Count ? $" ({r.Valor.FacturasActualizadas} facturas con la ruta nueva)." : ".");
            if (r.Valor.Avisos.Count == 0) _modulo.Avisar(hecho);
            else _modulo.Dialogos.Preguntar("Cambiar carpeta", $"{hecho} Revisa lo siguiente:", r.Valor.Avisos, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _modulo.Dialogos.MostrarErrores("No he podido cambiar la carpeta", [ErrorDeExcepcion.Explicar(ex, "Compras.CambiarCarpetaFallo",
                "No he podido grabar la ruta nueva del PDF; lo he dejado donde estaba.", CausaBd, ReintentarSinCopiar, filas[0].Fichero)]);
        }
        finally
        {
            TextoOcupado = "";
        }
        await RecargarTrasMoverAsync(idActiva);
    }

    /// <summary>
    /// «Cambiar nombre de carpeta…»: pide el nombre nuevo de la carpeta que contiene el PDF de la activa y la renombra; las rutas cambian en todas
    /// las facturas con el PDF dentro. Si ya hay una carpeta con ese nombre, pregunta si fusionarlas o poner otro nombre.
    /// </summary>
    private async Task RenombrarCarpetaAsync()
    {
        if (_activa is not { PdfExiste: true } fila) return;
        if (TieneCambios && !await GuardarFichaAsync()) return;
        var carpeta = Path.GetDirectoryName(fila.Datos.RutaPdf) ?? "";
        var nombre = Path.GetFileName(carpeta);
        var fusionar = false;
        while (true)
        {
            if (_modulo.Dialogos.PedirNombreCarpeta(nombre, RutaRelativa(carpeta, _carpetaCompras),
                    t => ServicioFacturasCompra.NombreCarpetaNuevo(t).Error is { } e ? TextoError(e) : null) is not { } nuevo)
                return;
            nombre = nuevo;
            TextoOcupado = "Renombrando la carpeta…";
            Resultado<CambioCarpetaPdf> r;
            try
            {
                r = await _s.Facturas.RenombrarCarpetaAsync(fila.IdRegistro, nombre, fusionar);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _modulo.Dialogos.MostrarErrores("No he podido renombrar la carpeta", [ErrorDeExcepcion.Explicar(ex, "Compras.RenombrarCarpetaFallo",
                    "No he podido grabar las rutas nuevas; la carpeta ha vuelto a su nombre.", CausaBd, ReintentarSinCopiar, carpeta)]);
                break;
            }
            finally
            {
                TextoOcupado = "";
            }
            if (!r.EsCorrecto && r.Error?.Codigo == ServicioFacturasCompra.CodigoCarpetaYaExiste && !fusionar)
            {
                var eleccion = _modulo.Dialogos.Preguntar("La carpeta ya existe",
                    $"Ya hay una carpeta «{ServicioFacturasCompra.NombreCarpetaNuevo(nombre).Valor}» junto a «{Path.GetFileName(carpeta)}». ¿Quieres fusionarlas o poner otro nombre?", null,
                    new OpcionMensaje("Fusionar las carpetas", $"Los PDF de «{Path.GetFileName(carpeta)}» pasan a la que ya existe (si coincide algún nombre, con « (2)») y la vieja se borra si queda vacía", Principal: true),
                    new OpcionMensaje("Poner otro nombre", "Vuelve a pedir el nombre"),
                    new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
                if (eleccion == 0) { fusionar = true; nombre = ServicioFacturasCompra.NombreCarpetaNuevo(nombre).Valor; }
                else if (eleccion == 1) continue;
                else return;
                // Con «Fusionar» se repite con el mismo nombre, sin volver a pedirlo.
                TextoOcupado = "Fusionando las carpetas…";
                try { r = await _s.Facturas.RenombrarCarpetaAsync(fila.IdRegistro, nombre, fusionar: true); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _modulo.Dialogos.MostrarErrores("No he podido fusionar las carpetas", [ErrorDeExcepcion.Explicar(ex, "Compras.FusionarCarpetaFallo",
                        "No he podido grabar las rutas nuevas; los PDF han vuelto a su carpeta.", CausaBd, ReintentarSinCopiar, carpeta)]);
                    break;
                }
                finally { TextoOcupado = ""; }
            }
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido renombrar la carpeta", r.Errores); break; }
            var hecho = $"Carpeta «{Path.GetFileName(carpeta)}» {(fusionar ? "fusionada con" : "renombrada a")} «{Path.GetFileName(r.Valor.Destino)}»: " +
                        $"{Formatos.Plural(r.Valor.FacturasActualizadas, "factura con la ruta nueva", "facturas con la ruta nueva")}.";
            if (r.Valor.Avisos.Count == 0) _modulo.Avisar(hecho);
            else _modulo.Dialogos.Preguntar("Cambiar nombre de carpeta", $"{hecho} Revisa lo siguiente:", r.Valor.Avisos, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
            break;
        }
        await RecargarTrasMoverAsync(fila.IdRegistro);
    }

    private static string TextoError(Error e) => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje;

    /// <summary>Tras mover PDF: vuelve a leer la lista (las rutas y la columna Carpeta han cambiado) y abre otra vez la ficha de la activa.</summary>
    private async Task RecargarTrasMoverAsync(int? idActiva)
    {
        await CargarAsync(idActiva);
        if (_activa is not null) await AbrirFichaAsync(_activa, guardarAntes: false);
        _modulo.FacturaCambiada(this);
    }

    private async Task<bool> GuardarFichaAsync(bool confirmar = false)
    {
        if (_ficha is not { Editable: true } ficha || !ficha.TieneCambios && !confirmar) return true;
        // En una contabilizada (compras/pantallas 2026-12-12): sin efecto fiscal, el asiento se actualiza en su sitio; sin asiento, se guardan
        // solo esos cambios sobre lo grabado. Los que tienen efecto fiscal siguen pidiendo «Guardar y re-exportar» (lo rechaza el repositorio).
        var efecto = ficha.Factura.Contabilizada && ficha.TieneCambios ? ficha.EfectoCambios(ActividadDe) : EfectoCambioCompra.Ninguno;
        if (efecto == EfectoCambioCompra.AsientoSinEfectoFiscal && PuedeContabilizar)
            return await ExportarFichaAsync(guardarCambios: true, ficha.ConstruirCambiosSinEfectoFiscal(), enSuSitio: true);
        var f = efecto == EfectoCambioCompra.SinAsiento ? ficha.ConstruirCambiosSinEfectoFiscal() : ficha.Construir();
        Resultado r;
        try
        {
            r = await _s.Facturas.GuardarAsync(f, ficha.Elegidos);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            r = Resultado.Fallo(ErrorDeExcepcion.Explicar(ex, "Compras.Guardar", "No he podido guardar la factura.", CausaBd,
                "Vuelve a pulsar Guardar; si se repite, pulsa Cancelar para volver a lo guardado y avisa a quien te da soporte.", f.Rotulo));
        }
        if (!r.EsCorrecto)
        {
            ErrorFicha = string.Join(" ", r.Errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje));
            Avisar(nameof(GuardadoFallido));
            return false;
        }
        ErrorFicha = null;
        ficha.Guardada(f);
        _ = CargarPuntosPlantillaAsync(ficha, _cargaFicha);
        if (!f.Contabilizada && ReferenceEquals(Ficha, ficha)) _ = CargarPropuestaAsync(f, _cargaFicha);
        // La forma de pago guardada pasa a ser la del proveedor: se propone ya en sus otras facturas.
        if (f.IdProveedor is int prov)
            _proveedores = _proveedores.Select(p => p.IdProveedor == prov
                ? p with { IdFormaPagoDefecto = f.IdFormaPago ?? p.IdFormaPagoDefecto, ProductoDefecto = f.Producto ?? p.ProductoDefecto } : p).ToList();
        ActualizarFila(f);
        _modulo.FacturaCambiada(this);
        Avisar(nameof(TieneCambios), nameof(GuardadoFallido));
        if (await AsientosBancoAsync(f.IdRegistro) is { } avisoBanco) _modulo.Avisar(avisoBanco);
        return true;
    }

    /// <summary>
    /// El número y el concepto abreviado de la factura salen en el asiento de banco del movimiento N43 que la paga: se vuelven a generar
    /// sus textos (norma43/conciliacion/actualizar-textos). Null si no hay nada que decir.
    /// </summary>
    private async Task<string?> AsientosBancoAsync(int idRegistro)
    {
        if (_s.AsientosBanco is not { } banco) return null;
        try
        {
            return (await banco.FacturaCompraCambiadaAsync(idRegistro, _s.Operador ?? new ProConta.Nucleo.Auditoria.Actor("ProContaVF"))).Aviso;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ErrorDeExcepcion.Texto(ex, "No he podido actualizar el asiento de banco enlazado.", CausaBd, "Hazlo desde Líneas N43 con «Actualizar textos del asiento».");
        }
    }

    /// <summary>Refleja en la lista lo guardado sin volver a leer todo.</summary>
    private void ActualizarFila(FacturaCompra f)
    {
        var fila = _todas.FirstOrDefault(x => x.IdRegistro == f.IdRegistro);
        if (fila is null) return;
        var o = fila.Datos;
        var nueva = new FilaFacturaCompra
        {
            IdRegistro = o.IdRegistro, IdProveedor = f.IdProveedor,
            Proveedor = _proveedores.FirstOrDefault(p => p.IdProveedor == f.IdProveedor)?.Nombre ?? o.Proveedor,
            Nif = f.NifProveedor, NumeroFactura = f.NumeroFactura, Fecha = f.Fecha, BaseImponible = f.BaseImponible, CuotaIva = f.CuotaIva,
            ImporteTotal = f.ImporteTotal, ImporteRetencion = f.ImporteRetencion, TieneRetencion = (f.ImporteRetencion ?? 0m) != 0m, Suplido = f.Suplido,
            InversionSujetoPasivo = f.InversionSujetoPasivo, Operacion = f.Operacion, TipoFactura = f.TipoFactura, EsActivo = f.EsActivo, IdActivo = f.IdActivo, Divisa = f.Divisa, IdRegistroFacturaRectificada = f.IdRegistroFacturaRectificada,
            Contabilizada = o.Contabilizada, Duplicada = o.Duplicada, RutaPdf = f.RutaPdf.Length > 0 ? f.RutaPdf : o.RutaPdf, Carpeta = f.RutaPdf.Length > 0 ? f.Carpeta : o.Carpeta, CuentaGasto = f.CuentaGasto,
            IdCentroCoste = f.IdCentroCoste, ConceptoAbreviado = f.ConceptoAbreviado, Confianza = o.Confianza, RequiereRevision = f.RequiereRevision, FechaHoraRegistro = o.FechaHoraRegistro, Asiento = o.Asiento,
            ConfianzaMinima = o.ConfianzaMinima, Version = f.Version, OrigenDocumento = o.OrigenDocumento, FechaHoraExportacion = o.FechaHoraExportacion,
            RutasGuardadas = f.RutaPdf != o.RutaPdf && f.RutaPdf.Length > 0 ? [f.RutaPdf] : o.RutasGuardadas
        };
        _datos = _datos.Select(d => d.IdRegistro == nueva.IdRegistro ? nueva : d).ToList();
        fila.Datos = nueva;
        MarcarDuplicadas();
        Avisar(nameof(Pie));
    }

    // ---------- buscar PDF nuevos ----------

    /// <summary>Busca en la carpeta de compras los PDF cuyo MD5 no está registrado, los reconoce y los registra uno a uno.</summary>
    private async Task BuscarPdfNuevosAsync(bool silencioso = false)
    {
        if (Ocupado) return;
        if (TieneCambios && !await GuardarFichaAsync()) return;
        TextoOcupado = "Buscando PDF nuevos…";
        // Progress<T> entrega cada aviso más tarde, en el hilo de la pantalla: uno que llegue después del finally dejaba el texto puesto y la
        // pantalla «ocupada» para siempre (Exportar desactivado). Terminada la búsqueda, los avisos que lleguen se descartan.
        var terminada = false;
        try
        {
            var n = 0;
            var errores = new List<string>();
            var progreso = new Progress<ImportacionPdf>(r =>
            {
                if (terminada) return;
                if (r.Registrada) n++;
                else if (r.Error is { } e) errores.Add($"{Path.GetFileName(r.Ruta)}: {e.Mensaje}");
                TextoOcupado = $"Registrando PDF nuevos… {n} registrados";
            });
            var resultado = await _s.Facturas.ImportarNuevosAsync(_s.Trabajo, progreso);
            if (!resultado.EsCorrecto)
            {
                var e = resultado.Error!;
                if (!silencioso || e.Codigo != "Compras.SinCarpetaDocumentos")
                    _modulo.Dialogos.MostrarErrores("No he podido buscar los PDF nuevos", [e]);
                return;
            }
            var registrados = resultado.Valor.Count(r => r.Registrada);
            var fallidos = resultado.Valor.Where(r => !r.Registrada && r.Error is not null).ToList();
            if (registrados > 0 || !silencioso)
                _modulo.Avisar(registrados == 0 && fallidos.Count == 0 ? "La carpeta no tiene PDF nuevos."
                    : $"{Formatos.Plural(registrados, "PDF nuevo registrado", "PDF nuevos registrados")}{(fallidos.Count > 0 ? $"; {fallidos.Count} no se han podido leer" : "")}.");
            if (fallidos.Count > 0 && !silencioso)
                _modulo.Dialogos.Preguntar("Algunos PDF no se han podido registrar", "Estos PDF siguen en la carpeta y se volverán a intentar la próxima vez.",
                    fallidos.Select(f => $"{Path.GetFileName(f.Ruta)}: {f.Error!.Mensaje}").ToList(), new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
            if (registrados > 0)
            {
                // La importación puede haber dado de alta proveedores (alta automática con la AEAT).
                _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
                await CargarAsync();
            }
            else foreach (var f in _todas) f.ComprobarPdf();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var (causa, accion) = ServicioFacturasCompra.CausaLecturaPdf(ex);
            _modulo.Dialogos.MostrarErrores("No he podido buscar los PDF nuevos", [ErrorDeExcepcion.Explicar(ex, "Compras.BuscarPdfFallo", "No he podido terminar de buscar los PDF nuevos: los que falten se buscarán la próxima vez.", causa, accion)]);
        }
        finally
        {
            terminada = true;
            TextoOcupado = "";
        }
    }

    // ---------- reconocer y probar ----------

    /// <summary>
    /// Vuelve a leer el PDF de la factura activa con las reglas actuales. Fuera del modo prueba vuelca lo leído en la ficha
    /// como cambios sin guardar; en modo prueba solo compara con lo grabado.
    /// </summary>
    private async Task ReconocerDeNuevoAsync()
    {
        if (_activa is null || _ficha is null) return;
        if (Prueba)
        {
            await ProbarAsync(_ficha.Factura, _cargaFicha);
            return;
        }
        TextoOcupado = "Reconociendo el PDF…";
        try
        {
            var ficha = _ficha;
            var (_, leida) = await _s.Facturas.ProbarAsync(_s.Trabajo, _activa.Datos.RutaPdf, altaAutomatica: !ficha.HayProveedor || ficha.ProveedorConOtroNif);
            ficha.AplicarLectura(leida);
            _ = CargarTextosClaveAsync(ficha);
            // Alta automática del proveedor (su razón social de la AEAT está en el PDF): la ficha lo toma.
            if (leida.IdProveedor is int nuevo && !_proveedores.Any(p => p.IdProveedor == nuevo))
            {
                _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
                if (ReferenceEquals(_ficha, ficha)) ficha.ProveedorDadoDeAlta(_proveedores, nuevo, leida.CuentaContableProveedor ?? "");
                _modulo.Avisar($"Proveedor {leida.NombreProveedorAeat} dado de alta como acreedor ({leida.CuentaContableProveedor}): su razón social de la AEAT está en la factura.");
            }
            _ = CargarPuntosPlantillaAsync(_ficha, _cargaFicha, leida);
            _modulo.Avisar("Reconocido de nuevo: revisa los campos y guarda (se guarda solo al cambiar de factura).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var (causa, accion) = ServicioFacturasCompra.CausaLecturaPdf(ex);
            ErrorFicha = ErrorDeExcepcion.Texto(ex, "No he podido leer el PDF.", causa, accion);
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    /// <summary>
    /// «Volver a reconocer» con varias seleccionadas (compras/pantallas 2026-12-06): relee el PDF de cada una sin contabilizar
    /// y guarda lo leído directamente, como al importarla, con las mismas reglas que con una (la cuenta de gasto y el centro ya
    /// elegidos se conservan). Lo leído no está revisado: no quita la marca «Por revisar» ni enseña las plantillas.
    /// </summary>
    private async Task ReconocerVariasAsync()
    {
        if (TieneCambios && !await GuardarFichaAsync()) return;
        var filas = _seleccion.Where(x => !x.Datos.Contabilizada && x.PdfExiste).ToList();
        if (filas.Count == 0) return;
        var saltadas = _seleccion.Count - filas.Count;
        var revisadas = filas.Count(x => x.Datos.Version > 0);
        var mensaje = $"Voy a leer de nuevo el PDF de {Formatos.Plural(filas.Count, "factura", "facturas")} y guardar lo leído." +
            (revisadas > 0 ? $" {Formatos.Plural(revisadas, "ya se había guardado", "ya se habían guardado")} desde aquí: lo corregido a mano en NIF, número, fecha, importes y concepto se sustituye por lo leído." : "") +
            " La cuenta de gasto, el centro de coste, la forma de pago y las notas se conservan." +
            (saltadas > 0 ? $" {Formatos.Plural(saltadas, "seleccionada se salta", "seleccionadas se saltan")} por estar contabilizadas o sin PDF." : "");
        if (_modulo.Dialogos.Preguntar("Volver a reconocer varias facturas", mensaje, null,
                new OpcionMensaje("Volver a reconocer", "Lee de nuevo los PDF y guarda lo leído", Principal: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0) return;
        var hechas = 0;
        var pendientes = new List<string>();
        var altas = new List<string>();
        try
        {
            for (var i = 0; i < filas.Count; i++)
            {
                TextoOcupado = $"Reconociendo {i + 1} de {filas.Count}…";
                var factura = await _s.Facturas.CargarAsync(filas[i].IdRegistro);
                if (factura is null || factura.Contabilizada) continue;
                try
                {
                    var (_, leida) = await _s.Facturas.ProbarAsync(_s.Trabajo, filas[i].Datos.RutaPdf, altaAutomatica: factura.IdProveedor is null && string.IsNullOrWhiteSpace(factura.NifProveedor));
                    if (leida.IdProveedor is int nuevo && !_proveedores.Any(p => p.IdProveedor == nuevo))
                    {
                        _proveedores = await _s.Facturas.ProveedoresAsync(_s.Trabajo);
                        altas.Add($"{leida.NombreProveedorAeat} ({leida.CuentaContableProveedor})");
                    }
                    // La misma ficha que con una sola: así se aplican igual lo leído, la cuenta y el centro ya elegidos y la forma de pago.
                    var ficha = new FichaCompraVM(factura, _proveedores, _cuentasGasto, _centros, _datos, soloLectura: false, tiposIva: _tiposIva, formasPago: _formasPago, tiposRetencion: _tiposRetencion, activosCuentas: _activosCuentas, paraDuplicados: ParaDuplicados());
                    ficha.AplicarLectura(leida);
                    if (leida.IdProveedor is int idNuevo && leida.CuentaContableProveedor is { } cuenta && ficha.ProveedorActual is null)
                        ficha.ProveedorDadoDeAlta(_proveedores, idNuevo, cuenta);
                    var f = ficha.Construir();
                    var r = await _s.Facturas.GuardarAsync(f, revisada: false);
                    if (r.EsCorrecto) { hechas++; ActualizarFila(f); }
                    else pendientes.Add($"{f.Rotulo}: {string.Join(" ", r.Errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje))}");
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos)
                {
                    var (causa, accion) = ServicioFacturasCompra.CausaLecturaPdf(ex);
                    pendientes.Add($"{factura.Rotulo}: {ErrorDeExcepcion.Texto(ex, "no he podido leer el PDF.", causa, accion)}");
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            pendientes.Add("Me he parado por un error: " + ErrorDeExcepcion.Texto(ex, "no he podido seguir reconociendo.", CausaBd, "Pulsa Actualizar (F5) y vuelve a reconocer las que quedan."));
        }
        finally
        {
            TextoOcupado = "";
        }
        var texto = $"{Formatos.Plural(hechas, "factura reconocida y guardada", "facturas reconocidas y guardadas")}." +
            (altas.Count > 0 ? $" Proveedores dados de alta como acreedores: {string.Join(", ", altas)}." : "");
        if (pendientes.Count == 0) _modulo.Avisar(texto);
        else _modulo.Dialogos.Preguntar("Volver a reconocer varias facturas", $"{texto} {Formatos.Plural(pendientes.Count, "no se ha podido", "no se han podido")}:", pendientes,
            new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
        _modulo.FacturaCambiada(this);
        if (_activa is { } activa && filas.Any(x => x.IdRegistro == activa.IdRegistro)) await AbrirFichaAsync(activa, guardarAntes: false);
    }

    /// <summary>Comparación del modo prueba de la factura activa: lo grabado frente a lo leído ahora.</summary>
    public IReadOnlyList<ComparacionCampo> Comparacion { get => _comparacion; private set { if (Fijar(ref _comparacion, value)) Avisar(nameof(HayComparacion), nameof(ResumenComparacion)); } }
    public bool HayComparacion => _comparacion.Count > 0;
    public string ResumenComparacion => _comparacion.Count == 0 ? ""
        : $"{_comparacion.Count(c => c.Igual)} de {_comparacion.Count} campos iguales a lo grabado";

    private async Task ProbarAsync(FacturaCompra grabada, int carga)
    {
        TextoOcupado = "Reconociendo el PDF (no se guarda nada)…";
        try
        {
            var (reconocida, leida) = await _s.Facturas.ProbarAsync(_s.Trabajo, grabada.RutaPdf);
            if (carga != _cargaFicha) return;
            Ficha = new FichaCompraVM(leida, _proveedores, _cuentasGasto, _centros, _datos, soloLectura: true, ConfianzaCampos.DesdeLog(reconocida.Log), _tiposIva, _formasPago, _tiposRetencion);
            Comparacion = ServicioFacturasCompra.Comparar(grabada, leida);
            _ = CargarPuntosPlantillaAsync(Ficha, carga);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (carga == _cargaFicha) ErrorFicha = ErrorDeExcepcion.Texto(ex, "No he podido leer el PDF.", ServicioFacturasCompra.CausaLecturaPdf(ex).Causa, ServicioFacturasCompra.CausaLecturaPdf(ex).Accion);
        }
        finally
        {
            TextoOcupado = "";
        }
    }

    /// <summary>
    /// Modo prueba: reconoce de nuevo los PDF de las facturas de la lista y cuenta, campo a campo, cuántos coinciden con lo
    /// grabado. No guarda nada.
    /// </summary>
    private async Task CompararTodasAsync()
    {
        var filas = Filas.Where(f => f.PdfExiste).ToList();
        if (filas.Count == 0) return;
        var iguales = new Dictionary<string, (int Iguales, int Total)>();
        var errores = 0;
        for (var i = 0; i < filas.Count; i++)
        {
            TextoOcupado = $"Comparando {i + 1} de {filas.Count} (no se guarda nada)…";
            try
            {
                var grabada = await _s.Facturas.CargarAsync(filas[i].IdRegistro);
                if (grabada is null) continue;
                var (_, leida) = await _s.Facturas.ProbarAsync(_s.Trabajo, grabada.RutaPdf);
                foreach (var c in ServicioFacturasCompra.Comparar(grabada, leida).Where(c => !c.SinGrabar))
                {
                    var (ig, tot) = iguales.GetValueOrDefault(c.Campo);
                    iguales[c.Campo] = (ig + (c.Igual ? 1 : 0), tot + 1);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                errores++;
            }
        }
        TextoOcupado = "";
        var detalles = iguales.Select(kv => $"{kv.Key}: {kv.Value.Iguales} de {kv.Value.Total} iguales ({(kv.Value.Total == 0 ? 0 : Math.Round(100m * kv.Value.Iguales / kv.Value.Total, 1))} %)").ToList();
        if (errores > 0) detalles.Add($"{errores} PDF no se han podido leer.");
        _modulo.Dialogos.Preguntar("Comparación con lo grabado",
            $"He reconocido de nuevo {Formatos.Plural(filas.Count, "PDF", "PDF")} de la lista y comparado cada campo con lo grabado. No se ha guardado nada.",
            detalles, new OpcionMensaje("Entendido", "Cierra el resumen", Principal: true));
    }

    // ---------- comandos ----------

    public ICommand BuscarPdfNuevosCommand { get; }
    /// <summary>«Buscar facturas en el correo…» (integraciones/eudora-quickmail): abre Facturas en el correo.</summary>
    public ICommand BuscarEnCorreoCommand { get; }
    public bool HayFacturasCorreo => !Prueba && _modulo.HayFacturasCorreo;
    public ICommand ExportarCommand { get; }
    public ICommand GuardarYExportarCommand { get; }
    public ICommand GuardarYReexportarCommand { get; }
    public ICommand DeshacerExportacionCommand { get; }
    public ICommand ReconocerCommand { get; }
    public ICommand CompararTodasCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand AbrirPdfCommand { get; }
    public ICommand AbrirCarpetaCommand { get; }
    public ICommand CopiarRutaCommand { get; }
    public ICommand SepararCommand { get; }
    public ICommand CambiarCarpetaCommand { get; }
    public ICommand RenombrarCarpetaCommand { get; }
    public ICommand VerRelacionadasCommand { get; }
    public ICommand QuitarRelacionadasCommand { get; }
    public ICommand AbrirProveedorCommand { get; }
    public ICommand AnadirTipoCommand { get; }
    public ICommand QuitarTipoCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand LimpiarFiltrosCommand { get; }
    public ICommand VerPendientesCommand { get; }
    public ICommand VerContabilizadasCommand { get; }
    public ICommand VerTodasCommand { get; }
}
