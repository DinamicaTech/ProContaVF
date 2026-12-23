using ProConta.Compras.Facturas;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Servicios que usan las pantallas de compras, ya ligados a la sociedad y el ejercicio de trabajo. <c>TiposIva</c>: los tipos
/// de IVA 1 a 4 del ejercicio (organizacion/sociedades-ejercicios), para el desplegable de la ficha. <c>FormasPago</c>: el
/// catálogo de formas de pago (organizacion/formas-pago). <c>TiposRetencion</c>: los tipos de retención vigentes.
/// <c>TextosClave</c>: los textos clave de compras de la empresa. <c>AltaProveedor</c>: el alta de proveedor desde la factura.
/// <c>Contabilizador</c>: exportar, re-exportar y deshacer la exportación, como <c>Operador</c>. <c>Recurrentes</c>: Facturas recurrentes pendientes
/// (compras/facturas-recurrentes-pendientes).
/// <c>PendientesBanco</c>: Facturas pendientes desde el banco (compras/facturas-pendientes-desde-banco).
/// <c>FacturasCorreo</c>: Facturas en el correo (integraciones/eudora-quickmail).
/// <c>Activos</c>: el asistente de «¿Es activo?» de la ficha (activos/alta-desde-compra).
/// <c>Comisiones</c>: Ventas › «Compensar comisiones» (facturacion/reservas/compensacion-comision/pantalla).
/// </summary>
public sealed record ServiciosCompras(
    ServicioFacturasCompra Facturas,
    ICatalogoCuentas Cuentas,
    ICatalogoCentrosCoste CentrosCoste,
    ContextoSociedadEjercicio Trabajo,
    string RazonSocial,
    Func<Task<bool>> PuedeEditar,
    Func<Task<IReadOnlyList<decimal>>>? TiposIva = null,
    Func<Task<IReadOnlyList<(byte Id, string Descripcion)>>>? FormasPago = null,
    Func<Task<IReadOnlyList<TipoRetencionCompra>>>? TiposRetencion = null,
    CatalogoTextosClaveCompra? TextosClave = null,
    ProConta.Compras.Proveedores.ServicioAltaProveedorCompra? AltaProveedor = null,
    ContabilizadorCompras? Contabilizador = null,
    ProConta.Nucleo.Auditoria.Actor? Operador = null,
    Func<Task>? ComprobarTrimestre = null,
    ProConta.Contabilidad.Asientos.IAsientosBancoEnlazados? AsientosBanco = null,
    ProConta.Compras.Recurrentes.ServicioFacturasRecurrentes? Recurrentes = null,
    AccesosPendientesBanco? PendientesBanco = null,
    AccesosFacturasCorreo? FacturasCorreo = null,
    ProConta.Activos.Gestion.ServicioActivos? Activos = null,
    AccesosCompensacionComisiones? Comisiones = null);

/// <summary>Diálogos de compras (en la vista, para que los modelos de vista se prueben sin ventanas).</summary>
/// <summary>
/// Ventana de compras que no bloquea ProContaVF (compras/pantallas 2026-12-23 08:15): «Añadir texto clave» y el alta del proveedor. Mientras
/// está abierta, Facturas de compra bloquea la lista y la ficha y le pasa lo que se selecciona en el visor del PDF o en su ruta.
/// </summary>
public sealed class VentanaFlotante(Task<bool> cerrada, Action<string> recibir, Action cerrar)
{
    /// <summary>Termina al cerrarse la ventana: true si se aceptó (guardado o dado de alta).</summary>
    public Task<bool> Cerrada => cerrada;

    /// <summary>Texto seleccionado en el PDF o en su ruta: la ventana se pone delante y lo escribe en su campo (vacío: solo se pone delante).</summary>
    public void Recibir(string texto) => recibir(texto);

    /// <summary>Cierra la ventana sin aceptar (por ejemplo, al cerrar la pestaña).</summary>
    public void Cerrar() => cerrar();

    /// <summary>Ventana que ya se ha cerrado (la que se abrió modal).</summary>
    public static VentanaFlotante Terminada(bool aceptada) => new(Task.FromResult(aceptada), _ => { }, () => { });
}

public interface IDialogosCompras : IDialogosBase
{
    /// <summary>Abre un fichero o una carpeta con el programa predeterminado de Windows; si no puede, lo explica.</summary>
    void Abrir(string ruta);

    /// <summary>Copia el texto al portapapeles; false si Windows no lo deja.</summary>
    bool Copiar(string texto);

