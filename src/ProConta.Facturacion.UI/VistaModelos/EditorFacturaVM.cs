using ProConta.UI.Base.Atajos;
using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows.Input;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.FormasPago;
using ProConta.Organizacion.Sociedades;
using ProConta.Seguridad.Permisos;
using ProConta.Terceros.Roles;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Incidencia del resumen de errores, con su acción correctora si la hay.</summary>
public sealed record IncidenciaVM(string Mensaje, bool EsAviso, string? TextoAccion, ICommand? Accion)
{
    public bool TieneAccion => Accion is not null;
}

/// <summary>Apunte de la vista previa del asiento.</summary>
public sealed record ApunteVistaPrevia(string Cuenta, string Concepto, string Debe, string Haber, bool FaltaCuenta);

/// <summary>Base y cuota de un tipo de IVA.</summary>
public sealed record DesgloseVM(string Tipo, string Base, string Cuota);

/// <summary>
/// Editor de una factura de venta (facturacion/pantallas, prototipo sources/maquetas/FacturaBorrador): un borrador se
/// edita y se guarda sin número; validarlo asigna el número, congela el cliente y genera el asiento. Una factura validada
/// se ve en solo lectura y solo se cambian sus notas internas. Con la casilla «Periódica» (facturacion/programadas) el
/// mismo editor edita una factura programada: la factura es su plantilla y la pestaña «Programación», su cadencia.
/// </summary>
public sealed partial class EditorFacturaVM : ModeloVista, IPestanaTrabajo, INotifyDataErrorInfo, IEdicionEnCurso
{
    private readonly ModuloFacturacion _modulo;
    private readonly ServiciosFacturacion _s;
    private readonly Dictionary<string, string> _errores = new(StringComparer.Ordinal);
    private FacturaVenta _f = new();
    private string _firmaGuardada = "";
    private object? _vista;
    private bool _puedeEditar;
    private bool _puedeValidar;
    private bool _puedeRectificar;
    private bool _veriFactuActivo;
    private bool _cargando = true;
    private bool _guardadoFallido;
    private string? _errorCarga;
    private ClienteElegible? _cliente;
    private CuentaRol? _cuentaCliente;
    private CuentaRol? _cuentaRetencion;
    private ConfiguracionEjercicio? _config;
    private IReadOnlyList<decimal> _tiposIva = [21m, 10m, 4m, 0m];
    private IReadOnlyList<TipoFacturaAeat> _tiposFactura = [];
    private IReadOnlyList<OpcionCentroCoste> _centros = [SinCentro];
    private IReadOnlyList<ActivoLinea> _activos = [];
    private IReadOnlyDictionary<int, string> _seriesPorCentro = new Dictionary<int, string>();
    private bool _validadaModificable;
    private int? _idClienteCongelado;
    private static readonly OpcionCentroCoste SinCentro = new(null, "Sin centro");
    private string _fechaFactura = "", _fechaOperacion = "", _periodoDesde = "", _periodoHasta = "", _diaPago = "", _retencion = "";
    private FacturaProgramada? _p;
    private string _inicio = "", _diaEmision = "", _fechaFin = "", _repeticiones = "";
    private int _tipoFinal;

