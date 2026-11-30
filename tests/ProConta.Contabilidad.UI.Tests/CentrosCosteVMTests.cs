using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.UI.CentrosCoste;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>Árbol y diálogos de Datos maestros › Centros de coste sin BD (contabilidad/centros-coste/mantenimiento).</summary>
public class CentrosCosteVMTests
{
    private static CentroCosteFicha C(int id, int? padre, string codigo, string nombre, int? actividad = null, bool activo = true, UsoCentroCoste? uso = null) =>
        new(id, "T01", padre, codigo, nombre, true, activo, 0, "", actividad, uso ?? UsoCentroCoste.Ninguno);

    private static readonly ArbolVista Arbol = new(
    [
        C(1, null, "4", "Inversiones", actividad: 10), C(2, 1, "43", "Banco Norte", uso: new UsoCentroCoste(Activos: 1, ActivosEnUso: 1, Subcuentas: 2)),
        C(3, 2, "431", "Depósito"), C(5, null, "5", "Bancos"), C(6, null, "3", "Viejo", activo: false),
    ],
    [new ActividadCentro(10, "GEN", "General (prorrata)", true), new ActividadCentro(11, "VIV", "Viviendas", true)]);

    private static ContextoCentrosCoste Ctx() => new(null!, "T01", "Sociedad sintética", _ => { });

    [Fact]
    public void LaActividadSeHeredaDelCentroMasCercanoPorEncima()
    {
        var (act, de) = Arbol.Efectiva(Arbol.Centro(3)!);
        Assert.Equal("General (prorrata)", act!.Texto);
        Assert.Equal("4", de!.Codigo);
        Assert.Null(Arbol.Efectiva(Arbol.Centro(5)!).Actividad);
        Assert.Equal("Heredar: General (prorrata) (de 4)", Arbol.OpcionesActividad(2, null)[0].Texto);
    }

    [Fact]
    public void NuevoCentroProponeElSiguienteCodigoLibreYAvisaDelRepetido()
    {
        var vm = new NuevoCentroVM(Ctx(), Arbol, 5);
        Assert.Equal("51", vm.Codigo);
        vm.Nombre = "La Caixa";
        Assert.False(vm.HayProblema);
        Assert.Contains("51 · La Caixa", vm.Resumen);
        vm.Codigo = "43";
        Assert.Contains("Banco Norte", vm.Problema);
        Assert.False(vm.PuedeAceptar);
        vm.Padre = vm.Padres.Single(p => p.Id is null);
        Assert.Equal("1", vm.Codigo);
        // Un centro de baja no se puede elegir como padre.
        Assert.False(vm.Padres.Single(p => p.Id == 6).Habilitada);
    }

    [Fact]
    public void MoverEnsenaLaRutaYLaActividadDeAntesYDeDespues()
    {
        var vm = new MoverCentrosVM(Ctx(), Arbol, [2]);
        Assert.False(vm.Padres.Single(p => p.Id == 3).Habilitada); // su propio hijo
        vm.Padre = vm.Padres.Single(p => p.Id == 5);
        Assert.True(vm.PuedeAceptar);
        Assert.Equal(["51 5/51 General (prorrata) → ninguna (cuentas generales)", "511 5/51/511 General (prorrata) → ninguna (cuentas generales)"],
            vm.Filas.Select(f => $"{f.Codigo} {f.RutaDespues} {f.Actividad}"));
        Assert.Contains("En Activos y en el Mayor se verá 51 · Banco Norte", vm.Aviso);
        vm.Recodificar = false;
        Assert.Equal("5/43", vm.Filas[0].RutaDespues);
    }

    [Fact]
    public void LaBajaSeBloqueaConUnActivoEnUsoYPreguntaPorElCentroQueLoSustituye()
    {
        var baja = new BajaCentrosVM(Ctx(), Arbol, [1]);
        Assert.True(baja.HayBloqueo);
        Assert.False(baja.PuedeAceptar);
        Assert.Contains("43 · Banco Norte", baja.TextoBloqueo);
        Assert.Contains("43, 431", baja.TextoHijos);
        var sinActivos = new ArbolVista([C(2, null, "43", "Banco Norte", uso: new UsoCentroCoste(Subcuentas: 2, TextosClave: 1)), C(5, null, "5", "Bancos")], []);
        var b2 = new BajaCentrosVM(Ctx(), sinActivos, [2]);
        Assert.True(b2.HaySustitucion);
        Assert.Equal(["Dejarlo vacío", "5 · Bancos"], b2.Sustitutos.Select(s => s.Texto));
        Assert.Equal(3, b2.PorDefecto);
        Assert.Contains("2 subcuentas y 1 texto clave de compras", b2.TextoSustitucion);
    }
}
