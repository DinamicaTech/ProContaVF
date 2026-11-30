using ProConta.Nucleo.Auditoria;
using ProConta.Pruebas.Access;
using ProConta.Seguridad.Acceso;
using ProConta.Organizacion.Sociedades;
using ProConta.Seguridad.Permisos;

namespace ProConta.Seguridad.Tests;

/// <summary>Reglas de Configuración › Grupos y permisos sin BD (seguridad/pantallas/grupos-y-permisos).</summary>
[Trait("Area", "Seguridad")]
public class ReglasGruposPermisosTests
{
    // Grupos: 1 Administradores, 2 Contabilidad, 3 Facturación, 4 Consulta (inactivo). Operadores: 1 Ana (admin y contabilidad), 2 Luis (facturación), 3 Jorge (inactivo).
    private static readonly OperadorEdicion Ana = new(1, "Ana", 101, "Ana Sintética", true);
    private static readonly OperadorEdicion Luis = new(2, "Luis", 102, "Luis Sintético", true);
    private static readonly OperadorEdicion Jorge = new(3, "Jorge", 103, "Jorge Sintético", false);
    private static readonly IReadOnlyList<OperadorEdicion> Operadores = [Ana, Luis, Jorge];
    private static readonly IReadOnlyList<SociedadEdicion> Sociedades = [new("T01", "Sociedad uno", "B0"), new("T02", "Sociedad dos", "B1")];

    private static EstadoPermisos Base(IEnumerable<(string, int)>? permisos = null, IEnumerable<(string, int)>? accesos = null, IEnumerable<(int, int)>? miembros = null, bool consultaActivo = false) =>
        new([new(1, "ADMINISTRADORES", "Administradores", null, true), new(2, "CONTABILIDAD", "Contabilidad", null, true),
             new(3, "FACTURACION", "Facturación", null, true), new(4, "CONSULTA", "Consulta", null, consultaActivo)],
            (permisos ?? []).ToHashSet(), (accesos ?? []).ToHashSet(), (miembros ?? [(1, 1), (1, 2), (2, 3), (3, 4)]).ToHashSet());

    [Fact]
    public void UnaAccionSinGruposLaPuedeCualquieraYConGruposSoloEllos()
    {
        var libre = Base();
        Assert.True(libre.Puede(Luis, Acciones.FacturasValidar));
        Assert.Equal(TipoQuien.Todos, libre.Quien(Acciones.FacturasValidar).Tipo);

        var configurada = Base([(Acciones.FacturasValidar, 1)]);
        Assert.True(configurada.Puede(Ana, Acciones.FacturasValidar));
        Assert.False(configurada.Puede(Luis, Acciones.FacturasValidar));
        Assert.Equal("Administradores", configurada.Quien(Acciones.FacturasValidar).Texto);
        Assert.False(configurada.Puede(Jorge, Acciones.FacturasEditar)); // inactivo: nada
    }

    [Fact]
    public void SinGruposSigueASuRespaldoYLaSeguridadSoloLosAdministradores()
    {
        var e = Base([(Acciones.FacturasEditar, 3)]);
        Assert.False(e.Puede(Ana, Acciones.TrimestreCambiar)); // Como «Editar facturas»: solo Facturación
        Assert.True(e.Puede(Luis, Acciones.TrimestreCambiar));
        Assert.Equal("Como «Editar facturas»: Facturación", e.Quien(Acciones.TrimestreCambiar).Texto);
        Assert.True(e.Puede(Ana, Acciones.Operadores));
        Assert.False(e.Puede(Luis, Acciones.Operadores));
        Assert.Equal("Como «Liquidar el IVA»: Como «Cambiar el trimestre activo»: Como «Editar facturas»: Facturación", e.Quien(Acciones.Dividendos).Texto);
    }

    [Fact]
    public void UnaAccionQueSoloTienenGruposInactivosNoLaPuedeNadieYSeAvisa()
    {
        var e = Base([(Acciones.Dividendos, 4)], consultaActivo: false);
        Assert.Equal(TipoQuien.Nadie, e.Quien(Acciones.Dividendos).Tipo);
        Assert.False(e.Puede(Ana, Acciones.Dividendos));
        Assert.Contains(ReglasGruposPermisos.Avisos(e, Operadores, Sociedades), a => a.Contains("Repartir dividendos"));
    }

