using ProConta.Contabilidad.Diario;

namespace ProConta.Contabilidad.TipologiasAsientos;

/// <summary>Un asiento con su programa y su tipología (lo que no cambia con el nivel de comparación).</summary>
public sealed record AsientoClasificado(AsientoDiario Asiento, ProgramaAsiento Programa, Tipologia Tipologia);

/// <summary>Vistas de la izquierda de la pantalla (maqueta v3); el origen va aparte.</summary>
public enum VistaTipologias { Todas, SinRevisar, VariasFormas, DistintasDeContraste, Revisadas }

/// <summary>Qué asientos se clasifican, por el programa que los generó (filtro «Generado por»).</summary>
public enum GeneradoPor { Ambos, SoloProConta, SoloContaSol }

/// <summary>
/// Una forma de asiento (contabilidad/asientos/analisis-por-tipologia-de-asientos 2026-12-04 18:05): los asientos del mismo programa, la
/// misma tipología y la misma firma. Sus asientos van del último al primero por fecha contable: el primero es la muestra de entrada.
/// </summary>
public sealed class FormaAsiento
{
    internal FormaAsiento(ProgramaAsiento programa, string tipologia, string origen, NivelComparacion nivel, IReadOnlyList<ApunteFirma> firma, IReadOnlyList<AsientoClasificado> asientos)
    {
        Programa = programa;
        Tipologia = tipologia;
        Origen = origen;
        Nivel = nivel;
        Firma = firma;
        TextoFirma = FirmaAsiento.Texto(firma);
        Clave = ClaveForma.De(programa, tipologia, nivel, TextoFirma);
        Asientos = asientos;
        Aparicion = asientos.Select(a => a.Asiento.GrabadoEl ?? a.Asiento.Fecha).Min();
    }

    public ProgramaAsiento Programa { get; }
    public string Tipologia { get; }
    public string Origen { get; }
    public NivelComparacion Nivel { get; }
    public IReadOnlyList<ApunteFirma> Firma { get; }
    public string TextoFirma { get; }
    /// <summary>Clave con que se guarda su revisión (<see cref="ClaveForma.De"/>).</summary>
    public string Clave { get; }
    public IReadOnlyList<AsientoClasificado> Asientos { get; }

    public int NumeroApuntes => Firma.Count;
    public int NumeroAsientos => Asientos.Count;
    public DateTime Ultimo => Asientos[0].Asiento.Fecha;
    /// <summary>Cuándo apareció la forma: la primera grabación de sus asientos (o su primera fecha contable si no consta).</summary>
    /// <remarks>Se mira en todos los asientos cargados, también los de fuera del periodo elegido.</remarks>
    public DateTime Aparicion { get; internal set; }
    /// <summary>Tipología del asiento de muestra de entrada, con sus rasgos.</summary>
    public Tipologia TipologiaMuestra => Asientos[0].Tipologia;
    public bool DeducidaDeCuentas => Asientos.Any(a => a.Tipologia.DeducidaDeCuentas);

    /// <summary>Formas del mismo programa y tipología (esta incluida), de la que más asientos tiene a la que menos.</summary>
    public IReadOnlyList<FormaAsiento> Hermanas { get; internal set; } = [];
    /// <summary>Formas del otro programa con la misma tipología (contraste ProConta y ContaSol).</summary>
    public IReadOnlyList<FormaAsiento> Contraste { get; internal set; } = [];
    /// <summary>A, B, C… si la tipología tiene varias formas en el programa; null si solo una.</summary>
    public string? Letra => Hermanas.Count > 1 ? ((char)('A' + Math.Min(Hermanas.ToList().IndexOf(this), 25))).ToString() : null;
    public bool VariasFormas => Hermanas.Count > 1;
    /// <summary>El otro programa tiene la tipología y los conjuntos de firmas de los dos no coinciden.</summary>
    public bool DistintaDeContraste { get; internal set; }
    /// <summary>Forma del otro programa con la misma firma, si la hay.</summary>
    public FormaAsiento? IgualEnContraste => Contraste.FirstOrDefault(c => c.TextoFirma == TextoFirma);

    public EstadoForma Estado { get; internal set; }
    /// <summary>La marca guardada de esta forma; null si no tiene.</summary>
    public RevisionForma? Revision { get; internal set; }
    /// <summary>En una forma nueva, la revisión de su tipología que la precede.</summary>
    public RevisionForma? RevisionTipologia { get; internal set; }
}

