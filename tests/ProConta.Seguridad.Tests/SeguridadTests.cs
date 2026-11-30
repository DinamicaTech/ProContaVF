using System.Security.Cryptography;
using ProConta.Nucleo.Auditoria;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Seguridad.Acceso;
using ProConta.Seguridad.Permisos;

namespace ProConta.Seguridad.Tests;

[Trait("Area", "Seguridad")]
public class HashYPoliticaTests
{
    [Fact]
    public void ContrasenaSeVerificaYNoSeGuardaEnClaro()
    {
        var credencial = HashContrasena.Crear("frase de prueba larga");
        Assert.Equal(HashContrasena.BytesHash, credencial.Hash.Length);
        Assert.Equal(HashContrasena.BytesSalt, credencial.Salt.Length);
        Assert.Equal(210_000, credencial.Iteraciones);
        Assert.True(HashContrasena.Verificar("frase de prueba larga", credencial));
        Assert.False(HashContrasena.Verificar("Frase de prueba larga", credencial));
        Assert.False(HashContrasena.Verificar(null, credencial));
    }

    [Fact]
    public void CompatibleConLasCredencialesDelProgramaAnterior()
    {
        // Misma derivación que el ServicioSeguridad antiguo: PBKDF2-HMAC-SHA256, 32 bytes, iteraciones guardadas.
        var salt = Enumerable.Range(1, 16).Select(i => (byte)i).ToArray();
        var hash = Rfc2898DeriveBytes.Pbkdf2("clave-antigua", salt, 1000, HashAlgorithmName.SHA256, 32);
        Assert.True(HashContrasena.Verificar("clave-antigua", new Credencial(hash, salt, 1000)));
    }

    [Fact]
    public void AmbitoSinConfigurarPermiteATodos()
    {
        Assert.True(PoliticaAmbito.Permite(Array.Empty<(int, string)>(), [], "001"));
    }

    [Fact]
    public void AmbitoConfiguradoSoloPermiteLasAsignaciones()
    {
        (int, string)[] asignaciones = [(1, "001"), (2, "002")];
        Assert.True(PoliticaAmbito.Permite(asignaciones, [1], "001"));
        Assert.False(PoliticaAmbito.Permite(asignaciones, [1], "002"));
        Assert.False(PoliticaAmbito.Permite(asignaciones, [3], "001")); // grupo sin filas no hereda acceso
        Assert.False(PoliticaAmbito.Permite(asignaciones, [], "001"));
    }
}

[Trait("Categoria", "Access")]
[Trait("Area", "Seguridad")]
public sealed class AccesoAccessTests : IDisposable
{
    private sealed class RelojFijo : IReloj
    {
        public DateTime Ahora { get; set; } = new(2026, 10, 31, 20, 0, 0);
    }

    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly RelojFijo _reloj = new();

    public void Dispose() => _copia.Dispose();

    private ServicioAcceso Servicio() => new(_copia.Bd(), new ServicioSociedadesAccess(_copia.Bd()), _reloj);

