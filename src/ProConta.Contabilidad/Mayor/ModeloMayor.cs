namespace ProConta.Contabilidad.Mayor;

/// <summary>Ejercicio de la sociedad que el Mayor puede mostrar (SociedadesEjercicios).</summary>
/// <param name="Cerrado">EjercicioCerrado: el Mayor lo muestra en solo lectura.</param>
/// <param name="TieneAsientos">Tiene algún asiento; los ejercicios vacíos no se ofrecen (salvo el de trabajo).</param>
public sealed record EjercicioMayor(int IdSociedadEjercicio, int Ejercicio, bool Cerrado, bool TieneAsientos = true);

/// <summary>Vista de los movimientos (contabilidad/mayor 2026-10-31 08:43).</summary>
public enum VistaMayor
{
    /// <summary>Un apunte por fila.</summary>
    Normal,
    /// <summary>Una fila por cuenta y factura (sin factura, por asiento): la factura y sus cobros juntos.</summary>
    Compacto,
    /// <summary>Como Compacto, pero sin las facturas que netean a cero (±0,05 €).</summary>
    SoloPendientes,
    /// <summary>Una fila por cuenta, fecha, factura (o asiento) y lado: las líneas de una misma factura y cuenta juntas.</summary>
    Agrupar700,
    /// <summary>
    /// Una fila por mes de factura, para clientes y proveedores que trabajan por meses (contabilidad/mayor/vista-mensual). La calcula
    /// <see cref="CalculadoraMensual"/>; los totales del pie siguen siendo los del Mayor.
    /// </summary>
    Mensual
}

/// <summary>Una línea de un asiento: lo que hace falta para decidir la contrapartida de los apuntes de la vista.</summary>
public sealed record LineaContrapartida(int IdAsiento, int Orden, string Cuenta, decimal Debe, decimal Haber, int IdApunte = 0)
{
    public decimal Importe => Debe - Haber;
}

/// <summary>
/// Apunte tal como lo lee el Mayor: el apunte, la cabecera de su asiento (fecha contable, tipo, notas, alta y último cambio)
/// y la fecha de la factura del libro de IVA, si el asiento tiene registro de IVA.
/// </summary>
/// <param name="CentroCoste">Centro de coste del apunte (Apuntes.IdCentroCoste) como «código · nombre»; null si no tiene.</param>
public sealed record ApunteMayor(
    int IdApunte, int IdAsiento, int Orden, int IdSociedadEjercicio, int Ejercicio, DateTime Fecha, byte TipoAsiento,
    string Cuenta, decimal Debe, decimal Haber, string Concepto, string? Documento, string? Notas,
    DateTime? FechaDocumento, DateTime? GrabadoEl, DateTime? ModificadoEl, bool Punteado = false, bool EsAutomatico = false, string? CentroCoste = null)
{
    public decimal Importe => Debe - Haber;
    public bool EsApertura => TipoAsiento == TiposAsientoMayor.Apertura;
}

/// <summary>Tipos de asiento que trata el Mayor (columna TipoAsiento, valores del motor anterior).</summary>
public static class TiposAsientoMayor
{
    public const byte Apertura = 1;
    public const byte Cierre = 3;
}

/// <summary>
/// Lo que se pide a la fuente: los apuntes de unas cuentas (código exacto o código corto: todas las subcuentas que empiezan por
/// él) o de unos números de factura (en todas las cuentas), en unos ejercicios. Los asientos de cierre nunca se leen.
/// </summary>
/// <param name="Cuentas">Códigos de la vista; vacío si se buscan facturas en todas las cuentas.</param>
/// <param name="Exactas">Los códigos que son subcuentas exactas (el resto se tratan como prefijo).</param>
/// <param name="Facturas">Números de factura normalizados (<see cref="Facturas.Normalizar"/>) que se buscan en todas las cuentas.</param>
public sealed record SolicitudMayor(
    IReadOnlyList<string> Cuentas, IReadOnlySet<string> Exactas, IReadOnlyList<EjercicioMayor> Ejercicios, IReadOnlyList<string>? Facturas = null)
{
    public bool BuscaFacturas => Facturas is { Count: > 0 };

    /// <summary>¿El apunte de esta cuenta entra en la vista?</summary>
    public bool Incluye(string cuenta) =>
        Cuentas.Any(c => Exactas.Contains(c) ? string.Equals(c, cuenta, StringComparison.Ordinal) : cuenta.StartsWith(c, StringComparison.Ordinal));
}

