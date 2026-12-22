using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ProConta.Nucleo.Resultados;

namespace ProConta.Informes.MayorWeb;

/// <summary>Resultado de una publicación: la dirección de la página (sin la clave), el commit subido y si GitHub ya la sirve.</summary>
public sealed record PublicacionWeb(string Url, string Commit, bool Publicada);

/// <summary>
/// Sube la página del mayor interactivo a un repositorio de GitHub y la publica con GitHub Pages (informes/mayor-interactivo), con el API REST
/// y un token de acceso limitado a ese repositorio (permisos Contents y Pages de lectura y escritura).
/// Cada publicación deja la rama con un solo commit sin padres (index.html y .nojekyll) y la fuerza sobre la anterior, para que el repositorio,
/// que es público, no guarde las versiones anteriores de la contabilidad cifrada.
/// Si GitHub Pages no está activo y la conexión tiene una dirección propia fuera de github.io, la página la sirve otro servicio conectado al
/// repositorio (Cloudflare Pages, con el repositorio privado): se sube igual y se espera a que esa dirección sirva la versión nueva.
/// </summary>
public sealed class PublicadorGitHubPages(HttpClient http, Func<TimeSpan, CancellationToken, Task>? esperar = null)
{
    private const string Api = "https://api.github.com";
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar = esperar ?? Task.Delay;

