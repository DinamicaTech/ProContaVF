using System.IO;
using System.Windows.Input;
using ProConta.Compras.FacturasCorreo;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>Lo que necesita Facturas en el correo además de los servicios de compras: su servicio y cómo abrir la ficha de conexión.</summary>
public sealed record AccesosFacturasCorreo(ServicioFacturasCorreo Servicio, Action? AbrirConexion = null);

/// <summary>Una vista del carril izquierdo con su recuento.</summary>
public sealed class VistaFacturasCorreoVM(string clave, string nombre, string ayuda, Func<PdfCorreo, bool> incluye) : ModeloVista
{
    private string _recuento = "";
    public string Clave { get; } = clave;
    public string Nombre { get; } = nombre;
    public string Ayuda { get; } = ayuda;
    internal Func<PdfCorreo, bool> Incluye { get; } = incluye;
    public string Recuento { get => _recuento; set => Fijar(ref _recuento, value); }
}

/// <summary>Un PDF de la lista (selección normal de Windows).</summary>
public sealed class FilaPdfCorreoVM(PdfCorreo pdf, Action alMarcar) : ModeloVista, ProConta.UI.Base.Tablas.IFilaMarcable
{
    private bool _marcado;

    public PdfCorreo Pdf { get; } = pdf;
    public string Clave => Pdf.Clave;
    public DateTime RecibidoOrden => Pdf.Correo.Fecha?.LocalDateTime ?? DateTime.MinValue;
    public string Recibido => Pdf.Correo.Fecha is { } f ? f.LocalDateTime.ToString("dd/MM/yyyy HH:mm", Formatos.Cultura) : "";
    public string De => Pdf.Correo.Remitente;
    public string DeAyuda => $"{Pdf.Correo.De} · {Pdf.Correo.Asunto}";
    public string NombrePdf => Pdf.Adjunto.Nombre;
    public string Proveedor => Pdf.Lectura?.Proveedor ?? (Pdf.Lectura?.Nif is { } n ? n : "—");
    public bool ProveedorNuevo => Pdf.Lectura?.ProveedorNuevo == true && Pdf.PorRevisar;
    public string Numero => Pdf.Lectura?.Numero ?? "";
    public string FechaFactura => Pdf.Lectura?.Fecha is { } f ? Formatos.Fecha(f) : "";
    public DateTime? FechaFacturaOrden => Pdf.Lectura?.Fecha;
    public string Total => Pdf.Lectura?.Total is { } t ? Formatos.Importe(t) : "";
    public decimal TotalOrden => Pdf.Lectura?.Total ?? 0m;
    /// <summary>Lo que suma al pie: solo lo que parece factura (un presupuesto o un pedido leído no cuenta).</summary>
    public decimal TotalSuma => Pdf.Estado is EstadoPdfCorreo.Nueva or EstadoPdfCorreo.PosibleDuplicada or EstadoPdfCorreo.Traida or EstadoPdfCorreo.YaRegistrada ? TotalOrden : 0m;
    public string Confianza => Pdf.Estado == EstadoPdfCorreo.SinTexto ? "al traer" : Pdf.Lectura?.Confianza is { } c ? $"{Math.Round(c * 100m):0} %" : "";
    public decimal ConfianzaOrden => Pdf.Lectura?.Confianza ?? -1m;
    public bool ConfianzaBaja => Pdf.Lectura?.Confianza is { } c && c < 0.9m;
    public EstadoPdfCorreo Estado => Pdf.Estado;
    public string EstadoTexto => FacturasEnElCorreoVM.TextoEstado(Pdf.Estado);
    public string EstadoAyuda => FacturasEnElCorreoVM.AyudaEstado(Pdf.Estado);
    public string Cuenta { get; init; } = "";

    public string AyudaFila => $"{NombrePdf} · {De} · {EstadoTexto}. Doble clic: ver el PDF. Clic derecho: acciones sobre lo seleccionado.";

    public void Refrescar() => Avisar(nameof(Proveedor), nameof(ProveedorNuevo), nameof(Numero), nameof(FechaFactura), nameof(Total), nameof(Confianza),
        nameof(ConfianzaBaja), nameof(Estado), nameof(EstadoTexto), nameof(EstadoAyuda), nameof(AyudaFila));

    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) alMarcar(); } }
}

