using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Informes.MayorWeb;

/// <summary>Conexión guardada de una sociedad con GitHub Pages (tabla ConexionesGitHubPages), con el token y la clave ya descifrados (null si no hay o no se pueden leer).</summary>
public sealed record ConexionGitHubPages(string? Repositorio, string? Token, bool TokenGuardado, string? Clave, string? Url,
    DateTime? UltimaPublicacion, string? OperadorUltimaPublicacion, string? ResumenUltimaPublicacion, string? HuellaPublicada = null)
{
    /// <summary>
    /// Dirección de la página: la escrita en la conexión o la que dio GitHub en la última publicación o, si no hay, la que le corresponde al repositorio
    /// en GitHub Pages. Fuera de github.io y sin GitHub Pages activo, la página la publica otro servicio (Cloudflare Pages).
    /// </summary>
    public string? Direccion => Url ?? (Repositorio?.Split('/') is [var p, var r] ? $"https://{p.ToLowerInvariant()}.github.io/{r}/" : null);

    /// <summary>El enlace completo para la gestoría: la dirección con la clave tras «#».</summary>
    public string? Enlace => Direccion is { } d && Clave is { } c ? ServicioMayorWeb.EnlaceCon(d, c) : null;
}

/// <summary>Resultado de «Publicar Mayor (web)»: el enlace con la clave, lo publicado y si GitHub ya lo sirve.</summary>
public sealed record ResultadoPublicacionMayorWeb(string Enlace, string Url, bool Publicada, int Asientos, IReadOnlyList<int> Ejercicios)
{
    public string Texto => string.Create(CultureInfo.InvariantCulture,
        $"{string.Join(" y ", Ejercicios)} · {Asientos} asientos{(Publicada ? "" : " · aún se estaba publicando")}");
}

/// <summary>
/// Informes › «Publicar Mayor (web)» (informes/mayor-interactivo): genera la página cifrada del ejercicio de trabajo y el anterior, la sube a
/// GitHub Pages con la conexión de la sociedad y apunta la publicación. La clave la genera el programa (aleatoria) y se guarda cifrada.
/// </summary>
public sealed class ServicioMayorWeb(IBaseDatos bd, PublicadorGitHubPages publicador)
{
    public const string Tabla = "ConexionesGitHubPages";
    public const string RutaConexion = "Parámetros y tablas › Integraciones › «GitHub Pages · Conexión»";

    public static string EnlaceCon(string direccion, string clave) => direccion.TrimEnd('#') + "#" + clave;

