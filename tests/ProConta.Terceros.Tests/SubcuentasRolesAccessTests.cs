using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;
using ProConta.Terceros.Roles;

namespace ProConta.Terceros.Tests;

/// <summary>Subcuentas automáticas de los roles (terceros/roles 2026-11-16): alta al dar el rol y borrado al quitarlo.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Terceros")]
public sealed class SubcuentasRolesAccessTests : IDisposable
{
    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _c2019 = new("T01", 9000, 2019);
    private readonly ContextoSociedadEjercicio _c2025 = new("T01", 9001, 2025);
    private readonly ContextoSociedadEjercicio _c2026 = new("T01", 9002, 2026);

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();
    private RepositorioTercerosAccess Repo => new(Bd);
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private SubcuentasRoles Sub => new(Bd, Cuentas, new RelojFijo(new DateTime(2026, 11, 16, 10, 0, 0)));

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9000, "T01", 2019, cerrado: true);
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2025);
        await DatosSinteticos.EjercicioAsync(Bd, 9002, "T01", 2026);
        await Cuentas.AltaAsync(_c2026, new AltaCuenta("430", "Clientes", EsImputable: false));
    }

    private async Task<Tercero> Guardar(Tercero t)
    {
        var r = await Repo.GuardarAsync(t.Clonar(), _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    private Task Apunte(int idSociedadEjercicio, DateTime fecha, string cuenta) => Bd.EjecutarAsync(async s =>
    {
        await s.EjecutarAsync(
            "INSERT INTO Asientos (IdSociedadEjercicio, FechaContable, Descripcion, TipoAsiento, EstadoAsiento, OperadorCreacion, FechaHoraCreacion, TotalDebe, TotalHaber, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            idSociedadEjercicio, fecha, "Asiento sintético", (byte)1, (byte)1, "prueba", DateTime.Now, 100m, 100m, 1);
        var asiento = await s.UltimoIdAsync();
        await s.EjecutarAsync("INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente) VALUES (?, ?, ?, ?, ?, ?, ?)",
            asiento, (short)1, cuenta, 100m, null, (byte)0, false);
        await s.EjecutarAsync("INSERT INTO Apuntes (IdAsiento, Orden, CuentaContable, ImporteDebe, ImporteHaber, TipoApunte, GeneradoAutomaticamente) VALUES (?, ?, ?, ?, ?, ?, ?)",
            asiento, (short)2, "5720001", null, 100m, (byte)0, false);
        return true;
    });

    /// <summary>Lo que hace la ficha: al guardar con el rol Cliente activo y sin cuenta, crea la siguiente 430 y la asigna.</summary>
    private async Task<Tercero> ClienteConCuentaAutomaticaAsync(string razon)
    {
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = razon, CuentasRoles = new CuentasRolesFicha("T01") };
        t.Roles.Cliente = new RolCliente();
        var crear = Assert.Single(SubcuentasRoles.QueCrear(t.Roles, t.CuentasRoles));
        Assert.Equal(ClaseCuentaRol.Cliente, crear);
        var cuenta = await Sub.CrearAsync(crear, razon, _c2026);
        Assert.True(cuenta.EsCorrecto, cuenta.Error?.ToString());
        t.CuentasRoles.Cliente = cuenta.Valor.IdIdentidadContable;
        return await Guardar(t);
    }

    private static Tercero Quitar(Tercero t)
    {
        var copia = t.Clonar();
        copia.Roles.Cliente!.Activo = false;
        return copia;
    }

    [Fact]
    public void QueCrearDaLaCuentaDeCadaRolActivoSinCuenta()
    {
        var roles = new RolesFicha { Cliente = new RolCliente(), Proveedor = new RolProveedor(), Contacto = new RolContacto(), Empleado = new RolEmpleado("T01") };
        Assert.Equal([ClaseCuentaRol.Cliente, ClaseCuentaRol.Acreedor, ClaseCuentaRol.Empleado], SubcuentasRoles.QueCrear(roles, new CuentasRolesFicha("T01")));
        // Con cuenta de proveedor (400) ya no se crea la de acreedor; un rol quitado tampoco recibe cuenta; la retención nunca se crea sola.
        roles.Cliente.Activo = false;
        Assert.Equal([ClaseCuentaRol.Empleado], SubcuentasRoles.QueCrear(roles, new CuentasRolesFicha("T01") { Proveedor = 1 }));
        // El empleado de otra sociedad no recibe cuenta en esta.
        roles.Empleado = new RolEmpleado("T02");
        Assert.Empty(SubcuentasRoles.QueCrear(roles, new CuentasRolesFicha("T01") { Proveedor = 1 }));
        Assert.Equal("473", SubcuentasRoles.Raiz(ClaseCuentaRol.Retencion));
        Assert.Equal("Retención IRPF Sintética SL", SubcuentasRoles.NombreCuenta(ClaseCuentaRol.Retencion, "Sintética SL"));
    }

    [Fact]
    public async Task AlDarElRolSeCreaLaSiguienteSubcuentaYAlQuitarloSinMovimientosSeBorra()
    {
        await PrepararAsync();
        await Cuentas.AltaAsync(_c2026, new AltaCuenta("4300001", "Cliente sintético existente"));
        var t = await ClienteConCuentaAutomaticaAsync("Sintética SL");
        var cuenta = (await Cuentas.CuentaDeIdentidadAsync(_c2026, t.CuentasRoles!.Cliente!.Value))!;
        Assert.Equal("4300002", cuenta.Codigo);
        Assert.Equal("Sintética SL", cuenta.Nombre);
        Assert.NotNull(cuenta.IdCuentaPadre);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM HistorialTerceros WHERE IdTercero = ? AND Campo = 'CuentaCliente T01'", t.IdTercero));

        var guardado = await Guardar(Quitar(t));
        var q = Assert.Single(SubcuentasRoles.QueEliminar(t, guardado));
        var cambio = await Sub.EliminarAsync(guardado.IdTercero, q, _c2026, _actor);
        Assert.Equal(TipoCambioSubcuenta.Eliminada, cambio.Tipo);
        Assert.Equal("4300002", cambio.Codigo);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE Codigo = '4300002'"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CodigosContablesReservados WHERE Codigo = '4300002'"));
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM CuentasClientesSociedad"));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM HistorialTerceros WHERE IdTercero = ? AND Campo = 'CuentaCliente T01'", t.IdTercero));
        // El código vuelve a quedar libre para el siguiente cliente.
        Assert.Equal("4300002", await Cuentas.SiguienteSubcuentaAsync(_c2026, "430"));
        // Quitar un rol que ya estaba quitado no vuelve a intentarlo.
        Assert.Empty(SubcuentasRoles.QueEliminar(guardado, guardado));
    }

    [Fact]
    public async Task ConMovimientosEnLosUltimosCincoAnosNoSeBorra()
    {
        await PrepararAsync();
        var t = await ClienteConCuentaAutomaticaAsync("Sintética SL");
        var identidad = t.CuentasRoles!.Cliente!.Value;
        var codigo = (await Cuentas.CuentaDeIdentidadAsync(_c2026, identidad))!.Codigo;
        await Apunte(9002, new DateTime(2026, 3, 1), codigo);

        var guardado = await Guardar(Quitar(t));
        var cambio = await Sub.EliminarAsync(guardado.IdTercero, Assert.Single(SubcuentasRoles.QueEliminar(t, guardado)), _c2026, _actor);
        Assert.Equal(TipoCambioSubcuenta.Conservada, cambio.Tipo);
        Assert.Contains("16/11/2021", cambio.Texto);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ?", identidad));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasClientesSociedad"));
    }

    [Fact]
    public async Task ConApuntesDeHaceMasDeCincoAnosSoloSeBorraDondeEstaVacia()
    {
        await PrepararAsync();
        var vieja = (await Cuentas.AltaAsync(_c2019, new AltaCuenta("4300007", "Cliente antiguo sintético"))).Valor;
        await Cuentas.AltaEnEjercicioAsync(_c2025, vieja.IdIdentidadContable);
        await Cuentas.AltaEnEjercicioAsync(_c2026, vieja.IdIdentidadContable);
        await Apunte(9000, new DateTime(2019, 5, 1), "4300007");
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Antigua SL", CuentasRoles = new CuentasRolesFicha("T01") { Cliente = vieja.IdIdentidadContable } };
        t.Roles.Cliente = new RolCliente();
        t = await Guardar(t);

        var guardado = await Guardar(Quitar(t));
        var cambio = await Sub.EliminarAsync(guardado.IdTercero, Assert.Single(SubcuentasRoles.QueEliminar(t, guardado)), _c2026, _actor);
        Assert.Equal(TipoCambioSubcuenta.EliminadaEnRecientes, cambio.Tipo);
        Assert.Contains("2025, 2026", cambio.Texto);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ?", vieja.IdIdentidadContable));
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ? AND IdSociedadEjercicio = 9000", vieja.IdIdentidadContable));
        // La identidad y la asignación siguen: si se vuelve a dar el rol, la ficha ofrece crearla con el mismo código.
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasClientesSociedad"));
    }

    [Fact]
    public async Task UnaSubcuentaQueUsaOtroTerceroNoSeBorra()
    {
        await PrepararAsync();
        var t = await ClienteConCuentaAutomaticaAsync("Sintética SL");
        var otro = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Clientes varios SL", CuentasRoles = new CuentasRolesFicha("T01") { Cliente = t.CuentasRoles!.Cliente } };
        otro.Roles.Cliente = new RolCliente();
        await Guardar(otro);

        var guardado = await Guardar(Quitar(t));
        var cambio = await Sub.EliminarAsync(guardado.IdTercero, Assert.Single(SubcuentasRoles.QueEliminar(t, guardado)), _c2026, _actor);
        Assert.Equal(TipoCambioSubcuenta.Conservada, cambio.Tipo);
        Assert.Equal(1, await Contar("SELECT COUNT(*) FROM CuentasContables WHERE IdIdentidadContable = ?", t.CuentasRoles.Cliente!.Value));
        Assert.Equal(2, await Contar("SELECT COUNT(*) FROM CuentasClientesSociedad"));
    }

    [Fact]
    public async Task ElProveedorRecibeUna410YAutoCreaTambienLa400ConSuNombre()
    {
        await PrepararAsync();
        var acreedor = await Sub.CrearAsync(ClaseCuentaRol.Acreedor, "Suministros Sintéticos SL", _c2026);
        Assert.StartsWith("410", acreedor.Valor.Codigo);
        var proveedor = await Sub.CrearAsync(ClaseCuentaRol.Proveedor, "Suministros Sintéticos SL", _c2026);
        Assert.StartsWith("400", proveedor.Valor.Codigo);
        var retencion = await Sub.CrearAsync(ClaseCuentaRol.Retencion, "Cliente Sintético SL", _c2026);
        Assert.StartsWith("473", retencion.Valor.Codigo);
        Assert.Equal("Retención IRPF Cliente Sintético SL", retencion.Valor.Nombre);
        Assert.Equal("Roles.SinNombreParaCuenta", (await Sub.CrearAsync(ClaseCuentaRol.Cliente, " ", _c2026)).Error!.Codigo);
    }

    // Nombre comercial en la descripción de la subcuenta (contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-07).

    private Task<string?> Descripcion(int identidad) =>
        Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT Descripcion FROM CuentasContables WHERE IdIdentidadContable = ?", f => f.Texto("Descripcion"), identidad));

    private async Task<Tercero> ProveedorConCuentaAutomaticaAsync(string razon, string? comercial)
    {
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = razon, NombreComercial = comercial, CuentasRoles = new CuentasRolesFicha("T01") };
        t.Roles.Proveedor = new RolProveedor();
        var crear = Assert.Single(SubcuentasRoles.QueCrear(t.Roles, t.CuentasRoles));
        var cuenta = await Sub.CrearAsync(crear, razon, _c2026);
        Assert.True(cuenta.EsCorrecto, cuenta.Error?.ToString());
        t.CuentasRoles.Acreedor = cuenta.Valor.IdIdentidadContable;
        return await Guardar(t);
    }

    [Fact]
    public async Task LaSubcuentaNuevaLlevaElNombreComercialEnLaDescripcionYLaEncuentraElBuscador()
    {
        await PrepararAsync();
        var t = await ProveedorConCuentaAutomaticaAsync("Inversiones Sintéticas del Norte SL", "Piscinas Sonda");
        var identidad = t.CuentasRoles!.Acreedor!.Value;
        Assert.Equal("Piscinas Sonda", await Descripcion(identidad));
        // El nombre de la subcuenta sigue siendo la razón social: es lo que sale en apuntes y libros.
        var cuenta = (await Cuentas.CuentaDeIdentidadAsync(_c2026, identidad))!;
        Assert.Equal("Inversiones Sintéticas del Norte SL", cuenta.Nombre);
        var encontradas = BuscadorCuentas.Filtrar(await Cuentas.ListarAsync(_c2026), "piscinas", ["410"], soloSubcuentas: true);
        Assert.Contains(encontradas, c => c.IdIdentidadContable == identidad);

        // Sin nombre comercial, la descripción queda vacía.
        var sin = await ProveedorConCuentaAutomaticaAsync("Otra Sintética SL", null);
        Assert.Null(await Descripcion(sin.CuentasRoles!.Acreedor!.Value));
    }

    [Fact]
    public async Task AlCambiarElNombreComercialLaDescripcionLoSigueSalvoSiSeEscribioAMano()
    {
        await PrepararAsync();
        var t = await ProveedorConCuentaAutomaticaAsync("Inversiones Sintéticas SL", "Marca Uno");
        var identidad = t.CuentasRoles!.Acreedor!.Value;

        t.NombreComercial = "Marca Dos";
        t = await Guardar(t);
        Assert.Equal("Marca Dos", await Descripcion(identidad));

        t.NombreComercial = null;
        t = await Guardar(t);
        Assert.Null(await Descripcion(identidad));

        t.NombreComercial = "Marca Tres";
        t = await Guardar(t);
        Assert.Equal("Marca Tres", await Descripcion(identidad));

        // Una descripción escrita a mano no se pisa.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = 'Texto propio' WHERE IdIdentidadContable = ?", identidad));
        t.NombreComercial = "Marca Cuatro";
        await Guardar(t);
        Assert.Equal("Texto propio", await Descripcion(identidad));
    }

    [Fact]
    public async Task AsignarLaCuentaFueraDeLaFichaRellenaSoloLaDescripcionVacia()
    {
        await PrepararAsync();
        var t = new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Cliente Sintético SL", NombreComercial = "Tienda Sonda" };
        t.Roles.Cliente = new RolCliente();
        t = await Guardar(t);
        var roles = new ServicioRoles(Bd, Cuentas);
        var vacia = await Cuentas.AltaAsync(_c2026, new AltaCuenta("4300007", "Cliente Sintético SL"));
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, t.Roles.Cliente!.IdCliente!.Value, "T01", vacia.Valor.IdIdentidadContable)).EsCorrecto);
        Assert.Equal("Tienda Sonda", await Descripcion(vacia.Valor.IdIdentidadContable));

        var escrita = await Cuentas.AltaAsync(_c2026, new AltaCuenta("4300008", "Cliente Sintético SL", Descripcion: "Descripción propia"));
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, t.Roles.Cliente.IdCliente.Value, "T01", escrita.Valor.IdIdentidadContable)).EsCorrecto);
        Assert.Equal("Descripción propia", await Descripcion(escrita.Valor.IdIdentidadContable));

        // La de retención no lleva el nombre comercial.
        var retencion = await Cuentas.AltaAsync(_c2026, new AltaCuenta("4730001", "Retención IRPF Cliente Sintético SL"));
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Retencion, t.Roles.Cliente.IdCliente.Value, "T01", retencion.Valor.IdIdentidadContable)).EsCorrecto);
        Assert.Null(await Descripcion(retencion.Valor.IdIdentidadContable));
    }

    [Fact]
    public async Task LaMigracionRellenaLasDescripcionesVaciasYNoPisaLasEscritas()
    {
        await PrepararAsync();
        var t = await ProveedorConCuentaAutomaticaAsync("Inversiones Sintéticas SL", "Marca Uno");
        var otro = await ProveedorConCuentaAutomaticaAsync("Distribuciones Sintéticas SL", "Marca Dos");
        var vaciada = t.CuentasRoles!.Acreedor!.Value;
        var escrita = otro.CuentasRoles!.Acreedor!.Value;
        // Como estaban antes de esta versión: una sin descripción y otra con un texto propio.
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = NULL WHERE IdIdentidadContable = ?", vaciada);
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = 'Texto propio' WHERE IdIdentidadContable = ?", escrita);
            return 0;
        });

        var paso = ProConta.Datos.Esquema.Migraciones.MigracionesContabilidad.NombreComercialEnSubcuentas.Pasos.Single();
        Assert.False(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
        await Bd.EnTransaccionAsync(async s => { await paso.AplicarAsync(s, ProConta.Datos.Esquema.Migraciones.ContextoMigracion.Vacio); return 0; });
        Assert.Equal("Marca Uno", await Descripcion(vaciada));
        Assert.Equal("Texto propio", await Descripcion(escrita));
        Assert.True(await Bd.EjecutarAsync(s => paso.YaAplicadoAsync(s, s.LeerEsquema())));
    }

    [Fact]
    public async Task ElAvisoDeInicioListaLasVaciasConNombreComercialYSuBotonLasRellena()
    {
        // contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-17: ya no impide abrir la BD; Inicio la avisa y la rellena.
        await PrepararAsync();
        var vaciada = (await ProveedorConCuentaAutomaticaAsync("Inversiones Sintéticas SL", "Marca Uno")).CuentasRoles!.Acreedor!.Value;
        var escrita = (await ProveedorConCuentaAutomaticaAsync("Distribuciones Sintéticas SL", "Marca Dos")).CuentasRoles!.Acreedor!.Value;
        var sinComercial = (await ProveedorConCuentaAutomaticaAsync("Otra Sintética SL", null)).CuentasRoles!.Acreedor!.Value;
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = '' WHERE IdIdentidadContable = ?", vaciada);
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = 'Texto propio' WHERE IdIdentidadContable = ?", escrita);
            return 0;
        });

        var pendientes = await Bd.EjecutarAsync(s => SubcuentasSinDescripcion.ListarAsync(s, "T01"));
        var p = Assert.Single(pendientes);
        Assert.Equal(vaciada, p.IdIdentidadContable);
        Assert.Equal("Marca Uno", p.NombreComercial);
        Assert.StartsWith("410", p.Codigo);
        Assert.Empty(await Bd.EjecutarAsync(s => SubcuentasSinDescripcion.ListarAsync(s, "OTRA")));

        Assert.Equal(1, await SubcuentasSinDescripcion.CompletarAsync(Bd, "T01"));
        Assert.Equal("Marca Uno", await Descripcion(vaciada));
        Assert.Equal("Texto propio", await Descripcion(escrita));
        Assert.Null(await Descripcion(sinComercial));
        Assert.Empty(await Bd.EjecutarAsync(s => SubcuentasSinDescripcion.ListarAsync(s, "T01")));
    }
}