/// <summary>
/// Compras › Facturas recibidas › «Buscar facturas en el correo…» (integraciones/eudora-quickmail 2026-12-07, maqueta v1): los PDF recibidos en Eudora
/// QuickMail durante el ejercicio que no están en Facturas recibidas, con su estado. No registra nada hasta «Traer a Facturas recibidas», que deja las
/// facturas sin contabilizar para revisarlas allí.
/// </summary>
public sealed class FacturasEnElCorreoVM : ModeloVista, IPestanaTrabajo
{
    public const string TodasLasCuentas = "Todas las revisadas";

    /// <summary>Motivos del descarte (maqueta v1); el último pide el texto.</summary>
    public static IReadOnlyList<string> MotivosDescarte { get; } =
        ["No es una factura (presupuesto, albarán, publicidad…)", "Ya está registrada con otro PDF", "Es de otra sociedad", "Es personal", "Otro motivo"];

    private readonly ModuloCompras _modulo;
    private readonly AccesosFacturasCorreo _accesos;
    private object? _vista;
    private IReadOnlyList<PdfCorreo> _datos = [];
    private IReadOnlyList<FilaPdfCorreoVM> _filas = [];
    private FilaPdfCorreoVM? _seleccionada;
    private VistaFacturasCorreoVM _vistaActiva;
    private ResumenBarrido? _resumen;
    private string? _errorBarrido;
    private string? _queHacer;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private bool _ocupado;
    private bool _marcando;
    private string _texto = "";
    private string _cuenta = TodasLasCuentas;
    private IReadOnlyList<string> _cuentas = [TodasLasCuentas];
    private Dictionary<string, string> _textoCuentas = [];
    private string _progreso = "";
    private double _porcentaje;
    private CancellationTokenSource? _cancelar;
    private string _desdeTexto = "";
    private string _hastaTexto = "";
    private DateTime? _desde;
    private DateTime? _hasta;

    internal FacturasEnElCorreoVM(ModuloCompras modulo, AccesosFacturasCorreo accesos)
    {
        _modulo = modulo;
        _accesos = accesos;
        Vistas =
        [
            new("rev", "Por revisar", "Todo lo que falta decidir: nuevas, posibles duplicadas, escaneados y las que no parecen factura", p => p.PorRevisar),
            new("new", "Nuevas", AyudaEstado(EstadoPdfCorreo.Nueva), p => p.Estado == EstadoPdfCorreo.Nueva),
            new("dup", "Posibles duplicadas", AyudaEstado(EstadoPdfCorreo.PosibleDuplicada), p => p.Estado == EstadoPdfCorreo.PosibleDuplicada),
            new("scan", "Sin texto (escaneados)", AyudaEstado(EstadoPdfCorreo.SinTexto), p => p.Estado == EstadoPdfCorreo.SinTexto),
            new("nof", "No parecen factura", AyudaEstado(EstadoPdfCorreo.NoPareceFactura), p => p.Estado == EstadoPdfCorreo.NoPareceFactura),
            new("tra", "Traídas hoy", AyudaEstado(EstadoPdfCorreo.Traida), p => p.Estado == EstadoPdfCorreo.Traida),
            new("reg", "Ya registradas", AyudaEstado(EstadoPdfCorreo.YaRegistrada), p => p.Estado == EstadoPdfCorreo.YaRegistrada),
            new("des", "Descartadas", AyudaEstado(EstadoPdfCorreo.Descartada), p => p.Estado == EstadoPdfCorreo.Descartada),
            new("nod", "No disponibles", AyudaEstado(EstadoPdfCorreo.NoDisponible), p => p.Estado == EstadoPdfCorreo.NoDisponible),
            new("all", "Todas", "Todos los PDF del barrido", _ => true),
        ];
        _vistaActiva = Vistas[0];
        BuscarCommand = new ComandoDelegado(() => _ = BuscarAsync(), () => !_ocupado);
        CancelarCommand = new ComandoDelegado(() => _cancelar?.Cancel(), () => _ocupado && _cancelar is not null);
        ConexionCommand = new ComandoDelegado(() => _accesos.AbrirConexion?.Invoke(), () => _accesos.AbrirConexion is not null);
        TraerCommand = new ComandoDelegado(p => _ = TraerAsync(p), p => !_ocupado && _puedeEditar && Elegidas(p).Any(f => f.Pdf.PorRevisar));
        VerPdfCommand = new ComandoDelegado(p => VerPdf(p), p => Unica(p)?.Pdf.Ruta is not null);
        VerCorreoCommand = new ComandoDelegado(p => _ = VerCorreoAsync(p), p => !_ocupado && Unica(p) is not null);
        AbrirRegistradaCommand = new ComandoDelegado(p => { if (Unica(p)?.Pdf.IdRegistro is int id) _modulo.AbrirFactura(id); }, p => Unica(p)?.Pdf.IdRegistro is not null);
        CopiarRutaCommand = new ComandoDelegado(p => CopiarRuta(p), p => Unica(p)?.Pdf.Ruta is not null);
        DescartarCommand = new ComandoDelegado(p => _ = DescartarAsync(p), p => !_ocupado && _puedeEditar && Elegidas(p).Any(f => f.Pdf.Md5 is not null && f.Estado != EstadoPdfCorreo.Descartada));
        VolverAMostrarCommand = new ComandoDelegado(p => _ = VolverAMostrarAsync(p), p => !_ocupado && _puedeEditar && Elegidas(p).Any(f => f.Estado == EstadoPdfCorreo.Descartada));
    }