    public Task<ConexionGitHubPages?> ConexionAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT Repositorio, TokenProtegido, ClaveProtegida, UrlPagina, UltimaPublicacion, OperadorUltimaPublicacion, ResumenUltimaPublicacion, HuellaPublicada FROM {Tabla} WHERE IdSociedad = ?",
            f => new ConexionGitHubPages(f.Texto("Repositorio")?.Trim() is { Length: > 0 } r ? r : null,
                SecretoProtegido.Desproteger(f.Texto("TokenProtegido")), !string.IsNullOrWhiteSpace(f.Texto("TokenProtegido")),
                SecretoProtegido.Desproteger(f.Texto("ClaveProtegida")), f.Texto("UrlPagina")?.Trim() is { Length: > 0 } u ? u : null,
                f.FechaNula("UltimaPublicacion"), f.Texto("OperadorUltimaPublicacion"), f.Texto("ResumenUltimaPublicacion"),
                f.Texto("HuellaPublicada")?.Trim() is { Length: > 0 } h ? h : null), idSociedad));

    /// <summary>El repositorio y el token, o el error que dice qué falta y dónde ponerlo.</summary>
    internal static Resultado<(string Repositorio, string Token)> Credenciales(ConexionGitHubPages? c)
    {
        if (c?.Repositorio is not { } repo || !PublicadorGitHubPages.RepositorioValido(repo))
            return Resultado<(string, string)>.Fallo(new Error("GitHubPages.SinConexion", "No hay ningún repositorio de GitHub configurado para publicar el mayor.", null,
                "La conexión con GitHub Pages de esta sociedad está vacía.", $"Escribe el repositorio y el token en {RutaConexion} y guarda."));
        if (c.Token is not { } token)
            return Resultado<(string, string)>.Fallo(new Error("GitHubPages.SinToken", c.TokenGuardado ? "El token de GitHub guardado no se puede leer en este equipo." : "Falta el token de GitHub.",
                repo, "Sin token, el programa no puede subir la página.", $"Escribe el token en {RutaConexion} y guarda."));
        return Resultado<(string, string)>.Correcto((repo, token));
    }

    public async Task<Resultado<string>> ProbarAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var conexion = await ConexionAsync(idSociedad);
        var cred = Credenciales(conexion);
        return cred.EsCorrecto ? await publicador.ProbarAsync(cred.Valor.Repositorio, cred.Valor.Token, conexion!.Url, cancelacion) : Resultado<string>.Fallo(cred.Errores);
    }

    /// <summary>
    /// Pone una clave nueva: el enlace anterior deja de servir en cuanto se vuelva a publicar. Olvida la huella de la última publicación, para que
    /// la publicación automática vuelva a publicar con la clave nueva aunque la contabilidad no haya cambiado.
    /// </summary>
    public async Task<string> CambiarClaveAsync(string idSociedad)
    {
        var clave = GeneradorMayorWeb.NuevaClave();
        await bd.EnTransaccionAsync(async s =>
        {
            await AsegurarFilaAsync(s, idSociedad);
            await s.EjecutarAsync($"UPDATE {Tabla} SET ClaveProtegida = ?, HuellaPublicada = Null WHERE IdSociedad = ?", SecretoProtegido.Proteger(clave), idSociedad);
            return true;
        });
        return clave;
    }

    internal static async Task AsegurarFilaAsync(ISesionDatos s, string idSociedad)
    {
        if (Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", idSociedad), CultureInfo.InvariantCulture) == 0)
            await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad) VALUES (?)", idSociedad);
    }

    /// <summary>Lee la contabilidad que lleva la página: el ejercicio <paramref name="ejercicio"/> y el anterior.</summary>
    public Task<ContabilidadWeb> LeerAsync(string idSociedad, int ejercicio, string empresa, CancellationToken cancelacion = default) =>
        new LectorContabilidadWeb(bd).LeerAsync(idSociedad, ejercicio, empresa, DateTime.Now, cancelacion);

    /// <summary>Genera la página del ejercicio de trabajo y el anterior y la publica. Si la sociedad aún no tiene clave, la crea.</summary>
    public Task<Resultado<ResultadoPublicacionMayorWeb>> PublicarAsync(ContextoSociedadEjercicio trabajo, string empresa, Actor actor,
        IProgress<string>? progreso = null, CancellationToken cancelacion = default) =>
        PublicarAsync(trabajo.IdSociedad, trabajo.Ejercicio, empresa, actor, null, progreso, cancelacion);

    /// <summary>
    /// Genera la página del ejercicio <paramref name="ejercicio"/> y el anterior y la publica, con los <paramref name="datos"/> ya leídos si los
    /// hay. Si la sociedad aún no tiene clave, la crea. Apunta la publicación y la huella de sus datos (publicación automática).
    /// </summary>
    public async Task<Resultado<ResultadoPublicacionMayorWeb>> PublicarAsync(string idSociedad, int ejercicio, string empresa, Actor actor,
        ContabilidadWeb? datos, IProgress<string>? progreso = null, CancellationToken cancelacion = default)
    {
        var conexion = await ConexionAsync(idSociedad);
        var cred = Credenciales(conexion);
        if (!cred.EsCorrecto) return Resultado<ResultadoPublicacionMayorWeb>.Fallo(cred.Errores);
        var clave = conexion!.Clave ?? await CambiarClaveAsync(idSociedad);

        if (datos is null)
        {
            progreso?.Report($"Leyendo la contabilidad de {ejercicio - 1} y {ejercicio}…");
            datos = await LeerAsync(idSociedad, ejercicio, empresa, cancelacion);
        }
        progreso?.Report("Cifrando la página…");
        var html = await Task.Run(() => GeneradorMayorWeb.Html(datos, clave), cancelacion);
        var huella = GeneradorMayorWeb.Huella(datos);
        var asientos = datos.Ejercicios.Sum(e => e.Asientos.Count);
        var anios = datos.Ejercicios.Select(e => e.Anio).ToList();
        var r = await publicador.PublicarAsync(cred.Valor.Repositorio, cred.Valor.Token, html,
            string.Create(CultureInfo.InvariantCulture, $"Mayor {string.Join(" y ", anios)} a {datos.Generado:dd/MM/yyyy HH:mm}"), progreso, cancelacion, conexion.Url);
        if (!r.EsCorrecto) return Resultado<ResultadoPublicacionMayorWeb>.Fallo(r.Errores);
        var resultado = new ResultadoPublicacionMayorWeb(EnlaceCon(r.Valor.Url, clave), r.Valor.Url, r.Valor.Publicada, asientos, anios);
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            $"UPDATE {Tabla} SET UrlPagina = ?, UltimaPublicacion = ?, OperadorUltimaPublicacion = ?, ResumenUltimaPublicacion = ?, HuellaPublicada = ? WHERE IdSociedad = ?",
            Recortar(r.Valor.Url, 255), datos.Generado, Recortar(actor.Nombre, 100), Recortar(resultado.Texto, 255), huella, idSociedad));
        return Resultado<ResultadoPublicacionMayorWeb>.Correcto(resultado);
    }

    private static string Recortar(string t, int n) => t.Length > n ? t[..n] : t;
}
