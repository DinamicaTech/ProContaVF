using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>
/// La fuente compartida de la salud tiene que pasar todas las lecturas a la fuente real: si le falta una, la llamada cae en el cuerpo vacío
/// por defecto de <see cref="IFuenteSalud"/> y el aviso que la usa no sale nunca (pasó con «Comisiones sin compensar» y con los modelos de la sociedad).
/// </summary>
[Trait("Area", "Inicio")]
public sealed class FuenteSaludCompartidaTests
{
    [Fact]
    public void Pasa_todas_las_lecturas_de_la_fuente()
    {
        var mapa = typeof(FuenteSaludCompartida).GetInterfaceMap(typeof(IFuenteSalud));
        var sinPasar = mapa.InterfaceMethods.Zip(mapa.TargetMethods)
            .Where(m => m.Second.DeclaringType != typeof(FuenteSaludCompartida))
            .Select(m => m.First.Name).OrderBy(n => n).ToList();
        Assert.True(sinPasar.Count == 0, "FuenteSaludCompartida no pasa: " + string.Join(", ", sinPasar));
    }
}
