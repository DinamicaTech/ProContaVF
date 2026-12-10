using System.Text.RegularExpressions;

namespace ProConta.Facturacion.Contratos;

/// <summary>Una sección del texto pegado: si ya existe en el tipo (por nombre), su Id; y las cláusulas que van dentro, sin la numeración.</summary>
public sealed record SeccionPegada(string Titulo, int? IdExistente, IReadOnlyList<string> Clausulas)
{
    public bool EsNueva => IdExistente is null;
}

/// <summary>Lo que saldría de pegar un contrato: las secciones (nuevas o existentes) con sus cláusulas.</summary>
public sealed record AnalisisPegado(IReadOnlyList<SeccionPegada> Secciones)
{
    public int SeccionesNuevas => Secciones.Count(s => s.EsNueva);
    public int Clausulas => Secciones.Sum(s => s.Clausulas.Count);
    public bool Vacio => Clausulas == 0 && SeccionesNuevas == 0;
}

/// <summary>
/// Pegar el texto de un contrato existente (propietario 2026-12-10 10:12): «los párrafos sin numeración se considerarán secciones y los párrafos
/// numerados cláusulas dentro de esa sección». Numerado es el párrafo que empieza por un número o por varios separados por puntos (1, 1.1,
/// 2.3.1…) seguido de punto, guion, paréntesis o espacio. Un párrafo sin numerar largo (más de 120 letras) o que acaba en punto, justo detrás de
/// una cláusula, se toma como continuación de esa cláusula y no como sección. Las secciones se comparan con las del tipo sin distinguir
/// mayúsculas ni acentos, y sin su ordinal delante («PRIMERA.- OBJETO» es «Objeto»).
/// </summary>
public static partial class PegadoContrato
{
    [GeneratedRegex(@"^\s*\d+(?:\.\d+)*\s*[\.\-–\)ºª]*\s+(?=\S)")]
    private static partial Regex Numeracion();

    [GeneratedRegex(@"^\s*(?:(?:primera|segunda|tercera|cuarta|quinta|sexta|s[eé]ptima|octava|novena|d[eé]cima|und[eé]cima|duod[eé]cima|[ivxlc]+|\d+)\s*[\.\-–:\)]+\s*)+", RegexOptions.IgnoreCase)]
    private static partial Regex OrdinalSeccion();

    /// <summary>Longitud a partir de la cual un párrafo sin numerar detrás de una cláusula es su continuación (también si acaba en punto o empieza en minúscula).</summary>
    public const int LargoContinuacion = 120;

    /// <summary>
    /// Analiza el texto pegado. Las cláusulas que aparecen antes de la primera sección van a <paramref name="seccionInicial"/> (la sección donde
    /// se pega).
    /// </summary>
    public static AnalisisPegado Analizar(string texto, IReadOnlyList<BloqueContrato> secciones, BloqueContrato? seccionInicial)
    {
        var parrafos = (texto ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var resultado = new List<(string Titulo, int? Id, List<string> Clausulas)>();
        (string Titulo, int? Id, List<string> Clausulas)? actual = seccionInicial is null ? null : (seccionInicial.Titulo, seccionInicial.Id, new List<string>());
        var ultimaFueClausula = false;

        foreach (var p in parrafos)
        {
            var numero = Numeracion().Match(p);
            if (numero.Success)
            {
                if (actual is null) actual = ("Otras cláusulas", Existente(secciones, "Otras cláusulas"), new List<string>());
                actual.Value.Clausulas.Add(p[numero.Length..].Trim());
                ultimaFueClausula = true;
                continue;
            }
            if (ultimaFueClausula && actual is { } a && a.Clausulas.Count > 0 && (p.Length > LargoContinuacion || p.EndsWith('.') || char.IsLower(p[0])))
            {
                a.Clausulas[^1] += "\n" + p;
                continue;
            }
            if (actual is { } anterior && (anterior.Clausulas.Count > 0 || anterior.Id is not null)) Guardar(resultado, anterior);
            var titulo = LimpiarTitulo(p);
            actual = (titulo, Existente(secciones, titulo), new List<string>());
            ultimaFueClausula = false;
        }
        if (actual is { } ultimo) Guardar(resultado, ultimo);

        // La misma sección pegada dos veces suma sus cláusulas; la sección donde se pegaba, si no recibe nada, no sale.
        var unidas = resultado.GroupBy(r => RepositorioContratos.Normalizar(r.Titulo))
            .Select(g => new SeccionPegada(g.First().Titulo, g.First().Id, g.SelectMany(x => x.Clausulas).ToList()))
            .Where(s => s.Clausulas.Count > 0 || s.EsNueva).ToList();
        return new AnalisisPegado(unidas);
    }

    private static void Guardar(List<(string, int?, List<string>)> r, (string Titulo, int? Id, List<string> Clausulas) s) => r.Add(s);

    /// <summary>Quita el ordinal delante («PRIMERA.- OBJETO» → «Objeto») y pasa a «Primera en mayúscula» lo que viene todo en mayúsculas.</summary>
    public static string LimpiarTitulo(string p)
    {
        var t = OrdinalSeccion().Replace(p, "").Trim().TrimEnd('.', ':').Trim();
        if (t.Length == 0) t = p.Trim();
        if (t.Any(char.IsLetter) && t.Where(char.IsLetter).All(char.IsUpper)) t = TextosContrato.Capitalizar(t.ToLowerInvariant());
        return t.Length > 120 ? t[..120] : t;
    }

    private static int? Existente(IReadOnlyList<BloqueContrato> secciones, string titulo)
    {
        var n = RepositorioContratos.Normalizar(titulo);
        return secciones.FirstOrDefault(s => RepositorioContratos.Normalizar(s.Titulo) == n)?.Id;
    }
}
