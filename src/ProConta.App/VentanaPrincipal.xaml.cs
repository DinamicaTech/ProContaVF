using ProConta.UI.Base.Preferencias;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Compras.Facturas;
using ProConta.Compras.Integraciones;
using ProConta.Compras.Reconocimiento;
using ProConta.Compras.UI.VistaModelos;
using ProConta.Compras.UI.Vistas;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Correo;
using ProConta.Correo.Mantenimiento;
using ProConta.Correo.UI.VistaModelos;
using ProConta.Correo.UI.Vistas;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Documentos;
using ProConta.Facturacion.Facturas;
using ProConta.Informes;
using ProConta.Informes.Excel;
using ProConta.Facturacion.Programadas;
using ProConta.Facturacion.Mantenimiento;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.Facturacion.UI.Vistas;
using ProConta.Mantenimiento;
using ProConta.Mantenimiento.UI;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.FormasPago;
using ProConta.Organizacion.Geografia;
using ProConta.Organizacion.Mantenimiento;
using ProConta.Organizacion.Sociedades;
using ProConta.Plataforma.Configuracion;
using ProConta.Seguridad.Acceso;
using ProConta.Seguridad.Permisos;
using ProConta.Terceros;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.Roles;
using ProConta.Terceros.UI.Vistas;
using ProConta.Terceros.UI.VistaModelos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;

namespace ProConta.App;

/// <summary>
/// Opción de la navegación lateral (un área o, sangrada, una de sus pantallas). Los grupos con más de tres opciones
/// empiezan plegados y su título los despliega o pliega en lugar de abrir una pantalla (MenuPlegable).
/// </summary>
public sealed class OpcionNavegacion(string titulo, Geometry? icono, bool disponible, bool activa, string ayuda, ICommand? comando = null, bool EsHija = false, bool EsNieta = false)
    : ProConta.UI.Base.Navegacion.OpcionPlegable
{
    private ICommand? _plegar;

    public string Titulo { get; } = titulo;
    public Geometry? Icono { get; } = icono;
    public bool Disponible { get; } = disponible;
    public bool Activa { get; } = activa;
    public override string Ayuda { get; } = ayuda;
    public bool EsHija { get; } = EsHija;
    /// <summary>Tercer nivel del menú: una opción dentro de un submenú (p. ej. Contabilidad › Fin de ejercicio › Amortización de activos).</summary>
    public bool EsNieta { get; } = EsNieta;
    public override int Nivel => EsNieta ? 2 : EsHija ? 1 : 0;

    /// <summary>En un grupo plegable, despliega o pliega; en los demás, abre su pantalla.</summary>
    public ICommand? Comando => EsPlegable ? _plegar : comando;

    /// <summary>Conecta el título de un grupo plegable con el menú al que pertenece.</summary>
    public void ConectarPlegado(Action alternar) => _plegar = new ComandoDelegado(alternar);

    /// <summary>Identidad de la opción para los accesos rápidos: su título (la misma opción en dos sitios del menú es una sola).</summary>
    public string Id => Titulo;

    /// <summary>Lo que hace la opción (también en un grupo plegable, donde <see cref="Comando"/> despliega).</summary>
    public ICommand? ComandoOpcion => comando;

    /// <summary>Se puede tener como acceso rápido: abre una pantalla o un proceso, no es un título de grupo ni Inicio (usabilidad/accesos-rapidos-personalizables).</summary>
    public bool PuedeSerAcceso { get; set; }

    private bool _enAccesos;

    /// <summary>Está en los accesos rápidos del operador: lleva una estrella en el menú.</summary>
    public bool EnAccesos { get => _enAccesos; set => Fijar(ref _enAccesos, value); }

    public Thickness Sangria => EsNieta ? new Thickness(28, 0, 0, 0) : EsHija ? new Thickness(14, 0, 0, 0) : new Thickness(0);
    public FontWeight Peso => EsHija && !EsPlegable || EsNieta ? FontWeights.Normal : FontWeights.SemiBold;
    public bool ConPunto => EsHija || EsNieta;
}

/// <summary>
/// Ventana principal (plataforma/contenedor): cabecera con sociedad, ejercicio y operador, navegación lateral con
/// separador, área de trabajo con pestañas (cambios pendientes, guardar con la tecla del catálogo de atajos, Ctrl+G, aviso al cerrar o salir) y
/// barra de estado con la ubicación de datos, la versión del esquema, las pantallas abiertas y los avisos.
/// </summary>
public partial class VentanaPrincipal : Window
{
    private double _anchoNavegacion = 228;
    private readonly AreaTrabajo _area;
    private readonly ModuloTerceros _terceros;
    private readonly ProConta.Contabilidad.UI.Mayor.ModuloMayor _mayor;
    private readonly ProConta.Contabilidad.UI.Asientos.ModuloAsientos _asientos;
    private readonly ProConta.Contabilidad.UI.Diario.ModuloDiario _diario;
    private readonly ProConta.Contabilidad.UI.ListaAsientos.ModuloListaAsientos _listaAsientos;
    private readonly ProConta.Contabilidad.UI.TipologiasAsientos.ModuloTipologiasAsientos _tipologiasAsientos;
    private readonly ProConta.Contabilidad.UI.Liquidacion.ModuloLiquidacionIva _liquidacionIva;
    private readonly ProConta.Contabilidad.UI.ModelosTributarios.ModuloModelosTributarios _modelos;
    private readonly ProConta.Contabilidad.UI.Dividendos.ModuloRepartoDividendos _dividendos;
    private readonly ProConta.Contabilidad.UI.Certificados.ModuloCertificados _certificados;
    private readonly ProConta.Contabilidad.UI.Dividendos.ModuloAplicacionResultado _aplicacionResultado;
    private readonly ProConta.Contabilidad.UI.Prorrata.ModuloRegularizacionProrrata _prorrata;
    private readonly ProConta.Contabilidad.UI.BienesInversion.ModuloBienesInversion _bienesInversion;
    private readonly ProConta.Contabilidad.Iva.ServicioBienesInversion _servicioBienesInversion;
    private readonly ProConta.Contabilidad.UI.ImpuestoSociedades.ModuloImpuestoSociedades _impuestoSociedades;
    private readonly ProConta.Contabilidad.UI.Cierre.ModuloCierreEjercicio _cierreEjercicio;
    private readonly ProConta.Contabilidad.UI.CuentasAnuales.ModuloCuentasAnuales _cuentasAnuales;
    private readonly ProConta.Contabilidad.UI.Legalizacion.ModuloLegalizacion _legalizacion;
    private readonly ProConta.Contabilidad.UI.FacturasPendientes.ModuloFacturasPendientes _facturasPendientes;
    private readonly ProConta.Contabilidad.UI.Amortizacion.ModuloAmortizacion _amortizacion;
    private readonly ProConta.Contabilidad.UI.Saldos.ModuloRecalcularSaldos _recalcularSaldos;
    private readonly ProConta.Contabilidad.UI.ReinicioCuadre.ModuloReinicioCuadre _reinicioCuadre;
    private readonly ProConta.Contabilidad.UI.NumeracionFacturas.ModuloNumeracionFacturas _numeracionFacturas;
    private readonly ProConta.Contabilidad.UI.Centimos.ModuloCentimos _centimos;
    private readonly ProConta.Activos.UI.ModuloActivos _activos;
    private readonly ProConta.Documentos.UI.ModuloDocumentos _documentos;
    private readonly ProConta.Tareas.UI.ModuloTareas _tareas;
    /// <summary>Contabilidad › Cierre mensual (contabilidad/procesos/cierre-mensual): la lista de comprobación de cada mes.</summary>
    private readonly ProConta.Inicio.UI.CierreMensual.ModuloCierreMensual _cierreMensual;
    private readonly ProConta.Documentos.ServicioDocumentos _servicioDocumentos;
    private readonly ModuloFacturacion _facturacion;
    private readonly ModuloCompras _compras;
    private readonly ModuloCorreo _correo;
    private readonly ProConta.Norma43.UI.VistaModelos.ModuloBancos _bancos;
    private readonly ProConta.Norma43.UI.VistaModelos.ModuloLineasN43 _lineasN43;
    /// <summary>«Ver la factura» y «Ver la línea N43» de un asiento en el Diario, el Mayor y la ventana del asiento (contabilidad/asientos 2026-11-30).</summary>
    private readonly ProConta.Contabilidad.UI.Asientos.EnlacesOrigenAsiento _enlacesOrigen;
    private readonly ProConta.Nominas.UI.VistaModelos.ModuloNominas _nominas;
    private readonly CoordinadorCorreo _coordinadorCorreo;
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    /// <summary>PayPal devuelve páginas de hasta 500 movimientos: más margen que el resto de integraciones.</summary>
    /// <summary>Servicio libre del Catastro, sin clave (activos/ficha-de-activo 2026-12-10 19:42).</summary>
    private static readonly ProConta.Activos.Gestion.ConsultaCatastro Catastro = new(Http);

    private static readonly System.Net.Http.HttpClient HttpPayPal = new() { Timeout = TimeSpan.FromSeconds(60) };
    /// <summary>GitHub (informes/mayor-interactivo): la página cifrada del mayor puede pesar varios MB.</summary>
    private static readonly System.Net.Http.HttpClient HttpGitHub = new() { Timeout = TimeSpan.FromSeconds(120) };
    /// <summary>Graph API de Meta (integraciones/whatsapp E2): envío de plantillas y lectura de la lista de plantillas.</summary>
    private static readonly System.Net.Http.HttpClient HttpWhatsApp = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly Func<PantallaMantenimientoVM> _crearMantenimiento;
    private PantallaMantenimientoVM? _mantenimiento;
    private readonly Func<PestanaImportarContaSol> _crearImportacionContaSol;
    private PestanaImportarContaSol? _importacionContaSol;
    private readonly DispatcherTimer _borrarAviso;
    private ProConta.WhatsApp.UI.ModuloWhatsApp? _whatsApp;
    private DispatcherTimer? _recogerWhatsApp;
    private bool _saliendo;

    public VentanaPrincipal(ContextoAcceso contexto, UbicacionDatos ubicacion, int versionEsquema, IBaseDatos bd, InfoEntorno entorno)
    {
        _entorno = entorno;
        AlternarNavegacionCommand = new ComandoDelegado(_ => AlternarNavegacion());
        // Recoge antes el campo que se está escribiendo (usabilidad/guardar-en-un-paso): Ctrl+G guarda sin salir de él.
        GuardarActivaCommand = new ComandoDelegado(() =>
        {
            if (!EdicionCampos.Recoger(Keyboard.FocusedElement as DependencyObject, out var motivo)) { if (motivo is not null) _area?.Avisar(motivo); return; }
            if (_area?.Activa is { TieneCambios: true } p) _ = p.GuardarAsync();
        });
        CerrarActivaCommand = new ComandoDelegado(() => { if (_area?.Lista.FirstOrDefault(p => p.Activa) is { Cerrable: true } p) p.CerrarCommand.Execute(null); });
        CerrarTodasCommand = new ComandoDelegado(() => { if (_area?.HayCerrables == true) _ = _area.CerrarTodasAsync(TextosCambios.CerrarTodas); });
        InitializeComponent();

        var sesion = contexto.Sesion;
        _sesionAcceso = sesion;
        _operadoresSesion = new ServicioOperadores(bd);
        var ejercicio = contexto.Contexto.Ejercicio;
        // Una fecha escrita sin año («1/3») toma el año del ejercicio de trabajo, en todas las pantallas (usabilidad 2026-12-21).
        ProConta.UI.Base.Formato.Formatos.EjercicioDeTrabajo = ejercicio;
        Title = $"ProContaVF · {contexto.RazonSocial} · {ejercicio}";
        TextoSociedad.Text = contexto.RazonSocial;
        TextoEjercicio.Text = $"Ejercicio {ejercicio}";
        TextoOperador.Text = sesion.NombreOperador;
        TextoIniciales.Text = Iniciales(sesion.NombreOperador);
        TextoDatos.Text = $"Datos: {System.IO.Path.GetFileName(ubicacion.RutaBaseDatos)} · conectado";
        TextoDatos.ToolTip = ubicacion.RutaBaseDatos;
        TextoEsquema.Text = $"Esquema versión {versionEsquema}";
        TextoVersion.Text = App.Version;
        if (entorno.EsPruebas)
        {
            Title = "PRUEBAS · " + Title;
            FranjaPruebas.Visibility = Visibility.Visible;
            TextoFranjaPruebas.Text = "ENTORNO DE PRUEBAS" + (entorno.CopiaFecha is DateTime f ? $" · copia de producción del {f:dd/MM/yyyy HH:mm}" : "") + " · lo que hagas aquí no afecta a producción";
            TextoDatos.Text = "PRUEBAS · " + TextoDatos.Text;
            TextoDatos.ToolTip = $"{ubicacion.RutaBaseDatos}{Environment.NewLine}Copia de pruebas{(entorno.CopiaOrigen is { } o ? $" de {o}" : "")}.";
        }

        _borrarAviso = new DispatcherTimer(TimeSpan.FromSeconds(12), DispatcherPriority.Background, (_, _) => { TextoAviso.Text = ""; _borrarAviso!.Stop(); }, Dispatcher);
        _borrarAviso.Stop();
        // F11 en cualquier tabla (usabilidad 2026-11-29): el resultado de la exportación sale en la barra de estado.
        EventHandler<string> avisoExportacion = (_, texto) => Avisar(texto);
        ProConta.UI.Base.Tablas.ExportacionTablas.Aviso += avisoExportacion;
        Closed += (_, _) => ProConta.UI.Base.Tablas.ExportacionTablas.Aviso -= avisoExportacion;
        _area = new AreaTrabajo(AreaVistas, Avisar);
        _area.PropertyChanged += (_, _) => RefrescarEstado();
        IniciarAtajos(bd);
        TiraPestanas.ItemsSource = _area.Lista;
        // Inicio (pantalla-de-inicio): indicadores y gráficos del ejercicio de trabajo; cada indicador abre su pantalla si ya existe.
        // Las mismas acciones abren también la pantalla de cada punto del cierre mensual (contabilidad/procesos/cierre-mensual).
        var accionesInicio = new ProConta.Inicio.UI.AccionesInicio(
                AbrirFacturas: () => _facturacion!.AbrirListado(),
                AbrirPerdidasYGanancias: () => _ = GenerarBalanceAsync(ProConta.Contabilidad.Balances.TipoBalance.PerdidasYGanancias),
                AbrirBancos: () => _bancos!.Abrir(),
                AbrirMayor: cuentasMayor => _mayor!.Abrir(cuentasMayor),
                AbrirBalanceSituacion: () => _ = GenerarBalanceAsync(ProConta.Contabilidad.Balances.TipoBalance.Situacion))
            {
                // Pantallas donde se resuelve cada elemento de la salud de la contabilidad (fase 3).
                // Ventas por facturar desde la salud y la agenda: las pendientes de todos los ejercicios, como cuenta el aviso.
                AbrirVentas = () => _facturacion!.AbrirVentasPendientes(),
                // Avisos de las cerraduras Nuki (integraciones/nuki/gestion-cerraduras): abren la pestaña «Cerraduras».
                AbrirCerradurasNuki = () => _facturacion!.AbrirCerradurasNuki(),
                AbrirWhatsApp = () => _whatsApp?.AbrirPantalla(_area, ProConta.WhatsApp.UI.FiltroConversaciones.NoLeidas),
                // Bloque «WhatsApp sin leer» (integraciones/whatsapp E4): chats sin leer y abrir uno.
                AbrirChatWhatsApp = movil => _whatsApp?.AbrirPantalla(_area, movil: movil),
                LeerWhatsAppSinLeer = LeerWhatsAppInicioAsync,
                // Bloque «Mensajes de Avaibook» (integraciones/whatsapp E5): reservas con mensajes del huésped sin ver y abrir los de una.
                LeerMensajesAvaibook = LeerMensajesAvaibookInicioAsync,
                AbrirMensajesReserva = id => _ = _facturacion?.AbrirMensajesReservaAsync(id),
                AbrirLineasN43 = () => _lineasN43!.Abrir(),
                AbrirFacturasCompra = () => _compras!.AbrirRecibidas(),
                AbrirFacturasRecurrentes = () => _compras!.AbrirRecurrentes(),
                AbrirDiario = () => _diario!.Abrir(),
                // Controles del informe para la gestoría en la salud: genera el informe de ese trimestre y lo abre.
                AbrirInformeGestoria = trimestre => _ = GenerarInformeGestoriaAsync(trimestre),
                AbrirLiquidacionIva = () => _liquidacionIva!.Abrir(),
                AbrirAmortizacion = () => _amortizacion!.Abrir(),
                AbrirCentimosResiduales = () => _centimos!.Abrir(),
                AbrirTerceros = () => _terceros!.AbrirBuscador(),
                AbrirNominas = () => _nominas!.Abrir(null),
                AbrirParametros = clave => AbrirParametros(clave),
                // Agenda (fase 4).
                AbrirProgramadas = () => _facturacion!.AbrirProgramadas(),
                AbrirAutomatizaciones = () => _ = AbrirAutomatizacionesAsync(),
                // Plazos de los modelos (contabilidad/modelos-tributarios): abren Modelos tributarios en su periodo.
                AbrirModelosTributarios = (modelo, periodo) => _ = AbrirModelosAsync(modelo, periodo),
                // Aviso «Comisiones sin compensar» (facturacion/reservas/compensacion-comision/pantalla): abre Ventas › Compensar comisiones.
                AbrirCompensacionComisiones = () => _compras!.AbrirCompensacionComisiones(),
                // Aviso «Subcuentas sin descripción» (contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-17).
                CompletarDescripcionSubcuentas = () => CompletarDescripcionSubcuentasAsync(bd),
                // Tarjeta «Revisiones de renta IPC/IRAV» (facturacion/contratos 2026-12-04 19:12).
                AbrirRevisionesRenta = () => _facturacion!.AbrirRevisiones(),
                LeerRevisionesRenta = () => LeerRevisionesInicioAsync(contexto.Contexto.IdSociedad),
                // Agenda y aviso de salud del impuesto turístico (facturacion/reservas/impuesto-turistico): abren el informe en su semestre.
                AbrirImpuestoTuristico = periodo => _ = AbrirImpuestoTuristicoAsync(periodo),
                // Tareas en la agenda (tareas 2026-12-15): se abren, se hacen y se aplazan desde Inicio.
                AbrirTarea = t => _ = _tareas!.AbrirAsync(t.Id),
                MenuTarea = t => _tareas!.CrearMenu([t], enInicio: true),
                // «Mayor de todas las subcuentas» de los avisos (pantalla-de-inicio 2026-12-16): sustituye las recientes del Mayor.
                RepasarEnMayor = (cuentasMayor, origen) => _mayor!.RepasarCuentas(cuentasMayor, origen),
                // Línea «Cierre mensual» de la salud (pantalla-de-inicio 2026-12-28): los 12 meses con la revisión de la Salud ya hecha, y cada mes abre
                // Contabilidad › Cierre mensual en él si el operador tiene su permiso.
                LeerCierreMensual = informe => new ProConta.Inicio.CierreMensual.ServicioCierreMensual(bd, new ProConta.Inicio.Salud.FuenteSaludAccess(bd))
                    .ListaAsync(contexto.Contexto.IdSociedad, ejercicio, informe),
                PuedeCierreMensual = () => new AutorizadorAccionesAccess(bd, new ServicioOperadores(bd), sesion.IdOperador).PuedeAsync(Acciones.CierreMensual),
                AbrirCierreMensual = mes => _ = AbrirCierreMensualAsync(
                    () => new AutorizadorAccionesAccess(bd, new ServicioOperadores(bd), sesion.IdOperador).PuedeAsync(Acciones.CierreMensual), mes),
            };
        var inicio = ProConta.Inicio.UI.ModuloInicio.Crear(
            new ProConta.Inicio.ServicioInicio(new ProConta.Inicio.FuenteInicioAccess(bd)),
            new ProConta.Inicio.UI.ContextoInicio(contexto.Contexto.IdSociedad, ejercicio, contexto.RazonSocial, Avisar),
            accionesInicio,
            () => this,
            // La salud guarda su recuento diario (HistoricoSalud) para la tendencia «desde el lunes» (fase 4).
            new ProConta.Inicio.Salud.ServicioSalud(new ProConta.Inicio.Salud.FuenteSaludAccess(bd), historico: new ProConta.Inicio.Salud.HistoricoSaludAccess(bd)),
            new ProConta.Inicio.Bloques.ServicioBloques(new ProConta.Inicio.Bloques.FuenteBloquesAccess(bd)));
        _area.AbrirFija(inicio);

        var cuentas = new CatalogoCuentasAccess(bd);
        // Al cambiar a mano la cuenta de un asiento de factura o de banco, su documento de origen la sigue (contabilidad/asientos 2026-11-29 09:30).
        OrigenesAsiento.Registrar(new ProConta.Compras.Facturas.OrigenAsientoCompras(), new ProConta.Facturacion.Facturas.OrigenAsientoVentas(),
            new ProConta.Norma43.Conciliacion.OrigenAsientoN43());
        // Ventas, compras y terceros actualizan los textos de los asientos de banco enlazados (norma43/conciliacion/actualizar-textos).
        var asientosBanco = new ProConta.Norma43.Conciliacion.AsientosBancoN43(bd);
        var puedeEliminarTerceros = new AutorizadorAccionesAccess(bd, new ServicioOperadores(bd), sesion.IdOperador);
        var servicios = new ServiciosTerceros(
            new RepositorioTercerosAccess(bd), new BuscadorTerceros(bd), new CatalogoPerfilesAccess(bd), new ServicioRoles(bd, cuentas), cuentas,
            () => new FuenteGeografiaAccess(bd).CargarAsync(), contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador),
            new SubcuentasRoles(bd, cuentas), asientosBanco,
            // Al cambiar la subcuenta de un rol se ofrece pasar sus apuntes (terceros/roles/cambio-subcuenta).
            new CambioSubcuentaTercero(bd, cuentas, new MotorAsientosAccess(bd), asientosBanco),
            // Mandato SEPA del cliente: el acreedor es la sociedad activa (terceros/roles/mandato-sepa).
            new ProConta.Terceros.Roles.LectorAcreedorSepa(bd),
            // El buscador de subcuentas muestra el centro de coste por defecto (contabilidad/cuenta-contable 2026-11-28).
            new CatalogoCentrosCosteAccess(bd),
            // Eliminar y fusionar fichas desde el menú contextual del buscador (terceros/tercero 2026-11-30), con su permiso.
            new BajasFusionesTerceros(bd, cuentas, new CambioSubcuentaTercero(bd, cuentas, new MotorAsientosAccess(bd), asientosBanco),
                () => puedeEliminarTerceros.PuedeAsync(Acciones.TercerosEliminarFusionar)),
            // Mandatos SEPA guardados por cliente y empresa (facturacion/remesas-sepa 2026-12-12).
            new ProConta.Terceros.Roles.RepositorioMandatosSepa(bd));
        // Ventana común «Buscar tercero» para todas las pantallas que eligen uno (terceros/pantallas 2026-12-15 22:33).
        var selectorTerceros = new SelectorTerceros(servicios.Buscador, () => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? this);
        _terceros = new ModuloTerceros(servicios, _area, new DialogosTerceros(servicios))
        {
            PuedeEliminarOFusionar = () => puedeEliminarTerceros.PuedeAsync(Acciones.TercerosEliminarFusionar),
        };

