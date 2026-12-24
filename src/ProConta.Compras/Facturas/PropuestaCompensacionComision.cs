using System.Globalization;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Una plataforma de venta (Airbnb, Booking…) en la pantalla «Compensar comisiones» (facturacion/reservas/compensacion-comision/pantalla): el proveedor
/// que factura la comisión y el cliente de su regla de venta, con su 430 del ejercicio. <paramref name="CargoCobro"/>: porcentaje del total que la
/// plataforma descuenta del cobro además de la comisión (Booking 1,3 %; lo factura con la comisión). <paramref name="CobroTrasSalida"/>: la fecha
/// de la estancia que cuenta es la salida (Booking) y no la entrada (Airbnb).
/// </summary>
public sealed record PlataformaComision(int IdProveedor, string Nombre, int IdCliente, string? Cuenta430, decimal CargoCobro, bool CobroTrasSalida, int? IdOrigen = null);

/// <summary>
/// Factura de comisión exportada de una plataforma. <paramref name="Importe"/>: lo que su asiento llevó a la 410 (total menos retención; negativo
/// en un abono). <paramref name="Compensado"/>: lo repartido entre sus facturas de venta (tabla RepartosComision). <paramref name="Antigua"/>:
/// compensada antes de la pantalla, con un asiento sin reparto (los dos apuntes con la factura de compra). <paramref name="Problema"/>: por qué no se
/// puede compensar (sin una sola cuenta 400/410 en el asiento, sin 430 del cliente…). <paramref name="Reservas"/>: las líneas por reserva de su PDF
/// (Airbnb, <see cref="LectorComisionAirbnb"/>); null si no tiene o no se han podido leer. <paramref name="Documento"/>: su número de factura de Airbnb
/// (AIUC-…), del número registrado o del nombre del PDF. <paramref name="PdfSinReservas"/>: tiene PDF pero no trae texto con líneas de reserva.
/// </summary>
public sealed record ComisionPlataforma(int IdRegistro, string? Numero, DateTime? Fecha, string? Cuenta410, decimal Importe, decimal Compensado,
    int? IdAsientoCompensacion, bool Antigua, int? IdAsientoFactura, string? Problema = null, IReadOnlyList<LineaComisionReserva>? Reservas = null,
    string? Documento = null, bool PdfSinReservas = false)
{
    /// <summary>Parte de la comisión que sigue viva en la 410: todo, si es antigua (su asiento no dice contra qué facturas de venta).</summary>
    public decimal SinCompensar => Antigua ? Importe : Importe - Compensado;

    public EstadoComision Estado =>
        Antigua ? EstadoComision.SinFacturaVenta
        : Compensado == 0m ? EstadoComision.SinCompensar
        : Compensado == Importe ? EstadoComision.Compensada
        : EstadoComision.Parcial;

    /// <summary>Se le busca cruce: sin compensar o antigua (su compensación se sustituye por la nueva en un solo paso).</summary>
    public bool PorCompensar => Estado is EstadoComision.SinCompensar or EstadoComision.SinFacturaVenta && Importe != 0m;
}

public enum EstadoComision { SinCompensar, Parcial, Compensada, SinFacturaVenta }