/// <summary>Recuentos de la barra superior y de las vistas de la izquierda.</summary>
public sealed record RecuentosTipologias(int Asientos, int Formas, int Revisadas, int TipologiasConVariasFormas, int TipologiasDistintas, int FormasNuevas,
    IReadOnlyDictionary<VistaTipologias, int> Vistas, IReadOnlyDictionary<string, int> Origenes);

/// <summary>Cálculos del análisis por tipología sin BD: clasificar, agrupar en formas, estado de revisión, vistas, búsqueda y recuentos.</summary>
public static class CalculadoraFormas
{
    /// <summary>Programa y tipología de cada asiento.</summary>
    public static IReadOnlyList<AsientoClasificado> Clasificar(IEnumerable<AsientoDiario> asientos, IReadOnlyDictionary<int, DocumentosTipologia> documentos) =>
        asientos.Select(a => new AsientoClasificado(a, ClasificadorTipologias.Programa(a), ClasificadorTipologias.Clasificar(a, documentos.GetValueOrDefault(a.IdAsiento)))).ToList();

    /// <summary>
    /// Agrupa en formas (programa + tipología + firma al nivel elegido), con sus hermanas, el contraste con el otro programa y el estado de
    /// revisión según <paramref name="revisiones"/> (las de la sociedad; solo cuentan las del mismo nivel). Con <paramref name="enPeriodo"/>,
    /// solo quedan los asientos del periodo, pero la aparición de cada forma se mira en todos (una forma del 1T no es «nueva» en el 4T).
    /// </summary>
    public static IReadOnlyList<FormaAsiento> Agrupar(IReadOnlyList<AsientoClasificado> asientos, NivelComparacion nivel, IReadOnlySet<string> cuentasRedondeo,
        IReadOnlyList<RevisionForma> revisiones, Func<AsientoDiario, bool>? enPeriodo = null, IReadOnlySet<string>? retencionesSocios = null)
    {
        var formas = new List<FormaAsiento>();
        foreach (var g in asientos
                     .Select(a => (A: a, Firma: a.Tipologia.UnaForma ? FirmaAsiento.FirmaUnica
                         : FirmaAsiento.De(a.Asiento, nivel, cuentasRedondeo, retencionesSocios, a.Tipologia.Origen)))
                     .GroupBy(x => (x.A.Programa, x.A.Tipologia.Nombre, Texto: FirmaAsiento.Texto(x.Firma))))
        {
            var aparicion = g.Select(x => x.A.Asiento.GrabadoEl ?? x.A.Asiento.Fecha).Min();
            var dentro = g.Where(x => enPeriodo is null || enPeriodo(x.A.Asiento)).ToList();
            if (dentro.Count == 0) continue;
            formas.Add(new FormaAsiento(g.Key.Programa, g.Key.Nombre, dentro[0].A.Tipologia.Origen, nivel, dentro[0].Firma,
                dentro.Select(x => x.A).OrderByDescending(x => x.Asiento.Fecha).ThenByDescending(x => x.Asiento.IdAsiento).ToList())
            { Aparicion = aparicion });
        }

        foreach (var porTipologia in formas.GroupBy(f => f.Tipologia))
        {
            var lista = porTipologia.ToList();
            foreach (var g in lista.GroupBy(f => f.Programa))
            {
                var hermanas = g.OrderByDescending(f => f.NumeroAsientos).ThenBy(f => f.TextoFirma, StringComparer.Ordinal).ToList();
                foreach (var f in hermanas) f.Hermanas = hermanas;
            }
            foreach (var f in lista)
            {
                f.Contraste = lista.Where(o => o.Programa != f.Programa).OrderByDescending(o => o.NumeroAsientos).ToList();
                f.DistintaDeContraste = f.Contraste.Count > 0
                    && !f.Hermanas.Select(h => h.TextoFirma).ToHashSet(StringComparer.Ordinal).SetEquals(f.Contraste.Select(c => c.TextoFirma));
            }
        }
        PonerEstados(formas, revisiones);
        return Ordenar(formas);
    }

