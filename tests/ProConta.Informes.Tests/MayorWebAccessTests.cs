using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Balances;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Informes.MayorWeb;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Informes.Tests;

/// <summary>
/// Mayor interactivo contra Access (informes/mayor-interactivo): lleva el ejercicio de trabajo y el anterior con sus asientos contabilizados;
/// el saldo de cada subcuenta en la página es el de sumas y saldos (sin el cierre, y con todo si se marca la casilla); cada asiento cuadra; la
/// conexión guarda el token y la clave cifrados y enseña el enlace con la clave tras «#».
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Informes")]
public sealed class MayorWebAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _e2025 = new("S01", 9301, 2025);
    private readonly ContextoSociedadEjercicio _e2026 = new("S01", 9302, 2026);
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private static readonly string[] Subcuentas = ["1000000", "1290000", "5720001", "4300001", "7000001", "4770021"];

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "S01", "Sociedad sintética del mayor web");
        await DatosSinteticos.EjercicioAsync(Bd, 9301, "S01", 2025);
        await DatosSinteticos.EjercicioAsync(Bd, 9302, "S01", 2026);
        var cuentas = new CatalogoCuentasAccess(Bd);
        foreach (var e in new[] { _e2025, _e2026 })
            foreach (var (codigo, nombre) in new[] { ("1000000", "Capital"), ("1290000", "Resultado"), ("5720001", "Banco sintético"), ("4300001", "Cliente sintético"),
                         ("7000001", "Ventas"), ("4770021", "IVA repercutido 21") })
                {
                    // En el segundo ejercicio el código ya está reservado: se trae la misma cuenta.
                    var alta = await cuentas.AltaOTraerSubcuentaAsync(e, codigo, nombre);
                    Assert.True(alta.EsCorrecto, alta.Error?.ToString());
                }
        var motor = new MotorAsientosAccess(Bd);
        async Task Asiento(ContextoSociedadEjercicio e, DateTime fecha, string texto, TipoAsiento tipo, params Apunte[] apuntes)
        {
            var a = new Asiento(e, fecha, texto) { Tipo = tipo };
            a.Apuntes.AddRange(apuntes);
            var r = await motor.GuardarManualAsync(a, _actor);
            Assert.True(r.EsCorrecto, r.Error?.ToString());
        }
        await Asiento(_e2025, new(2025, 1, 1), "Apertura", TipoAsiento.Apertura, Apunte.AlDebe("5720001", 1000m), Apunte.AlHaber("1000000", 1000m));
        await Asiento(_e2025, new(2025, 2, 15), "Factura 1", TipoAsiento.Ordinario, Apunte.AlDebe("4300001", 1210m), Apunte.AlHaber("7000001", 1000m), Apunte.AlHaber("4770021", 210m));
        await Asiento(_e2025, new(2025, 3, 31), "Cobro 1", TipoAsiento.Ordinario, Apunte.AlDebe("5720001", 1210m), Apunte.AlHaber("4300001", 1210m));
        await Asiento(_e2025, new(2025, 12, 31), "Regularización", TipoAsiento.Regularizacion, Apunte.AlDebe("7000001", 1000m), Apunte.AlHaber("1290000", 1000m));
        await Asiento(_e2025, new(2025, 12, 31), "Cierre", TipoAsiento.Cierre,
            Apunte.AlHaber("5720001", 2210m), Apunte.AlDebe("1000000", 1000m), Apunte.AlDebe("1290000", 1000m), Apunte.AlDebe("4770021", 210m));
        await Asiento(_e2026, new(2026, 1, 1), "Apertura", TipoAsiento.Apertura,
            Apunte.AlDebe("5720001", 2210m), Apunte.AlHaber("1000000", 1000m), Apunte.AlHaber("1290000", 1000m), Apunte.AlHaber("4770021", 210m));
        await Asiento(_e2026, new(2026, 5, 10), "Factura 2", TipoAsiento.Ordinario, Apunte.AlDebe("4300001", 605.55m), Apunte.AlHaber("7000001", 500.45m), Apunte.AlHaber("4770021", 105.10m));
    }

    private static Dictionary<string, decimal> SaldosPagina(EjercicioWeb e, bool conCierre) =>
        e.Asientos.Where(a => conCierre || a.Tipo is not (LectorContabilidadWeb.TipoRegularizacion or LectorContabilidadWeb.TipoCierre))
            .SelectMany(a => a.Apuntes).GroupBy(p => p.Cuenta).ToDictionary(g => g.Key, g => g.Sum(p => p.Debe - p.Haber));

    [Fact]
    public async Task Lleva_los_dos_ejercicios_y_cada_saldo_es_el_de_sumas_y_saldos()
    {
        await PrepararAsync();
        var datos = await new LectorContabilidadWeb(Bd).LeerAsync("S01", 2026, "Sociedad sintética", new DateTime(2026, 12, 19, 20, 0, 0));
        Assert.Equal([2025, 2026], datos.Ejercicios.Select(e => e.Anio));
        Assert.Equal(5, datos.Ejercicios[0].Asientos.Count);
        Assert.Equal(2, datos.Ejercicios[1].Asientos.Count);
        Assert.All(datos.Ejercicios.SelectMany(e => e.Asientos), a => Assert.Equal(a.Apuntes.Sum(p => p.Debe), a.Apuntes.Sum(p => p.Haber)));
        Assert.Equal("Banco sintético", datos.Nombres["5720001"]);

        var generador = new GeneradorSumasYSaldos(Bd);
        foreach (var (e, ctx) in new[] { (datos.Ejercicios[0], _e2025), (datos.Ejercicios[1], _e2026) })
        {
            // Sumas y saldos del programa deja fuera solo el cierre; la casilla de la página quita también la regularización.
            var sinCierre = await generador.GenerarAsync(ctx, "S", new(new(ctx.Ejercicio, 1, 1), new(ctx.Ejercicio, 12, 31), [NivelSumasYSaldos.Subcuenta]));
            var conTodo = await generador.GenerarAsync(ctx, "S", new(new(ctx.Ejercicio, 1, 1), new(ctx.Ejercicio, 12, 31), [NivelSumasYSaldos.Subcuenta], IncluirCierre: true));
            var paginaTodo = SaldosPagina(e, conCierre: true);
            var paginaSinCierre = e.Asientos.Where(a => a.Tipo != LectorContabilidadWeb.TipoCierre).SelectMany(a => a.Apuntes)
                .GroupBy(p => p.Cuenta).ToDictionary(g => g.Key, g => g.Sum(p => p.Debe - p.Haber));
            foreach (var cuenta in Subcuentas)
            {
                decimal Saldo(ResultadoSumasYSaldos r) => r.Filas.SingleOrDefault(f => f.Cuenta == cuenta) is { } f ? f.SaldoDeudor - f.SaldoAcreedor : 0m;
                Assert.Equal(Saldo(conTodo), paginaTodo.GetValueOrDefault(cuenta));
                Assert.Equal(Saldo(sinCierre), paginaSinCierre.GetValueOrDefault(cuenta));
            }
        }
        // Por defecto (sin la casilla), en 2025 las ventas siguen con su saldo y la 129 a cero.
        var defecto = SaldosPagina(datos.Ejercicios[0], conCierre: false);
        Assert.Equal(-1000m, defecto["7000001"]);
        Assert.False(defecto.ContainsKey("1290000"));
    }

    [Fact]
    public async Task Con_un_ejercicio_sin_anterior_lleva_solo_ese()
    {
        await PrepararAsync();
        var datos = await new LectorContabilidadWeb(Bd).LeerAsync("S01", 2025, "S", DateTime.Now);
        Assert.Equal([2025], datos.Ejercicios.Select(e => e.Anio));
    }

    [Fact]
    public async Task La_conexion_guarda_token_y_clave_cifrados_y_enseña_el_enlace_con_la_clave()
    {
        await PrepararAsync();
        var servicio = new ServicioMayorWeb(Bd, new PublicadorGitHubPages(new System.Net.Http.HttpClient()));
        var proveedor = new ProveedorConexionGitHubPages(Bd, servicio);
        var ctx = new ContextoMantenimiento(_e2026, "S", _actor);
        var registro = (await proveedor.ListarAsync(ctx)).Single();
        registro["Repositorio"] = "Dueno/mayor";
        registro["Token"] = "github_pat_sintetico";
        Assert.Empty(proveedor.Validar(registro));
        var guardado = await proveedor.GuardarAsync(registro, ctx);
        Assert.True(guardado.EsCorrecto, guardado.Error?.ToString());

        var fila = await Bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT TokenProtegido, ClaveProtegida FROM ConexionesGitHubPages WHERE IdSociedad = ?",
            f => (Token: f.Texto("TokenProtegido"), Clave: f.Texto("ClaveProtegida")), "S01"));
        Assert.DoesNotContain("sintetico", fila.Token);
        var conexion = (await servicio.ConexionAsync("S01"))!;
        Assert.Equal("github_pat_sintetico", conexion.Token);
        Assert.Equal(24, conexion.Clave!.Length);
        Assert.DoesNotContain(conexion.Clave, fila.Clave);
        Assert.Equal($"https://dueno.github.io/mayor/#{conexion.Clave}", conexion.Enlace);
        Assert.Equal(conexion.Enlace, guardado.Valor["Enlace"]);
        Assert.Equal("Sí", guardado.Valor["EstadoToken"]);

        // Guardar otra vez sin token conserva el token y la clave; «Cambiar la clave» pone otra.
        var otra = guardado.Valor;
        otra["Token"] = null;
        Assert.True((await proveedor.GuardarAsync(otra, ctx)).EsCorrecto);
        var despues = (await servicio.ConexionAsync("S01"))!;
        Assert.Equal("github_pat_sintetico", despues.Token);
        Assert.Equal(conexion.Clave, despues.Clave);
        var accion = await proveedor.EjecutarAsync("cambiarclave", otra, ctx);
        Assert.True(accion.EsCorrecto);
        var nueva = (await servicio.ConexionAsync("S01"))!;
        Assert.NotEqual(conexion.Clave, nueva.Clave);
        Assert.Equal(nueva.Enlace, accion.Valor.Detalle!.Single());
        // Una dirección propia (Cloudflare Pages) se guarda con su barra final y el enlace pasa a usarla.
        var propia = (await proveedor.ListarAsync(ctx)).Single();
        propia["Direccion"] = "https://mayor.ejemplo.es";
        Assert.Empty(proveedor.Validar(propia));
        Assert.True((await proveedor.GuardarAsync(propia, ctx)).EsCorrecto);
        Assert.Equal($"https://mayor.ejemplo.es/#{nueva.Clave}", (await servicio.ConexionAsync("S01"))!.Enlace);
        propia["Direccion"] = "mayor.ejemplo.es";
        Assert.Contains(proveedor.Validar(propia), e => e.Campo == "Direccion");
    }

    [Fact]
    public async Task Sin_conexion_publicar_dice_donde_configurarla()
    {
        await PrepararAsync();
        var r = await new ServicioMayorWeb(Bd, new PublicadorGitHubPages(new System.Net.Http.HttpClient())).PublicarAsync(_e2026, "S", _actor);
        Assert.False(r.EsCorrecto);
        Assert.Equal("GitHubPages.SinConexion", r.Error!.Codigo);
        Assert.Contains("GitHub Pages · Conexión", r.Error.AccionCorrectora);
    }

    [Fact]
    public void Repositorio_mal_escrito_se_señala_en_su_campo()
    {
        var proveedor = new ProveedorConexionGitHubPages(Bd, new ServicioMayorWeb(Bd, new PublicadorGitHubPages(new System.Net.Http.HttpClient())));
        var r = new RegistroMantenimiento(null, new Dictionary<string, object?> { ["Repositorio"] = "https://github.com/x/y", ["Token"] = "t", ["EstadoToken"] = "No" });
        Assert.Contains(proveedor.Validar(r), e => e.Campo == "Repositorio");
    }
}
