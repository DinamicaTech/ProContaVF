using ProConta.Contabilidad.Modelos;
using ProConta.Datos.Persistencia;

namespace ProConta.Activos.Gestion;

/// <summary>
/// Municipio y provincia de la dirección del inmueble (activos/ficha-de-activo 2026-12-10 18:41): la provincia sale de las dos primeras cifras del código
/// postal; el municipio se elige de la tabla oficial (código del INE y nombre, <see cref="TablasDomicilios"/>) y solo se propone solo cuando es seguro:
/// otro inmueble de la BD con el mismo código postal y un único municipio, o un nombre ya escrito que coincide con un solo municipio de la provincia.
/// No hay tabla oficial de códigos postales por municipio, y un código postal puede abarcar varios.
/// </summary>
public static class MunicipioInmueble
{
    /// <summary>La provincia de un código postal de 5 cifras (01 a 52); null si no lo es.</summary>
    public static string? ProvinciaDe(string? codigoPostal)
    {
        var cp = codigoPostal?.Trim();
        if (cp is not { Length: 5 } || !cp.All(char.IsAsciiDigit)) return null;
        return int.Parse(cp[..2], System.Globalization.CultureInfo.InvariantCulture) is >= 1 and <= 52 ? cp[..2] : null;
    }

    /// <summary>
    /// El municipio de lo elegido o escrito en el desplegable: «08056 · CASTELLDEFELS», el código del INE o el nombre (si solo hay uno con ese nombre en la
    /// provincia). Null si no se reconoce: entonces se guarda lo escrito como nombre, sin código.
    /// </summary>
    public static Municipio? Resolver(string? texto, string? provincia)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        var punto = t.IndexOf(" · ", StringComparison.Ordinal);
        var codigo = punto > 0 ? t[..punto].Trim() : t;
        if (codigo.Length == 5 && codigo.All(char.IsAsciiDigit)) return TablasDomicilios.MunicipioDe(codigo);
        return TablasDomicilios.MunicipioPorNombre(provincia, punto > 0 ? t[(punto + 3)..] : t);
    }

    /// <summary>
    /// El municipio que se propone para un inmueble que aún no tiene código de municipio: el de otros inmuebles con ese código postal si todos dicen el
    /// mismo; si no, el que coincide por nombre con <paramref name="nombreEscrito"/> en la provincia. Null si no es seguro.
    /// </summary>
    public static Municipio? Proponer(string? codigoPostal, string? nombreEscrito, IReadOnlyList<string> codigosConocidos)
    {
        var provincia = ProvinciaDe(codigoPostal);
        var conocidos = codigosConocidos.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct().ToList();
        if (conocidos.Count == 1 && TablasDomicilios.MunicipioDe(conocidos[0]) is { } m && (provincia is null || m.Provincia == provincia)) return m;
        return TablasDomicilios.MunicipioPorNombre(provincia, nombreEscrito);
    }

    /// <summary>Códigos de municipio que tienen otros inmuebles de la BD con ese código postal.</summary>
    public static async Task<IReadOnlyList<string>> ConocidosAsync(ISesionDatos s, string? codigoPostal, int idActivo)
    {
        if (ProvinciaDe(codigoPostal) is null) return [];
        return await s.ConsultarAsync(
            "SELECT CodigoMunicipio FROM ActivosInmuebles WHERE CodigoPostal = ? AND IdActivo <> ? AND CodigoMunicipio IS NOT NULL",
            f => f.Texto("CodigoMunicipio") ?? "", codigoPostal!.Trim(), idActivo);
    }

    /// <summary>
    /// Completa provincia y municipio antes de guardar: la provincia del código postal (o, sin él, del código del municipio) y, sin código de municipio,
    /// el propuesto. El nombre del municipio es el de la tabla si hay código; se corta a los 30 caracteres de la columna.
    /// </summary>
    public static DomicilioInmueble Completar(DomicilioInmueble d, IReadOnlyList<string> codigosConocidos)
    {
        var provincia = ProvinciaDe(d.CodigoPostal) ?? (d.CodigoMunicipio is { Length: 5 } cm && cm.All(char.IsAsciiDigit) ? cm[..2] : d.CodigoProvincia);
        d = d with { CodigoProvincia = provincia };
        if (string.IsNullOrWhiteSpace(d.CodigoMunicipio) && Proponer(d.CodigoPostal, d.Municipio, codigosConocidos) is { } m)
            d = d with { CodigoMunicipio = m.Codigo, Municipio = Nombre(m) };
        return d;
    }

    /// <summary>Nombre del municipio para la columna Municipio (30 caracteres, como en el 180 y el 347).</summary>
    public static string Nombre(Municipio m) => m.Nombre.Length <= 30 ? m.Nombre : m.Nombre[..30].TrimEnd();
}
