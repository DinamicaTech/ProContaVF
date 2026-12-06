using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Busqueda;
using ProConta.Norma43.Lineas;

namespace ProConta.Norma43.PayPal;

/// <summary>Factura de compra que encaja con un pago de PayPal: número, fecha, importe y proveedor.</summary>
public sealed record FacturaPayPal(int IdRegistro, string Numero, DateTime Fecha, decimal Importe, string? Proveedor, bool MismoNombre)
{
    public string Texto => $"{Numero} del {Fecha:dd/MM/yyyy}" + (Proveedor is null ? "" : $" · {Proveedor}");
}

/// <summary>Pago de PayPal cubierto con saldo que cuadra con un importe buscado.</summary>
public sealed record PagoConSaldoPayPal(string IdTransaccion, DateTime Fecha, string Comercio, decimal Importe, FacturaPayPal? Factura)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Aviso informativo para quien busca el pago en el banco (norma43/busqueda-por-importe, derivado de norma43/integracion-con-paypal).</summary>
    public string Aviso => $"Pagado con saldo de PayPal el {Fecha:dd/MM/yyyy} a {Comercio}, {Importe.ToString("N2", Es)} €: no hay cargo en el banco" +
        (Factura is null ? "." : $" (factura {Factura.Texto}).");
}

/// <summary>
/// Pagos de PayPal cubiertos con saldo (norma43/integracion-con-paypal 2026-12-05 10:58): no se contabilizan, pero hay que poder encontrarlos al
/// buscar el pago de una factura de empresa. Busca la factura de compra que encaja con cada pago (mismo importe, ±2 céntimos, fecha cercana y,
/// a igualdad, el proveedor con el nombre del comercio) y da el aviso para la búsqueda por importe de Líneas N43. Sin efecto contable.
/// </summary>
public sealed class PagosConSaldoPayPal(IBaseDatos bd)
{
    /// <summary>Días como mucho entre la factura y el pago, antes o después.</summary>
    public const int Dias = 45;