    [Fact]
    public void LasSociedadesSinAsignarSonDeTodosYAsignadasSoloDeSusGrupos()
    {
        Assert.True(Base().Entra(Luis, "T02"));
        var e = Base(accesos: [("T01", 1), ("T01", 2)]);
        Assert.True(e.Entra(Ana, "T01"));
        Assert.False(e.Entra(Ana, "T02"));
        Assert.False(e.Entra(Luis, "T01"));
        Assert.Contains("Luis no podrá entrar en ninguna sociedad.", ReglasGruposPermisos.Avisos(e, Operadores, Sociedades));
    }

    [Fact]
    public void LasConsecuenciasDicenQuienGanaYQuienPierde()
    {
        var antes = Base([(Acciones.FacturasRectificar, 1)]);
        var despues = Base([(Acciones.FacturasEditar, 3)]);
        var c = ReglasGruposPermisos.Consecuencias(antes, despues, Operadores, Sociedades);
        var editar = Assert.Single(c, x => x.Que == "Editar facturas");
        Assert.Equal(["Ana"], editar.Pierden);
        Assert.Empty(editar.Ganan);
        var rectificar = Assert.Single(c, x => x.Que == "Rectificar facturas");
        Assert.Equal(["Luis"], rectificar.Ganan); // quitar el último grupo la deja libre para todos
        Assert.Equal("Cualquier operador", rectificar.Despues);
        Assert.DoesNotContain(c, x => x.Pierden.Contains("Jorge") || x.Ganan.Contains("Jorge")); // solo operadores activos
    }

    [Fact]
    public void NoSeGuardaSiNadiePuedeGestionarLaSeguridadOSiElActorSeLaQuita()
    {
        var antes = Base();
        var soloFacturacion = Base([(Acciones.Operadores, 3)]);
        Assert.Equal("Seguridad.QuitarsePermisoSeguridad", Assert.Single(ReglasGruposPermisos.Comprobar(antes, soloFacturacion, Operadores, 1)).Codigo);

        var soloInactivo = Base([(Acciones.Operadores, 4)]);
        Assert.Equal("Seguridad.SinGestorSeguridad", Assert.Single(ReglasGruposPermisos.Comprobar(antes, soloInactivo, Operadores, 1)).Codigo);

        var conLosDos = Base([(Acciones.Operadores, 1), (Acciones.Operadores, 3)]);
        Assert.Empty(ReglasGruposPermisos.Comprobar(antes, conLosDos, Operadores, 1));
    }

    [Fact]
    public void AdministradoresNoSeDesactivaYNadieSeSaleDeEl()
    {
        var antes = Base();
        var desactivado = antes with { Grupos = antes.Grupos.Select(g => g.Id == 1 ? g with { Activo = false } : g).ToList() };
        Assert.Contains(ReglasGruposPermisos.Comprobar(antes, desactivado, Operadores, 1), e => e.Codigo == "Seguridad.AdministradoresInactivo");

        var fuera = Base(miembros: [(1, 2), (2, 3)]);
        var errores = ReglasGruposPermisos.Comprobar(antes, fuera, Operadores, 1);
        Assert.Contains(errores, e => e.Codigo == "Seguridad.QuitarseAdministrador");
        Assert.Contains(errores, e => e.Codigo == "Seguridad.UltimoAdministrador");
    }

    [Fact]
    public void LosNombresYCodigosDeGrupoSeComprueban()
    {
        var antes = Base();
        var nuevo = antes with
        {
            Grupos = [.. antes.Grupos, new(-1, "CONTABILIDAD", "contabilidad", null, true), new(-2, "MAL CÓDIGO", "  ", null, true)],
        };
        var codigos = ReglasGruposPermisos.Comprobar(antes, nuevo, Operadores, 1).Select(e => e.Codigo).ToList();
        Assert.Contains("Seguridad.GrupoNombreRepetido", codigos);
        Assert.Contains("Seguridad.GrupoCodigoRepetido", codigos);
        Assert.Contains("Seguridad.GrupoSinNombre", codigos);
        Assert.Contains("Seguridad.GrupoCodigoNoValido", codigos);

        var renombrado = antes with { Grupos = antes.Grupos.Select(g => g.Id == 2 ? g with { Codigo = "OTRO" } : g).ToList() };
        Assert.Contains(ReglasGruposPermisos.Comprobar(antes, renombrado, Operadores, 1), e => e.Codigo == "Seguridad.GrupoCodigoFijo");
    }

