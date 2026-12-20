using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ProConta.Informes.MayorWeb;

namespace ProConta.Informes.Tests;

/// <summary>
/// Mayor interactivo (informes/mayor-interactivo): la página cifrada no enseña datos sin la clave, se descifra con la correcta y no con otra,
/// los importes van en céntimos y la subida a GitHub deja un solo commit sin historial y activa GitHub Pages la primera vez.
/// </summary>
[Trait("Area", "Informes")]
public sealed class MayorWebTests
{
    private static ContabilidadWeb Datos() => new("Sociedad Sintética Zafiro, S.L.", new DateTime(2026, 12, 19, 19, 50, 0),
        new Dictionary<string, string> { ["5"] = "Cuentas financieras", ["572"] = "Bancos", ["5720001"] = "Banco Ficticio Aguamarina", ["7"] = "Ventas", ["700"] = "Ventas",
            ["7000001"] = "Ventas de mercaderías", ["430"] = "Clientes", ["4300001"] = "Cliente Inventado Turquesa" },
        [
            new EjercicioWeb(2025, [new AsientoWeb(10, new DateTime(2025, 3, 1), 0, "Factura 25/0001",
                [new ApunteWeb("4300001", 4321.09m, 0m, "Factura 25/0001", "25/0001"), new ApunteWeb("7000001", 0m, 4321.09m, "Venta de cuarzo rosa", null)])]),
            new EjercicioWeb(2026, [new AsientoWeb(20, new DateTime(2026, 1, 15), 0, "Cobro", [new ApunteWeb("5720001", 987.65m, 0m, "Cobro", null), new ApunteWeb("4300001", 0m, 987.65m, "Cobro", null)])]),
        ]);

