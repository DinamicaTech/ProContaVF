using System.Globalization;
using System.Text.RegularExpressions;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Despacho de aduanas sin el bloque DUA rellenado (compras/factura-compra/tipo-de-operacion 2026-12-09 19:59): el reconocimiento deja el IVA
/// de importación que el transitario cobra como suplido en un tramo al 0 % del desglose. Esos tramos pasan al bloque DUA como IVA de
/// importación, con la base calculada al tipo general y el número del DUA si el PDF lo trae.
/// </summary>
public static partial class ReglasDua
{
    /// <summary>Tipo con el que se calcula la base del DUA a partir de su IVA (el general; el operador puede cambiar la base).</summary>
    public const decimal TipoGeneral = 21m;

    /// <summary>Base del DUA que corresponde a su IVA al tipo dado: IVA / 0,21 redondeada a céntimos.</summary>
    public static decimal BaseDeCuota(decimal cuota, decimal tipo = TipoGeneral) =>
        tipo == 0m ? 0m : Math.Round(cuota * 100m / tipo, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Número del DUA (MRN español: año con dos cifras, «ES» y 14 caracteres, p. ej. 26ES00281110123456) que aparece en el texto del PDF;
    /// admite espacios entre los grupos. Null si no hay ninguno o hay varios distintos.
    /// </summary>
    public static string? NumeroEnTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var numeros = PatronNumero().Matches(texto.ToUpperInvariant())
            .Select(m => new string(m.Value.Where(char.IsAsciiLetterOrDigit).ToArray()))
            .Where(n => n.Length == 18 && n.Skip(4).Any(char.IsAsciiDigit))
            .Distinct(StringComparer.Ordinal).ToList();
        return numeros.Count == 1 ? numeros[0] : null;
    }

    [GeneratedRegex(@"(?<![0-9A-Z])\d{2} ?ES ?(?:[0-9A-Z] ?){13}[0-9A-Z](?![0-9A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex PatronNumero();

    /// <summary>
    /// En un despacho de aduanas con el bloque DUA vacío, quita del desglose los tramos al 0 % (sin cuota) y pone su suma como IVA de
    /// importación del DUA, con la base al tipo general y el número del DUA del PDF. El total no cambia. Devuelve lo que ha pasado (0 si nada).
    /// </summary>
    public static decimal PasarTramosSinIva(FacturaCompra f, string? textoPdf)
    {
        if (f.TipoFactura != TipoFacturaCompra.DespachoAduanas || DuaConDatos(f.NumeroDua, f.BaseImportacion, f.CuotaImportacion, f.Aranceles)) return 0m;
        var sinIva = f.Desgloses.Where(EsTramoSinIva).ToList();
        var suma = sinIva.Sum(d => d.BaseImponible);
        if (sinIva.Count == 0 || suma == 0m) return 0m;
        foreach (var d in sinIva) f.Desgloses.Remove(d);
        if (f.BaseImponible is { } b) f.BaseImponible = b - suma;
        f.CuotaImportacion = suma;
        f.BaseImportacion = BaseDeCuota(suma);
        f.NumeroDua = NumeroEnTexto(textoPdf);
        f.CuentaAranceles ??= FacturaCompra.CuentaArancelesPorDefecto;
        return suma;
    }

    /// <summary>Tramo del desglose que pasa al DUA: tipo 0 % y sin cuota.</summary>
    public static bool EsTramoSinIva(DesgloseFacturaCompra d) => d.TipoIva == 0m && d.CuotaIva == 0m;

    /// <summary>El bloque DUA ya tiene algo escrito: entonces no se toca.</summary>
    public static bool DuaConDatos(string? numero, decimal? @base, decimal? cuota, decimal? aranceles) =>
        !string.IsNullOrWhiteSpace(numero) || (@base ?? 0m) != 0m || (cuota ?? 0m) != 0m || (aranceles ?? 0m) != 0m;

    /// <summary>
    /// Avisos del reconocimiento que dejan de tener sentido cuando la parte sin IVA es el IVA de importación del DUA: «El desglose suma X,
    /// pero el total etiquetado es Y» y «X del total no llevan IVA (…) se ponen en un tramo al 0 %».
    /// </summary>
    public static bool EsAvisoParteSinIva(string aviso) =>
        aviso.StartsWith("El desglose suma ", StringComparison.Ordinal) && aviso.Contains("pero el total etiquetado es", StringComparison.Ordinal)
        || aviso.Contains("del total no llevan IVA", StringComparison.Ordinal) && aviso.Contains("tramo al 0 %", StringComparison.Ordinal);

    /// <summary>Nota que sustituye a esos avisos: «22,22 € pasan a IVA de importación del DUA.».</summary>
    public static string NotaPasoAlDua(decimal cuota) =>
        $"{cuota.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € pasan a IVA de importación del DUA.";
}
