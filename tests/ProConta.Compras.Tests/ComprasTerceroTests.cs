using ProConta.Compras.Facturas;

namespace ProConta.Compras.Tests;

/// <summary>Resumen de la pestaña Compras de la ficha del tercero (terceros/pantallas 2026-12-01), sin BD.</summary>
[Trait("Area", "Compras")]
public sealed class ComprasTerceroTests
{
    private static FilaFacturaCompra F(string? fecha, decimal? bas, decimal? iva, int? centro = null, bool contabilizada = true) => new()
    {
        Fecha = fecha is null ? null : DateTime.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture),
        BaseImponible = bas,
        CuotaIva = iva,
        IdCentroCoste = centro,
        Contabilizada = contabilizada,
    };

    [Fact]
    public void ElEjercicioEnCursoSeComparaHastaElMismoDiaYLaMediaEsSobreLosMesesTranscurridos()
    {
        var facturas = new[]
        {
            F("2026-01-15", 100m, 21m, centro: 1),
            F("2026-06-15", 120m, 25.2m, centro: 2, contabilizada: false),
            F("2025-03-01", 200m, 42m),
            F("2025-12-20", 500m, 105m),
            F(null, null, null, contabilizada: false),
        };
        var r = ResumenComprasTercero.Calcular(facturas, 2026, new DateTime(2026, 12, 1));
        Assert.Equal(220m, r.Gasto);
        Assert.Equal(200m, r.GastoAnterior);
        Assert.Equal(46.2m, r.Iva);
        Assert.Equal(10m, r.Variacion);
        Assert.Equal(18.33m, r.MediaMensual);
        Assert.Equal(2, r.Centros);
        Assert.Equal(2, r.SinContabilizar);
        Assert.Equal(500m, r.PorMesAnterior[11]);
        Assert.Equal(120m, r.PorMes[5]);
    }

    [Fact]
    public void UnEjercicioCerradoUsaElAnioEnteroYDoceMeses()
    {
        var r = ResumenComprasTercero.Calcular([F("2025-12-31", 1200m, 252m)], 2025, new DateTime(2026, 12, 1));
        Assert.Null(r.Corte);
        Assert.Equal(100m, r.MediaMensual);
        Assert.Null(r.Variacion);
    }
}
