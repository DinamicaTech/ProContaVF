using ProConta.Activos.Gestion;
using ProConta.Activos.Subcuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Activos.UI;

/// <summary>Contexto de la pantalla de activos y lo que abre fuera de ella (lo conecta el contenedor).</summary>
public sealed record ContextoActivos(ServicioActivos Servicio, ContextoSociedadEjercicio Trabajo, string RazonSocial, Action<string> Avisar)
{
    /// <summary>Abre el Mayor de unas subcuentas en unos ejercicios (vacío: el de trabajo).</summary>
    public Action<IReadOnlyList<string>, IReadOnlyList<int>>? AbrirMayor { get; init; }

    /// <summary>Abre Contabilidad › Amortización de activos.</summary>
    public Action? AbrirAmortizacion { get; init; }

    /// <summary>Abre una factura de compra en Compras › Facturas recibidas (apartado Facturas de la ficha).</summary>
    public Action<int>? AbrirFacturaCompra { get; init; }

    /// <summary>Abre una factura de venta o un borrador (apartado Ventas de la ficha).</summary>
    public Action<int>? AbrirFacturaVenta { get; init; }

    /// <summary>Abre una factura programada (apartado Ventas de la ficha).</summary>
    public Action<int>? AbrirProgramada { get; init; }

    /// <summary>Panel del gestor documental para un activo (su Id y su nombre): apartado Documentos de la ficha (documentos 2026-11-18).</summary>
    public Func<int, string, object>? CrearPanelDocumentos { get; init; }

    /// <summary>Apartado «Tareas» de un activo (su Id y su nombre), con su número en la pestaña (docs/tareas.md).</summary>
    public Func<int, string, System.Windows.FrameworkElement>? CrearPanelTareas { get; init; }

    /// <summary>Cotizaciones por ISIN y precio en euros de los activos financieros (activos/activos-financieros); null sin conexión configurada.</summary>
    public Financieros.ICotizaciones? Cotizaciones { get; init; }

    /// <summary>
    /// Buscador de subcuentas del plan del ejercicio, filtrado por un prefijo (formulario de subcuentas, activos 2026-11-28 20:07): ejercicio, prefijo y
    /// título; null si se cancela. Sin él, el formulario no ofrece «Buscar…».
    /// </summary>
    public Func<ContextoSociedadEjercicio, string, string, SubcuentaElegida?>? ElegirSubcuenta { get; init; }

    /// <summary>Cartera financiera con sus cotizaciones al día, para la pantalla de análisis (activos/activos-financieros); null si no está disponible.</summary>
    public ServicioCarteraFinanciera? Cartera { get; init; }

    /// <summary>Operador que graba (la baja de un activo deja sus asientos a su nombre).</summary>
    public Nucleo.Auditoria.Actor Operador { get; init; } = new("ProConta");

    /// <summary>
    /// Enganche con la regularización única del IVA de los bienes de inversión (contabilidad/procesos/regularizacion-bienes-inversion/venta-bien-inversion):
    /// tras grabar la venta de un activo con bienes en periodo, abre «Registrar la venta…» con los datos de la baja. Null mientras no exista: el bien se
    /// queda en el libro, sin fecha de transmisión, con un aviso.
    /// </summary>
    public Action<Contabilidad.Iva.TransmisionBienInversion>? RegistrarVentaBienInversion { get; init; }
}

/// <summary>Apartado de la ficha.</summary>
/// <remarks>
/// El índice de cada valor es el de su pestaña en la ficha. Los cuatro primeros son solo de los activos financieros (ergonomía de activos 2026-11-26:
/// su análisis vive en su ficha) y van delante; Cuenta de resultados, Facturas, Ventas y Amortización no se ven en ellos.
/// </remarks>
public enum ApartadoFicha { Cotizacion, Lotes, Operaciones, Proyeccion, Datos, CuentaResultados, Facturas, Ventas, Subcuentas, Amortizacion, Documentos, Tareas }

