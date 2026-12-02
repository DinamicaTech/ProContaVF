using ProConta.Activos.Baja;
using ProConta.Contabilidad.Amortizacion;
using ProConta.Contabilidad.Iva;

namespace ProConta.Activos.Tests;

/// <summary>Propuesta de la baja o venta de un activo, sin BD (activos 2026-12-02): amortización hasta la fecha, cancelación y resultado a 671/771.</summary>
[Trait("Area", "Activos")]
public sealed class BajaActivoTests
{
    private const string Valor = "2210001", Terreno = "2200001", Acumulada = "2820001", Gasto = "6820001", Cliente = "4300001";

    /// <summary>
    /// Piso con plan de 80.000 al 3 % desde el 1/1/2020: a 1/1/2026 lleva 6 años amortizados (14.400). Apertura de 2026 con valor 100.000, terreno 20.000
    /// y amortización acumulada 14.400.
    /// </summary>
    private static DatosBajaActivo Piso(IReadOnlyList<MovimientoBaja>? extra = null, IReadOnlyList<BienInversion>? bienes = null, string? perdidas = "6710000",
        string? beneficios = "7710000", IReadOnlyList<string>? compartidas = null, bool soloFecha = false, IReadOnlyList<FacturaVentaActivo>? facturas = null) =>
        new(7, "PisoRoble", "Piso Calle del Roble 14", 300, 2026, false, soloFecha,
            new PlanAmortizacion(new DateTime(2020, 1, 1), 80_000m, 0m, 0.03m), null, Gasto, Acumulada, [Valor], [Terreno], compartidas ?? [],
            [
                new(Valor, new DateTime(2026, 1, 1), 100_000m, 0m),
                new(Terreno, new DateTime(2026, 1, 1), 20_000m, 0m),
                new(Acumulada, new DateTime(2026, 1, 1), 0m, 14_400m),
                .. extra ?? [],
            ],
            facturas ?? [], bienes ?? [], perdidas, beneficios);

    private static void Cuadra(IReadOnlyList<LineaBaja> asiento) => Assert.Equal(asiento.Sum(l => l.Debe), asiento.Sum(l => l.Haber));

    [Fact]
    public void Venta_con_beneficio_amortiza_hasta_la_fecha_cancela_activo_terreno_y_28_y_lleva_la_diferencia_a_771()
    {
        var p = CalculoBajaActivo.Proponer(Piso(), new EntradaBaja(new DateTime(2026, 6, 30), 110_000m, Cliente, null, null));
        Assert.True(p.Valida, string.Join(" ", p.Errores));
        // 2.400 × 181 / 365 = 1.190,14.
        Assert.Equal([new LineaBaja(Gasto, 1190.14m, 0m, "Amortización de PisoRoble hasta su baja", 300), new LineaBaja(Acumulada, 0m, 1190.14m, "Amortización de PisoRoble hasta su baja", 300)],
            p.Amortizacion);
        Cuadra(p.Amortizacion);
        Cuadra(p.Baja);
        Assert.Equal(15_590.14m, p.Acumulada);
        Assert.Contains(new LineaBaja(Acumulada, 15_590.14m, 0m, "Venta de PisoRoble", 300), p.Baja);
        Assert.Contains(new LineaBaja(Valor, 0m, 100_000m, "Venta de PisoRoble", 300), p.Baja);
        Assert.Contains(new LineaBaja(Terreno, 0m, 20_000m, "Venta de PisoRoble", 300), p.Baja);
        Assert.Contains(new LineaBaja(Cliente, 110_000m, 0m, "Venta de PisoRoble", null), p.Baja);
        Assert.Contains(new LineaBaja("7710000", 0m, 5_590.14m, "Venta de PisoRoble", 300), p.Baja);
        Assert.Equal(5_590.14m, p.Resultado);
        Assert.Equal(104_409.86m, p.ValorNeto);
    }

    [Fact]
    public void Retiro_sin_venta_lleva_el_valor_neto_a_671_y_no_pide_contrapartida()
    {
        var p = CalculoBajaActivo.Proponer(Piso(), new EntradaBaja(new DateTime(2026, 6, 30), 0m, null, null, null));
        Assert.True(p.Valida, string.Join(" ", p.Errores));
        Cuadra(p.Baja);
        Assert.Contains(new LineaBaja("6710000", 104_409.86m, 0m, "Baja de PisoRoble", 300), p.Baja);
        Assert.DoesNotContain(p.Baja, l => l.Cuenta == Cliente);
        Assert.Equal(-104_409.86m, p.Resultado);
    }

    [Fact]
    public void Con_la_amortizacion_del_ano_ya_contabilizada_no_se_amortiza_de_nuevo()
    {
        var anual = new List<MovimientoBaja> { new(Gasto, new DateTime(2026, 12, 31), 2_400m, 0m), new(Acumulada, new DateTime(2026, 12, 31), 0m, 2_400m) };
        var p = CalculoBajaActivo.Proponer(Piso(anual), new EntradaBaja(new DateTime(2026, 12, 31), 100_000m, "5720001", null, null));
        Assert.True(p.Valida, string.Join(" ", p.Errores));
        Assert.Empty(p.Amortizacion);
        Assert.Equal(16_800m, p.Acumulada);
        Assert.Equal(-3_200m, p.Resultado);
        Cuadra(p.Baja);
    }

