using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Norma43.Lineas;

namespace ProConta.Facturacion.CobrosCliente;

/// <summary>
/// Lecturas de la pestaña Cobros de la ficha del cliente (facturacion/cobros-cliente 2026-12-13), en la sociedad de trabajo y en todos sus
/// ejercicios. Pocas consultas que se cruzan en memoria (con Access, mucho más rápido que una por línea) y sin parámetros dentro de
/// subconsultas: Access los reordena y la consulta no devuelve nada (terceros/pantallas 2026-12-01 21:33).
/// <list type="bullet">
/// <item>Movimientos: las líneas N43 que cobran, cobran en parte o devuelven facturas del cliente, más las que llevan su 430 (solo las
/// subcuentas que no comparte con otro cliente), sin las de una remesa ni sus recibos desglosados.</item>
/// <item>Recibos: los de las remesas emitidas desde ProContaVF (RecibosSEPA, sin los borradores) y, antes, los de las remesas del banco
/// desglosadas en Líneas N43 (la línea del recibo en el extracto ficticio de la remesa, enlazada con la factura).</item>
/// </list>
/// </summary>
public sealed class ConsultaCobrosCliente(IBaseDatos bd, ConsultaLineasN43 lineas)
{
    public ConsultaCobrosCliente(IBaseDatos bd) : this(bd, new ConsultaLineasN43(bd)) { }

    private sealed record FacturaLeida(int Id, string Numero, string Descripcion, int? Cobro, int? Devolucion);

    private sealed record ReciboLeido(int Id, int IdRemesa, string Remesa, string EstadoRemesa, DateTime FechaCargo, int IdFactura, int Intento, decimal Importe,
        string Estado, string? Motivo, DateTime? FechaDevolucion, int? Linea, int? LineaDevolucion);

    private sealed record Leido(Dictionary<int, FacturaLeida> Facturas, IReadOnlyList<(int IdFactura, int Intento, int? Cobro, int? Devolucion)> Reintentos,
        IReadOnlyList<(int IdFactura, int Linea)> Parciales, HashSet<int> Imputadas, IReadOnlyList<ReciboLeido> Recibos);

