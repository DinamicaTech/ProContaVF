using System.Globalization;
using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Migraciones pedidas por el mantenimiento de centros de coste (contabilidad/centros-coste/mantenimiento).</summary>
public static class MigracionesCentrosCoste
{
    /// <summary>
    /// El código de un centro de coste es único en la sociedad (contabilidad/centros-coste/mantenimiento 2026-11-30 10:16): índice único IdSociedad +
    /// Codigo. Antes, si hay códigos repetidos (los centros hijos «1/1» y «2/2» que dejó la migración del ERP), se recodifica cada repetido salvo el de
    /// nivel más alto con el siguiente código libre con el prefijo de su padre (1/1 → 11, 2/2 → 21) y se rehacen sus rutas (propietario 2026-11-30
    /// 10:22). No se borra nada: todo guarda el centro por su Id.
    /// </summary>
    public static Migracion CodigoUnico { get; } = new(
        "20261130_1100_CODIGO_CENTRO_COSTE_UNICO", 261130110,
        "Código de centro de coste único en cada sociedad (índice IdSociedad + Codigo); los centros hijos con el código de otro se recodifican con el prefijo de su padre.",
        "contabilidad/centros-coste/mantenimiento",
        new PasoPersonalizado("Recodificar los centros de coste con el código repetido en su sociedad",
            "UPDATE CentrosCoste SET Codigo = <siguiente libre con el prefijo del padre> WHERE <código repetido en la sociedad, salvo el de nivel más alto>",
            // En una BD antigua, a la que aún le faltan migraciones anteriores, la tabla puede no tener todavía sus columnas: entonces no está hecho.
            async (s, e) => e.ExisteIndice("CentrosCoste", "UX_CentrosCoste_Codigo")
                || (e.ExisteColumna("CentrosCoste", "RutaJerarquica") && e.ExisteColumna("CentrosCoste", "Nivel") && (await RepetidosAsync(s)).Count == 0),
            async (s, _) => await RecodificarRepetidosAsync(s)),
        new CrearIndice("CentrosCoste", "UX_CentrosCoste_Codigo", "CREATE UNIQUE INDEX UX_CentrosCoste_Codigo ON CentrosCoste (IdSociedad, Codigo)"))
    {
        Descripciones =
        [
            new("CentrosCoste", "Codigo", "Código del centro (no es una cuenta contable), único en la empresa: en el Mayor, el Diario y Activos se ve «código · nombre»."),
        ],
    };

    private sealed record Fila(int Id, string Sociedad, int? Padre, string Codigo, string Ruta, int Nivel);

    private static async Task<IReadOnlyList<Fila>> LeerAsync(ISesionDatos s) => await s.ConsultarAsync(
        "SELECT IdCentroCoste, IdSociedad, IdCentroCostePadre, Codigo, RutaJerarquica, Nivel FROM CentrosCoste",
        f => new Fila(f.Entero("IdCentroCoste"), (f.Texto("IdSociedad") ?? "").Trim(), f.EnteroNulo("IdCentroCostePadre"), (f.Texto("Codigo") ?? "").Trim(),
            f.Texto("RutaJerarquica") ?? "", f.Entero("Nivel")));

    /// <summary>Grupos de centros de una sociedad con el mismo código (sin distinguir mayúsculas, como el índice de Access).</summary>
    private static async Task<IReadOnlyList<IGrouping<(string, string), Fila>>> RepetidosAsync(ISesionDatos s) =>
        (await LeerAsync(s)).GroupBy(f => (f.Sociedad.ToUpperInvariant(), f.Codigo.ToUpperInvariant())).Where(g => g.Count() > 1).ToList();

    /// <summary>Recodifica los repetidos y devuelve «ruta antes → código nuevo» de cada uno.</summary>
    internal static async Task<IReadOnlyList<string>> RecodificarRepetidosAsync(ISesionDatos s)
    {
        var filas = (await LeerAsync(s)).ToList();
        var hechos = new List<string>();
        foreach (var sociedad in filas.GroupBy(f => f.Sociedad.ToUpperInvariant()))
        {
            var centros = sociedad.ToDictionary(f => f.Id);
            var usados = centros.Values.Select(c => c.Codigo).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var codigos = centros.Values.ToDictionary(c => c.Id, c => c.Codigo);
            foreach (var grupo in centros.Values.GroupBy(c => c.Codigo.ToUpperInvariant()).Where(g => g.Count() > 1))
            {
                foreach (var c in grupo.OrderBy(c => c.Nivel).ThenBy(c => c.Id).Skip(1))
                {
                    var prefijo = c.Padre is int p && codigos.TryGetValue(p, out var cp) ? cp : "";
                    var nuevo = Enumerable.Range(1, 99999).Select(i => prefijo + i.ToString(CultureInfo.InvariantCulture)).First(k => !usados.Contains(k));
                    usados.Add(nuevo);
                    codigos[c.Id] = nuevo;
                    hechos.Add($"{c.Ruta} → {nuevo}");
                }
            }
            if (codigos.All(k => k.Value == centros[k.Key].Codigo)) continue;
            // Rutas nuevas por la cadena de padres (con un tope por si hubiera un ciclo en los datos).
            string Ruta(int id)
            {
                var partes = new List<string>();
                for (int? a = id; a is int x && centros.ContainsKey(x) && partes.Count < 20; a = centros[x].Padre) partes.Insert(0, codigos[x]);
                return string.Join("/", partes);
            }
            foreach (var c in centros.Values.OrderBy(c => c.Nivel))
            {
                var ruta = Ruta(c.Id);
                if (codigos[c.Id] != c.Codigo || ruta != c.Ruta)
                    await s.EjecutarAsync("UPDATE CentrosCoste SET Codigo = ?, RutaJerarquica = ? WHERE IdCentroCoste = ?", codigos[c.Id], ruta, c.Id);
            }
        }
        return hechos;
    }
}