    [Fact]
    public void La_pagina_no_enseña_ningun_nombre_ni_importe_sin_la_clave_y_se_descifra_con_la_correcta()
    {
        var clave = GeneradorMayorWeb.NuevaClave();
        var html = GeneradorMayorWeb.Html(Datos(), clave);
        // Fuera del bloque cifrado (base64, que puede contener cualquier secuencia de letras y cifras al azar) no hay ningún dato.
        var bloque64 = Convert.ToBase64String(GeneradorMayorWeb.BloqueDe(html)!);
        Assert.Matches("^[A-Za-z0-9+/=]+$", bloque64);
        var resto = html.Replace(bloque64, "", StringComparison.Ordinal);
        foreach (var legible in new[] { "Zafiro", "Aguamarina", "Turquesa", "cuarzo", "4321", "4.321", "432109", "987", "5720001", "25/0001" })
            Assert.DoesNotContain(legible, resto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Mayor contable", html);
        Assert.DoesNotContain("{{DATOS}}", html);

        var bloque = GeneradorMayorWeb.BloqueDe(html)!;
        Assert.Null(GeneradorMayorWeb.Descifrar(bloque, "otra-clave"));
        Assert.Null(GeneradorMayorWeb.Descifrar(bloque, clave + "x"));
        var claro = GeneradorMayorWeb.Descifrar(bloque, clave)!;
        var json = JsonNode.Parse(GeneradorMayorWeb.Descomprimir(claro))!;
        Assert.Equal("Sociedad Sintética Zafiro, S.L.", json["empresa"]!.GetValue<string>());
        Assert.Equal("Banco Ficticio Aguamarina", json["cuentas"]!["5720001"]!.GetValue<string>());
        var asiento = json["ejercicios"]![0]!["asientos"]![0]!.AsArray();
        Assert.Equal(10, asiento[0]!.GetValue<int>());
        Assert.Equal("2025-03-01", asiento[1]!.GetValue<string>());
        var lineas = asiento[4]!.AsArray();
        Assert.Equal(432109L, lineas[0]![1]!.GetValue<long>());
        Assert.Equal("", lineas[0]![3]!.GetValue<string>());           // el concepto igual a la descripción del asiento no se repite
        Assert.Equal("25/0001", lineas[0]![4]!.GetValue<string>());
        Assert.Equal("Venta de cuarzo rosa", lineas[1]![3]!.GetValue<string>());
    }

    [Fact]
    public void Cada_asiento_cuadra_en_centimos()
    {
        var json = JsonNode.Parse(GeneradorMayorWeb.Json(Datos()))!;
        foreach (var e in json["ejercicios"]!.AsArray())
            foreach (var a in e!["asientos"]!.AsArray())
            {
                var l = a![4]!.AsArray();
                Assert.Equal(l.Sum(x => x![1]!.GetValue<long>()), l.Sum(x => x![2]!.GetValue<long>()));
            }
        Assert.Equal(1L, GeneradorMayorWeb.Centimos(0.005m));
        Assert.Equal(-1L, GeneradorMayorWeb.Centimos(-0.005m));
    }

    [Fact]
    public void La_clave_es_aleatoria_larga_y_sirve_tras_la_almohadilla_de_una_url()
    {
        var claves = Enumerable.Range(0, 50).Select(_ => GeneradorMayorWeb.NuevaClave()).ToList();
        Assert.Equal(50, claves.Distinct().Count());
        Assert.All(claves, c => { Assert.Equal(24, c.Length); Assert.Matches("^[A-Za-z0-9_-]+$", c); });
        Assert.Equal("https://x.github.io/mayor/#abc", ServicioMayorWeb.EnlaceCon("https://x.github.io/mayor/", "abc"));
    }

    [Fact]
    public void La_plantilla_no_carga_nada_de_fuera_ni_lleva_datos_de_la_maqueta()
    {
        var p = GeneradorMayorWeb.Plantilla();
        Assert.Contains("{{DATOS}}", p);
        Assert.DoesNotContain("<link", p);
        Assert.DoesNotContain("src=\"http", p);
        Assert.DoesNotContain("fonts.googleapis", p);
        Assert.DoesNotContain("Inmuebles Demo", p);
        Assert.DoesNotContain("MAQUETA", p);
        Assert.Contains("Incluir regularización y cierre", p);
    }

    [Theory]
    [InlineData("DinamicaTech/mayor", true)]
    [InlineData("a/b.c-d_e", true)]
    [InlineData("mayor", false)]
    [InlineData("a/b/c", false)]
    [InlineData("a b/c", false)]
    [InlineData("https://github.com/a/b", false)]
    public void Repositorio_valido(string repo, bool valido) => Assert.Equal(valido, PublicadorGitHubPages.RepositorioValido(repo));

    /// <summary>GitHub simulado: responde según método y ruta y apunta las peticiones.</summary>
    private sealed class GitHubFalso(Func<HttpMethod, string, string?, (HttpStatusCode, string)> responder) : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Ruta, string? Cuerpo)> Peticiones { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Las peticiones a GitHub llevan el token; las de la dirección propia (Cloudflare Pages) no, y su ruta va con el servidor delante.
            var github = request.RequestUri!.Host == "api.github.com";
            Assert.Equal(github ? "Bearer" : null, request.Headers.Authorization?.Scheme);
            var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var ruta = github ? request.RequestUri.AbsolutePath : request.RequestUri.Host + request.RequestUri.AbsolutePath;
            Peticiones.Add((request.Method, ruta, cuerpo));
            var (estado, texto) = responder(request.Method, ruta, cuerpo);
            return new HttpResponseMessage(estado) { Content = new StringContent(texto, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task En_un_repositorio_vacio_crea_la_rama_sube_un_commit_sin_padres_activa_Pages_y_espera_a_que_se_publique()
    {
        var pagesActivo = false;
        var builds = 0;
        (HttpStatusCode, string) ActivarPages()
        {
            pagesActivo = true;
            return (HttpStatusCode.Created, """{"html_url":"https://dueno.github.io/mayor/"}""");
        }
        var falso = new GitHubFalso((m, ruta, cuerpo) => (m.Method, ruta) switch
        {
            ("GET", "/repos/Dueno/mayor") => (HttpStatusCode.OK, """{"default_branch":"main","private":false,"permissions":{"push":true}}"""),
            ("GET", "/repos/Dueno/mayor/git/ref/heads/main") => (HttpStatusCode.Conflict, """{"message":"Git Repository is empty."}"""),
            ("PUT", "/repos/Dueno/mayor/contents/.nojekyll") => (HttpStatusCode.Created, """{"commit":{"sha":"c0"}}"""),
            ("POST", "/repos/Dueno/mayor/git/blobs") => (HttpStatusCode.Created, cuerpo!.Contains("base64") ? """{"sha":"b1"}""" : """{"sha":"b2"}"""),
            ("POST", "/repos/Dueno/mayor/git/trees") => (HttpStatusCode.Created, """{"sha":"t1"}"""),
            ("POST", "/repos/Dueno/mayor/git/commits") => (HttpStatusCode.Created, """{"sha":"c1"}"""),
            ("PATCH", "/repos/Dueno/mayor/git/refs/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c1"}}"""),
            ("GET", "/repos/Dueno/mayor/pages") => pagesActivo ? (HttpStatusCode.OK, """{"html_url":"https://dueno.github.io/mayor/"}""") : (HttpStatusCode.NotFound, """{"message":"Not Found"}"""),
            ("POST", "/repos/Dueno/mayor/pages") => ActivarPages(),
            ("GET", "/repos/Dueno/mayor/pages/builds/latest") => ++builds < 3
                ? (HttpStatusCode.OK, """{"status":"building","commit":"c1"}""") : (HttpStatusCode.OK, """{"status":"built","commit":"c1"}"""),
            _ => (HttpStatusCode.InternalServerError, $$"""{"message":"inesperada {{m}} {{ruta}}"}"""),
        });
        var esperas = 0;
        var publicador = new PublicadorGitHubPages(new HttpClient(falso), (_, _) => { esperas++; return Task.CompletedTask; });
        var r = await publicador.PublicarAsync("Dueno/mayor", "token-falso", "<html>cifrado</html>", "Mayor 2025 y 2026");

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("https://dueno.github.io/mayor/", r.Valor.Url);
        Assert.True(r.Valor.Publicada);
        Assert.Equal("c1", r.Valor.Commit);
        Assert.Equal(2, esperas);
        var commit = JsonNode.Parse(falso.Peticiones.Single(p => p.Ruta.EndsWith("/git/commits", StringComparison.Ordinal)).Cuerpo!)!;
        Assert.Empty(commit["parents"]!.AsArray());
        var forzado = JsonNode.Parse(falso.Peticiones.Single(p => p.Metodo == HttpMethod.Patch).Cuerpo!)!;
        Assert.True(forzado["force"]!.GetValue<bool>());
        var arbol = JsonNode.Parse(falso.Peticiones.Single(p => p.Ruta.EndsWith("/git/trees", StringComparison.Ordinal)).Cuerpo!)!;
        Assert.Null(arbol["base_tree"]);
        Assert.Equal(["index.html", ".nojekyll"], arbol["tree"]!.AsArray().Select(x => x!["path"]!.GetValue<string>()));
        var pages = JsonNode.Parse(falso.Peticiones.Single(p => p.Metodo == HttpMethod.Post && p.Ruta.EndsWith("/pages", StringComparison.Ordinal)).Cuerpo!)!;
        Assert.Equal("main", pages["source"]!["branch"]!.GetValue<string>());
        var html = JsonNode.Parse(falso.Peticiones.First(p => p.Ruta.EndsWith("/git/blobs", StringComparison.Ordinal)).Cuerpo!)!;
        Assert.Equal("<html>cifrado</html>", Encoding.UTF8.GetString(Convert.FromBase64String(html["content"]!.GetValue<string>())));
    }

    [Fact]
    public async Task Con_un_token_que_GitHub_no_acepta_dice_que_hay_que_crear_otro_y_no_sube_nada()
    {
        var falso = new GitHubFalso((_, _, _) => (HttpStatusCode.Unauthorized, """{"message":"Bad credentials"}"""));
        var r = await new PublicadorGitHubPages(new HttpClient(falso)).PublicarAsync("Dueno/mayor", "malo", "<html/>", "m");
        Assert.False(r.EsCorrecto);
        Assert.Equal("GitHubPages.TokenNoValido", r.Error!.Codigo);
        Assert.Contains("Bad credentials", r.Error.DetalleTecnico);
        Assert.DoesNotContain("malo", r.Error.TextoOperador() + r.Error.DetalleTecnico);
        Assert.Single(falso.Peticiones);
    }

    [Fact]
    public async Task Si_GitHub_tarda_en_publicar_devuelve_la_direccion_sin_darla_por_publicada()
    {
        var falso = new GitHubFalso((m, ruta, cuerpo) => (m.Method, ruta) switch
        {
            ("GET", "/repos/D/m") => (HttpStatusCode.OK, """{"default_branch":"main"}"""),
            ("GET", "/repos/D/m/git/ref/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c0"}}"""),
            ("GET", "/repos/D/m/pages") => (HttpStatusCode.OK, """{"html_url":"https://d.github.io/m"}"""),
            ("GET", "/repos/D/m/pages/builds/latest") => (HttpStatusCode.OK, """{"status":"built","commit":"c0"}"""),
            (_, var r) when r.EndsWith("/refs/heads/main", StringComparison.Ordinal) => (HttpStatusCode.OK, "{}"),
            _ => (HttpStatusCode.Created, """{"sha":"nuevo"}"""),
        });
        var r = await new PublicadorGitHubPages(new HttpClient(falso), (_, _) => Task.CompletedTask) { EsperaMaxima = TimeSpan.Zero }
            .PublicarAsync("D/m", "t", "<html/>", "m");
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.False(r.Valor.Publicada);
        Assert.Equal("https://d.github.io/m/", r.Valor.Url);
        Assert.DoesNotContain(falso.Peticiones, p => p.Ruta.EndsWith("/contents/.nojekyll", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Con_dominio_propio_en_Pages_sube_tambien_su_CNAME_para_no_perderlo()
    {
        var falso = new GitHubFalso((m, ruta, cuerpo) => (m.Method, ruta) switch
        {
            ("GET", "/repos/D/m") => (HttpStatusCode.OK, """{"default_branch":"main"}"""),
            ("GET", "/repos/D/m/git/ref/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c0"}}"""),
            ("GET", "/repos/D/m/pages") => (HttpStatusCode.OK, """{"html_url":"https://mayor.dinamica.tech/","cname":"mayor.dinamica.tech"}"""),
            ("POST", "/repos/D/m/git/blobs") => (HttpStatusCode.Created, cuerpo!.Contains("mayor.dinamica.tech") ? """{"sha":"bc"}""" : """{"sha":"bx"}"""),
            ("POST", "/repos/D/m/git/commits") => (HttpStatusCode.Created, """{"sha":"c1"}"""),
            ("GET", "/repos/D/m/pages/builds/latest") => (HttpStatusCode.OK, """{"status":"built","commit":"c1"}"""),
            _ => (HttpStatusCode.OK, """{"sha":"t1"}"""),
        });
        var r = await new PublicadorGitHubPages(new HttpClient(falso), (_, _) => Task.CompletedTask).PublicarAsync("D/m", "t", "<html/>", "m");
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("https://mayor.dinamica.tech/", r.Valor.Url);
        var arbol = JsonNode.Parse(falso.Peticiones.Single(p => p.Ruta.EndsWith("/git/trees", StringComparison.Ordinal)).Cuerpo!)!["tree"]!.AsArray();
        Assert.Contains(arbol, f => f!["path"]!.GetValue<string>() == "CNAME" && f["sha"]!.GetValue<string>() == "bc");
    }

    [Fact]
    public async Task Si_el_token_no_puede_activar_Pages_dice_como_activarlo_a_mano()
    {
        var falso = new GitHubFalso((m, ruta, cuerpo) => (m.Method, ruta) switch
        {
            ("GET", "/repos/D/m") => (HttpStatusCode.OK, """{"default_branch":"main"}"""),
            ("GET", "/repos/D/m/git/ref/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c0"}}"""),
            ("GET", "/repos/D/m/pages") => (HttpStatusCode.NotFound, """{"message":"Not Found"}"""),
            ("POST", "/repos/D/m/pages") => (HttpStatusCode.Forbidden, """{"message":"Resource not accessible by personal access token"}"""),
            _ => (HttpStatusCode.Created, """{"sha":"x"}"""),
        });
        var r = await new PublicadorGitHubPages(new HttpClient(falso)).PublicarAsync("D/m", "t", "<html/>", "m");
        Assert.False(r.EsCorrecto);
        Assert.Equal("GitHubPages.PagesSinActivar", r.Error!.Codigo);
        Assert.Contains("Settings › Pages", r.Error.AccionCorrectora);
        Assert.Contains(falso.Peticiones, p => p.Metodo == HttpMethod.Patch);   // la página ya se subió
    }

    [Fact]
    public async Task Sin_GitHub_Pages_y_con_direccion_propia_sube_la_pagina_sin_activar_Pages_y_espera_a_que_esa_direccion_la_sirva()
    {
        const string html = "<html><script id=\"datos\" type=\"application/octet-stream\">QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo0NTY3ODkwMTIzNDU2Nzg5MDEyMzQ1Njc4OTAxMjM0NTY3ODk=</script></html>";
        var lecturas = 0;
        var falso = new GitHubFalso((m, ruta, cuerpo) => (m.Method, ruta) switch
        {
            ("GET", "/repos/D/m") => (HttpStatusCode.OK, """{"default_branch":"main","private":true,"permissions":{"push":true}}"""),
            ("GET", "/repos/D/m/git/ref/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c0"}}"""),
            ("GET", "/repos/D/m/pages") => (HttpStatusCode.NotFound, """{"message":"Not Found"}"""),
            ("POST", "/repos/D/m/git/blobs") => (HttpStatusCode.Created, """{"sha":"b1"}"""),
            ("POST", "/repos/D/m/git/trees") => (HttpStatusCode.Created, """{"sha":"t1"}"""),
            ("POST", "/repos/D/m/git/commits") => (HttpStatusCode.Created, """{"sha":"c1"}"""),
            ("PATCH", "/repos/D/m/git/refs/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c1"}}"""),
            ("GET", "mayor.ejemplo.es/") => ++lecturas < 3 ? (HttpStatusCode.OK, "<html>version anterior</html>") : (HttpStatusCode.OK, html),
            _ => (HttpStatusCode.InternalServerError, $$"""{"message":"inesperada {{m}} {{ruta}}"}"""),
        });
        var r = await new PublicadorGitHubPages(new HttpClient(falso), (_, _) => Task.CompletedTask)
            .PublicarAsync("D/m", "t", html, "m", direccion: "https://mayor.ejemplo.es");

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal("https://mayor.ejemplo.es/", r.Valor.Url);
        Assert.True(r.Valor.Publicada);
        Assert.Equal(3, lecturas);
        Assert.DoesNotContain(falso.Peticiones, p => p.Metodo == HttpMethod.Post && p.Ruta.EndsWith("/pages", StringComparison.Ordinal));
        var arbol = JsonNode.Parse(falso.Peticiones.Single(p => p.Ruta.EndsWith("/git/trees", StringComparison.Ordinal)).Cuerpo!)!;
        Assert.DoesNotContain("CNAME", arbol["tree"]!.AsArray().Select(x => x!["path"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData("https://mayoradeyco.dinamica.tech/", true)]
    [InlineData("https://dinamicatech.github.io/mayor/", false)]
    [InlineData("http://mayor.ejemplo.es/", false)]
    [InlineData(null, false)]
    public void Direccion_externa_es_https_fuera_de_github_io(string? direccion, bool externa) =>
        Assert.Equal(externa, PublicadorGitHubPages.DireccionExterna(direccion));
}
