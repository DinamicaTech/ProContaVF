using System.IO;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Roles;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Factura propuesta en «Nueva remesa». Entra en la remesa si su fila está seleccionada (clic, Ctrl y Shift, como en el resto del
/// programa; propietario 2026-12-12) y se puede girar; si no se puede, dice por qué y cómo se arregla.
/// </summary>
public sealed class FilaCandidataSepaVM(CandidataSepa c, Action alCambiar) : ModeloVista, IFilaMarcable
{
    private bool _seleccionada = c.Marcada && c.Girable;

    public CandidataSepa Datos { get; } = c;
    public int IdFactura => Datos.Factura.IdFactura;
    public bool Girable => Datos.Girable;
    /// <summary>Fila seleccionada en la tabla (<see cref="SeleccionMarcada"/> la mantiene al día en los dos sentidos).</summary>
    public bool Marcado { get => _seleccionada; set { if (Fijar(ref _seleccionada, value)) alCambiar(); } }
    /// <summary>Entra en la remesa: seleccionada y se puede girar.</summary>
    public bool Marcada => _seleccionada && Girable;
    public bool MarcadaCobrada => Datos.Factura.MarcaCobrada is not null;
    public string Grupo => Datos.Factura.Reintento ? "Devueltas para reintentar" : "Pendientes de cobro";
    public string Factura => Datos.Factura.Numero;
    public DateTime FechaOrden => Datos.Factura.Fecha;
    public string Fecha => Formatos.Fecha(Datos.Factura.Fecha);
    public string Cliente => Datos.Factura.Cliente;
    public string Subcuenta => Datos.Factura.Subcuenta ?? "—";
    public DateTime VencimientoOrden => Datos.Vencimiento;
    public string Vencimiento => Formatos.Fecha(Datos.Vencimiento);
    public decimal Importe => Datos.Factura.Importe;
    public string TextoImporte => Formatos.Importe(Importe);
    public string Mandato => Datos.Mandato?.Referencia ?? "—";
    public string Iban => Ibanes.Agrupar(Datos.Iban) ?? "—";
    public int Intento => Datos.Factura.Intento;
    public string Avisos => Datos.Bloqueo is { } b ? $"{b} {Datos.Arreglo}" : Datos.Aviso ?? "";
    public bool Bloqueada => !Girable;
    public string? AyudaMarca => Girable ? null : "No se puede girar: " + Datos.Bloqueo;

    public bool Contiene(string texto) =>
        string.IsNullOrWhiteSpace(texto) || new[] { Factura, Cliente, Subcuenta, Mandato }.Any(x => x.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase));
}

/// <summary>Remesa en la lista de «Remesas SEPA».</summary>
public sealed class FilaRemesaSepaVM(RemesaSepa r) : ModeloVista
{
    public RemesaSepa Datos { get; } = r;
    public int Id => Datos.Id;
    public string Numero => Datos.Numero;
    public DateTime CreadaOrden => Datos.FechaAlta;
    public string Creada => Formatos.Fecha(Datos.FechaAlta);
    public DateTime CargoOrden => Datos.FechaCargo;
    public string Cargo => Formatos.Fecha(Datos.FechaCargo);
    public string Cuenta => Datos.Cuenta;
    public int Recibos => Datos.Recibos;
    public decimal Importe => Datos.Importe;
    public string TextoImporte => Formatos.Importe(Importe);
    public string Estado => Datos.TextoEstado;
    public string Devueltos => Datos.Devueltos == 0 ? "—" : Datos.Devueltos.ToString(Formatos.Cultura);
    public string LineaN43 => Datos.LineaN43 is int l ? $"Línea {l}" : "—";
    public bool EsBorrador => Datos.Estado == EstadosRemesaSepa.Borrador;
}

/// <summary>Vista del rail de «Remesas SEPA»: un estado (o todas) con cuántas hay.</summary>
public sealed record VistaRemesasSepa(string Texto, string? Estado, string Ayuda)
{
    public string Cuenta { get; init; } = "";
}

/// <summary>Recibo de la remesa elegida en «Remesas»; se eligen varios con clic, Ctrl y Mayús para marcarlos como devueltos.</summary>
public sealed class FilaReciboSepaVM(ReciboSepa r) : ModeloVista, IFilaMarcable
{
    private bool _marcado;
    public ReciboSepa Datos { get; } = r;
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
    public int Id => Datos.Id;
    public int IdFactura => Datos.IdFactura;
    public string Factura => Datos.Factura;
    public string Cliente => Datos.Cliente;
    public decimal Importe => Datos.Importe;
    public int Intento => Datos.Intento;
    public string ReferenciaMandato => Datos.ReferenciaMandato;
    public string Iban => Ibanes.Agrupar(Datos.Iban) ?? Datos.Iban;
    public bool MandatoModificado => Datos.MandatoModificado;
    public string Identificador => Datos.Identificador;
    public string TextoEstado => Datos.TextoEstado;
    public string Motivo => MotivosDevolucionSepa.Buscar(Datos.Motivo)?.TextoCompleto ?? "";
    public bool Devuelto => Datos.Estado == EstadosRemesaSepa.ReciboDevuelto;
    public string Linea => $"{Factura} · {Cliente} · {Formatos.Importe(Importe)}";
}

/// <summary>Recibo devuelto en «Recibos devueltos»: su motivo, por dónde llegó, si falta su línea N43 y qué se hace con él.</summary>
public sealed class FilaDevueltoSepaVM(ReciboDevueltoSepa r) : ModeloVista, IFilaMarcable
{
    private bool _marcado;
    public ReciboDevueltoSepa Datos { get; } = r;
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
    public int Id => Datos.IdRecibo;
    public DateTime FechaOrden => Datos.FechaDevolucion ?? DateTime.MinValue;
    public string Devuelto => Datos.FechaDevolucion is DateTime f ? Formatos.Fecha(f) : "—";
    public string Remesa => Datos.Remesa;
    public string Factura => Datos.Factura;
    public string Cliente => Datos.Cliente;
    public decimal Importe => Datos.Importe;
    public string TextoImporte => Formatos.Importe(Importe);
    public int Intento => Datos.Intento;
    public string Motivo => Datos.DatosMotivo?.TextoCompleto ?? "Sin motivo (solo llegó por N43)";
    public string Origen => OrigenesDevolucionSepa.Texto(Datos.Origen);
    public string LineaN43 => Datos.TextoN43;
    public string QueSeHace => Datos.TextoDecision;
    public string Aviso => Datos.Aviso ?? "—";
    public bool Vivo => !Datos.Reintentado;
    public bool PorDecidir => Vivo && Datos.Decision is null;
    public string Linea => $"{Factura} · {Cliente} · {TextoImporte}";
}

/// <summary>Vista del rail de «Recibos devueltos».</summary>
public sealed record VistaDevueltosSepa(string Texto, string Clave, string Ayuda)
{
    public string Cuenta { get; init; } = "";

    public bool Incluye(ReciboDevueltoSepa r) => Clave switch
    {
        "pend" => !r.Reintentado && r.Decision is null,
        "reint" => !r.Reintentado && r.Decision == DecisionesDevolucionSepa.Reintentar,
        "otra" => !r.Reintentado && r.Decision == DecisionesDevolucionSepa.OtraVia,
        "sinN43" => r.FaltaN43,
        "hist" => r.Reintentado,
        _ => true,
    };
}