    /// <summary>«Separar facturas»: página en la que empieza la segunda factura y su nombre de fichero; null si se cancela.</summary>
    (int Pagina, string Nombre)? PedirSeparacion(string fichero, string nombrePropuesto);

    /// <summary>
    /// «Cambiar carpeta…» (compras/pantallas 2026-12-12): carpeta relativa a la carpeta de compras del ejercicio a la que mover el PDF de
    /// <paramref name="facturas"/> facturas, empezando por <paramref name="actual"/> y proponiendo las <paramref name="existentes"/>.
    /// <paramref name="validar"/> devuelve el error que se enseña o null. Null si se cancela.
    /// </summary>
    string? PedirCarpetaPdf(string actual, IReadOnlyList<string> existentes, int facturas, Func<string, string?> validar);

    /// <summary>
    /// «Cambiar nombre de carpeta…» (compras/pantallas 2026-12-12): nombre nuevo de la carpeta <paramref name="ruta"/> (relativa, para enseñarla),
    /// que ahora se llama <paramref name="actual"/>. <paramref name="validar"/> devuelve el error que se enseña o null. Null si se cancela.
    /// </summary>
    string? PedirNombreCarpeta(string actual, string ruta, Func<string, string?> validar);

    /// <summary>
    /// Una factura de compra de otro ejercicio en solo lectura, con su PDF, en una ventana no modal (compras/factura-compra 2026-12-16): para comparar
    /// una posible duplicada sin cambiar de ejercicio.
    /// </summary>
    void VerFactura(FacturaSoloLecturaVM factura);

    /// <summary>Buscador de cuentas común (contabilidad/cuenta-contable): la cuenta elegida o creada, o null si se cancela.</summary>
    ProConta.Contabilidad.Cuentas.CuentaContable? ElegirCuenta(ProConta.Contabilidad.UI.BuscadorCuentasVM buscador, string titulo);

    /// <summary>
    /// Buscador de proveedores de la ficha (compras/pantallas 2026-11-25): los proveedores de la empresa filtrados por
    /// razón social, nombre comercial o NIF, empezando con <paramref name="texto"/>; el elegido, o null si se cancela.
    /// </summary>
    ProConta.Compras.Facturas.ProveedorFicha? ElegirProveedor(IReadOnlyList<ProConta.Compras.Facturas.ProveedorFicha> proveedores, string texto);

    /// <summary>
    /// «Añadir texto clave…»: pide el texto y qué asigna (la cuenta, el centro, el abreviado o varios, de los que se dan) y lo guarda con
    /// <paramref name="guardar"/>, que devuelve el error que se enseña en el diálogo o null. True si se guardó.
    /// </summary>
    /// <param name="textoInicial">Texto ya escrito (el seleccionado en el PDF o en su ruta).</param>
    /// <param name="proveedor">Nombre del proveedor de la factura: el texto clave será suyo.</param>
    /// <param name="soloCampo">«cuenta», «centro» o «abreviado»: solo esa casilla marcada (la del campo con el foco); null, todas las que tienen valor.</param>
    /// <remarks>
    /// No es modal (compras/pantallas 2026-12-23 08:15): flota sobre ProContaVF y su tarea termina al cerrarse, con true si se guardó; lo que se
    /// le da con <see cref="VentanaFlotante.Recibir"/> (lo seleccionado en el PDF o en su ruta) se escribe en el cuadro del texto clave. Abierta
    /// desde otra ventana modal (la lista «Textos clave de …»), es modal y la tarea ya está terminada al volver.
    /// </remarks>
    VentanaFlotante PedirTextoClave(string proveedor, string? cuenta, string? centro, string? abreviado, Func<string, bool, bool, bool, Task<string?>> guardar, string? textoInicial = null, string? soloCampo = null);

    /// <summary>
    /// «Textos clave (n)» de la ficha (compras/pantallas 2026-12-22): la ventana con los textos clave del proveedor; resalta los que coinciden con
    /// el PDF de la factura. Doble clic o «Cambiar…» llama a <paramref name="cambiar"/> (true si se guardó), «Eliminar» a <paramref name="eliminar"/>
    /// (el error que se enseña, o null) y «Nuevo…» a <paramref name="nuevo"/>; después de cada uno vuelve a pedir la lista con <paramref name="cargar"/>.
    /// </summary>
    void VerTextosClaveProveedor(string proveedor, Func<Task<List<(ProConta.Compras.Facturas.TextoClaveCompra Texto, bool Coincide)>>> cargar,
        Func<ProConta.Compras.Facturas.TextoClaveCompra, bool> cambiar, Func<ProConta.Compras.Facturas.TextoClaveCompra, Task<string?>> eliminar, Func<Task> nuevo);

