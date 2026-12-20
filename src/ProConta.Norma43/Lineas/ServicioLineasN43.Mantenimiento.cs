using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Similares;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Lineas;

/// <summary>Conceptos parecidos de las líneas que asignó una palabra clave (norma43/asignacion-cuentas/mantenimiento).</summary>
/// <param name="Concepto">Uno de los conceptos del grupo, tal como lo da el banco.</param>
/// <param name="Lineas">Líneas del grupo.</param>
/// <param name="SeSale">Se parece poco al concepto más habitual de la palabra clave (menos del 50 %).</param>
public sealed record GrupoConceptoN43(string Concepto, int Lineas, bool SeSale);

/// <summary>Variabilidad de los conceptos de una palabra clave: el porcentaje (null sin líneas) y los conceptos agrupados, del más habitual al menos.</summary>
public sealed record VariabilidadPalabraN43(int? Porcentaje, IReadOnlyList<GrupoConceptoN43> Grupos);

/// <summary>
/// Una palabra clave en la pantalla de mantenimiento (norma43/asignacion-cuentas/mantenimiento): su regla, su cuenta y lo que hace con las
/// líneas importadas de la sociedad (sin las de lotes revertidos).
/// </summary>
/// <param name="Asignadas">Líneas cuya cuenta puso y conservan (imputación viva con origen palabra clave).</param>
/// <param name="Encaje">Líneas en que encaja hoy, repartidas según su cuenta (como al guardarla).</param>
/// <param name="SeSolapaCon">Otras palabras activas igual de concretas que encajan en las mismas líneas con otra cuenta: el motor deja esas líneas sin asignar.</param>
/// <param name="LineasAmbiguas">Líneas en que se solapa con otra.</param>
public sealed record ResumenPalabraN43(int Id, string? Entidad, string? Sentido, string PalabraClave, string? PalabraClave2, int? IdIdentidadContable,
    string? Cuenta, string? NombreCuenta, int? Especial, bool Activa, IReadOnlyList<int> Asignadas, EncajePalabraN43 Encaje, VariabilidadPalabraN43 Variabilidad,
    DateTime? UltimoUso, IReadOnlyList<string> SeSolapaCon, int LineasAmbiguas, DateTime? RevisadaEl = null, string? RevisadaPor = null)
{
    /// <summary>El operador la dio por buena: sus avisos no salen como incidencia (mantenimiento 2026-12-08).</summary>
    public bool Revisada => RevisadaEl is not null;

    public bool EsRemesa => Especial == ReglasPalabrasClave.EspecialRemesa;
    public bool EsDevolucion => Especial == ReglasPalabrasClave.EspecialDevolucion;

    /// <summary>«AIRBNB» o «REMESA» y «RECIBOS».</summary>
    public string Texto => PalabraClave2 is { Length: > 0 } p2 ? $"«{PalabraClave}» y «{p2}»" : $"«{PalabraClave}»";

    public PalabraClaveN43 Regla => new(Id, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial);
}

/// <summary>
/// Cálculo de la variabilidad de una palabra clave (norma43/asignacion-cuentas/mantenimiento, Q5 a): los conceptos de sus líneas se agrupan
/// por sus palabras significativas (las de «Movimientos similares», sin cifras ni abreviaturas cortas) y se comparan con el grupo más
/// habitual. La variabilidad es 100 menos la similitud media de cada línea con ese grupo: 0 % si todas dicen lo mismo.
/// </summary>
public static class VariabilidadN43
{
    /// <summary>Desde este porcentaje la palabra clave se marca para revisar (propietario 2026-12-07 11:46).</summary>
    public const int Umbral = 40;

    /// <summary>Un grupo se sale del patrón si se parece menos que esto al más habitual.</summary>
    public const int MinimoPatron = ReglasSimilaresN43.MinimoAvance;

