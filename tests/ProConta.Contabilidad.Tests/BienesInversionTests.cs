using ProConta.Contabilidad.Iva;
using ProConta.Contabilidad.Modelos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Regularización de los bienes de inversión por la prorrata (contabilidad/procesos/regularizacion-bienes-inversion), sin BD: el cálculo de
/// cada bien, el asiento del 31/12 (cuadrado) y la casilla 43 del 303 del 4T y la 63 del 390. Datos inventados.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class BienesInversionTests
{
    private static BienInversion Bien(decimal cuota, decimal inicial, int ano = 2023, bool inmueble = false, int? centro = 7, bool esBien = true, int id = 1) =>
        new(id, new DateTime(ano, 3, 1), "Proveedor inventado", "F-1", "2180001", centro, "Bien de prueba", null, inmueble, ano, cuota / 0.21m, cuota, inicial, esBien,
            esBien ? null : "Es un servicio");

    [Fact]
    public void ConUn15YUnaDefinitivaDel30RegularizaLaQuintaParteDeLaDiferencia()
    {
        // Criterio de aceptación del nodo: 2.100 € de IVA deducidos al 15 % (315 €); con un 30 %: (630 − 315) / 5 = 63,00 a favor.
        var r = CalculoBienesInversion.Calcular(Bien(2100m, 15m), 2025, 30m);
        Assert.Equal(EstadoBienInversion.Regulariza, r.Estado);
        Assert.Equal(315m, r.Bien.Deducido);
        Assert.Equal(15m, r.Puntos);
        Assert.Equal(63.00m, r.Importe);
        Assert.Equal(3, r.AnoDelPeriodo);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(5)]
    [InlineData(15)]
    public void ConDiezPuntosOMenosNoHayRegularizacion(int definitiva)
    {
        var r = CalculoBienesInversion.Calcular(Bien(2100m, 15m), 2026, definitiva);
        Assert.Equal(EstadoBienInversion.SinRegularizar, r.Estado);
        Assert.Equal(0m, r.Importe);
    }

    [Fact]
    public void EnContraSiLaDefinitivaBaja()
    {
        // 46 % el año de compra y 20 % ahora: (1.512 × 20 % − 695,52) / 5 = −78,62.
        var r = CalculoBienesInversion.Calcular(Bien(1512m, 46m, 2021), 2025, 20m);
        Assert.Equal(-78.62m, r.Importe);
    }

    [Fact]
    public void UnInmuebleSeRepartеEnDiezAnos()
    {
        var b = Bien(1512m, 46m, 2021, inmueble: true);
        Assert.Equal(2030, b.UltimoAno);
        Assert.Equal(-39.31m, CalculoBienesInversion.Calcular(b, 2026, 20m).Importe);
        Assert.Equal(EstadoBienInversion.Regulariza, CalculoBienesInversion.Calcular(b, 2030, 20m).Estado);
        Assert.Equal(EstadoBienInversion.FueraDePeriodo, CalculoBienesInversion.Calcular(b, 2031, 20m).Estado);
    }

    [Fact]
    public void FueraDelPeriodoElAnoDeCompraYSinDefinitivaNoRegularizan()
    {
        var b = Bien(2100m, 15m, 2021);
        Assert.Equal(EstadoBienInversion.AnoDeCompra, CalculoBienesInversion.Calcular(b, 2021, 40m).Estado);
        Assert.Equal(EstadoBienInversion.Regulariza, CalculoBienesInversion.Calcular(b, 2025, 40m).Estado);
        Assert.Equal(EstadoBienInversion.FueraDePeriodo, CalculoBienesInversion.Calcular(b, 2026, 40m).Estado);
        Assert.Equal(EstadoBienInversion.SinDefinitiva, CalculoBienesInversion.Calcular(b, 2024, null).Estado);
        Assert.Equal(EstadoBienInversion.NoEsBien, CalculoBienesInversion.Calcular(Bien(2100m, 15m, esBien: false), 2025, 40m).Estado);
        var vendido = b with { FechaTransmision = new DateTime(2023, 6, 1) };
        Assert.Equal(EstadoBienInversion.FueraDePeriodo, CalculoBienesInversion.Calcular(vendido, 2024, 40m).Estado);
    }

    [Fact]
    public void ElAsientoCuadraYRepartePorCentro()
    {
        // Ejemplo de la maqueta: tres bienes comprados al 14 % y una definitiva del 30 %.
        var regs = new[]
        {
            CalculoBienesInversion.Calcular(Bien(1282.89m, 14m, centro: 14, id: 1), 2026, 30m),
            CalculoBienesInversion.Calcular(Bien(4200m, 14m, centro: 8, id: 2), 2026, 30m),
            CalculoBienesInversion.Calcular(Bien(1215.87m, 14m, 2024, centro: 43, id: 3), 2026, 30m),
        };
        Assert.Equal([41.05m, 134.40m, 38.91m], regs.Select(r => r.Importe));
        var lineas = CalculoBienesInversion.Lineas(2026, regs, CuentasRegularizacionProrrata.Defecto);
        Assert.Equal(lineas.Sum(l => l.Debe), lineas.Sum(l => l.Haber));
        Assert.Equal(214.36m, lineas.Single(l => l.Cuenta == "4729001").Debe);
        Assert.Equal(3, lineas.Count(l => l.Cuenta == "6391000" && l.IdCentroCoste is not null));
    }

    [Fact]
    public void ConSignosMezcladosEl4729LlevaLaDiferencia()
    {
        var regs = new[]
        {
            CalculoBienesInversion.Calcular(Bien(2100m, 15m, id: 1), 2025, 30m),             // +63,00
            CalculoBienesInversion.Calcular(Bien(1512m, 46m, 2021, id: 2), 2025, 20m),       // −78,62
        };
        var lineas = CalculoBienesInversion.Lineas(2025, regs, CuentasRegularizacionProrrata.Defecto);
        Assert.Equal(lineas.Sum(l => l.Debe), lineas.Sum(l => l.Haber));
        Assert.Equal(15.62m, lineas.Single(l => l.Cuenta == "4729001").Haber);
        Assert.Equal(78.62m, lineas.Single(l => l.Cuenta == "6341000").Debe);
        Assert.Equal(63.00m, lineas.Single(l => l.Cuenta == "6391000").Haber);
        Assert.Empty(CalculoBienesInversion.Lineas(2025, [CalculoBienesInversion.Calcular(Bien(2100m, 15m), 2025, 20m)], CuentasRegularizacionProrrata.Defecto));
    }

    [Fact]
    public void LaRegularizacionVaEnLaCasilla43Del4T()
    {
        var iva = CalculoIvaEjercicio.Calcular([], 0.15m, 0.20m, 214.36m);
        var r = iva.Modelo303;
        Assert.Equal(214.36m, r.Linea(Calculo303.ClaveRegularizacionBienesInversion).En(4).Cuota);
        Assert.Equal(0m, r.Linea(Calculo303.ClaveRegularizacionBienesInversion).En(3).Cuota);
        var d = Modelo303.Calcular(r, 2026, 4, new Declarante303("B00000000", "SOCIEDAD INVENTADA SL", null), 0m);
        Assert.Equal(214.36m, d.Casilla(43));
        Assert.Equal(d.Casilla(45), new[] { 29, 31, 33, 35, 37, 39, 41, 42, 43, 44 }.Sum(d.Casilla));
        Assert.Equal(r.TotalDeducible(4), d.Casilla(45));
    }
}
