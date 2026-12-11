using System.IO;
using System.Windows.Input;
using ProConta.Norma43.FacturasPendientes;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Lo que necesita Facturas pendientes desde el banco además de los servicios de compras: su servicio (norma43) y cómo abrir lo de otras pantallas
/// (Líneas N43 con unas líneas, su «Buscar por importe…», el asiento de la línea y el Mayor de una subcuenta). Lo monta la ventana principal.
/// </summary>
public sealed record AccesosPendientesBanco(
    ServicioFacturasPendientesBanco Servicio,
    Func<IReadOnlyList<int>, Task>? VerLineas = null,
    Func<IReadOnlyList<int>, Task>? BuscarPorImporte = null,
    Func<int, Task>? VerAsiento = null,
    Action<string>? AbrirMayor = null);

/// <summary>Una pista del detalle, con sus puntos con signo.</summary>
public sealed record PistaPendienteVM(PistaFacturaBanco Pista)
{
    public string Puntos => Pista.Puntos switch { > 0 => "+" + Pista.Puntos, < 0 => "−" + (-Pista.Puntos), _ => "·" };
    public string Texto => Pista.Texto;
    public bool Suma => Pista.Puntos > 0;
    public bool Resta => Pista.Puntos < 0;
}

/// <summary>Una vista del carril izquierdo: nombre, número de líneas e importe.</summary>
public sealed class VistaPendientesBancoVM(string clave, string nombre, string ayuda, Func<FacturaPendienteBanco, bool> incluye) : ModeloVista
{
    private string _recuento = "";
    private string _importe = "";

    public string Clave { get; } = clave;
    public string Nombre { get; } = nombre;
    public string Ayuda { get; } = ayuda;
    internal Func<FacturaPendienteBanco, bool> Incluye { get; } = incluye;
    public string Recuento { get => _recuento; set => Fijar(ref _recuento, value); }
    public string Importe { get => _importe; set => Fijar(ref _importe, value); }
}

/// <summary>Un cargo de la lista, con su casilla de selección (clic normal de Windows).</summary>
public sealed class FilaPendienteBancoVM(FacturaPendienteBanco datos, bool recurrente, Action alMarcar) : ModeloVista, ProConta.UI.Base.Tablas.IFilaMarcable
{
    private bool _marcado;

    public FacturaPendienteBanco Datos { get; } = datos;
    public bool Recurrente { get; } = recurrente;
    public int IdLinea => Datos.Linea.Id;
    public string Fecha => Formatos.Fecha(Datos.Movimiento.Fecha);
    public DateTime FechaOrden => Datos.Movimiento.Fecha;
    public string Banco => Datos.Linea.NombreBanco;
    public string Tipo => Datos.Lectura.Tipo;
    public string Emisor => Datos.Lectura.Emisor;
    public string Tercero => Datos.Tercero?.Tercero.Nombre ?? "";
    public string Importe => Formatos.Importe(Datos.Movimiento.Importe);
    public decimal ImporteOrden => Datos.Movimiento.Importe;
    public SituacionFacturaBanco Situacion => Datos.Situacion;
    public string SituacionTexto => ClasificacionFacturaBanco.Texto(Datos.Situacion) + (Recurrente ? " · recurrente" : "");
    public int Confianza => Datos.Clasificacion.Confianza;
    public string Pista => Datos.Clasificacion.Principal?.Texto ?? "";
    public string EstaEn => Datos.SituacionContable switch
    {
        SituacionContableBanco.EnProveedor => $"{Datos.Pago!.Subcuenta} sin casar",
        SituacionContableBanco.En555 => Datos.Linea.Destinos.FirstOrDefault()?.Cuenta ?? "555",
        _ => "Sin contabilizar",
    };

    public string AyudaFila => $"{Emisor} · {Importe} el {Fecha}: {SituacionTexto} ({Confianza} de 100). " +
        (Recurrente ? "El proveedor sale también en Facturas recurrentes pendientes: no lo persigas dos veces. " : "") +
        "Clic derecho: acciones sobre lo seleccionado.";

    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) alMarcar(); } }
}