/// <summary>
/// Factura de venta de la plataforma (su cliente comparte la 430 del cliente de la regla de venta). <paramref name="Referencia"/>: la fecha de la
/// estancia con la que se cruza (la salida o la entrada, según la plataforma; si tiene varias reservas, la última). <paramref name="Prevista"/>:
/// comisión de sus ventas (Avaibook) más el cargo por cobrar de la plataforma. <paramref name="Cobrado"/>: cobros conciliados en Líneas N43.
/// <paramref name="Compensado"/>: comisión ya compensada contra ella. <paramref name="PeriodoDesde"/> y <paramref name="PeriodoHasta"/>: el periodo del
/// servicio de la factura (FechaInicioValidez y FechaFinValidez, o la fecha de operación), que no es la fecha de emisión.
/// </summary>
public sealed record VentaPlataforma(int IdFactura, string Numero, DateTime Fecha, string Nombre, string Reservas, int? IdActivo, DateTime? Entrada, DateTime? Salida,
    DateTime? Referencia, decimal Total, decimal Cobrado, decimal Prevista, decimal Compensado, IReadOnlyList<int> LineasN43,
    DateTime? PeriodoDesde = null, DateTime? PeriodoHasta = null, string? Cuenta430 = null)
{
    /// <summary>Lo que queda vivo en la 430: total menos lo cobrado y lo compensado.</summary>
    public decimal Pendiente => Total - Cobrado - Compensado;

    public EstadoVenta Estado =>
        Pendiente == 0m ? EstadoVenta.Cuadrada
        : Pendiente < 0m ? EstadoVenta.CompensadaDeMas
        : Cobrado == 0m && Compensado == 0m ? EstadoVenta.SinCobroNiComision
        : Cobrado == 0m ? EstadoVenta.FaltaCobro
        : Compensado == 0m ? EstadoVenta.FaltaComision
        : EstadoVenta.ComisionAMedias;
}

public enum EstadoVenta { Cuadrada, CompensadaDeMas, SinCobroNiComision, FaltaCobro, FaltaComision, ComisionAMedias }

/// <summary>Parte de una factura de comisión compensada contra una factura de venta (una fila de RepartosComision).</summary>
public sealed record RepartoComision(int IdRegistro, int IdFactura, decimal Importe);

/// <summary>Todo lo de una plataforma en el ejercicio, para la pantalla.</summary>
public sealed record DatosCompensacionPlataforma(PlataformaComision Plataforma, IReadOnlyList<ComisionPlataforma> Comisiones, IReadOnlyList<VentaPlataforma> Ventas,
    IReadOnlyList<RepartoComision> Repartos);

public enum ConfianzaCruce { Segura, Dudosa, SinCruce }

/// <summary>Una factura de venta del cruce propuesto, con lo que se compensaría contra ella.</summary>
public sealed record LineaCruce(int IdFactura, decimal Importe);

/// <summary>Cruce propuesto para una factura de comisión: las facturas de venta, si es segura (entra en «Compensar las propuestas») y por qué.</summary>
public sealed record PropuestaCruce(int IdRegistro, ConfianzaCruce Confianza, string Motivo, IReadOnlyList<LineaCruce> Lineas)
{
    public decimal Repartido => Lineas.Sum(l => l.Importe);
}

/// <summary>
/// Propuesta del cruce de las comisiones sin compensar con las facturas de venta (facturacion/reservas/compensacion-comision/pantalla, punto 6 del
/// desglose), sin BD. Las comisiones se recorren por fecha, primero para asignar las seguras y después las demás con lo que queda, y cada una consume
/// la comisión prevista que se le asigna, para que una factura de venta no se proponga a dos comisiones por más de su prevista. Por este orden:
/// (a) una sola factura de venta de la ventana de fechas cuya prevista disponible coincide con el importe: segura;
/// (b) el conjunto de facturas de un mes (del mismo activo o de todos) cuya prevista suma el importe (comisión mensual): segura si es la única combinación;
/// (c) una factura cuyo pendiente tras el cobro coincide con el importe aunque la prevista no: segura, con su nota;
/// (d) la factura o el mes que más se acerca, si la diferencia es pequeña: dudosa (no entra en «Compensar las propuestas»);
/// (e) sin cruce.
/// Umbrales ajustados con las comisiones reales de 2026 (Decisions del nodo): ventana de la estancia de <see cref="DiasAntes"/> días antes a
/// <see cref="DiasDespues"/> después de la fecha de la comisión; tolerancia de <see cref="Tolerancia"/> por factura de venta (el redondeo del cargo de
/// cobro de Booking); diferencia de una dudosa de hasta <see cref="MaxDiferenciaDudosa"/> o el <see cref="PorcentajeDudosa"/> % del importe.
/// </summary>
public static class ReglasPropuestaComision
{
    public const int DiasAntes = 75;
    public const int DiasDespues = 20;
    public const decimal Tolerancia = 0.01m;
    public const decimal MaxDiferenciaDudosa = 2m;
    public const decimal PorcentajeDudosa = 5m;
    /// <summary>Más facturas en un mes no se combinan (la búsqueda de subconjuntos crece 2^n).</summary>
    public const int MaxFacturasMes = 22;
    private const int MaxNodos = 400_000;

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static string Imp(decimal v) => v.ToString("N2", Es) + " €";

