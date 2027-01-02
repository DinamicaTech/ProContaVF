using ProConta.Contabilidad.CentrosCoste;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Documentos;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.FormasPago;
using ProConta.Organizacion.Sociedades;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Roles;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Servicios que usan las pantallas de facturación, ya ligados a la sociedad y el ejercicio de trabajo.</summary>
public sealed record ServiciosFacturacion(
    ServicioFacturas Facturas,
    ConsultaFacturas Consulta,
    CatalogoConceptos Conceptos,
    ApoyoEditorFacturas Apoyo,
    ICatalogoFormasPago FormasPago,
    LectorConfiguracionEjercicio Configuracion,
    ContextoSociedadEjercicio Trabajo,
    string RazonSocial,
    Actor Actor,
    ICatalogoCentrosCoste CentrosCoste,
    ServicioProgramadas Programadas,
    ServicioPdfFacturas Pdf,
    ProConta.Contabilidad.Asientos.IAsientosBancoEnlazados? AsientosBanco = null,
    ProConta.Facturacion.Programadas.Revision.ServicioRevisionesRenta? Revisiones = null);

/// <summary>Lo elegido en «Añadir línea»: un concepto del catálogo o, con null, una línea sin concepto que se escribe a mano.</summary>
public sealed record EleccionConcepto(Concepto? Concepto);

/// <summary>Diálogos de facturación (en la vista, para que los modelos de vista se prueben sin ventanas).</summary>
public interface IDialogosFacturacion : IDialogosBase
{
    /// <summary>Abre un fichero con el programa predeterminado de Windows (el visor de PDF); si no puede, lo explica.</summary>
    void AbrirArchivo(string ruta);

    /// <summary>Busca y elige un cliente en la ventana común «Buscar tercero»; null si se cancela.</summary>
    Task<ClienteElegible?> ElegirClienteAsync();

    /// <summary>Ventana común «Buscar tercero»; null si se cancela.</summary>
    TerceroEncontrado? ElegirTercero(PeticionTercero peticion) => null;

    /// <summary>
    /// Elige un concepto activo de la sociedad para una línea nueva, o una línea sin concepto (su <c>Concepto</c> es null);
    /// null si se cancela.
    /// </summary>
    EleccionConcepto? ElegirConcepto(IReadOnlyList<Concepto> conceptos);

    /// <summary>
    /// Busca la subcuenta de una línea con el buscador común (grupo 7; en un suplido, cualquiera); <paramref name="texto"/>
    /// es lo escrito en el campo. Null si se cancela.
    /// </summary>
    (string Codigo, string Nombre)? ElegirCuentaLinea(ContextoSociedadEjercicio trabajo, string? texto, bool suplido);

    /// <summary>Pide la cuenta (existente o nueva) para el rol Cliente; null si se cancela.</summary>
    string? PedirCuenta(ClaseCuentaRol clase, string nombreCliente, string propuesta, string razonSocial);

    /// <summary>Explica la rectificación y pide su tipo y su motivo (obligatorio; el primero de <paramref name="tipos"/> va elegido); null si se cancela. Con <paramref name="validar"/>, la rectificativa se valida al aceptar en vez de quedar en borrador.</summary>
    (string Motivo, string Tipo)? PedirMotivoRectificacion(string numero, string explicacion, IReadOnlyList<(string Codigo, string Texto)> tipos, bool validar = false);

    /// <summary>
    /// «Facturar todo»: enseña las facturas que saldrían (y las ventas que no se pueden facturar, con su motivo) y pide una
    /// sola confirmación. Devuelve si se confirma.
    /// </summary>
    bool ConfirmarFacturacionVentas(string titulo, IReadOnlyList<GrupoVentas> grupos);

    /// <summary>
    /// «Importar ficheros de Avaibook…»: elige los informes descargados de la web de Avaibook (<paramref name="webReservas"/>), enseña lo que
    /// cambiaría (<paramref name="analizar"/>) y, con «Aplicar», lo aplica (<paramref name="aplicar"/>). Devuelve lo aplicado o null si se cancela.
    /// </summary>
    AnalisisFicherosAvaibook? ImportarFicherosAvaibook(string webReservas,
        Func<IReadOnlyList<FicheroAvaibook>, Task<ProConta.Nucleo.Resultados.Resultado<AnalisisFicherosAvaibook>>> analizar,
        Func<IReadOnlyList<FicheroAvaibook>, Task<ProConta.Nucleo.Resultados.Resultado<AnalisisFicherosAvaibook>>> aplicar) => null;

    /// <summary>Pide la fecha de presentación del modelo 950 de un semestre; null si se cancela.</summary>
    DateTime? PedirFechaPresentacion(string titulo, string explicacion, DateTime propuesta, DateTime minimo, DateTime maximo) => null;

    /// <summary>Abre una página web en el navegador predeterminado.</summary>
    void AbrirWeb(string direccion) { }

    /// <summary>Fechas de entrada de las reservas que se importan de Avaibook; null si se cancela.</summary>
    (DateTime Desde, DateTime Hasta)? ElegirFechasImportacion(DateTime desde, DateTime hasta);

    /// <summary>Pide un porcentaje (puede ser negativo, con hasta dos decimales); null si se cancela.</summary>
    decimal? PedirPorcentaje(string titulo, string explicacion, decimal? actual) => null;

    /// <summary>
    /// Fecha de la próxima emisión de unas programadas, con una vista previa que se rehace al escribir
    /// (<paramref name="vistaPrevia"/> da una línea por programada); null si se cancela.
    /// </summary>
    DateTime? PedirProximaEmision(string titulo, string explicacion, DateTime propuesta, Func<DateTime, IReadOnlyList<string>> vistaPrevia) => null;

    /// <summary>Fecha del aviso y, opcional, cómo se avisó (WhatsApp, carta…); null si se cancela.</summary>
    (DateTime Fecha, string? Medio)? PedirAvisoAMano(string titulo, string explicacion, DateTime hoy) => null;