    /// <summary>
    /// Estado de cada forma: la marca guardada (revisada o para revisar) o, sin marca, «Forma nueva» si alguna forma de su tipología se
    /// marcó como revisada antes de que apareciera esta, y «Sin revisar» si no.
    /// </summary>
    public static void PonerEstados(IReadOnlyList<FormaAsiento> formas, IReadOnlyList<RevisionForma> revisiones)
    {
        var porClave = revisiones.GroupBy(r => r.Clave, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Cuando).First(), StringComparer.Ordinal);
        var revisadasTipologia = revisiones.Where(r => r.Revisada).ToLookup(r => (r.Programa, r.Tipologia, r.Nivel));
        foreach (var f in formas)
        {
            f.Revision = porClave.GetValueOrDefault(f.Clave);
            f.RevisionTipologia = null;
            if (f.Revision is { } r) { f.Estado = r.Revisada ? EstadoForma.Revisada : EstadoForma.ParaRevisar; continue; }
            var antes = revisadasTipologia[(f.Programa, f.Tipologia, f.Nivel)].Where(x => x.Cuando < f.Aparicion).OrderBy(x => x.Cuando).FirstOrDefault();
            f.RevisionTipologia = antes;
            f.Estado = antes is null ? EstadoForma.SinRevisar : EstadoForma.Nueva;
        }
    }

    /// <summary>Orden de la lista: por origen, tipología, programa (ProConta primero) y letra.</summary>
    public static IReadOnlyList<FormaAsiento> Ordenar(IEnumerable<FormaAsiento> formas) =>
        formas.OrderBy(f => OrdenOrigen(f.Origen)).ThenBy(f => f.Tipologia, StringComparer.CurrentCulture).ThenBy(f => f.Programa)
            .ThenBy(f => f.Letra ?? "", StringComparer.Ordinal).ToList();

    private static int OrdenOrigen(string origen)
    {
        var i = OrigenesTipologia.Todos.ToList().IndexOf(origen);
        return i < 0 ? int.MaxValue : i;
    }

    public static bool CumpleGeneradoPor(FormaAsiento f, GeneradoPor g) => g switch
    {
        GeneradoPor.SoloProConta => f.Programa == ProgramaAsiento.ProConta,
        GeneradoPor.SoloContaSol => f.Programa == ProgramaAsiento.ContaSol,
        _ => true,
    };

    public static bool EnVista(FormaAsiento f, VistaTipologias v) => v switch
    {
        VistaTipologias.SinRevisar => f.Estado != EstadoForma.Revisada,
        VistaTipologias.VariasFormas => f.VariasFormas,
        VistaTipologias.DistintasDeContraste => f.DistintaDeContraste,
        VistaTipologias.Revisadas => f.Estado == EstadoForma.Revisada,
        _ => true,
    };

    /// <summary>Busca en el nombre de la tipología (sin mayúsculas ni acentos) o en una cuenta de la firma («4751», «62» o «6290» para «6···»).</summary>
    public static bool CumpleBusqueda(FormaAsiento f, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return true;
        var q = texto.Trim();
        if (q.All(char.IsAsciiDigit))
            return f.Firma.Any(a =>
            {
                var c = a.Cuenta.Replace("·", "", StringComparison.Ordinal);
                return c.StartsWith(q, StringComparison.Ordinal) || (a.Cuenta.Contains('·') && q.StartsWith(c, StringComparison.Ordinal));
            });
        var donde = TextoDiario.Plano(f.Tipologia + " " + f.Origen);
        return TextoDiario.Plano(q).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(donde.Contains);
    }

    /// <summary>Formas que se ven: generado por, vista, origen (null: todos) y búsqueda.</summary>
    public static IReadOnlyList<FormaAsiento> Filtrar(IEnumerable<FormaAsiento> formas, GeneradoPor generado, VistaTipologias vista, string? origen, string? texto) =>
        formas.Where(f => CumpleGeneradoPor(f, generado) && EnVista(f, vista) && (origen is null || f.Origen == origen) && CumpleBusqueda(f, texto)).ToList();

    /// <summary>Recuentos de la barra y de las vistas con el filtro «Generado por» (sin la vista ni la búsqueda).</summary>
    public static RecuentosTipologias Recuentos(IEnumerable<FormaAsiento> formas, GeneradoPor generado)
    {
        var b = formas.Where(f => CumpleGeneradoPor(f, generado)).ToList();
        return new RecuentosTipologias(
            b.Sum(f => f.NumeroAsientos), b.Count, b.Count(f => f.Estado == EstadoForma.Revisada),
            b.Where(f => f.VariasFormas).Select(f => (f.Programa, f.Tipologia)).Distinct().Count(),
            b.Where(f => f.DistintaDeContraste).Select(f => f.Tipologia).Distinct().Count(),
            b.Count(f => f.Estado == EstadoForma.Nueva),
            Enum.GetValues<VistaTipologias>().ToDictionary(v => v, v => b.Count(f => EnVista(f, v))),
            OrigenesTipologia.Todos.ToDictionary(o => o, o => b.Count(f => f.Origen == o)));
    }
}
