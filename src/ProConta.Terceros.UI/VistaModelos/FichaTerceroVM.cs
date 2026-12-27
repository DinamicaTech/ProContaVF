using System.IO;
using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Geografia;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Contactos;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.Roles;
using ProConta.Terceros.UI.Logica;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>
/// Ficha del tercero en su pestaña (terceros/pantallas): cabecera con identidad, estado e insignias de roles; pestañas
/// Tercero (identidad, domicilios y contacto), Roles, Perfiles, Ventas, Cobros, Compras, Contabilidad, Notas, Documentos e Historial; barra al pie con
/// Guardar, Descartar y los cambios pendientes. Todo se guarda junto, en una transacción, con el repositorio del ente.
/// </summary>
public sealed partial class FichaTerceroVM : Observable, IPestanaTrabajo, INotifyDataErrorInfo, IEdicionEnCurso
{
    private readonly ModuloTerceros? _modulo;
    private Tercero _original;
    private object? _vista;
    private IReadOnlyList<ErrorFicha> _errores = [];
    private readonly HashSet<(object, string)> _tocados = new(new ComparadorTocado());
    private bool _intentoGuardar;
    private bool _cargando;
    private IReadOnlyList<Perfil> _catalogoPerfiles = [];

    internal FichaTerceroVM(ServiciosTerceros servicios, ModuloTerceros? modulo, IDialogos dialogos, int clave, long orden)
    {
        Servicios = servicios;
        _modulo = modulo;
        Dialogos = dialogos;
        Clave = clave;
        OrdenApertura = orden;
        _original = T = new Tercero();
        CuentaCliente = new CuentaRolVM(this, ClaseCuentaRol.Cliente);
        CuentaProveedor = new CuentaRolVM(this, ClaseCuentaRol.Proveedor);
        CuentaAcreedor = new CuentaRolVM(this, ClaseCuentaRol.Acreedor);
        CuentaRetencion = new CuentaRolVM(this, ClaseCuentaRol.Retencion);
        CuentaEmpleado = new CuentaRolVM(this, ClaseCuentaRol.Empleado);
        CuentaDividendos = new CuentaRolVM(this, ClaseCuentaRol.Dividendos);
        CuentaRetencionDividendos = new CuentaRolVM(this, ClaseCuentaRol.RetencionDividendos);

        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => !Guardando && Estado == EstadoVista.Contenido);
        DescartarCommand = new ComandoDelegado(PreguntarDescartar, () => TieneCambios && !Guardando);
        VerCambiosCommand = new ComandoDelegado(() => VerCambios = !VerCambios, () => TieneCambios);
        IrARolCommand = new ComandoDelegado(p => { PestanaActiva = (int)PestanaFicha.Roles; RolEnfocado?.Invoke(this, p as string ?? ""); });
        IrARolClienteCommand = new ComandoDelegado(() => IrARolCommand.Execute("cliente"));
        IrARolProveedorCommand = new ComandoDelegado(() => IrARolCommand.Execute("proveedor"));
        IrAErrorCommand = new ComandoDelegado(p => { if (p is ErrorResumen e) IrAError(e.Error); });
        ElegirTipoCommand = new ComandoDelegado(p => TipoPersonaTexto = p as string ?? "");
        AnadirDomicilioCommand = new ComandoDelegado(AnadirDomicilio);
        BuscarTerceroCommand = new ComandoDelegado(() => _modulo?.AbrirBuscador(), () => _modulo is not null);
        AnadirEmailCommand = new ComandoDelegado(() => AnadirDato(TipoDatoContacto.Email));
        MandatoSepaCommand = new ComandoDelegado(() => _ = MandatoSepaAsync(),
            () => _modulo?.HtmlAPdf is not null && Servicios.AcreedorSepa is not null && ClienteActivo && !string.IsNullOrWhiteSpace(T.Roles.Cliente?.Iban));
        EnviarWhatsAppCommand = new ComandoDelegado(p => { if (p is DatoContactoVM d) _ = EnviarWhatsAppAsync(d); },
            p => _modulo?.EnviarWhatsApp is not null && !T.EsNuevo && p is DatoContactoVM { EsEmail: false, WhatsApp: true } && !TieneCambios);
        EnviarEmailCommand = new ComandoDelegado(p => { if (p is DatoContactoVM d) _ = EnviarEmailAsync(d); },
            p => _modulo?.EnviarEmail is not null && p is DatoContactoVM { EsEmail: true } d && d.Valor.Trim() is { Length: > 2 } v && v.Contains('@') && !v.Contains(' '));
        AnadirTelefonoCommand = new ComandoDelegado(() => AnadirDato(TipoDatoContacto.Telefono));
        PasarEmailPrincipalCommand = new ComandoDelegado(PasarEmailPrincipal, () => MostrarEmailAntiguo);
        PasarTelefonoPrincipalCommand = new ComandoDelegado(PasarTelefonoPrincipal, () => MostrarTelefonoAntiguo && TelefonoAntiguoValido);
        AnadirGrupoCommand = new ComandoDelegado(AnadirGrupo);
        VincularPersonaCommand = new ComandoDelegado(() => Vincular(comoOrganizacion: true));
        VincularOrganizacionCommand = new ComandoDelegado(() => Vincular(comoOrganizacion: false));
        ActivarRolCommand = new ComandoDelegado(p => CambiarRol(p as string, true));
        DesactivarRolCommand = new ComandoDelegado(p => CambiarRol(p as string, false));
        AsignarPerfilesCommand = new ComandoDelegado(p => Asignar(Lista(p)));
        RetirarPerfilesCommand = new ComandoDelegado(p => Retirar(Lista(p)));
        NuevoPerfilCommand = new ComandoDelegado(() => _ = NuevoPerfilAsync());
        RecargarCommand = new ComandoDelegado(() => _ = CargarAsync(T.IdTercero));
        RecargarHistorialCommand = new ComandoDelegado(() => _ = CargarHistorialAsync());
    }

    internal ServiciosTerceros Servicios { get; }
    internal IDialogos Dialogos { get; }

    /// <summary>Tercero que se edita (copia de trabajo).</summary>
    internal Tercero T { get; private set; }

    /// <summary>IdTercero, o un número negativo mientras la ficha es nueva.</summary>
    public int Clave { get; private set; }
    public long OrdenApertura { get; }
    internal CatalogoGeografico? Geografia { get; private set; }
    internal string NombreSociedad => Servicios.NombreSociedad;
    internal int Ejercicio => Servicios.Contexto.Ejercicio;

    // ---------- carga ----------
    private EstadoVista _estado = EstadoVista.Cargando;
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    private string _tituloEstado = "Abriendo la ficha…", _mensajeEstado = "";
    public string TituloEstado { get => _tituloEstado; private set => Fijar(ref _tituloEstado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }

    /// <summary>Carga una ficha guardada.</summary>
    internal async Task CargarAsync(int idTercero)
    {
        Estado = EstadoVista.Cargando;
        TituloEstado = "Abriendo la ficha…";
        try
        {
            Geografia ??= await Servicios.Geografia();
            _catalogoPerfiles = await Servicios.Perfiles.ListarAsync();
            await CargarFormasPagoAsync();
            var t = await Servicios.Repositorio.ObtenerAsync(idTercero);
            if (t is null)
            {
                Estado = EstadoVista.Error;
                TituloEstado = "Este tercero ya no existe";
                MensajeEstado = $"No encuentro el tercero {idTercero}: puede que lo hayan borrado. Cierra esta pestaña y búscalo de nuevo en Terceros.";
                return;
            }
            t.CuentasRoles = await Servicios.Roles.IdentidadesAsync(idTercero, Servicios.Contexto.IdSociedad);
            t.Roles.Empleado = await Servicios.Roles.EmpleadoAsync(idTercero, Servicios.Contexto.IdSociedad);
            t.Roles.Socio = await Servicios.Roles.SocioAsync(idTercero, Servicios.Contexto.IdSociedad);
            await CargarOperadorAsync(idTercero);
            await MostrarAsync(t);
            await CargarMandatoSepaAsync();
        }
        catch (ExcepcionDatos ex)
        {
            Estado = EstadoVista.Error;
            TituloEstado = "No he podido abrir la ficha";
            MensajeEstado = ex.Error.TextoOperador();
        }
    }

    /// <summary>Prepara una ficha nueva, con el rol ya activado si se pide (botón «Nuevo» del buscador).</summary>
    internal async Task NuevaAsync(string? rol)
    {
        Geografia ??= await Servicios.Geografia();
        _catalogoPerfiles = await Servicios.Perfiles.ListarAsync();
        await CargarFormasPagoAsync();
        var t = new Tercero
        {
            TipoPersona = rol == "contacto" ? TipoPersona.Fisica : TipoPersona.Juridica,
            Pais = Paises.Espana,
            CuentasRoles = new CuentasRolesFicha(Servicios.Contexto.IdSociedad),
        };
        t.TipoIdentificacion = Identificaciones.Propuesto(t.TipoPersona);
        _rolNuevo = rol;
        _original = t.Clonar();
        switch (rol)
        {
            case "cliente": t.Roles.Cliente = new RolCliente(); break;
            case "proveedor": t.Roles.Proveedor = new RolProveedor(); break;
            case "contacto": t.Roles.Contacto = new RolContacto(); break;
        }
        await CargarOperadorAsync(null);
        T = t;
        _zonaManual = false;
        var zona = Nucleo.Identificacion.ZonasFiscales.Proponer(t.Nif, t.TipoIdentificacion, t.Pais, t.CodigoPostal);
        t.ZonaFiscal = zona?.Zona;
        _motivoZona = zona?.Motivo;
        Reconstruir();
        await ResolverCuentasAsync();
        Estado = EstadoVista.Contenido;
    }

    private string? _rolNuevo;

    private async Task MostrarAsync(Tercero t)
    {
        _cargando = true;
        _original = t;
        T = t.Clonar();
        // Una zona ya guardada se respeta; sin ella, se propone al tocar el NIF o el domicilio.
        _zonaManual = t.ZonaFiscal is not null;
        _motivoZona = null;
        _participacionTexto = null;
        _participacionesTexto = null;
        Clave = t.IdTercero;
        _tocados.Clear();
        _intentoGuardar = false;
        Reconstruir();
        await ResolverCuentasAsync();
        _cargando = false;
        Modificado();
        Estado = EstadoVista.Contenido;
        _ = ActualizarNominasAsync();
        ActualizarDocumentos();
        ActualizarTareas();
        _ = ActualizarWhatsAppAsync();
        OlvidarVentasYCompras();
        if (PestanaActiva == (int)PestanaFicha.Ventas) _ = ActualizarVentasAsync();
        if (PestanaActiva == (int)PestanaFicha.Cobros) _ = ActualizarCobrosAsync();
        if (PestanaActiva == (int)PestanaFicha.Compras) _ = ActualizarComprasAsync();
        if (_historialCargado) await CargarHistorialAsync();
    }

    private async Task ResolverCuentasAsync()
    {
        var c = T.EsNuevo ? new CuentasRolesTercero(null, null, null) : await Servicios.Roles.CuentasAsync(T.IdTercero, Servicios.Contexto);
        // La ficha puede tener una identidad aún sin guardar (recién elegida): se resuelve igual.
        async Task<CuentaRol?> De(ClaseCuentaRol clase) =>
            T.CuentasRoles?.De(clase) is int id ? c.De(clase) is { } r && r.IdIdentidadContable == id ? r : await Servicios.Roles.ResolverAsync(clase, id, Servicios.Contexto) : null;
        CuentaCliente.Cargar(await De(ClaseCuentaRol.Cliente));
        CuentaProveedor.Cargar(await De(ClaseCuentaRol.Proveedor));
        CuentaAcreedor.Cargar(await De(ClaseCuentaRol.Acreedor));
        CuentaRetencion.Cargar(await De(ClaseCuentaRol.Retencion));
        CuentaEmpleado.Cargar(await De(ClaseCuentaRol.Empleado));
        CuentaDividendos.Cargar(await De(ClaseCuentaRol.Dividendos));
        CuentaRetencionDividendos.Cargar(await De(ClaseCuentaRol.RetencionDividendos));
        ActualizarMayor();
    }

    // ---------- pestaña Contabilidad: el Mayor embebido (contabilidad/mayor) ----------
    private object? _mayor;
    private string? _cuentasMayor;

    /// <summary>
    /// Mayor de las subcuentas del tercero (las de todos sus roles: cliente y su retención, proveedor, acreedor, empleado, dividendos y
    /// retención de dividendos): el mismo control que Contabilidad › Mayor, con esas subcuentas en el panel de la izquierda.
    /// </summary>
    public object? MayorContabilidad => _mayor;
    public bool HayMayor => _mayor is not null;
    public string TituloSinMayor => _modulo?.MayorEmbebido is null ? "El Mayor no está disponible aquí" : "Este tercero no tiene cuentas contables";
    public string MensajeSinMayor => _modulo?.MayorEmbebido is null
        ? "Abre la ficha desde el programa para ver el Mayor de sus cuentas."
        : "Asígnale sus subcuentas en la pestaña Roles (cliente, proveedor, acreedor, empleado o socio) y guarda la ficha: aquí verás su mayor, una a una o varias fusionadas.";

    /// <summary>Crea (o rehace si cambian sus cuentas) el Mayor embebido; sus datos se leen al abrir la pestaña.</summary>
    private void ActualizarMayor()
    {
        if (_modulo?.MayorEmbebido is not { } crear) return;
        var cuentas = SubcuentasMayor();
        var clave = string.Join("|", cuentas.Select(c => c.Codigo + ":" + c.Papel));
        if (clave == _cuentasMayor) return;
        _cuentasMayor = clave;
        _mayor = cuentas.Count == 0 ? null : crear(cuentas);
        Avisar(nameof(MayorContabilidad), nameof(HayMayor), nameof(TituloSinMayor), nameof(MensajeSinMayor));
    }

    /// <summary>Subcuentas asignadas a los roles del tercero, en el orden de la pestaña Roles y con su papel (terceros/pantallas 2026-11-23).</summary>
    public IReadOnlyList<(string Codigo, string Papel)> SubcuentasMayor() =>
    [
        .. new (CuentaRolVM Cuenta, string Papel)[]
        {
            (CuentaCliente, "Cliente"), (CuentaRetencion, "Retención del cliente"), (CuentaProveedor, "Proveedor"), (CuentaAcreedor, "Acreedor"),
            (CuentaEmpleado, "Empleado"), (CuentaDividendos, "Dividendos"), (CuentaRetencionDividendos, "Retención dividendos"),
        }.Where(x => x.Cuenta.Codigo.Length > 0).Select(x => (x.Cuenta.Codigo, x.Papel)),
    ];

    // ---------- pestaña Documentos (documentos 2026-11-18): el panel común del gestor documental, vinculado a este tercero ----------
    private object? _documentos;
    private int _documentosDe;

    /// <summary>Contenido de la pestaña Documentos (lo crea el gestor documental); null en una ficha nueva o sin gestor.</summary>
    public object? PanelDocumentos => _documentos;
    public bool HayDocumentos => _documentos is not null;

    private void ActualizarDocumentos()
    {
        if (_modulo?.DocumentosEmbebidos is not { } crear || T.EsNuevo || T.IdTercero == _documentosDe) return;
        _documentosDe = T.IdTercero;
        try { _documentos = crear(T.IdTercero, string.IsNullOrWhiteSpace(T.NombreCalculado()) ? $"Tercero {T.IdTercero}" : T.NombreCalculado()); }
        catch { _documentos = null; }
        Avisar(nameof(PanelDocumentos), nameof(HayDocumentos));
    }

    // ---------- pestaña Tareas (tareas 2026-12-15): los recordatorios vinculados a este tercero ----------
    private System.Windows.FrameworkElement? _tareas;
    private int _tareasDe;

    /// <summary>Contenido de la pestaña Tareas; null en una ficha nueva.</summary>
    public System.Windows.FrameworkElement? PanelTareas => _tareas;
    public bool HayTareas => _tareas is not null;

    private void ActualizarTareas()
    {
        if (_modulo?.TareasEmbebidas is not { } crear || T.EsNuevo || T.IdTercero == _tareasDe) return;
        _tareasDe = T.IdTercero;
        _tareas = crear(T.IdTercero, string.IsNullOrWhiteSpace(T.NombreCalculado()) ? $"Tercero {T.IdTercero}" : T.NombreCalculado());
        Avisar(nameof(PanelTareas), nameof(HayTareas));
    }

    // ---------- pestaña WhatsApp (integraciones/whatsapp E2): historial de mensajes con el tercero en la sociedad de trabajo ----------
    private System.Windows.FrameworkElement? _whatsApp;
    private int _whatsAppDe;
    private bool _hayWhatsApp;

    /// <summary>Hay conexión de WhatsApp activa en la sociedad de trabajo: se ven la pestaña y el botón de enviar.</summary>
    public bool HayWhatsApp => _hayWhatsApp;

    /// <summary>Contenido de la pestaña WhatsApp (lo crea el módulo de WhatsApp); null en una ficha nueva.</summary>
    public System.Windows.FrameworkElement? PanelWhatsApp => _whatsApp;
    public bool HayPanelWhatsApp => _whatsApp is not null;

    private async Task ActualizarWhatsAppAsync()
    {
        try { _hayWhatsApp = _modulo?.WhatsAppDisponible is { } disponible && await disponible(); }
        catch { _hayWhatsApp = false; }
        Avisar(nameof(HayWhatsApp));
        if (!HayWhatsApp || _modulo?.WhatsAppEmbebido is not { } crear || T.EsNuevo || T.IdTercero == _whatsAppDe) return;
        _whatsAppDe = T.IdTercero;
        _whatsApp = crear(T.IdTercero, string.IsNullOrWhiteSpace(T.NombreCalculado()) ? $"Tercero {T.IdTercero}" : T.NombreCalculado());
        Avisar(nameof(PanelWhatsApp), nameof(HayPanelWhatsApp));
    }

    public string AyudaEnviarWhatsApp => _modulo?.EnviarWhatsApp is null
        ? "Enviar WhatsApp no está disponible en esta pantalla."
        : T.EsNuevo || TieneCambios
            ? "Guarda primero la ficha: el WhatsApp se envía a los móviles ya guardados con la casilla WhatsApp"
            : "Envía a este móvil un WhatsApp con una plantilla aprobada por Meta (marca antes la casilla WhatsApp si el titular lo ha aceptado)";

    /// <summary>Botón «Enviar WhatsApp» de un móvil: abre la ventana de envío con una plantilla.</summary>
    public System.Windows.Input.ICommand EnviarWhatsAppCommand { get; }

    private async Task EnviarWhatsAppAsync(DatoContactoVM d)
    {
        if (_modulo?.EnviarWhatsApp is not { } enviar) return;
        try
        {
            await enviar(T.IdTercero, Titulo, d.Valor.Trim());
        }
        catch (Exception ex)
        {
            MostrarError("No he podido abrir el envío de WhatsApp", ErrorDeExcepcion.Explicar(ex, "Terceros.AbrirWhatsApp",
                $"No he podido preparar el WhatsApp para {d.Valor.Trim()}.",
                "Puede que la conexión de WhatsApp de la sociedad falte o no esté bien configurada.",
                "Revisa la conexión en Configuración › Parámetros y tablas › Integraciones › «WhatsApp» y vuelve a pulsar el botón junto al móvil."));
        }
    }

    // ---------- pestaña Nóminas (nominas/pantallas): solo si el tercero es empleado de la sociedad activa ----------
    private object? _nominas;

    /// <summary>Contenido de la pestaña Nóminas (lo crea el módulo de nóminas); null si el tercero no es empleado de la sociedad.</summary>
    public object? NominasEmpleado => _nominas;
    public bool HayNominas => _nominas is not null;

    private async Task ActualizarNominasAsync()
    {
        if (_modulo?.NominasEmbebidas is not { } crear || T.EsNuevo) return;
        var id = T.IdTercero;
        object? vista;
        try { vista = await crear(id); }
        catch { vista = null; }
        if (T.IdTercero != id) return;
        _nominas = vista;
        Avisar(nameof(NominasEmpleado), nameof(HayNominas));
        if (_nominas is null && PestanaActiva == (int)PestanaFicha.Nominas) PestanaActiva = (int)PestanaFicha.Tercero;
    }

    // ---------- pestañas Ventas y Compras (terceros/pantallas 2026-12-01): se leen al abrirlas, no al abrir la ficha ----------
    private object? _ventas;
    private object? _compras;
    private int? _ventasDe;
    private int? _comprasDe;
    private bool _leyendoVentas;
    private bool _leyendoCompras;

    /// <summary>Contenido de la pestaña Ventas (lo crea facturación); null si el tercero no es cliente o aún no se ha leído.</summary>
    public object? VentasCliente => _ventas;
    public bool HayVentas => _ventas is not null;
    public EstadoVista EstadoSinVentas => _leyendoVentas ? EstadoVista.Cargando : EstadoVista.Vacio;
    public string TituloSinVentas => _leyendoVentas ? "Leyendo las ventas…"
        : T.EsNuevo ? "Guarda la ficha para ver sus ventas"
        : _modulo?.VentasEmbebidas is null ? "Ventas no está disponible en este puesto"
        : T.Roles.EsCliente ? "Guarda la ficha para ver sus ventas" : "Este tercero no es cliente";
    public string MensajeSinVentas => _leyendoVentas || T.EsNuevo || _modulo?.VentasEmbebidas is null || T.Roles.EsCliente ? ""
        : "Sus facturas emitidas y programadas aparecen aquí cuando tiene el rol Cliente. Dáselo en la pestaña Roles y guarda la ficha.";
    public string? AccionSinVentas => _leyendoVentas || T.EsNuevo || _modulo?.VentasEmbebidas is null || T.Roles.EsCliente ? null : "Ir a Roles";
    public ICommand IrARolClienteCommand { get; }

    /// <summary>Contenido de la pestaña Compras (lo crea compras); null si el tercero no es proveedor ni acreedor o aún no se ha leído.</summary>
    public object? ComprasProveedor => _compras;
    public bool HayCompras => _compras is not null;
    public EstadoVista EstadoSinCompras => _leyendoCompras ? EstadoVista.Cargando : EstadoVista.Vacio;
    public string TituloSinCompras => _leyendoCompras ? "Leyendo las compras…"
        : T.EsNuevo ? "Guarda la ficha para ver sus compras"
        : _modulo?.ComprasEmbebidas is null ? "Compras no está disponible en este puesto"
        : T.Roles.EsProveedor ? $"Este tercero no es proveedor de {NombreSociedad}" : "Este tercero no es proveedor ni acreedor";
    public string MensajeSinCompras => _leyendoCompras || T.EsNuevo || _modulo?.ComprasEmbebidas is null ? ""
        : "Sus facturas recibidas aparecen aquí cuando tiene el rol Proveedor (como proveedor o como acreedor). Dáselo en la pestaña Roles y guarda la ficha.";
    public string? AccionSinCompras => _leyendoCompras || T.EsNuevo || _modulo?.ComprasEmbebidas is null ? null : "Ir a Roles";
    public ICommand IrARolProveedorCommand { get; }

    /// <summary>Otra ficha o la misma recién guardada: las pestañas Ventas y Compras se vuelven a leer al abrirlas.</summary>
    private void OlvidarVentasYCompras()
    {
        _ventas = _compras = _cobros = null;
        _ventasDe = _comprasDe = _cobrosDe = null;
        AvisarVentas();
        AvisarCobros();
        AvisarCompras();
    }

    private void AvisarVentas() => Avisar(nameof(VentasCliente), nameof(HayVentas), nameof(EstadoSinVentas), nameof(TituloSinVentas), nameof(MensajeSinVentas), nameof(AccionSinVentas));
    private void AvisarCompras() => Avisar(nameof(ComprasProveedor), nameof(HayCompras), nameof(EstadoSinCompras), nameof(TituloSinCompras), nameof(MensajeSinCompras), nameof(AccionSinCompras));

    private string NombreTercero => string.IsNullOrWhiteSpace(T.NombreCalculado()) ? $"Tercero {T.IdTercero}" : T.NombreCalculado();

    private async Task ActualizarVentasAsync()
    {
        if (_modulo?.VentasEmbebidas is not { } crear || T.EsNuevo || _leyendoVentas || _ventasDe == T.IdTercero) { AvisarVentas(); return; }
        var id = T.IdTercero;
        _leyendoVentas = true;
        AvisarVentas();
        object? vista;
        try { vista = await crear(id, NombreTercero); }
        catch { vista = null; }
        _leyendoVentas = false;
        if (T.IdTercero == id)
        {
            _ventas = vista;
            _ventasDe = id;
        }
        AvisarVentas();
    }

    // ---------- pestaña Cobros (facturacion/cobros-cliente 2026-12-13): se lee al abrirla, como Ventas ----------
    private object? _cobros;
    private int? _cobrosDe;
    private bool _leyendoCobros;

    /// <summary>Contenido de la pestaña Cobros (lo crea facturación); null si el tercero no es cliente o aún no se ha leído.</summary>
    public object? CobrosCliente => _cobros;
    public bool HayCobros => _cobros is not null;
    public EstadoVista EstadoSinCobros => _leyendoCobros ? EstadoVista.Cargando : EstadoVista.Vacio;
    public string TituloSinCobros => _leyendoCobros ? "Leyendo los cobros…"
        : T.EsNuevo ? "Guarda la ficha para ver sus cobros"
        : _modulo?.CobrosEmbebidos is null ? "Cobros no está disponible en este puesto"
        : T.Roles.EsCliente ? "Guarda la ficha para ver sus cobros" : "Este tercero no es cliente";
    public string MensajeSinCobros => _leyendoCobros || T.EsNuevo || _modulo?.CobrosEmbebidos is null || T.Roles.EsCliente ? ""
        : "Sus cobros del banco y sus recibos SEPA aparecen aquí cuando tiene el rol Cliente. Dáselo en la pestaña Roles y guarda la ficha.";
    public string? AccionSinCobros => _leyendoCobros || T.EsNuevo || _modulo?.CobrosEmbebidos is null || T.Roles.EsCliente ? null : "Ir a Roles";

    private void AvisarCobros() => Avisar(nameof(CobrosCliente), nameof(HayCobros), nameof(EstadoSinCobros), nameof(TituloSinCobros), nameof(MensajeSinCobros), nameof(AccionSinCobros));

    private async Task ActualizarCobrosAsync()
    {
        if (_modulo?.CobrosEmbebidos is not { } crear || T.EsNuevo || _leyendoCobros || _cobrosDe == T.IdTercero) { AvisarCobros(); return; }
        var id = T.IdTercero;
        _leyendoCobros = true;
        AvisarCobros();
        object? vista;
        try { vista = await crear(id, NombreTercero); }
        catch { vista = null; }
        _leyendoCobros = false;
        if (T.IdTercero == id)
        {
            _cobros = vista;
            _cobrosDe = id;
        }
        AvisarCobros();
    }

    private async Task ActualizarComprasAsync()
    {
        if (_modulo?.ComprasEmbebidas is not { } crear || T.EsNuevo || _leyendoCompras || _comprasDe == T.IdTercero) { AvisarCompras(); return; }
        var id = T.IdTercero;
        _leyendoCompras = true;
        AvisarCompras();
        object? vista;
        try { vista = await crear(id, NombreTercero); }
        catch { vista = null; }
        _leyendoCompras = false;
        if (T.IdTercero == id)
        {
            _compras = vista;
            _comprasDe = id;
        }
        AvisarCompras();
    }

    /// <summary>Rehace las partes editables a partir de la copia de trabajo.</summary>
    private void Reconstruir()
    {
        OlvidarTextoNacimiento();
        Domicilios.Clear();
        Domicilios.Add(new DomicilioVM(this, T, null));
        foreach (var d in T.Domicilios) Domicilios.Add(new DomicilioVM(this, T, d));
        Grupos.Clear();
        foreach (var g in T.ContactosLibres) Grupos.Add(new GrupoContactoVM(this, g));
        RefrescarOpcionesGrupo();
        Emails.Clear();
        Telefonos.Clear();
        foreach (var d in T.DatosContacto) (d.Tipo == TipoDatoContacto.Email ? Emails : Telefonos).Add(new DatoContactoVM(this, d));
        Relaciones.Clear();
        foreach (var r in T.Relaciones) Relaciones.Add(new RelacionVM(this, r));
        RefrescarPerfiles();
        Avisar(string.Empty);
        Modificado();
    }

    // ---------- IPestanaTrabajo ----------
    public string Titulo
    {
        get
        {
            if (T.EsNuevo && string.IsNullOrWhiteSpace(T.NombreCalculado()))
                return _rolNuevo switch { "cliente" => "Nuevo cliente", "proveedor" => "Nuevo proveedor", "contacto" => "Nuevo contacto", _ => "Nuevo tercero" };
            if (T.TipoPersona == TipoPersona.Fisica)
                return string.Join(' ', new[] { T.NombrePersona, T.PrimerApellido }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
            var n = T.NombreCalculado();
            return string.IsNullOrWhiteSpace(n) ? $"Tercero {T.IdTercero}" : n;
        }
    }

    public string Ayuda => $"Ficha de {NombreCabecera}" + (TieneCambios ? $" · {TextoCambios}" : "") + (GuardadoFallido ? " · el último intento de guardar falló" : "");
    public string Icono => "user";
    public object Vista => _vista ??= new Vistas.VistaFicha { DataContext = this };

    private bool _guardadoFallido;
    public bool GuardadoFallido { get => _guardadoFallido; private set { if (Fijar(ref _guardadoFallido, value)) Avisar(nameof(Ayuda)); } }

    private IReadOnlyList<CambioFicha> _cambios = [];
    public IReadOnlyList<CambioFicha> Cambios { get => _cambios; private set => Fijar(ref _cambios, value); }
    public bool TieneCambios => _cambios.Count > 0 || _campoEnEdicion is not null;
    public string TextoCambios => Formatos.Plural(Math.Max(_cambios.Count, _campoEnEdicion is null ? 0 : 1), "cambio sin guardar", "cambios sin guardar");

    private string? _campoEnEdicion;

    /// <summary>Campo que se está escribiendo: cuenta como cambio desde la primera tecla (usabilidad/guardar-en-un-paso).</summary>
    public string? CampoEnEdicion
    {
        get => _campoEnEdicion;
        set
        {
            if (_campoEnEdicion == value) return;
            _campoEnEdicion = value;
            Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Ayuda));
        }
    }
    private bool _verCambios;
    public bool VerCambios { get => _verCambios; set => Fijar(ref _verCambios, value); }

    public IReadOnlyList<string> DescribirCambios() => _cambios.Select(c => c.ToString()).ToList();

    public void AlCerrar() => _modulo?.FichaCerrada(this);

    /// <summary>Descarta los cambios y vuelve a la ficha tal como se leyó.</summary>
    public void Descartar()
    {
        T = _original.Clonar();
        RestaurarOperador();
        _tocados.Clear();
        _intentoGuardar = false;
        GuardadoFallido = false;
        Resumen.Clear();
        Avisar(nameof(HayResumen));
        Reconstruir();
        _ = ResolverCuentasAsync();
    }

    private void PreguntarDescartar()
    {
        var opcion = Dialogos.Preguntar("Descartar los cambios",
            $"Vuelvo a dejar la ficha de {NombreCabecera} como estaba al abrirla y pierdes {TextoCambios.Replace(" sin guardar", "")}. No se puede deshacer.",
            DescribirCambios(),
            new OpcionMensaje("Seguir editando", "Conserva los cambios en la ficha", Principal: true, Cancelar: true),
            new OpcionMensaje("Descartar los cambios", "Pierde los cambios pendientes de esta ficha", Peligro: true));
        if (opcion == 1) Descartar();
    }

    // ---------- cabecera ----------
    public string NombreCabecera => T.EsNuevo && string.IsNullOrWhiteSpace(T.NombreCalculado()) ? Titulo : T.NombreCalculado() is { Length: > 0 } n ? n : T.Nombre;
    public string InicialesCabecera => Iniciales(NombreCabecera);
    public string TipoTexto => TiposPersona.Texto(T.TipoPersona);
    public bool Inactivo => !T.Activo;

    public string LineaDatos => string.Join(" · ", new[]
    {
        T.EsNuevo ? "Sin guardar" : $"IdTercero {T.IdTercero}",
        string.IsNullOrWhiteSpace(T.Nif) ? null : $"{Identificaciones.Etiqueta(T.TipoIdentificacion)} {T.Nif.Trim()}",
        string.Equals(T.NombreComercial?.Trim(), NombreCabecera.Trim(), StringComparison.OrdinalIgnoreCase) ? null : T.NombreComercial?.Trim(),
        T.Poblacion?.Trim(),
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public IReadOnlyList<InsigniaRol> Insignias => new[]
    {
        T.Roles.EsCliente ? new InsigniaRol("cliente", "Cliente", T.Roles.Cliente!.IdCliente?.ToString() ?? "nuevo", "Rol Cliente activo. Pulsa para ir a él en la pestaña Roles") : null,
        T.Roles.EsProveedor ? new InsigniaRol("proveedor", "Proveedor", T.Roles.Proveedor!.IdProveedor?.ToString() ?? "nuevo", "Rol Proveedor activo. Pulsa para ir a él en la pestaña Roles") : null,
        T.Roles.EsContacto ? new InsigniaRol("contacto", "Contacto", T.Roles.Contacto!.IdContacto?.ToString() ?? "nuevo", "Rol Contacto activo. Pulsa para ir a él en la pestaña Roles") : null,
        T.Roles.EsEmpleado ? new InsigniaRol("empleado", "Empleado", string.IsNullOrWhiteSpace(T.Roles.Empleado!.CodigoTrabajador) ? "sin código" : T.Roles.Empleado.CodigoTrabajador.Trim(),
            $"Empleado en {NombreSociedad}, con su código en la gestoría. Pulsa para ir al rol en la pestaña Roles") : null,
        T.Roles.EsSocio ? new InsigniaRol("socio", "Socio", T.Roles.Socio!.Participacion is decimal p ? $"{p.ToString("0.##", Formatos.Cultura)} %" : "sin %",
            $"Socio de {NombreSociedad}, con su participación en el capital. Pulsa para ir al rol en la pestaña Roles") : null,
        InsigniaOperador(),
    }.OfType<InsigniaRol>().ToList();

    /// <summary>Se ha pulsado una insignia: la vista lleva el foco al rol.</summary>
    public event EventHandler<string>? RolEnfocado;

    // ---------- pestañas ----------
    private int _pestana;
    public int PestanaActiva
    {
        get => _pestana;
        set
        {
            if (!Fijar(ref _pestana, value)) return;
            if (value == (int)PestanaFicha.Historial && !_historialCargado) _ = CargarHistorialAsync();
            if (value == (int)PestanaFicha.Ventas) _ = ActualizarVentasAsync();
            if (value == (int)PestanaFicha.Cobros) _ = ActualizarCobrosAsync();
            if (value == (int)PestanaFicha.Compras) _ = ActualizarComprasAsync();
        }
    }

    // ---------- identidad ----------
    public string TipoPersonaTexto
    {
        get => T.TipoPersona switch { TipoPersona.Fisica => "fisica", TipoPersona.Juridica => "juridica", TipoPersona.EntidadSinPersonalidad => "entidad", _ => "" };
        set
        {
            TipoPersona? nuevo = value switch { "fisica" => TipoPersona.Fisica, "juridica" => TipoPersona.Juridica, "entidad" => TipoPersona.EntidadSinPersonalidad, _ => T.TipoPersona };
            if (nuevo == T.TipoPersona) return;
            // Una ficha antigua sin clasificar conserva su nombre en el campo que corresponde al tipo elegido.
            if (T.TipoPersona is null && !string.IsNullOrWhiteSpace(T.Nombre))
            {
                if (nuevo == TipoPersona.Fisica && string.IsNullOrWhiteSpace(T.NombrePersona)) T.NombrePersona = T.Nombre.Trim();
                if (nuevo is TipoPersona.Juridica or TipoPersona.EntidadSinPersonalidad && string.IsNullOrWhiteSpace(T.RazonSocial)) T.RazonSocial = T.Nombre.Trim();
            }
            T.TipoPersona = nuevo;
            Avisar(nameof(NombrePersona), nameof(RazonSocial));
            Avisar(nameof(TipoPersonaTexto), nameof(EsFisica), nameof(EsOrganizacion), nameof(SinClasificar), nameof(EsParticular), nameof(EsEmpresa), nameof(EsEntidad));
            CambiadoAqui(nameof(TipoPersona));
        }
    }

    public bool EsParticular { get => T.TipoPersona == TipoPersona.Fisica; set { if (value) TipoPersonaTexto = "fisica"; } }
    public bool EsEmpresa { get => T.TipoPersona == TipoPersona.Juridica; set { if (value) TipoPersonaTexto = "juridica"; } }
    public bool EsEntidad { get => T.TipoPersona == TipoPersona.EntidadSinPersonalidad; set { if (value) TipoPersonaTexto = "entidad"; } }
    public bool EsFisica => T.TipoPersona == TipoPersona.Fisica;
    public bool EsOrganizacion => T.TipoPersona is TipoPersona.Juridica or TipoPersona.EntidadSinPersonalidad;
    public bool SinClasificar => T.TipoPersona is null;
    public string? NombreAntiguo { get => T.Nombre; set => Texto(T.Nombre, value, v => T.Nombre = v ?? "", nameof(NombreAntiguo)); }

    public IReadOnlyList<Opcion> TiposIdentificacion => Identificaciones.Lista.Any(o => o.Valor == (T.TipoIdentificacion ?? "").Trim().ToUpperInvariant()) || string.IsNullOrWhiteSpace(T.TipoIdentificacion)
        ? Identificaciones.Lista : [.. Identificaciones.Lista, new Opcion(T.TipoIdentificacion!.Trim(), T.TipoIdentificacion.Trim())];

    public string? TipoIdentificacion
    {
        get => string.IsNullOrWhiteSpace(T.TipoIdentificacion) ? "NIF" : T.TipoIdentificacion.Trim().ToUpperInvariant() is var v && Identificaciones.Lista.Any(o => o.Valor == v) ? v : T.TipoIdentificacion.Trim();
        set
        {
            if (value == TipoIdentificacion) return;
            T.TipoIdentificacion = value;
            Avisar(nameof(TipoIdentificacion), nameof(EtiquetaIdentificacion), nameof(AyudaIdentificacion));
            CambiadoAqui(nameof(TipoIdentificacion));
            ProponerZona();
        }
    }

    public string EtiquetaIdentificacion => Identificaciones.Etiqueta(TipoIdentificacion);
    public string AyudaIdentificacion => EtiquetaIdentificacion is "NIF" or "CIF" or "NIE"
        ? $"{EtiquetaIdentificacion} español: si escribes un DNI o un NIE sin la letra, la añado al salir del campo; la letra o el dígito de control se comprueban al guardar. Puede repetirse en varios terceros"
        : $"{EtiquetaIdentificacion}: se guarda tal cual, sin comprobar el formato";

    public string? Nif { get => T.Nif; set { Texto(T.Nif, value, v => T.Nif = v, nameof(Nif)); ProponerZona(); } }

    /// <summary>
    /// Al salir del campo (terceros/tercero, propietario 2026-12-15 20:12): un DNI de 8 cifras o un NIE de X, Y o Z y 7 cifras recibe su letra de
    /// control, si el documento es español (tipo NIF, NIE, DNI, CIF, sin indicar u «OTRO», que pasa a NIF o NIE, y país vacío o España). Una letra
    /// equivocada no se toca: la comprobación del NIF la avisa al guardar.
    /// </summary>
    public void CompletarLetraNif()
    {
        if (!Nucleo.Identificacion.Nif.AdmiteLetra(T.TipoIdentificacion, T.Pais) || Nucleo.Identificacion.Nif.CompletarLetra(T.Nif) is not { } completo) return;
        // «OTRO» es como quedaron al migrar los NIF españoles que no validaban: con la letra ya es un NIF o un NIE y se valida como tal.
        if ((T.TipoIdentificacion ?? "").Trim().ToUpperInvariant() == "OTRO") TipoIdentificacion = Nucleo.Identificacion.Nif.TipoDe(completo);
        Nif = completo;
    }

    // ---------- zona fiscal (terceros/tercero/zona-fiscal) ----------

    /// <summary>Las cuatro zonas fiscales para el desplegable de la pestaña Identidad.</summary>
    public IReadOnlyList<Opcion> ZonasFiscalesLista { get; } =
        [.. Nucleo.Identificacion.ZonasFiscales.Todas.Select(z => new Opcion(Nucleo.Identificacion.ZonasFiscales.Codigo(z), Nucleo.Identificacion.ZonasFiscales.Texto(z)))];

    /// <summary>La zona la ha elegido el operador (o ya venía guardada): ya no se propone sola al cambiar el NIF o el domicilio.</summary>
    private bool _zonaManual;
    private string? _motivoZona;

    public string? ZonaFiscal
    {
        get => Nucleo.Identificacion.ZonasFiscales.CodigoONulo(T.ZonaFiscal);
        set
        {
            var zona = Nucleo.Identificacion.ZonasFiscales.Desde(value);
            if (zona is null || zona == T.ZonaFiscal) return;
            T.ZonaFiscal = zona;
            _zonaManual = true;
            _motivoZona = null;
            Avisar(nameof(ZonaFiscal), nameof(EtiquetaZona), nameof(AyudaZona));
            CambiadoAqui(nameof(ZonaFiscal));
        }
    }

    public string EtiquetaZona => (T.Roles.Proveedor is { Activo: true } ? "Zona fiscal *" : "Zona fiscal") + (_motivoZona is null ? "" : " (propuesta)");

    public string AyudaZona => "Zona fiscal: decide qué tipos de factura de compra se le ofrecen (obligatoria al dar de alta un proveedor). " +
        (_motivoZona is { } m ? $"Propuesta por {m}; elige otra si no es la suya." : T.ZonaFiscal is null ? "Elígela: no la puedo deducir del NIF ni del domicilio." : "Cámbiala si no es la suya.");

    /// <summary>
    /// Propone la zona con el NIF y el domicilio principal mientras el operador no la elija: NIF español → Península (Canarias, Ceuta y
    /// Melilla por el código postal), prefijo de la UE → Unión Europea, otro prefijo → fuera de la UE.
    /// </summary>
    internal void ProponerZona()
    {
        if (_zonaManual || _cargando) return;
        var p = Nucleo.Identificacion.ZonasFiscales.Proponer(T.Nif, T.TipoIdentificacion, T.Pais, T.CodigoPostal);
        _motivoZona = p?.Motivo;
        var cambia = p?.Zona != T.ZonaFiscal;
        T.ZonaFiscal = p?.Zona;
        Avisar(nameof(ZonaFiscal), nameof(EtiquetaZona), nameof(AyudaZona));
        if (cambia) Modificado();
    }
    public string? NombrePersona { get => T.NombrePersona; set => Texto(T.NombrePersona, value, v => T.NombrePersona = v, nameof(NombrePersona)); }
    public string? PrimerApellido { get => T.PrimerApellido; set => Texto(T.PrimerApellido, value, v => T.PrimerApellido = v, nameof(PrimerApellido)); }
    public string? SegundoApellido { get => T.SegundoApellido; set => Texto(T.SegundoApellido, value, v => T.SegundoApellido = v, nameof(SegundoApellido)); }
    public string? RazonSocial { get => T.RazonSocial; set => Texto(T.RazonSocial, value, v => T.RazonSocial = v, nameof(RazonSocial)); }
    public string? NombreComercial { get => T.NombreComercial; set => Texto(T.NombreComercial, value, v => T.NombreComercial = v, nameof(NombreComercial)); }
    public bool Activo { get => T.Activo; set { if (value == T.Activo) return; T.Activo = value; Avisar(nameof(Activo), nameof(Inactivo)); CambiadoAqui(nameof(Activo)); } }

    public ObservableCollection<DomicilioVM> Domicilios { get; } = [];
    public ICommand AnadirDomicilioCommand { get; }
    /// <summary>Buscar un tercero (F3 por defecto en el catálogo de atajos): abre el buscador para ir a otra ficha sin cerrar esta.</summary>
    public ICommand BuscarTerceroCommand { get; }

    private void AnadirDomicilio()
    {
        var d = new Domicilio(0, T.Domicilios.Count == 0 ? "ENVIO" : "OTRO", "", null, null, null, Paises.Espana);
        T.Domicilios.Add(d);
        Domicilios.Add(new DomicilioVM(this, T, d));
        Modificado();
    }

    internal void QuitarDomicilio(DomicilioVM vm)
    {
        if (vm.Adicional is { } d) T.Domicilios.Remove(d);
        Domicilios.Remove(vm);
        Modificado();
    }

    /// <summary>Intercambia el domicilio principal (columnas de Terceros) con un adicional.</summary>
    internal void MarcarPrincipal(DomicilioVM vm)
    {
        if (vm.Adicional is not { } d) return;
        var i = T.Domicilios.IndexOf(d);
        var antiguo = d with { Pais = T.Pais, CodigoPostal = T.CodigoPostal, Provincia = T.Provincia, Poblacion = T.Poblacion, Direccion = T.Direccion ?? "" };
        (T.Pais, T.CodigoPostal, T.Provincia, T.Poblacion, T.Direccion) = (d.Pais, d.CodigoPostal, d.Provincia, d.Poblacion, d.Direccion);
        T.Domicilios[i] = antiguo;
        Reconstruir();
        AvisoEstado($"El domicilio «{TiposDomicilio.Texto(d.TipoDomicilio)}» es ahora el principal; el anterior queda como adicional. Guarda la ficha para conservarlo.");
    }

    /// <summary>Aviso de que los cambios de identidad o domicilio no alteran facturas ya emitidas (solo si hay alguno pendiente).</summary>
    public bool MostrarNotaFacturas => _cambios.Any(c => c.Pestana == PestanaFicha.Tercero);

    public string NotaFacturas => "Los cambios de identidad o domicilio no alteran las facturas ya emitidas o registradas: cada una conserva los datos con que se emitió.";

    // ---------- contacto ----------
    public string? TelefonoPrincipal { get => T.Telefono; set => Texto(T.Telefono, value, v => T.Telefono = v, nameof(TelefonoPrincipal)); }
    public string? EmailPrincipal { get => T.Email; set => Texto(T.Email, value, v => T.Email = v, nameof(EmailPrincipal)); }
    public ObservableCollection<DatoContactoVM> Emails { get; } = [];
    public ObservableCollection<DatoContactoVM> Telefonos { get; } = [];
    public ObservableCollection<GrupoContactoVM> Grupos { get; } = [];

    /// <summary>Opciones de «Persona» de cada email o teléfono: General (null) y las personas de contacto.</summary>
    public ObservableCollection<OpcionGrupo> OpcionesGrupo { get; } = [];

    /// <summary>Quién recibe cada finalidad sin estar marcado y los avisos de las columnas (RF-TER-09).</summary>
    internal EstadoDestinatarios EstadoDestinatarios { get; private set; } = DestinatariosFicha.Calcular([]);
    public string? AvisoFacturas => EstadoDestinatarios.AvisoFacturas;
    public string? AvisoAdministrativos => EstadoDestinatarios.AvisoAdministrativos;

    /// <summary>El email antiguo de la ficha solo se ve si aún no está en la lista de emails.</summary>
    public bool MostrarEmailAntiguo => !string.IsNullOrWhiteSpace(T.Email) &&
        !T.DatosContacto.Any(d => d.Tipo == TipoDatoContacto.Email && string.Equals(d.Valor.Trim(), T.Email.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>El teléfono antiguo solo se ve si sus cifras no están ya en la lista de teléfonos.</summary>
    public bool MostrarTelefonoAntiguo => Cifras(T.Telefono) is { Length: > 0 } c &&
        !T.DatosContacto.Any(d => d.Tipo == TipoDatoContacto.Telefono && Cifras(d.Valor) == c);

    public bool MostrarFichaAntigua => MostrarEmailAntiguo || MostrarTelefonoAntiguo;

    public bool HayGrupos => Grupos.Count > 0;
    public bool HayRelaciones => Relaciones.Count > 0;

    /// <summary>El valor antiguo parece un teléfono (al menos 6 cifras); si no, se muestra pero no se ofrece pasarlo a la lista.</summary>
    public bool TelefonoAntiguoValido => Cifras(T.Telefono).Length >= 6;

    private static string Cifras(string? texto) => new((texto ?? "").Where(char.IsAsciiDigit).ToArray());

    public ICommand AnadirEmailCommand { get; }
    public ICommand AnadirTelefonoCommand { get; }
    public ICommand PasarEmailPrincipalCommand { get; }
    public ICommand PasarTelefonoPrincipalCommand { get; }
    public ICommand AnadirGrupoCommand { get; }

    /// <summary>Se acaba de añadir una fila: la vista pone el cursor en ella.</summary>
    public event EventHandler<object>? FilaAnadida;

    private void AnadirDato(TipoDatoContacto tipo)
    {
        var d = new DatoContacto { Tipo = tipo, Activo = true };
        T.DatosContacto.Add(d);
        var vm = new DatoContactoVM(this, d);
        (tipo == TipoDatoContacto.Email ? Emails : Telefonos).Add(vm);
        Modificado();
        FilaAnadida?.Invoke(this, vm);
    }

    private void PasarEmailPrincipal()
    {
        if (string.IsNullOrWhiteSpace(T.Email)) return;
        if (T.DatosContacto.Any(d => d.Tipo == TipoDatoContacto.Email && string.Equals(d.Valor.Trim(), T.Email.Trim(), StringComparison.OrdinalIgnoreCase))) return;
        var d = new DatoContacto { Tipo = TipoDatoContacto.Email, Valor = T.Email.Trim(), Etiqueta = "Principal", Activo = true };
        T.DatosContacto.Add(d);
        Emails.Add(new DatoContactoVM(this, d));
        Modificado();
    }

    private void PasarTelefonoPrincipal()
    {
        if (!MostrarTelefonoAntiguo) return;
        var d = new DatoContacto { Tipo = TipoDatoContacto.Telefono, Valor = T.Telefono!.Trim(), Etiqueta = "Principal", Activo = true };
        T.DatosContacto.Add(d);
        Telefonos.Add(new DatoContactoVM(this, d));
        Modificado();
    }

    internal void QuitarDato(DatoContactoVM vm)
    {
        T.DatosContacto.Remove(vm.Dato);
        Emails.Remove(vm);
        Telefonos.Remove(vm);
        Modificado();
    }

    private void AnadirGrupo()
    {
        var g = new ContactoLibre();
        T.ContactosLibres.Add(g);
        var vm = new GrupoContactoVM(this, g);
        Grupos.Add(vm);
        RefrescarOpcionesGrupo();
        Modificado();
        FilaAnadida?.Invoke(this, vm);
    }

    internal void QuitarGrupo(GrupoContactoVM vm)
    {
        foreach (var d in T.DatosContacto.Where(d => ReferenceEquals(d.ContactoLibre, vm.Grupo))) d.ContactoLibre = null;
        T.ContactosLibres.Remove(vm.Grupo);
        Grupos.Remove(vm);
        RefrescarOpcionesGrupo();
        Modificado();
    }

    internal void GrupoRenombrado()
    {
        foreach (var d in Emails.Concat(Telefonos)) d.RefrescarGrupo();
    }

    private void RefrescarOpcionesGrupo()
    {
        OpcionesGrupo.Clear();
        OpcionesGrupo.Add(OpcionGrupo.General);
        foreach (var g in Grupos) OpcionesGrupo.Add(new OpcionGrupo(g));
        foreach (var d in Emails.Concat(Telefonos)) d.RefrescarGrupo();
    }

    // ---------- mandato SEPA (terceros/roles/mandato-sepa 2026-11-23) ----------

    /// <summary>
    /// Botón «Mandato SEPA…» junto al IBAN del cliente: enseña y guarda su mandato en la empresa de trabajo (referencia, fecha de firma y
    /// tipo; facturacion/remesas-sepa 2026-12-12) y, si se pide, genera la orden de domiciliación en PDF con esa referencia para que la firme.
    /// </summary>
    public ICommand MandatoSepaCommand { get; }

    public string AyudaMandatoSepa => _modulo?.HtmlAPdf is null || Servicios.AcreedorSepa is null
        ? "El mandato SEPA no está disponible en esta pantalla."
        : "Mandato SEPA del cliente en esta empresa: su referencia, la fecha en que lo firmó y el PDF de la orden de domiciliación para firmar. Sin mandato firmado, sus facturas no entran en las remesas SEPA. Necesita el IBAN.";

    private string _estadoMandatoSepa = "";
    private bool _sinMandatoSepa;

    /// <summary>
    /// Estado del mandato SEPA del cliente en la empresa, junto al botón (propietario 2026-12-12): referencia, fecha de firma (y si es
    /// estimada) y estado; si no tiene, que sus facturas no se pueden girar. Vacío si no es cliente o no hay mandatos en esta pantalla.
    /// </summary>
    public string EstadoMandatoSepa { get => _estadoMandatoSepa; private set => Fijar(ref _estadoMandatoSepa, value); }
    /// <summary>No tiene mandato o le falta la fecha de firma: la línea sale en rojo.</summary>
    public bool SinMandatoSepa { get => _sinMandatoSepa; private set => Fijar(ref _sinMandatoSepa, value); }

    private async Task CargarMandatoSepaAsync()
    {
        try
        {
            if (Servicios.Mandatos is not { } repo || T.EsNuevo || T.Roles.Cliente?.IdCliente is not int idCliente)
            {
                EstadoMandatoSepa = "";
                SinMandatoSepa = false;
                return;
            }
            var m = await repo.ActivoAsync(Servicios.Contexto.IdSociedad, idCliente);
            (EstadoMandatoSepa, SinMandatoSepa) = TextoMandatoSepa(m, DateTime.Today);
        }
        catch (Exception)
        {
            EstadoMandatoSepa = "";
            SinMandatoSepa = false;
        }
    }

    /// <summary>Texto de la línea del mandato y si va en rojo (sin mandato, sin fecha de firma o caducado).</summary>
    internal static (string Texto, bool Falta) TextoMandatoSepa(MandatoSepaGuardado? m, DateTime hoy)
    {
        if (m is null) return ("Sin mandato SEPA: sus facturas no se pueden girar en remesas.", true);
        if (m.FechaFirma is not { } f) return ($"Mandato {m.Referencia} sin fecha de firma: escríbela cuando lo devuelva firmado.", true);
        if (ReglasMandatosSepa.Caducado(m, hoy)) return ($"Mandato {m.Referencia} caducado: más de {ReglasMandatosSepa.MesesCaducidad} meses sin cargos.", true);
        var estimada = m.OrigenFechaFirma is ValoresMandatoSepa.Contrato or ValoresMandatoSepa.Factura ? $" (fecha estimada: {ValoresMandatoSepa.TextoOrigen(m.OrigenFechaFirma)})" : "";
        var tipo = m.Tipo == ValoresMandatoSepa.Unico ? "pago único" : "periódico";
        return ($"Mandato {m.Referencia} · firmado el {f:dd/MM/yyyy}{estimada} · {tipo} · activo", false);
    }

    private async Task MandatoSepaAsync()
    {
        if (_modulo?.HtmlAPdf is not { } aPdf || Servicios.AcreedorSepa is not { } lector) return;
        if (T.EsNuevo || TieneCambios || T.Roles.Cliente?.IdCliente is null)
        {
            var opcion = Dialogos.Preguntar("Guarda la ficha antes",
                "El mandato se hace con los datos guardados del cliente (nombre, domicilio e IBAN). Guarda la ficha y lo abro.",
                null,
                new OpcionMensaje("Guardar y seguir", "Guarda los cambios de la ficha y abre el mandato", Principal: true),
                new OpcionMensaje("Cancelar", "Vuelve a la ficha sin guardar", Cancelar: true));
            if (opcion != 0 || !await GuardarAsync() || T.Roles.Cliente?.IdCliente is null) return;
        }
        var idCliente = T.Roles.Cliente!.IdCliente!.Value;
        var ibanFicha = Ibanes.Normalizar(T.Roles.Cliente.Iban) ?? "";
        var sociedad = Servicios.Contexto.IdSociedad;
        try
        {
            MandatoSepaGuardado? guardado = null;
            EdicionMandatoSepa? edicion = new(idCliente.ToString(System.Globalization.CultureInfo.InvariantCulture), null, ValoresMandatoSepa.Periodico, true);
            if (Servicios.Mandatos is { } repo)
            {
                guardado = await repo.ActivoAsync(sociedad, idCliente);
                string explicacion;
                if (guardado is null)
                {
                    var p = await repo.ProponerAsync(sociedad, idCliente, T.IdTercero, NombreCabecera, ibanFicha);
                    edicion = new EdicionMandatoSepa(p.Referencia, null, ValoresMandatoSepa.Periodico);
                    explicacion = $"{NombreCabecera} aún no tiene mandato SEPA en {NombreSociedad}. La referencia que se propone es su subcuenta, como la que ya tiene el banco. " +
                        (p.FechaFirma is { } ff ? $"Si lo firmó con su contrato, su fecha estimada es el {ff:dd/MM/yyyy} ({ValoresMandatoSepa.TextoOrigen(p.OrigenFechaFirma)}): escríbela si es la buena. " : "") +
                        "Sin fecha de firma, sus facturas no entran en las remesas: imprímelo para que lo firme y escribe la fecha cuando vuelva firmado.";
                }
                else
                {
                    edicion = new EdicionMandatoSepa(guardado.Referencia, guardado.FechaFirma, guardado.Tipo);
                    explicacion = $"Mandato de {NombreCabecera} en {NombreSociedad}" +
                        (guardado.FechaFirma is { } f ? $", firmado el {f:dd/MM/yyyy}" + (guardado.OrigenFechaFirma is ValoresMandatoSepa.Contrato or ValoresMandatoSepa.Factura ? $" (fecha estimada: {ValoresMandatoSepa.TextoOrigen(guardado.OrigenFechaFirma)})" : "") : ", sin fecha de firma") +
                        (guardado.FechaUltimoCargo is { } u ? $"; último cargo el {u:dd/MM/yyyy}" : "; aún sin cargos") + "." +
                        (!string.Equals(guardado.Iban, ibanFicha, StringComparison.OrdinalIgnoreCase) && ibanFicha.Length > 0
                            ? $" El IBAN de la ficha ha cambiado desde el mandato ({Ibanes.Enmascarar(guardado.Iban)}): el próximo recibo irá con la marca de modificación del mandato, como pide el esquema SEPA."
                            : "") +
                        (ReglasMandatosSepa.Caducado(guardado, DateTime.Today) ? $" Ha caducado (más de {ReglasMandatosSepa.MesesCaducidad} meses sin cargos): cambia la referencia, imprímelo y que lo firme otra vez." : "");
                }
                edicion = Dialogos.EditarMandatoSepa($"Mandato SEPA de {NombreCabecera}", explicacion, edicion);
                if (edicion is null) return;
                var cambiaReferencia = guardado is not null && !string.Equals(guardado.Referencia, edicion.Referencia.Trim(), StringComparison.Ordinal);
                var nuevo = guardado is null || cambiaReferencia
                    ? new MandatoSepaGuardado(0, sociedad, idCliente, edicion.Referencia, edicion.FechaFirma, edicion.FechaFirma is null ? null : ValoresMandatoSepa.Firmado, ibanFicha,
                        edicion.Tipo, ValoresMandatoSepa.Activo, null)
                    : guardado with
                    {
                        FechaFirma = edicion.FechaFirma, Tipo = edicion.Tipo,
                        OrigenFechaFirma = edicion.FechaFirma is null ? null : edicion.FechaFirma == guardado.FechaFirma ? guardado.OrigenFechaFirma : ValoresMandatoSepa.Firmado,
                    };
                var r = await repo.GuardarAsync(nuevo, Servicios.Actor);
                if (!r.EsCorrecto)
                {
                    Dialogos.MostrarErrores("No he podido guardar el mandato", r.Errores);
                    return;
                }
                _modulo.Avisar(cambiaReferencia ? $"Mandato nuevo {edicion.Referencia} guardado; el anterior queda de baja." : $"Mandato {edicion.Referencia} guardado.");
                await CargarMandatoSepaAsync();
                if (!edicion.Imprimir) return;
            }
            if (await PdfMandatoAsync(edicion.Referencia.Trim()) is not { } ruta) return;
            if (_modulo.AbrirFichero is { } abrir) abrir(ruta); else _modulo.Avisar($"Mandato SEPA guardado en {ruta}");
        }
        catch (Exception ex)
        {
            MostrarError("No he podido generar el mandato", ErrorDeExcepcion.Explicar(ex, "Terceros.MandatoSepa",
                "No he podido guardar el mandato SEPA o generar su PDF.",
                ex is IOException or UnauthorizedAccessException
                    ? "No he podido escribir el PDF en la carpeta temporal: puede que un mandato anterior con el mismo nombre siga abierto en otro programa."
                    : "Ha fallado la lectura o el guardado del mandato, o la creación del PDF.",
                "Cierra el PDF del mandato si lo tienes abierto y vuelve a pulsar «Mandato SEPA…». Si sigue fallando, pulsa «Copiar» y pásaselo a quien te da soporte.",
                Titulo));
        }
    }

    /// <summary>
    /// El PDF de la orden de domiciliación con la referencia dada y los datos guardados del cliente, en la carpeta temporal; null si a la sociedad le
    /// faltan datos (ya se ha dicho cuáles).
    /// </summary>
    private async Task<string?> PdfMandatoAsync(string referencia)
    {
        if (_modulo?.HtmlAPdf is not { } aPdf || Servicios.AcreedorSepa is not { } lector || T.Roles.Cliente is null) return null;
        var sociedad = Servicios.Contexto.IdSociedad;
        var acreedor = await lector.LeerAsync(sociedad);
        var faltan = acreedor is null ? ["el nombre", "el NIF", "el domicilio fiscal", "la población fiscal"]
            : new[] { (acreedor.Nombre, "el nombre"), (acreedor.Nif, "el NIF"), (acreedor.Domicilio.Direccion, "el domicilio fiscal"), (acreedor.Domicilio.Poblacion, "la población fiscal") }
                .Where(x => x.Item1.Length == 0).Select(x => x.Item2).ToArray();
        if (faltan.Length > 0)
        {
            Dialogos.Preguntar("Faltan datos de la sociedad",
                $"Para el mandato falta {string.Join(", ", faltan)} de la sociedad {NombreSociedad}. Complétalos en Parámetros y tablas › Empresas y ejercicios › Empresas y vuelve a pulsar «Mandato SEPA…».",
                null, new OpcionMensaje("Entendido", "Cierra este mensaje", Principal: true, Cancelar: true));
            return null;
        }
        // El deudor es el titular de la cuenta si la ficha lo indica (terceros/roles/mandato-sepa 2026-12-26).
        var titular = T.Roles.Cliente.IdTerceroTitularIban is int idTitular ? await Servicios.Repositorio.ObtenerAsync(idTitular) : null;
        var (deudor, nifDeudor, domicilioDeudor) = DeudorMandato(T, NombreCabecera, titular);
        var datos = new DatosMandatoSepa(referencia, deudor, domicilioDeudor, T.Roles.Cliente.Iban!, acreedor!, DateTime.Today, nifDeudor);
        var pdf = await Task.Run(() => aPdf(MandatoSepa.Html(datos)));
        var carpeta = Path.Combine(Path.GetTempPath(), "ProContaVF", "Mandatos SEPA");
        Directory.CreateDirectory(carpeta);
        var ruta = Path.Combine(carpeta, MandatoSepa.NombreFichero(datos));
        await File.WriteAllBytesAsync(ruta, pdf);
        return ruta;
    }

    public string AyudaEnviarEmail => _modulo?.EnviarEmail is null
        ? "Enviar un email no está disponible en esta pantalla."
        : "Abre el compositor de correo con esta dirección en «Para», con la cuenta de correo del ejercicio de trabajo";

    /// <summary>Botón «Enviar email» de una dirección: abre el compositor común (correo/pantallas 2026-11-10 19:40).</summary>
    public System.Windows.Input.ICommand EnviarEmailCommand { get; }

    private async Task EnviarEmailAsync(DatoContactoVM d)
    {
        if (_modulo?.EnviarEmail is not { } enviar) return;
        try
        {
            await enviar(d.Valor.Trim(), Clave, Titulo);
        }
        catch (Exception ex)
        {
            MostrarError("No he podido abrir el correo", ErrorDeExcepcion.Explicar(ex, "Terceros.AbrirCorreo",
                $"No he podido abrir el compositor de correo para {d.Valor.Trim()}.",
                "Puede que la cuenta de correo del ejercicio de trabajo falte o no esté bien configurada.",
                "Revisa la cuenta en Configuración › Parámetros y tablas › Correo › Cuenta de correo y vuelve a pulsar el botón de enviar email junto a la dirección."));
        }
    }

    // ---------- relaciones ----------
    public ObservableCollection<RelacionVM> Relaciones { get; } = [];
    public ICommand VincularPersonaCommand { get; }
    public ICommand VincularOrganizacionCommand { get; }

    private void Vincular(bool comoOrganizacion)
    {
        var elegido = Dialogos.ElegirTercero(new PeticionTercero(comoOrganizacion ? "Vincular una persona de contacto" : "Vincular a una organización")
        {
            Explicacion = comoOrganizacion
                ? $"Elige la persona que es contacto de {NombreCabecera}. Si aún no tiene el rol Contacto, se lo doy al guardar."
                : $"Elige la organización de la que {NombreCabecera} es contacto. Al guardar, esta ficha recibe el rol Contacto si no lo tiene.",
            Filtro = new FiltroTerceros(Tipo: comoOrganizacion ? TipoPersona.Fisica : null), Admite = t => t.IdTercero != T.IdTercero,
        });
        if (elegido is null) return;
        if (elegido.IdTercero == T.IdTercero && !T.EsNuevo)
        {
            MostrarError("No puedo vincular el tercero consigo mismo", new Error("Relaciones.ConsigoMismo", "Has elegido este mismo tercero.", null,
                "Una relación une una persona con una organización distinta.", "Elige otro tercero."));
            return;
        }
        var r = comoOrganizacion
            ? new RelacionContacto { IdTerceroPersona = elegido.IdTercero, NombrePersona = elegido.Nombre, IdTerceroOrganizacion = T.IdTercero, NombreOrganizacion = NombreCabecera, FechaInicio = DateTime.Today }
            : new RelacionContacto { IdTerceroPersona = T.IdTercero, NombrePersona = NombreCabecera, IdTerceroOrganizacion = elegido.IdTercero, NombreOrganizacion = elegido.Nombre, FechaInicio = DateTime.Today };
        T.Relaciones.Add(r);
        var vm = new RelacionVM(this, r);
        Relaciones.Add(vm);
        Modificado();
        FilaAnadida?.Invoke(this, vm);
    }

    internal void QuitarRelacion(RelacionVM vm)
    {
        if (!vm.EsNueva) return;
        T.Relaciones.Remove(vm.Relacion);
        Relaciones.Remove(vm);
        Modificado();
    }

    internal void AbrirOtraFicha(int idTercero)
    {
        if (idTercero > 0) _modulo?.AbrirFicha(idTercero);
    }

    // ---------- roles ----------
    public bool ClienteActivo => T.Roles.EsCliente;
    public bool ProveedorActivo => T.Roles.EsProveedor;
    public bool ContactoActivo => T.Roles.EsContacto;
    public string IdCliente => T.Roles.Cliente?.IdCliente?.ToString() ?? (ClienteActivo ? "al guardar" : "");
    public string IdProveedor => T.Roles.Proveedor?.IdProveedor?.ToString() ?? (ProveedorActivo ? "al guardar" : "");
    public string IdContacto => T.Roles.Contacto?.IdContacto?.ToString() ?? (ContactoActivo ? "al guardar" : "");
    public string EstadoCliente => EstadoRol(T.Roles.Cliente?.IdCliente, ClienteActivo);
    public string EstadoProveedor => EstadoRol(T.Roles.Proveedor?.IdProveedor, ProveedorActivo);
    public string EstadoContacto => EstadoRol(T.Roles.Contacto?.IdContacto, ContactoActivo);
    public bool EmpleadoActivo => T.Roles.EsEmpleado;
    public string IdEmpleado => T.Roles.Empleado?.IdEmpleado?.ToString() ?? (EmpleadoActivo ? "al guardar" : "");
    public string EstadoEmpleado => EmpleadoActivo ? "" : T.Roles.Empleado is null ? $"Rol no activo en {NombreSociedad}."
        : $"De baja en {NombreSociedad}: sus nóminas se conservan y el trabajador se sigue reconociendo por su código (finiquitos, atrasos), con un aviso al importar.";
    public string TituloEmpleado => $"Empleado en {NombreSociedad}";

    public bool SocioActivo => T.Roles.EsSocio;
    public string IdSocio => T.Roles.Socio?.IdSocio?.ToString() ?? (SocioActivo ? "al guardar" : "");
    public string EstadoSocio => SocioActivo ? "" : T.Roles.Socio is null ? $"Rol no activo en {NombreSociedad}."
        : $"Ya no es socio de {NombreSociedad}: sus repartos y sus subcuentas 526 y 4751 se conservan.";
    public string TituloSocio => $"Socio de {NombreSociedad}";

    private string? _participacionTexto;

    /// <summary>
    /// % de participación vigente en el capital (contabilidad/procesos/aplicacion-resultado 2026-11-16 17:55): reparte los dividendos y los pagos entre
    /// socios. Sin fechas de vigencia: cada cambio queda en el historial de la ficha.
    /// </summary>
    public string ParticipacionSocio
    {
        get => _participacionTexto ?? (T.Roles.Socio?.Participacion is decimal p ? p.ToString("0.####", Formatos.Cultura) : "");
        set
        {
            if (T.Roles.Socio is not { } so) return;
            _participacionTexto = value;
            var texto = (value ?? "").Replace("%", "").Trim();
            decimal? nuevo = texto.Length == 0 ? null : Formatos.LeerImporte(texto, out var v) ? v : so.Participacion;
            if (nuevo != so.Participacion) so.Participacion = nuevo;
            Avisar();
            Avisar(nameof(Insignias));
            CambiadoAqui(nameof(ParticipacionSocio));
        }
    }


    /// <summary>Código del trabajador en la gestoría (columna B del Excel de nóminas); vale para los Excel que se importen a partir de ahora.</summary>
    public string? CodigoTrabajador
    {
        get => T.Roles.Empleado?.CodigoTrabajador;
        set
        {
            if (T.Roles.Empleado is not { } e) return;
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (v == e.CodigoTrabajador) return;
            e.CodigoTrabajador = v;
            Avisar();
            CambiadoAqui(nameof(CodigoTrabajador));
        }
    }

    // ---------- datos para el acta del reparto de dividendos (contabilidad/procesos/aplicacion-resultado 2026-11-17) ----------

    /// <summary>El empleado es administrador de la sociedad: sale en el acta del reparto de dividendos con sus datos.</summary>
    public bool AdministradorEmpleado
    {
        get => T.Roles.Empleado?.Administrador ?? false;
        set
        {
            if (T.Roles.Empleado is not { } e || e.Administrador == value) return;
            e.Administrador = value;
            if (value && string.IsNullOrWhiteSpace(e.CargoAdministrador)) e.CargoAdministrador = "Administrador único";
            Avisar();
            Avisar(nameof(CargoAdministrador));
            CambiadoAqui(nameof(AdministradorEmpleado));
        }
    }

    public string? CargoAdministrador { get => T.Roles.Empleado?.CargoAdministrador; set => CambiarEmpleado(value, e => e.CargoAdministrador, (e, v) => e.CargoAdministrador = v); }
    public string? NacionalidadEmpleado { get => T.Roles.Empleado?.Nacionalidad; set => CambiarEmpleado(value, e => e.Nacionalidad, (e, v) => e.Nacionalidad = v); }
    public string? ProfesionEmpleado { get => T.Roles.Empleado?.Profesion; set => CambiarEmpleado(value, e => e.Profesion, (e, v) => e.Profesion = v); }
    public string? EstadoCivilEmpleado { get => T.Roles.Empleado?.EstadoCivil; set => CambiarEmpleado(value, e => e.EstadoCivil, (e, v) => e.EstadoCivil = v); }

    private void CambiarEmpleado(string? valor, Func<RolEmpleado, string?> leer, Action<RolEmpleado, string?> escribir, [System.Runtime.CompilerServices.CallerMemberName] string propiedad = "")
    {
        if (T.Roles.Empleado is not { } e) return;
        var v = string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        if (v == leer(e)) return;
        escribir(e, v);
        Avisar(propiedad);
        CambiadoAqui(propiedad);
    }

    private string? _participacionesTexto;

    /// <summary>Número de participaciones sociales del socio (para el acta).</summary>
    public string ParticipacionesSocio
    {
        get => _participacionesTexto ?? (T.Roles.Socio?.Participaciones is int n ? n.ToString("#,##0", Formatos.Cultura) : "");
        set
        {
            if (T.Roles.Socio is not { } so) return;
            _participacionesTexto = value;
            var texto = (value ?? "").Replace(".", "").Replace(" ", "").Trim();
            int? nuevo = texto.Length == 0 ? null : int.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0 ? v : so.Participaciones;
            if (nuevo != so.Participaciones) so.Participaciones = nuevo;
            Avisar();
            CambiadoAqui(nameof(ParticipacionesSocio));
        }
    }

    /// <summary>Numeración de las participaciones del socio, en texto libre (para el acta).</summary>
    public string? NumeracionParticipacionesSocio
    {
        get => T.Roles.Socio?.NumeracionParticipaciones;
        set
        {
            if (T.Roles.Socio is not { } so) return;
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (v == so.NumeracionParticipaciones) return;
            so.NumeracionParticipaciones = v;
            Avisar();
            CambiadoAqui(nameof(NumeracionParticipacionesSocio));
        }
    }

    /// <summary>Opciones del cargo en la junta: ninguno, presidente o secretario.</summary>
    public IReadOnlyList<OpcionCargoJunta> OpcionesCargoJunta { get; } =
        [new(null, "Ninguno"), new(CargosJunta.Presidente, "Presidente"), new(CargosJunta.Secretario, "Secretario")];

    /// <summary>Cargo del socio en la junta general (sale en el acta del reparto de dividendos).</summary>
    public string? CargoJuntaSocio
    {
        get => T.Roles.Socio?.CargoJunta;
        set
        {
            if (T.Roles.Socio is not { } so) return;
            var v = CargosJunta.Normalizar(value);
            if (v == so.CargoJunta) return;
            so.CargoJunta = v;
            Avisar();
            CambiadoAqui(nameof(CargoJuntaSocio));
        }
    }

    private static string EstadoRol(int? id, bool activo) => activo ? "" : id is null ? "Rol no activo." : $"Rol desactivado (conserva su Id {id}).";

    public string? NotasCliente { get => T.Roles.Cliente?.Notas; set { if (T.Roles.Cliente is { } c && value != c.Notas) { c.Notas = value; Avisar(); CambiadoAqui(nameof(NotasCliente)); } } }
    /// <summary>IBAN del cliente para los recibos domiciliados: se muestra de cuatro en cuatro y se guarda sin espacios.</summary>
    public string? IbanCliente
    {
        get => T.Roles.Cliente?.Iban is { } i ? Nucleo.Identificacion.Ibanes.Agrupar(i) : null;
        set
        {
            if (T.Roles.Cliente is not { } c) return;
            var nuevo = Nucleo.Identificacion.Ibanes.Normalizar(value);
            if (nuevo == Nucleo.Identificacion.Ibanes.Normalizar(c.Iban)) return;
            c.Iban = nuevo;
            Avisar();
            CambiadoAqui(nameof(IbanCliente));
        }
    }
    public string? NotasProveedor { get => T.Roles.Proveedor?.Notas; set { if (T.Roles.Proveedor is { } p && value != p.Notas) { p.Notas = value; Avisar(); CambiadoAqui(nameof(NotasProveedor)); } } }

    /// <summary>Opciones de «Facturas periódicas» del rol Proveedor (compras/facturas-recurrentes-pendientes 2026-11-23 18:55): "" es Automática.</summary>
    public static IReadOnlyList<Opcion> PeriodicidadesFacturas { get; } =
    [
        new("", "Automática"), new("1", "Mensual"), new("2", "Bimestral"), new("3", "Trimestral"), new("0", "No controlar"),
    ];

    /// <summary>«Facturas periódicas» del proveedor: "" automática, "0" no controlar, "1" a "3" mensual, bimestral o trimestral.</summary>
    public string PeriodicidadFacturas
    {
        get => T.Roles.Proveedor?.PeriodicidadFacturas is { } p ? ((byte)p).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        set
        {
            if (T.Roles.Proveedor is not { } p) return;
            global::ProConta.Terceros.Roles.PeriodicidadFacturas? nuevo = byte.TryParse(value, out var b) && Enum.IsDefined(typeof(global::ProConta.Terceros.Roles.PeriodicidadFacturas), b) ? (global::ProConta.Terceros.Roles.PeriodicidadFacturas)b : null;
            if (nuevo == p.PeriodicidadFacturas) return;
            p.PeriodicidadFacturas = nuevo;
            Avisar();
            CambiadoAqui(nameof(PeriodicidadFacturas));
        }
    }
    private IReadOnlyList<Opcion> _formasPago = [new("", "Sin forma por defecto")];

    /// <summary>Opciones de «Forma de pago por defecto» del rol Cliente: "" es sin forma propia (se propone la de su última factura o la del ejercicio).</summary>
    public IReadOnlyList<Opcion> FormasPagoCliente
    {
        get => T.CuentasRoles?.FormaPagoCliente is byte fp && _formasPago.All(o => o.Valor != Valor(fp))
            ? [.. _formasPago, new Opcion(Valor(fp), $"Forma de pago {fp}")] : _formasPago;
    }

    private async Task CargarFormasPagoAsync() =>
        _formasPago = [new("", "Sin forma por defecto"), .. (await Servicios.Roles.FormasPagoAsync()).Select(f => new Opcion(Valor(f.Id), f.Descripcion))];

    private static string Valor(byte b) => b.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Forma de pago por defecto del cliente en la empresa de trabajo (terceros/roles 2026-12-02 08:47): solo cambia aquí; facturación la propone
    /// en sus facturas nuevas antes que la de su última factura y la del ejercicio.
    /// </summary>
    public string FormaPagoCliente
    {
        get => T.CuentasRoles?.FormaPagoCliente is byte fp ? Valor(fp) : "";
        set
        {
            if (T.Roles.Cliente is null) return;
            byte? nuevo = byte.TryParse(value, out var b) ? b : null;
            T.CuentasRoles ??= new CuentasRolesFicha(Servicios.Contexto.IdSociedad);
            if (nuevo == T.CuentasRoles.FormaPagoCliente) return;
            T.CuentasRoles.FormaPagoCliente = nuevo;
            Avisar();
            CambiadoAqui(nameof(FormaPagoCliente));
        }
    }

    /// <summary>Opciones de «Día de pago» del rol Cliente: "" sin día, y del 1 al 31.</summary>
    public static IReadOnlyList<Opcion> DiasPagoCliente { get; } =
        [new("", "—"), .. Enumerable.Range(1, 31).Select(d => new Opcion(Valor((byte)d), Valor((byte)d)))];

    /// <summary>Día de pago por defecto del cliente en la empresa de trabajo (1 a 31; "" sin día).</summary>
    public string DiaPagoCliente
    {
        get => T.CuentasRoles?.DiaPagoCliente is byte d ? Valor(d) : "";
        set
        {
            if (T.Roles.Cliente is null) return;
            byte? nuevo = byte.TryParse(value, out var b) && b is >= 1 and <= 31 ? b : null;
            T.CuentasRoles ??= new CuentasRolesFicha(Servicios.Contexto.IdSociedad);
            if (nuevo == T.CuentasRoles.DiaPagoCliente) return;
            T.CuentasRoles.DiaPagoCliente = nuevo;
            Avisar();
            CambiadoAqui(nameof(DiaPagoCliente));
        }
    }

    public string AyudaFormaPagoCliente =>
        $"Forma de pago que se propone en las facturas nuevas de este cliente en {Servicios.NombreSociedad} (factura manual, programada, «Facturar todo» y reservas), " +
        "antes que la de su última factura y la del ejercicio. Solo cambia aquí: validar una factura con otra forma no la toca.";

    public string AyudaDiaPagoCliente =>
        $"Día del mes en que vence el cobro, que se propone en las facturas nuevas de este cliente en {Servicios.NombreSociedad}, antes que el de su última factura. Vacío: sin día propio.";

    public string? Cargo { get => T.Roles.Contacto?.Cargo; set { if (T.Roles.Contacto is { } c && value != c.Cargo) { c.Cargo = value; Avisar(); CambiadoAqui(nameof(Cargo)); } } }
    public string? Departamento { get => T.Roles.Contacto?.Departamento; set { if (T.Roles.Contacto is { } c && value != c.Departamento) { c.Departamento = value; Avisar(); CambiadoAqui(nameof(Departamento)); } } }
    public string? NotasContacto { get => T.Roles.Contacto?.Notas; set { if (T.Roles.Contacto is { } c && value != c.Notas) { c.Notas = value; Avisar(); CambiadoAqui(nameof(NotasContacto)); } } }

    public CuentaRolVM CuentaCliente { get; }
    public CuentaRolVM CuentaProveedor { get; }
    public CuentaRolVM CuentaAcreedor { get; }
    public CuentaRolVM CuentaRetencion { get; }
    public CuentaRolVM CuentaEmpleado { get; }
    public CuentaRolVM CuentaDividendos { get; }
    public CuentaRolVM CuentaRetencionDividendos { get; }

    public string TextoCuentas => $"Las cuentas valen para todos los ejercicios de {NombreSociedad}: en cada ejercicio se usa la misma cuenta, aunque cambie su código. Se ven las del ejercicio {Ejercicio}.";

    public ICommand ActivarRolCommand { get; }
    public ICommand DesactivarRolCommand { get; }

    private void CambiarRol(string? rol, bool activo)
    {
        if (rol == "operador")
        {
            CambiarOperador(activo);
            return;
        }
        switch (rol)
        {
            case "cliente":
                if (T.Roles.Cliente is null) { if (activo) T.Roles.Cliente = new RolCliente(); }
                else T.Roles.Cliente.Activo = activo;
                break;
            case "proveedor":
                if (T.Roles.Proveedor is null) { if (activo) T.Roles.Proveedor = new RolProveedor(); }
                else T.Roles.Proveedor.Activo = activo;
                break;
            case "contacto":
                if (T.Roles.Contacto is null) { if (activo) T.Roles.Contacto = new RolContacto(); }
                else T.Roles.Contacto.Activo = activo;
                break;
            case "empleado":
                if (T.Roles.Empleado is null) { if (activo) T.Roles.Empleado = new RolEmpleado(Servicios.Contexto.IdSociedad); }
                else T.Roles.Empleado.Activo = activo;
                break;
            case "socio":
                if (T.Roles.Socio is null) { if (activo) T.Roles.Socio = new RolSocio(Servicios.Contexto.IdSociedad); }
                else T.Roles.Socio.Activo = activo;
                _participacionTexto = null;
                _participacionesTexto = null;
                break;
            default: return;
        }
        AvisarRoles();
        CambiadoAqui("Rol");
    }

    private void AvisarRoles()
    {
        Avisar(nameof(ClienteActivo), nameof(ProveedorActivo), nameof(ContactoActivo), nameof(IdCliente), nameof(IdProveedor), nameof(IdContacto),
            nameof(EstadoCliente), nameof(EstadoProveedor), nameof(EstadoContacto), nameof(NotasCliente), nameof(IbanCliente), nameof(FormasPagoCliente), nameof(FormaPagoCliente), nameof(DiaPagoCliente), nameof(NotasProveedor), nameof(PeriodicidadFacturas), nameof(Cargo), nameof(Departamento),
            nameof(NotasContacto), nameof(Insignias), nameof(EmpleadoActivo), nameof(IdEmpleado), nameof(EstadoEmpleado), nameof(CodigoTrabajador),
            nameof(SocioActivo), nameof(IdSocio), nameof(EstadoSocio), nameof(ParticipacionSocio), nameof(AdministradorEmpleado), nameof(CargoAdministrador),
            nameof(NacionalidadEmpleado), nameof(ProfesionEmpleado), nameof(EstadoCivilEmpleado), nameof(ParticipacionesSocio), nameof(NumeracionParticipacionesSocio),
            nameof(CargoJuntaSocio), nameof(NombreTitularIban), nameof(SinTitularIban), nameof(AyudaTitularIban));
        foreach (var c in CuentasDeRoles) c.AvisarAuto();
    }

    private IEnumerable<CuentaRolVM> CuentasDeRoles => [CuentaCliente, CuentaRetencion, CuentaProveedor, CuentaAcreedor, CuentaEmpleado, CuentaDividendos, CuentaRetencionDividendos];

    /// <summary>¿Está activo el rol al que pertenece esa cuenta? (cliente y retención del Cliente; proveedor y acreedor del Proveedor).</summary>
    internal bool RolActivoDe(ClaseCuentaRol clase) => clase switch
    {
        ClaseCuentaRol.Cliente or ClaseCuentaRol.Retencion => ClienteActivo,
        ClaseCuentaRol.Proveedor or ClaseCuentaRol.Acreedor => ProveedorActivo,
        ClaseCuentaRol.Dividendos or ClaseCuentaRol.RetencionDividendos => SocioActivo,
        _ => EmpleadoActivo
    };

    private CuentaRolVM CuentaDe(ClaseCuentaRol clase) => clase switch
    {
        ClaseCuentaRol.Cliente => CuentaCliente,
        ClaseCuentaRol.Retencion => CuentaRetencion,
        ClaseCuentaRol.Proveedor => CuentaProveedor,
        ClaseCuentaRol.Empleado => CuentaEmpleado,
        ClaseCuentaRol.Dividendos => CuentaDividendos,
        ClaseCuentaRol.RetencionDividendos => CuentaRetencionDividendos,
        _ => CuentaAcreedor
    };

    /// <summary>
    /// Al guardar, los roles activos sin cuenta en la sociedad reciben la siguiente subcuenta libre (terceros/roles 2026-11-16):
    /// se crea antes de guardar para que la asignación quede en el historial con el resto de la ficha. Devuelve lo que ha hecho.
    /// </summary>
    private async Task<List<string>> CrearSubcuentasAlGuardarAsync()
    {
        var textos = new List<string>();
        if (Servicios.Subcuentas is not { } sub) return textos;
        foreach (var clase in SubcuentasRoles.QueCrear(T.Roles, T.CuentasRoles))
        {
            var r = await sub.CrearAsync(clase, NombreParaCuenta(), Servicios.Contexto);
            if (r.EsCorrecto)
            {
                CuentaDe(clase).Asignada(r.Valor);
                textos.Add($"He creado la {ServicioRoles.Describir(clase)} {r.Valor.Codigo} «{r.Valor.Nombre}».");
            }
            else textos.Add($"No he podido crear la {ServicioRoles.Describir(clase)}: {r.Error!.Mensaje} {r.Error.AccionCorrectora}".TrimEnd());
        }
        return textos;
    }

    /// <summary>Tras guardar, borra las subcuentas de los roles quitados que no tienen movimientos en los últimos 5 años.</summary>
    private async Task<List<string>> EliminarSubcuentasQuitadasAsync(Tercero antes, Tercero guardado)
    {
        var textos = new List<string>();
        if (Servicios.Subcuentas is not { } sub) return textos;
        var quitadas = SubcuentasRoles.QueEliminar(antes, guardado);
        foreach (var q in quitadas) textos.Add((await sub.EliminarAsync(guardado.IdTercero, q, Servicios.Contexto, Servicios.Actor)).Texto);
        if (quitadas.Count > 0 && guardado.CuentasRoles is { } c)
            guardado.CuentasRoles = await Servicios.Roles.IdentidadesAsync(guardado.IdTercero, c.IdSociedad);
        return textos;
    }

    /// <summary>
    /// Si se ha cambiado la subcuenta de un rol de cliente o proveedor y la antigua tiene algo que pasar en los ejercicios abiertos,
    /// enseña qué se pasaría y pregunta (terceros/roles/cambio-subcuenta). Devuelve las propuestas aceptadas (vacía si no hay nada
    /// o se elige «Solo para lo nuevo») o null si se cancela el guardado.
    /// </summary>
    private async Task<List<PropuestaCambioSubcuenta>?> PreguntarCambiosSubcuentaAsync(Tercero? antes)
    {
        var aceptadas = new List<PropuestaCambioSubcuenta>();
        if (Servicios.CambioSubcuenta is not { } cambio) return aceptadas;
        foreach (var c in CambioSubcuentaTercero.QueCambiar(antes, T))
        {
            var describir = ServicioRoles.Describir(c.Clase);
            Nucleo.Resultados.Resultado<PropuestaCambioSubcuenta> r;
            try
            {
                r = await Task.Run(() => cambio.ProponerAsync(c));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                r = Nucleo.Resultados.Resultado<PropuestaCambioSubcuenta>.Fallo(ErrorDeExcepcion.Explicar(ex, "CambioSubcuenta.Lectura",
                    "No he podido leer lo contabilizado en la subcuenta anterior.", "Es posible que la base de datos no esté disponible en este momento.",
                    "Vuelve a pulsar Guardar dentro de un momento, o guarda sin pasar los apuntes."));
            }
            if (!r.EsCorrecto)
            {
                var o = Dialogos.MostrarErrores($"No he podido revisar la {describir}", r.Errores,
                    "No he podido calcular qué apuntes pasarían a la subcuenta nueva.",
                    new OpcionMensaje("Volver a la ficha", "No guarda: puedes revisar la subcuenta o volver a intentarlo", Principal: true, Cancelar: true),
                    new OpcionMensaje("Guardar sin pasar los apuntes", "La subcuenta nueva solo vale para lo que se contabilice desde ahora"));
                if (o != 1) return null;
                continue;
            }
            var p = r.Valor;
            if (!p.HayQueDecidir) continue;
            var opcion = Dialogos.Preguntar($"Cambiar la {describir}",
                $"Cambias la {describir} de {NombreCabecera} de la {p.CodigoAntiguo} a la {p.CodigoNuevo}. {p.Resumen} ¿Paso también lo ya contabilizado para que facturas y cobros o pagos sigan en la misma subcuenta?",
                p.Detalles,
                new OpcionMensaje("Pasar también los apuntes", $"Guarda la ficha y pasa a la {p.CodigoNuevo} lo indicado, con registro de cambios", Principal: true),
                new OpcionMensaje("Solo para lo nuevo", $"Guarda la ficha; lo ya contabilizado sigue en la {p.CodigoAntiguo}"),
                new OpcionMensaje("Cancelar", "No guarda: vuelves a la ficha", Cancelar: true));
            if (opcion == 2 || opcion < 0) return null;
            if (opcion == 0) aceptadas.Add(p);
        }
        return aceptadas;
    }

    /// <summary>Tras guardar, pasa los apuntes de las subcuentas cambiadas que el operador ha aceptado; devuelve los textos del aviso.</summary>
    private async Task<List<string>> TrasladarSubcuentasAsync(IReadOnlyList<PropuestaCambioSubcuenta> traslados, string nombre)
    {
        var textos = new List<string>();
        if (Servicios.CambioSubcuenta is not { } cambio) return textos;
        foreach (var p in traslados)
        {
            try
            {
                textos.AddRange((await Task.Run(() => cambio.EjecutarAsync(p, nombre, Servicios.Actor, Servicios.Contexto))).Textos);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                textos.Add($"He guardado la ficha, pero no he podido pasar los apuntes de la {p.CodigoAntiguo} a la {p.CodigoNuevo} " +
                    "(puede que la base de datos no estuviera disponible en ese momento). " +
                    $"Para repetirlo, vuelve a poner la {p.CodigoAntiguo} en el rol, guarda, pon la {p.CodigoNuevo} y guarda otra vez.");
            }
        }
        return textos;
    }

    internal void FijarCuenta(ClaseCuentaRol clase, int? identidad)
    {
        T.CuentasRoles ??= new CuentasRolesFicha(Servicios.Contexto.IdSociedad);
        T.CuentasRoles.Fijar(clase, identidad);
    }

    internal string NombreParaCuenta() => string.IsNullOrWhiteSpace(T.NombreCalculado()) ? NombreCabecera : T.NombreCalculado();

    // ---------- perfiles ----------
    public ObservableCollection<PerfilItemVM> PerfilesDisponibles { get; } = [];
    public ObservableCollection<PerfilItemVM> PerfilesAsignados { get; } = [];
    private string _filtroPerfiles = "";
    public string FiltroPerfiles { get => _filtroPerfiles; set { if (Fijar(ref _filtroPerfiles, value)) RefrescarPerfiles(); } }
    public int NumeroPerfiles => PerfilesAsignados.Count;
    public bool SinPerfilesAsignados => PerfilesAsignados.Count == 0;
    public ICommand AsignarPerfilesCommand { get; }
    public ICommand RetirarPerfilesCommand { get; }
    public ICommand NuevoPerfilCommand { get; }

    private void RefrescarPerfiles()
    {
        var asignados = T.Perfiles.Where(a => a.Activo).Select(a => a.IdPerfil).ToHashSet();
        var f = IndiceTerceros.Normalizar(_filtroPerfiles);
        PerfilesAsignados.Clear();
        foreach (var a in T.Perfiles.Where(a => a.Activo).OrderBy(a => a.Nombre, StringComparer.CurrentCultureIgnoreCase))
            PerfilesAsignados.Add(new PerfilItemVM(a.IdPerfil, a.Nombre, a.Descripcion, a.PerfilActivo));
        PerfilesDisponibles.Clear();
        foreach (var p in _catalogoPerfiles.Where(p => !asignados.Contains(p.IdPerfil) && (f.Length == 0 || IndiceTerceros.Normalizar(p.Nombre + " " + p.Descripcion).Contains(f)))
                     .OrderByDescending(p => p.Activo).ThenBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase))
            PerfilesDisponibles.Add(new PerfilItemVM(p.IdPerfil, p.Nombre, p.Descripcion, p.Activo));
        Avisar(nameof(NumeroPerfiles), nameof(SinPerfilesAsignados), nameof(TextoSinPerfiles), nameof(Cabeceras));
    }

    public string TextoSinPerfiles => _catalogoPerfiles.Count == 0
        ? "El catálogo de perfiles está vacío. Crea el primero con «Nuevo perfil»."
        : "Este tercero no tiene perfiles. Arrastra uno desde la izquierda, haz doble clic o usa la flecha.";

    private static IEnumerable<PerfilItemVM> Lista(object? p) => p switch
    {
        PerfilItemVM uno => [uno],
        IList lista => lista.OfType<PerfilItemVM>().ToList(),
        _ => []
    };

    /// <summary>Asigna perfiles (los retirados del catálogo no admiten asignaciones nuevas y se explica).</summary>
    public void Asignar(IEnumerable<PerfilItemVM> perfiles)
    {
        var lista = perfiles.ToList();
        var retirados = lista.Where(p => !p.PerfilActivo && T.Perfiles.All(a => a.IdPerfil != p.IdPerfil)).ToList();
        foreach (var p in lista.Except(retirados))
            T.AsignarPerfil(_catalogoPerfiles.FirstOrDefault(c => c.IdPerfil == p.IdPerfil) ?? new Perfil(p.IdPerfil, p.Nombre, p.Descripcion, p.PerfilActivo));
        if (retirados.Count > 0)
            AvisoEstado($"No asigno {string.Join(", ", retirados.Select(r => $"«{r.Nombre}»"))}: está retirado del catálogo y no admite asignaciones nuevas.");
        RefrescarPerfiles();
        CambiadoAqui("Perfiles");
    }

    public void Retirar(IEnumerable<PerfilItemVM> perfiles)
    {
        foreach (var p in perfiles.ToList()) T.RetirarPerfil(p.IdPerfil);
        RefrescarPerfiles();
        CambiadoAqui("Perfiles");
    }

    private async Task NuevoPerfilAsync()
    {
        if (Dialogos.PedirPerfilNuevo(string.IsNullOrWhiteSpace(_filtroPerfiles) ? null : _filtroPerfiles.Trim()) is not { } datos) return;
        var r = await Servicios.Perfiles.AltaAsync(datos.Nombre, datos.Descripcion);
        if (!r.EsCorrecto)
        {
            MostrarError("No he podido crear el perfil", r.Error!);
            return;
        }
        _catalogoPerfiles = [.. _catalogoPerfiles, r.Valor];
        _filtroPerfiles = "";
        Avisar(nameof(FiltroPerfiles));
        Asignar([new PerfilItemVM(r.Valor.IdPerfil, r.Valor.Nombre, r.Valor.Descripcion, true)]);
        AvisoEstado($"Hecho: he creado el perfil «{r.Valor.Nombre}» en el catálogo y lo he asignado a esta ficha (se guarda con la ficha).");
    }

    // ---------- notas ----------
    public string? Notas { get => T.Notas; set => Texto(T.Notas, value, v => T.Notas = v, nameof(Notas)); }
    public string? NotasInternas { get => T.NotasInternas; set => Texto(T.NotasInternas, value, v => T.NotasInternas = v, nameof(NotasInternas)); }

    // ---------- historial ----------
    public ObservableCollection<MovimientoVM> Movimientos { get; } = [];
    private bool _historialCargado;
    private EstadoVista _estadoHistorial = EstadoVista.Cargando;
    public EstadoVista EstadoHistorial { get => _estadoHistorial; private set => Fijar(ref _estadoHistorial, value); }
    private string _mensajeHistorial = "";
    public string MensajeHistorial { get => _mensajeHistorial; private set => Fijar(ref _mensajeHistorial, value); }
    public ICommand RecargarHistorialCommand { get; }

    private async Task CargarHistorialAsync()
    {
        _historialCargado = true;
        if (T.EsNuevo)
        {
            EstadoHistorial = EstadoVista.Vacio;
            MensajeHistorial = "La ficha aún no se ha guardado: su historial empieza al guardarla.";
            return;
        }
        EstadoHistorial = EstadoVista.Cargando;
        try
        {
            var lista = await Servicios.Repositorio.HistorialAsync(T.IdTercero);
            Movimientos.Clear();
            foreach (var m in lista) Movimientos.Add(new MovimientoVM(m));
            EstadoHistorial = lista.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
            Avisar(nameof(Cabeceras));
            MensajeHistorial = "Esta ficha no tiene cambios registrados desde que se migró. Cada guardado deja aquí una línea por dato cambiado.";
        }
        catch (ExcepcionDatos ex)
        {
            EstadoHistorial = EstadoVista.Error;
            MensajeHistorial = ex.Error.TextoOperador();
        }
    }

    // ---------- cambios y errores ----------
    /// <summary>Algo ha cambiado en la copia de trabajo: recalcula cambios, errores, destinatarios y cabecera.</summary>
    internal void Modificado()
    {
        if (_cargando) return;
        Cambios = [.. CambiosFicha.Comparar(_original, T), .. CambiosOperador()];
        if (!TieneCambios) VerCambios = false;
        EstadoDestinatarios = DestinatariosFicha.Calcular(T.DatosContacto);
        foreach (var e in Emails) e.RefrescarImplicitos();
        RecalcularErrores();
        Avisar(nameof(AvisoFacturas), nameof(AvisoAdministrativos), nameof(MostrarEmailAntiguo), nameof(MostrarTelefonoAntiguo), nameof(TelefonoAntiguoValido), nameof(MostrarFichaAntigua), nameof(HayGrupos), nameof(HayRelaciones), nameof(MostrarNotaFacturas), nameof(EtiquetaZona));
        Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Marcas), nameof(Titulo), nameof(Ayuda), nameof(NombreCabecera), nameof(InicialesCabecera), nameof(TipoTexto),
            nameof(LineaDatos), nameof(Insignias), nameof(PuedeActivarOperador), nameof(AyudaActivarOperador), nameof(NombreAccesoOperador), nameof(PuedePasarOperador), nameof(AyudaEnviarWhatsApp), nameof(AvisosPor), nameof(AyudaAvisosPor));
    }

    private void CambiadoAqui(string campo)
    {
        Tocar(T, campo);
        Modificado();
    }

    private void Texto(string? actual, string? nuevo, Action<string?> fijar, string propiedad)
    {
        if (string.Equals(actual ?? "", nuevo ?? "", StringComparison.Ordinal)) return;
        fijar(nuevo);
        Avisar(propiedad);
        CambiadoAqui(propiedad);
    }

    internal void Tocar(object modelo, string campo) => _tocados.Add((modelo, campo));

    private IEnumerable<ParteFicha> Partes() =>
        Domicilios.Cast<ParteFicha>().Concat(Emails).Concat(Telefonos).Concat(Grupos).Concat(Relaciones).Concat([CuentaCliente, CuentaRetencion, CuentaProveedor, CuentaAcreedor, CuentaEmpleado, CuentaDividendos, CuentaRetencionDividendos]);

    private void RecalcularErrores()
    {
        _errores = ValidacionFicha.Revisar(T, Domicilios, T.Roles.Proveedor is { Activo: true } && _original.Roles.Proveedor is not { Activo: true }).Concat(Partes().SelectMany(p => p.ErroresPropios())).Concat(ErroresNacimiento()).Concat(_erroresGuardado).ToList();
        foreach (var p in Partes()) p.RefrescarErrores();
        foreach (var c in new[] { "TipoPersona", nameof(NombrePersona), nameof(RazonSocial), nameof(Nif), nameof(NombreAntiguo), nameof(EmailPrincipal), nameof(IbanCliente), nameof(ZonaFiscal), nameof(TextoFechaNacimiento) })
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(c));
        if (_intentoGuardar) RellenarResumen();
        Avisar(nameof(Marcas), nameof(Cabeceras));
    }

    private static readonly string[] _nombresPestanas = ["Tercero", "Roles", "Perfiles", "Ventas", "Cobros", "Compras", "Nóminas", "Contabilidad", "Notas", "Documentos", "Tareas", "WhatsApp", "Historial"];

    /// <summary>Título, número (perfiles, movimientos) y marca de cada pestaña.</summary>
    public IReadOnlyList<CabeceraPestana> Cabeceras
    {
        get
        {
            var marcas = Marcas;
            return _nombresPestanas.Select((n, i) => new CabeceraPestana(n,
                i == (int)PestanaFicha.Perfiles && PerfilesAsignados.Count > 0 ? PerfilesAsignados.Count.ToString() :
                i == (int)PestanaFicha.Historial && Movimientos.Count > 0 ? Movimientos.Count.ToString() : null, marcas[i])).ToList();
        }
    }

    /// <summary>Marca de cada pestaña, en el orden de <see cref="PestanaFicha"/>: punto si tiene cambios, triángulo si tiene errores.</summary>
    public IReadOnlyList<MarcaPestana> Marcas => Enum.GetValues<PestanaFicha>()
        .Select(p => new MarcaPestana(_cambios.Any(c => c.Pestana == p), _intentoGuardar && _errores.Any(e => e.Pestana == p))).ToList();

    /// <summary>Mensaje de error de un campo si debe verse (el campo se ha tocado o ya se ha intentado guardar).</summary>
    internal string? ErrorVisible(object modelo, string campo)
    {
        var e = _errores.FirstOrDefault(x => ReferenceEquals(x.Objeto, modelo) && x.Campo == campo);
        return e is not null && (_intentoGuardar || _tocados.Contains((modelo, campo))) ? e.Mensaje : null;
    }

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    public bool HasErrors => _errores.Any(e => ReferenceEquals(e.Objeto, T));
    public IEnumerable GetErrors(string? propertyName) =>
        propertyName is not null && ErrorVisible(T, propertyName switch { nameof(EmailPrincipal) => "Email", nameof(NombreAntiguo) => "Nombre", _ => propertyName }) is { } e ? new[] { e } : Array.Empty<string>();

    public ObservableCollection<ErrorResumen> Resumen { get; } = [];
    public bool HayResumen => Resumen.Count > 0;
    public string TituloResumen => Resumen.Count == 1 ? "No se ha podido guardar: corrige este dato." : $"No se ha podido guardar: corrige estos {Resumen.Count} datos.";
    public ICommand IrAErrorCommand { get; }

    private void RellenarResumen()
    {
        Resumen.Clear();
        foreach (var e in _errores.OrderBy(e => e.Pestana))
            Resumen.Add(new ErrorResumen(e, $"{NombrePestana(e.Pestana)} · {e.Mensaje}"));
        Avisar(nameof(HayResumen), nameof(TituloResumen));
    }

    /// <summary>La vista lleva el cursor al campo del error (pestaña, objeto y campo).</summary>
    public event EventHandler<ErrorFicha>? NavegarAError;

    private void IrAError(ErrorFicha e)
    {
        PestanaActiva = (int)e.Pestana;
        NavegarAError?.Invoke(this, e);
    }

    private static string NombrePestana(PestanaFicha p) => p switch
    {
        PestanaFicha.Tercero => "Tercero",
        PestanaFicha.Roles => "Roles",
        PestanaFicha.Perfiles => "Perfiles",
        PestanaFicha.Notas => "Notas",
        _ => p.ToString()
    };

    // ---------- guardar ----------
    private bool _guardando;
    public bool Guardando { get => _guardando; private set => Fijar(ref _guardando, value); }
    public ICommand GuardarCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand VerCambiosCommand { get; }
    public ICommand IrARolCommand { get; }
    public ICommand ElegirTipoCommand { get; }
    public ICommand RecargarCommand { get; }

    private IReadOnlyList<ErrorFicha> _erroresGuardado = [];

    public async Task<bool> GuardarAsync()
    {
        if (Guardando) return false;
        _intentoGuardar = true;
        _erroresGuardado = [];
        // Confirma las cuentas escritas y aún sin comprobar (el foco puede seguir en el campo).
        foreach (var c in new[] { CuentaCliente, CuentaRetencion, CuentaProveedor, CuentaAcreedor, CuentaEmpleado, CuentaDividendos, CuentaRetencionDividendos }) await c.ConfirmarAsync();
        RecalcularErrores();
        if (_errores.Count > 0)
        {
            GuardadoFallido = true;
            Avisar(nameof(HayResumen));
            return false;
        }

        // El rol de operador se comprueba antes de guardar nada (permiso, persona física, administradores).
        var operador = await ComprobarOperadorAsync();
        if (!operador.EsCorrecto)
        {
            _erroresGuardado = operador.Errores.Select(ErrorDeGuardado).ToList();
            RecalcularErrores();
            GuardadoFallido = true;
            Avisar(nameof(HayResumen));
            return false;
        }

        var antes = _original;
        // Otra subcuenta en un rol: se pregunta antes de guardar si se pasan también sus apuntes (terceros/roles/cambio-subcuenta).
        var traslados = await PreguntarCambiosSubcuentaAsync(antes);
        if (traslados is null) return false;
        var subcuentas = await CrearSubcuentasAlGuardarAsync();
        Guardando = true;
        try
        {
            var copia = T.Clonar();
            var r = await Task.Run(() => Servicios.Repositorio.GuardarAsync(copia, Servicios.Actor));
            if (!r.EsCorrecto)
            {
                _erroresGuardado = r.Errores.Select(ErrorDeGuardado).ToList();
                RecalcularErrores();
                GuardadoFallido = true;
                return false;
            }
            var nombre = r.Valor.Nombre;
            // El nombre del tercero sale en los asientos de banco de sus movimientos N43 (norma43/conciliacion/actualizar-textos).
            if (antes is { EsNuevo: false } && !string.Equals(antes.Nombre, nombre, StringComparison.Ordinal) && Servicios.AsientosBanco is { } banco)
            {
                try
                {
                    if ((await banco.TerceroCambiadoAsync(r.Valor.IdTercero, Servicios.Actor)).Aviso is { } avisoBanco) subcuentas.Add(avisoBanco);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    subcuentas.Add("No he podido actualizar el nombre en sus asientos de banco (puede que la base de datos no estuviera disponible en ese momento): " +
                        "hazlo desde Líneas N43 con «Actualizar textos del asiento».");
                }
            }
            _rolNuevo = null;
            if (await GuardarOperadorAsync(r.Valor.IdTercero) is { } avisoOperador) subcuentas.Add(avisoOperador);
            subcuentas.AddRange(await TrasladarSubcuentasAsync(traslados, nombre));
            if (antes is not null) subcuentas.AddRange(await EliminarSubcuentasQuitadasAsync(antes, r.Valor));
            await MostrarAsync(r.Valor);
            GuardadoFallido = false;
            Resumen.Clear();
            Avisar(nameof(HayResumen));
            _modulo?.FichaGuardada(this);
            AvisoEstado(string.Join(" ", [$"Hecho: he guardado la ficha de {nombre}.", .. subcuentas]));
            return true;
        }
        catch (ConflictoConcurrenciaException ex)
        {
            GuardadoFallido = true;
            var opcion = Dialogos.Preguntar("Ficha modificada por otra persona",
                $"No he guardado tus cambios en {NombreCabecera} porque otra persona ha cambiado la ficha mientras la editabas. " +
                "Si recargo la ficha verás sus cambios, pero perderás los tuyos; puedes anotarlos antes con «Ver cuáles».",
                DescribirCambios(),
                new OpcionMensaje("Seguir editando", "No recarga: puedes copiar tus cambios antes", Principal: true, Cancelar: true),
                new OpcionMensaje("Recargar la ficha", "Pierde tus cambios y muestra la ficha tal como está guardada ahora", Peligro: true));
            _ = ex;
            if (opcion == 1) await CargarAsync(T.IdTercero);
            return false;
        }
        catch (ExcepcionDatos ex)
        {
            GuardadoFallido = true;
            var opcion = Dialogos.Preguntar("No he podido guardar la ficha",
                $"No he podido guardar la ficha de {NombreCabecera}: {ex.Error.Mensaje} Tus cambios siguen en la ficha; no se ha guardado nada a medias.",
                new[] { ex.Error.Causa, ex.Error.AccionCorrectora }.OfType<string>().ToList(),
                new OpcionMensaje("Reintentar", "Vuelve a intentar guardar ahora", Principal: true),
                new OpcionMensaje("Seguir editando", "Deja los cambios en la ficha para guardarlos más tarde", Cancelar: true));
            Guardando = false;
            if (opcion == 0) return await GuardarAsync();
            return false;
        }
        finally
        {
            Guardando = false;
        }
    }

    /// <summary>Lleva un error del ente al campo que lo corrige (o al resumen, si no tiene campo).</summary>
    private ErrorFicha ErrorDeGuardado(Error e)
    {
        var texto = e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "");
        return e.Codigo switch
        {
            "Tercero.SinTipo" => new(PestanaFicha.Tercero, T, "TipoPersona", texto),
            "Tercero.SinNombre" => new(PestanaFicha.Tercero, T, T.TipoPersona == TipoPersona.Fisica ? nameof(NombrePersona) : "Nombre", texto),
            "Tercero.SinRazonSocial" => new(PestanaFicha.Tercero, T, nameof(RazonSocial), texto),
            "Tercero.EmailLargo" => new(PestanaFicha.Tercero, T, "Email", texto),
            "Tercero.IbanNoValido" => new(PestanaFicha.Roles, T, nameof(IbanCliente), texto),
            "Tercero.NacimientoFuturo" => new(PestanaFicha.Tercero, T, nameof(TextoFechaNacimiento), texto),
            "Tercero.TitularNoExiste" => new(PestanaFicha.Roles, new object(), "", texto),
            var c when c.StartsWith("NIF.", StringComparison.Ordinal) => new(PestanaFicha.Tercero, T, nameof(Nif), texto),
            var c when c.StartsWith("Contactos.", StringComparison.Ordinal) || c.StartsWith("Relaciones.", StringComparison.Ordinal) => new(PestanaFicha.Tercero, new object(), "", texto),
            var c when c.StartsWith("Perfiles.", StringComparison.Ordinal) => new(PestanaFicha.Perfiles, new object(), "", texto),
            var c when c.StartsWith("Roles.", StringComparison.Ordinal) || c.StartsWith("Cuentas.", StringComparison.Ordinal) || c.StartsWith("Seguridad.", StringComparison.Ordinal)
                => new(PestanaFicha.Roles, new object(), "", texto),
            _ => new(PestanaFicha.Tercero, new object(), "", texto),
        };
    }

    // ---------- avisos y errores puntuales ----------
    internal void AvisoEstado(string texto) => _modulo?.Avisar(texto);

    internal void MostrarError(string titulo, Error error) =>
        Dialogos.MostrarErrores(titulo, [error], null, new OpcionMensaje("Volver a la ficha", "Cierra este aviso", Principal: true, Cancelar: true));

    public static string Iniciales(string nombre)
    {
        var partes = (nombre ?? "").Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length > 1 && char.IsLetter(p[0]) && !EsParticula(p)).Take(2).ToList();
        return partes.Count == 0 ? "?" : string.Concat(partes.Select(p => char.ToUpperInvariant(p[0])));
    }

    private static bool EsParticula(string p) => p.ToLowerInvariant() is "de" or "del" or "la" or "las" or "los" or "y" or "sl" or "sa" or "slu" or "cb" or "sll";

    private sealed class ComparadorTocado : IEqualityComparer<(object, string)>
    {
        public bool Equals((object, string) x, (object, string) y) => ReferenceEquals(x.Item1, y.Item1) && x.Item2 == y.Item2;
        public int GetHashCode((object, string) obj) => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Item1), obj.Item2);
    }
}

/// <summary>Opción del desplegable «Cargo en la junta» del rol Socio.</summary>
public sealed record OpcionCargoJunta(string? Valor, string Texto);
