using ProConta.Datos.Persistencia;
using ProConta.Terceros;

namespace ProConta.Facturacion.Facturas;

/// <summary>
/// Instantánea del destinatario al validar (RF-FAC-05): se toma del tercero del cliente (su domicilio fiscal, o el
/// principal si no tiene uno fiscal) y queda congelada en la factura.
/// </summary>
public static class Instantaneas
{
    /// <summary>IdTercero del cliente (Clientes.IdCliente), o null si no existe.</summary>
    public static Task<int?> TerceroDelClienteAsync(ISesionDatos s, int idCliente) =>
        s.ConsultarPrimeroAsync("SELECT IdTercero FROM Clientes WHERE IdCliente = ?", f => (int?)f.Entero("IdTercero"), idCliente);

    public static InstantaneaCliente DeTercero(Tercero t)
    {
        var fiscal = t.Domicilios.FirstOrDefault(d => d.Activo && d.TipoDomicilio.Contains("FISCAL", StringComparison.OrdinalIgnoreCase));
        var (direccion, cp, poblacion, provincia, pais) = fiscal is not null
            ? (fiscal.Direccion, fiscal.CodigoPostal, fiscal.Poblacion, fiscal.Provincia, fiscal.Pais ?? t.Pais)
            : (t.Direccion, t.CodigoPostal, t.Poblacion, t.Provincia, t.Pais);
        return new InstantaneaCliente(
            Recortar(t.Nif?.Trim().ToUpperInvariant(), 25),
            Recortar(NombreCliente(t.TipoPersona == TipoPersona.Fisica, t.NombrePersona, t.PrimerApellido, t.NombreComercial, t.RazonSocial, t.Nombre), 150),
            Recortar(string.IsNullOrWhiteSpace(t.RazonSocial) ? t.Nombre : t.RazonSocial, 200),
            PaisIso(pais),
            TipoIdentificacionAeat(t.TipoIdentificacion),
            Recortar(direccion, 255), Recortar(cp, 20), Recortar(poblacion, 100), Recortar(provincia, 100), Recortar(t.Email, 254));
    }

    /// <summary>
    /// Nombre del cliente que se congela en Facturas.Nombre y que llevan los apuntes (propietario 2026-11-08): persona
    /// física, nombre y primer apellido; el resto, nombre comercial o, si no tiene, razón social. Sin esos datos, el nombre
    /// general del tercero. La razón social se congela aparte: es la que sale en el PDF.
    /// </summary>
    public static string NombreCliente(bool personaFisica, string? nombrePersona, string? primerApellido, string? nombreComercial, string? razonSocial, string? nombre)
    {
        static string? Dato(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        var propio = personaFisica
            ? Dato(string.Join(' ', new[] { Dato(nombrePersona), Dato(primerApellido) }.Where(x => x is not null)))
            : Dato(nombreComercial) ?? Dato(razonSocial);
        return propio ?? Dato(nombre) ?? Dato(razonSocial) ?? "";
    }

    /// <summary>
    /// País en ISO 3166-1 alfa-2 (Facturas.PaisCliente). Terceros guarda hasta 3 caracteres: ES, ESP o el código
    /// numérico 724 del ERP. Lo que no se reconoce queda vacío (se trata como España).
    /// </summary>
    public static string? PaisIso(string? pais)
    {
        var p = pais?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(p)) return null;
        if (p.Length == 2 && p.All(char.IsAsciiLetterUpper)) return p;
        return p switch
        {
            "ESP" or "724" => "ES",
            "FRA" or "250" => "FR",
            "PRT" or "620" => "PT",
            "DEU" or "276" => "DE",
            "ITA" or "380" => "IT",
            "GBR" or "826" => "GB",
            "AND" or "020" or "20" => "AD",
            "BEL" or "056" or "56" => "BE",
            "NLD" or "528" => "NL",
            "CHE" or "756" => "CH",
            "USA" or "840" => "US",
            _ when p.Length == 3 && p.All(char.IsAsciiLetterUpper) => Alfa2DeAlfa3(p),
            _ => null
        };
    }

    /// <summary>
    /// Alfa-2 de un código ISO 3166 alfa-3 (los del parte de viajeros de Avaibook: ARG, CHN…; facturacion/reservas 2026-12-14 09:38),
    /// con las regiones que conoce .NET; null si no lo reconoce.
    /// </summary>
    private static string? Alfa2DeAlfa3(string alfa3) => _alfa3.Value.GetValueOrDefault(alfa3);

    private static readonly Lazy<Dictionary<string, string>> _alfa3 = new(() =>
    {
        var mapa = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var cultura in System.Globalization.CultureInfo.GetCultures(System.Globalization.CultureTypes.SpecificCultures))
        {
            try
            {
                var region = new System.Globalization.RegionInfo(cultura.Name);
                if (region.ThreeLetterISORegionName.Length == 3 && region.TwoLetterISORegionName.Length == 2)
                    mapa.TryAdd(region.ThreeLetterISORegionName, region.TwoLetterISORegionName.ToUpperInvariant());
            }
            catch (ArgumentException)
            {
                // Cultura sin región: no aporta país.
            }
        }
        return mapa;
    });

    /// <summary>
    /// Tipo de identificación AEAT para identificadores extranjeros (Facturas.TipoIdentificacionCliente); null para el
    /// NIF español (vacío, NIF, CIF o NIE).
    /// </summary>
    public static byte? TipoIdentificacionAeat(string? tipo) => tipo?.Trim().ToUpperInvariant() switch
    {
        null or "" or "NIF" or "CIF" or "NIE" => null,
        "VAT" or "NIF-IVA" or "NIFIVA" or "IVA" => 2,
        "PASAPORTE" => 3,
        "DOCUMENTO OFICIAL" or "DNI EXTRANJERO" => 4,
        "CERTIFICADO DE RESIDENCIA" or "RESIDENCIA" => 5,
        "NO CENSADO" => 7,
        _ => 6
    };

    private static string? Recortar(string? texto, int maximo)
    {
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length <= maximo ? t : t[..maximo];
    }
}