/// <summary>Diálogos de la pantalla de activos (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosActivos : IDialogosBase
{
    void Error(string titulo, string mensaje);

    /// <summary>Elige un centro de coste de la lista; null si se cancela.</summary>
    CentroParaActivo? ElegirCentro(string titulo, string explicacion, IReadOnlyList<CentroParaActivo> centros, int? actual, bool soloImputables);

    /// <summary>Pide dónde guardar un Excel; null si se cancela.</summary>
    string? GuardarExcel(string nombrePropuesto);

    /// <summary>Muestra el alta paso a paso; true si se ha creado el activo (el VM guarda su Id).</summary>
    bool Alta(AltaActivoVM alta);

    /// <summary>El formulario de subcuentas de un activo (crear, usar una que existe o no crear); true si se acepta.</summary>
    bool ElegirSubcuentas(SubcuentasActivoVM subcuentas);

    /// <summary>Abre un fichero con el programa del sistema.</summary>
    void AbrirFichero(string ruta);

    /// <summary>Abre una dirección web en el navegador predeterminado.</summary>
    void AbrirEnNavegador(string url);

    /// <summary>Muestra «Nueva compra…» de un activo financiero; true si se ha guardado.</summary>
    bool NuevaCompra(NuevaCompraVM compra);

    /// <summary>Pide un importe en euros con una explicación; null si se cancela.</summary>
    decimal? PedirImporte(string titulo, string explicacion, decimal actual);
    /// <summary>Pide una fecha (día/mes/año) que no sea posterior a hoy; null si se cancela.</summary>
    DateTime? PedirFecha(string titulo, string explicacion, DateTime actual);

    /// <summary>«Dar de baja o vender…» de un activo; true si se ha grabado.</summary>
    bool DarDeBaja(BajaActivoVM baja);

    /// <summary>Pide el motivo de una acción con una explicación y el texto del botón que la hace; null si se cancela.</summary>
    string? PedirMotivo(string titulo, string explicacion, string textoAceptar);

    /// <summary>«Rellenar desde el Catastro»: los datos distintos con su casilla; devuelve los campos marcados, o null si se cancela.</summary>
    IReadOnlyList<string>? ElegirDatosCatastro(string titulo, string explicacion, IReadOnlyList<CambioCatastro> cambios) => null;
}

/// <summary>
/// Activos dentro del contenedor (activos 2026-11-17 18:50): una pestaña con el listado y una por cada ficha abierta, como mucho cinco (como en
/// Terceros: al abrir la sexta se cierra la abierta hace más tiempo sin cambios).
/// </summary>
public sealed class ModuloActivos(ContextoActivos contexto, IAnfitrionPestanas anfitrion, IDialogosActivos dialogos)
{
    public const int MaximoFichas = 5;
    private readonly List<FichaActivoVM> _fichas = [];
    private ListadoActivosVM? _listado;
    private CarteraFinancieraVM? _cartera;
    private long _orden;

    internal ContextoActivos Contexto => contexto;
    internal IDialogosActivos Dialogos => dialogos;

    /// <summary>Abre (o activa) el listado; con <paramref name="idCentro"/>, filtrado por ese centro de coste.</summary>
    public void AbrirListado(int? idCentro = null, string? textoCentro = null)
    {
        if (_listado is null)
        {
            _listado = new ListadoActivosVM(this);
            anfitrion.Abrir(_listado);
        }
        else anfitrion.Activar(_listado);
        _listado.FiltrarCentro(idCentro, textoCentro);
        _ = _listado.CargarAsync();
    }

    internal void ListadoCerrado() => _listado = null;

    /// <summary>
    /// Abre (o activa) el análisis de los activos financieros (activos/activos-financieros, maqueta v4): enseña lo guardado y después actualiza las
    /// cotizaciones.
    /// </summary>
    public void AbrirCartera()
    {
        if (_cartera is null)
        {
            _cartera = new CarteraFinancieraVM(this);
            anfitrion.Abrir(_cartera);
            _ = _cartera.CargarAsync();
        }
        else anfitrion.Activar(_cartera);
    }

    internal void CarteraCerrada() => _cartera = null;

