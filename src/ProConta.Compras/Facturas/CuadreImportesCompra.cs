using System.Globalization;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Regla única de cuadre de los importes de una factura de compra, la misma en la ficha y en la lista de Facturas recibidas
/// (compras/pantallas 2026-12-12): base + cuota + importes del DUA (IVA de importación y aranceles) − retención + suplido = total,
/// con hasta <see cref="AsientoCompra.ToleranciaRedondeo"/> de diferencia, que el asiento ajusta con un apunte de redondeo.
/// </summary>
public static class CuadreImportesCompra
{
    /// <summary>Texto de lo pendiente cuando los importes no cuadran; el detalle va detrás, entre paréntesis.</summary>
    public const string Pendiente = "importes que cuadren";

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Importes que suman al total; null en base, cuota o total si no están.</summary>
    public readonly record struct Importes(decimal? Base, decimal? Cuota, decimal IvaDua, decimal Aranceles, decimal? Retencion, decimal? Suplido, decimal? Total);

    /// <summary>Suma de las partes menos el total; null si falta la base, la cuota o el total.</summary>
    public static decimal? Diferencia(Importes i) => i.Base is { } b && i.Cuota is { } c && i.Total is { } t
        ? b + c + i.IvaDua + i.Aranceles - (i.Retencion ?? 0m) + (i.Suplido ?? 0m) - t
        : null;

    public static bool Cuadra(Importes i) => Diferencia(i) is { } d && Math.Abs(d) <= AsientoCompra.ToleranciaRedondeo;

    /// <summary>
    /// Qué importes no cuadran, con las cifras: «base 10,62 + IVA 2,23 + DUA 22,22 = 35,07 €, y el total es 35,00 € (faltan
    /// 0,07 €)». Si falta la base o la cuota, lo dice.
    /// </summary>
    public static string Detalle(Importes i)
    {
        if (i.Total is null) return "falta el total";
        if (i.Base is null || i.Cuota is null)
            return i.Base is null && i.Cuota is null ? "falta la base imponible y el IVA" : i.Base is null ? "falta la base imponible" : "falta el IVA";
        var partes = new List<string> { $"base {N(i.Base.Value)}", $"IVA {N(i.Cuota.Value)}" };
        if (i.IvaDua != 0m) partes.Add($"DUA {N(i.IvaDua)}");
        if (i.Aranceles != 0m) partes.Add($"aranceles {N(i.Aranceles)}");
        var texto = string.Join(" + ", partes);
        if ((i.Retencion ?? 0m) != 0m) texto += $" − retención {N(i.Retencion!.Value)}";
        if ((i.Suplido ?? 0m) != 0m) texto += $" + suplido {N(i.Suplido!.Value)}";
        var d = Diferencia(i)!.Value;
        var suma = i.Total.Value + d;
        return $"{texto} = {N(suma)} €, y el total es {N(i.Total.Value)} € " +
            (d > 0m ? $"(sobran {N(d)} €)" : $"(faltan {N(-d)} €)");
    }

    /// <summary>Línea de lo pendiente: «importes que cuadren (detalle)».</summary>
    public static string TextoPendiente(Importes i) => $"{Pendiente} ({Detalle(i)})";

    /// <summary>Si una línea de lo pendiente es la de los importes.</summary>
    public static bool EsPendienteImportes(string linea) => linea.StartsWith(Pendiente, StringComparison.Ordinal);

    private static string N(decimal v) => v.ToString("#,##0.00", Es);
}
