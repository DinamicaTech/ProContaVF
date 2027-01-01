using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Seguridad.Permisos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Fila del listado: la factura y sus líneas desplegables.</summary>
public sealed class FilaFacturaVM(FilaFactura datos, Func<int, Task<FacturaVenta?>> cargar, SituacionCobro cobro = SituacionCobro.NoAplica) : ModeloVista
{
    private bool _desplegada;
    private IReadOnlyList<LineaDetalle> _lineas = [];

    /// <summary>Líneas desplegadas bajo la fila (solo lectura); se leen al desplegar.</summary>
    public bool Desplegada
    {
        get => _desplegada;
        set
        {
            if (!Fijar(ref _desplegada, value) || !value || _lineas.Count > 0) return;
            _ = LeerLineasAsync();
        }
    }

    public IReadOnlyList<LineaDetalle> Lineas { get => _lineas; private set => Fijar(ref _lineas, value); }

    private async Task LeerLineasAsync()
    {
        if (await cargar(Datos.IdFactura) is { } f) Lineas = f.Lineas.Select(l => new LineaDetalle(l)).ToList();
    }

    public FilaFactura Datos { get; } = datos;

    public string Numero => Datos.Rotulo;
    public string Fecha => Datos.FechaFactura is { } f ? Formatos.Fecha(f) : "";
    public DateTime? FechaOrden => Datos.FechaFactura;
    public string Cliente => Datos.Cliente;
    public string? Nif => Datos.Nif;
    public string Descripcion => Datos.Descripcion;
    public string Serie => Datos.PrefijoSerie ?? "";
    public decimal Base => Datos.BaseImponible;
    public decimal Total => Datos.ImporteTotal;
    public string TextoBase => Formatos.Importe(Datos.BaseImponible);
    public string TextoTotal => Formatos.Importe(Datos.ImporteTotal);
    public string Estado => Datos.TextoEstado;
    public string VeriFactu => Datos.TextoVeriFactu;
    public string Origen => Datos.Origen;
    /// <summary>Forma de pago de la factura («Recibo domiciliado», «Transferencia»…) o «—» si no tiene.</summary>
    public string FormaPago => string.IsNullOrWhiteSpace(Datos.FormaPago) ? "—" : Datos.FormaPago;
    /// <summary>Día de pago de la factura, vacío si no tiene.</summary>
    public string DiaPago => Datos.DiaPago?.ToString(Formatos.Cultura) ?? "";

    /// <summary>Situación de cobro según la conciliación bancaria (solo en la pestaña Ventas de la ficha del tercero).</summary>
    public SituacionCobro SituacionCobro { get; } = cobro;
    public string Cobro => CobroFactura.Texto(SituacionCobro);

    /// <summary>Clave de la columna Programada (código de la programada) para la pestaña Ventas del tercero.</summary>
    public string Programada => Datos.IdFacturaProgramada is int p ? FacturaProgramada.RotuloDe(p) : "";
    public string Asiento => Datos.EsBorrador ? "" : Datos.IdAsientoContable is null ? "Sin asiento" : "Contabilizada";
    public bool SinAsiento => !Datos.EsBorrador && Datos.IdAsientoContable is null;
    public bool ConAsiento => !Datos.EsBorrador && Datos.IdAsientoContable is not null;
    public string? Relacion => Datos.NumeroRectificada is { } o ? $"Rectifica a {o}" + (Datos.MotivoRectificacion is { } m ? $" · Motivo: {m}" : "")
        : Datos.NumeroRectificativa is { } r ? $"Rectificada por {r}" : null;
}

/// <summary>Opción de un filtro desplegable.</summary>
public sealed record OpcionFiltro(string Texto, string? Valor)
{
    public override string ToString() => Texto;
}

