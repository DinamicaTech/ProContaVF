using ProConta.Datos.Persistencia;

namespace ProConta.Facturacion.Facturas;

/// <summary>
/// Fila ligera del listado de Facturas emitidas (facturacion/pantallas): lo que se ve en la tabla y en los filtros, sin
/// líneas. El cliente es el de la instantánea en las numeradas y el del tercero actual en los borradores.
/// </summary>
public sealed record FilaFactura(
    int IdFactura,
    string? NumeroFactura,
    DateTime? FechaFactura,
    int? IdCliente,
    string Cliente,
    string? Nif,
    string Descripcion,
    string? NotasInternas,
    decimal BaseImponible,
    decimal TipoRetencion,
    decimal ImporteTotal,
    EstadoFactura Estado,
    string TipoFactura,
    int IdSerie,
    string? PrefijoSerie,
    bool SerieRectificativa,
    bool SinVeriFactu,
    int? IdFacturaProgramada,
    int? IdFacturaRectificada,
    string? NumeroRectificada,
    string? NumeroRectificativa,
    int? IdAsientoContable,
    int Version,
    string? MotivoRectificacion = null,
    bool DeVentas = false,
    string? DescripcionAbreviada = null,
    string? FormaPago = null,
    byte? DiaPago = null)
{
    /// <summary>Origen de la factura para el listado: rectificativa, programada, de ventas por facturar o manual.</summary>
    public string Origen => EsRectificativa ? "Rectificativa" : EsProgramada ? "Programada" : DeVentas ? "Venta" : "Manual";

    public string Rotulo => NumeroFactura ?? FacturaVenta.RotuloBorrador(IdFactura);
    public bool EsBorrador => Estado == EstadoFactura.Borrador;
    public bool EsRectificativa => TipoFactura.StartsWith('R');
    public bool EsProgramada => IdFacturaProgramada is not null;
    public string TextoEstado => TextosEstado.Texto(Estado);

    /// <summary>
    /// Situación VeriFactu: no aplica en borradores; «Sin VeriFactu» en las validadas con el parámetro desactivado; «Pendiente» mientras la AEAT
    /// no la acepta; «Aceptada» cuando la AEAT la ha aceptado (facturacion/verifactu 2026-11-30).
    /// </summary>
    public string TextoVeriFactu => EsBorrador ? "No aplica" : SinVeriFactu ? "Sin VeriFactu" : Estado == EstadoFactura.PendienteValidar ? "Pendiente" : "Aceptada";

    /// <summary>Texto de búsqueda: número, cliente, NIF, descripción y descripción abreviada, notas, facturas relacionadas, motivo de la rectificación y forma de pago.</summary>
    public bool Contiene(string texto) =>
        string.IsNullOrWhiteSpace(texto) || new[] { Rotulo, Cliente, Nif, Descripcion, DescripcionAbreviada, NotasInternas, NumeroRectificada, NumeroRectificativa, MotivoRectificacion, FormaPago }
            .Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>Consultas ligeras del listado de facturas de un ejercicio.</summary>
public sealed class ConsultaFacturas(IBaseDatos bd)
{
    private const string Sql =
        "SELECT f.IdFactura, f.NumeroFactura, f.FechaFactura, f.IdCliente, f.Nombre, f.RazonSocial, f.CIF, t.Nombre AS NombreTercero, t.RazonSocial AS RazonTercero, t.NIF AS NifTercero, " +
        "f.Descripcion, f.DescripcionAbreviada, f.NotasInternas, f.BaseImponible, f.TipoRetencion, f.ImporteTotal, f.EstadoFactura, f.TipoFactura, f.IdSerie, s.Prefijo, s.EsRectificativa, f.SinVeriFactu, " +
        "f.IdFacturaProgramada, f.IdFacturaRectificada, o.NumeroFactura AS NumeroOriginal, r.NumeroFactura AS NumeroRectificativa, r.IdFactura AS IdRectificativa, f.IdAsientoContable, f.Version, f.MotivoRectificacion, " +
        "f.DiaDePago, (SELECT TOP 1 fp.Descripcion FROM FormasPago AS fp WHERE fp.Id = f.FormaDePago) AS TextoFormaPago, " +
        "(SELECT COUNT(*) FROM VentasPorFacturar AS v WHERE v.IdFactura = f.IdFactura) AS NumVentas " +
        "FROM ((((Facturas AS f LEFT JOIN SeriesFacturacion AS s ON f.IdSerie = s.IdSerie) " +
        "LEFT JOIN Clientes AS c ON f.IdCliente = c.IdCliente) LEFT JOIN Terceros AS t ON c.IdTercero = t.IdTercero) " +
        "LEFT JOIN Facturas AS o ON f.IdFacturaRectificada = o.IdFactura) " +
        "LEFT JOIN Facturas AS r ON r.IdFacturaRectificada = f.IdFactura ";

    /// <summary>
    /// Facturas de un ejercicio y borradores de la sociedad, de la más reciente a la más antigua (los borradores primero). Un borrador sin número
    /// no es de ningún ejercicio: se ve en todos (facturacion/factura-venta 2027-01-01 10:42).
    /// </summary>
    public async Task<IReadOnlyList<FilaFactura>> ListarAsync(int idSociedadEjercicio, int? idCliente = null)
    {
        var filas = await bd.EjecutarAsync(async s =>
        {
            var idSociedad = await s.EscalarAsync("SELECT IdSociedad FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?", idSociedadEjercicio) as string;
            var otros = await s.ConsultarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND IdSociedadEjercicio <> ?",
                f => f.Entero("IdSociedadEjercicio"), idSociedad, idSociedadEjercicio);
            // La lista de ejercicios va como números: con parámetros en varias condiciones, Access los puede repartir mal.
            var donde = $"WHERE (f.IdSociedadEjercicio = {Texto(idSociedadEjercicio)}" +
                        (otros.Count == 0 ? ")" : $" OR (f.EstadoFactura = {(int)EstadoFactura.Borrador} AND f.NumeroFactura IS NULL AND f.IdSociedadEjercicio IN ({string.Join(",", otros.Select(Texto))})))");
            return idCliente is int c ? await s.ConsultarAsync(Sql + donde + " AND f.IdCliente = ?", Mapear, c) : await s.ConsultarAsync(Sql + donde, Mapear);
        });
        return Ordenar(filas);

        static string Texto(int id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Ejercicios de la sociedad (IdSociedadEjercicio y año), del más antiguo al más reciente.</summary>
    public async Task<IReadOnlyList<(int IdSociedadEjercicio, int Ejercicio)>> EjerciciosAsync(string idSociedad)
    {
        var filas = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ?",
            r => (Id: r.Entero("IdSociedadEjercicio"), Anio: (r.Texto("Ejercicio") ?? "").Trim()), idSociedad));
        return filas.Where(f => int.TryParse(f.Anio, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _))
            .Select(f => (f.Id, int.Parse(f.Anio, System.Globalization.CultureInfo.InvariantCulture))).OrderBy(f => f.Item2).ToList();
    }

    /// <summary>Cliente (rol Cliente) del tercero; null si el tercero no es cliente.</summary>
    public async Task<int?> ClienteDeTerceroAsync(int idTercero) =>
        await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MIN(IdCliente) FROM Clientes WHERE IdTercero = ?", idTercero)) is { } v and not DBNull
            ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>
    /// Facturas y borradores de un cliente en todos los ejercicios de la sociedad (pestaña Ventas de la ficha del tercero,
    /// terceros/pantallas 2026-12-01), con el orden por defecto del listado.
    /// </summary>
    public async Task<IReadOnlyList<FilaFactura>> ListarDeClienteAsync(string idSociedad, int idCliente)
    {
        // Los ejercicios se leen antes y van como lista de números: con una subconsulta con parámetro en el WHERE, Access
        // asigna los parámetros en otro orden y la consulta no devolvía nada (terceros/pantallas 2026-12-01 21:33).
        var ejercicios = await EjerciciosAsync(idSociedad);
        if (ejercicios.Count == 0) return [];
        var lista = string.Join(",", ejercicios.Select(e => e.IdSociedadEjercicio.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var filas = await bd.EjecutarAsync(s => s.ConsultarAsync(Sql + $"WHERE f.IdCliente = ? AND f.IdSociedadEjercicio IN ({lista})", Mapear, idCliente));
        return Ordenar(filas);
    }

    /// <summary>
    /// Situación de cobro de las facturas de un cliente según la conciliación bancaria (norma43/remesas): el primer recibo en
    /// Facturas.LineaN43 y su devolución en Facturas.LineaN43Devolucion, y los siguientes intentos en ReintentosSEPA.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, SituacionCobro>> CobrosDeClienteAsync(int idCliente)
    {
        var (facturas, reintentos) = await bd.EjecutarAsync(async s =>
        {
            var f = await s.ConsultarAsync(
                "SELECT IdFactura, EstadoFactura, ImporteTotal, LineaN43, LineaN43Devolucion FROM Facturas WHERE IdCliente = ?",
                r => new CobroLeido(r.Entero("IdFactura"), (EstadoFactura)r.Entero("EstadoFactura"), r.Decimal("ImporteTotal"),
                    r.EnteroNulo("LineaN43") is int c and > 0, r.EnteroNulo("LineaN43Devolucion") is int d and > 0), idCliente);
            var re = await s.ConsultarAsync(
                "SELECT r.IdFactura, r.Intento, r.LineaN43Devolucion FROM ReintentosSEPA AS r INNER JOIN Facturas AS f ON r.IdFactura = f.IdFactura WHERE f.IdCliente = ?",
                r => (IdFactura: r.Entero("IdFactura"), Intento: r.Entero("Intento"), Devuelto: r.EnteroNulo("LineaN43Devolucion") is int d and > 0), idCliente);
            return (f, re);
        });
        var ultimos = reintentos.GroupBy(r => r.IdFactura).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Intento).First().Devuelto);
        return facturas.ToDictionary(f => f.IdFactura,
            f => CobroFactura.Situacion(f.Estado, f.Total, f.Cobrada, ultimos.TryGetValue(f.IdFactura, out var devuelto) ? devuelto : f.Devuelta));
    }

    private sealed record CobroLeido(int IdFactura, EstadoFactura Estado, decimal Total, bool Cobrada, bool Devuelta);

    public Task<FilaFactura?> FilaAsync(int idFactura) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(Sql + "WHERE f.IdFactura = ?", Mapear, idFactura));

    /// <summary>Orden por defecto: borradores (los más nuevos arriba) y después por fecha y número descendentes.</summary>
    public static IReadOnlyList<FilaFactura> Ordenar(IEnumerable<FilaFactura> filas) =>
        filas.OrderByDescending(f => f.EsBorrador).ThenByDescending(f => f.FechaFactura ?? DateTime.MaxValue)
            .ThenByDescending(f => f.NumeroFactura, StringComparer.Ordinal).ThenByDescending(f => f.IdFactura).ToList();

    private static FilaFactura Mapear(IFilaDatos r)
    {
        var numerada = !r.EsNulo("NumeroFactura");
        static string Visible(string? razon, string? nombre) => (string.IsNullOrWhiteSpace(razon) ? nombre : razon)?.Trim() ?? "";
        var cliente = numerada ? Visible(r.Texto("RazonSocial"), r.Texto("Nombre")) : "";
        if (cliente.Length == 0) cliente = Visible(r.Texto("RazonTercero"), r.Texto("NombreTercero"));
        return new FilaFactura(
            r.Entero("IdFactura"),
            r.Texto("NumeroFactura"),
            RepositorioFacturas.FechaReal(r, "FechaFactura"),
            r.EnteroNulo("IdCliente"),
            cliente,
            (numerada ? r.Texto("CIF") : null) ?? r.Texto("NifTercero"),
            r.Texto("Descripcion") ?? "",
            r.Texto("NotasInternas"),
            r.Decimal("BaseImponible"),
            r.EsNulo("TipoRetencion") ? 0m : Math.Round((decimal)r.Doble("TipoRetencion"), 2),
            r.Decimal("ImporteTotal"),
            (EstadoFactura)r.Entero("EstadoFactura"),
            r.Texto("TipoFactura")?.Trim() ?? "F1",
            r.Entero("IdSerie"),
            r.Texto("Prefijo")?.Trim(),
            !r.EsNulo("EsRectificativa") && r.Logico("EsRectificativa"),
            r.Logico("SinVeriFactu"),
            r.EnteroNulo("IdFacturaProgramada"),
            r.EnteroNulo("IdFacturaRectificada"),
            r.Texto("NumeroOriginal"),
            r.Texto("NumeroRectificativa") ?? (r.EsNulo("IdRectificativa") ? null : FacturaVenta.RotuloBorrador(r.Entero("IdRectificativa"))),
            r.EnteroNulo("IdAsientoContable"),
            r.EnteroNulo("Version") ?? 0,
            r.Texto("MotivoRectificacion"),
            (r.EnteroNulo("NumVentas") ?? 0) > 0,
            r.Texto("DescripcionAbreviada"),
            r.Texto("TextoFormaPago")?.Trim(),
            r.EnteroNulo("DiaDePago") is int dia ? (byte)dia : null);
    }
}

