using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;

namespace ProConta.Contabilidad.Mayor.Numeracion;

/// <summary>Los apuntes de una subcuenta 40, 41 o 43 que necesita la numeración automática de facturas.</summary>
/// <param name="Codigo">Subcuenta.</param>
/// <param name="Nombre">Su nombre en el ejercicio de trabajo.</param>
/// <param name="EsPlataforma">Subcuenta de una plataforma de venta (Airbnb, Booking…): solo se numera por el enlace con la línea N43.</param>
/// <param name="Movimientos">Sus apuntes, sin aperturas ni cierres.</param>
public sealed record SubcuentaNumeracion(string Codigo, string Nombre, bool EsPlataforma, IReadOnlyList<MovimientoNumeracion> Movimientos);

/// <summary>De dónde lee la numeración automática de facturas.</summary>
public interface IFuenteNumeracion
{
    /// <summary>
    /// Las subcuentas 40, 41 y 43 de la sociedad (o solo las indicadas, subcuentas o códigos cortos, dentro de esos grupos) con sus apuntes del ejercicio y de los dos
    /// anteriores (una factura de un año se paga a veces al siguiente).
    /// </summary>
    Task<IReadOnlyList<SubcuentaNumeracion>> LeerAsync(string idSociedad, int ejercicio, IReadOnlyCollection<string>? subcuentas, CancellationToken cancelacion = default);
}

/// <summary>
/// Lectura de la numeración automática de facturas sobre la BD (contabilidad/mayor 2026-12-10), con un número fijo de consultas:
/// los apuntes de las subcuentas, la línea N43 de cada asiento (ContabilizacionesLineaExtracto), las facturas enlazadas con cada línea
/// (Facturas.LineaN43 y FacturasCompra.LineaN43), la fecha de cada factura (Facturas, FacturasCompra y libros de IVA), las subcuentas
/// de las plataformas (clientes y acreedores de las reglas de venta activas) y los nombres.
/// </summary>
public sealed partial class FuenteNumeracionAccess(IBaseDatos bd) : IFuenteNumeracion
{
    /// <summary>Grupos de cuentas que se numeran (respuesta del propietario 2026-12-10, Q1: solo 40, 41 y 43).</summary>
    public static IReadOnlyList<string> Grupos { get; } = ["40", "41", "43"];

    public static bool EsDeLosGrupos(string? cuenta) => cuenta is { Length: >= 3 } c && Grupos.Any(g => c.StartsWith(g, StringComparison.Ordinal));

    public Task<IReadOnlyList<SubcuentaNumeracion>> LeerAsync(string idSociedad, int ejercicio, IReadOnlyCollection<string>? subcuentas, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            // Subcuentas o códigos cortos (los del Mayor): los que caen en los grupos o los contienen («4» abarca 40, 41 y 43).
            var pedidas = subcuentas?.Select(c => c.Trim()).Where(c => c.Length > 0 && Grupos.Any(g => c.StartsWith(g, StringComparison.Ordinal) || g.StartsWith(c, StringComparison.Ordinal)))
                .Distinct(StringComparer.Ordinal).ToList();
            if (pedidas is { Count: 0 }) return (IReadOnlyList<SubcuentaNumeracion>)[];

            var ejercicios = (await s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ?",
                    f => (Id: f.Entero("IdSociedadEjercicio"), Anio: (f.Texto("Ejercicio") ?? "").Trim()), idSociedad))
                .Where(x => int.TryParse(x.Anio, NumberStyles.None, CultureInfo.InvariantCulture, out var a) && a >= ejercicio - 2 && a <= ejercicio)
                .ToList();
            if (ejercicios.Count == 0) return (IReadOnlyList<SubcuentaNumeracion>)[];
            var en = string.Join(",", ejercicios.Select(e => e.Id.ToString(CultureInfo.InvariantCulture)));
            var idTrabajo = ejercicios.FirstOrDefault(e => e.Anio == ejercicio.ToString(CultureInfo.InvariantCulture)).Id;

