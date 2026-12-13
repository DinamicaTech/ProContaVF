using ProConta.Norma43.Importacion;

namespace ProConta.Norma43.Tests;

/// <summary>Huecos entre extractos, «importado hasta», cobertura por meses y ruta de la carpeta de bancos (norma43/bancos 2026-12-13), sin BD.</summary>
[Trait("Area", "Norma43")]
public sealed class CarpetaBancosN43Tests
{
    private static readonly DateTime Ene = new(2026, 1, 1);
    private static readonly DateTime Dic31 = new(2026, 12, 31);

    private static TramoExtractoN43 T(int mes, decimal inicial, decimal final, bool importado = true, int cuenta = 1, int? hastaDia = null) =>
        new(cuenta, new DateTime(2026, mes, 1), hastaDia is int d ? new DateTime(2026, mes, d) : new DateTime(2026, mes, 1).AddMonths(1).AddDays(-1), inicial, final,
            $"m{mes:00}-{cuenta}.n43", importado);

    [Fact]
    public void Sin_saltos_de_saldo_no_hay_huecos()
    {
        var tramos = new[] { T(8, 100m, 150m), T(9, 150m, 90m), T(10, 90m, 300m) };
        Assert.Empty(CarpetaBancosN43.Huecos(tramos, Ene, Dic31));
        Assert.Equal(new DateTime(2026, 10, 31), CarpetaBancosN43.ImportadoHasta(tramos, [], 1));
    }

    [Fact]
    public void Si_falta_octubre_el_hueco_dice_las_fechas_y_la_diferencia_y_que_hay_que_descargarlo()
    {
        // El caso que lo pidió: el saldo inicial de noviembre no casa con el final de septiembre.
        var tramos = new[] { T(9, 15022.61m, 16480.22m), T(11, 7484.89m, 9120.47m) };
        var h = Assert.Single(CarpetaBancosN43.Huecos(tramos, Ene, Dic31));
        Assert.Equal((new DateTime(2026, 10, 1), new DateTime(2026, 10, 31), -8995.33m, true), (h.Desde, h.Hasta, h.Diferencia, h.EntreImportados));
        Assert.Empty(h.Cubren);
        Assert.Contains("descárgalo del banco", h.Texto);
        Assert.Equal(new DateTime(2026, 9, 30), CarpetaBancosN43.ImportadoHasta(tramos, [h], 1));
    }

    [Fact]
    public void Si_octubre_esta_en_la_carpeta_sin_importar_el_hueco_lo_nombra()
    {
        var tramos = new[] { T(9, 100m, 200m), T(10, 200m, 260m, importado: false), T(11, 260m, 300m) };
        var h = Assert.Single(CarpetaBancosN43.Huecos(tramos, Ene, Dic31));
        Assert.Equal(["m10-1.n43"], h.Cubren);
        Assert.Contains("impórtalo para cerrar el hueco", h.Texto);
    }

    [Fact]
    public void Un_pendiente_posterior_que_no_casa_avisa_de_lo_que_falta_descargar_antes_de_importarlo()
    {
        // Importado hasta septiembre; en la carpeta, noviembre; octubre no está en ningún sitio.
        var tramos = new[] { T(9, 100m, 200m), T(11, 180m, 300m, importado: false) };
        var h = Assert.Single(CarpetaBancosN43.Huecos(tramos, Ene, Dic31));
        Assert.Equal((new DateTime(2026, 10, 1), new DateTime(2026, 10, 31), false), (h.Desde, h.Hasta, h.EntreImportados));
        Assert.Equal(new DateTime(2026, 9, 30), CarpetaBancosN43.ImportadoHasta(tramos, [h], 1));
    }

