using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Informes.MayorWeb;

/// <summary>
/// Parámetros y tablas › Integraciones › «GitHub Pages · Conexión» (informes/mayor-interactivo; regla «Integraciones»): el repositorio público
/// donde se publica el mayor interactivo, el token de GitHub (cifrado, como las demás claves) y la clave de la página, que genera el programa.
/// Enseña el enlace completo para la gestoría y deja probar la conexión y cambiar la clave.
/// </summary>
public sealed class ProveedorConexionGitHubPages(IBaseDatos bd, ServicioMayorWeb servicio) : ProveedorBase, IConEstadoConexion
{
    private const string Tabla = ServicioMayorWeb.Tabla;

    public override string Clave => "conexiongithubpages";
    public override string Titulo => "GitHub Pages · Conexión";
    public override string Categoria => "Integraciones";
    public override string Finalidad => "Repositorio y token de GitHub con que Informes › «Publicar Mayor (web)» publica el mayor interactivo cifrado para la gestoría, y su enlace.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override IReadOnlyList<string> Sinonimos => ["github", "pages", "mayor", "web", "gestoría", "enlace", "token", "publicar"];
    public override IReadOnlyList<AccionMantenimiento> Acciones =>
    [
        new("probar", "Probar la conexión", "Comprueba con GitHub que el token entra en el repositorio y puede escribir en él, sin cambiar nada. Guarda antes los cambios.", Modifica: false),
        new("cambiarclave", "Cambiar la clave", "Genera una clave nueva para la página. Cuando vuelvas a publicar, el enlace anterior dejará de abrirla: envía a la gestoría el enlace nuevo."),
    ];