            var parametros = new List<object?>();
            string condicion;
            if (pedidas is not null)
            {
                condicion = string.Join(" OR ", pedidas.Select(_ => "p.CuentaContable LIKE ?"));
                parametros.AddRange(pedidas.Select(c => c + "%"));
            }
            else
            {
                condicion = string.Join(" OR ", Grupos.Select(_ => "p.CuentaContable LIKE ?"));
                parametros.AddRange(Grupos.Select(g => g + "%"));
            }
            var apuntes = await s.ConsultarAsync(
                "SELECT p.IdApunte, p.IdAsiento, p.CuentaContable, p.ImporteDebe, p.ImporteHaber, p.NumeroDocumento, p.OrigenNumeroDocumento, p.Descripcion, a.FechaContable " +
                "FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento " +
                $"WHERE a.IdSociedadEjercicio IN ({en}) AND a.EstadoAsiento = 1 AND a.TipoAsiento <> 1 AND a.TipoAsiento <> 3 AND ({condicion})",
                f => (IdApunte: f.Entero("IdApunte"), IdAsiento: f.Entero("IdAsiento"), Cuenta: (f.Texto("CuentaContable") ?? "").Trim(),
                    Debe: f.DecimalNulo("ImporteDebe") ?? 0m, Haber: f.DecimalNulo("ImporteHaber") ?? 0m, Numero: f.Texto("NumeroDocumento"),
                    Origen: f.EnteroNulo("OrigenNumeroDocumento"), Concepto: f.Texto("Descripcion"), Fecha: f.Fecha("FechaContable").Date),
                parametros.ToArray());
            apuntes = apuntes.Where(a => EsDeLosGrupos(a.Cuenta)).ToList();
            if (apuntes.Count == 0) return (IReadOnlyList<SubcuentaNumeracion>)[];

            var asientosDe = $"(SELECT a.IdAsiento FROM Asientos AS a WHERE a.IdSociedadEjercicio IN ({en}))";
            // Línea N43 de cada asiento del banco.
            var lineas = new Dictionary<int, (int Linea, string? Concepto)>();
            foreach (var x in await s.ConsultarAsync(
                         "SELECT c.IdAsiento, l.IdLineaExtractoBancario, l.ConceptoCompleto FROM ContabilizacionesLineaExtracto AS c " +
                         $"INNER JOIN LineasExtractoBancario AS l ON l.IdLineaExtractoBancario = c.IdLineaExtractoBancario WHERE c.IdAsiento IN {asientosDe}",
                         f => (IdAsiento: f.Entero("IdAsiento"), Linea: f.Entero("IdLineaExtractoBancario"), Concepto: f.Texto("ConceptoCompleto"))))
                lineas.TryAdd(x.IdAsiento, (x.Linea, x.Concepto));

            // Facturas enlazadas a mano con su línea N43 (una línea con varias facturas no da número).
            var enlazadas = new Dictionary<int, string?>();
            foreach (var tabla in new[] { "Facturas", "FacturasCompra" })
                foreach (var (linea, numero) in await s.ConsultarAsync($"SELECT LineaN43, NumeroFactura FROM {tabla} WHERE LineaN43 IS NOT NULL",
                             f => (f.Entero("LineaN43"), f.Texto("NumeroFactura"))))
                    enlazadas[linea] = enlazadas.ContainsKey(linea) ? null : numero;

            // Fecha de la factura por asiento: la de la factura de venta o de compra y, si no, la de expedición del libro de IVA.
            var fechas = new Dictionary<int, DateTime>();
            foreach (var (id, fecha) in await s.ConsultarAsync($"SELECT IdAsientoContable, FechaFactura FROM Facturas WHERE IdAsientoContable IN {asientosDe}",
                         f => (f.Entero("IdAsientoContable"), f.FechaNula("FechaFactura"))))
                if (fecha is { } d) fechas.TryAdd(id, d.Date);
            foreach (var (id, fecha) in await s.ConsultarAsync($"SELECT IdAsientoContable, Fecha FROM FacturasCompra WHERE IdAsientoContable IN {asientosDe}",
                         f => (f.Entero("IdAsientoContable"), f.FechaNula("Fecha"))))
                if (fecha is { } d) fechas.TryAdd(id, d.Date);
            foreach (var tabla in new[] { "IVARepercutido", "IVASoportado" })
                foreach (var (id, fecha) in await s.ConsultarAsync(
                             $"SELECT r.IdAsiento, MIN(r.FechaExpedicion) AS F FROM {tabla} AS r WHERE r.IdSociedadEjercicio IN ({en}) AND r.IdAsiento IS NOT NULL GROUP BY r.IdAsiento",
                             f => (f.Entero("IdAsiento"), f.FechaNula("F"))))
                    if (fecha is { } d) fechas.TryAdd(id, d.Date);

