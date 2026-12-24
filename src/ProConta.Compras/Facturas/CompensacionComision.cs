using System.Text.RegularExpressions;
using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Plantillas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Plantilla de sistema «Compensación de comisión de plataforma» (facturacion/reservas/compensacion-comision): la misma que da de alta la
/// migración 20261116_1700_COMPENSACION_COMISION en PlantillasAsiento. Sigue dando nombre y clave a los asientos de compensación, pero desde la
/// pantalla «Compensar comisiones» (facturacion/reservas/compensacion-comision/pantalla 2026-12-21) el asiento lo arma <see cref="CompensacionComision"/>:
/// un apunte de la 410 y uno de la 430 por cada factura de venta, que la plantilla (dos líneas fijas) no sabe expresar.
/// </summary>
public static class PlantillaCompensacionComision
{
    public const string ClaveProceso = "comision-plataforma";

    /// <summary>Los campos del registro que recibe la plantilla, para comprobarla en el mantenimiento.</summary>
    public static IReadOnlyList<string> Campos { get; } = ["CuentaProveedor", "CuentaCliente", "Importe", "Concepto"];
    public const string Nombre = "Compensación de comisión de plataforma";

    public const string Descripcion =
        "Compensa la comisión de una plataforma (Airbnb, Booking…) que la plataforma descuenta de lo que paga: la cuenta de acreedor (410) de la " +
        "factura de comisión al Debe contra la cuenta de cliente (430) de la plataforma al Haber, con un apunte por cada factura de venta que compensa. " +
        "Así la 430 queda con lo que ingresa el banco. Es una plantilla de sistema: la usa Ventas › Compensar comisiones y no se usa a mano.";

    public static PlantillaAsiento Predeterminada { get; } = new(
        0, Nombre, Descripcion, TipoPlantilla.Sistema, OrigenPlantilla.Proceso, [],
        [
            new LineaPlantilla(1, 1, "CuentaProveedor", "D", "Importe", "Concepto"),
            new LineaPlantilla(1, 2, "CuentaCliente", "H", "Importe", "Concepto"),
        ],
        ClaveProceso: ClaveProceso, ReglaFecha: ReglaFecha.FechaOrigen, Orden: 102, Clase: ClasePlantilla.Proceso);
}

/// <summary>Factura de comisión de una plataforma exportada y sin compensar o compensada antes de la pantalla (aviso de Inicio).</summary>
public sealed record ComisionPendiente(int IdRegistro, string Plataforma, string? NumeroFactura, DateTime? Fecha, decimal Importe, bool Antigua = false);

/// <summary>Resultado de compensar varias comisiones a la vez («Compensar las propuestas»).</summary>
public sealed record ResultadoCompensaciones(int Hechas, decimal Importe, IReadOnlyList<string> Problemas)
{
    public string Texto => (Hechas == 0 ? "No he compensado ninguna comisión." :
        $"He compensado {Hechas} {(Hechas == 1 ? "factura de comisión" : "facturas de comisión")} por {Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €.")
        + (Problemas.Count == 0 ? "" : " No he podido compensar: " + string.Join(" ", Problemas));
}

/// <summary>
/// Compensación de la comisión de las plataformas (facturacion/reservas/compensacion-comision y su pantalla): la plataforma paga lo que paga el
/// huésped menos su comisión, que factura aparte (factura de compra). Desde la pantalla Ventas › «Compensar comisiones», cada factura de comisión se
/// reparte entre las facturas de venta que compensa (tabla RepartosComision) y se graba un asiento por factura de comisión en el lote
/// «compras/factura-compra/COMPENSACION/IdRegistro»: la 410 al Debe por lo repartido, con el número de la factura de compra como documento, y la 430
/// de la plataforma al Haber con un apunte por factura de venta, con su número como documento. Lo que no se reparte sigue en la 410. Si el asiento
/// vigente es de un trimestre cerrado no se toca: el lote siguiente («IdRegistro.n») lleva su contra-asiento y, si toca, el nuevo.
/// Exportar una factura de comisión ya no la compensa; re-exportarla con otro importe o deshacer su exportación quita su compensación
/// (<see cref="RevisarTrasExportacionAsync"/>). Las compensaciones de antes de la pantalla (asiento sin reparto) salen como «Sin factura de venta».
/// </summary>
public sealed partial class CompensacionComision(IBaseDatos bd, IMotorAsientos motor, IReloj? reloj = null)
{
    public const string CodigoProceso = "COMPENSACION";
    public const string PrefijoAnulacion = "Anulación: ";
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    public static IdentidadLote Lote(int idRegistro, int generacion) => new(AsientoCompra.MotorPropietario, CodigoProceso,
        generacion <= 0 ? idRegistro.ToString(CultureInfo.InvariantCulture) : $"{idRegistro.ToString(CultureInfo.InvariantCulture)}.{generacion.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>Datos de la factura de comisión que hacen falta para compensarla.</summary>
    private sealed record DatosFactura(int IdRegistro, ContextoSociedadEjercicio Contexto, int? IdProveedor, string? Cuenta, string? Numero, DateTime? Fecha, string Rotulo);

    /// <summary>Lo que la exportación llevó a la 410: cuenta, importe y asiento de la factura.</summary>
    private sealed record Base410(string Cuenta, decimal Importe, int IdAsiento, DateTime FechaAsiento);

    // ---------- plataforma ----------

    /// <summary>
    /// Cliente de la plataforma del proveedor: el de la regla de venta activa que lo tiene como acreedor o, sin acreedor en la regla, el rol de
    /// cliente del mismo tercero si es el cliente de alguna regla de venta activa de la sociedad; null si el proveedor no es una plataforma.
    /// </summary>
    internal static async Task<(int IdCliente, string Nombre)?> PlataformaAsync(ISesionDatos s, string idSociedad, int idProveedor)
    {
        // El acreedor indicado en la regla de venta (facturacion/reservas 2026-11-25 14:13) gana: su comisión va contra la 430 del cliente de la regla.
        var porRegla = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 r.IdCliente, t.Nombre FROM (ReglasVenta AS r INNER JOIN Proveedores AS p ON p.IdProveedor = r.IdAcreedor) " +
            "INNER JOIN Terceros AS t ON t.IdTercero = p.IdTercero " +
            "WHERE r.IdAcreedor = ? AND r.IdSociedad = ? AND r.Activa = True AND r.IdCliente IS NOT NULL ORDER BY r.IdReglaVenta",
            f => (Id: f.Entero("IdCliente"), Nombre: f.Texto("Nombre") ?? ""), idProveedor, idSociedad);
        if (porRegla.Id > 0) return (porRegla.Id, porRegla.Nombre);
        var fila = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 c.IdCliente, t.Nombre FROM ((Proveedores AS p INNER JOIN Clientes AS c ON c.IdTercero = p.IdTercero) " +
            "INNER JOIN Terceros AS t ON t.IdTercero = p.IdTercero) INNER JOIN ReglasVenta AS r ON r.IdCliente = c.IdCliente " +
            "WHERE p.IdProveedor = ? AND r.IdSociedad = ? AND r.Activa = True ORDER BY c.IdCliente",
            f => (Id: f.Entero("IdCliente"), Nombre: f.Texto("Nombre") ?? ""), idProveedor, idSociedad);
        return fila.Id > 0 ? (fila.Id, fila.Nombre) : null;
    }