/// <summary>
/// Pantalla «Remesas SEPA» (facturacion/remesas-sepa, maqueta aprobada 2026-12-12): dos pestañas. «Nueva remesa» propone las facturas
/// de venta SEPA pendientes de cobro y las devueltas, con su mandato y por qué no se puede girar una, y genera el fichero
/// pain.008.001.08 para subirlo a la banca electrónica. «Remesas» lista las emitidas con sus recibos y sus acciones (enviada,
/// volver a borrador, guardar otra vez el fichero). La remesa pasa a «Cargada» sola al explotar su línea N43.
/// </summary>
public sealed class RemesasSepaVM : ModeloVista, IPestanaTrabajo
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly ModuloFacturacion _modulo;
    private readonly ServicioRemesasSepa _servicio;
    private readonly RepositorioMandatosSepa? _mandatos;
    private object? _vista;
    private int _pagina;

    internal RemesasSepaVM(ModuloFacturacion modulo, ServicioRemesasSepa servicio, RepositorioMandatosSepa? mandatos)
    {
        _modulo = modulo;
        _servicio = servicio;
        _mandatos = mandatos;
        Vistas = [new("Todas", null, "Todas las remesas de la empresa"), new("Generadas sin enviar", EstadosRemesaSepa.Generada, "Fichero generado que aún no has marcado como subido al banco"),
            new("Enviadas, esperando cargo", EstadosRemesaSepa.Enviada, "Subidas al banco; pasan a cargadas al explotar su línea N43"),
            new("Cargadas", EstadosRemesaSepa.Cargada, "Su línea N43 ya está explotada con estos recibos"), new("Borradores", EstadosRemesaSepa.Borrador, "Selecciones guardadas para seguir otro día")];
        _vistaElegida = Vistas[0];

        GenerarCommand = new ComandoDelegado(() => _ = GenerarAsync(), () => !_ocupado && Marcadas.Count > 0 && _plazo?.Valida == true && CuentaElegida is not null);
        BorradorCommand = new ComandoDelegado(() => _ = GuardarBorradorAsync(), () => !_ocupado && Marcadas.Count > 0 && CuentaElegida is not null);
        ProponerCommand = new ComandoDelegado(() => _ = ProponerAsync());
        MarcarTodasCommand = new ComandoDelegado(SeleccionarGirables, () => Candidatas.Any(c => c.Girable));
        CobradaCommand = new ComandoDelegado(() => _ = MarcarCobradasAsync(), () => !_ocupado && Candidatas.Any(c => c.Marcado && !c.MarcadaCobrada));
        QuitarCobradaCommand = new ComandoDelegado(() => _ = QuitarMarcaCobradaAsync(), () => !_ocupado && Candidatas.Any(c => c.Marcado && c.MarcadaCobrada));
        AbrirFichaCommand = new ComandoDelegado(() => { if (CandidataActiva?.Datos.Factura.IdTercero is int t and > 0) _modulo.AbrirFichaTercero(t); }, () => CandidataActiva?.Datos.Factura.IdTercero > 0);
        AbrirFacturaCommand = new ComandoDelegado(() => { if (CandidataActiva is { } c) _modulo.AbrirFactura(c.IdFactura); }, () => CandidataActiva is not null);
        CargarMandatosCommand = new ComandoDelegado(() => _ = CargarMandatosAsync(), () => _mandatos is not null && !_ocupado);
        NuevaRemesaCommand = new ComandoDelegado(() => { _idBorrador = null; Pagina = 0; _ = PrepararAsync(); });

        // F5 (y «Actualizar»): vuelve a leer la pestaña que se ve; en «Nueva remesa», mandatos e IBAN incluidos (propietario 2026-12-12).
        RefrescarCommand = new ComandoDelegado(() => _ = Pagina switch { 0 => ProponerAsync(), 1 => CargarRemesasAsync(), _ => CargarDevueltosAsync() });
        EnviadaCommand = new ComandoDelegado(() => _ = AccionAsync(r => _servicio.MarcarEnviadaAsync(Sociedad, r.Id, _modulo.Servicios.Actor), $"marcada como enviada"),
            () => RemesaActiva?.Datos.Estado == EstadosRemesaSepa.Generada);
        VolverBorradorCommand = new ComandoDelegado(() => _ = VolverABorradorAsync(),
            () => RemesaActiva?.Datos.Estado is EstadosRemesaSepa.Generada or EstadosRemesaSepa.Enviada);
        ContinuarBorradorCommand = new ComandoDelegado(() => _ = ContinuarBorradorAsync(), () => RemesaActiva?.EsBorrador == true);
        BorrarBorradorCommand = new ComandoDelegado(() => _ = BorrarBorradorAsync(), () => RemesaActiva?.EsBorrador == true);
        GuardarFicheroCommand = new ComandoDelegado(() => _ = GuardarFicheroAsync(), () => RemesaActiva is { EsBorrador: false });
        VerFicheroCommand = new ComandoDelegado(() => { if (RemesaActiva?.Datos.Fichero is { } f) _modulo.Dialogos.MostrarEnCarpeta(f); },
            () => !string.IsNullOrEmpty(RemesaActiva?.Datos.Fichero));
        AbrirFacturaReciboCommand = new ComandoDelegado(() => { if (ReciboActivo is { } r) _modulo.AbrirFactura(r.IdFactura); }, () => ReciboActivo is not null);
        MarcarDevueltoReciboCommand = new ComandoDelegado(() => _ = MarcarDevueltosAsync(RecibosElegidos.Select(r => (r.Id, r.Linea)).ToList()),
            () => !_ocupado && RemesaActiva?.Datos.Estado is EstadosRemesaSepa.Generada or EstadosRemesaSepa.Enviada or EstadosRemesaSepa.Cargada
                && RecibosElegidos.Count > 0 && RecibosElegidos.All(r => !r.Devuelto));
        DeshacerDevolucionReciboCommand = new ComandoDelegado(() => _ = DeshacerDevolucionesAsync(RecibosElegidos.Select(r => (r.Id, r.Linea)).ToList()),
            () => !_ocupado && RecibosElegidos.Count > 0 && RecibosElegidos.All(r => r.Devuelto));

        VistasDevueltos = [new("Pendientes de decidir", "pend", "Devueltos que aún no has decidido si se reintentan o se cobran por otra vía"),
            new("Para reintentar", "reint", "Saldrán en la próxima remesa"), new("Cobrar por otra vía", "otra", "No vuelven a salir en las remesas; quedan pendientes en la 430 del cliente"),
            new("Sin línea N43 todavía", "sinN43", "Aún no se ha conciliado la línea N43 de la devolución: al hacerlo, estos recibos vendrán ya elegidos"),
            new("Ya reintentados", "hist", "Facturas que ya se han vuelto a girar en otra remesa"), new("Todos", "todas", "Todos los recibos devueltos")];
        _vistaDevueltos = VistasDevueltos[0];
        ImportarDevolucionesCommand = new ComandoDelegado(() => _ = ImportarDevolucionesAsync(), () => !_ocupado);
        MarcarDevolucionCommand = new ComandoDelegado(() => _ = ElegirYMarcarDevolucionAsync(), () => !_ocupado);
        ReintentarCommand = new ComandoDelegado(() => _ = DecidirAsync(DecisionesDevolucionSepa.Reintentar), () => !_ocupado && DevueltosElegidos.Count > 0 && DevueltosElegidos.All(d => d.Vivo));
        OtraViaCommand = new ComandoDelegado(() => _ = DecidirAsync(DecisionesDevolucionSepa.OtraVia), () => !_ocupado && DevueltosElegidos.Count > 0 && DevueltosElegidos.All(d => d.Vivo));
        QuitarDecisionCommand = new ComandoDelegado(() => _ = DecidirAsync(null),
            () => !_ocupado && DevueltosElegidos.Count > 0 && DevueltosElegidos.All(d => d.Vivo) && DevueltosElegidos.Any(d => d.Datos.Decision is not null));
        DeshacerDevolucionCommand = new ComandoDelegado(() => _ = DeshacerDevolucionesAsync(DevueltosElegidos.Select(d => (d.Id, d.Linea)).ToList()),
            () => !_ocupado && DevueltosElegidos.Count > 0);
        AbrirFichaDevueltoCommand = new ComandoDelegado(() => { if (DevueltoActivo?.Datos.IdTercero is int t and > 0) _modulo.AbrirFichaTercero(t); }, () => DevueltoActivo?.Datos.IdTercero > 0);
        AbrirFacturaDevueltoCommand = new ComandoDelegado(() => { if (DevueltoActivo is { } d) _modulo.AbrirFactura(d.Datos.IdFactura); }, () => DevueltoActivo is not null);
        AvisarClienteCommand = new ComandoDelegado(() => _ = AvisarClientesAsync(DevueltosElegidos.Select(d => d.Id).ToList()), () => !_ocupado && DevueltosElegidos.Count > 0);
    }

    private string Sociedad => _modulo.Servicios.Trabajo.IdSociedad;

    // ---------- pestaña ----------

    public string Titulo => "Remesas SEPA";
    public string Ayuda => $"Remesas de recibos domiciliados SEPA de {_modulo.Servicios.RazonSocial}";
    public string Icono => "doc";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaRemesasSepa { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.RemesasSepaCerrado();

    /// <summary>0: «Nueva remesa»; 1: «Remesas»; 2: «Recibos devueltos».</summary>
    public int Pagina
    {
        get => _pagina;
        set
        {
            if (!Fijar(ref _pagina, value)) return;
            if (value == 1) _ = CargarRemesasAsync();
            else if (value == 2) _ = CargarDevueltosAsync();
        }
    }

    private bool _ocupado;
    private bool Ocupado { get => _ocupado; set { _ocupado = value; Avisar(nameof(TextoOcupado)); } }
    public string TextoOcupado => _ocupado ? "Trabajando…" : "";

    // ---------- nueva remesa ----------

    private DatosNuevaRemesa? _datos;
    private int? _idBorrador;
    private PlazoCargo? _plazo;
    private CuentaCobroSepa? _cuenta;
    private string _fechaCargo = "";
    private string _hasta = "";
    private string _texto = "";
    private string _aviso = "";
    private FilaCandidataSepaVM? _candidataActiva;
    private List<FilaCandidataSepaVM> _todas = [];

    public ObservableCollection<CuentaCobroSepa> Cuentas { get; } = [];
    public ObservableCollection<FilaCandidataSepaVM> Candidatas { get; } = [];
    public FilaCandidataSepaVM? CandidataActiva { get => _candidataActiva; set => Fijar(ref _candidataActiva, value); }

    public string TituloNueva => _idBorrador is null ? "Nueva remesa" : $"Borrador {_numeroBorrador}";
    private string _numeroBorrador = "";

    public CuentaCobroSepa? CuentaElegida { get => _cuenta; set => Fijar(ref _cuenta, value); }

    public string Identificador => _datos?.IdentificadorAcreedor is { Length: > 0 } i ? i : "—";
    public string? FaltaAcreedor => _datos?.FaltaAcreedor is { } f ? $"Para generar el fichero falta {f}. Complétalo en Parámetros y tablas › Empresas y ejercicios." : null;

    /// <summary>Fecha de cargo (dd/mm/aaaa): una sola para toda la remesa (propietario 2026-12-12, P2).</summary>
    public string FechaCargo
    {
        get => _fechaCargo;
        set { if (Fijar(ref _fechaCargo, value)) { ComprobarPlazo(); _ = ProponerAsync(); } }
    }

    /// <summary>«Vencen hasta»: propone las facturas cuyo día de cargo llega hasta esta fecha (vacía, todas).</summary>
    public string Hasta { get => _hasta; set { if (Fijar(ref _hasta, value)) _ = ProponerAsync(); } }

    public string Texto { get => _texto; set { if (Fijar(ref _texto, value)) Filtrar(); } }

    private bool _verCobradas;
    /// <summary>«Ver las marcadas como cobradas»: salen también, sin poder girarse, para quitarles la marca.</summary>
    public bool VerCobradas { get => _verCobradas; set { if (Fijar(ref _verCobradas, value)) _ = ProponerAsync(); } }


    public string TextoPlazo => _plazo is null ? "Escribe la fecha de cargo (día/mes/año)." : _plazo.Error is { } e ? $"{e.Mensaje} {e.AccionCorrectora}" : _plazo.Texto;
    public bool PlazoMal => _plazo?.Valida != true;
    public string Aviso { get => _aviso; private set => Fijar(ref _aviso, value); }

    private List<FilaCandidataSepaVM> Marcadas => _todas.Where(c => c.Marcada).ToList();
    public string Resumen
    {
        get
        {
            var m = Marcadas;
            var fuera = _todas.Count(c => c.Marcado && !c.Girable);
            var bloqueadas = _todas.Count(c => !c.Girable);
            return $"En la remesa: {Formatos.Plural(m.Count, "recibo", "recibos")} · total {Formatos.Importe(m.Sum(c => c.Importe))}" +
                (fuera > 0 ? $" · {Formatos.Plural(fuera, "seleccionada no se puede girar y queda fuera", "seleccionadas no se pueden girar y quedan fuera")}"
                    : bloqueadas > 0 ? $" · {Formatos.Plural(bloqueadas, "factura no se puede girar", "facturas no se pueden girar")} (ver «Avisos»)" : "");
        }
    }

    public ICommand GenerarCommand { get; }
    public ICommand BorradorCommand { get; }
    public ICommand ProponerCommand { get; }
    public ICommand MarcarTodasCommand { get; }
    public ICommand CobradaCommand { get; }
    public ICommand QuitarCobradaCommand { get; }
    public ICommand AbrirFichaCommand { get; }
    public ICommand AbrirFacturaCommand { get; }
    public ICommand CargarMandatosCommand { get; }
    public ICommand NuevaRemesaCommand { get; }

    /// <summary>Al abrir: cuentas, fecha de cargo propuesta, acreedor y facturas.</summary>
    public async Task PrepararAsync()
    {
        try
        {
            _datos = await _servicio.PrepararAsync(Sociedad);
            Cuentas.Clear();
            foreach (var c in _datos.Cuentas) Cuentas.Add(c);
            _cuenta = Cuentas.FirstOrDefault(c => c.Id == _datos.IdCuentaPropuesta);
            _fechaCargo = Formatos.Fecha(_datos.FechaCargo);
            _hasta = Formatos.Fecha(new DateTime(_datos.FechaCargo.Year, _datos.FechaCargo.Month, 1).AddMonths(1).AddDays(-1));
            ComprobarPlazo();
            Avisar(nameof(Identificador), nameof(FaltaAcreedor), nameof(CuentaElegida), nameof(FechaCargo), nameof(Hasta), nameof(TituloNueva));
            Aviso = Cuentas.Count == 0 ? "La empresa no tiene ninguna cuenta bancaria activa: dala de alta en Parámetros y tablas › Empresas y ejercicios › Cuentas bancarias." : "";
            await ProponerAsync();
        }
        catch (Exception ex)
        {
            Aviso = FallosFacturacion.Leer(ex, "leer los datos de la remesa");
        }
    }

    private static DateTime? LeerFecha(string texto) => Formatos.FechaONula(texto);

    private void ComprobarPlazo()
    {
        _plazo = LeerFecha(_fechaCargo) is { } f ? ReglasRemesasSepa.ComprobarFechaCargo(f, DateTime.Now) : null;
        Avisar(nameof(TextoPlazo), nameof(PlazoMal));
    }

    private int _cargas;

    /// <summary>Vuelve a proponer las facturas (al cambiar las fechas o pulsar «Actualizar»), conservando lo marcado a mano.</summary>
    public async Task ProponerAsync()
    {
        if (LeerFecha(_fechaCargo) is not { } cargo) return;
        var hasta = string.IsNullOrWhiteSpace(_hasta) ? null : LeerFecha(_hasta);
        var carga = ++_cargas;
        var antes = _todas.ToDictionary(c => c.IdFactura, c => c.Marcado);
        try
        {
            var r = await _servicio.CandidatasAsync(Sociedad, cargo, hasta, _idBorrador, _verCobradas);
            if (carga != _cargas) return;
            _todas = r.Select(c => new FilaCandidataSepaVM(antes.TryGetValue(c.Factura.IdFactura, out var m) && c.Girable ? c with { Marcada = m } : c, Cambio)).ToList();
            Filtrar();
            if (_todas.Count == 0 && Aviso.Length == 0) Aviso = "No hay facturas SEPA pendientes de cobro hasta esa fecha ni devueltas para reintentar.";
            else if (_todas.Count > 0 && Aviso.StartsWith("No hay facturas", StringComparison.Ordinal)) Aviso = "";
        }
        catch (Exception ex)
        {
            Aviso = FallosFacturacion.Leer(ex, "leer las facturas");
        }
    }

    private void Filtrar()
    {
        Candidatas.Clear();
        foreach (var c in _todas.Where(c => c.Contiene(_texto))) Candidatas.Add(c);
        Cambio();
    }

    private void Cambio() => Avisar(nameof(Resumen));

    private void SeleccionarGirables()
    {
        foreach (var c in Candidatas) c.Marcado = c.Girable;
    }

    private static string Linea(FilaCandidataSepaVM c) => $"{c.Factura} · {c.Fecha} · {c.Cliente} · {c.TextoImporte}";

    /// <summary>«Esta factura ya se ha cobrado»: las seleccionadas dejan de proponerse aquí y en la conciliación N43, sin asiento.</summary>
    private async Task MarcarCobradasAsync()
    {
        var sel = Candidatas.Where(c => c.Marcado && !c.MarcadaCobrada).ToList();
        if (sel.Count == 0) return;
        if (_modulo.Dialogos.Preguntar("Esta factura ya se ha cobrado",
                $"Se {(sel.Count == 1 ? "marca" : "marcan")} como {(sel.Count == 1 ? "cobrada" : "cobradas")} {Formatos.Plural(sel.Count, "factura", "facturas")} por {Formatos.Importe(sel.Sum(c => c.Importe))}. " +
                "No se hace ningún asiento: solo dejan de proponerse en las remesas y en la conciliación N43. Se deshace con «Ver las marcadas como cobradas» › «Quitar la marca de cobrada».",
                sel.Select(Linea).ToList(), new OpcionMensaje("Marcar como cobradas", "Las quita de la lista de pendientes", Principal: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0) return;
        Ocupado = true;
        try
        {
            var r = await _servicio.MarcarCobradasAsync(Sociedad, sel.Select(c => c.IdFactura).ToList(), _modulo.Servicios.Actor);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido marcarlas como cobradas", r.Errores); return; }
            _modulo.Avisar($"{Formatos.Plural(r.Valor, "factura marcada", "facturas marcadas")} como cobradas.");
            await ProponerAsync();
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>«Quitar la marca de cobrada»: las seleccionadas vuelven a estar pendientes de cobro.</summary>
    private async Task QuitarMarcaCobradaAsync()
    {
        var sel = Candidatas.Where(c => c.Marcado && c.MarcadaCobrada).ToList();
        if (sel.Count == 0) return;
        Ocupado = true;
        try
        {
            var n = await _servicio.QuitarMarcaCobradaAsync(sel.Select(c => c.IdFactura).ToList());
            _modulo.Avisar($"{Formatos.Plural(n, "factura vuelve", "facturas vuelven")} a estar pendientes de cobro.");
            await ProponerAsync();
        }
        finally
        {
            Ocupado = false;
        }
    }

    private PeticionRemesaSepa Peticion() =>
        new(_idBorrador, CuentaElegida!.Id, LeerFecha(_fechaCargo) ?? DateTime.Today, Marcadas.Select(c => c.IdFactura).ToList());

    private async Task GenerarAsync()
    {
        if (CuentaElegida is null || LeerFecha(_fechaCargo) is not { } cargo) return;
        var m = Marcadas;
        if (FaltaAcreedor is { } falta)
        {
            _modulo.Dialogos.Preguntar("Faltan datos del acreedor", falta, null, AvisoErrores.Entendido);
            return;
        }
        var total = m.Sum(c => c.Importe);
        var detalles = new List<string>
        {
            $"Acreedor: {_modulo.Servicios.RazonSocial} · {Identificador}",
            $"Cuenta de cobro: {CuentaElegida.Texto}",
            $"Fecha de cargo: {Formatos.Fecha(cargo)}",
            $"Recibos: {m.Count} · total {Formatos.Importe(total)}",
            "Esquema: SEPA Core, secuencia recurrente (RCUR), un bloque con una sola fecha de cargo; cada recibo lleva su número de factura como concepto.",
            "Al generar, las facturas quedan en esta remesa y no se ofrecen en otra. Si te equivocas, «Volver a borrador» las libera mientras no se haya cargado.",
        };
        var fuera = _todas.Where(c => c.Marcado && !c.Girable).ToList();
        if (fuera.Count > 0)
        {
            detalles.Add($"Quedan fuera {Formatos.Plural(fuera.Count, "factura seleccionada que no se puede girar", "facturas seleccionadas que no se pueden girar")}:");
            detalles.AddRange(fuera.Select(c => $"{Linea(c)} — {c.Datos.Bloqueo}"));
        }
        if (_modulo.Dialogos.Preguntar("Generar la remesa", $"Se va a generar el fichero XML con {Formatos.Plural(m.Count, "recibo", "recibos")} por {Formatos.Importe(total)}.", detalles,
                new OpcionMensaje("Generar y guardar…", "Genera la remesa y pide dónde guardar el fichero XML", Principal: true),
                new OpcionMensaje("Cancelar", "Vuelve a la lista sin generar nada", Cancelar: true)) != 0) return;
        var carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Remesas SEPA");
        var nombre = FicheroPain008.NombreFichero(_idBorrador is null ? await _servicio.NumeroPropuestoAsync(Sociedad) : _numeroBorrador);
        var ruta = _modulo.Dialogos.PedirRutaGuardar("Guardar el fichero de la remesa", carpeta, nombre, "Fichero XML SEPA (*.xml)|*.xml");
        if (ruta is null) return;
        Ocupado = true;
        try
        {
            var r = await _servicio.GenerarAsync(Sociedad, Peticion(), ruta, _modulo.Servicios.Actor);
            if (!r.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores("No he podido generar la remesa", r.Errores);
                await ProponerAsync();
                return;
            }
            _modulo.Avisar(r.Valor.Texto + $" Fichero: {r.Valor.Fichero}");
            _idBorrador = null;
            Avisar(nameof(TituloNueva));
            await ProponerAsync();
            Pagina = 1;
            await CargarRemesasAsync(r.Valor.Id);
        }
        finally
        {
            Ocupado = false;
        }
    }

    private async Task GuardarBorradorAsync()
    {
        if (CuentaElegida is null) return;
        Ocupado = true;
        try
        {
            var r = await _servicio.GuardarBorradorAsync(Sociedad, Peticion(), _modulo.Servicios.Actor);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido guardar el borrador", r.Errores); return; }
            _idBorrador = r.Valor.Id;
            _numeroBorrador = r.Valor.Numero;
            Avisar(nameof(TituloNueva));
            _modulo.Avisar(r.Valor.Texto + " Sale en «Remesas» › Borradores.");
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>«Cargar mandatos…»: crea de una vez el mandato de los clientes SEPA que no lo tienen, con lo que se sabe de cada uno.</summary>
    private async Task CargarMandatosAsync()
    {
        if (_mandatos is null) return;
        var propuestos = await _mandatos.ProponerInicialesAsync(Sociedad);
        if (propuestos.Count == 0)
        {
            _modulo.Dialogos.Preguntar("Cargar mandatos", "Todos los clientes SEPA con IBAN de esta empresa ya tienen su mandato guardado.", null, AvisoErrores.Entendido);
            return;
        }
        var detalles = propuestos.Select(p => $"{p.Cliente} · referencia {p.Referencia} · {Ibanes.Enmascarar(p.Iban)} · firma " +
            (p.FechaFirma is { } f ? $"{Formatos.Fecha(f)} ({ValoresMandatoSepa.TextoOrigen(p.OrigenFechaFirma)})" : "sin fecha (no se podrá girar hasta escribirla)")).ToList();
        if (_modulo.Dialogos.Preguntar("Cargar mandatos",
                $"Se van a guardar {Formatos.Plural(propuestos.Count, "mandato", "mandatos")} de los clientes SEPA que aún no lo tienen: la referencia es su subcuenta, el IBAN el de su ficha y la fecha de firma la del contrato o, si no, la de su primera factura SEPA (estimada). Se corrigen después en la ficha de cada cliente.",
                detalles, new OpcionMensaje("Guardar los mandatos", "Guarda todos los mandatos de la lista", Principal: true),
                new OpcionMensaje("Cancelar", "No guarda nada", Cancelar: true)) != 0) return;
        Ocupado = true;
        try
        {
            var r = await _mandatos.CrearInicialesAsync(Sociedad, propuestos, _modulo.Servicios.Actor);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido guardar los mandatos", r.Errores); return; }
            _modulo.Avisar($"{Formatos.Plural(r.Valor, "mandato guardado", "mandatos guardados")}.");
            await ProponerAsync();
        }
        finally
        {
            Ocupado = false;
        }
    }

    // ---------- remesas ----------

    private List<FilaRemesaSepaVM> _remesas = [];
    private VistaRemesasSepa _vistaElegida;
    private FilaRemesaSepaVM? _remesaActiva;
    private FilaReciboSepaVM? _reciboActivo;

    public ObservableCollection<VistaRemesasSepa> Vistas { get; }
    public VistaRemesasSepa VistaElegida { get => _vistaElegida; set { if (value is not null && Fijar(ref _vistaElegida, value)) FiltrarRemesas(); } }
    public ObservableCollection<FilaRemesaSepaVM> Remesas { get; } = [];
    public ObservableCollection<FilaReciboSepaVM> Recibos { get; } = [];
    private List<FilaReciboSepaVM> RecibosElegidos => Recibos.Where(r => r.Marcado).ToList();
    public string PieRemesas => $"Remesas: {Remesas.Count} · importe {Formatos.Importe(Remesas.Sum(r => r.Importe))}";

    public FilaRemesaSepaVM? RemesaActiva
    {
        get => _remesaActiva;
        set { if (Fijar(ref _remesaActiva, value)) { Avisar(nameof(HayRemesa), nameof(DetalleTitulo), nameof(DetalleEstado), nameof(DetalleSubtitulo)); _ = CargarRecibosAsync(); } }
    }
    public FilaReciboSepaVM? ReciboActivo { get => _reciboActivo; set => Fijar(ref _reciboActivo, value); }
    public bool HayRemesa => _remesaActiva is not null;
    public string DetalleTitulo => _remesaActiva is { } r ? $"{r.Numero} · {r.TextoImporte}" : "";
    public string DetalleEstado => _remesaActiva?.Estado ?? "";
    public string DetalleSubtitulo => _remesaActiva is { } r
        ? $"Cargo el {r.Cargo} en {r.Cuenta}" + (r.Datos.Fichero is { } f ? $" · fichero {Path.GetFileName(f)}" : "") + (r.Datos.LineaN43 is int l ? $" · casada con la línea N43 {l}" : "")
        : "";

    public ICommand RefrescarCommand { get; }
    public ICommand EnviadaCommand { get; }
    public ICommand VolverBorradorCommand { get; }
    public ICommand ContinuarBorradorCommand { get; }
    public ICommand BorrarBorradorCommand { get; }
    public ICommand GuardarFicheroCommand { get; }
    public ICommand VerFicheroCommand { get; }
    public ICommand AbrirFacturaReciboCommand { get; }
    public ICommand MarcarDevueltoReciboCommand { get; }
    public ICommand DeshacerDevolucionReciboCommand { get; }

    public async Task CargarRemesasAsync(int? activar = null)
    {
        try
        {
            var id = activar ?? _remesaActiva?.Id;
            _remesas = (await _servicio.ListarAsync(Sociedad)).Select(r => new FilaRemesaSepaVM(r)).ToList();
            for (var i = 0; i < Vistas.Count; i++)
            {
                var v = Vistas[i];
                var ys = _remesas.Where(r => v.Estado is null || r.Datos.Estado == v.Estado).ToList();
                Vistas[i] = v with { Cuenta = ys.Count.ToString(Formatos.Cultura) };
            }
            _vistaElegida = Vistas.FirstOrDefault(v => v.Estado == _vistaElegida.Estado) ?? Vistas[0];
            Avisar(nameof(VistaElegida));
            FiltrarRemesas(id);
        }
        catch (Exception ex)
        {
            _modulo.Avisar(FallosFacturacion.Leer(ex, "leer las remesas"));
        }
    }

    private void FiltrarRemesas(int? activar = null)
    {
        var id = activar ?? _remesaActiva?.Id;
        Remesas.Clear();
        foreach (var r in _remesas.Where(r => _vistaElegida.Estado is null || r.Datos.Estado == _vistaElegida.Estado)) Remesas.Add(r);
        RemesaActiva = Remesas.FirstOrDefault(r => r.Id == id) ?? Remesas.FirstOrDefault();
        Avisar(nameof(PieRemesas));
    }

    private async Task CargarRecibosAsync()
    {
        Recibos.Clear();
        if (_remesaActiva is not { } r) return;
        foreach (var x in await _servicio.RecibosAsync(Sociedad, r.Id))
            if (_remesaActiva?.Id == r.Id) Recibos.Add(new FilaReciboSepaVM(x));
    }

    private async Task AccionAsync(Func<FilaRemesaSepaVM, Task<Resultado>> accion, string hecho)
    {
        if (RemesaActiva is not { } r) return;
        var res = await accion(r);
        if (!res.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No se ha podido hacer", res.Errores); return; }
        _modulo.Avisar($"Remesa {r.Numero} {hecho}.");
        await CargarRemesasAsync(r.Id);
    }

    private async Task VolverABorradorAsync()
    {
        if (RemesaActiva is not { } r) return;
        if (_modulo.Dialogos.Preguntar("Volver a borrador",
                $"La remesa {r.Numero} vuelve a borrador y sus facturas se pueden poner en otra remesa. " +
                (r.Datos.Estado == EstadosRemesaSepa.Enviada ? "Si ya la subiste al banco, anúlala también allí antes: si no, el banco cargará los recibos igual." : "El fichero que guardaste deja de valer: no lo subas al banco."),
                null, new OpcionMensaje("Volver a borrador", "Deja la remesa como borrador", Principal: true, Peligro: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0) return;
        await AccionAsync(x => _servicio.VolverABorradorAsync(Sociedad, x.Id, _modulo.Servicios.Actor), "vuelve a ser un borrador");
    }

    private async Task ContinuarBorradorAsync()
    {
        if (RemesaActiva is not { EsBorrador: true } r) return;
        _idBorrador = r.Id;
        _numeroBorrador = r.Numero;
        Pagina = 0;
        await PrepararAsync();
        _cuenta = Cuentas.FirstOrDefault(c => c.Id == r.Datos.IdCuentaBancaria) ?? _cuenta;
        _fechaCargo = Formatos.Fecha(r.Datos.FechaCargo);
        _todas = [];
        ComprobarPlazo();
        Avisar(nameof(CuentaElegida), nameof(FechaCargo), nameof(TituloNueva));
        await ProponerAsync();
    }

    private async Task BorrarBorradorAsync()
    {
        if (RemesaActiva is not { EsBorrador: true } r) return;
        if (_modulo.Dialogos.Preguntar("Borrar el borrador", $"Se borra el borrador {r.Numero} con su selección de facturas. Las facturas no cambian.", null,
                new OpcionMensaje("Borrar", "Borra el borrador", Principal: true, Peligro: true), new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true)) != 0) return;
        await AccionAsync(x => _servicio.BorrarBorradorAsync(Sociedad, x.Id), "borrada");
        if (_idBorrador == r.Id) { _idBorrador = null; Avisar(nameof(TituloNueva)); }
    }

    private async Task GuardarFicheroAsync()
    {
        if (RemesaActiva is not { EsBorrador: false } r) return;
        var carpeta = r.Datos.Fichero is { } f && Path.GetDirectoryName(f) is { Length: > 0 } d ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Remesas SEPA");
        var ruta = _modulo.Dialogos.PedirRutaGuardar("Guardar otra vez el fichero de la remesa", carpeta, FicheroPain008.NombreFichero(r.Numero), "Fichero XML SEPA (*.xml)|*.xml");
        if (ruta is null) return;
        var res = await _servicio.GuardarFicheroAsync(Sociedad, r.Id, ruta, _modulo.Servicios.Actor);
        if (!res.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido guardar el fichero", res.Errores); return; }
        _modulo.Avisar(res.Valor.Texto);
        await CargarRemesasAsync(r.Id);
    }

    // ---------- recibos devueltos ----------

    private List<FilaDevueltoSepaVM> _devueltos = [];
    private VistaDevueltosSepa _vistaDevueltos;
    private FilaDevueltoSepaVM? _devueltoActivo;

    public ObservableCollection<VistaDevueltosSepa> VistasDevueltos { get; }
    public VistaDevueltosSepa VistaDevueltos { get => _vistaDevueltos; set { if (value is not null && Fijar(ref _vistaDevueltos, value)) FiltrarDevueltos(); } }
    public ObservableCollection<FilaDevueltoSepaVM> Devueltos { get; } = [];
    private List<FilaDevueltoSepaVM> DevueltosElegidos => Devueltos.Where(d => d.Marcado).ToList();
    public string PieDevueltos => $"Recibos: {Devueltos.Count} · importe {Formatos.Importe(Devueltos.Sum(d => d.Importe))}";
    /// <summary>Título de la pestaña: con cuántos están por decidir.</summary>
    public string TituloDevueltos => _devueltos.Count(d => d.PorDecidir) is var n and > 0 ? $"Recibos devueltos ({n})" : "Recibos devueltos";

    public FilaDevueltoSepaVM? DevueltoActivo
    {
        get => _devueltoActivo;
        set { if (Fijar(ref _devueltoActivo, value)) Avisar(nameof(HayDevuelto), nameof(DevueltoTitulo), nameof(DevueltoDatos), nameof(DevueltoConsejo), nameof(DevueltoN43)); }
    }
    public bool HayDevuelto => _devueltoActivo is not null;
    public string DevueltoTitulo => _devueltoActivo is { } d ? $"{d.Factura} · {d.Cliente} · {d.TextoImporte}" : "";
    public string DevueltoDatos => _devueltoActivo is { } d
        ? $"Remesa {d.Remesa} (intento {d.Intento}) · devuelto el {d.Devuelto} · llegó por: {d.Origen} · mandato {d.Datos.ReferenciaMandato} · {Ibanes.Agrupar(d.Datos.Iban)} · recibo {d.Datos.Identificador}"
        : "";
    public string DevueltoConsejo => _devueltoActivo is { } d
        ? $"{d.Motivo}. {d.Datos.DatosMotivo?.Consejo ?? "El banco no ha dicho el motivo: consúltalo con el cliente antes de reintentar."} Ahora: {d.QueSeHace}."
        : "";
    public string DevueltoN43 => _devueltoActivo is not { } d ? ""
        : d.Datos.LineaN43Devolucion is int l ? $"La línea N43 de la devolución (línea {l}) ya está conciliada: la factura ha vuelto a quedar pendiente de cobro en la 430 del cliente."
        : d.Datos.FaltaN43 ? "Aún no se ha conciliado la línea N43 de la devolución. Al conciliarla en Líneas N43 («Conciliar facturas devueltas…»), este recibo saldrá ya elegido y se hará el asiento. Si vuelves a girar la factura, concilia esa línea antes de explotar la remesa nueva."
        : "El banco abonó la remesa sin este recibo: no habrá línea de devolución.";

    public ICommand ImportarDevolucionesCommand { get; }
    public ICommand MarcarDevolucionCommand { get; }
    public ICommand ReintentarCommand { get; }
    public ICommand OtraViaCommand { get; }
    public ICommand QuitarDecisionCommand { get; }
    public ICommand DeshacerDevolucionCommand { get; }
    public ICommand AbrirFichaDevueltoCommand { get; }
    public ICommand AbrirFacturaDevueltoCommand { get; }
    public ICommand AvisarClienteCommand { get; }

    /// <summary>
    /// «Avisar al cliente…» (integraciones/whatsapp E4b): el aviso del recibo devuelto, cada uno por el canal de su cliente («Avisos por» de su
    /// ficha): por WhatsApp con la plantilla aviso_recibo_devuelto o por correo con el mismo texto; si prefiere WhatsApp pero no tiene móvil con la
    /// casilla o la sociedad no tiene WhatsApp, por correo, y se dice.
    /// </summary>
    private async Task AvisarClientesAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return;
        var ya = _devueltos.Count(d => ids.Contains(d.Id) && d.Datos.Aviso is not null);
        if (_modulo.Dialogos.Preguntar(ids.Count == 1 ? "Avisar al cliente del recibo devuelto" : $"Avisar a los clientes · {ids.Count} recibos devueltos",
                "Cada aviso va por el canal de «Avisos por» de la ficha del cliente (WhatsApp o correo) y le da la cuenta de la remesa por si prefiere pagar por transferencia." +
                (ya > 0 ? $" {Formatos.Plural(ya, "ya se ha avisado", "ya se han avisado")}: recibirá{(ya == 1 ? "" : "n")} otro aviso." : ""), null,
                new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true), new OpcionMensaje("Avisar", "Envía los avisos", Principal: true)) != 1) return;
        Ocupado = true;
        try
        {
            var (avisos, errores) = await _servicio.AvisosDevolucionAsync(Sociedad, ids);
            var fallos = errores.ToList();
            var notas = new List<string>();
            var porWhatsApp = avisos.Where(a => a.Canal.PorWhatsApp).ToList();
            var porCorreo = avisos.Except(porWhatsApp).ToList();
            var enviadosWhatsApp = 0;
            if (porWhatsApp.Count > 0 && (_modulo.WhatsApp is not { } wa || !await wa.DisponibleAsync()))
            {
                notas.Add($"{Formatos.Plural(porWhatsApp.Count, "cliente prefiere", "clientes prefieren")} WhatsApp, pero la sociedad no tiene WhatsApp activo: van por correo.");
                porCorreo.AddRange(porWhatsApp);
                porWhatsApp.Clear();
            }
            foreach (var a in porWhatsApp)
            {
                var envio = await _modulo.WhatsApp!.EnviarAvisoAsync(new ProConta.UI.Base.Envios.AvisoEnvio(a.Canal.IdTercero, ServicioRemesasSepa.PlantillaAvisoDevolucion,
                    a.Valores, ServicioRemesasSepa.OrigenAvisoDevolucion, a.IdRecibo));
                if (envio.EsCorrecto) enviadosWhatsApp++;
                else if (envio.Errores[0].Codigo == ProConta.UI.Base.Envios.IEnvioWhatsApp.ErrorSinMovil)
                {
                    notas.Add($"{a.Rotulo}: prefiere WhatsApp, pero ningún móvil activo tiene la casilla WhatsApp; va por correo.");
                    porCorreo.Add(a);
                }
                else fallos.AddRange(envio.Errores.Select(e => e with { RegistroAfectado = a.Rotulo }));
            }
            if (porCorreo.Count > 0)
            {
                if (_modulo.Correo is null)
                    fallos.Add(new Error("Correo.NoDisponible", $"{Formatos.Plural(porCorreo.Count, "aviso va", "avisos van")} por correo y el correo no está disponible.", null,
                        "Hace falta la cuenta de correo de la empresa.", "Configúrala en Configuración › Parámetros y tablas › Correo › Cuenta de correo."));
                else
                {
                    var lote = porCorreo.Select(a => new ProConta.Correo.PreparacionLote(a.Rotulo,
                        () => _servicio.PrepararCorreoDevolucionAsync(_modulo.Servicios.Trabajo.IdSociedadEjercicio, a))).ToList();
                    try { await _modulo.Correo.EnviarLoteAsync(_modulo.Servicios.Trabajo.IdSociedadEjercicio, "Avisos de recibos devueltos", "Recibos devueltos", lote); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        fallos.Add(ModuloFacturacion.ErrorEnvioCorreo(ex, "Ha fallado el envío de los avisos de recibos devueltos."));
                    }
                }
            }
            var hecho = enviadosWhatsApp > 0 ? $"{Formatos.Plural(enviadosWhatsApp, "aviso enviado", "avisos enviados")} por WhatsApp" : null;
            if (fallos.Count > 0) _modulo.Dialogos.MostrarErrores(hecho is null ? "No se han podido enviar los avisos" : $"{hecho}; otros no se han podido enviar", fallos);
            else if (notas.Count > 0)
                _modulo.Dialogos.Preguntar(hecho ?? "Avisos enviados por correo", "Algunos avisos han ido por correo:", notas, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
            else if (hecho is not null) _modulo.Avisar(hecho + ".");
            await CargarDevueltosAsync(ids);
        }
        catch (Exception ex)
        {
            _modulo.Avisar(FallosFacturacion.Leer(ex, "avisar a los clientes de los recibos devueltos"));
        }
        finally
        {
            Ocupado = false;
        }
    }

    public async Task CargarDevueltosAsync(IReadOnlyCollection<int>? elegir = null)
    {
        try
        {
            var antes = elegir ?? DevueltosElegidos.Select(d => d.Id).ToList();
            _devueltos = (await _servicio.DevueltosAsync(Sociedad)).Select(d => new FilaDevueltoSepaVM(d)).ToList();
            for (var i = 0; i < VistasDevueltos.Count; i++)
            {
                var v = VistasDevueltos[i];
                VistasDevueltos[i] = v with { Cuenta = _devueltos.Count(d => v.Incluye(d.Datos)).ToString(Formatos.Cultura) };
            }
            _vistaDevueltos = VistasDevueltos.FirstOrDefault(v => v.Clave == _vistaDevueltos.Clave) ?? VistasDevueltos[0];
            if (elegir is { Count: > 0 } && _devueltos.Where(d => elegir.Contains(d.Id)).ToList() is { Count: > 0 } nuevos && !nuevos.All(d => _vistaDevueltos.Incluye(d.Datos)))
                _vistaDevueltos = VistasDevueltos[^1];
            Avisar(nameof(VistaDevueltos), nameof(TituloDevueltos));
            FiltrarDevueltos(antes);
        }
        catch (Exception ex)
        {
            _modulo.Avisar(FallosFacturacion.Leer(ex, "leer los recibos devueltos"));
        }
    }

    private void FiltrarDevueltos(IReadOnlyCollection<int>? elegir = null)
    {
        var ids = elegir ?? DevueltosElegidos.Select(d => d.Id).ToList();
        Devueltos.Clear();
        foreach (var d in _devueltos.Where(d => _vistaDevueltos.Incluye(d.Datos)))
        {
            d.Marcado = ids.Contains(d.Id);
            Devueltos.Add(d);
        }
        DevueltoActivo = Devueltos.FirstOrDefault(d => d.Marcado) ?? Devueltos.FirstOrDefault();
        Avisar(nameof(PieDevueltos));
    }

    /// <summary>Marca como devueltos los recibos elegidos, pidiendo la fecha y el motivo. No hace asientos.</summary>
    private async Task MarcarDevueltosAsync(IReadOnlyList<(int Id, string Linea)> recibos)
    {
        if (recibos.Count == 0) return;
        if (_modulo.Dialogos.PedirDevolucion(recibos.Count == 1 ? "Marcar como devuelto" : $"Marcar como devueltos · {recibos.Count} recibos",
                "El banco ha devuelto estos recibos. Se puede marcar aunque aún no haya llegado el extracto N43 del mes.", recibos.Select(r => r.Linea).ToList(), DateTime.Today) is not { } d) return;
        Ocupado = true;
        try
        {
            var r = await _servicio.MarcarDevueltosAsync(Sociedad, recibos.Select(x => new DevolucionRecibo(x.Id, d.Fecha, d.Motivo)).ToList(), OrigenesDevolucionSepa.Manual);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido marcar la devolución", r.Errores); return; }
            _modulo.Avisar($"{Formatos.Plural(r.Valor, "recibo marcado", "recibos marcados")} como devueltos. Decide si se reintentan o se cobran por otra vía.");
            Pagina = 2;
            await CargarDevueltosAsync(recibos.Select(x => x.Id).ToList());
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>«Marcar una devolución…»: elige los recibos en las remesas emitidas y los marca.</summary>
    private async Task ElegirYMarcarDevolucionAsync()
    {
        var recibos = await _servicio.RecibosParaDevolverAsync(Sociedad);
        if (recibos.Count == 0)
        {
            _modulo.Dialogos.Preguntar("Marcar una devolución", "No hay recibos de remesas emitidas pendientes del cargo o cobrados.", null, AvisoErrores.Entendido);
            return;
        }
        if (_modulo.Dialogos.ElegirRecibosDevueltos(recibos) is not { Count: > 0 } ids) return;
        await MarcarDevueltosAsync(recibos.Where(r => ids.Contains(r.IdRecibo)).Select(r => (r.IdRecibo, $"{r.Factura} · {r.Cliente} · {Formatos.Importe(r.Importe)} (remesa {r.Remesa})")).ToList());
    }

    /// <summary>«Importar devoluciones…»: lee el fichero del banco, enseña con qué casa cada devolución y marca las que casan.</summary>
    private async Task ImportarDevolucionesAsync()
    {
        var ruta = _modulo.Dialogos.PedirRutaAbrir("Fichero de devoluciones del banco", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            "Fichero XML del banco (*.xml)|*.xml|Todos los ficheros (*.*)|*.*");
        if (ruta is null) return;
        byte[] contenido;
        try
        {
            contenido = await File.ReadAllBytesAsync(ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _modulo.Dialogos.Preguntar("No he podido leer el fichero", $"No he podido abrir {ruta}. {FallosFacturacion.CausaFichero(ex)} Ciérralo si lo tienes abierto en otro programa y vuelve a elegirlo.", null, AvisoErrores.Entendido);
            return;
        }
        var a = await _servicio.AnalizarDevolucionesAsync(Sociedad, contenido);
        if (!a.Fichero.Leido)
        {
            _modulo.Dialogos.Preguntar("Importar devoluciones", $"{Path.GetFileName(ruta)}: {a.Fichero.Error}", null, AvisoErrores.Entendido);
            return;
        }
        var detalles = a.Devoluciones.Select(d =>
            $"{d.Leida.Identificador} · {d.Factura ?? "—"} · {d.Cliente ?? "—"} · {(d.Leida.Importe is decimal i ? Formatos.Importe(i) : "sin importe")} · " +
            $"{(d.Leida.Fecha is DateTime f ? Formatos.Fecha(f) : "sin fecha")} · {MotivosDevolucionSepa.Buscar(d.Leida.Motivo)?.TextoCompleto ?? "sin motivo"} — {d.Resultado}").ToList();
        var marcar = a.AMarcar;
        var mensaje = $"{Path.GetFileName(ruta)} ({a.Fichero.Descripcion}): {Formatos.Plural(a.Devoluciones.Count, "devolución", "devoluciones")}; " +
            (marcar.Count == 0 ? "ninguna se puede marcar." : $"se {(marcar.Count == 1 ? "marcará" : "marcarán")} {Formatos.Plural(marcar.Count, "recibo", "recibos")} como devueltos. No se hace ningún asiento: lo hace la línea N43 de cada devolución, que después casará sola con estos recibos.");
        if (marcar.Count == 0)
        {
            _modulo.Dialogos.Preguntar("Importar devoluciones", mensaje, detalles, AvisoErrores.Entendido);
            return;
        }
        if (_modulo.Dialogos.Preguntar("Importar devoluciones", mensaje, detalles,
                new OpcionMensaje($"Marcar {Formatos.Plural(marcar.Count, "recibo", "recibos")}", "Marca como devueltos los recibos que casan", Principal: true),
                new OpcionMensaje("Cancelar", "No marca nada", Cancelar: true)) != 0) return;
        Ocupado = true;
        try
        {
            var hoy = DateTime.Today;
            var r = await _servicio.MarcarDevueltosAsync(Sociedad,
                marcar.Select(d => new DevolucionRecibo(d.IdRecibo!.Value, d.Leida.Fecha is DateTime f && f <= hoy ? f : hoy, d.Leida.Motivo ?? "MS03")).ToList(), OrigenesDevolucionSepa.Fichero);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido marcar las devoluciones", r.Errores); return; }
            _modulo.Avisar($"{Formatos.Plural(r.Valor, "recibo marcado", "recibos marcados")} como devueltos. Decide qué se hace con cada uno.");
            Pagina = 2;
            _vistaDevueltos = VistasDevueltos[0];
            await CargarDevueltosAsync(marcar.Select(d => d.IdRecibo!.Value).ToList());
        }
        finally
        {
            Ocupado = false;
        }
    }

    private async Task DeshacerDevolucionesAsync(IReadOnlyList<(int Id, string Linea)> recibos)
    {
        if (recibos.Count == 0) return;
        if (_modulo.Dialogos.Preguntar("Deshacer la devolución",
                $"{(recibos.Count == 1 ? "El recibo vuelve" : "Los recibos vuelven")} a estar pendientes del cargo (o cobrados, si su remesa ya se cargó con ellos).", recibos.Select(r => r.Linea).ToList(),
                new OpcionMensaje("Deshacer", "Quita la marca de devuelto", Principal: true), new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0) return;
        Ocupado = true;
        try
        {
            var r = await _servicio.DeshacerDevolucionesAsync(Sociedad, recibos.Select(x => x.Id).ToList());
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido deshacer la devolución", r.Errores); return; }
            _modulo.Avisar($"Deshecha la devolución de {Formatos.Plural(r.Valor, "recibo", "recibos")}.");
            if (Pagina == 1) await CargarRemesasAsync(); else await CargarDevueltosAsync([]);
        }
        finally
        {
            Ocupado = false;
        }
    }

    private async Task DecidirAsync(string? decision)
    {
        var sel = DevueltosElegidos;
        if (sel.Count == 0) return;
        if (decision == DecisionesDevolucionSepa.Reintentar && sel.Where(d => d.Datos.DatosMotivo is { Reintentable: false }).ToList() is { Count: > 0 } dudosos
            && _modulo.Dialogos.Preguntar("Reintentar en la próxima remesa",
                $"{Formatos.Plural(dudosos.Count, "recibo se devolvió", "recibos se devolvieron")} con un motivo que no se suele cobrar al reintentar.",
                dudosos.Select(d => $"{d.Linea} — {d.Motivo}: {d.Datos.DatosMotivo!.Consejo}").ToList(),
                new OpcionMensaje("Reintentar igualmente", "Saldrán en la próxima remesa", Principal: true), new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0) return;
        Ocupado = true;
        try
        {
            var r = await _servicio.DecidirAsync(Sociedad, sel.Select(d => d.Id).ToList(), decision);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No se ha podido hacer", r.Errores); return; }
            _modulo.Avisar(decision switch
            {
                DecisionesDevolucionSepa.Reintentar => $"{Formatos.Plural(r.Valor, "recibo saldrá", "recibos saldrán")} marcados en la próxima remesa.",
                DecisionesDevolucionSepa.OtraVia => $"{Formatos.Plural(r.Valor, "recibo sale", "recibos salen")} de las remesas: quedan pendientes de cobro en la 430 del cliente.",
                _ => $"{Formatos.Plural(r.Valor, "recibo vuelve", "recibos vuelven")} a estar por decidir.",
            });
            await CargarDevueltosAsync(sel.Select(d => d.Id).ToList());
        }
        finally
        {
            Ocupado = false;
        }
    }
}