    public async Task<CobrosDeCliente> LeerAsync(string idSociedad, int idCliente)
    {
        var leido = await bd.EjecutarAsync<Leido?>(async s =>
        {
            var ejercicios = (await s.ConsultarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ?", f => f.Entero("IdSociedadEjercicio"), idSociedad)).ToList();
            if (ejercicios.Count == 0) return null;
            var facturas = (await s.ConsultarAsync(
                    "SELECT f.IdFactura, s.Prefijo, f.NumeroFactura, f.Descripcion, f.DescripcionAbreviada, f.LineaN43, f.LineaN43Devolucion " +
                    $"FROM Facturas AS f LEFT JOIN SeriesFacturacion AS s ON s.IdSerie = f.IdSerie WHERE f.IdCliente = ? AND f.IdSociedadEjercicio IN ({Lista(ejercicios)})",
                    f => new FacturaLeida(f.Entero("IdFactura"), string.IsNullOrWhiteSpace(f.Texto("NumeroFactura"))
                            ? FacturaVenta.RotuloBorrador(f.Entero("IdFactura")) : (f.Texto("Prefijo")?.Trim() ?? "") + f.Texto("NumeroFactura")!.Trim(),
                        (string.IsNullOrWhiteSpace(f.Texto("DescripcionAbreviada")) ? f.Texto("Descripcion") : f.Texto("DescripcionAbreviada"))?.Trim() ?? "",
                        Positivo(f.EnteroNulo("LineaN43")), Positivo(f.EnteroNulo("LineaN43Devolucion"))), idCliente))
                .ToDictionary(f => f.Id);
            var reintentos = (await s.ConsultarAsync(
                    "SELECT r.IdFactura, r.Intento, r.LineaN43, r.LineaN43Devolucion FROM ReintentosSEPA AS r INNER JOIN Facturas AS f ON r.IdFactura = f.IdFactura WHERE f.IdCliente = ?",
                    f => (IdFactura: f.Entero("IdFactura"), Intento: f.Entero("Intento"), Cobro: Positivo(f.EnteroNulo("LineaN43")), Devolucion: Positivo(f.EnteroNulo("LineaN43Devolucion"))), idCliente))
                .Where(r => facturas.ContainsKey(r.IdFactura)).ToList();
            var parciales = (await s.ConsultarAsync(
                    "SELECT c.IdFactura, c.LineaN43 FROM CobrosParcialesN43 AS c INNER JOIN Facturas AS f ON c.IdFactura = f.IdFactura WHERE f.IdCliente = ?",
                    f => (IdFactura: f.Entero("IdFactura"), Linea: f.Entero("LineaN43")), idCliente))
                .Where(p => facturas.ContainsKey(p.IdFactura)).ToList();
            var cuentas = await s.ConsultarAsync("SELECT IdCliente, IdIdentidadContable FROM CuentasClientesSociedad WHERE IdSociedad = ? AND IdIdentidadContable IS NOT NULL",
                f => (IdCliente: f.Entero("IdCliente"), IdIdentidad: f.Entero("IdIdentidadContable")), idSociedad);
            var propias = ReglasCobrosCliente.CuentasPropias(cuentas, idCliente);
            var imputadas = propias.Count == 0 ? new HashSet<int>()
                : (await s.ConsultarAsync(
                    $"SELECT DISTINCT IdLineaExtractoBancario FROM ImputacionesLineaExtractoBancario WHERE Estado <> 'DESCARTADA' AND IdIdentidadContable IN ({Lista(propias)})",
                    f => f.Entero("IdLineaExtractoBancario"))).ToHashSet();
            var recibos = (await s.ConsultarAsync(
                    "SELECT rc.IdReciboSEPA, rc.IdFactura, rc.Intento, rc.Importe, rc.Estado, rc.MotivoDevolucion, rc.FechaDevolucion, rc.LineaN43, rc.LineaN43Devolucion, " +
                    "rm.IdRemesaSEPA, rm.Numero, rm.Estado AS EstadoRemesa, rm.FechaCargo " +
                    "FROM RecibosSEPA AS rc INNER JOIN RemesasSEPA AS rm ON rc.IdRemesaSEPA = rm.IdRemesaSEPA WHERE rm.IdSociedad = ? AND rm.Estado <> ?",
                    f => new ReciboLeido(f.Entero("IdReciboSEPA"), f.Entero("IdRemesaSEPA"), f.Texto("Numero")?.Trim() ?? "", f.Texto("EstadoRemesa")?.Trim() ?? "",
                        f.Fecha("FechaCargo").Date, f.Entero("IdFactura"), f.Entero("Intento"), f.Decimal("Importe"), f.Texto("Estado")?.Trim() ?? "",
                        f.Texto("MotivoDevolucion")?.Trim(), f.FechaNula("FechaDevolucion")?.Date, Positivo(f.EnteroNulo("LineaN43")), Positivo(f.EnteroNulo("LineaN43Devolucion"))),
                    idSociedad, EstadosRemesaSepa.Borrador))
                .Where(r => facturas.ContainsKey(r.IdFactura)).ToList();
            return new Leido(facturas, reintentos, parciales, imputadas, recibos);
        });
        if (leido is null) return CobrosDeCliente.Vacio;
        var facturas = leido.Facturas;

        // Intentos de cobro de cada factura: (factura, intento, línea de cobro, línea de devolución).
        var intentos = facturas.Values.Where(f => f.Cobro is not null).Select(f => (IdFactura: f.Id, Intento: 1, Cobro: f.Cobro!.Value, f.Devolucion))
            .Concat(leido.Reintentos.Where(r => r.Cobro is not null).Select(r => (r.IdFactura, r.Intento, Cobro: r.Cobro!.Value, r.Devolucion)))
            .ToList();
        var cobra = intentos.GroupBy(i => i.Cobro).ToDictionary(g => g.Key, g => g.Select(i => i.IdFactura).Distinct().ToList());
        var devuelve = intentos.Where(i => i.Devolucion is not null).GroupBy(i => i.Devolucion!.Value).ToDictionary(g => g.Key, g => g.Select(i => i.IdFactura).Distinct().ToList());
        foreach (var r in leido.Recibos.Where(r => r.LineaDevolucion is not null))
        {
            if (!devuelve.TryGetValue(r.LineaDevolucion!.Value, out var l)) devuelve[r.LineaDevolucion.Value] = l = [];
            if (!l.Contains(r.IdFactura)) l.Add(r.IdFactura);
        }
        var parcial = leido.Parciales.GroupBy(p => p.Linea).ToDictionary(g => g.Key, g => g.Select(p => p.IdFactura).Distinct().ToList());

        var ids = cobra.Keys.Concat(devuelve.Keys).Concat(parcial.Keys).Concat(leido.Imputadas)
            .Concat(leido.Recibos.Where(r => r.Linea is not null).Select(r => r.Linea!.Value)).ToHashSet();
        var datos = (await lineas.LineasAsync(idSociedad, null, ids)).ToDictionary(l => l.Id);

        var movimientos = new List<MovimientoCobro>();
        foreach (var l in datos.Values.Where(l => !l.EsRecibo && !l.Explotada))
        {
            var deEstas = cobra.GetValueOrDefault(l.Id, []).Concat(parcial.GetValueOrDefault(l.Id, [])).Concat(devuelve.GetValueOrDefault(l.Id, [])).Distinct().ToList();
            var enlazada = deEstas.Count > 0 || leido.Imputadas.Contains(l.Id);
            if (!enlazada) continue;
            var tipo = ReglasCobrosCliente.Tipo(devuelve.ContainsKey(l.Id), parcial.ContainsKey(l.Id), cobra.ContainsKey(l.Id), l.ImporteFirmado);
            var numeros = deEstas.Count > 0 ? string.Join(", ", deEstas.Select(f => facturas[f].Numero)) : l.Facturas;
            movimientos.Add(new MovimientoCobro(l.Id, l.FechaOperacion, l.Ejercicio, l.NombreBanco, l.Concepto ?? l.ConceptoComun ?? "", tipo, numeros, deEstas,
                l.ImporteFirmado, l.IdAsiento, l.CuentaDestino));
        }

        var recibos = new List<ReciboCliente>();
        var deProConta = new HashSet<int>();
        foreach (var r in leido.Recibos)
        {
            var f = facturas[r.IdFactura];
            if (r.Linea is int lr) deProConta.Add(lr);
            DateTime? conciliado = r.Linea is int c && datos.TryGetValue(c, out var lc) ? lc.FechaOperacion : null;
            DateTime? fechaDev = r.LineaDevolucion is int d && datos.TryGetValue(d, out var ld) ? ld.FechaOperacion : r.FechaDevolucion;
            recibos.Add(new ReciboCliente(r.Id, r.FechaCargo, r.FechaCargo.Year, r.Remesa, r.IdRemesa, r.IdFactura, f.Numero, f.Descripcion, r.Intento, r.Importe,
                r.Estado switch { EstadosRemesaSepa.ReciboCobrado => EstadoReciboCliente.Cobrado, EstadosRemesaSepa.ReciboDevuelto => EstadoReciboCliente.Devuelto, _ => EstadoReciboCliente.Pendiente },
                MotivosDevolucionSepa.Buscar(r.Motivo)?.TextoCompleto, r.Linea, conciliado, r.LineaDevolucion, fechaDev, r.EstadoRemesa));
        }
        // Recibos de las remesas del banco: el cobro de la factura es una línea de un extracto ficticio de remesa.
        foreach (var i in intentos)
        {
            if (deProConta.Contains(i.Cobro) || !datos.TryGetValue(i.Cobro, out var l) || !l.EsRecibo) continue;
            var f = facturas[i.IdFactura];
            DateTime? fechaDev = i.Devolucion is int d && datos.TryGetValue(d, out var ld) ? ld.FechaOperacion : null;
            recibos.Add(new ReciboCliente(null, l.FechaOperacion, l.Ejercicio, null, null, i.IdFactura, f.Numero, f.Descripcion, i.Intento, l.Importe,
                i.Devolucion is null ? EstadoReciboCliente.Cobrado : EstadoReciboCliente.Devuelto, null, l.Id, l.FechaOperacion, i.Devolucion, fechaDev, null));
        }

        return new CobrosDeCliente(
            movimientos.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.IdLinea).ToList(),
            recibos.OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Factura, StringComparer.Ordinal).ThenByDescending(r => r.Intento).ToList());
    }

    private static int? Positivo(int? v) => v is int x and > 0 ? x : null;

    private static string Lista(IEnumerable<int> ids) => string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));
}
