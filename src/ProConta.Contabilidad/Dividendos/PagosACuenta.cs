using System.Globalization;

namespace ProConta.Contabilidad.Dividendos;

/// <summary>
/// Un asiento que mueve la 526 de un socio, con su efecto neto en ella (Debe − Haber): positivo es un pago a cuenta (o la apertura), negativo lo
/// cubre (el neto de un reparto, una reclasificación…). <see cref="Texto"/> es lo que se enseña: el concepto, «Saldo de apertura» o «Reparto 3 del 15/03/2026».
/// </summary>
public sealed record MovimientoDividendos(int IdAsiento, DateTime Fecha, decimal Importe, string Texto, bool EsApertura = false, int? IdReparto = null);

/// <summary>
/// Un pago a cuenta de un socio: el apunte al Debe de su 526 (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05), con lo que queda sin
/// imputar (<see cref="Pendiente"/>) y lo que lo cubrió (el reparto o el concepto del apunte al Haber).
/// </summary>
public sealed record PagoACuenta(int IdSocio, string Socio, string Cuenta, int IdAsiento, DateTime Fecha, string Concepto, decimal Importe, decimal Pendiente,
    IReadOnlyList<string> CubiertoPor)
{
    /// <summary>Totalmente cubierto por movimientos anteriores a la fecha.</summary>
    public bool Imputado => Pendiente == 0m;

    /// <summary>Cubierto en parte: queda <see cref="Pendiente"/> sin imputar.</summary>
    public bool Parcial => Pendiente > 0m && Pendiente < Importe;
}

/// <summary>
/// Imputación FIFO de los pagos a cuenta de un socio (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05 Q3), sin BD y sin marcar apuntes:
/// se recorren los movimientos de su 526 del más antiguo al más reciente; los positivos son pagos y los negativos los cubren empezando por el pago
/// más antiguo pendiente. Lo que un movimiento negativo no llega a gastar (el pendiente de pago de un reparto) cubre los pagos que vienen después.
/// La suma de lo pendiente es el saldo deudor de la 526 (cero si es acreedor).
/// </summary>
public static class CalculoPagosACuenta
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public const string TextoApertura = "Saldo de apertura";

    /// <summary>Texto del reparto que cubre un pago: «Reparto 3 del 15/03/2026».</summary>
    public static string TextoReparto(int idReparto, DateTime fecha) => $"Reparto {idReparto} del {fecha.ToString("dd/MM/yyyy", Es)}";

    public static IReadOnlyList<PagoACuenta> Imputar(int idSocio, string socio, string cuenta, IEnumerable<MovimientoDividendos> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        var pagos = new List<(MovimientoDividendos Mov, decimal Pendiente, List<string> Cubierto)>();
        var credito = new List<(decimal Importe, string Texto)>(); // lo que han dejado sin gastar los movimientos al Haber
        foreach (var m in movimientos.Where(m => m.Importe != 0m).OrderBy(m => m.EsApertura ? 0 : 1).ThenBy(m => m.Fecha).ThenBy(m => m.IdAsiento))
        {
            if (m.Importe > 0m)
            {
                var pendiente = m.Importe;
                var cubierto = new List<string>();
                while (pendiente > 0m && credito.Count > 0)
                {
                    var c = credito[0];
                    var usa = Math.Min(c.Importe, pendiente);
                    pendiente -= usa;
                    if (!cubierto.Contains(c.Texto)) cubierto.Add(c.Texto);
                    if (usa == c.Importe) credito.RemoveAt(0); else credito[0] = (c.Importe - usa, c.Texto);
                }
                pagos.Add((m, pendiente, cubierto));
            }
            else
            {
                var resto = -m.Importe;
                for (var i = 0; i < pagos.Count && resto > 0m; i++)
                {
                    if (pagos[i].Pendiente == 0m) continue;
                    var usa = Math.Min(pagos[i].Pendiente, resto);
                    resto -= usa;
                    if (!pagos[i].Cubierto.Contains(m.Texto)) pagos[i].Cubierto.Add(m.Texto);
                    pagos[i] = (pagos[i].Mov, pagos[i].Pendiente - usa, pagos[i].Cubierto);
                }
                if (resto > 0m) credito.Add((resto, m.Texto));
            }
        }
        return pagos.Select(p => new PagoACuenta(idSocio, socio, cuenta, p.Mov.IdAsiento, p.Mov.Fecha, p.Mov.EsApertura ? TextoApertura : p.Mov.Texto, p.Mov.Importe,
            p.Pendiente, p.Cubierto)).ToList();
    }
}
