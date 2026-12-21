using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Ficheros;
using ProConta.Nucleo.Resultados;

namespace ProConta.Plataforma.Configuracion;

/// <summary>
/// Raíces de las rutas de documentos de este equipo (plataforma/configuracion/raices-documentos): las de la BD abierta (carpeta de documentos
/// de la empresa y carpeta del NAS) con, encima, dónde las ve este equipo según su configuración local («Carpetas en este equipo»).
/// </summary>
public static class RaicesEquipo
{
    /// <summary>Raíces de la BD (tal como las guarda) combinadas con las de la configuración local.</summary>
    public static async Task<RaicesDocumentos> LeerAsync(IBaseDatos bd, ConfiguracionLocal? local, CancellationToken cancelacion = default)
    {
        var (raices, _) = await bd.EjecutarAsync(s => ConversionRutasDocumentos.RaicesBdAsync(s, bd.Ruta), cancelacion);
        return Combinar(raices, local);
    }

    /// <summary>
    /// Pone encima de las raíces de la BD las de este equipo, cada una solo si se situó para la misma carpeta que guarda ahora la BD (así la
    /// copia de pruebas, con otra carpeta de documentos, no se desvía a la de producción).
    /// </summary>
    public static RaicesDocumentos Combinar(RaicesDocumentos bd, ConfiguracionLocal? local) => bd with
    {
        DocumentosLocal = Aplicable(local?.RaizDocumentos, bd.DocumentosBd),
        NasLocal = Aplicable(local?.RaizNas, bd.NasBd),
    };

    private static string? Aplicable(RaizEnEsteEquipo? raiz, string? enBd) =>
        raiz is not null && enBd is not null && !string.IsNullOrWhiteSpace(raiz.EnEsteEquipo)
        && string.Equals(raiz.EnBd.Trim().TrimEnd('\\', '/'), enBd.Trim().TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)
            ? raiz.EnEsteEquipo.Trim()
            : null;

    /// <summary>
    /// Comprueba lo que se quiere guardar: cada carpeta indicada tiene que ser una ruta completa (o de red) y existir desde este equipo.
    /// Vacía es válida: se usa la de la BD.
    /// </summary>
    public static IReadOnlyList<string> Comprobar(string? documentos, string? nas, Func<string, bool>? existe = null)
    {
        existe ??= Directory.Exists;
        var problemas = new List<string>();
        foreach (var (nombre, ruta) in new[] { ("La carpeta de documentos", documentos), ("La carpeta del NAS", nas) })
        {
            var t = (ruta ?? "").Trim();
            if (t.Length == 0) continue;
            if (!Path.IsPathFullyQualified(t))
                problemas.Add($"{nombre} tiene que ser una ruta completa, con unidad (D:\\…) o de red (\\\\EQUIPO\\…): «{t}» no lo es. Usa «Examinar…» para elegirla.");
            else if (!existe(t))
                problemas.Add($"{nombre} «{t}» no existe o no está disponible desde este equipo. Comprueba que la carpeta compartida está accesible (ábrela en el Explorador) o elige otra con «Examinar…».");
        }
        return problemas;
    }

    /// <summary>
    /// Guarda en la configuración local dónde ve este equipo cada raíz (vacía: donde dice la BD), conservando el resto de la configuración.
    /// </summary>
    public static Resultado<ConfiguracionLocal> Guardar(IAlmacenConfiguracionLocal almacen, RaicesDocumentos bd, string? documentos, string? nas)
    {
        try
        {
            ConfiguracionLocal actual;
            try { actual = almacen.Leer() ?? new ConfiguracionLocal(); }
            catch (InvalidDataException) { actual = new ConfiguracionLocal(); } // dañada: se rehace con lo que se guarda ahora
            var nueva = actual with
            {
                RaizDocumentos = Nueva(bd.DocumentosBd, documentos),
                RaizNas = Nueva(bd.NasBd, nas),
            };
            almacen.Guardar(nueva);
            return Resultado<ConfiguracionLocal>.Correcto(nueva);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<ConfiguracionLocal>.Fallo(new Error("Configuracion.RaicesNoGuardadas", "No he podido guardar las carpetas de este equipo.", almacen.Ruta,
                ex is UnauthorizedAccessException ? "No tienes permiso para escribir el fichero de configuración del equipo." : "El fichero de configuración del equipo está en uso o su carpeta no está disponible.",
                "Comprueba que tienes permiso en esa carpeta y vuelve a intentarlo."));
        }
    }

    private static RaizEnEsteEquipo? Nueva(string? enBd, string? enEsteEquipo) =>
        string.IsNullOrWhiteSpace(enBd) || string.IsNullOrWhiteSpace(enEsteEquipo) ? null : new RaizEnEsteEquipo(enBd.Trim(), enEsteEquipo.Trim());
}