    /// <summary>Lo cobrado en metálico (IVA incluido) y el día del cobro, con <paramref name="propuesta"/> escrita; null si se cancela (planilla-de-reservas/planning).</summary>
    (decimal Importe, DateTime Fecha)? PedirCobroMetalico(string titulo, string explicacion, decimal? propuesta, DateTime hoy) => null;

    /// <summary>Pide dónde guardar un fichero (diálogo «Guardar como» de Windows), empezando en <paramref name="carpeta"/>; null si se cancela.</summary>
    string? PedirRutaGuardar(string titulo, string carpeta, string nombre, string filtro) => null;

    /// <summary>Elige un fichero para abrir; null si se cancela.</summary>
    string? PedirRutaAbrir(string titulo, string carpeta, string filtro) => null;

    /// <summary>Fecha y motivo de la devolución de los recibos; null si se cancela.</summary>
    (DateTime Fecha, string Motivo)? PedirDevolucion(string titulo, string explicacion, IReadOnlyList<string> recibos, DateTime hoy) => null;

    /// <summary>«Marcar una devolución…»: elige los recibos de las remesas emitidas que ha devuelto el banco; null si se cancela.</summary>
    IReadOnlyList<int>? ElegirRecibosDevueltos(IReadOnlyList<ProConta.Facturacion.RemesasSepa.ReciboParaDevolver> recibos) => null;

    /// <summary>Abre el Explorador de Windows en la carpeta del fichero, con el fichero seleccionado.</summary>
    void MostrarEnCarpeta(string ruta) { }

    /// <summary>Copia un texto al portapapeles de Windows; devuelve si se ha podido.</summary>
    bool CopiarTexto(string texto) => false;

    /// <summary>«Mensajes de la reserva…» (integraciones/whatsapp E5); devuelve true si se pide «Enviar WhatsApp…».</summary>
    bool MostrarMensajesReserva(MensajesReservaVM vm) => false;

    /// <summary>Editor de cláusula de contrato (del tipo o propia); devuelve si se acepta (con «Quitar del tipo», <c>editor.Quitar</c>).</summary>
    bool EditarClausula(EditorClausulaVM editor) => false;

    /// <summary>Pide un texto de una línea (título de sección, nombre de tipo); null si se cancela.</summary>
    string? PedirTexto(string titulo, string explicacion, string etiqueta, string actual, string textoAceptar, int maximo) => null;

    /// <summary>
    /// «Nuevo código…» de la pestaña «Cerraduras» (integraciones/nuki/gestion-cerraduras): cerradura (o todas), nombre hasta 20, desde, hasta (vacío, sin fin),
    /// días, horas y el código al azar, que se puede cambiar. <paramref name="validar"/> dice lo que no vale; null si se cancela.
    /// </summary>
    CodigoLibreNuki? PedirCodigoNuki(IReadOnlyList<(string Id, string Nombre)> cerraduras, string codigo, Func<IReadOnlyList<string>, string> otroAlAzar,
        Func<CodigoLibreNuki, IReadOnlyList<ProConta.Nucleo.Resultados.Error>> validar, DateTime hoy) => null;

    /// <summary>«Cambiar fechas…» de un código de Nuki: desde y hasta con su hora (Madrid); sin fin solo si <paramref name="permiteSinFin"/>; null si se cancela.</summary>
    (DateTime Desde, DateTime? Hasta)? PedirFechasCodigoNuki(string titulo, string explicacion, DateTime desde, DateTime? hasta, bool permiteSinFin) => null;

    /// <summary>Tipo de contrato nuevo: nombre y tipo en que se basa (null: solo con Título, Reunidos y Manifiestan); null si se cancela.</summary>
    (string Nombre, int? IdBase)? PedirTipoNuevo(IReadOnlyList<ProConta.Facturacion.Contratos.TipoContrato> tipos, ProConta.Facturacion.Contratos.TipoContrato? actual) => null;
}

/// <summary>
/// Facturación dentro del contenedor: una pestaña «Facturas», otra «Facturas programadas» y una por cada factura o
/// programada abierta en el editor (si ya está abierta, se activa).
/// </summary>
public sealed class ModuloFacturacion
{
    private readonly ServiciosFacturacion _s;
    private readonly IAnfitrionPestanas _anfitrion;
    private readonly IDialogosFacturacion _dialogos;
    private readonly Action<int> _abrirFichaTercero;
    private readonly List<EditorFacturaVM> _editores = [];
    private ListadoFacturasVM? _listado;
    private ListadoProgramadasVM? _programadas;
    private ListadoVentasVM? _ventas;
    private RevisionesRentaVM? _revisiones;

    public ModuloFacturacion(ServiciosFacturacion servicios, IAnfitrionPestanas anfitrion, IDialogosFacturacion dialogos, Action<int> abrirFichaTercero)
    {
        _s = servicios;
        _anfitrion = anfitrion;
        _dialogos = dialogos;
        _abrirFichaTercero = abrirFichaTercero;
    }

    /// <summary>
    /// Conceptos sin cuenta de venta para los que ya se contestó «No» a guardar la elegida en una línea: no se vuelve a
    /// preguntar mientras el programa siga abierto (facturacion/pantallas 2026-11-15 14:05).
    /// </summary>
    internal HashSet<int> ConceptosSinOfrecerCuenta { get; } = [];

    /// <summary>Correo común (correo/pantallas): compositor, lotes con resumen y registro. Null, el envío no está disponible.</summary>
    public ProConta.Correo.IEnvioCorreoInteractivo? Correo { get; set; }

    /// <summary>Prepara el correo de una factura validada (PDF, destinatarios y plantilla).</summary>
    public ProConta.Facturacion.Documentos.PreparadorCorreoFacturas? CorreoFacturas { get; set; }

    /// <summary>WhatsApp (integraciones/whatsapp E4): «Enviar por WhatsApp…» de la factura y del contrato. Null, sin WhatsApp activo.</summary>
    public ProConta.UI.Base.Envios.IEnvioWhatsApp? WhatsApp { get; set; }

    /// <summary>Ventas por facturar (facturacion/reservas). Null, la pantalla no está disponible.</summary>
    public ServicioVentas? Ventas { get; set; }

