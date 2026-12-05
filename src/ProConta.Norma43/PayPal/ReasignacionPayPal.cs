using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.PayPal;

/// <summary>Qué pasa con una línea del banco de PayPal al reasignarla.</summary>
public enum EstadoReasignacionPayPal
{
    /// <summary>Se reasigna: traspaso a la cuenta puente y su cuenta (y facturas) pasan a la línea de PayPal.</summary>
    Reasignar,
    /// <summary>Ya está reasignada.</summary>
    YaReasignada,
    /// <summary>No hay movimiento de PayPal con su referencia: no se toca.</summary>
    SinMovimiento,
    /// <summary>Su pago de PayPal no es de empresa (marcado como particular): no se toca.</summary>
    NoEsDeEmpresa,
    /// <summary>Su movimiento de PayPal aún no está en el extracto de PayPal: hay que crearlo antes.</summary>
    SinExtracto,
}

/// <summary>Una línea del banco con texto de PayPal, su movimiento de PayPal y lo que se hará.</summary>
/// <param name="IdLineaPayPal">Línea del extracto de PayPal del mismo movimiento (la recarga o la retirada): la otra cara del traspaso.</param>
/// <param name="IdLineaDestino">Línea de PayPal que recibe la cuenta y las facturas de la del banco: el pago (o la devolución, si es una retirada).</param>
/// <param name="CuentaActual">Cuentas de la línea del banco ahora (códigos), o vacío si no tiene.</param>
/// <param name="CuentasQuePasan">Cuentas de la línea del banco que pasan a la de PayPal (no las de pendientes ni de bancos).</param>
public sealed record PlanLineaPayPal(int IdLinea, DateTime Fecha, string Sentido, decimal Importe, string Concepto, string? Referencia, string? IdTransaccion,
    string? Comercio, int? IdLineaPayPal, int? IdLineaDestino, string CuentaActual, IReadOnlyList<string> CuentasQuePasan, int FacturasCompra,
    bool TieneAsiento, bool AsientoDelErp, EstadoReasignacionPayPal Estado, string Motivo)
{
    /// <summary>Devoluciones y anulaciones del mismo pago en el extracto de PayPal: toman la misma cuenta que el pago.</summary>
    public IReadOnlyList<int> Devoluciones { get; init; } = [];
    /// <summary>Cruzada por importe y fecha porque el texto del banco no trae la referencia (los cargos de enero, con el texto cortado).</summary>
    public bool PorImporte { get; init; }
    /// <summary>La línea del banco estaba en la 555 de pendientes: el pago de PayPal pasa a la 555 de pendientes de PayPal.</summary>
    public bool EraPendiente { get; init; }
}

/// <summary>Simulación de la reasignación: las líneas y las palabras clave que cambiarían.</summary>
public sealed record SimulacionReasignacionPayPal(IReadOnlyList<PlanLineaPayPal> Lineas, IReadOnlyList<string> PalabrasQueSeDesactivan, string? Mandato, string? CuentaPuente)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    public IReadOnlyList<PlanLineaPayPal> AReasignar => Lineas.Where(l => l.Estado == EstadoReasignacionPayPal.Reasignar).ToList();

    public string Texto
    {
        get
        {
            var r = AReasignar;
            var partes = new List<string>
            {
                r.Count == 0 ? "No hay líneas del banco de PayPal por reasignar"
                    : $"Se reasignan {r.Count} líneas del banco de PayPal ({r.Sum(l => l.Importe).ToString("N2", Es)} €): cada una pasa a traspaso a la cuenta puente {CuentaPuente} " +
                      $"y se vuelve a contabilizar ({r.Count(l => l.TieneAsiento)} tienen asiento, {r.Count(l => l.AsientoDelErp)} del ERP); " +
                      $"{r.Count(l => l.CuentasQuePasan.Count > 0)} pasan su cuenta a la línea de PayPal, {r.Count(l => l.EraPendiente && l.IdLineaDestino is not null)} de pendientes pasan a la 555 de PayPal " +
                      $"y {r.Sum(l => l.FacturasCompra)} facturas de compra enlazadas pasan a la línea de PayPal" + (r.Any(l => l.PorImporte) ? $" ({r.Count(l => l.PorImporte)} cruzadas por importe y fecha, sin referencia en el texto)" : ""),
            };
            foreach (var g in Lineas.Where(l => l.Estado != EstadoReasignacionPayPal.Reasignar).GroupBy(l => l.Estado))
                partes.Add($"{g.Count()} {Nombre(g.Key)}");
            if (Mandato is not null) partes.Add($"palabra clave de traspaso por el mandato {Mandato} (cuenta {CuentaPuente})");
            if (PalabrasQueSeDesactivan.Count > 0) partes.Add($"se desactivan {PalabrasQueSeDesactivan.Count} palabras clave con «PayPal»");
            return string.Join("; ", partes) + ".";
        }
    }

    internal static string Nombre(EstadoReasignacionPayPal e) => e switch
    {
        EstadoReasignacionPayPal.YaReasignada => "ya reasignadas",
        EstadoReasignacionPayPal.SinMovimiento => "sin movimiento de PayPal con su referencia (se dejan como están)",
        EstadoReasignacionPayPal.NoEsDeEmpresa => "de pagos marcados como particulares (se dejan como están)",
        EstadoReasignacionPayPal.SinExtracto => "esperan a que su movimiento esté en el extracto de PayPal",
        _ => "",
    };
}

