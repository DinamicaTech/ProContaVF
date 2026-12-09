namespace ProConta.Nucleo.Identificacion;

/// <summary>
/// Zona fiscal del tercero (terceros/tercero/zona-fiscal): decide qué tipos de factura de compra se le ofrecen.
/// Se guarda en Terceros.ZonaFiscal con el código de <see cref="ZonasFiscales.Codigo"/>.
/// </summary>
public enum ZonaFiscal
{
    /// <summary>Territorio español de aplicación del IVA: Península y Baleares.</summary>
    Peninsula,
    /// <summary>España fuera del territorio del IVA: Canarias, Ceuta y Melilla.</summary>
    Canarias,
    /// <summary>Otro Estado miembro de la Unión Europea.</summary>
    UnionEuropea,
    /// <summary>Fuera de la Unión Europea.</summary>
    FueraUe,
}

/// <summary>Zona propuesta y por qué, para enseñarlo junto al campo.</summary>
public sealed record PropuestaZonaFiscal(ZonaFiscal Zona, string Motivo);

/// <summary>
/// Códigos, textos y propuesta de la zona fiscal. La propuesta (terceros/tercero/zona-fiscal 2026-12-08 16:40): NIF español →
/// Península y Baleares, salvo código postal 35, 38, 51 o 52 → Canarias, Ceuta y Melilla; NIF-IVA de un país de la UE o
/// VIES válido → Unión Europea; otro prefijo de país → fuera de la UE. Sin NIF que lo diga, el país del domicilio principal.
/// </summary>
public static class ZonasFiscales
{
    public static readonly IReadOnlyList<ZonaFiscal> Todas = [ZonaFiscal.Peninsula, ZonaFiscal.Canarias, ZonaFiscal.UnionEuropea, ZonaFiscal.FueraUe];

    /// <summary>Código que se guarda en la BD (TEXT(10)).</summary>
    public static string Codigo(ZonaFiscal zona) => zona switch
    {
        ZonaFiscal.Peninsula => "PENINSULA",
        ZonaFiscal.Canarias => "CANARIAS",
        ZonaFiscal.UnionEuropea => "UE",
        _ => "FUERA_UE",
    };

    /// <summary>Zona de un código guardado; null si está vacío o no se reconoce.</summary>
    public static ZonaFiscal? Desde(string? codigo) => (codigo ?? "").Trim().ToUpperInvariant() switch
    {
        "PENINSULA" => ZonaFiscal.Peninsula,
        "CANARIAS" => ZonaFiscal.Canarias,
        "UE" => ZonaFiscal.UnionEuropea,
        "FUERA_UE" => ZonaFiscal.FueraUe,
        _ => null,
    };

    public static string? CodigoONulo(ZonaFiscal? zona) => zona is { } z ? Codigo(z) : null;

    /// <summary>Texto que ve el operador.</summary>
    public static string Texto(ZonaFiscal zona) => zona switch
    {
        ZonaFiscal.Peninsula => "Península y Baleares",
        ZonaFiscal.Canarias => "Canarias, Ceuta y Melilla",
        ZonaFiscal.UnionEuropea => "Unión Europea",
        _ => "Fuera de la UE",
    };

    public static string Texto(ZonaFiscal? zona) => zona is { } z ? Texto(z) : "";

    /// <summary>Estados miembros de la UE con el prefijo de su NIF-IVA (Grecia es EL; XI, Irlanda del Norte, para bienes). España aparte.</summary>
    public static readonly IReadOnlySet<string> PrefijosUe = new HashSet<string>(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "GR", "FI", "FR", "HR", "HU", "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI",
    };

    /// <summary>Estados miembros de la UE por su código numérico ISO 3166 (el que guarda la ficha), España aparte.</summary>
    private static readonly HashSet<string> _numericosUe = new(StringComparer.Ordinal)
    {
        "040", "056", "100", "196", "203", "276", "208", "233", "300", "246", "250", "191", "348", "372", "380", "440", "442", "428", "470", "528", "616", "620", "642", "752", "705", "703",
    };