/// <summary>Lo que devuelve la fuente para una solicitud: apuntes de la vista, todas las líneas de sus asientos y nombres de cuentas.</summary>
public sealed record DatosMayor(
    IReadOnlyList<ApunteMayor> Apuntes, IReadOnlyList<LineaContrapartida> Lineas, IReadOnlyDictionary<string, string> Nombres)
{
    public static readonly DatosMayor Vacio = new([], [], new Dictionary<string, string>());
}

/// <summary>Cuenta del selector con su saldo y apuntes en los ejercicios elegidos (no solo en el activo).</summary>
/// <param name="SaldoSinApertura">Saldo de los movimientos del periodo, sin la apertura.</param>
/// <param name="Saldo">Saldo con la apertura del primer ejercicio elegido.</param>
/// <param name="Apuntes">Apuntes del periodo (con la apertura del primer ejercicio, sin cierres).</param>
/// <param name="EsSubcuenta">Admite apuntes (imputable); las cuentas de grupo muestran todas sus subcuentas.</param>
/// <param name="Cuadre">Si está cuadrada en los ejercicios elegidos; <paramref name="AyudaCuadre"/> dice cuándo, quién y con qué comentario.</param>
/// <param name="Descripcion">Descripción de la cuenta en el plan (CuentasContables.Descripcion), la del ejercicio más reciente de la vista.</param>
/// <param name="CentroCoste">Centro de coste por defecto de la subcuenta (CuentasContables.IdCentroCostePredeterminado) como «código · nombre»,
/// el del ejercicio más reciente de la vista; null en las cuentas de grupo y en las subcuentas sin centro por defecto.</param>
public sealed record CuentaMayor(string Codigo, string Nombre, decimal SaldoSinApertura, decimal Saldo, int Apuntes, bool EsSubcuenta,
    EstadoCuadre Cuadre = EstadoCuadre.SinMovimientos, string? AyudaCuadre = null, string? Descripcion = null, string? CentroCoste = null)
{
    public string Etiqueta => Nombre.Length > 0 ? $"{Codigo} {Nombre}" : Codigo;
}

/// <summary>Sumas de una cuenta en un ejercicio, por tipo de asiento (lo que lee la fuente para el selector).</summary>
public sealed record SumaCuenta(string Cuenta, int IdSociedadEjercicio, byte TipoAsiento, decimal Debe, decimal Haber, int Apuntes);

/// <summary>Cuenta del plan de un ejercicio (CuentasContables), con su centro de coste por defecto como «código · nombre».</summary>
public sealed record PlanCuenta(string Codigo, string Nombre, bool EsImputable, int IdSociedadEjercicio, string? Descripcion = null, string? CentroCoste = null);

/// <summary>Texto de un centro de coste en el Mayor y su selector: «código · nombre», como en el Diario.</summary>
public static class CentrosCosteMayor
{
    /// <summary>Lo que dice la columna de una fila agrupada cuyos apuntes tienen centros distintos (o unos con centro y otros sin él).</summary>
    public const string Varios = "Varios";

    /// <summary>Lo que dice la ayuda de «Varios» por los apuntes sin centro.</summary>
    public const string SinCentro = "Sin centro";

