using System.Globalization;

namespace ProConta.Contabilidad.Modelos;

/// <summary>Un código de la dirección con su nombre: «CALLE · Calle».</summary>
public sealed record CodigoDireccion(string Codigo, string Nombre)
{
    public string Texto => $"{Codigo} · {Nombre}";
    public override string ToString() => Texto;
}

/// <summary>
/// Códigos de la dirección del inmueble que piden los diseños de registro del 180 y del 347 (activos/ficha-de-activo 2026-12-10 18:37): el tipo de vía
/// (código alfabético del INE, tabla de tipos de vías de la AEAT), el tipo de numeración y el calificador del número. Un solo sitio para la ficha del
/// activo, Parámetros y tablas › «Inmuebles para los modelos (180 y 347)» y los contratos de alquiler, que escriben el nombre de la vía.
/// </summary>
public static class CodigosDireccion
{
    /// <summary>Tipos de numeración del diseño de registro (180 y 347: «NÚM; KM.; S/N»). Se guarda NUM, sin tilde, como ya se venía guardando.</summary>
    public static readonly IReadOnlyList<CodigoDireccion> TiposNumeracion =
        [new("NUM", "Número"), new("KM.", "Punto kilométrico"), new("S/N", "Sin número")];

    /// <summary>
    /// Calificadores del número del diseño de registro (180 y 347: «BIS; DUP; MOD; ANT»). Con numeración KM. el calificador son los metros, así que el
    /// campo admite también otro texto.
    /// </summary>
    public static readonly IReadOnlyList<CodigoDireccion> Calificadores =
        [new("BIS", "Bis"), new("DUP", "Duplicado"), new("MOD", "Moderno"), new("ANT", "Antiguo")];

    /// <summary>Tipos de vía: código alfabético del INE (hasta 5 letras) y su nombre, de la tabla de tipos de vías de la AEAT (<see cref="TablasDomicilios"/>).</summary>
    public static IReadOnlyList<CodigoDireccion> TiposVia => TablasDomicilios.TiposVia;

    /// <summary>
    /// El código de lo escrito o elegido: el propio código, «código · nombre» o el nombre («Avenida» → AVDA). Lo que no está en la lista se queda
    /// como está, en mayúsculas, para no perder lo que ya hubiera guardado.
    /// </summary>
    public static string? Codigo(IReadOnlyList<CodigoDireccion> lista, string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        var punto = t.IndexOf(" · ", StringComparison.Ordinal);
        if (punto > 0) t = t[..punto].Trim();
        var sinTilde = SinTildes(t);
        foreach (var c in lista)
            if (string.Equals(SinTildes(c.Codigo), sinTilde, StringComparison.OrdinalIgnoreCase)) return c.Codigo;
        foreach (var c in lista)
            if (string.Equals(SinTildes(c.Nombre), sinTilde, StringComparison.OrdinalIgnoreCase)) return c.Codigo;
        return t.ToUpperInvariant();
    }

    /// <summary>Lo que se enseña de un código guardado: «CALLE · Calle» si está en la lista, el propio código si no.</summary>
    public static string Texto(IReadOnlyList<CodigoDireccion> lista, string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return "";
        var c = codigo.Trim();
        return lista.FirstOrDefault(x => string.Equals(x.Codigo, c, StringComparison.OrdinalIgnoreCase))?.Texto ?? c;
    }

    /// <summary>Nombre del tipo de vía para escribir la dirección en un documento («AVDA» → «Avenida»); si no está en la lista, el código tal cual.</summary>
    public static string NombreTipoVia(string codigo)
    {
        var c = Codigo(TiposVia, codigo)!;
        if (Abreviaturas.TryGetValue(c, out var ine)) c = ine;
        return TiposVia.FirstOrDefault(x => x.Codigo == c)?.Nombre ?? CultureInfo.GetCultureInfo("es-ES").TextInfo.ToTitleCase(codigo.Trim().ToLowerInvariant());
    }

    /// <summary>
    /// Abreviaturas que se escribían antes de los desplegables (las que ya entendían los contratos de alquiler) y su tipo de vía del INE; algunas
    /// están en la tabla con su propio código como nombre («AV», «PL», «C»).
    /// </summary>
    private static readonly Dictionary<string, string> Abreviaturas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CL"] = "CALLE", ["C"] = "CALLE", ["C/"] = "CALLE", ["AV"] = "AVDA", ["PZA"] = "PLAZA", ["PZ"] = "PLAZA", ["PL"] = "PLAZA", ["CR"] = "CTRA", ["PS"] = "PASEO",
        ["RB"] = "RBLA", ["CM"] = "CMNO", ["TR"] = "TRVA", ["RD"] = "RONDA", ["PJ"] = "PSAJE", ["PJE"] = "PSAJE", ["GV"] = "G.V.", ["UR"] = "URB",
    };

    private static string SinTildes(string s)
    {
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        return new string([.. d.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)]).Normalize(System.Text.NormalizationForm.FormC);
    }
}
