using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.Tests;

/// <summary>Columna Cobro y resumen de la pestaña Ventas de la ficha del tercero (terceros/pantallas 2026-12-01), sin BD.</summary>
[Trait("Area", "Facturacion")]
public sealed class VentasTerceroTests
{
    private static FilaFactura F(int id, string? fecha, decimal bas, decimal total, EstadoFactura estado = EstadoFactura.Validada, string tipo = "F1") =>
        new(id, estado == EstadoFactura.Borrador ? null : $"F{id}", fecha is null ? null : DateTime.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture),
            7, "Cliente", null, "", null, bas, 0m, total, estado, tipo, 1, "F", false, false, null, null, null, null, null, 1);

    [Theory]
    [InlineData(EstadoFactura.Validada, 121, false, false, SituacionCobro.Pendiente)]
    [InlineData(EstadoFactura.Validada, 121, true, false, SituacionCobro.Cobrada)]
    [InlineData(EstadoFactura.Validada, 121, true, true, SituacionCobro.Devuelta)]
    [InlineData(EstadoFactura.PendienteValidar, 121, false, false, SituacionCobro.Pendiente)]
    [InlineData(EstadoFactura.Borrador, 121, false, false, SituacionCobro.NoAplica)]
    [InlineData(EstadoFactura.Rectificada, 121, false, false, SituacionCobro.NoAplica)]
    [InlineData(EstadoFactura.Validada, -121, false, false, SituacionCobro.NoAplica)]
    public void LaSituacionDeCobroSaleDeLaConciliacion(EstadoFactura estado, int total, bool cobrada, bool devuelto, SituacionCobro esperada) =>
        Assert.Equal(esperada, CobroFactura.Situacion(estado, total, cobrada, devuelto));

    [Fact]
    public void ElEjercicioEnCursoSeComparaConElMismoPeriodoDelAnterior()
    {
        var facturas = new[]
        {
            F(1, "2026-01-10", 100m, 121m),
            F(2, "2026-11-30", 50m, 60.5m),
            F(3, "2025-03-01", 80m, 96.8m),
            F(4, "2025-12-15", 999m, 1208.79m), // después del 01/12: fuera de la comparación, pero sí en el gráfico
            F(5, null, 300m, 363m, EstadoFactura.Borrador),
            F(6, "2026-02-01", -20m, -24.2m, tipo: "R1"),
        };
        var r = ResumenVentasTercero.Calcular(facturas, new Dictionary<int, SituacionCobro>(), 2026, new DateTime(2026, 12, 1));
        Assert.Equal(130m, r.Facturado);
        Assert.Equal(80m, r.FacturadoAnterior);
        Assert.Equal(new DateTime(2026, 12, 1), r.Corte);
        Assert.Equal(62.5m, r.Variacion);
        Assert.Equal(1, r.Borradores);
        Assert.Equal(100m, r.PorMes[0]);
        Assert.Equal(-20m, r.PorMes[1]);
        Assert.Equal(999m, r.PorMesAnterior[11]);
    }

    [Fact]
    public void UnEjercicioCerradoSeComparaConElAnioEntero()
    {
        var facturas = new[] { F(1, "2025-06-01", 100m, 121m), F(2, "2024-12-31", 200m, 242m) };
        var r = ResumenVentasTercero.Calcular(facturas, new Dictionary<int, SituacionCobro>(), 2025, new DateTime(2026, 12, 1));
        Assert.Null(r.Corte);
        Assert.Equal(-50m, r.Variacion);
    }

    [Fact]
    public void SinFacturasElAnoAnteriorNoHayVariacion() =>
        Assert.Null(ResumenVentasTercero.Calcular([F(1, "2026-06-01", 100m, 121m)], new Dictionary<int, SituacionCobro>(), 2026, new DateTime(2026, 12, 1)).Variacion);

    [Fact]
    public void PendienteDeCobroSumaPendientesYDevueltasDeCualquierEjercicio()
    {
        var facturas = new[] { F(1, "2026-01-10", 100m, 121m), F(2, "2024-05-01", 50m, 60.5m), F(3, "2026-02-10", 10m, 12.1m) };
        var cobros = new Dictionary<int, SituacionCobro> { [1] = SituacionCobro.Pendiente, [2] = SituacionCobro.Devuelta, [3] = SituacionCobro.Cobrada };
        var r = ResumenVentasTercero.Calcular(facturas, cobros, 2026, new DateTime(2026, 12, 1));
        Assert.Equal(181.5m, r.PendienteCobro);
        Assert.Equal((1, 1), (r.Pendientes, r.Devueltas));
    }
}
