using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.Tests;

/// <summary>Fecha con que se emite una factura según el ejercicio de trabajo (facturacion/factura-venta 2026-12-03 13:51).</summary>
[Trait("Area", "Facturacion")]
public sealed class FechaEmisionFacturaTests
{
    private static readonly DateTime Hoy = new(2026, 12, 20, 11, 30, 0);

    [Fact]
    public void ConElEjercicioDelAnioDeHoyEsHoyOLaDelBorradorSiNoEsFutura()
    {
        Assert.Equal(new DateTime(2026, 12, 20), FechaEmisionFactura.Calcular(Hoy, 2026, null, new DateTime(2026, 12, 1), false));
        Assert.Equal(new DateTime(2026, 12, 15), FechaEmisionFactura.Calcular(Hoy, 2026, new DateTime(2026, 12, 15), null, false));
        Assert.Equal(new DateTime(2026, 12, 20), FechaEmisionFactura.Calcular(Hoy, 2026, new DateTime(2027, 1, 5), null, false));
    }

    [Fact]
    public void ConElEjercicioSiguienteEsElPrimeroDeEneroOLaUltimaDeLaSerie()
    {
        Assert.Equal(new DateTime(2027, 1, 1), FechaEmisionFactura.Calcular(Hoy, 2027, new DateTime(2026, 12, 20), null, false));
        Assert.Equal(new DateTime(2027, 1, 1), FechaEmisionFactura.Calcular(Hoy, 2027, new DateTime(2027, 1, 31), null, false));
        Assert.Equal(new DateTime(2027, 1, 5), FechaEmisionFactura.Calcular(Hoy, 2027, null, new DateTime(2027, 1, 5), false));
    }

    [Fact]
    public void ConElEjercicioAnteriorEsElTreintaYUnoDeDiciembreOLaDelBorradorSiEsDeEse()
    {
        var enero = new DateTime(2027, 1, 10);
        Assert.Equal(new DateTime(2026, 12, 31), FechaEmisionFactura.Calcular(enero, 2026, null, new DateTime(2026, 12, 3), false));
        Assert.Equal(new DateTime(2026, 12, 31), FechaEmisionFactura.Calcular(enero, 2026, new DateTime(2027, 1, 10), null, false));
        Assert.Equal(new DateTime(2026, 12, 28), FechaEmisionFactura.Calcular(enero, 2026, new DateTime(2026, 12, 28), null, false));
    }

    [Fact]
    public void ConVeriFactuEsSiempreHoyYSoloEnElEjercicioDelAnioDeHoy()
    {
        Assert.Equal(new DateTime(2026, 12, 20), FechaEmisionFactura.Calcular(Hoy, 2026, new DateTime(2026, 12, 15), null, true));
        Assert.Null(FechaEmisionFactura.ProblemaVeriFactu(Hoy, 2026));
        Assert.Contains("Cambia al ejercicio 2026", FechaEmisionFactura.ProblemaVeriFactu(Hoy, 2027));
    }
}
