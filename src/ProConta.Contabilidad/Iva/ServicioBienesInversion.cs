using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Mantenimiento;

namespace ProConta.Contabilidad.Iva;

/// <summary>Una compra del grupo 2 que aún no está en el libro: lo que propone «Revisar compras del grupo 2…».</summary>
/// <param name="PorcentajeInicial">Prorrata definitiva del año de compra en porcentaje; null si ese año no la tiene (hay que escribirla).</param>
/// <param name="EsBien">Propuesta: sí, salvo que el operador diga otra cosa.</param>
public sealed record CandidataBienInversion(int IdIvaSoportado, int IdAsiento, DateTime FechaCompra, string Proveedor, string? NumeroFactura, string? Cuenta,
    int? IdCentroCoste, string? Centro, decimal Base, decimal Cuota, bool EsInmueble, int? IdActivo, string? Activo, decimal? PorcentajeInicial, string Descripcion)
{
    public bool EsBien { get; init; } = true;
    public string? Motivo { get; init; }
}

/// <summary>Un activo de la sociedad, para asociarlo a un bien.</summary>
public sealed record ActivoBienInversion(int Id, string Codigo, string Nombre);

/// <summary>
/// El libro del ejercicio: los bienes con su regularización en el ejercicio de trabajo, la definitiva del ejercicio (en porcentaje, null sin
/// fijar), lo regularizado de cada bien en ejercicios anteriores y las prorratas de cada año (para el detalle), el asiento propuesto y lo grabado.
/// </summary>
public sealed record LibroBienesInversion(
    int Ejercicio, decimal? Definitiva, IReadOnlyList<RegularizacionBien> Bienes, IReadOnlyDictionary<int, IReadOnlyDictionary<int, decimal>> Regularizado,
    IReadOnlyDictionary<int, decimal> Prorratas, IReadOnlyList<LineaRegularizacionProrrata> Lineas, int? IdAsiento, decimal Grabada,
    IReadOnlyDictionary<int, string> Activos, IReadOnlyDictionary<int, string> Centros)
{
    /// <summary>La venta grabada de cada bien vendido (venta-bien-inversion): bien → venta.</summary>
    public IReadOnlyDictionary<int, VentaBienGrabada> Ventas { get; init; } = new Dictionary<int, VentaBienGrabada>();

    /// <summary>Regularización calculada ahora (casilla 43): positiva a favor.</summary>
    public decimal Calculada => Bienes.Where(b => b.Estado == EstadoBienInversion.Regulariza).Sum(b => b.Importe);

    /// <summary>Lo grabado coincide con lo calculado (o no hay nada que grabar ni grabado).</summary>
    public bool AlDia => Grabada == Calculada && (IdAsiento is not null || Calculada == 0m);

    public decimal TotalDebe => Lineas.Sum(l => l.Debe);
    public decimal TotalHaber => Lineas.Sum(l => l.Haber);
}

/// <summary>La regularización única grabada de un bien vendido: su año, importe y asiento (null si salió a cero).</summary>
public sealed record VentaBienGrabada(int Ano, decimal Importe, int? IdAsiento);

/// <summary>Lo que propone «Registrar la venta…» para un bien: la fecha y el tipo (null: lo elige el operador) y de dónde salen.</summary>
public sealed record PropuestaVentaBien(BienInversion Bien, DateTime? Fecha, TipoTransmisionBienInversion? Tipo, string? Origen);

/// <summary>Lo que ha hecho «Registrar la venta…»: la regularización, su asiento (null sin importe) y los avisos para el operador.</summary>
public sealed record VentaBienRegistrada(RegularizacionVenta Regularizacion, int? IdAsiento, IReadOnlyList<string> Avisos);

/// <summary>Lo que cambia el operador en un bien del libro (null: no cambia).</summary>
public sealed record CambioBienInversion(bool? EsBien = null, string? Motivo = null, decimal? PorcentajeInicial = null, string? Descripcion = null, bool? EsInmueble = null,
    int? IdActivo = null, bool QuitarActivo = false);

/// <summary>
/// Libro registro de bienes de inversión y su regularización anual (contabilidad/procesos/regularizacion-bienes-inversion) sobre Access: da de
/// alta en el libro las compras del grupo 2 con IVA de actividades en prorrata (las propone de los libros de IVA de los últimos 10 ejercicios),
/// guarda lo que cambia el operador y graba el asiento del 31/12 como lote propio regenerable (motor de la liquidación del IVA, para poder
/// grabar en el 4T aunque esté cerrado), con lo regularizado de cada bien en RegularizacionesBienesInversion. Necesita la prorrata
/// definitiva del ejercicio fijada (contabilidad/procesos/prorrata). Mismo permiso que la prorrata («Liquidar el IVA»).
/// </summary>
public sealed class ServicioBienesInversion(IBaseDatos bd, IMotorAsientos motor, ICatalogoCuentas cuentas, Func<Task<bool>>? puede = null)
{
    public static IdentidadLote Lote(int ejercicio) => new(OpcionesLote.MotorLiquidacionIva, CalculoBienesInversion.CodigoProceso, ejercicio.ToString(CultureInfo.InvariantCulture));

    /// <summary>Lote del asiento de la venta de un bien (venta-bien-inversion): uno por bien, en el ejercicio de la venta.</summary>
    public static IdentidadLote LoteVenta(int idBien) => new(OpcionesLote.MotorLiquidacionIva, CalculoBienesInversion.CodigoProcesoVenta, idBien.ToString(CultureInfo.InvariantCulture));

    /// <summary>Valor de BienesInversion.TipoTransmision para cada tipo (esquema 97).</summary>
    public static string Codigo(TipoTransmisionBienInversion tipo) => tipo switch
    {
        TipoTransmisionBienInversion.VentaSujeta => "SUJETA",
        TipoTransmisionBienInversion.VentaExenta => "EXENTA",
        _ => "SIN_VENTA",
    };

    public static TipoTransmisionBienInversion? Tipo(string? codigo) => codigo?.Trim() switch
    {
        "SUJETA" => TipoTransmisionBienInversion.VentaSujeta,
        "EXENTA" => TipoTransmisionBienInversion.VentaExenta,
        "SIN_VENTA" => TipoTransmisionBienInversion.SinVenta,
        _ => null,
    };

    private const string Registro = "Bienes de inversión";

    // ---------- lecturas ----------

