using ProConta.Contabilidad.Mayor;

namespace ProConta.Contabilidad.Tests;

/// <summary>Cálculo del mayor de todas las subcuentas (informes/informe-gestoria/mayor-en-excel), sin BD.</summary>
[Trait("Area", "Contabilidad")]
public sealed class MayorCompletoTests
{
    private static readonly IReadOnlyDictionary<string, string> Nombres = new Dictionary<string, string>
    {
        ["5720001"] = "Banco", ["1000000"] = "Capital", ["4300001"] = "Cliente", ["7000001"] = "Ventas", ["4770021"] = "IVA repercutido", ["6290001"] = "Gastos",
    };

    private static ApunteMayorCompleto A(int asiento, int orden, DateTime fecha, string cuenta, decimal debe, decimal haber, byte tipo = 0, string? centro = null) =>
        new(asiento, orden, asiento * 10 + orden, fecha, tipo, cuenta, debe, haber, $"Asiento {asiento}", $"D{asiento}", centro);

    private static List<ApunteMayorCompleto> Apuntes() =>
    [
        A(1, 1, new(2026, 1, 1), "5720001", 1000m, 0m, TiposAsientoMayor.Apertura), A(1, 2, new(2026, 1, 1), "1000000", 0m, 1000m, TiposAsientoMayor.Apertura),
        A(2, 1, new(2026, 2, 15), "4300001", 1210m, 0m), A(2, 2, new(2026, 2, 15), "7000001", 0m, 1000m, centro: "01 · Local"), A(2, 3, new(2026, 2, 15), "4770021", 0m, 210m),
        A(3, 1, new(2026, 3, 31), "5720001", 1210m, 0m), A(3, 2, new(2026, 3, 31), "4300001", 0m, 1210m),
        A(4, 1, new(2026, 5, 10), "6290001", 50m, 0m), A(4, 2, new(2026, 5, 10), "5720001", 0m, 50m),
        A(5, 1, new(2026, 12, 31), "5720001", 0m, 2160m, 3), A(5, 2, new(2026, 12, 31), "1000000", 2160m, 0m, 3),
    ];

    private static ResultadoMayorCompleto Calcular(DateTime desde, DateTime hasta) =>
        CalculadoraMayorCompleto.Calcular("S", "B00000000", 2026, new ParametrosMayorCompleto(desde, hasta), Apuntes(), Nombres, new DateTime(2026, 12, 30, 12, 0, 0));

    [Fact]
    public void Cuadra_y_la_apertura_va_al_saldo_anterior_sin_el_cierre()
    {
        var r = Calcular(new(2026, 1, 1), new(2026, 12, 31));
        Assert.Equal(r.TotalDebe, r.TotalHaber);
        Assert.Equal(0m, r.TotalSaldoAnterior);
        Assert.Equal(r.TotalSaldoDeudor, r.TotalSaldoAcreedor);
        var banco = r.Subcuentas.Single(s => s.Codigo == "5720001");
        Assert.Equal(1000m, banco.SaldoAnterior);
        Assert.Equal(1210m, banco.Debe);
        Assert.Equal(50m, banco.Haber);
        Assert.Equal(2160m, banco.SaldoFinal);
        Assert.Equal(2160m, banco.Movimientos[^1].Saldo);
        Assert.Equal(["1000000", "4300001", "4770021", "5720001", "6290001", "7000001"], r.Subcuentas.Select(s => s.Codigo));
        Assert.Equal(4, r.UltimoAsiento); // el cierre no entra
    }

    [Fact]
    public void Lo_anterior_a_Desde_es_saldo_anterior_y_lo_posterior_a_Hasta_no_entra()
    {
        var r = Calcular(new(2026, 3, 1), new(2026, 3, 31));
        var cliente = r.Subcuentas.Single(s => s.Codigo == "4300001");
        Assert.Equal(1210m, cliente.SaldoAnterior);
        Assert.Equal(0m, cliente.SaldoFinal);
        Assert.Single(cliente.Movimientos);
        Assert.DoesNotContain(r.Subcuentas, s => s.Codigo == "6290001");
        // Subcuenta con saldo y sin movimientos en el periodo: sale con su saldo anterior (propietario 2026-12-30, pregunta 4).
        var ventas = r.Subcuentas.Single(s => s.Codigo == "7000001");
        Assert.Empty(ventas.Movimientos);
        Assert.Equal(-1000m, ventas.SaldoAnterior);
    }

    [Fact]
    public void La_contrapartida_es_la_de_la_pantalla_Mayor_y_el_centro_el_del_apunte()
    {
        var r = Calcular(new(2026, 1, 1), new(2026, 12, 31));
        var cliente = r.Subcuentas.Single(s => s.Codigo == "4300001").Movimientos[0];
        Assert.Equal("7000001", cliente.Contrapartida); // el IVA no decide la contrapartida
        Assert.Equal("Ventas", cliente.NombreContrapartida);
        var ventas = r.Subcuentas.Single(s => s.Codigo == "7000001").Movimientos[0];
        Assert.Equal("01 · Local", ventas.CentroCoste);
        Assert.Equal(1, r.ApuntesSinCentro); // la 6290001 no tiene centro
    }

    [Theory]
    [InlineData(2026, 12, 30, 2026, 9, 30)]
    [InlineData(2026, 12, 31, 2026, 12, 31)]
    [InlineData(2026, 2, 10, 2026, 2, 10)]
    [InlineData(2026, 4, 1, 2026, 3, 31)]
    [InlineData(2027, 1, 15, 2026, 12, 31)]
    public void Por_defecto_va_hasta_el_ultimo_trimestre_terminado(int ah, int mh, int dh, int ae, int me, int de)
    {
        var p = ParametrosMayorCompleto.PorDefecto(2026, new DateTime(ah, mh, dh));
        Assert.Equal(new DateTime(2026, 1, 1), p.Desde);
        Assert.Equal(new DateTime(ae, me, de), p.Hasta);
    }

    [Fact]
    public void Unas_fechas_de_otro_ejercicio_dicen_que_hacer()
    {
        Assert.Contains("cambia antes el ejercicio de trabajo", new ParametrosMayorCompleto(new(2025, 1, 1), new(2026, 3, 31)).Error(2026));
        Assert.Contains("cámbialas de orden", new ParametrosMayorCompleto(new(2026, 5, 1), new(2026, 3, 31)).Error(2026));
    }
}