    /// <summary>Códigos de país de fuera de la UE que se reconocen como prefijo de un NIF extranjero sin tipo «VAT».</summary>
    private static readonly HashSet<string> _prefijosFueraUe = new(StringComparer.Ordinal)
    {
        "GB", "CH", "NO", "IS", "LI", "AD", "MC", "SM", "US", "CA", "MX", "AR", "BR", "CL", "CO", "PE", "UY", "CN", "HK", "JP", "KR", "IN", "SG", "AU", "NZ",
        "IL", "TR", "AE", "MA", "UA", "RU", "ZA",
    };

    /// <summary>¿El código postal es de Canarias (35, 38), Ceuta (51) o Melilla (52)?</summary>
    public static bool EsCodigoPostalCanarias(string? codigoPostal)
    {
        var cp = (codigoPostal ?? "").Trim();
        return cp.Length == 5 && cp.All(char.IsAsciiDigit) && cp[..2] is "35" or "38" or "51" or "52";
    }

    private static bool EsPaisEspana(string? pais) => (pais ?? "").Trim().ToUpperInvariant() is "724" or "ES" or "ESP";

    private static ZonaFiscal? ZonaDePais(string? pais)
    {
        var p = (pais ?? "").Trim().ToUpperInvariant();
        if (p.Length == 0 || EsPaisEspana(p)) return null;
        if (PrefijosUe.Contains(p) || _numericosUe.Contains(p.PadLeft(3, '0'))) return ZonaFiscal.UnionEuropea;
        return p.All(char.IsAsciiDigit) || p.Length == 2 && p.All(char.IsAsciiLetter) ? ZonaFiscal.FueraUe : null;
    }

    private static PropuestaZonaFiscal Espana(string? codigoPostal, string motivo) =>
        EsCodigoPostalCanarias(codigoPostal)
            ? new(ZonaFiscal.Canarias, $"{motivo} y código postal {codigoPostal!.Trim()}")
            : new(ZonaFiscal.Peninsula, motivo);

    /// <summary>
    /// Zona que se propone con los datos del tercero; null si no se puede saber (se elige a mano).
    /// <paramref name="enVies"/>: el proveedor está dado de alta en el VIES (null, sin saberlo).
    /// </summary>
    public static PropuestaZonaFiscal? Proponer(string? nif, string? tipoIdentificacion, string? pais, string? codigoPostal, bool? enVies = null)
    {
        var n = Nif.Normalizar(nif);
        var tipo = (tipoIdentificacion ?? "").Trim().ToUpperInvariant();
        var paisEspana = string.IsNullOrWhiteSpace(pais) || EsPaisEspana(pais);
        if (n.Length > 0)
        {
            var sinEs = n.StartsWith("ES", StringComparison.Ordinal) && n.Length > 9 ? n[2..] : n;
            if (Nif.EsValido(sinEs)) return Espana(paisEspana ? codigoPostal : null, "NIF español");
            if (n.Length > 2 && char.IsAsciiLetter(n[0]) && char.IsAsciiLetter(n[1]) && n[2..].Any(char.IsAsciiDigit))
            {
                var prefijo = n[..2];
                if (PrefijosUe.Contains(prefijo)) return new(ZonaFiscal.UnionEuropea, $"NIF-IVA con el prefijo {prefijo} de la UE");
                if (prefijo != "ES" && (_prefijosFueraUe.Contains(prefijo) || tipo == "VAT"))
                    return new(ZonaFiscal.FueraUe, $"NIF con el prefijo {prefijo}, de fuera de la UE");
            }
        }
        if (enVies == true) return new(ZonaFiscal.UnionEuropea, "dado de alta en el VIES");
        if (ZonaDePais(pais) is { } zonaPais) return new(zonaPais, "país del domicilio");
        // NIF español mal escrito o sin NIF, pero con domicilio en España: lo dice el país o el código postal.
        if (!string.IsNullOrWhiteSpace(pais) && EsPaisEspana(pais)) return Espana(codigoPostal, "domicilio en España");
        return null;
    }
}