    public static IReadOnlyList<PropuestaCruce> Proponer(DatosCompensacionPlataforma datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var disponible = datos.Ventas.ToDictionary(v => v.IdFactura, v => v.Prevista - v.Compensado);
        var pendiente = datos.Ventas.ToDictionary(v => v.IdFactura, v => v.Pendiente);
        var porCruzar = datos.Comisiones.Where(c => c.PorCompensar && c.Problema is null).OrderBy(c => c.Fecha ?? DateTime.MaxValue).ThenBy(c => c.IdRegistro).ToList();
        var r = new Dictionary<int, PropuestaCruce>();
        void Asignar(PropuestaCruce p)
        {
            foreach (var l in p.Lineas)
            {
                disponible[l.IdFactura] -= l.Importe;
                pendiente[l.IdFactura] -= l.Importe;
            }
            r[p.IdRegistro] = p;
        }
        // Primero las seguras, para que una dudosa no se quede la reserva que cuadra exacta con otra comisión; después el resto con lo que queda.
        // En cada pasada, los cargos originales de un abono (Airbnb) van después de la factura del abono: cubren lo que esa no llegó a compensar.
        var originales = Originales(datos.Comisiones);
        var orden = porCruzar.OrderBy(c => originales.ContainsKey(c.IdRegistro)).ToList();
        var ids = porCruzar.Select(c => c.IdRegistro).ToHashSet();
        foreach (var c in orden)
        {
            // Un cargo original espera a que la factura de su abono tenga su propuesta (en la segunda pasada, si esa no es segura).
            if (originales.TryGetValue(c.IdRegistro, out var o) && ids.Contains(o.Abono.IdRegistro) && !r.ContainsKey(o.Abono.IdRegistro)) continue;
            if (ProponerUna(c, datos, disponible, pendiente, originales) is { Confianza: ConfianzaCruce.Segura } p) Asignar(p);
        }
        foreach (var c in orden.Where(c => !r.ContainsKey(c.IdRegistro)))
            Asignar(ProponerUna(c, datos, disponible, pendiente, originales));
        return porCruzar.Select(c => r[c.IdRegistro]).ToList();
    }

