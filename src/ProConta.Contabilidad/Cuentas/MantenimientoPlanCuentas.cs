using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Cuentas;

/// <summary>
/// Una cuenta del plan del ejercicio de trabajo tal como la enseña Parámetros y tablas › Contabilidad e IVA › Plan de cuentas
/// (contabilidad/cuenta-contable/mantenimiento): sus datos, su saldo y apuntes del ejercicio, la fecha de su último apunte en cualquier
/// ejercicio y quién la usa.
/// </summary>
/// <param name="MovimientosRecientes">Tiene apuntes desde el límite de los 5 años o saldo inicial en un ejercicio de ese año o posterior.</param>
/// <param name="EnEjerciciosAnteriores">Su identidad tiene cuenta en algún ejercicio anterior al de trabajo.</param>
public sealed record CuentaDelPlan(
    int IdCuentaContable,
    int IdIdentidadContable,
    string Codigo,
    string Nombre,
    string? Descripcion,
    int? IdCentroCoste,
    string? CentroCoste,
    bool EsImputable,
    bool EstaActiva,
    bool EstaBloqueada,
    decimal SaldoInicial,
    decimal SaldoActual,
    int Apuntes,
    DateTime? UltimoApunte,
    IReadOnlyList<string> Usos,
    bool MovimientosRecientes,
    bool EnEjerciciosAnteriores)
{
    /// <summary>Un solo estado «De baja» (2026-12-02 19:51): inactiva o bloqueada.</summary>
    public bool DeBaja => !EstaActiva || EstaBloqueada;

    /// <summary>De 7 cifras o más es subcuenta (recibe apuntes); de 1 a 6, de agrupación.</summary>
    public bool EsSubcuenta => BuscadorCuentas.EsSubcuenta(Codigo);

    public string Texto => $"{Codigo} · {Nombre}";
}

/// <summary>El plan del ejercicio de trabajo: las cuentas, los centros de coste que se pueden elegir y el límite de los 5 años.</summary>
public sealed record PlanDeCuentas(ContextoSociedadEjercicio Trabajo, DateTime LimiteEliminar, IReadOnlyList<CuentaDelPlan> Cuentas,
    IReadOnlyList<OpcionCentroPlan> Centros, IReadOnlyList<int> EjerciciosPosteriores)
{
    /// <summary>Cuentas que cuelgan (por prefijo de código) de <paramref name="codigo"/>.</summary>
    public IEnumerable<CuentaDelPlan> Descendientes(string codigo) =>
        Cuentas.Where(c => c.Codigo.Length > codigo.Length && c.Codigo.StartsWith(codigo, StringComparison.Ordinal));

    /// <summary>La cuenta del plan cuyo código es el prefijo más largo de <paramref name="codigo"/>: de la que cuelga.</summary>
    public CuentaDelPlan? Padre(string codigo) =>
        Cuentas.Where(c => c.Codigo.Length < codigo.Length && codigo.StartsWith(c.Codigo, StringComparison.Ordinal)).MaxBy(c => c.Codigo.Length);

    public CuentaDelPlan? PorCodigo(string codigo) => Cuentas.FirstOrDefault(c => c.Codigo == codigo);

    /// <summary>«2026» o «2026 y posteriores» para los textos.</summary>
    public string AlcanceTexto => EjerciciosPosteriores.Count == 0 ? $"{Trabajo.Ejercicio}" : $"{Trabajo.Ejercicio} y los ejercicios posteriores";
}

/// <summary>Un centro de coste imputable y activo que se puede poner por defecto en una subcuenta.</summary>
public sealed record OpcionCentroPlan(int Id, string Codigo, string Nombre)
{
    public string Texto => $"{Codigo} · {Nombre}";
    public override string ToString() => Texto;
}

/// <summary>Lo que se cambia desde la ficha: nombre, descripción y centro de coste por defecto.</summary>
public sealed record DatosCuentaPlan(string Nombre, string? Descripcion, int? IdCentroCoste);

/// <summary>Resultado de evaluar una cuenta para darla de baja o eliminarla: si se puede, por qué no y cómo arreglarlo.</summary>
public sealed record EvaluacionCuenta(int IdIdentidadContable, string Codigo, string Nombre, bool SePuede, string Texto, string? Arreglo = null, bool SugerirBaja = false)
{
    public string TextoCompleto => Arreglo is null ? Texto : $"{Texto} {Arreglo}";
}

/// <summary>Qué hace «Cambiar código…» con el código escrito.</summary>
public enum TipoCambioCodigo
{
    /// <summary>Nunca ha tenido apuntes: el código cambia en todos los ejercicios y el antiguo queda libre.</summary>
    SinApuntes,
    /// <summary>Con apuntes: cambia desde el ejercicio de trabajo, en los abiertos, con todo lo que la lleva.</summary>
    ConApuntes,
    /// <summary>El código nuevo ya es otra subcuenta: todo pasa a ella y la antigua se borra desde el ejercicio de trabajo.</summary>
    Fusion,
}

/// <summary>Lo que cambiaría «Cambiar código…», para enseñarlo antes de confirmar. Con <see cref="Bloqueo"/>, no se puede hacer.</summary>
public sealed record PropuestaCambioCodigo(TipoCambioCodigo Tipo, CuentaDelPlan Origen, string CodigoNuevo, CuentaDelPlan? Destino, string? Padre,
    int Apuntes, int LineasFactura, int FacturasCompra, int ImputacionesN43, IReadOnlyList<int> Ejercicios, IReadOnlyList<int> EjerciciosCerrados, string? Bloqueo)
{
    public bool SePuede => Bloqueo is null;
}

/// <summary>Lo que ha hecho «Cambiar código…» o «Fusionar», en frases para el aviso; con <see cref="Completo"/> a false, algo se ha quedado sin hacer.</summary>
public sealed record ResultadoCambioCodigo(bool Completo, IReadOnlyList<string> Textos)
{
    /// <summary>Se ha cambiado al menos un ejercicio (aunque no todos).</summary>
    public bool AlgoHecho { get; init; }
}

/// <summary>Operaciones de la pantalla Plan de cuentas (contabilidad/cuenta-contable/mantenimiento).</summary>
public interface IMantenimientoPlanCuentas
{
    Task<PlanDeCuentas> LeerAsync(ContextoSociedadEjercicio trabajo);

    Task<Resultado> ModificarAsync(ContextoSociedadEjercicio trabajo, int idIdentidadContable, DatosCuentaPlan datos);

    Task<Resultado<CuentaDelPlan>> AltaAsync(ContextoSociedadEjercicio trabajo, string codigo, DatosCuentaPlan datos);

    IReadOnlyList<EvaluacionCuenta> EvaluarBaja(PlanDeCuentas plan, IReadOnlyCollection<int> identidades);

    Task<Resultado<int>> DarDeBajaAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades);

    Task<Resultado<int>> ReactivarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades);

    IReadOnlyList<EvaluacionCuenta> EvaluarEliminacion(PlanDeCuentas plan, IReadOnlyCollection<int> identidades);

    /// <summary>Borra las que se pueden (re-evaluadas con datos frescos); devuelve el resultado de cada una.</summary>
    Task<IReadOnlyList<EvaluacionCuenta>> EliminarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades);

    Task<Resultado<PropuestaCambioCodigo>> ProponerCambioCodigoAsync(ContextoSociedadEjercicio trabajo, int idIdentidadContable, string codigoNuevo);

    /// <param name="datosDeLaQueSeVa">
    /// En una fusión, la que se queda toma el nombre, la descripción y el centro de coste de la que se va (si no, conserva los suyos). El centro de coste
    /// se hereda de la otra si el elegido está vacío (2026-12-03 07:48).
    /// </param>
    Task<ResultadoCambioCodigo> CambiarCodigoAsync(ContextoSociedadEjercicio trabajo, PropuestaCambioCodigo propuesta, bool datosDeLaQueSeVa, Actor actor);
}

