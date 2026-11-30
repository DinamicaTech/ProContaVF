using ProConta.Nucleo.Auditoria;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Seguridad.Acceso;
using ProConta.Seguridad.Permisos;

namespace ProConta.Seguridad.Tests;

/// <summary>Reglas de la política de contraseñas sin BD (seguridad/permisos/politica-contrasenas).</summary>
[Trait("Area", "Seguridad")]
public class PoliticaContrasenaTests
{
    [Fact]
    public void Por_defecto_no_exige_nada_y_a_vale()
    {
        var p = PoliticaContrasena.Libre;
        Assert.False(p.ExigeAlgo);
        Assert.True(p.Cumple("a"));
        Assert.True(p.Cumple(""));
        Assert.True(p.Cumple(null));
        Assert.Empty(p.Evaluar("a"));
    }

    [Fact]
    public void Obligatoria_rechaza_la_vacia()
    {
        var p = new PoliticaContrasena(true, 0, 0);
        Assert.False(p.Cumple(""));
        Assert.False(p.Cumple(null));
        Assert.True(p.Cumple("a"));
        var error = p.Validar("");
        Assert.NotNull(error);
        Assert.Equal("Seguridad.ContrasenaNoCumple", error!.Codigo);
        Assert.Contains("poner una contraseña", error.Causa);
    }

    [Theory]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData("", true)] // sin ser obligatoria, vacía es «sin contraseña»
    public void Longitud_minima(string clave, bool cumple) => Assert.Equal(cumple, new PoliticaContrasena(false, 8, 0).Cumple(clave));

    [Theory]
    [InlineData("abcdefgh", 1)]
    [InlineData("abcdEFGH", 2)]
    [InlineData("abcD1234", 3)]
    [InlineData("aB3 ", 4)] // el espacio cuenta como símbolo
    [InlineData("ñÑ", 2)]
    public void Cuenta_los_tipos_de_caracter(string clave, int tipos) => Assert.Equal(tipos, PoliticaContrasena.Tipos(clave));

    [Fact]
    public void Tipos_exigidos_y_mensaje_con_lo_que_falta()
    {
        var p = new PoliticaContrasena(true, 8, 2);
        Assert.False(p.Cumple("abcdefgh"));
        Assert.True(p.Cumple("abcdefg1"));
        var reglas = p.Evaluar("abc");
        Assert.Equal(3, reglas.Count);
        Assert.True(reglas[0].Cumple);
        Assert.False(reglas[1].Cumple);
        Assert.False(reglas[2].Cumple);
        var error = p.Validar("abc")!;
        Assert.Contains("al menos 8 caracteres", error.Causa);
        Assert.Contains("al menos 2 tipos", error.Causa);
    }
}