    /// <summary>
    /// Abre (o activa) la ficha de un activo en un apartado; sin apartado, en el primero de su clase (Cotización en un activo financiero, Datos en los
    /// demás) o, si ya estaba abierta, en el que estaba. Con <paramref name="dato"/> (un dato que falta en un contrato: Direccion, Municipio,
    /// SuperficieUtil…) abre Datos con el cursor en su campo.
    /// </summary>
    public void AbrirFicha(int idActivo, ApartadoFicha? apartado = null, string? dato = null)
    {
        if (FichaActivoVM.CampoDeDato(dato) is not null) apartado = ApartadoFicha.Datos;
        if (_fichas.FirstOrDefault(f => f.IdActivo == idActivo) is { } abierta)
        {
            if (apartado is { } a) abierta.Apartado = a;
            anfitrion.Activar(abierta);
            abierta.IrADato(dato);
            return;
        }
        FichaActivoVM? sustituida = null;
        if (_fichas.Count >= MaximoFichas)
        {
            sustituida = _fichas.Where(f => !f.TieneCambios).OrderBy(f => f.OrdenApertura).FirstOrDefault();
            if (sustituida is null)
            {
                dialogos.Preguntar("Cinco fichas con cambios",
                    $"Ya tienes {MaximoFichas} fichas de activos abiertas y todas tienen cambios sin guardar, así que no abro otra para no perder nada. " +
                    "Guarda o cancela los cambios de alguna y vuelve a intentarlo.", _fichas.Select(f => f.Titulo).ToList(),
                    new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true));
                return;
            }
            _fichas.Remove(sustituida);
        }
        var ficha = new FichaActivoVM(this, idActivo, ++_orden, apartado);
        ficha.IrADato(dato);
        _fichas.Add(ficha);
        anfitrion.Abrir(ficha, sustituida);
        if (sustituida is not null) contexto.Avisar($"He cerrado la ficha de {sustituida.Titulo}, la abierta hace más tiempo sin cambios, para no pasar de {MaximoFichas} fichas.");
        _ = ficha.CargarAsync();
    }

    internal void FichaCerrada(FichaActivoVM ficha) => _fichas.Remove(ficha);

    /// <summary>Lo llama una ficha al guardar: el listado vuelve a leer sus cifras.</summary>
    internal void Cambiado()
    {
        if (_listado is not null) _ = _listado.CargarAsync();
        _cartera?.Cambiado();
    }

    /// <summary>
    /// «Nuevo activo…»: el alta paso a paso; al crear, se generan sus subcuentas con propuesta y se abre la ficha. Con <paramref name="financiero"/>
    /// («Nuevo activo financiero…» de la cartera), el alta empieza en el ISIN.
    /// </summary>
    public async Task NuevoAsync(bool financiero = false)
    {
        if (!await contexto.Servicio.PuedeAsync()) { SinPermiso(); return; }
        var alta = new AltaActivoVM(contexto, dialogos);
        await alta.CargarAsync(financiero);
        if (!dialogos.Alta(alta) || alta.IdCreado is not int id) return;
        contexto.Avisar($"Activo {alta.Codigo} creado.");
        // Un activo financiero genera sus subcuentas sin preguntar (ergonomía de activos 2026-11-26): su plantilla es fija y no hay nada que revisar. Los
        // demás pasan por el formulario de subcuentas (activos 2026-11-28 20:07): crear, usar una que ya existe o no crear.
        if (!alta.EsAjeno) await GenerarSubcuentasAsync([id], $"Subcuentas de {alta.Codigo}", ofrecerSiNoHay: false, sinPreguntar: alta.EsInversion);
        Cambiado();
        AbrirFicha(id);
    }

    /// <summary>
    /// Apertura directa por centro de coste (desde el Impuesto sobre Sociedades): con un activo, su ficha en Cuenta de resultados; con varios, el
    /// listado filtrado; con ninguno, un aviso que lo explica y ofrece abrir el listado.
    /// </summary>
    public async Task AbrirDeCentroAsync(string textoCentro)
    {
        if (!await contexto.Servicio.PuedeAsync()) { SinPermiso(); return; }
        ActivosDeCentro r;
        try { r = await contexto.Servicio.ActivosDeCentroAsync(contexto.Trabajo, textoCentro); }
        catch (Exception ex) { dialogos.MostrarErrores("No he podido buscar el activo", [FalloActivos.Explicar(ex, "Activos.BuscarCentro", $"No he podido buscar el activo del centro de coste «{textoCentro}».", "Vuelve a intentarlo o búscalo tú en Datos maestros › Activos.")]); return; }
        switch (r.Activos.Count)
        {
            case 1:
                AbrirFicha(r.Activos[0].IdActivo, ApartadoFicha.CuentaResultados);
                break;
            case > 1:
                AbrirListado(r.IdCentroCoste, r.TextoCentro);
                contexto.Avisar($"El centro «{r.TextoCentro}» tiene {r.Activos.Count} activos: elige uno en el listado.");
                break;
            default:
                var motivo = r.IdCentroCoste is null
                    ? $"No encuentro el centro de coste «{textoCentro}» en esta sociedad."
                    : $"Ningún activo en uso tiene el centro de coste «{r.TextoCentro}» (puede que sea un centro de gastos comunes o que su activo esté de baja).";
                if (dialogos.Preguntar("Sin activo para este centro", motivo + " Para verlo con su cuenta de explotación, asígnale el centro en la ficha del activo.", null,
                        new OpcionMensaje("Abrir el listado de activos", "Abre Datos maestros › Activos para buscarlo", Principal: true),
                        new OpcionMensaje("Cerrar", "No abre nada", Cancelar: true)) == 0)
                    AbrirListado();
                break;
        }
    }

    /// <summary>
    /// «Generar las que falten…» para unos activos: enseña la propuesta (crear, dar de alta en el ejercicio o renombrar) y, si se confirma, la aplica.
    /// Con un solo activo y alguna línea sin subcuenta, la propuesta es el formulario de subcuentas (activos 2026-11-28 20:07), que también enseña las
    /// líneas marcadas «No crear»; con varios, las marcadas «No crear» no se proponen. Devuelve true si ha cambiado algo.
    /// </summary>
    internal async Task<bool> GenerarSubcuentasAsync(IReadOnlyCollection<int> ids, string titulo, bool ofrecerSiNoHay = true, bool sinPreguntar = false)
    {
        IReadOnlyList<OperacionSubcuenta> propuesta;
        try { propuesta = await contexto.Servicio.ProponerSubcuentasAsync(contexto.Trabajo, ids); }
        catch (Exception ex) { dialogos.MostrarErrores("No he podido preparar la propuesta de subcuentas", [FalloActivos.Explicar(ex, "Activos.PropuestaSubcuentas", "No he podido leer las subcuentas que le faltan al activo.", "Pulsa Actualizar (F5) y vuelve a pulsar «Generar las que falten…».")]); return false; }
        if (!sinPreguntar && ids.Count == 1 && propuesta.Any(o => o.Accion == AccionSubcuenta.Crear))
            return await FormularioSubcuentasAsync(ids.First(), titulo, propuesta);
        propuesta = propuesta.Where(o => !o.Omitida).ToList();
        if (propuesta.Count == 0)
        {
            if (ofrecerSiNoHay)
                dialogos.Preguntar(titulo, "No falta ninguna subcuenta: todas las líneas de su plantilla ya tienen la suya en el ejercicio de trabajo, con el nombre que toca.", null,
                    new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true));
            return false;
        }
        var muyDistintos = propuesta.Count(o => o.MuyDistinto);
        var mensaje = $"Se van a hacer {propuesta.Count} cambios en las subcuentas del ejercicio {contexto.Trabajo.Ejercicio}, según la plantilla de su tipo de activo." +
                      (muyDistintos > 0 ? $" {muyDistintos} renombres cambian mucho el nombre (marcados con ⚠): revísalos antes de confirmar." : "");
        if ((!sinPreguntar || muyDistintos > 0) && dialogos.Preguntar(titulo, mensaje, propuesta.Select(o => $"{o.Activo.Nombre}: {o.Texto}").ToList(),
                new OpcionMensaje("Generar", "Crea, da de alta o renombra estas subcuentas", Principal: true),
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0)
            return false;
        try
        {
            var r = await contexto.Servicio.GenerarSubcuentasAsync(contexto.Trabajo, ids);
            if (!r.EsCorrecto) { dialogos.MostrarErrores("No se han generado las subcuentas", r.Errores); return false; }
            InformarGeneracion(r.Valor);
            return true;
        }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("No se han generado las subcuentas", [FalloActivos.Explicar(ex, "Activos.GenerarSubcuentas", "No he podido terminar de generar las subcuentas.",
                "Lo hecho hasta el fallo se conserva: pulsa «Generar las que falten…» otra vez para terminar.")]);
            return true;
        }
    }

    /// <summary>El formulario de subcuentas de un activo: si se acepta, aplica lo elegido en cada línea y los demás cambios de la propuesta.</summary>
    private async Task<bool> FormularioSubcuentasAsync(int idActivo, string titulo, IReadOnlyList<OperacionSubcuenta> propuesta)
    {
        var vm = new SubcuentasActivoVM(contexto, idActivo, titulo, propuesta);
        if (!dialogos.ElegirSubcuentas(vm)) return false;
        try
        {
            var r = await contexto.Servicio.GenerarSubcuentasAsync(contexto.Trabajo, [idActivo], vm.Decisiones());
            if (!r.EsCorrecto) { dialogos.MostrarErrores("No se han generado las subcuentas", r.Errores); return false; }
            InformarGeneracion(r.Valor);
            return true;
        }
        catch (Exception ex)
        {
            dialogos.MostrarErrores("No se han generado las subcuentas", [FalloActivos.Explicar(ex, "Activos.GenerarSubcuentas", "No he podido terminar de generar las subcuentas del activo.",
                "Lo hecho hasta el fallo se conserva: pulsa «Generar las que falten…» en el apartado Subcuentas de la ficha para terminar.")]);
            return true;
        }
    }

    private void InformarGeneracion(ResultadoGeneracionSubcuentas g)
    {
        var partes = new List<string> { $"{g.Creadas} creadas" };
        if (g.Asignadas > 0) partes.Add($"{g.Asignadas} que ya existían enlazadas");
        if (g.NoCreadas > 0) partes.Add($"{g.NoCreadas} sin crear a propósito");
        partes.Add($"{g.DadasDeAlta} dadas de alta en el ejercicio");
        partes.Add($"{g.Renombradas} renombradas");
        contexto.Avisar($"Subcuentas: {string.Join(", ", partes[..^1])} y {partes[^1]}.");
        if (g.Errores.Count > 0)
            dialogos.Error("Algunas subcuentas no se han podido generar", "El resto sí se ha hecho. Corrige lo que se indica y vuelve a pulsar «Generar las que falten…»." +
                Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, g.Errores));
    }

    /// <summary>
    /// «Nueva compra…» de un activo financiero (activos/activos-financieros 2026-11-23 20:32): fecha y participaciones, con el precio del día; al guardar
    /// se refrescan el listado y su ficha si está abierta.
    /// </summary>
    internal Task NuevaCompraAsync(int idActivo, string codigo) => OperacionAsync(idActivo, codigo, esVenta: false);

    /// <summary>«Vender…» de un activo financiero (2026-11-24 09:14): participaciones, fecha e importe total opcional, con el precio del día.</summary>
    internal Task VenderAsync(int idActivo, string codigo) => OperacionAsync(idActivo, codigo, esVenta: true);

    private async Task OperacionAsync(int idActivo, string codigo, bool esVenta)
    {
        if (!await contexto.Servicio.PuedeAsync()) { SinPermiso(); return; }
        Financieros.InversionDeActivo? inversion;
        try { inversion = await contexto.Servicio.InversionAsync(idActivo); }
        catch (Exception ex) { dialogos.MostrarErrores("No he podido leer el activo", [FalloActivos.Explicar(ex, "Activos.LeerInversion", $"No he podido leer las participaciones del activo {codigo}.", "Pulsa Actualizar (F5) y vuelve a intentarlo.")]); return; }
        if (inversion is null)
        {
            dialogos.Error("No es un activo financiero", $"El activo {codigo} no tiene ISIN, así que no se le pueden anotar {(esVenta ? "ventas" : "compras")} de participaciones. " +
                (esVenta ? "La venta de los demás activos aún no está disponible." : "Las compras de los demás activos entran por su factura de compra."));
            return;
        }
        if (esVenta && inversion.Participaciones <= 0m)
        {
            dialogos.Error("No le quedan participaciones", $"El activo {codigo} no tiene participaciones que vender. Si crees que le quedan, revisa sus compras y ventas en la pestaña Operaciones de su ficha.");
            return;
        }
        var vm = new NuevaCompraVM(contexto, idActivo, codigo, inversion, esVenta);
        _ = vm.CargarAsync();
        if (!dialogos.NuevaCompra(vm)) return;
        contexto.Avisar(esVenta ? $"Venta anotada en {codigo}." : $"Compra anotada en {codigo}.");
        Cambiado();
        if (_fichas.FirstOrDefault(f => f.IdActivo == idActivo) is { } ficha) _ = ficha.RecargarTrasCompraAsync();
    }

    /// <summary>
    /// «Dar de baja o vender…» de un activo físico (activos 2026-12-02): el diálogo con la propuesta y, al grabar, el aviso de los bienes de inversión
    /// que se han vendido (los abre en «Registrar la venta…» si está disponible).
    /// </summary>
    internal async Task DarDeBajaAsync(int idActivo)
    {
        if (!await contexto.Servicio.PuedeAsync()) { SinPermiso(); return; }
        Resultado<Baja.DatosBajaActivo> datos;
        try { datos = await contexto.Servicio.DatosBajaAsync(contexto.Trabajo, idActivo); }
        catch (Exception ex) { dialogos.MostrarErrores("No he podido preparar la baja", [FalloActivos.Explicar(ex, "Activos.PrepararBaja", "No he podido leer los datos del activo para proponer la baja.", "Pulsa Actualizar (F5) y vuelve a pulsar «Dar de baja o vender…».")]); return; }
        if (!datos.EsCorrecto) { dialogos.MostrarErrores("No se puede dar de baja", datos.Errores); return; }
        var vm = new BajaActivoVM(contexto, datos.Valor);
        if (!dialogos.DarDeBaja(vm) || vm.Grabado is not { } e) return;
        contexto.Avisar(e.Precio > 0m ? $"Venta de {vm.Codigo} contabilizada; el activo pasa a inactivo." : $"{vm.Codigo} dado de baja; pasa a inactivo.");
        Cambiado();
        if (_fichas.FirstOrDefault(f => f.IdActivo == idActivo) is { } ficha) _ = ficha.CargarAsync();
        if (vm.Propuesta.BienesEnPeriodo.Count > 0 && e.Iva is { } iva && iva != Contabilidad.Iva.TipoTransmisionBienInversion.SinVenta)
        {
            var transmision = new Contabilidad.Iva.TransmisionBienInversion(idActivo, e.Fecha, iva, e.IdFactura);
            if (contexto.RegistrarVentaBienInversion is { } registrar) registrar(transmision);
            else
                dialogos.Preguntar("Falta regularizar el IVA",
                    $"{vm.Codigo} tiene bienes de inversión en su periodo de regularización. La baja está grabada, pero su regularización única del IVA " +
                    "(art. 110 LIVA) todavía no se puede hacer desde el programa: el bien sigue en el libro de bienes de inversión, sin fecha de transmisión, " +
                    "hasta que lo regularice «Registrar la venta…».",
                    vm.Propuesta.BienesEnPeriodo.Select(b => $"{b.Descripcion} · compra {ProConta.UI.Base.Formato.Formatos.Fecha(b.FechaCompra)}").ToList(),
                    new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true));
        }
    }

    /// <summary>«Deshacer la baja…»: con motivo, borra los asientos de la baja y el activo vuelve a estar en uso.</summary>
    internal async Task DeshacerBajaAsync(int idActivo, string codigo)
    {
        if (!await contexto.Servicio.PuedeAsync()) { SinPermiso(); return; }
        IReadOnlyList<int> asientos;
        try { asientos = await contexto.Servicio.AsientosBajaAsync(contexto.Trabajo.IdSociedad, idActivo); }
        catch (Exception ex) { dialogos.MostrarErrores("No he podido leer la baja", [FalloActivos.Explicar(ex, "Activos.LeerBaja", $"No he podido leer los asientos de la baja de {codigo}.", "Pulsa Actualizar (F5) y vuelve a pulsar «Deshacer la baja…».")]); return; }
        var explicacion = asientos.Count == 0
            ? $"{codigo} no tiene asientos de baja de este proceso (se dio de baja antes o fuera de él): solo se le quita la fecha de baja y vuelve a estar en uso."
            : $"Se borran los {asientos.Count} asientos de la baja de {codigo} (quedan en los asientos borrados con este motivo), se le quita la fecha de baja y vuelve a estar en uso. " +
              "Si sus bienes de inversión salieron del libro sin venta, vuelven a él.";
        if (dialogos.PedirMotivo($"Deshacer la baja de {codigo}", explicacion, "Deshacer la baja") is not { } motivo) return;
        try
        {
            var r = await contexto.Servicio.DeshacerBajaAsync(contexto.Trabajo.IdSociedad, idActivo, motivo, contexto.Operador);
            if (!r.EsCorrecto) { dialogos.MostrarErrores("No se ha deshecho la baja", r.Errores); return; }
        }
        catch (Exception ex) { dialogos.MostrarErrores("No se ha deshecho la baja", [FalloActivos.Explicar(ex, "Activos.DeshacerBaja", $"No he podido deshacer la baja de {codigo}; no se ha cambiado nada.", "Vuelve a pulsar «Deshacer la baja…».")]); return; }
        contexto.Avisar($"Baja de {codigo} deshecha: vuelve a estar en uso.");
        Cambiado();
        if (_fichas.FirstOrDefault(f => f.IdActivo == idActivo) is { } ficha) _ = ficha.CargarAsync();
    }

    internal void SinPermiso() => dialogos.Error("Sin permiso para los activos",
        "No tienes permiso para ver ni modificar los activos: la acción «Activos» tiene grupos asignados (o, sin grupos, la de editar Parámetros y tablas) y el tuyo no está entre ellos. " +
        "Pídeselo a quien administra los permisos.");
}

