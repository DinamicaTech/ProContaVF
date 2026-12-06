using System.Globalization;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Datos.Persistencia;

namespace ProConta.Contabilidad.TipologiasAsientos;

/// <summary>
/// Documentos de los asientos de unos ejercicios, las cuentas de redondeo de la sociedad y las subcuentas de retención de dividendos de
/// sus socios (que «Efecto fiscal» compara como una sola cuenta).
/// </summary>
public sealed record DatosOrigenTipologias(IReadOnlyDictionary<int, DocumentosTipologia> Documentos, IReadOnlySet<string> CuentasRedondeo,
    IReadOnlySet<string>? RetencionesSocios = null)
{
    public static DatosOrigenTipologias Vacio { get; } = new(new Dictionary<int, DocumentosTipologia>(), new HashSet<string>(FirmaAsiento.CuentasRedondeoPorDefecto, StringComparer.Ordinal));
}

/// <summary>Una forma que se marca: lo que se guarda de ella en FormasAsientoRevisadas.</summary>
public sealed record FormaMarcable(string Clave, ProgramaAsiento Programa, string Tipologia, NivelComparacion Nivel, string Firma)
{
    public static FormaMarcable De(FormaAsiento f) => new(f.Clave, f.Programa, f.Tipologia, f.Nivel, f.TextoFirma);
}

/// <summary>Marca que se pone a una forma: revisada, para revisar o ninguna (quitar).</summary>
public enum MarcaForma { Ninguna, Revisada, ParaRevisar }

/// <summary>De dónde lee y dónde guarda el análisis por tipología; lo implementa <see cref="FuenteTipologiasAccess"/>.</summary>
public interface IFuenteTipologias
{
    /// <summary>Documentos de origen de los asientos de esos ejercicios (facturas, libro de IVA, líneas N43) y las cuentas de redondeo.</summary>
    Task<DatosOrigenTipologias> DocumentosAsync(string idSociedad, IReadOnlyList<int> idsSociedadEjercicio, CancellationToken cancelacion = default);

    /// <summary>Marcas guardadas de las formas de la sociedad.</summary>
    Task<IReadOnlyList<RevisionForma>> RevisionesAsync(string idSociedad, CancellationToken cancelacion = default);

    /// <summary>Pone (o quita, con <see cref="MarcaForma.Ninguna"/>) la marca de unas formas en una transacción.</summary>
    Task MarcarAsync(string idSociedad, IReadOnlyList<FormaMarcable> formas, MarcaForma marca, string operador, DateTime cuando, string? nota, CancellationToken cancelacion = default);
}

/// <summary>
/// El análisis por tipología sobre la BD (contabilidad/asientos/analisis-por-tipologia-de-asientos): un número fijo de consultas agrupadas
/// por ejercicio, sea cual sea el número de asientos (las facturas de compra y de venta enlazadas, sus líneas, el libro de IVA con sus
/// desgloses y las líneas N43), y la tabla FormasAsientoRevisadas (esquema 105). Si a la BD le falta alguna tabla, ese documento no se busca.
/// </summary>
public sealed class FuenteTipologiasAccess(IBaseDatos bd) : IFuenteTipologias
{
    public const string Tabla = "FormasAsientoRevisadas";