    [Fact]
    public void ElCodigoSeProponeDesdeElNombre()
    {
        Assert.Equal("SOLO_CONSULTA", ReglasGruposPermisos.CodigoDe("Solo consulta"));
        Assert.Equal("FACTURACION_Y_COBROS", ReglasGruposPermisos.CodigoDe("  Facturación y cobros! "));
    }

    [Fact]
    public void LosCambiosSeResumenEnFrasesCortas()
    {
        var antes = Base();
        var despues = Base([(Acciones.FacturasValidar, 3)], [("T01", 1)], [(1, 1), (1, 2), (2, 3), (2, 2), (3, 4)]);
        Assert.Equal(["1 permiso de acción", "1 acceso a sociedades", "1 cambio de miembros"], ReglasGruposPermisos.Cambios(antes, despues));
        Assert.True(ReglasGruposPermisos.GrupoCambiado(antes, despues, 2));
        Assert.False(ReglasGruposPermisos.GrupoCambiado(antes, despues, 4));
    }

    [Fact]
    public void CadaAccionDeAccionesEstaEnElCatalogo()
    {
        var codigos = typeof(Acciones).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();
        Assert.All(codigos, c => Assert.NotNull(CatalogoAcciones.Buscar(c)));
        Assert.All(CatalogoAcciones.Todas, a => Assert.Contains(a.Area, CatalogoAcciones.Areas));
    }
}

