using System.Text.RegularExpressions;

namespace ProConta.Contabilidad.Mayor.Numeracion;

/// <summary>
/// Un apunte de una subcuenta de terceros (40, 41 o 43) tal como lo necesita la numeración automática de facturas
/// (contabilidad/mayor 2026-12-10). <paramref name="Importe"/> va con el signo de la factura: positivo lo que la factura
/// carga en la subcuenta (Haber en la 40/41, Debe en la 43) y negativo los cobros y pagos.
/// </summary>
/// <param name="IdApunte">Apunte.</param>
/// <param name="Fecha">Fecha contable del asiento.</param>
/// <param name="Importe">Importe con el signo de la factura.</param>
/// <param name="Numero">Número de documento que ya tiene el apunte (vacío o «0000000000» es sin número).</param>
/// <param name="Manual">El número lo puso el operador: nunca se toca.</param>
/// <param name="EsBanco">Movimiento del banco (asiento de una línea N43 o cobro, pago o devolución de ContaSol).</param>
/// <param name="ConceptoBanco">Concepto completo de la línea N43, si la tiene.</param>
/// <param name="NumeroEnlazado">Número de la factura enlazada a mano con la línea N43 (Facturas.LineaN43, FacturasCompra.LineaN43).</param>
/// <param name="FechaFactura">Fecha de la factura (la de compra puede contabilizarse meses después); null = la del asiento.</param>
/// <param name="Concepto">Concepto del apunte.</param>
/// <param name="IdLineaN43">Línea N43 del asiento (ContabilizacionesLineaExtracto), si la tiene.</param>
public sealed record MovimientoNumeracion(int IdApunte, DateTime Fecha, decimal Importe, string? Numero, bool Manual, bool EsBanco, string? ConceptoBanco,
    string? NumeroEnlazado, DateTime? FechaFactura, string? Concepto = null, int? IdLineaN43 = null)
{
    /// <summary>La fecha con que se compara: la de la factura si se conoce.</summary>
    public DateTime FechaReal => FechaFactura ?? Fecha;
}

/// <summary>Cómo se ha sacado el número.</summary>
public enum PasoNumeracion
{
    /// <summary>La factura está enlazada con la línea N43 del cobro o pago.</summary>
    Enlace,
    /// <summary>El concepto de la línea N43 trae el número de la factura.</summary>
    Referencia,
    /// <summary>Es la única factura pendiente con ese importe, y el pago el único que encaja con ella.</summary>
    ImporteUnico,
    /// <summary>Mismo importe todos los meses: la única factura pendiente dentro de la ventana de días de la subcuenta.</summary>
    Secuencia,
    /// <summary>Cobro devuelto o su devolución: el número de la factura de ese cobro, sin darla por cobrada.</summary>
    Devolucion,
}

/// <summary>Número propuesto para un cobro o pago (o una devolución).</summary>
public sealed record AsignacionNumero(int IdApunte, string Numero, PasoNumeracion Paso, int? IdApunteFactura, DateTime? FechaFactura);

/// <summary>Un número ya puesto que no cuadra, para revisarlo a mano (no se toca).</summary>
public sealed record IncoherenciaNumero(int IdApunte, string Numero, string Motivo);

/// <summary>Lo que propone el emparejamiento en una subcuenta.</summary>
public sealed record ResultadoEmparejamiento(IReadOnlyList<AsignacionNumero> Asignaciones, IReadOnlyList<IncoherenciaNumero> Incoherencias, int EnBlanco);

/// <summary>
/// Pone el número de factura a los cobros y pagos de una subcuenta 40, 41 o 43 que no lo tienen, sin BD (contabilidad/mayor 2026-12-10).
/// Por este orden: (1) la factura enlazada con la línea N43; en las subcuentas de plataformas (Airbnb, Booking…) solo esto;
/// (2) cobros devueltos: el cobro y su devolución toman el número de la factura de ese cobro sin darla por cobrada;
/// (3) el número de la factura en el concepto de la línea N43 («FACTURA 083016», «1/0003277» de la 263277);
/// (4) importe único: la única factura pendiente con ese importe (±2 céntimos, hasta 120 días antes o después) y el único pago que encaja con ella;
/// (5) secuencia: con el mismo importe todos los meses, la única factura pendiente dentro de la ventana de días que marcan las parejas ya
/// aseguradas de la subcuenta (±3 días; ±5 si no hay dos). Ante la duda, en blanco. Solo rellena los cobros y pagos sin número
/// («0000000000» es sin número) y nunca cambia un número puesto; los incoherentes se listan aparte.
/// </summary>
public static partial class EmparejadorFacturas
{
    /// <summary>Diferencia máxima entre factura y pago, en euros.</summary>
    public const decimal Tolerancia = 0.02m;
    /// <summary>Días como mucho entre factura y pago para el importe único, antes o después.</summary>
    public const int DiasImporteUnico = 120;
    /// <summary>Ventana de la secuencia cuando la subcuenta no tiene dos parejas aseguradas.</summary>
    public const int DiasSecuenciaSinParejas = 5;
    /// <summary>Margen alrededor de los días de las parejas aseguradas.</summary>
    public const int MargenSecuencia = 3;

