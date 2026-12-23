using System.Globalization;
using ProConta.Datos.Persistencia;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Qué pasa con el movimiento del banco de una factura que se anula como duplicada (compras/factura-compra 2026-12-23): pasa a la factura buena si
/// hay una sola posible duplicada que cuadra en importe y no está conciliada con otro movimiento; si no, la duplicada se desenlaza y el movimiento
/// se queda sin factura, con su cuenta y su asiento, para conciliarlo en Líneas N43 › «Buscar por importe».
/// </summary>
internal static class TrasladoBancoDuplicada
{
    /// <summary>Diferencia de importe que se admite entre el movimiento y la factura buena (como en las posibles duplicadas).</summary>
    internal const decimal Tolerancia = 0.02m;

    /// <summary>
    /// Traslada o desenlaza el movimiento de <paramref name="idDuplicada"/>, dentro de la transacción de la anulación. Devuelve qué ha hecho, para el
    /// aviso, o "" si la factura no estaba conciliada con el banco.
    /// </summary>
    /// <param name="buenas">Las posibles duplicadas de la factura (las otras facturas con las que choca).</param>
    internal static async Task<string> TrasladarAsync(ISesionDatos s, int idDuplicada, IReadOnlyCollection<int> buenas)
    {
        var valor = await s.EscalarAsync("SELECT LineaN43 FROM FacturasCompra WHERE IdRegistro = ?", idDuplicada);
        var linea = valor is null or DBNull ? 0 : Convert.ToInt32(valor, CultureInfo.InvariantCulture);
        if (linea <= 0) return "";

        // El importe del movimiento; si ya no se encuentra, el total de la duplicada, que es con lo que se concilió.
        var movimiento = await s.EscalarAsync("SELECT Importe FROM LineasExtractoBancario WHERE IdLineaExtractoBancario = ?", linea);
        var importe = movimiento is null or DBNull
            ? Math.Abs(Convert.ToDecimal(await s.EscalarAsync("SELECT ImporteTotal FROM FacturasCompra WHERE IdRegistro = ?", idDuplicada) ?? 0m, CultureInfo.InvariantCulture))
            : Math.Abs(Convert.ToDecimal(movimiento, CultureInfo.InvariantCulture));

        var candidatas = new List<(int Id, string Numero)>();
        foreach (var id in buenas.Where(b => b != idDuplicada).Distinct())
        {
            var fila = await s.ConsultarAsync("SELECT NumeroFactura, ImporteTotal, LineaN43, Duplicada FROM FacturasCompra WHERE IdRegistro = ?",
                x => (Numero: x.Texto("NumeroFactura")?.Trim() ?? "", Total: x.DecimalNulo("ImporteTotal"), Linea: x.EnteroNulo("LineaN43") ?? 0, Duplicada: x.Logico("Duplicada")), id);
            if (fila is not [var f] || f.Duplicada || f.Linea > 0 || f.Total is not decimal total) continue;
            if (Math.Abs(Math.Abs(total) - importe) <= Tolerancia) candidatas.Add((id, f.Numero));
        }

        await s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = NULL WHERE IdRegistro = ?", idDuplicada);
        var texto = $"el movimiento {linea.ToString(CultureInfo.InvariantCulture)} del banco";
        if (candidatas is [var buena])
        {
            await s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = ? WHERE IdRegistro = ? AND (LineaN43 IS NULL OR LineaN43 = 0)", linea, buena.Id);
            return $" He pasado {texto} a la factura {(buena.Numero.Length > 0 ? buena.Numero : "buena")}, que es la que se pagó con él.";
        }
        return $" He quitado {texto} de la factura duplicada: concílialo con la buena en Líneas N43 › «Buscar por importe»" +
               (candidatas.Count > 1 ? ", porque hay más de una que cuadra con su importe." : ".");
    }
}