/// <summary>
/// Mantenimiento del plan de cuentas del ejercicio de trabajo (contabilidad/cuenta-contable/mantenimiento, decisiones del 2026-12-02): cambiar nombre,
/// descripción y centro de coste por defecto (ejercicio de trabajo y posteriores), alta, baja y reactivación (un solo estado «De baja»), eliminar con la
/// regla de los 5 años solo desde el ejercicio de trabajo, y cambiar el código de una subcuenta o fusionarla con otra: una sustitución en todas las
/// tablas que guardan la subcuenta por su código (apuntes con el motor de asientos, facturas, parámetros…) y, al fusionar, en las que la guardan
/// por su identidad (terceros, activos, imputaciones N43…). Cada operación va en una transacción (el cambio de código, una por ejercicio).
/// </summary>
public sealed class MantenimientoPlanCuentasAccess(IBaseDatos bd, ICatalogoCuentas cuentas, IMotorAsientos motor, ICatalogoCentrosCoste? centros = null,
    IAsientosBancoEnlazados? banco = null, IReloj? reloj = null) : IMantenimientoPlanCuentas
{
    /// <summary>Años sin movimientos para poder eliminar una subcuenta (la regla de terceros/roles).</summary>
    public const int AniosSinMovimientos = 5;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;
    private readonly IAsientosBancoEnlazados _banco = banco ?? SinAsientosBanco.Instancia;

    /// <summary>Cuentas de los parámetros del ejercicio (SociedadesEjercicios), con el texto con que se enseñan en «La usan».</summary>
    public static readonly IReadOnlyList<(string Columna, string Texto)> ParametrosEjercicio =
    [
        ("CuentaAjustesNegativosIva", "ajustes negativos de IVA"), ("CuentaAjustesPositivosIva", "ajustes positivos de IVA"),
        ("CuentaCreditoPerdidasIS", "crédito por pérdidas (IS)"), ("CuentaFacturasPendientesRecibir", "facturas pendientes de recibir"),
        ("CuentaGastoFacturasPendientes", "gasto de facturas pendientes"), ("CuentaHaciendaAcreedoraIS", "Hacienda acreedora por IS"),
        ("CuentaHaciendaAcreedoraIva", "Hacienda acreedora por IVA"), ("CuentaHaciendaDeudoraIS", "Hacienda deudora por IS"),
        ("CuentaHaciendaDeudoraIva", "Hacienda deudora por IVA"), ("CuentaImpuestoDiferidoIS", "impuesto diferido (IS)"),
        ("CuentaImpuestoSociedades", "impuesto sobre sociedades"), ("CuentaIVAImportacion", "IVA de importación"),
        ("CuentaIVAIntracomunitarioRepercutidoBienes", "IVA intracomunitario repercutido (bienes)"),
        ("CuentaIVAIntracomunitarioRepercutidoServicios", "IVA intracomunitario repercutido (servicios)"),
        ("CuentaIVAIntracomunitarioSoportadoBienes", "IVA intracomunitario soportado (bienes)"),
        ("CuentaIVAIntracomunitarioSoportadoServicios", "IVA intracomunitario soportado (servicios)"),
        ("CuentaIVAInversionSujetoPasivoRepercutido", "IVA de inversión del sujeto pasivo repercutido"),
        ("CuentaIVAInversionSujetoPasivoSoportado", "IVA de inversión del sujeto pasivo soportado"),
        ("CuentaRedondeoGastos", "redondeo (gastos)"), ("CuentaRedondeoIngresos", "redondeo (ingresos)"),
        ("CuentaRegularizacionProrrata", "regularización de la prorrata"), ("CuentaReservaLegal", "reserva legal"),
        ("CuentaReservasDividendos", "reservas para dividendos"), ("CuentaAnticiposDividendos", "anticipos de dividendos"),
        ("CuentaResultadoEjercicio", "resultado del ejercicio"),
        ("CuentaResultadosNegativos", "resultados negativos"), ("CuentaRetencionAlquileres", "retenciones de alquileres"),
        ("CuentaRetencionServicios", "retenciones de servicios profesionales"), ("CuentaSuplido", "suplidos"),
        ("CuentaPerdidasInmovilizado", "pérdidas procedentes del inmovilizado"), ("CuentaBeneficiosInmovilizado", "beneficios procedentes del inmovilizado"),
        ("CuentaIVACobradoPorError", "IVA cobrado por error"),
    ];

    /// <summary>
    /// Tablas que guardan una subcuenta por su código en registros de un ejercicio: (tabla, columna, filtro del ejercicio con «{E}» en lugar de su id: Access enlaza mal los parámetros de una subconsulta). Se sustituyen
    /// al cambiar el código en ese ejercicio. Los apuntes van aparte, por el motor; ApuntesBorrados no se toca (es historia).
    /// </summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna, string FiltroEjercicio)> CodigoPorEjercicio =
    [
        ("LineasFactura", "CuentaContable", "IdFactura IN (SELECT IdFactura FROM Facturas WHERE IdSociedadEjercicio = {E})"),
        ("FacturasCompra", "CuentaContableProveedor", "IdSociedadEjercicio = {E}"),
        ("FacturasCompra", "CuentaFormaPago", "IdSociedadEjercicio = {E}"),
        ("FacturasCompra", "ConceptoGasto", "IdSociedadEjercicio = {E}"),
        ("FacturasCompra", "CuentaAranceles", "IdSociedadEjercicio = {E}"),
        ("CentimosResidualesExclusiones", "CuentaContable", "IdSociedadEjercicio = {E}"),
        ("CuadresCuentas", "CuentaContable", "IdSociedadEjercicio = {E}"),
        ("FacturasPendientesAjustes", "CuentaProveedor", "IdSociedadEjercicio = {E}"),
        ("AplicacionesResultado", "CuentaResultado", "IdSociedadEjercicio = {E}"),
        ("AplicacionesResultado", "CuentaReservaLegal", "IdSociedadEjercicio = {E}"),
        ("AplicacionesResultado", "CuentaVoluntarias", "IdSociedadEjercicio = {E}"),
        ("AplicacionesResultado", "CuentaResultadosNegativos", "IdSociedadEjercicio = {E}"),
        ("RepartosDividendos", "CuentaReservas", "IdSociedadEjercicio = {E}"),
        ("RepartosDividendos", "CuentaAnticipo", "IdSociedadEjercicio = {E}"),
        ("RepartosDividendosSocios", "CuentaDividendos", "IdRepartoDividendos IN (SELECT IdRepartoDividendos FROM RepartosDividendos WHERE IdSociedadEjercicio = {E})"),
        ("RepartosDividendosSocios", "CuentaRetencion", "IdRepartoDividendos IN (SELECT IdRepartoDividendos FROM RepartosDividendos WHERE IdSociedadEjercicio = {E})"),
        ("ImpuestosSociedadesAjustes", "Cuenta", "IdImpuestoSociedades IN (SELECT IdImpuestoSociedades FROM ImpuestosSociedades WHERE IdSociedadEjercicio = {E})"),
        ("ImpuestosSociedadesDatosAeat", "Cuenta", "IdImpuestoSociedades IN (SELECT IdImpuestoSociedades FROM ImpuestosSociedades WHERE IdSociedadEjercicio = {E})"),
        ("ImpuestosSociedadesRetenciones", "Cuenta", "IdImpuestoSociedades IN (SELECT IdImpuestoSociedades FROM ImpuestosSociedades WHERE IdSociedadEjercicio = {E})"),
        .. ParametrosEjercicio.Select(p => ("SociedadesEjercicios", p.Columna, "IdSociedadEjercicio = {E}")),
    ];

    /// <summary>Tablas que guardan una subcuenta por su código para toda la sociedad (lo que se usará desde ahora): (tabla, columna, filtro con un «?» para la sociedad y «{EJS}» para la lista de sus ejercicios).</summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna, string FiltroSociedad)> CodigoPorSociedad =
    [
        ("LineasFacturasProgramadas", "CuentaContable",
            "IdFacturaProgramada IN (SELECT IdFacturaProgramada FROM FacturasProgramadas WHERE IdSociedadEjercicio IN ({EJS}))"),
        ("Conceptos", "CuentaContable", "(IdSociedad = ? OR IdSociedadEjercicio IN ({EJS}))"),
        ("Sociedades", "Cuenta113ParaCuadres", "IdSociedad = ?"),
        ("Sociedades", "Cuenta570Tesoreria", "IdSociedad = ?"),
        ("ConfiguracionesContables", "CuentaGastosRedondeo", "IdSociedad = ?"),
        ("ConfiguracionesContables", "CuentaIngresosRedondeo", "IdSociedad = ?"),
        ("BienesInversion", "CuentaContable", "IdSociedad = ?"),
        ("ConexionesPayPal", "CuentaSocios", "IdSociedad = ?"),
    ];

    /// <summary>
    /// Tablas que guardan una subcuenta por su identidad (la siguen sola al cambiar el código; al fusionar, pasan a la que se queda). Las imputaciones N43
    /// y las palabras clave bancarias van aparte, por Norma 43 (<see cref="IAsientosBancoEnlazados.ReimputarAsync"/>).
    /// </summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna)> PorIdentidad =
    [
        ("CuentasClientesSociedad", "IdIdentidadContable"), ("CuentasProveedoresSociedad", "IdIdentidadContable"), ("CuentasProveedoresSociedad", "IdIdentidadGastoDefecto"),
        ("EmpleadosSociedad", "IdIdentidadContable"), ("SociosSociedad", "IdIdentidadDividendos"), ("SociosSociedad", "IdIdentidadRetencion"),
        ("CuentasActivo", "IdIdentidadContable"), ("SubcuentasActivo", "IdIdentidadContable"), ("FormasPagoSociedad", "IdIdentidadContable"),
        ("Conceptos", "IdIdentidadContable"), ("TextosClaveCompra", "IdIdentidadContable"),
        ("ConfiguracionesContablesCuentaBancaria", "IdIdentidadContableBanco"), ("ConfiguracionesContablesCuentaBancaria", "IdIdentidadCuentaPuente"),
        ("ConfiguracionesContablesCuentaBancaria", "IdIdentidadSplit"), ("ConfiguracionesContablesCuentaBancaria", "IdIdentidadGastosDivisa"),
    ];

    /// <summary>Tablas que apuntan a la cuenta de un ejercicio (IdCuentaContable): al fusionar, pasan a la cuenta que se queda en ese ejercicio.</summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna)> PorCuentaDeEjercicio =
    [
        ("Bancos", "IdCuentaContable"), ("DesglosesIVARepercutido", "IdCuentaIVARepercutido"), ("DesglosesIVASoportado", "IdCuentaIVARepercutido"),
        ("DesglosesIVASoportado", "IdCuentaIVASoportado"), ("CuentasContables", "IdCuentaPadre"),
    ];

    /// <summary>
    /// Fórmulas de las plantillas de asiento de la sociedad (2026-12-03 07:48, 4a): el código se sustituye solo donde está escrito tal cual, entero
    /// (no un prefijo, ni parte de otro código, ni un patrón con «?»). Las plantillas sin sociedad (del sistema) no se tocan: las comparten todas.
    /// (tabla, columna, consulta de las filas de la sociedad con su clave y el texto, con un «?» para la sociedad).
    /// </summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna, string Clave, string Consulta)> CodigoEnFormulas =
    [
        ("PlantillasAsientoLineas", "FormulaCuenta", "IdPlantillaAsientoLinea",
            "SELECT l.IdPlantillaAsientoLinea AS Clave, l.FormulaCuenta AS Texto FROM PlantillasAsientoLineas AS l INNER JOIN PlantillasAsiento AS p ON l.IdPlantillaAsiento = p.IdPlantillaAsiento WHERE p.IdSociedad = ?"),
        ("PlantillasAsientoLineas", "Condicion", "IdPlantillaAsientoLinea",
            "SELECT l.IdPlantillaAsientoLinea AS Clave, l.Condicion AS Texto FROM PlantillasAsientoLineas AS l INNER JOIN PlantillasAsiento AS p ON l.IdPlantillaAsiento = p.IdPlantillaAsiento WHERE p.IdSociedad = ?"),
        ("PlantillasAsientoDatos", "ValorPropuesto", "IdPlantillaAsientoDato",
            "SELECT d.IdPlantillaAsientoDato AS Clave, d.ValorPropuesto AS Texto FROM PlantillasAsientoDatos AS d INNER JOIN PlantillasAsiento AS p ON d.IdPlantillaAsiento = p.IdPlantillaAsiento WHERE p.IdSociedad = ? AND d.Tipo = 'CUENTA'"),
    ];

    /// <summary>Columnas con una subcuenta que se cambian por otro camino (el motor, Norma 43, la propia cuenta): (tabla, columna, cómo).</summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna, string Como)> PropagacionAparte =
    [
        ("Apuntes", "CuentaContable", "el motor de asientos (SustituirCuentaAsync), con el registro de cambios y las reglas de trimestre cerrado"),
        ("CuentasContables", "Codigo", "es la propia cuenta del plan: cambia de código o, al fusionar, se borra"),
        ("CuentasContables", "IdIdentidadContable", "es la propia cuenta del plan: al fusionar se borra la de la que se va"),
        ("CodigosContablesReservados", "Codigo", "reservas de código: el nuevo se reserva y el antiguo se libera si ya no lo usa ningún ejercicio"),
        ("CodigosContablesReservados", "IdIdentidadContable", "reservas de código: al fusionar se borran las de la que se va"),
        ("ImputacionesLineaExtractoBancario", "IdIdentidadContable", "Norma 43 (IAsientosBancoEnlazados.ReimputarAsync), solo los movimientos cuyo asiento se ha pasado"),
        ("PalabrasClaveBancarias", "IdIdentidadContable", "Norma 43 (IAsientosBancoEnlazados.ReimputarAsync)"),
    ];

    /// <summary>
    /// Columnas con una subcuenta (o que lo parecen por su nombre) que no se cambian, con el motivo (project rule «Campos de subcuenta», 2026-12-03 07:49).
    /// Toda columna nueva con una subcuenta va en una de las listas de propagación de arriba o aquí; lo comprueba PropagacionSubcuentasTests.
    /// </summary>
    public static readonly IReadOnlyList<(string Tabla, string Columna, string Motivo)> Excluidas =
    [
        ("ApuntesBorrados", "CuentaContable", "historia de apuntes borrados: se conserva como se borró"),
        ("Clientes", "CuentaContable", "campo heredado del ERP, ya no se usa (la subcuenta del cliente está en CuentasClientesSociedad)"),
        ("ConceptosN43", "PrefijoCuenta", "principio de código, no una subcuenta"),
        ("PlantillasCuentasActivo", "PrefijoCuenta", "principio de código, no una subcuenta"),
        ("PlantillasAsientoDatos", "FiltroCuenta", "principio de código de las cuentas que admite un dato, no una subcuenta"),
        ("ReglasCuentasBalance", "CuentaDesde", "rango de códigos del modelo de balance, no una subcuenta"),
        ("ReglasCuentasBalance", "CuentaHasta", "rango de códigos del modelo de balance, no una subcuenta"),
        ("ReglasCuentasBalance", "PrefijoCuenta", "principio de código, no una subcuenta"),
        ("CuentasPlanContable", "Codigo", "plan contable modelo, común a todas las sociedades"),
        ("CuentasContablesLegacy", "Codigo", "tabla heredada, sin uso"),
        ("IdentidadesContables", "IdIdentidadContable", "clave de la propia identidad"),
        ("CuentasContables", "IdCuentaContable", "clave de la propia cuenta"),
        ("CuentasPlanContable", "IdCuentaPlanContable", "plan contable modelo, común a todas las sociedades"),
        ("CuentasPlanContable", "IdCuentaPadre", "plan contable modelo, común a todas las sociedades"),
        ("CuentasActivo", "IdCuentaActivo", "clave de la fila, no una subcuenta (la subcuenta es IdIdentidadContable)"),
        ("CuentasClientesSociedad", "IdCuentaClienteSociedad", "clave de la fila, no una subcuenta (la subcuenta es IdIdentidadContable)"),
        ("CuentasProveedoresSociedad", "IdCuentaProveedorSociedad", "clave de la fila, no una subcuenta (la subcuenta es IdIdentidadContable)"),
        ("CuentasAnualesMemoria", "IdCuentasAnualesMemoria", "clave de la memoria de las cuentas anuales, no una subcuenta"),
        ("CuentasBancarias", "IdCuentaBancaria", "cuenta bancaria (IBAN), no una subcuenta"),
        ("CuentasBancarias", "Cuenta", "número de la cuenta bancaria, no una subcuenta"),
        ("ConfiguracionesContablesCuentaBancaria", "IdCuentaBancaria", "cuenta bancaria (IBAN), no una subcuenta"),
        ("ExtractosBancarios", "IdCuentaBancaria", "cuenta bancaria (IBAN), no una subcuenta"),
        ("ExtractosBancarios", "Cuenta", "número de la cuenta bancaria del extracto, no una subcuenta"),
        ("FormasPagoSociedad", "IdCuentaBancaria", "cuenta bancaria (IBAN), no una subcuenta"),
        ("RemesasSEPA", "IdCuentaBancaria", "cuenta bancaria (IBAN) en la que se cobra la remesa, no una subcuenta"),
        ("ConexionesPayPal", "IdCuentaBancaria", "cuenta bancaria PayPal, no una subcuenta (su 572 está en ConfiguracionesContablesCuentaBancaria)"),
        ("CuentasCorreo", "IdCuentaCorreo", "cuenta de correo, no una subcuenta"),
        ("ConexionesQuickMail", "CuentasRevisadas", "cuentas de correo de Eudora QuickMail que se revisan (JSON), no una subcuenta"),
        ("ConexionesQuickMail", "CuentasConocidas", "cuentas de correo que dio Eudora QuickMail (JSON), no una subcuenta"),
        ("MensajesCorreo", "IdCuentaCorreo", "cuenta de correo, no una subcuenta"),
        ("MensajesRecibidosCorreo", "IdCuentaCorreo", "cuenta de correo, no una subcuenta"),
        ("Actividades", "SerieCuentaIva", "principio de código de la 472 de la actividad (4 cifras, p. ej. 4728), no una subcuenta"),
        ("PlantillasCuentasActivo", "RolCuenta", "papel de la cuenta en la plantilla del activo (texto fijo), no una subcuenta"),
        ("ConexionesWhatsApp", "IdCuentaWhatsApp", "identificador de la cuenta de WhatsApp Business en Meta (WABA id), no una subcuenta"),
    ];

    /// <summary>Todas las columnas que cambiar el código o fusionar actualiza.</summary>
    public static IReadOnlyCollection<(string Tabla, string Columna)> ColumnasPropagadas() =>
        CodigoPorEjercicio.Select(c => (c.Tabla, c.Columna))
            .Concat(CodigoPorSociedad.Select(c => (c.Tabla, c.Columna)))
            .Concat(PorIdentidad).Concat(PorCuentaDeEjercicio)
            .Concat(CodigoEnFormulas.Select(c => (c.Tabla, c.Columna)))
            .Concat(PropagacionAparte.Select(c => (c.Tabla, c.Columna)))
            .Distinct().ToList();

    /// <summary>Sustituye el código <paramref name="antigua"/> por <paramref name="nueva"/> donde está escrito entero en una fórmula: no un prefijo, ni parte de otro número, ni un patrón con «?».</summary>
    public static string SustituirCodigoEnFormula(string formula, string antigua, string nueva) =>
        Regex.Replace(formula, $@"(?<![0-9?*#]){Regex.Escape(antigua)}(?![0-9?*#])", nueva.Replace("$", "$$", StringComparison.Ordinal), RegexOptions.CultureInvariant);

    /// <summary>Códigos escritos enteros en una fórmula (cifras sueltas de 5 o más, sin «?»).</summary>
    internal static IEnumerable<string> CodigosEnFormula(string formula) =>
        Regex.Matches(formula, "(?<![0-9?*#])[0-9]{5,}(?![0-9?*#])", RegexOptions.CultureInvariant).Select(m => m.Value);

    // ---------------------------------------------------------------- lectura

    private sealed record Ejercicio(int Id, int Anio, bool Cerrado, int? TrimestreActivo);

    private static async Task<IReadOnlyList<Ejercicio>> EjerciciosAsync(ISesionDatos s, string idSociedad) =>
        (await s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio, EjercicioCerrado, TrimestreActivo FROM SociedadesEjercicios WHERE IdSociedad = ?",
            f => new Ejercicio(f.Entero("IdSociedadEjercicio"), int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, Inv, out var a) ? a : 0,
                !f.EsNulo("EjercicioCerrado") && f.Logico("EjercicioCerrado"), f.EsNulo("TrimestreActivo") ? null : Convert.ToInt32(f.Entero("TrimestreActivo"), Inv)),
            idSociedad)).OrderBy(e => e.Anio).ToList();

    public DateTime LimiteEliminar => _reloj.Ahora.Date.AddYears(-AniosSinMovimientos);

    public async Task<PlanDeCuentas> LeerAsync(ContextoSociedadEjercicio trabajo)
    {
        var limite = LimiteEliminar;
        var opciones = centros is null ? [] : (await centros.ListarAsync(trabajo.IdSociedad))
            .Where(c => c.EstaActivo && c.EsImputable).Select(c => new OpcionCentroPlan(c.IdCentroCoste, c.Codigo, c.Nombre)).ToList();
        var todos = centros is null ? [] : (await centros.ListarAsync(trabajo.IdSociedad)).ToDictionary(c => c.IdCentroCoste, c => $"{c.Codigo} · {c.Nombre}");
        return await bd.EjecutarAsync(async s =>
        {
            var ejercicios = await EjerciciosAsync(s, trabajo.IdSociedad);
            var anioDe = ejercicios.ToDictionary(e => e.Id, e => e.Anio);
            var filas = await s.ConsultarAsync(
                "SELECT IdCuentaContable, IdIdentidadContable, Codigo, Nombre, Descripcion, IdCentroCostePredeterminado, EsImputable, EstaActiva, EstaBloqueada, SaldoInicial, SaldoActual, NumeroApuntes " +
                "FROM CuentasContables WHERE IdSociedadEjercicio = ?",
                f => (Id: f.Entero("IdCuentaContable"), Identidad: f.Entero("IdIdentidadContable"), Codigo: (f.Texto("Codigo") ?? "").Trim(), Nombre: (f.Texto("Nombre") ?? "").Trim(),
                    Descripcion: f.Texto("Descripcion"), Centro: f.EnteroNulo("IdCentroCostePredeterminado"), Imputable: f.Logico("EsImputable"), Activa: f.Logico("EstaActiva"),
                    Bloqueada: f.Logico("EstaBloqueada"), Inicial: f.DecimalNulo("SaldoInicial") ?? 0m, Actual: f.DecimalNulo("SaldoActual") ?? 0m, N: f.EnteroNulo("NumeroApuntes") ?? 0),
                trabajo.IdSociedadEjercicio);

            // Cuentas de la identidad en todos los ejercicios: saldo inicial reciente y si está en ejercicios anteriores.
            var historia = await s.ConsultarAsync(
                "SELECT c.IdIdentidadContable, c.IdSociedadEjercicio, c.Codigo, c.SaldoInicial FROM CuentasContables AS c INNER JOIN SociedadesEjercicios AS se ON c.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE se.IdSociedad = ?",
                f => (Identidad: f.Entero("IdIdentidadContable"), Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: (f.Texto("Codigo") ?? "").Trim(), Inicial: f.DecimalNulo("SaldoInicial") ?? 0m),
                trabajo.IdSociedad);
            var inicialReciente = historia.Where(h => h.Inicial != 0m && anioDe.GetValueOrDefault(h.Ejercicio) >= limite.Year).Select(h => h.Identidad).ToHashSet();
            var anteriores = historia.Where(h => anioDe.GetValueOrDefault(h.Ejercicio) < trabajo.Ejercicio).Select(h => h.Identidad).ToHashSet();

            // Último apunte de cada cuenta en cualquier ejercicio, por ejercicio y código (Access no admite el JOIN por los dos campos), y después por identidad.
            var identidadDe = historia.GroupBy(h => (h.Ejercicio, h.Codigo)).ToDictionary(g => g.Key, g => g.First().Identidad);
            var ultimos = new Dictionary<int, DateTime>();
            foreach (var u in await s.ConsultarAsync(
                "SELECT a.IdSociedadEjercicio, ap.CuentaContable, MAX(a.FechaContable) AS Ultima FROM (Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento) " +
                "INNER JOIN SociedadesEjercicios AS se ON a.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE se.IdSociedad = ? GROUP BY a.IdSociedadEjercicio, ap.CuentaContable",
                f => (Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: (f.Texto("CuentaContable") ?? "").Trim(), Ultima: f.FechaNula("Ultima")), trabajo.IdSociedad))
            {
                if (u.Ultima is not { } fecha || !identidadDe.TryGetValue((u.Ejercicio, u.Codigo), out var identidad)) continue;
                if (!ultimos.TryGetValue(identidad, out var antes) || fecha.Date > antes) ultimos[identidad] = fecha.Date;
            }

            var porCodigo = filas.ToDictionary(f => f.Codigo, f => f.Identidad, StringComparer.Ordinal);
            var usos = await UsosAsync(s, trabajo, ejercicios, porCodigo);
            var lista = filas.Select(f =>
            {
                var ultima = ultimos.TryGetValue(f.Identidad, out var u) ? u : (DateTime?)null;
                return new CuentaDelPlan(f.Id, f.Identidad, f.Codigo, f.Nombre, string.IsNullOrWhiteSpace(f.Descripcion) ? null : f.Descripcion.Trim(), f.Centro,
                    f.Centro is int c ? todos.GetValueOrDefault(c) : null, f.Imputable, f.Activa, f.Bloqueada, f.Inicial, f.Actual, f.N, ultima,
                    usos.TryGetValue(f.Identidad, out var l) ? l : [], ultima >= limite || inicialReciente.Contains(f.Identidad), anteriores.Contains(f.Identidad));
            }).OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
            return new PlanDeCuentas(trabajo, limite, lista, opciones, ejercicios.Where(e => e.Anio > trabajo.Ejercicio).Select(e => e.Anio).ToList());
        });
    }

    /// <summary>Quién usa cada identidad de la sociedad: terceros, activos, bancos, formas de pago, conceptos, textos y palabras clave, y parámetros.</summary>
    private static async Task<Dictionary<int, List<string>>> UsosAsync(ISesionDatos s, ContextoSociedadEjercicio trabajo, IReadOnlyList<Ejercicio> ejercicios,
        IReadOnlyDictionary<string, int> porCodigo)
    {
        var r = new Dictionary<int, List<string>>();
        void Anadir(int? id, string texto)
        {
            if (id is not int i) return;
            if (!r.TryGetValue(i, out var l)) r[i] = l = [];
            if (!l.Contains(texto)) l.Add(texto);
        }
        var soc = trabajo.IdSociedad;
        static string Nombre(IFilaDatos f) => (f.Texto("Nombre") ?? "").Trim();

        foreach (var f in await s.ConsultarAsync(
                     "SELECT ccs.IdIdentidadContable, ccs.Clase, t.Nombre FROM (CuentasClientesSociedad AS ccs INNER JOIN Clientes AS c ON ccs.IdCliente = c.IdCliente) " +
                     "INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero WHERE ccs.IdSociedad = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Clase: (f.Texto("Clase") ?? "").Trim().ToLowerInvariant(), Nombre: Nombre(f)), soc))
            Anadir(f.Id, $"Tercero: {f.Nombre} ({(f.Clase == "cliente" ? "cliente" : "cliente, " + f.Clase)})");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT cps.IdIdentidadContable, cps.IdIdentidadGastoDefecto, cps.Clase, t.Nombre FROM (CuentasProveedoresSociedad AS cps INNER JOIN Proveedores AS p ON cps.IdProveedor = p.IdProveedor) " +
                     "INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE cps.IdSociedad = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Gasto: f.EnteroNulo("IdIdentidadGastoDefecto"), Clase: (f.Texto("Clase") ?? "").Trim().ToLowerInvariant(), Nombre: Nombre(f)), soc))
        {
            Anadir(f.Id, $"Tercero: {f.Nombre} ({(f.Clase.Length == 0 ? "proveedor" : f.Clase)})");
            Anadir(f.Gasto, $"Tercero: {f.Nombre} (cuenta de gasto por defecto)");
        }
        foreach (var f in await s.ConsultarAsync(
                     "SELECT es.IdIdentidadContable, t.Nombre FROM (EmpleadosSociedad AS es INNER JOIN Empleados AS e ON es.IdEmpleado = e.IdEmpleado) INNER JOIN Terceros AS t ON e.IdTercero = t.IdTercero WHERE es.IdSociedad = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Nombre: Nombre(f)), soc))
            Anadir(f.Id, $"Tercero: {f.Nombre} (empleado)");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT ss.IdIdentidadDividendos, ss.IdIdentidadRetencion, t.Nombre FROM (SociosSociedad AS ss INNER JOIN Socios AS so ON ss.IdSocio = so.IdSocio) INNER JOIN Terceros AS t ON so.IdTercero = t.IdTercero WHERE ss.IdSociedad = ?",
                     f => (D: f.EnteroNulo("IdIdentidadDividendos"), R: f.EnteroNulo("IdIdentidadRetencion"), Nombre: Nombre(f)), soc))
        {
            Anadir(f.D, $"Tercero: {f.Nombre} (socio, dividendos)");
            Anadir(f.R, $"Tercero: {f.Nombre} (socio, retención)");
        }
        foreach (var sql in new[]
                 {
                     "SELECT ca.IdIdentidadContable, a.Nombre FROM CuentasActivo AS ca INNER JOIN Activos AS a ON ca.IdActivo = a.IdActivo WHERE a.IdSociedad = ?",
                     "SELECT sa.IdIdentidadContable, a.Nombre FROM SubcuentasActivo AS sa INNER JOIN Activos AS a ON sa.IdActivo = a.IdActivo WHERE a.IdSociedad = ?",
                 })
            foreach (var f in await s.ConsultarAsync(sql, f => (Id: f.EnteroNulo("IdIdentidadContable"), Nombre: Nombre(f)), soc))
                Anadir(f.Id, $"Activo: {f.Nombre}");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT fps.IdIdentidadContable, fp.Descripcion FROM FormasPagoSociedad AS fps INNER JOIN FormasPago AS fp ON fps.IdFormaPago = fp.Id WHERE fps.IdSociedad = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Nombre: (f.Texto("Descripcion") ?? "").Trim()), soc))
            Anadir(f.Id, $"Forma de pago: {f.Nombre}");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT IdIdentidadContable, CuentaContable, Nombre FROM Conceptos WHERE IdSociedad = ? OR IdSociedadEjercicio = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Codigo: (f.Texto("CuentaContable") ?? "").Trim(), Nombre: Nombre(f)), soc, trabajo.IdSociedadEjercicio))
            Anadir(f.Id ?? porCodigo.GetValueOrDefault(f.Codigo), $"Concepto de facturación: {f.Nombre}");
        foreach (var f in await s.ConsultarAsync("SELECT IdIdentidadContable, Texto FROM TextosClaveCompra WHERE IdSociedad = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Texto: (f.Texto("Texto") ?? "").Trim()), soc))
            Anadir(f.Id, $"Texto clave de compras: {f.Texto}");
        foreach (var f in await s.ConsultarAsync("SELECT IdIdentidadContable, PalabraClave FROM PalabrasClaveBancarias WHERE IdSociedad = ? AND Activa = True",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Texto: (f.Texto("PalabraClave") ?? "").Trim()), soc))
            Anadir(f.Id, $"Palabra clave bancaria: {f.Texto}");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT cfg.IdIdentidadContableBanco, cfg.IdIdentidadCuentaPuente, cfg.IdIdentidadSplit, cfg.IdIdentidadGastosDivisa, cb.Nombre FROM ConfiguracionesContablesCuentaBancaria AS cfg " +
                     "INNER JOIN CuentasBancarias AS cb ON cfg.IdCuentaBancaria = cb.IdCuentaBancaria WHERE cb.IdSociedad = ?",
                     f => (A: f.EnteroNulo("IdIdentidadContableBanco"), B: f.EnteroNulo("IdIdentidadCuentaPuente"), C: f.EnteroNulo("IdIdentidadSplit"), D: f.EnteroNulo("IdIdentidadGastosDivisa"), Nombre: Nombre(f)), soc))
        {
            Anadir(f.A, $"Norma 43: cuenta del extracto {f.Nombre}");
            Anadir(f.B, $"Norma 43: cuenta puente de {f.Nombre}");
            Anadir(f.C, $"Norma 43: reparto de {f.Nombre}");
            Anadir(f.D, $"Norma 43: gastos de divisa de {f.Nombre}");
        }
        foreach (var f in await s.ConsultarAsync(
                     "SELECT c.IdIdentidadContable, b.Nombre FROM Bancos AS b INNER JOIN CuentasContables AS c ON b.IdCuentaContable = c.IdCuentaContable WHERE b.IdSociedad = ?",
                     f => (Id: f.EnteroNulo("IdIdentidadContable"), Nombre: Nombre(f)), soc))
            Anadir(f.Id, $"Banco: {f.Nombre}");

        // Parámetros por código: los del ejercicio de trabajo (y los de la sociedad).
        var columnas = string.Join(", ", ParametrosEjercicio.Select(p => p.Columna));
        var parametros = await s.ConsultarPrimeroAsync($"SELECT {columnas} FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?",
            f => ParametrosEjercicio.Select(p => (p.Texto, Codigo: (f.Texto(p.Columna) ?? "").Trim())).ToList(), trabajo.IdSociedadEjercicio) ?? [];
        foreach (var (texto, codigo) in parametros)
            if (codigo.Length > 0 && porCodigo.TryGetValue(codigo, out var id)) Anadir(id, $"Parámetro del ejercicio {trabajo.Ejercicio}: {texto}");
        var sociedad = await s.ConsultarPrimeroAsync("SELECT Cuenta113ParaCuadres, Cuenta570Tesoreria FROM Sociedades WHERE IdSociedad = ?",
            f => ((f.Texto("Cuenta113ParaCuadres") ?? "").Trim(), (f.Texto("Cuenta570Tesoreria") ?? "").Trim()), soc);
        if (porCodigo.TryGetValue(sociedad.Item1 ?? "", out var c113)) Anadir(c113, "Parámetro de la empresa: cuenta 113 para cuadres");
        if (porCodigo.TryGetValue(sociedad.Item2 ?? "", out var c570)) Anadir(c570, "Parámetro de la empresa: cuenta de tesorería");
        var redondeo = await s.ConsultarPrimeroAsync("SELECT CuentaGastosRedondeo, CuentaIngresosRedondeo FROM ConfiguracionesContables WHERE IdSociedad = ?",
            f => ((f.Texto("CuentaGastosRedondeo") ?? "").Trim(), (f.Texto("CuentaIngresosRedondeo") ?? "").Trim()), soc);
        if (porCodigo.TryGetValue(redondeo.Item1 ?? "", out var g)) Anadir(g, "Parámetro de la empresa: redondeo (gastos)");
        if (porCodigo.TryGetValue(redondeo.Item2 ?? "", out var i2)) Anadir(i2, "Parámetro de la empresa: redondeo (ingresos)");
        foreach (var f in await s.ConsultarAsync("SELECT CuentaContable, Descripcion FROM BienesInversion WHERE IdSociedad = ?",
                     f => (Codigo: (f.Texto("CuentaContable") ?? "").Trim(), Texto: (f.Texto("Descripcion") ?? "").Trim()), soc))
            if (porCodigo.TryGetValue(f.Codigo, out var bien)) Anadir(bien, $"Bien de inversión: {f.Texto}");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT p.Nombre, l.FormulaCuenta, l.Condicion FROM PlantillasAsientoLineas AS l INNER JOIN PlantillasAsiento AS p ON l.IdPlantillaAsiento = p.IdPlantillaAsiento WHERE p.IdSociedad = ?",
                     f => (Nombre: Nombre(f), Texto: $"{f.Texto("FormulaCuenta")} {f.Texto("Condicion")}"), soc))
            foreach (var cod in CodigosEnFormula(f.Texto))
                if (porCodigo.TryGetValue(cod, out var pl)) Anadir(pl, $"Plantilla de asiento: {f.Nombre}");
        foreach (var f in await s.ConsultarAsync(
                     "SELECT p.Nombre, d.ValorPropuesto FROM PlantillasAsientoDatos AS d INNER JOIN PlantillasAsiento AS p ON d.IdPlantillaAsiento = p.IdPlantillaAsiento WHERE p.IdSociedad = ? AND d.Tipo = 'CUENTA'",
                     f => (Nombre: Nombre(f), Texto: f.Texto("ValorPropuesto") ?? ""), soc))
            foreach (var cod in CodigosEnFormula(f.Texto))
                if (porCodigo.TryGetValue(cod, out var pd)) Anadir(pd, $"Plantilla de asiento: {f.Nombre}");
        _ = ejercicios;
        return r;
    }

    // ---------------------------------------------------------------- ficha

    private static Resultado ValidarDatos(string codigo, DatosCuentaPlan d)
    {
        var nombre = (d.Nombre ?? "").Trim();
        if (nombre.Length == 0 || nombre.Length > ReglasCuenta.LongitudMaximaNombre)
            return Resultado.Fallo(new Error("Cuentas.NombreNoValido", "Falta el nombre de la cuenta o es demasiado largo.", $"Cuenta {codigo}",
                $"Debe tener entre 1 y {ReglasCuenta.LongitudMaximaNombre} caracteres.", "Escribe el nombre que sale en el Mayor, el Diario y los buscadores."));
        if ((d.Descripcion ?? "").Trim().Length > ReglasCuenta.LongitudMaximaDescripcion)
            return Resultado.Fallo(new Error("Cuentas.DescripcionNoValida", "La descripción de la cuenta es demasiado larga.", $"Cuenta {codigo}",
                $"Puede tener hasta {ReglasCuenta.LongitudMaximaDescripcion} caracteres.", "Acorta la descripción."));
        return Resultado.Correcto();
    }

    private async Task<Resultado> ComprobarCentroAsync(ContextoSociedadEjercicio trabajo, int? idCentro, int? actual)
    {
        if (idCentro is not int id || id == actual || centros is null) return Resultado.Correcto();
        return await centros.ComprobarImputableAsync(trabajo.IdSociedad, id);
    }

    /// <summary>Cuentas de la identidad en el ejercicio de trabajo y en los posteriores de la sociedad (los anteriores no se tocan, 2026-12-02 19:51).</summary>
    private static async Task<IReadOnlyList<(int Id, Ejercicio Ejercicio, string Codigo)>> CuentasDesdeAsync(ISesionDatos s, ContextoSociedadEjercicio trabajo, int idIdentidad)
    {
        var ejercicios = (await EjerciciosAsync(s, trabajo.IdSociedad)).Where(e => e.Anio >= trabajo.Ejercicio).ToDictionary(e => e.Id);
        var filas = await s.ConsultarAsync("SELECT IdCuentaContable, IdSociedadEjercicio, Codigo FROM CuentasContables WHERE IdIdentidadContable = ?",
            f => (Id: f.Entero("IdCuentaContable"), Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: (f.Texto("Codigo") ?? "").Trim()), idIdentidad);
        return filas.Where(f => ejercicios.ContainsKey(f.Ejercicio)).Select(f => (f.Id, ejercicios[f.Ejercicio], f.Codigo)).OrderBy(f => f.Item2.Anio).ToList();
    }

    public async Task<Resultado> ModificarAsync(ContextoSociedadEjercicio trabajo, int idIdentidadContable, DatosCuentaPlan datos)
    {
        var actual = await cuentas.CuentaDeIdentidadAsync(trabajo, idIdentidadContable);
        if (actual is null)
            return Resultado.Fallo(new Error("Cuentas.NoExiste", $"La cuenta ya no está en el ejercicio {trabajo.Ejercicio}.", $"Identidad {idIdentidadContable}",
                "Se ha borrado o se le ha cambiado el código desde otra pantalla.", "Pulsa Actualizar (F5) y vuelve a elegirla."));
        var valida = ValidarDatos(actual.Codigo, datos);
        if (!valida.EsCorrecto) return valida;
        var centro = actual.EsImputable ? datos.IdCentroCoste : null;
        var c = await ComprobarCentroAsync(trabajo, centro, actual.IdCentroCostePredeterminado);
        if (!c.EsCorrecto) return c;
        var descripcion = string.IsNullOrWhiteSpace(datos.Descripcion) ? null : datos.Descripcion.Trim();
        return await bd.EnTransaccionAsync(async s =>
        {
            foreach (var (id, _, _) in await CuentasDesdeAsync(s, trabajo, idIdentidadContable))
                await s.EjecutarAsync("UPDATE CuentasContables SET Nombre = ?, Descripcion = ?, IdCentroCostePredeterminado = ? WHERE IdCuentaContable = ?",
                    datos.Nombre.Trim(), descripcion, centro, id);
            return Resultado.Correcto();
        });
    }

    public async Task<Resultado<CuentaDelPlan>> AltaAsync(ContextoSociedadEjercicio trabajo, string codigo, DatosCuentaPlan datos)
    {
        var cod = (codigo ?? "").Trim();
        var registro = $"Cuenta {cod}";
        Resultado<CuentaDelPlan> Fallo(string c, string m, string? causa, string? accion) => Resultado<CuentaDelPlan>.Fallo(new Error(c, m, registro, causa, accion));
        if (cod.Length == 0 || !cod.All(char.IsAsciiDigit) || cod.Length > ReglasCuenta.LongitudMaximaCodigo)
            return Fallo("Cuentas.CodigoNoValido", $"El código «{cod}» no es válido.", "Solo lleva cifras.", "Escribe 4759 para una cuenta de agrupación o 4759000 para una subcuenta.");
        if (cod.Length < 3)
            return Fallo("Cuentas.CodigoCorto", "Los códigos de 1 y 2 cifras son los grupos y subgrupos del plan general.", null, "Escribe al menos 3 cifras.");
        var valida = ValidarDatos(cod, datos);
        if (!valida.EsCorrecto) return Resultado<CuentaDelPlan>.Fallo(valida.Errores);
        var sub = BuscadorCuentas.EsSubcuenta(cod);
        var c = await ComprobarCentroAsync(trabajo, sub ? datos.IdCentroCoste : null, null);
        if (!c.EsCorrecto) return Resultado<CuentaDelPlan>.Fallo(c.Errores);
        var plan = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdCuentaContable, Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ?",
            f => (Id: f.Entero("IdCuentaContable"), Codigo: (f.Texto("Codigo") ?? "").Trim(), Nombre: (f.Texto("Nombre") ?? "").Trim()), trabajo.IdSociedadEjercicio));
        if (plan.FirstOrDefault(p => p.Codigo == cod) is { Id: > 0 } existe)
            return Fallo("Cuentas.Repetida", $"La {cod} ya existe: {existe.Nombre}.", "El código es único en cada ejercicio.", "Búscala en el árbol o elige otro código.");
        var padre = plan.Where(p => p.Codigo.Length < cod.Length && cod.StartsWith(p.Codigo, StringComparison.Ordinal)).OrderByDescending(p => p.Codigo.Length).FirstOrDefault();
        if (sub && (padre.Id == 0 || padre.Codigo.Length < 3))
            return Fallo("Cuentas.SinCuentaPadre", $"No hay ninguna cuenta de 3 a 6 cifras de la que cuelgue la {cod}.", "Una subcuenta cuelga siempre de una cuenta de agrupación.",
                $"Da de alta antes la {cod[..3]} con «Nueva cuenta…».");
        var descripcion = string.IsNullOrWhiteSpace(datos.Descripcion) ? null : datos.Descripcion.Trim();
        var alta = await cuentas.AltaAsync(trabajo, new AltaCuenta(cod, datos.Nombre.Trim(), padre.Id == 0 ? null : padre.Id, EsImputable: sub,
            IdCentroCostePredeterminado: sub ? datos.IdCentroCoste : null, Descripcion: descripcion));
        if (!alta.EsCorrecto && alta.Errores[0].Codigo == "Cuentas.CodigoReservado")
        {
            // Un código reservado es siempre la misma cuenta: se trae al ejercicio (como «Nueva cuenta» del buscador).
            alta = await cuentas.AltaOTraerSubcuentaAsync(trabajo, cod, datos.Nombre.Trim());
            if (alta.EsCorrecto)
                await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasContables SET Nombre = ?, Descripcion = ?, IdCentroCostePredeterminado = ?, EsImputable = ? WHERE IdCuentaContable = ?",
                    datos.Nombre.Trim(), descripcion, sub ? datos.IdCentroCoste : null, sub, alta.Valor.IdCuentaContable));
        }
        if (!alta.EsCorrecto) return Resultado<CuentaDelPlan>.Fallo(alta.Errores);
        // Una cuenta de agrupación nueva (la 4759) recoge las que ya colgaban de una más corta (la 4759000, de la 475).
        if (!sub)
            await bd.EnTransaccionAsync(async s =>
            {
                foreach (var hija in plan.Where(p => p.Codigo.Length > cod.Length && p.Codigo.StartsWith(cod, StringComparison.Ordinal)))
                {
                    var suPadre = plan.Append((Id: alta.Valor.IdCuentaContable, Codigo: cod, Nombre: ""))
                        .Where(p => p.Codigo.Length < hija.Codigo.Length && hija.Codigo.StartsWith(p.Codigo, StringComparison.Ordinal)).OrderByDescending(p => p.Codigo.Length).FirstOrDefault();
                    if (suPadre.Id == alta.Valor.IdCuentaContable)
                        await s.EjecutarAsync("UPDATE CuentasContables SET IdCuentaPadre = ? WHERE IdCuentaContable = ?", alta.Valor.IdCuentaContable, hija.Id);
                }
                return true;
            });
        var a = alta.Valor;
        return Resultado<CuentaDelPlan>.Correcto(new CuentaDelPlan(a.IdCuentaContable, a.IdIdentidadContable, cod, datos.Nombre.Trim(), descripcion, sub ? datos.IdCentroCoste : null, null,
            sub, true, false, 0m, 0m, 0, null, [], false, false));
    }

    // ---------------------------------------------------------------- baja y reactivar

    public IReadOnlyList<EvaluacionCuenta> EvaluarBaja(PlanDeCuentas plan, IReadOnlyCollection<int> identidades) =>
        plan.Cuentas.Where(c => identidades.Contains(c.IdIdentidadContable)).Select(c => EvaluarBaja(plan, c)).ToList();

    public static EvaluacionCuenta EvaluarBaja(PlanDeCuentas plan, CuentaDelPlan c)
    {
        EvaluacionCuenta No(string texto, string? arreglo = null) => new(c.IdIdentidadContable, c.Codigo, c.Nombre, false, texto, arreglo);
        if (!c.EsSubcuenta) return No("Las cuentas de agrupación no se dan de baja: no reciben apuntes.", "Da de baja sus subcuentas.");
        if (c.DeBaja) return No("Ya está de baja.");
        if (c.SaldoActual != 0m)
            return No($"Tiene saldo ({Importe(c.SaldoActual)} €) en {plan.Trabajo.Ejercicio}.", "Déjala a cero con un asiento antes de darla de baja.");
        if (c.Usos.Count > 0) return No($"La usa {string.Join("; ", c.Usos)}.", Arreglo(c));
        return new(c.IdIdentidadContable, c.Codigo, c.Nombre, true, $"Se da de baja en {plan.AlcanceTexto}: deja de salir en los buscadores y conserva sus apuntes.");
    }

    private static string Arreglo(CuentaDelPlan c) => c.Usos[0].StartsWith("Tercero", StringComparison.Ordinal)
        ? "Quita el rol o cambia la subcuenta en la ficha del tercero y vuelve a intentarlo."
        : c.Usos[0].StartsWith("Activo", StringComparison.Ordinal) ? "Cambia la subcuenta en la ficha del activo y vuelve a intentarlo."
        : "Cámbiala allí por otra y vuelve a intentarlo.";

    public async Task<Resultado<int>> DarDeBajaAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades)
    {
        var plan = await LeerAsync(trabajo);
        var ok = EvaluarBaja(plan, identidades).Where(e => e.SePuede).Select(e => e.IdIdentidadContable).ToList();
        if (ok.Count == 0)
            return Resultado<int>.Fallo(new Error("Cuentas.NadaQueDarDeBaja", "Ninguna de las cuentas elegidas se puede dar de baja.", null,
                string.Join(" ", EvaluarBaja(plan, identidades).Select(e => $"{e.Codigo}: {e.TextoCompleto}")),
                "Resuelve en cada cuenta lo que se indica (saldo a cero, quitarla de quien la usa) y vuelve a darla de baja."));
        return await MarcarAsync(trabajo, ok, "UPDATE CuentasContables SET EstaActiva = False WHERE IdCuentaContable = ?");
    }

    public Task<Resultado<int>> ReactivarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades) =>
        MarcarAsync(trabajo, identidades, "UPDATE CuentasContables SET EstaActiva = True, EstaBloqueada = False WHERE IdCuentaContable = ?");

    private Task<Resultado<int>> MarcarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades, string sql) =>
        bd.EnTransaccionAsync(async s =>
        {
            foreach (var identidad in identidades.Distinct())
                foreach (var (id, _, _) in await CuentasDesdeAsync(s, trabajo, identidad))
                    await s.EjecutarAsync(sql, id);
            return Resultado<int>.Correcto(identidades.Distinct().Count());
        });

    // ---------------------------------------------------------------- eliminar

    public IReadOnlyList<EvaluacionCuenta> EvaluarEliminacion(PlanDeCuentas plan, IReadOnlyCollection<int> identidades)
    {
        var elegidas = plan.Cuentas.Where(c => identidades.Contains(c.IdIdentidadContable)).ToList();
        var subOk = elegidas.Where(c => c.EsSubcuenta).Select(c => EvaluarEliminacion(plan, c, new HashSet<string>())).Where(e => e.SePuede).Select(e => e.Codigo).ToHashSet(StringComparer.Ordinal);
        // Las de agrupación, después de sus hijas elegidas que sí se borran.
        var agrupOk = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in elegidas.Where(c => !c.EsSubcuenta).OrderByDescending(c => c.Codigo.Length))
            if (EvaluarEliminacion(plan, a, subOk.Concat(agrupOk).ToHashSet(StringComparer.Ordinal)).SePuede) agrupOk.Add(a.Codigo);
        var borradas = subOk.Concat(agrupOk).ToHashSet(StringComparer.Ordinal);
        return elegidas.Select(c => EvaluarEliminacion(plan, c, borradas)).ToList();
    }

    /// <param name="tambienSeBorran">Códigos que se borran a la vez (una cuenta de agrupación se puede borrar si solo cuelgan de ella esas).</param>
    public static EvaluacionCuenta EvaluarEliminacion(PlanDeCuentas plan, CuentaDelPlan c, IReadOnlySet<string> tambienSeBorran)
    {
        EvaluacionCuenta No(string texto, string? arreglo = null, bool baja = false) => new(c.IdIdentidadContable, c.Codigo, c.Nombre, false, texto, arreglo, baja);
        EvaluacionCuenta Si(string texto) => new(c.IdIdentidadContable, c.Codigo, c.Nombre, true, texto);
        if (!c.EsSubcuenta)
        {
            var hijas = plan.Descendientes(c.Codigo).Where(h => !tambienSeBorran.Contains(h.Codigo)).ToList();
            if (hijas.Count > 0)
                return No($"Cuelgan de ella {hijas.Count} cuenta{(hijas.Count > 1 ? "s" : "")} ({string.Join(", ", hijas.Take(3).Select(h => h.Codigo))}{(hijas.Count > 3 ? "…" : "")}).",
                    "Elimínalas antes o elígelas a la vez.");
            if (c.Usos.Count > 0) return No($"La usa {string.Join("; ", c.Usos)}.", Arreglo(c));
            return Si(plan.Descendientes(c.Codigo).Any() ? "Se borra después de las que cuelgan de ella." : $"No cuelga nada de ella: se borra de {plan.AlcanceTexto}; los anteriores no se tocan.");
        }
        if (c.Usos.Count > 0)
            return No($"La usa {string.Join("; ", c.Usos)}.", c.Usos[0].StartsWith("Tercero", StringComparison.Ordinal)
                ? "Quita el rol en la ficha del tercero: la subcuenta se borra sola al guardar si no tiene movimientos." : Arreglo(c));
        if (c.MovimientosRecientes)
        {
            var baja = !c.DeBaja && c.SaldoActual == 0m;
            var cuando = c.UltimoApunte is { } u && u >= plan.LimiteEliminar
                ? $"Tiene apuntes en los últimos {AniosSinMovimientos} años (el último, el {u:dd/MM/yyyy}{(c.Apuntes > 0 ? $"; {c.Apuntes} en {plan.Trabajo.Ejercicio}" : "")})."
                : $"Tiene saldo inicial en un ejercicio de los últimos {AniosSinMovimientos} años.";
            return No(cuando, baja ? "Puedes darla de baja: deja de salir en los buscadores y conserva su historia." : null, baja);
        }
        if (c.SaldoActual != 0m || c.SaldoInicial != 0m)
            return No($"Tiene saldo ({Importe(c.SaldoActual != 0m ? c.SaldoActual : c.SaldoInicial)} €).", "Déjala a cero con un asiento antes de eliminarla.");
        if (c.Apuntes > 0)
            return No($"Tiene {c.Apuntes} apuntes en {plan.Trabajo.Ejercicio}.", "Solo se borra una subcuenta sin apuntes en el ejercicio de trabajo; puedes darla de baja.");
        if (c.UltimoApunte is null)
            return Si(c.EnEjerciciosAnteriores
                ? $"No tiene apuntes desde hace {AniosSinMovimientos} años: se borra de {plan.AlcanceTexto}; en los anteriores se conserva."
                : $"No ha tenido nunca apuntes: se borra de {plan.AlcanceTexto} y su código queda libre.");
        return Si($"Su último apunte es del {c.UltimoApunte:dd/MM/yyyy}: se borra de {plan.AlcanceTexto}; en los anteriores no se toca y conserva su historia y su código.");
    }

    public async Task<IReadOnlyList<EvaluacionCuenta>> EliminarAsync(ContextoSociedadEjercicio trabajo, IReadOnlyCollection<int> identidades)
    {
        var plan = await LeerAsync(trabajo);
        var evaluacion = EvaluarEliminacion(plan, identidades);
        var resultado = new List<EvaluacionCuenta>();
        // Primero las subcuentas y las de agrupación más largas: así una de agrupación ya no tiene hijas al llegarle el turno.
        foreach (var e in evaluacion.OrderByDescending(e => BuscadorCuentas.EsSubcuenta(e.Codigo)).ThenByDescending(e => e.Codigo.Length))
        {
            if (!e.SePuede) { resultado.Add(e); continue; }
            var r = await EliminarDesdeAsync(trabajo, e.IdIdentidadContable);
            resultado.Add(r.EsCorrecto ? e with { Texto = r.Valor } : e with { SePuede = false, Texto = r.Error!.Mensaje, Arreglo = r.Error.AccionCorrectora });
        }
        return resultado;
    }

    /// <summary>
    /// Borra la cuenta de la identidad en el ejercicio de trabajo y en los posteriores (2026-12-02 19:51, «no tocamos los anteriores»), solo si en cada uno
    /// no tiene apuntes ni saldo inicial ni cuentas que cuelguen de ella. Si no queda en ningún ejercicio, también su reserva de código y su identidad.
    /// </summary>
    private async Task<Resultado<string>> EliminarDesdeAsync(ContextoSociedadEjercicio trabajo, int idIdentidad)
    {
        try
        {
            return await bd.EnTransaccionAsync(async s =>
            {
                var lista = await CuentasDesdeAsync(s, trabajo, idIdentidad);
                if (lista.Count == 0) return Resultado<string>.Fallo(new Error("Cuentas.NoExiste", "La cuenta ya no existe en el ejercicio de trabajo.", $"Identidad {idIdentidad}",
                    "Otra persona la ha borrado mientras la tenías en pantalla.", "Pulsa Actualizar (F5) en el Plan de cuentas: si ya no aparece, no hay nada que borrar."));
                var codigo = lista[0].Codigo;
                foreach (var (id, e, cod) in lista)
                {
                    var apuntes = Convert.ToInt32(await s.EscalarAsync(
                        "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?", e.Id, cod), Inv);
                    var inicial = Convert.ToDecimal(await s.EscalarAsync("SELECT SaldoInicial FROM CuentasContables WHERE IdCuentaContable = ?", id) is { } v and not DBNull ? v : 0m, Inv);
                    if (apuntes > 0 || inicial != 0m)
                        return Resultado<string>.Fallo(new Error("Cuentas.ConMovimientos", $"La {cod} tiene {(apuntes > 0 ? $"{apuntes} apuntes" : "saldo inicial")} en {e.Anio} y no se borra.",
                            $"Cuenta {cod}", null, "Puedes darla de baja: conserva su historia."));
                    var hijas = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo LIKE ? AND Codigo <> ?",
                        e.Id, cod + "%", cod), Inv);
                    if (hijas > 0)
                        return Resultado<string>.Fallo(new Error("Cuentas.ConHijas", $"De la {cod} cuelgan {hijas} cuentas en {e.Anio}.", $"Cuenta {cod}", null, "Elimínalas antes."));
                }
                foreach (var (id, _, _) in lista)
                {
                    await s.EjecutarAsync("UPDATE CuentasContables SET IdCuentaPadre = NULL WHERE IdCuentaPadre = ?", id);
                    await s.EjecutarAsync("DELETE FROM CuentasContables WHERE IdCuentaContable = ?", id);
                }
                var quedan = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ?", idIdentidad), Inv);
                var anios = string.Join(", ", lista.Select(l => l.Ejercicio.Anio.ToString(Inv)));
                if (quedan > 0) return Resultado<string>.Correcto($"Borrada de {anios}; en los ejercicios anteriores se conserva con su historia.");
                await s.EjecutarAsync("DELETE FROM CodigosContablesReservados WHERE IdSociedad = ? AND IdIdentidadContable = ?", trabajo.IdSociedad, idIdentidad);
                await s.EjecutarAsync("DELETE FROM IdentidadesContables WHERE IdIdentidadContable = ?", idIdentidad);
                return Resultado<string>.Correcto($"Borrada de {anios}; no estaba en ningún otro ejercicio y su código {codigo} queda libre.");
            });
        }
        catch (IntegridadReferencialException e)
        {
            return Resultado<string>.Fallo(new Error("Cuentas.EnUso", "No se borra porque la usa otro registro (una factura, un desglose de IVA, un movimiento N43…).",
                $"Identidad {idIdentidad}", e.Error.Mensaje, "Puedes darla de baja: deja de salir en los buscadores."));
        }
    }

    // ---------------------------------------------------------------- cambiar código y fusionar

    public async Task<Resultado<PropuestaCambioCodigo>> ProponerCambioCodigoAsync(ContextoSociedadEjercicio trabajo, int idIdentidadContable, string codigoNuevo)
    {
        var plan = await LeerAsync(trabajo);
        return await ProponerAsync(plan, idIdentidadContable, codigoNuevo);
    }

    private async Task<Resultado<PropuestaCambioCodigo>> ProponerAsync(PlanDeCuentas plan, int idIdentidad, string codigoNuevo)
    {
        var trabajo = plan.Trabajo;
        var nuevo = (codigoNuevo ?? "").Trim();
        var origen = plan.Cuentas.FirstOrDefault(c => c.IdIdentidadContable == idIdentidad);
        var registro = $"Cuenta {nuevo}";
        Resultado<PropuestaCambioCodigo> Fallo(string c, string m, string? accion) => Resultado<PropuestaCambioCodigo>.Fallo(new Error(c, m, registro, null, accion));
        if (origen is null) return Fallo("Cuentas.NoExiste", $"La cuenta ya no está en el ejercicio {trabajo.Ejercicio}.", "Pulsa Actualizar (F5) y vuelve a elegirla.");
        if (!origen.EsSubcuenta)
            return Fallo("Cuentas.AgrupacionSinCambio", "Las cuentas de agrupación no cambian de código: su código decide qué cuelga de ella.", "Da de alta la cuenta nueva y mueve sus subcuentas.");
        if (nuevo.Length == 0 || !nuevo.All(char.IsAsciiDigit) || nuevo.Length > ReglasCuenta.LongitudMaximaCodigo)
            return Fallo("Cuentas.CodigoNoValido", $"El código «{nuevo}» no es válido.", "Escribe solo cifras, por ejemplo 6280002.");
        if (!BuscadorCuentas.EsSubcuenta(nuevo))
            return Fallo("Cuentas.NoEsSubcuenta", $"Una subcuenta tiene {BuscadorCuentas.LongitudSubcuenta} cifras o más.", "Escribe el código completo, por ejemplo 6280002.");
        if (nuevo == origen.Codigo) return Fallo("Cuentas.MismoCodigo", "Es el mismo código.", "Escribe el código nuevo.");

        var destino = plan.PorCodigo(nuevo);
        if (destino is { EsSubcuenta: false })
            return Fallo("Cuentas.DestinoAgrupacion", $"La {nuevo} es una cuenta de agrupación y no recibe apuntes.", "Elige una subcuenta.");
        string? padre = null;
        if (destino is null)
        {
            var p = plan.Padre(nuevo);
            if (p is null || p.Codigo.Length < 3)
                return Fallo("Cuentas.SinCuentaPadre", $"No existe ninguna cuenta de 3 a 6 cifras de la que cuelgue la {nuevo}.", $"Da de alta antes la {nuevo[..3]} con «Nueva cuenta…».");
            padre = p.Texto;
        }

        return await bd.EjecutarAsync(async s =>
        {
            if (destino is null)
            {
                var reservada = await s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ?",
                    f => (int?)f.Entero("IdIdentidadContable"), trabajo.IdSociedad, nuevo);
                if (reservada is int otra && otra != idIdentidad)
                {
                    var de = await cuentas.UltimaCuentaDeIdentidadAsync(otra);
                    return Fallo("Cuentas.CodigoReservado", $"El código {nuevo} se usó en otro ejercicio para otra cuenta ({de?.Nombre ?? "sin nombre"}) que no está en {trabajo.Ejercicio}.",
                        "Elige otro código: un código usado queda reservado para su cuenta y no se puede dar a otra.");
                }
            }
            var ejercicios = await EjerciciosAsync(s, trabajo.IdSociedad);
            var trabajoE = ejercicios.FirstOrDefault(e => e.Id == trabajo.IdSociedadEjercicio);
            if (trabajoE is { Cerrado: true })
                return Fallo("Cuentas.EjercicioCerrado", $"El ejercicio {trabajo.Ejercicio} está cerrado.", "Elige como ejercicio de trabajo uno abierto.");
            var lista = await CuentasDesdeAsync(s, trabajo, idIdentidad);
            var abiertos = lista.Where(l => !l.Ejercicio.Cerrado).ToList();
            var cerrados = lista.Where(l => l.Ejercicio.Cerrado).Select(l => l.Ejercicio.Anio).ToList();

            // Apuntes en todos los ejercicios: sin ninguno (y sin fusión), el código cambia en todos.
            var historia = await s.ConsultarAsync(
                "SELECT c.IdSociedadEjercicio, c.Codigo FROM CuentasContables AS c WHERE c.IdIdentidadContable = ?",
                f => (Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: (f.Texto("Codigo") ?? "").Trim()), idIdentidad);
            var apuntesTotales = 0;
            foreach (var h in historia)
                apuntesTotales += Convert.ToInt32(await s.EscalarAsync(
                    "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?", h.Ejercicio, h.Codigo), Inv);
            var tipo = destino is not null ? TipoCambioCodigo.Fusion : apuntesTotales == 0 ? TipoCambioCodigo.SinApuntes : TipoCambioCodigo.ConApuntes;

            int apuntes = 0, lineas = 0, compras = 0;
            string? bloqueo = null;
            foreach (var (_, e, cod) in abiertos)
            {
                apuntes += Convert.ToInt32(await s.EscalarAsync(
                    "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?", e.Id, cod), Inv);
                lineas += Convert.ToInt32(await s.EscalarAsync(
                    "SELECT COUNT(*) FROM LineasFactura AS l INNER JOIN Facturas AS f ON l.IdFactura = f.IdFactura WHERE l.CuentaContable = ? AND f.IdSociedadEjercicio = ?", cod, e.Id), Inv);
                compras += Convert.ToInt32(await s.EscalarAsync(
                    "SELECT COUNT(*) FROM FacturasCompra WHERE IdSociedadEjercicio = ? AND (CuentaContableProveedor = ? OR CuentaFormaPago = ?)", e.Id, cod, cod), Inv);
                bloqueo ??= await BloqueoTrimestreAsync(s, e, cod, nuevo);
            }
            if (destino is { DeBaja: true } && apuntes > 0)
                bloqueo ??= $"La {nuevo} está de baja y no admite apuntes. Reactívala antes de fusionar.";
            var imputaciones = tipo == TipoCambioCodigo.Fusion
                ? Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ImputacionesLineaExtractoBancario WHERE IdIdentidadContable = ? AND Estado <> 'DESCARTADA'", idIdentidad), Inv)
                : 0;
            return Resultado<PropuestaCambioCodigo>.Correcto(new PropuestaCambioCodigo(tipo, origen, nuevo, destino, padre, apuntes, lineas, compras, imputaciones,
                abiertos.Select(a => a.Ejercicio.Anio).ToList(), cerrados, bloqueo));
        });
    }

    /// <summary>
    /// Misma regla que el motor al pasar apuntes en un trimestre cerrado (contabilidad/asientos 2026-11-28 20:30): un asiento anterior al trimestre activo que
    /// lleva una cuenta fiscal solo admite pasar a otra subcuenta de la misma cuenta de tres cifras, nunca en una cuenta fiscal ni (en las 4XX) con la 4751.
    /// </summary>
    private static async Task<string?> BloqueoTrimestreAsync(ISesionDatos s, Ejercicio e, string antigua, string nueva)
    {
        if (e.TrimestreActivo is not (>= 1 and <= 4) || e.TrimestreActivo == 1) return null;
        var inicio = TrimestreContable.Inicio(e.Anio, e.TrimestreActivo.Value);
        var asientos = await s.ConsultarAsync(
            "SELECT DISTINCT a.IdAsiento, a.FechaContable, a.TipoAsiento FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento " +
            "WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ? AND a.FechaContable < ?",
            f => (Id: f.Entero("IdAsiento"), Fecha: f.Fecha("FechaContable"), Tipo: f.EsNulo("TipoAsiento") ? 0 : Convert.ToInt32(f.Entero("TipoAsiento"), Inv)), e.Id, antigua, inicio);
        foreach (var a in asientos)
        {
            var cuentasAsiento = await s.ConsultarAsync("SELECT CuentaContable FROM Apuntes WHERE IdAsiento = ?", f => (f.Texto("CuentaContable") ?? "").Trim(), a.Id);
            var saldos = (TipoAsiento)a.Tipo is TipoAsiento.Apertura or TipoAsiento.Cierre;
            var conRetenciones = !saldos && cuentasAsiento.Any(c => c.StartsWith(ReglasAsiento.PrefijoRetenciones, StringComparison.Ordinal));
            if (ReglasAsiento.EsCambioDeSubcuentaSinEfectoFiscal(antigua, nueva, conRetenciones)) continue;
            if (ReglasAsiento.AfectaTrimestreFiscal(cuentasAsiento.Append(nueva)) is not { } fiscal) continue;
            var trimestres = $"trimestres cerrados de {e.Anio} (asiento {a.Id} del {a.Fecha:dd/MM/yyyy}, con la {fiscal})";
            if (ReglasAsiento.EsCuentaFiscalTrimestre(antigua) || ReglasAsiento.EsCuentaFiscalTrimestre(nueva))
                return $"Es una cuenta fiscal con apuntes en {trimestres}: cambiarle el código alteraría lo ya presentado. Hazlo al empezar el ejercicio siguiente.";
            if (antigua.Length >= 3 && nueva.Length >= 3 && antigua[..3] == nueva[..3])
                return $"Tiene apuntes con retención (4751) en {trimestres}: no se pueden pasar a otra subcuenta. Reclasifica con un asiento en el trimestre activo.";
            return $"Tiene apuntes en {trimestres}: solo puede pasar a otra subcuenta de la misma cuenta de 3 cifras ({antigua[..3]}…). " +
                   "Para llevarla a otra cuenta, reclasifica el saldo con un asiento en el trimestre activo.";
        }
        return null;
    }

    public async Task<ResultadoCambioCodigo> CambiarCodigoAsync(ContextoSociedadEjercicio trabajo, PropuestaCambioCodigo propuesta, bool datosDeLaQueSeVa, Actor actor)
    {
        // Se vuelve a calcular con los datos de ahora: entre la propuesta y la confirmación ha podido cambiar algo.
        var fresca = await ProponerCambioCodigoAsync(trabajo, propuesta.Origen.IdIdentidadContable, propuesta.CodigoNuevo);
        if (!fresca.EsCorrecto) return new ResultadoCambioCodigo(false, [fresca.Error!.TextoOperador()]);
        var p = fresca.Valor;
        if (p.Bloqueo is not null) return new ResultadoCambioCodigo(false, [p.Bloqueo]);
        if (p.Tipo != propuesta.Tipo) return new ResultadoCambioCodigo(false, ["Algo ha cambiado desde que abriste el diálogo. Vuelve a abrir «Cambiar código…»."]);
        return p.Tipo switch
        {
            TipoCambioCodigo.SinApuntes => await SinApuntesAsync(trabajo, p),
            _ => await SustituirAsync(trabajo, p, datosDeLaQueSeVa, actor),
        };
    }

    /// <summary>Nunca ha tenido apuntes: el cambio que ya existía (todos los ejercicios) y, después, las tablas que la guardan por su código.</summary>
    private async Task<ResultadoCambioCodigo> SinApuntesAsync(ContextoSociedadEjercicio trabajo, PropuestaCambioCodigo p)
    {
        var antiguos = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdSociedadEjercicio, Codigo FROM CuentasContables WHERE IdIdentidadContable = ?",
            f => (Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: (f.Texto("Codigo") ?? "").Trim()), p.Origen.IdIdentidadContable));
        var r = await cuentas.CambiarCodigoSinApuntesAsync(trabajo, p.Origen.IdIdentidadContable, p.CodigoNuevo);
        if (!r.EsCorrecto) return new ResultadoCambioCodigo(false, [r.Error!.TextoOperador()]);
        var cambios = new Recuento();
        await bd.EnTransaccionAsync(async s =>
        {
            foreach (var (e, cod) in antiguos) await SustituirCodigosAsync(s, e, cod, p.CodigoNuevo, cambios);
            foreach (var cod in antiguos.Select(a => a.Codigo).Distinct()) await SustituirCodigosSociedadAsync(s, trabajo.IdSociedad, cod, p.CodigoNuevo, cambios);
            return true;
        });
        var textos = new List<string> { $"La {p.Origen.Codigo} es ahora la {p.CodigoNuevo} en todos los ejercicios; el código antiguo queda libre." };
        if (cambios.Texto() is { } t) textos.Add($"También he cambiado {t}.");
        return new ResultadoCambioCodigo(true, textos) { AlgoHecho = true };
    }

    /// <summary>Recuento de lo sustituido en las demás tablas, para el aviso.</summary>
    private sealed class Recuento
    {
        public int LineasFactura, Programadas, FacturasCompra, Parametros, Plantillas, Otros;

        public void Sumar(string tabla, int n)
        {
            if (n == 0) return;
            switch (tabla)
            {
                case "LineasFactura": LineasFactura += n; break;
                case "LineasFacturasProgramadas": Programadas += n; break;
                case "FacturasCompra": FacturasCompra += n; break;
                case "SociedadesEjercicios" or "Sociedades" or "ConfiguracionesContables": Parametros += n; break;
                case "Plantillas": Plantillas += n; break;
                default: Otros += n; break;
            }
        }

        public string? Texto()
        {
            var partes = new List<string>();
            if (LineasFactura > 0) partes.Add(Plural(LineasFactura, "línea de factura de venta", "líneas de facturas de venta"));
            if (Programadas > 0) partes.Add(Plural(Programadas, "línea de factura programada", "líneas de facturas programadas"));
            if (FacturasCompra > 0) partes.Add(Plural(FacturasCompra, "cuenta de factura de compra", "cuentas de facturas de compra"));
            if (Parametros > 0) partes.Add(Plural(Parametros, "parámetro", "parámetros"));
            if (Plantillas > 0) partes.Add(Plural(Plantillas, "fórmula de plantilla de asiento", "fórmulas de plantillas de asiento"));
            if (Otros > 0) partes.Add(Plural(Otros, "registro más (cuadres, céntimos, IS, dividendos, conceptos, bienes de inversión…)", "registros más (cuadres, céntimos, IS, dividendos, conceptos, bienes de inversión…)"));
            return partes.Count == 0 ? null : Unir(partes);
        }
    }

    /// <summary>Sustituye el código en las tablas de un ejercicio (salvo los apuntes). En una fusión, una fila repetida de la antigua (cuadre, céntimos…) se borra.</summary>
    private static async Task SustituirCodigosAsync(ISesionDatos s, int idEjercicio, string antigua, string nueva, Recuento cambios)
    {
        foreach (var (tabla, columna, filtroE) in CodigoPorEjercicio)
        {
            var filtro = filtroE.Replace("{E}", idEjercicio.ToString(Inv), StringComparison.Ordinal);
            if (tabla is "CuadresCuentas" or "CentimosResidualesExclusiones" or "FacturasPendientesAjustes")
            {
                var yaEsta = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {tabla} WHERE {filtro} AND {columna} = ?", nueva), Inv) > 0;
                if (yaEsta) { await s.EjecutarAsync($"DELETE FROM {tabla} WHERE {filtro} AND {columna} = ?", antigua); continue; }
            }
            cambios.Sumar(tabla, await s.EjecutarAsync($"UPDATE {tabla} SET {columna} = ? WHERE {filtro} AND {columna} = ?", nueva, antigua));
        }
    }

    private static async Task SustituirCodigosSociedadAsync(ISesionDatos s, string idSociedad, string antigua, string nueva, Recuento cambios)
    {
        var ids = await s.ConsultarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ?", f => f.Entero("IdSociedadEjercicio"), idSociedad);
        var lista = ids.Count == 0 ? "-1" : string.Join(",", ids.Select(i => i.ToString(Inv)));
        foreach (var (tabla, columna, filtroS) in CodigoPorSociedad)
        {
            var filtro = filtroS.Replace("{EJS}", lista, StringComparison.Ordinal);
            var parametros = new List<object?> { nueva };
            if (filtro.Contains('?')) parametros.Add(idSociedad);
            cambios.Sumar(tabla, await s.EjecutarAsync($"UPDATE {tabla} SET {columna} = ? WHERE {filtro} AND {columna} = ?", [.. parametros, antigua]));
        }
        foreach (var (tabla, columna, clave, consulta) in CodigoEnFormulas)
        {
            var filas = await s.ConsultarAsync(consulta, f => (Clave: f.Entero("Clave"), Texto: f.Texto("Texto") ?? ""), idSociedad);
            foreach (var (id, texto) in filas.Where(f => f.Texto.Contains(antigua, StringComparison.Ordinal)))
            {
                var nuevo = SustituirCodigoEnFormula(texto, antigua, nueva);
                if (nuevo != texto) cambios.Sumar("Plantillas", await s.EjecutarAsync($"UPDATE {tabla} SET {columna} = ? WHERE {clave} = ?", nuevo, id));
            }
        }
    }

    private static async Task<int?> PadreAsync(ISesionDatos s, int idEjercicio, string codigo)
    {
        for (var n = codigo.Length - 1; n >= 1; n--)
            if (await s.EscalarAsync("SELECT TOP 1 IdCuentaContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", idEjercicio, codigo[..n]) is { } id and not DBNull)
                return Convert.ToInt32(id, Inv);
        return null;
    }

    private static async Task ActualizarSaldoAsync(ISesionDatos s, int idEjercicio, string codigo)
    {
        var (saldo, n) = await s.ConsultarPrimeroAsync(
            "SELECT SUM(IIF(ap.ImporteDebe IS NULL, 0, ap.ImporteDebe)) - SUM(IIF(ap.ImporteHaber IS NULL, 0, ap.ImporteHaber)) AS Saldo, COUNT(*) AS N " +
            "FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?",
            f => (f.DecimalNulo("Saldo") ?? 0m, f.Entero("N")), idEjercicio, codigo);
        await s.EjecutarAsync("UPDATE CuentasContables SET SaldoActual = SaldoInicial + ?, NumeroApuntes = ? WHERE IdSociedadEjercicio = ? AND Codigo = ?", saldo, n, idEjercicio, codigo);
    }

    /// <summary>
    /// Cambiar el código con apuntes o fusionar (2026-12-02 19:56 y 19:58): ejercicio a ejercicio, desde el de trabajo y en los abiertos, cada uno en su transacción
    /// (con el motor si tiene apuntes): la cuenta pasa al código nuevo (o se funde en la que se queda) con sus apuntes y todo lo que la guarda por su código.
    /// Al final, en la fusión, lo que la usaba por su identidad pasa a la que se queda; los ejercicios cerrados y anteriores conservan el código antiguo.
    /// </summary>
    private async Task<ResultadoCambioCodigo> SustituirAsync(ContextoSociedadEjercicio trabajo, PropuestaCambioCodigo p, bool datosDeLaQueSeVa, Actor actor)
    {
        var fusion = p.Tipo == TipoCambioCodigo.Fusion;
        var origen = p.Origen;
        var nuevo = p.CodigoNuevo;
        var idJ = p.Destino?.IdIdentidadContable;
        var motivo = Recortar(fusion ? $"Fusión de subcuentas: {origen.Codigo} → {nuevo}" : $"Cambio de código de la subcuenta: {origen.Codigo} → {nuevo}");
        var lista = await bd.EjecutarAsync(s => CuentasDesdeAsync(s, trabajo, origen.IdIdentidadContable));
        var hechos = new List<int>();
        var textos = new List<string>();
        var cambios = new Recuento();
        var apuntesPasados = 0;
        var primero = true;
        foreach (var (idCuenta, e, antigua) in lista.Where(l => !l.Ejercicio.Cerrado))
        {
            var ctx = new ContextoSociedadEjercicio(trabajo.IdSociedad, e.Id, e.Anio);
            int? idDestino = null;
            if (fusion)
            {
                var suya = await cuentas.CuentaDeIdentidadAsync(ctx, idJ!.Value);
                if (suya is null)
                {
                    var alta = await cuentas.AltaEnEjercicioAsync(ctx, idJ.Value, nuevo);
                    if (!alta.EsCorrecto) { textos.Add($"No he podido crear la {nuevo} en {e.Anio}: {alta.Error!.TextoOperador()}"); break; }
                    suya = alta.Valor;
                    await bd.EjecutarAsync(async s => await s.EjecutarAsync("UPDATE CuentasContables SET IdCuentaPadre = ? WHERE IdCuentaContable = ?",
                        await PadreAsync(s, e.Id, nuevo), suya.IdCuentaContable));
                }
                else if (suya.Codigo.Trim() != nuevo)
                {
                    textos.Add($"En {e.Anio} la cuenta que se queda tiene otro código ({suya.Codigo}): no he fusionado ese ejercicio.");
                    break;
                }
                idDestino = suya.IdCuentaContable;
            }
            var esPrimero = primero;
            async Task<Resultado> Antes(ISesionDatos s)
            {
                if (fusion) return Resultado.Correcto();
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", e.Id, nuevo), Inv) > 0)
                    return Resultado.Fallo(new Error("Cuentas.Repetida", $"La {nuevo} ya existe en {e.Anio} como otra cuenta.", $"Cuenta {nuevo}", null,
                        $"Elige otro código o fusiónala desde el ejercicio {e.Anio}."));
                await s.EjecutarAsync("UPDATE CuentasContables SET Codigo = ?, IdCuentaPadre = ? WHERE IdCuentaContable = ?", nuevo, await PadreAsync(s, e.Id, nuevo), idCuenta);
                return Resultado.Correcto();
            }
            async Task<Resultado> Despues(ISesionDatos s)
            {
                await SustituirCodigosAsync(s, e.Id, antigua, nuevo, cambios);
                if (esPrimero) await SustituirCodigosSociedadAsync(s, trabajo.IdSociedad, antigua, nuevo, cambios);
                if (fusion)
                {
                    var inicial = Convert.ToDecimal(await s.EscalarAsync("SELECT SaldoInicial FROM CuentasContables WHERE IdCuentaContable = ?", idCuenta) is { } v and not DBNull ? v : 0m, Inv);
                    await s.EjecutarAsync("UPDATE CuentasContables SET SaldoInicial = SaldoInicial + ? WHERE IdCuentaContable = ?", inicial, idDestino);
                    foreach (var (tabla, columna) in PorCuentaDeEjercicio)
                        await s.EjecutarAsync($"UPDATE {tabla} SET {columna} = ? WHERE {columna} = ?", idDestino, idCuenta);
                    await s.EjecutarAsync("DELETE FROM CuentasContables WHERE IdCuentaContable = ?", idCuenta);
                }
                return Resultado.Correcto();
            }
            var conApuntes = Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync(
                "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?", e.Id, antigua)), Inv);
            Resultado r;
            try
            {
                if (conApuntes > 0)
                    r = await motor.SustituirCuentaAsync(ctx, antigua, nuevo, actor, motivo, Antes, Despues);
                else
                    r = await bd.EnTransaccionAsync(async s =>
                    {
                        var a = await Antes(s);
                        if (!a.EsCorrecto) return a;
                        var d = await Despues(s);
                        if (!d.EsCorrecto) return d;
                        await ActualizarSaldoAsync(s, e.Id, nuevo);
                        return Resultado.Correcto();
                    });
            }
            catch (IntegridadReferencialException ex)
            {
                r = Resultado.Fallo(new Error("Cuentas.EnUso", $"No he podido quitar la {antigua} de {e.Anio}: la usa otro registro.", $"Cuenta {antigua}", ex.Error.Mensaje,
                    "Mira en la ficha de la cuenta, en «La usan», qué registro la tiene; cámbiala allí por otra y vuelve a intentarlo."));
            }
            catch (UnicidadException ex)
            {
                r = Resultado.Fallo(new Error("Cuentas.Repetida", $"No he podido pasar la {antigua} a la {nuevo} en {e.Anio}: quedaría un registro repetido.", $"Cuenta {antigua}", ex.Error.Mensaje,
                    $"Comprueba en el Plan de cuentas si la {nuevo} ya existe en {e.Anio}: si existe, elige otro código o une las dos con «Fusionar».", ErrorDeExcepcion.Tecnico(ex)));
            }
            if (!r.EsCorrecto)
            {
                textos.Add($"No he cambiado {e.Anio}: {r.Error!.TextoOperador()}");
                break;
            }
            primero = false;
            hechos.Add(e.Anio);
            apuntesPasados += conApuntes;
        }

        var completo = hechos.Count == lista.Count(l => !l.Ejercicio.Cerrado);
        var anios = Unir(hechos.Select(h => h.ToString(Inv)).ToList());
        if (hechos.Count > 0)
        {
            if (fusion)
                textos.Insert(0, $"La {origen.Codigo} se ha fusionado en la {nuevo} en {anios}: {Plural(apuntesPasados, "apunte pasado", "apuntes pasados")}.");
            else
                textos.Insert(0, $"La {origen.Codigo} es ahora la {nuevo} en {anios}: {Plural(apuntesPasados, "apunte cambiado", "apuntes cambiados")}.");
            if (cambios.Texto() is { } t) textos.Insert(1, $"También he cambiado {t}.");
            var final = await TerminarAsync(trabajo, origen, p.Destino, nuevo, idJ, hechos, datosDeLaQueSeVa);
            textos.AddRange(final);
            if (lista.Any(l => l.Ejercicio.Cerrado))
                textos.Add($"Los ejercicios cerrados ({Unir(lista.Where(l => l.Ejercicio.Cerrado).Select(l => l.Ejercicio.Anio.ToString(Inv)).ToList())}) conservan la {origen.Codigo}.");
        }
        return new ResultadoCambioCodigo(completo && hechos.Count > 0, textos) { AlgoHecho = hechos.Count > 0 };
    }

    /// <summary>Lo que se hace una vez pasados los ejercicios: reservas de código y, en la fusión, la identidad, la descripción y las imputaciones N43.</summary>
    private async Task<IReadOnlyList<string>> TerminarAsync(ContextoSociedadEjercicio trabajo, CuentaDelPlan origen, CuentaDelPlan? destino, string nuevo, int? idJ, IReadOnlyList<int> hechos, bool datosDeLaQueSeVa)
    {
        var textos = new List<string>();
        var idI = origen.IdIdentidadContable;
        if (idJ is null)
        {
            await bd.EnTransaccionAsync(async s =>
            {
                if (await s.EscalarAsync("SELECT COUNT(*) FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ?", trabajo.IdSociedad, nuevo) is { } n && Convert.ToInt32(n, Inv) == 0)
                    await s.EjecutarAsync("INSERT INTO CodigosContablesReservados (IdSociedad, Codigo, IdIdentidadContable, FechaPrimeraAsignacion) VALUES (?, ?, ?, ?)",
                        trabajo.IdSociedad, nuevo, idI, _reloj.Ahora.Date);
                // El código antiguo sigue reservado mientras algún ejercicio lo use; si no, queda libre.
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ? AND Codigo = ?", idI, origen.Codigo), Inv) == 0)
                    await s.EjecutarAsync("DELETE FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ? AND IdIdentidadContable = ?", trabajo.IdSociedad, origen.Codigo, idI);
                return true;
            });
            if (origen.EnEjerciciosAnteriores) textos.Add($"Los ejercicios anteriores siguen con la {origen.Codigo}, que queda reservada para esta misma cuenta.");
            return textos;
        }

        // Imputaciones N43 de los movimientos cuyos asientos se han pasado (o sin asiento) y palabras clave bancarias.
        var ejerciciosHechos = await bd.EjecutarAsync(async s => (await EjerciciosAsync(s, trabajo.IdSociedad)).Where(e => hechos.Contains(e.Anio)).Select(e => e.Id).ToHashSet());
        var movimientos = await _banco.MovimientosDeSubcuentaAsync(idI, null, null);
        var asientosHechos = new HashSet<int>();
        var deMovimientos = movimientos.SelectMany(m => m.Asientos).Distinct().ToList();
        foreach (var bloque in deMovimientos.Chunk(200))
            asientosHechos.UnionWith(await bd.EjecutarAsync(s => s.ConsultarAsync(
                $"SELECT IdAsiento, IdSociedadEjercicio FROM Asientos WHERE IdAsiento IN ({string.Join(",", bloque.Select(i => i.ToString(Inv)))})",
                f => (Id: f.Entero("IdAsiento"), E: f.Entero("IdSociedadEjercicio")))).ContinueWith(t => t.Result.Where(x => ejerciciosHechos.Contains(x.E)).Select(x => x.Id), TaskScheduler.Default));
        var lineas = movimientos.Where(m => m.ImputadoALaAntigua && m.Asientos.All(asientosHechos.Contains)).Select(m => m.IdLinea).ToList();
        var quedanLineas = movimientos.Count(m => m.ImputadoALaAntigua) - lineas.Count;

        var borrada = false;
        var reimputadas = 0;
        try
        {
            await bd.EnTransaccionAsync(async s =>
            {
                reimputadas = await _banco.ReimputarAsync(s, lineas, idI, idJ.Value, palabrasClave: true);
                foreach (var (tabla, columna) in PorIdentidad)
                    await s.EjecutarAsync($"UPDATE {tabla} SET {columna} = ? WHERE {columna} = ?", idJ.Value, idI);
                if (destino is not null)
                {
                    var (nombre, descripcion, centro) = DatosQueSeConservan(origen, destino, datosDeLaQueSeVa);
                    foreach (var (id, _, _) in await CuentasDesdeAsync(s, trabajo, idJ.Value))
                        await s.EjecutarAsync("UPDATE CuentasContables SET Nombre = ?, Descripcion = ?, IdCentroCostePredeterminado = ? WHERE IdCuentaContable = ?",
                            nombre, descripcion, centro, id);
                }
                return true;
            });
            if (await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ?", idI)) is { } n && Convert.ToInt32(n, Inv) == 0)
            {
                await bd.EnTransaccionAsync(async s =>
                {
                    await s.EjecutarAsync("DELETE FROM CodigosContablesReservados WHERE IdSociedad = ? AND IdIdentidadContable = ?", trabajo.IdSociedad, idI);
                    await s.EjecutarAsync("DELETE FROM IdentidadesContables WHERE IdIdentidadContable = ?", idI);
                    return true;
                });
                borrada = true;
            }
        }
        catch (Exception ex) when (ex is IntegridadReferencialException or UnicidadException)
        {
            textos.Add($"La {origen.Codigo} se conserva como identidad porque la usa otro registro ({((ExcepcionDatos)ex).Error.Mensaje}); ya no está en el plan desde {trabajo.Ejercicio}.");
        }
        textos.Add("Los terceros, activos y parámetros que la usaban usan ahora la " + nuevo + (reimputadas > 0 ? $"; {Plural(reimputadas, "movimiento N43 queda imputado", "movimientos N43 quedan imputados")} a ella." : "."));
        if (quedanLineas > 0) textos.Add($"{Plural(quedanLineas, "movimiento N43 sigue imputado", "movimientos N43 siguen imputados")} a la {origen.Codigo} porque su asiento es de un ejercicio que no se ha cambiado.");
        textos.Add(borrada ? $"La {origen.Codigo} ya no está en ningún ejercicio y su código queda libre." : $"La {origen.Codigo} se conserva en los ejercicios anteriores con su historia.");
        return textos;
    }

    /// <summary>
    /// Nombre, descripción y centro de coste de la que se queda tras fusionar (2026-12-03 07:48, 2a): los de la elegida, juntos; si la elegida no tiene centro
    /// de coste y la otra sí, se hereda el de la otra.
    /// </summary>
    public static (string Nombre, string? Descripcion, int? IdCentroCoste) DatosQueSeConservan(CuentaDelPlan seVa, CuentaDelPlan seQueda, bool deLaQueSeVa)
    {
        var (elegida, otra) = deLaQueSeVa ? (seVa, seQueda) : (seQueda, seVa);
        return (elegida.Nombre, elegida.Descripcion, elegida.IdCentroCoste ?? otra.IdCentroCoste);
    }

    // ---------------------------------------------------------------- utilidades

    private static string Recortar(string texto) => texto.Length <= ReglasAsiento.LongitudDescripcion ? texto : texto[..ReglasAsiento.LongitudDescripcion];

    public static string Importe(decimal v) => v.ToString("#,##0.00", Es);

    internal static string Plural(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n.ToString("#,##0", Es)} {varios}";

    internal static string Unir(IReadOnlyList<string> partes) => partes.Count switch
    {
        0 => "",
        1 => partes[0],
        _ => string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1],
    };
}