    private async Task PrepararSociedadesAsync()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética uno");
        await DatosSinteticos.SociedadAsync(bd, "T02", "Sociedad sintética dos", "Q1234567D");
        await DatosSinteticos.EjercicioAsync(bd, 9001, "T01", 2025, cerrado: true);
        await DatosSinteticos.EjercicioAsync(bd, 9002, "T01", 2026);
        await DatosSinteticos.EjercicioAsync(bd, 9003, "T02", 2026);
    }

    [Fact]
    public async Task Cambiar_el_trimestre_sigue_a_editar_facturas_hasta_que_tiene_grupos_propios()
    {
        var bd = _copia.Bd();
        var editores = await DatosSinteticos.GrupoAsync(bd, "EDITORES");
        var otros = await DatosSinteticos.GrupoAsync(bd, "OTROS");
        var ana = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "ana.prueba");
        var luis = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "luis.prueba");
        await DatosSinteticos.MiembroAsync(bd, ana, editores);
        await DatosSinteticos.MiembroAsync(bd, luis, otros);
        await bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO PermisosAccionesGrupo (IdGrupoOperadores, CodigoAccion) VALUES (?, ?)", editores, Acciones.FacturasEditar));
        AutorizadorAccionesAccess De(int operador) => new(bd, new ServicioOperadores(bd), operador);

        // Sin grupos propios, quien edita facturas.
        Assert.True(await De(ana).PuedeAsync(Acciones.TrimestreCambiar));
        Assert.False(await De(luis).PuedeAsync(Acciones.TrimestreCambiar));

        // Con un grupo propio, solo ese.
        await bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO PermisosAccionesGrupo (IdGrupoOperadores, CodigoAccion) VALUES (?, ?)", otros, Acciones.TrimestreCambiar));
        Assert.False(await De(ana).PuedeAsync(Acciones.TrimestreCambiar));
        Assert.True(await De(luis).PuedeAsync(Acciones.TrimestreCambiar));
    }

    [Fact]
    public async Task Las_facturas_pendientes_de_recibir_siguen_a_liquidar_el_iva_hasta_que_tienen_grupos_propios()
    {
        // contabilidad/procesos/facturas-pendientes-recibir 2026-11-17 16:40: PROCESOS.FACTURAS_PENDIENTES, sin grupos, la tiene quien liquida el IVA.
        Assert.Equal(Acciones.LiquidacionIva, Acciones.Respaldo(Acciones.FacturasPendientes));
        // contabilidad/procesos/amortizacion-de-activos 2026-11-17 17:59: PROCESOS.AMORTIZACION, igual.
        Assert.Equal(Acciones.LiquidacionIva, Acciones.Respaldo(Acciones.Amortizacion));
        // contabilidad/procesos/centimos-residuales 2026-11-17 19:05: PROCESOS.CENTIMOS_RESIDUALES, igual.
        Assert.Equal(Acciones.LiquidacionIva, Acciones.Respaldo(Acciones.CentimosResiduales));
        var bd = _copia.Bd();
        var iva = await DatosSinteticos.GrupoAsync(bd, "IVA");
        var otros = await DatosSinteticos.GrupoAsync(bd, "OTROS");
        var ana = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "ana.prueba");
        var luis = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "luis.prueba");
        await DatosSinteticos.MiembroAsync(bd, ana, iva);
        await DatosSinteticos.MiembroAsync(bd, luis, otros);
        await bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO PermisosAccionesGrupo (IdGrupoOperadores, CodigoAccion) VALUES (?, ?)", iva, Acciones.LiquidacionIva));
        AutorizadorAccionesAccess De(int operador) => new(bd, new ServicioOperadores(bd), operador);
        Assert.True(await De(ana).PuedeAsync(Acciones.FacturasPendientes));
        Assert.False(await De(luis).PuedeAsync(Acciones.FacturasPendientes));
        await bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO PermisosAccionesGrupo (IdGrupoOperadores, CodigoAccion) VALUES (?, ?)", otros, Acciones.FacturasPendientes));
        Assert.False(await De(ana).PuedeAsync(Acciones.FacturasPendientes));
        Assert.True(await De(luis).PuedeAsync(Acciones.FacturasPendientes));
    }

    [Fact]
    public async Task PrimerAdministradorSoloSinOperadores()
    {
        var acceso = Servicio();
        Assert.False(await acceso.Operadores.HayOperadoresAsync());
        var admin = await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "frase de prueba larga");
        Assert.True(admin.EsCorrecto, admin.Error?.ToString());
        Assert.True(await acceso.Operadores.HayOperadoresAsync());
        Assert.Single(await acceso.Operadores.GruposActivosAsync(admin.Valor.IdOperador));
        Assert.Equal("Seguridad.YaHayOperadores", (await acceso.Operadores.CrearPrimerAdministradorAsync("otro", "frase de prueba larga")).Error!.Codigo);

        Assert.True((await acceso.AutenticarAsync(" ADMIN.prueba ", "frase de prueba larga")).EsCorrecto);
    }

    [Fact]
    public async Task PrimerAdministradorSinContrasenaEntraConContrasenaVacia()
    {
        var acceso = Servicio();
        var admin = await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "");
        Assert.True(admin.EsCorrecto, admin.Error?.ToString());
        Assert.False(admin.Valor.TieneContrasena);
        var sesion = await acceso.AutenticarAsync("admin.prueba", "");
        Assert.True(sesion.EsCorrecto);
        Assert.True(sesion.Valor.SinContrasena);
    }

    [Fact]
    public async Task ContrasenaSinLongitudNiComplejidadYVaciaLaQuita()
    {
        var acceso = Servicio();
        var admin = await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "a");
        Assert.True(admin.EsCorrecto, admin.Error?.ToString());
        Assert.True((await acceso.AutenticarAsync("admin.prueba", "a")).EsCorrecto);
        Assert.False((await acceso.AutenticarAsync("admin.prueba", "")).EsCorrecto);

        Assert.True((await acceso.Operadores.EstablecerContrasenaAsync(admin.Valor.IdOperador, "b", new Actor("prueba"))).EsCorrecto);
        Assert.True((await acceso.AutenticarAsync("admin.prueba", "b")).EsCorrecto);

        Assert.True((await acceso.Operadores.EstablecerContrasenaAsync(admin.Valor.IdOperador, "", new Actor("prueba"))).EsCorrecto);
        Assert.False((await acceso.Operadores.ObtenerAsync(admin.Valor.IdOperador))!.TieneContrasena);
        Assert.True((await acceso.AutenticarAsync("admin.prueba", "")).EsCorrecto);
        Assert.False((await acceso.AutenticarAsync("admin.prueba", "b")).EsCorrecto);
    }

    [Fact]
    public async Task FallosDeAccesoNoDicenQueCredencialFallo()
    {
        var acceso = Servicio();
        await acceso.Operadores.CrearPrimerAdministradorAsync("admin.prueba", "frase de prueba larga");
        await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "inactivo.prueba", activo: false);

        var malaClave = await acceso.AutenticarAsync("admin.prueba", "otra frase cualquiera");
        var noExiste = await acceso.AutenticarAsync("nadie.prueba", "frase de prueba larga");
        var inactivo = await acceso.AutenticarAsync("inactivo.prueba", "");
        Assert.All(new[] { malaClave, noExiste, inactivo }, r => Assert.Equal("Acceso.CredencialesNoValidas", r.Error!.Codigo));
        Assert.Equal(malaClave.Error!.Mensaje, noExiste.Error!.Mensaje);

        var detalles = await _copia.Bd().EjecutarAsync(s => s.ConsultarAsync(
            "SELECT TipoEvento, Resultado, Detalle, Actor FROM AuditoriaSeguridad", f => $"{f.Texto("TipoEvento")}|{f.Texto("Resultado")}|{f.Texto("Detalle")}|{f.Texto("Actor")}"));
        Assert.Contains(detalles, d => d.StartsWith("LOGIN_FALLIDO|INACTIVO"));
        Assert.DoesNotContain(detalles, d => d.Contains("frase", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task OperadorHeredadoSinContrasenaEntraConContrasenaVacia()
    {
        await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "heredado.prueba");
        var acceso = Servicio();
        var sesion = await acceso.AutenticarAsync("heredado.prueba", "");
        Assert.True(sesion.EsCorrecto);
        Assert.True(sesion.Valor.SinContrasena);
        Assert.False((await acceso.AutenticarAsync("heredado.prueba", "algo")).EsCorrecto);
    }

    [Fact]
    public async Task CuatroFasesConEmpresasAutorizadasYPreferencias()
    {
        await PrepararSociedadesAsync();
        var bd = _copia.Bd();
        var acceso = Servicio();
        var idOperador = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "operador.prueba");
        await acceso.Operadores.EstablecerContrasenaAsync(idOperador, "frase de prueba larga", new Actor("prueba"));
        var sesion = (await acceso.AutenticarAsync("operador.prueba", "frase de prueba larga")).Valor;
        Assert.Equal(new DateTimeOffset(_reloj.Ahora), sesion.FechaHoraAutenticacion);
        Assert.False(sesion.SinContrasena);

        // Sin configurar el ámbito, ve todas las empresas.
        Assert.Equal(["T01", "T02"], (await acceso.ListarSociedadesAsync(sesion)).Valor.Sociedades.Select(x => x.IdSociedad).Order());

        // Ámbito configurado: un grupo con T01 y otro sin filas.
        var conAcceso = await DatosSinteticos.GrupoAsync(bd, "CON_T01");
        var sinFilas = await DatosSinteticos.GrupoAsync(bd, "SIN_FILAS");
        await DatosSinteticos.AccesoSociedadAsync(bd, conAcceso, "T01");
        await DatosSinteticos.MiembroAsync(bd, idOperador, sinFilas);
        Assert.Empty((await acceso.ListarSociedadesAsync(sesion)).Valor.Sociedades);
        Assert.Equal("Acceso.SociedadNoDisponible", (await acceso.ListarEjerciciosAsync(sesion, "T01")).Error!.Codigo);

        await DatosSinteticos.MiembroAsync(bd, idOperador, conAcceso);
        var opciones = (await acceso.ListarSociedadesAsync(sesion)).Valor;
        Assert.Equal(["T01"], opciones.Sociedades.Select(x => x.IdSociedad));
        Assert.Equal("T01", opciones.IdPropuesta);

        // Empresa no autorizada e inexistente dan el mismo error.
        var noAutorizada = await acceso.ListarEjerciciosAsync(sesion, "T02");
        var inexistente = await acceso.ListarEjerciciosAsync(sesion, "ZZZ");
        Assert.Equal(noAutorizada.Error!.Mensaje, inexistente.Error!.Mensaje);

        var ejercicios = (await acceso.ListarEjerciciosAsync(sesion, "T01")).Valor;
        Assert.Equal(9002, ejercicios.IdPropuesto);

        // Ejercicio cerrado permite entrar, y queda como preferencia.
        var completo = await acceso.CompletarAsync(sesion, "T01", 9001);
        Assert.True(completo.EsCorrecto, completo.Error?.ToString());
        Assert.True(completo.Valor.EjercicioCerrado);
        Assert.Equal(9001, (await acceso.ListarEjerciciosAsync(sesion, "T01")).Valor.IdPropuesto);
        Assert.Equal("Organizacion.ContextoNoValido", (await acceso.CompletarAsync(sesion, "T01", 9003)).Error!.Codigo);
        Assert.True((await acceso.ValidarContextoAsync(completo.Valor)).EsCorrecto);
    }

    [Fact]
    public async Task CambiarDeEjercicioYDeSociedadConLaMismaSesion()
    {
        // plataforma/contenedor 2026-11-28: el cambio de ejercicio sin volver a entrar reutiliza la sesión abierta al entrar.
        await PrepararSociedadesAsync();
        var bd = _copia.Bd();
        var acceso = Servicio();
        await DatosSinteticos.OperadorSinContrasenaAsync(bd, "operador.prueba");
        var sesion = (await acceso.AutenticarAsync("operador.prueba", "")).Valor;

        var primero = await acceso.CompletarAsync(sesion, "T01", 9002);
        Assert.True(primero.EsCorrecto, primero.Error?.ToString());
        var otroEjercicio = await acceso.CompletarAsync(sesion, "T01", 9001);
        Assert.True(otroEjercicio.EsCorrecto, otroEjercicio.Error?.ToString());
        Assert.Equal(9001, otroEjercicio.Valor.Contexto.IdSociedadEjercicio);
        Assert.Equal(9001, (await acceso.ListarEjerciciosAsync(sesion, "T01")).Valor.IdPropuesto);

        var otraSociedad = await acceso.CompletarAsync(sesion, "T02", 9003);
        Assert.True(otraSociedad.EsCorrecto, otraSociedad.Error?.ToString());
        Assert.Equal("T02", otraSociedad.Valor.Contexto.IdSociedad);
        Assert.Equal("T02", (await acceso.ListarSociedadesAsync(sesion)).Valor.IdPropuesta);
        Assert.True((await acceso.ValidarContextoAsync(otraSociedad.Valor)).EsCorrecto);
    }

    [Fact]
    public async Task LaSesionSeRevalidaEnCadaOperacion()
    {
        await PrepararSociedadesAsync();
        var bd = _copia.Bd();
        var acceso = Servicio();
        var id = await DatosSinteticos.OperadorSinContrasenaAsync(bd, "operador.prueba");
        var sesion = (await acceso.AutenticarAsync("operador.prueba", "")).Valor;
        var contexto = (await acceso.CompletarAsync(sesion, "T02", 9003)).Valor;

        // Otra instancia del servicio no reconoce la sesión.
        Assert.Equal("Acceso.SesionNoValida", (await Servicio().ValidarAsync(sesion)).Error!.Codigo);

        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE OperadoresSeguridad SET Activo = False WHERE IdOperador = ?", id));
        Assert.Equal("Acceso.SesionNoValida", (await acceso.ValidarContextoAsync(contexto)).Error!.Codigo);

        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE OperadoresSeguridad SET Activo = True WHERE IdOperador = ?", id));
        var nueva = (await acceso.AutenticarAsync("operador.prueba", "")).Valor;
        Assert.True((await acceso.ValidarAsync(nueva)).EsCorrecto);
        await acceso.CerrarSesionAsync(nueva);
        Assert.False((await acceso.ValidarAsync(nueva)).EsCorrecto);
    }
}
