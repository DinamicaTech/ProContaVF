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
        Assert.Equal(EstadoBienInversion.Transmitido, CalculoBienesInversion.Calcular(vendido, 2024, 40m).Estado);
        // El año de la venta tampoco tiene regularización anual: la lleva la regularización única de la venta.
        Assert.Equal(EstadoBienInversion.Transmitido, CalculoBienesInversion.Calcular(vendido, 2023, 40m).Estado);
        Assert.Equal(EstadoBienInversion.Regulariza, CalculoBienesInversion.Calcular(vendido, 2022, 40m).Estado);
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

    // ---------- venta dentro del periodo (venta-bien-inversion) ----------

    [Fact]
    public void LaVentaSujetaRegularizaAl100LosAnosQueQuedan()
    {
        // Criterio de aceptación: 2.100 € de IVA deducidos al 15 % (315 €), comprado en 2023 y vendido en 2026: quedan 2026 y 2027.
        var r = CalculoBienesInversion.CalcularVenta(Bien(2100m, 15m), new DateTime(2026, 5, 20), TipoTransmisionBienInversion.VentaSujeta);
        Assert.Equal((2, 100m, 714.00m, 2), (r.AnosQueQuedan, r.Porcentaje, r.Importe, r.Trimestre));
    }

    [Fact]
    public void LaVentaExentaRegularizaAl0LosAnosQueQuedan()
    {
        var r = CalculoBienesInversion.CalcularVenta(Bien(2100m, 15m), new DateTime(2026, 11, 3), TipoTransmisionBienInversion.VentaExenta);
        Assert.Equal((2, 0m, -126.00m, 4), (r.AnosQueQuedan, r.Porcentaje, r.Importe, r.Trimestre));
        // Un inmueble comprado en 2023 y vendido exento en 2026: quedan 2026 a 2032, 7 de 10.
        var inmueble = CalculoBienesInversion.CalcularVenta(Bien(2100m, 15m, inmueble: true), new DateTime(2026, 3, 1), TipoTransmisionBienInversion.VentaExenta);
        Assert.Equal((7, -220.50m), (inmueble.AnosQueQuedan, inmueble.Importe));
    }

    [Fact]
    public void LaVentaElAnoDeCompraCuentaLosCuatroSiguientesYFueraDelPeriodoNoRegulariza()
    {
        var b = Bien(2100m, 15m);
        // El año de compra se dedujo con su prorrata: quedan los 4 siguientes.
        Assert.Equal(4, CalculoBienesInversion.CalcularVenta(b, new DateTime(2023, 9, 1), TipoTransmisionBienInversion.VentaSujeta).AnosQueQuedan);
        Assert.Equal(1, CalculoBienesInversion.CalcularVenta(b, new DateTime(2027, 9, 1), TipoTransmisionBienInversion.VentaSujeta).AnosQueQuedan);
        var tarde = CalculoBienesInversion.CalcularVenta(b, new DateTime(2028, 1, 10), TipoTransmisionBienInversion.VentaSujeta);
        Assert.Equal((0, 0m), (tarde.AnosQueQuedan, tarde.Importe));
        var baja = CalculoBienesInversion.CalcularVenta(b, new DateTime(2025, 1, 10), TipoTransmisionBienInversion.SinVenta);
        Assert.Equal((0, 0m), (baja.AnosQueQuedan, baja.Importe));
    }

    [Fact]
    public void ElAsientoDeLaVentaVaContraLa472YCuadra()
    {
        var aFavor = CalculoBienesInversion.CalcularVenta(Bien(2100m, 15m), new DateTime(2026, 5, 20), TipoTransmisionBienInversion.VentaSujeta);
        var lineas = CalculoBienesInversion.LineasVenta(aFavor, "4720021", CuentasRegularizacionProrrata.Defecto);
        Assert.Equal(lineas.Sum(l => l.Debe), lineas.Sum(l => l.Haber));
        Assert.Equal(714.00m, lineas.Single(l => l.Cuenta == "4720021").Debe);
        Assert.Equal((714.00m, 7), (lineas.Single(l => l.Cuenta == "6391000").Haber, lineas.Single(l => l.Cuenta == "6391000").IdCentroCoste!.Value));
        var enContra = CalculoBienesInversion.CalcularVenta(Bien(2100m, 15m), new DateTime(2026, 5, 20), TipoTransmisionBienInversion.VentaExenta);
        var l2 = CalculoBienesInversion.LineasVenta(enContra, "4720021", CuentasRegularizacionProrrata.Defecto);
        Assert.Equal(l2.Sum(l => l.Debe), l2.Sum(l => l.Haber));
        Assert.Equal(126.00m, l2.Single(l => l.Cuenta == "6341000").Debe);
        Assert.Equal(126.00m, l2.Single(l => l.Cuenta == "4720021").Haber);
        Assert.DoesNotContain(l2, l => l.Cuenta.StartsWith("4729", StringComparison.Ordinal));
    }

    [Fact]
    public void UnAnoDeInicioPosteriorRegularizaLosCincoAnosDesdeEl()
    {
        // Comprado en 2023, empieza a usarse en 2025: periodo 2025 a 2029, y 2025 también se regulariza (art. 107 LIVA).
        var b = Bien(2100m, 15m) with { AnoInicioUso = 2025 };
        Assert.Equal((2025, 2029), (b.PrimerAnoRegularizable, b.UltimoAno));
        Assert.Equal(EstadoBienInversion.AnoDeCompra, CalculoBienesInversion.Calcular(b, 2023, 30m).Estado);
        Assert.Equal(EstadoBienInversion.FueraDePeriodo, CalculoBienesInversion.Calcular(b, 2024, 30m).Estado);
        Assert.Equal((EstadoBienInversion.Regulariza, 63.00m), (CalculoBienesInversion.Calcular(b, 2025, 30m).Estado, CalculoBienesInversion.Calcular(b, 2025, 30m).Importe));
        Assert.Equal(EstadoBienInversion.Regulariza, CalculoBienesInversion.Calcular(b, 2029, 30m).Estado);
        Assert.Equal(EstadoBienInversion.FueraDePeriodo, CalculoBienesInversion.Calcular(b, 2030, 30m).Estado);
        // Vendido sujeto en 2026: quedan 2026 a 2029.
        Assert.Equal(4, CalculoBienesInversion.CalcularVenta(b, new DateTime(2026, 2, 1), TipoTransmisionBienInversion.VentaSujeta).AnosQueQuedan);
        // Comprado y empezado a usar el mismo año: como siempre, 2024 a 2027.
        var normal = Bien(2100m, 15m);
        Assert.Equal((2024, 2027), (normal.PrimerAnoRegularizable, normal.UltimoAno));
    }

    [Fact]
    public void LasVentasVanALaCasilla43DeSuTrimestre()
    {
        var iva = CalculoIvaEjercicio.Calcular([], 0.15m, 0.20m, 214.36m, [0m, 714.00m, 0m, -126.00m]);
        var r = iva.Modelo303;
        var linea = r.Linea(Calculo303.ClaveRegularizacionBienesInversion);
        Assert.Equal((0m, 714.00m, 0m, 88.36m), (linea.En(1).Cuota, linea.En(2).Cuota, linea.En(3).Cuota, linea.En(4).Cuota));
        var t2 = Modelo303.Calcular(r, 2026, 2, new Declarante303("B00000000", "SOCIEDAD INVENTADA SL", null), 0m);
        Assert.Equal(714.00m, t2.Casilla(43));
        Assert.Equal(t2.Casilla(45), new[] { 29, 31, 33, 35, 37, 39, 41, 42, 43, 44 }.Sum(t2.Casilla));
        Assert.Equal(r.TotalDeducible(2), t2.Casilla(45));
    }
}