    /// <summary>
    /// Cambia un texto clave del proveedor: el texto, el código de la cuenta de gasto, el centro de coste (de <paramref name="centros"/>) y el
    /// concepto abreviado; <paramref name="guardar"/> devuelve el error que se enseña en el diálogo o null. True si se guardó.
    /// </summary>
    bool EditarTextoClave(string proveedor, ProConta.Compras.Facturas.TextoClaveCompra texto, IReadOnlyList<(int Id, string Texto)> centros,
        Func<string, string?, int?, string?, Task<string?>> guardar);

    /// <summary>Nombre comercial del proveedor (compras/pantallas 2026-11-07 20:10): lo guarda con <paramref name="guardar"/>, que devuelve el error o null. True si se guardó.</summary>
    bool PedirNombreComercial(string razonSocial, string? actual, Func<string, Task<string?>> guardar);

    /// <summary>
    /// Alta de proveedor: formulario con el NIF, la razón social y la zona fiscal obligatorios y el nombre comercial, la dirección, el código
    /// postal, el teléfono y el email opcionales. <paramref name="motivo"/>: de dónde sale la razón social o por qué no se confirmó. Con
    /// <paramref name="urlEInforma"/>, un botón «Buscar en eInforma» la abre en el navegador. <paramref name="guardar"/> da de alta y devuelve
    /// el error que se enseña o null. Modal: true si se dio de alta.
    /// </summary>
    /// <remarks><paramref name="textoCuenta"/>: qué cuenta se le crea; null, el texto de siempre (acreedor 410, cambiable al exportar).</remarks>
    bool PedirDatosProveedor(ProConta.Compras.Proveedores.DatosAltaProveedor propuesta, string? motivo, string? urlEInforma,
        Func<ProConta.Compras.Proveedores.DatosAltaProveedor, Task<string?>> guardar, string? textoCuenta = null);

    /// <summary>
    /// El mismo alta de proveedor sin ser modal (compras/pantallas 2026-12-23 08:15), para Facturas de compra: flota sobre ProContaVF y su
    /// tarea termina al cerrarse, con true si se dio de alta. Lo que se le da con <see cref="VentanaFlotante.Recibir"/> (lo seleccionado en
    /// el PDF o en su ruta) se escribe en el último campo de texto que tuvo el cursor. Abierta desde otra ventana modal, es modal.
    /// </summary>
    VentanaFlotante AbrirDatosProveedor(ProConta.Compras.Proveedores.DatosAltaProveedor propuesta, string? motivo, string? urlEInforma,
        Func<ProConta.Compras.Proveedores.DatosAltaProveedor, Task<string?>> guardar, string? textoCuenta = null);

    /// <summary>
    /// Descuadre de más de 0,03 € al exportar (compras/factura-compra/contabilizacion 2026-10-29 21:05): explica cuánto
    /// falta y pide el motivo del ajuste manual a la cuenta de redondeo. Null si se cancela.
    /// </summary>
    string? PedirMotivoAjuste(string explicacion);

    /// <summary>
    /// «No necesita factura…» (compras/facturas-pendientes-desde-banco P4 A): si vale solo para las <paramref name="lineas"/> seleccionadas o para todo lo
    /// del emisor (<paramref name="emisor"/>; null, no se puede hacer regla) y el motivo, de <paramref name="motivos"/>. Null si se cancela.
    /// </summary>
    (bool TodoElEmisor, string Motivo)? PedirNoNecesitaFactura(int lineas, string? emisor, IReadOnlyList<string> motivos, string motivoPropuesto);

    /// <summary>«Reglas aprendidas…»: la lista de reglas con «Quitar» en cada una; <paramref name="quitar"/> devuelve el error que se enseña o null.</summary>
    void MostrarReglasEmisores(IReadOnlyList<ProConta.Norma43.FacturasPendientes.ReglaEmisorSinFactura> reglas,
        Func<ProConta.Norma43.FacturasPendientes.ReglaEmisorSinFactura, Task<string?>> quitar);

