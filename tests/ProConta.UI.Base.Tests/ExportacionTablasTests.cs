using System.IO;
using System.Windows.Controls;
using System.Windows.Data;
using ClosedXML.Excel;
using ProConta.UI.Base.Tablas;

namespace ProConta.UI.Base.Tests;

/// <summary>Exportar cualquier tabla a Excel con F11 (usabilidad 2026-11-29): valores de verdad, no textos con « €».</summary>
[Trait("Area", "UIBase")]
public class ExportacionTablasTests
{
    public sealed class Fila
    {
        public decimal Total { get; init; }
        public string TextoTotal => Formato.Formatos.Importe(Total);
        public DateOnly Fecha { get; init; }
        public string TextoFecha => Formato.Formatos.Fecha(Fecha);
        public string Cuenta { get; init; } = "";
        public string Comision { get; init; } = "";
        public string Iva { get; init; } = "";
    }

    [Theory]
    [InlineData("1.234,56 €", 1234.56)]
    [InlineData("−1.234,56 €", -1234.56)]
    [InlineData("0,00 €", 0)]
    [InlineData("12 €", 12)]
    public void Un_importe_en_texto_pasa_a_numero(string texto, double esperado) =>
        Assert.Equal((decimal)esperado, Assert.IsType<decimal>(ExportadorExcel.ValorDeTexto(texto)));

    [Fact]
    public void Un_porcentaje_en_texto_pasa_a_fraccion()
    {
        Assert.Equal(0.21m, Assert.IsType<ExportadorExcel.Porcentaje>(ExportadorExcel.ValorDeTexto("21 %")).Fraccion);
        Assert.Equal(0.105m, Assert.IsType<ExportadorExcel.Porcentaje>(ExportadorExcel.ValorDeTexto("10,5%")).Fraccion);
    }

    [Fact]
    public void Una_fecha_en_texto_pasa_a_fecha()
    {
        Assert.Equal(new DateOnly(2026, 11, 5), ExportadorExcel.ValorDeTexto("05/11/2026"));
        Assert.Equal(new DateTime(2026, 11, 5, 9, 30, 0), ExportadorExcel.ValorDeTexto("05/11/2026 09:30"));
    }

    [Theory]
    [InlineData("4300017")]
    [InlineData("B12345678")]
    [InlineData("Factura 12 €uros")]
    [InlineData("Pagado 100 €")]
    [InlineData("31/02/2026")]
    [InlineData("")]
    public void Los_demas_textos_se_quedan_igual(string texto) => Assert.Equal(texto, ExportadorExcel.ValorDeTexto(texto));

    [Fact]
    public void La_columna_con_texto_formateado_exporta_el_valor_de_ordenar() => EnSta(() =>
    {
        var total = new DataGridTextColumn { Header = "Total", Binding = new Binding(nameof(Fila.TextoTotal)), SortMemberPath = nameof(Fila.Total) };
        var cuenta = new DataGridTextColumn { Header = "Cuenta", Binding = new Binding(nameof(Fila.Cuenta)), SortMemberPath = "Nombre" };
        var fila = new Fila { Total = 1234.56m, Cuenta = "4300017" };
        Assert.Equal(1234.56m, ExportacionTablas.LectorDe(total)(fila));
        Assert.Equal("4300017", ExportacionTablas.LectorDe(cuenta)(fila));
    });

    [Fact]
    public void Una_tabla_simple_se_exporta_con_numeros_fechas_y_porcentajes() => EnSta(() =>
    {
        var ruta = Path.Combine(Path.GetTempPath(), "proconta-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            var tabla = new DataGrid { AutoGenerateColumns = false };
            tabla.Columns.Add(new DataGridTextColumn { Header = "Fecha", Binding = new Binding(nameof(Fila.TextoFecha)), SortMemberPath = nameof(Fila.Fecha) });
            tabla.Columns.Add(new DataGridTextColumn { Header = "Cuenta", Binding = new Binding(nameof(Fila.Cuenta)) });
            tabla.Columns.Add(new DataGridTextColumn { Header = "Total", Binding = new Binding(nameof(Fila.TextoTotal)), SortMemberPath = nameof(Fila.Total) });
            tabla.Columns.Add(new DataGridTextColumn { Header = "Comisión", Binding = new Binding(nameof(Fila.Comision)) });
            tabla.Columns.Add(new DataGridTextColumn { Header = "IVA", Binding = new Binding(nameof(Fila.Iva)) });
            tabla.Columns.Add(new DataGridTextColumn { Header = "Oculta", Binding = new Binding(nameof(Fila.Cuenta)), Visibility = System.Windows.Visibility.Collapsed });
            tabla.ItemsSource = new[]
            {
                new Fila { Fecha = new DateOnly(2026, 11, 5), Cuenta = "4300017", Total = -1234.56m, Comision = "12,30 €", Iva = "21 %" },
                new Fila { Fecha = new DateOnly(2026, 11, 6), Cuenta = "4300018", Total = 10m, Comision = "", Iva = "10 %" },
            };
            System.Windows.Automation.AutomationProperties.SetName(tabla, "Cierre del ejercicio");

            Assert.Equal(ruta, ExportacionTablas.Exportar(tabla, ruta));

            using var wb = new XLWorkbook(ruta);
            var ws = wb.Worksheet(1);
            Assert.Equal("Cierre del ejercicio", ws.Cell(1, 1).GetString());
            Assert.Equal(["Fecha", "Cuenta", "Total", "Comisión", "IVA"], Enumerable.Range(1, 5).Select(c => ws.Cell(3, c).GetString()));
            Assert.True(ws.Cell(3, 6).IsEmpty());
            Assert.Equal(XLDataType.DateTime, ws.Cell(4, 1).DataType);
            Assert.Equal(XLDataType.Text, ws.Cell(4, 2).DataType);
            Assert.Equal(XLDataType.Number, ws.Cell(4, 3).DataType);
            Assert.Equal(-1234.56, ws.Cell(4, 3).GetDouble(), 2);
            Assert.Equal(ExportadorExcel.FormatoImporte, ws.Cell(4, 3).Style.NumberFormat.Format);
            Assert.Equal(12.30, ws.Cell(4, 4).GetDouble(), 2);
            Assert.Equal(ExportadorExcel.FormatoImporte, ws.Cell(4, 4).Style.NumberFormat.Format);
            Assert.True(ws.Cell(5, 4).IsEmpty());
            Assert.Equal(0.21, ws.Cell(4, 5).GetDouble(), 4);
            Assert.Equal("0%", ws.Cell(4, 5).Style.NumberFormat.Format);
        }
        finally { if (File.Exists(ruta)) File.Delete(ruta); }
    });

    [Fact]
    public void La_ruta_lleva_el_titulo_limpio_y_la_fecha()
    {
        var r = ExportacionTablas.RutaNueva("Mayor: 4300017/2026", new DateTime(2026, 11, 29, 9, 5, 7), @"C:\Exportaciones");
        Assert.Equal(@"C:\Exportaciones\Mayor_ 4300017_2026_20261129-090507.xlsx", r);
    }

    private static void EnSta(Action accion)
    {
        Exception? error = null;
        var hilo = new Thread(() => { try { accion(); } catch (Exception ex) { error = ex; } });
        hilo.SetApartmentState(ApartmentState.STA);
        hilo.Start();
        hilo.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