    /// <summary>Número comparable: el del Mayor (<see cref="Facturas.Normalizar"/>) sin ceros a la izquierda; vacío si no hay o son solo ceros.</summary>
    public static string Clave(string? numero) => Facturas.Normalizar(numero).TrimStart('0');

    /// <summary>Sin número: vacío o solo ceros («0000000000», que la N43 copia de su campo Documento).</summary>
    public static bool SinNumero(string? numero) => Clave(numero).Length == 0;

    /// <summary>
    /// Empareja hasta que no sale nada nuevo: un número puesto da por pagada su factura, y eso puede dejar única a otra
    /// (así repetir la numeración después de grabar no propone nada más).
    /// </summary>
    public static ResultadoEmparejamiento Emparejar(IReadOnlyList<MovimientoNumeracion> movimientos, bool esPlataforma = false)
    {
        var asignaciones = new List<AsignacionNumero>();
        var actuales = movimientos;
        ResultadoEmparejamiento r;
        for (var vuelta = 0; ; vuelta++)
        {
            r = EmparejarUnaVez(actuales, esPlataforma);
            if (r.Asignaciones.Count == 0 || vuelta == 5) break;
            asignaciones.AddRange(r.Asignaciones);
            var nuevos = r.Asignaciones.ToDictionary(a => a.IdApunte, a => a.Numero);
            actuales = actuales.Select(m => nuevos.TryGetValue(m.IdApunte, out var n) ? m with { Numero = n } : m).ToList();
        }
        // Las incoherencias son de los números que ya estaban: las de la primera vuelta.
        var incoherencias = asignaciones.Count == 0 ? r.Incoherencias : EmparejarUnaVez(movimientos, esPlataforma).Incoherencias;
        return new(asignaciones.OrderBy(a => a.IdApunte).ToList(), incoherencias, r.EnBlanco);
    }