    [Fact]
    public void Los_extractos_diarios_seguidos_y_los_contenidos_en_otro_no_dan_huecos_y_cada_cuenta_va_aparte()
    {
        var tramos = new[]
        {
            new TramoExtractoN43(1, new(2026, 3, 2), new(2026, 3, 2), 10m, 20m, "d2", true),
            new TramoExtractoN43(1, new(2026, 3, 3), new(2026, 3, 3), 20m, 25m, "d3", true),
            // Fin de semana sin movimientos: el lunes empieza con el saldo del viernes.
            new TramoExtractoN43(1, new(2026, 3, 6), new(2026, 3, 6), 25m, 30m, "d6", true),
            // Descarga repetida de un día ya cubierto por un extracto más largo.
            new TramoExtractoN43(1, new(2026, 3, 3), new(2026, 3, 3), 20m, 25m, "d3bis", true),
            // Otra cuenta con su propio hueco.
            new TramoExtractoN43(2, new(2026, 3, 1), new(2026, 3, 31), 0m, 50m, "o3", true),
            new TramoExtractoN43(2, new(2026, 4, 1), new(2026, 4, 30), 70m, 80m, "o4", true),
        };
        var h = Assert.Single(CarpetaBancosN43.Huecos(tramos, Ene, Dic31));
        Assert.Equal(2, h.IdCuentaBancaria);
        // Meses seguidos con saldos que no casan: el hueco es el cambio de mes.
        Assert.Equal((new DateTime(2026, 3, 31), new DateTime(2026, 4, 1)), (h.Desde, h.Hasta));
    }

    [Fact]
    public void Los_huecos_de_otros_ejercicios_no_salen()
    {
        var tramos = new[]
        {
            new TramoExtractoN43(1, new(2024, 1, 1), new(2024, 1, 31), 0m, 10m, "a", true),
            new TramoExtractoN43(1, new(2024, 3, 1), new(2024, 3, 31), 50m, 60m, "b", true),
            new TramoExtractoN43(1, new(2026, 1, 1), new(2026, 1, 31), 60m, 70m, "c", true),
        };
        // El de 2024 no sale; el que va de marzo de 2024 a enero de 2026 casa (60 = 60).
        Assert.Empty(CarpetaBancosN43.Huecos(tramos, Ene, Dic31));
    }

    [Fact]
    public void La_cobertura_marca_importado_pendiente_falta_en_curso_y_sin_extractos()
    {
        var tramos = new List<TramoExtractoN43> { T(3, 0m, 10m), T(4, 10m, 20m), T(5, 20m, 30m), T(7, 40m, 50m, importado: false), T(9, 60m, 70m), T(12, 70m, 80m, importado: false, hastaDia: 11) };
        var m = CarpetaBancosN43.Cobertura(tramos, 1, 2026, new DateTime(2026, 12, 13));
        Assert.Equal(
        [
            CoberturaMesN43.SinExtractos, CoberturaMesN43.SinExtractos, CoberturaMesN43.Importado, CoberturaMesN43.Importado, CoberturaMesN43.Importado,
            CoberturaMesN43.Falta, CoberturaMesN43.Pendiente, CoberturaMesN43.Falta, CoberturaMesN43.Importado,
            // Octubre y noviembre sin movimientos: septiembre acaba con 70 y diciembre empieza con 70, así que están cubiertos (pendiente: diciembre no está importado).
            CoberturaMesN43.Pendiente, CoberturaMesN43.Pendiente, CoberturaMesN43.Pendiente,
        ], m);
        // Sin el fichero pendiente de diciembre, octubre y noviembre faltan y diciembre está en curso.
        tramos.RemoveAt(tramos.Count - 1);
        m = CarpetaBancosN43.Cobertura(tramos, 1, 2026, new DateTime(2026, 12, 13));
        Assert.Equal((CoberturaMesN43.Falta, CoberturaMesN43.Falta, CoberturaMesN43.EnCurso), (m[9], m[10], m[11]));
    }

    [Theory]
    [InlineData(@"D:\Docs", null, 2026, @"D:\Docs\2026\Bancos")]
    [InlineData(@"D:\Docs", "", 2026, @"D:\Docs\2026\Bancos")]
    [InlineData(@"D:\Docs", @"2026\Extractos", 2026, @"D:\Docs\2026\Extractos")]
    [InlineData(null, @"E:\Bancos", 2026, @"E:\Bancos")]
    [InlineData(@"D:\Docs", @"\\nas\bancos", 2026, @"\\nas\bancos")]
    [InlineData(null, null, 2026, null)]
    public void La_carpeta_relativa_va_dentro_de_la_de_documentos_y_la_completa_tal_cual(string? raiz, string? guardada, int anio, string? esperada)
    {
        if (!OperatingSystem.IsWindows() && esperada is not null && (esperada.Contains(':') || esperada.StartsWith(@"\\", StringComparison.Ordinal)) && raiz is null) return;
        Assert.Equal(esperada, CarpetaBancosN43.Resolver(raiz, guardada, anio)?.Replace('/', '\\'));
    }
}