/// <summary>
/// Compras › Facturas pendientes desde el banco (compras/facturas-pendientes-desde-banco 2026-12-04 20:30): cargos N43 sin contabilizar, aparcados
/// en la 555 o pagados a un proveedor sin casar con ninguna de sus facturas (2026-12-11) que probablemente esperan una factura de compra que no está registrada, clasificados por puntos con sus pistas. Solo para revisar y
/// reclamar: no genera asientos. Guarda las reglas y marcas de «No necesita factura…» y enlaza la factura encontrada como «Buscar por importe».
/// </summary>
public sealed class PendientesBancoVM : ModeloVista, IPestanaTrabajo
{
    public const string TodosBancos = "Todos los bancos";
    public const string TodosTipos = "Todos los tipos";
    public const string TodaSituacion = "Todas las situaciones";
    public const string SinContabilizar = "Sin contabilizar";
    public const string EnLa555 = "En la 555";
    public const string EnProveedor = "En un proveedor sin casar";

    private readonly ModuloCompras _modulo;
    private readonly AccesosPendientesBanco _accesos;
    private object? _vista;
    private IReadOnlyList<FacturaPendienteBanco> _datos = [];
    private IReadOnlySet<int> _recurrentes = new HashSet<int>();
    private IReadOnlyList<FilaPendienteBancoVM> _filas = [];
    private FilaPendienteBancoVM? _seleccionada;
    private VistaPendientesBancoVM _vistaActiva;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private bool _ocupado;
    private bool _marcando;
    private string _texto = "";
    private string _banco = TodosBancos;
    private string _tipo = TodosTipos;
    private string _contable = TodaSituacion;
    private string _ejercicio = "";
    private DateTime? _desde;
    private DateTime? _hasta;
    private IReadOnlyList<string> _bancos = [TodosBancos];
    private IReadOnlyList<string> _tipos = [TodosTipos];

