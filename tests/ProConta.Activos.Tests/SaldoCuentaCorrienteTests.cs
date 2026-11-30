using ProConta.Activos.Gestion;

namespace ProConta.Activos.Tests;

/// <summary>Saldo, saldo medio y rentabilidad de una cuenta corriente, sin BD (activos/cuentas-corrientes 2026-11-28 21:50).</summary>
[Trait("Area", "Activos")]
public sealed class SaldoCuentaCorrienteTests
{
    private static (DateTime, decimal) M(int ano, int mes, int dia, decimal importe) => (new DateTime(ano, mes, dia), importe);

    [Fact]
    public void Saldo_es_la_suma_de_los_movimientos_y_la_fecha_la_del_ultimo()
    {
        var s = SaldoCuentaCorriente.Calcular("5720001", 2026, [M(2026, 1, 1, 1000m), M(2026, 3, 15, -200m), M(2026, 2, 1, 50m)], null, new DateTime(2026, 11, 28));
        Assert.Equal(850m, s.Saldo);
        Assert.Equal(new DateTime(2026, 3, 15), s.FechaSaldo);
        Assert.Equal("5720001", s.Cuenta);
    }

    [Fact]
    public void Saldo_medio_pondera_cada_dia_hasta_hoy()
    {
        // 1.000 del 1 al 10 de enero y 2.000 del 11 al 20: media 1.500 en 20 días.
        var s = SaldoCuentaCorriente.Calcular("5720001", 2026, [M(2026, 1, 1, 1000m), M(2026, 1, 11, 1000m)], null, new DateTime(2026, 1, 20));
        Assert.Equal(20, s.Dias);
        Assert.Equal(1500m, s.SaldoMedio);
        Assert.False(s.EjercicioCompleto);
    }

    [Fact]
    public void Una_cuenta_abierta_en_el_ano_empieza_en_su_apertura()
    {
        var s = SaldoCuentaCorriente.Calcular("5720001", 2026, [M(2026, 6, 1, 3000m)], new DateTime(2026, 6, 1), new DateTime(2026, 6, 30));
        Assert.Equal(new DateTime(2026, 6, 1), s.Desde);
        Assert.Equal(30, s.Dias);
        Assert.Equal(3000m, s.SaldoMedio);
    }

    [Fact]
    public void Ejercicio_terminado_cubre_el_ano_y_la_proyectada_es_la_real()
    {
        var s = SaldoCuentaCorriente.Calcular("5720001", 2025, [M(2025, 1, 1, 10000m)], null, new DateTime(2026, 11, 28));
        Assert.True(s.EjercicioCompleto);
        Assert.Equal(365, s.Dias);
        Assert.Equal(10000m, s.SaldoMedio);
        Assert.Equal(0.01m, s.Rentabilidad(100m));
        Assert.Equal(0.01m, s.Proyectada(100m));
    }

    [Fact]
    public void Rentabilidad_es_resultado_entre_saldo_medio_y_se_proyecta_por_dias()
    {
        var s = SaldoCuentaCorriente.Calcular("5720001", 2026, [M(2026, 1, 1, 1000m)], null, new DateTime(2026, 3, 13)); // del 1 de enero al 13 de marzo: 72 días
        Assert.Equal(72, s.Dias);
        Assert.Equal(-0.01m, s.Rentabilidad(-10m));
        Assert.Equal(-0.01m * 365m / 72m, s.Proyectada(-10m));
    }

    [Fact]
    public void Sin_saldo_medio_positivo_no_hay_rentabilidad()
    {
        var s = SaldoCuentaCorriente.Calcular("5720001", 2026, [], null, new DateTime(2026, 11, 28));
        Assert.Equal(0m, s.Saldo);
        Assert.Null(s.FechaSaldo);
        Assert.Equal(0m, s.SaldoMedio);
        Assert.Null(s.Rentabilidad(50m));
        Assert.Null(s.Proyectada(50m));
    }
}
