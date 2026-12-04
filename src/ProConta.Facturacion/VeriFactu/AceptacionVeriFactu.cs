using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>
/// El alta aceptada por la AEAT de una factura (facturacion/verifactu/pdf-qr): en qué entorno se aceptó, la URL de validación que va en
/// el QR y el CSV. Sale del último intento aceptado, de modo que regenerar el PDF no cambia número, huella ni QR.
/// </summary>
public sealed record AceptacionVeriFactu(EntornoVeriFactu Entorno, string? UrlValidacion, string? Csv)
{
    /// <summary>Aceptada en el entorno de pruebas de la AEAT: la factura no tiene validez fiscal.</summary>
    public bool Pruebas => Entorno == EntornoVeriFactu.Pruebas;

    /// <summary>El último alta aceptada (ACEPTADO o ACEPTADO_DUPLICADO) de la factura; null si la AEAT no la ha aceptado nunca.</summary>
    public static Task<AceptacionVeriFactu?> LeerAsync(IBaseDatos bd, int idFactura) =>
        bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync(
                "SELECT e.NumeroIntento, e.Entorno, e.URLValidacion, r.CSV FROM VeriFactuEnvios AS e INNER JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio " +
                "WHERE e.IdFactura = ? AND e.TipoRegistro = 'ALTA' AND r.ResultCode IN ('ACEPTADO', 'ACEPTADO_DUPLICADO') ORDER BY e.NumeroIntento DESC",
                x => new AceptacionVeriFactu(TextosVeriFactu.Entorno(x.Texto("Entorno")), x.Texto("URLValidacion"), x.Texto("CSV")), idFactura);
            return filas.Count == 0 ? null : filas[0];
        });
}

/// <summary>
/// URL del QR tributario (orden HAC/1177/2024, art. 21): la sede de validación del entorno con el NIF del emisor, el número, la fecha de
/// expedición (dd-MM-aaaa) y el importe total del registro (con punto decimal). Se usa cuando el envío aceptado no guardó la suya.
/// </summary>
public static class QrVeriFactu
{
    public const string ValidacionPruebas = "https://prewww2.aeat.es/wlpl/TIKE-CONT/ValidarQR";
    public const string ValidacionProduccion = "https://www2.agenciatributaria.gob.es/wlpl/TIKE-CONT/ValidarQR";

    public static string Url(EntornoVeriFactu entorno, string nifEmisor, string numero, DateTime fechaExpedicion, decimal importeTotal) =>
        (entorno == EntornoVeriFactu.Produccion ? ValidacionProduccion : ValidacionPruebas) +
        "?nif=" + Uri.EscapeDataString(nifEmisor.Trim().ToUpperInvariant()) +
        "&numserie=" + Uri.EscapeDataString(numero.Trim()) +
        "&fecha=" + fechaExpedicion.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture) +
        "&importe=" + importeTotal.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>La URL del QR de una factura aceptada: la que guardó su envío o, si no la tiene, la calculada con su registro.</summary>
    public static string? DeFactura(FacturaVenta f, AceptacionVeriFactu aceptacion)
    {
        if (!string.IsNullOrWhiteSpace(aceptacion.UrlValidacion)) return aceptacion.UrlValidacion.Trim();
        if (f.NumeroFactura is null || f.FechaFactura is null) return null;
        var registro = TraductorVeriFactu.Traducir(f);
        return Url(aceptacion.Entorno, registro.NifEmisor, registro.NumeroFactura, registro.FechaExpedicion, registro.ImporteTotal);
    }
}