        // Mayor (contabilidad/mayor): pestaña Contabilidad › Mayor y el mismo control embebido en la ficha de terceros.
        _mayor = new ProConta.Contabilidad.UI.Mayor.ModuloMayor(
            new ProConta.Contabilidad.UI.Mayor.ContextoMayor(new ProConta.Contabilidad.Mayor.FuenteMayorAccess(bd), contexto.Contexto.IdSociedad, ejercicio, contexto.RazonSocial,
                new MotorAsientosAccess(bd), new Actor(sesion.NombreOperador), new ProConta.Contabilidad.Mayor.Numeracion.FuenteNumeracionAccess(bd),
                new CatalogoCentrosCosteAccess(bd)),
            _area, new ProConta.Contabilidad.UI.Mayor.DialogosMayor(() => this));
        _enlacesOrigen = new ProConta.Contabilidad.UI.Asientos.EnlacesOrigenAsiento(new DocumentosOrigenAsiento(bd), Avisar)
        {
            VerLineasN43 = ids => _ = _lineasN43!.AbrirLineasAsync(ids),
            IrFacturaVenta = id => _facturacion!.AbrirFactura(id),
            IrFacturaCompra = id => _compras!.AbrirFactura(id),
            IrNominas = lote => { if (IdDeLote(lote) is { } id) _nominas!.Abrir(id); else Avisar($"No encuentro la importación de nóminas de este asiento (referencia «{lote.ClaveEjecucion}»)."); },
            IrProceso = lote => ProcesoDelLote(lote)?.Invoke(),
            PorQueNoProceso = lote => ProcesoDelLote(lote) is null ? "Este proceso no tiene una pantalla que abrir" : null,
        };
        _mayor.Enlaces = _enlacesOrigen;
        _terceros.MayorEmbebido = cuentas => _mayor.CrearEmbebido(cuentas);
        // Rol «Operador ProConta» en la ficha del tercero (seguridad/pantallas): lo gestionan los administradores.
        _terceros.Operadores = new OperadoresFichaTercero(new ServicioOperadores(bd), sesion.IdOperador, new Actor(sesion.NombreOperador), () => this);
        // Configuración › Grupos y permisos (seguridad/pantallas/grupos-y-permisos): solo quien puede gestionar operadores.
        _crearGruposPermisos = () => new PestanaGruposPermisos(new ServicioGruposPermisos(bd), sesion.IdOperador, new Actor(sesion.NombreOperador),
            idTercero => _terceros.AbrirFicha(idTercero, ProConta.Terceros.UI.Logica.PestanaFicha.Roles), Avisar, () => this);
        _puedeGestionarSeguridad = () => new ServicioOperadores(bd).PuedeGestionarAsync(sesion.IdOperador);
        // Configuración › Automatizaciones (plataforma/automatizaciones): el mismo motor que usa el agente sin pantalla, con su permiso propio.
        _puedeAutomatizaciones = () => new AutorizadorAccionesAccess(bd, new ServicioOperadores(bd), sesion.IdOperador).PuedeAsync(Acciones.Automatizaciones);
        // WhatsApp con la gente de la casa (integraciones/avaibook): aviso del cierre y comando «bloquea», con las claves de AWS para recoger.
        ProConta.WhatsApp.WhatsAppCasa WhatsAppCasa() => new(new ProConta.WhatsApp.ServicioWhatsApp(bd, new ProConta.WhatsApp.ClienteWhatsApp(HttpWhatsApp),
            ProConta.WhatsApp.WhatsAppCasa.CredencialesAws(bd)));
        ProConta.Automatizaciones.MotorAutomatizaciones MotorAutomatizaciones() => new(bd,
            [.. ProConta.Automatizaciones.CatalogoAutomatizaciones.Todas, ProConta.Facturacion.Ventas.AccionEnlaceTasa.Crear(bd, HttpPayPal,
                new ProConta.WhatsApp.EnvioWhatsAppReservas(new ProConta.WhatsApp.ServicioWhatsApp(bd, new ProConta.WhatsApp.ClienteWhatsApp(HttpWhatsApp)))),
                // Cierre de las reservas del día (integraciones/avaibook).
                ProConta.Facturacion.Ventas.AccionCierreReservas.Crear(bd, HttpPayPal, new ProConta.Facturacion.Ventas.AvisoCierreWhatsApp(bd, WhatsAppCasa())),
                new ProConta.Facturacion.Ventas.AccionComandosWhatsApp(ProConta.Facturacion.Ventas.ComandosWhatsAppReservas.Crear(bd, HttpPayPal, WhatsAppCasa()), WhatsAppCasa()),
                // Publicación automática del mayor interactivo (informes/mayor-interactivo/publicacion-automatica).
                ProConta.Informes.MayorWeb.AccionPublicarMayorWeb.Crear(bd, HttpGitHub)],
            avisos: new ProConta.Automatizaciones.EmisorAvisosCorreo(bd, new TransporteSmtpMailKit()), registro: ErroresInesperados.Registro);
        _crearAutomatizaciones = () => new PestanaAutomatizaciones(
            MotorAutomatizaciones(),
            contexto.Contexto.IdSociedad, ubicacion.RutaBaseDatos, entorno.EsPruebas, System.IO.Path.Combine(AppContext.BaseDirectory, "Agente", "ProContaAgente.exe"),
            new Actor(sesion.NombreOperador), Avisar, () => this, AbrirRegistroErrores);
        // Mandato SEPA (terceros/roles/mandato-sepa): HTML › PDF con el motor de informes, A4 vertical, y se abre para imprimirlo.
        _terceros.HtmlAPdf = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(210, 297, 18, 18, 18, 18));
        _terceros.AbrirFichero = ruta =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Avisar($"Mandato guardado en {ruta}, pero Windows no lo ha podido abrir (no hay un visor de PDF asociado). Ábrelo desde el Explorador de Windows."); }
        };
        // Asiento manual (contabilidad/pantallas y contabilidad/plantillas-asiento): nuevo, asistente de corrección y modificar, desde el menú y el Mayor.
        _asientos = new ProConta.Contabilidad.UI.Asientos.ModuloAsientos(
            () => new ProConta.Contabilidad.UI.Asientos.FuenteAsientoManualAccess(bd, contexto.Contexto, new Actor(sesion.NombreOperador)), _area,
            new ProConta.Contabilidad.UI.Asientos.DialogosAsiento(cuentas, new CatalogoCentrosCosteAccess(bd), contexto.Contexto, () => this));
        _mayor.Asientos = _asientos;

        // Facturación de venta (facturacion/pantallas) y Parámetros y tablas (plataforma/mantenimiento).
        var roles = new ServicioRoles(bd, cuentas);
        var sociedades = new ServicioSociedadesAccess(bd);
        var autorizador = new AutorizadorAccionesAccess(bd, new ServicioOperadores(bd), sesion.IdOperador);
        _trimestres = new ServicioTrimestreActivo(bd);
        _ejercicioTrabajo = contexto.Contexto;
        _ = MostrarAvisoEjercicioAsync(sociedades);
        _puedeCambiarTrimestre = () => autorizador.PuedeAsync(Acciones.TrimestreCambiar);
        _puedeVerModelos = () => autorizador.PuedeAsync(Acciones.ModelosVer);
        _puedeCertificados = () => autorizador.PuedeAsync(Acciones.Certificados);
        _ = RefrescarTrimestreAsync();
        var contabilizador = new ContabilizadorVentas(bd, new MotorAsientosAccess(bd), cuentas, roles, sociedades);
        // VeriFactu (facturacion/verifactu): solo actúa con el parámetro general «Activar VeriFactu»; desactivado se valida sin VeriFactu.
        var facturas = new ServicioFacturas(bd, sociedades, new RepositorioTercerosAccess(bd), roles, cuentas, contabilizador, autorizador,
            veriFactu: new ProConta.Facturacion.VeriFactu.ServicioVeriFactu(bd, new ProConta.Facturacion.VeriFactu.ClienteAeatBiblioteca()));
        var apoyo = new ApoyoEditorFacturas(bd, roles);
        var serviciosFacturacion = new ServiciosFacturacion(facturas, new ConsultaFacturas(bd), new CatalogoConceptos(bd, cuentas), apoyo, new CatalogoFormasPagoAccess(bd),
            new LectorConfiguracionEjercicio(bd), contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), new CatalogoCentrosCosteAccess(bd),
            new ServicioProgramadas(bd, sociedades, facturas, autorizador),
            new ServicioPdfFacturas(bd, facturas, sociedades, new GeneradorPdfFastReport(), autorizador), asientosBanco,
            // Revisiones de renta IPC/IRAV (facturacion/contratos 2026-12-04 19:12): índices del INE y avisos al inquilino.
            Revisiones: _revisionesRenta = new ProConta.Facturacion.Programadas.Revision.ServicioRevisionesRenta(bd, facturas, autorizador, null,
                new ProConta.Facturacion.Programadas.Revision.ClienteIndicesIne(Http)));
        // «Ver la factura» de un asiento de venta: el PDF archivado o, si aún no lo está, lo crea y lo archiva (contabilidad/asientos 2026-11-30).
        _enlacesOrigen.VerFacturaVenta = id => VerPdfFacturaVentaAsync(serviciosFacturacion.Pdf, id, new Actor(sesion.NombreOperador));
        _facturacion = new ModuloFacturacion(serviciosFacturacion, _area, new DialogosFacturacion(apoyo, cuentas, new CatalogoCentrosCosteAccess(bd), () => this, selectorTerceros), _terceros.AbrirFicha);
        // Ventas por facturar (facturacion/reservas): reservas de Avaibook y altas manuales que se facturan por mes, cliente y activo.
        var ventas = new ProConta.Facturacion.Ventas.ServicioVentas(bd, sociedades, facturas, serviciosFacturacion.Conceptos, autorizador,
            terceros: new RepositorioTercerosAccess(bd), roles: roles);
        var clienteAvaibook = new ProConta.Facturacion.Ventas.ClienteAvaibookHttp(Http);
        // Cotizaciones de los activos financieros (activos/activos-financieros 2026-11-23): Yahoo Finance, EODHD con la clave de Integraciones y cambio del BCE.
        var clienteEodhd = new ProConta.Activos.Financieros.ClienteEodhd(Http);
        var clienteYahoo = new ProConta.Activos.Financieros.ClienteYahooFinance(Http);
        var cambiosDivisa = new ProConta.Activos.Financieros.ServicioCambiosDivisa(bd, new ProConta.Activos.Financieros.ClienteBce(Http));
        var cotizaciones = new ProConta.Activos.Financieros.ServicioCotizaciones(clienteYahoo, clienteEodhd, cambiosDivisa,
            () => ProConta.Activos.Mantenimiento.ProveedorConexionCotizaciones.ClaveAsync(bd, contexto.Contexto.IdSociedad));
        _facturacion.Ventas = ventas;
        _facturacion.Avaibook = new ProConta.Facturacion.Ventas.ImportadorAvaibook(bd, ventas, clienteAvaibook, autorizador);
        // Impuesto turístico de Cataluña (facturacion/reservas/impuesto-turistico 2026-12-14): ficheros de Avaibook e informe del semestre.
        _facturacion.FicherosAvaibook = new ProConta.Facturacion.Ventas.ImportadorFicherosAvaibook(bd, ventas, autorizador);
        _facturacion.ImpuestoTuristico = _impuestoTuristico = new ProConta.Facturacion.Ventas.ServicioImpuestoTuristico(bd, autorizador);
        // Web de huéspedes (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped): enlace de cobro de la tasa, envío por Avaibook y cobros de PayPal.
        _facturacion.WebHuespedes = _webHuespedes = new ProConta.Facturacion.Ventas.ServicioWebHuespedes(bd, clienteAvaibook, autorizador,
            acortador: new ProConta.Facturacion.Ventas.AcortadorEnlacesHttp(Http), consulta: new ProConta.Facturacion.Ventas.ConsultaPagosWebHttp(Http));
        // Nuki (integraciones/nuki): código de acceso de cada reserva en la cerradura de su piso, su envío por Avaibook y su puesta al día al importar.
        // Mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes): textos por idioma, datos fijos del piso y lo pegado en Avaibook.
        _facturacion.MensajesHuespedes = new ProConta.Facturacion.Ventas.ServicioMensajesHuespedes(bd);
        var nuki = new ProConta.Facturacion.Ventas.ServicioNuki(bd, new ProConta.Facturacion.Ventas.ClienteNukiHttp(Http), clienteAvaibook, autorizador);
        _facturacion.Nuki = nuki;
        // Conversación de Avaibook de las reservas (integraciones/whatsapp E5): copia local, «Mensajes de la reserva…» y el bloque de Inicio.
        _mensajesAvaibook = _facturacion.MensajesAvaibook = new ProConta.Facturacion.Ventas.ServicioMensajesAvaibook(bd, clienteAvaibook);
        _sociedadAvaibook = contexto.Contexto.IdSociedad;
        _refrescarAvaibookInicio = () => inicio.Modelo.Fase4?.AvaibookAsync() ?? Task.CompletedTask;
        _facturacion.MensajesAvaibookVistos += () => _ = _refrescarAvaibookInicio();
        _leerAvaibook = new DispatcherTimer(ProConta.Facturacion.Ventas.ServicioMensajesAvaibook.Intervalo, DispatcherPriority.Background, async (_, _) => await LeerMensajesAvaibookAsync(),
            Dispatcher);
        _leerAvaibook.Start();
        _ = LeerMensajesAvaibookAsync();
        _facturacion.HtmlAPdfApaisado = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(297, 210, 10, 10, 10, 10));
        _facturacion.ImpuestoTuristicoActualizado += () => { if (inicio.Modelo.Fase4 is { } f4) _ = f4.AgendaAsync(); };
        _facturacion.AbrirParametros = clave => AbrirParametros(clave);
        // Contratos de alquiler (facturacion/contratos/ficha-contratos 2026-12-09): ficha con documento en vivo, PDF y Word, y su factura programada.
        _facturacion.Contratos = new ProConta.Facturacion.Contratos.ServicioContratos(bd, serviciosFacturacion.Programadas, autorizador)
        {
            HtmlAPdf = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(210, 297, 18, 18, 18, 18)),
        };
        _facturacion.AbrirActivo = (id, dato) => _activos.AbrirFicha(id, null, dato);
        // Remesas SEPA (facturacion/remesas-sepa 2026-12-12): fichero pain.008.001.08 de las facturas SEPA pendientes, con los mandatos guardados.
        _facturacion.RemesasSepa = new ProConta.Facturacion.RemesasSepa.ServicioRemesasSepa(bd);
        _facturacion.MandatosSepa = new ProConta.Terceros.Roles.RepositorioMandatosSepa(bd);
        // Pestaña Cobros de la ficha del cliente (facturacion/cobros-cliente 2026-12-13): movimientos N43 y recibos SEPA del cliente; «Desenlazar la línea…»
        // borra el asiento, quita las facturas y la cuenta de la línea (norma43/conciliacion).
        var consultaCobros = new ProConta.Facturacion.CobrosCliente.ConsultaCobrosCliente(bd);
        var desenlace = new ProConta.Norma43.Conciliacion.DesenlaceLineaN43(bd);
        _facturacion.Cobros = new ProConta.Facturacion.UI.VistaModelos.AccesosCobrosCliente(
            consultaCobros.LeerAsync,
            ids => _lineasN43!.AbrirLineasAsync(ids),
            id => _mayor.VerAsientoAsync(id),
            async (idSociedad, idLinea, motivo) =>
            {
                var r = await desenlace.DesenlazarAsync(idSociedad, idLinea, new Actor(sesion.NombreOperador), motivo);
                if (r.EsCorrecto) _mayor.RefrescarSiAbierto();
                return r;
            });
        _terceros.CobrosEmbebidos = _facturacion.CrearCobrosTerceroAsync;
        // Al abrir: índices del INE (una vez al día) y revisiones de los próximos 50 días, sin bloquear la ventana; luego se refresca la tarjeta de Inicio.
        _facturacion.RevisionesActualizadas += () => _ = inicio.Modelo.Fase4?.RevisionesAsync();
        _ = PrepararRevisionesAsync(contexto.Contexto.IdSociedad, new Actor(sesion.NombreOperador), inicio.Modelo);

        // Compras (compras/pantallas): facturas recibidas y su modo «Probar».
        // OCR con Textract si el puesto tiene el perfil de AWS (compras/reconocimiento 2026-11-07); sin él, los escaneados se rellenan a mano.
        var (ocr, sinOcr) = ExtractorOcrTextract.Crear();
        var reconocimiento = new ServicioReconocimientoFacturaCompra(new ExtractorPdfPig(), ocr, new TiposCambioFrankfurter(Http), sinOcr, ExtractorOcrTextract.ConCredenciales);
        var altaProveedor = new ProConta.Compras.Proveedores.ServicioAltaProveedorCompra(bd, new ProConta.Terceros.RepositorioTercerosAccess(bd), new ProConta.Terceros.Roles.ServicioRoles(bd, cuentas), cuentas,
            new ProConta.Compras.Integraciones.ConsultaNifAeatVNif(bd), new Actor(sesion.NombreOperador), new ProConta.Compras.Integraciones.ConsultaViesRest(Http));
        var facturasCompra = new ServicioFacturasCompra(bd, reconocimiento) { AltaProveedor = altaProveedor };
        var contabilizadorCompras = new ContabilizadorCompras(bd, new MotorAsientosAccess(bd), cuentas, roles);
        var serviciosCompras = new ServiciosCompras(facturasCompra, cuentas, new CatalogoCentrosCosteAccess(bd), contexto.Contexto,
            contexto.RazonSocial, () => autorizador.PuedeAsync(Acciones.FacturasEditar),
            () => ProConta.Contabilidad.CentrosCoste.CatalogoTiposIva.ActivosAsync(bd),
            async () => (await new ProConta.Organizacion.FormasPago.CatalogoFormasPagoAccess(bd).ListarAsync()).Select(f => (f.Id, f.Descripcion)).ToList(),
            async () => (await new ProConta.Organizacion.Sociedades.CatalogoTiposRetencion(bd).VigentesAsync(DateTime.Today))
                .Select(t => new TipoRetencionCompra(t.Porcentaje, t.Descripcion, t.Clase == 2 ? ClaseRetencion.Arrendamientos : ClaseRetencion.Profesionales)).ToList(),
            new CatalogoTextosClaveCompra(bd),
            altaProveedor,
            contabilizadorCompras,
            new Actor(sesion.NombreOperador),
            ComprobarTrimestreAlEntrarAsync,
            asientosBanco,
            // Compras › Facturas recurrentes pendientes (compras/facturas-recurrentes-pendientes).
            new ProConta.Compras.Recurrentes.ServicioFacturasRecurrentes(bd),
            // Compras › Facturas pendientes desde el banco (compras/facturas-pendientes-desde-banco): tras enlazar, los textos del asiento como en Líneas N43
            // y, en un pago a un proveedor, el repaso de la numeración de su subcuenta (contabilidad/procesos/numerar-facturas).
            new AccesosPendientesBanco(
                new ProConta.Norma43.FacturasPendientes.ServicioFacturasPendientesBanco(bd,
                    (idSociedad, lineas, actor) => new ProConta.Norma43.Conciliacion.ServicioConciliacionN43(bd).ActualizarTextosAsync(idSociedad, lineas, actor),
                    async (idSociedad, ejercicio, cuentas, actor) =>
                    {
                        await new ProConta.Contabilidad.Mayor.Numeracion.ServicioNumeracionFacturas(new ProConta.Contabilidad.Mayor.Numeracion.FuenteNumeracionAccess(bd), new MotorAsientosAccess(bd))
                            .RepasarAsync(idSociedad, ejercicio, cuentas, actor);
                        _mayor.RefrescarSiAbierto();
                    }),
                ids => _lineasN43!.AbrirLineasAsync(ids),
                ids => _lineasN43!.BuscarPorImporteAsync(ids),
                id => _mayor.VerAsientoAsync(id),
                cuenta => _mayor.Abrir([cuenta])),
            // Compras › Facturas recibidas › Facturas en el correo (integraciones/eudora-quickmail): «Traer» registra sin contabilizar.
            new AccesosFacturasCorreo(
                new ProConta.Compras.FacturasCorreo.ServicioFacturasCorreo(bd, facturasCompra, new ProcesadorFacturasCompraCorreo(bd, facturasCompra, contabilizadorCompras)),
                () => AbrirParametros(ProConta.Compras.Mantenimiento.ProveedorConexionQuickMail.ClaveProveedor)),
            // «¿Es activo?» de la ficha (activos/alta-desde-compra): alta del activo, su plan y sus subcuentas con el permiso de activos.
            new ProConta.Activos.Gestion.ServicioActivos(bd, cuentas, () => autorizador.PuedeAsync(Acciones.Activos)) { Catastro = Catastro },
            // Ventas › Compensar comisiones (facturacion/reservas/compensacion-comision/pantalla).
            new AccesosCompensacionComisiones(
                new ProConta.Compras.Facturas.CompensacionComision(bd, new MotorAsientosAccess(bd)),
                id => _mayor.VerAsientoAsync(id),
                cuenta => _mayor.Abrir([cuenta]),
                id => _facturacion!.AbrirFactura(id),
                ids => _lineasN43!.AbrirLineasAsync(ids)));
        _compras = new ModuloCompras(serviciosCompras, _area, new DialogosCompras(() => this, selectorTerceros), _terceros.AbrirFicha);
        // Pestañas Ventas y Compras de la ficha del tercero (terceros/pantallas 2026-12-01): las crean facturación y compras.
        _terceros.VentasEmbebidas = _facturacion.CrearVentasTerceroAsync;
        _terceros.ComprasEmbebidas = _compras.CrearComprasTerceroAsync;
        // «Ver la factura» de un asiento de compra: el PDF registrado de la factura (contabilidad/asientos 2026-11-30).
        _enlacesOrigen.VerFacturaCompra = id => VerPdfFacturaCompraAsync(serviciosCompras.Facturas, id);

        // Gestor documental (documentos 2026-11-18): pantalla Datos maestros › Documentos, «Vincular a…» y el panel Documentos de las fichas (tercero,
        // activo y periodo de un modelo). Cada vínculo abre su registro; una factura de compra que se cuela en la bandeja va a la carpeta de Compras.
        var servicioDocumentos = new ProConta.Documentos.ServicioDocumentos(bd, sesion.NombreOperador, puede: () => autorizador.PuedeAsync(Acciones.Documentos));
        _servicioDocumentos = servicioDocumentos;
        _documentos = new ProConta.Documentos.UI.ModuloDocumentos(
            new ProConta.Documentos.UI.ContextoDocumentos(servicioDocumentos, contexto.Contexto.IdSociedad, contexto.RazonSocial, Avisar)
            {
                AbrirDestino = AbrirDestinoDocumento,
                TrasAnadir = (destino, docs) => RegistrarJustificantesAsync(contexto.Contexto, sesion.NombreOperador, destino, docs),
                EnviarACompras = async ruta =>
                {
                    var carpeta = await facturasCompra.CarpetaComprasAsync(contexto.Contexto);
                    if (!carpeta.EsCorrecto) return carpeta.Error!.TextoOperador();
                    try
                    {
                        var destino = ProConta.Nucleo.Ficheros.EntornoFicheros.ParaEscribir(
                            ProConta.Documentos.RutasDocumentos.RutaLibre(carpeta.Valor, System.IO.Path.GetFileName(ruta)));
                        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destino)!);
                        System.IO.File.Copy(ruta, destino);
                        _compras.AbrirRecibidas();
                        return null;
                    }
                    catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
                    {
                        return ErrorDeExcepcion.Texto(ex, "No he podido copiar el PDF a la carpeta de Compras.",
                            ex is UnauthorizedAccessException ? "No tienes permiso para escribir en esa carpeta." : "El PDF está abierto en otro programa o la carpeta de Compras no está disponible.",
                            $"Cierra el PDF si lo tienes abierto y vuelve a intentarlo, o cópialo a mano a {carpeta.Valor}.");
                    }
                },
            },
            _area, new ProConta.Documentos.UI.Vistas.DialogosDocumentos(() => this));
        // Pestaña Documentos de la ficha con el botón «Certificados de <año> ▾» encima (contabilidad/modelos-tributarios/certificados 2026-12-13).
        _terceros.DocumentosEmbebidos = (id, nombre) => _certificados!.ConBotonDeTercero(
            _documentos.CrearPanel(new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Tercero, id, null, nombre)), id, () => autorizador.PuedeAsync(Acciones.Certificados));
        var abrirDocumentos = new ComandoDelegado(() => _documentos.Abrir());
        // Tareas y recordatorios (tareas 2026-12-15): pantalla propia, apartado en las fichas de tercero, activo y contrato, y agenda de Inicio.
        _tareas = new ProConta.Tareas.UI.ModuloTareas(
            new ProConta.Tareas.UI.ContextoTareas(new ProConta.Tareas.ServicioTareas(bd, sesion.NombreOperador), contexto.Contexto.IdSociedad, contexto.RazonSocial, Avisar)
            {
                AbrirVinculo = v =>
                {
                    if (v.Tipo == ProConta.Tareas.TipoVinculoTarea.Tercero) _terceros.AbrirFicha(v.Id, ProConta.Terceros.UI.Logica.PestanaFicha.Tareas);
                    else if (v.Tipo == ProConta.Tareas.TipoVinculoTarea.Activo) _activos!.AbrirFicha(v.Id, ProConta.Activos.UI.ApartadoFicha.Tareas);
                    else if (v.Tipo == ProConta.Tareas.TipoVinculoTarea.Contrato) _facturacion.AbrirContrato(v.Id);
                },
                Terceros = selectorTerceros,
                ElegirDocumento = async () => await _documentos.ElegirUnoAsync("Documento de la tarea", "Elige el documento que quieres tener a mano desde la tarea. Si aún no está en Documentos, añádelo aquí mismo.") is { } d
                    ? new ProConta.Tareas.UI.DocumentoElegido(d.IdDocumento, d.Titulo) : null,
                AbrirDocumento = id => _documentos.AbrirFicheroAsync(id),
                Cambiado = () => { if (inicio.Modelo.Fase4 is { } f4) _ = f4.AgendaAsync(); },
            },
            _area, new ProConta.Tareas.UI.Vistas.DialogosTareas(() => this));
        _terceros.TareasEmbebidas = (id, nombre) => _tareas.CrearPanel(new ProConta.Tareas.VinculoTarea(ProConta.Tareas.TipoVinculoTarea.Tercero, id, nombre)).Vista;
        _facturacion.TareasDeContrato = (id, codigo) => _tareas.CrearPanel(new ProConta.Tareas.VinculoTarea(ProConta.Tareas.TipoVinculoTarea.Contrato, id, codigo)).Vista;
        _facturacion.DocumentosDeContrato = (id, codigo, idActivo, activo) => _documentos.CrearPanelConPrevia(new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Contrato, id, null, codigo),
            idActivo is int a ? new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Activo, a, null, activo ?? "") : null);

        // Correo (correo/envio y correo/pantallas): cola durable procesada mientras la aplicación está abierta, compositor común,
        // lotes con resumen y registro de correo enviado. Facturas y Terceros lo usan sin duplicar transporte ni historial.
        var servicioCorreo = new ServicioCorreo(bd, new TransporteSmtpMailKit());
        _coordinadorCorreo = new CoordinadorCorreo(servicioCorreo, t => Dispatcher.BeginInvoke(() => Avisar(t)));
        _correo = new ModuloCorreo(servicioCorreo, _coordinadorCorreo, new ContextoCorreo(contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar),
            _area, new DialogosCorreo(() => this), () => this)
        {
            AbrirOrigen = (tipo, id) =>
            {
                if (tipo == "Factura") _facturacion.AbrirFactura(id);
                else if (tipo == "Tercero") _terceros.AbrirFicha(id);
            },
        };
        _facturacion.Correo = _correo;
        _facturacion.CorreoFacturas = new PreparadorCorreoFacturas(facturas, serviciosFacturacion.Pdf, new ServicioPlantillasCorreo(bd), sociedades);
        _terceros.EnviarEmail = (direccion, idTercero, nombre) => _correo.ComponerAsync(new MensajeNuevo
        {
            IdSociedadEjercicio = contexto.Contexto.IdSociedadEjercicio, TipoCorreo = TiposCorreo.Otro, TipoOrigen = idTercero > 0 ? "Tercero" : null,
            IdOrigen = idTercero > 0 ? idTercero : null, ReferenciaOrigen = nombre, Destinatarios = [new Destinatario(TipoDestinatario.Para, direccion, nombre)],
        });
        // WhatsApp (integraciones/whatsapp E2): «Enviar WhatsApp…» junto a cada móvil con la casilla WhatsApp y la pestaña WhatsApp de la ficha del
        // tercero. Los avisos de entregado y leído se leen del bucket del intermediario con las claves de Integraciones › «AWS».
        var servicioWhatsApp = new ProConta.WhatsApp.ServicioWhatsApp(bd, new ProConta.WhatsApp.ClienteWhatsApp(HttpWhatsApp),
            async soc => await bd.EjecutarAsync(s => ProConta.Compras.Mantenimiento.ProveedorConexionAws.CredencialesAsync(s, soc)) is { Credenciales: { } k }
                ? new ProConta.WhatsApp.CredencialesAwsWhatsApp(k.Region, k.ClaveAcceso, k.Secreto) : null);
        var whatsApp = new ProConta.WhatsApp.UI.ModuloWhatsApp(
            new ProConta.WhatsApp.UI.ContextoWhatsApp(servicioWhatsApp, contexto.Contexto.IdSociedad, sesion.NombreOperador, Avisar),
            new ProConta.WhatsApp.UI.Vistas.DialogosWhatsApp(() => this));
        _terceros.WhatsAppDisponible = whatsApp.DisponibleAsync;
        _terceros.WhatsAppEmbebido = whatsApp.CrearPanel;
        _terceros.EnviarWhatsApp = (id, nombre, movil) => whatsApp.EnviarAsync(id, nombre, movil);
        // Recepción (integraciones/whatsapp E3): pantalla de WhatsApp en Correo, asignación con el buscador común de terceros y recogida cada dos
        // minutos de los mensajes y estados que guarda el intermediario (sin borrarlos del bucket: también los ve otra copia de la BD).
        whatsApp.ElegirTercero = etiqueta => selectorTerceros.Elegir(new PeticionTercero(etiqueta)) is { } tw
            ? (tw.IdTercero, string.IsNullOrWhiteSpace(tw.Nif) ? tw.Nombre : $"{tw.Nombre} · {tw.Nif}") : null;
        whatsApp.AbrirFichaTercero = id => _terceros.AbrirFicha(id, ProConta.Terceros.UI.Logica.PestanaFicha.WhatsApp);
        whatsApp.AbrirDocumento = id => _ = _documentos.AbrirFicheroAsync(id);
        var envioWhatsApp = new EnvioWhatsAppVentana(whatsApp, servicioDocumentos, contexto.Contexto.IdSociedad, movil => _whatsApp?.AbrirPantalla(_area, movil: movil));
        // «Enviar por correo…» y «Enviar por WhatsApp…» de Documentos (integraciones/whatsapp E7c).
        var envioDocumentos = new EnvioDocumentosVentana(bd, _correo, envioWhatsApp, contexto.Contexto.IdSociedadEjercicio, contexto.RazonSocial,
            etiqueta => selectorTerceros.Elegir(new PeticionTercero(etiqueta)) is { } td ? (td.IdTercero, td.Nombre) : null,
            () => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? this);
        _documentos.EnviarPorCorreo = envioDocumentos.PorCorreoAsync;
        _documentos.EnviarPorWhatsApp = envioDocumentos.PorWhatsAppAsync;
        // Reservas (integraciones/whatsapp E5): el enlace de la tasa y el código de acceso salen también por WhatsApp si la reserva tiene móvil.
        var envioReservas = new ProConta.WhatsApp.EnvioWhatsAppReservas(servicioWhatsApp);
        if (_webHuespedes is not null) _webHuespedes.WhatsApp = envioReservas;
        if (_facturacion?.Nuki is { } nukiReservas) nukiReservas.WhatsApp = envioReservas;
        // «Enviar mandato…» de la ficha del tercero (integraciones/whatsapp E4b): por WhatsApp sin ventana o, por correo, en el compositor con el PDF.
        _terceros.EnvioWhatsApp = envioWhatsApp;
        _terceros.ComponerCorreoConAdjunto = c => _correo.ComponerAsync(new MensajeNuevo
        {
            IdSociedadEjercicio = contexto.Contexto.IdSociedadEjercicio, TipoCorreo = TiposCorreo.Otro, TipoOrigen = c.TipoOrigen, IdOrigen = c.IdOrigen,
            ReferenciaOrigen = $"Mandato SEPA · {c.Nombre}", Destinatarios = c.Para.Select(e => new Destinatario(TipoDestinatario.Para, e, c.Nombre)).ToList(),
            Asunto = c.Asunto, CuerpoTexto = c.Texto, CuerpoHtml = ServicioPlantillasCorreo.HtmlDeTexto(c.Texto), Adjuntos = [AdjuntoNuevo.DesdeFichero(c.RutaAdjunto)],
        });
        ProConta.Contabilidad.UI.Certificados.ContextoCertificados? contextoCertificados;
        _whatsApp = whatsApp;
        // El bloque de Inicio se vuelve a leer tras cada recogida (también para que «hace 5 min» siga al día) y cuando se ve o asigna un chat.
        whatsApp.Cambiado += (_, _) => _ = inicio.Modelo.Fase4?.WhatsAppAsync();
        var comandosWhatsApp = ProConta.Facturacion.Ventas.ComandosWhatsAppReservas.Crear(bd, HttpPayPal, new ProConta.WhatsApp.WhatsAppCasa(servicioWhatsApp));
        _recogerWhatsApp = new DispatcherTimer(TimeSpan.FromMinutes(2), DispatcherPriority.Background, async (_, _) =>
        {
            if (!await whatsApp.RecogerEnSegundoPlanAsync() && inicio.Modelo.Fase4 is { } f4) await f4.WhatsAppAsync();
            // Comando «bloquea» por WhatsApp (integraciones/avaibook): tras cada recogida, con el programa abierto, sin esperar al agente.
            try { await comandosWhatsApp.AtenderAsync(contexto.Contexto.IdSociedad); }
            catch (Exception ex) { ErroresInesperados.Registro.Registrar(ex, "Comandos de WhatsApp, tras recoger"); }
        }, Dispatcher);
        _recogerWhatsApp.Start();
        // Recepción (correo/recepcion): el buzón POP3 de cada cuenta activa se mira mientras la aplicación está abierta.
        // Bancos (norma43 y norma43/bancos): cuentas, saldos y extractos Norma 43; los recibidos por correo usan el mismo motor.
        var importacionN43 = new ProConta.Norma43.Importacion.ServicioImportacionN43(bd);
        // Carpeta de bancos del ejercicio (norma43/bancos 2026-12-13 13:49): Bancos la revisa para importar lo pendiente; el correo guarda ahí los N43.
        var carpetaBancos = new ProConta.Norma43.Importacion.CarpetaBancosN43(bd, importacionN43);
        // PayPal (norma43/integracion-con-paypal, entrega 1): «Descargar PayPal…» en Bancos y su conexión en Integraciones.
        var paypal = new ProConta.Norma43.PayPal.ServicioPayPal(bd, new ProConta.Norma43.PayPal.ClientePayPalHttp(HttpPayPal));
        var pagosConSaldoPayPal = new ProConta.Norma43.PayPal.PagosConSaldoPayPal(bd);
        // Mayor interactivo para la gestoría (informes/mayor-interactivo): Informes › «Publicar Mayor (web)» y su conexión en Integraciones.
        _mayorWeb = new ProConta.Informes.MayorWeb.ServicioMayorWeb(bd, new ProConta.Informes.MayorWeb.PublicadorGitHubPages(HttpGitHub));
        // Parámetros y tablas › Cobros y pagos › Cuentas bancarias (norma43/bancos 2026-12-05 19:19): «Editar cuenta…» de Bancos abre su ficha y,
        // al guardar o borrar, Bancos se vuelve a leer.
        var cuentasBancarias = new ProConta.Norma43.Bancos.MantenimientoCuentasBancarias(bd);
        _bancos = new ProConta.Norma43.UI.VistaModelos.ModuloBancos(importacionN43, new ProConta.Norma43.Importacion.ConsultaBancos(bd),
            new ProConta.Norma43.UI.VistaModelos.ContextoBancos(contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                RegistrarError = (ex, donde) => ErroresInesperados.Registro.Registrar(ex, donde),
                EditarCuenta = id => AbrirParametros(ProConta.Norma43.Bancos.ProveedorCuentasBancarias.ClaveProveedor, id),
                // Cuadre de PayPal con el banco (norma43/integracion-con-paypal 2026-12-06 09:05): «Ver en Líneas N43».
                VerLineasN43 = ids => _ = _lineasN43!.AbrirLineasAsync(ids),
                // «Cambiar…» de la carpeta de bancos (norma43/bancos 2026-12-13 13:49): el ejercicio de trabajo en Parámetros y tablas › Ejercicios.
                EditarCarpeta = () => AbrirParametros("ejercicios", contexto.Contexto.IdSociedadEjercicio),
                // Cobros de la tasa turística en la web de huéspedes (enlace-para-el-huesped): se apuntan en sus reservas tras «Descargar PayPal…».
                RecogerCobrosWeb = async sociedad => _webHuespedes is null ? null : (await _webHuespedes.RecogerCobrosAsync(sociedad)).Texto,
            }, _area,
            new ProConta.Norma43.UI.Vistas.DialogosBancos(() => this), paypal,
            // PayPal entrega 2: extracto de la cuenta PayPal, reasignación de las líneas del banco y factura de los pagos con saldo.
            new ProConta.Norma43.PayPal.ServiciosContablesPayPal(new ProConta.Norma43.PayPal.ServicioExtractoPayPal(bd, cuentas),
                new ProConta.Norma43.PayPal.ServicioReasignacionPayPal(bd, new ProConta.Norma43.Conciliacion.ServicioConciliacionN43(bd)), pagosConSaldoPayPal,
                new ProConta.Norma43.PayPal.ServicioCuadrePayPal(bd)), carpetaBancos);
        cuentasBancarias.Cambiado += _bancos.Refrescar;
        // Líneas N43 (norma43/pantallas): rejilla de movimientos con su cuenta, asiento y palabras clave; abre el Mayor y el asiento.
        var conciliacionN43 = new ProConta.Norma43.Conciliacion.ServicioConciliacionN43(bd);
        _lineasN43 = new ProConta.Norma43.UI.VistaModelos.ModuloLineasN43(new ProConta.Norma43.Lineas.ConsultaLineasN43(bd), new ProConta.Norma43.Lineas.ServicioLineasN43(bd),
            conciliacionN43, new ProConta.Norma43.Asignacion.AsignadorCuentasN43(bd),
            new ProConta.Norma43.UI.VistaModelos.ContextoLineasN43(contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                AbrirMayor = (cuentasMayor, anios) => _mayor.Abrir(cuentasMayor, anios),
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirFacturaVenta = id => _facturacion.AbrirFactura(id),
                AbrirFacturaCompra = id => _compras.AbrirFactura(id),
                PagosConSaldoPayPal = async (importe, conDecimales) => (await pagosConSaldoPayPal.BuscarAsync(contexto.Contexto.IdSociedad, importe, conDecimales))
                    .Select(p => p.Aviso).ToList(),
                AbrirPalabrasClave = () => AbrirParametros(ProConta.Norma43.UI.VistaModelos.ProveedorPalabrasClaveBancarias.ClaveProveedor),
            },
            _area, new ProConta.Norma43.UI.Vistas.DialogosLineasN43(cuentas, () => this, new CatalogoCentrosCosteAccess(bd)), new ProConta.Norma43.Busqueda.BusquedaPorImporteN43(bd),
            new ProConta.Norma43.Remesas.ServicioRemesasN43(bd),
            new AjustesRemesaFacturacion(new AjustesCobroFacturas(facturas, serviciosFacturacion.Programadas), bd),
            new ProConta.Norma43.Similares.ConsultaSimilaresN43(bd), new ProConta.Norma43.Conciliacion.ServicioActivosN43(bd, conciliacionN43),
            new ProConta.Norma43.Plataformas.ServicioCobrosPlataformasN43(bd));
        // Nóminas (nominas y nominas/pantallas): pantalla por periodo, pestaña Nóminas de la ficha del empleado y Excel recibidos por correo.
        var importacionNominas = new ProConta.Nominas.Importacion.ServicioImportacionNominas(bd);
        var contabilizacionNominas = new ProConta.Nominas.Contabilizacion.ServicioContabilizacionNominas(bd);
        var consultaNominas = new ProConta.Nominas.Consulta.ConsultaNominas(bd);
        var contextoNominas = new ProConta.Nominas.UI.VistaModelos.ContextoNominas(contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
        {
            AbrirFicha = id => _terceros.AbrirFicha(id, ProConta.Terceros.UI.Logica.PestanaFicha.Nominas),
            VerAsiento = id => _mayor.VerAsientoAsync(id),
            AbrirCorreoRecibido = () => _correo.AbrirRecibido(),
        };
        _nominas = new ProConta.Nominas.UI.VistaModelos.ModuloNominas(
            new ProConta.Nominas.UI.VistaModelos.ServiciosNominas(consultaNominas, importacionNominas, contabilizacionNominas,
                new ProConta.Terceros.Roles.ServicioEmpleados(bd, cuentas, new RepositorioTercerosAccess(bd), new Actor(sesion.NombreOperador))),
            contextoNominas, _area, new ProConta.Nominas.UI.Vistas.DialogosNominas(() => this));
        _terceros.NominasEmbebidas = idTercero => ProConta.Nominas.UI.VistaModelos.NominasEmpleadoVM.CrearAsync(consultaNominas, contextoNominas, idTercero, id => _nominas.Abrir(id));
        _coordinadorCorreo.Recepcion = new ServicioRecepcionCorreo(bd, new ClientePop3MailKit(), servicioCorreo, new ProcesadorFacturasCompraCorreo(bd, facturasCompra, contabilizadorCompras),
            extractos: new ProConta.Norma43.Importacion.ProcesadorExtractosCorreo(importacionN43, carpetaBancos),
            nominas: new ProConta.Nominas.Correo.ProcesadorNominasCorreo(importacionNominas, contabilizacionNominas),
            // Contestar «SÍ» o «NO» a un aviso de lo preparado (plataforma/automatizaciones 2026-12-23 20:11).
            respuestas: new ProConta.Automatizaciones.RespuestasCorreoAutomatizaciones(MotorAutomatizaciones()));
        _coordinadorCorreo.Iniciar();
        Closed += async (_, _) => await _coordinadorCorreo.DisposeAsync();
        _ = AvisarDesvioCorreoAsync(servicioCorreo);

        // Configuración general lleva «Declaración responsable…» de VeriFactu (facturacion/verifactu/paso-a-produccion 2026-12-04).
        var general = new ProveedorConfiguracionGeneral(bd);
        ProConta.Facturacion.VeriFactu.AccionDeclaracionResponsable.Conectar(general, new ProConta.Facturacion.VeriFactu.ServicioDeclaracionResponsable(bd),
            html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(210, 297, 18, 18, 18, 18)),
            ruta => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true }));
        // Parámetros y tablas › Ejercicios lleva también «Crear el ejercicio siguiente…» (contabilidad/procesos/nuevo-ejercicio 2026-11-17 15:38).
        var proveedoresOrganizacion = ProveedoresOrganizacion.Todos(bd).ToList();
        // El certificado de cada empresa se elige arriba en su ficha de Empresas, aunque se guarda en VeriFactuConfiguracion (plataforma/mantenimiento 2026-11-29).
        var indiceEmpresas = proveedoresOrganizacion.FindIndex(x => x.Clave == "sociedades");
        if (indiceEmpresas >= 0)
            proveedoresOrganizacion[indiceEmpresas] = new ProveedorConComplemento(proveedoresOrganizacion[indiceEmpresas],
                new ProConta.Compras.Mantenimiento.ComplementoCertificadoEmpresa(bd, "ident", "IbanDomiciliacion",
                    puedeProduccion: () => autorizador.PuedeAsync(Acciones.VeriFactuProduccion)));
        if (proveedoresOrganizacion.OfType<ProveedorTablaAccess>().FirstOrDefault(p => p.Clave == "ejercicios") is { } ejerciciosMantenimiento)
            ProConta.Contabilidad.Cierre.AccionCrearEjercicio.Conectar(ejerciciosMantenimiento,
                new ProConta.Contabilidad.Cierre.ServicioNuevoEjercicio(bd, () => autorizador.PuedeAsync(Acciones.CierreEjercicio)));
        // Centros de coste (contabilidad/centros-coste/mantenimiento 2026-12-02 19:42): Parámetros y tablas › Contabilidad e IVA, con el árbol y la
        // ficha como vista propia y su permiso propio; «Ver sus activos» abre Activos filtrado por el centro.
        var centrosCoste = new ProConta.Contabilidad.UI.CentrosCoste.ProveedorCentrosCoste(
            new ProConta.Contabilidad.UI.CentrosCoste.ContextoCentrosCoste(
                new ProConta.Contabilidad.CentrosCoste.MantenimientoCentrosCosteAccess(bd, () => autorizador.PuedeAsync(Acciones.CentrosCoste)),
                contexto.Contexto.IdSociedad, contexto.RazonSocial, Avisar)
            {
                AbrirActivos = (id, texto) => _activos.AbrirListado(id, texto),
            },
            new ProConta.Contabilidad.UI.CentrosCoste.DialogosCentrosCoste(() => this));
        // Plan de cuentas (contabilidad/cuenta-contable/mantenimiento 2026-12-02 19:51): Parámetros y tablas › Contabilidad e IVA, árbol y ficha como vista
        // propia sobre el ejercicio de trabajo; cambiar código y fusionar pasan los apuntes con el motor y las imputaciones N43 con Norma 43.
        var planCuentas = new ProConta.Contabilidad.UI.PlanCuentas.ProveedorPlanCuentas(
            new ProConta.Contabilidad.UI.PlanCuentas.ContextoPlanCuentas(
                new MantenimientoPlanCuentasAccess(bd, cuentas, new MotorAsientosAccess(bd), new CatalogoCentrosCosteAccess(bd), asientosBanco),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
            },
            new ProConta.Contabilidad.UI.PlanCuentas.DialogosPlanCuentas(() => this));
        // Parámetros y tablas › Plantillas de asiento (contabilidad/plantillas-asiento/mantenimiento): «Editar esta plantilla…» del asiento manual y
        // del asistente de corrección la abre con la plantilla elegida; desde la lista se prueba en el asiento manual y se ven sus asientos en el Diario.
        // Campos que da cada proceso a su plantilla de sistema, para comprobar sus fórmulas en el mantenimiento (mantenimiento 2026-12-04 19:31).
        ProConta.Contabilidad.Plantillas.CamposProcesos.Registrar(ProConta.Nominas.Contabilizacion.PlantillaNomina.ClaveProceso, ProConta.Nominas.Contabilizacion.PlantillaNomina.Campos);
        ProConta.Contabilidad.Plantillas.CamposProcesos.Registrar(ProConta.Norma43.Conciliacion.ServicioConciliacionN43.ClaveProceso, ProConta.Norma43.Conciliacion.ServicioConciliacionN43.CamposPlantilla);
        ProConta.Contabilidad.Plantillas.CamposProcesos.Registrar(ProConta.Compras.Facturas.PlantillaCompensacionComision.ClaveProceso, ProConta.Compras.Facturas.PlantillaCompensacionComision.Campos);
        var accionesPlantillas = new ProConta.Contabilidad.UI.Plantillas.AccionesPlantillas { Probar = id => _asientos.AbrirNuevoConPlantillaAsync(id) };
        var proveedorPlantillas = new ProConta.Contabilidad.UI.Plantillas.ProveedorPlantillasAsiento(
            new ProConta.Contabilidad.Plantillas.ServicioMantenimientoPlantillas(bd, () => autorizador.PuedeAsync(Acciones.MantenimientoEditar),
                esAdministrador: () => new ServicioOperadores(bd).EsAdministradorAsync(sesion.IdOperador)),
            new ProConta.Contabilidad.UI.Plantillas.DialogosPlantillas(() => this, cuentas, new CatalogoCentrosCosteAccess(bd)), accionesPlantillas);
        _asientos.EditarPlantilla = id =>
        {
            proveedorPlantillas.PedirPlantilla(id);
            AbrirParametros(ProConta.Contabilidad.UI.Plantillas.ProveedorPlantillasAsiento.ClaveProveedor);
        };
        var mantenimiento = new ServicioMantenimiento(
            new IProveedorMantenimiento[] { general, new ProConta.Mantenimiento.UI.Atajos.ProveedorAtajosTeclado(new ProConta.Mantenimiento.Atajos.RepositorioAtajosTeclado(bd)) }.Concat(proveedoresOrganizacion).Concat(ProveedoresFacturacion.Todos(bd, cuentas)).Concat(ProveedoresVentasConVistas(bd, ventas, clienteAvaibook, selectorTerceros, nuki))
                .Concat(ProConta.Compras.Mantenimiento.ProveedoresCompras.Todos(bd)).Concat(ProveedoresCorreo.Todos(bd))
                .Concat(ProConta.Activos.Mantenimiento.ProveedoresActivos.Todos(bd, cuentas, clienteEodhd, Catastro)).Concat(ProConta.Documentos.Mantenimiento.ProveedoresDocumentos.Todos(bd))
                .Concat(new IProveedorMantenimiento[] { new ProConta.Contabilidad.Asientos.ProveedorCuentasFiscales(bd), centrosCoste, planCuentas, proveedorPlantillas,
                    new ProConta.Norma43.PayPal.ProveedorConexionPayPal(bd, paypal), new ProConta.WhatsApp.UI.Plantillas.ProveedorPlantillasWhatsApp(bd, servicioWhatsApp),
                    new ProConta.Facturacion.UI.VistaModelos.ProveedorMensajesHuespedes(bd, t => _facturacion.Dialogos.CopiarTexto(t), d => _facturacion.Dialogos.AbrirWeb(d)), new ProConta.Informes.MayorWeb.ProveedorConexionGitHubPages(bd, _mayorWeb),
                    new ProConta.Norma43.Bancos.ProveedorCuentasBancarias(cuentasBancarias),
                    // Palabras clave bancarias (norma43/asignacion-cuentas/mantenimiento 2026-12-08): con los servicios y diálogos de Líneas N43.
                    new ProConta.Norma43.UI.VistaModelos.ProveedorPalabrasClaveBancarias((m, avisar) => _lineasN43.CrearPalabrasClave(m.Trabajo, m.Actor, avisar)) }),
            () => autorizador.PuedeAsync(Acciones.MantenimientoEditar));
        var contextoMantenimiento = new ContextoMantenimiento(contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador));
        _crearMantenimiento = () => new PantallaMantenimientoVM(mantenimiento, contextoMantenimiento,
            (titulo, mensaje, detalles, opciones) => ServicioMensajes.Preguntar(this, titulo, mensaje, detalles, opciones),
            Avisar, vm => new VistaMantenimiento(vm))
        {
            Cuentas = new SelectorCuentasMantenimiento(cuentas, new CatalogoCentrosCosteAccess(bd), () => this),
            ElegirTercero = etiqueta => selectorTerceros.Elegir(new PeticionTercero(etiqueta)) is { } t ? (t.IdTercero, string.IsNullOrWhiteSpace(t.Nif) ? t.Nombre : $"{t.Nombre} · {t.Nif}") : null,
        };

        // Importar ContaSol (implantacion/importador-contasol): una pestaña, en Configuración.
        var importadorContaSol = new ProConta.Implantacion.ContaSol.ImportadorContaSol(bd, new MotorAsientosAccess(bd), new CatalogoCentrosCosteAccess(bd),
            new RepositorioTercerosAccess(bd), roles);
        _crearImportacionContaSol = () => new PestanaImportarContaSol(importadorContaSol, new ProConta.Implantacion.ContaSol.ExploradorContaSol(bd), new Actor(sesion.NombreOperador),
            () => autorizador.PuedeAsync(Acciones.MantenimientoEditar), () => this, Avisar);

        Geometry? Icono(string clave) => TryFindResource("Icono." + clave) as Geometry;
        var irAInicio = new ComandoDelegado(() => _area.Activar(_area.Lista[0].Pantalla));
        var abrirTerceros = new ComandoDelegado(_terceros.AbrirBuscador);
        var abrirFacturas = new ComandoDelegado(_facturacion.AbrirListado);
        var abrirProgramadas = new ComandoDelegado(_facturacion.AbrirProgramadas);
        var abrirVentas = new ComandoDelegado(_facturacion.AbrirVentas);
        var abrirParametros = new ComandoDelegado(() => AbrirParametros());
        var abrirRecibidas = new ComandoDelegado(_compras.AbrirRecibidas);
                var abrirPendientesBanco = new ComandoDelegado(() => _compras.AbrirPendientesBanco());
        var abrirContaSol = new ComandoDelegado(AbrirImportacionContaSol);
        var abrirCorreo = new ComandoDelegado(() => _correo.AbrirRegistro());
        var abrirMayor = new ComandoDelegado(() => _mayor.Abrir());
        // Diario (contabilidad/diario): todos los apuntes del ejercicio de trabajo y del anterior; abre la pantalla de asiento, el Mayor y el
        // origen de los asientos automáticos, y exporta a PDF por el motor de informes (HTML › PDF con WebView2) y a Excel.
        _asientos.ParaEjercicio = ejercicioAsiento => (
            new ProConta.Contabilidad.UI.Asientos.FuenteAsientoManualAccess(bd, ejercicioAsiento, new Actor(sesion.NombreOperador)),
            new ProConta.Contabilidad.UI.Asientos.DialogosAsiento(cuentas, new CatalogoCentrosCosteAccess(bd), ejercicioAsiento, () => this));
        var anulacion = new ProConta.Contabilidad.ListaAsientos.AnulacionAsiento(new ProConta.Contabilidad.Plantillas.ServicioPlantillasAsiento(bd), new MotorAsientosAccess(bd));
        Func<int, DateTime, string, Task<Resultado<int>>> anularAsiento = (id, fecha, motivo) => anulacion.AnularAsync(id, fecha, motivo, new Actor(sesion.NombreOperador));
        _diario = new ProConta.Contabilidad.UI.Diario.ModuloDiario(
            new ProConta.Contabilidad.UI.Diario.ContextoDiario(new ProConta.Contabilidad.Diario.FuenteDiarioAccess(bd), new MotorAsientosAccess(bd), new CatalogoCentrosCosteAccess(bd),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar),
            _area, new ProConta.Contabilidad.UI.Diario.DialogosDiario(cuentas, new CatalogoCentrosCosteAccess(bd), () => this))
        {
            Asientos = _asientos,
            Mayor = _mayor,
            HtmlAPdf = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(297, 210, 10, 10, 10, 10)),
            AbrirFichero = ruta =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true }); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Avisar($"Fichero guardado en {ruta}, pero Windows no lo ha podido abrir (no hay un programa asociado a ese tipo de fichero). Ábrelo desde el Explorador de Windows."); }
            },
            Enlaces = _enlacesOrigen,
            Anular = anularAsiento,
        };
        // Asientos (contabilidad/pantalla-de-asientos): lo grabado por fecha de grabación, para revisarlo; mismas fuentes y opciones de origen que el Diario.
        _listaAsientos = new ProConta.Contabilidad.UI.ListaAsientos.ModuloListaAsientos(
            new ProConta.Contabilidad.UI.Diario.ContextoDiario(new ProConta.Contabilidad.Diario.FuenteDiarioAccess(bd), new MotorAsientosAccess(bd), new CatalogoCentrosCosteAccess(bd),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar),
            _area, new ProConta.Contabilidad.UI.Diario.DialogosDiario(cuentas, new CatalogoCentrosCosteAccess(bd), () => this))
        {
            Asientos = _asientos,
            Diario = _diario,
            HtmlAPdf = _diario.HtmlAPdf,
            AbrirFichero = _diario.AbrirFichero,
            Enlaces = _enlacesOrigen,
            Anular = anularAsiento,
        };
        var abrirListaAsientos = new ComandoDelegado(() => _listaAsientos.Abrir());
        // Tipologías de asientos (contabilidad/asientos/analisis-por-tipologia-de-asientos): una muestra por forma de asiento para revisar pocos;
        // mismo permiso que Asientos (ninguno propio) y mismas fuentes; «Ver los asientos» abre la pantalla Asientos filtrada.
        _tipologiasAsientos = new ProConta.Contabilidad.UI.TipologiasAsientos.ModuloTipologiasAsientos(
            new ProConta.Contabilidad.UI.Diario.ContextoDiario(new ProConta.Contabilidad.Diario.FuenteDiarioAccess(bd), new MotorAsientosAccess(bd), new CatalogoCentrosCosteAccess(bd),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar),
            new ProConta.Contabilidad.TipologiasAsientos.FuenteTipologiasAccess(bd),
            _area, new ProConta.Contabilidad.UI.Diario.DialogosDiario(cuentas, new CatalogoCentrosCosteAccess(bd), () => this))
        {
            ListaAsientos = _listaAsientos,
            Asientos = _asientos,
            Enlaces = _enlacesOrigen,
            AbrirFichero = _diario.AbrirFichero,
        };
        var abrirTipologias = new ComandoDelegado(() => _tipologiasAsientos.Abrir());
        var abrirDiario = new ComandoDelegado(() => _diario.Abrir());
        accionesPlantillas.VerAsientos = nombre => _diario.AbrirConPlantilla(nombre);
        // Liquidación de IVA (contabilidad/procesos/liquidacion-iva): un asiento por trimestre, como lote regenerable; activa el trimestre siguiente.
        _liquidacionIva = new ProConta.Contabilidad.UI.Liquidacion.ModuloLiquidacionIva(
            new ProConta.Contabilidad.UI.Liquidacion.ContextoLiquidacionIva(
                new ProConta.Contabilidad.Iva.ServicioLiquidacionIva(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.LiquidacionIva)),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                Cambiada = () => _ = RefrescarTrimestreAsync(),
                AbrirModelo = (modelo, periodo) => _ = AbrirModelosAsync(modelo, periodo),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirLiquidacionIva = new ComandoDelegado(() => _liquidacionIva.Abrir());
        // Cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26): lista de comprobación por mes con las lecturas de la Salud de Inicio; cada punto
        // abre su pantalla y el mes se marca como revisado (informativo, no bloquea nada).
        _cierreMensual = new ProConta.Inicio.UI.CierreMensual.ModuloCierreMensual(
            new ProConta.Inicio.UI.CierreMensual.ContextoCierreMensual(
                new ProConta.Inicio.CierreMensual.ServicioCierreMensual(bd, new ProConta.Inicio.Salud.FuenteSaludAccess(bd)),
                contexto.Contexto.IdSociedad, ejercicio, contexto.RazonSocial, new Actor(sesion.NombreOperador), accionesInicio, Avisar)
            {
                AbrirLiquidacionTrimestre = trimestre => _liquidacionIva.Abrir(trimestre),
                VerEnDiario = ids => _diario.AbrirEnAsientosAsync(ids, ejercicio),
                AbrirSalud = () => _area.Activar(inicio),
            },
            _area, new ProConta.Inicio.UI.CierreMensual.DialogosCierreMensual(() => this));
        var abrirCierreMensual = new ComandoDelegado(() => _ = AbrirCierreMensualAsync(() => autorizador.PuedeAsync(Acciones.CierreMensual)));
        // Modelos tributarios (contabilidad/modelos-tributarios): pantalla única de los modelos de la sociedad con sus plazos, borradores, ficheros,
        // presentación con la pieza común (contabilidad/modelos-tributarios/presentacion) y consulta a la AEAT de lo presentado fuera del programa.
        // Sustituye a la antigua opción «Modelo 303» (decisión del propietario del 2026-11-18 05:34).
        var presentacionAeat = new ProConta.Contabilidad.Presentacion.ServicioPresentacionAeat(bd, new ProConta.Contabilidad.Presentacion.ClienteAeatHttp());
        _modelos = new ProConta.Contabilidad.UI.ModelosTributarios.ModuloModelosTributarios(
            new ProConta.Contabilidad.UI.ModelosTributarios.ContextoModelosTributarios(
                new ProConta.Contabilidad.Modelos.ServicioModelosTributarios(bd, presentacionAeat,
                    new ProConta.Contabilidad.Presentacion.ServicioTgvi(bd, new ProConta.Contabilidad.Presentacion.ClienteTgviHttp()),
                    new ProConta.Contabilidad.Impuestos.ServicioImpuestoSociedades(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.ImpuestoSociedades))),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                PuedePresentar = () => autorizador.PuedeAsync(Acciones.ModelosPresentar),
                AbrirFichero = ruta =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Avisar($"Fichero guardado en {ruta}, pero Windows no lo ha podido abrir (no hay un programa asociado a ese tipo de fichero). Ábrelo desde el Explorador de Windows."); }
                },
                Copiar = texto => { try { Clipboard.SetText(texto); } catch (System.Runtime.InteropServices.ExternalException) { Avisar("No he podido copiar al portapapeles: vuelve a intentarlo."); } },
                AbrirDocumentos = AbrirDocumentosModelo,
                CarpetaEmpresa = async () => ProConta.Contabilidad.Presentacion.ServicioPresentacionAeat.CarpetaEmpresa(bd.Ruta,
                    await bd.EjecutarAsync(s => s.EscalarAsync("SELECT RutaDocumentos FROM Sociedades WHERE IdSociedad = ?", contexto.Contexto.IdSociedad)) as string),
                AbrirProceso = (proceso, modelo, periodo) =>
                {
                    switch (proceso)
                    {
                        case ProConta.Contabilidad.Modelos.ProcesoModelo.LiquidacionIva:
                            if (periodo is { Length: 2 } && periodo[1] == 'T' && char.IsAsciiDigit(periodo[0])) _liquidacionIva!.Abrir(periodo[0] - '0'); else _liquidacionIva!.Abrir();
                            break;
                        case ProConta.Contabilidad.Modelos.ProcesoModelo.Nominas: _nominas!.Abrir(null); break;
                        case ProConta.Contabilidad.Modelos.ProcesoModelo.ImpuestoSociedades: _impuestoSociedades!.Abrir(); break;
                        case ProConta.Contabilidad.Modelos.ProcesoModelo.Prorrata: _prorrata!.Abrir(); break;
                        case ProConta.Contabilidad.Modelos.ProcesoModelo.AplicacionResultado: _dividendos!.Abrir(); break;
                        case ProConta.Contabilidad.Modelos.ProcesoModelo.FacturasCompra: _compras!.AbrirRecibidas(); break;
                    }
                },
            },
            _area, new ProConta.Contabilidad.UI.ModelosTributarios.DialogosModelosTributarios(() => this));
        var abrirModelos = new ComandoDelegado(() => _ = AbrirModelosAsync(null, null));
        // Prorrata de IVA (contabilidad/procesos/prorrata): definitiva del año (por defecto, la legal) y su regularización el 31/12 en la 4729.
        _prorrata = new ProConta.Contabilidad.UI.Prorrata.ModuloRegularizacionProrrata(
            new ProConta.Contabilidad.UI.Prorrata.ContextoRegularizacionProrrata(
                new ProConta.Contabilidad.Iva.ServicioRegularizacionProrrata(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.LiquidacionIva)),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                AbrirLiquidacion4T = () => _liquidacionIva.Abrir(4),
                GenerarInforme = () => _ = GenerarInformeGestoriaAsync(4),
                // Cambiar la definitiva rehace la regularización de los bienes de inversión si ya estaba grabada (contabilidad/procesos/regularizacion-bienes-inversion).
                Cambiada = () => _ = RehacerBienesInversionAsync(contexto.Contexto, new Actor(sesion.NombreOperador)),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirProrrata = new ComandoDelegado(() => _prorrata.Abrir());
        // Bienes de inversión (contabilidad/procesos/regularizacion-bienes-inversion): libro registro y regularización anual de su IVA por la prorrata (casilla 43).
        _servicioBienesInversion = new ProConta.Contabilidad.Iva.ServicioBienesInversion(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.LiquidacionIva));
        _bienesInversion = new ProConta.Contabilidad.UI.BienesInversion.ModuloBienesInversion(
            new ProConta.Contabilidad.UI.BienesInversion.ContextoBienesInversion(_servicioBienesInversion, contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirActivo = id => _activos!.AbrirFicha(id),
                AbrirProrrata = () => _prorrata.Abrir(),
            },
            _area, new ProConta.Contabilidad.UI.BienesInversion.DialogosBienesInversion(() => this));
        var abrirBienesInversion = new ComandoDelegado(() => _bienesInversion.Abrir());
        // Impuesto sobre Sociedades (contabilidad/procesos/impuesto-sociedades): cálculo como la hoja de la gestoría y asiento del 31/12 antes de la regularización.
        _impuestoSociedades = new ProConta.Contabilidad.UI.ImpuestoSociedades.ModuloImpuestoSociedades(
            new ProConta.Contabilidad.UI.ImpuestoSociedades.ContextoImpuestoSociedades(
                new ProConta.Contabilidad.Impuestos.ServicioImpuestoSociedades(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.ImpuestoSociedades)),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                ElegirDatosFiscales = () =>
                {
                    var dialogo = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = "Datos fiscales del Impuesto sobre Sociedades (HTML guardado desde la Sede)",
                        Filter = "Página web (*.htm;*.html)|*.htm;*.html|Todos los ficheros (*.*)|*.*",
                    };
                    return dialogo.ShowDialog(this) == true ? dialogo.FileName : null;
                },
                AbrirEnlace = url => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(),
                // Doble clic en un piso del paso «Alquiler de viviendas»: su activo con su cuenta de resultados (activos 2026-11-17 18:50).
                AbrirActivoDeCentro = centro => _ = _activos!.AbrirDeCentroAsync(centro),
                AbrirModelo = (modelo, periodo) => _ = AbrirModelosAsync(modelo, periodo),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirImpuestoSociedades = new ComandoDelegado(() => _impuestoSociedades.Abrir());
        // Reparto de dividendos (contabilidad/procesos/aplicacion-resultado): un asiento por socio, de reservas a su 526 con su retención, como lote regenerable,
        // y el acta de la junta en PDF (motor de informes, HTML › PDF con WebView2) en la carpeta de documentos de la empresa.
        var servicioDividendos = new ProConta.Contabilidad.Dividendos.ServicioDividendos(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.Dividendos));
        Action<string> abrirFichero = ruta =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Avisar($"Fichero guardado en {ruta}, pero Windows no lo ha podido abrir (no hay un programa asociado a ese tipo de fichero). Ábrelo desde el Explorador de Windows."); }
        };
        _dividendos = new ProConta.Contabilidad.UI.Dividendos.ModuloRepartoDividendos(
            new ProConta.Contabilidad.UI.Dividendos.ContextoRepartoDividendos(servicioDividendos, contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                // Un asiento por socio (2026-12-04 18:10): «Ver el asiento» abre el Diario con solo los asientos del reparto.
                VerAsientos = ids => _diario.AbrirEnAsientosAsync(ids, contexto.Contexto.Ejercicio),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                Actas = new ProConta.Contabilidad.Dividendos.ServicioActaDividendos(bd, servicioDividendos),
                HtmlAPdf = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(210, 297, 22, 22, 20, 22)),
                AbrirFichero = abrirFichero,
                // Documentos del reparto: el panel del gestor documental filtrado por su vínculo (documentos 2026-12-04).
                AbrirDocumentosReparto = (id, fecha) => AbrirDocumentosDe(ProConta.Documentos.Vinculo.Reparto(id, fecha)),
            },
            _area, new ProConta.Contabilidad.UI.Dividendos.DialogosRepartoDividendos(() => this));
        var abrirDividendos = new ComandoDelegado(() => _dividendos.Abrir());
        // Certificados para terceros (contabilidad/modelos-tributarios/certificados): los seis documentos anuales de los modelos 190, 180, 193 y 347 y la
        // relación de facturas de los inquilinos; PDF guardado en Documentos y envío por correo con el lote del programa, un correo por tercero.
        _certificados = new ProConta.Contabilidad.UI.Certificados.ModuloCertificados(
            contextoCertificados = new ProConta.Contabilidad.UI.Certificados.ContextoCertificados(
                new ProConta.Contabilidad.Certificados.ServicioCertificados(bd, new ProConta.Contabilidad.Presentacion.ServicioTgvi(bd, new ProConta.Contabilidad.Presentacion.ClienteTgviHttp()))
                {
                    // Certificado de empadronamiento (tipo 7, facturacion/contratos/certificado-empadronamiento): sale de los contratos de alquiler.
                    Empadronamiento = _facturacion.Contratos is { } contratosCert ? new ProConta.Facturacion.Contratos.FuenteEmpadronamientoContratos(contratosCert) : null,
                },
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                HtmlAPdf = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(210, 297, 22, 22, 20, 22)),
                AbrirFichero = abrirFichero,
                AbrirDocumento = id => _documentos.AbrirDocumento(id, false),
                AbrirFicha = (id, pestana) => _terceros.AbrirFicha(id, pestana switch
                {
                    // La antigua pestaña Contacto está dentro de «Tercero» desde el 2026-12-26 (terceros/pantallas).
                    "Contacto" or "Tercero" => ProConta.Terceros.UI.Logica.PestanaFicha.Tercero,
                    "Ventas" => ProConta.Terceros.UI.Logica.PestanaFicha.Ventas,
                    _ => (ProConta.Terceros.UI.Logica.PestanaFicha?)null,
                }),
                AbrirModelo = modelo => _ = AbrirModelosAsync(modelo, "0A"),
                EnviarLote = (descripcion, mensajes) => _correo.EnviarLoteAsync(contexto.Contexto.IdSociedadEjercicio, descripcion, "Certificados",
                    [.. mensajes.Select(m => new PreparacionLote(m.Referencia, async () =>
                    {
                        var r = await m.Preparar();
                        return r.EsCorrecto ? Resultado<MensajeNuevo>.Correcto(MensajeCertificados(contexto.Contexto.IdSociedadEjercicio, r.Valor)) : Resultado<MensajeNuevo>.Fallo(r.Errores);
                    }))]),
            },
            _area, new ProConta.Contabilidad.UI.Certificados.DialogosCertificados(() => this));
        // Documentos por WhatsApp (integraciones/whatsapp E4): factura, contrato, certificado de empadronamiento y certificados, solo con la conexión activa.
        _ = ActivarEnvioWhatsAppAsync(envioWhatsApp, contextoCertificados);
        var abrirCertificados = new ComandoDelegado(() => _ = AbrirCertificadosAsync());
        // Aplicación del resultado (contabilidad/procesos/aplicacion-resultado, fase 2): el resultado del ejercicio anterior (129) a la 121, a reserva
        // legal, a dividendos (un reparto con cargo a la 129) y a voluntarias, como lote regenerable.
        var servicioAplicacion = new ProConta.Contabilidad.Dividendos.ServicioAplicacionResultado(bd, new MotorAsientosAccess(bd), cuentas, servicioDividendos,
            () => autorizador.PuedeAsync(Acciones.Dividendos));
        _aplicacionResultado = new ProConta.Contabilidad.UI.Dividendos.ModuloAplicacionResultado(
            new ProConta.Contabilidad.UI.Dividendos.ContextoAplicacionResultado(servicioAplicacion, contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                AbrirRepartos = () => _dividendos.Abrir(),
                // Acta de la junta ordinaria (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria): aprueba las cuentas anuales, la gestión
                // del administrador y la aplicación grabada; se guarda en Documentos como Acta para el libro de actas.
                Actas = new ProConta.Contabilidad.Dividendos.ServicioActaJunta(bd, servicioAplicacion, pdf => ProConta.Informes.InformeLegalizacion.ContarPaginas(pdf)),
                HtmlAPdf = html => ConversorHtmlPdf.Compartido.Convertir(html, new PaginaPdf(210, 297, 22, 22, 20, 22)),
                AbrirFichero = abrirFichero,
                PedirDatosActa = p => ProConta.Contabilidad.UI.Dividendos.ModuloAplicacionResultado.PedirDatosActa(this, p),
                ElegirPdf = titulo => new ProConta.Contabilidad.UI.Dividendos.DialogosRepartoDividendos(() => this).ElegirPdf(titulo),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirAplicacion = new ComandoDelegado(() => _aplicacionResultado.Abrir());
        // Cierre del ejercicio (contabilidad/procesos/cierre-ejercicio): regularización, cierre y apertura del siguiente en una transacción, con la
        // comprobación previa (V5) enlazada a donde se resuelve; reabrir borra solo esos asientos. Crea también el ejercicio siguiente.
        var puedeCerrar = () => autorizador.PuedeAsync(Acciones.CierreEjercicio);
        _cierreEjercicio = new ProConta.Contabilidad.UI.Cierre.ModuloCierreEjercicio(
            new ProConta.Contabilidad.UI.Cierre.ContextoCierreEjercicio(
                new ProConta.Contabilidad.Cierre.ServicioCierreEjercicio(bd, new MotorAsientosAccess(bd), cuentas,
                    new ProConta.Contabilidad.Cierre.ServicioNuevoEjercicio(bd, puedeCerrar), puedeCerrar,
                    avisosGraves: async ctx => (await new ProConta.Inicio.Salud.ServicioSalud(new ProConta.Inicio.Salud.FuenteSaludAccess(bd)).RevisarAsync(ctx.IdSociedad, ctx.Ejercicio))
                        .Elementos.Where(e => e.Tipo == ProConta.Inicio.Salud.TipoSalud.Aviso && e.Gravedad == ProConta.Inicio.Salud.GravedadSalud.Grave).Select(e => e.Titulo).ToList()),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                Destino = destino => destino switch
                {
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.ImpuestoSociedades => () => _impuestoSociedades.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.Amortizacion => () => _amortizacion!.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.LiquidacionIva => () => _liquidacionIva.Abrir(4),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.Prorrata => () => _prorrata.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.FacturasPendientes => () => _facturasPendientes!.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.CentimosResiduales => () => _centimos!.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.AplicacionResultado => () => _aplicacionResultado.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.Diario => () => _diario.Abrir(),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.Salud => () => irAInicio.Execute(null),
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.ModelosTributarios => () => _ = AbrirModelosAsync("390", "0A"),
                    // Cuentas del ejercicio sin asignar en algún proceso (contabilidad/procesos/cierre-ejercicio 2026-12-17): su ficha, para pulsar «Auto».
                    ProConta.Contabilidad.Cierre.DestinoComprobacion.Ejercicios => () => AbrirParametros("ejercicios", contexto.Contexto.IdSociedadEjercicio),
                    _ => null,
                },
                Cambiada = () => _ = RefrescarTrimestreAsync(),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirCierreEjercicio = new ComandoDelegado(() => _cierreEjercicio.Abrir());
        // Cuentas anuales (contabilidad/procesos/cuentas-anuales): balance y pérdidas y ganancias del modelo pymes del Registro Mercantil con el ejercicio
        // anterior, sus comprobaciones y el PDF de las páginas del modelo. Solo lee.
        _cuentasAnuales = new ProConta.Contabilidad.UI.CuentasAnuales.ModuloCuentasAnuales(
            new ProConta.Contabilidad.UI.CuentasAnuales.ContextoCuentasAnuales(
                new ProConta.Contabilidad.CuentasAnuales.ServicioCuentasAnuales(bd), contexto.Contexto, contexto.RazonSocial, sesion.NombreOperador, Avisar)
            {
                GenerarPdf = GenerarCuentasAnualesPdfAsync,
                ExportarD2 = GenerarDepositoD2Async,
                AbrirMayor = (cuentasMayor, anio) => _mayor.Abrir(cuentasMayor, [anio]),
                AbrirCierre = () => _cierreEjercicio.Abrir(),
            },
            _area);
        var abrirCuentasAnuales = new ComandoDelegado(() => _cuentasAnuales.Abrir());
        // Legalización de libros (contabilidad/procesos/legalizacion-libros): DIARIO_001.pdf e INV_CUEN_001.pdf del ejercicio cerrado para el Registro
        // Mercantil, y ACTASCON_001.pdf con las actas del ejercicio (contabilidad/procesos/libro-de-actas), con sus huellas e instrucciones; toma el
        // Diario, sumas y saldos, las cuentas anuales y las actas sin recalcular. Solo lee.
        _legalizacion = new ProConta.Contabilidad.UI.Legalizacion.ModuloLegalizacion(
            new ProConta.Contabilidad.UI.Legalizacion.ContextoLegalizacion(
                new ProConta.Contabilidad.Legalizacion.ServicioLegalizacion(bd, async ctx =>
                    (await new ProConta.Activos.Gestion.ServicioActivos(bd, cuentas).ListarAsync(ctx))
                        .Where(a => !a.EsAjeno && (a.FechaBaja is null || a.FechaBaja.Value.Year >= ctx.Ejercicio))
                        .Select(a => new ProConta.Contabilidad.Legalizacion.ActivoInventario(a.Codigo, a.Nombre, a.Tipo, a.FechaCompra, a.Coste, a.Amortizado)).ToList(),
                    // Libro de actas (contabilidad/procesos/libro-de-actas): las actas del gestor documental con fecha de junta en el ejercicio.
                    ctx => ProConta.Contabilidad.Legalizacion.LibroActasReglas.LeerAsync(_servicioDocumentos, ctx.IdSociedad, ctx.Ejercicio, PaginasPdf)),
                contexto.Contexto, contexto.RazonSocial, Avisar)
            {
                Generar = GenerarLibrosLegalizacionAsync,
                Abrir = ruta => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true }),
                AbrirCierre = () => _cierreEjercicio.Abrir(),
                AbrirCuentasAnuales = () => _cuentasAnuales.Abrir(),
                AnadirActa = AnadirActaAsync,
                VistaPreviaActas = VistaPreviaActasAsync,
                VerDocumento = (id, porClasificar, titulo) => _documentos.AbrirSoloDocumento(id, porClasificar, titulo),
                EliminarDocumentos = ids => _documentos.EliminarDocumentosAsync(ids),
            },
            _area);
        var abrirLegalizacion = new ComandoDelegado(() => _legalizacion.Abrir());
        // Facturas pendientes de recibir (contabilidad/procesos/facturas-pendientes-recibir): gasto supuesto de los proveedores cuadrados con saldo deudor contra la
        // 4009 a 31/12 y su reversión el 1/1 del siguiente, como dos lotes propios; el cierre solo mira su estado.
        _facturasPendientes = new ProConta.Contabilidad.UI.FacturasPendientes.ModuloFacturasPendientes(
            new ProConta.Contabilidad.UI.FacturasPendientes.ContextoFacturasPendientes(
                new ProConta.Contabilidad.FacturasPendientes.ServicioFacturasPendientes(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.FacturasPendientes)),
                new ProConta.Contabilidad.Cierre.ServicioNuevoEjercicio(bd, puedeCerrar),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                Cambiada = () => _ = RefrescarTrimestreAsync(),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirFacturasPendientes = new ComandoDelegado(() => _facturasPendientes.Abrir());
        // Amortización de activos (contabilidad/procesos/amortizacion-de-activos): cuota de cada activo por días reales con tope en lo pendiente, un asiento por
        // periodo (anual, trimestral o mensual según el ejercicio) como lote propio; la ficha de activos solo consulta.
        _amortizacion = new ProConta.Contabilidad.UI.Amortizacion.ModuloAmortizacion(
            new ProConta.Contabilidad.UI.Amortizacion.ContextoAmortizacion(
                new ProConta.Contabilidad.Amortizacion.ServicioAmortizacion(bd, new MotorAsientosAccess(bd), () => autorizador.PuedeAsync(Acciones.Amortizacion)),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                AbrirParametros = clave => AbrirParametros(clave),
                Cambiada = () => _ = RefrescarTrimestreAsync(),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirAmortizacion = new ComandoDelegado(() => _amortizacion.Abrir());
        // Recalcular saldos (contabilidad/procesos/recalcular-saldos): compara la caché de saldos de las cuentas del ejercicio con sus apuntes y la rehace;
        // no genera asientos, así que no pide permiso propio.
        _recalcularSaldos = new ProConta.Contabilidad.UI.Saldos.ModuloRecalcularSaldos(
            new ProConta.Contabilidad.UI.Saldos.ContextoRecalcularSaldos(
                new ProConta.Contabilidad.Saldos.ServicioRecalcularSaldos(bd, new MotorAsientosAccess(bd)), contexto.Contexto, contexto.RazonSocial, Avisar)
            {
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
            },
            _area);
        var abrirRecalcularSaldos = new ComandoDelegado(() => _recalcularSaldos.Abrir());
        // Reiniciar el cuadre del Mayor (contabilidad/procesos/reiniciar-cuadre): en el ejercicio de trabajo, cuadradas las subcuentas con saldo dentro del umbral
        // y sin la casilla las demás, sin tocar las notas ni hacer asientos; refresca el Mayor abierto.
        _reinicioCuadre = new ProConta.Contabilidad.UI.ReinicioCuadre.ModuloReinicioCuadre(
            new ProConta.Contabilidad.UI.ReinicioCuadre.ContextoReinicioCuadre(new ProConta.Contabilidad.Mayor.FuenteMayorAccess(bd), contexto.Contexto.IdSociedad, ejercicio,
                contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                AbrirParametros = clave => AbrirParametros(clave),
                Cambiada = () => _mayor.RefrescarSiAbierto(),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirReinicioCuadre = new ComandoDelegado(() => _reinicioCuadre.Abrir());
        // Numerar facturas (contabilidad/procesos/numerar-facturas): el número de la factura en los cobros y pagos sin número de 40, 41 y 43, solo
        // cuando no hay duda; desde el menú todas las subcuentas, desde el Mayor las de su vista. Refresca el Mayor abierto.
        _numeracionFacturas = new ProConta.Contabilidad.UI.NumeracionFacturas.ModuloNumeracionFacturas(
            new ProConta.Contabilidad.UI.NumeracionFacturas.ContextoNumeracionFacturas(
                new ProConta.Contabilidad.Mayor.Numeracion.ServicioNumeracionFacturas(new ProConta.Contabilidad.Mayor.Numeracion.FuenteNumeracionAccess(bd), new MotorAsientosAccess(bd)),
                contexto.Contexto.IdSociedad, ejercicio, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                Cambiada = () => _mayor.RefrescarSiAbierto(),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        _mayor.NumerarFacturas = cuentasMayor => _numeracionFacturas.Abrir(cuentasMayor);
        var abrirNumeracionFacturas = new ComandoDelegado(() => _numeracionFacturas.Abrir());
        // Céntimos residuales (contabilidad/procesos/centimos-residuales): saldos de menos del umbral en las subcuentas de los grupos 1 a 5 (sin 47 ni 57),
        // saldados a 31/12 contra las cuentas de redondeo, un asiento por subcuenta, como lote propio; el cierre solo mira su estado.
        _centimos = new ProConta.Contabilidad.UI.Centimos.ModuloCentimos(
            new ProConta.Contabilidad.UI.Centimos.ContextoCentimos(
                new ProConta.Contabilidad.Centimos.ServicioCentimos(bd, new MotorAsientosAccess(bd), cuentas, () => autorizador.PuedeAsync(Acciones.CentimosResiduales)),
                contexto.Contexto, contexto.RazonSocial, new Actor(sesion.NombreOperador), Avisar)
            {
                VerAsiento = id => _mayor.VerAsientoAsync(id),
                AbrirMayor = cuentasMayor => _mayor.Abrir(cuentasMayor),
                AbrirParametros = clave => AbrirParametros(clave),
                Cambiada = () => _ = RefrescarTrimestreAsync(),
            },
            _area, new ProConta.Contabilidad.UI.Liquidacion.DialogosLiquidacionIva(() => this));
        var abrirCentimos = new ComandoDelegado(() => _centimos.Abrir());
        // Activos (activos 2026-11-17 18:50): listado, fichas en pestañas y alta paso a paso, en Datos maestros; abre el Mayor y la amortización.
        var servicioActivos = new ProConta.Activos.Gestion.ServicioActivos(bd, cuentas, () => autorizador.PuedeAsync(Acciones.Activos)) { Catastro = Catastro };
        _activos = new ProConta.Activos.UI.ModuloActivos(
            new ProConta.Activos.UI.ContextoActivos(servicioActivos, contexto.Contexto, contexto.RazonSocial, Avisar)
            {
                AbrirMayor = (cuentasMayor, anios) => { if (anios.Count == 0) _mayor.Abrir(cuentasMayor); else _mayor.Abrir(cuentasMayor, anios); },
                AbrirAmortizacion = () => _amortizacion.Abrir(),
                // Baja con venta de un activo con bienes de inversión en periodo: su regularización única del IVA (venta-bien-inversion).
                RegistrarVentaBienInversion = t => _bienesInversion.RegistrarVentaDeActivo(t),
                AbrirFacturaCompra = id => _compras.AbrirFactura(id),
                AbrirFacturaVenta = id => _facturacion.AbrirFactura(id),
                AbrirProgramada = id => _facturacion.AbrirProgramada(id),
                CrearPanelDocumentos = (id, nombre) => _documentos.CrearPanel(new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Activo, id, null, nombre)),
                CrearPanelTareas = (id, nombre) => _tareas.CrearPanel(new ProConta.Tareas.VinculoTarea(ProConta.Tareas.TipoVinculoTarea.Activo, id, nombre)).Vista,
                Cotizaciones = cotizaciones,
                // Formulario de subcuentas (activos 2026-11-28 20:07): el buscador de cuentas, filtrado por el prefijo de la línea de la plantilla.
                ElegirSubcuenta = (trabajo, prefijo, titulo) =>
                    ProConta.Contabilidad.UI.DialogoCuentas.Elegir(this, new ProConta.Contabilidad.UI.BuscadorCuentasVM(cuentas, trabajo, [prefijo]), titulo) is { } c
                        ? new ProConta.Activos.Subcuentas.SubcuentaElegida(c.IdIdentidadContable, c.Codigo.Trim(), c.Nombre.Trim()) : null,
                // Análisis de los activos financieros (activos/activos-financieros 2026-11-23): histórico de Yahoo, precio del día de EODHD y cambio del BCE.
                Cartera = new ProConta.Activos.Gestion.ServicioCarteraFinanciera(bd, servicioActivos, cotizaciones, clienteYahoo, cambiosDivisa),
                // Baja o venta de activos (activos 2026-12-02): sus asientos quedan a nombre del operador.
                Operador = new Actor(sesion.NombreOperador),
            },
            _area, new ProConta.Activos.UI.Vistas.DialogosActivos(() => this));
        var abrirActivos = new ComandoDelegado(() => _activos.AbrirListado());
        // Informes (contabilidad/balances e informes/excel): cada opción genera el libro Excel con su tabla dinámica y lo abre.
        _balances = new ProConta.Contabilidad.Balances.GeneradorBalances(bd);
        _razonSocial = contexto.RazonSocial;
        var balanceSituacion = new ComandoDelegado(() => _ = GenerarBalanceAsync(ProConta.Contabilidad.Balances.TipoBalance.Situacion));
        var balancePyG = new ComandoDelegado(() => _ = GenerarBalanceAsync(ProConta.Contabilidad.Balances.TipoBalance.PerdidasYGanancias));
        _gestoria = new ProConta.Inicio.Gestoria.ComposicionInformeGestoria(bd);
        var informeGestoria = new ComandoDelegado(() => _ = GenerarInformeGestoriaAsync());
        var publicarMayorWeb = new ComandoDelegado(() => _ = PublicarMayorWebAsync());
        _sumasYSaldos = new ProConta.Contabilidad.Balances.GeneradorSumasYSaldos(bd);
        var sumasYSaldos = new ComandoDelegado(() => _ = GenerarSumasYSaldosAsync());
        _mayorCompleto = new ProConta.Contabilidad.Mayor.GeneradorMayorCompleto(bd);
        var mayorExcel = new ComandoDelegado(() => _ = GenerarMayorExcelAsync());
        _librosIva = new ProConta.Contabilidad.Iva.GeneradorLibrosIva(bd);
        var librosIva = new ComandoDelegado(() => _ = GenerarLibrosIvaAsync());
        _rutaBd = ubicacion.RutaBaseDatos;
        _operador = sesion.NombreOperador;
        var abrirClaude = new ComandoDelegado(AbrirClaude);
        var opciones = new[]
        {
            new OpcionNavegacion("Inicio", Icono("layout"), true, false, "Página de inicio", irAInicio),
            new OpcionNavegacion("Tareas", Icono("check"), true, false,
                "Tareas y recordatorios de la sociedad con su vencimiento: avisan en la agenda de Inicio con la antelación de cada una, se repiten solas y se vinculan a un activo, un tercero o un contrato",
                new ComandoDelegado(() => _tareas.Abrir())),
            new OpcionNavegacion("Datos maestros", Icono("user"), true, false, "Terceros (clientes, proveedores, contactos…), activos de la sociedad (inmuebles, vehículos, instalaciones…) y documentos", abrirTerceros),
            new OpcionNavegacion("Terceros", null, true, false, "Buscador y fichas de terceros (clientes, proveedores, contactos…)", abrirTerceros, EsHija: true),
            new OpcionNavegacion("Activos", null, true, false,
                "Inmuebles, vehículos, instalaciones y aplicaciones de la sociedad: listado con sus cifras del año, ficha con su cuenta de resultados, subcuentas y amortización, y alta paso a paso",
                abrirActivos, EsHija: true),
            new OpcionNavegacion("Documentos", null, true, false,
                "Gestor documental de la sociedad: añade ficheros (o arrástralos) a «Por clasificar», revisa lo que el programa propone (tipo, fecha, título y vínculo), " +
                "archívalos de una vez y vincúlalos a modelos, ejercicios, terceros, activos, facturas o asientos; vista previa, versiones y búsqueda",
                abrirDocumentos, EsHija: true),
            new OpcionNavegacion("Ventas", Icono("doc"), true, false, "Facturas de venta: emitidas y borradores", abrirFacturas),
            new OpcionNavegacion("Contratos", null, true, false,
                "Contratos de alquiler de vivienda y de local: datos, cláusulas y el documento en vivo; genera el PDF o el Word, lo guarda en Documentos y crea su factura programada",
                new ComandoDelegado(() => _facturacion.AbrirContratos()), EsHija: true),
            new OpcionNavegacion("Revisiones IPC/IRAV", null, true, false,
                "Revisiones anuales de renta de las programadas por IPC o IRAV: índice del INE, avisos al inquilino (correo o a mano), aplazar y modificar el incremento",
                new ComandoDelegado(() => _facturacion.AbrirRevisiones()), EsHija: true),
            new OpcionNavegacion("Remesas SEPA", null, true, false,
                "Recibos domiciliados SEPA: prepara la remesa con las facturas SEPA pendientes de cobro y las devueltas, genera el fichero XML para la banca electrónica y sigue cada remesa hasta que se carga",
                new ComandoDelegado(() => _facturacion.AbrirRemesasSepa()), EsHija: true),
            new OpcionNavegacion("Facturas programadas", null, true, false, "Facturas que se generan solas en cada vencimiento: su programación, sus líneas y la generación por lotes", abrirProgramadas, EsHija: true),
            new OpcionNavegacion("Avaibook", null, true, false, "Reservas de Avaibook y otras ventas registradas antes de facturarlas: importación, ficha y «Facturar ventas…» por mes, cliente y activo", abrirVentas, EsHija: true),
            new OpcionNavegacion("Compensar comisiones", null, true, false,
                "Facturas de comisión de las plataformas (Airbnb, Booking…) frente a las facturas de venta de sus reservas: propone el cruce, compensa la 410 contra la 430 con un apunte por factura de venta y lo deshace",
                new ComandoDelegado(() => _compras.AbrirCompensacionComisiones()), EsHija: true),
            new OpcionNavegacion("Impuesto turístico", null, true, false,
                "Impuesto sobre las estancias turísticas de Cataluña: cálculo del semestre desde las reservas, cifras para copiar en el modelo 950 de la ATC, exportación a Excel y marca de presentado",
                new ComandoDelegado(() => _ = AbrirImpuestoTuristicoAsync(null)), EsHija: true),
            new OpcionNavegacion("Facturas de venta", null, true, false, "Listado de facturas de venta y borradores del ejercicio, con su detalle y acciones", abrirFacturas, EsHija: true),
            new OpcionNavegacion("Compras", Icono("scan"), true, false, "Facturas de compra: los PDF de la carpeta de proveedores, su revisión y el modo prueba del reconocimiento", abrirRecibidas),
            new OpcionNavegacion("Facturas de compra", null, true, false, "Facturas de compra del ejercicio reconocidas de sus PDF: revisión, corrección y registro (y el modo prueba, en el menú contextual)", abrirRecibidas, EsHija: true),
            new OpcionNavegacion("Facturas pendientes", null, true, false,
                "Facturas de compra que faltan: cargos del banco sin contabilizar, en la 555 o pagados a un proveedor sin casar que esperan factura, con sus pistas, " +
                "y facturas de proveedores mensuales, bimestrales o trimestrales que deberían haber llegado (vista «Recurrentes»), con los datos para pedirlas. Solo para revisar y reclamar: no genera asientos",
                abrirPendientesBanco, EsHija: true),
            new OpcionNavegacion("Correo", Icono("mail"), true, false, "Correo enviado por ProContaVF: estado de cada mensaje, contenido, adjuntos e intentos", abrirCorreo),
            new OpcionNavegacion("Correo enviado", null, true, false, "Registro común del correo enviado (facturas y demás), con reintentos y reenvíos en el menú contextual", abrirCorreo, EsHija: true),
            new OpcionNavegacion("Correo recibido", null, true, false, "Correo que llega a la cuenta del ejercicio: facturas de compra importadas, documentos en espera y remitentes no autorizados", new ComandoDelegado(() => _correo.AbrirRecibido()), EsHija: true),
            new OpcionNavegacion("WhatsApp", null, true, false,
                "Mensajes de WhatsApp de la sociedad agrupados por móvil, como en WhatsApp: leer, contestar dentro de las 24 h, enviar plantillas y asignar los móviles sin asignar a un tercero o a una reserva",
                new ComandoDelegado(() => _whatsApp?.AbrirPantalla(_area)), EsHija: true),
            new OpcionNavegacion("Contabilidad", Icono("book"), true, false, "Contabilidad: Mayor, Diario, liquidación de IVA, modelos tributarios, procesos contables, fin de trimestre, fin de ejercicio y asientos manuales", abrirMayor),
            new OpcionNavegacion("Asiento manual", null, true, false,
                "Asiento nuevo hecho a mano o desde una plantilla, con su vista previa; para corregir un apunte, ábrelo desde el Mayor con «Asistente de corrección…»",
                new ComandoDelegado(() => _ = _asientos.AbrirNuevoAsync()), EsHija: true),
            new OpcionNavegacion("Mayor", null, true, false,
                "Mayor de una o varias cuentas (o de un código corto) en los ejercicios que elijas: vistas Normal, Compacto, Solo pendientes y Agrupar 700, filtros, asiento e historial de cada apunte",
                abrirMayor, EsHija: true),
            new OpcionNavegacion("Diario", null, true, false,
                "Todos los apuntes del ejercicio, por asiento o en lista: filtros, sumas, ficha del asiento con edición rápida, asientos borrados y exportación a PDF o Excel",
                abrirDiario, EsHija: true),
            new OpcionNavegacion("Asientos", null, true, false,
                "Los asientos por fecha de grabación, para revisar lo que se ha hecho: vistas rápidas (hoy, para revisar, sin revisar…), marca de revisado (F4), filtros, agrupación y el origen de cada asiento",
                abrirListaAsientos, EsHija: true),
            new OpcionNavegacion("Auditoría de asientos", null, true, false,
                "Una fila por cada forma distinta de asiento (programa, tipología y lado y cuenta de cada apunte) con un asiento de muestra: revisar pocos y dar por buenos todos los de su forma (F4); " +
                "varias formas en una tipología, contraste con ContaSol y formas nuevas tras revisar",
                abrirTipologias, EsHija: true),
            new OpcionNavegacion("Liquidación de IVA", null, true, false,
                "Procesos contables › Liquidación de IVA: un asiento por trimestre que salda las 472 y 477, lleva lo no deducible a la 6341 y el resultado a la 4750 o la 4700; importe ajustable a lo presentado y activación del trimestre siguiente",
                abrirLiquidacionIva, EsHija: true),
            new OpcionNavegacion("Modelos tributarios", null, true, false,
                "Modelos tributarios: los modelos de la sociedad (303, 111, 115, 123, 349, 202, 390, 190, 180, 193, 347 y 200) con sus plazos y su estado; borrador de la AEAT, fichero, " +
                "«Presentar…» con el certificado de la sociedad (en la copia de pruebas, en el entorno de pruebas de la AEAT), complementarias, justificantes y «Consultar a la AEAT»",
                abrirModelos, EsHija: true),
            new OpcionNavegacion("Certificados", null, true, false,
                "Certificados para terceros: los de retenciones del trabajo, de profesionales, de dividendos y de alquileres, la relación de facturas de los inquilinos " +
                "y el 347 para contrastar; en borrador hasta presentar su modelo, guardados en Documentos y enviados por correo, un correo por tercero",
                abrirCertificados, EsHija: true),
            new OpcionNavegacion("Reparto de dividendos", null, true, false,
                "Procesos contables › Reparto de dividendos: del neto de cada socio (por defecto, lo ya pagado en su 526) calcula el bruto y la retención del ejercicio y graba el asiento de reservas a dividendos; corregir o deshacer con motivo",
                abrirDividendos, EsHija: true),
            new OpcionNavegacion("Reiniciar el cuadre del Mayor", null, true, false,
                "Procesos contables › Reiniciar el cuadre del Mayor: en el ejercicio de trabajo, marca como cuadradas las subcuentas con saldo dentro del umbral (Configuración general, vacío 0,05 €) " +
                "y quita la casilla a las demás; enseña antes lo que cambia, conserva las notas y no hace asientos",
                abrirReinicioCuadre, EsHija: true),
            new OpcionNavegacion("Conciliar N43 con facturas", null, true, false,
                "Procesos contables › Conciliar N43 con facturas: pone el número de la factura a los cobros y pagos sin número de las subcuentas 40, 41 y 43 cuando no hay duda " +
                "(enlace con la línea N43, número en el concepto del banco, importe único o secuencia mensual); enseña antes lo que pone y los números que no cuadran. " +
                "También se hace solo al guardar asientos en esas subcuentas",
                abrirNumeracionFacturas, EsHija: true),
            new OpcionNavegacion("Recalcular saldos", null, true, false,
                "Procesos contables › Recalcular saldos: compara el saldo y el número de apuntes guardados de cada cuenta del ejercicio con sus apuntes, lista las diferencias " +
                "y los códigos con apuntes que no están en el plan, y «Recalcular» los rehace. No crea ni cambia asientos",
                abrirRecalcularSaldos, EsHija: true),
            // Cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26): antes de «Fin de trimestre», por decisión del propietario (2026-12-26 10:46).
            new OpcionNavegacion("Cierre mensual", null, true, false,
                "Procesos contables › Cierre mensual: lista de comprobación de cada mes (bancos, compras, ventas, nóminas, amortización, avisos graves y, al acabar el trimestre, " +
                "modelos e IVA) que dice qué falta y abre la pantalla donde se resuelve; al completarla, el mes se marca como revisado",
                abrirCierreMensual, EsHija: true),
            // Fin de trimestre (contabilidad/procesos 2026-11-24): las mismas pantallas de su sitio, en el orden en que se hacen al terminar cada trimestre.
            new OpcionNavegacion("Fin de trimestre", null, true, false,
                "Procesos que se hacen al terminar cada trimestre, en este orden: compras registradas, bancos conciliados, nóminas contabilizadas, libros registro de IVA, " +
                "informe para la gestoría, modelos tributarios y, con el 303 presentado, la liquidación de IVA. Abre la Liquidación de IVA",
                abrirLiquidacionIva, EsHija: true),
            new OpcionNavegacion("Facturas pendientes", null, true, false,
                "Procesos contables › Fin de trimestre › Facturas pendientes: facturas de compra que faltan, desde los cargos del banco y de los proveedores habituales; " +
                "que el trimestre tenga todas sus compras antes de liquidar el IVA",
                abrirPendientesBanco, EsNieta: true),
            new OpcionNavegacion("Líneas N43", null, true, false,
                "Procesos contables › Fin de trimestre › Líneas N43: extractos importados hasta el último día del trimestre y cada movimiento con su cuenta y su asiento",
                new ComandoDelegado(() => _lineasN43.Abrir()), EsNieta: true),
            new OpcionNavegacion("Nóminas", null, true, false,
                "Procesos contables › Fin de trimestre › Nóminas: las de los tres meses del trimestre importadas y contabilizadas (alimentan el 111)",
                new ComandoDelegado(() => _nominas.Abrir()), EsNieta: true),
            new OpcionNavegacion("Libros registro de IVA…", null, true, false,
                "Procesos contables › Fin de trimestre › Libros registro de IVA: facturas expedidas y recibidas del trimestre con los totales por tipo y su cuadre con el 303",
                librosIva, EsNieta: true),
            new OpcionNavegacion("Informe para la gestoría…", null, true, false,
                "Procesos contables › Fin de trimestre › Informe para la gestoría: el Excel del trimestre con la liquidación del IVA estimada, la prorrata y los controles antes de presentar",
                informeGestoria, EsNieta: true),
            new OpcionNavegacion("Modelos tributarios", null, true, false,
                "Procesos contables › Fin de trimestre › Modelos tributarios: los del trimestre (303, 111, 115, 123, 349 y, en su mes, el 202) con su borrador, su presentación y su justificante",
                abrirModelos, EsNieta: true),
            new OpcionNavegacion("Liquidación de IVA", null, true, false,
                "Procesos contables › Fin de trimestre › Liquidación de IVA: el asiento del trimestre, ajustado al importe del 303 presentado, que activa el trimestre siguiente",
                abrirLiquidacionIva, EsNieta: true),
            new OpcionNavegacion("Fin de ejercicio", null, true, false,
                "Procesos contables que se hacen al terminar el año, en este orden: amortización, provisión de facturas, céntimos residuales, prorrata, liquidación del IVA del 4T, Impuesto sobre Sociedades y cierre; y, en el ejercicio siguiente, la aplicación del resultado, las cuentas anuales, el acta de la junta ordinaria y la legalización de los libros. " +
                "El Cierre del ejercicio tiene una comprobación previa que dice qué falta de cada paso",
                abrirCierreEjercicio, EsHija: true),
            new OpcionNavegacion("Amortización de activos", null, true, false,
                "Procesos contables › Fin de ejercicio › Amortización de activos: cuota de cada activo según su plan (días reales, tope en lo pendiente, descontando lo ya contabilizado), " +
                "un asiento por periodo (68 contra 28, con el centro del activo) con casilla para excluir activos; repetir o deshacer con motivo",
                abrirAmortizacion, EsNieta: true),
            new OpcionNavegacion("Provisión facturas", null, true, false,
                "Procesos contables › Fin de ejercicio › Provisión facturas: proveedores y acreedores cuadrados en el Mayor con saldo deudor a 31/12 (pagado sin factura), su base supuesta y cuenta de gasto; " +
                "provisión a 31/12 contra la 4009 y su reversión el 1/1 del ejercicio siguiente, con casilla para excluir y base editable",
                abrirFacturasPendientes, EsNieta: true),
            new OpcionNavegacion("Céntimos residuales", null, true, false,
                "Procesos contables › Fin de ejercicio › Céntimos residuales: subcuentas de los grupos 1 a 5 (salvo 47 y 57) con un saldo a 31/12 menor que el umbral del ejercicio, " +
                "saldadas contra las cuentas de redondeo (659 y 759) con un asiento por subcuenta y casilla para excluir; repetir o deshacer con motivo",
                abrirCentimos, EsNieta: true),
            new OpcionNavegacion("Prorrata de IVA", null, true, false,
                "Procesos contables › Fin de ejercicio › Prorrata de IVA: provisional, legal del año y definitiva (la de la gestoría), su regularización por trimestre y el asiento del 31/12 a la 4729 que deduce el 303 del 4T",
                abrirProrrata, EsNieta: true),
            new OpcionNavegacion("Bienes de inversión", null, true, false,
                "Procesos contables › Fin de ejercicio › Bienes de inversión: libro registro de los bienes de inversión de actividades en prorrata y regularización anual de su IVA " +
                "cuando la prorrata definitiva se aparta más de 10 puntos de la del año de compra (5 años, 10 los inmuebles), con el asiento del 31/12 que va a la casilla 43 del 303 del 4T",
                abrirBienesInversion, EsNieta: true),
            new OpcionNavegacion("Liquidación de IVA (4T)", null, true, false,
                "Procesos contables › Fin de ejercicio › Liquidación de IVA del cuarto trimestre: la misma pantalla de la liquidación, abierta en el 4T, después de regularizar la prorrata",
                new ComandoDelegado(() => _liquidacionIva.Abrir(4)), EsNieta: true),
            new OpcionNavegacion("Impuesto sobre Sociedades", null, true, false,
                "Procesos contables › Fin de ejercicio › Impuesto sobre Sociedades: resultado contable, ajustes que confirma la gestoría, cuota por tramos con la bonificación por alquiler de viviendas, retenciones de las 473 y el asiento del 31/12 (6300 contra 473 y 4752 o 4709) antes de la regularización",
                abrirImpuestoSociedades, EsNieta: true),
            new OpcionNavegacion("Cierre del ejercicio", null, true, false,
                "Procesos contables › Fin de ejercicio › Cierre del ejercicio: comprobación previa, regularización de los grupos 6 y 7 a la cuenta de resultados, cierre de los grupos 1 a 5 y apertura del ejercicio siguiente, grabados de una vez con la marca de cerrado; reabrir con motivo y crear el ejercicio siguiente",
                abrirCierreEjercicio, EsNieta: true),
            new OpcionNavegacion("Aplicación del resultado", null, true, false,
                "Procesos contables › Fin de ejercicio › Aplicación del resultado: en el ejercicio siguiente al cerrado, el resultado que la apertura deja en la 129 " +
                "a la 121 si es pérdida o, si es beneficio, a compensar pérdidas, a reserva legal (el mínimo de la ley), a dividendos (un reparto con cargo a la 129) y el resto a voluntarias; repetir o deshacer con motivo",
                abrirAplicacion, EsNieta: true),
            new OpcionNavegacion("Cuentas anuales", null, true, false,
                "Procesos contables › Fin de ejercicio › Cuentas anuales: balance y pérdidas y ganancias del modelo pymes del Registro Mercantil, con el ejercicio anterior y la clave oficial de cada partida, " +
                "las comprobaciones del Registro (activo igual a patrimonio neto y pasivo, mismo resultado, subcuentas sin partida), las subcuentas de cada partida y el PDF de las páginas del modelo",
                abrirCuentasAnuales, EsNieta: true),
            new OpcionNavegacion("Acta de la junta ordinaria", null, true, false,
                "Procesos contables › Fin de ejercicio › Acta de la junta ordinaria: con la aplicación del resultado confirmada y el PDF de las cuentas anuales, genera el acta de la junta " +
                "general ordinaria que aprueba las cuentas, la gestión del administrador y la aplicación del resultado, y la guarda en Documentos como Acta para el libro de actas",
                new ComandoDelegado(() => _ = _aplicacionResultado.AbrirYGenerarActaAsync()), EsNieta: true),
            new OpcionNavegacion("Legalización de libros", null, true, false,
                "Procesos contables › Fin de ejercicio › Legalización de libros: genera DIARIO_001.pdf (libro Diario con suma y sigue), INV_CUEN_001.pdf (balance inicial, sumas y saldos " +
                "trimestrales, inventario de cierre y cuentas anuales) y ACTASCON_001.pdf (las actas firmadas de las juntas del año) del ejercicio cerrado, con sus huellas SHA-256, " +
                "y explica cómo presentarlos en el Registro Mercantil antes del 30 de abril",
                abrirLegalizacion, EsNieta: true),
            new OpcionNavegacion("Bancos", Icono("bank"), true, false,
                "Cuentas bancarias de la sociedad: saldo según el banco y según su 572, movimientos, extractos Norma 43 importados, «Importar N43» y reversión de lotes",
                new ComandoDelegado(() => _bancos.Abrir())),
            new OpcionNavegacion("Importar movimientos", null, true, false,
                "Cuentas bancarias de la sociedad: saldos según el banco y según su 572, extractos importados, «Importar N43» y reversión de lotes",
                new ComandoDelegado(() => _bancos.Abrir()), EsHija: true),
            new OpcionNavegacion("Líneas N43", null, true, false,
                "Movimientos bancarios importados: su cuenta de destino, asiento y palabras clave, con filtros y todas las acciones en el menú contextual",
                new ComandoDelegado(() => _lineasN43.Abrir()), EsHija: true),
            new OpcionNavegacion("Nóminas", Icono("coin"), true, false,
                "Nóminas del ejercicio por mes y paga: importar el Excel de la gestoría (o el que llega por correo), resolver trabajadores, contabilizar, deshacer y reemplazar",
                new ComandoDelegado(() => _nominas.Abrir())),
            new OpcionNavegacion("Informes", Icono("xls"), true, false, "Informes del ejercicio de trabajo en Excel y en PDF", balanceSituacion),
            new OpcionNavegacion("Balance de situación", null, true, false,
                "Genera en Excel el balance de situación del ejercicio de trabajo (PGC Pymes 2008): tabla dinámica por bloque, apartado, título, cuenta y subcuenta, con los meses en columnas y filtros por centro de coste y departamento, y lo abre",
                balanceSituacion, EsHija: true),
            new OpcionNavegacion("Pérdidas y ganancias", null, true, false,
                "Genera en Excel la cuenta de pérdidas y ganancias del ejercicio de trabajo (PGC Pymes 2008), sin la regularización ni el cierre: tabla dinámica por apartado, título, cuenta y subcuenta, con los meses en columnas y filtros por centro de coste y departamento, y la abre",
                balancePyG, EsHija: true),
            new OpcionNavegacion("Sumas y saldos…", null, true, false,
                "Genera en PDF o en Excel el balance de sumas y saldos del ejercicio de trabajo entre dos fechas: sumas del Debe y del Haber y saldo deudor o acreedor " +
                "por grupo, subgrupo, cuenta y subcuenta (eliges los niveles). Lo guarda en la carpeta de documentos de la empresa, vinculado al ejercicio, y lo abre",
                sumasYSaldos, EsHija: true),
            new OpcionNavegacion("Mayor en Excel…", null, true, false,
                "Genera en Excel el mayor de todas las subcuentas del ejercicio de trabajo para la gestoría: portada con controles, sumas y saldos con enlaces, " +
                "una sección plegable por subcuenta y una tabla de apuntes con filtros. Pide las fechas (por defecto, hasta el último trimestre terminado), " +
                "lo guarda en la carpeta de documentos de la empresa (Gestoria del año), vinculado al ejercicio, y lo abre",
                mayorExcel, EsHija: true),
            new OpcionNavegacion("Libros registro de IVA…", null, true, false,
                "Genera en PDF o en Excel los libros registro de facturas expedidas y de facturas recibidas de un trimestre, un mes o entre fechas del ejercicio de trabajo, " +
                "con los totales por tipo y el cuadre con el 303 del periodo. Lo guarda en la carpeta de documentos de la empresa, vinculado al ejercicio, y lo abre",
                librosIva, EsHija: true),
            new OpcionNavegacion("Informe para la gestoría…", null, true, false,
                "Genera en Excel el informe trimestral para la gestoría del ejercicio de trabajo: liquidación del IVA (303) por trimestres, prorrata y su regularización estimada, " +
                "controles antes de presentar, pérdidas y ganancias, balance, ratios y facturas emitidas y recibidas. Pregunta el trimestre (por defecto, el último terminado) y lo abre",
                informeGestoria, EsHija: true),
            new OpcionNavegacion("Publicar Mayor (web)", null, true, false,
                "Publica en GitHub Pages el mayor interactivo cifrado del ejercicio de trabajo y el anterior para la gestoría (cuentas, mayor, asientos, sumas y saldos y buscador) " +
                "y lo abre con el enlace completo, que también copia. La conexión se configura en Parámetros y tablas › Integraciones › «GitHub Pages · Conexión»",
                publicarMayorWeb, EsHija: true),
            // IA (plataforma/conector-claude): Claude Desktop con el conector de ProContaVF sobre la BD abierta.
            new OpcionNavegacion("IA", Icono("wand"), true, false, "Claude Desktop con el conector de ProContaVF: consultas y propuestas de asientos sobre esta base de datos", abrirClaude),
            new OpcionNavegacion("Abrir Claude", null, true, false,
                "Comprueba que Claude Desktop tiene el conector de ProContaVF configurado con esta misma base de datos (si no, lo configura con tu permiso) y abre Claude Desktop",
                abrirClaude, EsHija: true),
            new OpcionNavegacion("Configuración", Icono("gear"), true, false, "Parámetros y tablas: empresas, ejercicios, series, conceptos, formas de pago…", abrirParametros),
            new OpcionNavegacion("Parámetros y tablas", null, true, false, "Mantenimiento de las tablas y los parámetros de la aplicación, con buscador", abrirParametros, EsHija: true),
            // Grupos y permisos (seguridad/pantallas/grupos-y-permisos): acciones y sociedades de cada grupo de operadores.
            new OpcionNavegacion("Grupos y permisos", null, true, false,
                "Qué puede hacer cada grupo de operadores (acciones protegidas y sociedades) y quién está en cada grupo. Solo para quien gestiona operadores",
                new ComandoDelegado(() => _ = AbrirGruposPermisosAsync()), EsHija: true),
            // Automatizaciones (plataforma/automatizaciones): lo que el agente hace solo, con su nivel, su horario y su historial.
            new OpcionNavegacion("Automatizaciones", null, true, false,
                "Tareas que el agente de ProContaVF hace solo aunque el programa esté cerrado: nivel, horario, «Ejecutar ahora» e historial. Solo administradores",
                new ComandoDelegado(() => _ = AbrirAutomatizacionesAsync()), EsHija: true),
            new OpcionNavegacion("Importar ContaSol", null, true, false, "Importa la contabilidad de ContaSol por ejercicios (una BD por ejercicio), con simulación previa", abrirContaSol, EsHija: true),
            // Registro de errores (plataforma/registro-errores): consulta de los errores inesperados guardados en este equipo.
            new OpcionNavegacion("Registro de errores", null, true, false,
                "Errores inesperados de ProContaVF y del conector de Claude Desktop guardados en este equipo (últimos 12 meses), con su detalle técnico para enviarlo a soporte",
                new ComandoDelegado(AbrirRegistroErrores), EsHija: true),
            // Raíces de las rutas de documentos (plataforma/configuracion/raices-documentos): para un segundo puesto que ve las carpetas por la red.
            new OpcionNavegacion("Carpetas en este equipo…", null, true, false,
                "Dónde ve este equipo la carpeta de documentos y la del NAS, si no es donde las ve el equipo principal (por ejemplo, por la red). Solo cambia este equipo",
                new ComandoDelegado(AbrirCarpetasEsteEquipo), EsHija: true),
        }.Concat(entorno.EsPruebas ? [] : new[]
        {
            // Entorno de pruebas (plataforma/entorno-pruebas): el refresco se lanza desde producción.
            new OpcionNavegacion("Actualizar la copia de pruebas…", null, true, false,
                "Sustituye la copia de pruebas por una imagen de producción tal como está ahora (la BD y sus carpetas), con el correo desviado y sin VeriFactu. En producción no cambia nada",
                new ComandoDelegado(() => _ = ActualizarCopiaPruebasAsync()), EsHija: true),
        }).ToArray();
        // Grupos con más de tres opciones: plegados al entrar, se despliegan con un clic en su título (2026-11-23).
        ProConta.UI.Base.Navegacion.MenuPlegable.Organizar(opciones);
        foreach (var o in opciones.Where(o => o.EsPlegable))
            o.ConectarPlegado(() => ProConta.UI.Base.Navegacion.MenuPlegable.Alternar(opciones, o));
        Navegacion.ItemsSource = opciones;
        IniciarAccesosRapidos(opciones, bd, sesion.IdOperador);
        RefrescarEstado();
    }

    public ICommand AlternarNavegacionCommand { get; }
    public ICommand GuardarActivaCommand { get; }
    public ICommand CerrarActivaCommand { get; }

    /// <summary>Cierra todas las pestañas menos Inicio (su tecla del catálogo de atajos, Ctrl+Mayús+F4, o el botón al final de la tira de pestañas).</summary>
    public ICommand CerrarTodasCommand { get; }

    /// <summary>Abre (o activa) la pestaña Parámetros y tablas.</summary>
    /// <param name="clave">Tabla que se abre dentro (por ejemplo «reglasventa»); null, la primera o la que estuviera.</param>
    /// <summary>
    /// Los mantenimientos de las ventas por facturar, con «Reglas de venta» en su ficha propia (facturacion/reservas 2026-11-29 17:35): lista
    /// agrupada por origen, frase que resume la regla y cuatro apartados, sobre los mismos datos del proveedor de la tabla.
    /// </summary>
    private static IEnumerable<IProveedorMantenimiento> ProveedoresVentasConVistas(IBaseDatos bd, ProConta.Facturacion.Ventas.ServicioVentas ventas,
        ProConta.Facturacion.Ventas.IClienteAvaibook avaibook, ISelectorTerceros terceros, ProConta.Facturacion.Ventas.ServicioNuki? nuki) =>
        ProConta.Facturacion.Ventas.ProveedoresVentas.Todos(bd, ventas, avaibook, nuki).Select(p => p is ProConta.Facturacion.Ventas.ProveedorReglasVenta reglas
            ? new ProConta.Facturacion.UI.ReglasVenta.ProveedorReglasVentaConVista(reglas, terceros) : p);

    private void AbrirParametros(string? clave = null, object? registro = null)
    {
        if (_mantenimiento is not null && _area.Pestanas.Contains(_mantenimiento))
        {
            _area.Activar(_mantenimiento);
            if (clave is not null) _ = _mantenimiento.IrAAsync(clave, registro);
            return;
        }
        _mantenimiento = _crearMantenimiento();
        _area.Abrir(_mantenimiento);
        _ = _mantenimiento.IniciarAsync(clave, registro);
    }

    /// <summary>Abre (o activa) la pestaña Importar ContaSol.</summary>
    private void AbrirImportacionContaSol()
    {
        if (_importacionContaSol is not null && _area.Pestanas.Contains(_importacionContaSol))
        {
            _area.Activar(_importacionContaSol);
            return;
        }
        _importacionContaSol = _crearImportacionContaSol();
        _area.Abrir(_importacionContaSol);
    }

    internal ModuloFacturacion Facturacion => _facturacion;

    /// <summary>Abre la pestaña de Terceros (lo usan la navegación y el modo de capturas).</summary>
    internal ModuloTerceros Terceros => _terceros;

    private void RefrescarEstado()
    {
        TextoPantallas.Text = _area.Resumen;
        PuntoCambios.Visibility = _area.HayCambios ? Visibility.Visible : Visibility.Collapsed;
        BotonCerrarTodas.Visibility = _area.HayCerrables ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------- cambio de sociedad o ejercicio sin volver a entrar (plataforma/contenedor 2026-11-28) ----------

    private readonly SesionAcceso _sesionAcceso;
    private bool _cambiandoContexto;

    /// <summary>La ventana se cierra porque la sustituye la del ejercicio nuevo: al cerrarse no termina el programa.</summary>
    internal bool Sustituida { get; set; }

    private readonly ServicioOperadores _operadoresSesion;

    /// <summary>
    /// «Cambiar mi contraseña» al pulsar el operador de la cabecera (politica-contrasenas 2026-11-30, Q4): pide la actual si tiene una y la
    /// nueva según la política de contraseñas.
    /// </summary>
    private async void AlPulsarOperador(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            var politica = await _operadoresSesion.LeerPoliticaAsync();
            var tiene = (await _operadoresSesion.ObtenerAsync(_sesionAcceso.IdOperador))?.TieneContrasena ?? false;
            var nueva = VentanaContrasena.Pedir(this, _sesionAcceso.NombreOperador, UsoContrasena.Mia, politica, pedirActual: tiene,
                guardarAsync: async (actual, clave) =>
                {
                    var r = await _operadoresSesion.CambiarMiContrasenaAsync(_sesionAcceso.IdOperador, actual, clave, _sesionAcceso.Actor);
                    return r.EsCorrecto ? null : App.Explicar(r.Error!);
                });
            if (nueva is not null)
                Avisar(nueva.Length == 0 ? "Hecho: ya no tienes contraseña; entras con la contraseña vacía." : "Hecho: he cambiado tu contraseña. Vale desde ahora.");
        }
        catch (ProConta.Datos.Persistencia.ExcepcionDatos ex)
        {
            Avisar($"No he podido cambiar tu contraseña: {App.Explicar(ex.Error)}");
        }
    }

    private async void AlPulsarContexto(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_cambiandoContexto) return;
        _cambiandoContexto = true;
        try
        {
            await CambiarContextoAsync();
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido cambiar de ejercicio; sigues en el de antes.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Vuelve a pulsar la sociedad y el ejercicio en la cabecera."));
        }
        finally
        {
            _cambiandoContexto = false;
        }
    }

    /// <summary>
    /// Elige sociedad y ejercicio (o usa el destino dado), cierra las pestañas (preguntando si hay cambios), comprueba el acceso con la misma sesión
    /// y sustituye la ventana principal por la del contexto nuevo, que abre Inicio.
    /// </summary>
    private async Task CambiarContextoAsync((string IdSociedad, int IdSociedadEjercicio)? destino = null)
    {
        if (Application.Current is not App { Acceso: { } acceso } app) return;
        // Con destino («Volver a …» de la franja de ejercicio, usabilidad 2026-11-29) no se abre el diálogo.
        var eleccion = destino ?? await DialogoCambioEjercicio.ElegirAsync(this, acceso, _sesionAcceso, _ejercicioTrabajo);
        if (eleccion is not { } elegido) return;
        var (idSociedad, idSociedadEjercicio) = elegido;
        if (!await _area.CerrarTodasAsync(TextosCambios.CambiarEjercicio)) return;
        var nuevo = await acceso.CompletarAsync(_sesionAcceso, idSociedad, idSociedadEjercicio);
        if (!nuevo.EsCorrecto)
        {
            InformarError("No he podido cambiar de ejercicio", nuevo.Error!);
            return;
        }
        app.SustituirPrincipal(this, nuevo.Valor);
    }

    /// <summary>Aviso breve en la barra de estado (no bloquea); se borra solo al cabo de unos segundos.</summary>
    // ---------- trimestre contable activo (compras/pantallas 2026-11-06 12:10) ----------

    private readonly ServicioTrimestreActivo _trimestres;
    private readonly ProConta.Nucleo.Contexto.ContextoSociedadEjercicio _ejercicioTrabajo;
    private readonly Func<Task<bool>> _puedeCambiarTrimestre;
    private const string ClaveAvisoTrimestre = "compras.trimestre.avisarDesde";

    private async Task<int?> RefrescarTrimestreAsync()
    {
        try
        {
            var t = await _trimestres.ObtenerAsync(_ejercicioTrabajo.IdSociedadEjercicio);
            TextoTrimestre.Text = t is int n ? $"Trimestre activo: {ServicioTrimestreActivo.Nombre(n)}" : "Sin trimestre activo";
            return t;
        }
        catch (Exception ex)
        {
            TextoTrimestre.Text = "Trimestre activo: ¿?";
            TextoTrimestre.ToolTip = ErrorDeExcepcion.Texto(ex, "No he podido leer el trimestre activo.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.", "Vuelve a elegir el ejercicio en la cabecera para leerlo otra vez.");
            return null;
        }
    }

    private async void AlPulsarTrimestre(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            await GestionarTrimestreAsync(alEntrar: false);
        }
        catch (Exception ex)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido cambiar el trimestre activo; sigue el de antes.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.", "Vuelve a pulsar «Trimestre activo» en la cabecera."));
        }
    }

    /// <summary>
    /// Cerrar el trimestre activo y activar el siguiente, o reactivar el anterior con aviso si hoy + 10 días cae en el activo.
    /// Al entrar en facturas de compra fuera del trimestre activo, ofrece además recordarlo en 1, 3 o 7 días (por operador).
    /// </summary>
    private async Task GestionarTrimestreAsync(bool alEntrar)
    {
        var activo = await RefrescarTrimestreAsync();
        var hoy = _trimestres.Hoy;
        var ejercicio = _ejercicioTrabajo.Ejercicio;
        if (!await _puedeCambiarTrimestre())
        {
            if (!alEntrar) Avisar("No tienes permiso para cambiar el trimestre activo.");
            return;
        }
        var opciones = new List<(OpcionMensaje Opcion, Func<Task>? Accion)>();
        if (activo is not 4)
        {
            var siguiente = activo is int a ? a + 1 : ServicioTrimestreActivo.Trimestre(hoy);
            opciones.Add((new OpcionMensaje(activo is int x ? (alEntrar ? $"Activar {ServicioTrimestreActivo.Nombre(siguiente)}" : $"Cerrar {ServicioTrimestreActivo.Nombre(x)} y activar {ServicioTrimestreActivo.Nombre(siguiente)}") : $"Activar {ServicioTrimestreActivo.Nombre(siguiente)}",
                "Un trimestre cerrado ya no se modifica: los cambios de sus facturas irán con contra-asiento al trimestre activo", Principal: true),
                async () =>
                {
                    var r = await _trimestres.ActivarSiguienteAsync(_ejercicioTrabajo.IdSociedadEjercicio);
                    Avisar(r.EsCorrecto ? $"Trimestre activo: {ServicioTrimestreActivo.Nombre(r.Valor)}." : r.Error!.Mensaje + " " + r.Error.Causa);
                }));
        }
        if (!alEntrar && ServicioTrimestreActivo.PuedeReactivar(activo, ejercicio, hoy))
            opciones.Add((new OpcionMensaje($"Reactivar {ServicioTrimestreActivo.Nombre(activo!.Value - 1)}", "Vuelve a abrir el trimestre anterior", Peligro: true),
                async () =>
                {
                    var seguro = ServicioMensajes.Preguntar(this, "Reactivar el trimestre anterior",
                        $"Vas a reactivar {ServicioTrimestreActivo.Nombre(activo.Value - 1)}. Si ya presentaste sus modelos de IVA, lo que cambies no coincidirá con lo presentado.", null,
                        new OpcionMensaje("Reactivar", "Vuelve a abrir el trimestre anterior", Peligro: true), new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
                    if (seguro != 0) return;
                    var r = await _trimestres.ReactivarAnteriorAsync(_ejercicioTrabajo.IdSociedadEjercicio, ejercicio);
                    Avisar(r.EsCorrecto ? $"Trimestre activo: {ServicioTrimestreActivo.Nombre(r.Valor)}." : r.Error!.Mensaje);
                }));
        if (alEntrar)
            foreach (var dias in new[] { 1, 3, 7 })
                opciones.Add((new OpcionMensaje($"En {dias} {(dias == 1 ? "día" : "días")}", $"Me lo recuerdas dentro de {dias} {(dias == 1 ? "día" : "días")}"),
                    () => { PreferenciasOperador.Actual.Guardar(ClaveAvisoTrimestre, hoy.AddDays(dias)); return Task.CompletedTask; }));
        opciones.Add((new OpcionMensaje(alEntrar ? "Ahora no" : "Cancelar", alEntrar ? "Vuelve a avisar la próxima vez" : "No cambia nada", Cancelar: true), null));
        if (opciones.Count == 1)
        {
            Avisar("El cuarto trimestre no se cierra aquí: se cierra con el cierre del ejercicio.");
            return;
        }
        var texto = alEntrar
            ? $"Hoy es {hoy:dd/MM/yyyy} ({ServicioTrimestreActivo.Nombre(ServicioTrimestreActivo.Trimestre(hoy))}) y el trimestre contable activo es {ServicioTrimestreActivo.Nombre(activo ?? 0)}. Las facturas de {ServicioTrimestreActivo.Nombre(activo ?? 0)} se seguirán contabilizando en ese trimestre, lo cual afecta a su cierre de IVA. Si ya has cerrado ese trimestre (presentado la declaración del IVA), activa el trimestre siguiente para evitar descuadres con el IVA presentado. También puedo recordártelo en 1, 3 o 7 días."
            : activo is int t ? $"El trimestre contable activo es {ServicioTrimestreActivo.Nombre(t)}." : "El ejercicio no tiene trimestre activo.";
        var eleccion = ServicioMensajes.Preguntar(this, alEntrar ? "Hoy no cae en el trimestre activo" : "Trimestre activo", texto, null, [.. opciones.Select(o => o.Opcion)]);
        if (eleccion >= 0 && eleccion < opciones.Count && opciones[eleccion].Accion is { } accion) await accion();
        // El foco vuelve a la pantalla activa: si no, sus atajos (p. ej. Ctrl+L) no responden hasta hacer clic en ella.
        if (_area.Activa?.Vista is UIElement vista) vista.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        await RefrescarTrimestreAsync();
    }

    /// <summary>Al entrar en facturas de compra: avisa si hoy no cae en el trimestre activo, salvo que el operador lo pospusiera.</summary>
    private async Task ComprobarTrimestreAlEntrarAsync()
    {
        try
        {
            var activo = await _trimestres.ObtenerAsync(_ejercicioTrabajo.IdSociedadEjercicio);
            var hoy = _trimestres.Hoy;
            if (!ServicioTrimestreActivo.FueraDelActivo(activo, _ejercicioTrabajo.Ejercicio, hoy)) return;
            if (PreferenciasOperador.Actual.Leer<DateTime?>(ClaveAvisoTrimestre) is DateTime desde && hoy < desde) return;
            await GestionarTrimestreAsync(alEntrar: true);
        }
        catch (Exception ex)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido comprobar el trimestre activo.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.", "Pulsa «Trimestre activo» en la cabecera para revisarlo."));
        }
    }

    /// <summary>Con el desvío de pruebas activo, la barra de estado lo dice siempre (correo/envio 2026-11-10 19:40).</summary>
    private async Task AvisarDesvioCorreoAsync(ServicioCorreo correo)
    {
        try
        {
            if (await correo.DesvioAsync() is not { } desvio) return;
            TextoDatos.Text += $" · correo desviado a {desvio}";
            TextoDatos.ToolTip = $"{TextoDatos.ToolTip}{Environment.NewLine}Correo de pruebas: todo lo que se envía sale solo a {desvio} (Parámetros y tablas › Configuración general).";
        }
        catch (Exception) { /* sin la columna o sin configuración: no hay desvío que avisar */ }
    }

    private readonly ProConta.Contabilidad.Balances.GeneradorBalances _balances;
    private readonly ProConta.Inicio.Gestoria.ComposicionInformeGestoria _gestoria;
    private bool _generandoGestoria;
    private readonly ProConta.Informes.MayorWeb.ServicioMayorWeb _mayorWeb;
    private bool _publicandoMayorWeb;

    /// <summary>
    /// Informes › «Publicar Mayor (web)» (informes/mayor-interactivo): genera la página cifrada del ejercicio de trabajo y el anterior, la sube a
    /// GitHub Pages, copia el enlace completo (con la clave tras «#») y lo abre en el navegador. Sin conexión configurada, ofrece abrirla.
    /// </summary>
    private async Task PublicarMayorWebAsync()
    {
        if (_publicandoMayorWeb) { Avisar("Ya estoy publicando el mayor: espera a que se abra en el navegador."); return; }
        _publicandoMayorWeb = true;
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            var progreso = new Progress<string>(Avisar);
            Avisar("Publicando el mayor para la gestoría…");
            var r = await _mayorWeb.PublicarAsync(_ejercicioTrabajo, _razonSocial, _sesionAcceso.Actor, progreso);
            if (!r.EsCorrecto)
            {
                var sinConexion = r.Error!.Codigo is "GitHubPages.SinConexion" or "GitHubPages.SinToken" or "GitHubPages.TokenNoValido" or "GitHubPages.RepositorioNoEncontrado" or "GitHubPages.SinPermiso";
                var eleccion = ServicioMensajes.MostrarErrores(this, "No he podido publicar el mayor", r.Errores, null,
                    sinConexion
                        ? new OpcionMensaje("Abrir la conexión", "Abre Parámetros y tablas › Integraciones › «GitHub Pages · Conexión» para revisarla", Principal: true)
                        : new OpcionMensaje("Reintentar", "Vuelve a generar y publicar el mayor", Principal: true),
                    new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Cancelar: true));
                if (eleccion == 0)
                {
                    if (sinConexion) AbrirParametros("conexiongithubpages");
                    else { _publicandoMayorWeb = false; Cursor = anterior; await PublicarMayorWebAsync(); return; }
                }
                Avisar("No se ha publicado el mayor.");
                return;
            }
            var p = r.Valor;
            try { Clipboard.SetText(p.Enlace); } catch (System.Runtime.InteropServices.ExternalException) { }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p.Enlace) { UseShellExecute = true });
            Avisar(p.Publicada
                ? $"Mayor publicado ({p.Texto}) y abierto en el navegador. El enlace para la gestoría está copiado."
                : $"Mayor subido ({p.Texto}), pero aún se estaba publicando: si el navegador enseña la versión anterior, recarga la página en un par de minutos. El enlace está copiado.");
        }
        catch (Exception ex)
        {
            var error = ErrorDeExcepcion.Explicar(ex, "MayorWeb.Publicar", "No he podido publicar el mayor para la gestoría.",
                "La base de datos no ha respondido mientras leía la contabilidad, o ha fallado algo inesperado al generar la página.",
                "Pulsa «Reintentar»; si se repite, pulsa «Copiar» y envíaselo a quien te da soporte.", null);
            var eleccion = ServicioMensajes.MostrarErrores(this, "No he podido publicar el mayor", [error], null,
                new OpcionMensaje("Reintentar", "Vuelve a generar y publicar el mayor", Principal: true),
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Cancelar: true));
            if (eleccion == 0) { _publicandoMayorWeb = false; Cursor = anterior; await PublicarMayorWebAsync(); return; }
        }
        finally
        {
            _publicandoMayorWeb = false;
            Cursor = anterior;
        }
    }
    private readonly string _razonSocial;
    private bool _generandoBalance;
    private readonly ProConta.Contabilidad.Balances.GeneradorSumasYSaldos _sumasYSaldos;
    private bool _generandoSumasYSaldos;
    private readonly ProConta.Contabilidad.Mayor.GeneradorMayorCompleto _mayorCompleto;
    private bool _generandoMayorExcel;
    private readonly ProConta.Contabilidad.Iva.GeneradorLibrosIva _librosIva;
    private bool _generandoLibrosIva;

    /// <summary>
    /// Genera el balance del ejercicio de trabajo, lo guarda en Documentos\ProContaVF\Informes y lo abre con Excel. En la barra de
    /// estado dice los totales (activo y patrimonio neto y pasivo, o el resultado) y si hay cuentas sin clasificar.
    /// </summary>
    /// <summary>Id del documento de un lote: la clave de ejecución hasta el primer punto (la importación de nóminas, la factura…).</summary>
    private static int? IdDeLote(IdentidadLote lote) =>
        int.TryParse((lote.ClaveEjecucion ?? "").Split('.')[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

    /// <summary>
    /// «Ir al proceso» de un asiento de procesos (contabilidad/pantalla-de-asientos 2026-12-04 10:57): la pantalla del proceso que lo grabó,
    /// por su motor y su código; null si no tiene pantalla.
    /// </summary>
    private Action? ProcesoDelLote(IdentidadLote lote) => (lote.MotorPropietario.Trim(), lote.CodigoProceso?.Trim()) switch
    {
        ("contabilidad/procesos/liquidacion-iva", "REGULARIZACION_PRORRATA") => () => _prorrata.Abrir(),
        ("contabilidad/procesos/liquidacion-iva", "REGULARIZACION_BIENES_INVERSION" or "VENTA_BIEN_INVERSION") => () => _bienesInversion.Abrir(),
        ("contabilidad/procesos/liquidacion-iva", _) => () => _liquidacionIva.Abrir(),
        ("contabilidad/procesos/amortizacion-de-activos", _) => () => _amortizacion.Abrir(),
        ("contabilidad/procesos/cierre-ejercicio", _) => () => _cierreEjercicio.Abrir(),
        ("contabilidad/procesos/facturas-pendientes-recibir", _) => () => _facturasPendientes.Abrir(),
        ("contabilidad/procesos/centimos-residuales", _) => () => _centimos.Abrir(),
        ("contabilidad/procesos/aplicacion-resultado", "DIVIDENDOS") => () => _dividendos.Abrir(),
        ("contabilidad/procesos/aplicacion-resultado", _) => () => _aplicacionResultado.Abrir(),
        ("contabilidad/procesos/impuesto-sociedades", _) => () => _impuestoSociedades.Abrir(),
        ("activos/baja", _) => () => _activos.AbrirListado(),
        _ => null,
    };

    /// <summary>
    /// «Ver la factura» de un asiento de venta (contabilidad/asientos 2026-11-30): abre su PDF archivado o, si aún no lo está, lo crea y lo
    /// archiva como el botón «PDF» de Facturas. Si no se puede, dice por qué y ofrece abrir la factura en su pantalla.
    /// </summary>
    private async Task VerPdfFacturaVentaAsync(ServicioPdfFacturas pdf, int idFactura, Actor actor)
    {
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        Resultado<PdfFactura> r;
        try { r = await pdf.ObtenerAsync(idFactura, actor); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            r = Resultado<PdfFactura>.Fallo(ErrorDeExcepcion.Explicar(ex, "Facturas.Pdf", "No he podido preparar el PDF de la factura.",
                "Ha fallado al crearlo o al guardarlo en la carpeta de documentos (puede estar abierto en otro programa o no estar disponible).",
                "Vuelve a intentarlo en un momento, o abre la factura en Ventas › Facturas y pulsa «PDF»."));
        }
        finally { Cursor = anterior; }
        if (r.EsCorrecto) { AbrirPdf(r.Valor.Ruta, () => _facturacion.AbrirFactura(idFactura)); return; }
        if (ServicioMensajes.MostrarErrores(this, "No he podido abrir el PDF de la factura", r.Errores, null,
                new OpcionMensaje("Abrir la factura", "Abre la factura en Ventas › Facturas", Principal: true), new OpcionMensaje("Cerrar", "No hace nada más", Cancelar: true)) == 0)
            _facturacion.AbrirFactura(idFactura);
    }

    /// <summary>
    /// «Ver la factura» de un asiento de compra (contabilidad/asientos 2026-11-30): abre el PDF registrado de la factura. Si no tiene o ya
    /// no está en su carpeta, dice por qué y ofrece abrir la factura en Facturas recibidas.
    /// </summary>
    private async Task VerPdfFacturaCompraAsync(ServicioFacturasCompra facturas, int idRegistro)
    {
        FacturaCompra? f;
        try { f = await facturas.CargarAsync(idRegistro); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, $"No he podido leer la factura de compra {idRegistro}.", "La base de datos no ha respondido: puede estar ocupada o la carpeta de datos no está disponible en este momento.",
                "Vuelve a intentarlo en un momento. Si se repite, comprueba que la carpeta de datos está accesible y avisa a quien te da soporte."));
            return;
        }
        void Abrir() => _compras.AbrirFactura(idRegistro);
        if (f is null)
        {
            Avisar($"La factura de compra {idRegistro} ya no existe: puede que se haya borrado. Actualiza la vista con F5.");
            return;
        }
        var nombre = string.IsNullOrWhiteSpace(f.NumeroFactura) ? $"registro {idRegistro}" : f.NumeroFactura.Trim();
        if (string.IsNullOrWhiteSpace(f.RutaPdf))
        {
            OfrecerAbrirFactura("La factura no tiene PDF", $"La factura de compra {nombre} no tiene ningún PDF registrado (pasa con algunas migradas del ERP).",
                "Abre la factura en Compras › Facturas de compra, donde puedes ver sus datos", Abrir);
            return;
        }
        if (!System.IO.File.Exists(f.RutaPdf))
        {
            OfrecerAbrirFactura("No encuentro el PDF de la factura", $"El PDF de la factura de compra {nombre} ya no está donde se registró: {f.RutaPdf}. Puede que se haya movido o borrado la carpeta" +
                (EsteEquipoSinRaices ? ", o que este equipo vea la carpeta de documentos o la del NAS en otro sitio: indícalo en Configuración › «Carpetas en este equipo»." : "."),
                "Abre la factura en Compras › Facturas de compra, donde puedes ver su ruta y sus datos", Abrir);
            return;
        }
        AbrirPdf(f.RutaPdf, Abrir);
    }

    /// <summary>Este equipo no ha situado ninguna de las dos raíces de documentos (plataforma/configuracion/raices-documentos).</summary>
    private static bool EsteEquipoSinRaices =>
        string.IsNullOrWhiteSpace(ProConta.Nucleo.Ficheros.RaicesFicheros.Actuales.DocumentosLocal) && string.IsNullOrWhiteSpace(ProConta.Nucleo.Ficheros.RaicesFicheros.Actuales.NasLocal);

    private void AbrirPdf(string ruta, Action abrirFactura)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            OfrecerAbrirFactura("No he podido abrir el PDF", $"El PDF está en {ruta}, pero Windows no lo ha podido abrir: no hay un visor de PDF asociado. Instala uno (o elige el navegador para abrir los PDF) y vuelve a intentarlo.",
                "Abre la factura en su pantalla", abrirFactura);
        }
    }

    /// <summary>Explica por qué no se ve el PDF y ofrece abrir la factura en su pantalla (sin callejón sin salida).</summary>
    private void OfrecerAbrirFactura(string titulo, string mensaje, string ayuda, Action abrirFactura)
    {
        var eleccion = ServicioMensajes.Preguntar(this, titulo, mensaje, null,
            new OpcionMensaje("Abrir la factura", ayuda, Principal: true), new OpcionMensaje("Cerrar", "No hace nada más", Cancelar: true));
        if (eleccion == 0) abrirFactura();
    }

    private async Task GenerarBalanceAsync(ProConta.Contabilidad.Balances.TipoBalance tipo)
    {
        if (_generandoBalance) { Avisar("Ya estoy generando un balance: espera a que se abra en Excel."); return; }
        _generandoBalance = true;
        var nombre = tipo == ProConta.Contabilidad.Balances.TipoBalance.Situacion ? "balance de situación" : "balance de pérdidas y ganancias";
        Avisar($"Generando el {nombre} del ejercicio {_ejercicioTrabajo.Ejercicio}…");
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            var balance = await Task.Run(() => _balances.GenerarAsync(tipo, _ejercicioTrabajo, _razonSocial));
            var carpeta = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ProContaVF", "Informes");
            System.IO.Directory.CreateDirectory(carpeta);
            var ruta = System.IO.Path.Combine(carpeta, ExportadorBalanceExcel.NombreFichero(tipo, _ejercicioTrabajo.Ejercicio, DateTime.Now));
            await Task.Run(() => ExportadorBalanceExcel.Exportar(balance, ruta));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            var totales = tipo == ProConta.Contabilidad.Balances.TipoBalance.Situacion
                ? string.Join(" · ", balance.TotalesPorBloque.Select(t => $"{t.Bloque.ToLower(es)} {t.Importe.ToString("N2", es)} €"))
                : $"resultado {balance.Total.ToString("N2", es)} €";
            var sin = balance.SinClasificar.Count == 0 ? "" :
                $" · {balance.SinClasificar.Count} cuentas sin clasificar ({string.Join(", ", balance.SinClasificar.Take(5).Select(c => c.Cuenta))}{(balance.SinClasificar.Count > 5 ? "…" : "")}): mira la hoja SinClasificar";
            Avisar($"{char.ToUpper(nombre[0], es)}{nombre[1..]} {_ejercicioTrabajo.Ejercicio} abierto en Excel: {totales}{sin}.");
        }
        catch (Exception ex)
        {
            var error = ErrorDeExcepcion.Explicar(ex, "Balances.Generar", $"No he podido generar el {nombre} del ejercicio {_ejercicioTrabajo.Ejercicio}.",
                ex switch
                {
                    System.IO.IOException => "Hay abierto en Excel un balance con el mismo nombre o la carpeta Documentos › ProContaVF › Informes no está disponible.",
                    UnauthorizedAccessException => "No tienes permiso para escribir en la carpeta Documentos › ProContaVF › Informes.",
                    InvalidOperationException => "Falta en la base de datos algo que el balance necesita (el detalle técnico dice qué).",
                    _ => "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                },
                ex is System.IO.IOException or UnauthorizedAccessException
                    ? "Cierra el balance que tengas abierto en Excel y vuelve a generarlo."
                    : "Vuelve a generarlo; si se repite, pulsa «Copiar» y envíaselo a quien te da soporte.");
            ServicioMensajes.MostrarErrores(this, $"No he podido generar el {nombre}", [error], null,
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Principal: true, Cancelar: true));
        }
        finally
        {
            Cursor = anterior;
            _generandoBalance = false;
        }
    }

    /// <summary>
    /// Informe para la gestoría (informes/informe-gestoria): pide el trimestre (por defecto, el último terminado del ejercicio de
    /// trabajo), compone el informe, lo guarda en Documentos\ProContaVF\Informes y lo abre con Excel. En la barra de estado dice el
    /// resultado del 303, la prorrata y cuántos controles hay que revisar.
    /// </summary>
    private readonly Func<Task<bool>> _puedeVerModelos;
    private readonly Func<Task<bool>> _puedeCertificados;

    /// <summary>Abre Contabilidad › Modelos tributarios (permiso MODELOS.VER), con un periodo marcado si se da (enlaces de otras pantallas e Inicio).</summary>
    /// <summary>Abre el registro de un vínculo de un documento (documentos 2026-11-18); false si no tiene pantalla que abrir.</summary>
    private bool AbrirDestinoDocumento(ProConta.Documentos.Vinculo v)
    {
        switch (v.TipoEntidad)
        {
            case ProConta.Documentos.TiposEntidad.Tercero when v.IdEntidad is int id: _terceros.AbrirFicha(id, ProConta.Terceros.UI.Logica.PestanaFicha.Documentos); return true;
            case ProConta.Documentos.TiposEntidad.Activo when v.IdEntidad is int id: _activos.AbrirFicha(id, ProConta.Activos.UI.ApartadoFicha.Documentos); return true;
            case ProConta.Documentos.TiposEntidad.FacturaVenta when v.IdEntidad is int id: _facturacion.AbrirFactura(id); return true;
            case ProConta.Documentos.TiposEntidad.Contrato when v.IdEntidad is int id: _facturacion.AbrirContrato(id); return true;
            case ProConta.Documentos.TiposEntidad.FacturaCompra when v.IdEntidad is int id: _compras.AbrirFactura(id); return true;
            case ProConta.Documentos.TiposEntidad.Asiento when v.IdEntidad is int id: _ = _mayor.VerAsientoAsync(id); return true;
            case ProConta.Documentos.TiposEntidad.Modelo when v.Clave?.Split('|') is [var modelo, var anio, var periodo]:
                if (anio != _ejercicioTrabajo.Ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    Avisar($"El {v.Etiqueta} es de otro ejercicio: en Modelos tributarios se ve el de trabajo ({_ejercicioTrabajo.Ejercicio}).");
                _ = AbrirModelosAsync(modelo, periodo);
                return true;
            case ProConta.Documentos.TiposEntidad.Ejercicio:
                AbrirParametros("ejercicios");
                return true;
            case ProConta.Documentos.TiposEntidad.RepartoDividendos when v.IdEntidad is int id:
                _dividendos.Abrir(id);
                return true;
            case ProConta.Documentos.TiposEntidad.Empresa:
                AbrirParametros("sociedades");
                return true;
            default: return false;
        }
    }

    /// <summary>Documentos de un periodo de un modelo: el panel del gestor documental en una ventana (desde el menú de Modelos tributarios).</summary>
    private void AbrirDocumentosModelo(string modelo, int ejercicio, string periodo) => AbrirDocumentosDe(ProConta.Documentos.Vinculo.Modelo(modelo, ejercicio, periodo));

    /// <summary>Los documentos vinculados a un registro (un periodo de un modelo, un reparto de dividendos…): el panel del gestor documental en una ventana.</summary>
    private void AbrirDocumentosDe(ProConta.Documentos.Vinculo destino)
    {
        var d = new DialogoProConta { Title = destino.TipoEntidad == ProConta.Documentos.TiposEntidad.Modelo ? $"Documentos del {destino.Etiqueta}" : $"Documentos: {destino.Texto}", Owner = this, Width = 900, Height = 560, Redimensionable = true };
        d.Content = _documentos.CrearPanel(destino);
        var cerrar = new System.Windows.Controls.Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra esta ventana" };
        cerrar.Click += (_, _) => d.Close();
        d.Botones = cerrar;
        d.ShowDialog();
    }

    /// <summary>
    /// PDF arrastrados a los documentos de un periodo de un modelo (contabilidad/modelos-tributarios/presentacion 2026-11-25): si alguno es el
    /// justificante de la AEAT de ese periodo, registra la presentación con sus importes y casillas y dice si coincide con lo calculado. Los
    /// PDF que no son justificantes se quedan como documentos sin más.
    /// </summary>
    private async Task RegistrarJustificantesAsync(ProConta.Nucleo.Contexto.ContextoSociedadEjercicio trabajo, string operador, ProConta.Documentos.Vinculo destino,
        IReadOnlyList<ProConta.Documentos.DocumentoListado> docs)
    {
        if (destino.TipoEntidad != ProConta.Documentos.TiposEntidad.Modelo || destino.Clave?.Split('|') is not [var modelo, var anio, var periodo]) return;
        if (!ProConta.Contabilidad.Modelos.ComparacionJustificante.Lee(modelo) || _modelos is null) return;
        if (!int.TryParse(anio, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ejercicio)) return;
        var ctx = ejercicio == trabajo.Ejercicio ? trabajo : trabajo with { Ejercicio = ejercicio };
        foreach (var d in docs)
        {
            if (d.Vigente?.RutaCompleta is not { } ruta || !ruta.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) continue;
            byte[] pdf;
            try { pdf = await System.IO.File.ReadAllBytesAsync(ruta); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { continue; }
            if (ProConta.Contabilidad.Presentacion.LectorJustificanteAeat.Leer(pdf) is null) continue;
            var r = await _modelos.Servicio.RegistrarJustificanteAsync(ctx, modelo, periodo, pdf, operador, d.IdDocumento, ruta, comparar: ctx.Ejercicio == trabajo.Ejercicio);
            if (!r.EsCorrecto)
            {
                ServicioMensajes.Preguntar(this, "Justificante de otro periodo", string.Join(Environment.NewLine, r.Errores.Select(e => e.TextoOperador())) +
                    $"{Environment.NewLine}{Environment.NewLine}El PDF queda vinculado a {destino.Etiqueta} como documento, pero no se ha registrado ninguna presentación.", null,
                    new OpcionMensaje("Aceptar", "Cierra el mensaje", Principal: true));
                continue;
            }
            // En otro ejercicio no se compara aquí (el cálculo es del de trabajo): se ve al abrir los modelos en ese ejercicio.
            var texto = r.Valor.Texto;
            if (r.Valor.Diferencias is { Count: > 0 })
                ServicioMensajes.Preguntar(this, $"El {modelo} presentado no coincide con lo calculado", texto +
                    $"{Environment.NewLine}{Environment.NewLine}El periodo queda «Desactualizado». Revisa la contabilidad del periodo; si lo presentado estaba mal, presenta una complementaria.",
                    [.. r.Valor.Diferencias.Select(x => x.Texto)], new OpcionMensaje("Aceptar", "Cierra el mensaje", Principal: true));
            else Avisar(texto);
            _modelos.Refrescar(modelo, periodo);
        }
    }

    private ProConta.Facturacion.Ventas.ServicioImpuestoTuristico? _impuestoTuristico;
    private ProConta.Facturacion.Ventas.ServicioWebHuespedes? _webHuespedes;

    /// <summary>
    /// Abre Ventas › Impuesto turístico (permiso MODELOS.IMPUESTO_TURISTICO); <paramref name="periodo"/> es el primer mes del semestre
    /// («yyyy-MM») o null para el que toca.
    /// </summary>
    private async Task AbrirImpuestoTuristicoAsync(string? periodo)
    {
        if (_impuestoTuristico is null) return;
        if (!await _impuestoTuristico.PuedeAsync())
        {
            Avisar("No tienes permiso para el impuesto turístico (MODELOS.IMPUESTO_TURISTICO): pídeselo a quien administra la seguridad.");
            return;
        }
        ProConta.Facturacion.Ventas.SemestreTuristico? semestre = DateTime.TryParseExact(periodo, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var inicio) ? ProConta.Facturacion.Ventas.SemestreTuristico.De(inicio) : null;
        _facturacion.AbrirImpuestoTuristico(semestre);
    }

    /// <summary>Abre Contabilidad › Certificados (permiso MODELOS.CERTIFICADOS).</summary>
    private async Task AbrirCertificadosAsync()
    {
        if (!await _puedeCertificados())
        {
            Avisar("No tienes permiso para los certificados para terceros (MODELOS.CERTIFICADOS): pídeselo a quien administra la seguridad.");
            return;
        }
        _certificados.Abrir();
    }

    /// <summary>El correo de un tercero con sus certificados, como mensaje del lote: origen «CERTIFICADO» de cada documento y sus PDF adjuntos.</summary>
    private static MensajeNuevo MensajeCertificados(int idSociedadEjercicio, ProConta.Contabilidad.Certificados.CorreoCertificados c) => new()
    {
        IdSociedadEjercicio = idSociedadEjercicio, TipoCorreo = TiposCorreo.Otro,
        TipoOrigen = ProConta.Contabilidad.Certificados.ServicioCertificados.OrigenCorreo, IdOrigen = c.Origenes[0].IdCertificadoTercero, ReferenciaOrigen = c.Origenes[0].Referencia,
        OrigenesAdicionales = [.. c.Origenes.Skip(1).Select(o => new OrigenMensaje(ProConta.Contabilidad.Certificados.ServicioCertificados.OrigenCorreo, o.IdCertificadoTercero, o.Referencia))],
        Destinatarios = [.. c.Para.Select(p => new Destinatario(TipoDestinatario.Para, p, c.Nombre))],
        Asunto = c.Asunto, CuerpoTexto = c.Texto, CuerpoHtml = ServicioPlantillasCorreo.HtmlDeTexto(c.Texto),
        Adjuntos = [.. c.Adjuntos.Select(a => new AdjuntoNuevo(a.Nombre, a.Pdf, "application/pdf"))],
    };

    /// <summary>Abre Contabilidad › Cierre mensual si el operador tiene su permiso (PROCESOS.CIERRE_MENSUAL; sin grupos, cualquiera).</summary>
    private async Task AbrirCierreMensualAsync(Func<Task<bool>> puede, int? mes = null)
    {
        if (!await puede())
        {
            Avisar("No tienes permiso para el cierre mensual (PROCESOS.CIERRE_MENSUAL). Pídeselo a un administrador en Configuración › Grupos y permisos.");
            return;
        }
        _cierreMensual.Abrir(mes);
    }

    private async Task AbrirModelosAsync(string? modelo, string? periodo)
    {
        if (!await _puedeVerModelos())
        {
            Avisar("No tienes permiso para ver los modelos tributarios (MODELOS.VER): pídeselo a quien administra la seguridad.");
            return;
        }
        _modelos.Abrir(modelo, periodo);
    }

    /// <summary>
    /// Informes › Sumas y saldos… (contabilidad/balances/sumas-y-saldos): pide fechas, niveles y formato, calcula el balance del ejercicio de trabajo,
    /// lo guarda por el gestor documental (tipo INFORME_CONTABLE, en «&lt;año&gt;\Informes», vinculado al ejercicio) y abre la copia guardada.
    /// En la barra de estado dice las sumas y los saldos totales.
    /// </summary>
    private async Task GenerarSumasYSaldosAsync(ProConta.Contabilidad.Balances.ParametrosSumasYSaldos? repetir = null,
        ProConta.Contabilidad.UI.Balances.FormatoSumasYSaldos formatoRepetir = default)
    {
        if (_generandoSumasYSaldos) { Avisar("Ya estoy generando el balance de sumas y saldos: espera a que se abra."); return; }
        var ejercicio = _ejercicioTrabajo.Ejercicio;
        var (parametros, formato) = repetir is not null ? (repetir, formatoRepetir)
            : ProConta.Contabilidad.UI.Balances.DialogoSumasYSaldos.Pedir(this, ejercicio, _razonSocial, DateTime.Today) is { } elegido ? elegido : default;
        if (parametros is null) return;
        var pdf = formato == ProConta.Contabilidad.UI.Balances.FormatoSumasYSaldos.Pdf;
        _generandoSumasYSaldos = true;
        Avisar($"Generando el balance de sumas y saldos de {ejercicio} en {(pdf ? "PDF" : "Excel")}…");
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        string? ruta = null;
        try
        {
            var r = await Task.Run(() => _sumasYSaldos.GenerarAsync(_ejercicioTrabajo, _razonSocial, parametros));
            var nombre = ProConta.Contabilidad.Balances.CalculadoraSumasYSaldos.NombreFichero(r, pdf ? ".pdf" : ".xlsx");
            var temporales = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "Informes");
            System.IO.Directory.CreateDirectory(temporales);
            byte[] contenido;
            if (pdf)
            {
                var html = InformeSumasYSaldos.Html(r);
                contenido = await Task.Run(() => ConversorHtmlPdf.Compartido.Convertir(html, InformeSumasYSaldos.Pagina));
            }
            else
            {
                var temporal = System.IO.Path.Combine(temporales, nombre);
                await Task.Run(() => InformeSumasYSaldos.Excel(r, temporal));
                contenido = await System.IO.File.ReadAllBytesAsync(temporal);
                try { System.IO.File.Delete(temporal); } catch (System.IO.IOException) { }
            }
            // Por el gestor documental (documentos 2026-11-18): «<año>\Informes» de la carpeta de documentos, vinculado al ejercicio.
            var guardado = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                _ejercicioTrabajo.IdSociedad, "INFORME_CONTABLE",
                $"Sumas y saldos {ejercicio} del {parametros.Desde:dd/MM} al {parametros.Hasta:dd/MM}",
                System.IO.Path.Combine(ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture), "Informes"), nombre, r.Generado.Date, ejercicio, "INFORME_CONTABLE",
                [new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, _ejercicioTrabajo.IdSociedadEjercicio, null, $"Ejercicio {ejercicio}")]),
                contenido);
            if (guardado.EsCorrecto) ruta = guardado.Valor.RutaCompleta;
            else
            {
                ruta = System.IO.Path.Combine(temporales, nombre);
                await System.IO.File.WriteAllBytesAsync(ruta, contenido);
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            if (!guardado.EsCorrecto)
                Avisar($"El balance no se ha guardado en la carpeta de documentos ({guardado.Error!.Mensaje}); lo abro desde {ruta}.");
            else if (r.Filas.Count == 0)
                Avisar($"Sumas y saldos {ejercicio}: no hay apuntes contabilizados del {parametros.Desde:dd/MM/yyyy} al {parametros.Hasta:dd/MM/yyyy}.");
            else
                Avisar($"Sumas y saldos {ejercicio} abierto ({r.NumeroSubcuentas} subcuentas con movimiento): sumas {r.TotalDebe.ToString("N2", es)} € al Debe y " +
                       $"{r.TotalHaber.ToString("N2", es)} € al Haber · saldos {r.TotalSaldoDeudor.ToString("N2", es)} € deudores y {r.TotalSaldoAcreedor.ToString("N2", es)} € acreedores" +
                       (r.TotalDebe == r.TotalHaber ? "." : ": el Debe y el Haber no cuadran, revisa los asientos en Contabilidad › Diario."));
        }
        catch (Exception ex)
        {
            var detalles = new List<string>();
            if (ex is System.IO.IOException && ruta is not null) detalles.Add($"Fichero: {ruta}");
            if (ex is not InvalidOperationException and not System.IO.IOException) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            var eleccion = ServicioMensajes.Preguntar(this, "No he podido generar el balance de sumas y saldos", ex.Message, detalles,
                new OpcionMensaje("Reintentar", "Vuelve a generarlo con las mismas fechas, niveles y formato", Principal: true),
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Cancelar: true));
            if (eleccion == 0) { _generandoSumasYSaldos = false; Cursor = anterior; await GenerarSumasYSaldosAsync(parametros, formato); return; }
        }
        finally
        {
            Cursor = anterior;
            _generandoSumasYSaldos = false;
        }
    }

    /// <summary>
    /// Informes › Mayor en Excel… (informes/informe-gestoria/mayor-en-excel): pide las fechas, calcula el mayor de todas las subcuentas del ejercicio de
    /// trabajo, genera el libro, lo guarda por el gestor documental (tipo INFORME_GESTORIA, en «&lt;año&gt;\Gestoria», vinculado al ejercicio) y abre la
    /// copia guardada. En la barra de estado dice cuántas subcuentas y apuntes lleva y si cuadra.
    /// </summary>
    private async Task GenerarMayorExcelAsync(ProConta.Contabilidad.Mayor.ParametrosMayorCompleto? repetir = null)
    {
        if (_generandoMayorExcel) { Avisar("Ya estoy generando el mayor en Excel: espera a que se abra."); return; }
        var ejercicio = _ejercicioTrabajo.Ejercicio;
        var parametros = repetir ?? ProConta.Contabilidad.UI.Mayor.DialogoMayorExcel.Pedir(this, ejercicio, _razonSocial, DateTime.Today);
        if (parametros is null) return;
        _generandoMayorExcel = true;
        Avisar($"Generando el mayor de {ejercicio} en Excel del {parametros.Desde:dd/MM/yyyy} al {parametros.Hasta:dd/MM/yyyy}…");
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        string? ruta = null;
        try
        {
            var r = await Task.Run(() => _mayorCompleto.GenerarAsync(_ejercicioTrabajo, _razonSocial, parametros));
            var nombre = ProConta.Contabilidad.Mayor.CalculadoraMayorCompleto.NombreFichero(r);
            var temporales = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "Informes");
            System.IO.Directory.CreateDirectory(temporales);
            var temporal = System.IO.Path.Combine(temporales, nombre);
            ruta = temporal;
            await Task.Run(() => ProConta.Informes.Excel.ExportadorMayorExcel.Exportar(r, temporal));
            var contenido = await System.IO.File.ReadAllBytesAsync(temporal);
            // Por el gestor documental (documentos 2026-11-18): «<año>\Gestoria», junto al informe trimestral, vinculado al ejercicio.
            var guardado = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                _ejercicioTrabajo.IdSociedad, "INFORME_GESTORIA",
                $"Mayor {ejercicio} del {parametros.Desde:dd/MM} al {parametros.Hasta:dd/MM}",
                System.IO.Path.Combine(ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture), "Gestoria"), nombre, r.Generado.Date, ejercicio, "INFORME_GESTORIA",
                [new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, _ejercicioTrabajo.IdSociedadEjercicio, null, $"Ejercicio {ejercicio}")]),
                contenido);
            if (guardado.EsCorrecto)
            {
                try { System.IO.File.Delete(temporal); } catch (System.IO.IOException) { }
                ruta = guardado.Valor.RutaCompleta;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            if (!guardado.EsCorrecto)
                Avisar($"El mayor no se ha guardado en la carpeta de documentos ({guardado.Error!.Mensaje}); lo abro desde {ruta}.");
            else if (r.Subcuentas.Count == 0)
                Avisar($"Mayor {ejercicio}: no hay apuntes contabilizados del {parametros.Desde:dd/MM/yyyy} al {parametros.Hasta:dd/MM/yyyy}.");
            else
                Avisar($"Mayor {ejercicio} abierto: {r.Subcuentas.Count.ToString("N0", es)} subcuentas y {r.NumeroApuntes.ToString("N0", es)} apuntes · " +
                       $"sumas del periodo {r.TotalDebe.ToString("N2", es)} € al Debe y {r.TotalHaber.ToString("N2", es)} € al Haber" +
                       (r.TotalSaldoDeudor == r.TotalSaldoAcreedor ? "." : ": los saldos no cuadran, revisa los asientos en Contabilidad › Diario."));
        }
        catch (Exception ex)
        {
            var detalles = new List<string>();
            if (ex is System.IO.IOException && ruta is not null) detalles.Add($"Fichero: {ruta}");
            if (ex is System.IO.IOException) detalles.Add("Si ese fichero está abierto en Excel, ciérralo y reintenta.");
            if (ex is not InvalidOperationException and not System.IO.IOException) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            var eleccion = ServicioMensajes.Preguntar(this, "No he podido generar el mayor en Excel", ex.Message, detalles,
                new OpcionMensaje("Reintentar", "Vuelve a generarlo con las mismas fechas", Principal: true),
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Cancelar: true));
            if (eleccion == 0) { _generandoMayorExcel = false; Cursor = anterior; await GenerarMayorExcelAsync(parametros); return; }
        }
        finally
        {
            Cursor = anterior;
            _generandoMayorExcel = false;
        }
    }

    /// <summary>
    /// PDF de las cuentas anuales (contabilidad/procesos/cuentas-anuales): las páginas del modelo pymes, guardado por el gestor documental en
    /// «&lt;año&gt;\Cuentas anuales» de la carpeta de documentos, vinculado al ejercicio de las cuentas, y abierto.
    /// </summary>
    private async Task GenerarCuentasAnualesPdfAsync(ProConta.Contabilidad.CuentasAnuales.CuentasAnualesPymes c,
        IReadOnlyList<ProConta.Contabilidad.CuentasAnuales.ApartadoMemoria> memoria, int idEjercicio)
    {
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        string? ruta = null;
        try
        {
            Avisar($"Generando el PDF de las cuentas anuales de {c.Ejercicio}…");
            var html = ProConta.Informes.InformeCuentasAnuales.Html(c, memoria);
            var contenido = await Task.Run(() => ConversorHtmlPdf.Compartido.Convertir(html, ProConta.Informes.InformeCuentasAnuales.Pagina));
            var nombre = ProConta.Informes.InformeCuentasAnuales.NombreFichero(c);
            var guardado = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                _ejercicioTrabajo.IdSociedad, "INFORME_CONTABLE", $"Cuentas anuales {c.Ejercicio}" + (c.TieneErrores ? " (borrador con errores)" : ""),
                System.IO.Path.Combine(c.Ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture), "Cuentas anuales"), nombre, DateTime.Today, c.Ejercicio, "INFORME_CONTABLE",
                [new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, idEjercicio, null, $"Ejercicio {c.Ejercicio}")]),
                contenido);
            if (guardado.EsCorrecto) ruta = guardado.Valor.RutaCompleta;
            else
            {
                var temporales = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "Informes");
                System.IO.Directory.CreateDirectory(temporales);
                ruta = System.IO.Path.Combine(temporales, nombre);
                await System.IO.File.WriteAllBytesAsync(ruta, contenido);
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            Avisar(!guardado.EsCorrecto
                ? $"Las cuentas anuales no se han guardado en la carpeta de documentos ({guardado.Error!.Mensaje}); las abro desde {ruta}."
                : c.TieneErrores
                    ? $"Cuentas anuales {c.Ejercicio} abiertas como borrador: tienen errores que el Registro no admitiría (se explican en la pantalla)."
                    : $"Cuentas anuales {c.Ejercicio} abiertas y guardadas en {ruta}.");
        }
        catch (Exception ex)
        {
            var detalles = new List<string>();
            if (ex is System.IO.IOException && ruta is not null) detalles.Add($"Fichero: {ruta}");
            if (ex is not InvalidOperationException and not System.IO.IOException) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            ServicioMensajes.Preguntar(this, "No he podido generar el PDF de las cuentas anuales", ex.Message, detalles,
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla; pulsa otra vez «Generar PDF…» para reintentarlo", Principal: true, Cancelar: true));
        }
        finally
        {
            Cursor = anterior;
        }
    }

    /// <summary>Páginas de un PDF para la tabla del libro de actas; null si no se puede leer (la generación ya explicará por qué).</summary>
    private static int? PaginasPdf(string ruta)
    {
        try
        {
            return ProConta.Informes.InformeLegalizacion.ContarPaginas(System.IO.File.ReadAllBytes(ruta));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// «Añadir acta…» de la legalización (contabilidad/procesos/libro-de-actas 2026-12-13 19:30): el PDF firmado elegido se copia al gestor
    /// documental como Acta de origen manual (cuenta como firmada), en «&lt;año de la junta&gt;\Actas», con la fecha de la junta y vinculado a la empresa.
    /// </summary>
    private async Task<bool> AnadirActaAsync(int ejercicio)
    {
        if (ProConta.Contabilidad.UI.Legalizacion.DialogoActa.ElegirPdf(this) is not { } ruta) return false;
        if (ProConta.Contabilidad.UI.Legalizacion.DialogoActa.Pedir(this, ruta, ejercicio) is not { } datos) return false;
        var contenido = await System.IO.File.ReadAllBytesAsync(ruta);
        var idSociedad = _ejercicioTrabajo.IdSociedad;
        var r = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(idSociedad, ProConta.Contabilidad.Legalizacion.LibroActasReglas.TipoActa,
            datos.Titulo, ProConta.Contabilidad.Legalizacion.LibroActasReglas.Subcarpeta(datos.Fecha), System.IO.Path.GetFileName(ruta), datos.Fecha, datos.Fecha.Year,
            ProConta.Documentos.OrigenesDocumento.Manual, [ProConta.Documentos.ServicioDocumentos.Empresa(idSociedad, _razonSocial)]), contenido);
        if (!r.EsCorrecto)
        {
            ServicioMensajes.Preguntar(this, "No he podido añadir el acta", r.Error!.TextoOperador(), null,
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla; revisa la carpeta de documentos de la empresa en Parámetros y tablas › Empresas y pulsa otra vez «Añadir acta…»", Principal: true, Cancelar: true));
            return false;
        }
        Avisar(datos.Fecha.Year == ejercicio
            ? $"Acta «{datos.Titulo}» añadida en {r.Valor.RutaCompleta}: entra en el libro de actas de {ejercicio}."
            : $"Acta «{datos.Titulo}» añadida en {r.Valor.RutaCompleta}: por su fecha va al libro de actas de {datos.Fecha.Year}, no al de {ejercicio}.");
        return true;
    }

    /// <summary>Vista previa del libro de actas: lo genera en una carpeta temporal y lo abre, sin guardarlo en Legalización ni en el gestor documental.</summary>
    private async Task VistaPreviaActasAsync(ProConta.Contabilidad.Legalizacion.DatosLegalizacion d)
    {
        if (d.Actas is not { SePuedeGenerar: true } libro) return;
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            var f = await Task.Run(() => ProConta.Informes.InformeLegalizacion.Actas(d.RazonSocial, d.Nif, libro, DateTime.Now, ConversorHtmlPdf.Compartido.Convertir, System.IO.File.ReadAllBytes));
            var carpeta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "VistaPrevia", DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
            System.IO.Directory.CreateDirectory(carpeta);
            var ruta = System.IO.Path.Combine(carpeta, $"Vista previa libro de actas {d.Ejercicio}.pdf");
            await System.IO.File.WriteAllBytesAsync(ruta, f.Contenido);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or ErrorMotorPdf or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            var detalles = new List<string>();
            if (ex is not InvalidOperationException and not System.IO.IOException) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            ServicioMensajes.Preguntar(this, "No he podido preparar la vista previa del libro de actas", ex.Message, detalles,
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla; revisa la tabla «Libro de actas» y pulsa otra vez «Vista previa»", Principal: true, Cancelar: true));
        }
        finally
        {
            Cursor = anterior;
        }
    }

    /// <summary>
    /// Los libros de la legalización (contabilidad/procesos/legalizacion-libros): DIARIO_001.pdf, INV_CUEN_001.pdf y, si hay actas del ejercicio,
    /// ACTASCON_001.pdf (contabilidad/procesos/libro-de-actas), guardados por el gestor
    /// documental en «&lt;año&gt;\Legalización\&lt;fecha-hora&gt;» (una carpeta por generación, para que los nombres oficiales no cambien),
    /// vinculados al ejercicio. Devuelve dónde han quedado; null si no se han podido generar (ya lo ha explicado).
    /// </summary>
    private async Task<IReadOnlyList<ProConta.Contabilidad.UI.Legalizacion.FicheroGuardado>?> GenerarLibrosLegalizacionAsync(ProConta.Contabilidad.Legalizacion.DatosLegalizacion d)
    {
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            Avisar($"Generando los libros de {d.Ejercicio} para legalizar (el Diario tiene {d.Diario.NumeroApuntes:N0} apuntes: tarda unos segundos)…");
            var diario = await Task.Run(() => ProConta.Informes.InformeLegalizacion.Diario(d.Diario, d.Generado, ConversorHtmlPdf.Compartido.Convertir));
            var inventarios = await Task.Run(() => ProConta.Informes.InformeLegalizacion.Inventarios(d, ConversorHtmlPdf.Compartido.Convertir));
            // Libro de actas (contabilidad/procesos/libro-de-actas): solo si hay actas del ejercicio y están todos sus ficheros; si no, la pantalla ya dice por qué.
            var actas = d.Actas is { SePuedeGenerar: true } libroActas
                ? await Task.Run(() => ProConta.Informes.InformeLegalizacion.Actas(d.RazonSocial, d.Nif, libroActas, d.Generado, ConversorHtmlPdf.Compartido.Convertir, System.IO.File.ReadAllBytes))
                : null;
            if (actas is null && d.Actas is { } sinLibro)
                Avisar(sinLibro.Actas.Count == 0
                    ? $"El libro de actas no se genera: no hay actas con fecha de {d.Ejercicio} en Datos maestros › Documentos."
                    : "El libro de actas no se genera: falta el fichero de alguna acta (lo explica la pantalla).");
            var anio = d.Ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var carpeta = System.IO.Path.Combine(anio, "Legalización", DateTime.Now.ToString("yyyyMMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture));
            var vinculo = new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, d.IdSociedadEjercicio, null, $"Ejercicio {d.Ejercicio}");
            var guardados = new List<ProConta.Contabilidad.UI.Legalizacion.FicheroGuardado>();
            var borrador = d.TieneErrores ? " (borrador con errores)" : "";
            foreach (var f in actas is null ? new[] { diario, inventarios } : new[] { diario, inventarios, actas })
            {
                var g = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(_ejercicioTrabajo.IdSociedad, "INFORME_CONTABLE",
                    $"{f.Libro} {d.Ejercicio} para legalizar{borrador}", carpeta, f.Nombre, DateTime.Today, d.Ejercicio, "INFORME_CONTABLE", [vinculo]), f.Contenido);
                string ruta;
                if (g.EsCorrecto) ruta = g.Valor.RutaCompleta;
                else
                {
                    // Sin carpeta de documentos: a una carpeta temporal propia, con el nombre oficial intacto.
                    var temporal = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "Legalizacion", anio, DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
                    System.IO.Directory.CreateDirectory(temporal);
                    ruta = System.IO.Path.Combine(temporal, f.Nombre);
                    await System.IO.File.WriteAllBytesAsync(ruta, f.Contenido);
                    Avisar($"{f.Nombre} no se ha guardado en la carpeta de documentos ({g.Error!.Mensaje}); está en {ruta}.");
                }
                if (!string.Equals(System.IO.Path.GetFileName(ruta), f.Nombre, StringComparison.OrdinalIgnoreCase))
                    Avisar($"Ojo: el fichero ha quedado como {System.IO.Path.GetFileName(ruta)}; para presentarlo tiene que llamarse {f.Nombre}.");
                guardados.Add(new(f, ruta));
            }
            if (guardados.All(x => string.Equals(System.IO.Path.GetFileName(x.Ruta), x.Fichero.Nombre, StringComparison.OrdinalIgnoreCase)))
                Avisar($"Libros de {d.Ejercicio} generados{borrador}: Diario {diario.Paginas} páginas, Inventarios y Cuentas Anuales {inventarios.Paginas} folios" +
                    (actas is null ? "" : $" y libro de actas {actas.Paginas} folios") + $", en {System.IO.Path.GetDirectoryName(guardados[0].Ruta)}.");
            return guardados;
        }
        catch (Exception ex)
        {
            var detalles = new List<string>();
            if (ex is not InvalidOperationException and not System.IO.IOException and not ErrorMotorPdf) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            ServicioMensajes.Preguntar(this, "No he podido generar los libros para legalizar", ex.Message, detalles,
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla; pulsa otra vez «Generar los libros» para reintentarlo", Principal: true, Cancelar: true));
            return null;
        }
        finally
        {
            Cursor = anterior;
        }
    }

    /// <summary>
    /// Ficheros del depósito de las cuentas anuales para el programa D2 (contabilidad/procesos/cuentas-anuales): DEPOSITO.XBRL y MEMORIA.PDF,
    /// guardados por el gestor documental en «&lt;año&gt;\Cuentas anuales\D2» vinculados al ejercicio; abre su carpeta.
    /// </summary>
    private async Task GenerarDepositoD2Async(ProConta.Contabilidad.CuentasAnuales.CuentasAnualesPymes c,
        IReadOnlyList<ProConta.Contabilidad.CuentasAnuales.ApartadoMemoria> memoria, int idEjercicio)
    {
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            Avisar($"Generando los ficheros para D2 de las cuentas anuales de {c.Ejercicio}…");
            var xbrl = ProConta.Contabilidad.CuentasAnuales.XbrlCuentasAnuales.Generar(c);
            var pdf = await Task.Run(() => ConversorHtmlPdf.Compartido.Convertir(ProConta.Informes.InformeCuentasAnuales.Html(c, memoria, estados: false),
                ProConta.Informes.InformeCuentasAnuales.Pagina));
            var anio = c.Ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var carpeta = System.IO.Path.Combine(anio, "Cuentas anuales", "D2");
            var vinculo = new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, idEjercicio, null, $"Ejercicio {c.Ejercicio}");
            string? ruta = null;
            var errores = new List<string>();
            foreach (var (nombre, titulo, contenido) in new[]
                     {
                         (ProConta.Contabilidad.CuentasAnuales.XbrlCuentasAnuales.NombreFichero, $"Cuentas anuales {c.Ejercicio} · DEPOSITO.XBRL para D2", xbrl),
                         ("MEMORIA.PDF", $"Cuentas anuales {c.Ejercicio} · memoria para D2", pdf),
                     })
            {
                var g = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(_ejercicioTrabajo.IdSociedad, "INFORME_CONTABLE", titulo,
                    carpeta, nombre, DateTime.Today, c.Ejercicio, "INFORME_CONTABLE", [vinculo]), contenido);
                if (g.EsCorrecto) ruta = g.Valor.RutaCompleta;
                else
                {
                    var temporales = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "D2", anio);
                    System.IO.Directory.CreateDirectory(temporales);
                    ruta = System.IO.Path.Combine(temporales, nombre);
                    await System.IO.File.WriteAllBytesAsync(ruta, contenido);
                    errores.Add($"{nombre}: {g.Error!.Mensaje}");
                }
            }
            if (ruta is not null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + ruta + "\"") { UseShellExecute = true });
            Avisar(errores.Count > 0
                ? $"Ficheros para D2 generados, pero no se han guardado en la carpeta de documentos ({string.Join("; ", errores)}); te abro la carpeta donde están."
                : $"Ficheros para D2 de {c.Ejercicio} guardados: en D2, importa el DEPOSITO.XBRL y adjunta MEMORIA.PDF como memoria. Te abro su carpeta.");
        }
        catch (Exception ex)
        {
            var detalles = new List<string>();
            if (ex is not InvalidOperationException and not System.IO.IOException) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            ServicioMensajes.Preguntar(this, "No he podido generar los ficheros para D2", ex.Message, detalles,
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla; pulsa otra vez «Ficheros para D2…» para reintentarlo", Principal: true, Cancelar: true));
        }
        finally
        {
            Cursor = anterior;
        }
    }

    /// <summary>
    /// Informes › Libros registro de IVA… (informes/excel/libros-registro-iva): pide periodo, libros y formato, calcula los libros del ejercicio de trabajo
    /// desde las líneas de IVA del 303, los guarda por el gestor documental (INFORME_CONTABLE, en «&lt;año&gt;\Informes», vinculado al ejercicio) y abre la copia.
    /// </summary>
    private async Task GenerarLibrosIvaAsync(ProConta.Contabilidad.Iva.ParametrosLibrosIva? repetir = null,
        ProConta.Contabilidad.UI.Iva.FormatoLibrosIva formatoRepetir = default)
    {
        if (_generandoLibrosIva) { Avisar("Ya estoy generando los libros registro de IVA: espera a que se abran."); return; }
        var ejercicio = _ejercicioTrabajo.Ejercicio;
        var (parametros, formato) = repetir is not null ? (repetir, formatoRepetir)
            : ProConta.Contabilidad.UI.Iva.DialogoLibrosIva.Pedir(this, ejercicio, _razonSocial, DateTime.Today) is { } elegido ? elegido : default;
        if (parametros is null) return;
        var pdf = formato == ProConta.Contabilidad.UI.Iva.FormatoLibrosIva.Pdf;
        _generandoLibrosIva = true;
        Avisar($"Generando los libros registro de IVA ({parametros.Periodo}) en {(pdf ? "PDF" : "Excel")}…");
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        string? ruta = null;
        try
        {
            var r = await Task.Run(() => _librosIva.GenerarAsync(_ejercicioTrabajo, _razonSocial, parametros));
            var nombre = ProConta.Contabilidad.Iva.CalculadoraLibrosIva.NombreFichero(r, pdf ? ".pdf" : ".xlsx");
            var temporales = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "Informes");
            System.IO.Directory.CreateDirectory(temporales);
            byte[] contenido;
            if (pdf)
            {
                var html = InformeLibrosIva.Html(r);
                contenido = await Task.Run(() => ConversorHtmlPdf.Compartido.Convertir(html, InformeLibrosIva.Pagina));
            }
            else
            {
                var temporal = System.IO.Path.Combine(temporales, nombre);
                await Task.Run(() => InformeLibrosIva.Excel(r, temporal));
                contenido = await System.IO.File.ReadAllBytesAsync(temporal);
                try { System.IO.File.Delete(temporal); } catch (System.IO.IOException) { }
            }
            var guardado = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                _ejercicioTrabajo.IdSociedad, "INFORME_CONTABLE", $"{InformeLibrosIva.Titulo(r)} {parametros.Periodo}",
                System.IO.Path.Combine(ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture), "Informes"), nombre, r.Generado.Date, ejercicio, "INFORME_CONTABLE",
                [new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, _ejercicioTrabajo.IdSociedadEjercicio, null, $"Ejercicio {ejercicio}")]),
                contenido);
            if (guardado.EsCorrecto) ruta = guardado.Valor.RutaCompleta;
            else
            {
                ruta = System.IO.Path.Combine(temporales, nombre);
                await System.IO.File.WriteAllBytesAsync(ruta, contenido);
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            var partes = new List<string>();
            if (parametros.Expedidas) partes.Add($"{r.FacturasExpedidas} facturas expedidas ({r.Expedidas.Sum(f => f.Cuota).ToString("N2", es)} € de cuota)");
            if (parametros.Recibidas) partes.Add($"{r.FacturasRecibidas} recibidas ({r.Recibidas.Sum(f => f.Cuota).ToString("N2", es)} € de cuota)");
            if (!guardado.EsCorrecto)
                Avisar($"Los libros no se han guardado en la carpeta de documentos ({guardado.Error!.Mensaje}); los abro desde {ruta}.");
            else
                Avisar($"Libros registro de IVA {parametros.Periodo} abiertos: {string.Join(" y ", partes)} · resultado del 303 del periodo {r.Cuadre303.Resultado(0).ToString("N2", es)} €.");
        }
        catch (Exception ex)
        {
            var detalles = new List<string>();
            if (ex is System.IO.IOException && ruta is not null) detalles.Add($"Fichero: {ruta}");
            if (ex is not InvalidOperationException and not System.IO.IOException) detalles.Add($"Detalle técnico: {ex.GetType().Name}");
            var eleccion = ServicioMensajes.Preguntar(this, "No he podido generar los libros registro de IVA", ex.Message, detalles,
                new OpcionMensaje("Reintentar", "Vuelve a generarlos con el mismo periodo, libros y formato", Principal: true),
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Cancelar: true));
            if (eleccion == 0) { _generandoLibrosIva = false; Cursor = anterior; await GenerarLibrosIvaAsync(parametros, formato); return; }
        }
        finally
        {
            Cursor = anterior;
            _generandoLibrosIva = false;
        }
    }

    /// <summary>
    /// Después de confirmar o deshacer la prorrata definitiva: si la regularización de los bienes de inversión ya estaba grabada, se rehace con
    /// la definitiva nueva (o se borra sin ella) y se avisa (contabilidad/procesos/regularizacion-bienes-inversion, maqueta v2).
    /// </summary>
    private async Task RehacerBienesInversionAsync(ProConta.Nucleo.Contexto.ContextoSociedadEjercicio ctx, Actor actor)
    {
        try
        {
            if (await _servicioBienesInversion.RehacerSiGrabadoAsync(ctx, actor) is { } aviso) Avisar(aviso);
            _bienesInversion.Refrescar();
        }
        catch (Exception ex)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido rehacer la regularización de los bienes de inversión con la prorrata nueva.", "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Ábrela en Bienes de inversión y vuelve a grabarla."));
        }
    }

    private async Task GenerarInformeGestoriaAsync(int? trimestre = null)
    {
        if (_generandoGestoria) { Avisar("Ya estoy generando el informe para la gestoría: espera a que se abra en Excel."); return; }
        var ejercicio = _ejercicioTrabajo.Ejercicio;
        if (trimestre is null)
        {
            var propuesto = ProConta.Informes.Excel.InformeGestoria.TrimestrePropuesto(ejercicio, DateTime.Today);
            var opciones = Enumerable.Range(1, 4).Select(q => new OpcionMensaje($"{q}T",
                    $"Del {new DateTime(ejercicio, 3 * q - 2, 1):dd/MM/yyyy} al {ProConta.Informes.Excel.InformeGestoria.FinDe(ejercicio, q):dd/MM/yyyy}" +
                    (q == propuesto ? " (el último trimestre terminado)" : ""), Principal: q == propuesto))
                .Append(new OpcionMensaje("Cancelar", "No genera nada", Cancelar: true)).ToArray();
            var eleccion = ServicioMensajes.Preguntar(this, "Informe para la gestoría",
                $"¿De qué trimestre de {ejercicio} genero el informe? El IVA sale de todo el ejercicio contabilizado hasta hoy; pérdidas y ganancias, balance, ratios y " +
                "listados de facturas, hasta el último día del trimestre que elijas.", null, opciones);
            if (eleccion is < 0 or > 3) return;
            trimestre = eleccion + 1;
        }
        _generandoGestoria = true;
        Avisar($"Generando el informe para la gestoría del {trimestre}T de {ejercicio}…");
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        string? ruta = null;
        try
        {
            var inversiones = (ProConta.UI.Base.Preferencias.PreferenciasOperador.Actual.Leer<List<string>>(ProConta.Inicio.UI.InicioVM.ClaveInversiones(_ejercicioTrabajo.IdSociedad)) ?? [])
                .ToHashSet(StringComparer.Ordinal);
            var t = trimestre.Value;
            var informe = await Task.Run(() => _gestoria.ComponerAsync(_ejercicioTrabajo, _razonSocial, t, DateTime.Now, inversiones));
            // Se genera en una carpeta temporal y se guarda por el gestor documental (documentos 2026-11-18, parte d) en «<año>\Gestoria» de la
            // carpeta de documentos, vinculado al ejercicio; se abre la copia guardada.
            var carpeta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ProContaVF", "Informes");
            System.IO.Directory.CreateDirectory(carpeta);
            var nombre = ProConta.Informes.Excel.InformeGestoria.NombreFichero(ejercicio, t, informe.Generado);
            ruta = System.IO.Path.Combine(carpeta, nombre);
            var destino = ruta;
            await Task.Run(() => ProConta.Informes.Excel.ExportadorInformeGestoriaExcel.Exportar(informe, destino));
            var guardado = await _servicioDocumentos.GuardarAsync(new ProConta.Documentos.SolicitudDocumento(
                _ejercicioTrabajo.IdSociedad, "INFORME_GESTORIA", $"Informe para la gestoría {ejercicio} {t}T",
                System.IO.Path.Combine(ejercicio.ToString(System.Globalization.CultureInfo.InvariantCulture), "Gestoria"), nombre, informe.Generado.Date, ejercicio, "INFORME_GESTORIA",
                [new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.Ejercicio, _ejercicioTrabajo.IdSociedadEjercicio, null, $"Ejercicio {ejercicio}")]),
                await System.IO.File.ReadAllBytesAsync(ruta));
            if (guardado.EsCorrecto)
            {
                try { System.IO.File.Delete(ruta); } catch (System.IO.IOException) { }
                ruta = guardado.Valor.RutaCompleta;
            }
            else Avisar($"El informe no se ha guardado en la carpeta de documentos ({guardado.Error!.Mensaje}); lo abro desde {ruta}.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
            var resultado = informe.Iva303.Resultado(t);
            var revisar = ProConta.Informes.Excel.ControlesGestoria.Calcular(informe).Count(c => c.Estado == ProConta.Informes.Excel.EstadoControl.Revisar);
            Avisar($"Informe para la gestoría {ejercicio}-{t}T abierto en Excel: 303 del {t}T {Math.Abs(resultado).ToString("N2", es)} € {(resultado >= 0 ? "a ingresar" : "a compensar")} · " +
                   $"prorrata {informe.Prorrata.Provisional:P0} → {informe.Prorrata.Real:P0} · " +
                   (revisar == 0 ? "ningún control a revisar." : $"{revisar} controles a revisar (hoja Controles)."));
        }
        catch (Exception ex)
        {
            var bloqueado = ex is System.IO.IOException;
            var error = ErrorDeExcepcion.Explicar(ex, "Gestoria.Generar", $"No he podido generar el informe para la gestoría del {trimestre}T de {ejercicio}.",
                bloqueado ? "No he podido escribir el libro de Excel: hay abierto otro informe con el mismo nombre o la carpeta no está disponible."
                    : ex is InvalidOperationException ? "Falta en la base de datos algo que el informe necesita (el detalle técnico dice qué)."
                    : "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                bloqueado ? "Si tienes abierto en Excel otro informe con el mismo nombre, ciérralo y pulsa «Reintentar»."
                    : "Pulsa «Reintentar»; si se repite, pulsa «Copiar» y envíaselo a quien te da soporte.",
                bloqueado ? ruta : null);
            var eleccion = ServicioMensajes.MostrarErrores(this, "No he podido generar el informe para la gestoría", [error], null,
                new OpcionMensaje("Reintentar", "Vuelve a generar el informe del mismo trimestre", Principal: true),
                new OpcionMensaje("Cerrar", "Vuelve a la pantalla anterior", Cancelar: true));
            if (eleccion == 0) { _generandoGestoria = false; Cursor = anterior; await GenerarInformeGestoriaAsync(trimestre); return; }
        }
        finally
        {
            Cursor = anterior;
            _generandoGestoria = false;
        }
    }

    /// <summary>
    /// Botón del aviso «Comisiones sin compensar» de Inicio (facturacion/reservas/compensacion-comision): enseña las facturas de comisión
    /// pendientes del ejercicio de trabajo, pide confirmación y hace un asiento de compensación por factura.
    /// </summary>
    private ProConta.Facturacion.Programadas.Revision.ServicioRevisionesRenta? _revisionesRenta;

    /// <summary>Al abrir el programa: consulta el INE (una vez al día) y prepara las revisiones; un fallo va al registro de errores y no molesta.</summary>
    private async Task PrepararRevisionesAsync(string idSociedad, Actor actor, ProConta.Inicio.UI.InicioVM inicio)
    {
        if (_revisionesRenta is null) return;
        var error = await Task.Run(() => _revisionesRenta.AlAbrirAsync(idSociedad, actor));
        if (error is not null) ErroresInesperados.Registro.Registrar(new InvalidOperationException(error), "Revisiones IPC/IRAV al abrir el programa");
        if (inicio.Fase4 is not null) await inicio.Fase4.RevisionesAsync();
    }

    /// <summary>Da el canal WhatsApp a facturación (factura y contrato) y a los certificados cuando la sociedad tiene la conexión activa.</summary>
    private async Task ActivarEnvioWhatsAppAsync(EnvioWhatsAppVentana envio, ProConta.Contabilidad.UI.Certificados.ContextoCertificados? certificados)
    {
        if (!await envio.DisponibleAsync()) return;
        if (_facturacion is not null) _facturacion.WhatsApp = envio;
        if (certificados is not null) certificados.WhatsApp = envio;
    }

    private ProConta.Facturacion.Ventas.ServicioMensajesAvaibook? _mensajesAvaibook;
    private DispatcherTimer? _leerAvaibook;
    private bool _leyendoAvaibook;
    private string? _sociedadAvaibook;
    private Func<Task>? _refrescarAvaibookInicio;

    /// <summary>
    /// Cada 10 minutos con el programa abierto (integraciones/whatsapp E5, 4A): lee de Avaibook la conversación de las reservas que llegan en los
    /// próximos 30 días, las que están en curso y las que salieron hace menos de 7, y refresca el bloque de Inicio. Sin conexión no hace nada; un
    /// fallo no se enseña (se reintenta en la siguiente vuelta) pero va al registro de errores si es inesperado.
    /// </summary>
    private async Task LeerMensajesAvaibookAsync()
    {
        if (_mensajesAvaibook is not { } m || _sociedadAvaibook is not { } sociedad || _leyendoAvaibook) return;
        _leyendoAvaibook = true;
        try
        {
            await m.ActualizarRecientesAsync(sociedad);
            if (_refrescarAvaibookInicio is { } refrescar) await refrescar();
        }
        catch (Exception ex) { ErroresInesperados.Registro.Registrar(ex, "Lectura de mensajes de Avaibook"); }
        finally { _leyendoAvaibook = false; }
    }

    /// <summary>Bloque «Mensajes de Avaibook» de Inicio: los mensajes sin ver agrupados por reserva.</summary>
    private async Task<IReadOnlyList<ProConta.Inicio.UI.MensajeAvaibookInicio>?> LeerMensajesAvaibookInicioAsync()
    {
        if (_mensajesAvaibook is not { } m || _sociedadAvaibook is not { } sociedad) return null;
        return (await m.NoVistosAsync(sociedad)).Select(x => x with { Texto = ProConta.Facturacion.Ventas.TextoMensajeAvaibook.Plano(x.Texto) })
            .Where(x => x.Texto.Length > 0).GroupBy(x => x.IdVentaPorFacturar)
            .Select(g => { var u = g.OrderByDescending(x => x.Fecha).First();
                return new ProConta.Inicio.UI.MensajeAvaibookInicio(g.Key, string.IsNullOrWhiteSpace(u.Titular) ? ProConta.Facturacion.Ventas.VentaPorFacturar.RotuloDe(g.Key) : u.Titular.Trim(),
                    u.Piso ?? "", u.Entrada, u.Salida, u.Texto.Replace('\n', ' '), u.Fecha, g.Count()); }).ToList();
    }

    /// <summary>Bloque «WhatsApp sin leer» de Inicio (integraciones/whatsapp E4); null sin WhatsApp activo.</summary>
    private async Task<IReadOnlyList<ProConta.Inicio.UI.ChatWhatsAppInicio>?> LeerWhatsAppInicioAsync()
    {
        if (_whatsApp is not { } w || await w.ChatsSinLeerAsync() is not { } chats) return null;
        return chats.Select(c => new ProConta.Inicio.UI.ChatWhatsAppInicio(c.Movil, c.Nombre, c.UltimoTexto.Replace('\n', ' '), c.UltimaFecha, c.NoVistos, c.SinAsignar)).ToList();
    }

    /// <summary>Tarjeta de Inicio: las revisiones por avisar, una línea cada una (cliente · inmueble · efecto · avisar antes del).</summary>
    private async Task<ProConta.Inicio.UI.ResumenRevisionesInicio> LeerRevisionesInicioAsync(string idSociedad)
    {
        if (_revisionesRenta is null) return new(0, 0, []);
        var filas = (await _revisionesRenta.ListarAsync(idSociedad))
            .Where(f => f.Revision.Estado == ProConta.Facturacion.Programadas.Revision.EstadosRevision.PorAvisar)
            .OrderBy(f => f.AvisarAntesDel).ToList();
        var lineas = filas.Take(6).Select(f =>
            $"{f.Cliente} · {f.Inmueble} · revisión {ProConta.UI.Base.Formato.Formatos.Fecha(f.Revision.FechaEfecto)} · {(f.FueraDePlazo ? "plazo de aviso pasado" : "avisar antes del " + ProConta.UI.Base.Formato.Formatos.Fecha(f.AvisarAntesDel))}").ToList();
        if (filas.Count > 6) lineas.Add($"… y {filas.Count - 6} más en la pantalla.");
        return new(filas.Count, filas.Count(f => f.FueraDePlazo), lineas);
    }

    /// <summary>
    /// Botón del aviso «Subcuentas sin descripción»: tras confirmarlo, pone el nombre comercial del tercero en la descripción vacía de esas
    /// subcuentas de la sociedad de trabajo, en todos sus ejercicios. No toca las descripciones escritas.
    /// </summary>
    private async Task<bool> CompletarDescripcionSubcuentasAsync(IBaseDatos bd)
    {
        var idSociedad = _ejercicioTrabajo.IdSociedad;
        var pendientes = await bd.EjecutarAsync(s => SubcuentasSinDescripcion.ListarAsync(s, idSociedad));
        if (pendientes.Count == 0)
        {
            Avisar("Todas las subcuentas de clientes, proveedores, acreedores y empleados llevan ya su nombre comercial.");
            return true;
        }
        var detalles = pendientes.Select(p => $"{p.Codigo} · {p.NombreComercial}").ToList();
        var eleccion = ServicioMensajes.Preguntar(this, "Poner el nombre comercial",
            $"Voy a poner el nombre comercial de su tercero en la descripción de {pendientes.Count} {(pendientes.Count == 1 ? "subcuenta" : "subcuentas")}, " +
            "en los ejercicios donde la tienen vacía. Las descripciones escritas no cambian.",
            detalles,
            new OpcionMensaje("Poner el nombre comercial", "Rellena la descripción vacía de estas subcuentas", Principal: true),
            new OpcionMensaje("Cancelar", "No hace nada", Cancelar: true));
        if (eleccion != 0) return false;
        var anterior = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            var hechas = await Task.Run(() => SubcuentasSinDescripcion.CompletarAsync(bd, idSociedad));
            Avisar($"He puesto el nombre comercial en {hechas} {(hechas == 1 ? "subcuenta" : "subcuentas")}.");
            return true;
        }
        finally { Cursor = anterior; }
    }

    private void Avisar(string texto)
    {
        TextoAviso.Text = texto;
        TextoAviso.ToolTip = texto;
        // Si se pone durante una espera larga, es lo que dice el aviso de espera (usabilidad/splash-screen).
        ProConta.UI.Base.Espera.VigilanteEsperas.Estado(texto);
        _borrarAviso.Stop();
        _borrarAviso.Start();
    }

    private void Pestana_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PestanaContenedor p }) p.ActivarCommand.Execute(null);
    }

    private void Pestana_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && sender is FrameworkElement { DataContext: PestanaContenedor p })
        {
            p.CerrarCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>Al salir con cambios pendientes, se ofrece guardarlos todos, descartarlos o seguir trabajando.</summary>
    /// <remarks>
    /// La pregunta y el cierre van después de terminar este Closing: llamar a Close() (o mostrar un diálogo) mientras la
    /// ventana se está cerrando lanza InvalidOperationException, y «Salir sin guardar» responde sin esperar.
    /// </remarks>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_saliendo || !_area.HayCambios) return;
        e.Cancel = true;
        if (_preguntandoSalida) return;
        _preguntandoSalida = true;
        Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (!await _area.PuedeSalirAsync()) return;
                _saliendo = true;
                Close();
            }
            finally
            {
                _preguntandoSalida = false;
            }
        });
    }

    private bool _preguntandoSalida;

    /// <summary>Cierre para actualizar (plataforma/entrega/cierre-para-actualizar): sale sin preguntar por los cambios sin guardar.</summary>
    internal void SalirSinPreguntar() => _saliendo = true;

    private string? _tituloSinCuentaAtras;

    /// <summary>Pone delante del título la cuenta atrás del cierre para actualizar («Se cierra en 42 s…»), o la quita con null.</summary>
    internal void MostrarCuentaAtras(string? texto)
    {
        _tituloSinCuentaAtras ??= Title;
        Title = texto is null ? _tituloSinCuentaAtras : $"{texto} · {_tituloSinCuentaAtras}";
        if (texto is null) _tituloSinCuentaAtras = null;
    }

    private void Separador_MouseDoubleClick(object sender, MouseButtonEventArgs e) => AlternarNavegacion();

    /// <summary>Oculta o muestra el menú; oculto, el separador sigue visible para recuperarlo.</summary>
    private void AlternarNavegacion()
    {
        if (ColumnaNavegacion.ActualWidth > 0)
        {
            _anchoNavegacion = ColumnaNavegacion.ActualWidth;
            ColumnaNavegacion.Width = new GridLength(0);
        }
        else
        {
            ColumnaNavegacion.Width = new GridLength(_anchoNavegacion < 150 ? 228 : _anchoNavegacion);
        }
    }

    private static string Iniciales(string nombre) =>
        string.Concat(nombre.Split([' ', '.', '_'], StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
}
