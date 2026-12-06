using System.Globalization;

namespace ProConta.Contabilidad.TipologiasAsientos;

/// <summary>Programa que generó un asiento (contabilidad/asientos/analisis-por-tipologia-de-asientos): ProConta o el importador de ContaSol.</summary>
public enum ProgramaAsiento { ProConta, ContaSol }

/// <summary>
/// Qué se compara de cada apunte para decidir si dos asientos son iguales (decisión 2026-12-05 11:30): por defecto «Efecto fiscal», con
/// las cuentas fiscales del trimestre por subcuenta completa y el resto por su grupo («6···»); como alternativa, la cuenta de 4 cifras con
/// los grupos 2, 6 y 7 por grupo, la cuenta de 4 cifras o la de 3.
/// </summary>
public enum NivelComparacion { EfectoFiscal, CuatroCifrasConGrupos, CuatroCifras, TresCifras }

/// <summary>Origen con el que se agrupa la lista (las secciones de la maqueta v3).</summary>
public static class OrigenesTipologia
{
    public const string Compras = "Compras";
    public const string Ventas = "Ventas";
    public const string Bancos = "Bancos";
    public const string Nominas = "Nóminas";
    public const string Procesos = "Procesos";
    public const string Manuales = "Manuales";

    /// <summary>Todos, en el orden de la lista.</summary>
    public static readonly IReadOnlyList<string> Todos = [Compras, Ventas, Bancos, Nominas, Procesos, Manuales];
}

/// <summary>
/// Tipología de un asiento: su nombre, el origen con que se agrupa, los rasgos que la deciden, si se dedujo de las cuentas y si todos sus
/// asientos son una sola forma (<see cref="FirmaAsiento.FirmaUnica"/>, p. ej. «Regularización de IVA (ContaSol)»).
/// </summary>
public sealed record Tipologia(string Nombre, string Origen, IReadOnlyList<string> Rasgos, bool DeducidaDeCuentas = false, bool UnaForma = false);

/// <summary>Datos de la factura de compra de un asiento que deciden su tipología (FacturasCompra).</summary>
/// <param name="TipoOperacion">0 nacional, 1 intracomunitaria, 2 importación.</param>
/// <param name="TipoProducto">1 servicios, 2 bienes; null si no consta.</param>
/// <param name="TipoRetencion">1 actividades y profesionales, 2 arrendamientos; null sin clase.</param>
/// <param name="Actividad">Actividad de IVA del centro de coste de la factura; null si usa las cuentas generales.</param>
/// <param name="Deducible">Deducción de la actividad en la fecha de la factura: 0 no deducible, 1 prorrata, 2 al 100 %; null sin actividad.</param>
public sealed record CompraTipologia(
    int IdRegistro, int TipoOperacion, int? TipoProducto, bool InversionSujetoPasivo, decimal PorcentajeRetencion, byte? TipoRetencion,
    decimal ImporteRetencion, decimal Suplido, string? ConceptoGasto, bool Rectificativa, bool Anulacion, string? Actividad, byte? Deducible);

/// <summary>Datos de la factura de venta de un asiento que deciden su tipología (Facturas y LineasFactura).</summary>
public sealed record VentaTipologia(
    int IdFactura, string TipoFactura, bool Rectificativa, bool Anulacion, decimal Retencion, bool Suplidos, string? Actividad);

/// <summary>Lo que dice el libro de IVA (soportado o repercutido) del asiento: tipos con cuota, exención y deducción.</summary>
/// <param name="Tipos">Tipos de IVA con cuota, sin repetir y en orden.</param>
/// <param name="PorcentajeDeducible">El menor porcentaje deducible de sus desgloses con cuota (solo soportado); null si no hay.</param>
public sealed record LibroIvaTipologia(
    bool Soportado, IReadOnlyList<decimal> Tipos, bool Exenta, bool NoSujeta, bool InversionSujetoPasivo, bool BienInversion, int? TipoOperacion,
    decimal? PorcentajeDeducible);

/// <summary>Movimiento bancario (línea N43) que contabiliza el asiento.</summary>
/// <param name="Sentido">D cargo (sale dinero) o H abono.</param>
/// <param name="ReciboRemesa">La línea es un recibo de un extracto ficticio (remesa o devolución explotada).</param>
public sealed record LineaN43Tipologia(int IdLinea, char Sentido, string? ConceptoComun, bool ReciboRemesa);

/// <summary>Documentos de un asiento con lo que hace falta para su tipología; todo null si no tiene.</summary>
public sealed record DocumentosTipologia(CompraTipologia? Compra = null, VentaTipologia? Venta = null, LibroIvaTipologia? Libro = null, LineaN43Tipologia? Linea = null)
{
    public static DocumentosTipologia Ninguno { get; } = new();
    public bool Alguno => Compra is not null || Venta is not null || Libro is not null || Linea is not null;
}

/// <summary>Un apunte de la firma: el lado (D o H) y la cuenta al nivel de comparación.</summary>
public sealed record ApunteFirma(char Lado, string Cuenta)
{
    public override string ToString() => $"{Lado} {Cuenta}";
}

/// <summary>Estado de revisión de una forma (decisión 2026-12-04 18:05).</summary>
public enum EstadoForma { SinRevisar, Revisada, ParaRevisar, Nueva }

/// <summary>Marca guardada de una forma (tabla FormasAsientoRevisadas).</summary>
/// <param name="Clave">Clave de la forma (<see cref="ClaveForma.De"/>).</param>
/// <param name="Revisada">True: revisada; false: marcada para revisar.</param>
public sealed record RevisionForma(string Clave, ProgramaAsiento Programa, string Tipologia, NivelComparacion Nivel, string Firma, bool Revisada,
    string Operador, DateTime Cuando, string? Nota);

/// <summary>Textos comunes.</summary>
public static class TextoTipologias
{
    internal static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Programa(ProgramaAsiento p) => p == ProgramaAsiento.ContaSol ? "ContaSol" : "ProConta";

    public static string Nivel(NivelComparacion n) => n switch
    {
        NivelComparacion.CuatroCifras => "Cuenta de 4 cifras",
        NivelComparacion.TresCifras => "Cuenta de 3 cifras",
        NivelComparacion.EfectoFiscal => "Efecto fiscal",
        _ => "Cuenta de 4 cifras; gastos, ingresos e inversión por grupo",
    };

    /// <summary>Código corto que se guarda con la revisión.</summary>
    public static string CodigoNivel(NivelComparacion n) => n switch { NivelComparacion.EfectoFiscal => "F", NivelComparacion.CuatroCifras => "4", NivelComparacion.TresCifras => "3", _ => "4G" };

    public static NivelComparacion NivelDeCodigo(string? codigo) => (codigo ?? "").Trim() switch { "F" => NivelComparacion.EfectoFiscal, "4" => NivelComparacion.CuatroCifras, "3" => NivelComparacion.TresCifras, _ => NivelComparacion.CuatroCifrasConGrupos };

    public static string Estado(EstadoForma e) => e switch
    {
        EstadoForma.Revisada => "Revisada",
        EstadoForma.ParaRevisar => "Para revisar",
        EstadoForma.Nueva => "Forma nueva",
        _ => "Sin revisar",
    };

    public static string Porcentaje(decimal p) => p.ToString("0.##", Es) + " %";

    /// <summary>«a», «a y b», «a, b y c».</summary>
    public static string Enumerar(IReadOnlyList<string> partes) => partes.Count switch
    {
        0 => "",
        1 => partes[0],
        _ => string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1],
    };
}
