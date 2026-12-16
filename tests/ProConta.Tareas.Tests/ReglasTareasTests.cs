namespace ProConta.Tareas.Tests;

/// <summary>Fechas, estados y textos de las tareas (docs/tareas.md).</summary>
[Trait("Area", "Tareas")]
public sealed class ReglasTareasTests
{
    private static readonly DateTime Hoy = new(2026, 12, 15);

    private static Tarea Nueva(DateTime vence, int aviso = 30, int? meses = null) =>
        new() { Titulo = "Revisar", Vencimiento = vence, VencimientoOriginal = vence, DiaCadencia = vence.Day, DiasAviso = aviso, CadaMeses = meses };

    [Fact]
    public void ConVencimientoA40DiasYAviso30NoSaleHoyYSiDentroDe10()
    {
        var t = Nueva(Hoy.AddDays(40));
        Assert.False(t.EnAgenda(Hoy));
        Assert.False(t.EnAgenda(Hoy.AddDays(9)));
        Assert.True(t.EnAgenda(Hoy.AddDays(10)));
        Assert.Equal(EstadoTarea.Vencida, t.Estado(Hoy.AddDays(41)));
        Assert.True(t.EnAgenda(Hoy.AddDays(41)));
        Assert.False((t with { FechaHecha = Hoy }).EnAgenda(Hoy.AddDays(41)));
    }

    [Theory]
    [InlineData("2026-12-20", 12, "2027-12-20")] // la anual, un año después del vencimiento aunque se haga antes
    [InlineData("2026-12-01", 12, "2027-12-01")] // hecha tarde: sigue contando desde su vencimiento
    [InlineData("2023-06-10", 12, "2027-06-10")] // atrasada años: el primero de su cadencia que está por venir
    [InlineData("2026-12-15", 1, "2027-01-15")]
    [InlineData("2026-11-15", 1, "2027-01-15")] // el 15/12 es hoy: no vale, tiene que ser posterior
    public void LaSiguienteCuentaDesdeElVencimiento(string vence, int meses, string esperada) =>
        Assert.Equal(DateTime.Parse(esperada), ReglasTareas.Siguiente(Nueva(DateTime.Parse(vence), meses: meses), Hoy));

    [Fact]
    public void LaMensualDelDia31VuelveAl31()
    {
        var enero = Nueva(new DateTime(2027, 1, 31), meses: 1);
        var febrero = ReglasTareas.Siguiente(enero, new DateTime(2027, 1, 31));
        Assert.Equal(new DateTime(2027, 2, 28), febrero);
        Assert.Equal(new DateTime(2027, 3, 31), ReglasTareas.Siguiente(enero with { Vencimiento = febrero, VencimientoOriginal = febrero }, febrero));
    }

    [Fact]
    public void AplazarCuentaDesdeElVencimientoODesdeHoySiHaPasadoYNoMueveLaCadencia()
    {
        var futura = Nueva(new DateTime(2026, 12, 31), meses: 12);
        Assert.Equal(new DateTime(2027, 1, 7), ReglasTareas.AplazarUnaSemana(futura, Hoy));
        Assert.Equal(new DateTime(2027, 1, 31), ReglasTareas.AplazarUnMes(futura, Hoy));
        Assert.Equal(new DateTime(2026, 12, 22), ReglasTareas.AplazarUnaSemana(Nueva(new DateTime(2026, 10, 1)), Hoy));
        Assert.Equal(new DateTime(2027, 12, 31), ReglasTareas.Siguiente(futura with { Vencimiento = new DateTime(2027, 2, 10) }, new DateTime(2027, 2, 10)));
    }

    [Theory]
    [InlineData(-5, "Vencida hace 5 días")]
    [InlineData(-1, "Vencida hace 1 día")]
    [InlineData(0, "Vence hoy")]
    [InlineData(1, "Vence mañana")]
    [InlineData(7, "Quedan 7 días")]
    [InlineData(40, "Avisará el 25/12/2026")]
    public void TextoDelEstado(int dias, string texto) => Assert.Equal(texto, ReglasTareas.TextoEstado(Nueva(Hoy.AddDays(dias)), Hoy));

    [Theory]
    [InlineData(null, "No")]
    [InlineData(1, "Cada mes")]
    [InlineData(3, "Cada 3 meses")]
    [InlineData(12, "Cada año")]
    [InlineData(24, "Cada 2 años")]
    public void TextoDeLaRepeticion(int? meses, string texto) => Assert.Equal(texto, ReglasTareas.TextoRepeticion(meses));

    [Fact]
    public void LasPendientesVanPorVencimientoYLasHechasDetras()
    {
        var orden = ReglasTareas.Ordenar([
            Nueva(Hoy.AddDays(5)) with { Id = 1 }, Nueva(Hoy.AddDays(-5)) with { Id = 2 },
            Nueva(Hoy) with { Id = 3, FechaHecha = Hoy.AddDays(-9) }, Nueva(Hoy) with { Id = 4, FechaHecha = Hoy.AddDays(-1) }]);
        Assert.Equal([2, 1, 4, 3], orden.Select(t => t.Id));
    }
}