    private static PropuestaCruce ProponerUna(ComisionPlataforma c, DatosCompensacionPlataforma datos, Dictionary<int, decimal> disponible, Dictionary<int, decimal> pendiente,
        IReadOnlyDictionary<int, (ComisionPlataforma Abono, LineaComisionReserva Linea)> originales)
    {
        var importe = c.Importe;
        if (importe <= 0m)
            return new(c.IdRegistro, ConfianzaCruce.SinCruce, "Es un abono: crúzalo a mano con la factura de venta que corrige.", []);
        if (originales.TryGetValue(c.IdRegistro, out var o)) return PorAbono(c, o.Abono, o.Linea, datos, disponible);
        if (c.Reservas is { Count: > 0 } reservas) return PorCodigo(c, datos, reservas, disponible, originales);
        if (c.PdfSinReservas && c.Documento is not null)
            return new(c.IdRegistro, ConfianzaCruce.SinCruce,
                "El PDF de la factura no trae texto, así que no sé de qué reserva es (Airbnb factura por reserva y por fechas e importes podría acertar por casualidad). Añade a mano su factura de venta.", []);
        var fecha = c.Fecha ?? DateTime.Today;
        var ventana = datos.Ventas
            .Where(v => disponible[v.IdFactura] > 0m && v.Referencia is { } f && f >= fecha.AddDays(-DiasAntes) && f <= fecha.AddDays(DiasDespues))
            .OrderBy(v => v.Referencia).ThenBy(v => v.IdFactura).ToList();

        // (a) Una sola factura cuya comisión prevista disponible coincide.
        var exactas = ventana.Where(v => Math.Abs(disponible[v.IdFactura] - importe) <= Tolerancia).ToList();
        if (exactas.Count == 1)
            return new(c.IdRegistro, ConfianzaCruce.Segura, $"Coincide con la comisión prevista de la reserva ({Imp(disponible[exactas[0].IdFactura])}).",
                [new LineaCruce(exactas[0].IdFactura, importe)]);
        if (exactas.Count > 1)
        {
            var cercana = exactas.OrderBy(v => Math.Abs((v.Referencia!.Value - fecha).TotalDays)).First();
            return new(c.IdRegistro, ConfianzaCruce.Dudosa,
                $"{exactas.Count} reservas tienen esa comisión prevista; propongo la de fecha más cercana. Comprueba cuál es en la factura de la plataforma.",
                [new LineaCruce(cercana.IdFactura, importe)]);
        }

        // (b) Comisión mensual: las facturas de un mes cuya prevista suma el importe.
        var grupos = Grupos(ventana, datos.Plataforma.CobroTrasSalida);
        var soluciones = new List<(string Rotulo, IReadOnlyList<VentaPlataforma> Ventas)>();
        foreach (var g in grupos)
            foreach (var s in Subconjuntos(g.Ventas, importe, disponible))
                if (!soluciones.Any(x => MismoConjunto(x.Ventas, s))) soluciones.Add((g.Rotulo, s));
        if (soluciones.Count > 0)
        {
            var (rotulo, elegidas) = soluciones[0];
            var lineas = Repartir(elegidas, importe, disponible);
            var segura = soluciones.Count == 1;
            return new(c.IdRegistro, segura ? ConfianzaCruce.Segura : ConfianzaCruce.Dudosa,
                (segura ? $"La comisión prevista de {elegidas.Count} reservas de {rotulo} suma el importe de la factura."
                        : $"Hay {soluciones.Count} combinaciones de reservas cuya comisión prevista suma el importe; propongo las de {rotulo}. Compruébalo en la factura de la plataforma.")
                + (datos.Plataforma.CargoCobro != 0m ? $" Incluye el cargo por cobro del {datos.Plataforma.CargoCobro.ToString("0.##", Es)} %." : ""),
                lineas);
        }

        // (c) Una factura cuyo pendiente tras el cobro coincide aunque la prevista no.
        var porCobro = datos.Ventas.Where(v => v.Cobrado != 0m && Math.Abs(pendiente[v.IdFactura] - importe) <= Tolerancia).ToList();
        if (porCobro.Count == 1)
            return new(c.IdRegistro, ConfianzaCruce.Segura,
                $"No coincide con la comisión prevista ({Imp(porCobro[0].Prevista)}), pero sí con lo que falta por cobrar de la factura ({Imp(pendiente[porCobro[0].IdFactura])}).",
                [new LineaCruce(porCobro[0].IdFactura, importe)]);

        // (d) La más parecida, si la diferencia es pequeña.
        var umbral = Math.Max(MaxDiferenciaDudosa, Math.Round(importe * PorcentajeDudosa / 100m, 2));
        var mejorUna = ventana.Select(v => (Venta: v, Dif: disponible[v.IdFactura] - importe)).OrderBy(x => Math.Abs(x.Dif)).FirstOrDefault();
        var mejorGrupo = grupos.Where(g => g.Ventas.Count > 1).Select(g => (g.Rotulo, g.Ventas, Dif: g.Ventas.Sum(v => disponible[v.IdFactura]) - importe))
            .OrderBy(x => Math.Abs(x.Dif)).FirstOrDefault();
        if (mejorGrupo.Ventas is not null && Math.Abs(mejorGrupo.Dif) <= umbral && (mejorUna.Venta is null || Math.Abs(mejorGrupo.Dif) < Math.Abs(mejorUna.Dif)))
            return new(c.IdRegistro, ConfianzaCruce.Dudosa,
                $"Lo más parecido: la comisión prevista de las {mejorGrupo.Ventas.Count} reservas de {mejorGrupo.Rotulo} suma {Imp(mejorGrupo.Ventas.Sum(v => disponible[v.IdFactura]))}; " +
                $"la factura de comisión lleva {Imp(Math.Abs(mejorGrupo.Dif))} {(mejorGrupo.Dif > 0 ? "menos" : "más")}. Revísalo antes de compensar.",
                Repartir(mejorGrupo.Ventas, importe, disponible));
        if (mejorUna.Venta is not null && Math.Abs(mejorUna.Dif) <= umbral)
            return new(c.IdRegistro, ConfianzaCruce.Dudosa,
                $"La más parecida: comisión prevista {Imp(disponible[mejorUna.Venta.IdFactura])}; la factura de comisión lleva {Imp(Math.Abs(mejorUna.Dif))} {(mejorUna.Dif > 0 ? "menos" : "más")}. Revísala antes de compensar.",
                [new LineaCruce(mejorUna.Venta.IdFactura, importe)]);

        // (e) Sin cruce.
        return new(c.IdRegistro, ConfianzaCruce.SinCruce,
            ventana.Count == 0
                ? $"No hay facturas de venta con comisión por compensar y estancia entre el {fecha.AddDays(-DiasAntes):dd/MM/yyyy} y el {fecha.AddDays(DiasDespues):dd/MM/yyyy}."
                : "Ninguna factura de venta ni combinación de un mes cuadra con el importe. Añade a mano las facturas de venta de esta comisión.",
            []);
    }

    /// <summary>Facturas de un mes: por activo y mes de la estancia, y por mes con todos los activos.</summary>
    private static List<(string Rotulo, IReadOnlyList<VentaPlataforma> Ventas)> Grupos(IReadOnlyList<VentaPlataforma> ventana, bool trasSalida)
    {
        var r = new List<(string, IReadOnlyList<VentaPlataforma>)>();
        foreach (var mes in ventana.GroupBy(v => new DateTime(v.Referencia!.Value.Year, v.Referencia.Value.Month, 1)).OrderBy(g => g.Key))
        {
            var nombre = (trasSalida ? "salida en " : "entrada en ") + mes.Key.ToString("MMMM yyyy", Es);
            var porActivo = mes.GroupBy(v => v.IdActivo).ToList();
            foreach (var a in porActivo) r.Add((nombre + (porActivo.Count > 1 ? " del mismo alojamiento" : ""), a.ToList()));
            if (porActivo.Count > 1) r.Add((nombre, mes.ToList()));
        }
        return r;
    }

    /// <summary>Subconjuntos de al menos dos facturas cuya prevista disponible suma el importe (a lo sumo dos: basta para saber si es única).</summary>
    private static IEnumerable<IReadOnlyList<VentaPlataforma>> Subconjuntos(IReadOnlyList<VentaPlataforma> ventas, decimal importe, Dictionary<int, decimal> disponible)
    {
        if (ventas.Count < 2 || ventas.Count > MaxFacturasMes) yield break;
        var valores = ventas.Select(v => disponible[v.IdFactura]).ToArray();
        var tolerancia = Tolerancia * ventas.Count;
        if (valores.Sum() < importe - tolerancia) yield break;
        var resto = new decimal[valores.Length + 1];
        for (var i = valores.Length - 1; i >= 0; i--) resto[i] = resto[i + 1] + valores[i];
        var halladas = new List<IReadOnlyList<VentaPlataforma>>();
        var actual = new List<int>();
        var nodos = 0;
        void Buscar(int i, decimal suma)
        {
            if (halladas.Count >= 2 || ++nodos > MaxNodos) return;
            if (actual.Count >= 2 && Math.Abs(suma - importe) <= Tolerancia * actual.Count)
            {
                halladas.Add(actual.Select(k => ventas[k]).ToList());
                return;
            }
            if (i >= valores.Length || suma > importe + tolerancia || suma + resto[i] < importe - tolerancia) return;
            actual.Add(i);
            Buscar(i + 1, suma + valores[i]);
            actual.RemoveAt(actual.Count - 1);
            Buscar(i + 1, suma);
        }
        Buscar(0, 0m);
        foreach (var h in halladas) yield return h;
    }

    private static bool MismoConjunto(IReadOnlyList<VentaPlataforma> a, IReadOnlyList<VentaPlataforma> b) =>
        a.Count == b.Count && a.Select(v => v.IdFactura).OrderBy(x => x).SequenceEqual(b.Select(v => v.IdFactura).OrderBy(x => x));

    /// <summary>Cada factura recibe su prevista disponible; la última, lo que falta o sobra hasta el importe (los céntimos de redondeo).</summary>
    /// <summary>Diferencia con la comisión prevista de Avaibook que no impide que el cruce por código sea seguro (redondeos de céntimos).</summary>
    public const decimal ToleranciaCodigo = 0.05m;

    /// <summary>
    /// Cruce por código de reserva (2026-12-23): la comisión neta de cada reserva del PDF (facturas menos notas de crédito) contra la factura de venta que
    /// lleva ese código. Segura si todas las reservas con comisión tienen su factura de venta, las líneas suman el importe de la factura y la comisión
    /// coincide con la prevista (± <see cref="ToleranciaCodigo"/>); si no, dudosa con lo que no cuadra. Lo que no tiene factura de venta (anulaciones
    /// fuera de plazo) no se reparte: se queda en la 410. Cada abono de una reserva anulada cuyo cargo original va en otra factura deja sin cubrir su importe
    /// de las reservas de esta (la factura lleva eso menos): lo cubre el cargo original, si está registrado (<see cref="PorAbono"/>); si no, la propuesta es dudosa.
    /// </summary>
    private static PropuestaCruce PorCodigo(ComisionPlataforma c, DatosCompensacionPlataforma datos, IReadOnlyList<LineaComisionReserva> reservas,
        Dictionary<int, decimal> disponible, IReadOnlyDictionary<int, (ComisionPlataforma Abono, LineaComisionReserva Linea)> originales)
    {
        var importe = c.Importe;
        var notas = new List<string>();
        var dudosa = false;
        var leido = reservas.Sum(l => l.Importe);
        if (Math.Abs(leido - importe) > Tolerancia)
        {
            dudosa = true;
            notas.Add($"Las líneas del PDF suman {Imp(leido)} y la factura lleva {Imp(importe)}: comprueba que el PDF es el de esta factura.");
        }
        var registrados = originales.Values.Where(o => o.Abono.IdRegistro == c.IdRegistro).ToDictionary(o => o.Linea.Documento, StringComparer.OrdinalIgnoreCase);
        var candidatas = new List<(VentaPlataforma Venta, string Codigo, decimal Neto)>();
        var anuladas = 0;
        var abonos = 0m;
        foreach (var g in reservas.GroupBy(l => l.Codigo, StringComparer.OrdinalIgnoreCase))
        {
            var neto = g.Sum(l => l.Importe);
            if (neto == 0m) { anuladas++; continue; }
            var venta = datos.Ventas.FirstOrDefault(v => TieneCodigo(v.Reservas, g.Key));
            if (neto < 0m && venta is null && g.FirstOrDefault(l => l.Abono) is { } abono)
            {
                abonos -= neto;
                var original = abono.Documento[..abono.Documento.LastIndexOf("-CN-", StringComparison.OrdinalIgnoreCase)];
                if (registrados.ContainsKey(abono.Documento))
                    notas.Add($"{g.Key} ({Imp(neto)}) anula la factura {original}, registrada aparte, que compensa lo que este abono deja sin cubrir.");
                else
                {
                    dudosa = true;
                    notas.Add($"{g.Key} ({Imp(neto)}) es el abono de una reserva anulada cuya factura original ({original}) no está registrada: "
                        + $"regístrala y cubrirá los {Imp(-neto)} que quedan por compensar de estas reservas.");
                }
                continue;
            }
            if (venta is null)
            {
                dudosa = true;
                notas.Add($"{g.Key} ({Imp(neto)}) no tiene factura de venta (¿anulada fuera de plazo?): se queda en la 410.");
                continue;
            }
            if (neto < 0m)
            {
                dudosa = true;
                notas.Add($"{g.Key} ({Imp(neto)}) es un abono de la factura de venta {venta.Numero}: crúzalo a mano.");
                continue;
            }
            var prevista = disponible.GetValueOrDefault(venta.IdFactura);
            if (Math.Abs(prevista - neto) > ToleranciaCodigo)
            {
                dudosa = true;
                notas.Add($"{g.Key}: Airbnb factura {Imp(neto)} y la comisión prevista de Avaibook es {Imp(prevista)}.");
            }
            candidatas.Add((venta, g.Key, neto));
        }
        var lineas = new List<LineaCruce>();
        var resto = Math.Max(0m, Math.Min(importe, candidatas.Sum(x => x.Neto) - abonos));
        foreach (var x in candidatas.OrderBy(x => x.Venta.Referencia ?? DateTime.MaxValue).ThenBy(x => x.Venta.IdFactura))
        {
            var parte = Math.Min(x.Neto, resto);
            if (parte <= 0m) break;
            lineas.Add(new LineaCruce(x.Venta.IdFactura, parte));
            resto -= parte;
        }
        if (lineas.Count == 0)
            return new(c.IdRegistro, ConfianzaCruce.SinCruce, "Ninguna reserva del PDF de la factura tiene factura de venta. " + string.Join(" ", notas), []);
        var motivo = $"Por código de reserva, según el PDF de la factura: {candidatas.Count} {(candidatas.Count == 1 ? "reserva" : "reservas")}"
            + (anuladas > 0 ? $" ({anuladas} {(anuladas == 1 ? "anulada" : "anuladas")} dentro de la misma factura, sin importe)." : ".");
        return new(c.IdRegistro, dudosa ? ConfianzaCruce.Dudosa : ConfianzaCruce.Segura, string.Join(" ", [motivo, .. notas]), lineas);
    }

    /// <summary>
    /// Cargos originales registrados aparte (2026-12-23): una factura de comisión cuyo número de Airbnb es AIUC-X, cuando el PDF de otra trae el abono
    /// AIUC-X-CN-n de una reserva sin factura de venta. Por factura del cargo, la del abono y su línea.
    /// </summary>
    private static Dictionary<int, (ComisionPlataforma Abono, LineaComisionReserva Linea)> Originales(IReadOnlyList<ComisionPlataforma> comisiones)
    {
        var r = new Dictionary<int, (ComisionPlataforma, LineaComisionReserva)>();
        var porDocumento = comisiones.Where(c => c.Documento is not null && !c.Documento.Contains("-CN-", StringComparison.OrdinalIgnoreCase))
            .GroupBy(c => c.Documento!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var k in comisiones.Where(k => k.Reservas is { Count: > 0 }))
            foreach (var l in k.Reservas!.Where(l => l.Abono))
            {
                var original = l.Documento[..l.Documento.LastIndexOf("-CN-", StringComparison.OrdinalIgnoreCase)];
                // El cargo original no puede ser la propia factura del abono (su primera línea da el número con el que se registra).
                if (porDocumento.TryGetValue(original, out var c) && c.IdRegistro != k.IdRegistro && Math.Abs(c.Importe + l.Importe) <= Tolerancia)
                    r[c.IdRegistro] = (k, l);
            }
        return r;
    }

    /// <summary>
    /// El cargo original de un abono (<see cref="Originales"/>): se compensa contra las reservas de la factura del abono que esta no llegó a cubrir (su neto
    /// del PDF menos lo ya compensado y propuesto), por fecha. Segura si las cubre entero.
    /// </summary>
    private static PropuestaCruce PorAbono(ComisionPlataforma c, ComisionPlataforma abono, LineaComisionReserva linea, DatosCompensacionPlataforma datos,
        Dictionary<int, decimal> disponible)
    {
        var origen = $"Es el cargo original del abono {linea.Documento} ({linea.Codigo}, reserva anulada) de la factura {abono.Numero} del {abono.Fecha:dd/MM/yyyy}";
        var faltan = abono.Reservas!.GroupBy(l => l.Codigo, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Neto: g.Sum(l => l.Importe), Venta: datos.Ventas.FirstOrDefault(v => TieneCodigo(v.Reservas, g.Key))))
            .Where(x => x.Neto > 0m && x.Venta is not null)
            .Select(x => (x.Venta!, Falta: x.Neto - (x.Venta!.Prevista - disponible.GetValueOrDefault(x.Venta!.IdFactura))))
            .Where(x => x.Falta > 0m)
            .OrderBy(x => x.Item1.Referencia ?? DateTime.MaxValue).ThenBy(x => x.Item1.IdFactura).ToList();
        var lineas = new List<LineaCruce>();
        var resto = c.Importe;
        foreach (var (venta, falta) in faltan)
        {
            var parte = Math.Min(falta, resto);
            if (parte <= 0m) break;
            lineas.Add(new LineaCruce(venta.IdFactura, parte));
            resto -= parte;
        }
        if (lineas.Count == 0)
            return new(c.IdRegistro, ConfianzaCruce.SinCruce, origen + ", pero a sus reservas no les falta nada por compensar. Revísalo.", []);
        return resto <= Tolerancia
            ? new(c.IdRegistro, ConfianzaCruce.Segura, origen + ": cubre lo que esa factura no llegó a compensar de sus reservas.", lineas)
            : new(c.IdRegistro, ConfianzaCruce.Dudosa, origen + $": a sus reservas solo les faltan {Imp(c.Importe - resto)}; el resto ({Imp(resto)}) se queda en la 410.", lineas);
    }