    private static ResultadoEmparejamiento EmparejarUnaVez(IReadOnlyList<MovimientoNumeracion> movimientos, bool esPlataforma)
    {
        var asignaciones = new Dictionary<int, AsignacionNumero>();
        var facturas = movimientos.Where(m => !m.EsBanco && m.Importe > 0 && !SinNumero(m.Numero)).ToList();
        var porClave = facturas.GroupBy(f => Clave(f.Numero)).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        // Lo que queda por cobrar de cada factura, descontando los cobros y pagos que ya llevan su número (y sumando sus devoluciones).
        var pendiente = facturas.ToDictionary(f => f.IdApunte, f => f.Importe);
        var incoherencias = new List<IncoherenciaNumero>();
        foreach (var m in movimientos.Where(m => m.EsBanco && !SinNumero(m.Numero)))
        {
            if (!porClave.TryGetValue(Clave(m.Numero), out var fs))
            {
                if (m.Importe < 0) incoherencias.Add(new(m.IdApunte, m.Numero!.Trim(), "El número no es de ninguna factura de esta subcuenta. Corrígelo en el Mayor con Ctrl+N, o bórralo si no sabes cuál es."));
                continue;
            }
            Aplicar(fs, -m.Importe);
        }
        foreach (var (clave, fs) in porClave)
        {
            var queda = fs.Sum(f => pendiente[f.IdApunte]);
            if (queda < -Tolerancia)
                foreach (var m in movimientos.Where(m => m.EsBanco && m.Importe < 0 && Clave(m.Numero) == clave))
                    incoherencias.Add(new(m.IdApunte, m.Numero!.Trim(), $"La factura {fs[0].Numero!.Trim()} tiene más pagado que facturado ({-queda:N2} €): algún cobro o pago lleva su número por error. Corrígelo en el Mayor con Ctrl+N."));
        }

        void Aplicar(List<MovimientoNumeracion> fs, decimal cobrado)
        {
            // Reparte lo cobrado entre las facturas de ese número, de la más antigua a la más reciente.
            var orden = fs.OrderBy(f => f.FechaReal).ToList();
            for (var i = 0; i < orden.Count && cobrado != 0; i++)
            {
                var id = orden[i].IdApunte;
                var parte = i == orden.Count - 1 || cobrado < 0 ? cobrado : Math.Min(cobrado, Math.Max(pendiente[id], 0m));
                pendiente[id] -= parte;
                cobrado -= parte;
            }
        }
        bool Pendiente(MovimientoNumeracion f) => pendiente[f.IdApunte] > Tolerancia;
        void Asignar(MovimientoNumeracion pago, MovimientoNumeracion? factura, string numero, PasoNumeracion paso, bool consumir)
        {
            asignaciones[pago.IdApunte] = new(pago.IdApunte, numero, paso, factura?.IdApunte, factura?.FechaReal);
            if (consumir && factura is not null) pendiente[factura.IdApunte] += pago.Importe;
        }

        var libres = movimientos.Where(m => m.EsBanco && m.Importe < 0 && SinNumero(m.Numero) && !m.Manual).OrderBy(m => m.Fecha).ThenBy(m => m.IdApunte).ToList();

        // (1) Enlace explícito con la línea N43.
        foreach (var p in libres.Where(p => !SinNumero(p.NumeroEnlazado)))
        {
            var f = porClave.TryGetValue(Clave(p.NumeroEnlazado), out var fs) ? fs.OrderByDescending(x => pendiente[x.IdApunte]).First() : null;
            Asignar(p, f, f?.Numero?.Trim() ?? p.NumeroEnlazado!.Trim(), PasoNumeracion.Enlace, consumir: true);
        }
        if (esPlataforma) return Cerrar();
        libres = libres.Where(p => !asignaciones.ContainsKey(p.IdApunte)).ToList();

        // (2) Cobros devueltos: el cobro de 0 a 5 días antes, del mismo importe (±0,10 €), preferiblemente el de la remesa SEPA.
        var devueltos = new Dictionary<int, MovimientoNumeracion>();
        foreach (var d in movimientos.Where(m => m.EsBanco && m.Importe > 0).OrderBy(m => m.Fecha))
        {
            var cobro = movimientos.Where(c => c.EsBanco && c.Importe < 0 && !devueltos.ContainsKey(c.IdApunte) && Math.Abs(-c.Importe - d.Importe) <= 0.10m
                    && (d.Fecha - c.Fecha).Days is >= 0 and <= 5)
                .OrderBy(c => EsRemesa(c) ? 0 : 1).ThenBy(c => (d.Fecha - c.Fecha).Days).FirstOrDefault();
            if (cobro is null) continue;
            devueltos[cobro.IdApunte] = d;
            var numero = !SinNumero(cobro.Numero) ? cobro.Numero!.Trim() : !SinNumero(d.Numero) ? d.Numero!.Trim() : null;
            MovimientoNumeracion? factura = null;
            if (numero is null)
            {
                var toks = Referencias(cobro.ConceptoBanco);
                var porRef = facturas.Where(f => CoincideReferencia(toks, Clave(f.Numero))).ToList();
                factura = porRef.Count == 1 ? porRef[0]
                    : facturas.Where(f => Math.Abs(f.Importe + cobro.Importe) <= Tolerancia && (cobro.Fecha - f.FechaReal).Days is >= -10 and <= 45)
                        .OrderBy(f => Math.Abs((cobro.Fecha - f.FechaReal).Days)).FirstOrDefault();
                numero = factura?.Numero?.Trim();
            }
            if (numero is null) continue;
            if (SinNumero(cobro.Numero) && !cobro.Manual) Asignar(cobro, factura, numero, PasoNumeracion.Devolucion, consumir: false);
            if (SinNumero(d.Numero) && !d.Manual) Asignar(d, factura, numero, PasoNumeracion.Devolucion, consumir: false);
        }
        libres = libres.Where(p => !asignaciones.ContainsKey(p.IdApunte) && !devueltos.ContainsKey(p.IdApunte)).ToList();

        var dias = new List<int>();
        // (3) Referencia en el concepto de la línea N43.
        foreach (var p in libres.Where(p => p.ConceptoBanco is not null))
        {
            var toks = Referencias(p.ConceptoBanco);
            var c = facturas.Where(f => Pendiente(f) && CoincideReferencia(toks, Clave(f.Numero))).ToList();
            if (c.Count == 1 && Math.Abs(c[0].Importe + p.Importe) <= Math.Max(Tolerancia, c[0].Importe * 0.01m))
            {
                Asignar(p, c[0], c[0].Numero!.Trim(), PasoNumeracion.Referencia, consumir: true);
                dias.Add((p.Fecha - c[0].FechaReal).Days);
            }
        }
        libres = libres.Where(p => !asignaciones.ContainsKey(p.IdApunte)).ToList();

        // (4) Importe único, en las dos direcciones.
        List<MovimientoNumeracion> Candidatas(MovimientoNumeracion p, int desde, int hasta) =>
            facturas.Where(f => Pendiente(f) && Math.Abs(pendiente[f.IdApunte] + p.Importe) <= Tolerancia && (p.Fecha - f.FechaReal).Days >= desde && (p.Fecha - f.FechaReal).Days <= hasta).ToList();
        var candidatas = libres.ToDictionary(p => p.IdApunte, p => Candidatas(p, -DiasImporteUnico, DiasImporteUnico));
        foreach (var p in libres)
        {
            if (candidatas[p.IdApunte] is not [var f] || !Pendiente(f)) continue;
            if (libres.Any(q => q.IdApunte != p.IdApunte && !asignaciones.ContainsKey(q.IdApunte) && candidatas[q.IdApunte].Contains(f))) continue;
            Asignar(p, f, f.Numero!.Trim(), PasoNumeracion.ImporteUnico, consumir: true);
            dias.Add((p.Fecha - f.FechaReal).Days);
        }
        libres = libres.Where(p => !asignaciones.ContainsKey(p.IdApunte)).ToList();

        // (5) Secuencia dentro de la ventana de la subcuenta.
        var (desde, hasta) = dias.Count >= 2
            ? (Math.Max(dias.Min() - MargenSecuencia, -10), Math.Min(dias.Max() + MargenSecuencia, 60))
            : (-DiasSecuenciaSinParejas, DiasSecuenciaSinParejas);
        foreach (var p in libres)
            if (Candidatas(p, desde, hasta) is [var f])
                Asignar(p, f, f.Numero!.Trim(), PasoNumeracion.Secuencia, consumir: true);

        return Cerrar();

        ResultadoEmparejamiento Cerrar()
        {
            var enBlanco = movimientos.Count(m => m.EsBanco && m.Importe < 0 && SinNumero(m.Numero) && !m.Manual && !asignaciones.ContainsKey(m.IdApunte));
            return new(asignaciones.Values.OrderBy(a => a.IdApunte).ToList(), incoherencias, enBlanco);
        }
    }