/// <summary>Resultado de la reasignación: lo hecho y lo que no, con el motivo y qué hacer.</summary>
public sealed record ResultadoReasignacionPayPal(IReadOnlyList<int> Reasignadas, IReadOnlyList<int> Contabilizadas, IReadOnlyDictionary<int, Error> NoHechas,
    IReadOnlyDictionary<int, Error> SinAsiento, int PalabrasDesactivadas, bool PalabraMandatoCreada, SimulacionReasignacionPayPal Simulacion)
{
    public string Texto =>
        $"{Reasignadas.Count} líneas del banco reasignadas a traspaso a PayPal, {Contabilizadas.Count} asientos regenerados (banco y PayPal)" +
        (NoHechas.Count > 0 ? $"; {NoHechas.Count} no se han podido reasignar" : "") +
        (SinAsiento.Count > 0 ? $"; {SinAsiento.Count} líneas quedan con cuenta pero sin asiento" : "") +
        (PalabraMandatoCreada ? "; creada la palabra clave de traspaso por el mandato" : "") +
        (PalabrasDesactivadas > 0 ? $"; {PalabrasDesactivadas} palabras clave con «PayPal» desactivadas" : "") + ".";
}

/// <summary>
/// Reasignación de las líneas de PayPal del banco (norma43/integracion-con-paypal, entrega 2). Cada cargo de PayPal en el banco (y cada abono de
/// una retirada de PayPal) se cruza con su movimiento de PayPal por la referencia bancaria (la de 13 cifras del cargo de Santander, que PayPal da
/// en la recarga T0300; o la de la retirada T0403). Si su pago es de empresa y ya está en el extracto de PayPal, la línea del banco pasa a ser
/// un traspaso a la cuenta puente (5729999), donde se compensa con la recarga en el extracto de PayPal; la cuenta que tenía (la 410 del comercio,
/// un gasto… nunca la 555 de pendientes) y sus facturas de compra enlazadas pasan a la línea del pago en PayPal. Si la línea estaba contabilizada,
/// se deshace su asiento (también los del ERP que se pueden borrar) y se vuelve a contabilizar, y se contabilizan las líneas de PayPal que ya
/// tienen cuenta. Las palabras clave con «PayPal» se desactivan y se crea una de traspaso por el mandato SEPA de PayPal. Cada línea va por su
/// cuenta: si una falla, se dice por qué y las demás siguen.
/// </summary>
public sealed class ServicioReasignacionPayPal(IBaseDatos bd, ServicioConciliacionN43 conciliacion)
{
    /// <summary>Origen de las imputaciones que pasan de la línea del banco a la de PayPal.</summary>
    public const string OrigenPayPal = "PAYPAL";

    /// <summary>Simula la reasignación sin escribir nada.</summary>
    public Task<SimulacionReasignacionPayPal> SimularAsync(string idSociedad) => bd.EjecutarAsync(s => PlanAsync(s, idSociedad));

