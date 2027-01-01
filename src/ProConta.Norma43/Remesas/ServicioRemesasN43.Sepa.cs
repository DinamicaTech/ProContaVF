using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Lineas;

namespace ProConta.Norma43.Remesas;

/// <summary>
/// Remesa SEPA emitida desde ProContaVF que puede ser la de una línea N43: su número y las facturas que cobra la línea. Si el banco
/// abona el total (lo normal), entran también los recibos marcados como devueltos antes del cargo: su devolución llega después como
/// cargo aparte. Si abona el total menos los devueltos (<paramref name="Neto"/>), solo los no devueltos.
/// </summary>
public sealed record RemesaSepaEmitida(int Id, string Numero, DateTime FechaCargo, decimal Importe, IReadOnlyList<int> Facturas, bool Neto = false);

/// <summary>
/// Enlace con las remesas SEPA emitidas (facturacion/remesas-sepa, derivado en norma43/remesas 2026-12-12): con una remesa emitida
/// la explosión deja de adivinar. Una remesa generada o enviada de la misma cuenta bancaria, por el mismo importe (o por ese importe
/// menos sus recibos ya marcados como devueltos) y con la fecha de cargo a ±<see cref="DiasRemesaSepa"/> días del abono es la de la
/// línea: la propuesta marca exactamente sus facturas; al explotar, la remesa queda CARGADA y sus recibos COBRADOS con su línea (los
/// marcados como devueltos siguen devueltos, con su línea de cobro); deshacer la explosión la devuelve a ENVIADA. Al conciliar la línea
/// de una devolución, los recibos marcados como devueltos vienen ya elegidos y quedan con su línea de devolución.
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
            "SELECT IdRemesaSEPA, Numero, FechaCargo, Importe FROM RemesasSEPA WHERE IdSociedad = ? AND Estado IN ('GENERADA', 'ENVIADA') AND IdCuentaBancaria = ? AND LineaN43 IS NULL",
            f => (Id: f.Entero("IdRemesaSEPA"), Numero: f.Texto("Numero") ?? "", Fecha: f.Fecha("FechaCargo").Date, Importe: f.Decimal("Importe")), idSociedad, cuenta);
        foreach (var r in remesas.Where(x => Math.Abs((x.Fecha - l.FechaOperacion.Date).TotalDays) <= DiasRemesaSepa)
                     .OrderBy(x => Math.Abs((x.Fecha - l.FechaOperacion.Date).TotalDays)).ThenBy(x => x.Id))
        {
            var recibos = await s.ConsultarAsync("SELECT IdFactura, Importe, Estado FROM RecibosSEPA WHERE IdRemesaSEPA = ? AND Estado IN ('PENDIENTE', 'DEVUELTO') AND LineaN43 IS NULL",
                f => (Factura: f.Entero("IdFactura"), Importe: f.Decimal("Importe"), Devuelto: f.Texto("Estado") == "DEVUELTO"), r.Id);
            if (r.Importe == l.Importe)
                return new RemesaSepaEmitida(r.Id, r.Numero, r.Fecha, r.Importe, ConFactura(recibos.Select(x => x.Factura)));
            var netos = recibos.Where(x => !x.Devuelto).ToList();
            if (netos.Count > 0 && netos.Count < recibos.Count && netos.Sum(x => x.Importe) == l.Importe)
                return new RemesaSepaEmitida(r.Id, r.Numero, r.Fecha, l.Importe, ConFactura(netos.Select(x => x.Factura)), Neto: true);
        }
        return null;
    }

    /// <summary>Los recibos cuya factura se eliminó después de enviar la remesa llevan su IdFactura en negativo: no hay factura que cobrar (facturacion/factura-venta 2027-01-01).</summary>
    private static List<int> ConFactura(IEnumerable<int> ids) => ids.Where(id => id > 0).ToList();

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
    /// Tras explotar la línea: si casa con una remesa emitida y todas sus facturas se han cobrado con ella, la remesa queda CARGADA con
    /// la línea y sus recibos COBRADOS, cada uno con su línea de recibo; los marcados como devueltos siguen DEVUELTOS, con su línea.
    /// </summary>
    private static async Task<string?> CerrarRemesaSepaAsync(ISesionDatos s, string idSociedad, LineaN43 l, IReadOnlyDictionary<int, int> lineaPorFactura)
    {
        if (await RemesaSepaDeLineaAsync(s, idSociedad, l) is not { } r || r.Facturas.Count == 0 || !r.Facturas.All(lineaPorFactura.ContainsKey)) return null;
        await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = 'CARGADA', LineaN43 = ? WHERE IdRemesaSEPA = ?", l.Id, r.Id);
        foreach (var f in r.Facturas)
        {
            await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'COBRADO', LineaN43 = ? WHERE IdRemesaSEPA = ? AND IdFactura = ? AND Estado = 'PENDIENTE'", lineaPorFactura[f], r.Id, f);
            await s.EjecutarAsync("UPDATE RecibosSEPA SET LineaN43 = ? WHERE IdRemesaSEPA = ? AND IdFactura = ? AND Estado = 'DEVUELTO' AND LineaN43 IS NULL", lineaPorFactura[f], r.Id, f);
        }
        await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'COBRADO' WHERE IdRemesaSEPA = ? AND IdFactura < 0 AND Estado = 'PENDIENTE'", r.Id);
        return r.Numero;
    }

    /// <summary>Al deshacer la explosión de la línea: su remesa emitida vuelve a ENVIADA, sus recibos cobrados a PENDIENTE y los devueltos pierden su línea de cobro.</summary>
    private static async Task ReabrirRemesaSepaAsync(ISesionDatos s, int idLinea)
    {
        var ids = await s.ConsultarAsync("SELECT IdRemesaSEPA FROM RemesasSEPA WHERE LineaN43 = ?", f => f.Entero("IdRemesaSEPA"), idLinea);
        foreach (var id in ids)
        {
            await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'PENDIENTE', LineaN43 = NULL WHERE IdRemesaSEPA = ? AND Estado = 'COBRADO'", id);
            await s.EjecutarAsync("UPDATE RecibosSEPA SET LineaN43 = NULL WHERE IdRemesaSEPA = ? AND Estado = 'DEVUELTO'", id);
            await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = 'ENVIADA', LineaN43 = NULL WHERE IdRemesaSEPA = ?", id);
        }
    }

    /// <summary>
    /// Líneas de recibo (de las cobradas por <paramref name="recibos"/>) cuyo recibo SEPA está marcado como devuelto y aún sin su línea
    /// de devolución: son las que se proponen al conciliar una devolución.
    /// </summary>
    private static async Task<IReadOnlySet<int>> RecibosSepaDevueltosAsync(ISesionDatos s, IReadOnlyList<ReciboCobrado> recibos)
    {
        var r = new HashSet<int>();
        if (recibos.Count == 0) return r;
        var lista = ConsultaLineasN43.Lista(recibos.Select(x => x.IdLineaRecibo));
        foreach (var id in await s.ConsultarAsync($"SELECT LineaN43 FROM RecibosSEPA WHERE Estado = 'DEVUELTO' AND LineaN43Devolucion IS NULL AND LineaN43 IN ({lista})", f => f.Entero("LineaN43")))
            r.Add(id);
        return r;
    }

    /// <summary>
    /// Al conciliar la devolución: el recibo SEPA cobrado por <paramref name="idLineaCobro"/> queda con su línea de devolución; si no
    /// estaba marcado como devuelto (la devolución solo ha llegado por N43), se marca con esa fecha y sin motivo.
    /// </summary>
    private static async Task AnotarDevolucionSepaAsync(ISesionDatos s, int idFactura, int idLineaCobro, int idLineaDevolucion, DateTime fecha)
    {
        if (await s.EjecutarAsync("UPDATE RecibosSEPA SET LineaN43Devolucion = ? WHERE IdFactura = ? AND LineaN43 = ? AND Estado = 'DEVUELTO' AND LineaN43Devolucion IS NULL",
                idLineaDevolucion, idFactura, idLineaCobro) > 0) return;
        await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'DEVUELTO', LineaN43Devolucion = ?, FechaDevolucion = ?, OrigenDevolucion = 'N43' WHERE IdFactura = ? AND LineaN43 = ? AND Estado = 'COBRADO'",
            idLineaDevolucion, fecha.Date, idFactura, idLineaCobro);
    }

    /// <summary>Al deshacer la conciliación de la devolución: el recibo SEPA pierde su línea de devolución; si solo se supo por N43, vuelve a cobrado.</summary>
    private static async Task QuitarDevolucionSepaAsync(ISesionDatos s, int idFactura, int idLineaDevolucion)
    {
        await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = 'COBRADO', LineaN43Devolucion = NULL, FechaDevolucion = NULL, OrigenDevolucion = NULL, MotivoDevolucion = NULL, Decision = NULL " +
            "WHERE IdFactura = ? AND LineaN43Devolucion = ? AND OrigenDevolucion = 'N43'", idFactura, idLineaDevolucion);
        await s.EjecutarAsync("UPDATE RecibosSEPA SET LineaN43Devolucion = NULL WHERE IdFactura = ? AND LineaN43Devolucion = ?", idFactura, idLineaDevolucion);
    }

    private static string TextoRemesaSepa(RemesaSepaEmitida r, int marcadas) =>
        string.Create(CultureInfo.GetCultureInfo("es-ES"),
            $"Casa con la remesa {r.Numero} emitida desde ProContaVF (cargo del {r.FechaCargo:dd/MM/yyyy}, {r.Importe:N2} €): vienen marcados exactamente sus {r.Facturas.Count} recibos") +
        (r.Neto ? ", sin los marcados como devueltos, que el banco no ha abonado." : ".") +
        (marcadas < r.Facturas.Count
            ? $" Atención: {r.Facturas.Count - marcadas} de sus facturas siguen cobradas por un recibo anterior cuya devolución no se ha conciliado: concilia antes la línea de esa devolución («Conciliar facturas devueltas…») y vuelve a abrir esta remesa."
            : "");
}
