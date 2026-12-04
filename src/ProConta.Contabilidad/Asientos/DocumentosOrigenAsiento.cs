using ProConta.Datos.Persistencia;

namespace ProConta.Contabilidad.Asientos;

/// <summary>
/// Documentos enlazados a un asiento (contabilidad/asientos 2026-11-30): las facturas de venta y de compra de las que es el asiento
/// (o el de su anulación) y las líneas Norma 43 que contabiliza. Vale también para lo migrado del ERP, cuyas facturas y líneas
/// apuntan a su asiento de ContaSol.
/// </summary>
/// <param name="FacturasVenta">Facturas.IdFactura con IdAsientoContable o IdAsientoAnulado igual al asiento.</param>
/// <param name="FacturasCompra">FacturasCompra.IdRegistro con IdAsientoContable o IdAsientoAnulado igual al asiento.</param>
/// <param name="LineasN43">LineasExtractoBancario.IdLineaExtractoBancario contabilizadas con el asiento (ContabilizacionesLineaExtracto).</param>
/// <param name="Lote">Lote del asiento automático (motor, proceso y clave), para «Ir a la importación de nóminas» e «Ir al proceso»; null en un manual.</param>
public sealed record DocumentosAsiento(IReadOnlyList<int> FacturasVenta, IReadOnlyList<int> FacturasCompra, IReadOnlyList<int> LineasN43, IdentidadLote? Lote = null)
{
    public static DocumentosAsiento Ninguno { get; } = new([], [], []);

    public bool TieneFactura => FacturasVenta.Count > 0 || FacturasCompra.Count > 0;
    public bool TieneLineaN43 => LineasN43.Count > 0;
}

/// <summary>Documentos de origen de los asientos (contabilidad/asientos 2026-11-30); lo implementa <see cref="DocumentosOrigenAsiento"/>.</summary>
public interface IDocumentosOrigenAsiento
{
    /// <summary>Documentos de todos los asientos que tienen alguno o son automáticos (con su lote).</summary>
    Task<IReadOnlyDictionary<int, DocumentosAsiento>> TodosAsync(CancellationToken cancelacion = default);
    /// <summary>Documentos de un asiento, leídos en el momento (<see cref="DocumentosAsiento.Ninguno"/> si no tiene).</summary>
    Task<DocumentosAsiento> DeAsync(int idAsiento, CancellationToken cancelacion = default);
}

/// <summary>
/// Busca los documentos de origen de los asientos (contabilidad/asientos 2026-11-30): «Ver la factura» del Diario, del Mayor y de la
/// ventana «Ver asiento». Solo lee; si a la BD le falta alguna de las tablas (copias antiguas), ese tipo de documento no se busca.
/// </summary>
public sealed class DocumentosOrigenAsiento(IBaseDatos bd) : IDocumentosOrigenAsiento
{
    /// <summary>Documentos de todos los asientos que tienen alguno (para activar las opciones de menú sin consultar fila a fila).</summary>
    public Task<IReadOnlyDictionary<int, DocumentosAsiento>> TodosAsync(CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(s => LeerAsync(s, null), cancelacion);

    /// <summary>Documentos de un asiento, leídos en el momento (Ninguno si no tiene).</summary>
    public async Task<DocumentosAsiento> DeAsync(int idAsiento, CancellationToken cancelacion = default)
    {
        var mapa = await bd.EjecutarAsync(s => LeerAsync(s, idAsiento), cancelacion);
        return mapa.TryGetValue(idAsiento, out var d) ? d : DocumentosAsiento.Ninguno;
    }

    private static async Task<IReadOnlyDictionary<int, DocumentosAsiento>> LeerAsync(ISesionDatos s, int? idAsiento)
    {
        var esquema = s.LeerEsquema();
        var ventas = new List<(int Asiento, int Id)>();
        var compras = new List<(int Asiento, int Id)>();
        var lineas = new List<(int Asiento, int Id)>();
        var lotes = new List<(int Asiento, IdentidadLote Lote)>();
        var filtro = idAsiento is null ? "" : " AND {0} = ?";
        object?[] p = idAsiento is int id ? [id] : [];

        async Task Facturas(string tabla, string clave, List<(int, int)> destino)
        {
            if (!esquema.ExisteTabla(tabla)) return;
            foreach (var columna in new[] { "IdAsientoContable", "IdAsientoAnulado" })
            {
                if (!esquema.ExisteColumna(tabla, columna)) continue;
                destino.AddRange(await s.ConsultarAsync(
                    $"SELECT {clave}, {columna} FROM {tabla} WHERE {columna} IS NOT NULL" + string.Format(filtro, columna),
                    f => (f.Entero(columna), f.Entero(clave)), p));
            }
        }

        await Facturas("Facturas", "IdFactura", ventas);
        await Facturas("FacturasCompra", "IdRegistro", compras);
        if (esquema.ExisteTabla("ContabilizacionesLineaExtracto"))
            lineas.AddRange(await s.ConsultarAsync(
                "SELECT IdAsiento, IdLineaExtractoBancario FROM ContabilizacionesLineaExtracto WHERE IdAsiento IS NOT NULL" + string.Format(filtro, "IdAsiento"),
                f => (f.Entero("IdAsiento"), f.Entero("IdLineaExtractoBancario")), p));

        lotes.AddRange((await s.ConsultarAsync(
                "SELECT IdAsiento, MotorPropietario, CodigoProceso, ClaveEjecucion FROM Asientos WHERE EsAutomatico = True AND MotorPropietario IS NOT NULL" +
                string.Format(filtro, "IdAsiento"),
                f => (f.Entero("IdAsiento"), new IdentidadLote((f.Texto("MotorPropietario") ?? "").Trim(), (f.Texto("CodigoProceso") ?? "").Trim(), (f.Texto("ClaveEjecucion") ?? "").Trim())), p)));

        return Agrupar(ventas, compras, lineas, lotes);
    }

    /// <summary>Junta los enlaces leídos por asiento, sin repetidos y en orden de Id.</summary>
    internal static IReadOnlyDictionary<int, DocumentosAsiento> Agrupar(
        IEnumerable<(int Asiento, int Id)> ventas, IEnumerable<(int Asiento, int Id)> compras, IEnumerable<(int Asiento, int Id)> lineas,
        IEnumerable<(int Asiento, IdentidadLote Lote)>? lotes = null)
    {
        var porLote = (lotes ?? []).Where(e => e.Asiento > 0).GroupBy(e => e.Asiento).ToDictionary(g => g.Key, g => g.First().Lote);
        static ILookup<int, int> Por(IEnumerable<(int Asiento, int Id)> x) => x.Where(e => e.Asiento > 0 && e.Id > 0).ToLookup(e => e.Asiento, e => e.Id);
        var v = Por(ventas);
        var c = Por(compras);
        var l = Por(lineas);
        static IReadOnlyList<int> Lista(ILookup<int, int> x, int a) => [.. x[a].Distinct().Order()];
        return v.Select(g => g.Key).Concat(c.Select(g => g.Key)).Concat(l.Select(g => g.Key)).Concat(porLote.Keys).Distinct()
            .ToDictionary(a => a, a => new DocumentosAsiento(Lista(v, a), Lista(c, a), Lista(l, a), porLote.GetValueOrDefault(a)));
    }
}
