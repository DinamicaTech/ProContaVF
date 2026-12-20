using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Mayor;
using ProConta.UI.Base.Preferencias;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>
/// «Rellenar con…» de las recientes del Mayor y su saldo (contabilidad/mayor 2026-12-11): con la lista vacía, el selector de cuentas con sus
/// filtros la llena con las subcuentas que los cumplen (por código, sin las de grupo, hasta 500); cada reciente enseña su saldo de los ejercicios
/// elegidos; y una lista rellenada de más de 30 no se recorta al abrir otras cuentas. Datos inventados.
/// </summary>
[Trait("Area", "Contabilidad")]
public class MayorRecientesVMTests
{
    private static FuenteMayorMemoria Fuente(int proveedores = 3)
    {
        var f = new FuenteMayorMemoria("S01").Ejercicio(1, 2026);
        f.Cuenta(1, "6000001", "Compras").Cuenta(1, "5720001", "Banco de prueba");
        var d = new DateTime(2026, 1, 10);
        var n = 0;
        for (var i = 1; i <= proveedores; i++)
        {
            var codigo = $"400{i:0000}";
            f.Cuenta(1, codigo, $"Proveedor de prueba {i}");
            f.Asiento(new(++n, 1, d, $"Factura {i}", [new("6000001", 100m, 0m), new(codigo, 0m, 100m)]));
            // El proveedor 2 está pagado: saldo cero.
            if (i == 2) f.Asiento(new(++n, 1, d.AddDays(10), $"Pago {i}", [new(codigo, 100m, 0m), new("5720001", 0m, 100m)]));
        }
        return f;
    }

    private static MayorVM Mayor(FuenteMayorMemoria fuente, Rellenador dialogos, IPreferenciasOperador? prefs = null) =>
        new(new ContextoMayor(fuente, "S01", 2026, "Sociedad de prueba"), dialogos, _ => { }, preferencias: prefs ?? new PreferenciasEnMemoria());

    [Fact]
    public async Task ConLaListaVaciaRellenaConLasSubcuentasQueCumplenLosCriterios()
    {
        var dialogos = new Rellenador("400", conSaldo: true);
        var vm = Mayor(Fuente(), dialogos);
        await vm.IniciarAsync();
        Assert.True(vm.MostrarRellenar);
        Assert.True(vm.RellenarRecientesCommand.CanExecute(null));

        await vm.RellenarRecientesAsync();

        // Los proveedores con saldo, por código; el 4000002 (pagado) no entra.
        Assert.Equal(["4000001", "4000003"], vm.Recientes.Select(r => r.Codigo));
        Assert.Equal("Proveedor de prueba 1", vm.Recientes[0].Nombre);
        Assert.Equal(-100m, vm.Recientes[0].Saldo);
        Assert.False(vm.MostrarRellenar);
        Assert.False(vm.RellenarRecientesCommand.CanExecute(null));
    }

    [Fact]
    public async Task LasCuentasDeGrupoNoEntranYSiSeCancelaNoCambiaNada()
    {
        var f = Fuente();
        var vm = Mayor(f, new Rellenador("", conSaldo: false));
        await vm.IniciarAsync();
        await vm.RellenarRecientesAsync();
        Assert.All(vm.Recientes, r => Assert.Equal(7, r.Codigo.Length));

        var cancelado = Mayor(f, new Rellenador(null, conSaldo: false));
        await cancelado.IniciarAsync();
        await cancelado.RellenarRecientesAsync();
        Assert.Empty(cancelado.Recientes);
    }

    [Fact]
    public async Task ElSaldoDeCadaRecienteSeVeYSeGuardaSoloElCodigoYElNombre()
    {
        var prefs = new PreferenciasEnMemoria();
        var vm = Mayor(Fuente(), new Rellenador("400", conSaldo: false), prefs);
        await vm.IniciarAsync();
        await vm.VerCuentasAsync(["4000002"]);
        await vm.VerCuentasAsync(["4000001"]);
        Assert.Equal([-100m, 0m], vm.Recientes.Select(r => r.Saldo));
        Assert.Contains("100,00", vm.Recientes[0].TextoSaldo);

        // Otra pantalla con las mismas preferencias: lee las recientes y calcula su saldo al cargar.
        var otra = Mayor(Fuente(), new Rellenador(null, false), prefs);
        Assert.Equal(["4000001", "4000002"], otra.Recientes.Select(r => r.Codigo));
        Assert.Null(otra.Recientes[0].Saldo);
        await otra.IniciarAsync();
        Assert.Equal(-100m, otra.Recientes[0].Saldo);
    }

    [Fact]
    public async Task UnaListaRellenadaDeMasDe30NoSeRecortaHastaQueVuelveA30()
    {
        var vm = Mayor(Fuente(proveedores: 40), new Rellenador("400", conSaldo: false));
        await vm.IniciarAsync();
        await vm.RellenarRecientesAsync();
        Assert.Equal(40, vm.Recientes.Count);

        // Abrir otra cuenta la pone arriba sin quitar ninguna de las rellenadas.
        await vm.VerCuentasAsync(["6000001"]);
        Assert.Equal(41, vm.Recientes.Count);
        Assert.Equal("6000001", vm.Recientes[0].Codigo);
        Assert.Equal("4000040", vm.Recientes[^1].Codigo);

        // Con 30 o menos vuelve el recorte normal.
        while (vm.Recientes.Count > MayorVM.MaximoRecientes) vm.QuitarReciente(vm.Recientes[^1]);
        await vm.VerCuentasAsync(["5720001"]);
        Assert.Equal(MayorVM.MaximoRecientes, vm.Recientes.Count);
        Assert.Equal("5720001", vm.Recientes[0].Codigo);
    }