    /// <summary>
    /// «Descartar…» de Facturas en el correo (integraciones/eudora-quickmail, maqueta v1): el motivo, de <paramref name="motivos"/> (el último, «Otro motivo»,
    /// pide el texto), y si no se proponen más PDF del <paramref name="remitente"/> (null si los PDF son de varios). Null si se cancela.
    /// </summary>
    (string Motivo, bool ExcluirRemitentes)? PedirDescarteCorreo(int pdf, string? remitente, IReadOnlyList<string> motivos);

    /// <summary>«Ver el correo completo…»: cabecera, cuerpo (texto, nunca se ejecuta nada) y adjuntos del correo.</summary>
    void MostrarCorreo(ProConta.Compras.Integraciones.CorreoCompleto correo, string cuenta);

    /// <summary>Asistente de «¿Es activo?» (activos/alta-desde-compra): tres pasos; true si terminó con el botón final (lo hace <c>asistente.Confirmar</c>).</summary>
    bool AsistenteActivo(AsistenteActivoCompraVM asistente);
}

/// <summary>
/// Compras dentro del contenedor (compras/pantallas): una sola pestaña, «Facturas recibidas», con el modo prueba (que
/// vuelve a reconocer y compara sin escribir) en su menú contextual (compras/pantallas 2026-11-05 20:29).
/// </summary>
public sealed class ModuloCompras(ServiciosCompras servicios, IAnfitrionPestanas anfitrion, IDialogosCompras dialogos, Action<int> abrirFichaTercero)
{
    private FacturasRecibidasVM? _recibidas;
    private PendientesBancoVM? _pendientesBanco;
    private FacturasEnElCorreoVM? _facturasCorreo;
    private CompensacionComisionesVM? _comisiones;

    internal ServiciosCompras Servicios => servicios;
    internal IDialogosCompras Dialogos => dialogos;
    internal void Avisar(string texto) => anfitrion.Avisar(texto);
    internal void AbrirFichaTercero(int idTercero) => abrirFichaTercero(idTercero);

    /// <summary>Abre (o activa) Facturas recibidas; al abrir busca los PDF nuevos de la carpeta.</summary>
    public void AbrirRecibidas()
    {
        if (_recibidas is not null)
        {
            anfitrion.Activar(_recibidas);
            return;
        }
        _recibidas = new FacturasRecibidasVM(this, prueba: false);
        anfitrion.Abrir(_recibidas);
        _ = _recibidas.IniciarAsync();
    }

    /// <summary>Abre Facturas recibidas con una factura concreta a la vista (registro de FacturasCompra).</summary>
    public void AbrirFactura(int idRegistro)
    {
        if (_recibidas is not null)
        {
            anfitrion.Activar(_recibidas);
            _recibidas.Mostrar(idRegistro);
            return;
        }
        var recibidas = _recibidas = new FacturasRecibidasVM(this, prueba: false);
        anfitrion.Abrir(recibidas);
        _ = MostrarTrasIniciarAsync(recibidas, idRegistro);
    }

    private static async Task MostrarTrasIniciarAsync(FacturasRecibidasVM recibidas, int idRegistro)
    {
        await recibidas.IniciarAsync();
        recibidas.Mostrar(idRegistro);
    }

    /// <summary>
    /// Abre Compras › Facturas pendientes en su vista «Recurrentes» (compras/facturas-pendientes-desde-banco 2026-12-11: absorbe la antigua
    /// pantalla de facturas recurrentes pendientes). Desde Inicio y la ficha del proveedor.
    /// </summary>
    public void AbrirRecurrentes() => AbrirPendientesBanco(PendientesBancoVM.VistaRecurrentes);

    /// <summary>
    /// Abre (o activa y actualiza) Compras › Facturas pendientes (compras/facturas-pendientes-desde-banco), en la vista <paramref name="vista"/>
    /// si se da. Sin el servicio de los cargos del banco, avisa.
    /// </summary>
    public void AbrirPendientesBanco(string? vista = null)
    {
        if (_pendientesBanco is not null)
        {
            if (vista is not null) _pendientesBanco.IrAVista(vista);
            anfitrion.Activar(_pendientesBanco);
            _ = _pendientesBanco.CargarAsync();
            return;
        }
        if (servicios.PendientesBanco is not { } accesos)
        {
            anfitrion.Avisar("Facturas pendientes no está disponible en este puesto.");
            return;
        }
        _pendientesBanco = new PendientesBancoVM(this, accesos);
        if (vista is not null) _pendientesBanco.IrAVista(vista);
        anfitrion.Abrir(_pendientesBanco);
        _ = _pendientesBanco.CargarAsync();
    }

