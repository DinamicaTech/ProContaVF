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
    /// <summary>Regularización calculada ahora (casilla 43): positiva a favor.</summary>
    public decimal Calculada => Bienes.Where(b => b.Estado == EstadoBienInversion.Regulariza).Sum(b => b.Importe);

    /// <summary>Lo grabado coincide con lo calculado (o no hay nada que grabar ni grabado).</summary>
    public bool AlDia => Grabada == Calculada && (IdAsiento is not null || Calculada == 0m);

    public decimal TotalDebe => Lineas.Sum(l => l.Debe);
    public decimal TotalHaber => Lineas.Sum(l => l.Haber);
}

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
        return new LibroBienesInversion(ctx.Ejercicio, definitiva, regs, regularizado, prorratas, lineas, id, grabada, activos, centros);
    }

    /// <summary>Los bienes del libro de la sociedad, del más reciente al más antiguo.</summary>
    public Task<IReadOnlyList<BienInversion>> BienesAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyList<BienInversion>>(async s =>
        await s.ConsultarAsync(
            "SELECT IdBienInversion, FechaCompra, Proveedor, NumeroFactura, CuentaContable, IdCentroCoste, Descripcion, IdActivo, EsInmueble, AnoInicioUso, " +
            "BaseImponible, CuotaSoportada, PorcentajeInicial, EsBienInversion, MotivoExclusion, FechaTransmision, IdAsientoCompra FROM BienesInversion WHERE IdSociedad = ? " +
            "ORDER BY FechaCompra DESC, IdBienInversion DESC",
            f => new BienInversion(f.Entero("IdBienInversion"), f.Fecha("FechaCompra"), (f.Texto("Proveedor") ?? "").Trim(), f.Texto("NumeroFactura")?.Trim(),
                f.Texto("CuentaContable")?.Trim(), f.EnteroNulo("IdCentroCoste"), (f.Texto("Descripcion") ?? "").Trim(), f.EnteroNulo("IdActivo"), f.Logico("EsInmueble"),
                f.Entero("AnoInicioUso"), f.DecimalNulo("BaseImponible") ?? 0m, f.DecimalNulo("CuotaSoportada") ?? 0m, f.DecimalNulo("PorcentajeInicial") ?? 0m,
                f.Logico("EsBienInversion"), f.Texto("MotivoExclusion")?.Trim(), f.FechaNula("FechaTransmision")) { IdAsientoCompra = f.EnteroNulo("IdAsientoCompra") }, idSociedad));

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
            await s.EjecutarAsync("DELETE FROM RegularizacionesBienesInversion WHERE IdSociedadEjercicio = ?", ctx.IdSociedadEjercicio);
            foreach (var r in regs)
                await s.EjecutarAsync("INSERT INTO RegularizacionesBienesInversion (IdBienInversion, IdSociedadEjercicio, PorcentajeDefinitivo, Importe, IdAsiento) VALUES (?, ?, ?, ?, ?)",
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
        async Task Quitar(ISesionDatos s) => await s.EjecutarAsync("DELETE FROM RegularizacionesBienesInversion WHERE IdSociedadEjercicio = ?", ctx.IdSociedadEjercicio);
        var (id, _) = await GrabadaAsync(ctx);
        if (id is null)
        {
            await bd.EjecutarAsync(async s => { await Quitar(s); return 0; });
            return Resultado<int>.Correcto(0);
        }
        return await motor.EliminarLoteAsync(ctx, Lote(ctx.Ejercicio), actor, $"Deshacer la {CalculoBienesInversion.Descripcion(ctx.Ejercicio).ToLowerInvariant()}: {motivo.Trim()}",
            new TrabajoLote(Despues: async (s, _) => { await Quitar(s); return Resultado.Correcto(); }), new OpcionesLote(TrimestreLiquidado: 4));
    }

    private static Error SinPermisoError() => new("BienesInversion.SinPermiso", "No tienes permiso para regularizar los bienes de inversión.", Registro,
        "Va con la acción «Liquidar el IVA», que tiene grupos asignados y el tuyo no está entre ellos.", "Pídeselo a quien administra los permisos.");

    private static Resultado<T> SinPermiso<T>() => Resultado<T>.Fallo(SinPermisoError());

    private static string? Recortar(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
