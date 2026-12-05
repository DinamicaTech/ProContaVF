namespace ProConta.Norma43.PayPal;

/// <summary>Qué es cada movimiento de PayPal para la contabilidad (norma43/integracion-con-paypal 2026-12-05 10:58).</summary>
public enum ClasePayPal
{
    /// <summary>Pago de empresa (o un movimiento que cuelga de él): va al extracto de PayPal.</summary>
    Empresa,
    /// <summary>Pago particular: no se contabiliza.</summary>
    Particular,
    /// <summary>Pago cubierto con saldo de PayPal: no se contabiliza, pero se busca su factura.</summary>
    Saldo,
    /// <summary>Cobro recibido (tasas turísticas…): no se contabiliza.</summary>
    Cobro,
    /// <summary>Movimiento que no cuelga de ningún pago (retenciones, conversiones sueltas…): no se contabiliza.</summary>
    Otro,
}

/// <summary>Clase de un movimiento, por qué y de qué pago cuelga.</summary>
/// <param name="IdPago">Pago del que cuelga el movimiento (el suyo, si es el pago); null si no cuelga de ninguno.</param>
/// <param name="Manual">La clase viene de la marca puesta a mano en el pago.</param>
/// <param name="VaAlExtracto">Si el movimiento genera una línea del extracto de PayPal: los de empresa, salvo conversiones de moneda y retenciones.</param>
/// <param name="EnParteConSaldo">Pago de empresa que la recarga desde el banco no cubre entero: la diferencia salió del saldo de PayPal.</param>
public sealed record ClasificacionPayPal(ClasePayPal Clase, string Motivo, string? IdPago, bool Manual, bool VaAlExtracto, bool EnParteConSaldo = false)
{
    public string Texto => Clase switch
    {
        ClasePayPal.Empresa => "Empresa",
        ClasePayPal.Particular => "Particular",
        ClasePayPal.Saldo => "Pagado con saldo",
        ClasePayPal.Cobro => "Cobro",
        _ => "",
    } + (Manual ? " (a mano)" : "");
}

/// <summary>
/// Regla de empresa de PayPal (norma43/integracion-con-paypal 2026-12-05 10:58, opción A del propietario). Cada pago saliente es:
/// de empresa si PayPal lo cubrió con una recarga desde la cuenta bancaria (T0300); particular si lo cubrió con tarjeta (T0700), también si
/// fue en parte con saldo y en parte con tarjeta; pagado con saldo si no hubo recarga. La marca puesta a mano en el pago manda sobre la
/// regla. Los movimientos que cuelgan de un pago por su referencia (la recarga, la conversión de moneda, la devolución, la retirada al banco o
/// el abono en tarjeta de esa devolución) toman su clase. Los cobros recibidos no se contabilizan (2026-12-05 09:10).
/// </summary>
public static class ClasificadorPayPal
{
    public const string MarcaEmpresa = "EMPRESA";
    public const string MarcaParticular = "PARTICULAR";

    /// <summary>Pago que sale de la cuenta PayPal hacia un comercio o persona (no una recarga, retirada o devolución), completado o pendiente.</summary>
    public static bool EsPagoSaliente(MovimientoPayPal m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return EventosPayPal.Grupo(m.Evento) == GrupoEventoPayPal.PagosYCobros && m.Importe < 0 && m.Estado is not ("V" or "D");
    }

    /// <summary>Cobro que entra en la cuenta PayPal (pagos recibidos).</summary>
    public static bool EsCobro(MovimientoPayPal m) => EventosPayPal.Grupo(m.Evento) == GrupoEventoPayPal.PagosYCobros && m.Importe > 0;

