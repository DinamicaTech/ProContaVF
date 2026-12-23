using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Compras.Integraciones;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Una línea de la factura de comisión de Airbnb: una factura o nota de crédito de Airbnb (AIUC-…, «-CN-n» en las notas de crédito) de una reserva
/// (código de confirmación HM…), con su comisión (negativa en las notas de crédito).
/// </summary>
public sealed record LineaComisionReserva(string Documento, string Codigo, decimal Importe)
{
    public bool Abono => Documento.Contains("-CN-", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Lee las líneas por reserva del PDF de la factura de comisión de Airbnb (facturacion/reservas/compensacion-comision/pantalla 2026-12-23): el
/// formato antiguo (número, fecha del servicio, código, comisión) y el nuevo (con el tipo de documento y la fecha de llegada). Sin líneas si el
/// texto no es de Airbnb.
/// </summary>
public static partial class LectorComisionAirbnb
{
    [GeneratedRegex(@"(AIUC-\d+-ES-\s*\d+(?:\s*-\s*CN-\d+)?)\s+\d{4}-\d\d-\d\d\s+(HM[A-Z0-9]{6,12})\s+(?:(?:Factura|Nota\s+de\s+cr[ée]dito)\s+)?(?:\d{4}-\d\d-\d\d\s+)?(-?[\d.]*\d,\d\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex Linea();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacios();

    public static IReadOnlyList<LineaComisionReserva> Leer(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return [];
        var plano = Espacios().Replace(texto, " ");
        var r = new List<LineaComisionReserva>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Linea().Matches(plano))
        {
            var documento = Espacios().Replace(m.Groups[1].Value, "");
            if (!vistos.Add(documento)) continue;
            var importe = decimal.Parse(m.Groups[3].Value.Replace(".", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture);
            r.Add(new LineaComisionReserva(documento, m.Groups[2].Value.ToUpperInvariant(), importe));
        }
        return r;
    }

    public static IReadOnlyList<LineaComisionReserva> LeerPdf(string rutaPdf) =>
        Leer(string.Join('\n', new ExtractorPdfPig().Extraer(rutaPdf).Paginas.Select(p => p.Texto)));
}