    /// <summary>Importación de reservas de Avaibook. Null, no se ofrece «Importar de Avaibook…».</summary>
    public ImportadorAvaibook? Avaibook { get; set; }

    /// <summary>«Importar ficheros de Avaibook…» (los informes de su web). Null, no se ofrece.</summary>
    public ImportadorFicherosAvaibook? FicherosAvaibook { get; set; }

    /// <summary>
    /// Web de huéspedes (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped): «Copiar enlace de cobro» y «Enviar enlace de cobro al huésped…»
    /// en Ventas por facturar. Null, no se ofrecen.
    /// </summary>
    public ServicioWebHuespedes? WebHuespedes { get; set; }

    /// <summary>Nuki (integraciones/nuki): «Crear el código de acceso» y «Enviar el código de acceso al huésped…»; null, sin esas acciones.</summary>
    public ServicioNuki? Nuki { get; set; }

    /// <summary>Mensajes a huéspedes (facturacion/reservas/mensajes-a-huespedes): la pestaña «Mensajes» de Ventas por facturar; null, no guarda nada.</summary>
    public ServicioMensajesHuespedes? MensajesHuespedes { get; set; }

    /// <summary>Copia de la conversación de Avaibook de las reservas (integraciones/whatsapp E5): «Mensajes de la reserva…». Null, no se ofrece.</summary>
    public ServicioMensajesAvaibook? MensajesAvaibook { get; set; }

    /// <summary>Se han visto mensajes de Avaibook al abrir una reserva: Inicio refresca su bloque.</summary>
    public event Action? MensajesAvaibookVistos;