/// <summary>Servicio de Grupos y permisos contra Access.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Seguridad")]
public sealed class ServicioGruposPermisosTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private static readonly Actor _actor = new("admin.prueba");

    public void Dispose() => _copia.Dispose();

    private ServicioGruposPermisos Servicio() => new(_copia.Bd());

    private async Task<(int Admin, int GrupoAdmin)> PrepararAsync()
    {
        var r = await new ServicioOperadores(_copia.Bd()).CrearPrimerAdministradorAsync("Admin", "Prueba", null, "");
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        await DatosSinteticos.SociedadAsync(_copia.Bd(), "T01", "Sociedad sintética uno");
        await DatosSinteticos.SociedadAsync(_copia.Bd(), "T02", "Sociedad sintética dos", "Q1234567D");
        var g = await _copia.Bd().EjecutarAsync(s => s.EscalarAsync("SELECT IdGrupoOperadores FROM GruposOperadores WHERE Codigo = 'ADMINISTRADORES'"));
        return (r.Valor.IdOperador, Convert.ToInt32(g));
    }

    [Fact]
    public async Task CreaUnGrupoConAccionesSociedadesYMiembrosYElOperadorSoloVeEso()
    {
        var (admin, gAdmin) = await PrepararAsync();
        var luis = await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "Luis");
        var leido = await Servicio().LeerAsync();
        Assert.Contains(leido.Operadores, o => o.Nombre == "Luis");
        Assert.Equal(2, leido.Sociedades.Count(s => s.IdSociedad.StartsWith('T')));

        var e = leido.Estado;
        var nuevo = e with
        {
            Grupos = [.. e.Grupos, new(-1, "FACTURACION", "Facturación", "Facturas", true)],
            Permisos = e.Permisos.Union([(Acciones.FacturasValidar, -1), (Acciones.FacturasValidar, gAdmin)]).ToHashSet(),
            Accesos = e.Accesos.Union([("T01", -1), ("T01", gAdmin), ("T02", gAdmin)]).ToHashSet(),
            Miembros = e.Miembros.Union([(luis, -1)]).ToHashSet(),
        };
        var r = await Servicio().GuardarAsync(e, nuevo, admin, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());

        var ops = new ServicioOperadores(_copia.Bd());
        var autorizadorLuis = new AutorizadorAccionesAccess(_copia.Bd(), ops, luis);
        Assert.True(await autorizadorLuis.PuedeAsync(Acciones.FacturasValidar));
        Assert.False(await autorizadorLuis.PuedeAsync(Acciones.Operadores));
        var sociedades = await new AutorizadorSociedades(_copia.Bd(), ops).FiltrarAsync(luis, ["T01", "T02"]);
        Assert.Equal(["T01"], sociedades);

        var releido = (await Servicio().LeerAsync()).Estado;
        var fact = Assert.Single(releido.Grupos, g => g.Codigo == "FACTURACION");
        Assert.Contains((luis, fact.Id), releido.Miembros);
        var eventos = await _copia.Bd().EjecutarAsync(s => s.ConsultarAsync("SELECT TipoEvento FROM AuditoriaSeguridad", f => f.Texto("TipoEvento") ?? ""));
        Assert.Contains("GRUPO_ALTA", eventos);
        Assert.Contains("PERMISOS_GRUPOS", eventos);
    }

    [Fact]
    public async Task RenombraYDesactivaYElGrupoInactivoNoDaPermisos()
    {
        var (admin, _) = await PrepararAsync();
        var gCons = await DatosSinteticos.GrupoAsync(_copia.Bd(), "CONSULTA");
        var luis = await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "Luis");
        await DatosSinteticos.MiembroAsync(_copia.Bd(), luis, gCons);
        await DatosSinteticos.AccesoSociedadAsync(_copia.Bd(), gCons, "T01");

        var e = (await Servicio().LeerAsync()).Estado;
        var nuevo = e with { Grupos = e.Grupos.Select(g => g.Id == gCons ? g with { Nombre = "Solo consulta", Activo = false } : g).ToList() };
        Assert.True((await Servicio().GuardarAsync(e, nuevo, admin, _actor)).EsCorrecto);

        var g = (await Servicio().LeerAsync()).Estado.Grupo(gCons)!;
        Assert.Equal(("CONSULTA", "Solo consulta", false), (g.Codigo, g.Nombre, g.Activo));
        Assert.Empty(await new AutorizadorSociedades(_copia.Bd(), new ServicioOperadores(_copia.Bd())).FiltrarAsync(luis, ["T01"]));
    }

    [Fact]
    public async Task NoGrabaNadaSiSeQuedariaSinQuienGestioneLaSeguridadNiSinPermiso()
    {
        var (admin, gAdmin) = await PrepararAsync();
        var luis = await DatosSinteticos.OperadorSinContrasenaAsync(_copia.Bd(), "Luis");
        var gFact = await DatosSinteticos.GrupoAsync(_copia.Bd(), "FACTURACION");
        await DatosSinteticos.MiembroAsync(_copia.Bd(), luis, gFact);

        var e = (await Servicio().LeerAsync()).Estado;
        var nuevo = e with { Permisos = e.Permisos.Union([(Acciones.Operadores, gFact), (Acciones.FacturasEditar, gAdmin)]).ToHashSet() };
        var r = await Servicio().GuardarAsync(e, nuevo, admin, _actor);
        Assert.Equal("Seguridad.QuitarsePermisoSeguridad", r.Error!.Codigo);
        Assert.Empty((await Servicio().LeerAsync()).Estado.Permisos);

        var sinPermiso = await Servicio().GuardarAsync(e, nuevo with { Permisos = e.Permisos }, luis, new Actor("Luis"));
        Assert.Equal("Seguridad.SinPermisoOperadores", sinPermiso.Error!.Codigo);
    }

    [Fact]
    public async Task GuardaLaDiferenciaSinPisarLoQueOtroCambioMientras()
    {
        var (admin, gAdmin) = await PrepararAsync();
        var e = (await Servicio().LeerAsync()).Estado;
        // Mientras la pantalla está abierta, otro da T02 a Administradores.
        await DatosSinteticos.AccesoSociedadAsync(_copia.Bd(), gAdmin, "T02");
        var nuevo = e with { Accesos = e.Accesos.Union([("T01", gAdmin)]).ToHashSet() };
        Assert.True((await Servicio().GuardarAsync(e, nuevo, admin, _actor)).EsCorrecto);
        var accesos = (await Servicio().LeerAsync()).Estado.Accesos;
        Assert.Contains(("T01", gAdmin), accesos);
        Assert.Contains(("T02", gAdmin), accesos);
    }
}
