using System.Net;
using System.Net.Http;
using System.Text;
using ProConta.Automatizaciones;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Informes.MayorWeb;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ResultadoAccion = ProConta.Automatizaciones.ResultadoAccion;

namespace ProConta.Informes.Tests;

/// <summary>
/// Publicación automática del mayor interactivo (informes/mayor-interactivo/publicacion-automatica): la acción «Publicar el Mayor (web)» publica
/// la primera vez, no vuelve a publicar mientras la contabilidad no cambie, publica tras grabar o borrar un asiento, lleva el año en curso y el
/// anterior, comparte la huella con la publicación manual, vuelve a publicar tras «Cambiar la clave» y, sin conexión, falla diciendo dónde ponerla.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Informes")]
public sealed class PublicacionAutomaticaMayorWebTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _e2025 = new("S01", 9301, 2025);
    private readonly ContextoSociedadEjercicio _e2026 = new("S01", 9302, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private readonly GitHubFalso _github = new();

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private ServicioMayorWeb Servicio() => new(Bd, new PublicadorGitHubPages(new HttpClient(_github), (_, _) => Task.CompletedTask) { EsperaMaxima = TimeSpan.Zero });

    private AccionPublicarMayorWeb Accion() => new(Bd, Servicio());

    private async Task PrepararAsync(bool conConexion = true)
    {
        await DatosSinteticos.SociedadAsync(Bd, "S01", "Sociedad sintética del mayor web");
        await DatosSinteticos.EjercicioAsync(Bd, 9301, "S01", 2025);
        await DatosSinteticos.EjercicioAsync(Bd, 9302, "S01", 2026);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var e in new[] { _e2025, _e2026 })
            foreach (var (codigo, nombre) in new[] { ("5720001", "Banco sintético"), ("4300001", "Cliente sintético"), ("7000001", "Ventas") })
                Assert.True((await cuentas.AltaOTraerSubcuentaAsync(e, codigo, nombre)).EsCorrecto);
        await AsientoAsync(_e2025, new(2025, 2, 15), "Factura 1", 100m);
        await AsientoAsync(_e2026, new(2026, 5, 10), "Factura 2", 200m);
        if (!conConexion) return;
        var proveedor = new ProveedorConexionGitHubPages(Bd, Servicio());
        var ctx = new ContextoMantenimiento(_e2026, "S", _actor);
        var registro = (await proveedor.ListarAsync(ctx)).Single();
        registro["Repositorio"] = "D/m";
        registro["Token"] = "github_pat_sintetico";
        Assert.True((await proveedor.GuardarAsync(registro, ctx)).EsCorrecto);
    }

    private async Task<int> AsientoAsync(ContextoSociedadEjercicio e, DateTime fecha, string texto, decimal importe)
    {
        var a = new Asiento(e, fecha, texto) { Tipo = TipoAsiento.Ordinario };
        a.Apuntes.AddRange([Apunte.AlDebe("4300001", importe), Apunte.AlHaber("7000001", importe)]);
        var r = await new MotorAsientosAccess(Bd).GuardarManualAsync(a, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor.IdAsiento;
    }

    private ContextoAccion Contexto(DateTime ahora) =>
        new(Bd, "S01", new Actor(MotorAutomatizaciones.OperadorAgente, EsProceso: true), ahora, Accion().PorDefecto, null, ahora);

    /// <summary>Lo que haría el motor en una pasada con la acción activada: mirar lo pendiente y, si hay, publicar.</summary>
    private static async Task<ResultadoAccion?> PasadaAsync(AccionPublicarMayorWeb accion, ContextoAccion c)
    {
        var pendiente = await accion.PendienteAsync(c, CancellationToken.None);
        return pendiente is null ? null : await accion.EjecutarAsync(c, pendiente, null, CancellationToken.None);
    }

    [Fact]
    public void Nace_apagada_cada_hora_automatica_y_sin_correo_si_va_bien()
    {
        var accion = new AccionPublicarMayorWeb(Bd, Servicio());
        Assert.Equal("MAYORWEB", accion.Codigo);
        Assert.Equal(NivelAutomatizacion.Apagada, accion.PorDefecto.Nivel);
        Assert.Equal(TipoHorario.CadaHora, accion.PorDefecto.Horario.Tipo);
        Assert.False(accion.PorDefecto.CorreoHecho);
        Assert.False(accion.EmiteOEnvia(null));
    }

    [Fact]
    public async Task Publica_la_primera_vez_y_no_repite_mientras_la_contabilidad_no_cambie()
    {
        await PrepararAsync();
        var ahora = new DateTime(2026, 12, 30, 15, 0, 0);
        var r = await PasadaAsync(Accion(), Contexto(ahora));
        Assert.NotNull(r);
        Assert.True(r.Correcto, r.Fallo?.ToString());
        Assert.Contains("2025 y 2026", r.Texto);
        Assert.Equal(1, _github.Commits);
        // Ni el historial ni el correo llevan la clave.
        var clave = (await Servicio().ConexionAsync("S01"))!.Clave!;
        Assert.DoesNotContain(clave, r.Texto + string.Join("", r.Detalle));

        Assert.Null(await PasadaAsync(Accion(), Contexto(ahora.AddHours(1))));
        Assert.Equal(1, _github.Commits);
    }

    [Fact]
    public async Task Publica_otra_vez_tras_grabar_o_borrar_un_asiento()
    {
        await PrepararAsync();
        var ahora = new DateTime(2026, 12, 30, 15, 0, 0);
        Assert.True((await PasadaAsync(Accion(), Contexto(ahora)))!.Correcto);
        var id = await AsientoAsync(_e2026, new(2026, 6, 1), "Factura 3", 50m);
        Assert.True((await PasadaAsync(Accion(), Contexto(ahora.AddHours(1))))!.Correcto);
        Assert.Equal(2, _github.Commits);

        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM RevisionesAsientos WHERE IdAsiento = ?", id);
            await s.EjecutarAsync("DELETE FROM Apuntes WHERE IdAsiento = ?", id);
            return await s.EjecutarAsync("DELETE FROM Asientos WHERE IdAsiento = ?", id);
        });
        Assert.True((await PasadaAsync(Accion(), Contexto(ahora.AddHours(2))))!.Correcto);
        Assert.Equal(3, _github.Commits);
    }

    [Fact]
    public async Task Lleva_el_anio_en_curso_y_el_anterior_y_si_el_anio_no_existe_el_ultimo_que_haya()
    {
        await PrepararAsync();
        var accion = Accion();
        Assert.NotNull(await accion.PendienteAsync(Contexto(new DateTime(2025, 12, 30, 15, 0, 0)), CancellationToken.None));
        Assert.Contains("2025", (await accion.EjecutarAsync(Contexto(new DateTime(2025, 12, 30, 15, 0, 0)), null, null, CancellationToken.None)).Texto);
        // En 2027 sin ejercicio 2027 creado: 2025 y 2026.
        var r = await PasadaAsync(Accion(), Contexto(new DateTime(2027, 1, 2, 9, 0, 0)));
        Assert.Contains("2025 y 2026", r!.Texto);
    }

    [Fact]
    public async Task La_publicacion_manual_deja_la_huella_y_cambiar_la_clave_obliga_a_publicar()
    {
        await PrepararAsync();
        var manual = await Servicio().PublicarAsync(_e2026, "Sociedad sintética del mayor web", _actor);
        Assert.True(manual.EsCorrecto, manual.Error?.ToString());
        var ahora = new DateTime(2026, 12, 30, 15, 0, 0);
        Assert.Null(await PasadaAsync(Accion(), Contexto(ahora)));

        await Servicio().CambiarClaveAsync("S01");
        Assert.True((await PasadaAsync(Accion(), Contexto(ahora.AddHours(1))))!.Correcto);
        Assert.Equal(2, _github.Commits);
    }

    [Fact]
    public async Task Sin_conexion_falla_diciendo_donde_configurarla()
    {
        await PrepararAsync(conConexion: false);
        var r = await PasadaAsync(Accion(), Contexto(new DateTime(2026, 12, 30, 15, 0, 0)));
        Assert.NotNull(r);
        Assert.False(r.Correcto);
        Assert.Contains("GitHub Pages · Conexión", r.Fallo!.QueHacer);
        Assert.Equal(0, _github.Commits);
    }

    /// <summary>GitHub simulado con un repositorio que ya tiene GitHub Pages activo: cuenta los commits subidos.</summary>
    private sealed class GitHubFalso : HttpMessageHandler
    {
        public int Commits { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var ruta = request.RequestUri!.AbsolutePath;
            var (estado, texto) = (request.Method.Method, ruta) switch
            {
                ("GET", "/repos/D/m") => (HttpStatusCode.OK, """{"default_branch":"main"}"""),
                ("GET", "/repos/D/m/git/ref/heads/main") => (HttpStatusCode.OK, """{"object":{"sha":"c0"}}"""),
                ("GET", "/repos/D/m/pages") => (HttpStatusCode.OK, """{"html_url":"https://d.github.io/m/"}"""),
                ("GET", "/repos/D/m/pages/builds/latest") => (HttpStatusCode.OK, """{"status":"built","commit":"c0"}"""),
                ("POST", "/repos/D/m/git/commits") => Commit(),
                (_, var r) when r.EndsWith("/refs/heads/main", StringComparison.Ordinal) => (HttpStatusCode.OK, "{}"),
                _ => (HttpStatusCode.Created, """{"sha":"nuevo"}"""),
            };
            return Task.FromResult(new HttpResponseMessage(estado) { Content = new StringContent(texto, Encoding.UTF8, "application/json") });
        }

        private (HttpStatusCode, string) Commit()
        {
            Commits++;
            return (HttpStatusCode.Created, """{"sha":"nuevo"}""");
        }
    }
}