    private static bool EsRemesa(MovimientoNumeracion m) => RemesaRegex().IsMatch((m.Concepto ?? "") + " " + (m.ConceptoBanco ?? ""));

    /// <summary>Trozos de letras y cifras del concepto, sin ceros a la izquierda, de 4 o más caracteres.</summary>
    public static HashSet<string> Referencias(string? concepto) =>
        SeparadorRegex().Split((concepto ?? "").ToUpperInvariant()).Select(t => t.TrimStart('0')).Where(t => t.Length >= 4).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// El concepto trae el número: igual (sin ceros a la izquierda), o el número es el trozo con un prefijo de año de hasta dos cifras
    /// (263277 en «1/0003277»), o el trozo acaba en el número (de 5 o más caracteres).
    /// </summary>
    public static bool CoincideReferencia(IReadOnlySet<string> trozos, string clave)
    {
        if (clave.Length < 4) return false;
        foreach (var t in trozos)
        {
            if (t == clave) return true;
            if (clave.EndsWith(t, StringComparison.Ordinal) && clave.Length - t.Length <= 2) return true;
            if (clave.Length >= 5 && t.EndsWith(clave, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    [GeneratedRegex("[^0-9A-Z]+")]
    private static partial Regex SeparadorRegex();
    [GeneratedRegex("REMESA|SEPA", RegexOptions.IgnoreCase)]
    private static partial Regex RemesaRegex();
}