    public static VariabilidadPalabraN43 Calcular(IEnumerable<string?> conceptos)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        var grupos = conceptos
            .Select(c => (Concepto: (c ?? "").Trim(), Palabras: ReglasSimilaresN43.Palabras(c)))
            .GroupBy(x => string.Join(" ", x.Palabras), StringComparer.Ordinal)
            .Select(g => (Palabras: g.First().Palabras, Concepto: g.GroupBy(x => x.Concepto).OrderByDescending(x => x.Count()).First().Key, Lineas: g.Count()))
            .OrderByDescending(g => g.Lineas).ThenBy(g => g.Concepto, StringComparer.Ordinal)
            .ToList();
        if (grupos.Count == 0) return new VariabilidadPalabraN43(null, []);
        var patron = grupos[0].Palabras;
        var similitudes = grupos.Select(g => g.Palabras.Count == 0 && patron.Count == 0 ? 100 : ReglasSimilaresN43.Similitud(g.Palabras, patron)).ToList();
        var total = grupos.Sum(g => g.Lineas);
        var media = grupos.Select((g, i) => (decimal)similitudes[i] * g.Lineas).Sum() / total;
        var porcentaje = (int)Math.Round(100m - media, MidpointRounding.AwayFromZero);
        return new VariabilidadPalabraN43(Math.Clamp(porcentaje, 0, 100),
            grupos.Select((g, i) => new GrupoConceptoN43(g.Concepto.Length > 0 ? g.Concepto : "(sin concepto)", g.Lineas, i > 0 && similitudes[i] < MinimoPatron)).ToList());
    }
}

/// <summary>
/// Lo que hace falta de las líneas de la sociedad para saber con cuáles encaja una palabra clave y qué cuenta tienen: se lee una vez y sirve
/// para el resumen de todas las palabras y para el recuento en vivo al corregir una.
/// </summary>
public sealed class InstantaneaLineasN43
{
    private readonly IReadOnlyList<(LineaN43ParaAsignar Linea, DateTime Fecha)> _lineas;
    private readonly Dictionary<int, List<(int? Identidad, int? Palabra, string? Origen)>> _vivas;
    private readonly HashSet<int> _conAsiento;
    private readonly Dictionary<int, (LineaN43ParaAsignar Linea, DateTime Fecha)> _porId;

    private InstantaneaLineasN43(IReadOnlyList<(LineaN43ParaAsignar, DateTime)> lineas, Dictionary<int, List<(int?, int?, string?)>> vivas, HashSet<int> conAsiento)
    {
        _lineas = lineas;
        _vivas = vivas;
        _conAsiento = conAsiento;
        _porId = lineas.ToDictionary(l => l.Item1.IdLinea);
    }

    public int Total => _lineas.Count;

    internal IEnumerable<LineaN43ParaAsignar> Lineas => _lineas.Select(l => l.Linea);

    /// <summary>Líneas en que encaja la palabra (por su texto, su banco y su sentido), repartidas según su cuenta de ahora.</summary>
    public EncajePalabraN43 Encajes(PalabraClaveN43 palabra)
    {
        ArgumentNullException.ThrowIfNull(palabra);
        List<int> sin = [], esta = [], otra = [];
        foreach (var (l, _) in _lineas)
            if (ReglasPalabrasClave.Encaja(palabra, l)) Clasificar(l.IdLinea, palabra, sin, esta, otra);
        return sin.Count + esta.Count + otra.Count == 0 ? EncajePalabraN43.Ninguno : new EncajePalabraN43(sin, esta, otra);
    }

    /// <summary>Una línea aparcada en la 555 o sin cuenta ni asiento, sin cuenta; con la que puso esta palabra o su misma cuenta, con esta; si no, con otra.</summary>
    internal void Clasificar(int id, PalabraClaveN43 palabra, List<int> sin, List<int> esta, List<int> otra)
    {
        var v = _vivas.GetValueOrDefault(id) ?? [];
        if (v.Any(x => x.Origen == CuentaPendientesN43.Origen) || (v.Count == 0 && !_conAsiento.Contains(id))) sin.Add(id);
        else if (v.Count > 0 && v.All(x => x.Palabra == palabra.Id || (palabra.IdIdentidadContable is int c && x.Identidad == c))) esta.Add(id);
        else otra.Add(id);
    }