    public Task<DatosOrigenTipologias> DocumentosAsync(string idSociedad, IReadOnlyList<int> idsSociedadEjercicio, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            if (idsSociedadEjercicio.Count == 0) return DatosOrigenTipologias.Vacio;
            var esquema = s.LeerEsquema();
            var en = string.Join(", ", idsSociedadEjercicio.Select(i => i.ToString(CultureInfo.InvariantCulture)));
            var delPeriodo = $"a.IdSociedadEjercicio IN ({en})";

            // Actividad de IVA de cada centro de coste (con su deducción por fecha).
            var actividades = esquema.ExisteTabla("Actividades") && esquema.ExisteColumna("CentrosCoste", "IdActividad")
                ? await ActividadesAsync(s, idSociedad) : new Dictionary<int, ActividadIva>();

            var compras = new Dictionary<int, CompraTipologia>();
            if (esquema.ExisteTabla("FacturasCompra"))
                foreach (var columna in new[] { "IdAsientoContable", "IdAsientoAnulado" })
                {
                    if (!esquema.ExisteColumna("FacturasCompra", columna)) continue;
                    var anulacion = columna == "IdAsientoAnulado";
                    foreach (var (id, c) in await s.ConsultarAsync(
                                 "SELECT f.IdRegistro, f." + columna + " AS IdA, f.TipoOperacion, f.TipoProducto, f.InversionSujetoPasivo, f.PorcentajeRetencion, f.TipoRetencion, " +
                                 "f.ImporteRetencion, f.Suplido, f.ConceptoGasto, f.IdRegistroFacturaRectificada, f.IdCentroCoste, f.Fecha " +
                                 $"FROM FacturasCompra AS f INNER JOIN Asientos AS a ON f.{columna} = a.IdAsiento WHERE {delPeriodo}",
                                 f =>
                                 {
                                     var actividad = f.EnteroNulo("IdCentroCoste") is int cc && actividades.TryGetValue(cc, out var act) ? act : null;
                                     var fecha = f.FechaNula("Fecha") ?? DateTime.Today;
                                     return (f.Entero("IdA"), new CompraTipologia(f.Entero("IdRegistro"), Entero(f, "TipoOperacion") ?? 0, Entero(f, "TipoProducto"),
                                         Logico(f, "InversionSujetoPasivo"), Dec(f, "PorcentajeRetencion"), (byte?)Entero(f, "TipoRetencion"), Dec(f, "ImporteRetencion"),
                                         Dec(f, "Suplido"), f.Texto("ConceptoGasto")?.Trim(), f.EnteroNulo("IdRegistroFacturaRectificada") is not null, anulacion,
                                         actividad?.Nombre, actividad?.DeducibleEn(fecha)));
                                 }))
                        compras.TryAdd(id, c);
                }

            var ventas = new Dictionary<int, VentaTipologia>();
            if (esquema.ExisteTabla("Facturas"))
            {
                // Líneas de las facturas enlazadas: suplidos y actividad (la del primer centro con actividad).
                var lineas = new Dictionary<int, (bool Suplidos, string? Actividad)>();
                if (esquema.ExisteTabla("LineasFactura"))
                {
                    foreach (var columna in new[] { "IdAsientoContable", "IdAsientoAnulado" }.Where(c => esquema.ExisteColumna("Facturas", c)))
                        foreach (var (idFactura, suplido, centro) in await s.ConsultarAsync(
                                     "SELECT l.IdFactura, l.EsSuplido, l.IdCentroCoste FROM (LineasFactura AS l INNER JOIN Facturas AS f ON l.IdFactura = f.IdFactura) " +
                                     $"INNER JOIN Asientos AS a ON f.{columna} = a.IdAsiento WHERE {delPeriodo}",
                                     f => (f.Entero("IdFactura"), Logico(f, "EsSuplido"), f.EnteroNulo("IdCentroCoste"))))
                        {
                            var previa = lineas.GetValueOrDefault(idFactura);
                            var act = previa.Actividad ?? (centro is int cc && actividades.TryGetValue(cc, out var a) ? a.Nombre : null);
                            lineas[idFactura] = (previa.Suplidos || suplido, act);
                        }
                }
                foreach (var columna in new[] { "IdAsientoContable", "IdAsientoAnulado" })
                {
                    if (!esquema.ExisteColumna("Facturas", columna)) continue;
                    var anulacion = columna == "IdAsientoAnulado";
                    foreach (var (id, v) in await s.ConsultarAsync(
                                 "SELECT f.IdFactura, f." + columna + " AS IdA, f.TipoFactura, f.Retencion, f.IdFacturaRectificada " +
                                 $"FROM Facturas AS f INNER JOIN Asientos AS a ON f.{columna} = a.IdAsiento WHERE {delPeriodo}",
                                 f =>
                                 {
                                     var idFactura = f.Entero("IdFactura");
                                     var l = lineas.GetValueOrDefault(idFactura);
                                     return (f.Entero("IdA"), new VentaTipologia(idFactura, (f.Texto("TipoFactura") ?? "F1").Trim(), f.EnteroNulo("IdFacturaRectificada") is not null,
                                         anulacion, Dec(f, "Retencion"), l.Suplidos, l.Actividad));
                                 }))
                        ventas.TryAdd(id, v);
                }
            }

            var libros = new Dictionary<int, LibroIvaTipologia>();
            await LibroAsync(s, esquema, en, true, libros);
            await LibroAsync(s, esquema, en, false, libros);

            var n43 = new Dictionary<int, LineaN43Tipologia>();
            if (esquema.ExisteTabla("ContabilizacionesLineaExtracto") && esquema.ExisteTabla("LineasExtractoBancario") && esquema.ExisteTabla("ExtractosBancarios"))
            {
                var remesa = esquema.ExisteColumna("ExtractosBancarios", "IdLineaExtractoOrigen") ? "e.IdLineaExtractoOrigen" : "NULL";
                foreach (var (id, l) in await s.ConsultarAsync(
                             $"SELECT c.IdAsiento, l.IdLineaExtractoBancario, l.Sentido, l.ConceptoComun, {remesa} AS Origen " +
                             "FROM ((ContabilizacionesLineaExtracto AS c INNER JOIN Asientos AS a ON c.IdAsiento = a.IdAsiento) " +
                             "INNER JOIN LineasExtractoBancario AS l ON c.IdLineaExtractoBancario = l.IdLineaExtractoBancario) " +
                             $"INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario WHERE {delPeriodo}",
                             f => (f.Entero("IdAsiento"), new LineaN43Tipologia(f.Entero("IdLineaExtractoBancario"),
                                 (f.Texto("Sentido") ?? "H").Trim() is { Length: > 0 } se ? se[0] : 'H', f.Texto("ConceptoComun")?.Trim(), !f.EsNulo("Origen")))))
                    n43.TryAdd(id, l);
            }

            var documentos = new Dictionary<int, DocumentosTipologia>();
            foreach (var id in compras.Keys.Concat(ventas.Keys).Concat(libros.Keys).Concat(n43.Keys).Distinct())
                documentos[id] = new DocumentosTipologia(compras.GetValueOrDefault(id), ventas.GetValueOrDefault(id), libros.GetValueOrDefault(id), n43.GetValueOrDefault(id));
            return new DatosOrigenTipologias(documentos, await CuentasRedondeoAsync(s, esquema, idSociedad, en), await RetencionesSociosAsync(s, esquema, en));
        }, cancelacion);

    private static async Task<Dictionary<int, ActividadIva>> ActividadesAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT c.IdCentroCoste, c.IdCentroCostePadre, a.IdActividad, a.Codigo, a.Nombre, a.Deducible, a.Activa FROM CentrosCoste AS c " +
            "LEFT JOIN Actividades AS a ON c.IdActividad = a.IdActividad WHERE c.IdSociedad = ?",
            f => (Id: f.Entero("IdCentroCoste"), Padre: f.EnteroNulo("IdCentroCostePadre"), IdActividad: f.EnteroNulo("IdActividad"),
                Propia: f.Texto("Codigo") is { } codigo && Logico(f, "Activa")
                    ? new ActividadIva(codigo.Trim(), (f.Texto("Nombre") ?? codigo).Trim(), (byte)(Entero(f, "Deducible") ?? 2), null)
                    : null),
            idSociedad);
        var cambios = s.LeerEsquema().ExisteTabla("ActividadesDeduccion") ? await LectorActividadesIva.CambiosAsync(s, idSociedad) : new Dictionary<int, IReadOnlyList<CambioDeduccion>>();
        return new Dictionary<int, ActividadIva>(LectorActividadesIva.ResolverHerencia(filas.Select(f =>
            (f.Id, f.Padre, f.Propia is not null && f.IdActividad is int ia && cambios.TryGetValue(ia, out var l) ? f.Propia with { Cambios = l } : f.Propia))));
    }

    /// <summary>Libro de IVA soportado o repercutido de los asientos, con sus desgloses: tipos con cuota, exención, ISP y deducción.</summary>
    private static async Task LibroAsync(ISesionDatos s, EsquemaFisico esquema, string en, bool soportado, Dictionary<int, LibroIvaTipologia> destino)
    {
        var (tabla, desgloses, clave, cuota) = soportado
            ? ("IVASoportado", "DesglosesIVASoportado", "IdIVASoportado", "CuotaSoportada")
            : ("IVARepercutido", "DesglosesIVARepercutido", "IdIVARepercutido", "CuotaRepercutida");
        if (!esquema.ExisteTabla(tabla) || !esquema.ExisteTabla(desgloses)) return;
        var isp = soportado && esquema.ExisteColumna(tabla, "InversionSujetoPasivo") ? "r.InversionSujetoPasivo" : "False";
        var bien = soportado && esquema.ExisteColumna(tabla, "BienInversion") ? "r.BienInversion" : "False";
        var deducible = soportado ? "d.PorcentajeDeducible" : "NULL";
        var operacion = esquema.ExisteTabla("TiposOperacion") ? "t.Codigo" : "NULL";
        var desdeOperacion = esquema.ExisteTabla("TiposOperacion") ? $"(({tabla} AS r INNER JOIN Asientos AS a ON r.IdAsiento = a.IdAsiento) LEFT JOIN TiposOperacion AS t ON r.IdTipoOperacion = t.IdTipoOperacion)"
            : $"({tabla} AS r INNER JOIN Asientos AS a ON r.IdAsiento = a.IdAsiento)";
        var filas = await s.ConsultarAsync(
            $"SELECT r.IdAsiento, {isp} AS Isp, {bien} AS Bien, {operacion} AS Operacion, d.TipoIVA, d.{cuota} AS Cuota, d.CalificacionOperacion, d.CausaExencion, {deducible} AS Deducible " +
            $"FROM {desdeOperacion} LEFT JOIN {desgloses} AS d ON d.{clave} = r.{clave} WHERE a.IdSociedadEjercicio IN ({en})",
            f => (Id: f.Entero("IdAsiento"), Isp: Logico(f, "Isp"), Bien: Logico(f, "Bien"), Operacion: f.Texto("Operacion")?.Trim(),
                Tipo: f.EsNulo("TipoIVA") ? (decimal?)null : Dec(f, "TipoIVA"), Cuota: Dec(f, "Cuota"), Calificacion: (f.Texto("CalificacionOperacion") ?? "").Trim().ToUpperInvariant(),
                Exencion: f.Texto("CausaExencion")?.Trim(), Deducible: f.EsNulo("Deducible") ? (decimal?)null : Dec(f, "Deducible")));
        foreach (var g in filas.GroupBy(x => x.Id))
        {
            if (destino.ContainsKey(g.Key)) continue;
            var conCuota = g.Where(x => x.Tipo is not null && x.Cuota != 0m).ToList();
            var operacionCodigo = g.Select(x => x.Operacion).FirstOrDefault(o => o is { Length: > 0 });
            int? tipoOperacion = operacionCodigo is { Length: > 0 } oc && char.IsAsciiDigit(oc[^1]) ? oc[^1] - '0' : null;
            destino[g.Key] = new LibroIvaTipologia(soportado,
                conCuota.Select(x => x.Tipo!.Value).Distinct().Order().ToList(),
                g.Any(x => x.Calificacion.StartsWith('E') || !string.IsNullOrWhiteSpace(x.Exencion)),
                g.Any(x => x.Calificacion.StartsWith('N')),
                g.Any(x => x.Isp || x.Calificacion == "S2"),
                g.Any(x => x.Bien),
                soportado ? tipoOperacion : null,
                conCuota.Where(x => x.Deducible is not null).Select(x => x.Deducible).Min());
        }
    }

    /// <summary>Cuentas de redondeo configuradas en la sociedad o en sus ejercicios; sin ninguna, las de <see cref="FirmaAsiento.CuentasRedondeoPorDefecto"/>.</summary>
    private static async Task<IReadOnlySet<string>> CuentasRedondeoAsync(ISesionDatos s, EsquemaFisico esquema, string idSociedad, string en)
    {
        var r = new HashSet<string>(StringComparer.Ordinal);
        if (esquema.ExisteColumna("ConfiguracionesContables", "CuentaGastosRedondeo") && esquema.ExisteColumna("ConfiguracionesContables", "CuentaIngresosRedondeo"))
            foreach (var (g, i) in await s.ConsultarAsync("SELECT CuentaGastosRedondeo, CuentaIngresosRedondeo FROM ConfiguracionesContables WHERE IdSociedad = ?",
                         f => (f.Texto("CuentaGastosRedondeo"), f.Texto("CuentaIngresosRedondeo")), idSociedad))
                foreach (var c in new[] { g, i }) if (c?.Trim() is { Length: > 0 } t) r.Add(t);
        if (esquema.ExisteColumna("SociedadesEjercicios", "CuentaRedondeoGastos") && esquema.ExisteColumna("SociedadesEjercicios", "CuentaRedondeoIngresos"))
            foreach (var (g, i) in await s.ConsultarAsync($"SELECT CuentaRedondeoGastos, CuentaRedondeoIngresos FROM SociedadesEjercicios WHERE IdSociedadEjercicio IN ({en})",
                         f => (f.Texto("CuentaRedondeoGastos"), f.Texto("CuentaRedondeoIngresos"))))
                foreach (var c in new[] { g, i }) if (c?.Trim() is { Length: > 0 } t) r.Add(t);
        if (r.Count == 0) r.UnionWith(FirmaAsiento.CuentasRedondeoPorDefecto);
        return r;
    }

    /// <summary>
    /// Subcuentas 4751 de retención de dividendos de los socios en los ejercicios: las de su rol de socio (SociosSociedad.IdIdentidadRetencion)
    /// y las usadas en los repartos (RepartosDividendosSocios.CuentaRetencion).
    /// </summary>
    private static async Task<IReadOnlySet<string>> RetencionesSociosAsync(ISesionDatos s, EsquemaFisico esquema, string en)
    {
        var r = new HashSet<string>(StringComparer.Ordinal);
        if (esquema.ExisteColumna("SociosSociedad", "IdIdentidadRetencion") && esquema.ExisteColumna("CuentasContables", "IdIdentidadContable"))
            foreach (var c in await s.ConsultarAsync("SELECT DISTINCT c.Codigo FROM SociosSociedad AS so INNER JOIN CuentasContables AS c ON so.IdIdentidadRetencion = c.IdIdentidadContable " +
                         $"WHERE c.IdSociedadEjercicio IN ({en})", f => f.Texto("Codigo")))
                if (c?.Trim() is { Length: > 0 } t) r.Add(t);
        if (esquema.ExisteColumna("RepartosDividendosSocios", "CuentaRetencion") && esquema.ExisteColumna("RepartosDividendos", "IdSociedadEjercicio"))
            foreach (var c in await s.ConsultarAsync("SELECT DISTINCT rs.CuentaRetencion FROM RepartosDividendosSocios AS rs INNER JOIN RepartosDividendos AS rd " +
                         $"ON rs.IdRepartoDividendos = rd.IdRepartoDividendos WHERE rd.IdSociedadEjercicio IN ({en})", f => f.Texto("CuentaRetencion")))
                if (c?.Trim() is { Length: > 0 } t) r.Add(t);
        return r;
    }

    public Task<IReadOnlyList<RevisionForma>> RevisionesAsync(string idSociedad, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            if (!s.LeerEsquema().ExisteTabla(Tabla)) return (IReadOnlyList<RevisionForma>)[];
            return await s.ConsultarAsync(
                $"SELECT ClaveForma, Programa, Tipologia, Nivel, Firma, Estado, Operador, FechaHora, Nota FROM {Tabla} WHERE IdSociedad = ?",
                f => new RevisionForma((f.Texto("ClaveForma") ?? "").Trim(),
                    string.Equals((f.Texto("Programa") ?? "").Trim(), "ContaSol", StringComparison.OrdinalIgnoreCase) ? ProgramaAsiento.ContaSol : ProgramaAsiento.ProConta,
                    (f.Texto("Tipologia") ?? "").Trim(), TextoTipologias.NivelDeCodigo(f.Texto("Nivel")), f.Texto("Firma") ?? "",
                    string.Equals((f.Texto("Estado") ?? "").Trim(), EstadoRevisada, StringComparison.Ordinal),
                    (f.Texto("Operador") ?? "").Trim(), f.Fecha("FechaHora"), f.Texto("Nota")?.Trim() is { Length: > 0 } n ? n : null),
                idSociedad);
        }, cancelacion);

    public const string EstadoRevisada = "REVISADA";
    public const string EstadoParaRevisar = "PARA_REVISAR";
    public const int LongitudTipologia = 200;
    public const int LongitudNota = 255;

    public Task MarcarAsync(string idSociedad, IReadOnlyList<FormaMarcable> formas, MarcaForma marca, string operador, DateTime cuando, string? nota, CancellationToken cancelacion = default) =>
        bd.EnTransaccionAsync(async s =>
        {
            foreach (var f in formas)
            {
                await s.EjecutarAsync($"DELETE FROM {Tabla} WHERE IdSociedad = ? AND ClaveForma = ?", idSociedad, f.Clave);
                if (marca == MarcaForma.Ninguna) continue;
                await s.EjecutarAsync(
                    $"INSERT INTO {Tabla} (IdSociedad, ClaveForma, Programa, Tipologia, Nivel, Firma, Estado, Operador, FechaHora, Nota) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    idSociedad, f.Clave, TextoTipologias.Programa(f.Programa), Recortar(f.Tipologia, LongitudTipologia), TextoTipologias.CodigoNivel(f.Nivel), f.Firma,
                    marca == MarcaForma.Revisada ? EstadoRevisada : EstadoParaRevisar, Recortar(operador, 100), cuando,
                    marca == MarcaForma.ParaRevisar && !string.IsNullOrWhiteSpace(nota) ? Recortar(nota.Trim(), LongitudNota) : null);
            }
            return true;
        }, cancelacion);

    private static string Recortar(string texto, int longitud) => texto.Length <= longitud ? texto : texto[..longitud];

    private static decimal Dec(IFilaDatos f, string campo) => f.EsNulo(campo) ? 0m : Convert.ToDecimal(f.Valor(campo), CultureInfo.InvariantCulture);
    private static int? Entero(IFilaDatos f, string campo) => f.EsNulo(campo) ? null : Convert.ToInt32(f.Valor(campo), CultureInfo.InvariantCulture);
    private static bool Logico(IFilaDatos f, string campo) => !f.EsNulo(campo) && Convert.ToBoolean(f.Valor(campo), CultureInfo.InvariantCulture);
}