    /// <summary>
    /// Eventos que generan línea en el extracto cuando su pago es de empresa: el pago, su recarga (banco o tarjeta), sus devoluciones y
    /// anulaciones, la retirada al banco o el abono en tarjeta del dinero devuelto. Las conversiones de moneda no (el pago ya va en euros) ni
    /// las retenciones temporales, que se compensan solas.
    /// </summary>
    public static bool GeneraLinea(MovimientoPayPal m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var e = (m.Evento ?? "").ToUpperInvariant();
        return EsPagoSaliente(m) || e is "T0300" or "T0700" or "T0400" or "T0403" or "T0600" or "T0805"
            || (e.StartsWith("T11", StringComparison.Ordinal) && m.Importe > 0);
    }

    /// <summary>Clasifica todos los movimientos de una sociedad, por IdTransaccion.</summary>
    public static IReadOnlyDictionary<string, ClasificacionPayPal> Clasificar(IReadOnlyList<MovimientoPayPal> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        var pagos = movimientos.Where(EsPagoSaliente).GroupBy(m => m.IdTransaccion).ToDictionary(g => g.Key, g => g.First());
        var colgados = movimientos.Where(m => m.IdReferencia is not null && pagos.ContainsKey(m.IdReferencia) && !pagos.ContainsKey(m.IdTransaccion))
            .ToLookup(m => m.IdReferencia!);
        var clasePago = new Dictionary<string, ClasificacionPayPal>();
        foreach (var p in pagos.Values)
        {
            var hijos = colgados[p.IdTransaccion].ToList();
            var banco = hijos.Where(h => h.Evento == "T0300").Sum(h => h.ImporteEur ?? h.Importe);
            var tarjeta = hijos.Any(h => h.Evento == "T0700");
            var importe = Math.Abs(p.ImporteEur ?? p.Importe);
            var enParte = banco > 0 && !tarjeta && banco < importe;
            clasePago[p.IdTransaccion] = (p.Marca ?? "").Trim().ToUpperInvariant() switch
            {
                MarcaEmpresa => new(ClasePayPal.Empresa, "Marcado a mano como de empresa", p.IdTransaccion, true, true, enParte),
                MarcaParticular => new(ClasePayPal.Particular, "Marcado a mano como particular", p.IdTransaccion, true, false),
                _ when tarjeta => new(ClasePayPal.Particular, hijos.Where(h => h.Evento == "T0700").Sum(h => h.ImporteEur ?? h.Importe) < importe
                    ? "PayPal lo cubrió en parte con tarjeta y en parte con saldo: particular" : "PayPal lo cubrió con tarjeta: particular", p.IdTransaccion, false, false),
                _ when banco > 0 => new(ClasePayPal.Empresa, enParte ? "PayPal lo cubrió desde la cuenta bancaria, en parte con saldo" : "PayPal lo cubrió desde la cuenta bancaria",
                    p.IdTransaccion, false, true, enParte),
                _ => new(ClasePayPal.Saldo, "Sin recarga del banco ni de la tarjeta: pagado con saldo de PayPal", p.IdTransaccion, false, false),
            };
        }
        var r = new Dictionary<string, ClasificacionPayPal>();
        foreach (var m in movimientos)
        {
            if (r.ContainsKey(m.IdTransaccion)) continue;
            var idPago = pagos.ContainsKey(m.IdTransaccion) ? m.IdTransaccion : m.IdReferencia is { } x && pagos.ContainsKey(x) ? x : null;
            if (idPago is not null)
            {
                var c = clasePago[idPago];
                r[m.IdTransaccion] = c with { Motivo = idPago == m.IdTransaccion ? c.Motivo : $"Cuelga de un pago: {c.Motivo.ToLowerInvariant()}", VaAlExtracto = c.Clase == ClasePayPal.Empresa && GeneraLinea(m) };
            }
            else if (EsCobro(m)) r[m.IdTransaccion] = new(ClasePayPal.Cobro, "Cobro recibido: no se contabiliza", null, false, false);
            else r[m.IdTransaccion] = new(ClasePayPal.Otro, "No cuelga de ningún pago: no se contabiliza", null, false, false);
        }
        return r;
    }
}