    /// <summary>Cómo crear el repositorio y el token en GitHub.</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoConfigurar { get; } =
    [
        new("Qué necesitas", "Una cuenta de GitHub, un repositorio público solo para esta página y un token que solo pueda tocar ese repositorio. " +
            "La página es pública (GitHub Pages no tiene páginas privadas salvo en el plan Enterprise), pero los datos van cifrados: sin la clave no se pueden leer."),
        new("1. Crear el repositorio", "En github.com › New repository: un nombre neutro (por ejemplo «mayor»), sin descripción, «Public», sin README, .gitignore ni licencia. " +
            "Escríbelo aquí como propietario/nombre, igual que en su dirección (por ejemplo DinamicaTech/mayor)."),
        new("2. Crear el token", "En github.com › Settings › Developer settings › Personal access tokens › Fine-grained tokens › Generate new token: un nombre, la caducidad más larga, " +
            "«Only select repositories» con solo ese repositorio, y en «Repository permissions» «Contents» y «Pages» en «Read and write». Cópialo aquí y guarda: se guarda cifrado y no se vuelve a mostrar."),
        new("3. Comprobarlo", "Pulsa «Probar la conexión». Después, Informes › «Publicar Mayor (web)» sube la página y la abre con el enlace completo."),
        new("4. Activar Pages (una vez)", "Tras la primera publicación, en el repositorio › Settings › Pages › «Branch», elige «main» y «/ (root)» y pulsa «Save» " +
            "(el token no puede hacerlo: GitHub pide el permiso «Administration», que no le damos). Si quieres un dominio propio (por ejemplo mayor.dinamica.tech), " +
            "ponlo ahí en «Custom domain» con su CNAME en el DNS apuntando a <propietario>.github.io; cada publicación lo conserva."),
        new("Con el repositorio privado (Cloudflare Pages)", "Con la cuenta gratuita, GitHub Pages solo publica repositorios públicos. Para tenerlo privado, publica con Cloudflare Pages, gratis: " +
            "deja GitHub Pages sin activar, y en Cloudflare › Workers & Pages › Create › Pages › «Connect to Git» elige el repositorio, sin comando de compilación y con «/» como carpeta de salida; " +
            "en su «Custom domains» añade el subdominio (Cloudflare crea el registro DNS; borra antes el CNAME que apuntaba a GitHub). " +
            "Escribe esa dirección en «Dirección de la página» (por ejemplo https://mayoradeyco.dinamica.tech/): cada publicación sube la página al repositorio, Cloudflare la publica sola y el programa espera a que esa dirección la sirva."),
        new("Cuando caduque", "GitHub avisa por correo antes. Crea uno nuevo igual y pégalo aquí: la página y su enlace no cambian."),
    ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Repositorio", "Repositorio", TipoCampo.Codigo) { Longitud = 100, Ancho = "m", Sinonimos = ["repositorio", "repo", "github"], Explicacion = ComoConfigurar,
            Ayuda = "Repositorio público donde se publica la página, como propietario/nombre (por ejemplo DinamicaTech/mayor). Haz clic en la etiqueta para ver cómo crearlo." },
        new("Token", "Token", TipoCampo.Secreto) { Longitud = 255, Ancho = "l", NuevaFila = true, Sinonimos = ["token", "clave", "github"], Explicacion = ComoConfigurar,
            Ayuda = "Token de GitHub de grano fino, limitado a ese repositorio, con «Contents» y «Pages» en lectura y escritura. Se guarda cifrado y no se vuelve a mostrar. Déjalo vacío para conservar el guardado." },
        new("EstadoToken", "Token guardado") { SoloLectura = true, Ancho = "m", Ayuda = "Dice si hay un token de GitHub guardado, sin mostrarlo. Se cambia en «Token»." },
        new("Direccion", "Dirección de la página") { Longitud = 255, Ancho = "l", NuevaFila = true, Sinonimos = ["dirección", "url", "dominio", "cloudflare"], Explicacion = ComoConfigurar,
            Ayuda = "Dirección donde se ve la página, sin la clave (por ejemplo https://mayoradeyco.dinamica.tech/). Vacía, la de GitHub Pages, que el programa apunta al publicar. " +
                "Si GitHub Pages no está activo, la publica el servicio conectado al repositorio (Cloudflare Pages) en esta dirección. Haz clic en la etiqueta para ver cómo." },
        new("Enlace", "Enlace para la gestoría") { SoloLectura = true, Ancho = "f", NuevaFila = true, Sinonimos = ["enlace", "url", "dirección", "gestoría"],
            Ayuda = "La dirección de la página con la clave al final, tras «#»: quien la abre entra sin escribir nada. Cópiala y envíasela a la gestoría. «Cambiar la clave» la cambia." },
        new("UltimaPublicacion", "Última publicación") { SoloLectura = true, Ancho = "f", NuevaFila = true, Ayuda = "Cuándo y quién publicó por última vez, y qué ejercicios y cuántos asientos." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("Repositorio", "Repositorio")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con GitHub Pages";

    public string AccionProbar => "probar";

    /// <summary>Estado de la conexión según lo guardado (plataforma/mantenimiento/estado-conexion-integraciones); el detalle lleva el enlace, que se puede copiar.</summary>
    public EstadoConexion EstadoGuardado(RegistroMantenimiento r)
    {
        if (r.Texto("Repositorio") is null)
            return new(NivelConexion.Neutro, "Sin repositorio", "Escribe el repositorio y el token (haz clic en la etiqueta «Repositorio» para ver cómo crearlos) y guarda.");
        if (r.Texto("EstadoToken") != "Sí")
            return new(NivelConexion.Fallida, "El token no se puede usar", "No hay token guardado o no se puede leer en este equipo: escríbelo de nuevo en «Token» y guarda.");
        return new(NivelConexion.SinProbar, "Token guardado", $"Enlace para la gestoría: {r.Texto("Enlace")} · Última publicación: {r.Texto("UltimaPublicacion")}");
    }

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
        [Registro(c.Trabajo.IdSociedad, await servicio.ConexionAsync(c.Trabajo.IdSociedad))];

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) => Task.FromResult(Registro(null, null));

