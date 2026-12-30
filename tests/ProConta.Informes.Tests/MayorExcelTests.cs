using ClosedXML.Excel;
using ProConta.Contabilidad.Mayor;
using ProConta.Informes.Excel;

namespace ProConta.Informes.Tests;

/// <summary>Libro «Mayor en Excel» para la gestoría (informes/informe-gestoria/mayor-en-excel): hojas, tabla, enlaces, grupos y controles.</summary>
[Trait("Area", "Informes")]
public sealed class MayorExcelTests : IDisposable
{
    private readonly string _carpeta = Directory.CreateTempSubdirectory("ProContaVF-mayor-excel-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_carpeta, true); } catch (IOException) { }
    }

    private static ApunteMayorCompleto A(int asiento, int orden, DateTime fecha, string cuenta, decimal debe, decimal haber, byte tipo = 0) =>
        new(asiento, orden, asiento * 10 + orden, fecha, tipo, cuenta, debe, haber, $"Asiento {asiento}", null, null);

    private static ResultadoMayorCompleto Resultado() => CalculadoraMayorCompleto.Calcular("Sociedad sintética", "B00000000", 2026,
        new ParametrosMayorCompleto(new(2026, 1, 1), new(2026, 9, 30)),
        [
            A(1, 1, new(2026, 1, 1), "5720001", 1000m, 0m, TiposAsientoMayor.Apertura), A(1, 2, new(2026, 1, 1), "1000000", 0m, 1000m, TiposAsientoMayor.Apertura),
            A(2, 1, new(2026, 2, 15), "4300001", 1210m, 0m), A(2, 2, new(2026, 2, 15), "7000001", 0m, 1000m), A(2, 3, new(2026, 2, 15), "4770021", 0m, 210m),
            A(3, 1, new(2026, 3, 31), "5720001", 1210m, 0m), A(3, 2, new(2026, 3, 31), "4300001", 0m, 1210m),
        ],
        new Dictionary<string, string> { ["5720001"] = "Banco", ["572"] = "BANCOS", ["430"] = "CLIENTES" }, new DateTime(2026, 12, 30, 12, 40, 0));

    [Fact]
    public void El_libro_tiene_las_cuatro_hojas_la_tabla_los_enlaces_y_los_controles()
    {
        var r = Resultado();
        var ruta = Path.Combine(_carpeta, CalculadoraMayorCompleto.NombreFichero(r));
        ExportadorMayorExcel.Exportar(r, ruta);
        Assert.Equal("Mayor 2026 01-01 a 30-09 (20261230-1240).xlsx", Path.GetFileName(ruta));
        using var libro = new XLWorkbook(ruta);
        Assert.Equal(ExportadorMayorExcel.Hojas, libro.Worksheets.Select(w => w.Name));

        // Apuntes: 2 saldos anteriores (banco y capital) + 5 movimientos, con su tabla y sus totales.
        var tabla = libro.Worksheet(ExportadorMayorExcel.HojaApuntes).Table(ExportadorMayorExcel.NombreTabla);
        Assert.Equal(ExportadorMayorExcel.ColumnasApuntes, tabla.Fields.Select(f => f.Name));
        Assert.Equal(7, tabla.DataRange.RowCount());
        Assert.True(tabla.ShowTotalsRow);
        Assert.Equal("Saldo anterior (apertura)", tabla.DataRange.Row(1).Cell(6).GetString());
        Assert.Equal("Sí", tabla.DataRange.Row(1).Cell(13).GetString());

        // Sumas y saldos: enlace de la subcuenta a su sección del Mayor, y la sección vuelve a sumas y saldos.
        var sumas = libro.Worksheet(ExportadorMayorExcel.HojaSumas);
        var filaBanco = sumas.RowsUsed().Single(f => f.Cell(2).GetString() == "5720001");
        Assert.Equal("Subcuenta", filaBanco.Cell(4).GetString());
        Assert.Equal(1000m, filaBanco.Cell(5).GetValue<decimal>());
        Assert.Equal(1210m, filaBanco.Cell(6).GetValue<decimal>());
        var destino = filaBanco.Cell(10).GetHyperlink().InternalAddress;
        Assert.StartsWith("'Mayor'!A", destino);
        var mayor = libro.Worksheet(ExportadorMayorExcel.HojaMayor);
        var filaSeccion = int.Parse(destino["'Mayor'!A".Length..]);
        Assert.Equal("5720001  Banco", mayor.Cell(filaSeccion, 2).GetString());
        Assert.Equal("'Sumas y saldos'!A5", mayor.Cell(filaSeccion, 10).GetHyperlink().InternalAddress);
        Assert.True(mayor.Row(filaSeccion + 1).OutlineLevel > 0);
        Assert.Equal(0, mayor.Row(filaSeccion).OutlineLevel);
        Assert.Contains("+H", mayor.Cell(filaSeccion + 2, 10).FormulaA1);
        var total = sumas.RowsUsed().Single(f => f.Cell(2).GetString() == "Total");
        Assert.Contains("\"Subcuenta\"", total.Cell(6).FormulaA1);

        // Portada: controles con fórmulas sobre los nombres de las dos hojas.
        var portada = libro.Worksheet(ExportadorMayorExcel.HojaPortada);
        Assert.Equal("SUM(Apu_Debe)", portada.Cell(13, 3).FormulaA1);
        Assert.Contains("SyS_Debe", portada.Cell(16, 3).FormulaA1);
        Assert.Contains("B00000000", portada.Cell(3, 2).GetString());
    }
}
