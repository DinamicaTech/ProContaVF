namespace ProConta.Activos.Gestion;

/// <summary>
/// Dirección estructurada del inmueble (ActivosInmuebles, esquema 72), como la piden los modelos 180 y 347. La misma se ve y se cambia en la ficha
/// del activo (apartado Dirección) y en Parámetros y tablas › Activos › «Inmuebles para los modelos (180 y 347)»; la usan los contratos de
/// alquiler (dirección y municipio del activo). Se guarda en mayúsculas, como en los modelos.
/// </summary>
public sealed record DomicilioInmueble(string? TipoVia = null, string? NombreVia = null, string? TipoNumeracion = null, string? NumeroCasa = null,
    string? CalificadorNumero = null, string? Bloque = null, string? Portal = null, string? Escalera = null, string? Planta = null, string? Puerta = null,
    string? Complemento = null, string? Localidad = null, string? Municipio = null, string? CodigoMunicipio = null, string? CodigoProvincia = null, string? CodigoPostal = null)
{
    /// <summary>Columnas de ActivosInmuebles, en el orden del registro, con lo que cabe en cada una.</summary>
    public static readonly IReadOnlyList<(string Columna, int Longitud)> Columnas =
    [
        ("TipoVia", 5), ("NombreVia", 50), ("TipoNumeracion", 3), ("NumeroCasa", 5), ("CalificadorNumero", 3), ("Bloque", 3), ("Portal", 3), ("Escalera", 3),
        ("Planta", 3), ("Puerta", 3), ("Complemento", 40), ("Localidad", 30), ("Municipio", 30), ("CodigoMunicipio", 5), ("CodigoProvincia", 2), ("CodigoPostal", 5),
    ];

    /// <summary>Los valores en el orden de <see cref="Columnas"/>.</summary>
    public IReadOnlyList<string?> Valores =>
        [TipoVia, NombreVia, TipoNumeracion, NumeroCasa, CalificadorNumero, Bloque, Portal, Escalera, Planta, Puerta, Complemento, Localidad, Municipio, CodigoMunicipio, CodigoProvincia, CodigoPostal];

    /// <summary>Construye la dirección desde una función que da el valor de cada columna.</summary>
    public static DomicilioInmueble Desde(Func<string, string?> valor)
    {
        string? V(string c) => Normal(valor(c));
        return new(V("TipoVia"), V("NombreVia"), V("TipoNumeracion"), V("NumeroCasa"), V("CalificadorNumero"), V("Bloque"), V("Portal"), V("Escalera"), V("Planta"), V("Puerta"),
            V("Complemento"), V("Localidad"), V("Municipio"), V("CodigoMunicipio"), V("CodigoProvincia"), V("CodigoPostal"));
    }

    /// <summary>Sin espacios sobrantes y en mayúsculas; vacío es null.</summary>
    public static string? Normal(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToUpperInvariant();

    /// <summary>La misma dirección normalizada (mayúsculas, sin vacíos).</summary>
    public DomicilioInmueble Normalizada() => Desde(c => Valores[Indice(c)]);

    private static int Indice(string columna)
    {
        for (var i = 0; i < Columnas.Count; i++) if (Columnas[i].Columna == columna) return i;
        throw new ArgumentOutOfRangeException(nameof(columna), columna, "Columna de dirección desconocida.");
    }

    public bool EstaVacia => Valores.All(v => string.IsNullOrWhiteSpace(v));

    /// <summary>
    /// Errores de la dirección: (columna, texto). Lo que cabe en cada campo y el formato de los códigos del INE y postal. Los usan la ficha del activo
    /// y Parámetros y tablas, para que digan lo mismo.
    /// </summary>
    public static IReadOnlyList<(string Columna, string Texto)> Validar(Func<string, string?> valor)
    {
        var e = new List<(string, string)>();
        foreach (var (c, largo) in Columnas)
            if ((valor(c) ?? "").Trim().Length > largo) e.Add((c, $"Caben {largo} caracteres."));
        static bool Cifras(string? s, int n) => s is null || (s.Trim().Length == n && s.Trim().All(char.IsAsciiDigit));
        if (valor("CodigoProvincia") is { Length: > 0 } p && !Cifras(p, 2)) e.Add(("CodigoProvincia", "Dos cifras, por ejemplo 08."));
        if (valor("CodigoMunicipio") is { Length: > 0 } m && !Cifras(m, 5)) e.Add(("CodigoMunicipio", "Cinco cifras del INE, por ejemplo 08056."));
        if (valor("CodigoPostal") is { Length: > 0 } cp && !Cifras(cp, 5)) e.Add(("CodigoPostal", "Cinco cifras, por ejemplo 08860."));
        return e;
    }

    public IReadOnlyList<(string Columna, string Texto)> Validar() => Validar(c => Valores[Indice(c)]);
}
