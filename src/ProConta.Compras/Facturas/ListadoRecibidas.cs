using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Factura recibida contabilizada para el informe de la gestoría (compras/factura-compra): fecha contable de su asiento y
/// trimestre, asiento, proveedor, número, operación e inversión del sujeto pasivo (los de la factura), importes, centro de coste
/// (<paramref name="Centro"/>, y su raíz en <paramref name="Area"/>) y la ruta de su PDF, con <paramref name="PdfExiste"/> si el
/// fichero está en disco. <paramref name="BaseLibro"/> es la base que la factura lleva al libro de soportado: 0 si no va al libro (ticket
/// sin nuestro NIF o con IVA de otro país, <see cref="TiposFacturaCompra.SinLibro"/>) y, en un despacho de aduanas, su base más la del DUA.
/// </summary>
public sealed record FacturaRecibidaListado(
    int IdRegistro, DateTime Fecha, int Trimestre, int? IdAsiento, string? Nif, string Proveedor, string Numero, OperacionCompra Operacion, bool Isp,
    decimal Base, decimal Iva, decimal Retencion, string? Centro, string? Area, string? RutaPdf, bool PdfExiste, decimal BaseLibro);

/// <summary>
/// Listado de facturas recibidas contabilizadas del ejercicio hasta una fecha (solo SELECT): las exportadas y no duplicadas, con
/// la fecha contable de su asiento (sin asiento enlazado, la de FECAPU). El PDF se localiza como en Compras › Facturas recibidas.
/// Una factura anulada después de cerrar su trimestre (como duplicada, deshaciendo la exportación o re-exportando con contra-asiento) sale
/// también con su asiento original, en su fecha, y en negativo con cada asiento de anulación, en la suya, con las bases del libro de soportado
/// y el número marcado: así Compras sigue al libro trimestre a trimestre (informes/informe-gestoria/recibidas-anuladas).
/// </summary>
public sealed class ListadoRecibidas(IBaseDatos bd)
{
    public Task<IReadOnlyList<FacturaRecibidaListado>> LeerAsync(ContextoSociedadEjercicio ctx, DateTime hasta, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync<IReadOnlyList<FacturaRecibidaListado>>(async s =>
        {
            var filas = await s.ConsultarAsync(
                "SELECT fc.IdRegistro, a.FechaContable, fc.FECAPU, fc.IdAsientoContable, fc.NIF, fc.NombreProveedorAeat, t.RazonSocial, t.Nombre, fc.Concepto, fc.NumeroFactura, " +
                "fc.TipoOperacion, fc.InversionSujetoPasivo, fc.ImporteBI, fc.ImporteIVA, fc.ImporteRetencion, fc.IdCentroCoste, fc.ArchivoOriginal, fc.Archivo, " +
                "fc.TipoFactura, fc.LlevaNuestroNif, fc.BaseImportacion, fc.Exportada, fc.Duplicada, fc.IdAsientoAnulado " +
                "FROM ((FacturasCompra AS fc LEFT JOIN Asientos AS a ON fc.IdAsientoContable = a.IdAsiento) LEFT JOIN Proveedores AS p ON fc.IdProveedor = p.IdProveedor) " +
                "LEFT JOIN Terceros AS t ON p.IdTercero = t.IdTercero " +
                "WHERE (fc.IdSociedadEjercicio = ? OR (fc.IdSociedadEjercicio IS NULL AND fc.Sociedad = ? AND fc.Ejercicio = ?)) AND ((fc.Exportada = True AND fc.Duplicada = False) OR fc.IdAsientoAnulado IS NOT NULL)",
                f => (Id: f.Entero("IdRegistro"), Fecha: f.FechaNula("FechaContable") ?? f.FechaNula("FECAPU"), Asiento: f.EnteroNulo("IdAsientoContable"), Nif: f.Texto("NIF")?.Trim(),
                    Proveedor: (f.Texto("NombreProveedorAeat") is { Length: > 0 } n ? n : f.Texto("RazonSocial") is { Length: > 0 } rs ? rs : f.Texto("Nombre") is { Length: > 0 } no ? no : f.Texto("Concepto") ?? "").Trim(),
                    Numero: (f.Texto("NumeroFactura") ?? "").Trim(), Operacion: f.EnteroNulo("TipoOperacion"), Isp: !f.EsNulo("InversionSujetoPasivo") && f.Logico("InversionSujetoPasivo"),
                    Base: f.DecimalNulo("ImporteBI") ?? 0m, Iva: f.DecimalNulo("ImporteIVA") ?? 0m, Retencion: f.DecimalNulo("ImporteRetencion") ?? 0m, Centro: f.EnteroNulo("IdCentroCoste"),
                    Tipo: f.EnteroNulo("TipoFactura"), NuestroNif: f.EsNulo("LlevaNuestroNif") || f.Logico("LlevaNuestroNif"), BaseDua: f.DecimalNulo("BaseImportacion") ?? 0m,
                    Rutas: new[] { f.Texto("ArchivoOriginal"), f.Texto("Archivo") }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct().ToList(),
                    Vigente: f.Logico("Exportada") && !f.Logico("Duplicada"), Duplicada: f.Logico("Duplicada"), Anulado: f.EnteroNulo("IdAsientoAnulado"), BaseFijada: (decimal?)null),
                ctx.IdSociedadEjercicio, ctx.IdSociedad, ctx.Ejercicio.ToString(CultureInfo.InvariantCulture));
            var lista = filas.Where(f => f.Vigente).ToList();
            // Anuladas después de cerrar su trimestre: el asiento original (con la base de su registro en el libro) y los de anulación
            // (registros «ANULACION» del libro en el lote de la factura), con el número marcado.
            var conAnulado = filas.Where(f => f.Anulado is not null).ToList();
            if (conAnulado.Count > 0)
            {
                var originales = await s.ConsultarAsync(
                    "SELECT a.IdAsiento, a.FechaContable, (SELECT SUM(i.BaseImponibleTotal) FROM IVASoportado AS i WHERE i.IdAsiento = a.IdAsiento) AS B, " +
                    "(SELECT SUM(i.CuotaSoportadaTotal) FROM IVASoportado AS i WHERE i.IdAsiento = a.IdAsiento) AS C " +
                    "FROM Asientos AS a WHERE a.IdAsiento IN (SELECT fc.IdAsientoAnulado FROM FacturasCompra AS fc WHERE fc.IdAsientoAnulado IS NOT NULL " +
                    "AND (fc.IdSociedadEjercicio = ? OR (fc.IdSociedadEjercicio IS NULL AND fc.Sociedad = ? AND fc.Ejercicio = ?)))",
                    f => (Id: f.Entero("IdAsiento"), Fecha: f.FechaNula("FechaContable"), Base: f.DecimalNulo("B"), Cuota: f.DecimalNulo("C")),
                    ctx.IdSociedadEjercicio, ctx.IdSociedad, ctx.Ejercicio.ToString(CultureInfo.InvariantCulture));
                var anulaciones = await s.ConsultarAsync(
                    "SELECT a.IdAsiento, a.ClaveEjecucion, a.FechaContable, i.BaseImponibleTotal, i.CuotaSoportadaTotal " +
                    "FROM Asientos AS a INNER JOIN IVASoportado AS i ON i.IdAsiento = a.IdAsiento " +
                    "WHERE a.IdSociedadEjercicio = ? AND a.MotorPropietario = ? AND a.CodigoProceso = ? AND i.Estado = ?",
                    f => (Id: f.Entero("IdAsiento"), Clave: (f.Texto("ClaveEjecucion") ?? "").Trim(), Fecha: f.FechaNula("FechaContable"),
                        Base: f.DecimalNulo("BaseImponibleTotal") ?? 0m, Cuota: f.DecimalNulo("CuotaSoportadaTotal") ?? 0m),
                    ctx.IdSociedadEjercicio, AsientoCompra.MotorPropietario, AsientoCompra.CodigoProceso, "ANULACION");
                var originalPorId = originales.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First());
                foreach (var f in conAnulado)
                {
                    if (!originalPorId.TryGetValue(f.Anulado!.Value, out var o)) continue;
                    var marca = f.Duplicada ? "anulada como duplicada" : "anulada";
                    var baseLibro = o.Base ?? BaseEnLibro(f.Tipo, f.NuestroNif, f.Base, f.BaseDua);
                    lista.Add(f with { Asiento = o.Id, Fecha = o.Fecha, Numero = $"{f.Numero} ({marca})", Base = o.Base ?? f.Base, Iva = o.Cuota ?? f.Iva, BaseFijada = baseLibro });
                    var prefijo = f.Id.ToString(CultureInfo.InvariantCulture) + ".";
                    foreach (var x in anulaciones.Where(x => x.Clave.StartsWith(prefijo, StringComparison.Ordinal)))
                        lista.Add(f with { Asiento = x.Id, Fecha = x.Fecha, Numero = $"{f.Numero} (anulación)", Base = x.Base, Iva = x.Cuota, Retencion = -f.Retencion, BaseFijada = x.Base });
                }
            }
            var centros = await s.ConsultarAsync("SELECT IdCentroCoste, IdCentroCosteRaiz, Nombre FROM CentrosCoste WHERE IdSociedad = ?",
                f => (Id: f.Entero("IdCentroCoste"), Raiz: f.EnteroNulo("IdCentroCosteRaiz"), Nombre: (f.Texto("Nombre") ?? "").Trim()), ctx.IdSociedad);
            var porId = centros.ToDictionary(c => c.Id);
            var (_, rutaDocumentos) = await RepositorioFacturasCompra.EmpresaAsync(s, ctx.IdSociedad);
            var raiz = string.IsNullOrWhiteSpace(rutaDocumentos) ? null : ServicioFacturasCompra.RaizEmpresa(bd.Ruta, rutaDocumentos);
            var carpeta = ServicioFacturasCompra.CarpetaEjercicio(raiz, await RepositorioFacturasCompra.CarpetaComprasEjercicioAsync(s, ctx.IdSociedadEjercicio), ctx.Ejercicio);
            return lista.Where(f => f.Fecha is not null && f.Fecha.Value.Date <= hasta.Date)
                .OrderBy(f => f.Fecha).ThenBy(f => f.Asiento)
                .Select(f =>
                {
                    var fecha = f.Fecha!.Value.Date;
                    string? nombre = null, area = null;
                    if (f.Centro is int c && porId.TryGetValue(c, out var centro))
                    {
                        nombre = centro.Nombre;
                        area = centro.Raiz is int r && porId.TryGetValue(r, out var cr) ? cr.Nombre : centro.Nombre;
                    }
                    var ruta = f.Rutas.Count == 0 ? null : ServicioFacturasCompra.LocalizarPdf(f.Rutas, raiz, carpeta);
                    var operacion = f.Operacion is int op && Enum.IsDefined((OperacionCompra)op) ? (OperacionCompra)op : OperacionCompra.Nacional;
                    var baseLibro = f.BaseFijada ?? BaseEnLibro(f.Tipo, f.NuestroNif, f.Base, f.BaseDua);
                    return new FacturaRecibidaListado(f.Id, fecha, fecha.Year == ctx.Ejercicio ? (fecha.Month - 1) / 3 + 1 : 0, f.Asiento, f.Nif, f.Proveedor, f.Numero,
                        operacion, f.Isp, f.Base, f.Iva, f.Retencion, nombre, area, ruta, ruta is not null && File.Exists(ruta), baseLibro);
                }).ToList();
        }, cancelacion);

    /// <summary>
    /// Base que la factura lleva al libro de soportado (compras/factura-compra/contabilizacion, AsientoCompra): ninguna si no va al libro
    /// (ticket sin nuestro NIF, IVA de otro país); en un despacho de aduanas, la suya más la del DUA; si no, la suya. Sin tipo (factura
    /// anterior al esquema 113), la suya.
    /// </summary>
    public static decimal BaseEnLibro(int? tipo, bool llevaNuestroNif, decimal @base, decimal baseDua)
    {
        if (tipo is not int t || !Enum.IsDefined((TipoFacturaCompra)t)) return @base;
        var tf = (TipoFacturaCompra)t;
        if (TiposFacturaCompra.SinLibro(tf, llevaNuestroNif)) return 0m;
        return tf == TipoFacturaCompra.DespachoAduanas ? @base + baseDua : @base;
    }
}