/// <summary>Situación de cobro de una factura de venta en la pestaña Ventas de la ficha del tercero.</summary>
public enum SituacionCobro
{
    /// <summary>No se cobra: borrador, rectificada, rectificativa o total cero o negativo.</summary>
    NoAplica,
    /// <summary>Sin ningún cobro conciliado.</summary>
    Pendiente,
    /// <summary>El último recibo se devolvió y no se ha vuelto a cobrar.</summary>
    Devuelta,
    /// <summary>Cobrada por un movimiento bancario conciliado cuyo recibo no se devolvió.</summary>
    Cobrada,
}

/// <summary>Regla de la situación de cobro (terceros/pantallas 2026-12-01), sin BD.</summary>
public static class CobroFactura
{
    /// <param name="cobrada">Tiene un primer cobro conciliado (Facturas.LineaN43).</param>
    /// <param name="ultimoDevuelto">El último intento de cobro (el primero o el último de ReintentosSEPA) está devuelto.</param>
    public static SituacionCobro Situacion(EstadoFactura estado, decimal total, bool cobrada, bool ultimoDevuelto) =>
        estado is EstadoFactura.Borrador or EstadoFactura.Rectificada or EstadoFactura.RectificacionPendiente || total <= 0m ? SituacionCobro.NoAplica
        : !cobrada ? SituacionCobro.Pendiente
        : ultimoDevuelto ? SituacionCobro.Devuelta
        : SituacionCobro.Cobrada;

    public static string Texto(SituacionCobro s) => s switch
    {
        SituacionCobro.Pendiente => "Pendiente",
        SituacionCobro.Devuelta => "Devuelta",
        SituacionCobro.Cobrada => "Cobrada",
        _ => "",
    };
}