    /// <summary>
    /// Reservas del PDF de la factura de comisión que no se pueden repartir porque no tienen factura de venta (2026-12-23): por código, su comisión neta
    /// (facturas menos notas de crédito; negativa en el abono de una reserva anulada). Las anuladas dentro de la misma factura (neto 0) no salen.
    /// </summary>
    public static IReadOnlyList<(string Codigo, decimal Neto)> SinFacturaDeVenta(ComisionPlataforma c, IReadOnlyList<VentaPlataforma> ventas)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(ventas);
        if (c.Reservas is not { Count: > 0 } reservas) return [];
        return reservas.GroupBy(l => l.Codigo, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Codigo: g.Key, Neto: g.Sum(l => l.Importe)))
            .Where(x => x.Neto != 0m && !ventas.Any(v => TieneCodigo(v.Reservas, x.Codigo)))
            .ToList();
    }

    private static bool TieneCodigo(string reservas, string codigo) =>
        reservas.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Any(r => r.Equals(codigo, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<LineaCruce> Repartir(IReadOnlyList<VentaPlataforma> ventas, decimal importe, Dictionary<int, decimal> disponible)
    {
        var lineas = new List<LineaCruce>();
        var resto = importe;
        for (var i = 0; i < ventas.Count; i++)
        {
            var parte = i == ventas.Count - 1 ? resto : Math.Min(disponible[ventas[i].IdFactura], resto);
            if (parte <= 0m) break;
            lineas.Add(new LineaCruce(ventas[i].IdFactura, parte));
            resto -= parte;
        }
        return lineas;
    }
}