    internal PendientesBancoVM(ModuloCompras modulo, AccesosPendientesBanco accesos)
    {
        _modulo = modulo;
        _accesos = accesos;
        Vistas =
        [
            new("reclamar", "Pendientes de reclamar", "Falta factura y probables: lo que conviene pedir al proveedor",
                d => d.Situacion is SituacionFacturaBanco.FaltaFactura or SituacionFacturaBanco.Probable),
            new("falta", "Falta factura", $"Confianza de {ClasificadorFacturasBanco.UmbralFalta} o más: casi seguro que espera una factura", d => d.Situacion == SituacionFacturaBanco.FaltaFactura),
            new("probable", "Probable", $"Confianza de {ClasificadorFacturasBanco.UmbralProbable} a {ClasificadorFacturasBanco.UmbralFalta - 1}: revisa las pistas", d => d.Situacion == SituacionFacturaBanco.Probable),
            new("encontrada", "Factura encontrada sin enlazar",
                "Hay una factura de compra del mismo importe sin enlazar (enlázala desde el menú contextual) o, en un pago a un proveedor, facturas suyas sin pagar que lo cubren (ponle el número en su Mayor)",
                d => d.Situacion == SituacionFacturaBanco.FacturaEncontrada),
            new("no", "No necesita factura", "Impuestos, Seguridad Social, nóminas, comisiones, traspasos y lo que marcaste: no esperan factura",
                d => d.Situacion == SituacionFacturaBanco.NoNecesita),
            new("todas", "Todas", "Todos los cargos sin contabilizar, en la 555 o pagados a un proveedor sin casar con una factura", _ => true),
        ];
        _vistaActiva = Vistas[0];
        var trabajo = _modulo.Servicios.Trabajo.Ejercicio;
        Ejercicios = [EtiquetaEjercicio(trabajo), EtiquetaEjercicio(trabajo - 1), $"{trabajo - 1} y {trabajo}"];
        _ejercicio = Ejercicios[0];
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !_ocupado);
        ReglasCommand = new ComandoDelegado(() => _ = ReglasAsync(), () => !_ocupado);
        CopiarDatosCommand = new ComandoDelegado(p => CopiarDatos(p), p => Elegidas(p).Count > 0);
        EnlazarCommand = new ComandoDelegado(p => _ = EnlazarAsync(p), p => !_ocupado && Unica(p)?.Datos.Encontrada is not null);
        BuscarPorImporteCommand = new ComandoDelegado(p => _ = Llamar(_accesos.BuscarPorImporte, Elegidas(p).Select(f => f.IdLinea).ToList()),
            p => _accesos.BuscarPorImporte is not null && Elegidas(p).Count > 0);
        AbrirFichaCommand = new ComandoDelegado(p => { if (Unica(p)?.Datos.Tercero is { } t) _modulo.AbrirFichaTercero(t.Tercero.IdTercero); }, p => Unica(p)?.Datos.Tercero is not null);
        AbrirPdfCommand = new ComandoDelegado(p => _ = AbrirPdfAsync(p), p => Unica(p)?.Datos.Ultima is not null);
        AltaProveedorCommand = new ComandoDelegado(p => _ = AltaProveedorAsync(p), p => !_ocupado && _modulo.Servicios.AltaProveedor is not null && Unica(p) is { Datos.Tercero: null });
        VerLineaCommand = new ComandoDelegado(p => _ = Llamar(_accesos.VerLineas, Elegidas(p).Select(f => f.IdLinea).ToList()), p => _accesos.VerLineas is not null && Elegidas(p).Count > 0);
        VerAsientoCommand = new ComandoDelegado(p => { if (Unica(p)?.Datos.Linea.IdAsiento is int id && _accesos.VerAsiento is { } ver) _ = ver(id); },
            p => _accesos.VerAsiento is not null && Unica(p)?.Datos.SituacionContable is SituacionContableBanco.En555 or SituacionContableBanco.EnProveedor);
        AbrirMayorCommand = new ComandoDelegado(p => { if (Unica(p)?.Datos.Pago is { } pago) _accesos.AbrirMayor?.Invoke(pago.Subcuenta); },
            p => _accesos.AbrirMayor is not null && Unica(p)?.Datos.Pago is not null);
        NoNecesitaCommand = new ComandoDelegado(p => _ = NoNecesitaAsync(p), p => !_ocupado && Elegidas(p).Any(f => f.Situacion != SituacionFacturaBanco.NoNecesita || f.Datos.Marca is null && f.Datos.Regla is null));
        VolverAEsperarCommand = new ComandoDelegado(p => _ = VolverAEsperarAsync(p), p => !_ocupado && Elegidas(p).Any(f => f.Datos.Marca is { NecesitaFactura: false } || f.Datos.Regla is not null && f.Datos.Marca is null));
        CopiarSeleccionadaCommand = new ComandoDelegado(() => CopiarDatos(_seleccionada), () => _seleccionada is not null);
    }

    // ---------- pestaña ----------
    public string Titulo => "Pendientes desde el banco";
    public string Ayuda => $"Cargos del banco que probablemente esperan una factura de compra de {_modulo.Servicios.RazonSocial}";
    public string Icono => "scan";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaPendientesBanco { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.Cerrada(this);

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand ReglasCommand { get; }
    public ICommand CopiarDatosCommand { get; }
    public ICommand EnlazarCommand { get; }
    public ICommand BuscarPorImporteCommand { get; }
    public ICommand AbrirFichaCommand { get; }
    public ICommand AbrirPdfCommand { get; }
    public ICommand AltaProveedorCommand { get; }
    public ICommand VerLineaCommand { get; }
    public ICommand VerAsientoCommand { get; }
    public ICommand AbrirMayorCommand { get; }
    public ICommand NoNecesitaCommand { get; }
    public ICommand VolverAEsperarCommand { get; }
    public ICommand CopiarSeleccionadaCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => $"{_modulo.Servicios.RazonSocial} · cargos de {_modulo.Servicios.Trabajo.Ejercicio - 1} y {_modulo.Servicios.Trabajo.Ejercicio} sin contabilizar, en la 555 o pagados a un proveedor sin casar";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    // ---------- vistas y filtros ----------
    public IReadOnlyList<VistaPendientesBancoVM> Vistas { get; }
    public VistaPendientesBancoVM VistaActiva { get => _vistaActiva; set { if (value is not null && Fijar(ref _vistaActiva, value)) Filtrar(); } }
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public IReadOnlyList<string> Bancos { get => _bancos; private set { _bancos = value; Avisar(nameof(Bancos)); } }
    public string Banco { get => _banco; set { if (Fijar(ref _banco, value ?? TodosBancos)) Filtrar(); } }
    public IReadOnlyList<string> Tipos { get => _tipos; private set { _tipos = value; Avisar(nameof(Tipos)); } }
    public string Tipo { get => _tipo; set { if (Fijar(ref _tipo, value ?? TodosTipos)) Filtrar(); } }
    public IReadOnlyList<string> Contables { get; } = [TodaSituacion, SinContabilizar, EnLa555, EnProveedor];

    /// <summary>
    /// Ejercicio de los cargos que se ven (2026-12-11): el de trabajo (por defecto), el anterior o los dos. Solo filtra lo que se enseña: la lista
    /// se calcula siempre con los dos años, para que un pago de enero pueda casar con una factura de diciembre.
    /// </summary>
    public IReadOnlyList<string> Ejercicios { get; }
    public string Ejercicio { get => _ejercicio; set { if (Fijar(ref _ejercicio, value ?? Ejercicios[0])) Filtrar(); } }

    private static string EtiquetaEjercicio(int anio) => anio.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string Contable { get => _contable; set { if (Fijar(ref _contable, value ?? TodaSituacion)) Filtrar(); } }
    public DateTime? Desde { get => _desde; set { if (Fijar(ref _desde, value)) { _desdeTexto = value is { } d ? Formatos.Fecha(d) : ""; Avisar(nameof(DesdeTexto), nameof(ErrorFechas)); Filtrar(); } } }
    public DateTime? Hasta { get => _hasta; set { if (Fijar(ref _hasta, value)) { _hastaTexto = value is { } h ? Formatos.Fecha(h) : ""; Avisar(nameof(HastaTexto), nameof(ErrorFechas)); Filtrar(); } } }

    /// <summary>Fecha «desde» escrita (dd/mm/aaaa); vacía, sin límite. Una fecha mal escrita no filtra y lo avisa <see cref="ErrorFechas"/>.</summary>
    public string DesdeTexto
    {
        get => _desdeTexto;
        set { if (!Fijar(ref _desdeTexto, value ?? "")) return; var f = LeerFecha(_desdeTexto); if (f.Valida && _desde != f.Fecha) { _desde = f.Fecha; Filtrar(); } Avisar(nameof(ErrorFechas)); }
    }

    public string HastaTexto
    {
        get => _hastaTexto;
        set { if (!Fijar(ref _hastaTexto, value ?? "")) return; var f = LeerFecha(_hastaTexto); if (f.Valida && _hasta != f.Fecha) { _hasta = f.Fecha; Filtrar(); } Avisar(nameof(ErrorFechas)); }
    }

    public string? ErrorFechas => !LeerFecha(_desdeTexto).Valida || !LeerFecha(_hastaTexto).Valida ? "Escribe la fecha como dd/mm/aaaa" : null;

    private string _desdeTexto = "";
    private string _hastaTexto = "";

    internal static (bool Valida, DateTime? Fecha) LeerFecha(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return (true, null);
        return DateTime.TryParseExact(texto.Trim(), ["dd/MM/yyyy", "d/M/yyyy", "d/M/yy", "dd/MM/yy", "d-M-yyyy", "ddMMyyyy"], Formatos.Cultura,
            System.Globalization.DateTimeStyles.None, out var f) ? (true, f.Date) : (false, null);
    }

    // ---------- filas ----------
    public IReadOnlyList<FilaPendienteBancoVM> Filas { get => _filas; private set { _filas = value; Avisar(nameof(Filas)); } }
    public IReadOnlyList<FilaPendienteBancoVM> Marcadas => _filas.Where(f => f.Marcado).ToList();

    public FilaPendienteBancoVM? Seleccionada
    {
        get => _seleccionada;
        set { if (Fijar(ref _seleccionada, value)) { AvisarDetalle(); CommandManager.InvalidateRequerySuggested(); } }
    }

    public string Recuento => Formatos.Plural(_filas.Count, "línea", "líneas") + " · " + Formatos.Importe(_filas.Sum(f => f.ImporteOrden))
        + (Marcadas.Count > 0 ? $" · {Formatos.Plural(Marcadas.Count, "seleccionada", "seleccionadas")}" : "");

    // ---------- detalle ----------
    public bool HayDetalle => _seleccionada is not null;
    public string DetalleTitulo => _seleccionada is { } f ? $"{f.Emisor} · {f.Importe}" : "";
    public string DetalleSituacion => _seleccionada is { } f ? $"{f.SituacionTexto} · confianza {f.Confianza} de 100" : "";
    public string DetalleTexto => _seleccionada?.Datos.Movimiento.Texto ?? "";
    public IReadOnlyList<string> DetalleResaltado => _seleccionada is { } f
        ? f.Datos.Clasificacion.Pistas.Select(p => p.Resaltar).Concat([f.Datos.Lectura.NifAcreedor, f.Datos.Lectura.NumeroFactura, f.Datos.Lectura.Referencia])
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        : [];
    public IReadOnlyList<PistaPendienteVM> DetallePistas => _seleccionada?.Datos.Clasificacion.Pistas.Select(p => new PistaPendienteVM(p)).ToList() ?? [];
    public string DetalleProveedor => _seleccionada is not { } f ? ""
        : f.Datos.Tercero is { } t ? t.Tercero.Nombre + (t.Tercero.Nif is { Length: > 0 } nif ? $" ({nif})" : "") + (t.PorNif ? " · por el NIF" : t.NombreExacto ? " · por el nombre exacto" : " · por el nombre")
        : $"Ningún proveedor ni acreedor coincide: el banco dice «{f.Emisor}»" + (f.Datos.Lectura.NifAcreedor is { } n ? $" (NIF {n})" : "") + "."
          + (f.Situacion == SituacionFacturaBanco.NoNecesita ? "" : " Clic derecho › «Dar de alta el proveedor…».");
    public string DetalleUltima => _seleccionada?.Datos.Ultima is { } u ? "Última factura: " + u.Texto : _seleccionada?.Datos.Tercero is not null ? "Sin facturas de compra registradas" : "";
    public string DetalleCorreo => _seleccionada?.Datos.Tercero?.Tercero.Email is { Length: > 0 } e ? "Correo: " + e : "";
    public bool DetalleRecurrente => _seleccionada?.Recurrente == true;
    public string DetalleEncontrada => _seleccionada?.Datos.Encontrada is { } enc
        ? $"Factura del mismo importe sin enlazar: {enc.Numero} del {Formatos.Fecha(enc.Fecha)}{(enc.Proveedor is { } p ? ", de " + p : "")}. Clic derecho › «Enlazar con la factura encontrada»." : "";
    public string DetalleRegla => _seleccionada is not { } f ? ""
        : f.Datos.Marca is { } m ? $"Marcada {(m.NecesitaFactura ? "«sí espera factura»" : $"«no necesita factura» ({m.Motivo})")} por {m.Operador} el {m.FechaHora:dd/MM/yyyy HH:mm}"
        : f.Datos.Regla is { } r ? $"Regla aprendida: {r.Descripcion} → {r.Motivo} ({r.Operador}, {r.FechaHora:dd/MM/yyyy})" : "";
    public string DetalleDatos => _seleccionada?.Datos.DatosParaPedir ?? "";

    private void AvisarDetalle() => Avisar(nameof(HayDetalle), nameof(DetalleTitulo), nameof(DetalleSituacion), nameof(DetalleTexto), nameof(DetalleResaltado),
        nameof(DetallePistas), nameof(DetalleProveedor), nameof(DetalleUltima), nameof(DetalleCorreo), nameof(DetalleRecurrente), nameof(DetalleEncontrada),
        nameof(DetalleRegla), nameof(DetalleDatos));

    // ---------- carga ----------
    public async Task CargarAsync()
    {
        if (Ocupado) return;
        try
        {
            if (_datos.Count == 0) Estado = EstadoVista.Cargando;
            Ocupado = true;
            var trabajo = _modulo.Servicios.Trabajo;
            _datos = await _accesos.Servicio.ListarAsync(trabajo.IdSociedad, trabajo.Ejercicio);
            _recurrentes = await RecurrentesAsync(trabajo.IdSociedad);
            Bancos = [TodosBancos, .. _datos.Select(d => d.Linea.NombreBanco).Where(b => b.Length > 0).Distinct().Order(StringComparer.CurrentCulture)];
            Tipos = [TodosTipos, .. _datos.Select(d => d.Lectura.Tipo).Distinct().Order(StringComparer.CurrentCulture)];
            if (!Bancos.Contains(_banco)) { _banco = TodosBancos; Avisar(nameof(Banco)); }
            if (!Tipos.Contains(_tipo)) { _tipo = TodosTipos; Avisar(nameof(Tipo)); }
            Filtrar();
            Avisar(nameof(Subtitulo));
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer los movimientos del banco.",
                "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) para volver a intentarlo; si se repite, avisa a quien te da soporte.");
        }
        finally { Ocupado = false; }
    }

    /// <summary>Terceros con una factura recurrente pendiente (compras/facturas-recurrentes-pendientes), para la marca «recurrente». Sin el servicio, ninguno.</summary>
    private async Task<IReadOnlySet<int>> RecurrentesAsync(string idSociedad)
    {
        if (_modulo.Servicios.Recurrentes is not { } recurrentes) return new HashSet<int>();
        try { return (await recurrentes.PendientesAsync(idSociedad)).Select(r => r.IdTercero).ToHashSet(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return new HashSet<int>(); }
    }

    /// <summary>Aplica la vista y los filtros, recalcula los recuentos del carril y conserva la selección.</summary>
    internal void Filtrar()
    {
        var marcadas = _filas.Where(f => f.Marcado).Select(f => f.IdLinea).ToHashSet();
        var actual = _seleccionada?.IdLinea;
        var filtradas = _datos.Where(PasaFiltros).ToList();
        foreach (var v in Vistas)
        {
            var de = filtradas.Where(v.Incluye).ToList();
            v.Recuento = Formatos.Recuento(de.Count);
            v.Importe = Formatos.Importe(de.Sum(d => d.Movimiento.Importe));
        }
        Filas = filtradas.Where(_vistaActiva.Incluye)
            .OrderByDescending(d => d.Movimiento.Fecha).ThenByDescending(d => d.Movimiento.Importe)
            .Select(d => new FilaPendienteBancoVM(d, d.Tercero is { } t && _recurrentes.Contains(t.Tercero.IdTercero), AlMarcar) { Marcado = marcadas.Contains(d.Linea.Id) })
            .ToList();
        Seleccionada = _filas.FirstOrDefault(f => f.IdLinea == actual) ?? _filas.FirstOrDefault();
        AvisarDetalle();
        Estado = _filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _filas.Count > 0 ? ""
            : _datos.Count == 0 ? "No hay cargos del banco sin contabilizar, aparcados en la 555 ni pagados a un proveedor sin casar: nada que reclamar."
            : $"Ningún cargo en «{_vistaActiva.Nombre}» con estos filtros. Prueba la vista «Todas» o quita filtros.";
        AlMarcar();
    }

    private bool PasaFiltros(FacturaPendienteBanco d)
    {
        if (_ejercicio != Ejercicios[2] && EtiquetaEjercicio(d.Linea.Ejercicio) != _ejercicio) return false;
        if (_banco != TodosBancos && !string.Equals(d.Linea.NombreBanco, _banco, StringComparison.Ordinal)) return false;
        if (_tipo != TodosTipos && !string.Equals(d.Lectura.Tipo, _tipo, StringComparison.Ordinal)) return false;
        if (_contable == SinContabilizar && d.SituacionContable != SituacionContableBanco.SinContabilizar
            || _contable == EnLa555 && d.SituacionContable != SituacionContableBanco.En555
            || _contable == EnProveedor && d.SituacionContable != SituacionContableBanco.EnProveedor) return false;
        if (_desde is { } desde && d.Movimiento.Fecha < desde.Date) return false;
        if (_hasta is { } hasta && d.Movimiento.Fecha > hasta.Date) return false;
        var t = _texto.Trim();
        if (t.Length == 0) return true;
        return Contiene(d.Movimiento.Texto, t) || Contiene(d.Lectura.Emisor, t) || Contiene(d.Tercero?.Tercero.Nombre, t)
            || Contiene(Formatos.Importe(d.Movimiento.Importe), t) || Contiene(d.Movimiento.Importe.ToString(Formatos.Cultura), t);
    }

    private static bool Contiene(string? texto, string buscado) =>
        texto is not null && Formatos.Cultura.CompareInfo.IndexOf(texto, buscado, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    private void AlMarcar()
    {
        if (_marcando) return;
        Avisar(nameof(Recuento));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Clic derecho en una fila sin marcar: se queda marcada solo ella.</summary>
    public void MarcarSolo(FilaPendienteBancoVM fila)
    {
        if (fila.Marcado) return;
        _marcando = true;
        foreach (var f in _filas) f.Marcado = ReferenceEquals(f, fila);
        _marcando = false;
        AlMarcar();
    }

    /// <summary>Las filas sobre las que actúa un comando: la del parámetro, las marcadas o la del detalle.</summary>
    private IReadOnlyList<FilaPendienteBancoVM> Elegidas(object? p) =>
        p is FilaPendienteBancoVM f ? [f] : Marcadas is { Count: > 0 } m ? m : _seleccionada is { } s ? [s] : [];

    private FilaPendienteBancoVM? Unica(object? p) => Elegidas(p) is { Count: 1 } e ? e[0] : null;

    private Actor Operador => _modulo.Servicios.Operador ?? new Actor(Environment.UserName);

    // ---------- acciones ----------
    private void CopiarDatos(object? p)
    {
        var filas = Elegidas(p);
        if (filas.Count == 0) return;
        var texto = string.Join(Environment.NewLine + Environment.NewLine, filas.Select(f => f.Datos.DatosParaPedir));
        if (_modulo.Dialogos.Copiar(texto))
            _modulo.Avisar($"Copiados los datos para pedir {Formatos.Plural(filas.Count, "factura", "facturas")}: pégalos en el correo al proveedor.");
        else
            _modulo.Dialogos.MostrarErrores("No he podido copiar", [new Nucleo.Resultados.Error("FacturasBanco.CopiarFallo",
                "No he podido copiar los datos al portapapeles.", null, "Otro programa lo tenía ocupado en ese momento.", "Vuelve a intentarlo dentro de un momento.")]);
    }

    private async Task Llamar(Func<IReadOnlyList<int>, Task>? accion, IReadOnlyList<int> ids)
    {
        if (accion is null || ids.Count == 0) return;
        try { await accion(ids); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido abrir Líneas N43", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.AbrirLineasFallo",
                "No he podido abrir las líneas en Líneas N43.", "No he podido comunicarme con la base de datos o ha fallado algo inesperado.",
                "Ábrela desde Bancos › Líneas N43 buscando por el importe; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
    }

    private async Task EnlazarAsync(object? p)
    {
        if (Unica(p) is not { Datos.Encontrada: { } enc } fila) return;
        var opcion = _modulo.Dialogos.Preguntar("Enlazar con la factura encontrada",
            $"¿Enlazo el cargo de {fila.Importe} del {fila.Fecha} ({fila.Emisor}) con la factura {enc.Numero} del {Formatos.Fecha(enc.Fecha)}{(enc.Proveedor is { } pv ? " de " + pv : "")}?",
            ["Es el mismo enlace que «Buscar por importe» en Líneas N43: la línea sale de esta lista y, si está contabilizada por ProContaVF, se actualizan los textos de su asiento.",
             fila.Datos.Pago is { } pago
                 ? $"Después repaso la numeración de la {pago.Subcuenta}: si el pago no lleva otro número, toma el de esta factura."
                 : "No cambia la cuenta de la línea: si sigue en la 555, ponle la del proveedor en Líneas N43."],
            new OpcionMensaje("Enlazar", "Enlaza la factura con la línea N43", Principal: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (opcion != 0) return;
        Ocupado = true;
        try
        {
            var r = await _accesos.Servicio.EnlazarAsync(_modulo.Servicios.Trabajo.IdSociedad, fila.IdLinea, enc.IdRegistro, Operador,
                fila.Datos.Pago, _modulo.Servicios.Trabajo.Ejercicio);
            if (r.Rechazadas.Count > 0) _modulo.Dialogos.MostrarErrores("No he podido enlazar la factura", r.Rechazadas.Values.ToList());
            else _modulo.Avisar($"Factura {enc.Numero} enlazada con el cargo de {fila.Importe} del {fila.Fecha}." + (r.Avisos.Count > 0 ? " " + string.Join(" ", r.Avisos) : ""));
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido enlazar la factura", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.EnlazarFallo",
                "No he podido enlazar la factura con la línea N43: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task AbrirPdfAsync(object? p)
    {
        if (Unica(p) is not { Datos.Ultima: { } ultima } fila || _modulo.Servicios.Recurrentes is not { } recurrentes)
        {
            if (Unica(p)?.Datos.Ultima is { } u) _modulo.AbrirFactura(u.IdRegistro);
            return;
        }
        string? ruta = null;
        try { ruta = await recurrentes.RutaPdfAsync(_modulo.Servicios.Trabajo.IdSociedad, ultima.IdRegistro); }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        if (ruta is { Length: > 0 } && File.Exists(ruta))
        {
            _modulo.Dialogos.Abrir(ruta);
            return;
        }
        var opcion = _modulo.Dialogos.Preguntar("No encuentro el PDF",
            $"La última factura de {fila.Tercero} ({ultima.Texto}) no tiene PDF guardado o no está en su carpeta: se ha movido o borrado.",
            ["En Facturas recibidas puedes ver la factura y, con clic derecho, sustituir o localizar su PDF."],
            new OpcionMensaje("Ver en Facturas recibidas", "Abre Facturas recibidas con esa factura a la vista", Principal: true),
            new OpcionMensaje("Cerrar", "Cierra el aviso"));
        if (opcion == 0) _modulo.AbrirFactura(ultima.IdRegistro);
    }

    private async Task AltaProveedorAsync(object? p)
    {
        if (Unica(p) is not { Datos.Tercero: null } fila || _modulo.Servicios.AltaProveedor is not { } alta) return;
        var lectura = fila.Datos.Lectura;
        var nif = lectura.NifAcreedor ?? lectura.Nifs.FirstOrDefault() ?? "";
        var razon = lectura.EmisorUtil ? (lectura.Emisor.StartsWith("PayPal → ", StringComparison.Ordinal) ? lectura.Emisor["PayPal → ".Length..] : lectura.Emisor) : "";
        string? creado = null;
        var guardado = _modulo.Dialogos.PedirDatosProveedor(new ProConta.Compras.Proveedores.DatosAltaProveedor(nif, razon),
            $"Datos leídos del banco ({fila.Banco}, {fila.Fecha}): compruébalos con la factura o el registro mercantil.", null, async datos =>
            {
                var r = await alta.AltaAsync(_modulo.Servicios.Trabajo, datos);
                if (!r.EsCorrecto) return r.Error!.Mensaje + (r.Error.AccionCorrectora is { } a ? " " + a : "");
                creado = $"{r.Valor.Nombre} ({r.Valor.Cuenta})";
                return null;
            });
        if (!guardado) return;
        _modulo.Avisar($"Proveedor {creado} dado de alta: la línea ya lo reconoce.");
        await CargarAsync();
    }

    private async Task NoNecesitaAsync(object? p)
    {
        var filas = Elegidas(p);
        if (filas.Count == 0) return;
        var patrones = filas.Select(f => f.Datos.PatronRegla).Distinct().ToList();
        var patron = patrones.Count == 1 ? patrones[0] : null;
        var emisor = patron is { } pt ? (pt.Tipo == TipoPatronEmisor.Nif ? $"NIF del acreedor {pt.Patron}" : $"el texto «{pt.Patron}»") : null;
        var motivo = filas.Select(f => f.Datos.Clasificacion.Motivo).FirstOrDefault(m => m is not null) ?? ClasificadorFacturasBanco.Motivos[^1];
        var respuesta = _modulo.Dialogos.PedirNoNecesitaFactura(filas.Count, emisor, ClasificadorFacturasBanco.Motivos, motivo);
        if (respuesta is not { } r) return;
        Ocupado = true;
        try
        {
            if (r.TodoElEmisor && patron is { } regla)
            {
                var g = await _accesos.Servicio.GuardarReglaAsync(_modulo.Servicios.Trabajo.IdSociedad, regla.Tipo, regla.Patron, r.Motivo, Operador);
                if (!g.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido guardar la regla", [g.Error!]); return; }
                // La marca de «sí espera» de estas líneas se quita para que mande la regla.
                await _accesos.Servicio.QuitarMarcaAsync(filas.Select(f => f.IdLinea).ToList());
                _modulo.Avisar($"Regla guardada: lo de {emisor} no necesita factura ({r.Motivo}). Se revisa o quita en «Reglas aprendidas…».");
            }
            else
            {
                var n = await _accesos.Servicio.MarcarAsync(filas.Select(f => f.IdLinea).ToList(), false, r.Motivo, Operador);
                _modulo.Avisar($"{Formatos.Plural(n, "línea marcada", "líneas marcadas")} «No necesita factura» ({r.Motivo}). «Volver a esperar factura» lo deshace.");
            }
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido guardarlo", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.MarcarFallo",
                "No he podido guardar que no necesitan factura: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task VolverAEsperarAsync(object? p)
    {
        var filas = Elegidas(p).Where(f => f.Datos.Marca is { NecesitaFactura: false } || f.Datos.Regla is not null && f.Datos.Marca is null).ToList();
        if (filas.Count == 0) return;
        Ocupado = true;
        try
        {
            var n = await _accesos.Servicio.VolverAEsperarAsync(filas.Select(f => f.Datos).ToList(), Operador);
            _modulo.Avisar($"{Formatos.Plural(n, "línea vuelve", "líneas vuelven")} a esperar factura." +
                (filas.Any(f => f.Datos.Regla is not null) ? " La regla del emisor sigue para las demás líneas: se quita en «Reglas aprendidas…»." : ""));
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido deshacerlo", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.VolverFallo",
                "No he podido quitar la marca de «No necesita factura»: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task ReglasAsync()
    {
        var idSociedad = _modulo.Servicios.Trabajo.IdSociedad;
        IReadOnlyList<ReglaEmisorSinFactura> reglas;
        try { reglas = await _accesos.Servicio.ReglasAsync(idSociedad); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido leer las reglas", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.ReglasFallo",
                "No he podido leer las reglas aprendidas.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
            return;
        }
        var quitadas = 0;
        _modulo.Dialogos.MostrarReglasEmisores(reglas, async regla =>
        {
            try
            {
                await _accesos.Servicio.QuitarReglaAsync(idSociedad, regla.Id);
                quitadas++;
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return "No he podido quitar la regla: " + ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "", "", "Vuelve a intentarlo.");
            }
        });
        if (quitadas > 0)
        {
            _modulo.Avisar($"{Formatos.Plural(quitadas, "regla quitada", "reglas quitadas")}: sus líneas vuelven a la clasificación por pistas.");
            await CargarAsync();
        }
    }
}
