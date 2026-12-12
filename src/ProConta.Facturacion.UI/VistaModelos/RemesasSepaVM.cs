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

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Factura propuesta en «Nueva remesa». Entra en la remesa si su fila está seleccionada (clic, Ctrl y Shift, como en el resto del
/// programa; propietario 2026-12-12) y se puede girar; si no se puede, dice por qué y cómo se arregla.
/// </summary>
public sealed class FilaCandidataSepaVM(CandidataSepa c, Action alCambiar) : ModeloVista
{
    private bool _seleccionada = c.Marcada && c.Girable;

    public CandidataSepa Datos { get; } = c;
    public int IdFactura => Datos.Factura.IdFactura;
    public bool Girable => Datos.Girable;
    /// <summary>Fila seleccionada en la tabla (la vista la mantiene al día en los dos sentidos).</summary>
    public bool Seleccionada { get => _seleccionada; set { if (Fijar(ref _seleccionada, value)) alCambiar(); } }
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
        CobradaCommand = new ComandoDelegado(() => _ = MarcarCobradasAsync(), () => !_ocupado && Candidatas.Any(c => c.Seleccionada && !c.MarcadaCobrada));
        QuitarCobradaCommand = new ComandoDelegado(() => _ = QuitarMarcaCobradaAsync(), () => !_ocupado && Candidatas.Any(c => c.Seleccionada && c.MarcadaCobrada));
        AbrirFichaCommand = new ComandoDelegado(() => { if (CandidataActiva?.Datos.Factura.IdTercero is int t and > 0) _modulo.AbrirFichaTercero(t); }, () => CandidataActiva?.Datos.Factura.IdTercero > 0);
        AbrirFacturaCommand = new ComandoDelegado(() => { if (CandidataActiva is { } c) _modulo.AbrirFactura(c.IdFactura); }, () => CandidataActiva is not null);
        CargarMandatosCommand = new ComandoDelegado(() => _ = CargarMandatosAsync(), () => _mandatos is not null && !_ocupado);
        NuevaRemesaCommand = new ComandoDelegado(() => { _idBorrador = null; Pagina = 0; _ = PrepararAsync(); });

        RefrescarCommand = new ComandoDelegado(() => _ = CargarRemesasAsync());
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

    /// <summary>0: «Nueva remesa»; 1: «Remesas».</summary>
    public int Pagina { get => _pagina; set { if (Fijar(ref _pagina, value) && value == 1) _ = CargarRemesasAsync(); } }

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

    /// <summary>La vista sincroniza la selección de la tabla con <see cref="FilaCandidataSepaVM.Seleccionada"/> al recibirlo.</summary>
    public event Action? SeleccionCambiada;
    /// <summary>Mientras se rellena la tabla: los cambios de selección de la vista no se pasan a las filas.</summary>
    internal bool Sincronizando { get; private set; }

    public string TextoPlazo => _plazo is null ? "Escribe la fecha de cargo (dd/mm/aaaa)." : _plazo.Error is { } e ? $"{e.Mensaje} {e.AccionCorrectora}" : _plazo.Texto;
    public bool PlazoMal => _plazo?.Valida != true;
    public string Aviso { get => _aviso; private set => Fijar(ref _aviso, value); }

    private List<FilaCandidataSepaVM> Marcadas => _todas.Where(c => c.Marcada).ToList();
    public string Resumen
    {
        get
        {
            var m = Marcadas;
            var fuera = _todas.Count(c => c.Seleccionada && !c.Girable);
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
            Aviso = "No he podido leer los datos de la remesa: " + ex.Message;
        }
    }

    private static DateTime? LeerFecha(string texto) =>
        DateTime.TryParseExact(texto.Trim(), ["dd/MM/yyyy", "d/M/yyyy", "d/M/yy", "dd/MM/yy"], Es, DateTimeStyles.None, out var f) ? f.Date : null;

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
        var antes = _todas.ToDictionary(c => c.IdFactura, c => c.Seleccionada);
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
            Aviso = "No he podido leer las facturas: " + ex.Message;
        }
    }

    private void Filtrar()
    {
        Sincronizando = true;
        try
        {
            Candidatas.Clear();
            foreach (var c in _todas.Where(c => c.Contiene(_texto))) Candidatas.Add(c);
        }
        finally
        {
            Sincronizando = false;
        }
        SeleccionCambiada?.Invoke();
        Cambio();
    }

    private void Cambio() => Avisar(nameof(Resumen));

    private void SeleccionarGirables()
    {
        foreach (var c in Candidatas) c.Seleccionada = c.Girable;
        SeleccionCambiada?.Invoke();
    }

    private static string Linea(FilaCandidataSepaVM c) => $"{c.Factura} · {c.Fecha} · {c.Cliente} · {c.TextoImporte}";

    /// <summary>«Esta factura ya se ha cobrado»: las seleccionadas dejan de proponerse aquí y en la conciliación N43, sin asiento.</summary>
    private async Task MarcarCobradasAsync()
    {
        var sel = Candidatas.Where(c => c.Seleccionada && !c.MarcadaCobrada).ToList();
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
        var sel = Candidatas.Where(c => c.Seleccionada && c.MarcadaCobrada).ToList();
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
        var fuera = _todas.Where(c => c.Seleccionada && !c.Girable).ToList();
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
    private ReciboSepa? _reciboActivo;

    public ObservableCollection<VistaRemesasSepa> Vistas { get; }
    public VistaRemesasSepa VistaElegida { get => _vistaElegida; set { if (value is not null && Fijar(ref _vistaElegida, value)) FiltrarRemesas(); } }
    public ObservableCollection<FilaRemesaSepaVM> Remesas { get; } = [];
    public ObservableCollection<ReciboSepa> Recibos { get; } = [];
    public string PieRemesas => $"Remesas: {Remesas.Count} · importe {Formatos.Importe(Remesas.Sum(r => r.Importe))}";

    public FilaRemesaSepaVM? RemesaActiva
    {
        get => _remesaActiva;
        set { if (Fijar(ref _remesaActiva, value)) { Avisar(nameof(HayRemesa), nameof(DetalleTitulo), nameof(DetalleEstado), nameof(DetalleSubtitulo)); _ = CargarRecibosAsync(); } }
    }
    public ReciboSepa? ReciboActivo { get => _reciboActivo; set => Fijar(ref _reciboActivo, value); }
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
            _modulo.Avisar("No he podido leer las remesas: " + ex.Message);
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
            if (_remesaActiva?.Id == r.Id) Recibos.Add(x);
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
}