/// <summary>
/// Pantalla Facturas (facturacion/pantallas): listado filtrable con selección múltiple y detalle de la fila activa. Las
/// acciones sobre las seleccionadas están en el menú contextual: Abrir, Programar y Rectificar son de una sola factura; las
/// demás actúan sobre las seleccionadas a las que les correspondan. En la cabecera, «Nueva factura» y los accesos rápidos
/// al trabajo pendiente (borradores y validadas sin asiento); un lote recién creado se ve filtrado por sus facturas.
/// </summary>
public sealed class ListadoFacturasVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloFacturacion _modulo;
    private readonly ServiciosFacturacion _s;
    private List<FilaFacturaVM> _todas = [];
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private FilaFacturaVM? _activa;
    private FacturaVenta? _detalle;
    private string _texto = "";
    private OpcionFiltro _filtroEstado, _filtroVeriFactu, _filtroSerie, _filtroOrigen;
    private string _desde = "", _hasta = "";
    private bool _puedeEditar, _puedeValidar, _puedeRectificar;
    private int _cargas;
    private int? _filtroProgramada;
    private IReadOnlySet<int>? _conjunto;
    private string? _rotuloConjunto;
    private int _vistaRapida;
    private IReadOnlySet<int> _programadasConEnvio = new HashSet<int>();
    private IReadOnlyList<FilaFacturaVM> _seleccion = [];
    private bool _veriFactuActivo;
    private readonly FuenteVentasTercero? _tercero;
    private Func<FilaFactura, bool>? _periodo;

    internal ListadoFacturasVM(ModuloFacturacion modulo) : this(modulo, null) { }

    /// <summary>
    /// Con <paramref name="tercero"/>, las facturas de un cliente en todos los ejercicios para la pestaña Ventas de su ficha
    /// (terceros/pantallas 2026-12-01): mismas acciones, pero sin detalle ni fila activa por defecto (las acciones actúan
    /// solo sobre lo seleccionado).
    /// </summary>
    internal ListadoFacturasVM(ModuloFacturacion modulo, FuenteVentasTercero? tercero)
    {
        _modulo = modulo;
        _tercero = tercero;
        _s = modulo.Servicios;
        OpcionesEstado =
        [
            new("Todos los estados", null), new("Borrador", nameof(EstadoFactura.Borrador)), new("Validada", nameof(EstadoFactura.Validada)),
            new("Rectificación pendiente", nameof(EstadoFactura.RectificacionPendiente)), new("Rectificada", nameof(EstadoFactura.Rectificada))
        ];
        OpcionesVeriFactu = [new("VeriFactu: todas", null), new("No aplica", "No aplica"), new("Sin VeriFactu", "Sin VeriFactu"), new("Pendiente", "Pendiente"), new("Aceptada", "Aceptada")];
        OpcionesOrigen = [new("Todos los orígenes", null), new("Manual", "Manual"), new("Programada", "Programada"), new("Venta", "Venta"), new("Rectificativa", "Rectificativa")];
        OpcionesSerie.Add(new("Todas las series", null));
        _filtroEstado = OpcionesEstado[0];
        _filtroVeriFactu = OpcionesVeriFactu[0];
        _filtroOrigen = OpcionesOrigen[0];
        _filtroSerie = OpcionesSerie[0];

        NuevaCommand = new ComandoDelegado(() => { if (_tercero is { IdCliente: int c }) _modulo.NuevaFactura(c); else _modulo.NuevaFactura(); },
            () => _puedeEditar && (_tercero is null || _tercero.IdCliente is not null));
        AbrirCommand = new ComandoDelegado(() => { if (Ambito.Count == 1) _modulo.AbrirFactura(Ambito[0].Datos.IdFactura); }, () => Ambito.Count == 1);
        ValidarCommand = new ComandoDelegado(() => _ = ValidarAsync(), () => _puedeValidar && Ambito.Any(f => f.Datos.EsBorrador));
        ContabilizarCommand = new ComandoDelegado(() => _ = ContabilizarAsync(), () => _puedeValidar && Ambito.Any(f => f.SinAsiento));
        DeshacerExportacionCommand = new ComandoDelegado(() => _ = DeshacerExportacionAsync(), () => _puedeValidar && Ambito.Any(f => f.ConAsiento));
        DuplicarCommand = new ComandoDelegado(() => _ = DuplicarAsync(), () => _puedeEditar && Ambito.Count > 0);
        RectificarCommand = new ComandoDelegado(() => _ = RectificarAsync(), () => _puedeRectificar && Ambito is [{ Datos: { Estado: EstadoFactura.Validada, EsRectificativa: false } }]);
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => _puedeEditar && Ambito.Any(Eliminable));
        EliminarValidadaCommand = new ComandoDelegado(() => _ = EliminarValidadaAsync(), () => _puedeEditar && _puedeRectificar && Ambito.Any(EsNumerada));
        VolverABorradorCommand = new ComandoDelegado(() => _ = VolverABorradorAsync(), () => _puedeValidar && Ambito is [{ Datos.Estado: EstadoFactura.PendienteValidar }]);
        PdfCommand = new ComandoDelegado(() => _ = PdfAsync(false), () => Ambito.Count > 0);
        RegenerarPdfCommand = new ComandoDelegado(() => _ = PdfAsync(true), () => _puedeEditar && Ambito.Any(f => !f.Datos.EsBorrador));
        EnviarCorreoCommand = new ComandoDelegado(() => _ = EnviarCorreoAsync(), () => _modulo.Correo is not null && Ambito.Any(f => !f.Datos.EsBorrador));
        EnviarWhatsAppCommand = new ComandoDelegado(() => _ = EnviarWhatsAppAsync(),
            () => _modulo.WhatsApp is not null && Ambito.Count == 1 && Ambito[0] is { Datos.EsBorrador: false } f && f.Datos.Estado != EstadoFactura.PendienteValidar);
        VerCorreoCommand = new ComandoDelegado(() => { if (Ambito is [var f]) _modulo.Correo?.AbrirRegistro("Factura", f.Datos.IdFactura, f.Numero); },
            () => _modulo.Correo is not null && Ambito.Count == 1);
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(_activa?.Datos.IdFactura));
        LimpiarFiltrosCommand = new ComandoDelegado(LimpiarFiltros, () => HayFiltros);

        VerTodasCommand = new ComandoDelegado(() => FiltrarPorProgramada(null), () => HayFiltroProgramada);
        VistaRapidaCommand = new ComandoDelegado(p => VistaRapida = (p as string) switch { "Borradores" => 1, "SinAsiento" => 2, _ => 0 });
        ProgramarCommand = new ComandoDelegado(() => { if (Ambito.Count == 1) _modulo.ProgramarDesde(Ambito[0].Datos.IdFactura); }, () => _puedeEditar && Ambito.Count == 1);
    }

    // ---------- pestaña ----------

    public string Titulo => "Facturas de venta";
    public string Ayuda => $"Facturas y borradores de {_s.RazonSocial} en {_s.Trabajo.Ejercicio}";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaListadoFacturas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.ListadoCerrado();

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? (_tercero is null ? "Aún no hay facturas en este ejercicio" : "Este cliente aún no tiene facturas") : "Ninguna factura cumple los filtros",
        EstadoVista.Error => "No he podido leer las facturas",
        EstadoVista.Cargando => "Leyendo facturas…",
        _ => ""
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => _puedeEditar ? "Nueva factura" : null,
        EstadoVista.Vacio => "Quitar filtros",
        EstadoVista.Error => "Reintentar",
        _ => null
    };
    public ICommand? ComandoEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => NuevaCommand,
        EstadoVista.Vacio => LimpiarFiltrosCommand,
        EstadoVista.Error => RefrescarCommand,
        _ => null
    };

    // ---------- filtros ----------

    public IReadOnlyList<OpcionFiltro> OpcionesEstado { get; }
    public IReadOnlyList<OpcionFiltro> OpcionesVeriFactu { get; }
    public IReadOnlyList<OpcionFiltro> OpcionesOrigen { get; }
    public ObservableCollection<OpcionFiltro> OpcionesSerie { get; } = [];

    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public OpcionFiltro FiltroEstado { get => _filtroEstado; set { if (value is not null && Fijar(ref _filtroEstado, value)) Filtrar(); } }
    public OpcionFiltro FiltroVeriFactu { get => _filtroVeriFactu; set { if (value is not null && Fijar(ref _filtroVeriFactu, value)) Filtrar(); } }
    public OpcionFiltro FiltroSerie { get => _filtroSerie; set { if (value is not null && Fijar(ref _filtroSerie, value)) Filtrar(); } }
    public OpcionFiltro FiltroOrigen { get => _filtroOrigen; set { if (value is not null && Fijar(ref _filtroOrigen, value)) Filtrar(); } }

    public string Desde
    {
        get => _desde;
        set { _desde = value ?? ""; Avisar(); Avisar(nameof(ErrorFechas)); Filtrar(); }
    }

    public string Hasta
    {
        get => _hasta;
        set { _hasta = value ?? ""; Avisar(); Avisar(nameof(ErrorFechas)); Filtrar(); }
    }

    public string? ErrorFechas =>
        !VistaModelos.Texto.LeerFecha(_desde, out _) || !VistaModelos.Texto.LeerFecha(_hasta, out _) ? "Escribe las fechas como día/mes/año (por ejemplo 1/3/2027)." : null;

    public bool HayFiltros => _texto.Length > 0 || _filtroProgramada is not null || _conjunto is not null || _vistaRapida != 0 || _filtroEstado.Valor is not null || _filtroVeriFactu.Valor is not null || _filtroSerie.Valor is not null
                              || _filtroOrigen.Valor is not null || _desde.Length > 0 || _hasta.Length > 0;

    private void LimpiarFiltros()
    {
        _texto = ""; _desde = ""; _hasta = "";
        _filtroProgramada = null;
        _conjunto = null;
        _rotuloConjunto = null;
        _vistaRapida = 0;
        _filtroEstado = OpcionesEstado[0];
        _filtroVeriFactu = OpcionesVeriFactu[0];
        _filtroSerie = OpcionesSerie[0];
        _filtroOrigen = OpcionesOrigen[0];
        Avisar(nameof(Texto), nameof(Desde), nameof(Hasta), nameof(FiltroEstado), nameof(FiltroVeriFactu), nameof(FiltroSerie), nameof(FiltroOrigen), nameof(ErrorFechas),
            nameof(FiltroProgramada), nameof(HayFiltroProgramada), nameof(VistaTodas), nameof(VistaBorradores), nameof(VistaSinAsiento));
        Filtrar();
    }

    // ---------- accesos rápidos al trabajo pendiente ----------

    /// <summary>0 todas, 1 solo los borradores (por validar), 2 solo las validadas sin asiento (por contabilizar).</summary>
    private int VistaRapida
    {
        get => _vistaRapida;
        set
        {
            if (_vistaRapida == value) return;
            _vistaRapida = value;
            Avisar(nameof(VistaTodas), nameof(VistaBorradores), nameof(VistaSinAsiento));
            Filtrar();
        }
    }

    public bool VistaTodas => _vistaRapida == 0;
    public bool VistaBorradores => _vistaRapida == 1;
    public bool VistaSinAsiento => _vistaRapida == 2;
    public string TextoVistaBorradores => $"Borradores ({_todas.Count(f => f.Datos.EsBorrador)})";
    public string TextoVistaSinAsiento => $"Sin asiento ({_todas.Count(f => f.SinAsiento)})";
    public ICommand VistaRapidaCommand { get; }

    private bool Cumple(FilaFacturaVM f)
    {
        var d = f.Datos;
        if (_filtroProgramada is int p && d.IdFacturaProgramada != p) return false;
        if (_periodo is not null && !_periodo(d)) return false;
        if (_conjunto is not null && !_conjunto.Contains(d.IdFactura)) return false;
        if (_vistaRapida == 1 && !d.EsBorrador) return false;
        if (_vistaRapida == 2 && !f.SinAsiento) return false;
        if (!d.Contiene(_texto)) return false;
        if (_filtroEstado.Valor is { } e && d.Estado.ToString() != e) return false;
        if (_filtroVeriFactu.Valor is { } v && d.TextoVeriFactu != v) return false;
        if (_filtroSerie.Valor is { } s && f.Serie != s) return false;
        if (_filtroOrigen.Valor is { } o && f.Origen != o) return false;
        if (VistaModelos.Texto.LeerFecha(_desde, out var desde) && desde is { } dd && (d.FechaFactura is null || d.FechaFactura.Value.Date < dd)) return false;
        if (VistaModelos.Texto.LeerFecha(_hasta, out var hasta) && hasta is { } hh && (d.FechaFactura is null || d.FechaFactura.Value.Date > hh)) return false;
        return true;
    }

    private void Filtrar()
    {
        var id = _activa?.Datos.IdFactura;
        Filas.Clear();
        foreach (var f in _todas.Where(Cumple)) Filas.Add(f);
        Activa = _tercero is not null ? null : Filas.FirstOrDefault(f => f.Datos.IdFactura == id) ?? Filas.FirstOrDefault();
        Estado = _todas.Count == 0 || Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0 ? "Crea la primera con «Nueva factura»."
            : _tercero is not null ? "Elige otros ejercicios o quita el filtro para ver más facturas." : "Cambia o quita los filtros para ver más facturas.";
        Avisar(nameof(HayFiltros), nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado), nameof(TextoVistaBorradores), nameof(TextoVistaSinAsiento));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- filtro por programada o por un lote recién creado ----------

    /// <summary>Aviso del filtro puesto desde otra pantalla: las facturas de una programada («Ver sus facturas») o las de un lote recién creado.</summary>
    public string? FiltroProgramada => _rotuloConjunto ?? (_filtroProgramada is int id ? $"Solo las facturas de {FacturaProgramada.RotuloDe(id)}" : null);
    public bool HayFiltroProgramada => _filtroProgramada is not null || _conjunto is not null;

    /// <summary>Filtra por una programada («Ver sus facturas» de Facturas programadas), o quita el filtro (también el de un lote) con null.</summary>
    internal void FiltrarPorProgramada(int? id)
    {
        _filtroProgramada = id;
        _conjunto = null;
        _rotuloConjunto = null;
        Avisar(nameof(FiltroProgramada), nameof(HayFiltroProgramada));
        Filtrar();
    }

    /// <summary>Filtro de ejercicios de la pestaña Ventas del tercero (null, todos); los borradores sin fecha siempre se ven.</summary>
    internal void FiltrarPorPeriodo(Func<FilaFactura, bool>? periodo)
    {
        _periodo = periodo;
        Filtrar();
    }

    /// <summary>
    /// Deja a la vista solo unas facturas concretas, con su rótulo: las de un lote de programadas o las creadas por
    /// «Facturar todo» de ventas. Quita los demás filtros para que se vean todas; «Ver todas» lo quita.
    /// </summary>
    internal void FiltrarPorConjunto(string rotulo, IReadOnlySet<int> idsFactura)
    {
        LimpiarFiltros();
        _conjunto = idsFactura;
        _rotuloConjunto = rotulo;
        Avisar(nameof(FiltroProgramada), nameof(HayFiltroProgramada));
        Filtrar();
    }

    // ---------- filas, activa, selección y ámbito ----------

    public ObservableCollection<FilaFacturaVM> Filas { get; } = [];

    /// <summary>Fila activa: la que se ve en el detalle (barra naranja en la maqueta).</summary>
    public FilaFacturaVM? Activa
    {
        get => _activa;
        set
        {
            if (!Fijar(ref _activa, value)) return;
            Avisar(nameof(HayActiva), nameof(AvisoSeleccion), nameof(TextoPdf), nameof(TextoRegenerarPdf), nameof(TextoEnviarCorreo));
            if (_tercero is null) _ = CargarDetalleAsync(value);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool HayActiva => _activa is not null;

    /// <summary>Selección de la tabla (la mantiene la vista): el ámbito de las acciones del menú contextual.</summary>
    public void CambiarSeleccion(IReadOnlyList<FilaFacturaVM> seleccion)
    {
        _seleccion = seleccion;
        Avisar(nameof(Pie), nameof(AvisoSeleccion), nameof(TextoValidar), nameof(TextoContabilizar), nameof(TextoDeshacerExportacion),nameof(TextoDuplicar), nameof(TextoEliminar), nameof(TextoEliminarValidada), nameof(TextoEnviarCorreo), nameof(TextoEnviarVeriFactu), nameof(TextoPdf), nameof(TextoRegenerarPdf));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Ámbito de las acciones: las seleccionadas (nunca hay filas seleccionadas que no se vean) o, si no hay, la activa.</summary>
    public IReadOnlyList<FilaFacturaVM> Ambito => _seleccion.Count > 0 || _tercero is not null ? _seleccion : _activa is null ? [] : [_activa];

    private static string ConCuenta(string texto, int n) => n > 1 ? $"{texto} ({n})" : texto;
    public string TextoValidar => ConCuenta("Validar…", Ambito.Count(f => f.Datos.EsBorrador));
    public string TextoContabilizar => ConCuenta("Contabilizar", Ambito.Count(f => f.SinAsiento));
    public string TextoDeshacerExportacion => ConCuenta("Deshacer exportación contable", Ambito.Count(f => f.ConAsiento));
    public string TextoPdf => Ambito.All(f => f.Datos.EsBorrador) ? ConCuenta("Proforma en PDF", Ambito.Count) : ConCuenta("PDF", Ambito.Count);
    public string TextoRegenerarPdf => ConCuenta("Regenerar PDF", Ambito.Count(f => !f.Datos.EsBorrador));

    /// <summary>Parámetro general «Activar VeriFactu»: desactivado, lo de VeriFactu no se ve.</summary>
    public bool VeriFactuActivo { get => _veriFactuActivo; private set => Fijar(ref _veriFactuActivo, value); }
    public string TextoDuplicar => ConCuenta("Duplicar", Ambito.Count);
    public string TextoEliminar => ConCuenta("Eliminar borrador", Ambito.Count(Eliminable));

    public string TextoEliminarValidada => ConCuenta("Eliminar factura…", Ambito.Count(EsNumerada));
    private static bool EsNumerada(FilaFacturaVM f) => !f.Datos.EsBorrador;

    /// <summary>Un borrador sin número: el que ya tiene número (pendiente devuelta a borrador) no se borra, dejaría un hueco en la serie.</summary>
    private static bool Eliminable(FilaFacturaVM f) => f.Datos.EsBorrador && f.Datos.NumeroFactura is null;

    /// <summary>Con varias seleccionadas, deja claro de cuál es el detalle.</summary>
    public string? AvisoSeleccion => _seleccion.Count > 1 && _activa is not null ? $"{_seleccion.Count} facturas seleccionadas. El detalle es de {_activa.Numero}." : null;

    public string Pie
    {
        get
        {
            var total = Filas.Sum(f => f.Total);
            var texto = $"{Formatos.Plural(Filas.Count, "factura", "facturas")} · base {Formatos.Importe(Filas.Sum(f => f.Base))} · total {Formatos.Importe(total)}";
            if (Filas.Count != _todas.Count) texto += $" (de {Formatos.Recuento(_todas.Count)})";
            return _seleccion.Count > 1 ? $"{texto} · {_seleccion.Count} seleccionadas · {Formatos.Importe(_seleccion.Sum(f => f.Total))}" : texto;
        }
    }

    // ---------- detalle ----------

    public FacturaVenta? Detalle { get => _detalle; private set { if (Fijar(ref _detalle, value)) AvisarDetalle(); } }
    public bool HayDetalle => _detalle is not null;
    public string DetalleTitulo => _detalle?.Rotulo ?? "";
    public string DetalleEstado => _detalle is null ? "" : TextosEstado.Texto(_detalle.Estado);
    public string DetalleCliente => _detalle is null ? "" : _detalle.Cliente.EstaVacia ? _activa?.Cliente ?? "" : _detalle.Cliente.NombreVisible;
    public string DetalleNif => _detalle?.Cliente.Nif ?? _activa?.Nif ?? "";
    public string DetalleDomicilio => _detalle?.Cliente.DomicilioEnUnaLinea ?? "";
    public string DetalleFechas => _detalle is null ? "" :
        string.Join(" · ", new[]
        {
            _detalle.FechaFactura is { } f ? $"Fecha {Formatos.Fecha(f)}" : "Sin fecha",
            _detalle.FechaInicioValidez is { } d && _detalle.FechaFinValidez is { } h ? $"Periodo {Formatos.Fecha(d)} – {Formatos.Fecha(h)}" : null,
            _detalle.TipoFactura
        }.Where(x => x is not null));
    public string DetalleDescripcion => _detalle?.Descripcion ?? "";
    public string? DetalleNotas => string.IsNullOrWhiteSpace(_detalle?.NotasInternas) ? null : _detalle!.NotasInternas;
    public string? DetalleRelacion => _activa?.Relacion;
    public IReadOnlyList<LineaDetalle> DetalleLineas => _detalle?.Lineas.Select(l => new LineaDetalle(l)).ToList() ?? [];
    public string DetalleBase => _detalle is null ? "" : Formatos.Importe(_detalle.Totales.BaseImponible.Valor);
    public string DetalleIva => _detalle is null ? "" : Formatos.Importe(_detalle.Totales.Iva.Valor);

    /// <summary>Una fila de IVA por cada tipo de la factura («IVA 21 %»), con su cuota; «IVA» si no hay líneas con IVA.</summary>
    public IReadOnlyList<FilaResumen> DetalleIvas
    {
        get
        {
            if (_detalle is null) return [];
            var filas = CalculoFactura.Desglose(_detalle.Lineas)
                .Select(d => new FilaResumen($"IVA {VistaModelos.Texto.Porcentaje(d.TipoIva)} %", Formatos.Importe((d.CuotaIva + d.CuotaRecargo).Valor))).ToList();
            return filas.Count > 0 ? filas : [new FilaResumen("IVA", DetalleIva)];
        }
    }

    public string DetalleTextoRetencion => _detalle is { TipoRetencion: > 0m } d ? $"Retención {VistaModelos.Texto.Porcentaje(d.TipoRetencion)} %" : "Retención";
    public string DetalleRetencion => _detalle is null ? "" : Formatos.Importe(-_detalle.Totales.Retencion.Valor);
    public string DetalleTotal => _detalle is null ? "" : Formatos.Importe(_detalle.Totales.ImporteTotal.Valor);
    public string DetalleAsiento => _detalle is null ? "" : _detalle.EsBorrador ? "Se generará al validar" : _detalle.IdAsientoContable is int a ? $"Asiento generado (id {a})" : "Sin asiento: usa «Contabilizar»";
    public IReadOnlyList<string> DetalleHistorial => _detalle?.LineasHistorial.Reverse().Take(8).ToList() ?? [];

    private void AvisarDetalle() =>
        Avisar(nameof(HayDetalle), nameof(DetalleTitulo), nameof(DetalleEstado), nameof(DetalleCliente), nameof(DetalleNif), nameof(DetalleDomicilio), nameof(DetalleFechas),
            nameof(DetalleDescripcion), nameof(DetalleNotas), nameof(DetalleRelacion), nameof(DetalleLineas), nameof(DetalleBase), nameof(DetalleIva), nameof(DetalleIvas), nameof(DetalleTextoRetencion), nameof(DetalleRetencion),
            nameof(DetalleTotal), nameof(DetalleAsiento), nameof(DetalleHistorial));

    private async Task CargarDetalleAsync(FilaFacturaVM? fila)
    {
        if (fila is null) { Detalle = null; return; }
        var f = await _s.Facturas.ObtenerAsync(fila.Datos.IdFactura);
        if (ReferenceEquals(_activa, fila)) Detalle = f;
    }

    // ---------- carga ----------

    public async Task CargarAsync(int? idActiva = null)
    {
        var carga = ++_cargas;
        if (_todas.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            _puedeEditar = await _s.Facturas.PuedeAsync(Acciones.FacturasEditar);
            _puedeValidar = await _s.Facturas.PuedeAsync(Acciones.FacturasValidar);
            _puedeRectificar = await _s.Facturas.PuedeAsync(Acciones.FacturasRectificar);
            VeriFactuActivo = await _s.Facturas.VeriFactuActivoAsync();
            IReadOnlyList<FilaFactura> filas;
            IReadOnlyDictionary<int, SituacionCobro> cobros = new Dictionary<int, SituacionCobro>();
            if (_tercero is not null) (filas, cobros) = await _tercero.LeerAsync();
            else filas = await _s.Consulta.ListarAsync(_s.Trabajo.IdSociedadEjercicio);
            // Programadas que piden enviar la factura por correo: al validar sus borradores se ofrece enviarlos en el mismo paso.
            var conEnvio = (await _s.Programadas.ListarAsync(_s.Trabajo.IdSociedad)).Where(p => p.EnviarPorEmail).Select(p => p.IdFacturaProgramada).ToHashSet();
            if (carga != _cargas) return;
            _programadasConEnvio = conEnvio;
            var activa = idActiva ?? _activa?.Datos.IdFactura;
            _todas = filas.Select(f => new FilaFacturaVM(f, _s.Facturas.ObtenerAsync, cobros.GetValueOrDefault(f.IdFactura))).ToList();
            var seriePrevia = _filtroSerie.Valor;
            OpcionesSerie.Clear();
            OpcionesSerie.Add(new("Todas las series", null));
            foreach (var p in _todas.Select(f => f.Serie).Where(p => p.Length > 0).Distinct().Order(StringComparer.Ordinal)) OpcionesSerie.Add(new(p, p));
            _filtroSerie = OpcionesSerie.FirstOrDefault(o => o.Valor == seriePrevia) ?? OpcionesSerie[0];
            Avisar(nameof(FiltroSerie));
            _activa = null;
            Filtrar();
            if (_tercero is not null) _tercero.Leidas?.Invoke();
            else if (activa is int id && Filas.FirstOrDefault(f => f.Datos.IdFactura == id) is { } fila) Activa = fila;
            else _ = CargarDetalleAsync(_activa);
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer las facturas del ejercicio.",
                "La base de datos no está disponible ahora o ha fallado algo inesperado al leerla.", "Pulsa «Reintentar»; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
        }
    }

    // ---------- acciones ----------

    public ICommand NuevaCommand { get; }
    public ICommand AbrirCommand { get; }
    public ICommand ValidarCommand { get; }
    public ICommand ContabilizarCommand { get; }
    public ICommand DeshacerExportacionCommand { get; }
    public ICommand DuplicarCommand { get; }
    public ICommand RectificarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand EliminarValidadaCommand { get; }
    public ICommand PdfCommand { get; }
    public ICommand RegenerarPdfCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand LimpiarFiltrosCommand { get; }

    /// <summary>«Enviar pendientes a VeriFactu»: las facturas seleccionadas pendientes de validar (numeradas y sin aceptar por la AEAT).</summary>
    public string TextoEnviarVeriFactu => ConCuenta("Enviar pendientes a VeriFactu", Ambito.Count(f => f.Datos.Estado == EstadoFactura.PendienteValidar));
    public ICommand EnviarVeriFactuCommand => _enviarVeriFactu ??= new ComandoDelegado(() => _ = EnviarVeriFactuAsync(), () => VeriFactuActivo && Ambito.Any(f => f.Datos.Estado == EstadoFactura.PendienteValidar));
    private ICommand? _enviarVeriFactu;
    public ICommand VolverABorradorCommand { get; }

    /// <summary>«Volver a borrador…» de una pendiente: consulta a la AEAT y, si no la tiene, la deja en borrador con su número y su fecha.</summary>
    private async Task VolverABorradorAsync()
    {
        if (Ambito is not [var fila]) return;
        if (_modulo.Dialogos.Preguntar($"Volver a borrador {fila.Numero}",
                "Antes de abrirla para corregirla pregunto a la AEAT si ya tiene esta factura. Si la tiene aceptada, queda validada y no vuelve a borrador; si no contesta, sigue pendiente. Si vuelve, conserva su número y su fecha.",
                null,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true),
                new OpcionMensaje("Consultar y volver a borrador", "Consulta a la AEAT y, si no la tiene, la deja en borrador", Principal: true)) != 1) return;
        var r = await _s.Facturas.VolverABorradorAsync(fila.Datos.IdFactura, _s.Actor);
        await CargarAsync(fila.Datos.IdFactura);
        if (!r.EsCorrecto) { Error("No ha vuelto a borrador", r.Errores); return; }
        _modulo.FacturaCambiada(fila.Datos.IdFactura);
        if (r.Valor.Desenlace == DesenlaceVolverABorrador.Borrador)
        {
            if (_modulo.Dialogos.Preguntar($"{fila.Numero} en borrador", r.Valor.Mensaje, null,
                    new OpcionMensaje("Cerrar", "Se queda en el listado", Cancelar: true),
                    new OpcionMensaje("Abrir para corregirla", "Abre la factura en borrador", Principal: true)) == 1)
                _modulo.AbrirFactura(fila.Datos.IdFactura);
        }
        else
            _modulo.Dialogos.Preguntar(r.Valor.Desenlace == DesenlaceVolverABorrador.Validada ? $"{fila.Numero} validada" : $"{fila.Numero} sigue pendiente", r.Valor.Mensaje, null,
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
    }

    /// <summary>Envía a la AEAT, una tras otra, las pendientes seleccionadas; un rechazo no detiene las demás. Al final, el resumen.</summary>
    private async Task EnviarVeriFactuAsync()
    {
        // En orden de número: la cadena de la AEAT y el orden de fechas de la serie siguen la numeración.
        var pendientes = Ambito.Where(f => f.Datos.Estado == EstadoFactura.PendienteValidar).OrderBy(f => f.Datos.NumeroFactura, StringComparer.Ordinal).ToList();
        var correctas = new List<string>();
        var problemas = new List<string>();
        // Las aceptadas que vienen de una programada con «Enviar por correo» no se enviaron al validarlas (facturacion/verifactu/pdf-qr, P2).
        var conEnvio = new List<(int IdFactura, string Rotulo)>();
        // Aviso de espera con el contador (usabilidad/splash-screen, fase 2): la respuesta de la AEAT no congela la ventana.
        using (var proceso = ProConta.UI.Base.Espera.VigilanteEsperas.Proceso("Enviando facturas a VeriFactu", pendientes.Count, "Factura", "Enviar a VeriFactu"))
        {
            var n = 0;
            foreach (var b in pendientes)
            {
                proceso.Elemento(++n, b.Numero);
                proceso.Paso("Esperando respuesta de la AEAT");
                var r = await _s.Facturas.EnviarAVeriFactuAsync(b.Datos.IdFactura, _s.Actor);
                Anotar(b, r, correctas, problemas);
                if (r.Validada && !r.PendienteAeat && _modulo.Correo is not null && b.Datos.IdFacturaProgramada is int p && _programadasConEnvio.Contains(p))
                    conEnvio.Add((r.Factura!.IdFactura, r.Factura.NumeroFactura!));
            }
            proceso.Paso("Actualizando la lista");
            await CargarAsync(_activa?.Datos.IdFactura);
        }
        Informar(correctas.Count == 1 ? $"Aceptada por la AEAT {correctas[0]}" : $"{Formatos.Plural(correctas.Count, "factura aceptada", "facturas aceptadas")} por la AEAT", correctas, problemas);
        await OfrecerCorreoAceptadasAsync(conEnvio);
    }

    /// <summary>
    /// Tras la aceptación de la AEAT, ofrece enviar por correo las facturas de programadas que piden «Enviar por correo»: al validarlas se
    /// quedaron pendientes y no se enviaron (facturacion/verifactu/pdf-qr, P2).
    /// </summary>
    private async Task OfrecerCorreoAceptadasAsync(IReadOnlyList<(int IdFactura, string Rotulo)> aceptadas)
    {
        if (aceptadas.Count == 0 || _modulo.Correo is null) return;
        if (_modulo.Dialogos.Preguntar(aceptadas.Count == 1 ? $"Enviar {aceptadas[0].Rotulo} por correo" : $"Enviar {aceptadas.Count} facturas por correo",
                $"{Formatos.Plural(aceptadas.Count, "viene de una programada que pide", "vienen de programadas que piden")} enviar la factura por correo. Al validarla{(aceptadas.Count == 1 ? "" : "s")} se quedaron pendientes de la AEAT y no se enviaron; ahora ya llevan el QR.",
                aceptadas.Select(a => a.Rotulo).ToList(),
                new OpcionMensaje("Ahora no", "No envía nada; puedes enviarlas después con «Enviar por correo…»", Cancelar: true),
                new OpcionMensaje(ConCuenta("Enviar por correo", aceptadas.Count), "Envía cada factura con su PDF a los emails del cliente", Principal: true)) != 1) return;
        try
        {
            await _modulo.EnviarPorCorreoAsync(aceptadas, $"Facturas aceptadas por la AEAT · envío de {aceptadas.Count}");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido enviar", [ModuloFacturacion.ErrorEnvioCorreo(ex, "Las facturas están validadas, pero ha fallado el envío por correo.")]);
        }
    }
    public ICommand EnviarCorreoCommand { get; }
    public ICommand VerCorreoCommand { get; }

    /// <summary>«Enviar por WhatsApp…» de una factura validada (integraciones/whatsapp E4); solo con WhatsApp activo y una seleccionada.</summary>
    public ICommand EnviarWhatsAppCommand { get; }
    public bool WhatsAppActivo => _modulo.WhatsApp is not null;

    private async Task EnviarWhatsAppAsync()
    {
        if (Ambito.Count != 1) return;
        try { await _modulo.EnviarPorWhatsAppAsync(Ambito[0].Datos.IdFactura, _modulo.Servicios.Actor); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido enviar por WhatsApp", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "WhatsApp.EnvioFallido", "Ha fallado el envío por WhatsApp.",
                "No he podido leer la factura o su PDF.", "Vuelve a pulsar «Enviar por WhatsApp…»; si sigue, copia este mensaje para consultarlo.")]);
        }
    }
    public string TextoEnviarCorreo => ConCuenta("Enviar por correo…", Ambito.Count(f => !f.Datos.EsBorrador && f.Datos.Estado != EstadoFactura.PendienteValidar));

    /// <summary>
    /// «Enviar por correo…»: una validada abre el compositor; varias se envían en un lote con resumen al final. Las pendientes de la AEAT
    /// se quedan fuera, con su motivo (facturacion/verifactu/pdf-qr).
    /// </summary>
    private async Task EnviarCorreoAsync()
    {
        var pendientes = Ambito.Where(f => f.Datos.Estado == EstadoFactura.PendienteValidar).ToList();
        var validadas = Ambito.Where(f => !f.Datos.EsBorrador && f.Datos.Estado != EstadoFactura.PendienteValidar).Select(f => (f.Datos.IdFactura, f.Numero)).ToList();
        if (pendientes.Count > 0)
        {
            var motivo = ProConta.Facturacion.Documentos.PreparadorCorreoFacturas.MotivoPendienteAeat(pendientes.Count == 1 ? pendientes[0].Numero : string.Join(", ", pendientes.Select(p => p.Numero)));
            if (validadas.Count == 0) { Error("No se envía por correo", [motivo]); return; }
            if (_modulo.Dialogos.Preguntar("Facturas pendientes de la AEAT",
                    $"{Formatos.Plural(pendientes.Count, "factura tiene número pero la AEAT aún no la ha aceptado", "facturas tienen número pero la AEAT aún no las ha aceptado")}: no llevan el QR tributario ni tienen validez fiscal, así que no se envían. {motivo.AccionCorrectora}",
                    pendientes.Select(p => $"{p.Numero} · {p.Cliente}").ToList(),
                    new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true),
                    new OpcionMensaje(ConCuenta("Enviar las demás", validadas.Count), "Envía por correo solo las validadas", Principal: true)) != 1) return;
        }
        try
        {
            await _modulo.EnviarPorCorreoAsync(validadas, $"Envío de {validadas.Count} facturas", agrupar: true);
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido enviar", [ModuloFacturacion.ErrorEnvioCorreo(ex, "Ha fallado el envío por correo.")]);
        }
    }
    public ICommand VerTodasCommand { get; }
    public ICommand ProgramarCommand { get; }


    /// <summary>
    /// Valida los borradores del ámbito, uno a uno; los que tienen total cero se confirman aparte. Si alguno viene de una
    /// programada con «Enviar por correo», se ofrece validarlos y enviarlos en el mismo paso (facturacion/pantallas
    /// 2026-11-15): la preferencia de la programada ya no se pierde cuando la factura nace como borrador.
    /// </summary>
    private async Task ValidarAsync()
    {
        var borradores = Ambito.Where(f => f.Datos.EsBorrador).ToList();
        if (borradores.Count == 0) return;
        var conEnvio = _modulo.Correo is null ? 0 : borradores.Count(b => b.Datos.IdFacturaProgramada is int p && _programadasConEnvio.Contains(p));
        var opciones = new List<OpcionMensaje>
        {
            new("Cancelar", "No valida nada", Cancelar: true),
            new("Validar", conEnvio > 0 ? "Numera y contabiliza, sin enviar nada por correo" : "Numera y contabiliza", Principal: conEnvio == 0)
        };
        if (conEnvio > 0)
            opciones.Add(new OpcionMensaje(ConCuenta("Validar y enviar por correo", conEnvio),
                "Numera y contabiliza todas y, al terminar, envía por correo con su PDF las de programadas que tienen marcado «Enviar por correo»", Principal: true));
        var opcion = _modulo.Dialogos.Preguntar(borradores.Count == 1 ? $"Validar {borradores[0].Numero}" : $"Validar {borradores.Count} borradores",
            "Cada borrador recibe el siguiente número de su serie, se copian los datos del cliente y se genera su asiento. El número ya no cambia." +
            (conEnvio > 0 ? $" {Formatos.Plural(conEnvio, "viene de una programada que pide", "vienen de programadas que piden")} enviar la factura por correo." : ""),
            borradores.Select(b => $"{b.Numero} · {b.Cliente} · {b.TextoTotal}").ToList(), [.. opciones]);
        if (opcion is not (1 or 2)) return;
        var enviar = opcion == 2;

        var correctas = new List<string>();
        var problemas = new List<string>();
        var ceros = new List<FilaFacturaVM>();
        var aEnviar = new List<(int IdFactura, string Rotulo)>();
        void Hecho(FilaFacturaVM b, ResultadoValidacion r)
        {
            Anotar(b, r, correctas, problemas);
            // Una pendiente de la AEAT no se envía: sin aceptar no lleva el QR (facturacion/verifactu/pdf-qr); se ofrece al aceptarla.
            if (enviar && r.Validada && !r.PendienteAeat && b.Datos.IdFacturaProgramada is int p && _programadasConEnvio.Contains(p)) aEnviar.Add((r.Factura!.IdFactura, r.Factura.NumeroFactura!));
        }
        // Aviso de espera con el contador y el paso (usabilidad/splash-screen, fase 2): la respuesta de la AEAT no congela la ventana.
        using (var proceso = ProConta.UI.Base.Espera.VigilanteEsperas.Proceso("Validando facturas", borradores.Count, "Factura", "Validar facturas"))
        {
            var paso = await _s.Facturas.VeriFactuActivoAsync() ? "Validando y esperando respuesta de la AEAT" : "Validando y contabilizando";
            var n = 0;
            foreach (var b in borradores)
            {
                proceso.Elemento(++n, b.Numero);
                proceso.Paso(paso);
                var r = await _s.Facturas.ValidarAsync(b.Datos.IdFactura, b.Datos.Version, _s.Actor, trabajo: _s.Trabajo);
                if (r.SoloAvisos && r.Incidencias.All(i => i.Codigo == Incidencia.ImporteCero)) { ceros.Add(b); continue; }
                Hecho(b, r);
            }
            if (ceros.Count > 0 && _modulo.Dialogos.Preguntar("Facturas con total cero",
                    $"{Formatos.Plural(ceros.Count, "borrador tiene", "borradores tienen")} total 0,00 €. Comprueba que no falte ningún precio o línea; si es correcto, valídalos igualmente.",
                    ceros.Select(c => $"{c.Numero} · {c.Cliente}").ToList(),
                    new OpcionMensaje("No validarlos", "Los deja como borradores", Cancelar: true),
                    new OpcionMensaje("Validar con total cero", "Los numera igualmente", Principal: true)) == 1)
            {
                proceso.Contar(ceros.Count);
                n = 0;
                foreach (var b in ceros)
                {
                    proceso.Elemento(++n, b.Numero);
                    proceso.Paso(paso);
                    Hecho(b, await _s.Facturas.ValidarAsync(b.Datos.IdFactura, b.Datos.Version, _s.Actor, aceptarAvisos: true, trabajo: _s.Trabajo));
                }
            }
            else
                problemas.AddRange(ceros.Select(c => $"{c.Numero}: no validado (total cero)."));

            // Las validadas dejan de ser borradores: si la vista era la de borradores, las del conjunto o el resto siguen a la vista.
            proceso.Paso("Actualizando la lista");
            await CargarAsync(_activa?.Datos.IdFactura);
        }
        Informar(correctas.Count == 1 ? $"Validada {correctas[0]}" : $"{Formatos.Plural(correctas.Count, "factura validada", "facturas validadas")}", correctas, problemas);
        if (aEnviar.Count == 0) return;
        try
        {
            await _modulo.EnviarPorCorreoAsync(aEnviar, $"Facturas validadas · envío de {aEnviar.Count}");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido enviar", [ModuloFacturacion.ErrorEnvioCorreo(ex, "Las facturas están validadas, pero ha fallado el envío por correo.")]);
        }
    }

    private static void Anotar(FilaFacturaVM b, ResultadoValidacion r, List<string> correctas, List<string> problemas)
    {
        if (!r.Validada) problemas.Add($"{b.Numero}: {string.Join(" ", r.Incidencias.Select(i => i.Mensaje))}");
        else if (r.PendienteAeat) problemas.Add($"{r.Factura!.NumeroFactura}: numerada, pendiente de la AEAT. {r.VeriFactu?.Resultado.Mensaje ?? string.Join(" ", r.Incidencias.Where(i => !i.EsAviso).Select(i => i.Mensaje))}");
        else if (!r.Contabilizada) problemas.Add($"{r.Factura!.NumeroFactura}: validada pero sin asiento. {string.Join(" ", (r.ErrorContabilizacion ?? []).Select(e => e.Mensaje))}");
        else correctas.Add(r.Factura!.NumeroFactura!);
    }

    /// <summary>
    /// «Deshacer exportación contable»: avisa de lo que hará con cada factura (borrar el asiento o hacer un contra-asiento).
    /// Las enviadas a VeriFactu se quedan como están y se informa de ellas.
    /// </summary>
    private async Task DeshacerExportacionAsync()
    {
        var conAsiento = Ambito.Where(f => f.ConAsiento).ToList();
        var planes = new List<string>();
        foreach (var f in conAsiento) planes.Add($"{f.Numero}: {(await _s.Facturas.PlanDeshacerAsync(f.Datos.IdFactura)).Explicacion}.");
        var opcion = _modulo.Dialogos.Preguntar("Deshacer la exportación contable",
            "Las facturas quedarán sin asiento y podrás volver a contabilizarlas. No se puede deshacer si ya se han enviado a VeriFactu.", planes,
            new OpcionMensaje("Deshacer la exportación", "Borra el asiento o hace el contra-asiento de cada factura", Principal: true, Peligro: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (opcion != 0) return;
        var correctas = new List<string>();
        var problemas = new List<string>();
        foreach (var f in conAsiento)
        {
            var r = await _s.Facturas.DeshacerExportacionAsync(f.Datos.IdFactura, _s.Actor);
            if (r.EsCorrecto) correctas.Add(f.Numero);
            else problemas.Add($"{f.Numero}: {string.Join(" ", r.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")))}");
        }
        await CargarAsync(_activa?.Datos.IdFactura);
        Informar("Exportación deshecha", correctas, problemas);
    }

    private async Task ContabilizarAsync()
    {
        var pendientes = Ambito.Where(f => f.SinAsiento).ToList();
        var correctas = new List<string>();
        var problemas = new List<string>();
        var avisos = new List<string>();
        foreach (var f in pendientes)
        {
            var r = await _s.Facturas.ContabilizarAsync(f.Datos.IdFactura, _s.Actor, aviso => avisos.Add($"{f.Numero}: {aviso}"));
            if (r.EsCorrecto) correctas.Add(f.Numero);
            else problemas.Add($"{f.Numero}: {string.Join(" ", r.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")))}");
        }
        await CargarAsync(_activa?.Datos.IdFactura);
        Informar($"{Formatos.Plural(correctas.Count, "factura contabilizada", "facturas contabilizadas")}", correctas, problemas);
        // Decisión del propietario del 2026-11-11 (1a): la de un trimestre cerrado va al libro del activo, y se avisa.
        if (avisos.Count > 0)
            _modulo.Dialogos.Preguntar("Facturas de un trimestre cerrado",
                "Están contabilizadas, pero su registro del libro de IVA va al trimestre activo, porque el suyo ya está cerrado:", avisos,
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
    }

    private void Informar(string titulo, List<string> correctas, List<string> problemas)
    {
        if (problemas.Count == 0) { _modulo.Avisar(titulo + (correctas.Count > 1 ? $": {string.Join(", ", correctas)}" : ".")); return; }
        _modulo.Dialogos.Preguntar(correctas.Count == 0 ? "No se ha podido completar" : titulo,
            correctas.Count == 0 ? "Ninguna factura se ha completado. Revisa lo siguiente:" : $"Hechas: {string.Join(", ", correctas)}. Las demás necesitan revisión:",
            problemas, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
    }

    private async Task DuplicarAsync()
    {
        var filas = Ambito.ToList();
        var creadas = new List<FacturaVenta>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _s.Facturas.DuplicarAsync(f.Datos.IdFactura, _s.Trabajo, _s.Actor);
            if (r.EsCorrecto) creadas.Add(r.Valor);
            else problemas.Add($"{f.Numero}: {string.Join(" ", r.Errores.Select(e => e.Mensaje))}");
        }
        if (creadas.Count > 0) await CargarAsync(creadas[^1].IdFactura);
        if (creadas.Count == 1 && problemas.Count == 0) { _modulo.AbrirFactura(creadas[0].IdFactura); return; }
        Informar($"{Formatos.Plural(creadas.Count, "borrador creado", "borradores creados")}", creadas.Select(f => f.Rotulo).ToList(), problemas);
    }

    /// <summary>
    /// PDF de las seleccionadas: una se abre; varias se archivan y se avisa dónde. Con <paramref name="regenerar"/> vuelve a
    /// crear las ya archivadas. Los borradores salen como proforma y solo se abren si son uno.
    /// </summary>
    private async Task PdfAsync(bool regenerar)
    {
        var filas = regenerar ? Ambito.Where(f => !f.Datos.EsBorrador).ToList() : Ambito.ToList();
        var hechos = new List<ProConta.Facturacion.Documentos.PdfFactura>();
        var numeros = new List<string>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _s.Pdf.ObtenerAsync(f.Datos.IdFactura, _s.Actor, regenerar);
            if (r.EsCorrecto) { hechos.Add(r.Valor); numeros.Add(f.Numero); }
            else problemas.Add($"{f.Numero}: {string.Join(" ", r.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")))}");
        }
        if (_tercero is null) _ = CargarDetalleAsync(_activa);
        if (hechos.Count == 1 && problemas.Count == 0) { _modulo.Dialogos.AbrirArchivo(hechos[0].Ruta); return; }
        var carpeta = hechos.Where(h => !h.EsProforma).Select(h => System.IO.Path.GetDirectoryName(h.Ruta)).FirstOrDefault();
        Informar($"{Formatos.Plural(hechos.Count, "PDF listo", "PDF listos")}" + (carpeta is null ? "" : $" en {carpeta}"), numeros, problemas);
    }

    private async Task RectificarAsync()
    {
        if (Ambito is not [var fila]) return;
        var tipos = ReglasFactura.TiposRectificativa(fila.Datos.TipoFactura);
        var eleccion = _modulo.Dialogos.PedirMotivoRectificacion(fila.Numero,
                $"Se crea un borrador rectificativo en la serie de rectificativas con las mismas líneas y las cantidades en negativo. Mientras sea borrador, {fila.Numero} queda en «Rectificación pendiente»; al validarlo pasa a «Rectificada». Si eliminas el borrador, vuelve a «Validada».", tipos);
        if (eleccion is not { } e) return;
        var r = await _s.Facturas.CrearRectificativaAsync(fila.Datos.IdFactura, e.Motivo, _s.Trabajo, _s.Actor, e.Tipo);
        if (!r.EsCorrecto) { Error("No se ha creado la rectificativa", r.Errores); return; }
        await CargarAsync(r.Valor.IdFactura);
        _modulo.AbrirFactura(r.Valor.IdFactura);
    }

    /// <summary>«Eliminar factura…» de las validadas: la elimina o, si dejaría un hueco, está en VeriFactu o en un trimestre cerrado, propone rectificarla.</summary>
    private async Task EliminarValidadaAsync()
    {
        var ids = Ambito.Where(EsNumerada).Select(f => f.Datos.IdFactura).ToList();
        if (ids.Count == 0) return;
        var eliminacion = new EliminacionFacturas(_modulo);
        if (await eliminacion.EliminarAsync(ids) is not { } resumen) return;
        await CargarAsync();
        _modulo.FacturaCambiada();
        if (resumen.Programadas) _modulo.ProgramadaCambiada();
        eliminacion.Informar(resumen);
    }

    private async Task EliminarAsync()
    {
        // De la más nueva a la más antigua: si una programada generó varias, retrocede por todas.
        var filas = Ambito.Where(Eliminable).OrderByDescending(f => f.Datos.IdFactura).ToList();
        if (filas.Count == 0) return;
        var hayRectificativa = filas.Any(f => f.Datos.EsRectificativa);
        var mensaje = filas.Count == 1 && hayRectificativa
            ? $"Se borra este borrador y la factura {filas[0].Datos.NumeroRectificada} vuelve a «Validada», todo a la vez."
            : "Se borran los borradores y sus líneas. No consumen número." + (hayRectificativa ? " La factura original de una rectificativa vuelve a «Validada»." : "") +
              (filas.Any(f => f.Datos.EsProgramada) ? " Su programada vuelve a tenerla pendiente si es la última que ha generado." : "");
        if (_modulo.Dialogos.Preguntar(filas.Count == 1 ? $"Eliminar {filas[0].Numero}" : $"Eliminar {filas.Count} borradores", mensaje,
                filas.Count == 1 ? null : filas.Select(f => $"{f.Numero} · {f.Cliente} · {f.TextoTotal}").ToList(),
                new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true), new OpcionMensaje("Eliminar", "Borra los borradores", Peligro: true)) != 1) return;
        var hechas = new List<string>();
        var problemas = new List<string>();
        var programadas = 0;
        foreach (var f in filas)
        {
            var r = await _s.Facturas.EliminarBorradorAsync(f.Datos.IdFactura, f.Datos.Version, _s.Actor);
            if (r.EsCorrecto)
            {
                hechas.Add(f.Numero);
                if (r.Valor.Programada is { } gp)
                {
                    programadas++;
                    if (!gp.Retrocede) problemas.Add($"{f.Numero} eliminado. {gp.Texto}");
                }
            }
            else problemas.Add($"{f.Numero}: {string.Join(" ", r.Errores.Select(e => e.Mensaje))}");
        }
        await CargarAsync();
        if (programadas > 0) _modulo.ProgramadaCambiada();
        Informar(hechas.Count == 1 ? $"{hechas[0]} eliminado" : $"{hechas.Count} borradores eliminados", hechas, problemas);
    }

    private void Error(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores) =>
        _modulo.Dialogos.MostrarErrores(titulo, errores);
}

/// <summary>Línea del desplegable de detalle (solo lectura).</summary>
public sealed record LineaDetalle(LineaFacturaVenta Linea)
{
    public string Nombre => Linea.Nombre;
    public string Descripcion => Linea.Descripcion;
    public string Cantidad => Texto.Cantidad(Linea.Cantidad);
    public string Precio => Texto.Precio(Linea.PrecioUnitario);
    public string Base => Formatos.Numero(Linea.BaseImponible.Valor);
    public string Iva => Linea.EsSuplido ? "Suplido" : $"{Texto.Porcentaje(Linea.TipoIva)} %";
    public string Total => Formatos.Numero(Linea.ImporteTotal.Valor);
    public string Cuenta => Linea.CuentaContable ?? "";
}

/// <summary>Fila del resumen de importes del detalle (texto e importe).</summary>
public sealed record FilaResumen(string Texto, string Importe);