    /// <summary>Si la BD tiene el libro (esquema 91 o posterior).</summary>
    public Task<bool> DisponibleAsync() => bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema().ExisteTabla("BienesInversion")));

    /// <summary>El libro con la regularización del ejercicio de trabajo y el asiento propuesto.</summary>
    public async Task<LibroBienesInversion> LibroAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default)
    {
        var bienes = await BienesAsync(ctx.IdSociedad);
        var prorratas = await ProrratasAsync(ctx.IdSociedad);
        var definitiva = await DefinitivaAsync(ctx);
        var regs = bienes.Select(b => CalculoBienesInversion.Calcular(b, ctx.Ejercicio, definitiva)).ToList();
        var centros = await bd.EjecutarAsync(async s => (await s.ConsultarAsync("SELECT IdCentroCoste, Codigo, Nombre FROM CentrosCoste WHERE IdSociedad = ?",
                f => (Id: f.Entero("IdCentroCoste"), Texto: $"{(f.Texto("Codigo") ?? "").Trim()} · {(f.Texto("Nombre") ?? "").Trim()}".Trim(' ', '·')), ctx.IdSociedad))
            .ToDictionary(x => x.Id, x => x.Texto));
        var activos = (await ActivosAsync(ctx.IdSociedad)).ToDictionary(a => a.Id, a => $"{a.Codigo} · {a.Nombre}");
        var lineas = CalculoBienesInversion.Lineas(ctx.Ejercicio, regs, await CuentasAsync(ctx), centros);
        var regularizado = await RegularizadoAsync(ctx.IdSociedad);
        var (id, grabada) = await GrabadaAsync(ctx);
        return new LibroBienesInversion(ctx.Ejercicio, definitiva, regs, regularizado, prorratas, lineas, id, grabada, activos, centros) { Ventas = await VentasAsync(ctx.IdSociedad) };
    }

    /// <summary>Los bienes del libro de la sociedad, del más reciente al más antiguo.</summary>
    public Task<IReadOnlyList<BienInversion>> BienesAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyList<BienInversion>>(async s =>
        await s.ConsultarAsync(
            "SELECT IdBienInversion, FechaCompra, Proveedor, NumeroFactura, CuentaContable, IdCentroCoste, Descripcion, IdActivo, EsInmueble, AnoInicioUso, " +
            "BaseImponible, CuotaSoportada, PorcentajeInicial, EsBienInversion, MotivoExclusion, FechaTransmision, TipoTransmision, IdAsientoCompra FROM BienesInversion WHERE IdSociedad = ? " +
            "ORDER BY FechaCompra DESC, IdBienInversion DESC",
            Leer, idSociedad));

    /// <summary>Un bien del libro por su id; null si no existe.</summary>
    public async Task<BienInversion?> BienAsync(int idBien) => (await bd.EjecutarAsync<IReadOnlyList<BienInversion>>(async s =>
        await s.ConsultarAsync(
            "SELECT IdBienInversion, FechaCompra, Proveedor, NumeroFactura, CuentaContable, IdCentroCoste, Descripcion, IdActivo, EsInmueble, AnoInicioUso, " +
            "BaseImponible, CuotaSoportada, PorcentajeInicial, EsBienInversion, MotivoExclusion, FechaTransmision, TipoTransmision, IdAsientoCompra FROM BienesInversion WHERE IdBienInversion = ?",
            Leer, idBien))).FirstOrDefault();

    private static BienInversion Leer(IFilaDatos f) =>
        new(f.Entero("IdBienInversion"), f.Fecha("FechaCompra"), (f.Texto("Proveedor") ?? "").Trim(), f.Texto("NumeroFactura")?.Trim(),
            f.Texto("CuentaContable")?.Trim(), f.EnteroNulo("IdCentroCoste"), (f.Texto("Descripcion") ?? "").Trim(), f.EnteroNulo("IdActivo"), f.Logico("EsInmueble"),
            f.Entero("AnoInicioUso"), f.DecimalNulo("BaseImponible") ?? 0m, f.DecimalNulo("CuotaSoportada") ?? 0m, f.DecimalNulo("PorcentajeInicial") ?? 0m,
            f.Logico("EsBienInversion"), f.Texto("MotivoExclusion")?.Trim(), f.FechaNula("FechaTransmision"))
        { IdAsientoCompra = f.EnteroNulo("IdAsientoCompra"), Transmision = Tipo(f.Texto("TipoTransmision")) };

    /// <summary>La venta grabada de cada bien vendido de la sociedad: bien → venta.</summary>
    public Task<IReadOnlyDictionary<int, VentaBienGrabada>> VentasAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyDictionary<int, VentaBienGrabada>>(async s =>
        (await s.ConsultarAsync(
            "SELECT r.IdBienInversion, e.Ejercicio, r.Importe, r.IdAsiento FROM RegularizacionesBienesInversion AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio " +
            "WHERE e.IdSociedad = ? AND r.EsVenta = True",
            f => (Bien: f.Entero("IdBienInversion"), Venta: new VentaBienGrabada(int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0,
                f.DecimalNulo("Importe") ?? 0m, f.EnteroNulo("IdAsiento"))), idSociedad))
        .GroupBy(x => x.Bien).ToDictionary(g => g.Key, g => g.First().Venta));

    /// <summary>
    /// Prorrata definitiva de cada año de la sociedad, en porcentaje: la fijada en el ejercicio o, sin ella, la «prorrata del año anterior»
    /// del ejercicio siguiente (que es la definitiva copiada). Años sin ninguna de las dos no salen.
    /// </summary>
    public Task<IReadOnlyDictionary<int, decimal>> ProrratasAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyDictionary<int, decimal>>(async s =>
    {
        var filas = await s.ConsultarAsync("SELECT Ejercicio, [PorcentajeProrrataAñoAnterior] AS Provisional, PorcentajeProrrataDefinitiva FROM SociedadesEjercicios WHERE IdSociedad = ?",
            f => (Ano: int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0,
                Provisional: f.EsNulo("Provisional") ? (decimal?)null : Convert.ToDecimal(f.Valor("Provisional"), CultureInfo.InvariantCulture),
                Definitiva: f.DecimalNulo("PorcentajeProrrataDefinitiva")), idSociedad);
        var r = new Dictionary<int, decimal>();
        foreach (var x in filas.Where(x => x.Ano > 0))
        {
            if (x.Definitiva is decimal d) r[x.Ano] = d;
            else if (filas.FirstOrDefault(y => y.Ano == x.Ano + 1).Provisional is decimal p) r[x.Ano] = p;
        }
        return r;
    });

    /// <summary>Prorrata definitiva del ejercicio de trabajo en porcentaje (20 = 20 %); null sin fijar.</summary>
    public async Task<decimal?> DefinitivaAsync(ContextoSociedadEjercicio ctx) =>
        await new LectorLineasIva(bd).ProrrataDefinitivaAsync(ctx) is decimal d ? Math.Round(d * 100m, 4) : null;

    /// <summary>Activos propios de la sociedad, para asociarlos a un bien.</summary>
    public Task<IReadOnlyList<ActivoBienInversion>> ActivosAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyList<ActivoBienInversion>>(async s =>
        !s.LeerEsquema().ExisteTabla("Activos") ? [] : await s.ConsultarAsync(
            "SELECT IdActivo, Codigo, Nombre FROM Activos WHERE IdSociedad = ? ORDER BY Codigo",
            f => new ActivoBienInversion(f.Entero("IdActivo"), (f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), idSociedad));

    /// <summary>Lo regularizado de cada bien por año: bien → (año → importe).</summary>
    public Task<IReadOnlyDictionary<int, IReadOnlyDictionary<int, decimal>>> RegularizadoAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyDictionary<int, IReadOnlyDictionary<int, decimal>>>(async s =>
        (await s.ConsultarAsync(
            "SELECT r.IdBienInversion, e.Ejercicio, r.Importe FROM RegularizacionesBienesInversion AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio " +
            "WHERE e.IdSociedad = ?",
            f => (Bien: f.Entero("IdBienInversion"), Ano: int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0,
                Importe: f.DecimalNulo("Importe") ?? 0m), idSociedad))
        .GroupBy(x => x.Bien).ToDictionary(g => g.Key, g => (IReadOnlyDictionary<int, decimal>)g.ToDictionary(x => x.Ano, x => x.Importe)));

    /// <summary>El asiento del lote del ejercicio (si lo hay) y lo que lleva en la 4729 (Debe − Haber).</summary>
    public async Task<(int? IdAsiento, decimal Importe)> GrabadaAsync(ContextoSociedadEjercicio ctx)
    {
        var lote = Lote(ctx.Ejercicio);
        var id = await bd.EjecutarAsync<int?>(async s => await s.EscalarAsync(
            "SELECT MIN(IdAsiento) FROM Asientos WHERE IdSociedadEjercicio = ? AND MotorPropietario = ? AND CodigoProceso = ? AND ClaveEjecucion = ?",
            ctx.IdSociedadEjercicio, lote.MotorPropietario, lote.CodigoProceso, lote.ClaveEjecucion) is { } v and not DBNull ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null);
        return (id, id is null ? 0m : await new LectorLineasIva(bd).RegularizacionBienesInversionAsync(ctx));
    }

    public Task<CuentasRegularizacionProrrata> CuentasAsync(ContextoSociedadEjercicio ctx) => bd.EjecutarAsync(async s =>
        await s.ConsultarPrimeroAsync(
            "SELECT CuentaRegularizacionProrrata, CuentaAjustesNegativosIva, CuentaAjustesPositivosIva FROM SociedadesEjercicios WHERE IdSociedadEjercicio = ?",
            f => CuentasRegularizacionProrrata.Con(f.Texto("CuentaRegularizacionProrrata"),
                CuentasLiquidacionIva.Con(null, null, f.Texto("CuentaAjustesNegativosIva"), f.Texto("CuentaAjustesPositivosIva"))),
            ctx.IdSociedadEjercicio) ?? CuentasRegularizacionProrrata.Defecto);

    // ---------- alta desde las compras ----------

    /// <summary>
    /// Compras de bienes de inversión (cuentas 20 a 23 o marca del libro, de 3.005,06 € o más) con IVA deducido por la prorrata (actividad en
    /// prorrata en la fecha de la factura) de los últimos 10 ejercicios que aún no están en el libro. Las de actividades que deducen todo o nada
    /// no salen: no se regularizan (las del alquiler turístico anteriores al 1/12/2026, por ejemplo).
    /// </summary>
    public async Task<IReadOnlyList<CandidataBienInversion>> CandidatasAsync(ContextoSociedadEjercicio ctx, CancellationToken c = default)
    {
        var ejercicios = await bd.EjecutarAsync(async s => await s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ?",
            f => (Id: f.Entero("IdSociedadEjercicio"), Ano: int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0), ctx.IdSociedad));
        var enLibro = await bd.EjecutarAsync(async s => (await s.ConsultarAsync("SELECT IdIVASoportado, IdAsientoCompra FROM BienesInversion WHERE IdSociedad = ?",
            f => (Registro: f.EnteroNulo("IdIVASoportado"), Asiento: f.EnteroNulo("IdAsientoCompra")), ctx.IdSociedad)).ToList());
        var asientosEnLibro = enLibro.Where(x => x.Asiento is not null).Select(x => x.Asiento!.Value).ToHashSet();
        var registrosEnLibro = enLibro.Where(x => x.Registro is not null).Select(x => x.Registro!.Value).ToHashSet();
        var prorratas = await ProrratasAsync(ctx.IdSociedad);
        var activosPorCuenta = await ActivosPorCuentaAsync(ctx.IdSociedad);
        var centros = await bd.EjecutarAsync(async s => (await s.ConsultarAsync("SELECT IdCentroCoste, Codigo, Nombre FROM CentrosCoste WHERE IdSociedad = ?",
                f => (Id: f.Entero("IdCentroCoste"), Texto: $"{(f.Texto("Codigo") ?? "").Trim()} · {(f.Texto("Nombre") ?? "").Trim()}".Trim(' ', '·')), ctx.IdSociedad))
            .ToDictionary(x => x.Id, x => x.Texto));
        var lector = new LectorLineasIva(bd);
        var r = new List<CandidataBienInversion>();
        foreach (var e in ejercicios.Where(e => e.Ano > ctx.Ejercicio - 10 && e.Ano <= ctx.Ejercicio).OrderBy(e => e.Ano))
        {
            var lineas = (await lector.LeerAsync(new ContextoSociedadEjercicio(ctx.IdSociedad, e.Id, e.Ano), c))
                .Where(l => l.Sentido == SentidoIva.Soportado && l.BienInversion && l.Deduccion == DeduccionIva.Prorrata && !asientosEnLibro.Contains(l.IdAsiento)).ToList();
            foreach (var g in lineas.GroupBy(l => l.IdAsiento))
            {
                var datos = await bd.EjecutarAsync(async s => await s.ConsultarPrimeroAsync(
                    "SELECT r.IdIVASoportado, r.FechaExpedicion, (SELECT TOP 1 p.CuentaContable FROM Apuntes AS p WHERE p.IdAsiento = r.IdAsiento AND p.ImporteDebe > 0 " +
                    "AND (p.CuentaContable LIKE '20%' OR p.CuentaContable LIKE '21%' OR p.CuentaContable LIKE '22%' OR p.CuentaContable LIKE '23%') ORDER BY p.ImporteDebe DESC) AS Cuenta " +
                    "FROM IVASoportado AS r WHERE r.IdAsiento = ?",
                    f => (Id: f.Entero("IdIVASoportado"), Expedicion: f.FechaNula("FechaExpedicion"), Cuenta: f.Texto("Cuenta")?.Trim()), g.Key));
                if (datos.Id == 0 || registrosEnLibro.Contains(datos.Id)) continue;
                var primera = g.First();
                var fecha = (datos.Expedicion ?? primera.FechaExpedicion ?? primera.Fecha).Date;
                var cuenta = datos.Cuenta;
                var inmueble = EsInmueble(cuenta);
                var activo = cuenta is not null && activosPorCuenta.TryGetValue(cuenta, out var a) ? a : default;
                var centro = g.Select(l => l.IdCentroCoste).FirstOrDefault(x => x is not null);
                var descripcion = activo.Id != 0 ? activo.Nombre : $"{(cuenta ?? "Inmovilizado")} · {primera.Tercero}";
                r.Add(new CandidataBienInversion(datos.Id, g.Key, fecha, primera.Tercero, primera.Factura, cuenta, centro,
                    centro is int ic && centros.TryGetValue(ic, out var nc) ? nc : null, g.Sum(l => l.Base), g.Sum(l => l.Cuota), inmueble,
                    activo.Id == 0 ? null : activo.Id, activo.Id == 0 ? null : $"{activo.Codigo} · {activo.Nombre}",
                    prorratas.TryGetValue(fecha.Year, out var p) ? p : null, Recortar(descripcion, 255)));
            }
        }
        return r;
    }

    /// <summary>Inmueble a efectos del periodo de 10 años: terrenos y construcciones (210, 211) e inversiones inmobiliarias (22).</summary>
    public static bool EsInmueble(string? cuenta) =>
        cuenta is { Length: >= 2 } c && (c.StartsWith("22", StringComparison.Ordinal) || c.StartsWith("210", StringComparison.Ordinal) || c.StartsWith("211", StringComparison.Ordinal));

    private Task<IReadOnlyDictionary<string, (int Id, string Codigo, string Nombre)>> ActivosPorCuentaAsync(string idSociedad) =>
        bd.EjecutarAsync<IReadOnlyDictionary<string, (int Id, string Codigo, string Nombre)>>(async s =>
        {
            if (!s.LeerEsquema().ExisteTabla("SubcuentasActivo")) return new Dictionary<string, (int, string, string)>();
            var filas = await s.ConsultarAsync(
                "SELECT DISTINCT a.IdActivo, a.Codigo, a.Nombre, c.Codigo AS Cuenta FROM (SubcuentasActivo AS sa INNER JOIN Activos AS a ON sa.IdActivo = a.IdActivo) " +
                "INNER JOIN CuentasContables AS c ON sa.IdIdentidadContable = c.IdIdentidadContable WHERE a.IdSociedad = ?",
                f => (Id: f.Entero("IdActivo"), Codigo: (f.Texto("Codigo") ?? "").Trim(), Nombre: (f.Texto("Nombre") ?? "").Trim(), Cuenta: (f.Texto("Cuenta") ?? "").Trim()), idSociedad);
            // Solo cuando la cuenta es de un único activo.
            return filas.GroupBy(x => x.Cuenta, StringComparer.Ordinal).Where(g => g.Select(x => x.Id).Distinct().Count() == 1)
                .ToDictionary(g => g.Key, g => (g.First().Id, g.First().Codigo, g.First().Nombre), StringComparer.Ordinal);
        });

    /// <summary>Pasa al libro las compras elegidas: las que son bien con su % inicial, y las que no, con su motivo.</summary>
    public async Task<Resultado<int>> AltaAsync(ContextoSociedadEjercicio ctx, IReadOnlyList<CandidataBienInversion> compras, Actor actor)
    {
        if (puede is not null && !await puede()) return SinPermiso<int>();
        foreach (var x in compras)
        {
            if (x.EsBien && x.PorcentajeInicial is not decimal p)
                return Resultado<int>.Fallo(new Error("BienesInversion.SinPorcentaje", $"Falta la prorrata de {x.FechaCompra.Year} de la compra {x.NumeroFactura} de {x.Proveedor}.", Registro,
                    $"El ejercicio {x.FechaCompra.Year} no tiene la prorrata definitiva ni el siguiente la «prorrata del año anterior».",
                    "Escribe el % con el que se dedujo su IVA ese año (está en el 390 de ese año, casilla 118) o márcala como «no es bien de inversión»."));
            if (x.PorcentajeInicial is < 0m or > 100m)
                return Resultado<int>.Fallo(new Error("BienesInversion.Porcentaje", "El % inicial va de 0 a 100.", Registro, null, "Escríbelo en porcentaje, por ejemplo 14."));
            if (!x.EsBien && string.IsNullOrWhiteSpace(x.Motivo))
                return Resultado<int>.Fallo(new Error("BienesInversion.SinMotivo", $"Falta el motivo de la compra {x.NumeroFactura} de {x.Proveedor}.", Registro,
                    "Una compra del grupo 2 que no es bien de inversión se queda en el libro con su motivo.", "Escribe por qué no lo es (por ejemplo «Es un servicio»)."));
        }
        var ahora = DateTime.Now;
        await bd.EnTransaccionAsync(async s =>
        {
            foreach (var x in compras)
                await s.EjecutarAsync(
                    "INSERT INTO BienesInversion (IdSociedad, IdIVASoportado, IdAsientoCompra, FechaCompra, Proveedor, NumeroFactura, CuentaContable, IdCentroCoste, Descripcion, IdActivo, " +
                    "EsInmueble, AnoInicioUso, BaseImponible, CuotaSoportada, PorcentajeInicial, EsBienInversion, MotivoExclusion, Operador, FechaHoraAlta) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    ctx.IdSociedad, x.IdIvaSoportado, x.IdAsiento, x.FechaCompra, Recortar(x.Proveedor, 120), Recortar(x.NumeroFactura, 60), x.Cuenta, x.IdCentroCoste,
                    Recortar(string.IsNullOrWhiteSpace(x.Descripcion) ? x.Proveedor : x.Descripcion, 255) ?? "Bien de inversión", x.IdActivo, x.EsInmueble, (short)x.FechaCompra.Year,
                    x.Base, x.Cuota, x.PorcentajeInicial ?? 0m, x.EsBien, x.EsBien ? null : Recortar(x.Motivo?.Trim(), 255), actor.ToString(), ahora);
            return 0;
        });
        return Resultado<int>.Correcto(compras.Count);
    }

    /// <summary>Cambia un bien del libro.</summary>
    public async Task<Resultado> CambiarAsync(int idBien, CambioBienInversion cambio, Actor actor)
    {
        if (puede is not null && !await puede()) return Resultado.Fallo(SinPermisoError());
        if (cambio.EsBien == false && string.IsNullOrWhiteSpace(cambio.Motivo))
            return Resultado.Fallo(new Error("BienesInversion.SinMotivo", "Hay que escribir el motivo.", Registro,
                "Una compra que no es bien de inversión se queda en el libro con su motivo.", "Escribe por qué no lo es."));
        if (cambio.PorcentajeInicial is < 0m or > 100m)
            return Resultado.Fallo(new Error("BienesInversion.Porcentaje", "El % inicial va de 0 a 100.", Registro, null, "Escríbelo en porcentaje, por ejemplo 14."));
        await bd.EnTransaccionAsync(async s =>
        {
            if (cambio.EsBien is bool es)
                await s.EjecutarAsync("UPDATE BienesInversion SET EsBienInversion = ?, MotivoExclusion = ? WHERE IdBienInversion = ?", es, es ? null : Recortar(cambio.Motivo!.Trim(), 255), idBien);
            if (cambio.PorcentajeInicial is decimal p)
                await s.EjecutarAsync("UPDATE BienesInversion SET PorcentajeInicial = ? WHERE IdBienInversion = ?", p, idBien);
            if (!string.IsNullOrWhiteSpace(cambio.Descripcion))
                await s.EjecutarAsync("UPDATE BienesInversion SET Descripcion = ? WHERE IdBienInversion = ?", Recortar(cambio.Descripcion.Trim(), 255), idBien);
            if (cambio.EsInmueble is bool inm)
                await s.EjecutarAsync("UPDATE BienesInversion SET EsInmueble = ? WHERE IdBienInversion = ?", inm, idBien);
            if (cambio.QuitarActivo)
                await s.EjecutarAsync("UPDATE BienesInversion SET IdActivo = NULL WHERE IdBienInversion = ?", idBien);
            else if (cambio.IdActivo is int a)
                await s.EjecutarAsync("UPDATE BienesInversion SET IdActivo = ? WHERE IdBienInversion = ?", a, idBien);
            await s.EjecutarAsync("UPDATE BienesInversion SET Operador = ? WHERE IdBienInversion = ?", actor.ToString(), idBien);
            return 0;
        });
        return Resultado.Correcto();
    }

    // ---------- asiento ----------

    /// <summary>
    /// Graba el asiento del 31/12 con la regularización que se calcula ahora (o borra el que hubiera si ya no hay nada que regularizar), y lo
    /// regularizado de cada bien. <paramref name="vista"/>: el libro que vio el operador; si ha cambiado, no se graba.
    /// </summary>
    public async Task<Resultado<int?>> GrabarAsync(ContextoSociedadEjercicio ctx, Actor actor, LibroBienesInversion? vista = null)
    {
        if (puede is not null && !await puede()) return SinPermiso<int?>();
        var registro = CalculoBienesInversion.Descripcion(ctx.Ejercicio);
        if (await bd.EjecutarAsync(s => CuentasEjercicio.FaltanAsync(s, ctx.IdSociedadEjercicio, "CuentaRegularizacionProrrata", "CuentaAjustesNegativosIva", "CuentaAjustesPositivosIva")) is { } falta)
            return Resultado<int?>.Fallo(falta);
        var libro = await LibroAsync(ctx);
        if (libro.Definitiva is not decimal definitiva)
            return Resultado<int?>.Fallo(new Error("BienesInversion.SinDefinitiva", $"El ejercicio {ctx.Ejercicio} no tiene la prorrata definitiva.", registro,
                "La regularización compara la definitiva del año con la del año de compra de cada bien.",
                "Fíjala en Contabilidad › Prorrata de IVA y vuelve aquí."));
        if (vista is not null && (vista.Definitiva != libro.Definitiva || !vista.Lineas.SequenceEqual(libro.Lineas)))
            return Resultado<int?>.Fallo(new Error("BienesInversion.Cambiada", "La regularización ha cambiado desde que la abriste.", registro,
                "Ha cambiado la prorrata definitiva o algún bien del libro mientras la revisabas.", "Pulsa Actualizar, revísala y vuelve a grabarla."));
        var opciones = new OpcionesLote(TrimestreLiquidado: 4);
        var regs = libro.Bienes.Where(r => r.Estado == EstadoBienInversion.Regulariza).ToList();
        async Task Guardar(ISesionDatos s, int? idAsiento)
        {
            await s.EjecutarAsync("DELETE FROM RegularizacionesBienesInversion WHERE IdSociedadEjercicio = ? AND EsVenta = False", ctx.IdSociedadEjercicio);
            foreach (var r in regs)
                await s.EjecutarAsync("INSERT INTO RegularizacionesBienesInversion (IdBienInversion, IdSociedadEjercicio, PorcentajeDefinitivo, Importe, IdAsiento, EsVenta) VALUES (?, ?, ?, ?, ?, False)",
                    r.Bien.Id, ctx.IdSociedadEjercicio, definitiva, r.Importe, idAsiento);
        }
        if (libro.Lineas.Count == 0)
        {
            if (libro.IdAsiento is not null)
            {
                var borrado = await motor.EliminarLoteAsync(ctx, Lote(ctx.Ejercicio), actor, $"{registro}: no hay nada que regularizar",
                    new TrabajoLote(Despues: async (s, _) => { await Guardar(s, null); return Resultado.Correcto(); }), opciones);
                if (!borrado.EsCorrecto) return Resultado<int?>.Fallo(borrado.Errores);
            }
            else
                await bd.EjecutarAsync(async s => { await Guardar(s, null); return 0; });
            return Resultado<int?>.Correcto(null);
        }
        var config = await CuentasAsync(ctx);
        var nombres = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [config.Regularizacion] = "Regularización de la prorrata del IVA soportado",
            [config.AjustesNegativos] = "Ajustes negativos en IVA de activo corriente",
            [config.AjustesPositivos] = "Ajustes positivos en IVA de activo corriente",
        };
        foreach (var codigo in libro.Lineas.Select(l => l.Cuenta).Distinct(StringComparer.Ordinal))
        {
            if ((await cuentas.ResolverAsync(ctx, codigo)).EsCorrecto || !nombres.TryGetValue(codigo, out var nombre)) continue;
            var alta = await cuentas.AltaSubcuentaAsync(ctx, codigo, nombre);
            if (!alta.EsCorrecto) return Resultado<int?>.Fallo(alta.Errores);
        }
        var asiento = new Asiento(ctx, CalculoBienesInversion.FechaAsiento(ctx.Ejercicio), registro) { Notas = CalculoBienesInversion.Notas(definitiva, regs) };
        foreach (var l in libro.Lineas)
        {
            var ap = l.Debe != 0m ? Apunte.AlDebe(l.Cuenta, l.Debe, l.Concepto) : Apunte.AlHaber(l.Cuenta, l.Haber, l.Concepto);
            ap.IdCentroCoste = l.IdCentroCoste;
            ap.GeneradoAutomaticamente = true;
            ap.MotivoGeneracion = "Regularización de los bienes de inversión";
            asiento.Apuntes.Add(ap);
        }
        var grabado = await motor.ReemplazarLoteAsync(ctx, Lote(ctx.Ejercicio), [asiento], actor, registro,
            new TrabajoLote(Despues: async (s, ids) => { await Guardar(s, ids.Count > 0 ? ids[0] : null); return Resultado.Correcto(); }), opciones);
        if (!grabado.EsCorrecto) return Resultado<int?>.Fallo(grabado.Errores);
        return Resultado<int?>.Correcto(grabado.Valor[0]);
    }

    /// <summary>
    /// Después de confirmar o deshacer la prorrata del ejercicio (contabilidad/procesos/prorrata): si ya había asiento de los bienes, se vuelve a
    /// grabar con la definitiva nueva (o se borra si ya no hay definitiva). Devuelve un texto para el aviso, o null si no había nada que rehacer.
    /// </summary>
    public async Task<string?> RehacerSiGrabadoAsync(ContextoSociedadEjercicio ctx, Actor actor)
    {
        if (!await DisponibleAsync()) return null;
        var (id, _) = await GrabadaAsync(ctx);
        if (id is null) return null;
        if (await DefinitivaAsync(ctx) is null)
        {
            var d = await DeshacerAsync(ctx, actor, "Se ha quitado la prorrata definitiva del ejercicio");
            return d.EsCorrecto ? "Se ha borrado el asiento de la regularización de los bienes de inversión." : $"No se ha podido borrar el asiento de los bienes de inversión: {d.Error!.TextoOperador()}";
        }
        var r = await GrabarAsync(ctx, actor);
        return r.EsCorrecto ? "Se ha vuelto a calcular el asiento de la regularización de los bienes de inversión." : $"Hay que volver a grabar la regularización de los bienes de inversión: {r.Error!.TextoOperador()}";
    }

    /// <summary>Borra el asiento del ejercicio y lo regularizado de cada bien en él.</summary>
    public async Task<Resultado<int>> DeshacerAsync(ContextoSociedadEjercicio ctx, Actor actor, string motivo)
    {
        if (puede is not null && !await puede()) return SinPermiso<int>();
        async Task Quitar(ISesionDatos s) => await s.EjecutarAsync("DELETE FROM RegularizacionesBienesInversion WHERE IdSociedadEjercicio = ? AND EsVenta = False", ctx.IdSociedadEjercicio);
        var (id, _) = await GrabadaAsync(ctx);
        if (id is null)
        {
            await bd.EjecutarAsync(async s => { await Quitar(s); return 0; });
            return Resultado<int>.Correcto(0);
        }
        return await motor.EliminarLoteAsync(ctx, Lote(ctx.Ejercicio), actor, $"Deshacer la {CalculoBienesInversion.Descripcion(ctx.Ejercicio).ToLowerInvariant()}: {motivo.Trim()}",
            new TrabajoLote(Despues: async (s, _) => { await Quitar(s); return Resultado.Correcto(); }), new OpcionesLote(TrimestreLiquidado: 4));
    }

    // ---------- año de inicio de uso ----------

    /// <summary>
    /// «Cambiar el año de inicio de uso…» (venta-bien-inversion, art. 107 LIVA): entre el de compra y el de compra más 10. No se deja mientras el
    /// bien tenga regularizaciones anuales grabadas (P3 a): el error dice qué años hay que deshacer antes. Tampoco en un bien vendido.
    /// </summary>
    public async Task<Resultado> CambiarAnoInicioAsync(int idBien, int ano, Actor actor)
    {
        if (puede is not null && !await puede()) return Resultado.Fallo(SinPermisoError());
        if (await BienAsync(idBien) is not { } b)
            return Resultado.Fallo(new Error("BienesInversion.NoExiste", "El bien ya no está en el libro.", Registro, null, "Pulsa Actualizar."));
        var registro = $"Bien de inversión {b.Descripcion}";
        if (ano < b.AnoCompra || ano > b.AnoCompra + 10)
            return Resultado.Fallo(new Error("BienesInversion.AnoInicio", $"El año de inicio de uso tiene que estar entre {b.AnoCompra} (el de compra) y {b.AnoCompra + 10}.", registro,
                "El periodo de regularización empieza el año en que el bien se empieza a usar, que no puede ser anterior a la compra.", $"Escribe un año de {b.AnoCompra} a {b.AnoCompra + 10}."));
        if (b.FechaTransmision is DateTime t)
            return Resultado.Fallo(new Error("BienesInversion.Transmitido", "El bien ya salió del libro: no se le cambia el año de inicio de uso.", registro,
                $"Se vendió o se dio de baja el {t:dd/MM/yyyy}.", "Si hay que cambiarlo, deshaz antes la venta («Deshacer la venta…») o la baja de su activo."));
        var grabados = (await RegularizadoAnualAsync(idBien)).OrderBy(x => x).ToList();
        if (grabados.Count > 0)
            return Resultado.Fallo(new Error("BienesInversion.ConRegularizaciones",
                $"El bien tiene regularizaciones grabadas en {string.Join(", ", grabados)}: cambiar el año de inicio cambiaría lo ya declarado.", registro,
                "El año de inicio de uso decide qué años se regularizan, y esos asientos se calcularon con el año que tiene ahora.",
                $"Cambia al ejercicio {(grabados.Count == 1 ? grabados[0].ToString(CultureInfo.InvariantCulture) : "de cada uno de esos años")}, pulsa «Deshacer…» en el asiento de esta pantalla, cambia aquí el año y vuelve a grabarlos."));
        await bd.EjecutarAsync(async s => await s.EjecutarAsync("UPDATE BienesInversion SET AnoInicioUso = ?, Operador = ? WHERE IdBienInversion = ?", (short)ano, actor.ToString(), idBien));
        return Resultado.Correcto();
    }

    /// <summary>Los años con regularización anual (no de venta) grabada de un bien.</summary>
    private Task<IReadOnlyList<int>> RegularizadoAnualAsync(int idBien) => bd.EjecutarAsync<IReadOnlyList<int>>(async s =>
        await s.ConsultarAsync(
            "SELECT e.Ejercicio FROM RegularizacionesBienesInversion AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio " +
            "WHERE r.IdBienInversion = ? AND r.EsVenta = False",
            f => int.TryParse((f.Texto("Ejercicio") ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0, idBien));

    // ---------- venta dentro del periodo ----------

    /// <summary>
    /// Lo que propone «Registrar la venta…» para un bien: si su activo está de baja, la fecha de la baja; y, si hay una factura de venta con una
    /// línea del activo en esa fecha, venta sujeta si lleva IVA o exenta si no. Sin activo de baja, sin propuesta.
    /// </summary>
    public async Task<PropuestaVentaBien?> PropuestaVentaAsync(int idBien)
    {
        if (await BienAsync(idBien) is not { } b) return null;
        if (b.IdActivo is not int idActivo) return new PropuestaVentaBien(b, null, null, null);
        var baja = await bd.EjecutarAsync(async s => s.LeerEsquema().ExisteColumna("Activos", "FechaBaja")
            ? await s.ConsultarPrimeroAsync("SELECT Codigo, FechaBaja FROM Activos WHERE IdActivo = ?", f => (Codigo: (f.Texto("Codigo") ?? "").Trim(), Fecha: f.FechaNula("FechaBaja")), idActivo)
            : default);
        if (baja.Fecha is not DateTime fecha) return new PropuestaVentaBien(b, null, null, null);
        var cuota = await bd.EjecutarAsync(async s => s.LeerEsquema().ExisteColumna("LineasFactura", "IdActivo")
            ? await s.EscalarAsync("SELECT SUM(l.CuotaIVA) FROM LineasFactura AS l INNER JOIN Facturas AS f ON l.IdFactura = f.IdFactura WHERE l.IdActivo = ? AND f.FechaFactura = ?",
                idActivo, fecha.Date)
            : null);
        TipoTransmisionBienInversion? tipo = cuota is null or DBNull ? null
            : Convert.ToDecimal(cuota, CultureInfo.InvariantCulture) != 0m ? TipoTransmisionBienInversion.VentaSujeta : TipoTransmisionBienInversion.VentaExenta;
        return new PropuestaVentaBien(b, fecha.Date, tipo, tipo is null
            ? $"La fecha es la de la baja de {baja.Codigo}."
            : $"La fecha es la de la baja de {baja.Codigo}, y su factura de venta de ese día {(tipo == TipoTransmisionBienInversion.VentaSujeta ? "lleva IVA" : "no lleva IVA")}.");
    }

    /// <summary>
    /// Los bienes de un activo que la baja dejó pendientes de «Registrar la venta…» (en el libro, bien de inversión y sin fecha de transmisión),
    /// para el enganche desde la baja de activos.
    /// </summary>
    public async Task<IReadOnlyList<BienInversion>> PendientesDeVentaAsync(string idSociedad, int idActivo) =>
        (await BienesAsync(idSociedad)).Where(b => b.IdActivo == idActivo && b.EsBienInversion && b.FechaTransmision is null).OrderBy(b => b.FechaCompra).ToList();

    /// <summary>
    /// «Registrar la venta…» (venta-bien-inversion, art. 110 LIVA): calcula la regularización única de los años que le quedan al bien y la graba
    /// en la fecha de la venta como lote propio (contra la 472 de la compra, P2 a), lo anota en RegularizacionesBienesInversion como venta y pone
    /// la fecha y el tipo de transmisión al bien. Una baja sin venta solo saca el bien del libro (P4 a). Después rehace la regularización anual de
    /// ese año si ya estaba grabada (el bien ya no entra en ella) y avisa si el trimestre de la venta ya estaba liquidado.
    /// </summary>
    public async Task<Resultado<VentaBienRegistrada>> RegistrarVentaAsync(string idSociedad, int idBien, DateTime fecha, TipoTransmisionBienInversion tipo, Actor actor)
    {
        if (puede is not null && !await puede()) return SinPermiso<VentaBienRegistrada>();
        fecha = fecha.Date;
        if (await BienAsync(idBien) is not { } b)
            return Resultado<VentaBienRegistrada>.Fallo(new Error("BienesInversion.NoExiste", "El bien ya no está en el libro.", Registro, null, "Pulsa Actualizar."));
        var registro = CalculoBienesInversion.DescripcionVenta(b);
        if (!b.EsBienInversion)
            return Resultado<VentaBienRegistrada>.Fallo(new Error("BienesInversion.NoEsBien", "Está marcado como «no es bien de inversión»: su venta no se regulariza.", registro,
                b.Motivo, "Si sí es un bien de inversión, márcalo con «Es un bien de inversión» y vuelve a registrar la venta."));
        if (b.FechaTransmision is DateTime ya)
            return Resultado<VentaBienRegistrada>.Fallo(new Error("BienesInversion.YaTransmitido", $"El bien ya salió del libro el {ya:dd/MM/yyyy}.", registro,
                b.Transmision is null ? "Lo sacó del libro, sin venta, la baja de su activo." : "Ya tiene registrada su venta o baja.",
                b.Transmision is null ? "Si en realidad se vendió, deshaz la baja del activo en Activos y vuelve a darlo de baja indicando la venta." : "Si hay que cambiarla, pulsa antes «Deshacer la venta…»."));
        if (fecha < b.FechaCompra.Date)
            return Resultado<VentaBienRegistrada>.Fallo(new Error("BienesInversion.FechaVenta", $"La fecha de la venta ({fecha:dd/MM/yyyy}) es anterior a la compra ({b.FechaCompra:dd/MM/yyyy}).", registro,
                null, "Escribe la fecha de la factura de venta."));
        var ejercicio = await bd.EjecutarAsync(async s => await s.ConsultarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio = ?",
            f => f.Entero("IdSociedadEjercicio"), idSociedad, fecha.Year.ToString(CultureInfo.InvariantCulture)));
        if (ejercicio.Count == 0)
            return Resultado<VentaBienRegistrada>.Fallo(new Error("BienesInversion.SinEjercicio", $"La sociedad no tiene el ejercicio {fecha.Year}.", registro,
                "El asiento de la regularización va en el ejercicio de la venta.", $"Crea el ejercicio {fecha.Year} en Parámetros y tablas › Ejercicios, o revisa la fecha."));
        var ctx = new ContextoSociedadEjercicio(idSociedad, ejercicio[0], fecha.Year);
        var reg = CalculoBienesInversion.CalcularVenta(b, fecha, tipo);
        var avisos = new List<string>();
        if (tipo != TipoTransmisionBienInversion.SinVenta && reg.AnosQueQuedan == 0)
            avisos.Add($"La venta es posterior al último año de su periodo ({b.UltimoAno}): no hay regularización, el bien solo sale del libro.");

        async Task<Resultado> Marcar(ISesionDatos s, int? idAsiento)
        {
            var n = await s.EjecutarAsync("UPDATE BienesInversion SET FechaTransmision = ?, TipoTransmision = ?, Operador = ? WHERE IdBienInversion = ? AND FechaTransmision IS NULL",
                fecha, Codigo(tipo), actor.ToString(), idBien);
            if (n != 1)
                return Resultado.Fallo(new Error("BienesInversion.Cambiado", "Alguien ha registrado la venta o la baja del bien mientras la revisabas.", registro, null, "Pulsa Actualizar."));
            // El año de la venta el bien ya no entra en la regularización anual: su fila (si la había) la sustituye la de la venta.
            await s.EjecutarAsync("DELETE FROM RegularizacionesBienesInversion WHERE IdBienInversion = ? AND IdSociedadEjercicio = ?", idBien, ctx.IdSociedadEjercicio);
            if (tipo != TipoTransmisionBienInversion.SinVenta && reg.AnosQueQuedan > 0)
                await s.EjecutarAsync("INSERT INTO RegularizacionesBienesInversion (IdBienInversion, IdSociedadEjercicio, PorcentajeDefinitivo, Importe, IdAsiento, EsVenta) VALUES (?, ?, ?, ?, ?, True)",
                    idBien, ctx.IdSociedadEjercicio, reg.Porcentaje, reg.Importe, idAsiento);
            return Resultado.Correcto();
        }

        int? idAsientoVenta = null;
        if (reg.Importe == 0m)
        {
            var r0 = await bd.EnTransaccionAsync(async s => await Marcar(s, null));
            if (!r0.EsCorrecto) return Resultado<VentaBienRegistrada>.Fallo(r0.Errores);
        }
        else
        {
            if (await bd.EjecutarAsync(s => CuentasEjercicio.FaltanAsync(s, ctx.IdSociedadEjercicio, "CuentaAjustesNegativosIva", "CuentaAjustesPositivosIva")) is { } falta)
                return Resultado<VentaBienRegistrada>.Fallo(falta);
            if (await CuentaIvaCompraAsync(b) is not { } cuentaIva)
                return Resultado<VentaBienRegistrada>.Fallo(new Error("BienesInversion.SinCuentaIva", "No encuentro la cuenta 472 en la que se dedujo el IVA de la compra.", registro,
                    b.IdAsientoCompra is null ? "El bien no tiene el asiento de su compra." : $"El asiento de la compra ({b.IdAsientoCompra}) no tiene ningún cargo a una 472 que no sea la 4729.",
                    "Abre el asiento de la compra («Ver el asiento de la compra») y comprueba que lleva su IVA soportado en una 472; si la compra se contabilizó de otra forma, la regularización hay que hacerla a mano."));
            var config = await CuentasAsync(ctx);
            var nombres = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [config.AjustesNegativos] = "Ajustes negativos en IVA de activo corriente",
                [config.AjustesPositivos] = "Ajustes positivos en IVA de activo corriente",
            };
            // La 472 de la compra puede no existir aún en el ejercicio de la venta (la compra es de un año anterior): se da de alta como las demás.
            nombres.TryAdd(cuentaIva, "Hacienda Pública, IVA soportado");
            var centro = b.IdCentroCoste is int ic ? await bd.EjecutarAsync(async s => await s.ConsultarPrimeroAsync("SELECT Codigo, Nombre FROM CentrosCoste WHERE IdCentroCoste = ?",
                f => $"{(f.Texto("Codigo") ?? "").Trim()} · {(f.Texto("Nombre") ?? "").Trim()}".Trim(' ', '·'), ic)) : null;
            var lineas = CalculoBienesInversion.LineasVenta(reg, cuentaIva, config, centro);
            foreach (var codigo in lineas.Select(l => l.Cuenta).Distinct(StringComparer.Ordinal))
            {
                if ((await cuentas.ResolverAsync(ctx, codigo)).EsCorrecto || !nombres.TryGetValue(codigo, out var nombre)) continue;
                var alta = await cuentas.AltaSubcuentaAsync(ctx, codigo, nombre);
                if (!alta.EsCorrecto) return Resultado<VentaBienRegistrada>.Fallo(alta.Errores);
            }
            var asiento = new Asiento(ctx, fecha, registro) { Notas = CalculoBienesInversion.NotasVenta(reg) };
            foreach (var l in lineas)
            {
                var ap = l.Debe != 0m ? Apunte.AlDebe(l.Cuenta, l.Debe, l.Concepto) : Apunte.AlHaber(l.Cuenta, l.Haber, l.Concepto);
                ap.IdCentroCoste = l.IdCentroCoste;
                ap.GeneradoAutomaticamente = true;
                ap.MotivoGeneracion = "Regularización del IVA por la venta de un bien de inversión";
                asiento.Apuntes.Add(ap);
            }
            var grabado = await motor.ReemplazarLoteAsync(ctx, LoteVenta(idBien), [asiento], actor, registro,
                new TrabajoLote(Despues: async (s, ids) => await Marcar(s, ids.Count > 0 ? ids[0] : null)), new OpcionesLote(TrimestreLiquidado: reg.Trimestre));
            if (!grabado.EsCorrecto) return Resultado<VentaBienRegistrada>.Fallo(grabado.Errores);
            idAsientoVenta = grabado.Valor.Count > 0 ? grabado.Valor[0] : null;
            if (await TrimestreLiquidadoAsync(ctx, reg.Trimestre))
                avisos.Add($"El {reg.Trimestre}T de {fecha.Year} ya está liquidado: repite su liquidación en Contabilidad › Liquidación de IVA y presenta una complementaria del 303 con la casilla 43.");
        }
        if (await RehacerSiGrabadoAsync(ctx, actor) is { } rehecho) avisos.Add(rehecho);
        return Resultado<VentaBienRegistrada>.Correcto(new VentaBienRegistrada(reg, idAsientoVenta, avisos));
    }

    /// <summary>
    /// «Deshacer la venta…»: con motivo, borra el asiento de la venta (queda en los borrados) y lo anotado, y el bien vuelve al libro. La salida
    /// sin venta que puso la baja de un activo no se deshace aquí, sino deshaciendo la baja. Después rehace la regularización anual del año si ya
    /// estaba grabada (el bien vuelve a entrar en ella).
    /// </summary>
    public async Task<Resultado<IReadOnlyList<string>>> DeshacerVentaAsync(string idSociedad, int idBien, string motivo, Actor actor)
    {
        if (puede is not null && !await puede()) return SinPermiso<IReadOnlyList<string>>();
        if (await BienAsync(idBien) is not { } b)
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("BienesInversion.NoExiste", "El bien ya no está en el libro.", Registro, null, "Pulsa Actualizar."));
        var registro = CalculoBienesInversion.DescripcionVenta(b);
        if (b.FechaTransmision is not DateTime fecha)
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("BienesInversion.SinVenta", "El bien no tiene registrada ninguna venta.", registro, null, "Pulsa Actualizar."));
        if (b.Transmision is null)
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("BienesInversion.DeLaBaja", "Lo sacó del libro la baja de su activo.", registro,
                "La baja sin venta de un activo saca sus bienes del libro sin regularizar.", "Deshaz la baja del activo en Datos maestros › Activos («Deshacer la baja…»): el bien vuelve al libro."));
        if (string.IsNullOrWhiteSpace(motivo))
            return Resultado<IReadOnlyList<string>>.Fallo(new Error("BienesInversion.SinMotivo", "Hay que escribir el motivo.", registro, "Deshacer la venta borra su asiento y queda registrado con su motivo.", "Escribe el motivo."));
        var ejercicio = await bd.EjecutarAsync(async s => await s.ConsultarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio = ?",
            f => f.Entero("IdSociedadEjercicio"), idSociedad, fecha.Year.ToString(CultureInfo.InvariantCulture)));
        async Task<Resultado> Quitar(ISesionDatos s, IReadOnlyList<int> _)
        {
            await s.EjecutarAsync("DELETE FROM RegularizacionesBienesInversion WHERE IdBienInversion = ? AND EsVenta = True", idBien);
            await s.EjecutarAsync("UPDATE BienesInversion SET FechaTransmision = NULL, TipoTransmision = NULL, Operador = ? WHERE IdBienInversion = ?", actor.ToString(), idBien);
            return Resultado.Correcto();
        }
        var avisos = new List<string>();
        if (ejercicio.Count == 0)
        {
            var q = await bd.EnTransaccionAsync(async s => await Quitar(s, []));
            return q.EsCorrecto ? Resultado<IReadOnlyList<string>>.Correcto(avisos) : Resultado<IReadOnlyList<string>>.Fallo(q.Errores);
        }
        var ctx = new ContextoSociedadEjercicio(idSociedad, ejercicio[0], fecha.Year);
        var trimestre = (fecha.Month - 1) / 3 + 1;
        var r = await motor.EliminarLoteAsync(ctx, LoteVenta(idBien), actor, $"Deshacer la {registro.ToLowerInvariant()}: {motivo.Trim()}",
            new TrabajoLote(Despues: Quitar), new OpcionesLote(TrimestreLiquidado: trimestre));
        if (!r.EsCorrecto) return Resultado<IReadOnlyList<string>>.Fallo(r.Errores);
        if (r.Valor > 0 && await TrimestreLiquidadoAsync(ctx, trimestre))
            avisos.Add($"El {trimestre}T de {fecha.Year} ya está liquidado: repite su liquidación y, si ya presentaste el 303 con la venta, corrígelo con una complementaria.");
        if (await RehacerSiGrabadoAsync(ctx, actor) is { } rehecho) avisos.Add(rehecho);
        return Resultado<IReadOnlyList<string>>.Correcto(avisos);
    }

    /// <summary>La 472 (sin la 4729) en la que se dedujo el IVA de la compra: la de mayor cargo en su asiento.</summary>
    private async Task<string?> CuentaIvaCompraAsync(BienInversion b) => b.IdAsientoCompra is not int id ? null : (await bd.EjecutarAsync(async s =>
        await s.ConsultarAsync("SELECT CuentaContable, ImporteDebe FROM Apuntes WHERE IdAsiento = ? AND CuentaContable LIKE '472%' AND ImporteDebe > 0",
            f => (Cuenta: (f.Texto("CuentaContable") ?? "").Trim(), Debe: f.DecimalNulo("ImporteDebe") ?? 0m), id)))
        .Where(x => !CalculoLiquidacionIva.EsRegularizacionProrrata(x.Cuenta)).OrderByDescending(x => x.Debe).Select(x => x.Cuenta).FirstOrDefault();

    /// <summary>Si el trimestre del ejercicio tiene ya su asiento de liquidación del IVA.</summary>
    private Task<bool> TrimestreLiquidadoAsync(ContextoSociedadEjercicio ctx, int trimestre)
    {
        var lote = ServicioLiquidacionIva.Lote(ctx.Ejercicio, trimestre);
        return bd.EjecutarAsync(async s => Convert.ToInt32(await s.EscalarAsync(
            "SELECT COUNT(*) FROM Asientos WHERE IdSociedadEjercicio = ? AND MotorPropietario = ? AND CodigoProceso = ? AND ClaveEjecucion = ?",
            ctx.IdSociedadEjercicio, lote.MotorPropietario, lote.CodigoProceso, lote.ClaveEjecucion), CultureInfo.InvariantCulture) > 0);
    }

    private static Error SinPermisoError() => new("BienesInversion.SinPermiso", "No tienes permiso para regularizar los bienes de inversión.", Registro,
        "Va con la acción «Liquidar el IVA», que tiene grupos asignados y el tuyo no está entre ellos.", "Pídeselo a quien administra los permisos.");

    private static Resultado<T> SinPermiso<T>() => Resultado<T>.Fallo(SinPermisoError());

    private static string? Recortar(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
