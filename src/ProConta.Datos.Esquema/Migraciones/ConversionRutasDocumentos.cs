using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Ficheros;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Una ruta guardada que no cuelga de ninguna de las dos raíces y se queda como estaba.</summary>
public sealed record RutaFueraDeRaices(string Tabla, string Columna, string Clave, string Ruta);

/// <summary>Resultado de convertir las rutas: cuántas han cambiado y cuáles no cuelgan de ninguna raíz.</summary>
public sealed record InformeConversionRutas(int Convertidas, IReadOnlyList<RutaFueraDeRaices> Fuera, string? AvisoRaices);

/// <summary>
/// Conversión de las rutas completas de documentos guardadas en la BD a rutas con la marca de su raíz, <c>%DOCUMENTOS%\…</c> o
/// <c>%NAS%\…</c> (plataforma/configuracion/raices-documentos 2026-12-21). Solo toca las rutas completas: las relativas ya se entienden
/// dentro de su carpeta y no cambian. Las que no cuelgan de ninguna raíz se quedan como estaban y se devuelven para avisar.
/// </summary>
public static class ConversionRutasDocumentos
{
    /// <summary>Columnas con rutas de documentos y la clave de su tabla (para el aviso). Las rutas técnicas (copias, ContaSol, ERP) no entran.</summary>
    public static IReadOnlyList<(string Tabla, string Clave, string Columna)> Columnas { get; } =
    [
        ("Sociedades", "IdSociedad", "Logo"),
        ("SociedadesEjercicios", "IdSociedadEjercicio", "CarpetaFacturasCompra"),
        ("SociedadesEjercicios", "IdSociedadEjercicio", "CarpetaBancos"),
        ("FacturasCompra", "IdRegistro", "ArchivoOriginal"),
        ("FacturasCompra", "IdRegistro", "Archivo"),
        ("Facturas", "IdFactura", "PDFFactura"),
        ("DocumentosVersiones", "IdVersionDocumento", "Ruta"),
        ("PresentacionesAeat", "IdPresentacionAeat", "RutaPdf"),
        ("RemesasSEPA", "IdRemesaSEPA", "Fichero"),
        ("LotesImportacionBancaria", "IdLoteImportacionBancaria", "RutaOrigen"),
    ];

    /// <summary>Largo de las columnas de ruta (todas son TEXT(255)).</summary>
    private const int Largo = 255;