    internal EditorFacturaVM(ModuloFacturacion modulo)
    {
        _modulo = modulo;
        _s = modulo.Servicios;
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => PuedeGuardar);
        DescartarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
        ValidarCommand = new ComandoDelegado(() => _ = ValidarAsync(), () => EsBorrador && !EsProgramada && _puedeValidar && !_cargando);
        DuplicarCommand = new ComandoDelegado(() => _ = DuplicarAsync(), () => Guardada && _puedeEditar && !_cargando);
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => MostrarEliminar && _puedeEditar && !_cargando);
        VolverABorradorCommand = new ComandoDelegado(() => _ = VolverABorradorAsync(), () => MostrarVolverABorrador && _puedeValidar && !_cargando && !_enviandoVeriFactu);
        RectificarCommand = new ComandoDelegado(() => _ = RectificarAsync(), () => PuedeRectificar);
        PdfCommand = new ComandoDelegado(() => _ = PdfAsync(), () => _p is null && !_f.EsNueva && !_cargando);
        BuscarClienteCommand = new ComandoDelegado(() => _ = BuscarClienteAsync(), () => EditableCliente);
        AsignarCuentaClienteCommand = new ComandoDelegado(() => _ = AsignarCuentaAsync(ClaseCuentaRol.Cliente), () => _cliente is not null && Editable);
        AsignarCuentaRetencionCommand = new ComandoDelegado(() => _ = AsignarCuentaAsync(ClaseCuentaRol.Retencion), () => _cliente is not null && Editable);
        AbrirFichaCommand = new ComandoDelegado(() => { if (_cliente is not null) _modulo.AbrirFichaTercero(_cliente.IdTercero); }, () => _cliente is not null);
        AnadirLineaCommand = new ComandoDelegado(() => _ = AnadirLineaAsync(), () => EditableLineas);
        BuscarCuentaLineaCommand = new ComandoDelegado(p => { if (p is LineaFacturaVM l) _ = BuscarCuentaLineaAsync(l); }, _ => EditableLineas);
        QuitarLineaCommand = new ComandoDelegado(p => { if (p is LineaFacturaVM l) QuitarLinea(l); }, _ => EditableLineas);
        SubirLineaCommand = new ComandoDelegado(p => { if (p is LineaFacturaVM l) MoverLinea(l, -1); }, p => EditableLineas && p is LineaFacturaVM l && Lineas.IndexOf(l) > 0);
        BajarLineaCommand = new ComandoDelegado(p => { if (p is LineaFacturaVM l) MoverLinea(l, 1); }, p => EditableLineas && p is LineaFacturaVM l && Lineas.IndexOf(l) is var i && i >= 0 && i < Lineas.Count - 1);
        EnviarCorreoCommand = new ComandoDelegado(() => _ = EnviarCorreoAsync(), () => PuedeEnviarCorreo);
        EnviarWhatsAppCommand = new ComandoDelegado(() => _ = EnviarWhatsAppAsync(), () => PuedeEnviarWhatsApp);
        EnviarVeriFactuCommand = new ComandoDelegado(() => _ = EnviarVeriFactuAsync(), () => PuedeEnviarVeriFactu);
        VolverCommand = new ComandoDelegado(() => { if (_p is null) _modulo.VolverAlListado(); else _modulo.VolverAProgramadas(); });
        UsarSugerenciaCommand = new ComandoDelegado(UsarSugerencia, () => Editable && _sugerencia is not null && _p?.IndiceRevision != _sugerencia.Value.Indice);
        AbrirRevisionesCommand = new ComandoDelegado(() => _modulo.AbrirRevisiones(), () => _s.Revisiones is not null);
        Lineas.CollectionChanged += (_, _) => AvisarRevision();
    }

    public int IdFactura => _p is null ? _f.IdFactura : 0;
    public int IdProgramada => _p?.IdFacturaProgramada ?? 0;

    /// <summary>Ya está guardada (la factura o la programada).</summary>
    private bool Guardada => _p is null ? !_f.EsNueva : !_p.EsNueva;

    // ---------- pestaña ----------

    public string Titulo => _cargando && _f.EsNueva && _errorCarga is null ? "Factura…" : _p is not null ? (_p.EsNueva ? "Programada nueva" : $"Programada {_p.Rotulo}") : _f.Rotulo;
    public string Ayuda => (_p is not null ? $"Factura programada: plantilla y programación ({_p.TextoEstado.ToLowerInvariant()})"
                              : EsBorrador ? "Borrador de factura de venta" : $"Factura {_f.Rotulo} ({TextosEstado.Texto(_f.Estado).ToLowerInvariant()})") +
                           (TieneCambios ? ". Cambios sin guardar" : "");
    public string Icono => "doc";
    public bool TieneCambios => !_cargando && (_campoEnEdicion is not null || Firma() != _firmaGuardada);

    private string? _campoEnEdicion;

    /// <summary>Campo que se está escribiendo: cuenta como cambio desde la primera tecla (usabilidad/guardar-en-un-paso).</summary>
    public string? CampoEnEdicion
    {
        get => _campoEnEdicion;
        set
        {
            if (_campoEnEdicion == value) return;
            _campoEnEdicion = value;
            Cambio();
        }
    }
    public bool GuardadoFallido { get => _guardadoFallido; private set => Fijar(ref _guardadoFallido, value); }
    public object Vista => _vista ??= new Vistas.VistaEditorFactura { DataContext = this };

    public IReadOnlyList<string> DescribirCambios() => !TieneCambios ? []
        : _p is not null ? [$"{Titulo}: cambios en la programada"]
        : [$"{_f.Rotulo}: {(EsBorrador ? "cambios en el borrador" : _validadaModificable ? "cambios en la factura" : "notas internas")}"];

    Task<bool> IPestanaTrabajo.GuardarAsync() => GuardarAsync();

    public void AlCerrar() => _modulo.EditorCerrado(this);

    // ---------- estado ----------

    public bool Cargando { get => _cargando; private set { if (Fijar(ref _cargando, value)) TodoCambiado(); } }
    public string? ErrorCarga { get => _errorCarga; private set => Fijar(ref _errorCarga, value); }
    public bool EsBorrador => _f.EsBorrador;
    public bool EsRectificativa => _f.EsRectificativa;
    public bool EsValidada => !_f.EsBorrador;
    public bool Editable => (EsBorrador || _validadaModificable) && _puedeEditar;
    /// <summary>Se muestran los datos actuales del cliente: es un borrador o se ha cambiado el cliente de una validada, aún sin guardar.</summary>
    private bool ClienteSinCongelar => EsBorrador || _f.IdCliente != _idClienteCongelado || _f.RecargarDatosCliente;
    public bool SoloLectura => !Editable;
    public bool EditableCliente => Editable && !_f.EsRectificativa;
    public bool EditableLineas => Editable && !_f.EsRectificativa;
    public bool EditableNotas => _puedeEditar;
    public bool NotasSoloLectura => !EditableNotas;
    public bool PuedeGuardar => TieneCambios && _puedeEditar;
    public bool PuedeRectificar => _puedeRectificar && _f.Estado == EstadoFactura.Validada && !_f.EsRectificativa && !_cargando;
    public string TextoGuardar => Editable ? "Guardar" : "Guardar notas";
    public string AyudaGuardar => CatalogoAtajos.Actual.ConTecla(OperativasPlataforma.Guardar,
        _p is not null ? "Guarda la programada; los cambios solo afectan a las facturas que se generen después"
        : EsBorrador ? "Guarda el borrador sin numerarlo"
        : _validadaModificable ? "Guarda los cambios de la factura; si afectan al asiento, antes avisa de cómo se deshace su exportación"
        : "Guarda las notas internas");
    public string TextoEliminar => _p is not null ? "Eliminar programada" : EsRectificativa ? "Eliminar rectificativa" : "Eliminar borrador";
    public string AyudaEliminar => _p is not null ? "Borra la programada si aún no ha generado ninguna factura; si ya tiene, páusala" : "Borra el borrador; no consume número";
    public string AyudaDuplicar => _p is not null ? "Crea otra programada igual, pausada y sin facturas generadas" : "Crea otro borrador con el mismo cliente y líneas, sin número ni fechas";

    public string TextoVolver => _p is null ? "Volver a Facturas" : "Volver a Facturas programadas";

    public string TextoEstado => _p?.TextoEstado ?? TextosEstado.Texto(_f.Estado);
    public string Subtitulo => $"{(_cliente?.Nombre ?? NombreClienteFactura ?? "Sin cliente")} · " +
        (_p is not null ? (_p.ProximaCalculada is { } pr ? $"próxima emisión {Formatos.Fecha(pr)}" : "sin emisiones pendientes")
            : _f.FechaFactura is { } d ? Formatos.Fecha(d) : "Fecha al validar");
    private string? NombreClienteFactura => _f.Cliente.EstaVacia ? null : _f.Cliente.NombreVisible;
    public string? TextoRectifica => _f.EsRectificativa && _f.NumeroFacturaRectificada is { } n ? $"Rectifica a {n}" : null;
    public bool SinVeriFactu => _veriFactuActivo && _f.SinVeriFactu && !_f.EsBorrador;
    private ProConta.Facturacion.VeriFactu.AceptacionVeriFactu? _aceptacion;
    /// <summary>Marca de pruebas (facturacion/verifactu/pdf-qr): la AEAT la aceptó en su entorno de pruebas, sin validez fiscal.</summary>
    public bool VeriFactuPruebas => _aceptacion is { Pruebas: true } && !_f.EsBorrador;
    public string AyudaVeriFactuPruebas => "Aceptada en el entorno de pruebas de la AEAT: no tiene validez fiscal y su PDF lleva la marca «PRUEBAS»." +
        (string.IsNullOrWhiteSpace(_aceptacion?.Csv) ? "" : $" CSV de la AEAT: {_aceptacion!.Csv!.Trim()}.");

    /// <summary>«Enviar a VeriFactu» solo se ve con el parámetro general activado y la factura numerada pero sin aceptar por la AEAT.</summary>
    public bool MostrarEnviarVeriFactu => _p is null && _veriFactuActivo && _f.Estado == EstadoFactura.PendienteValidar;
    /// <summary>«Volver a borrador» en una pendiente de validar: antes pregunta a la AEAT si la tiene.</summary>
    public bool MostrarVolverABorrador => _p is null && _f.Estado == EstadoFactura.PendienteValidar;
    /// <summary>«Eliminar» en un borrador sin número (uno numerado no se borra: dejaría un hueco en la serie).</summary>
    public bool MostrarEliminar => EsBorrador && _f.NumeroFactura is null;
    private bool PuedeEnviarVeriFactu => MostrarEnviarVeriFactu && _puedeValidar && !_cargando && !_enviandoVeriFactu;
    private bool _enviandoVeriFactu;
    public bool MostrarPdf => _p is null;

    /// <summary>«Enviar por correo…» se ofrece en una factura validada, sin volver al listado (facturacion/pantallas 2026-11-15).</summary>
    public bool MostrarEnviarCorreo => _p is null && EsValidada && _f.Estado != EstadoFactura.PendienteValidar && _modulo.Correo is not null;
    private bool PuedeEnviarCorreo => MostrarEnviarCorreo && !_cargando && !TieneCambios;
    /// <summary>«Enviar por WhatsApp…» junto a «Enviar por correo…», con WhatsApp activo (integraciones/whatsapp E4).</summary>
    public bool MostrarEnviarWhatsApp => _p is null && EsValidada && _f.Estado != EstadoFactura.PendienteValidar && _modulo.WhatsApp is not null;
    private bool PuedeEnviarWhatsApp => MostrarEnviarWhatsApp && !_cargando && !TieneCambios;
    public string TextoPdf => EsBorrador ? "Proforma en PDF" : "PDF";
    public string AyudaPdf => EsBorrador
        ? "Abre una proforma del borrador, sin número ni validez fiscal, con sus cambios guardados"
        : _f.Estado == EstadoFactura.PendienteValidar
        ? "Abre un PDF provisional con su número, sin QR y marcado «Pendiente de la AEAT»; no se archiva ni se envía hasta que la AEAT la acepte"
        : "Abre el PDF de la factura y lo archiva si aún no lo está; el número y los importes no cambian";

    /// <summary>Banda de solo lectura: factura validada o perfil de consulta.</summary>
    public string? MotivoSoloLectura =>
        _cargando ? null
        : !EsBorrador && _validadaModificable && _puedeEditar ? null
        : _f.Estado == EstadoFactura.PendienteValidar ? "Esta factura ya tiene número y está pendiente de que la AEAT la acepte: solo puedes cambiar sus notas internas. Pulsa «Enviar a VeriFactu» para reintentarlo o «Volver a borrador» para corregirla."
        : !EsBorrador ? "Esta factura ya se ha enviado a VeriFactu o está rectificada: solo puedes cambiar sus notas internas. Para corregirla, crea una rectificativa."
        : !_puedeEditar ? "Tu perfil es de consulta: puedes ver el borrador pero no cambiarlo."
        : null;

    public string? AvisoBorradorNumerado => EsBorradorNumerado
        ? $"Esta factura volvió a borrador para corregirla y conserva su número {_f.NumeroFactura} y su fecha, que no cambian: corrige lo que haga falta y valídala de nuevo. No se puede eliminar porque dejaría un hueco en la serie."
        : null;

    public string? AvisoRectificativa => _f.EsRectificativa && EsBorrador
        ? "Las cantidades van en negativo: la rectificativa anula por completo a la original. El cliente y las líneas son los de la original y no se cambian; puedes ajustar la descripción, las fechas y las notas."
        : null;

    public string TextoCabeceraCliente => _p is not null ? "cada factura generada copia sus datos al validarse" : EsBorrador ? "los datos se copian a la factura al validarla" : ClienteSinCongelar ? "los datos se copian a la factura al guardar" : "datos copiados al validar; los cambios posteriores en Terceros no la alteran";

    // ---------- cliente ----------

    public bool HayCliente => _cliente is not null || !_f.Cliente.EstaVacia;
    public string NombreCliente => ClienteSinCongelar ? _cliente?.Nombre ?? "" : NombreClienteFactura ?? _cliente?.Nombre ?? "";
    public string NifCliente => ClienteSinCongelar ? _cliente?.Nif ?? "Sin NIF" : _f.Cliente.Nif ?? "";
    public string DomicilioCliente => ClienteSinCongelar ? _cliente?.Domicilio ?? "" : _f.Cliente.DomicilioEnUnaLinea;
    public string TextoBuscarCliente => _cliente is null ? "Buscar cliente…" + (CatalogoAtajos.Actual.Tecla(OperativasPlataforma.AbrirBuscador) is { Length: > 0 } t ? $" ({t})" : "") : "Cambiar cliente…";
    public string CuentaCliente => _cuentaCliente is null ? $"Sin cuenta en {_s.Trabajo.IdSociedad}" : Rotulo(_cuentaCliente);
    public bool FaltaCuentaCliente => _cliente is not null && _cuentaCliente is not { ExisteEnEjercicio: true };
    public string CuentaRetencion => _cuentaRetencion is null ? (_f.TipoRetencion > 0 ? "Sin cuenta (hace falta: hay retención)" : "Sin cuenta") : Rotulo(_cuentaRetencion);
    public bool FaltaCuentaRetencion => _cliente is not null && _f.TipoRetencion > 0 && _cuentaRetencion is not { ExisteEnEjercicio: true };
    /// <summary>Id del cliente y su cuenta contable en la sociedad, en corto para la cabecera compacta del cliente.</summary>
    public string CodigoCliente => _f.IdCliente is int id ? $"Cliente {id}" : "";
    public string CuentaClienteCorta => _cuentaCliente is { ExisteEnEjercicio: true } c ? c.EnEjercicio!.Codigo : "Sin cuenta";
    public string? NumeroAsiento => _p is not null ? "vista previa: cada factura generada tendrá el suyo al validarse"
        : _f.IdAsientoContable is int a ? $"generado al validar · id {a}" : EsBorrador ? "se generará al validar" : "sin asiento: contabilízala desde Facturas";

    private string Rotulo(CuentaRol r) => r.ExisteEnEjercicio
        ? $"{r.EnEjercicio!.Codigo} · {r.EnEjercicio.Nombre}"
        : $"{r.Codigo} (aún no existe en {_s.Trabajo.Ejercicio})";

    // ---------- cabecera ----------

    public ObservableCollection<Serie> Series { get; } = [];
    public ObservableCollection<TipoFacturaAeat> TiposFactura { get; } = [];
    public ObservableCollection<FormaPago> FormasPago { get; } = [];

    public Serie? Serie
    {
        get => Series.FirstOrDefault(s => s.IdSerie == _f.IdSerie);
        set { if (value is not null && value.IdSerie != _f.IdSerie) { _f.IdSerie = value.IdSerie; Cambio(); } }
    }

    public bool PuedeCambiarSerie => Editable && EsBorrador && !_f.EsRectificativa && !EsBorradorNumerado;
    /// <summary>El tipo se elige en un borrador; en una rectificativa, entre R1 y R4 (la de una simplificada es siempre R5).</summary>
    public bool PuedeCambiarTipo => Editable && EsBorrador && (!_f.EsRectificativa || _f.TipoFactura != "R5");
    /// <summary>Pendiente que volvió a borrador: conserva su número y su fecha (facturacion/verifactu/recuperacion-rectificativas).</summary>
    public bool EsBorradorNumerado => _p is null && EsBorrador && _f.NumeroFactura is not null;
    /// <summary>La fecha de factura no se escribe: factura de solo lectura o borrador que ya tiene número.</summary>
    public bool FechaFacturaFija => SoloLectura || EsBorradorNumerado;

    public TipoFacturaAeat? TipoFactura
    {
        get => TiposFactura.FirstOrDefault(t => t.Codigo == _f.TipoFactura);
        set { if (value is not null && value.Codigo != _f.TipoFactura) { _f.TipoFactura = value.Codigo; Cambio(); } }
    }

    public string Numero => _p is not null ? "Uno por factura" : _f.NumeroFactura ?? "Se asigna al validar";

    public FormaPago? FormaPago
    {
        get => FormasPago.FirstOrDefault(f => f.Id == _f.FormaDePago);
        set { if (value?.Id != _f.FormaDePago) { _f.FormaDePago = value?.Id; Cambio(); } }
    }

    public string FechaFactura { get => _fechaFactura; set => FijarFecha(ref _fechaFactura, value, nameof(FechaFactura), d => _f.FechaFactura = d); }
    public string FechaOperacion { get => _fechaOperacion; set => FijarFecha(ref _fechaOperacion, value, nameof(FechaOperacion), d => _f.FechaOperacion = d); }
    public string PeriodoDesde { get => _periodoDesde; set => FijarFecha(ref _periodoDesde, value, nameof(PeriodoDesde), d => { _f.FechaInicioValidez = d; if (_p is not null) AvisarProgramacion(); }); }
    public string PeriodoHasta { get => _periodoHasta; set => FijarFecha(ref _periodoHasta, value, nameof(PeriodoHasta), d => { _f.FechaFinValidez = d; if (_p is not null) AvisarProgramacion(); }); }

    public string DiaPago
    {
        get => _diaPago;
        set
        {
            _diaPago = value ?? "";
            if (_diaPago.Trim().Length == 0) { _f.DiaDePago = null; QuitarError(nameof(DiaPago)); }
            else if (byte.TryParse(_diaPago.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var d) && d <= 31) { _f.DiaDePago = d; QuitarError(nameof(DiaPago)); }
            else PonerError(nameof(DiaPago), "El día de pago es un número del 1 al 31 (0 o vacío si no hay día fijo).");
            Avisar();
            Cambio();
        }
    }

    public string Retencion
    {
        get => _retencion;
        set
        {
            _retencion = value ?? "";
            if (_retencion.Trim().Length == 0) { _f.TipoRetencion = 0m; QuitarError(nameof(Retencion)); }
            else if (Texto.LeerNumero(_retencion, out var r) && r is >= 0m and <= 100m) { _f.TipoRetencion = r; QuitarError(nameof(Retencion)); }
            else PonerError(nameof(Retencion), "La retención es un porcentaje entre 0 y 100.");
            Avisar();
            Cambio();
            // La retención cambia el total a cobrar y el asiento, no solo su rótulo.
            Avisar(nameof(CuentaRetencion), nameof(FaltaCuentaRetencion));
            AvisarTotales();
        }
    }

    public string Descripcion
    {
        get => _f.Descripcion;
        set { _f.Descripcion = value ?? ""; Avisar(); Cambio(); }
    }

    /// <summary>Motivo de la rectificación (solo en rectificativas): se pide al crearla y se puede ajustar mientras es borrador.</summary>
    public string Motivo
    {
        get => _f.MotivoRectificacion ?? "";
        set { _f.MotivoRectificacion = string.IsNullOrWhiteSpace(value) ? null : value; QuitarError(nameof(Motivo)); Avisar(); Cambio(); }
    }

    /// <summary>
    /// Descripción abreviada (facturacion/descripcion-abreviada 2026-11-16): la que la conciliación N43 añade al concepto de los apuntes
    /// de banco. Como las notas, se puede cambiar también en una factura validada.
    /// </summary>
    public string DescripcionAbreviada
    {
        get => _f.DescripcionAbreviada ?? "";
        set { _f.DescripcionAbreviada = string.IsNullOrEmpty(value) ? null : value; Avisar(); Cambio(); }
    }

    public int LongitudDescripcionAbreviada => ReglasFactura.LongitudDescripcionAbreviada;

    public string Notas
    {
        get => _f.NotasInternas ?? "";
        set { _f.NotasInternas = string.IsNullOrEmpty(value) ? null : value; Avisar(); Cambio(); }
    }

    private void FijarFecha(ref string campo, string? valor, string propiedad, Action<DateTime?> fijar)
    {
        campo = valor ?? "";
        if (Texto.LeerFecha(campo, out var d))
        {
            fijar(d);
            QuitarError(propiedad);
            if (d is not null) campo = Texto.Fecha(d);
        }
        else PonerError(propiedad, $"«{valor}» no es una fecha. Escríbela como día/mes/año (por ejemplo 1/3/2027).");
        Avisar(propiedad);
        Avisar(nameof(Subtitulo));
        Cambio();
    }

    // ---------- programada ----------

    /// <summary>El editor tiene una programada (casilla «Periódica» marcada).</summary>
    public bool EsProgramada => _p is not null;
    public bool EsFactura => _p is null;
    public bool MostrarValidar => EsBorrador && _p is null;

    /// <summary>
    /// Solo se cambia antes de guardar: una programada guardada no vuelve a ser factura, ni al revés. La pantalla ya no
    /// tiene la casilla «Periódica» (2026-11-15): una programada nace con «Nueva programada» o con «Programar…».
    /// </summary>
    public bool PuedeCambiarPeriodica => Editable && (_p is null ? _f.EsNueva : _p.EsNueva);

    public bool Periodica
    {
        get => _p is not null;
        set
        {
            if (value == (_p is not null) || !PuedeCambiarPeriodica) { Avisar(); return; }
            if (value)
            {
                _p = FacturaProgramada.DesdePlantilla(_f, DateTime.Today);
                _periodoDesde = Texto.Fecha(_f.FechaInicioValidez);
                _periodoHasta = Texto.Fecha(_f.FechaFinValidez);
                CargarCamposProgramacion();
            }
            else _p = null;
            foreach (var e in new[] { nameof(FechaInicioProgramacion), nameof(DiaEmision), nameof(FechaFinProgramacion), nameof(Repeticiones) }) QuitarError(e);
            TodoCambiado();
            Cambio();
        }
    }

    public string EtiquetaPeriodoDesde => _p is not null ? "Primer periodo desde" : "Periodo desde";
    public string AyudaPeriodoDesde => _p is not null ? "Primer día del periodo de la primera factura; en cada factura avanza según la periodicidad" : "Primer día del periodo facturado";
    public string AyudaPeriodoHasta => _p is not null ? "Último día del periodo de la primera factura (avanza igual; un 31 sigue siendo el último día del mes)" : "Último día del periodo facturado; no puede ser anterior al primero";

    public IReadOnlyList<Periodicidad> Periodicidades => Periodicidad.Todas;

    public Periodicidad? PeriodicidadElegida
    {
        get => _p?.Periodicidad;
        set
        {
            if (_p is null || value is null || value == _p.Periodicidad) return;
            _p.Periodicidad = value;
            AvisarProgramacion();
            Cambio();
        }
    }

    public string FechaInicioProgramacion
    {
        get => _inicio;
        set => FijarFecha(ref _inicio, value, nameof(FechaInicioProgramacion), d => { if (_p is not null) _p.FechaInicio = d; AvisarProgramacion(); });
    }

    public string DiaEmision
    {
        get => _diaEmision;
        set
        {
            _diaEmision = value ?? "";
            if (_p is null) return;
            if (_diaEmision.Trim().Length == 0) { _p.DiaEmision = null; QuitarError(nameof(DiaEmision)); }
            else if (byte.TryParse(_diaEmision.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var d) && d is >= 1 and <= 31) { _p.DiaEmision = d; QuitarError(nameof(DiaEmision)); }
            else PonerError(nameof(DiaEmision), "El día de emisión es un número del 1 al 31; del 29 al 31 cuentan desde el final del mes (31 = último día).");
            Avisar();
            AvisarProgramacion();
            Cambio();
        }
    }

    public IReadOnlyList<string> OpcionesFinal { get; } = ["Sin final", "En una fecha", "Tras un número de facturas"];

    /// <summary>0 sin final, 1 en una fecha (FechaFin), 2 tras un número de facturas (NumeroRepeticiones).</summary>
    public int TipoFinal
    {
        get => _tipoFinal;
        set
        {
            if (_p is null || value == _tipoFinal || value is < 0 or > 2) return;
            _tipoFinal = value;
            if (value != 1) { _p.FechaFin = null; _fechaFin = ""; QuitarError(nameof(FechaFinProgramacion)); }
            if (value != 2) { _p.NumeroRepeticiones = null; _repeticiones = ""; QuitarError(nameof(Repeticiones)); }
            Avisar(nameof(TipoFinal), nameof(FinPorFecha), nameof(FinPorRepeticiones), nameof(FechaFinProgramacion), nameof(Repeticiones));
            AvisarProgramacion();
            Cambio();
        }
    }

    public bool FinPorFecha => _tipoFinal == 1;
    public bool FinPorRepeticiones => _tipoFinal == 2;

    public string FechaFinProgramacion
    {
        get => _fechaFin;
        set => FijarFecha(ref _fechaFin, value, nameof(FechaFinProgramacion), d => { if (_p is not null) _p.FechaFin = d; AvisarProgramacion(); });
    }

    public string Repeticiones
    {
        get => _repeticiones;
        set
        {
            _repeticiones = value ?? "";
            if (_p is null) return;
            if (_repeticiones.Trim().Length == 0) { _p.NumeroRepeticiones = null; QuitarError(nameof(Repeticiones)); }
            else if (int.TryParse(_repeticiones.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1) { _p.NumeroRepeticiones = n; QuitarError(nameof(Repeticiones)); }
            else PonerError(nameof(Repeticiones), "Escribe cuántas facturas genera en total (1 o más).");
            Avisar();
            AvisarProgramacion();
            Cambio();
        }
    }

    public bool AlGenerarBorrador
    {
        get => _p?.AlGenerar != AlGenerar.Validar;
        set { if (_p is null || !value || _p.AlGenerar == AlGenerar.Borrador) return; _p.AlGenerar = AlGenerar.Borrador; Avisar(nameof(AlGenerarBorrador), nameof(AlGenerarValidar)); Cambio(); }
    }

    public bool AlGenerarValidar
    {
        get => _p?.AlGenerar == AlGenerar.Validar;
        set { if (_p is null || !value || _p.AlGenerar == AlGenerar.Validar) return; _p.AlGenerar = AlGenerar.Validar; Avisar(nameof(AlGenerarBorrador), nameof(AlGenerarValidar)); Cambio(); }
    }

    public bool EnviarPorEmail
    {
        get => _p?.EnviarPorEmail == true;
        set { if (_p is null || value == _p.EnviarPorEmail) return; _p.EnviarPorEmail = value; Avisar(); Cambio(); }
    }

    public bool Activa
    {
        get => _p?.Activa == true;
        set { if (_p is null || value == _p.Activa) return; _p.Activa = value; Avisar(); AvisarProgramacion(); Cambio(); }
    }

    /// <summary>Encabezado de las próximas emisiones, o por qué no hay (sin fecha de inicio, finalizada).</summary>
    public string TextoProximas
    {
        get
        {
            if (_p is null) return "";
            if (_p.FechaInicio is null) return "Escribe la fecha de inicio para ver las próximas emisiones.";
            var n = _p.ProximosVencimientos(4).Count;
            return n == 0 ? "No le quedan facturas por emitir: está finalizada." : n == 1 ? "Próxima emisión y periodo que factura" : "Próximas emisiones y periodo que factura cada una";
        }
    }

    /// <summary>Las próximas cuatro emisiones, cada una con su periodo (facturacion/programadas 2026-12-21 10:50).</summary>
    public IReadOnlyList<VencimientoDetalle> ProximosVencimientos =>
        _p?.ProximosVencimientos(4).Select(v => new VencimientoDetalle(v)).ToList() ?? [];

    /// <summary>Aviso cuando las facturas no llevarán periodo.</summary>
    public string TextoPeriodoProximo =>
        _p is null || _p.ProximaCalculada is null || _p.PeriodoProximo is not (null, null) ? ""
        : "Las facturas no llevarán periodo: escribe el de la primera en «Datos de la factura».";

    /// <summary>
    /// Bajo «Primer periodo desde / hasta» de una programada que ya ha generado facturas: el periodo de la próxima, para
    /// no confundirlo con el de la primera (facturacion/programadas 2026-12-21 10:50).
    /// </summary>
    public string TextoPeriodoSiguiente =>
        _p is null || _p.FacturasGeneradas == 0 || _p.ProximaCalculada is null
        || ReglasProgramada.TextoPeriodo(_p.PeriodoProximo.Desde, _p.PeriodoProximo.Hasta) is not { Length: > 0 } t ? ""
        : $"Es el periodo de la primera factura. La próxima ({Formatos.Fecha(_p.ProximaCalculada.Value)}) factura el {t}.";

    public string TextoGeneradas => _p is null ? ""
        : _p.FacturasGeneradas == 0 ? "Aún no ha generado ninguna factura."
        : $"Ha generado {Formatos.Plural(_p.FacturasGeneradas, "factura", "facturas")}" + (_p.FechaUltimaGeneracion is { } u ? $"; la última, el {Formatos.Fecha(u)}." : ".");

    /// <summary>
    /// «Así saldrá la próxima factura»: la descripción general y los nombres de las líneas con los marcadores
    /// %FECHAINICIO% y %FECHAFIN% ya sustituidos por el periodo de la próxima factura (facturacion/pantallas 2026-11-15).
    /// </summary>
    public string VistaPreviaProxima
    {
        get
        {
            if (_p is null) return "";
            if (_p.ProximaCalculada is null) return "No le quedan facturas por emitir.";
            var (d, h) = _p.Periodo(_p.FacturasGeneradas);
            var textos = new List<string>();
            if (!string.IsNullOrWhiteSpace(_f.Descripcion)) textos.Add(MarcadoresPeriodo.Sustituir(_f.Descripcion, d, h));
            foreach (var l in _f.Lineas)
            {
                var nombre = MarcadoresPeriodo.Sustituir(l.Nombre, d, h);
                var descripcion = MarcadoresPeriodo.Sustituir(l.Descripcion, d, h);
                if (!string.IsNullOrWhiteSpace(nombre)) textos.Add("· " + nombre + (string.IsNullOrWhiteSpace(descripcion) ? "" : " — " + descripcion));
            }
            return textos.Count == 0 ? "Escribe la descripción general y las líneas para ver cómo saldrá." : string.Join(Environment.NewLine, textos);
        }
    }

    public string AyudaMarcadores => $"En la descripción y en las líneas, {MarcadoresPeriodo.Inicio} y {MarcadoresPeriodo.Fin} se sustituyen en cada factura por las fechas de su periodo.";

    public string MotivoEnvio => "Al generarla validada, la factura se envía por correo con su PDF a los emails del cliente marcados para facturas, en un lote con resumen al final. Si se genera como borrador, se envía después desde Facturas con «Enviar por correo…».";

    private void CargarCamposProgramacion()
    {
        if (_p is null) return;
        _inicio = Texto.Fecha(_p.FechaInicio);
        _diaEmision = _p.DiaEmision?.ToString(CultureInfo.InvariantCulture) ?? "";
        _fechaFin = Texto.Fecha(_p.FechaFin);
        _repeticiones = _p.NumeroRepeticiones?.ToString(CultureInfo.InvariantCulture) ?? "";
        _tipoFinal = _p.NumeroRepeticiones is not null ? 2 : _p.FechaFin is not null ? 1 : 0;
        CargarCamposRevision();
    }

    private void AvisarProgramacion() =>
        Avisar(nameof(TextoProximas), nameof(ProximosVencimientos), nameof(TextoPeriodoProximo), nameof(TextoPeriodoSiguiente), nameof(TextoEstado), nameof(Subtitulo), nameof(TextoGeneradas), nameof(Titulo), nameof(Ayuda), nameof(VistaPreviaProxima));

    // ---------- líneas, totales y asiento ----------

    public ObservableCollection<LineaFacturaVM> Lineas { get; } = [];
    public string TextoLineas => Formatos.Plural(Lineas.Count, "línea", "líneas") + (Editable && !EsRectificativa ? " · los importes se recalculan al escribir" : "");
    public bool SinLineas => Lineas.Count == 0;

    private TotalesFactura T => _f.Totales;
    public string TotalBase => Formatos.Importe(T.BaseImponible.Valor);
    public string TotalIva => Formatos.Importe(T.Iva.Valor);
    public string TotalSuplidos => Formatos.Importe(T.Suplidos.Valor);
    public string TotalBruto => Formatos.Importe(T.ImporteBruto.Valor);
    public string TextoRetencion => $"Retención {Texto.Porcentaje(_f.TipoRetencion)} %";
    public string TotalRetencion => Formatos.Importe(-T.Retencion.Valor);
    public string TotalACobrar => Formatos.Importe(T.ImporteTotal.Valor);
    public bool HaySuplidos => !T.Suplidos.EsCero;
    public bool HayRetencion => !T.Retencion.EsCero || _f.TipoRetencion != 0m;
    public bool HayVariosIva => CalculoFactura.Desglose(_f.Lineas).Count > 1;
    public IReadOnlyList<DesgloseVM> Desglose =>
        CalculoFactura.Desglose(_f.Lineas).Select(d => new DesgloseVM($"{Texto.Porcentaje(d.TipoIva)} %", Formatos.Numero(d.BaseImponible.Valor), Formatos.Numero(d.CuotaIva.Valor))).ToList();

    /// <summary>
    /// Vista previa del asiento con el mismo constructor que la contabilización: las cuentas que faltan se ven como «¿430?»,
    /// «¿473?» o «¿IVA?» en rojo.
    /// </summary>
    public IReadOnlyList<ApunteVistaPrevia> Asiento
    {
        get
        {
            if (!HayCliente || _f.Lineas.Count == 0) return [];
            var iva = new Dictionary<decimal, string>();
            foreach (var d in CalculoFactura.Desglose(_f.Lineas)) iva[d.TipoIva] = CuentasIva.Repercutido(d.TipoIva) ?? $"¿IVA {Texto.Porcentaje(d.TipoIva)} %?";
            var cuentas = new CuentasVenta(
                _cuentaCliente?.EnEjercicio?.Codigo ?? "¿430?",
                _cuentaRetencion?.EnEjercicio?.Codigo ?? "¿473?",
                iva,
                string.IsNullOrWhiteSpace(_config?.CuentaSuplido) ? "¿suplidos?" : _config!.CuentaSuplido,
                _seriesPorCentro);
            var copia = _f.Clonar();
            foreach (var l in copia.Lineas.Where(l => !l.EsSuplido && string.IsNullOrWhiteSpace(l.CuentaContable))) l.CuentaContable = "¿ingreso?";
            var asiento = AsientoVenta.Construir(copia, _s.Trabajo, cuentas, DateTime.Today, ClienteSinCongelar ? _cliente?.NombreAsiento : null);
            return asiento.Apuntes.Select(a => new ApunteVistaPrevia(a.CodigoCuenta, a.Descripcion ?? "",
                a.Debe.EsCero ? "" : Formatos.Numero(a.Debe.Valor), a.Haber.EsCero ? "" : Formatos.Numero(a.Haber.Valor), a.CodigoCuenta.StartsWith('¿'))).ToList();
        }
    }

    public string TextoAsientoVacio => "Elige el cliente y añade líneas para ver el asiento.";
    public IReadOnlyList<string> Historial => (_p?.LineasHistorial ?? _f.LineasHistorial).Reverse().ToList();

    // ---------- resumen de errores ----------

    public ObservableCollection<IncidenciaVM> Incidencias { get; } = [];
    public bool HayIncidencias => Incidencias.Count > 0;
    public string TituloIncidencias
    {
        get
        {
            var errores = Incidencias.Count(i => !i.EsAviso);
            var accion = _p is null ? "validar" : _p.Activa ? "guardar la programada activa (o desmarca «Activa» para guardarla pausada)" : "guardar la programada";
            return errores == 0 ? "Aviso" : errores == 1 ? $"No puedo {accion}: hay un dato que corregir" : $"No puedo {accion}: hay {errores} datos que corregir";
        }
    }
    public bool IncidenciasSonAvisos => Incidencias.Count > 0 && Incidencias.All(i => i.EsAviso);

    // ---------- comandos ----------

    public ICommand GuardarCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand ValidarCommand { get; }
    public ICommand DuplicarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand RectificarCommand { get; }
    public ICommand PdfCommand { get; }
    public ICommand BuscarClienteCommand { get; }
    public ICommand AsignarCuentaClienteCommand { get; }
    public ICommand AsignarCuentaRetencionCommand { get; }
    public ICommand AbrirFichaCommand { get; }
    public ICommand AnadirLineaCommand { get; }
    public ICommand QuitarLineaCommand { get; }
    /// <summary>Abre el buscador de subcuentas para la cuenta de la línea (lupa o F4).</summary>
    public ICommand BuscarCuentaLineaCommand { get; }
    /// <summary>Sube la línea un puesto (Alt+↑); el orden de las líneas tiene significado y se guarda.</summary>
    public ICommand SubirLineaCommand { get; }
    /// <summary>Baja la línea un puesto (Alt+↓).</summary>
    public ICommand BajarLineaCommand { get; }
    public ICommand VolverCommand { get; }
    public ICommand EnviarCorreoCommand { get; }
    public ICommand EnviarWhatsAppCommand { get; }
    public ICommand EnviarVeriFactuCommand { get; }
    public ICommand VolverABorradorCommand { get; }

    /// <summary>
    /// Se ha añadido una línea y el foco debe ir a ella: a la cantidad si viene de un concepto, o al nombre si es una
    /// línea sin concepto (el argumento). La vista lo atiende; así se sigue escribiendo sin tocar el ratón.
    /// </summary>
    public event Action<bool>? LineaAnadida;

    public string MotivoVeriFactu => "Envía a la AEAT la factura numerada; si la acepta, queda validada y se genera su asiento.";

    // ---------- carga ----------

    /// <summary>
    /// Borrador nuevo sin guardar; con <paramref name="buscarCliente"/>, abre el buscador de cliente en cuanto está listo; con
    /// <paramref name="idCliente"/>, ya con ese cliente (desde la ficha del tercero, terceros/pantallas 2026-12-01).
    /// </summary>
    public async Task NuevaAsync(bool buscarCliente = false, int? idCliente = null)
    {
        _p = null;
        await PrepararAsync();
        var r = await _s.Facturas.NuevoBorradorAsync(_s.Trabajo);
        if (!r.EsCorrecto) { FalloCarga(r.Errores); return; }
        await MostrarAsync(r.Valor);
        if (ErrorCarga is not null || !EditableCliente) return;
        if (idCliente is int c && await _s.Apoyo.ClienteAsync(c) is { } cliente) await PonerClienteAsync(cliente);
        else if (buscarCliente) await BuscarClienteAsync();
    }

    /// <summary>
    /// Programada nueva sin guardar; con <paramref name="desdeFactura"/>, con el contenido de esa factura («Programar…»); con
    /// <paramref name="idCliente"/>, ya con ese cliente.
    /// </summary>
    public async Task NuevaProgramadaAsync(int? desdeFactura = null, int? idCliente = null)
    {
        await PrepararAsync();
        var r = desdeFactura is int id ? await _s.Programadas.DesdeFacturaAsync(id, _s.Trabajo) : await _s.Programadas.NuevaAsync(_s.Trabajo);
        if (!r.EsCorrecto) { FalloCarga(r.Errores); return; }
        await MostrarProgramadaAsync(r.Valor);
        if (idCliente is int c && ErrorCarga is null && EditableCliente && await _s.Apoyo.ClienteAsync(c) is { } cliente) await PonerClienteAsync(cliente);
    }

    public async Task CargarProgramadaAsync(int idProgramada)
    {
        await PrepararAsync();
        var p = await _s.Programadas.ObtenerAsync(idProgramada);
        if (p is null) { ErrorCarga = "La programada ya no existe: otro operador la ha borrado. Cierra esta pestaña y actualiza el listado."; Cargando = false; return; }
        await MostrarProgramadaAsync(p);
    }

    private async Task MostrarProgramadaAsync(FacturaProgramada p)
    {
        _p = p.Clonar();
        CargarCamposProgramacion();
        await MostrarAsync(_p.Plantilla);
        await CargarRevisionAsync();
    }

    public async Task CargarAsync(int idFactura)
    {
        _p = null;
        await PrepararAsync();
        var f = await _s.Facturas.ObtenerAsync(idFactura);
        if (f is null) { ErrorCarga = "La factura ya no existe: otro operador la ha borrado. Cierra esta pestaña y actualiza el listado."; Cargando = false; return; }
        await MostrarAsync(f);
    }

    private async Task PrepararAsync()
    {
        try
        {
            _puedeEditar = await _s.Facturas.PuedeAsync(Acciones.FacturasEditar);
            _puedeValidar = await _s.Facturas.PuedeAsync(Acciones.FacturasValidar);
            _puedeRectificar = await _s.Facturas.PuedeAsync(Acciones.FacturasRectificar);
            _veriFactuActivo = await _s.Facturas.VeriFactuActivoAsync();
            _config = await _s.Configuracion.ObtenerAsync(_s.Trabajo.IdSociedadEjercicio);
            _tiposIva = await _s.Apoyo.TiposIvaAsync();
            _seriesPorCentro = await _s.Apoyo.SeriesPorCentroAsync(_s.Trabajo.IdSociedad);
            var centros = await _s.CentrosCoste.ListarAsync(_s.Trabajo.IdSociedad);
            _centros = [SinCentro, .. centros.Where(c => c.EstaActivo && c.EsImputable).Select(c => new OpcionCentroCoste(c.IdCentroCoste, $"{c.Codigo.Trim()} · {c.Nombre.Trim()}"))];
            _activos = await _s.Apoyo.ActivosAsync(_s.Trabajo);
            Rellenar(Series, await _s.Facturas.SeriesAsync(_s.Trabajo.IdSociedadEjercicio));
            _tiposFactura = await _s.Apoyo.TiposFacturaAsync();
            Rellenar(TiposFactura, _tiposFactura);
            Rellenar(FormasPago, await _s.FormasPago.ListarAsync());
        }
        catch (Exception ex)
        {
            ErrorCarga = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer los datos de facturación (series, tipos de IVA, formas de pago…).",
                "La base de datos no está disponible ahora o ha fallado algo inesperado al leerla.",
                "Cierra la factura y vuelve a abrirla; si se repite, avisa a quien te da soporte.");
        }
    }

    private static void Rellenar<T>(ObservableCollection<T> destino, IEnumerable<T> origen)
    {
        destino.Clear();
        foreach (var x in origen) destino.Add(x);
    }

    private void FalloCarga(IReadOnlyList<Error> errores)
    {
        ErrorCarga = string.Join(" ", errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")));
        Cargando = false;
    }

    /// <summary>
    /// La forma y el día de pago de la factura son aún los propuestos (los del ejercicio en una nueva, o los del cliente elegido) y no los ha
    /// tocado el operador si siguen siendo <see cref="_formaPropuesta"/> y <see cref="_diaPropuesto"/>; solo en facturas y programadas nuevas.
    /// </summary>
    private bool _pagoPropuesto;
    private byte? _formaPropuesta;
    private byte? _diaPropuesto;

    private async Task MostrarAsync(FacturaVenta f)
    {
        // Un borrador sin número no es de ningún ejercicio: se trabaja con él en el de trabajo y su serie (facturacion/factura-venta 2027-01-01 10:42).
        if (_p is null && !f.EsNueva) f = (await _s.Facturas.EnEjercicioDeTrabajoAsync(f, _s.Trabajo)).Factura;
        _pagoPropuesto = (_p?.EsNueva ?? f.EsNueva) && f.IdCliente is null;
        _formaPropuesta = f.FormaDePago;
        _diaPropuesto = f.DiaDePago;
        _f = f.Clonar();
        // Una rectificativa elige entre los tipos de rectificativa (R1 a R4, o R5 si rectifica una simplificada); las demás, entre los que no lo son.
        Rellenar(TiposFactura, _f.EsRectificativa
            ? ReglasFactura.TiposRectificativa(_f.TipoFactura == "R5" ? "F2" : "F1").Select(t => new TipoFacturaAeat(t.Codigo, t.Texto[(t.Codigo.Length + 3)..], true))
            : _tiposFactura.Where(t => !t.EsRectificativa));
        _p?.CambiarPlantilla(_f);
        _idClienteCongelado = f.IdCliente;
        _validadaModificable = _p is null && !f.EsBorrador && await _s.Facturas.SePuedeModificarAsync(f);
        _aceptacion = _p is null && !f.EsBorrador && !f.SinVeriFactu && f.NumeroFactura is not null ? await _s.Facturas.AceptacionVeriFactuAsync(f.IdFactura) : null;
        _cliente = f.IdCliente is int c ? await _s.Apoyo.ClienteAsync(c) : null;
        await CargarCuentasAsync();
        _fechaFactura = Texto.Fecha(f.FechaFactura);
        _fechaOperacion = Texto.Fecha(f.FechaOperacion);
        _periodoDesde = Texto.Fecha(f.FechaInicioValidez);
        _periodoHasta = Texto.Fecha(f.FechaFinValidez);
        _diaPago = f.DiaDePago?.ToString(CultureInfo.InvariantCulture) ?? "";
        _retencion = Texto.Porcentaje(f.TipoRetencion);
        _errores.Clear();
        Incidencias.Clear();
        ReconstruirLineas();
        _firmaGuardada = Firma();
        GuardadoFallido = false;
        ErrorCarga = null;
        _cargando = false;
        TodoCambiado();
    }

    private async Task CargarCuentasAsync()
    {
        (_cuentaCliente, _cuentaRetencion) = _f.IdCliente is int c ? await _s.Apoyo.CuentasClienteAsync(c, _s.Trabajo) : (null, null);
    }

    private void ReconstruirLineas()
    {
        Lineas.Clear();
        foreach (var l in _f.Lineas) Lineas.Add(new LineaFacturaVM(l, EditableLineas, _tiposIva, _centros, _activos, LineaCambiada));
    }

    private void LineaCambiada()
    {
        AvisarTotales();
        Cambio();
    }

    private void AvisarTotales() =>
        Avisar(nameof(TotalBase), nameof(TotalIva), nameof(TotalSuplidos), nameof(TotalBruto), nameof(TotalRetencion), nameof(TotalACobrar),
            nameof(Desglose), nameof(Asiento), nameof(TextoLineas), nameof(SinLineas), nameof(TextoRetencion),
            nameof(HaySuplidos), nameof(HayRetencion), nameof(HayVariosIva));

    private void TodoCambiado()
    {
        Avisar("");
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Un campo ha cambiado: se avisa a la pestaña (punto de cambios) y se refrescan totales y asiento.</summary>
    private void Cambio()
    {
        if (_cargando) return;
        GuardadoFallido = false;
        Avisar(nameof(TieneCambios), nameof(Ayuda), nameof(PuedeGuardar), nameof(Asiento), nameof(Subtitulo), nameof(VistaPreviaProxima));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- cliente ----------

    private async Task BuscarClienteAsync()
    {
        var elegido = await _modulo.Dialogos.ElegirClienteAsync();
        if (elegido is null) return;
        await PonerClienteAsync(elegido);
    }

    private async Task PonerClienteAsync(ClienteElegible elegido)
    {
        // En una validada, volver a elegir el mismo cliente recarga sus datos actuales al guardar (revision-incidencias 2026-12-04).
        if (!EsBorrador && _f.IdCliente == elegido.IdCliente) _f.RecargarDatosCliente = true;
        _cliente = elegido;
        _f.IdCliente = elegido.IdCliente;
        await CargarCuentasAsync();
        if (await _s.Facturas.PropuestaClienteAsync(elegido.IdCliente, _s.Trabajo.IdSociedad) is { } p)
        {
            if (p.TipoRetencion is decimal r && _f.TipoRetencion == 0m) { _f.TipoRetencion = r; _retencion = Texto.Porcentaje(r); }
            // La forma y el día del cliente (ficha › última factura) sustituyen a los propuestos (los del ejercicio o los del cliente anterior),
            // pero no a los que el operador ya ha cambiado a mano en esta factura (terceros/roles 2026-12-02 08:47).
            if (p.FormaDePago is byte fp && (_f.FormaDePago is null || (_pagoPropuesto && _f.FormaDePago == _formaPropuesta))) _f.FormaDePago = fp;
            if (p.DiaDePago is byte dp && (_f.DiaDePago is null || (_pagoPropuesto && _f.DiaDePago == _diaPropuesto)))
            { _f.DiaDePago = dp; _diaPago = dp.ToString(CultureInfo.InvariantCulture); }
        }
        _formaPropuesta = _f.FormaDePago;
        _diaPropuesto = _f.DiaDePago;
        QuitarError("Cliente");
        Avisar(nameof(HayCliente), nameof(NombreCliente), nameof(NifCliente), nameof(DomicilioCliente), nameof(TextoBuscarCliente), nameof(CuentaCliente),
            nameof(FaltaCuentaCliente), nameof(CuentaRetencion), nameof(FaltaCuentaRetencion), nameof(Retencion), nameof(DiaPago), nameof(FormaPago), nameof(TextoRetencion),
            nameof(CodigoCliente), nameof(CuentaClienteCorta));
        AvisarTotales();
        Cambio();
    }

    private async Task AsignarCuentaAsync(ClaseCuentaRol clase)
    {
        if (_cliente is null) return;
        var actual = clase == ClaseCuentaRol.Retencion ? _cuentaRetencion : _cuentaCliente;
        var propuesta = actual is { ExisteEnEjercicio: false } ? actual.Codigo : await _s.Facturas.ProponerCodigoCuentaAsync(clase, _s.Trabajo);
        var codigo = _modulo.Dialogos.PedirCuenta(clase, _cliente.Nombre, propuesta, _s.RazonSocial);
        if (codigo is null) return;
        var r = await _s.Facturas.AsignarCuentaClienteAsync(_cliente.IdCliente, clase, _s.Trabajo, codigo);
        if (!r.EsCorrecto)
        {
            MostrarErrores("No se ha asignado la cuenta", r.Errores);
            return;
        }
        await CargarCuentasAsync();
        _modulo.Avisar($"Cuenta {r.Valor.Codigo} asignada a {_cliente.Nombre} en {_s.Trabajo.IdSociedad}.");
        Incidencias.Clear();
        Avisar(nameof(CuentaCliente), nameof(CuentaClienteCorta), nameof(FaltaCuentaCliente), nameof(CuentaRetencion), nameof(FaltaCuentaRetencion), nameof(Asiento), nameof(HayIncidencias));
    }

    // ---------- líneas ----------

    private async Task AnadirLineaAsync()
    {
        var conceptos = await _s.Conceptos.ListarAsync(_s.Trabajo, soloActivos: true);
        // Null: se canceló. Con concepto, la línea copia sus datos; sin él («Línea sin concepto»), se escribe a mano.
        if (_modulo.Dialogos.ElegirConcepto(conceptos) is not { } eleccion) return;
        var c = eleccion.Concepto;
        var linea = new LineaFacturaVenta();
        if (c is not null)
        {
            linea.IdConcepto = c.IdConcepto;
            linea.Nombre = c.Nombre;
            linea.Descripcion = c.Descripcion ?? "";
            linea.PrecioUnitario = c.PrecioUnitario;
            linea.TipoIva = c.TipoIva ?? _tiposIva.FirstOrDefault();
            linea.CuentaContable = c.CuentaVenta;
            linea.IdDepartamento = c.IdDepartamento;
            linea.IdCentroCoste = c.IdCentroCoste;
        }
        else linea.TipoIva = _tiposIva.FirstOrDefault();
        linea.Recalcular();
        _f.AnadirLinea(linea);
        var nueva = new LineaFacturaVM(linea, EditableLineas, _tiposIva, _centros, _activos, LineaCambiada);
        Lineas.Add(nueva);
        QuitarError("Lineas");
        AvisarTotales();
        Cambio();
        // Sin cuenta (concepto sin cuenta de venta o línea sin concepto), se pide ya con el buscador de subcuentas.
        if (string.IsNullOrWhiteSpace(linea.CuentaContable)) await BuscarCuentaLineaAsync(nueva, conceptos);
        LineaAnadida?.Invoke(c is null);
    }

    /// <summary>
    /// Buscador común de subcuentas para la cuenta de una línea (facturacion/pantallas 2026-11-15 14:05). Si el concepto de
    /// la línea no tiene cuenta de venta, ofrece guardar la elegida como su cuenta por defecto; un «No» vale para ese
    /// concepto mientras el programa siga abierto.
    /// </summary>
    private async Task BuscarCuentaLineaAsync(LineaFacturaVM linea, IReadOnlyList<Concepto>? conceptos = null)
    {
        if (!EditableLineas) return;
        var suplido = linea.Datos.EsSuplido;
        if (_modulo.Dialogos.ElegirCuentaLinea(_s.Trabajo, linea.Cuenta.Length > 0 ? linea.Cuenta : null, suplido) is not { } elegida) return;
        linea.Cuenta = elegida.Codigo;
        // Solo una cuenta de ventas (grupo 7) se ofrece como cuenta por defecto del concepto.
        if (suplido || !elegida.Codigo.StartsWith('7') || linea.Datos.IdConcepto is not int id || _modulo.ConceptosSinOfrecerCuenta.Contains(id)) return;
        conceptos ??= await _s.Conceptos.ListarAsync(_s.Trabajo, soloActivos: false);
        if (conceptos.FirstOrDefault(x => x.IdConcepto == id) is not { CuentaVenta: null } concepto) return;
        var respuesta = _modulo.Dialogos.Preguntar("Cuenta de venta del concepto",
            $"El concepto «{concepto.Nombre}» no tiene cuenta de venta. ¿Guardar la {elegida.Codigo} ({elegida.Nombre}) como su cuenta por defecto?", null,
            new OpcionMensaje("Sí, guardarla", "Las próximas líneas de este concepto traerán esta cuenta", Principal: true),
            new OpcionMensaje("No", "Solo se usa en esta línea; no se vuelve a preguntar por este concepto hasta que cierres el programa", Cancelar: true));
        if (respuesta != 0) { _modulo.ConceptosSinOfrecerCuenta.Add(id); return; }
        var guardado = await _s.Conceptos.GuardarAsync(concepto, elegida.Codigo, _s.Trabajo);
        if (guardado.EsCorrecto) _modulo.Avisar($"Cuenta {elegida.Codigo} guardada en el concepto «{concepto.Nombre}».");
        else
            MostrarErrores("No he podido guardar la cuenta en el concepto", guardado.Errores, "La línea conserva la cuenta elegida.");
    }

    internal void MoverLinea(LineaFacturaVM l, int desplazamiento)
    {
        var i = Lineas.IndexOf(l);
        if (!_f.MoverLinea(l.Datos, desplazamiento)) return;
        Lineas.Move(i, i + desplazamiento);
        foreach (var x in Lineas) x.AvisarNumero();
        AvisarTotales();
        Cambio();
        CommandManager.InvalidateRequerySuggested();
    }

    private void QuitarLinea(LineaFacturaVM l)
    {
        _f.QuitarLinea(l.Datos);
        ReconstruirLineas();
        AvisarTotales();
        Cambio();
    }

    // ---------- acciones ----------

    public async Task<bool> GuardarAsync()
    {
        if (!_puedeEditar) return false;
        if (HasErrors)
        {
            MostrarIncidencias(_errores.Values.Select(m => new Incidencia("Campo", m)).ToList());
            GuardadoFallido = true;
            return false;
        }
        if (_p is not null)
        {
            var nueva = _p.EsNueva;
            var rp = await _s.Programadas.GuardarAsync(_p, _s.Actor);
            if (!rp.Guardada) { MostrarIncidencias(rp.Incidencias); GuardadoFallido = true; return false; }
            await MostrarProgramadaAsync(rp.Programada!);
            _modulo.Avisar($"Programada {rp.Programada!.Rotulo} {(nueva ? "creada" : "guardada")}" +
                           (rp.Programada.Activa ? rp.Programada.ProximaCalculada is { } pr ? $": próxima emisión el {Formatos.Fecha(pr)}." : "." : ", pausada: no genera facturas hasta que la reanudes."));
            _modulo.ProgramadaCambiada(rp.Programada.IdFacturaProgramada);
            return true;
        }
        if (!EsBorrador && _validadaModificable)
        {
            // Si el cambio afecta al asiento, antes se avisa de cómo se deshace su exportación (propietario 2026-11-08).
            var plan = await _s.Facturas.PlanGuardarValidadaAsync(_f);
            if (plan.Modo != ModoDeshacerVenta.NoExportada)
            {
                var opcion = _modulo.Dialogos.Preguntar("Deshacer la exportación contable",
                    $"Este cambio afecta al asiento de la factura. Antes de guardar se deshará su exportación: {plan.Explicacion}. Después se generará el asiento con los datos nuevos.", null,
                    new OpcionMensaje("Guardar", "Deshace la exportación, guarda y genera el asiento nuevo", Principal: true),
                    new OpcionMensaje("Cancelar", "No guarda nada", Cancelar: true));
                if (opcion != 0) { GuardadoFallido = true; return false; }
            }
            var antes = await _s.Facturas.ObtenerAsync(_f.IdFactura);
            var g = await _s.Facturas.GuardarValidadaAsync(_f, _s.Actor);
            if (!g.EsCorrecto) { MostrarErrores("No se ha guardado la factura", g.Errores); GuardadoFallido = true; return false; }
            var aviso = $"{g.Valor.Rotulo} guardada.";
            // El PDF archivado debe coincidir con la factura: se vuelve a crear si cambió algo de lo que sale en él.
            if ((antes is null || AsientoVenta.HuellaDocumento(antes) != AsientoVenta.HuellaDocumento(g.Valor)) && await _s.Facturas.TienePdfArchivadoAsync(g.Valor.IdFactura))
            {
                var pdf = await _s.Pdf.ObtenerAsync(g.Valor.IdFactura, _s.Actor, regenerar: true);
                aviso += pdf.EsCorrecto ? " PDF actualizado." : " No se ha podido actualizar el PDF: regenéralo desde el listado.";
            }
            aviso = await ConAsientosBancoAsync(aviso, g.Valor.IdFactura);
            await RecargarAsync(g.Valor.IdFactura);
            _modulo.Avisar(aviso);
            _modulo.FacturaCambiada(g.Valor.IdFactura);
            return true;
        }
        if (!EsBorrador)
        {
            var notas = await _s.Facturas.GuardarNotasAsync(_f.IdFactura, _f.NotasInternas, _f.DescripcionAbreviada, _f.Version, _s.Actor);
            if (!notas.EsCorrecto) { MostrarErrores("No se han guardado las notas", notas.Errores); GuardadoFallido = true; return false; }
            var avisoNotas = await ConAsientosBancoAsync("Notas guardadas.", _f.IdFactura);
            await RecargarAsync(_f.IdFactura);
            _modulo.Avisar(avisoNotas);
            _modulo.FacturaCambiada(_f.IdFactura);
            return true;
        }
        var r = await _s.Facturas.GuardarBorradorAsync(_f, _s.Actor);
        if (!r.EsCorrecto) { MostrarErrores("No se ha guardado el borrador", r.Errores); GuardadoFallido = true; return false; }
        await MostrarAsync(r.Valor);
        _modulo.Avisar($"{r.Valor.Rotulo} guardado. Sigue sin número.");
        _modulo.FacturaCambiada(r.Valor.IdFactura);
        return true;
    }

    /// <summary>
    /// La descripción abreviada de la factura sale en los asientos de banco de los movimientos N43 enlazados: se vuelven a generar sus
    /// textos (norma43/conciliacion/actualizar-textos). Si no cambia nada, no se graba nada; si alguno no se puede, se dice.
    /// </summary>
    private async Task<string> ConAsientosBancoAsync(string aviso, int idFactura)
    {
        if (_s.AsientosBanco is not { } banco) return aviso;
        try
        {
            return (await banco.FacturaVentaCambiadaAsync(idFactura, _s.Actor)).Aviso is { } extra ? $"{aviso} {extra}" : aviso;
        }
        catch (Exception ex)
        {
            return $"{aviso} " + ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido actualizar los asientos de banco enlazados.",
                "La factura sí está guardada; lo que falla es rehacer el texto de sus asientos de banco.",
                "Hazlo desde Líneas N43 con «Actualizar textos del asiento».");
        }
    }

    public void Descartar()
    {
        if (_p is not null)
        {
            if (_p.EsNueva) _ = NuevaProgramadaAsync();
            else _ = CargarProgramadaAsync(_p.IdFacturaProgramada);
            return;
        }
        if (_f.EsNueva) { _ = NuevaAsync(); return; }
        _ = RecargarAsync(_f.IdFactura);
    }

    private async Task RecargarAsync(int id)
    {
        if (await _s.Facturas.ObtenerAsync(id) is { } f) await MostrarAsync(f);
    }

    private async Task ValidarAsync()
    {
        if (TieneCambios && !await GuardarAsync()) return;
        // Primero se comprueba todo, para mostrar todos los problemas a la vez sin numerar nada.
        var previas = await _s.Facturas.ComprobarAsync(_f, _s.Trabajo);
        if (previas.Any(i => !i.EsAviso)) { MostrarIncidencias(previas); return; }
        var serie = Serie?.Prefijo.Trim() ?? "";
        var fecha = _f.FechaFactura is { } d ? Formatos.Fecha(d) : Formatos.Fecha(DateTime.Today);
        var avisos = previas.Where(i => i.EsAviso).Select(i => i.Mensaje).ToList();
        var mensaje = $"Se asignará el siguiente número de la serie {serie} con fecha {fecha}, se copiarán los datos del cliente y se generará el asiento. El número ya no cambia.";
        var opcion = _modulo.Dialogos.Preguntar("Validar la factura", mensaje, avisos.Count > 0 ? avisos : null,
            new OpcionMensaje("Cancelar", "Vuelve al borrador sin validar", Cancelar: true),
            new OpcionMensaje(avisos.Count > 0 ? "Validar con total cero" : "Validar", "Numera la factura y genera el asiento", Principal: true));
        if (opcion != 1) return;
        ResultadoValidacion r;
        // Aviso de espera sin contador (usabilidad/splash-screen, fase 2): la respuesta de la AEAT no congela la ventana.
        using (var proceso = ProConta.UI.Base.Espera.VigilanteEsperas.Proceso("Validando la factura", anotacion: "Validar la factura"))
        {
            proceso.Paso(await _s.Facturas.VeriFactuActivoAsync() ? "Esperando respuesta de la AEAT" : "Numerando y contabilizando");
            r = await _s.Facturas.ValidarAsync(_f.IdFactura, _f.Version, _s.Actor, aceptarAvisos: true, trabajo: _s.Trabajo);
        }
        if (!r.Validada) { MostrarIncidencias(r.Incidencias); return; }
        await MostrarResultadoAsync(r);
    }

    /// <summary>Reintenta el envío a la AEAT de la factura numerada y pendiente (rechazo corregido, comunicación dudosa, turno ocupado…).</summary>
    private async Task EnviarVeriFactuAsync()
    {
        _enviandoVeriFactu = true;
        try
        {
            ResultadoValidacion r;
            using (var proceso = ProConta.UI.Base.Espera.VigilanteEsperas.Proceso($"Enviando {_f.NumeroFactura} a VeriFactu", anotacion: "Enviar a VeriFactu"))
            {
                proceso.Paso("Esperando respuesta de la AEAT");
                r = await _s.Facturas.EnviarAVeriFactuAsync(_f.IdFactura, _s.Actor);
            }
            if (!r.Validada) { MostrarIncidencias(r.Incidencias); return; }
            await MostrarResultadoAsync(r);
        }
        finally { _enviandoVeriFactu = false; }
    }

    /// <summary>Pregunta a la AEAT y, si no tiene la factura, la devuelve a borrador con su número y su fecha.</summary>
    private async Task VolverABorradorAsync()
    {
        if (TieneCambios && !await GuardarAsync()) return;
        if (_modulo.Dialogos.Preguntar($"Volver a borrador {_f.NumeroFactura}",
                "Antes de abrirla para corregirla pregunto a la AEAT si ya tiene esta factura. Si la tiene aceptada, queda validada y no vuelve a borrador; si no contesta, sigue pendiente. Si vuelve, conserva su número y su fecha.",
                null,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true),
                new OpcionMensaje("Consultar y volver a borrador", "Consulta a la AEAT y, si no la tiene, la deja en borrador", Principal: true)) != 1) return;
        _enviandoVeriFactu = true;
        try
        {
            var r = await _s.Facturas.VolverABorradorAsync(_f.IdFactura, _s.Actor);
            if (!r.EsCorrecto) { MostrarErrores("No ha vuelto a borrador", r.Errores); return; }
            await MostrarAsync(r.Valor.Factura);
            _modulo.FacturaCambiada(_f.IdFactura);
            if (r.Valor.Desenlace == DesenlaceVolverABorrador.Borrador) _modulo.Avisar(r.Valor.Mensaje);
            else
                _modulo.Dialogos.Preguntar(r.Valor.Desenlace == DesenlaceVolverABorrador.Validada ? $"Factura {_f.NumeroFactura} validada" : $"Factura {_f.NumeroFactura} sigue pendiente",
                    r.Valor.Mensaje, null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        }
        finally { _enviandoVeriFactu = false; CommandManager.InvalidateRequerySuggested(); }
    }

    private async Task MostrarResultadoAsync(ResultadoValidacion r)
    {
        await MostrarAsync(r.Factura!);
        _modulo.FacturaCambiada(r.Factura!.IdFactura);
        if (r.PendienteAeat)
            _modulo.Dialogos.Preguntar($"Factura {r.Factura!.NumeroFactura} pendiente de la AEAT", r.MotivoPendiente!, null,
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        else if (r.Contabilizada) _modulo.Avisar($"Factura {r.Factura!.NumeroFactura} {(r.VeriFactu is { Aceptado: true } ? "aceptada por la AEAT, validada" : "validada")} y contabilizada.");
        else
            MostrarErrores($"Factura {r.Factura!.NumeroFactura} validada sin asiento", r.ErrorContabilizacion ?? [],
                "La factura ya tiene su número y no cambia. El asiento no se ha podido generar; corrige lo que se indica y contabilízala desde Facturas.");
    }

    private async Task PdfAsync()
    {
        if (TieneCambios && EsBorrador && !await GuardarAsync()) return;
        var r = await _s.Pdf.ObtenerAsync(_f.IdFactura, _s.Actor);
        if (!r.EsCorrecto) { MostrarErrores("No se ha podido crear el PDF", r.Errores); return; }
        if (r.Valor.Generado && !r.Valor.EsProforma) await RecargarAsync(_f.IdFactura);
        _modulo.Dialogos.AbrirArchivo(r.Valor.Ruta);
    }

    /// <summary>Abre el compositor de correo con el PDF de la factura, la plantilla y los destinatarios del cliente.</summary>
    private async Task EnviarCorreoAsync()
    {
        try
        {
            await _modulo.EnviarPorCorreoAsync([(_f.IdFactura, _f.Rotulo)], $"Envío de {_f.Rotulo}");
            await RecargarAsync(_f.IdFactura);
        }
        catch (Exception ex)
        {
            MostrarErrores("No se ha podido enviar", [ModuloFacturacion.ErrorEnvioCorreo(ex, "Ha fallado el envío por correo.")]);
        }
    }

    /// <summary>Manda el PDF de la factura por WhatsApp al cliente (integraciones/whatsapp E4).</summary>
    private async Task EnviarWhatsAppAsync()
    {
        try
        {
            if (await _modulo.EnviarPorWhatsAppAsync(_f.IdFactura, _modulo.Servicios.Actor)) await RecargarAsync(_f.IdFactura);
        }
        catch (Exception ex)
        {
            MostrarErrores("No se ha podido enviar por WhatsApp", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "WhatsApp.EnvioFallido", "Ha fallado el envío por WhatsApp.",
                "No he podido leer la factura o su PDF.", "Vuelve a pulsar «Enviar por WhatsApp…»; si sigue, copia este mensaje para consultarlo.")]);
        }
    }

    private async Task DuplicarAsync()
    {
        if (TieneCambios && EsBorrador && !await GuardarAsync()) return;
        if (_p is not null)
        {
            var d = await _s.Programadas.DuplicarAsync(_p.IdFacturaProgramada, _s.Actor);
            if (!d.Guardada) { MostrarErrores("No se ha duplicado", d.Incidencias.Select(i => new Error(i.Codigo, i.Mensaje, _p.Rotulo, null, i.Accion ?? "Corrige la programada original y vuelve a duplicarla.")).ToList()); return; }
            _modulo.ProgramadaCambiada(d.Programada!.IdFacturaProgramada);
            _modulo.AbrirProgramada(d.Programada.IdFacturaProgramada);
            _modulo.Avisar($"Creada {d.Programada.Rotulo} a partir de {_p.Rotulo}, pausada y sin facturas generadas: revísala y reanúdala.");
            return;
        }
        var r = await _s.Facturas.DuplicarAsync(_f.IdFactura, _s.Trabajo, _s.Actor);
        if (!r.EsCorrecto) { MostrarErrores("No se ha duplicado", r.Errores); return; }
        _modulo.FacturaCambiada(r.Valor.IdFactura);
        _modulo.AbrirFactura(r.Valor.IdFactura);
        _modulo.Avisar($"Creado {r.Valor.Rotulo} a partir de {_f.Rotulo}, sin número ni fecha.");
    }

    private async Task EliminarAsync()
    {
        if (_p is not null)
        {
            if (_p.EsNueva) { _cargando = true; _modulo.CerrarEditor(this); return; }
            if (_modulo.Dialogos.Preguntar($"Eliminar {_p.Rotulo}", "Se borra la programada y sus líneas. Solo se puede si aún no ha generado ninguna factura; si ya tiene, páusala.", null,
                    new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true),
                    new OpcionMensaje("Eliminar", "Borra la programada", Peligro: true)) != 1) return;
            var e = await _s.Programadas.EliminarAsync(_p.IdFacturaProgramada, _p.Version);
            if (!e.EsCorrecto) { MostrarErrores("No se ha eliminado", e.Errores); return; }
            _modulo.Avisar($"{_p.Rotulo} eliminada.");
            _modulo.ProgramadaCambiada();
            _cargando = true;
            _modulo.CerrarEditor(this);
            return;
        }
        if (_f.EsNueva) { _modulo.CerrarEditor(this); return; }
        var mensaje = EsRectificativa
            ? $"Se borra este borrador y la factura {_f.NumeroFacturaRectificada} vuelve a «Validada», todo a la vez."
            : "Se borra el borrador y sus líneas. No consume número." +
              (_f.IdFacturaProgramada is int idp ? $" La programada {FacturaProgramada.RotuloDe(idp)} vuelve a tenerla pendiente si es la última que ha generado." : "");
        var opcion = _modulo.Dialogos.Preguntar(TextoEliminar, mensaje, null,
            new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true),
            new OpcionMensaje("Eliminar", "Borra el borrador", Peligro: true));
        if (opcion != 1) return;
        var r = await _s.Facturas.EliminarBorradorAsync(_f.IdFactura, _f.Version, _s.Actor);
        if (!r.EsCorrecto) { MostrarErrores("No se ha eliminado", r.Errores); return; }
        _modulo.Avisar($"{_f.Rotulo} eliminado." + (r.Valor.Programada is { } gp ? " " + gp.Texto : ""));
        _modulo.FacturaCambiada();
        if (r.Valor.Programada is not null) _modulo.ProgramadaCambiada();
        _cargando = true; // sin cambios pendientes al cerrar
        _modulo.CerrarEditor(this);
    }

    private async Task RectificarAsync()
    {
        if (TieneCambios && !await GuardarAsync()) return;
        var tipos = ReglasFactura.TiposRectificativa(_f.TipoFactura);
        var eleccion = _modulo.Dialogos.PedirMotivoRectificacion(_f.NumeroFactura ?? _f.Rotulo,
            $"Se crea un borrador rectificativo en la serie de rectificativas con las mismas líneas y las cantidades en negativo. Mientras sea borrador, {_f.NumeroFactura} queda en «Rectificación pendiente»; al validarlo pasa a «Rectificada». Si eliminas el borrador, vuelve a «Validada».", tipos);
        if (eleccion is not { } e) return;
        var r = await _s.Facturas.CrearRectificativaAsync(_f.IdFactura, e.Motivo, _s.Trabajo, _s.Actor, e.Tipo);
        if (!r.EsCorrecto) { MostrarErrores("No se ha creado la rectificativa", r.Errores); return; }
        await RecargarAsync(_f.IdFactura);
        _modulo.FacturaCambiada(r.Valor.IdFactura);
        _modulo.AbrirFactura(r.Valor.IdFactura);
    }

    // ---------- errores ----------

    /// <summary>Errores que bloquean, con el aviso común: mensaje, registro, causa, qué hacer y detalle técnico de cada uno.</summary>
    private void MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null) =>
        _modulo.Dialogos.MostrarErrores(titulo, errores, explicacion);

    /// <summary>Pinta las incidencias en sus campos y en el resumen, con la acción que las corrige si la hay.</summary>
    private void MostrarIncidencias(IReadOnlyList<Incidencia> incidencias)
    {
        foreach (var p in _errores.Keys.ToList()) QuitarError(p);
        foreach (var l in Lineas) l.LimpiarErrores();
        Incidencias.Clear();
        foreach (var i in incidencias)
        {
            if (i.Campo is { } campo) MarcarCampo(campo, i.Mensaje);
            var (texto, accion) = i.Accion switch
            {
                "AsignarCuentaCliente" => ("Asignar cuenta…", AsignarCuentaClienteCommand),
                "AsignarCuentaRetencion" => ("Asignar cuenta…", AsignarCuentaRetencionCommand),
                "AbrirFichaCliente" => ("Abrir ficha", AbrirFichaCommand),
                _ => ((string?)null, (ICommand?)null)
            };
            Incidencias.Add(new IncidenciaVM(i.Mensaje, i.EsAviso, texto, accion));
        }
        Avisar(nameof(HayIncidencias), nameof(TituloIncidencias), nameof(IncidenciasSonAvisos));
    }

    private void MarcarCampo(string campo, string mensaje)
    {
        if (campo.StartsWith("Linea", StringComparison.Ordinal) && campo != "Lineas")
        {
            var partes = campo[5..].Split('.', 2);
            if (int.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && Lineas.FirstOrDefault(l => l.Numero == n) is { } linea)
                linea.PonerError(partes.Length > 1 ? LineaFacturaVM.Propiedad(partes[1]) ?? nameof(LineaFacturaVM.Nombre) : nameof(LineaFacturaVM.Nombre), mensaje);
            return;
        }
        var propiedad = campo switch
        {
            "FechaFinValidez" => nameof(PeriodoHasta),
            "FechaInicioValidez" => nameof(PeriodoDesde),
            "TipoRetencion" => nameof(Retencion),
            "IdSerie" => nameof(Serie),
            "MotivoRectificacion" => nameof(Motivo),
            "FechaInicio" => nameof(FechaInicioProgramacion),
            "FechaFin" => nameof(FechaFinProgramacion),
            "NumeroRepeticiones" => nameof(Repeticiones),
            _ => campo
        };
        PonerError(propiedad, mensaje);
    }

    public bool HasErrors => _errores.Count > 0;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public IEnumerable GetErrors(string? propertyName) =>
        propertyName is not null && _errores.TryGetValue(propertyName, out var e) ? new[] { e } : Array.Empty<string>();

    /// <summary>Error del campo (para los que no son de texto: cliente, líneas).</summary>
    public string? ErrorCliente => _errores.GetValueOrDefault("Cliente");
    public string? ErrorLineas => _errores.GetValueOrDefault("Lineas");

    private void PonerError(string propiedad, string mensaje)
    {
        _errores[propiedad] = mensaje;
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propiedad));
        Avisar(nameof(ErrorCliente), nameof(ErrorLineas));
    }

    private void QuitarError(string propiedad)
    {
        if (!_errores.Remove(propiedad)) return;
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(propiedad));
        Avisar(nameof(ErrorCliente), nameof(ErrorLineas));
    }

    // ---------- cambios ----------

    /// <summary>Huella de lo editable, para saber si hay cambios sin guardar.</summary>
    private string Firma()
    {
        var f = _f;
        var b = new StringBuilder();
        b.Append(CultureInfo.InvariantCulture, $"{f.IdSerie}|{f.IdCliente}|{f.RecargarDatosCliente}|{f.TipoFactura}|{f.FechaFactura:d}|{f.FechaOperacion:d}|{f.FechaInicioValidez:d}|{f.FechaFinValidez:d}|");
        b.Append(CultureInfo.InvariantCulture, $"{f.FormaDePago}|{f.DiaDePago}|{f.TipoRetencion}|{f.Descripcion}|{f.DescripcionAbreviada}|{f.NotasInternas}|{f.MotivoRectificacion}");
        if (_p is { } p)
            b.Append(CultureInfo.InvariantCulture, $"|P{p.IdFacturaProgramada}|{p.Periodicidad.Codigo}|{p.FechaInicio:d}|{p.DiaEmision}|{p.FechaFin:d}|{p.NumeroRepeticiones}|{p.AlGenerar}|{p.EnviarPorEmail}|{p.Activa}|{p.IndiceRevision}|{p.FechaProximaRevision:d}|{p.AvisoRevision}");
        foreach (var l in f.Lineas)
            b.Append(CultureInfo.InvariantCulture,
                $"#{l.IdConcepto}|{l.Nombre}|{l.Descripcion}|{l.Cantidad}|{l.PrecioUnitario}|{l.DescuentoPorcentaje}|{l.DescuentoImporte}|{l.TipoIva}|{l.EsSuplido}|{l.CuentaContable}|{l.ImporteTotal}|{l.Fecha:d}|{l.IdCentroCoste}|{l.IdActivo}|{l.RevisaIndice}");
        return b.ToString();
    }
}