    [Fact]
    public async Task UnAvisoDeInicioSustituyeLasRecientesYEnsenaLaPrimera()
    {
        // «Mayor de todas las subcuentas» de un aviso de Inicio (pantalla-de-inicio 2026-12-16): vacía las recientes y pone las del aviso, por código.
        var prefs = new PreferenciasEnMemoria();
        var mensajes = new List<string>();
        var vm = new MayorVM(new ContextoMayor(Fuente(), "S01", 2026, "Sociedad de prueba"), new Rellenador(null, false), mensajes.Add, preferencias: prefs);
        await vm.VerCuentasAsync(["6000001"]);
        await vm.VerCuentasAsync(["5720001"]);

        await vm.SustituirRecientesAsync(["4000003", "4000001", "4000003", " "], "«2 proveedores con saldo»");

        Assert.Equal(["4000001", "4000003"], vm.Recientes.Select(r => r.Codigo));
        Assert.Equal("Proveedor de prueba 1", vm.Recientes[0].Nombre);
        Assert.Equal(-100m, vm.Recientes[0].Saldo);
        Assert.Contains("4000001", vm.TextoCuenta);
        Assert.Contains("Recientes sustituidas por 2 subcuentas de «2 proveedores con saldo»", mensajes[^1]);
        // Se guardan: otra pantalla del Mayor con las mismas preferencias ve la lista nueva.
        var otra = Mayor(Fuente(), new Rellenador(null, false), prefs);
        Assert.Equal(["4000001", "4000003"], otra.Recientes.Select(r => r.Codigo));
    }

    [Fact]
    public async Task SinSubcuentasNoTocaLasRecientes()
    {
        var vm = Mayor(Fuente(), new Rellenador(null, false));
        await vm.VerCuentasAsync(["6000001"]);
        await vm.SustituirRecientesAsync([], "nada");
        Assert.Equal(["6000001"], vm.Recientes.Select(r => r.Codigo));
    }

    [Fact]
    public async Task ElSelectorLeeDeNuevoLosSaldosGrabadosDespuesDeAbrirElMayor()
    {
        // contabilidad/mayor 2026-12-20: un apunte grabado en otra pestaña tras abrir el Mayor (p. ej. una línea N43) se ve al abrir el selector.
        var f = Fuente();
        var vm = Mayor(f, new Rellenador("4000004", conSaldo: true));
        await vm.IniciarAsync();
        f.Cuenta(1, "4000004", "Proveedor nuevo");
        f.Asiento(new(99, 1, new DateTime(2026, 11, 11), "Pago con tarjeta", [new("4000004", 239.94m, 0m), new("5720001", 0m, 239.94m)]));

        await vm.RellenarRecientesAsync();

        var reciente = Assert.Single(vm.Recientes);
        Assert.Equal("4000004", reciente.Codigo);
        Assert.Equal(239.94m, reciente.Saldo);
        var cuenta = vm.NuevoSelector().Resultados.Single(c => c.Cuenta.Codigo == "4000004").Cuenta;
        Assert.Equal((239.94m, 1), (cuenta.Saldo, cuenta.Apuntes));
    }

    [Fact]
    public void ElSelectorRellenaComoMuchoCon500()
    {
        var catalogo = Enumerable.Range(1, 520).Select(i => new CuentaMayor($"4{i:000000}", $"Proveedor {i}", 0m, 10m, 1, true))
            .Append(new CuentaMayor("400", "Proveedores", 0m, 5200m, 520, false)).ToList();
        var selector = new SelectorCuentasVM(catalogo, new FiltroCuentasMayor(), "Ejercicio 2026");
        Assert.Equal(520, selector.TotalSubcuentasRelleno);
        Assert.Equal(SelectorCuentasVM.MaximoRelleno, selector.SubcuentasRelleno.Count);
        Assert.Equal("4000001", selector.SubcuentasRelleno[0]);
        Assert.Contains("500 primeras", selector.TextoRellenar);
        selector.Texto = "zzz";
        Assert.False(selector.PuedeRellenar);
    }

    /// <summary>Diálogos de prueba: «Rellenar con…» escribe el texto y marca «Con saldo» en el selector; con texto null, cancela.</summary>
    internal sealed class Rellenador(string? texto, bool conSaldo) : IDialogosMayor
    {
        public IReadOnlyList<string>? ElegirCuentasParaRellenar(SelectorCuentasVM selector, string titulo)
        {
            if (texto is null) return null;
            selector.Texto = texto;
            selector.ConSaldo = conSaldo;
            return selector.SubcuentasRelleno;
        }

        public string? ElegirCuenta(SelectorCuentasVM selector, string titulo) => null;
        public void VerAsiento(AsientoMayor asiento, Action<string> abrirMayor) { }
        public void VerHistorial(FilaMayor fila, IReadOnlyList<CambioApunteMayor> cambios) { }
        public void Error(string titulo, string mensaje) => throw new InvalidOperationException(mensaje);
        public (string Valor, string Motivo)? PedirTexto(string titulo, string explicacion, string etiqueta, string? inicial, int longitud, bool pideMotivo, bool valorObligatorio) => null;
        public string? PedirMotivo(string titulo, string explicacion) => null;
        public LadoCambioSubcuenta? ElegirLadoSubcuenta(string titulo, IReadOnlyList<OpcionLadoSubcuenta> lados) => null;
        public (bool Cuadrada, string Notas)? EditarCuadre(string cuenta, bool cuadrada, string? notas, string informacion) => null;
    }
}