    [Fact]
    public void Apuntes_posteriores_en_sus_subcuentas_impiden_la_baja_y_explican_como_seguir()
    {
        var anual = new List<MovimientoBaja> { new(Gasto, new DateTime(2026, 12, 31), 2_400m, 0m), new(Acumulada, new DateTime(2026, 12, 31), 0m, 2_400m) };
        var p = CalculoBajaActivo.Proponer(Piso(anual), new EntradaBaja(new DateTime(2026, 6, 30), 0m, null, null, null));
        Assert.False(p.Valida);
        Assert.Contains(p.Errores, e => e.Contains("posteriores") && e.Contains("Amortización de activos"));
    }

    [Fact]
    public void Errores_de_la_entrada()
    {
        var fuera = CalculoBajaActivo.Proponer(Piso(), new EntradaBaja(new DateTime(2025, 6, 30), 0m, null, null, null));
        Assert.Contains(fuera.Errores, e => e.Contains("ejercicio de trabajo"));
        var sinContrapartida = CalculoBajaActivo.Proponer(Piso(), new EntradaBaja(new DateTime(2026, 6, 30), 1_000m, " ", null, null));
        Assert.Contains(sinContrapartida.Errores, e => e.StartsWith("Falta la cuenta contra la que va el precio"));
        var propia = CalculoBajaActivo.Proponer(Piso(), new EntradaBaja(new DateTime(2026, 6, 30), 1_000m, Valor, null, null));
        Assert.Contains(propia.Errores, e => e.Contains("subcuenta del propio activo"));
        var sin771 = CalculoBajaActivo.Proponer(Piso(beneficios: null), new EntradaBaja(new DateTime(2026, 6, 30), 200_000m, Cliente, null, null));
        Assert.Contains(sin771.Errores, e => e.Contains("«Beneficios»"));
        var compartida = CalculoBajaActivo.Proponer(Piso(compartidas: ["La subcuenta 2210001 también es de PisoPino"]), new EntradaBaja(new DateTime(2026, 6, 30), 0m, null, null, null));
        Assert.Contains("La subcuenta 2210001 también es de PisoPino", compartida.Errores);
    }

    [Fact]
    public void La_factura_de_venta_propone_el_iva_y_avisa_si_el_precio_no_es_su_base()
    {
        var conIva = new FacturaVentaActivo(41, "F-2026-41", new DateTime(2026, 6, 30), "Cliente sintético", 110_000m, 23_100m, "7050001");
        var exenta = conIva with { IdFactura = 42, Cuota = 0m };
        Assert.Equal(TipoTransmisionBienInversion.VentaSujeta, CalculoBajaActivo.IvaPropuesto(conIva, 110_000m));
        Assert.Equal(TipoTransmisionBienInversion.VentaExenta, CalculoBajaActivo.IvaPropuesto(exenta, 110_000m));
        Assert.Equal(TipoTransmisionBienInversion.SinVenta, CalculoBajaActivo.IvaPropuesto(null, 0m));
        Assert.Null(CalculoBajaActivo.IvaPropuesto(null, 5_000m));

        // P1 a: el precio va contra la cuenta de la línea de la factura, que así se queda a cero.
        var p = CalculoBajaActivo.Proponer(Piso(facturas: [conIva]), new EntradaBaja(new DateTime(2026, 6, 30), 100_000m, "7050001", 41, null));
        Assert.Contains(new LineaBaja("7050001", 100_000m, 0m, "Venta de PisoRoble (factura F-2026-41)", null), p.Baja);
        Assert.Contains(p.Avisos, a => a.Contains("no coincide con la base"));
    }

    [Fact]
    public void Con_bienes_de_inversion_en_periodo_hay_que_decir_como_afecta_al_iva()
    {
        BienInversion Bien(int id, int inicio, bool inmueble = true, DateTime? transmision = null, bool esBien = true) =>
            new(id, new DateTime(inicio, 3, 1), "Proveedor sintético", "C-1", "2210001", 300, "Reforma", 7, inmueble, inicio, 50_000m, 10_500m, 40m, esBien, null, transmision);
        var bienes = new[] { Bien(1, 2022), Bien(2, 2020, inmueble: false), Bien(3, 2023, transmision: new DateTime(2025, 1, 1)), Bien(4, 2024, esBien: false) };
        Assert.Equal([1], CalculoBajaActivo.BienesEnPeriodo(bienes, new DateTime(2026, 6, 30)).Select(b => b.Id));

        var sinElegir = CalculoBajaActivo.Proponer(Piso(bienes: bienes), new EntradaBaja(new DateTime(2026, 6, 30), 0m, null, null, null));
        Assert.Contains(sinElegir.Errores, e => e.Contains("bienes de inversión"));
        var elegido = CalculoBajaActivo.Proponer(Piso(bienes: bienes), new EntradaBaja(new DateTime(2026, 6, 30), 0m, null, null, TipoTransmisionBienInversion.SinVenta));
        Assert.True(elegido.Valida, string.Join(" ", elegido.Errores));
        Assert.Single(elegido.BienesEnPeriodo);
    }

    [Fact]
    public void Un_activo_ajeno_o_una_cuenta_corriente_solo_reciben_la_fecha()
    {
        var p = CalculoBajaActivo.Proponer(Piso(soloFecha: true), new EntradaBaja(new DateTime(2026, 6, 30), 0m, null, null, null));
        Assert.True(p.Valida);
        Assert.Empty(p.Todas);
    }
}
