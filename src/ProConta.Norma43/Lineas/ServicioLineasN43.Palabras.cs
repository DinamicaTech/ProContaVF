using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Lineas;

/// <summary>
/// Líneas en que encaja una palabra clave (norma43/asignacion-cuentas/guardar-y-aplicar): para avisar al guardarla de a cuántas afectaría y
/// detectar reglas demasiado amplias. Una línea aparcada en la 555 de pendientes cuenta como sin cuenta, como en el motor.
/// </summary>
/// <param name="SinCuenta">Sin cuenta (ni asiento) o aparcadas en la 555: «A todas las pendientes» les pondría la cuenta si esta palabra gana.</param>
/// <param name="ConEsta">Con la cuenta que puso esta palabra clave o con su misma cuenta.</param>
/// <param name="ConOtra">Con otra cuenta (puesta a mano, por otra palabra clave, por un traspaso o por el ERP): no cambian.</param>
public sealed record EncajePalabraN43(IReadOnlyList<int> SinCuenta, IReadOnlyList<int> ConEsta, IReadOnlyList<int> ConOtra)
{
    public static readonly EncajePalabraN43 Ninguno = new([], [], []);

    public int Total => SinCuenta.Count + ConEsta.Count + ConOtra.Count;

    /// <summary>Todas, en el orden sin cuenta, con esta y con otra.</summary>
    public IReadOnlyList<int> Todas => [.. SinCuenta, .. ConEsta, .. ConOtra];

    /// <summary>Resumen para el operador.</summary>
    public string Texto => Total == 0
        ? "Ahora no encaja con ninguna línea importada."
        : $"Encaja con {Plural(Total, "línea", "líneas")}: {SinCuenta.Count} sin cuenta, que la tomarían al aplicarla; " +
          $"{ConOtra.Count} con otra cuenta, que no cambian; {ConEsta.Count} ya con esta.";

    private static string Plural(int n, string uno, string varios) => $"{n.ToString("N0", CultureInfo.GetCultureInfo("es-ES"))} {(n == 1 ? uno : varios)}";
}

public sealed partial class ServicioLineasN43
{
    /// <summary>Palabras clave activas de la sociedad con el código y el nombre de su cuenta y cuántas líneas asignaron.</summary>
    public Task<IReadOnlyList<PalabraClaveLineaN43>> PalabrasSociedadAsync(string idSociedad) => PalabrasAsync(idSociedad);