/// <summary>La política aplicada en el servicio de operadores y en el acceso, contra Access.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Seguridad")]
public sealed class PoliticaContrasenasAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private ServicioAcceso Servicio() => new(_copia.Bd(), new ServicioSociedadesAccess(_copia.Bd()));

    private Task PoliticaAsync(bool obligatoria, int longitud, int tipos) =>
        _copia.Bd().EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion) VALUES (?)", (byte)1);
            await s.EjecutarAsync("UPDATE Configuracion SET ContrasenaObligatoria = ?, ContrasenaLongitudMinima = ?, ContrasenaTiposCaracter = ?", obligatoria, (short)longitud, (short)tipos);
            return true;
        });

    private async Task SociedadAsync()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética uno");
        await DatosSinteticos.EjercicioAsync(bd, 9002, "T01", 2026);
    }

    [Fact]
    public async Task Sin_configurar_todo_sigue_como_antes()
    {
        var acceso = Servicio();
        Assert.Equal(PoliticaContrasena.Libre, await acceso.Operadores.LeerPoliticaAsync());
        var admin = await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "a");
        Assert.True(admin.EsCorrecto);
        var r = await acceso.AutenticarAsync("admin.prueba", "a");
        Assert.True(r.EsCorrecto);
        Assert.False(r.Valor.DebeCambiarContrasena);
    }

    [Fact]
    public async Task El_primer_administrador_y_el_cambio_cumplen_la_politica()
    {
        await PoliticaAsync(true, 8, 2);
        var operadores = Servicio().Operadores;
        var corta = await operadores.CrearPrimerAdministradorAsync("admin.prueba", "abc");
        Assert.False(corta.EsCorrecto);
        Assert.Equal("Seguridad.ContrasenaNoCumple", corta.Error!.Codigo);
        Assert.False(await operadores.HayOperadoresAsync());

        var admin = await operadores.CrearPrimerAdministradorAsync("admin.prueba", "clave-larga1");
        Assert.True(admin.EsCorrecto);
        var actor = new Actor("admin.prueba");
        Assert.False((await operadores.EstablecerContrasenaAsync(admin.Valor.IdOperador, "", actor)).EsCorrecto); // obligatoria: no se quita
        Assert.False((await operadores.EstablecerContrasenaAsync(admin.Valor.IdOperador, "solominusculas", actor)).EsCorrecto);
        Assert.True((await operadores.EstablecerContrasenaAsync(admin.Valor.IdOperador, "otra-clave2", actor)).EsCorrecto);
    }

    [Fact]
    public async Task Quien_no_cumple_al_entrar_cambia_la_contrasena_antes_de_elegir_sociedad()
    {
        await SociedadAsync();
        var acceso = Servicio();
        await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "abc");
        await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "libre.prueba");
        await PoliticaAsync(true, 8, 0);

        var r = await acceso.AutenticarAsync("admin.prueba", "abc");
        Assert.True(r.EsCorrecto); // entra con la suya, pero tiene que cambiarla
        var sesion = r.Valor;
        Assert.True(sesion.DebeCambiarContrasena);
        var bloqueada = await acceso.ListarSociedadesAsync(sesion);
        Assert.False(bloqueada.EsCorrecto);
        Assert.Equal("Acceso.CambioContrasenaPendiente", bloqueada.Error!.Codigo);
        Assert.False((await acceso.CompletarAsync(sesion, "T01", 9002)).EsCorrecto);

        Assert.False((await acceso.CambiarContrasenaAlEntrarAsync(sesion, "corta")).EsCorrecto);
        Assert.True(sesion.DebeCambiarContrasena);
        Assert.True((await acceso.CambiarContrasenaAlEntrarAsync(sesion, "ya-es-larga")).EsCorrecto);
        Assert.False(sesion.DebeCambiarContrasena);
        Assert.True((await acceso.ListarSociedadesAsync(sesion)).EsCorrecto);
        Assert.True((await acceso.AutenticarAsync("admin.prueba", "ya-es-larga")).EsCorrecto);

        // Sin contraseña y obligatoria: entra al elegirlo, pero tiene que poner una.
        var libre = await acceso.AutenticarSinContrasenaAsync("libre.prueba");
        Assert.NotNull(libre);
        Assert.True(libre!.DebeCambiarContrasena);
    }

    [Fact]
    public async Task La_que_pone_un_administrador_a_otro_es_provisional()
    {
        var acceso = Servicio();
        var admin = await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "clave-admin");
        var otro = await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "otro.prueba");
        var actor = new Actor("admin.prueba");

        Assert.True((await acceso.Operadores.EstablecerContrasenaAsync(otro, "provisional", admin.Valor.IdOperador, actor)).EsCorrecto);
        var entrada = await acceso.AutenticarAsync("otro.prueba", "provisional");
        Assert.True(entrada.Valor.DebeCambiarContrasena);
        Assert.Contains("provisional", entrada.Valor.MotivoCambioContrasena);
        Assert.True((await acceso.CambiarContrasenaAlEntrarAsync(entrada.Valor, "la-mia")).EsCorrecto);
        Assert.False((await acceso.AutenticarAsync("otro.prueba", "la-mia")).Valor.DebeCambiarContrasena);

        // La que se pone uno mismo no es provisional.
        Assert.True((await acceso.Operadores.EstablecerContrasenaAsync(admin.Valor.IdOperador, "nueva-admin", admin.Valor.IdOperador, actor)).EsCorrecto);
        Assert.False((await acceso.AutenticarAsync("admin.prueba", "nueva-admin")).Valor.DebeCambiarContrasena);
    }

    [Fact]
    public async Task Cambiar_mi_contrasena_pide_la_actual()
    {
        var operadores = Servicio().Operadores;
        var admin = await operadores.CrearPrimerAdministradorAsync("admin.prueba", "clave-actual");
        var id = admin.Valor.IdOperador;
        var actor = new Actor("admin.prueba");
        var mal = await operadores.CambiarMiContrasenaAsync(id, "otra", "clave-nueva", actor);
        Assert.Equal("Seguridad.ContrasenaActualNoValida", mal.Error!.Codigo);
        Assert.True((await operadores.CambiarMiContrasenaAsync(id, "clave-actual", "clave-nueva", actor)).EsCorrecto);
        Assert.True(HashContrasena.Verificar("clave-nueva", (await operadores.ObtenerAsync(id))!.Credencial!));
    }
}