    /// <summary>Tiempo máximo esperando a que GitHub Pages sirva la versión nueva.</summary>
    public TimeSpan EsperaMaxima { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>¿Es «propietario/repositorio» (p. ej. DinamicaTech/mayor)?</summary>
    public static bool RepositorioValido(string? repositorio) =>
        repositorio?.Split('/') is [var p, var r] && p.Length > 0 && r.Length > 0 && (p + r).All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    /// <summary>Comprueba que el token entra en el repositorio y puede escribir en él, sin cambiar nada.</summary>
    /// <summary>¿La dirección es de un servicio que no es GitHub Pages (https y fuera de github.io)?</summary>
    public static bool DireccionExterna(string? direccion) =>
        Uri.TryCreate(direccion, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
        && !u.Host.EndsWith(".github.io", StringComparison.OrdinalIgnoreCase);

    public async Task<Resultado<string>> ProbarAsync(string repositorio, string token, string? direccion = null, CancellationToken cancelacion = default)
    {
        var repo = await PedirAsync(HttpMethod.Get, $"/repos/{repositorio}", token, null, repositorio, cancelacion);
        if (!repo.EsCorrecto) return Resultado<string>.Fallo(repo.Errores);
        var r = repo.Valor.Json!;
        if (r["permissions"]?["push"]?.GetValue<bool>() == false)
            return Resultado<string>.Fallo(SinPermiso(repositorio, "escribir en el repositorio (permiso «Contents»)"));
        var privado = r["private"]?.GetValue<bool>() == true;
        var pages = await PedirAsync(HttpMethod.Get, $"/repos/{repositorio}/pages", token, null, repositorio, cancelacion, HttpStatusCode.NotFound);
        if (!pages.EsCorrecto) return Resultado<string>.Fallo(pages.Errores);
        var url = pages.Valor.Json?["html_url"]?.GetValue<string>();
        return Resultado<string>.Correcto($"Conexión correcta: el token entra en {repositorio} ({(privado ? "privado" : "público")}) y puede escribir. " +
            (url is not null ? $"La página se publica con GitHub Pages en {url}."
                : DireccionExterna(direccion) ? $"GitHub Pages no está activo: la página la publica el servicio conectado al repositorio en {direccion}."
                : "GitHub Pages aún no está activado: lo activará la primera publicación.") + " No se ha cambiado nada.");
    }

    /// <summary>Sube la página, activa GitHub Pages si hace falta y espera a que la sirva (hasta <see cref="EsperaMaxima"/>).</summary>
    public async Task<Resultado<PublicacionWeb>> PublicarAsync(string repositorio, string token, string html, string mensaje,
        IProgress<string>? progreso = null, CancellationToken cancelacion = default, string? direccion = null)
    {
        var repo = await PedirAsync(HttpMethod.Get, $"/repos/{repositorio}", token, null, repositorio, cancelacion);
        if (!repo.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(repo.Errores);
        var rama = repo.Valor.Json!["default_branch"]?.GetValue<string>() is { Length: > 0 } b ? b : "main";

        // Un repositorio recién creado está vacío y el API de Git no deja crear objetos en él: el primer fichero entra con el API de contenidos.
        var referencia = await PedirAsync(HttpMethod.Get, $"/repos/{repositorio}/git/ref/heads/{rama}", token, null, repositorio, cancelacion,
            HttpStatusCode.NotFound, HttpStatusCode.Conflict);
        if (!referencia.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(referencia.Errores);
        if (referencia.Valor.Json is null)
        {
            progreso?.Report("Creando la rama del repositorio…");
            var inicial = await PedirAsync(HttpMethod.Put, $"/repos/{repositorio}/contents/.nojekyll", token,
                new JsonObject { ["message"] = "Inicio", ["content"] = Convert.ToBase64String("\n"u8.ToArray()), ["branch"] = rama }, repositorio, cancelacion);
            if (!inicial.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(inicial.Errores);
        }

        // GitHub Pages: si ya está activo y tiene dominio propio (p. ej. mayor.dinamica.tech, puesto en Settings › Pages), su fichero CNAME va
        // también en el commit: sin él, al sustituir la rama, GitHub quitaría el dominio.
        var pages = await PedirAsync(HttpMethod.Get, $"/repos/{repositorio}/pages", token, null, repositorio, cancelacion, HttpStatusCode.NotFound);
        if (!pages.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(pages.Errores);
        var dominio = pages.Valor.Json?["cname"]?.GetValue<string>() is { Length: > 0 } d ? d.Trim() : null;
        var externa = pages.Valor.Json is null && DireccionExterna(direccion);

        progreso?.Report("Subiendo la página a GitHub…");
        var blob = await PedirAsync(HttpMethod.Post, $"/repos/{repositorio}/git/blobs", token,
            new JsonObject { ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(html)), ["encoding"] = "base64" }, repositorio, cancelacion);
        if (!blob.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(blob.Errores);
        var vacio = await PedirAsync(HttpMethod.Post, $"/repos/{repositorio}/git/blobs", token,
            new JsonObject { ["content"] = "\n", ["encoding"] = "utf-8" }, repositorio, cancelacion);
        if (!vacio.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(vacio.Errores);
        var ficheros = new JsonArray(
            new JsonObject { ["path"] = "index.html", ["mode"] = "100644", ["type"] = "blob", ["sha"] = Sha(blob) },
            new JsonObject { ["path"] = ".nojekyll", ["mode"] = "100644", ["type"] = "blob", ["sha"] = Sha(vacio) });
        if (dominio is not null)
        {
            var cname = await PedirAsync(HttpMethod.Post, $"/repos/{repositorio}/git/blobs", token,
                new JsonObject { ["content"] = dominio + "\n", ["encoding"] = "utf-8" }, repositorio, cancelacion);
            if (!cname.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(cname.Errores);
            ficheros.Add(new JsonObject { ["path"] = "CNAME", ["mode"] = "100644", ["type"] = "blob", ["sha"] = Sha(cname) });
        }
        var arbol = await PedirAsync(HttpMethod.Post, $"/repos/{repositorio}/git/trees", token, new JsonObject { ["tree"] = ficheros }, repositorio, cancelacion);
        if (!arbol.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(arbol.Errores);
        var commit = await PedirAsync(HttpMethod.Post, $"/repos/{repositorio}/git/commits", token,
            new JsonObject { ["message"] = mensaje, ["tree"] = Sha(arbol), ["parents"] = new JsonArray() }, repositorio, cancelacion);
        if (!commit.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(commit.Errores);
        var sha = Sha(commit);
        var forzar = await PedirAsync(HttpMethod.Patch, $"/repos/{repositorio}/git/refs/heads/{rama}", token,
            new JsonObject { ["sha"] = sha, ["force"] = true }, repositorio, cancelacion);
        if (!forzar.EsCorrecto) return Resultado<PublicacionWeb>.Fallo(forzar.Errores);

        if (externa) return await EsperarDireccionAsync(direccion!, sha, html, repositorio, progreso, cancelacion);

        // GitHub Pages: se activa sobre la raíz de la rama la primera vez.
        var url = pages.Valor.Json?["html_url"]?.GetValue<string>();
        if (pages.Valor.Json is null)
        {
            // Activar Pages con el API pide además el permiso «Administration», que el token no lleva para no poder tocar la configuración
            // del repositorio: si GitHub lo rechaza, la página ya está subida y basta con activarlo a mano una vez.
            progreso?.Report("Activando GitHub Pages en el repositorio…");
            var alta = await PedirAsync(HttpMethod.Post, $"/repos/{repositorio}/pages", token,
                new JsonObject { ["source"] = new JsonObject { ["branch"] = rama, ["path"] = "/" } }, repositorio, cancelacion);
            if (!alta.EsCorrecto)
                return Resultado<PublicacionWeb>.Fallo(alta.Error!.Codigo == "GitHubPages.SinPermiso"
                    ? new Error("GitHubPages.PagesSinActivar", "He subido la página, pero GitHub Pages no está activado en el repositorio.", repositorio,
                        "El token no puede activarlo: GitHub pide para eso el permiso «Administration», que el token no lleva a propósito.",
                        $"Actívalo una vez a mano: en GitHub, el repositorio › Settings › Pages › «Branch», elige «{rama}» y «/ (root)» y pulsa «Save». Después vuelve a publicar.",
                        alta.Error.DetalleTecnico)
                    : alta.Error!);
            url = alta.Valor.Json?["html_url"]?.GetValue<string>();
        }
        url ??= $"https://{repositorio.Split('/')[0].ToLowerInvariant()}.github.io/{repositorio.Split('/')[1]}/";
        if (!url.EndsWith('/')) url += "/";

        progreso?.Report("Esperando a que GitHub publique la página…");
        var limite = DateTime.UtcNow + EsperaMaxima;
        while (true)
        {
            var build = await PedirAsync(HttpMethod.Get, $"/repos/{repositorio}/pages/builds/latest", token, null, repositorio, cancelacion, HttpStatusCode.NotFound);
            if (build.EsCorrecto && build.Valor.Json is { } j && j["commit"]?.GetValue<string>() == sha)
            {
                var estado = j["status"]?.GetValue<string>();
                if (estado == "built") return Resultado<PublicacionWeb>.Correcto(new PublicacionWeb(url, sha, true));
                if (estado == "errored")
                    return Resultado<PublicacionWeb>.Fallo(new Error("GitHubPages.Publicacion", "GitHub ha recibido la página pero no ha podido publicarla.", repositorio,
                        j["error"]?["message"]?.GetValue<string>() ?? "GitHub Pages ha dado un error al publicar.",
                        "Vuelve a publicar dentro de unos minutos; si se repite, mira en GitHub › el repositorio › Actions qué dice la publicación."));
            }
            if (DateTime.UtcNow >= limite) return Resultado<PublicacionWeb>.Correcto(new PublicacionWeb(url, sha, false));
            await _esperar(TimeSpan.FromSeconds(5), cancelacion);
        }
    }

    /// <summary>
    /// Publicación por otro servicio (Cloudflare Pages): espera a que la dirección sirva esta versión, reconocida por un trozo de su bloque cifrado,
    /// que cambia en cada publicación. La petición va sin el token de GitHub.
    /// </summary>
    private async Task<Resultado<PublicacionWeb>> EsperarDireccionAsync(string direccion, string sha, string html, string repositorio,
        IProgress<string>? progreso, CancellationToken cancelacion)
    {
        var url = direccion.EndsWith('/') ? direccion : direccion + "/";
        var m = Regex.Match(html, @"<script id=""datos""[^>]*>\s*([A-Za-z0-9+/=]{16,})");
        var marca = m.Success ? m.Groups[1].Value[..Math.Min(64, m.Groups[1].Value.Length)] : html;
        progreso?.Report($"Esperando a que {new Uri(url).Host} publique la página…");
        var limite = DateTime.UtcNow + EsperaMaxima;
        while (true)
        {
            try
            {
                using var peticion = new HttpRequestMessage(HttpMethod.Get, $"{url}?v={sha[..Math.Min(7, sha.Length)]}");
                peticion.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
                using var respuesta = await http.SendAsync(peticion, cancelacion);
                if (respuesta.IsSuccessStatusCode && (await respuesta.Content.ReadAsStringAsync(cancelacion)).Contains(marca, StringComparison.Ordinal))
                    return Resultado<PublicacionWeb>.Correcto(new PublicacionWeb(url, sha, true));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancelacion.IsCancellationRequested) { }
            if (DateTime.UtcNow >= limite) return Resultado<PublicacionWeb>.Correcto(new PublicacionWeb(url, sha, false));
            await _esperar(TimeSpan.FromSeconds(5), cancelacion);
        }
    }

    private static string Sha(Resultado<Respuesta> r) => r.Valor.Json!["sha"]!.GetValue<string>();

    private sealed record Respuesta(HttpStatusCode Estado, JsonNode? Json);

    /// <summary>Hace la petición; los estados de <paramref name="aceptados"/> no son error y devuelven Json null.</summary>
    private async Task<Resultado<Respuesta>> PedirAsync(HttpMethod metodo, string ruta, string token, JsonNode? cuerpo, string repositorio,
        CancellationToken cancelacion, params HttpStatusCode[] aceptados)
    {
        using var peticion = new HttpRequestMessage(metodo, Api + ruta);
        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        peticion.Headers.Accept.ParseAdd("application/vnd.github+json");
        peticion.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        peticion.Headers.UserAgent.ParseAdd("ProContaVF");
        if (cuerpo is not null) peticion.Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");
        HttpResponseMessage respuesta;
        try { respuesta = await http.SendAsync(peticion, cancelacion); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancelacion.IsCancellationRequested)
        {
            return Resultado<Respuesta>.Fallo(new Error("GitHubPages.SinConexion", "No he podido conectar con GitHub.", repositorio,
                "No hay conexión a Internet o GitHub no ha contestado a tiempo.", "Comprueba la conexión y vuelve a intentarlo.", DetalleTecnico: $"{metodo} {ruta}: {ex.Message}"));
        }
        using (respuesta)
        {
            var texto = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (aceptados.Contains(respuesta.StatusCode)) return Resultado<Respuesta>.Correcto(new Respuesta(respuesta.StatusCode, null));
            if (respuesta.IsSuccessStatusCode)
                return Resultado<Respuesta>.Correcto(new Respuesta(respuesta.StatusCode, texto.Length == 0 ? new JsonObject() : JsonNode.Parse(texto)));
            var detalle = $"{metodo} {ruta}: HTTP {(int)respuesta.StatusCode} {MensajeGitHub(texto)}";
            return Resultado<Respuesta>.Fallo(respuesta.StatusCode switch
            {
                HttpStatusCode.Unauthorized => new Error("GitHubPages.TokenNoValido", "GitHub no acepta el token guardado.", repositorio,
                    "El token no es correcto, ha caducado o se ha borrado en GitHub.",
                    "Crea un token nuevo (haz clic en la etiqueta «Token» de Parámetros y tablas › Integraciones › «GitHub Pages · Conexión» para ver cómo) y guárdalo allí.", detalle),
                HttpStatusCode.NotFound => new Error("GitHubPages.RepositorioNoEncontrado", $"GitHub no encuentra el repositorio {repositorio} o el token no puede verlo.", repositorio,
                    "El nombre no coincide con el del repositorio, o el token no tiene acceso a él.",
                    "Revisa «Repositorio» (propietario/nombre, como en la dirección de GitHub) y que el token tenga marcado ese repositorio en «Repository access».", detalle),
                HttpStatusCode.Forbidden or (HttpStatusCode)422 when ruta.Contains("/pages", StringComparison.Ordinal) =>
                    SinPermiso(repositorio, "activar GitHub Pages (permiso «Pages»)", detalle),
                HttpStatusCode.Forbidden => SinPermiso(repositorio, "escribir en el repositorio (permiso «Contents»)", detalle),
                _ => new Error("GitHubPages.Respuesta", "GitHub ha rechazado la publicación.", repositorio, $"GitHub ha contestado con el error {(int)respuesta.StatusCode}.",
                    "Vuelve a intentarlo dentro de unos minutos; si se repite, pulsa «Copiar» y envíaselo a quien te da soporte.", detalle),
            });
        }
    }

    private static Error SinPermiso(string repositorio, string que, string? detalle = null) =>
        new("GitHubPages.SinPermiso", $"El token entra en GitHub pero no le deja {que}.", repositorio,
            "Al crear el token no se le dio ese permiso, o el repositorio es privado en el plan gratuito de GitHub (GitHub Pages pide que sea público).",
            "En GitHub › Settings › Developer settings › Personal access tokens, edita el token y pon «Contents» y «Pages» en «Read and write»; " +
            "si el repositorio es privado, hazlo público o publica con Cloudflare Pages poniendo su dirección en «Dirección de la página».", detalle);

    private static string MensajeGitHub(string texto)
    {
        try { return JsonNode.Parse(texto)?["message"]?.GetValue<string>() ?? ""; }
        catch (JsonException) { return texto.Length > 200 ? texto[..200] : texto; }
    }
}