    /// <summary>
    /// Líneas de la sociedad (sin las de lotes revertidos) en que encaja la palabra clave por su texto, su banco y su sentido, repartidas
    /// según su cuenta de ahora. No dice cuál ganaría si encajan varias: eso lo decide el motor al aplicar.
    /// </summary>
    public Task<EncajePalabraN43> EncajesAsync(string idSociedad, int idPalabra) => bd.EjecutarAsync(async s =>
    {
        var palabra = await s.ConsultarPrimeroAsync(
            "SELECT IdPalabraClaveBancaria, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial FROM PalabrasClaveBancarias " +
            "WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?",
            f => new PalabraClaveN43(f.Entero("IdPalabraClaveBancaria"), ConsultaLineasN43.Limpio(f.Texto("Entidad")), ConsultaLineasN43.Limpio(f.Texto("Sentido")),
                f.Texto("PalabraClave") ?? "", ConsultaLineasN43.Limpio(f.Texto("PalabraClave2")), f.EnteroNulo("IdIdentidadContable"), f.EnteroNulo("Especial")),
            idPalabra, idSociedad);
        if (palabra is null) return EncajePalabraN43.Ninguno;

        var lineas = (await s.ConsultarAsync(
                "SELECT l.IdLineaExtractoBancario, e.Entidad, l.Sentido, l.Importe, l.ConceptoCompleto, l.Documento, l.Referencia1, l.Referencia2 " +
                "FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
                "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
                "WHERE lo.IdSociedad = ? AND lo.Estado <> ? ORDER BY l.IdLineaExtractoBancario",
                f => new LineaN43ParaAsignar(f.Entero("IdLineaExtractoBancario"), f.Texto("Entidad") ?? "", f.Texto("Sentido") ?? "", f.Decimal("Importe"),
                    f.Texto("ConceptoCompleto"), f.Texto("Documento"), f.Texto("Referencia1"), f.Texto("Referencia2")),
                idSociedad, ServicioImportacionN43.EstadoRevertido))
            .Where(l => ReglasPalabrasClave.Encaja(palabra, l)).Select(l => l.IdLinea).ToList();
        if (lineas.Count == 0) return EncajePalabraN43.Ninguno;

        var vivas = new Dictionary<int, List<(int? Identidad, int? Palabra, string? Origen)>>();
        var conAsiento = new HashSet<int>();
        foreach (var bloque in lineas.Chunk(300))
        {
            var lista = ConsultaLineasN43.Lista(bloque);
            foreach (var i in await s.ConsultarAsync(
                         "SELECT IdLineaExtractoBancario, IdIdentidadContable, IdPalabraClaveBancaria, Origen FROM ImputacionesLineaExtractoBancario " +
                         $"WHERE Estado <> 'DESCARTADA' AND IdLineaExtractoBancario IN ({lista})",
                         f => (Linea: f.Entero("IdLineaExtractoBancario"), Identidad: f.EnteroNulo("IdIdentidadContable"), Palabra: f.EnteroNulo("IdPalabraClaveBancaria"),
                             Origen: f.Texto("Origen"))))
            {
                if (!vivas.TryGetValue(i.Linea, out var l)) vivas[i.Linea] = l = [];
                l.Add((i.Identidad, i.Palabra, i.Origen));
            }
            conAsiento.UnionWith(await s.ConsultarAsync(
                $"SELECT DISTINCT IdLineaExtractoBancario FROM ContabilizacionesLineaExtracto WHERE Estado <> 'ANULADA' AND IdLineaExtractoBancario IN ({lista})",
                f => f.Entero("IdLineaExtractoBancario")));
        }

        List<int> sin = [], esta = [], otra = [];
        foreach (var id in lineas)
        {
            var v = vivas.GetValueOrDefault(id) ?? [];
            if (v.Any(x => x.Origen == CuentaPendientesN43.Origen) || (v.Count == 0 && !conAsiento.Contains(id))) sin.Add(id);
            else if (v.Count > 0 && v.All(x => x.Palabra == palabra.Id || (palabra.IdIdentidadContable is int c && x.Identidad == c))) esta.Add(id);
            else otra.Add(id);
        }
        return new EncajePalabraN43(sin, esta, otra);
    });

    /// <summary>Líneas cuya cuenta puso esta palabra clave y la conservan (imputación viva con origen palabra clave), de lotes no revertidos.</summary>
    public Task<IReadOnlyList<int>> LineasDePalabraAsync(string idSociedad, int idPalabra) => bd.EjecutarAsync(s => s.ConsultarAsync(
        "SELECT DISTINCT i.IdLineaExtractoBancario FROM ((ImputacionesLineaExtractoBancario AS i " +
        "INNER JOIN LineasExtractoBancario AS l ON i.IdLineaExtractoBancario = l.IdLineaExtractoBancario) " +
        "INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
        "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
        "WHERE i.IdPalabraClaveBancaria = ? AND i.Origen = ? AND i.Estado <> 'DESCARTADA' AND lo.IdSociedad = ? AND lo.Estado <> ?",
        f => f.Entero("IdLineaExtractoBancario"), idPalabra, AsignadorCuentasN43.Origen, idSociedad, ServicioImportacionN43.EstadoRevertido));

