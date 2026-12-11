using System.Globalization;
using System.Reflection;
using System.Text;

namespace ProConta.Contabilidad.Modelos;

/// <summary>Un municipio de la tabla oficial: código del INE (5 cifras, las 2 primeras son la provincia) y nombre.</summary>
public sealed record Municipio(string Codigo, string Nombre)
{
    public string Provincia => Codigo[..2];
    public string Texto => $"{Codigo} · {Nombre}";
    public override string ToString() => Texto;
}

/// <summary>
/// Tablas auxiliares de domicilios de la Agencia Tributaria (versión del 11/09/2026), embebidas en el programa (activos/ficha-de-activo 2026-12-10 18:41):
/// tipos de vía (código del INE), municipios (código del INE) y provincias. Se leen una vez, la primera vez que hacen falta.
/// </summary>
public static class TablasDomicilios
{
    private static readonly Lazy<IReadOnlyList<(string Ine, string Aeat, string Nombre)>> _vias = new(() =>
        [.. Filas("TiposVia.txt").Select(c => (c[0], c[1], c[2]))]);
    private static readonly Lazy<IReadOnlyList<Municipio>> _municipios = new(() => [.. Filas("Municipios.txt").Select(c => new Municipio(c[0], c[1]))]);
    private static readonly Lazy<IReadOnlyDictionary<string, string>> _provincias = new(() => Filas("Provincias.txt").ToDictionary(c => c[0], c => c[1]));

    /// <summary>Tipos de vía con su código del INE y el nombre legible («AVDA · Avenida»).</summary>
    public static IReadOnlyList<CodigoDireccion> TiposVia { get; } = new ListaPerezosa<CodigoDireccion>(() =>
        [.. _vias.Value.Select(v => new CodigoDireccion(v.Ine, NombreLegible(v.Nombre)))]);

    /// <summary>Todos los municipios, por código.</summary>
    public static IReadOnlyList<Municipio> Municipios => _municipios.Value;

    /// <summary>Los municipios de una provincia (2 cifras); todos si no hay provincia.</summary>
    public static IReadOnlyList<Municipio> MunicipiosDe(string? provincia) =>
        string.IsNullOrWhiteSpace(provincia) || provincia.Trim().Length != 2 ? Municipios : [.. Municipios.Where(m => m.Provincia == provincia.Trim())];

    /// <summary>El municipio de un código del INE; null si no está en la tabla.</summary>
    public static Municipio? MunicipioDe(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : Municipios.FirstOrDefault(m => m.Codigo == codigo.Trim());

    /// <summary>Nombre de la provincia (2 cifras); null si no existe.</summary>
    public static string? Provincia(string? codigo) =>
        codigo is { Length: > 0 } c && _provincias.Value.TryGetValue(c.Trim(), out var n) ? n : null;

    /// <summary>
    /// El municipio de la provincia cuyo nombre coincide con <paramref name="nombre"/> sin distinguir mayúsculas ni tildes; null si no hay ninguno o hay
    /// más de uno. Acepta también el orden con el artículo detrás de la tabla («PALMAS DE GRAN CANARIA (LAS)» o «Las Palmas de Gran Canaria»).
    /// </summary>
    public static Municipio? MunicipioPorNombre(string? provincia, string? nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre)) return null;
        var buscado = Clave(nombre);
        var hallados = MunicipiosDe(provincia).Where(m => Variantes(m.Nombre).Contains(buscado)).Take(2).ToList();
        return hallados.Count == 1 ? hallados[0] : null;
    }

    /// <summary>Formas de escribir un nombre de la tabla: tal cual, con el artículo final delante y cada parte de los bilingües («ALICANTE/ALACANT»).</summary>
    private static HashSet<string> Variantes(string nombre)
    {
        var r = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parte in nombre.Split('/').Append(nombre))
        {
            var p = parte.Trim();
            r.Add(Clave(p));
            var abre = p.LastIndexOf(" (", StringComparison.Ordinal);
            if (abre > 0 && p.EndsWith(')'))
            {
                var art = p[(abre + 2)..^1];
                r.Add(Clave(art + (art.EndsWith('\'') ? "" : " ") + p[..abre]));
                r.Add(Clave(p[..abre]));
            }
        }
        return r;
    }

    /// <summary>Para comparar nombres: mayúsculas, sin tildes y con un solo espacio.</summary>
    internal static string Clave(string s)
    {
        var d = s.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return string.Join(' ', sb.ToString().Normalize(NormalizationForm.FormC).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    // La tabla trae los nombres en mayúsculas y sin tildes; estos son los que se leen en los documentos.
    private static readonly Dictionary<string, string> Tildes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["VIA"] = "vía", ["TRAVESIA"] = "travesía", ["URBANIZACION"] = "urbanización", ["POLIGONO"] = "polígono", ["CIRCUNVALACION"] = "circunvalación",
        ["PROLONGACION"] = "prolongación", ["AUTOVIA"] = "autovía", ["GALERIA"] = "galería", ["ALQUERIA"] = "alquería", ["CASERIO"] = "caserío",
        ["MARITIMO"] = "marítimo", ["CALLEJON"] = "callejón", ["MALECON"] = "malecón", ["RINCON"] = "rincón", ["CANTON"] = "cantón",
        ["DEMARCACION"] = "demarcación", ["ESTACION"] = "estación", ["CINTURON"] = "cinturón", ["JARDIN"] = "jardín", ["HIPODROMO"] = "hipódromo",
        ["NUCLEO"] = "núcleo", ["TRANSITO"] = "tránsito", ["FABRICA"] = "fábrica", ["EDIFICIO/S"] = "edificio/s", ["PASADIZO"] = "pasadizo",
    };

    /// <summary>«AVENIDA» → «Avenida», «PASEO MARITIMO» → «Paseo marítimo».</summary>
    internal static string NombreLegible(string nombre)
    {
        var palabras = nombre.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => Tildes.TryGetValue(p, out var t) ? t : p.ToLower(CultureInfo.GetCultureInfo("es-ES"))).ToList();
        if (palabras.Count == 0) return nombre;
        palabras[0] = char.ToUpper(palabras[0][0], CultureInfo.GetCultureInfo("es-ES")) + palabras[0][1..];
        return string.Join(' ', palabras).Replace("/ ", "/ ", StringComparison.Ordinal);
    }

    private static IEnumerable<string[]> Filas(string fichero)
    {
        var nombre = typeof(TablasDomicilios).Assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Tablas." + fichero, StringComparison.Ordinal));
        using var s = typeof(TablasDomicilios).Assembly.GetManifestResourceStream(nombre)!;
        using var r = new StreamReader(s, Encoding.UTF8);
        while (r.ReadLine() is { } l)
            if (l.Length > 0 && l[0] != '#') yield return l.Split(';');
    }

    /// <summary>Lista que se construye la primera vez que se usa.</summary>
    private sealed class ListaPerezosa<T>(Func<IReadOnlyList<T>> crear) : IReadOnlyList<T>
    {
        private readonly Lazy<IReadOnlyList<T>> _l = new(crear);
        public T this[int index] => _l.Value[index];
        public int Count => _l.Value.Count;
        public IEnumerator<T> GetEnumerator() => _l.Value.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