/// <summary>
/// Errores de la pantalla de activos cuando falla una lectura o una grabación (regla «Mensajes de error»): el texto técnico va al detalle
/// copiable y el operador ve qué no se ha hecho, por qué suele pasar y qué hacer.
/// </summary>
internal static class FalloActivos
{
    /// <summary>Causa habitual de un fallo inesperado al leer o grabar en la BD.</summary>
    public const string CausaBd = "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que la carpeta donde está no esté disponible ahora.";

    /// <summary>Qué hacer si el fallo se repite (con el aviso común, que tiene «Copiar»).</summary>
    public const string SiSeRepite = " Si se repite, pulsa «Copiar» en el aviso y envíaselo a quien te da soporte.";

    public static ProConta.Nucleo.Resultados.Error Explicar(Exception ex, string codigo, string mensaje, string accion) =>
        ErrorDeExcepcion.Explicar(ex, codigo, mensaje, CausaBd, accion + SiSeRepite);

    /// <summary>Lo mismo en una línea, para un recuadro de errores o una barra de estado (sin texto técnico).</summary>
    public static string Texto(Exception ex, string mensaje, string accion) =>
        ErrorDeExcepcion.Texto(ex, mensaje, CausaBd, accion + " Si se repite, avisa a quien te da soporte.");

    /// <summary>En una línea, un fallo al pedir cotizaciones o precios por internet (Yahoo Finance, EODHD o el Banco Central Europeo).</summary>
    public static string TextoCotizaciones(Exception ex, string mensaje, string accion) =>
        ErrorDeExcepcion.Texto(ex, mensaje,
            "No he podido hablar con el proveedor de cotizaciones (Yahoo Finance o EODHD) o no he entendido lo que ha devuelto; suele ser la conexión a internet.",
            accion);
}