    /// <summary>Factura de compra que encaja con cada pago saliente de empresa o con saldo, por IdTransaccion (solo los que tienen una).</summary>
    public Task<IReadOnlyDictionary<string, FacturaPayPal>> FacturasAsync(string idSociedad, IReadOnlyList<MovimientoPayPal> movimientos) => bd.EjecutarAsync(async s =>
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        var clases = ClasificadorPayPal.Clasificar(movimientos);
        var pagos = movimientos.Where(m => ClasificadorPayPal.EsPagoSaliente(m) && clases.TryGetValue(m.IdTransaccion, out var c) && c.Clase is ClasePayPal.Saldo or ClasePayPal.Empresa
            && ServicioExtractoPayPal.ImporteEur(m) is not null).ToList();
        var r = new Dictionary<string, FacturaPayPal>();
        if (pagos.Count == 0) return (IReadOnlyDictionary<string, FacturaPayPal>)r;
        var facturas = await FacturasEntreAsync(s, idSociedad, pagos.Min(p => p.Fecha).Date.AddDays(-Dias), pagos.Max(p => p.Fecha).Date.AddDays(Dias));
        var usadas = new HashSet<int>();
        foreach (var p in pagos.OrderBy(p => p.Fecha))
            if (Elegir(p, facturas.Where(f => !usadas.Contains(f.IdRegistro))) is { } f)
            {
                r[p.IdTransaccion] = f;
                usadas.Add(f.IdRegistro);
            }
        return (IReadOnlyDictionary<string, FacturaPayPal>)r;
    });

    /// <summary>Pagos con saldo cuyo importe cuadra con el buscado (las mismas reglas que el filtro de importe de Líneas N43), con su factura si la hay.</summary>
    public async Task<IReadOnlyList<PagoConSaldoPayPal>> BuscarAsync(string idSociedad, decimal importe, bool conDecimales)
    {
        var movimientos = await bd.EjecutarAsync(s => ServicioPayPal.LeerAsync(s, idSociedad));
        var clases = ClasificadorPayPal.Clasificar(movimientos);
        var pagos = movimientos.Where(m => clases.TryGetValue(m.IdTransaccion, out var c) && c.Clase == ClasePayPal.Saldo && ClasificadorPayPal.EsPagoSaliente(m)
            && ServicioExtractoPayPal.ImporteEur(m) is decimal e && FiltroLineasN43.CumpleImporte(importe, conDecimales, Math.Abs(e))).ToList();
        if (pagos.Count == 0) return [];
        var facturas = await FacturasAsync(idSociedad, movimientos);
        return pagos.OrderByDescending(p => p.Fecha).Select(p => new PagoConSaldoPayPal(p.IdTransaccion, p.Fecha.Date, p.NombreContraparte ?? p.CorreoContraparte ?? "un comercio",
            Math.Abs(ServicioExtractoPayPal.ImporteEur(p)!.Value), facturas.GetValueOrDefault(p.IdTransaccion))).ToList();
    }

    /// <summary>
    /// La factura que encaja con el pago: importe igual (±<see cref="ReglasBusquedaImporteN43.Tolerancia"/>), a <see cref="Dias"/> días o menos;
    /// primero las del proveedor con el nombre del comercio, después la más cercana en fecha.
    /// </summary>
    internal static FacturaPayPal? Elegir(MovimientoPayPal pago, IEnumerable<FacturaPayPal> facturas)
    {
        var importe = Math.Abs(ServicioExtractoPayPal.ImporteEur(pago) ?? 0m);
        var nombre = Palabras(pago.NombreContraparte, Dominio(pago.CorreoContraparte));
        return facturas
            .Where(f => Math.Abs(Math.Abs(f.Importe) - importe) <= ReglasBusquedaImporteN43.Tolerancia && Math.Abs((f.Fecha.Date - pago.Fecha.Date).Days) <= Dias)
            .Select(f => f with { MismoNombre = nombre.Overlaps(Palabras(f.Proveedor)) })
            .OrderByDescending(f => f.MismoNombre).ThenBy(f => Math.Abs((f.Fecha.Date - pago.Fecha.Date).Days)).ThenBy(f => f.IdRegistro)
            .FirstOrDefault();
    }

    /// <summary>Palabras de 4 letras o más, normalizadas, de los nombres (para comparar comercio y proveedor).</summary>
    internal static HashSet<string> Palabras(params string?[] textos) =>
        textos.Where(t => !string.IsNullOrWhiteSpace(t))
            .SelectMany(t => t!.Split([' ', '.', ',', '-', '_', '@', '(', ')', '/', '&'], StringSplitOptions.RemoveEmptyEntries))
            .Select(ReglasPalabrasClave.Normalizar).Where(p => p.Length >= 4 && p is not ("LIMITED" or "GMBH" or "SARL" or "COM" or "IRELAND" or "EUROPE" or "SPAIN" or "IBERIA"))
            .ToHashSet(StringComparer.Ordinal);

    private static string? Dominio(string? correo) => correo is null || correo.IndexOf('@') is var i && i < 0 ? null : correo[(i + 1)..];

    private static async Task<IReadOnlyList<FacturaPayPal>> FacturasEntreAsync(ISesionDatos s, string idSociedad, DateTime desde, DateTime hasta) => await s.ConsultarAsync(
        "SELECT fc.IdRegistro, fc.NumeroFactura, fc.Fecha, fc.ImporteTotal, fc.NombreProveedorAeat, t.Nombre AS NombreTercero " +
        "FROM ((FacturasCompra AS fc INNER JOIN SociedadesEjercicios AS se ON fc.IdSociedadEjercicio = se.IdSociedadEjercicio) " +
        "LEFT JOIN Proveedores AS p ON fc.IdProveedor = p.IdProveedor) LEFT JOIN Terceros AS t ON p.IdTercero = t.IdTercero " +
        "WHERE se.IdSociedad = ? AND fc.Fecha >= ? AND fc.Fecha < ? AND (fc.Duplicada IS NULL OR fc.Duplicada = False) " +
        // Las facturas sin total (borradores sin terminar) no pueden encajar con un pago y no deben romper la descarga.
        "AND fc.ImporteTotal IS NOT NULL",
        f => new FacturaPayPal(f.Entero("IdRegistro"), ConsultaLineasN43.Limpio(f.Texto("NumeroFactura")) ?? "(sin número)", f.Fecha("Fecha").Date, f.Decimal("ImporteTotal"),
            ConsultaLineasN43.Limpio(f.Texto("NombreTercero")) ?? ConsultaLineasN43.Limpio(f.Texto("NombreProveedorAeat")), false),
        idSociedad, desde, hasta.AddDays(1));
}