    /// <summary>
    /// Raíces de la BD tal como las guarda: la carpeta de documentos (si todas las empresas tienen la misma) y la del NAS de la configuración
    /// general. Si las empresas tienen carpetas distintas, no hay raíz de documentos y se explica en el aviso.
    /// </summary>
    public static async Task<(RaicesDocumentos Raices, string? Aviso)> RaicesBdAsync(ISesionDatos s, string? rutaBd)
    {
        var esquema = s.LeerEsquema();
        var documentos = new List<string>();
        if (esquema.ExisteColumna("Sociedades", "RutaDocumentos"))
            foreach (var r in await s.ConsultarAsync("SELECT RutaDocumentos FROM Sociedades WHERE RutaDocumentos Is Not Null", f => f.Texto("RutaDocumentos")))
                if (!string.IsNullOrWhiteSpace(r) && (Path.IsPathFullyQualified(r.Trim()) || rutaBd is not null))
                    documentos.Add(rutaBd is null ? r.Trim() : RaicesFicheros.RaizDocumentosBd(r, rutaBd));
        var distintas = documentos.Select(d => d.TrimEnd('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string? nas = null;
        if (esquema.ExisteColumna("Configuracion", "RutaNas"))
            nas = await s.EscalarAsync("SELECT TOP 1 RutaNas FROM Configuracion") as string;
        string? aviso = distintas.Count > 1
            ? $"Las empresas tienen carpetas de documentos distintas ({string.Join(", ", distintas)}), así que no he convertido las rutas que cuelgan de ellas: " +
              "siguen siendo rutas completas. Funcionan igual en este equipo; para que otro puesto las encuentre, pon la misma carpeta de documentos en todas las empresas."
            : null;
        return (new RaicesDocumentos(distintas.Count == 1 ? distintas[0] : null, string.IsNullOrWhiteSpace(nas) ? null : nas.Trim()), aviso);
    }

    /// <summary>
    /// Carpeta del NAS que se deduce de las carpetas de compras guardadas con ruta completa (lo que va delante de «\&lt;año&gt;\Proveedores»), la
    /// más repetida; null si no hay ninguna o si cae dentro de la carpeta de documentos (entonces no hace falta).
    /// </summary>
    public static async Task<string?> DeducirNasAsync(ISesionDatos s, string? raizDocumentos)
    {
        if (!s.LeerEsquema().ExisteColumna("SociedadesEjercicios", "CarpetaFacturasCompra")) return null;
        var carpetas = await s.ConsultarAsync("SELECT CarpetaFacturasCompra FROM SociedadesEjercicios WHERE CarpetaFacturasCompra Is Not Null",
            f => f.Texto("CarpetaFacturasCompra"));
        return DeducirNas(carpetas, raizDocumentos);
    }

    /// <inheritdoc cref="DeducirNasAsync"/>
    public static string? DeducirNas(IEnumerable<string?> carpetasCompras, string? raizDocumentos)
    {
        var candidatas = carpetasCompras
            .Select(c => (c ?? "").Trim())
            .Where(c => c.Length > 0 && Path.IsPathFullyQualified(c))
            .Select(c => _proveedores.Match(c))
            .Where(m => m.Success && m.Groups[1].Value.Length > 0)
            .Select(m => m.Groups[1].Value.TrimEnd('\\', '/'))
            .Where(n => raizDocumentos is null || !RaicesFicheros.Dentro(n, raizDocumentos))
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        return candidatas?.Key;
    }

    private static readonly Regex _proveedores = new(@"^(.*?)[\\/]\d{4}[\\/]Proveedores[\\/]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Convierte las rutas completas de las <see cref="Columnas"/> que cuelgan de una raíz. Devuelve el informe.</summary>
    public static async Task<InformeConversionRutas> ConvertirAsync(ISesionDatos s, RaicesDocumentos raices, string? avisoRaices = null, Func<string, bool>? existe = null)
    {
        existe ??= File.Exists;
        var esquema = s.LeerEsquema();
        var convertidas = 0;
        var fuera = new List<RutaFueraDeRaices>();
        foreach (var (tabla, clave, columna) in Columnas)
        {
            if (!esquema.ExisteColumna(tabla, columna) || !esquema.ExisteColumna(tabla, clave)) continue;
            var filas = await s.ConsultarAsync($"SELECT [{clave}] AS Clave, [{columna}] AS Ruta FROM [{tabla}] WHERE [{columna}] Is Not Null",
                f => (Clave: f.Texto("Clave") ?? "", Ruta: f.Texto("Ruta") ?? ""));
            foreach (var (id, ruta) in filas)
            {
                var t = ruta.Trim();
                if (t.Length == 0 || !Path.IsPathFullyQualified(t)) continue;
                var nueva = RaicesFicheros.ParaGuardar(raices, t);
                if (nueva == t) nueva = RecolocarEnNas(raices.Nas, t, existe) ?? t;
                if (nueva == t || nueva.Length > Largo)
                {
                    fuera.Add(new(tabla, columna, id, t));
                    continue;
                }
                convertidas += await s.EjecutarAsync($"UPDATE [{tabla}] SET [{columna}] = ? WHERE [{clave}] = ? AND [{columna}] = ?", nueva, Clave(esquema, tabla, clave, id), ruta);
            }
        }
        return new(convertidas, fuera, avisoRaices);
    }

    /// <summary>
    /// Ruta antigua que no cuelga de ninguna raíz (p. ej. D:\SynologyBox\2025\Proveedores\… sin «SynologyDrive»): si el mismo
    /// fichero existe en la carpeta del NAS a partir de la carpeta del año, devuelve <c>%NAS%\&lt;año&gt;\…</c>; si no, null.
    /// </summary>
    public static string? RecolocarEnNas(string? nas, string ruta, Func<string, bool> existe)
    {
        if (string.IsNullOrWhiteSpace(nas)) return null;
        var m = _anio.Match(ruta);
        if (!m.Success) return null;
        var resto = ruta[(m.Index + 1)..].Replace('/', '\\');
        var candidata = Path.Combine(nas.Trim(), resto.Replace('\\', Path.DirectorySeparatorChar));
        return existe(candidata) ? RaicesFicheros.MarcaNas + "\\" + resto : null;
    }

    private static readonly Regex _anio = new(@"[\\/](19|20)\d{2}[\\/]", RegexOptions.CultureInvariant);

    /// <summary>¿Queda alguna ruta completa que cuelgue de una raíz? (para no repetir la conversión).</summary>
    public static async Task<bool> HayConvertiblesAsync(ISesionDatos s, RaicesDocumentos raices)
    {
        var esquema = s.LeerEsquema();
        foreach (var (tabla, clave, columna) in Columnas)
        {
            if (!esquema.ExisteColumna(tabla, columna) || !esquema.ExisteColumna(tabla, clave)) continue;
            foreach (var ruta in await s.ConsultarAsync($"SELECT [{columna}] AS Ruta FROM [{tabla}] WHERE [{columna}] Is Not Null", f => f.Texto("Ruta") ?? ""))
            {
                var t = ruta.Trim();
                if (t.Length > 0 && Path.IsPathFullyQualified(t) && RaicesFicheros.ParaGuardar(raices, t) is var n && n != t && n.Length <= Largo) return true;
            }
        }
        return false;
    }

    /// <summary>La clave con el tipo de su columna (numérica o de texto), para el WHERE.</summary>
    private static object Clave(EsquemaFisico esquema, string tabla, string clave, string valor)
    {
        var tipo = esquema.Tabla(tabla)?.Columna(clave)?.Tipo ?? "";
        return tipo.StartsWith("TEXT", StringComparison.OrdinalIgnoreCase) ? valor : int.Parse(valor, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Avisos para el operador: cuántas rutas no cuelgan de ninguna raíz, con unos ejemplos y el fichero con la lista completa (si se ha
    /// podido escribir junto a la BD).
    /// </summary>
    public static IReadOnlyList<string> Avisos(InformeConversionRutas informe, string? rutaBd, DateTime ahora)
    {
        var avisos = new List<string>();
        if (informe.AvisoRaices is { } a) avisos.Add(a);
        if (informe.Fuera.Count == 0) return avisos;
        string? fichero = null;
        if (rutaBd is not null)
        {
            try
            {
                fichero = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(rutaBd))!, $"rutas-fuera-de-raices-{ahora:yyyyMMdd-HHmmss}.txt");
                var texto = new StringBuilder("Rutas de documentos que no cuelgan de la carpeta de documentos ni de la del NAS (se han quedado como estaban)")
                    .AppendLine().AppendLine("Tabla\tCampo\tRegistro\tRuta");
                foreach (var f in informe.Fuera) texto.Append(f.Tabla).Append('\t').Append(f.Columna).Append('\t').Append(f.Clave).Append('\t').AppendLine(f.Ruta);
                File.WriteAllText(fichero, texto.ToString(), Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { fichero = null; }
        }
        avisos.Add($"{informe.Fuera.Count} {(informe.Fuera.Count == 1 ? "ruta de documento no cuelga" : "rutas de documentos no cuelgan")} de la carpeta de documentos ni de la del NAS, " +
            "así que se quedan como estaban: en este equipo funcionan igual, pero otro puesto no las encontrará." +
            (fichero is null ? "" : $" La lista completa está en {fichero}.") +
            " Si son ficheros que quieres usar desde el otro puesto, muévelos dentro de una de las dos carpetas.");
        foreach (var f in informe.Fuera.Take(10)) avisos.Add($"  {f.Tabla}.{f.Columna} ({f.Clave}): {f.Ruta}");
        if (informe.Fuera.Count > 10) avisos.Add($"  … y {informe.Fuera.Count - 10} más.");
        return avisos;
    }
}