    /// <summary>«código · nombre»; solo el que exista si falta uno; null si faltan los dos.</summary>
    public static string? Texto(string? codigo, string? nombre)
    {
        var c = codigo?.Trim() ?? "";
        var n = nombre?.Trim() ?? "";
        return c.Length > 0 && n.Length > 0 ? $"{c} · {n}" : c.Length > 0 ? c : n.Length > 0 ? n : null;
    }
}

/// <summary>Asiento completo para verlo en solo lectura desde el Mayor.</summary>
public sealed record AsientoMayor(
    int IdAsiento, int Ejercicio, DateTime Fecha, string Descripcion, byte TipoAsiento, string? Notas, bool EsAutomatico, string? Origen,
    DateTime? GrabadoEl, string? GrabadoPor, DateTime? ModificadoEl, string? ModificadoPor, IReadOnlyList<LineaAsientoMayor> Lineas)
{
    public decimal TotalDebe => Lineas.Sum(l => l.Debe);
    public decimal TotalHaber => Lineas.Sum(l => l.Haber);

    /// <summary>El mismo asiento como lo lee el Diario (origen, lote, revisión…), para la vista común del asiento; null si la fuente no lo da.</summary>
    public Diario.AsientoDiario? Completo { get; init; }

    public string TextoTipo => TipoAsiento switch
    {
        1 => "Apertura",
        2 => "Regularización",
        3 => "Cierre",
        4 => "Rectificación",
        _ => EsAutomatico ? "Automático" : "Manual"
    };
}

/// <summary>Línea de un asiento para la ventana de solo lectura.</summary>
public sealed record LineaAsientoMayor(int Orden, string Cuenta, string NombreCuenta, string Concepto, string? Documento, decimal Debe, decimal Haber);

/// <summary>
/// Cuadre de una cuenta en un ejercicio (tabla CuadresCuentas, contabilidad/mayor 2026-11-12): la casilla «Cuadrada» con el
/// saldo que tenía la cuenta al marcarla, y las notas (un memo que puede acumular la historia de varios ejercicios).
/// </summary>
public sealed record CuadreCuenta(int IdSociedadEjercicio, string Cuenta, bool Cuadrada, decimal? Saldo, string? Notas, string Operador, DateTime FechaHora);

/// <summary>Estado del cuadre de una cuenta en el ejercicio de trabajo (rojo, ámbar o verde).</summary>
public enum EstadoCuadre
{
    /// <summary>Sin movimientos ni notas: no hay nada que cuadrar.</summary>
    SinMovimientos,
    /// <summary>Rojo: ni notas ni casilla.</summary>
    SinCuadrar,
    /// <summary>Ámbar: con notas y sin la casilla, o con la casilla pero el saldo ha cambiado desde que se marcó.</summary>
    EnCurso,
    /// <summary>Verde: con la casilla y el mismo saldo que al marcarla.</summary>
    Cuadrada
}

/// <summary>Cuadre de una cuenta tal como se ve: estado, notas (las del ejercicio de trabajo o, si no tiene, las del último anterior) y aviso.</summary>
/// <param name="Heredadas">Las notas vienen de un ejercicio anterior: el de trabajo aún no tiene cuadre.</param>
/// <param name="Aviso">Por qué está en ámbar aunque se marcó como cuadrada (el saldo ha cambiado).</param>
public sealed record VistaCuadre(string Cuenta, EstadoCuadre Estado, string? Notas, bool Heredadas, CuadreCuenta? Registro, decimal Saldo, string? Aviso)
{
    public static VistaCuadre Vacia(string cuenta) => new(cuenta, EstadoCuadre.SinMovimientos, null, false, null, 0m, null);
}

/// <summary>Cambio de un apunte del registro de cambios (RegistroCambiosApuntes), para el historial del apunte.</summary>
public sealed record CambioApunteMayor(DateTime FechaHora, string Operador, string Motivo, string Operacion, string Campo, string? Antes, string? Despues, string Lote);