    private static RegistroMantenimiento Registro(string? idSociedad, ConexionGitHubPages? c) =>
        new(c is null ? null : idSociedad, new Dictionary<string, object?>
        {
            ["Repositorio"] = c?.Repositorio,
            ["Token"] = null,
            ["Direccion"] = c?.Url,
            ["EstadoToken"] = c is null || !c.TokenGuardado ? "No" : c.Token is null ? "No se puede leer: escríbelo de nuevo" : "Sí",
            ["Enlace"] = c?.Enlace ?? "Se crea al guardar el repositorio.",
            ["UltimaPublicacion"] = c?.UltimaPublicacion is DateTime u
                ? $"{u.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {c.OperadorUltimaPublicacion} · {c.ResumenUltimaPublicacion}" : "Nunca",
        });

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        var repo = r.Texto("Repositorio")?.Trim();
        var token = r.Texto("Token")?.Trim();
        if (repo is not null && !PublicadorGitHubPages.RepositorioValido(repo))
            errores.Add(new("Repositorio", $"«{repo}» no es un repositorio de GitHub: escríbelo como propietario/nombre, igual que en su dirección (por ejemplo DinamicaTech/mayor)."));
        if (repo is not null && token is null && r.Texto("EstadoToken") != "Sí")
            errores.Add(new("Token", "Falta el token de GitHub: créalo en github.com › Settings › Developer settings (haz clic en la etiqueta para ver cómo)."));
        if (repo is null && token is not null) errores.Add(new("Repositorio", "Falta el repositorio al que da acceso el token."));
        if (r.Texto("Direccion")?.Trim() is { Length: > 0 } dir && !(Uri.TryCreate(dir, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Query.Length == 0 && u.Fragment.Length == 0))
            errores.Add(new("Direccion", $"«{dir}» no es una dirección web válida: escríbela completa, con https:// y sin la clave (por ejemplo https://mayoradeyco.dinamica.tech/)."));
        if (token is not null && token.Any(char.IsWhiteSpace)) errores.Add(new("Token", "El token no lleva espacios: cópialo de nuevo de GitHub."));
        return errores;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var repo = r.Texto("Repositorio")?.Trim();
        var token = (r["Token"] as string)?.Trim();
        var direccion = r.Texto("Direccion")?.Trim() is { Length: > 0 } d ? (d.EndsWith('/') ? d : d + "/") : null;
        await bd.EnTransaccionAsync(async s =>
        {
            await ServicioMayorWeb.AsegurarFilaAsync(s, sociedad);
            var anterior = (await s.EscalarAsync($"SELECT Repositorio FROM {Tabla} WHERE IdSociedad = ?", sociedad))?.ToString()?.Trim();
            await s.EjecutarAsync($"UPDATE {Tabla} SET Repositorio = ? WHERE IdSociedad = ?", repo, sociedad);
            // La dirección escrita; con otro repositorio y la misma dirección, se olvida la que dio GitHub hasta la próxima publicación.
            var direccionAnterior = (await s.EscalarAsync($"SELECT UrlPagina FROM {Tabla} WHERE IdSociedad = ?", sociedad))?.ToString()?.Trim();
            if (!string.Equals(anterior, repo, StringComparison.OrdinalIgnoreCase) && string.Equals(direccionAnterior, direccion, StringComparison.OrdinalIgnoreCase)) direccion = null;
            await s.EjecutarAsync($"UPDATE {Tabla} SET UrlPagina = ? WHERE IdSociedad = ?", direccion, sociedad);
            // Otro repositorio u otra dirección: la página aún no está allí, así que la publicación automática vuelve a publicar
            // (informes/mayor-interactivo/publicacion-automatica).
            if (!string.Equals(anterior, repo, StringComparison.OrdinalIgnoreCase) || !string.Equals(direccionAnterior, direccion, StringComparison.OrdinalIgnoreCase))
                await s.EjecutarAsync($"UPDATE {Tabla} SET HuellaPublicada = Null WHERE IdSociedad = ?", sociedad);
            // Sin repositorio no se guarda ningún token; con uno nuevo, sustituye al anterior; vacío, se conserva.
            if (repo is null) await s.EjecutarAsync($"UPDATE {Tabla} SET TokenProtegido = Null WHERE IdSociedad = ?", sociedad);
            else if (!string.IsNullOrEmpty(token)) await s.EjecutarAsync($"UPDATE {Tabla} SET TokenProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(token), sociedad);
            // La clave de la página la genera el programa la primera vez que hay repositorio.
            if (repo is not null && Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ? AND ClaveProtegida IS NOT NULL", sociedad), CultureInfo.InvariantCulture) == 0)
                await s.EjecutarAsync($"UPDATE {Tabla} SET ClaveProtegida = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(GeneradorMayorWeb.NuevaClave()), sociedad);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto(Registro(sociedad, await servicio.ConexionAsync(sociedad)));
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        switch (accion)
        {
            case "probar":
                var r = await servicio.ProbarAsync(c.Trabajo.IdSociedad);
                return r.EsCorrecto ? Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(r.Valor)) : Resultado<ResultadoAccion>.Fallo(r.Errores);
            case "cambiarclave":
                await servicio.CambiarClaveAsync(c.Trabajo.IdSociedad);
                var enlace = (await servicio.ConexionAsync(c.Trabajo.IdSociedad))?.Enlace;
                return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(
                    "Clave cambiada. La página publicada sigue con la clave anterior hasta que vuelvas a publicar (Informes › «Publicar Mayor (web)»); " +
                    "desde entonces solo abre el enlace nuevo. Envíaselo a la gestoría.", c.Trabajo.IdSociedad, enlace is null ? null : [enlace]));
            default:
                return await base.EjecutarAsync(accion, registro, c);
        }
    }
}