    /// <summary>
    /// Por qué no se podría cambiar la cuenta de cada línea (solo las que no se pueden): las mismas comprobaciones que «Asignar cuenta…», para
    /// enseñarlas en la lista previa antes de aplicar.
    /// </summary>
    /// <param name="idPalabra">La palabra clave cuya cuenta se va a poner, para saber si el asiento del ERP de una línea se puede sustituir.</param>
    public async Task<IReadOnlyDictionary<int, Error>> BloqueosAsync(string idSociedad, IReadOnlyCollection<int> ids, int? idPalabra = null)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0) return new Dictionary<int, Error>();
        return await bd.EjecutarAsync<IReadOnlyDictionary<int, Error>>(async s =>
        {
            var lineas = await LeerAsync(s, idSociedad, ids);
            var erp = await SustituiblesErpAsync(s, lineas.Values);
            var identidad = idPalabra is int ip && await s.EscalarAsync("SELECT IdIdentidadContable FROM PalabrasClaveBancarias WHERE IdPalabraClaveBancaria = ?", ip) is { } v and not DBNull
                ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : (int?)null;
            var r = new Dictionary<int, Error>();
            foreach (var id in ids.Distinct())
                if (!lineas.TryGetValue(id, out var l)) r[id] = NoExiste(id);
                else if (Bloqueo(l, erp.ContainsKey(id)) is { } e) r[id] = e;
                else if (erp.TryGetValue(id, out var a) && identidad is int idi && await CodigoAsync(s, l.IdSociedadEjercicio ?? 0, idi) is { } codigo
                         && ErrorErp(l, a, codigo) is { } ef) r[id] = ef;
            return r;
        });
    }

    /// <summary>
    /// «Aplicar a todas» tras cambiar la cuenta de una palabra clave: pone su cuenta de ahora a las líneas indicadas (las que asignó), con
    /// origen palabra clave y su Id, con las mismas reglas que «Asignar cuenta…». Las contabilizadas por ProContaVF salen en
    /// <see cref="ResultadoLineasN43.Recontabilizar"/> para regenerar su asiento.
    /// </summary>
    public async Task<ResultadoLineasN43> AplicarCuentaDePalabraAsync(string idSociedad, int idPalabra, IReadOnlyCollection<int> ids, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var identidad = await bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT IdIdentidadContable FROM PalabrasClaveBancarias WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?", idPalabra, idSociedad));
        if (identidad is null or DBNull)
            return ResultadoLineasN43.Fallo(ids, new Error("PalabrasClave.SinCuenta", "La palabra clave no tiene cuenta.", null,
                "Sin cuenta no hay nada que poner a sus líneas.", "Corrige la palabra clave y elige su cuenta con «Elegir cuenta…»."));
        var id = Convert.ToInt32(identidad, CultureInfo.InvariantCulture);
        return await AsignarAsync(idSociedad, ids, _ => (id, (string?)null), AsignadorCuentasN43.Origen, actor, idPalabra);
    }

    /// <summary>
    /// «A esta línea» con una línea que ya tiene cuenta o asiento: vuelve a elegir su palabra clave con las de ahora y, si la que gana tiene
    /// cuenta, se la pone (aunque la cuenta la hubiera puesto otra cosa: lo pide el operador para esta línea). Devuelve el resultado y el
    /// texto para el operador.
    /// </summary>
    public async Task<(ResultadoLineasN43 Resultado, string Texto)> AplicarPalabraALineaAsync(string idSociedad, LineaN43 linea, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(linea);
        var palabras = await bd.EjecutarAsync(s => AsignadorCuentasN43.PalabrasAsync(s, idSociedad));
        var eleccion = ReglasPalabrasClave.Elegir(ParaAsignar(linea), palabras);
        var vacio = new ResultadoLineasN43([], new Dictionary<int, Error>(), []);
        if (eleccion.Resultado == ResultadoBusqueda.Ambigua)
            return (vacio, $"No cambio la línea: encajan {eleccion.Empatadas.Count} palabras clave igual de concretas con cuentas distintas. Corrige o borra una de ellas.");
        if (eleccion.Palabra is not { } p) return (vacio, "Ninguna palabra clave activa encaja con esta línea: no cambia.");
        if (p.IdIdentidadContable is not int cuenta) return (vacio, $"La palabra clave «{p.PalabraClave}» no lleva cuenta: la línea no cambia.");
        var r = await AsignarAsync(idSociedad, [linea.Id], _ => (cuenta, (string?)null), AsignadorCuentasN43.Origen, actor, p.Id);
        return (r, r.Hechas.Count == 1 ? $"La línea toma la cuenta de la palabra clave «{p.PalabraClave}»" : "La línea no ha cambiado");
    }
}