    /// <summary>Líneas cuya cuenta puso la palabra y la conservan (imputación viva con origen palabra clave).</summary>
    public IReadOnlyList<int> Asignadas(int idPalabra) =>
        _lineas.Where(l => _vivas.TryGetValue(l.Linea.IdLinea, out var v) && v.Any(x => x.Palabra == idPalabra && x.Origen == AsignadorCuentasN43.Origen))
            .Select(l => l.Linea.IdLinea).ToList();

    internal string? Concepto(int id) => _porId.TryGetValue(id, out var l) ? l.Linea.ConceptoCompleto : null;

    internal DateTime? Fecha(int id) => _porId.TryGetValue(id, out var l) ? l.Fecha : null;

    internal static async Task<InstantaneaLineasN43> LeerAsync(ISesionDatos s, string idSociedad)
    {
        var lineas = await s.ConsultarAsync(
            "SELECT l.IdLineaExtractoBancario, e.Entidad, l.Sentido, l.Importe, l.ConceptoCompleto, l.Documento, l.Referencia1, l.Referencia2, l.FechaOperacion " +
            "FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
            "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
            "WHERE lo.IdSociedad = ? AND lo.Estado <> ? ORDER BY l.IdLineaExtractoBancario",
            f => (new LineaN43ParaAsignar(f.Entero("IdLineaExtractoBancario"), f.Texto("Entidad") ?? "", f.Texto("Sentido") ?? "", f.Decimal("Importe"),
                f.Texto("ConceptoCompleto"), f.Texto("Documento"), f.Texto("Referencia1"), f.Texto("Referencia2")), f.Fecha("FechaOperacion")),
            idSociedad, ServicioImportacionN43.EstadoRevertido);
        var vivas = new Dictionary<int, List<(int?, int?, string?)>>();
        foreach (var i in await s.ConsultarAsync(
                     "SELECT i.IdLineaExtractoBancario, i.IdIdentidadContable, i.IdPalabraClaveBancaria, i.Origen FROM ((ImputacionesLineaExtractoBancario AS i " +
                     "INNER JOIN LineasExtractoBancario AS l ON i.IdLineaExtractoBancario = l.IdLineaExtractoBancario) " +
                     "INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
                     "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
                     "WHERE i.Estado <> 'DESCARTADA' AND lo.IdSociedad = ?",
                     f => (Linea: f.Entero("IdLineaExtractoBancario"), Identidad: f.EnteroNulo("IdIdentidadContable"), Palabra: f.EnteroNulo("IdPalabraClaveBancaria"),
                         Origen: f.Texto("Origen")), idSociedad))
        {
            if (!vivas.TryGetValue(i.Linea, out var l)) vivas[i.Linea] = l = [];
            l.Add((i.Identidad, i.Palabra, i.Origen));
        }
        var conAsiento = (await s.ConsultarAsync(
                "SELECT DISTINCT c.IdLineaExtractoBancario FROM ((ContabilizacionesLineaExtracto AS c " +
                "INNER JOIN LineasExtractoBancario AS l ON c.IdLineaExtractoBancario = l.IdLineaExtractoBancario) " +
                "INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
                "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
                "WHERE c.Estado <> 'ANULADA' AND lo.IdSociedad = ?", f => f.Entero("IdLineaExtractoBancario"), idSociedad))
            .ToHashSet();
        return new InstantaneaLineasN43(lineas, vivas, conAsiento);
    }
}

public sealed partial class ServicioLineasN43
{
    /// <summary>Una palabra clave guardada, activa o no, con el código y el nombre de su cuenta (los del último ejercicio en que existe).</summary>
    internal sealed record PalabraGuardadaN43(PalabraClaveN43 Regla, bool Activa, string? Cuenta, string? NombreCuenta, DateTime? RevisadaEl = null, string? RevisadaPor = null);