    private static async Task<SimulacionReasignacionPayPal> PlanAsync(ISesionDatos s, string idSociedad)
    {
        var movimientos = await ServicioPayPal.LeerAsync(s, idSociedad);
        var clases = ClasificadorPayPal.Clasificar(movimientos);
        var desde = await s.EscalarAsync($"SELECT DescargarDesde FROM {ServicioPayPal.TablaConexiones} WHERE IdSociedad = ?", idSociedad) is DateTime d ? d : ServicioPayPal.DesdePorDefecto;
        var cuentaPayPal = await s.EscalarAsync($"SELECT IdCuentaBancaria FROM {ServicioPayPal.TablaConexiones} WHERE IdSociedad = ?", idSociedad) is int cp ? cp : -1;
        var lineas = await s.ConsultarAsync(
            "SELECT l.IdLineaExtractoBancario, l.FechaOperacion, l.Sentido, l.Importe, l.ConceptoCompleto, e.IdCuentaBancaria " +
            "FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
            "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
            "WHERE lo.IdSociedad = ? AND lo.Estado <> ? AND lo.Formato <> ? AND l.FechaOperacion >= ? AND l.ConceptoCompleto LIKE '%PAYPAL%' ORDER BY l.FechaOperacion, l.IdLineaExtractoBancario",
            f => (Id: f.Entero("IdLineaExtractoBancario"), Fecha: f.Fecha("FechaOperacion").Date, Sentido: (f.Texto("Sentido") ?? "").Trim().ToUpperInvariant(), Importe: f.Decimal("Importe"),
                Concepto: f.Texto("ConceptoCompleto") ?? "", Cuenta: f.EnteroNulo("IdCuentaBancaria")),
            idSociedad, ServicioImportacionN43.EstadoRevertido, ServicioExtractoPayPal.Formato, desde.Date.AddDays(-10));
        lineas = lineas.Where(l => l.Cuenta != cuentaPayPal).ToList();
        var ids = lineas.Select(l => l.Id).ToList();
        var imputaciones = await ImputacionesAsync(s, ids);
        var asientos = await AsientosAsync(s, ids);
        var facturas = await FacturasAsync(s, ids);
        var puente = await PuenteAsync(s, idSociedad, DateTime.Today.Year) ?? await PuenteAsync(s, idSociedad, lineas.Select(l => l.Fecha.Year).DefaultIfEmpty(DateTime.Today.Year).Max());
        var plan = new List<PlanLineaPayPal>();
        var mandatos = new Dictionary<string, int>(StringComparer.Ordinal);
        var cruce = Cruzar(lineas.Select(l => (l.Id, l.Fecha, l.Sentido, l.Importe, l.Concepto)).ToList(), movimientos);
        foreach (var l in lineas)
        {
            var (m, porImporte) = cruce.TryGetValue(l.Id, out var c) ? c : (null, false);
            var actual = imputaciones.TryGetValue(l.Id, out var im) ? im : [];
            var cuentaActual = string.Join(", ", actual.Select(i => i.Codigo).Distinct());
            var (tieneAsiento, delErp) = asientos.TryGetValue(l.Id, out var a) ? (true, !a) : (false, false);
            var eraPendiente = actual.Count > 0 && actual.All(i => i.Origen == CuentaPendientesN43.Origen || i.Codigo.StartsWith("555", StringComparison.Ordinal));
            PlanLineaPayPal P(EstadoReasignacionPayPal e, string motivo, int? idPayPal = null, int? destino = null, IReadOnlyList<string>? pasan = null, IReadOnlyList<int>? devoluciones = null) =>
                new(l.Id, l.Fecha, l.Sentido, l.Importe, l.Concepto, m?.ReferenciaBanco, m?.IdTransaccion, Comercio(movimientos, m), idPayPal, destino, cuentaActual, pasan ?? [],
                    facturas.GetValueOrDefault(l.Id), tieneAsiento, delErp, e, motivo)
                { Devoluciones = devoluciones ?? [], PorImporte = porImporte, EraPendiente = eraPendiente };
            if (m is null) { plan.Add(P(EstadoReasignacionPayPal.SinMovimiento, "Su texto no lleva la referencia de ninguna recarga o retirada descargada de PayPal.")); continue; }
            if (m.Evento == "T0300" && !porImporte && Mandato(l.Concepto, m.ReferenciaBanco!) is { } mandato) mandatos[mandato] = mandatos.GetValueOrDefault(mandato) + 1;
            if (m.IdLineaBanco == l.Id && actual.Any(i => i.Origen == ServicioLineasN43.OrigenTraspaso))
            {
                plan.Add(P(EstadoReasignacionPayPal.YaReasignada, "Ya es un traspaso a PayPal.", m.IdLineaExtracto));
                continue;
            }
            var clase = clases.GetValueOrDefault(m.IdTransaccion);
            if (clase is null || clase.Clase != ClasePayPal.Empresa)
            {
                plan.Add(P(EstadoReasignacionPayPal.NoEsDeEmpresa, $"Su pago de PayPal no es de empresa ({clase?.Motivo.ToLowerInvariant() ?? "sin clasificar"}): se deja como está."));
                continue;
            }
            if (m.IdLineaExtracto is null)
            {
                plan.Add(P(EstadoReasignacionPayPal.SinExtracto, "Su movimiento de PayPal aún no está en el extracto de PayPal: crea antes el extracto («Crear el extracto de PayPal…»)."));
                continue;
            }
            // Destino de la cuenta y las facturas: el pago que cubrió la recarga; en una retirada, la devolución de que viene el dinero (si es una sola).
            int? destino = null;
            IReadOnlyList<int> devoluciones = [];
            if (clase.IdPago is { } idPago)
            {
                var hermanos = movimientos.Where(x => x.IdLineaExtracto is not null && (x.IdTransaccion == idPago || x.IdReferencia == idPago)).ToList();
                var devs = hermanos.Where(x => x.Importe > 0 && (x.Evento ?? "").StartsWith("T11", StringComparison.OrdinalIgnoreCase)).ToList();
                if (m.Evento == "T0300")
                {
                    destino = hermanos.FirstOrDefault(x => x.IdTransaccion == idPago)?.IdLineaExtracto;
                    devoluciones = devs.Select(x => x.IdLineaExtracto!.Value).ToList();
                }
                else destino = devs.Count == 1 ? devs[0].IdLineaExtracto : null;
            }
            var pasan = actual.Where(i => PasaAPayPal(i)).Select(i => i.Codigo).Distinct().ToList();
            plan.Add(P(EstadoReasignacionPayPal.Reasignar, destino is null && pasan.Count > 0
                ? "Traspaso a PayPal; su cuenta no pasa a PayPal porque no hay una sola línea de destino (hazlo a mano en Líneas N43)."
                : porImporte ? "Traspaso a PayPal (cruzada por importe y fecha: su texto no trae la referencia)." : "Traspaso a PayPal.",
                m.IdLineaExtracto, destino, destino is null ? [] : pasan, destino is null ? [] : devoluciones));
        }
        var palabras = await s.ConsultarAsync(
            "SELECT PalabraClave, PalabraClave2 FROM PalabrasClaveBancarias WHERE IdSociedad = ? AND Activa = True AND (PalabraClave LIKE '%PAYPAL%' OR PalabraClave2 LIKE '%PAYPAL%')",
            f => string.Join(" + ", new[] { f.Texto("PalabraClave"), f.Texto("PalabraClave2") }.Where(t => !string.IsNullOrWhiteSpace(t))), idSociedad);
        var elegido = mandatos.OrderByDescending(x => x.Value).Select(x => x.Key).FirstOrDefault();
        return new SimulacionReasignacionPayPal(plan, palabras, elegido, puente?.Codigo);
    }