    /// <summary>
    /// Abre (o activa) Compras › Facturas en el correo (integraciones/eudora-quickmail), desde «Buscar facturas en el correo…» de Facturas recibidas.
    /// Al abrir hace el barrido; al activarla no lo repite («Buscar de nuevo»). Sin el servicio, avisa.
    /// </summary>
    public void AbrirFacturasCorreo()
    {
        if (_facturasCorreo is not null)
        {
            anfitrion.Activar(_facturasCorreo);
            return;
        }
        if (servicios.FacturasCorreo is not { } accesos)
        {
            anfitrion.Avisar("Facturas en el correo no está disponible en este puesto.");
            return;
        }
        _facturasCorreo = new FacturasEnElCorreoVM(this, accesos);
        anfitrion.Abrir(_facturasCorreo);
        _ = _facturasCorreo.IniciarAsync();
    }

    /// <summary>
    /// Abre (o activa y vuelve a leer) Ventas › «Compensar comisiones» (facturacion/reservas/compensacion-comision/pantalla): desde el menú Ventas y el
    /// aviso «Comisiones sin compensar» de Inicio. Sin el servicio, avisa.
    /// </summary>
    public void AbrirCompensacionComisiones()
    {
        if (_comisiones is not null)
        {
            anfitrion.Activar(_comisiones);
            _ = _comisiones.CargarAsync();
            return;
        }
        if (servicios.Comisiones is not { } accesos)
        {
            anfitrion.Avisar("Compensar comisiones no está disponible en este puesto.");
            return;
        }
        _comisiones = new CompensacionComisionesVM(this, accesos);
        anfitrion.Abrir(_comisiones);
        _ = _comisiones.CargarAsync();
    }

    internal void Cerrada(CompensacionComisionesVM pestana)
    {
        if (ReferenceEquals(pestana, _comisiones)) _comisiones = null;
    }

    /// <summary>Si se puede abrir Facturas en el correo (hay servicio).</summary>
    public bool HayFacturasCorreo => servicios.FacturasCorreo is not null;

    internal void Cerrada(FacturasEnElCorreoVM pestana)
    {
        if (ReferenceEquals(pestana, _facturasCorreo)) _facturasCorreo = null;
    }

    internal void Cerrada(PendientesBancoVM pestana)
    {
        if (ReferenceEquals(pestana, _pendientesBanco)) _pendientesBanco = null;
    }

    internal void Cerrada(FacturasRecibidasVM pestana)
    {
        if (ReferenceEquals(pestana, _recibidas)) _recibidas = null;
    }

    /// <summary>Una factura cambió: se actualizan las otras pantallas que muestran facturas de compra (también las fichas de terceros abiertas).</summary>
    internal void FacturaCambiada(FacturasRecibidasVM? origen)
    {
        if (_recibidas is not null && !ReferenceEquals(origen, _recibidas)) _ = _recibidas.CargarAsync();
        RefrescarComprasTerceros();
    }

    /// <summary>«Ver en Facturas recibidas…» de la ficha del tercero: abre la pestaña buscando por el NIF (o el nombre) del proveedor.</summary>
    internal void VerDeProveedor(string texto)
    {
        AbrirRecibidas();
        if (_recibidas is not null) _recibidas.Busqueda = texto;
    }

    // ---------- pestaña Compras de la ficha de terceros ----------

    private readonly List<WeakReference<ComprasTerceroVM>> _comprasTerceros = [];

    /// <summary>
    /// Pestaña Compras de la ficha de un tercero (terceros/pantallas 2026-12-01): la vista con sus facturas recibidas, o null si
    /// no es proveedor ni acreedor de la sociedad de trabajo.
    /// </summary>
    public async Task<object?> CrearComprasTerceroAsync(int idTercero, string nombre)
    {
        if (await ComprasTerceroVM.CrearAsync(this, idTercero, nombre) is not { } vm) return null;
        _comprasTerceros.RemoveAll(r => !r.TryGetTarget(out _));
        _comprasTerceros.Add(new WeakReference<ComprasTerceroVM>(vm));
        return new Vistas.VistaComprasTercero { DataContext = vm };
    }

    private void RefrescarComprasTerceros()
    {
        foreach (var r in _comprasTerceros.ToList())
            if (r.TryGetTarget(out var vm)) _ = vm.CargarAsync();
            else _comprasTerceros.Remove(r);
    }
}