            var plataformas = await SubcuentasPlataformaAsync(s, idSociedad, en);
            var nombres = new Dictionary<string, string>(StringComparer.Ordinal);
            if (idTrabajo > 0)
                foreach (var (codigo, nombre) in await s.ConsultarAsync("SELECT Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ? AND (Codigo LIKE '40%' OR Codigo LIKE '41%' OR Codigo LIKE '43%')",
                             f => ((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), idTrabajo))
                    nombres.TryAdd(codigo, nombre);

            return (IReadOnlyList<SubcuentaNumeracion>)apuntes.GroupBy(a => a.Cuenta).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g =>
            {
                var acreedora = !g.Key.StartsWith("43", StringComparison.Ordinal);
                var movimientos = g.Select(a =>
                {
                    var linea = lineas.TryGetValue(a.IdAsiento, out var l) ? l : ((int Linea, string? Concepto)?)null;
                    return new MovimientoNumeracion(a.IdApunte, a.Fecha, acreedora ? a.Haber - a.Debe : a.Debe - a.Haber, a.Numero,
                        a.Origen == ProConta.Contabilidad.Asientos.OrigenesNumeroDocumento.Manual, linea is not null || EsConceptoDeBanco(a.Concepto), linea?.Concepto,
                        linea is { } ln && enlazadas.TryGetValue(ln.Linea, out var n) ? n : null,
                        fechas.TryGetValue(a.IdAsiento, out var fd) ? fd : null, a.Concepto, linea?.Linea);
                }).ToList();
                return new SubcuentaNumeracion(g.Key, nombres.GetValueOrDefault(g.Key, ""), plataformas.Contains(g.Key), movimientos);
            }).ToList();
        }, cancelacion);

    /// <summary>
    /// Subcuentas de las plataformas de venta (facturacion/reservas): la 430 del cliente de cada regla de venta activa de la sociedad y las 400/410
    /// de su acreedor y del proveedor que es el mismo tercero que ese cliente (como la compensación de comisiones).
    /// </summary>
    private static async Task<HashSet<string>> SubcuentasPlataformaAsync(ISesionDatos s, string idSociedad, string ejercicios)
    {
        var reglas = await s.ConsultarAsync("SELECT IdCliente, IdAcreedor FROM ReglasVenta WHERE IdSociedad = ? AND Activa = True",
            f => (Cliente: f.EnteroNulo("IdCliente"), Acreedor: f.EnteroNulo("IdAcreedor")), idSociedad);
        var clientes = reglas.Where(r => r.Cliente is not null).Select(r => r.Cliente!.Value).Distinct().ToList();
        var acreedores = reglas.Where(r => r.Acreedor is not null).Select(r => r.Acreedor!.Value).ToHashSet();
        if (clientes.Count == 0 && acreedores.Count == 0) return [];
        var identidades = new HashSet<int>();
        if (clientes.Count > 0)
        {
            var lista = string.Join(",", clientes.Select(c => c.ToString(CultureInfo.InvariantCulture)));
            foreach (var id in await s.ConsultarAsync($"SELECT IdIdentidadContable FROM CuentasClientesSociedad WHERE IdSociedad = ? AND IdCliente IN ({lista}) AND IdIdentidadContable IS NOT NULL",
                         f => f.Entero("IdIdentidadContable"), idSociedad))
                identidades.Add(id);
            foreach (var p in await s.ConsultarAsync(
                         $"SELECT p.IdProveedor FROM Proveedores AS p INNER JOIN Clientes AS c ON c.IdTercero = p.IdTercero WHERE c.IdCliente IN ({lista})",
                         f => f.Entero("IdProveedor")))
                acreedores.Add(p);
        }
        if (acreedores.Count > 0)
            foreach (var id in await s.ConsultarAsync(
                         $"SELECT IdIdentidadContable FROM CuentasProveedoresSociedad WHERE IdSociedad = ? AND IdProveedor IN ({string.Join(",", acreedores.Select(a => a.ToString(CultureInfo.InvariantCulture)))}) AND IdIdentidadContable IS NOT NULL",
                         f => f.Entero("IdIdentidadContable"), idSociedad))
                identidades.Add(id);
        if (identidades.Count == 0) return [];
        return (await s.ConsultarAsync(
                $"SELECT DISTINCT Codigo FROM CuentasContables WHERE IdSociedadEjercicio IN ({ejercicios}) AND IdIdentidadContable IN ({string.Join(",", identidades.Select(i => i.ToString(CultureInfo.InvariantCulture)))})",
                f => (f.Texto("Codigo") ?? "").Trim()))
            .Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Cobros, pagos y devoluciones importados de ContaSol, que no tienen línea N43 enlazada.</summary>
    public static bool EsConceptoDeBanco(string? concepto) => concepto is not null && BancoRegex().IsMatch(concepto.TrimStart());

    [GeneratedRegex(@"^(Ingreso en|Pago desde|Recibo devuelto|Recibo de|Transferencia de)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BancoRegex();
}