    /// <summary>Proveedores que son plataformas en la sociedad (acreedor de una regla de venta activa, o su tercero es el cliente de una).</summary>
    internal static async Task<IReadOnlyDictionary<int, string>> PlataformasAsync(ISesionDatos s, string idSociedad) =>
        (await s.ConsultarAsync(
            "SELECT DISTINCT p.IdProveedor, t.Nombre FROM ((Proveedores AS p INNER JOIN Clientes AS c ON c.IdTercero = p.IdTercero) " +
            "INNER JOIN Terceros AS t ON t.IdTercero = p.IdTercero) INNER JOIN ReglasVenta AS r ON r.IdCliente = c.IdCliente " +
            "WHERE r.IdSociedad = ? AND r.Activa = True",
            f => (Id: f.Entero("IdProveedor"), Nombre: f.Texto("Nombre") ?? ""), idSociedad))
        .Concat(await s.ConsultarAsync(
            "SELECT DISTINCT p.IdProveedor, t.Nombre FROM (ReglasVenta AS r INNER JOIN Proveedores AS p ON p.IdProveedor = r.IdAcreedor) " +
            "INNER JOIN Terceros AS t ON t.IdTercero = p.IdTercero WHERE r.IdSociedad = ? AND r.Activa = True AND r.IdCliente IS NOT NULL",
            f => (Id: f.Entero("IdProveedor"), Nombre: f.Texto("Nombre") ?? ""), idSociedad))
        .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Nombre);

    /// <summary>La 430 del cliente en el ejercicio (código e identidad contable), o null si no la tiene.</summary>
    private static async Task<(string Codigo, int Identidad)?> Cuenta430Async(ISesionDatos s, ContextoSociedadEjercicio ctx, int idCliente)
    {
        var f = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 cc.Codigo, x.IdIdentidadContable FROM CuentasClientesSociedad AS x INNER JOIN CuentasContables AS cc ON cc.IdIdentidadContable = x.IdIdentidadContable " +
            "WHERE x.IdCliente = ? AND x.IdSociedad = ? AND x.Clase = 'CLIENTE' AND cc.IdSociedadEjercicio = ?",
            x => (Codigo: x.Texto("Codigo"), Identidad: x.Entero("IdIdentidadContable")), idCliente, ctx.IdSociedad, ctx.IdSociedadEjercicio);
        return string.IsNullOrWhiteSpace(f.Codigo) ? null : (f.Codigo.Trim(), f.Identidad);
    }

    /// <summary>Plataformas de la sociedad en el ejercicio, por nombre.</summary>
    public async Task<IReadOnlyList<PlataformaComision>> PlataformasAsync(ContextoSociedadEjercicio ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        return await bd.EjecutarAsync(async s =>
        {
            var r = new List<PlataformaComision>();
            foreach (var (id, nombre) in await PlataformasAsync(s, ctx.IdSociedad))
                if (await LeerPlataformaAsync(s, ctx, id, nombre) is { } p) r.Add(p);
            return (IReadOnlyList<PlataformaComision>)r.OrderBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
        });
    }

    private static async Task<PlataformaComision?> LeerPlataformaAsync(ISesionDatos s, ContextoSociedadEjercicio ctx, int idProveedor, string nombre)
    {
        if (await PlataformaAsync(s, ctx.IdSociedad, idProveedor) is not { } p) return null;
        var cuenta = await Cuenta430Async(s, ctx, p.IdCliente);
        // Cómo cobra la plataforma (norma43/conciliacion/plataformas 2026-11-25 15:21): el origen de venta de su regla, con los valores de su código si no los tiene.
        var origen = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 o.IdOrigenVenta, o.Codigo, o.CargoCobroPorcentaje, o.ReferenciaCobro FROM ReglasVenta AS r INNER JOIN OrigenesVenta AS o ON o.IdOrigenVenta = r.IdOrigenVenta " +
            "WHERE r.IdSociedad = ? AND r.Activa = True AND r.IdCliente = ? AND (r.IdAcreedor = ? OR r.IdAcreedor IS NULL) ORDER BY r.IdReglaVenta",
            f => (Id: f.EnteroNulo("IdOrigenVenta"), Codigo: (f.Texto("Codigo") ?? "").Trim().ToUpperInvariant(), Cargo: f.DecimalNulo("CargoCobroPorcentaje"), Referencia: f.Texto("ReferenciaCobro")),
            ctx.IdSociedad, p.IdCliente, idProveedor);
        var cargo = origen.Cargo ?? (origen.Codigo == "BOOKING" ? 1.3m : 0m);
        var trasSalida = origen.Referencia is { } refe ? refe.Trim().Equals("SALIDA", StringComparison.OrdinalIgnoreCase) : origen.Codigo == "BOOKING";
        return new PlataformaComision(idProveedor, string.IsNullOrWhiteSpace(nombre) ? p.Nombre : nombre, p.IdCliente, cuenta?.Codigo, cargo, trasSalida, origen.Id);
    }

    // ---------- lectura de la pantalla ----------

    /// <summary>
    /// Las facturas de comisión exportadas de la plataforma en el ejercicio, sus facturas de venta (las validadas cuyo cliente comparte la 430 del cliente de
    /// la regla) y el reparto grabado. El cruce propuesto lo calcula <see cref="ReglasPropuestaComision"/>.
    /// </summary>
    public async Task<DatosCompensacionPlataforma?> LeerAsync(ContextoSociedadEjercicio ctx, int idProveedor)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var plataforma = await bd.EjecutarAsync(async s =>
        {
            var nombres = await PlataformasAsync(s, ctx.IdSociedad);
            return nombres.TryGetValue(idProveedor, out var n) ? await LeerPlataformaAsync(s, ctx, idProveedor, n) : null;
        });
        if (plataforma is null) return null;
        var repartos = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT r.IdRegistro, r.IdFactura, r.Importe FROM RepartosComision AS r INNER JOIN FacturasCompra AS fc ON fc.IdRegistro = r.IdRegistro " +
            "WHERE fc.IdSociedadEjercicio = ? AND fc.IdProveedor = ? ORDER BY r.IdRepartoComision",
            f => new RepartoComision(f.Entero("IdRegistro"), f.Entero("IdFactura"), f.Decimal("Importe")), ctx.IdSociedadEjercicio, idProveedor));
        var comisiones = await ComisionesAsync(ctx, plataforma, repartos);
        var ventas = await VentasAsync(ctx, plataforma, repartos);
        return new DatosCompensacionPlataforma(plataforma, comisiones, ventas, repartos);
    }

    private async Task<IReadOnlyList<ComisionPlataforma>> ComisionesAsync(ContextoSociedadEjercicio ctx, PlataformaComision p, IReadOnlyList<RepartoComision> repartos)
    {
        var ids = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdRegistro FROM FacturasCompra WHERE IdSociedadEjercicio = ? AND IdProveedor = ? AND (Duplicada = False OR Duplicada IS NULL) ORDER BY Fecha, IdRegistro",
            f => f.Entero("IdRegistro"), ctx.IdSociedadEjercicio, p.IdProveedor));
        var r = new List<ComisionPlataforma>();
        foreach (var id in ids)
            if (await ComisionAsync(id, repartos, leerPdf: true) is { } c) r.Add(c);
        return r;
    }

    /// <summary>Estado de una factura de comisión exportada; null si no está exportada o su proveedor no es una plataforma.</summary>
    private async Task<ComisionPlataforma?> ComisionAsync(int idRegistro, IReadOnlyList<RepartoComision>? repartos = null, bool leerPdf = false)
    {
        var d = await bd.EjecutarAsync(s => LeerFacturaAsync(s, idRegistro));
        if (d is null) return null;
        var base410 = await Base410Async(d);
        if (!base410.EsCorrecto)
            return new ComisionPlataforma(idRegistro, d.Numero, d.Fecha, d.Cuenta, 0m, 0m, null, false, null, base410.Errores[0].Mensaje);
        if (base410.Valor is not { } b) return null;
        repartos ??= await bd.EjecutarAsync(s => RepartoAsync(s, idRegistro));
        var suyos = repartos.Where(x => x.IdRegistro == idRegistro).ToList();
        var (_, actuales) = await LoteVigenteAsync(d.Contexto, idRegistro);
        var vigente = actuales.LastOrDefault(a => !a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal));
        var antigua = vigente is not null && suyos.Count == 0;
        var c = new ComisionPlataforma(idRegistro, d.Numero, d.Fecha, b.Cuenta, b.Importe, vigente is null ? 0m : suyos.Sum(x => x.Importe),
            vigente?.IdAsiento, antigua, b.IdAsiento);
        if (!leerPdf) return c;
        // Todas, no solo las que faltan por compensar: el abono de una ya compensada enlaza con su cargo original registrado aparte.
        var (reservas, fichero) = await ReservasPdfAsync(d.Contexto, idRegistro);
        var documento = DocumentoAirbnb(d.Numero) ?? DocumentoAirbnb(fichero);
        return c with { Reservas = reservas, Documento = documento, PdfSinReservas = fichero is not null && reservas is null };
    }

    [GeneratedRegex(@"AIUC-?(\d+)-?ES-?(\d+)(?:-?CN-?(\d+))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumeroAirbnb();

    /// <summary>
    /// El número de factura de Airbnb (AIUC-…) que lleva el texto (número registrado o nombre del PDF), con sus guiones aunque se registrara sin ellos
    /// (AIUC52067818ES3152662); null si no lleva.
    /// </summary>
    internal static string? DocumentoAirbnb(string? texto) =>
        texto is not null && NumeroAirbnb().Match(texto) is { Success: true } m
            ? $"AIUC-{m.Groups[1].Value}-ES-{m.Groups[2].Value}" + (m.Groups[3].Success ? $"-CN-{m.Groups[3].Value}" : "")
            : null;

    /// <summary>
    /// Líneas por reserva del PDF de la factura de comisión (Airbnb, <see cref="LectorComisionAirbnb"/>), con el PDF localizado como en la lista de
    /// facturas de compra; null si no tiene PDF, no se encuentra, no se puede leer o no trae líneas de reserva (la propuesta usa entonces las fechas). Con
    /// el nombre del PDF, si existe.
    /// </summary>
    private async Task<(IReadOnlyList<LineaComisionReserva>? Lineas, string? Fichero)> ReservasPdfAsync(ContextoSociedadEjercicio ctx, int idRegistro)
    {
        var ruta = await bd.EjecutarAsync(async s =>
        {
            var rutas = await s.ConsultarAsync("SELECT ArchivoOriginal, Archivo FROM FacturasCompra WHERE IdRegistro = ?",
                f => new[] { f.Texto("ArchivoOriginal")?.Trim(), f.Texto("Archivo")?.Trim() }, idRegistro);
            var guardadas = rutas.SelectMany(x => x).Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (guardadas.Count == 0) return null;
            var (_, documentos) = await RepositorioFacturasCompra.EmpresaAsync(s, ctx.IdSociedad);
            var raiz = string.IsNullOrWhiteSpace(documentos) ? null : ServicioFacturasCompra.RaizEmpresa(bd.Ruta, documentos);
            var carpeta = ServicioFacturasCompra.CarpetaEjercicio(raiz, await RepositorioFacturasCompra.CarpetaComprasEjercicioAsync(s, ctx.IdSociedadEjercicio), ctx.Ejercicio);
            return ServicioFacturasCompra.LocalizarPdf(guardadas, raiz, carpeta);
        });
        if (string.IsNullOrEmpty(ruta) || !File.Exists(ruta) || !ruta.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return (null, null);
        try
        {
            var lineas = LectorComisionAirbnb.LeerPdf(ruta);
            return (lineas.Count == 0 ? null : lineas, Path.GetFileName(ruta));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or FormatException
                                     || e.GetType().Namespace?.StartsWith("UglyToad", StringComparison.Ordinal) == true)
        {
            // Un PDF dañado o protegido no impide proponer: la propuesta usa entonces las fechas y los importes.
            return (null, null);
        }
    }

    private static async Task<IReadOnlyList<RepartoComision>> RepartoAsync(ISesionDatos s, int idRegistro) =>
        await s.ConsultarAsync("SELECT IdRegistro, IdFactura, Importe FROM RepartosComision WHERE IdRegistro = ? ORDER BY IdRepartoComision",
            f => new RepartoComision(f.Entero("IdRegistro"), f.Entero("IdFactura"), f.Decimal("Importe")), idRegistro);

    /// <summary>Una factura de venta de la plataforma: número completo (prefijo de la serie y número, como en los apuntes de la 430) y la 430 de su cliente.</summary>
    private sealed record FacturaVentaFila(int Id, string Numero, DateTime Fecha, DateTime? Desde, DateTime? Hasta, string Nombre, decimal Total, int? Linea, string Cuenta430);

    /// <summary>
    /// Facturas de venta validadas de la plataforma en el ejercicio: las de los clientes que comparten la 430 del cliente de la regla y, además, las de
    /// cualquier cliente con una reserva del origen de venta de la plataforma (2026-12-24: reservas de Booking facturadas a su propio cliente, con otra 430).
    /// Con <paramref name="idFactura"/>, solo esa.
    /// </summary>
    private static async Task<IReadOnlyList<FacturaVentaFila>> FacturasVentaAsync(ISesionDatos s, ContextoSociedadEjercicio ctx, PlataformaComision p,
        (string Codigo, int Identidad) cuenta, int? idFactura = null)
    {
        const string Columnas = "f.IdFactura, s.Prefijo, f.NumeroFactura, f.FechaFactura, f.FechaOperacion, f.FechaInicioValidez, f.FechaFinValidez, f.Nombre, f.ImporteTotal, f.LineaN43";
        const string Validada = " AND f.IdSociedadEjercicio = ? AND f.NumeroFactura IS NOT NULL AND f.EstadoFactura IN (1, 2, 4)";
        var una = idFactura is null ? "" : " AND f.IdFactura = " + idFactura.Value.ToString(CultureInfo.InvariantCulture);
        FacturaVentaFila Fila(IFilaDatos f, string codigo) => new(f.Entero("IdFactura"), (f.Texto("Prefijo") ?? "").Trim() + (f.Texto("NumeroFactura") ?? "").Trim(),
            f.FechaNula("FechaFactura") ?? DateTime.MinValue, f.FechaNula("FechaInicioValidez"), f.FechaNula("FechaFinValidez") ?? f.FechaNula("FechaOperacion"),
            f.Texto("Nombre") ?? "", f.DecimalNulo("ImporteTotal") ?? 0m, f.EnteroNulo("LineaN43"), codigo);
        var r = (await s.ConsultarAsync(
            $"SELECT {Columnas} FROM (Facturas AS f INNER JOIN CuentasClientesSociedad AS x ON x.IdCliente = f.IdCliente) LEFT JOIN SeriesFacturacion AS s ON s.IdSerie = f.IdSerie " +
            "WHERE x.IdSociedad = ? AND x.Clase = 'CLIENTE' AND x.IdIdentidadContable = ?" + Validada + una,
            f => Fila(f, cuenta.Codigo), ctx.IdSociedad, cuenta.Identidad, ctx.IdSociedadEjercicio)).ToList();
        if (p.IdOrigen is int origen)
        {
            // Las facturas de las reservas del origen, primero (Access no resuelve bien un IN con subconsulta y parámetros junto a estas uniones).
            var deOrigen = (await s.ConsultarAsync(
                "SELECT DISTINCT IdFactura FROM VentasPorFacturar WHERE IdOrigenVenta = ? AND IdFactura IS NOT NULL" + (idFactura is null ? "" : " AND IdFactura = " + idFactura.Value.ToString(CultureInfo.InvariantCulture)),
                f => f.Entero("IdFactura"), origen)).ToList();
            foreach (var bloque in deOrigen.Chunk(200))
                r.AddRange(await s.ConsultarAsync(
                    $"SELECT {Columnas}, cc.Codigo FROM ((Facturas AS f INNER JOIN CuentasClientesSociedad AS x ON x.IdCliente = f.IdCliente) " +
                    "INNER JOIN CuentasContables AS cc ON cc.IdIdentidadContable = x.IdIdentidadContable) LEFT JOIN SeriesFacturacion AS s ON s.IdSerie = f.IdSerie " +
                    "WHERE x.IdSociedad = ? AND x.Clase = 'CLIENTE' AND cc.IdSociedadEjercicio = ? AND x.IdIdentidadContable <> ?" + Validada +
                    $" AND f.IdFactura IN ({string.Join(",", bloque.Select(i => i.ToString(CultureInfo.InvariantCulture)))})",
                    f => Fila(f, (f.Texto("Codigo") ?? "").Trim()), ctx.IdSociedad, ctx.IdSociedadEjercicio, cuenta.Identidad, ctx.IdSociedadEjercicio));
        }
        return r.Where(f => f.Cuenta430.Length > 0).GroupBy(f => f.Id).Select(g => g.First()).OrderBy(f => f.Fecha).ThenBy(f => f.Id).ToList();
    }

    private async Task<IReadOnlyList<VentaPlataforma>> VentasAsync(ContextoSociedadEjercicio ctx, PlataformaComision p, IReadOnlyList<RepartoComision> repartos) =>
        await bd.EjecutarAsync(async s =>
        {
            if (await Cuenta430Async(s, ctx, p.IdCliente) is not { } cuenta) return (IReadOnlyList<VentaPlataforma>)[];
            var facturas = await FacturasVentaAsync(s, ctx, p, cuenta);
            if (facturas.Count == 0) return [];
            var r = new List<VentaPlataforma>();
            var todas = new List<(int Factura, int? Activo, DateTime? Entrada, DateTime? Salida, decimal Comision, string? Referencia)>();
            foreach (var bloque in facturas.Chunk(200))
            {
                var lista = string.Join(",", bloque.Select(f => f.Id.ToString(CultureInfo.InvariantCulture)));
                todas.AddRange(await s.ConsultarAsync(
                    $"SELECT IdFactura, IdActivo, FechaReferencia, FechaFin, Comision, Referencia FROM VentasPorFacturar WHERE IdFactura IN ({lista}) AND (Anulada = False OR Anulada IS NULL)",
                    f => (Factura: f.Entero("IdFactura"), Activo: f.EnteroNulo("IdActivo"), Entrada: f.FechaNula("FechaReferencia"), Salida: f.FechaNula("FechaFin"),
                        Comision: f.DecimalNulo("Comision") ?? 0m, Referencia: f.Texto("Referencia"))));
            }
            var ventas = todas.ToLookup(v => v.Factura);
            // La plataforma factura con la comisión su cargo por cobrar (Booking 1,3 % del total), que también descuenta del cobro.
            var previstas = facturas.ToDictionary(f => f.Id, f => ventas[f.Id].Any()
                ? ventas[f.Id].Sum(v => v.Comision) + Math.Round(f.Total * p.CargoCobro / 100m, 2, MidpointRounding.AwayFromZero) : 0m);
            var cobros = await CobradoAsync(s, facturas.Select(f => (f.Id, f.Total - previstas[f.Id], f.Linea)).ToList(), p.CargoCobro);
            foreach (var bloque in facturas.Chunk(200))
            {
                foreach (var f in bloque)
                {
                    var suyas = ventas[f.Id].ToList();
                    var prevista = previstas[f.Id];
                    var entrada = suyas.Select(v => v.Entrada).Where(x => x is not null).Min();
                    var salida = suyas.Select(v => v.Salida).Where(x => x is not null).Max();
                    var activos = suyas.Select(v => v.Activo).Distinct().ToList();
                    var refs = string.Join(", ", suyas.Select(v => (v.Referencia ?? "").Trim()).Where(x => x.Length > 0).Distinct());
                    var (cobrado, lineas) = cobros.TryGetValue(f.Id, out var c) ? c : (0m, []);
                    r.Add(new VentaPlataforma(f.Id, f.Numero, f.Fecha, f.Nombre, refs, activos.Count == 1 ? activos[0] : null, entrada, salida,
                        p.CobroTrasSalida ? salida ?? entrada : suyas.Select(v => v.Entrada).Where(x => x is not null).Max() ?? salida,
                        f.Total, cobrado, prevista, repartos.Where(x => x.IdFactura == f.Id).Sum(x => x.Importe), lineas, f.Desde, f.Hasta, f.Cuenta430));
                }
            }
            return r;
        });

    /// <summary>
    /// Lo cobrado de cada factura (norma43/conciliacion/plataformas): sus trozos (CobrosParcialesN43) más, si un movimiento la completa (Facturas.LineaN43),
    /// lo que queda del movimiento tras sus trozos, repartido entre las facturas que completa en proporción a lo que les faltaba por cobrar. Lo que falta se
    /// mide sobre el cobro esperado (total menos la comisión prevista), como al conciliar, no sobre el total: con el total, un cobro que completa dos reservas
    /// le daba a la de comisión más alta más de lo que pagó la plataforma (2026-12-23).
    /// </summary>
    private static async Task<Dictionary<int, (decimal Cobrado, IReadOnlyList<int> Lineas)>> CobradoAsync(ISesionDatos s,
        IReadOnlyList<(int Id, decimal Esperado, int? Linea)> facturas, decimal cargoCobro)
    {
        var r = new Dictionary<int, (decimal, IReadOnlyList<int>)>();
        var trozos = new List<(int Factura, int Linea, decimal Importe)>();
        foreach (var bloque in facturas.Chunk(200))
            trozos.AddRange(await s.ConsultarAsync(
                $"SELECT IdFactura, LineaN43, Importe FROM CobrosParcialesN43 WHERE IdFactura IN ({string.Join(",", bloque.Select(f => f.Id.ToString(CultureInfo.InvariantCulture)))})",
                f => (f.Entero("IdFactura"), f.Entero("LineaN43"), f.Decimal("Importe"))));
        var lineasCompletas = facturas.Where(f => f.Linea is > 0).Select(f => f.Linea!.Value).Distinct().ToList();
        var importes = new Dictionary<int, decimal>();
        var trozosDeLinea = new Dictionary<int, decimal>();
        foreach (var l in lineasCompletas)
        {
            importes[l] = Math.Abs(Convert.ToDecimal(await s.EscalarAsync("SELECT Importe FROM LineasExtractoBancario WHERE IdLineaExtractoBancario = ?", l) ?? 0m, CultureInfo.InvariantCulture));
            trozosDeLinea[l] = Convert.ToDecimal(await s.EscalarAsync("SELECT SUM(Importe) FROM CobrosParcialesN43 WHERE LineaN43 = ?", l) is { } v and not DBNull ? v : 0m, CultureInfo.InvariantCulture);
        }
        foreach (var f in facturas)
            r[f.Id] = (trozos.Where(t => t.Factura == f.Id).Sum(t => t.Importe), trozos.Where(t => t.Factura == f.Id).Select(t => t.Linea).ToList());
        foreach (var l in lineasCompletas)
        {
            // Todas las facturas que completa el movimiento, también las que no salen en la lista (de otra plataforma o de otro ejercicio), para que
            // la parte de esas no se le apunte a las de la lista (2026-12-24).
            var otras = (await s.ConsultarAsync(
                    "SELECT f.IdFactura, f.ImporteTotal, (SELECT SUM(v.Comision) FROM VentasPorFacturar AS v WHERE v.IdFactura = f.IdFactura AND (v.Anulada = False OR v.Anulada IS NULL)) AS Comision, " +
                    "(SELECT SUM(c.Importe) FROM CobrosParcialesN43 AS c WHERE c.IdFactura = f.IdFactura) AS Trozos FROM Facturas AS f WHERE f.LineaN43 = ?",
                    f => (Id: f.Entero("IdFactura"), Total: f.DecimalNulo("ImporteTotal") ?? 0m, Comision: f.DecimalNulo("Comision") ?? 0m, Trozos: f.DecimalNulo("Trozos") ?? 0m), l))
                .Where(o => !r.ContainsKey(o.Id)).ToList();
            var completas = facturas.Where(f => f.Linea == l).ToList();
            var faltas = completas.Select(f => f.Esperado - r[f.Id].Item1)
                .Concat(otras.Select(o => o.Total - o.Comision - Math.Round(o.Total * cargoCobro / 100m, 2, MidpointRounding.AwayFromZero) - o.Trozos)).ToList();
            var partes = RepartirResto(importes[l] - trozosDeLinea[l], faltas);
            for (var i = 0; i < completas.Count; i++)
            {
                var (cobrado, lineas) = r[completas[i].Id];
                r[completas[i].Id] = (cobrado + partes[i], lineas.Append(l).Distinct().ToList());
            }
        }
        return r;
    }

    /// <summary>
    /// Lo que queda de un movimiento entre las facturas que completa, en proporción a lo que le falta a cada una de su cobro esperado; la última se lleva
    /// el redondeo, así que las partes suman <paramref name="resto"/>.
    /// </summary>
    internal static IReadOnlyList<decimal> RepartirResto(decimal resto, IReadOnlyList<decimal> faltas)
    {
        var f = faltas.Select(x => Math.Max(0m, x)).ToList();
        var total = f.Sum();
        // Sin nada que les falte (ya cobradas por otro lado), todo a la primera, como antes.
        if (total == 0m) return f.Select((_, i) => i == 0 ? resto : 0m).ToList();
        var r = new List<decimal>();
        var queda = resto;
        for (var i = 0; i < f.Count; i++)
        {
            var parte = i == f.Count - 1 ? queda : Math.Round(resto * f[i] / total, 2, MidpointRounding.AwayFromZero);
            queda -= parte;
            r.Add(parte);
        }
        return r;
    }

    // ---------- compensar, deshacer y poner al día ----------

    /// <summary>
    /// Compensa una factura de comisión con el reparto dado (facturas de venta de la plataforma e importes, del mismo signo que la comisión y sin pasar
    /// de ella): graba su asiento y su reparto en una sola transacción. Si tenía una compensación antigua (sin reparto) la sustituye en el mismo paso
    /// (contra-asiento más asiento nuevo si era de un trimestre cerrado). Si ya está compensada con la pantalla, hay que deshacerla antes.
    /// </summary>
    public async Task<Resultado<string>> CompensarAsync(int idRegistro, IReadOnlyList<LineaCruce> reparto, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(reparto);
        var d = await bd.EjecutarAsync(s => LeerFacturaAsync(s, idRegistro));
        if (d is null) return Fallo("Compensacion.NoExiste", $"No encuentro la factura de compra {idRegistro}.", null, "Se ha borrado mientras tenías la pantalla abierta.",
            "Pulsa «Refrescar».");
        var base410 = await Base410Async(d);
        if (!base410.EsCorrecto) return Resultado<string>.Fallo(base410.Errores);
        if (base410.Valor is not { } b)
            return Fallo("Compensacion.NoExportada", $"La {Minuscula(d.Rotulo)} no está exportada o su proveedor no es una plataforma.", d.Rotulo,
                "Solo se compensan las facturas de comisión contabilizadas de un acreedor de una regla de venta.", "Expórtala en Compras › Facturas de compra y vuelve a esta pantalla.");
        var lineas = reparto.Where(l => l.Importe != 0m).GroupBy(l => l.IdFactura).Select(g => new LineaCruce(g.Key, g.Sum(x => x.Importe))).ToList();
        if (lineas.Count == 0)
            return Fallo("Compensacion.SinReparto", $"La {Minuscula(d.Rotulo)} no tiene ninguna factura de venta en su cruce.", d.Rotulo,
                "El asiento lleva un apunte de la 430 por cada factura de venta que compensa.", "Añade al cruce sus facturas de venta (menú contextual de la lista de la derecha).");
        if (lineas.Any(l => Math.Sign(l.Importe) != Math.Sign(b.Importe)))
            return Fallo("Compensacion.Signo", $"El cruce de la {Minuscula(d.Rotulo)} tiene importes de signo contrario al de la factura ({Imp(b.Importe)}).", d.Rotulo,
                "Una comisión se compensa con importes positivos y un abono, con negativos.", "Corrige los importes del cruce.");
        var repartido = lineas.Sum(l => l.Importe);
        if (Math.Abs(repartido) > Math.Abs(b.Importe))
            return Fallo("Compensacion.Excede", $"El cruce de la {Minuscula(d.Rotulo)} reparte {Imp(repartido)} y la factura llevó {Imp(b.Importe)} a la {b.Cuenta}.", d.Rotulo,
                $"No se puede compensar más de lo que la factura dejó en la 410: sobran {Imp(Math.Abs(repartido) - Math.Abs(b.Importe))}.", "Baja los importes del cruce.");

        var ctx = d.Contexto;
        var plataforma = await bd.EjecutarAsync(s => PlataformaAsync(s, ctx.IdSociedad, d.IdProveedor ?? 0));
        if (plataforma is not { } p) return Fallo("Compensacion.NoPlataforma", $"El proveedor de la {Minuscula(d.Rotulo)} ya no es una plataforma.", d.Rotulo,
            "No es el acreedor de ninguna regla de venta activa.", "Revisa la regla de venta en Ventas › Ventas por facturar.");
        var cuenta = await bd.EjecutarAsync(s => Cuenta430Async(s, ctx, p.IdCliente));
        var plataformaLeida = await bd.EjecutarAsync(s => LeerPlataformaAsync(s, ctx, d.IdProveedor ?? 0, p.Nombre));
        if (cuenta is not { } c430 || plataformaLeida is null)
            return Fallo("Compensacion.SinCuentaCliente", $"No he podido compensar la comisión de {p.Nombre}: su cliente no tiene cuenta 430 en {ctx.Ejercicio}.", d.Rotulo,
                "La compensación lleva la 410 de la factura contra la 430 del cliente de la regla de venta.",
                $"Abre la ficha del tercero {p.Nombre} en Terceros, dale su cuenta de cliente y vuelve a compensar.");
        var numeros = await bd.EjecutarAsync(async s =>
        {
            var n = new Dictionary<int, (string Numero, string Cuenta)>();
            foreach (var l in lineas)
                if ((await FacturasVentaAsync(s, ctx, plataformaLeida, c430, l.IdFactura)).FirstOrDefault() is { } f) n[l.IdFactura] = (f.Numero, f.Cuenta430);
            return n;
        });
        if (lineas.FirstOrDefault(l => !numeros.ContainsKey(l.IdFactura)) is { } ajena)
            return Fallo("Compensacion.VentaAjena", $"La factura de venta {ajena.IdFactura} no es de {p.Nombre} en {ctx.Ejercicio}.", d.Rotulo,
                $"Solo se compensan facturas de venta validadas del ejercicio cuyo cliente lleva la {c430.Codigo} o con una reserva de {p.Nombre}.", "Pulsa «Refrescar» y vuelve a preparar el cruce.");

        var (_, actuales) = await LoteVigenteAsync(ctx, idRegistro);
        var vigente = actuales.LastOrDefault(a => !a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal));
        if (vigente is not null && (await bd.EjecutarAsync(s => RepartoAsync(s, idRegistro))).Count > 0)
            return Fallo("Compensacion.YaCompensada", $"La {Minuscula(d.Rotulo)} ya está compensada (asiento {vigente.IdAsiento}).", d.Rotulo,
                "Cada factura de comisión tiene un solo asiento de compensación.", "Deshaz antes su compensación y vuelve a prepararla.");

        var fecha = await FechaAsync(ctx, b.FechaAsiento);
        var concepto = Recortar($"Compensación comisión {p.Nombre}" + (d.Numero is null ? "" : $" fra. {d.Numero}"));
        var asiento = new Asiento(ctx, fecha, concepto) { IdPlantilla = await IdPlantillaAsync(ctx) };
        var debe = repartido > 0m ? Apunte.AlDebe(b.Cuenta, repartido, concepto) : Apunte.AlHaber(b.Cuenta, -repartido, concepto);
        debe.NumeroDocumento = d.Numero;
        asiento.Apuntes.Add(debe);
        foreach (var l in lineas)
        {
            var (numero, cuenta430) = numeros[l.IdFactura];
            var texto = Recortar($"{concepto} · fra. venta {numero}");
            // Cada apunte, a la 430 de su factura de venta: la de los huéspedes de la plataforma o la del cliente propio de la reserva.
            var x = l.Importe > 0m ? Apunte.AlHaber(cuenta430, l.Importe, texto) : Apunte.AlDebe(cuenta430, -l.Importe, texto);
            x.NumeroDocumento = numero;
            asiento.Apuntes.Add(x);
        }
        var r = await AplicarAsync(d, asiento, actor, async s =>
        {
            await s.EjecutarAsync("DELETE FROM RepartosComision WHERE IdRegistro = ?", idRegistro);
            foreach (var l in lineas)
                await s.EjecutarAsync("INSERT INTO RepartosComision (IdRegistro, IdFactura, Importe, Importe410) VALUES (?, ?, ?, ?)", idRegistro, l.IdFactura, l.Importe, b.Importe);
        });
        if (!r.EsCorrecto) return Resultado<string>.Fallo(r.Errores);
        return Resultado<string>.Correcto($"He compensado la {Minuscula(d.Rotulo)} con el asiento {r.Valor} ({Imp(repartido)} contra {lineas.Count} " +
            $"{(lineas.Count == 1 ? "factura de venta" : "facturas de venta")})" + (vigente is not null ? $"; sustituye a su compensación antigua (asiento {vigente.IdAsiento}), que no llevaba las facturas de venta." : "."));
    }

    /// <summary>«Deshacer la compensación»: borra su asiento y su reparto (contra-asiento si el asiento es de un trimestre cerrado).</summary>
    public async Task<Resultado<string>> DeshacerAsync(int idRegistro, Actor actor)
    {
        var d = await bd.EjecutarAsync(s => LeerFacturaAsync(s, idRegistro));
        if (d is null) return Resultado<string>.Correcto("");
        var r = await QuitarAsync(d, actor, $"Deshacer la compensación de la {Minuscula(d.Rotulo)}");
        if (!r.EsCorrecto) return r;
        return Resultado<string>.Correcto(r.Valor.Length == 0 ? $"La {Minuscula(d.Rotulo)} no estaba compensada." : r.Valor);
    }

    /// <summary>
    /// Tras exportar, re-exportar o deshacer la exportación de una factura de compra (compras/factura-compra/contabilizacion): la exportación ya no
    /// compensa; si la factura tenía compensación y ya no está exportada, o su 410 cambia de cuenta o de importe, se quitan su asiento y su reparto
    /// (contra-asiento si es de un trimestre cerrado) y vuelve a quedar pendiente en la pantalla. Devuelve un texto para el operador (vacío si no cambia nada).
    /// </summary>
    public async Task<Resultado<string>> RevisarTrasExportacionAsync(int idRegistro, Actor actor)
    {
        var d = await bd.EjecutarAsync(s => LeerFacturaAsync(s, idRegistro));
        if (d is null) return Resultado<string>.Correcto("");
        var (_, actuales) = await LoteVigenteAsync(d.Contexto, idRegistro);
        var vigente = actuales.LastOrDefault(a => !a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal));
        var reparto = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT Importe410 FROM RepartosComision WHERE IdRegistro = ?", f => f.DecimalNulo("Importe410"), idRegistro));
        if (vigente is null && reparto.Count == 0) return Resultado<string>.Correcto("");
        var base410 = await Base410Async(d);
        if (base410.EsCorrecto && base410.Valor is { } b && vigente is not null)
        {
            // La compensación sigue valiendo si la 410 es la misma y por el mismo importe que cuando se compensó.
            var cuenta410 = vigente.Apuntes.Where(a => a.CodigoCuenta.StartsWith("40", StringComparison.Ordinal) || a.CodigoCuenta.StartsWith("41", StringComparison.Ordinal))
                .Select(a => a.CodigoCuenta).Distinct().ToList();
            var importeAntes = reparto.Count > 0 ? reparto[0] : vigente.Apuntes.Where(a => cuenta410.Contains(a.CodigoCuenta)).Sum(a => a.Debe.Valor - a.Haber.Valor);
            if (cuenta410.Count == 1 && cuenta410[0] == b.Cuenta && importeAntes == b.Importe) return Resultado<string>.Correcto("");
        }
        var r = await QuitarAsync(d, actor, $"Quitar la compensación de la {Minuscula(d.Rotulo)}");
        if (!r.EsCorrecto) return r;
        return Resultado<string>.Correcto(r.Valor.Length == 0 ? "" : r.Valor + " Vuelve a compensarla en Ventas › Compensar comisiones.");
    }

    private async Task<Resultado<string>> QuitarAsync(DatosFactura d, Actor actor, string motivo)
    {
        var ctx = d.Contexto;
        var (generacion, actuales) = await LoteVigenteAsync(ctx, d.IdRegistro);
        var vigente = actuales.LastOrDefault(a => !a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal));
        Func<ISesionDatos, IReadOnlyList<int>, Task<Resultado>> borrarReparto = async (s, _) =>
        {
            await s.EjecutarAsync("DELETE FROM RepartosComision WHERE IdRegistro = ?", d.IdRegistro);
            return Resultado.Correcto();
        };
        if (vigente is null)
        {
            await bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM RepartosComision WHERE IdRegistro = ?", d.IdRegistro));
            return Resultado<string>.Correcto("");
        }
        if (actuales.All(a => !Cerrado(a, ctx) && !a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal)))
        {
            var borrado = await motor.EliminarLoteAsync(ctx, Lote(d.IdRegistro, generacion), actor, motivo, new TrabajoLote(Despues: borrarReparto));
            return borrado.EsCorrecto ? Resultado<string>.Correcto($"He borrado su asiento de compensación {vigente.IdAsiento}.") : Resultado<string>.Fallo(borrado.Errores);
        }
        var asientos = new List<Asiento>();
        if (actuales.Any(a => Cerrado(a, ctx)))
        {
            generacion++;
            asientos.Add(Contra(vigente, ctx));
        }
        else asientos.AddRange(actuales.Where(a => a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal)).Select(Copia));
        var r = await motor.ReemplazarLoteAsync(ctx, Lote(d.IdRegistro, generacion), asientos, actor, motivo, new TrabajoLote(Despues: borrarReparto));
        if (!r.EsCorrecto) return Resultado<string>.Fallo(r.Errores);
        return Resultado<string>.Correcto(Cerrado(vigente, ctx)
            ? $"Su asiento de compensación {vigente.IdAsiento} es de un trimestre cerrado: queda como estaba y lo he anulado con el contra-asiento {r.Valor[^1]}."
            : $"He borrado su asiento de compensación {vigente.IdAsiento}.");
    }

    /// <summary>
    /// Graba el asiento nuevo en el lote de la factura: sustituye al vigente si no es de un trimestre cerrado (conservando las anulaciones del lote);
    /// si lo es, el lote siguiente lleva su contra-asiento y el nuevo. <paramref name="despues"/> corre en la misma transacción. Devuelve el asiento nuevo.
    /// </summary>
    private async Task<Resultado<int>> AplicarAsync(DatosFactura d, Asiento nuevo, Actor actor, Func<ISesionDatos, Task> despues)
    {
        var ctx = d.Contexto;
        var (generacion, actuales) = await LoteVigenteAsync(ctx, d.IdRegistro);
        var vigente = actuales.LastOrDefault(a => !a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal));
        var asientos = new List<Asiento>();
        if (actuales.Any(a => Cerrado(a, ctx)))
        {
            generacion++;
            if (vigente is not null) asientos.Add(Contra(vigente, ctx));
        }
        else asientos.AddRange(actuales.Where(a => a.Descripcion.StartsWith(PrefijoAnulacion, StringComparison.Ordinal)).Select(Copia));
        asientos.Add(nuevo);
        var r = await motor.ReemplazarLoteAsync(ctx, Lote(d.IdRegistro, generacion), asientos, actor, $"Compensar la comisión de la {Minuscula(d.Rotulo)}",
            new TrabajoLote(Despues: async (s, _) => { await despues(s); return Resultado.Correcto(); }));
        return r.EsCorrecto ? Resultado<int>.Correcto(r.Valor[^1]) : Resultado<int>.Fallo(r.Errores);
    }

    /// <summary>Lo que el asiento de la factura llevó a la 410; null si no está exportada o no es de una plataforma; error si no se sabe qué cuenta compensar.</summary>
    private async Task<Resultado<Base410?>> Base410Async(DatosFactura d)
    {
        if (d.IdProveedor is not int idProveedor) return Resultado<Base410?>.Correcto(null);
        var estado = await bd.EjecutarAsync(s => ContabilizadorCompras.EstadoAsync(s, d.IdRegistro));
        if (estado.IdAsiento is not int idAsiento) return Resultado<Base410?>.Correcto(null);
        var ctx = d.Contexto;
        if (await bd.EjecutarAsync(s => PlataformaAsync(s, ctx.IdSociedad, idProveedor)) is null) return Resultado<Base410?>.Correcto(null);
        var asiento = await motor.ObtenerAsync(idAsiento);
        if (asiento is null) return Resultado<Base410?>.Correcto(null);
        // La cuenta del proveedor es la de la factura; si el asiento (del ERP) no la lleva, la 40/41 del asiento.
        var apuntes = asiento.Apuntes.Where(a => a.CodigoCuenta == d.Cuenta).ToList();
        if (apuntes.Count == 0) apuntes = asiento.Apuntes.Where(a => a.CodigoCuenta.StartsWith("40", StringComparison.Ordinal) || a.CodigoCuenta.StartsWith("41", StringComparison.Ordinal)).ToList();
        var cuentas = apuntes.Select(a => a.CodigoCuenta).Distinct().ToList();
        if (cuentas.Count != 1)
            return Resultado<Base410?>.Fallo(new Error("Compensacion.SinCuentaProveedor",
                $"No sé qué cuenta de proveedor compensar en el asiento {idAsiento} de la {Minuscula(d.Rotulo)}.", d.Rotulo,
                cuentas.Count == 0 ? "El asiento no tiene ningún apunte a una cuenta 400 o 410." : $"El asiento tiene apuntes a {string.Join(" y ", cuentas)}.",
                "Revisa la cuenta del proveedor en la factura y vuelve a exportarla."));
        var importe = apuntes.Sum(a => a.Haber.Valor - a.Debe.Valor);
        return importe == 0m ? Resultado<Base410?>.Correcto(null) : Resultado<Base410?>.Correcto(new Base410(cuentas[0], importe, idAsiento, asiento.FechaContable));
    }

    /// <summary>Fecha del asiento de compensación: la del asiento de la factura, o el día 1 del trimestre activo si es anterior.</summary>
    private async Task<DateTime> FechaAsync(ContextoSociedadEjercicio ctx, DateTime fechaFactura)
    {
        var config = await bd.EjecutarAsync(s => ContabilizadorCompras.ConfiguracionAsync(s, ctx.IdSociedadEjercicio));
        return TrimestreContable.FechaAsiento(fechaFactura, ctx.Ejercicio, TrimestreContable.Activo(config?.TrimestreActivo, ctx.Ejercicio, _reloj.Ahora.Date));
    }

    private async Task<int?> IdPlantillaAsync(ContextoSociedadEjercicio ctx) =>
        await new ServicioPlantillasAsiento(bd).DeProcesoAsync(PlantillaCompensacionComision.ClaveProceso, ctx.IdSociedad) is { IdPlantilla: > 0 } p ? p.IdPlantilla : null;

    private bool Cerrado(Asiento a, ContextoSociedadEjercicio ctx) =>
        a.FechaContable < TrimestreContable.Inicio(ctx.Ejercicio, TrimestreActivo(ctx));

    private int TrimestreActivo(ContextoSociedadEjercicio ctx) =>
        TrimestreContable.Activo(_trimestres.TryGetValue(ctx.IdSociedadEjercicio, out var t) ? t : null, ctx.Ejercicio, _reloj.Ahora.Date);

    private readonly Dictionary<int, int?> _trimestres = [];

    /// <summary>Contra-asiento de una compensación de un trimestre cerrado, el día 1 del trimestre activo.</summary>
    private Asiento Contra(Asiento original, ContextoSociedadEjercicio ctx)
    {
        var contra = new Asiento(ctx, TrimestreContable.Inicio(ctx.Ejercicio, TrimestreActivo(ctx)), Recortar(PrefijoAnulacion + original.Descripcion)) { IdPlantilla = original.IdPlantilla };
        foreach (var a in original.Apuntes)
        {
            var x = a.Debe.Valor != 0m ? Apunte.AlHaber(a.CodigoCuenta, a.Debe.Valor, Recortar(PrefijoAnulacion + a.Descripcion)) : Apunte.AlDebe(a.CodigoCuenta, a.Haber.Valor, Recortar(PrefijoAnulacion + a.Descripcion));
            x.NumeroDocumento = a.NumeroDocumento;
            contra.Apuntes.Add(x);
        }
        return contra;
    }

    /// <summary>Copia de un asiento del lote para volver a grabarlo igual al regenerar el lote.</summary>
    private static Asiento Copia(Asiento original)
    {
        var copia = new Asiento(original.Contexto, original.FechaContable, original.Descripcion) { IdPlantilla = original.IdPlantilla, Notas = original.Notas };
        foreach (var a in original.Apuntes)
        {
            var x = a.Debe.Valor != 0m ? Apunte.AlDebe(a.CodigoCuenta, a.Debe.Valor, a.Descripcion) : Apunte.AlHaber(a.CodigoCuenta, a.Haber.Valor, a.Descripcion);
            x.NumeroDocumento = a.NumeroDocumento;
            copia.Apuntes.Add(x);
        }
        return copia;
    }

    private static string Recortar(string texto) => texto.Length <= ReglasAsiento.LongitudDescripcion ? texto : texto[..ReglasAsiento.LongitudDescripcion];
    private static string Imp(decimal v) => v.ToString("N2", Es) + " €";

    private static Resultado<string> Fallo(string codigo, string mensaje, string? registro, string? causa, string accion) =>
        Resultado<string>.Fallo(new Error(codigo, mensaje, registro, causa, accion));

    /// <summary>Generación vigente del lote de compensación de la factura (la más alta que tiene asientos) y sus asientos, en orden.</summary>
    private async Task<(int Generacion, IReadOnlyList<Asiento> Asientos)> LoteVigenteAsync(ContextoSociedadEjercicio ctx, int idRegistro)
    {
        var id = idRegistro.ToString(CultureInfo.InvariantCulture);
        var filas = await bd.EjecutarAsync(async s =>
        {
            _trimestres[ctx.IdSociedadEjercicio] = (await ContabilizadorCompras.ConfiguracionAsync(s, ctx.IdSociedadEjercicio))?.TrimestreActivo;
            return await s.ConsultarAsync(
                "SELECT IdAsiento, ClaveEjecucion FROM Asientos WHERE EsAutomatico = True AND MotorPropietario = ? AND CodigoProceso = ? AND IdSociedadEjercicio = ? " +
                "AND (ClaveEjecucion = ? OR ClaveEjecucion LIKE ?) ORDER BY IdAsiento",
                f => (Id: f.Entero("IdAsiento"), Clave: f.Texto("ClaveEjecucion") ?? ""), AsientoCompra.MotorPropietario, CodigoProceso, ctx.IdSociedadEjercicio, id, id + ".%");
        });
        if (filas.Count == 0) return (0, []);
        int Gen(string clave) => clave.Contains('.', StringComparison.Ordinal) && int.TryParse(clave[(clave.IndexOf('.', StringComparison.Ordinal) + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var g) ? g : 0;
        var generacion = filas.Max(f => Gen(f.Clave));
        var asientos = new List<Asiento>();
        foreach (var f in filas.Where(f => Gen(f.Clave) == generacion))
            if (await motor.ObtenerAsync(f.Id) is { } a) asientos.Add(a);
        return (generacion, asientos);
    }

    private static async Task<DatosFactura?> LeerFacturaAsync(ISesionDatos s, int idRegistro)
    {
        var f = await s.ConsultarPrimeroAsync(
            "SELECT fc.IdSociedadEjercicio, fc.IdProveedor, fc.CuentaContableProveedor, fc.NumeroFactura, fc.Fecha, se.IdSociedad, se.Ejercicio " +
            "FROM FacturasCompra AS fc INNER JOIN SociedadesEjercicios AS se ON se.IdSociedadEjercicio = fc.IdSociedadEjercicio WHERE fc.IdRegistro = ?",
            x => (IdSe: x.Entero("IdSociedadEjercicio"), Prov: x.EnteroNulo("IdProveedor"), Cuenta: x.Texto("CuentaContableProveedor"), Numero: x.Texto("NumeroFactura"),
                Fecha: x.FechaNula("Fecha"), Sociedad: x.Texto("IdSociedad") ?? "", Ejercicio: x.Texto("Ejercicio")), idRegistro);
        if (f.IdSe == 0 || !int.TryParse(f.Ejercicio, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ejercicio)) return null;
        var numero = string.IsNullOrWhiteSpace(f.Numero) ? null : f.Numero.Trim();
        return new DatosFactura(idRegistro, new ContextoSociedadEjercicio(f.Sociedad, f.IdSe, ejercicio), f.Prov, f.Cuenta?.Trim(), numero, f.Fecha,
            numero is null ? $"Factura de compra {idRegistro}" : $"Factura de compra {numero}");
    }

    /// <summary>«Factura de compra X» → «factura de compra X», sin tocar el número.</summary>
    private static string Minuscula(string rotulo) => rotulo.Length == 0 ? rotulo : char.ToLowerInvariant(rotulo[0]) + rotulo[1..];

    // ---------- varias a la vez ----------

    /// <summary>«Compensar las propuestas»: compensa cada cruce, uno por uno; un fallo no para los demás.</summary>
    public async Task<ResultadoCompensaciones> CompensarVariasAsync(IReadOnlyList<PropuestaCruce> propuestas, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(propuestas);
        int hechas = 0;
        decimal total = 0m;
        var problemas = new List<string>();
        foreach (var p in propuestas)
        {
            var r = await CompensarAsync(p.IdRegistro, p.Lineas, actor);
            if (r.EsCorrecto) { hechas++; total += p.Repartido; }
            else problemas.AddRange(r.Errores.Select(e => e.AccionCorrectora is { } a ? $"{e.Mensaje} {a}" : e.Mensaje));
        }
        return new ResultadoCompensaciones(hechas, total, problemas);
    }

    // ---------- pendientes (aviso de Inicio) ----------

    /// <summary>
    /// Facturas de comisión de plataformas del ejercicio exportadas (por ProContaVF o en el ERP) sin compensación vigente o con una compensación antigua
    /// (sin reparto entre sus facturas de venta), con lo que llevaron a la 410 (facturacion/reservas/compensacion-comision, propietario 2026-11-16: el
    /// ejercicio de trabajo; 2025 lo cubre el asiento anual del ERP). Las que no se pueden compensar salen con importe 0.
    /// </summary>
    public async Task<IReadOnlyList<ComisionPendiente>> PendientesAsync(string idSociedad, int idSociedadEjercicio)
    {
        var (plataformas, facturas) = await bd.EjecutarAsync(async s =>
        {
            var p = await PlataformasAsync(s, idSociedad);
            if (p.Count == 0) return (p, (IReadOnlyList<(int Id, int Prov)>)[]);
            var lista = await s.ConsultarAsync(
                "SELECT IdRegistro, IdProveedor FROM FacturasCompra WHERE IdSociedadEjercicio = ? AND IdProveedor IN (" +
                string.Join(",", p.Keys.Select(k => k.ToString(CultureInfo.InvariantCulture))) + ") AND (Duplicada = False OR Duplicada IS NULL) ORDER BY Fecha, IdRegistro",
                x => (Id: x.Entero("IdRegistro"), Prov: x.Entero("IdProveedor")), idSociedadEjercicio);
            return (p, lista);
        });
        var r = new List<ComisionPendiente>();
        foreach (var f in facturas)
        {
            if (await ComisionAsync(f.Id) is not { } c) continue;
            if (c.Problema is not null) r.Add(new ComisionPendiente(f.Id, plataformas[f.Prov], c.Numero, c.Fecha, 0m));
            else if (c.Estado is EstadoComision.SinCompensar or EstadoComision.SinFacturaVenta)
                r.Add(new ComisionPendiente(f.Id, plataformas[f.Prov], c.Numero, c.Fecha, c.Importe, c.Antigua));
        }
        return r;
    }
}