    /// <summary>Reasigna las líneas del plan que tocan (ver la clase), desactiva las palabras clave con «PayPal» y crea la del mandato.</summary>
    public async Task<ResultadoReasignacionPayPal> ReasignarAsync(string idSociedad, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var simulacion = await SimularAsync(idSociedad);
        var reasignadas = new List<int>();
        var contabilizadas = new List<int>();
        var noHechas = new Dictionary<int, Error>();
        var sinAsiento = new Dictionary<int, Error>();
        foreach (var p in simulacion.AReasignar)
        {
            var rotulo = $"Movimiento del {p.Fecha:dd/MM/yyyy} de {p.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €";
            // 1. Deshacer su asiento (también el del ERP, si se puede borrar); las demás líneas que compartían un asiento del ERP se recontabilizan después.
            var otras = new List<int>();
            if (p.TieneAsiento)
            {
                var d = await conciliacion.DeshacerAsync(idSociedad, [p.IdLinea], actor, $"Reasignar a traspaso a PayPal el movimiento bancario {p.IdLinea} (norma43/integracion-con-paypal)");
                if (d.Rechazadas.TryGetValue(p.IdLinea, out var e))
                {
                    noHechas[p.IdLinea] = e[0];
                    continue;
                }
                otras.AddRange(d.Asientos.Keys.Where(k => k != p.IdLinea));
            }
            // 2. Traspaso a la cuenta puente; su cuenta y sus facturas pasan a la línea de PayPal.
            var hecho = await bd.EnTransaccionAsync(async s =>
            {
                var leidas = await ServicioLineasN43.LeerAsync(s, idSociedad, p.IdLineaDestino is int dd ? [p.IdLinea, dd] : [p.IdLinea]);
                if (!leidas.TryGetValue(p.IdLinea, out var l))
                    return Resultado.Fallo(new Error("PayPal.LineaNoExiste", "La línea del banco ya no existe.", rotulo, "Se ha revertido su extracto.", "Actualiza la lista (F5)."));
                if (ServicioLineasN43.Bloqueo(l) is { } bloqueo) return Resultado.Fallo(bloqueo);
                var anio = l.FechaMovimiento.Year;
                if (await PuenteAsync(s, idSociedad, anio) is not { } puente)
                    return Resultado.Fallo(new Error("PayPal.SinCuentaPuente", $"El ejercicio {anio} no tiene la cuenta puente de traspasos {ServicioLineasN43.CuentaPuentePredeterminada}.", rotulo, null,
                        $"Da de alta la {ServicioLineasN43.CuentaPuentePredeterminada} en el plan de cuentas del ejercicio {anio} y vuelve a reasignar."));
                var actuales = (await ImputacionesAsync(s, [p.IdLinea])).GetValueOrDefault(p.IdLinea) ?? [];
                await ServicioLineasN43.ImputarAsync(s, l, puente.Identidad, ServicioLineasN43.OrigenTraspaso);
                if (p.IdLineaDestino is int destino && leidas.TryGetValue(destino, out var ld) && ld.IdAsiento is null)
                {
                    var pasan = actuales.Where(PasaAPayPal).ToList();
                    var devoluciones = (await ServicioLineasN43.LeerAsync(s, idSociedad, p.Devoluciones)).Values.Where(d => d.IdAsiento is null).ToList();
                    if (pasan.Count > 0)
                    {
                        // La cuenta del banco (la 410 del comercio, un gasto…) pasa al pago de PayPal y, con signo contrario, a sus devoluciones.
                        foreach (var dl in devoluciones.Prepend(ld))
                            if (await LibreAsync(s, dl.Id)) await CopiarAsync(s, dl, pasan);
                    }
                    else if (actuales.Count > 0 && actuales.All(i => i.Origen == CuentaPendientesN43.Origen || i.Codigo.StartsWith("555", StringComparison.Ordinal))
                        && ld.IdCuentaBancaria is int cbPayPal && await CuentaPendientesN43.IdentidadAsync(s, cbPayPal, ld.FechaMovimiento) is int pend555)
                    {
                        // Estaba en la 555 de pendientes del banco: sigue pendiente, pero en la 555 de PayPal (el banco deja de tener PayPal en su 555).
                        foreach (var dl in devoluciones.Prepend(ld))
                            if (await LibreAsync(s, dl.Id)) await ServicioLineasN43.ImputarAsync(s, dl, pend555, CuentaPendientesN43.Origen);
                    }
                    await s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = ? WHERE LineaN43 = ?", destino, p.IdLinea);
                }
                await s.EjecutarAsync($"UPDATE {ServicioPayPal.TablaMovimientos} SET IdLineaBanco = ? WHERE IdSociedad = ? AND IdTransaccion = ?", p.IdLinea, idSociedad, p.IdTransaccion);
                return Resultado.Correcto();
            });
            if (!hecho.EsCorrecto)
            {
                noHechas[p.IdLinea] = hecho.Errores[0];
                if (otras.Count > 0) await ContabilizarAsync(idSociedad, otras, actor, contabilizadas, sinAsiento);
                continue;
            }
            reasignadas.Add(p.IdLinea);
            // 3. Asientos: la línea del banco, las de PayPal de su movimiento que ya tienen cuenta y las del ERP que compartían su asiento.
            var aContabilizar = new List<int> { p.IdLinea };
            if (p.IdLineaPayPal is int lp) aContabilizar.Add(lp);
            if (p.IdLineaDestino is int ld2) aContabilizar.Add(ld2);
            aContabilizar.AddRange(p.Devoluciones);
            aContabilizar.AddRange(otras);
            await ContabilizarAsync(idSociedad, aContabilizar.Distinct().ToList(), actor, contabilizadas, sinAsiento);
        }
        // Las compensaciones con la cuenta de socios de la parte pagada con saldo (2026-12-05 12:06) también se contabilizan.
        var socios = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT l.IdLineaExtractoBancario FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
            "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
            "WHERE lo.IdSociedad = ? AND lo.Formato = ? AND lo.Estado <> ? AND l.ConceptoCompleto LIKE ?",
            f => f.Entero("IdLineaExtractoBancario"), idSociedad, ServicioExtractoPayPal.Formato, ServicioImportacionN43.EstadoRevertido, ServicioExtractoPayPal.ConceptoSocios + "%"));
        if (socios.Count > 0) await ContabilizarAsync(idSociedad, socios, actor, contabilizadas, sinAsiento);
        var (desactivadas, creada) = await PalabrasAsync(idSociedad, simulacion);
        return new ResultadoReasignacionPayPal(reasignadas, contabilizadas, noHechas, sinAsiento, desactivadas, creada, simulacion);
    }

    /// <summary>La línea de PayPal no tiene cuenta, o solo la de una palabra clave o la 555 de pendientes: se le puede poner la del banco.</summary>
    private static async Task<bool> LibreAsync(ISesionDatos s, int idLinea) =>
        ((await ImputacionesAsync(s, [idLinea])).GetValueOrDefault(idLinea) ?? []).All(i => i.Origen is AsignadorCuentasN43.Origen or CuentaPendientesN43.Origen);

    /// <summary>
    /// Pone a la línea de PayPal las cuentas de la del banco: una sola cuenta, por el importe entero de la línea (puede diferir del banco si PayPal
    /// usó saldo o cambió moneda); varias, en su proporción. Descarta (sin borrar) las que tuviera.
    /// </summary>
    private static async Task CopiarAsync(ISesionDatos s, ServicioLineasN43.LineaEscritura ld, IReadOnlyList<ImputacionActual> pasan)
    {
        await s.EjecutarAsync("UPDATE ImputacionesLineaExtractoBancario SET Estado = 'DESCARTADA' WHERE IdLineaExtractoBancario = ? AND Estado <> 'DESCARTADA'", ld.Id);
        var signo = ld.Sentido == ServicioConciliacionN43.Cargo ? 1m : -1m;
        foreach (var (i, importe) in Repartir(ld.Importe, pasan.Select(x => Math.Abs(x.Importe)).ToList()).Zip(pasan, (imp, i) => (i, imp)))
            await s.EjecutarAsync(
                "INSERT INTO ImputacionesLineaExtractoBancario (IdLineaExtractoBancario, IdIdentidadContable, Rol, ImporteFirmado, Origen, Confianza, Estado, Concepto, IdCentroCoste, IdPalabraClaveBancaria) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                ld.Id, i.Identidad, AsignadorCuentasN43.Rol, signo * importe, OrigenPayPal, null, AsignadorCuentasN43.Estado, i.Concepto ?? ld.Concepto, i.IdCentro, null);
    }

    /// <summary>Reparte el importe en proporción a los pesos, a céntimos, y la última parte se lleva el redondeo (la suma da el importe exacto).</summary>
    internal static IReadOnlyList<decimal> Repartir(decimal importe, IReadOnlyList<decimal> pesos)
    {
        if (pesos.Count <= 1) return pesos.Count == 0 ? [] : [importe];
        var total = pesos.Sum();
        if (total == 0) return pesos.Select((_, n) => n == 0 ? importe : 0m).ToList();
        var r = pesos.Take(pesos.Count - 1).Select(p => Math.Round(importe * p / total, 2)).ToList();
        r.Add(importe - r.Sum());
        return r;
    }

    /// <summary>
    /// Cruza cada línea del banco con su movimiento de PayPal (recarga T0300 o retirada T0403): por la referencia bancaria que trae el texto y,
    /// si no la trae (los cargos de enero de 2026 llegan con el texto cortado antes de la referencia), por importe y fecha: un cargo del mismo
    /// importe que una recarga de 0 a <see cref="DiasCargo"/> días después, que nadie más ha tomado; si hay varias, la más cercana.
    /// </summary>
    internal static Dictionary<int, (MovimientoPayPal Mov, bool PorImporte)> Cruzar(IReadOnlyList<(int Id, DateTime Fecha, string Sentido, decimal Importe, string Concepto)> lineas,
        IReadOnlyList<MovimientoPayPal> movimientos)
    {
        var conReferencia = movimientos.Where(m => ServicioExtractoPayPal.EsTraspasoBanco(m) && !string.IsNullOrWhiteSpace(m.ReferenciaBanco))
            .Select(m => (Ref: ReglasPalabrasClave.Normalizar(m.ReferenciaBanco), Mov: m)).Where(x => x.Ref.Length >= 8).ToList();
        var r = new Dictionary<int, (MovimientoPayPal, bool)>();
        foreach (var l in lineas)
        {
            var texto = ReglasPalabrasClave.Normalizar(l.Concepto);
            if (conReferencia.Where(x => texto.Contains(x.Ref, StringComparison.Ordinal)).Select(x => x.Mov).FirstOrDefault() is { } m) r[l.Id] = (m, false);
        }
        var tomadas = r.Values.Select(v => v.Item1.IdTransaccion).ToHashSet(StringComparer.Ordinal);
        foreach (var m in movimientos.Where(m => m.IdLineaBanco is int)) if (!r.ContainsKey(m.IdLineaBanco!.Value)) tomadas.Add(m.IdTransaccion);
        foreach (var l in lineas.Where(l => !r.ContainsKey(l.Id) && l.Sentido == ServicioConciliacionN43.Cargo).OrderBy(l => l.Fecha).ThenBy(l => l.Id))
        {
            var ya = movimientos.FirstOrDefault(m => m.IdLineaBanco == l.Id && m.Evento == "T0300");
            var m = ya ?? movimientos.Where(x => x.Evento == "T0300" && x.Estado == "S" && !tomadas.Contains(x.IdTransaccion) && ServicioExtractoPayPal.ImporteEur(x) == l.Importe
                    && (l.Fecha - x.Fecha.Date).Days is >= 0 and <= DiasCargo)
                .OrderBy(x => (l.Fecha - x.Fecha.Date).Days).ThenBy(x => x.IdTransaccion, StringComparer.Ordinal).FirstOrDefault();
            if (m is null) continue;
            r[l.Id] = (m, true);
            tomadas.Add(m.IdTransaccion);
        }
        return r;
    }

    /// <summary>Días como mucho entre la recarga de PayPal y el cargo en el banco, para cruzarlos por importe.</summary>
    public const int DiasCargo = 10;

    /// <summary>Contabiliza las líneas que tienen cuenta y no asiento; las que no se pueden quedan en <paramref name="sinAsiento"/> con su motivo.</summary>
    private async Task ContabilizarAsync(string idSociedad, IReadOnlyList<int> ids, Actor actor, List<int> hechas, Dictionary<int, Error> sinAsiento)
    {
        var pendientes = await bd.EjecutarAsync(async s =>
        {
            var conCuenta = (await ImputacionesAsync(s, ids)).Keys.ToHashSet();
            var conAsiento = (await AsientosAsync(s, ids)).Keys.ToHashSet();
            return ids.Where(i => conCuenta.Contains(i) && !conAsiento.Contains(i)).ToList();
        });
        if (pendientes.Count == 0) return;
        var r = await conciliacion.ContabilizarLineasAsync(idSociedad, pendientes, actor);
        hechas.AddRange(r.Asientos.Keys);
        foreach (var (id, errores) in r.Rechazadas) sinAsiento[id] = errores[0];
    }

    /// <summary>Desactiva las palabras clave con «PayPal» (no las borra) y crea la de traspaso por el mandato, si no existe.</summary>
    private Task<(int Desactivadas, bool Creada)> PalabrasAsync(string idSociedad, SimulacionReasignacionPayPal simulacion) => bd.EnTransaccionAsync(async s =>
    {
        var desactivadas = await s.EjecutarAsync(
            "UPDATE PalabrasClaveBancarias SET Activa = False WHERE IdSociedad = ? AND Activa = True AND (PalabraClave LIKE '%PAYPAL%' OR PalabraClave2 LIKE '%PAYPAL%')", idSociedad);
        if (simulacion.Mandato is not { } mandato || await PuenteAsync(s, idSociedad, DateTime.Today.Year) is not { } puente) return (desactivadas, false);
        var existe = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM PalabrasClaveBancarias WHERE IdSociedad = ? AND Activa = True AND PalabraClave = ? AND PalabraClave2 IS NULL",
            idSociedad, mandato), CultureInfo.InvariantCulture) > 0;
        if (existe) return (desactivadas, false);
        // Sentido «H» en PalabrasClaveBancarias = cargos de la línea (el convenio de la 572).
        await s.EjecutarAsync("INSERT INTO PalabrasClaveBancarias (IdSociedad, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial, Activa) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
            idSociedad, null, "H", mandato, null, puente.Identidad, null, true);
        return (desactivadas, true);
    });

    /// <summary>
    /// Mandato SEPA de PayPal en el texto del cargo: la palabra justo antes de la referencia del cargo («… 5VE22254269KL 1053565419136/PAYPAL»), si
    /// tiene letras y cifras.
    /// </summary>
    internal static string? Mandato(string concepto, string referencia)
    {
        var m = Regex.Match(concepto ?? "", @"([A-Z0-9]{8,35})\s+" + Regex.Escape(referencia.Trim()), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!m.Success) return null;
        var t = m.Groups[1].Value.ToUpperInvariant();
        return t.Any(char.IsLetter) && t.Any(char.IsDigit) ? t : null;
    }

    /// <summary>Una cuenta de la línea del banco pasa a la de PayPal salvo que sea la 555 de pendientes, de bancos (572) o la de traspasos.</summary>
    private static bool PasaAPayPal(ImputacionActual i) =>
        i.Origen != CuentaPendientesN43.Origen && i.Origen != ServicioLineasN43.OrigenTraspaso && !i.Codigo.StartsWith("572", StringComparison.Ordinal) && !i.Codigo.StartsWith("555", StringComparison.Ordinal);

    private static string? Comercio(IReadOnlyList<MovimientoPayPal> todos, MovimientoPayPal? m)
    {
        if (m is null) return null;
        var pago = m.IdReferencia is { } r ? todos.FirstOrDefault(x => x.IdTransaccion == r) : null;
        return pago?.NombreContraparte ?? pago?.CorreoContraparte ?? m.NombreContraparte;
    }

    internal sealed record ImputacionActual(int Identidad, string Codigo, decimal Importe, string Origen, string? Concepto, int? IdCentro);

    private static async Task<Dictionary<int, IReadOnlyList<ImputacionActual>>> ImputacionesAsync(ISesionDatos s, IReadOnlyCollection<int> ids)
    {
        var r = new Dictionary<int, IReadOnlyList<ImputacionActual>>();
        foreach (var bloque in ids.Distinct().Chunk(200))
        {
            var filas = await s.ConsultarAsync(
                "SELECT i.IdLineaExtractoBancario, i.IdIdentidadContable, i.ImporteFirmado, i.Origen, i.Concepto, i.IdCentroCoste FROM ImputacionesLineaExtractoBancario AS i " +
                $"WHERE i.Estado <> 'DESCARTADA' AND i.IdLineaExtractoBancario IN ({ConsultaLineasN43.Lista(bloque)}) ORDER BY i.IdImputacionLineaExtractoBancario",
                f => (Linea: f.Entero("IdLineaExtractoBancario"), Identidad: f.Entero("IdIdentidadContable"), Importe: f.Decimal("ImporteFirmado"), Origen: (f.Texto("Origen") ?? "").Trim(),
                    Concepto: f.Texto("Concepto"), Centro: f.EnteroNulo("IdCentroCoste")));
            var codigos = new Dictionary<int, string>();
            foreach (var i in filas.Select(f => f.Identidad).Distinct())
                codigos[i] = await s.EscalarAsync("SELECT TOP 1 Codigo FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC", i) is string c ? c.Trim() : "";
            foreach (var g in filas.GroupBy(f => f.Linea))
                r[g.Key] = g.Select(f => new ImputacionActual(f.Identidad, codigos[f.Identidad], f.Importe, f.Origen, f.Concepto, f.Centro)).ToList();
        }
        return r;
    }

    /// <summary>Líneas con asiento: true si es de ProContaVF, false si del ERP.</summary>
    private static async Task<Dictionary<int, bool>> AsientosAsync(ISesionDatos s, IReadOnlyCollection<int> ids)
    {
        var r = new Dictionary<int, bool>();
        foreach (var bloque in ids.Distinct().Chunk(200))
            foreach (var f in await s.ConsultarAsync(
                "SELECT c.IdLineaExtractoBancario, a.MotorPropietario FROM ContabilizacionesLineaExtracto AS c INNER JOIN Asientos AS a ON c.IdAsiento = a.IdAsiento " +
                $"WHERE c.Estado <> 'ANULADA' AND c.IdLineaExtractoBancario IN ({ConsultaLineasN43.Lista(bloque)})",
                x => (Linea: x.Entero("IdLineaExtractoBancario"), Propio: x.Texto("MotorPropietario") == ServicioConciliacionN43.MotorPropietario)))
                r[f.Linea] = f.Propio;
        return r;
    }

    private static async Task<Dictionary<int, int>> FacturasAsync(ISesionDatos s, IReadOnlyCollection<int> ids)
    {
        var r = new Dictionary<int, int>();
        foreach (var bloque in ids.Distinct().Chunk(200))
            foreach (var f in await s.ConsultarAsync(
                $"SELECT LineaN43, COUNT(*) AS N FROM FacturasCompra WHERE LineaN43 IN ({ConsultaLineasN43.Lista(bloque)}) GROUP BY LineaN43",
                x => (Linea: x.Entero("LineaN43"), N: x.Entero("N"))))
                r[f.Linea] = f.N;
        return r;
    }

    private sealed record CuentaPuente(int Identidad, string Codigo);

    private static async Task<CuentaPuente?> PuenteAsync(ISesionDatos s, string idSociedad, int anio)
    {
        var id = await s.EscalarAsync(
            "SELECT TOP 1 c.IdIdentidadContable FROM CuentasContables AS c INNER JOIN SociedadesEjercicios AS se ON c.IdSociedadEjercicio = se.IdSociedadEjercicio " +
            "WHERE se.IdSociedad = ? AND se.Ejercicio = ? AND c.Codigo = ?", idSociedad, anio.ToString(CultureInfo.InvariantCulture), ServicioLineasN43.CuentaPuentePredeterminada);
        return id is null or DBNull ? null : new CuentaPuente(Convert.ToInt32(id, CultureInfo.InvariantCulture), ServicioLineasN43.CuentaPuentePredeterminada);
    }
}