    private bool _puedeEditar = true;

    // ---------- pestaña ----------
    public string Titulo => "Facturas en el correo";
    public string Ayuda => $"PDF recibidos en Eudora QuickMail durante {_modulo.Servicios.Trabajo.Ejercicio} que no están en Facturas de compra de {_modulo.Servicios.RazonSocial}";
    public string Icono => "mail";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaFacturasEnElCorreo { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() { _cancelar?.Cancel(); _modulo.Cerrada(this); }

    // ---------- comandos ----------
    public ICommand BuscarCommand { get; }
    public ICommand CancelarCommand { get; }
    public ICommand ConexionCommand { get; }
    public ICommand TraerCommand { get; }
    public ICommand VerPdfCommand { get; }
    public ICommand VerCorreoCommand { get; }
    public ICommand AbrirRegistradaCommand { get; }
    public ICommand CopiarRutaCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand VolverAMostrarCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => $"PDF recibidos en Eudora QuickMail durante el ejercicio que no están en Facturas de compra · no registra nada hasta que pulses «Traer»";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) { Avisar(nameof(HayResumen)); CommandManager.InvalidateRequerySuggested(); } } }
    public string Progreso { get => _progreso; private set => Fijar(ref _progreso, value); }
    public double Porcentaje { get => _porcentaje; private set => Fijar(ref _porcentaje, value); }
    public bool HayError => _errorBarrido is not null && !_ocupado;
    public string ErrorBarrido => _errorBarrido ?? "";
    public string ErrorQueHacer => _queHacer ?? "";
    public bool HayResumen => _resumen is not null && !_ocupado && _errorBarrido is null;

    public string ResumenConexion => _resumen is { } r ? $"Barrido de {r.Ejercicio} · {r.Cuando:dd/MM/yyyy HH:mm} · {Math.Max(1, (int)Math.Round(r.Duracion.TotalSeconds))} s" : "";
    public string ResumenCorreos => _resumen?.Correos.ToString("#,##0", Formatos.Cultura) ?? "";
    public string ResumenPdf => _resumen?.PdfDistintos.ToString("#,##0", Formatos.Cultura) ?? "";
    public string ResumenRegistrados => _datos.Count(p => p.Estado == EstadoPdfCorreo.YaRegistrada).ToString("#,##0", Formatos.Cultura);
    public string ResumenDescartados => (_datos.Count(p => p.Estado == EstadoPdfCorreo.Descartada) + (_resumen?.Excluidos ?? 0)).ToString("#,##0", Formatos.Cultura);
    public string ResumenPorRevisar => _datos.Count(p => p.PorRevisar).ToString("#,##0", Formatos.Cultura);
    public string ResumenAyuda => _resumen is { } r
        ? $"{r.Adjuntos:#,##0} adjuntos PDF en {r.Correos:#,##0} correos recibidos; {r.PdfDistintos:#,##0} distintos por su huella (MD5)." +
          (r.Excluidos > 0 ? $" {r.Excluidos:#,##0} de remitentes excluidos no se han mirado (cuentan como descartados)." : "")
        : "";

    // ---------- vistas y filtros ----------
    public IReadOnlyList<VistaFacturasCorreoVM> Vistas { get; }
    public VistaFacturasCorreoVM VistaActiva { get => _vistaActiva; set { if (value is not null && Fijar(ref _vistaActiva, value)) Filtrar(); } }
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public IReadOnlyList<string> Cuentas { get => _cuentas; private set { _cuentas = value; Avisar(nameof(Cuentas)); } }
    public string Cuenta { get => _cuenta; set { if (Fijar(ref _cuenta, value ?? TodasLasCuentas)) Filtrar(); } }

    public string DesdeTexto
    {
        get => _desdeTexto;
        set { if (!Fijar(ref _desdeTexto, value ?? "")) return; var f = PendientesBancoVM.LeerFecha(_desdeTexto); if (f.Valida) { _desde = f.Fecha; Filtrar(); } Avisar(nameof(ErrorFechas)); }
    }

    public string HastaTexto
    {
        get => _hastaTexto;
        set { if (!Fijar(ref _hastaTexto, value ?? "")) return; var f = PendientesBancoVM.LeerFecha(_hastaTexto); if (f.Valida) { _hasta = f.Fecha; Filtrar(); } Avisar(nameof(ErrorFechas)); }
    }

    public string? ErrorFechas => !PendientesBancoVM.LeerFecha(_desdeTexto).Valida || !PendientesBancoVM.LeerFecha(_hastaTexto).Valida ? "Escribe la fecha como día/mes/año (por ejemplo 1/3/2027)" : null;

    // ---------- filas y detalle ----------
    public IReadOnlyList<FilaPdfCorreoVM> Filas { get => _filas; private set { _filas = value; Avisar(nameof(Filas)); } }
    public IReadOnlyList<FilaPdfCorreoVM> Marcadas => _filas.Where(f => f.Marcado).ToList();

    public FilaPdfCorreoVM? Seleccionada
    {
        get => _seleccionada;
        set { if (Fijar(ref _seleccionada, value)) { AvisarDetalle(); CommandManager.InvalidateRequerySuggested(); } }
    }

    public string Recuento
    {
        get
        {
            var marcadas = Marcadas;
            var suma = marcadas.Sum(f => f.TotalSuma);
            return $"{Formatos.Plural(_filas.Count, "PDF", "PDF")}"
                   + (marcadas.Count > 0 ? $" · {Formatos.Plural(marcadas.Count, "seleccionado", "seleccionados")}" + (suma != 0m ? $" · {Formatos.Importe(suma)}" : "") : "");
        }
    }

    public bool HayDetalle => Marcadas.Count <= 1 && _seleccionada is not null;
    public string DetalleVacio => Marcadas.Count > 1 ? $"{Marcadas.Count} PDF seleccionados: clic derecho para traerlos o descartarlos juntos."
        : "Elige una fila para ver el correo y lo que se ha leído del PDF. Doble clic abre el PDF.";
    private PdfCorreo? D => HayDetalle ? _seleccionada?.Pdf : null;
    public string DetalleTitulo => D is { } p ? $"{p.Adjunto.Nombre} · {TextoEstado(p.Estado)}" : "";
    public string DetalleRecibido => D?.Correo.Fecha is { } f ? f.LocalDateTime.ToString("dd/MM/yyyy HH:mm", Formatos.Cultura) : "";
    public string DetalleCuenta => D is { } p ? $"{_textoCuentas.GetValueOrDefault(p.Correo.Cuenta, p.Correo.Cuenta)} · {p.Correo.Carpeta}" : "";
    public string DetalleDe => D?.Correo.De ?? "";
    public string DetalleAsunto => D?.Correo.Asunto ?? "";
    public string DetalleVista => D?.Correo.Vista ?? "";
    public string DetalleTamano => D is { } p ? $"{Math.Max(1, p.Adjunto.Tamano / 1024):#,##0} KB".Replace(",", ".", StringComparison.Ordinal) + (p.OtrosCorreos > 0 ? $" · también en {Formatos.Plural(p.OtrosCorreos, "correo más", "correos más")}" : "") : "";
    public string DetalleMd5 => D?.Md5 ?? "—";
    public string DetalleRuta => D?.RutaLocal ?? "No está en el disco de QuickMail";
    public bool DetalleLeido => D?.Lectura is not null;
    public string DetalleProveedor => D?.Lectura is { } l ? (l.Proveedor ?? "—") + (l.ProveedorNuevo ? " (nuevo)" : "") : "";
    public string DetalleNif => D?.Lectura?.Nif ?? "—";
    public string DetalleNumero => D?.Lectura?.Numero ?? "—";
    public string DetalleFecha => D?.Lectura?.Fecha is { } f ? Formatos.Fecha(f) : "—";
    public string DetalleBase => D?.Lectura?.Base is { } b ? Formatos.Importe(b) : "—";
    public string DetalleIva => D?.Lectura?.Iva is { } i ? Formatos.Importe(i) : "—";
    public string DetalleRetencion => D?.Lectura?.Retencion is { } r && r != 0m ? "−" + Formatos.Importe(r) : "—";
    public string DetalleTotal => D?.Lectura?.Total is { } t ? Formatos.Importe(t) : "—";
    public string DetalleConfianza => D?.Lectura?.Confianza is { } c ? $"{Math.Round(c * 100m):0} %" : D?.Estado == EstadoPdfCorreo.SinTexto ? "Se leerá al traerlo" : "—";
    public IReadOnlyList<string> DetalleNotas
    {
        get
        {
            if (D is not { } p) return [];
            var notas = new List<string>();
            if (p.Nota is { Length: > 0 } n) notas.Add(n);
            if (p.PorRevisar && p.Lectura?.ProveedorNuevo == true)
                notas.Add("El proveedor no está en Terceros: al traerla se consulta el NIF en la AEAT/VIES y se da de alta como acreedor (410), como con cualquier PDF nuevo.");
            if (p.PorRevisar && p.Lectura?.Intracomunitario == true)
                notas.Add("Proveedor extranjero sin IVA en la factura: al revisarla en Facturas de compra, elige el tipo de operación.");
            return notas;
        }
    }

    private void AvisarDetalle() => Avisar(nameof(HayDetalle), nameof(DetalleVacio), nameof(DetalleTitulo), nameof(DetalleRecibido), nameof(DetalleCuenta), nameof(DetalleDe),
        nameof(DetalleAsunto), nameof(DetalleVista), nameof(DetalleTamano), nameof(DetalleMd5), nameof(DetalleRuta), nameof(DetalleLeido), nameof(DetalleProveedor),
        nameof(DetalleNif), nameof(DetalleNumero), nameof(DetalleFecha), nameof(DetalleBase), nameof(DetalleIva), nameof(DetalleRetencion), nameof(DetalleTotal),
        nameof(DetalleConfianza), nameof(DetalleNotas));

    // ---------- textos de los estados (maqueta v1) ----------
    public static string TextoEstado(EstadoPdfCorreo e) => e switch
    {
        EstadoPdfCorreo.Nueva => "Nueva",
        EstadoPdfCorreo.PosibleDuplicada => "Posible duplicada",
        EstadoPdfCorreo.SinTexto => "Sin texto",
        EstadoPdfCorreo.NoPareceFactura => "No parece factura",
        EstadoPdfCorreo.NoDisponible => "No disponible",
        EstadoPdfCorreo.Traida => "Traída",
        EstadoPdfCorreo.YaRegistrada => "Ya registrada",
        _ => "Descartada",
    };

    public static string AyudaEstado(EstadoPdfCorreo e) => e switch
    {
        EstadoPdfCorreo.Nueva => "Falta en Facturas de compra",
        EstadoPdfCorreo.PosibleDuplicada => "Mismo proveedor y número que una ya registrada, con otro PDF",
        EstadoPdfCorreo.SinTexto => "PDF escaneado: se leerá con el OCR al traerlo",
        EstadoPdfCorreo.NoPareceFactura => "Sin total, o sin NIF ni número de factura: presupuesto, albarán, publicidad…",
        EstadoPdfCorreo.NoDisponible => "QuickMail no da el fichero (aún no lo ha descargado o es demasiado grande): no se ha comparado",
        EstadoPdfCorreo.Traida => "Registrada hoy en Facturas de compra, sin contabilizar",
        EstadoPdfCorreo.YaRegistrada => "El mismo PDF (misma huella) ya está en Facturas de compra o en la carpeta de compras",
        _ => "No se volverá a proponer",
    };

    // ---------- barrido ----------
    public async Task IniciarAsync()
    {
        try { _puedeEditar = await _modulo.Servicios.PuedeEditar(); } catch (Exception ex) when (ex is not OperationCanceledException) { _puedeEditar = false; }
        await BuscarAsync();
    }

    public async Task BuscarAsync()
    {
        if (Ocupado) return;
        _cancelar = new CancellationTokenSource();
        Ocupado = true;
        Progreso = $"Preguntando a QuickMail por los correos de {_modulo.Servicios.Trabajo.Ejercicio} con PDF…";
        Porcentaje = 0;
        if (_datos.Count == 0) Estado = EstadoVista.Cargando;
        var progreso = new Progress<ProgresoBarrido>(p =>
        {
            Progreso = p.Total > 0 ? $"{p.Fase} {p.Hechos:#,##0} de {p.Total:#,##0}" : p.Hechos > 0 ? $"{p.Fase} {p.Hechos:#,##0} correos" : p.Fase;
            Porcentaje = p.Total > 0 ? 100d * p.Hechos / p.Total : 0d;
        });
        try
        {
            var con = await _accesos.Servicio.ConexionAsync(_modulo.Servicios.Trabajo.IdSociedad);
            _textoCuentas = con.CuentasConocidas.ToDictionary(c => c.Id, c => c.Texto);
            var r = await Task.Run(() => _accesos.Servicio.BarrerAsync(_modulo.Servicios.Trabajo, progreso, _cancelar.Token));
            if (!r.EsCorrecto)
            {
                var e = r.Error!;
                _errorBarrido = e.Mensaje + (e.Causa is { } c ? " " + c : "");
                _queHacer = e.AccionCorrectora + (_resumen is { } ant ? $" La lista de abajo es la del último barrido ({ant.Cuando:dd/MM/yyyy HH:mm})." : "");
            }
            else
            {
                _errorBarrido = null;
                _queHacer = null;
                _resumen = r.Valor.Resumen;
                _datos = r.Valor.Pdf;
                Cuentas = [TodasLasCuentas, .. _datos.Select(p => p.Correo.Cuenta).Distinct().Select(id => _textoCuentas.GetValueOrDefault(id, id)).Order(StringComparer.CurrentCulture)];
                if (!Cuentas.Contains(_cuenta)) { _cuenta = TodasLasCuentas; Avisar(nameof(Cuenta)); }
            }
        }
        catch (OperationCanceledException)
        {
            _modulo.Avisar("Barrido cancelado: la lista es la del último barrido completo.");
        }
        catch (Exception ex)
        {
            _errorBarrido = "No he podido terminar el barrido.";
            _queHacer = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "", "No he podido comunicarme con la base de datos o la carpeta de compras, o ha fallado algo inesperado.",
                "Pulsa «Buscar de nuevo»; si se repite, avisa a quien te da soporte.");
        }
        finally
        {
            _cancelar?.Dispose();
            _cancelar = null;
            Ocupado = false;
            Progreso = "";
        }
        Avisar(nameof(HayError), nameof(ErrorBarrido), nameof(ErrorQueHacer), nameof(HayResumen), nameof(ResumenConexion), nameof(ResumenCorreos), nameof(ResumenPdf), nameof(ResumenAyuda));
        Filtrar();
    }

    /// <summary>Aplica la vista y los filtros, recalcula los recuentos y conserva la selección.</summary>
    internal void Filtrar()
    {
        var marcadas = _filas.Where(f => f.Marcado).Select(f => f.Clave).ToHashSet();
        var actual = _seleccionada?.Clave;
        var filtradas = _datos.Where(PasaFiltros).ToList();
        foreach (var v in Vistas) v.Recuento = Formatos.Recuento(filtradas.Count(v.Incluye));
        Filas = filtradas.Where(_vistaActiva.Incluye)
            .Select(p => new FilaPdfCorreoVM(p, AlMarcar) { Marcado = marcadas.Contains(p.Clave), Cuenta = _textoCuentas.GetValueOrDefault(p.Correo.Cuenta, p.Correo.Cuenta) })
            .ToList();
        Seleccionada = _filas.FirstOrDefault(f => f.Clave == actual) ?? _filas.FirstOrDefault();
        AvisarDetalle();
        Avisar(nameof(ResumenRegistrados), nameof(ResumenDescartados), nameof(ResumenPorRevisar));
        Estado = _filas.Count > 0 ? EstadoVista.Contenido : _resumen is null && _errorBarrido is not null ? EstadoVista.Vacio : EstadoVista.Vacio;
        MensajeEstado = _filas.Count > 0 ? ""
            : _resumen is null ? (_errorBarrido is not null ? "Sin barrido: arriba dice por qué y qué hacer." : "Sin barrido todavía.")
            : _vistaActiva.Clave == "rev" ? "No queda nada por revisar: todos los PDF del correo de este ejercicio están en Facturas de compra o descartados."
            : "No hay PDF en esta vista con estos filtros.";
        AlMarcar();
    }

    private bool PasaFiltros(PdfCorreo p)
    {
        if (_cuenta != TodasLasCuentas && _textoCuentas.GetValueOrDefault(p.Correo.Cuenta, p.Correo.Cuenta) != _cuenta) return false;
        var fecha = p.Correo.Fecha?.LocalDateTime.Date;
        if (_desde is { } d && (fecha is null || fecha < d)) return false;
        if (_hasta is { } h && (fecha is null || fecha > h)) return false;
        var t = _texto.Trim();
        if (t.Length == 0) return true;
        var l = p.Lectura;
        return new[] { p.Correo.De, p.Correo.Asunto, p.Adjunto.Nombre, l?.Proveedor, l?.Nif, l?.Numero, l?.Total is { } tot ? Formatos.Importe(tot) : null }
            .Any(x => x is not null && Formatos.Cultura.CompareInfo.IndexOf(x, t, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0);
    }

    private void AlMarcar()
    {
        if (_marcando) return;
        Avisar(nameof(Recuento));
        AvisarDetalle();
        CommandManager.InvalidateRequerySuggested();
    }

    private IReadOnlyList<FilaPdfCorreoVM> Elegidas(object? p) =>
        p is FilaPdfCorreoVM f ? [f] : Marcadas is { Count: > 0 } m ? m : _seleccionada is { } s ? [s] : [];

    private FilaPdfCorreoVM? Unica(object? p) => Elegidas(p) is { Count: 1 } e ? e[0] : null;

    private Actor Operador => _modulo.Servicios.Operador ?? new Actor(Environment.UserName);

    private void Repintar()
    {
        foreach (var f in _filas) f.Refrescar();
        Filtrar();
    }

    // ---------- acciones ----------
    private void VerPdf(object? p)
    {
        if (Unica(p)?.Pdf.Ruta is not { } ruta) return;
        if (File.Exists(ruta)) { _modulo.Dialogos.Abrir(ruta); return; }
        _modulo.Dialogos.MostrarErrores("No encuentro el PDF", [new Nucleo.Resultados.Error("FacturasCorreo.SinPdf", "El PDF ya no está en el disco.", ruta,
            "QuickMail lo ha movido o borrado, o se ha limpiado la carpeta temporal.", "Pulsa «Buscar de nuevo» y vuelve a abrirlo.")]);
    }

    private void CopiarRuta(object? p)
    {
        if (Unica(p)?.Pdf.Ruta is not { } ruta) return;
        if (_modulo.Dialogos.Copiar(ruta)) _modulo.Avisar("Ruta del PDF copiada.");
        else _modulo.Dialogos.MostrarErrores("No he podido copiar", [new Nucleo.Resultados.Error("FacturasCorreo.CopiarFallo",
            "No he podido copiar la ruta al portapapeles.", null, "Otro programa lo tenía ocupado en ese momento.", "Vuelve a intentarlo dentro de un momento.")]);
    }

    private async Task VerCorreoAsync(object? p)
    {
        if (Unica(p) is not { } fila) return;
        Ocupado = true;
        try
        {
            var r = await _accesos.Servicio.CorreoAsync(_modulo.Servicios.Trabajo.IdSociedad, fila.Pdf);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido leer el correo", r.Errores); return; }
            _modulo.Dialogos.MostrarCorreo(r.Valor, _textoCuentas.GetValueOrDefault(fila.Pdf.Correo.Cuenta, fila.Pdf.Correo.Cuenta) + " · " + fila.Pdf.Correo.Carpeta);
        }
        finally { Ocupado = false; }
    }

    private async Task TraerAsync(object? p)
    {
        var filas = Elegidas(p).Where(f => f.Pdf.PorRevisar).ToList();
        if (filas.Count == 0) return;
        var avisos = new List<string>();
        var dup = filas.Count(f => f.Estado == EstadoPdfCorreo.PosibleDuplicada);
        var scan = filas.Count(f => f.Estado == EstadoPdfCorreo.SinTexto);
        var nof = filas.Count(f => f.Estado == EstadoPdfCorreo.NoPareceFactura);
        if (dup > 0) avisos.Add($"{Formatos.Plural(dup, "es posible duplicada", "son posibles duplicadas")}: ya hay una factura del mismo proveedor y número. Tráela solo si es otra (p. ej. una rectificativa).");
        if (scan > 0) avisos.Add($"{Formatos.Plural(scan, "está escaneada", "están escaneadas")}: se leerán con el OCR de AWS, que cuesta por página.");
        if (nof > 0) avisos.Add($"{Formatos.Plural(nof, "no parece factura", "no parecen factura")}: se registrarán igualmente para que las revises.");
        avisos.Add("Se copian a la carpeta de compras del ejercicio y se registran como la recepción por correo, con alta automática del proveedor si no existe. No se contabiliza nada.");
        var opcion = _modulo.Dialogos.Preguntar("Traer a Facturas de compra",
            filas.Count == 1 ? $"¿Traigo {filas[0].NombrePdf} a Facturas de compra, sin contabilizar?" : $"¿Traigo estos {filas.Count} PDF a Facturas de compra, sin contabilizar?",
            avisos,
            new OpcionMensaje("Traer", "Registra los PDF en Facturas de compra sin contabilizar", Principal: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (opcion != 0) return;
        _cancelar = new CancellationTokenSource();
        Ocupado = true;
        var progreso = new Progress<ProgresoBarrido>(x => { Progreso = $"{x.Fase} {x.Hechos + 1:#,##0} de {x.Total:#,##0}"; Porcentaje = x.Total > 0 ? 100d * x.Hechos / x.Total : 0; });
        IReadOnlyList<PdfTraido> resultado = [];
        try
        {
            resultado = await Task.Run(() => _accesos.Servicio.TraerAsync(_modulo.Servicios.Trabajo, filas.Select(f => f.Pdf).ToList(), progreso, _cancelar.Token));
        }
        catch (OperationCanceledException) { _modulo.Avisar("Cancelado: los PDF ya traídos se quedan en Facturas de compra."); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido traer los PDF", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasCorreo.TraerFallo",
                "No he podido terminar de traer los PDF: los que ya estaban traídos se quedan en Facturas de compra.",
                "No he podido comunicarme con la base de datos o la carpeta de compras, o ha fallado algo inesperado.",
                "Mira en Facturas de compra cuáles han llegado y vuelve a traer el resto; si se repite, pulsa «Copiar» y pásaselo a quien te da soporte.")]);
        }
        finally { _cancelar?.Dispose(); _cancelar = null; Ocupado = false; Progreso = ""; }
        var traidos = resultado.Count(r => r.Traido);
        var fallidos = resultado.Where(r => !r.Traido).Select(r => r.Mensaje).ToList();
        if (traidos > 0) _modulo.Avisar($"{traidos} PDF {(traidos == 1 ? "traído" : "traídos")} a Facturas de compra, sin contabilizar. Revísalos allí.");
        if (fallidos.Count > 0)
            _modulo.Dialogos.Preguntar("Algunos PDF no se han traído", $"{Formatos.Plural(fallidos.Count, "PDF no se ha traído", "PDF no se han traído")}; los demás sí.", fallidos,
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        if (traidos > 0) _modulo.FacturaCambiada(null);
        Repintar();
    }

    private async Task DescartarAsync(object? p)
    {
        var filas = Elegidas(p).Where(f => f.Pdf.Md5 is not null && f.Estado != EstadoPdfCorreo.Descartada).ToList();
        if (filas.Count == 0) return;
        var remitentes = filas.Select(f => f.De).Distinct().ToList();
        var respuesta = _modulo.Dialogos.PedirDescarteCorreo(filas.Count, remitentes.Count == 1 ? remitentes[0] : null, MotivosDescarte);
        if (respuesta is not { } r) return;
        Ocupado = true;
        try
        {
            await _accesos.Servicio.DescartarAsync(_modulo.Servicios.Trabajo.IdSociedad, filas.Select(f => f.Pdf).ToList(), r.Motivo, r.ExcluirRemitentes, Operador);
            _modulo.Avisar($"{filas.Count} PDF {(filas.Count == 1 ? "descartado" : "descartados")}." +
                (r.ExcluirRemitentes ? $" No se propondrán más PDF de {(remitentes.Count == 1 ? remitentes[0] : "esos remitentes")}: se quita en Integraciones › Eudora QuickMail." : ""));
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido descartarlos", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasCorreo.DescartarFallo",
                "No he podido guardar el descarte: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        Repintar();
    }

    private async Task VolverAMostrarAsync(object? p)
    {
        var filas = Elegidas(p).Where(f => f.Estado == EstadoPdfCorreo.Descartada).ToList();
        if (filas.Count == 0) return;
        Ocupado = true;
        try
        {
            await _accesos.Servicio.VolverAMostrarAsync(_modulo.Servicios.Trabajo, filas.Select(f => f.Pdf).ToList());
            _modulo.Avisar($"{Formatos.Plural(filas.Count, "PDF vuelve", "PDF vuelven")} a Por revisar.");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido volver a mostrarlos", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasCorreo.VolverFallo",
                "No he podido quitar la marca de descartado: no ha cambiado nada.", "No he podido comunicarme con la base de datos o ha fallado algo inesperado.",
                "Vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        Repintar();
    }
}