    /// <summary>
    /// «Mensajes de la reserva…» (integraciones/whatsapp E5): lee de Avaibook la conversación de la reserva (si no puede, enseña lo guardado y lo dice),
    /// la junta con sus WhatsApp por fecha y da por vistos los mensajes del huésped. Desde la ventana se puede pasar a «Enviar WhatsApp…».
    /// </summary>
    public async Task AbrirMensajesReservaAsync(int idVenta)
    {
        if (MensajesAvaibook is not { } m) return;
        try
        {
            if (await m.ReservaAsync(idVenta) is not { } r)
            {
                Dialogos.MostrarErrores("Mensajes de la reserva", [new ProConta.Nucleo.Resultados.Error("Ventas.NoExiste", "La reserva ya no existe.", VentaPorFacturar.RotuloDe(idVenta), null, "Actualiza la pantalla.")]);
                return;
            }
            var conWhatsApp = WhatsApp is { } w0 && await w0.DisponibleAsync();
            var contenido = await LeerMensajesReservaAsync(m, r, conWhatsApp);
            var resumen = $"{r.Titular ?? "Sin titular"} · {r.Piso ?? "sin piso"} · {ProConta.UI.Base.Formato.Formatos.Fecha(r.Entrada)}" +
                (r.Salida is DateTime s ? $" – {ProConta.UI.Base.Formato.Formatos.Fecha(s)}" : "") + (r.Movil is { } mv ? $" · WhatsApp {mv}" : " · sin WhatsApp");
            // Caja de respuesta (propietario 2026-12-28 12:04): por Avaibook si la reserva viene de su API, por WhatsApp si tiene móvil y hay conexión.
            var canales = new List<string>();
            if (!r.Anulada && r.EnAvaibook) canales.Add(LineaMensajeReserva.Avaibook);
            if (!r.Anulada && conWhatsApp && r.Movil is not null) canales.Add(LineaMensajeReserva.WhatsApp);
            var vm = new MensajesReservaVM($"Mensajes de la reserva {r.Rotulo}", resumen, contenido.Lineas, contenido.Avisos, WhatsApp is not null && !r.Anulada)
            {
                Canales = canales,
                Recargar = () => LeerMensajesReservaAsync(m, r, conWhatsApp),
                MotivoSinWhatsApp = WhatsApp is { } w1 && r.Movil is { } movil1 ? () => w1.MotivoSinTextoLibreAsync(movil1) : null,
                Responder = (canal, texto) => canal == LineaMensajeReserva.WhatsApp && WhatsApp is { } w2 && r.Movil is { } movil2
                    ? w2.ResponderAReservaAsync(idVenta, movil2, texto)
                    : m.ResponderAsync(idVenta, texto),
            };
            if (Dialogos.MostrarMensajesReserva(vm)) await EnviarWhatsAppReservaAsync(idVenta);
        }
        catch (Exception ex)
        {
            Dialogos.MostrarErrores("Mensajes de la reserva", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Ventas.ErrorMensajes", "No he podido enseñar los mensajes de la reserva.",
                "Ha fallado la lectura de los mensajes guardados.", "Vuelve a pulsar «Mensajes de la reserva…»; si sigue, copia este mensaje para consultarlo.")]);
        }
    }

    /// <summary>
    /// Lee de Avaibook la conversación de la reserva (si no puede, enseña lo guardado y lo dice), la junta con sus WhatsApp y da por vistos los
    /// mensajes del huésped. Se usa al abrir «Mensajes de la reserva…» y cada minuto mientras está abierta.
    /// </summary>
    private async Task<ContenidoMensajesReserva> LeerMensajesReservaAsync(ServicioMensajesAvaibook m, ReservaMensajes r, bool conWhatsApp)
    {
        var avisos = new List<string>();
        if (r.EnAvaibook)
        {
            var leida = await m.ActualizarReservaAsync(r.Id);
            if (!leida.EsCorrecto) avisos.Add($"No he podido leer Avaibook ahora ({leida.Errores[0].Mensaje}); enseño lo que ya estaba guardado.");
        }
        else avisos.Add("La reserva no viene del API de Avaibook: no tiene conversación allí.");
        // Avaibook da muchos mensajes en HTML: se enseñan en texto plano y los que quedan vacíos no salen.
        var lineas = (await m.MensajesAsync(r.Id)).Select(x => (x, Texto: TextoMensajeAvaibook.Plano(x.Texto))).Where(x => x.Texto.Length > 0)
            .Select(x => new LineaMensajeReserva(x.x.Fecha, LineaMensajeReserva.Avaibook, x.x.DelHuesped, x.Texto,
                x.x.Remitente == MensajeAvaibook.Automatico ? "Automático" : null)).ToList();
        if (conWhatsApp && WhatsApp is { } w)
            lineas.AddRange((await w.MensajesDeReservaAsync(r.Id, r.Movil, r.Entrada, r.Salida ?? r.Entrada))
                .Select(x => new LineaMensajeReserva(x.Fecha, LineaMensajeReserva.WhatsApp, x.DelHuesped, x.Texto, x.Estado)));
        await m.MarcarVistosAsync(r.Id);
        MensajesAvaibookVistos?.Invoke();
        return new ContenidoMensajesReserva(lineas, avisos);
    }

    /// <summary>
    /// «Enviar WhatsApp…» de una reserva (integraciones/whatsapp E5): al móvil de WhatsApp de la reserva (o, si no lo tiene, al teléfono de Avaibook),
    /// texto libre dentro de las 24 horas o el saludo contacto_reserva_llegada con el huésped, el piso, las fechas y la empresa. Devuelve true si se ha enviado.
    /// </summary>
    public async Task<bool> EnviarWhatsAppReservaAsync(int idVenta)
    {
        if (WhatsApp is not { } w || MensajesAvaibook is not { } m) return false;
        if (await m.ReservaAsync(idVenta) is not { } r) return false;
        if (r.Movil is not { } movil)
        {
            Dialogos.MostrarErrores("Enviar WhatsApp", [new ProConta.Nucleo.Resultados.Error("Ventas.SinWhatsApp", $"{r.Rotulo} no tiene móvil para WhatsApp.", r.Rotulo,
                "Ni la ficha tiene «WhatsApp del huésped» ni Avaibook ha dado un teléfono.", "Escribe el móvil con su prefijo en «WhatsApp del huésped» de la ficha, guarda y repite.")]);
            return false;
        }
        var huesped = string.IsNullOrWhiteSpace(r.Titular) ? "huésped" : r.Titular.Trim();
        IReadOnlyList<string> valores = [huesped, r.Piso ?? "", ProConta.UI.Base.Formato.Formatos.Fecha(r.Entrada),
            ProConta.UI.Base.Formato.Formatos.Fecha(r.Salida ?? r.Entrada), _s.RazonSocial];
        return await w.EnviarAReservaAsync(new ProConta.UI.Base.Envios.ReservaEnvio(idVenta, r.Titular ?? r.Rotulo, movil, valores));
    }

    /// <summary>Convierte un HTML en un PDF A4 apaisado («Imprimir planilla…» del planning de reservas). Null, no se ofrece.</summary>
    public Func<string, byte[]>? HtmlAPdfApaisado { get; set; }

    /// <summary>Impuesto turístico de Cataluña (facturacion/reservas/impuesto-turistico). Null, la pantalla no está disponible.</summary>
    public ServicioImpuestoTuristico? ImpuestoTuristico { get; set; }

    /// <summary>Abre Parámetros y tablas en la tabla indicada por su clave («reglasventa», «alojamientosavaibook»…). Null, no se ofrece.</summary>
    public Action<string>? AbrirParametros { get; set; }

    internal ServiciosFacturacion Servicios => _s;
    public IDialogosFacturacion Dialogos => _dialogos;
    internal void Avisar(string texto) => _anfitrion.Avisar(texto);

    /// <summary>Abre (o activa) la pestaña Facturas.</summary>
    public void AbrirListado()
    {
        if (_listado is not null)
        {
            _anfitrion.Activar(_listado);
            _ = _listado.CargarAsync();
            return;
        }
        _listado = new ListadoFacturasVM(this);
        _anfitrion.Abrir(_listado);
        _ = _listado.CargarAsync();
    }

    internal void ListadoCerrado() => _listado = null;

    /// <summary>Abre (o activa) la pestaña Facturas programadas.</summary>
    public void AbrirProgramadas()
    {
        if (_programadas is not null)
        {
            _anfitrion.Activar(_programadas);
            _ = _programadas.CargarAsync();
            return;
        }
        _programadas = new ListadoProgramadasVM(this);
        _anfitrion.Abrir(_programadas);
        _ = _programadas.CargarAsync();
    }

    internal void ProgramadasCerrado() => _programadas = null;

    /// <summary>Abre (o activa) la pestaña «Revisiones IPC/IRAV» (facturacion/contratos 2026-12-04 19:12).</summary>
    public void AbrirRevisiones()
    {
        if (_s.Revisiones is null) return;
        if (_revisiones is not null)
        {
            _anfitrion.Activar(_revisiones);
            _ = _revisiones.CargarAsync();
            return;
        }
        _revisiones = new RevisionesRentaVM(this);
        _anfitrion.Abrir(_revisiones);
        _ = _revisiones.CargarAsync();
    }

    internal void RevisionesCerrado() => _revisiones = null;

    // ---------- remesas SEPA (facturacion/remesas-sepa) ----------

    private RemesasSepaVM? _remesasSepa;

    /// <summary>Remesas de recibos domiciliados SEPA. Null, la pantalla no está disponible.</summary>
    public ProConta.Facturacion.RemesasSepa.ServicioRemesasSepa? RemesasSepa { get; set; }

    /// <summary>Mandatos SEPA guardados por cliente y empresa (para «Cargar mandatos…»).</summary>
    public RepositorioMandatosSepa? MandatosSepa { get; set; }

    /// <summary>Abre (o activa) la pestaña «Remesas SEPA», en «Nueva remesa».</summary>
    public void AbrirRemesasSepa()
    {
        if (RemesasSepa is null) return;
        if (_remesasSepa is not null)
        {
            _anfitrion.Activar(_remesasSepa);
            return;
        }
        _remesasSepa = new RemesasSepaVM(this, RemesasSepa, MandatosSepa);
        _anfitrion.Abrir(_remesasSepa);
        _ = _remesasSepa.PrepararAsync();
    }

    internal void RemesasSepaCerrado() => _remesasSepa = null;

    // ---------- contratos de alquiler (facturacion/contratos) ----------

    private ListadoContratosVM? _contratos;
    private readonly List<FichaContratoVM> _fichasContrato = [];

    /// <summary>Contratos de alquiler. Null, la pantalla no está disponible.</summary>
    public ProConta.Facturacion.Contratos.ServicioContratos? Contratos { get; set; }

    /// <summary>Abre la ficha de un activo (para completar los datos del inmueble que le faltan a un contrato). Null, no se ofrece.</summary>
    public Action<int, string?>? AbrirActivo { get; set; }

    /// <summary>Apartado «Tareas» de un contrato (su Id y su código), con su número en la pestaña (docs/tareas.md). Null, no se ofrece.</summary>
    public Func<int, string, System.Windows.FrameworkElement>? TareasDeContrato { get; set; }

    /// <summary>
    /// Panel Documentos de un contrato (generar-contratos-a-partir-de-pdf 2026-12-28): id y rótulo del contrato, id y nombre de su activo (o null).
    /// Junta los documentos del contrato y los de su activo; lo que se añade queda vinculado a los dos. Lo pone el programa con el gestor documental.
    /// </summary>
    /// La segunda pieza es la vista previa del documento elegido, que la ficha enseña a la derecha.
    public Func<int, string, int?, string?, (System.Windows.FrameworkElement Panel, System.Windows.FrameworkElement Previa)>? DocumentosDeContrato { get; set; }

    /// <summary>Abre (o activa) la pestaña Contratos.</summary>
    public void AbrirContratos()
    {
        if (Contratos is null) return;
        if (_contratos is not null)
        {
            _anfitrion.Activar(_contratos);
            _ = _contratos.CargarAsync();
            return;
        }
        _contratos = new ListadoContratosVM(this, Contratos);
        _anfitrion.Abrir(_contratos);
        _ = _contratos.CargarAsync();
    }

    internal void ContratosCerrado() => _contratos = null;

    /// <summary>Abre un contrato nuevo sin guardar (de vivienda; el tipo se cambia en la ficha).</summary>
    public void NuevoContrato()
    {
        if (Contratos is null) return;
        var ficha = new FichaContratoVM(this, Contratos);
        _fichasContrato.Add(ficha);
        _anfitrion.Abrir(ficha);
        _ = ficha.NuevoAsync();
    }

    /// <summary>Abre la ficha de un contrato (o activa su pestaña si ya está abierta).</summary>
    public void AbrirContrato(int id)
    {
        if (Contratos is null) return;
        if (_fichasContrato.FirstOrDefault(f => f.Id == id) is { } abierta)
        {
            _anfitrion.Activar(abierta);
            return;
        }
        var ficha = new FichaContratoVM(this, Contratos);
        _fichasContrato.Add(ficha);
        _anfitrion.Abrir(ficha);
        _ = ficha.CargarAsync(id);
    }

    /// <summary>«Certificado de empadronamiento…» del listado de Contratos: abre la ficha del contrato y su menú del certificado.</summary>
    public async void CertificadoEmpadronamientoContrato(int id)
    {
        if (Contratos is null) return;
        var ficha = _fichasContrato.FirstOrDefault(f => f.Id == id);
        if (ficha is null)
        {
            ficha = new FichaContratoVM(this, Contratos);
            _fichasContrato.Add(ficha);
            _anfitrion.Abrir(ficha);
            await ficha.CargarAsync(id);
        }
        else _anfitrion.Activar(ficha);
        await ficha.CertificadoEmpadronamientoAsync();
    }

    /// <summary>Abre el acuerdo de baja de un contrato: el que ya tenga o uno nuevo sin guardar (facturacion/contratos/baja-de-contrato).</summary>
    public async void DarDeBajaContrato(int idContrato)
    {
        if (Contratos is null) return;
        try
        {
            if (await Contratos.AcuerdoDeBajaAsync(idContrato) is int ya) { AbrirContrato(ya); return; }
        }
        catch (ProConta.Datos.Persistencia.ExcepcionDatos ex)
        {
            Dialogos.MostrarErrores("No he podido abrir la baja del contrato", [ex.Error]);
            return;
        }
        var ficha = new FichaContratoVM(this, Contratos);
        _fichasContrato.Add(ficha);
        _anfitrion.Abrir(ficha);
        _ = ficha.BajaDeAsync(idContrato);
    }

    internal void FichaContratoCerrada(FichaContratoVM ficha) => _fichasContrato.Remove(ficha);

    internal void ContratoGuardado(FichaContratoVM ficha, bool eraNuevo) => _ = _contratos?.CargarAsync(ficha.Id);

    internal void ContratoEliminado(int id)
    {
        foreach (var f in _fichasContrato.Where(f => f.Id == id).ToList()) { _fichasContrato.Remove(f); _anfitrion.Cerrar(f); }
    }

    /// <summary>Ha cambiado alguna revisión (o los precios de una programada por ella): se refrescan las pantallas abiertas.</summary>
    internal void RevisionesCambiadas()
    {
        _ = _revisiones?.CargarAsync(preparar: false);
        _ = _programadas?.CargarAsync();
        foreach (var e in _editores.Where(e => e.IdProgramada > 0 && !e.TieneCambios).ToList()) _ = e.CargarProgramadaAsync(e.IdProgramada);
        RevisionesActualizadas?.Invoke();
    }

    /// <summary>Avisa a Inicio de que han cambiado las revisiones, para que refresque su tarjeta.</summary>
    public event Action? RevisionesActualizadas;

    /// <summary>Abre (o activa) la pestaña Ventas por facturar.</summary>
    public void AbrirVentas()
    {
        if (Ventas is null) return;
        if (_ventas is not null)
        {
            _anfitrion.Activar(_ventas);
            if (!_ventas.TieneCambios) _ = _ventas.CargarAsync();
            return;
        }
        _ventas = new ListadoVentasVM(this, Ventas);
        _anfitrion.Abrir(_ventas);
        _ = _ventas.CargarAsync();
    }

    /// <summary>
    /// Abre (o activa) Ventas por facturar con las pendientes de todos los ejercicios: lo que cuenta el aviso de Inicio de facturar
    /// las ventas pendientes antes de un cambio de tipo de IVA (pantalla-de-inicio 2026-12-13), que no mira el ejercicio.
    /// </summary>
    public void AbrirVentasPendientes()
    {
        AbrirVentas();
        _ventas?.MostrarPendientesDeTodosLosEjercicios();
    }

    /// <summary>Abre Ventas por facturar en la pestaña «Cerraduras» (avisos de las cerraduras Nuki en Inicio, integraciones/nuki/gestion-cerraduras).</summary>
    public void AbrirCerradurasNuki()
    {
        AbrirVentas();
        if (_ventas is not null) _ventas.Pestana = ListadoVentasVM.PestanaCerraduras;
    }

    internal void VentasCerrado() => _ventas = null;

    /// <summary>Abre Ventas por facturar con las ventas sin número de personas de todos los ejercicios (aviso del impuesto turístico).</summary>
    public void AbrirVentasSinPersonas()
    {
        AbrirVentas();
        _ventas?.MostrarSinPersonas();
    }

    /// <summary>Si la pestaña Ventas por facturar está abierta, la vuelve a leer (tras importar ficheros desde el informe del impuesto).</summary>
    internal void RefrescarVentas()
    {
        if (_ventas is { TieneCambios: false }) _ = _ventas.CargarAsync();
    }

    private ImpuestoTuristicoVM? _impuesto;

    /// <summary>Abre (o activa) Ventas › Impuesto turístico; con <paramref name="semestre"/>, en ese semestre.</summary>
    public void AbrirImpuestoTuristico(SemestreTuristico? semestre = null)
    {
        if (ImpuestoTuristico is null) return;
        if (_impuesto is null)
        {
            _impuesto = new ImpuestoTuristicoVM(this, ImpuestoTuristico);
            _anfitrion.Abrir(_impuesto);
        }
        else _anfitrion.Activar(_impuesto);
        _ = _impuesto.CargarAsync(semestre);
    }

    internal void ImpuestoTuristicoCerrado() => _impuesto = null;

    /// <summary>Avisa a Inicio de que ha cambiado el impuesto turístico (marcado como presentado), para que refresque su agenda.</summary>
    public event Action? ImpuestoTuristicoActualizado;

    internal void ImpuestoTuristicoCambiado() => ImpuestoTuristicoActualizado?.Invoke();

    /// <summary>«Ver sus facturas»: abre Facturas filtrada por la programada.</summary>
    internal void VerFacturasDeProgramada(int idProgramada)
    {
        AbrirListado();
        _listado!.FiltrarPorProgramada(idProgramada);
    }

    /// <summary>
    /// Abre Facturas con solo las facturas recién creadas por un lote de programadas o por «Facturar todo» de ventas
    /// (facturacion/pantallas 2026-11-15), para revisarlas, validarlas y enviarlas sin buscarlas.
    /// </summary>
    internal void VerFacturasCreadas(string rotulo, IReadOnlySet<int> idsFactura)
    {
        AbrirListado();
        _listado!.FiltrarPorConjunto(rotulo, idsFactura);
    }

    /// <summary>Abre una factura en el editor (borrador editable o validada en solo lectura).</summary>
    public void AbrirFactura(int idFactura)
    {
        if (_editores.FirstOrDefault(e => e.IdFactura == idFactura) is { } abierto)
        {
            _anfitrion.Activar(abierto);
            return;
        }
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        _ = editor.CargarAsync(idFactura);
    }

    /// <summary>Abre un borrador nuevo sin guardar con el cliente ya puesto (desde la ficha del tercero).</summary>
    public void NuevaFactura(int idCliente)
    {
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        _ = editor.NuevaAsync(idCliente: idCliente);
    }

    /// <summary>Abre una programada nueva sin guardar con el cliente ya puesto (desde la ficha del tercero).</summary>
    public void NuevaProgramada(int idCliente)
    {
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        _ = editor.NuevaProgramadaAsync(idCliente: idCliente);
    }

    /// <summary>
    /// «Ver en Facturas…» de la ficha del tercero: abre Facturas con solo las facturas del cliente en el ejercicio de trabajo.
    /// </summary>
    internal async Task VerFacturasDeClienteAsync(int idCliente, string nombre)
    {
        var filas = await _s.Consulta.ListarAsync(_s.Trabajo.IdSociedadEjercicio, idCliente);
        VerFacturasCreadas($"Solo las facturas de {nombre} en {_s.Trabajo.Ejercicio}: {ProConta.UI.Base.Formato.Formatos.Plural(filas.Count, "factura", "facturas")}",
            filas.Select(f => f.IdFactura).ToHashSet());
    }

    // ---------- pestaña Ventas de la ficha del tercero (terceros/pantallas 2026-12-01) ----------

    private readonly List<WeakReference<VentasTerceroVM>> _ventasTerceros = [];

    /// <summary>
    /// Contenido de la pestaña Ventas de la ficha de un tercero: sus programadas y sus facturas en la sociedad de trabajo, con
    /// las acciones de Facturas y Facturas programadas. Se refresca cuando cambia una factura o una programada.
    /// </summary>
    public async Task<object?> CrearVentasTerceroAsync(int idTercero, string nombre)
    {
        if (await VentasTerceroVM.CrearAsync(this, idTercero, nombre) is not { } vm) return null;
        _ventasTerceros.RemoveAll(w => !w.TryGetTarget(out _));
        _ventasTerceros.Add(new WeakReference<VentasTerceroVM>(vm));
        return new Vistas.VistaVentasTercero { DataContext = vm };
    }

    // ---------- pestaña Cobros de la ficha del tercero (facturacion/cobros-cliente 2026-12-13) ----------

    private readonly List<WeakReference<CobrosTerceroVM>> _cobrosTerceros = [];

    /// <summary>Lecturas y acciones de fuera de facturación que necesita la pestaña Cobros. Null, la pestaña no está disponible.</summary>
    public AccesosCobrosCliente? Cobros { get; set; }

    /// <summary>
    /// Contenido de la pestaña Cobros de la ficha de un tercero: los movimientos del banco del cliente que no son de remesa y sus recibos SEPA
    /// en la sociedad de trabajo. Null si el tercero no es cliente o la pestaña no está disponible.
    /// </summary>
    public async Task<object?> CrearCobrosTerceroAsync(int idTercero, string nombre)
    {
        if (Cobros is not { } accesos || await CobrosTerceroVM.CrearAsync(this, accesos, idTercero) is not { } vm) return null;
        _cobrosTerceros.RemoveAll(w => !w.TryGetTarget(out _));
        _cobrosTerceros.Add(new WeakReference<CobrosTerceroVM>(vm));
        return new Vistas.VistaCobrosTercero { DataContext = vm };
    }

    /// <summary>Una acción de la pestaña Cobros ha cambiado el cobro de facturas: se vuelven a leer las pestañas Ventas y Cobros abiertas.</summary>
    internal void FacturasCobrosCambiados()
    {
        RefrescarVentasTerceros();
        foreach (var w in _cobrosTerceros.ToList())
            if (w.TryGetTarget(out var vm)) _ = vm.RecargarAsync();
            else _cobrosTerceros.Remove(w);
    }

    private void RefrescarVentasTerceros()
    {
        foreach (var w in _ventasTerceros.ToList())
            if (w.TryGetTarget(out var vm)) _ = vm.RecargarAsync();
            else _ventasTerceros.Remove(w);
    }

    /// <summary>Abre un borrador nuevo sin guardar.</summary>
    public void NuevaFactura()
    {
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        // Lo primero de una factura nueva es su cliente: el buscador se abre solo (facturacion/pantallas 2026-11-15).
        _ = editor.NuevaAsync(buscarCliente: true);
    }

    /// <summary>Abre una programada en el editor (o activa su pestaña si ya está abierta).</summary>
    public void AbrirProgramada(int idProgramada)
    {
        if (_editores.FirstOrDefault(e => e.IdProgramada == idProgramada) is { } abierto)
        {
            _anfitrion.Activar(abierto);
            return;
        }
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        _ = editor.CargarProgramadaAsync(idProgramada);
    }

    /// <summary>Abre una programada nueva sin guardar (la casilla «Periódica» ya marcada).</summary>
    public void NuevaProgramada()
    {
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        _ = editor.NuevaProgramadaAsync();
    }

    /// <summary>«Programar…»: abre una programada nueva sin guardar con el contenido de la factura.</summary>
    public void ProgramarDesde(int idFactura)
    {
        var editor = new EditorFacturaVM(this);
        _editores.Add(editor);
        _anfitrion.Abrir(editor);
        _ = editor.NuevaProgramadaAsync(idFactura);
    }

    internal void EditorCerrado(EditorFacturaVM editor) => _editores.Remove(editor);

    internal void CerrarEditor(EditorFacturaVM editor)
    {
        _editores.Remove(editor);
        _anfitrion.Cerrar(editor);
    }

    /// <summary>La factura se ha eliminado desde un listado: se cierra su ficha si estaba abierta (salvo que tenga cambios sin guardar).</summary>
    internal void FacturaEliminada(int idFactura)
    {
        foreach (var e in _editores.Where(e => e.IdFactura == idFactura && !e.TieneCambios).ToList()) CerrarEditor(e);
    }

    /// <summary>El editor guardó, validó o borró: el listado se refresca si está abierto.</summary>
    internal void FacturaCambiada(int? idActiva = null)
    {
        _ = _listado?.CargarAsync(idActiva);
        RefrescarVentasTerceros();
        // Borrar o validar un borrador cambia el estado de sus ventas por facturar.
        if (_ventas is { TieneCambios: false } v) _ = v.CargarAsync();
    }

    /// <summary>El editor guardó o borró una programada: su listado se refresca si está abierto.</summary>
    internal void ProgramadaCambiada(int? idProgramada = null)
    {
        _ = _programadas?.CargarAsync(idProgramada);
        _ = _revisiones?.CargarAsync();
        RefrescarVentasTerceros();
    }

    internal void VolverAlListado()
    {
        if (_listado is null) AbrirListado();
        else _anfitrion.Activar(_listado);
    }

    internal void VolverAProgramadas()
    {
        if (_programadas is null) AbrirProgramadas();
        else _anfitrion.Activar(_programadas);
    }

    internal void AbrirFichaTercero(int idTercero) => _abrirFichaTercero(idTercero);

    /// <summary>
    /// Envía por correo facturas validadas (facturacion/pantallas 2026-11-10 19:40): con una abre el compositor con su PDF, la
    /// plantilla y los destinatarios del cliente; con varias, las envía en un lote sin abrir ventanas y muestra el resumen.
    /// </summary>
    /// <param name="agrupar">
    /// «Enviar por correo…» del listado (facturacion/pantallas 2026-12-02 19:34): si varias facturas van todas a los mismos emails,
    /// abre un solo correo con todos los PDF; si no, se envían una a una como siempre. Las programadas no agrupan.
    /// </param>
    /// <summary>Error explicado para un fallo inesperado al enviar facturas por correo (el texto técnico va al detalle).</summary>
    internal static ProConta.Nucleo.Resultados.Error ErrorEnvioCorreo(Exception ex, string mensaje) =>
        ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Correo.EnvioFallido", mensaje,
            ex switch
            {
                System.Net.Http.HttpRequestException or System.Net.Sockets.SocketException or TaskCanceledException or TimeoutException =>
                    "No hay conexión con el servidor de correo o no ha contestado a tiempo.",
                System.IO.IOException => "No he podido leer el PDF de alguna factura: está abierto en otro programa o se ha movido.",
                UnauthorizedAccessException => "No tienes permiso para leer el PDF de alguna factura en la carpeta de documentos.",
                _ => "Ha fallado algo inesperado al preparar o enviar el correo.",
            },
            "Lo que ya se hubiera enviado consta en Correo › Correo enviado: revísalo antes de repetir. Si se repite, prueba la cuenta en Configuración › Parámetros y tablas › Correo › Cuenta de correo.");

    internal async Task EnviarPorCorreoAsync(IReadOnlyList<(int IdFactura, string Rotulo)> facturas, string descripcionLote, bool agrupar = false)
    {
        if (Correo is null || CorreoFacturas is null || facturas.Count == 0) return;
        var preparadas = new Dictionary<int, ProConta.Nucleo.Resultados.Resultado<CorreoFacturaPreparado>>();
        if (agrupar && facturas.Count > 1)
        {
            foreach (var f in facturas) preparadas[f.IdFactura] = await CorreoFacturas.PrepararAsync(f.IdFactura, _s.Actor);
            if (preparadas.Values.All(r => r.EsCorrecto) && PreparadorCorreoFacturas.Conjunto(facturas.Select(f => preparadas[f.IdFactura].Valor).ToList()) is { } conjunto)
            {
                await Correo.ComponerAsync(conjunto);
                return;
            }
        }
        if (facturas.Count == 1)
        {
            var r = await CorreoFacturas.PrepararAsync(facturas[0].IdFactura, _s.Actor);
            if (!r.EsCorrecto)
            {
                _dialogos.MostrarErrores($"No puedo preparar el correo de {facturas[0].Rotulo}", r.Errores);
                return;
            }
            var aviso = r.Valor.AvisoDestinatarios is { } e ? e.Mensaje + (e.AccionCorrectora is { } c ? " " + c : "") : null;
            await Correo.ComponerAsync(r.Valor.Mensaje, aviso);
            return;
        }
        var lote = facturas.Select(f => new ProConta.Correo.PreparacionLote(f.Rotulo, async () =>
        {
            var r = preparadas.TryGetValue(f.IdFactura, out var yaPreparada) ? yaPreparada : await CorreoFacturas.PrepararAsync(f.IdFactura, _s.Actor);
            if (!r.EsCorrecto) return ProConta.Nucleo.Resultados.Resultado<ProConta.Correo.MensajeNuevo>.Fallo(r.Errores);
            // En un lote no hay compositor: sin destinatarios elegibles, la factura queda sin enviar con su motivo.
            if (r.Valor.AvisoDestinatarios is { } aviso && r.Valor.Mensaje.Destinatarios.Count == 0)
                return ProConta.Nucleo.Resultados.Resultado<ProConta.Correo.MensajeNuevo>.Fallo(aviso);
            return ProConta.Nucleo.Resultados.Resultado<ProConta.Correo.MensajeNuevo>.Correcto(r.Valor.Mensaje);
        })).ToList();
        await Correo.EnviarLoteAsync(_s.Trabajo.IdSociedadEjercicio, descripcionLote, "Facturas", lote);
    }

    /// <summary>
    /// «Enviar por WhatsApp…» de una factura validada y aceptada (integraciones/whatsapp E4): el PDF archivado va en la cabecera de una plantilla
    /// con documento, al móvil con la casilla WhatsApp del cliente. Devuelve true si se ha enviado.
    /// </summary>
    internal async Task<bool> EnviarPorWhatsAppAsync(int idFactura, Actor actor)
    {
        if (WhatsApp is null) return false;
        var f = await _s.Facturas.ObtenerAsync(idFactura);
        var rotulo = FacturaVenta.RotuloBorrador(idFactura);
        if (f is null) { _dialogos.MostrarErrores("Enviar por WhatsApp", [new ProConta.Nucleo.Resultados.Error("Facturas.NoExiste", "La factura ya no existe.", rotulo, null, "Actualiza el listado.")]); return false; }
        if (f.NumeroFactura is null || f.Estado == EstadoFactura.PendienteValidar)
        {
            _dialogos.MostrarErrores("Enviar por WhatsApp", [new ProConta.Nucleo.Resultados.Error("WhatsApp.FacturaNoEnviable",
                f.NumeroFactura is null ? $"{f.Rotulo} es un borrador: solo se envían facturas validadas." : $"{f.NumeroFactura} aún no la ha aceptado la AEAT.", f.Rotulo,
                f.NumeroFactura is null ? null : "Sin la aceptación no tiene QR ni validez fiscal y no se entrega al cliente.",
                f.NumeroFactura is null ? "Valídala con «Validar…» y vuelve a enviarla." : "Pulsa «Enviar a VeriFactu» y, cuando la acepte, vuelve a enviarla.")]);
            return false;
        }
        var tercero = f.IdCliente is int idCliente ? await _s.Facturas.TerceroDeClienteAsync(idCliente) : null;
        if (tercero is null)
        {
            _dialogos.MostrarErrores("Enviar por WhatsApp", [new ProConta.Nucleo.Resultados.Error("WhatsApp.SinTercero", $"El cliente de {f.Rotulo} no tiene ficha de tercero.", f.Rotulo,
                "El WhatsApp va a los móviles de la ficha del tercero que tienen la casilla WhatsApp.", "Elige en la factura un cliente con ficha de tercero.")]);
            return false;
        }
        var pdf = await _s.Pdf.ObtenerAsync(idFactura, actor);
        if (!pdf.EsCorrecto) { _dialogos.MostrarErrores($"No puedo preparar el PDF de {f.Rotulo}", pdf.Errores); return false; }
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        var importe = f.Totales.ImporteTotal.Valor.ToString("#,##0.00", es) + " €";
        var fecha = f.FechaFactura?.ToString("dd/MM/yyyy", es) ?? "";
        var empresa = string.IsNullOrWhiteSpace(f.NombreEmisor) ? _s.RazonSocial : f.NombreEmisor!;
        return await WhatsApp.EnviarDocumentoAsync(new ProConta.UI.Base.Envios.DocumentoEnvio(tercero.IdTercero, f.Cliente.NombreVisible, pdf.Valor.Ruta,
            $"Factura {string.Concat(f.NumeroFactura.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '-' : c))}.pdf", $"la factura {f.NumeroFactura}", "Factura", idFactura)
        {
            Sugerencias = new Dictionary<string, string>
            {
                ["nombre"] = f.Cliente.NombreVisible, ["cliente"] = f.Cliente.NombreVisible, ["numero"] = f.NumeroFactura, ["factura"] = f.NumeroFactura,
                ["numero_factura"] = f.NumeroFactura, ["importe"] = importe, ["total"] = importe, ["fecha"] = fecha, ["fecha_factura"] = fecha, ["empresa"] = empresa,
            },
        });
    }
}
