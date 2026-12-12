using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Lineas;

namespace ProConta.Norma43.Remesas;

/// <summary>Remesa SEPA emitida desde ProContaVF que puede ser la de una línea N43: su número y las facturas de sus recibos pendientes.</summary>
public sealed record RemesaSepaEmitida(int Id, string Numero, DateTime FechaCargo, decimal Importe, IReadOnlyList<int> Facturas);

/// <summary>
/// Enlace con las remesas SEPA emitidas (facturacion/remesas-sepa, derivado en norma43/remesas 2026-12-12): con una remesa emitida
/// la explosión deja de adivinar. Una remesa generada o enviada de la misma cuenta bancaria, por el mismo importe y con la fecha de
/// cargo a ±<see cref="DiasRemesaSepa"/> días del abono es la de la línea: la propuesta marca exactamente sus facturas; al explotar,
/// la remesa queda CARGADA y sus recibos COBRADOS con su línea; deshacer la explosión la devuelve a ENVIADA.
/// </summary>
public sealed partial class ServicioRemesasN43
{
    /// <summary>Días como mucho entre la fecha de cargo de la remesa emitida y la del abono del banco.</summary>
    public const int DiasRemesaSepa = 5;

    /// <summary>Remesa emitida que casa con la línea (la de fecha de cargo más cercana); null si ninguna.</summary>
    internal static async Task<RemesaSepaEmitida?> RemesaSepaDeLineaAsync(ISesionDatos s, string idSociedad, LineaN43 l)
    {
        if (l.IdCuentaBancaria is not int cuenta) return null;
        var remesas = await s.ConsultarAsync(
            "SELECT IdRemesaSEPA, Numero, FechaCargo, Importe FROM RemesasSEPA WHERE IdSociedad = ? AND Estado IN ('GENERADA', 'ENVIADA') AND IdCuentaBancaria = ? " +
            "AND Importe = ? AND LineaN43 IS NULL",
            f => (Id: f.Entero("IdRemesaSEPA"), Numero: f.Texto("Numero") ?? "", Fecha: f.Fecha("FechaCargo").Date, Importe: f.Decimal("Importe")), idSociedad, cuenta, l.Importe);
        var r = remesas.Where(x => Math.Abs((x.Fecha - l.FechaOperacion.Date).TotalDays) <= DiasRemesaSepa)
            .OrderBy(x => Math.Abs((x.Fecha - l.FechaOperacion.Date).TotalDays)).ThenBy(x => x.Id).FirstOrDefault();
        if (r.Numero is null or "") return null;
        var facturas = await s.ConsultarAsync("SELECT IdFactura FROM RecibosSEPA WHERE IdRemesaSEPA = ? AND Estado = 'PENDIENTE'", f => f.Entero("IdFactura"), r.Id);
        return new RemesaSepaEmitida(r.Id, r.Numero, r.Fecha, r.Importe, facturas);
    }

    /// <summary>
    /// Propuesta con una remesa emitida: sus facturas marcadas (aunque sean de otro mes, como las devueltas que se reintentan) y las demás
    /// del mes sin marcar.
    /// </summary>
    private static async Task<IReadOnlyList<CandidataRemesa>> CandidatasRemesaSepaAsync(ISesionDatos s, string idSociedad, RemesaSepaEmitida remesa,
        IReadOnlyList<FacturaRemesa> delMes)
    {
        var suyas = new List<FacturaRemesa>();
        var pendientes = await CobrosFacturasN43.PendientesAsync(s, remesa.Facturas);
        foreach (var id in remesa.Facturas.Where(pendientes.Contains))
            if (await FacturaAsync(s, idSociedad, id) is { } f) suyas.Add(f);
        var ids = suyas.Select(f => f.Id).ToHashSet();
        return suyas.OrderBy(f => f.Numero, StringComparer.Ordinal).Select(f => new CandidataRemesa(f, true))
            .Concat(delMes.Where(f => f.Sepa && !ids.Contains(f.Id)).OrderBy(f => f.Numero, StringComparer.Ordinal).Select(f => new CandidataRemesa(f, false)))
            .ToList();
    }

    /// <summary>
    /// Tras explotar la línea: si casa con una remesa emitida y todas sus facturas pendientes se han cobrado con ella, la remesa queda
    /// CARGADA con la línea y sus recibos COBRADOS, cada uno con su línea de recibo.
    /// </summary>
    private static async Task<string?> CerrarRemesaSepaAsync(ISesionDatos s, string idSociedad, LineaN43 l, IReadOnlyDictionary<int, int> lineaPorFactura)
    {
        if (await RemesaSepaDeLineaAsync(s, idSociedad, l) is not { } r || r.Facturas.Count == 0 || !r.Facturas.All(lineaPorFactura.ContainsKey)) return null;
        await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = 'CARGADA', LineaN43 = ? WHERE IdRemesaSEPA = ?", l.Id, r.Id);
        foreach (var f in r.Facturas)
            await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'COBRADO', LineaN43 = ? WHERE IdRemesaSEPA = ? AND IdFactura = ? AND Estado = 'PENDIENTE'", lineaPorFactura[f], r.Id, f);
        return r.Numero;
    }

    /// <summary>Al deshacer la explosión de la línea: su remesa emitida vuelve a ENVIADA y sus recibos cobrados a PENDIENTE.</summary>
    private static async Task ReabrirRemesaSepaAsync(ISesionDatos s, int idLinea)
    {
        var ids = await s.ConsultarAsync("SELECT IdRemesaSEPA FROM RemesasSEPA WHERE LineaN43 = ?", f => f.Entero("IdRemesaSEPA"), idLinea);
        foreach (var id in ids)
        {
            await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'PENDIENTE', LineaN43 = NULL WHERE IdRemesaSEPA = ? AND Estado = 'COBRADO'", id);
            await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = 'ENVIADA', LineaN43 = NULL WHERE IdRemesaSEPA = ?", id);
        }
    }

    private static string TextoRemesaSepa(RemesaSepaEmitida r) => string.Create(CultureInfo.GetCultureInfo("es-ES"),
        $"Casa con la remesa {r.Numero} emitida desde ProContaVF (cargo del {r.FechaCargo:dd/MM/yyyy}, {r.Importe:N2} €): vienen marcados exactamente sus {r.Facturas.Count} recibos.");
}