    internal static async Task<IReadOnlyList<PalabraGuardadaN43>> LeerPalabrasAsync(ISesionDatos s, string idSociedad, int? idPalabra = null)
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdPalabraClaveBancaria, Entidad, Sentido, PalabraClave, PalabraClave2, IdIdentidadContable, Especial, Activa, RevisadaEl, RevisadaPor FROM PalabrasClaveBancarias " +
            "WHERE IdSociedad = ?" + (idPalabra is null ? "" : " AND IdPalabraClaveBancaria = ?") + " ORDER BY IdPalabraClaveBancaria",
            f => (Regla: new PalabraClaveN43(f.Entero("IdPalabraClaveBancaria"), ConsultaLineasN43.Limpio(f.Texto("Entidad")), ConsultaLineasN43.Limpio(f.Texto("Sentido")),
                    f.Texto("PalabraClave") ?? "", ConsultaLineasN43.Limpio(f.Texto("PalabraClave2")), f.EnteroNulo("IdIdentidadContable"), f.EnteroNulo("Especial")),
                Activa: !f.EsNulo("Activa") && f.Logico("Activa"), RevisadaEl: f.FechaNula("RevisadaEl"), RevisadaPor: ConsultaLineasN43.Limpio(f.Texto("RevisadaPor"))),
            idPalabra is int id ? [idSociedad, id] : [idSociedad]);
        var cuentas = new Dictionary<int, (string Codigo, string Nombre)?>();
        var r = new List<PalabraGuardadaN43>();
        foreach (var p in filas)
        {
            (string Codigo, string Nombre)? c = null;
            if (p.Regla.IdIdentidadContable is int i && !cuentas.TryGetValue(i, out c))
                cuentas[i] = c = await s.ConsultarPrimeroAsync(
                    "SELECT TOP 1 Codigo, Nombre FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC",
                    f => ((string Codigo, string Nombre)?)((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), i);
            r.Add(new PalabraGuardadaN43(p.Regla, p.Activa, c?.Codigo, c?.Nombre, p.RevisadaEl, p.RevisadaPor));
        }
        return r;
    }

    /// <summary>Lee las líneas de la sociedad para contar en vivo con cuántas encaja una palabra clave mientras se corrige.</summary>
    public Task<InstantaneaLineasN43> InstantaneaAsync(string idSociedad) => bd.EjecutarAsync(s => InstantaneaLineasN43.LeerAsync(s, idSociedad));

    /// <summary>
    /// Todas las palabras clave de la sociedad, activas y desactivadas, para la pantalla de mantenimiento (norma43/asignacion-cuentas/mantenimiento):
    /// líneas asignadas, en qué líneas encaja, variabilidad de sus conceptos, último uso y con qué otras se solapa.
    /// </summary>
    public Task<IReadOnlyList<ResumenPalabraN43>> ResumenPalabrasAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyList<ResumenPalabraN43>>(async s =>
    {
        var palabras = await LeerPalabrasAsync(s, idSociedad);
        var inst = await InstantaneaLineasN43.LeerAsync(s, idSociedad);
        var activas = palabras.Where(p => p.Activa).Select(p => p.Regla).ToList();

        // Una pasada por las líneas: con qué palabras encaja cada una (para el reparto) y si el motor se encuentra un empate con cuentas distintas.
        var encajes = palabras.ToDictionary(p => p.Regla.Id, _ => (Sin: new List<int>(), Esta: new List<int>(), Otra: new List<int>()));
        var solapes = activas.ToDictionary(p => p.Id, _ => (Con: new HashSet<int>(), Lineas: 0));
        foreach (var l in inst.Lineas)
        {
            var candidatas = new List<PalabraClaveN43>();
            foreach (var p in palabras)
            {
                if (!ReglasPalabrasClave.Encaja(p.Regla, l)) continue;
                var e = encajes[p.Regla.Id];
                inst.Clasificar(l.IdLinea, p.Regla, e.Sin, e.Esta, e.Otra);
                if (p.Activa) candidatas.Add(p.Regla);
            }
            if (candidatas.Count < 2) continue;
            var eleccion = ReglasPalabrasClave.Elegir(l, candidatas);
            if (eleccion.Resultado != ResultadoBusqueda.Ambigua) continue;
            foreach (var a in eleccion.Empatadas)
            {
                var x = solapes[a.Id];
                foreach (var b in eleccion.Empatadas.Where(b => b.Id != a.Id && b.IdIdentidadContable != a.IdIdentidadContable)) x.Con.Add(b.Id);
                solapes[a.Id] = (x.Con, x.Lineas + 1);
            }
        }

        var textos = palabras.ToDictionary(p => p.Regla.Id, p => p.Regla.PalabraClave2 is { Length: > 0 } p2 ? $"«{p.Regla.PalabraClave}» y «{p2}»" : $"«{p.Regla.PalabraClave}»");
        return palabras.Select(p =>
        {
            var asignadas = inst.Asignadas(p.Regla.Id);
            var e = encajes[p.Regla.Id];
            var solape = solapes.TryGetValue(p.Regla.Id, out var x) ? x : (Con: new HashSet<int>(), Lineas: 0);
            return new ResumenPalabraN43(p.Regla.Id, p.Regla.Entidad, p.Regla.Sentido, p.Regla.PalabraClave, p.Regla.PalabraClave2, p.Regla.IdIdentidadContable,
                p.Cuenta, p.NombreCuenta, p.Regla.Especial, p.Activa, asignadas,
                e.Sin.Count + e.Esta.Count + e.Otra.Count == 0 ? EncajePalabraN43.Ninguno : new EncajePalabraN43(e.Sin, e.Esta, e.Otra),
                VariabilidadN43.Calcular(asignadas.Select(inst.Concepto)),
                asignadas.Select(inst.Fecha).Max(),
                solape.Con.Select(i => textos[i]).OrderBy(t => t, StringComparer.Ordinal).ToList(), solape.Lineas, p.RevisadaEl, p.RevisadaPor);
        }).ToList();
    });

    /// <summary>
    /// Activa o desactiva palabras clave. Desactivada no asigna nada nuevo; las líneas que asignó conservan su cuenta. Devuelve el texto para
    /// el operador.
    /// </summary>
    public Task<Resultado<string>> ActivarPalabrasAsync(string idSociedad, IReadOnlyCollection<int> ids, bool activa) => bd.EnTransaccionAsync(async s =>
    {
        ArgumentNullException.ThrowIfNull(ids);
        var n = 0;
        foreach (var id in ids.Distinct())
            n += await s.EjecutarAsync("UPDATE PalabrasClaveBancarias SET Activa = ? WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?", activa, id, idSociedad);
        if (n == 0)
            return Resultado<string>.Fallo(new Error("PalabrasClave.NoExiste", "La palabra clave ya no existe.", null, "Se ha borrado desde otro puesto.", "Actualiza la lista (F5)."));
        var cuantas = n == 1 ? "Palabra clave" : $"{n} palabras clave";
        return Resultado<string>.Correcto(activa
            ? $"{cuantas} {(n == 1 ? "activada" : "activadas")}: vuelve a asignar cuenta a las líneas en que encaje."
            : $"{cuantas} {(n == 1 ? "desactivada" : "desactivadas")}: ya no asigna nada nuevo y las líneas que asignó conservan su cuenta.");
    });

    /// <summary>
    /// Marca o desmarca palabras clave como revisadas: el operador las da por buenas y sus avisos (variabilidad alta, solape, sin usar)
    /// dejan de salir como incidencia (norma43/asignacion-cuentas/mantenimiento 2026-12-08). Corregir la palabra quita la marca.
    /// </summary>
    public Task<Resultado<string>> MarcarRevisadasAsync(string idSociedad, IReadOnlyCollection<int> ids, bool revisada, Actor actor) => bd.EnTransaccionAsync(async s =>
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(actor);
        var n = 0;
        foreach (var id in ids.Distinct())
            n += revisada
                ? await s.EjecutarAsync("UPDATE PalabrasClaveBancarias SET RevisadaEl = ?, RevisadaPor = ? WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?",
                    DateTime.Now, actor.Nombre, id, idSociedad)
                : await s.EjecutarAsync("UPDATE PalabrasClaveBancarias SET RevisadaEl = NULL, RevisadaPor = NULL WHERE IdPalabraClaveBancaria = ? AND IdSociedad = ?", id, idSociedad);
        if (n == 0)
            return Resultado<string>.Fallo(new Error("PalabrasClave.NoExiste", "La palabra clave ya no existe.", null, "Se ha borrado desde otro puesto.", "Actualiza la lista (F5)."));
        var cuantas = n == 1 ? "Palabra clave" : $"{n} palabras clave";
        return Resultado<string>.Correcto(revisada
            ? $"{cuantas} {(n == 1 ? "marcada" : "marcadas")} como {(n == 1 ? "revisada" : "revisadas")}: sus avisos ya no salen como incidencia hasta que la corrijas."
            : $"{cuantas} sin la marca de revisada: sus avisos vuelven a salir como incidencia.");
    });

    /// <summary>
    /// Corrige una palabra clave desde la pantalla de mantenimiento, sin línea de la que tomar el texto (se escribe a mano): mismas reglas que
    /// desde una línea salvo la de encajar con ella. No cambia ninguna línea.
    /// </summary>
    public async Task<Resultado<int>> GuardarPalabraAsync(string idSociedad, EdicionPalabraClaveN43 p)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (ValidarPalabra(p) is { } e) return Resultado<int>.Fallo(e);
        return await GuardarValidadaAsync(idSociedad, p);
    }

    /// <summary>Largo máximo de las notas de un movimiento (LineasExtractoBancario.Notas, TEXT(255)).</summary>
    public const int MaximoNotas = 255;

    /// <summary>
    /// Guarda las notas del operador en un movimiento (norma43/pantallas 2026-12-20 19:34); vacías, las borra. Las notas no tocan la
    /// contabilidad, así que valen en cualquier movimiento de la sociedad, también en los de un ejercicio cerrado o ya contabilizados.
    /// </summary>
    public async Task<Resultado<string?>> GuardarNotasAsync(string idSociedad, int idLinea, string? notas)
    {
        var texto = string.IsNullOrWhiteSpace(notas) ? null : notas.Trim();
        var rotulo = $"Movimiento {idLinea}";
        if (texto is { Length: > MaximoNotas })
            return Resultado<string?>.Fallo(new Error("N43.NotasLargas", $"Las notas tienen {texto.Length} caracteres y caben {MaximoNotas}.", rotulo,
                "El campo de notas del movimiento es corto, para apuntes breves.", $"Acórtalas hasta {MaximoNotas} caracteres y vuelve a guardar."));
        // Access no aplica bien un UPDATE con subconsulta en el WHERE: primero se comprueba que el movimiento es de la sociedad y no está revertido.
        var n = await bd.EjecutarAsync(async s =>
        {
            var existe = await s.EscalarAsync(
                "SELECT COUNT(*) FROM (LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
                "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
                "WHERE l.IdLineaExtractoBancario = ? AND lo.IdSociedad = ? AND lo.Estado <> ?",
                idLinea, idSociedad, ServicioImportacionN43.EstadoRevertido);
            if (Convert.ToInt32(existe, System.Globalization.CultureInfo.InvariantCulture) != 1) return 0;
            return await s.EjecutarAsync("UPDATE LineasExtractoBancario SET Notas = ? WHERE IdLineaExtractoBancario = ?", (object?)texto ?? DBNull.Value, idLinea);
        });
        return n == 1 ? Resultado<string?>.Correcto(texto)
            : Resultado<string?>.Fallo(new Error("N43.NotasSinLinea", "No encuentro el movimiento para guardar sus notas.", rotulo,
                "Se ha revertido su extracto desde otro puesto o es de otra sociedad.", "Actualiza la pestaña (F5) y vuelve a intentarlo."));
    }
}
