using ClosedXML.Excel;

namespace ProConta.UI.Base.Tablas;

/// <summary>Columna de una exportación: título y cómo sacar su valor de una fila.</summary>
public sealed record ColumnaExportable(string Titulo, Func<object, object?> Valor);

/// <summary>
/// «Exportar a Excel» común a todas las tablas: todas las filas de la vista, las mismas columnas visibles en el mismo orden.
/// Importes como número con formato de moneda euro y fechas como fecha, para que se puedan sumar y filtrar en Excel; los textos que
/// llegan ya formateados («1.234,56 €», «21 %», «05/11/2026») se convierten igual (<see cref="ValorDeTexto"/>).
/// </summary>
public static class ExportadorExcel
{
    /// <summary>Formato de moneda euro que Excel reconoce como «Moneda» (usabilidad 2026-11-29): el importe es un número y se puede sumar.</summary>
    public const string FormatoImporte = "#,##0.00 [$€-C0A];-#,##0.00 [$€-C0A]";
    public const string FormatoFecha = "dd/mm/yyyy";
    public const string FormatoFechaHora = "dd/mm/yyyy hh:mm";

    /// <summary>
    /// Escribe el libro y devuelve el número de filas exportadas. Con <paramref name="totales"/> (un valor por columna, null donde no hay),
    /// añade al final una fila de totales en negrita, fuera del filtro automático para que ordenar no la mezcle con los datos.
    /// </summary>
    public static int Exportar(string ruta, IReadOnlyList<ColumnaExportable> columnas, IEnumerable<object> filas, string hoja = "Datos", string? titulo = null,
        IReadOnlyList<object?>? totales = null)
    {
        ArgumentNullException.ThrowIfNull(columnas);
        if (columnas.Count == 0) throw new ArgumentException("No hay columnas visibles que exportar.", nameof(columnas));
        using var libro = new XLWorkbook();
        var ws = libro.Worksheets.Add(NombreHoja(hoja));
        var f = 1;
        if (!string.IsNullOrWhiteSpace(titulo))
        {
            ws.Cell(f, 1).Value = titulo;
            ws.Cell(f, 1).Style.Font.Bold = true;
            ws.Cell(f, 1).Style.Font.FontSize = 13;
            f += 2;
        }
        var cab = f;
        for (var c = 0; c < columnas.Count; c++)
        {
            var celda = ws.Cell(cab, c + 1);
            celda.Value = columnas[c].Titulo;
            celda.Style.Font.Bold = true;
            celda.Style.Fill.BackgroundColor = XLColor.FromHtml("#FBFAF7");
            celda.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }
        var n = 0;
        foreach (var fila in filas)
        {
            f++; n++;
            for (var c = 0; c < columnas.Count; c++) Poner(ws.Cell(f, c + 1), columnas[c].Valor(fila));
        }
        if (n > 0) ws.Range(cab, 1, f, columnas.Count).SetAutoFilter();
        if (totales is not null && n > 0)
        {
            var filaTotales = f + 2;
            for (var c = 0; c < columnas.Count && c < totales.Count; c++)
            {
                var celda = ws.Cell(filaTotales, c + 1);
                Poner(celda, totales[c]);
                celda.Style.Font.Bold = true;
                celda.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            }
        }
        ws.SheetView.FreezeRows(cab);
        ws.Columns(1, columnas.Count).AdjustToContents(cab, Math.Min(f, cab + 500), 8, 80);
        libro.SaveAs(ruta);
        return n;
    }

    internal static void Poner(IXLCell celda, object? v)
    {
        switch (v)
        {
            case null: break;
            case decimal d: celda.Value = d; celda.Style.NumberFormat.Format = FormatoImporte; break;
            case double x: celda.Value = x; break;
            case int i: celda.Value = i; break;
            case long l: celda.Value = l; break;
            case bool b: celda.Value = b ? "Sí" : "No"; break;
            case DateOnly d: celda.Value = d.ToDateTime(TimeOnly.MinValue); celda.Style.NumberFormat.Format = FormatoFecha; break;
            case DateTime t: celda.Value = t; celda.Style.NumberFormat.Format = t.TimeOfDay == TimeSpan.Zero ? FormatoFecha : FormatoFechaHora; break;
            case Porcentaje p: celda.Value = p.Fraccion; celda.Style.NumberFormat.Format = p.Fraccion * 100 % 1 == 0 ? "0%" : "0.00%"; break;
            case string s:
                var valor = ValorDeTexto(s);
                if (valor is string) celda.Value = s;
                else Poner(celda, valor);
                break;
            default: celda.Value = v.ToString(); break;
        }
    }

    /// <summary>Porcentaje leído de un texto («21 %»), como fracción (0,21) para el formato de porcentaje de Excel.</summary>
    internal sealed record Porcentaje(decimal Fraccion);

    private static readonly System.Text.RegularExpressions.Regex PatronFecha =
        new(@"^\d{2}/\d{2}/\d{4}( \d{2}:\d{2}(:\d{2})?)?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex PatronPorcentaje =
        new(@"^[-−]?\d{1,3}(\.\d{3})*(,\d+)?\s?%$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Red de seguridad para columnas que llegan ya formateadas como texto: «1.234,56 €» pasa a importe, «21 %» a porcentaje y
    /// «05/11/2026» (o con hora) a fecha. Cualquier otro texto se queda tal cual: un código de cuenta o un NIF con cifras no se convierte.
    /// </summary>
    internal static object ValorDeTexto(string texto)
    {
        var t = texto.Trim().Replace('\u00A0', ' ').Replace('\u202F', ' ');
        if (t.Length == 0) return texto;
        if (t.EndsWith('€') && Formato.Formatos.LeerImporte(t, out var importe)) return importe;
        if (PatronPorcentaje.IsMatch(t) &&
            decimal.TryParse(t.TrimEnd('%').Trim().Replace('−', '-'), System.Globalization.NumberStyles.Number, Formato.Formatos.Cultura, out var porcentaje))
            return new Porcentaje(porcentaje / 100m);
        if (PatronFecha.IsMatch(t) &&
            DateTime.TryParseExact(t, new[] { "dd/MM/yyyy", "dd/MM/yyyy HH:mm", "dd/MM/yyyy HH:mm:ss" }, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var fecha))
            return fecha.TimeOfDay == TimeSpan.Zero ? DateOnly.FromDateTime(fecha) : fecha;
        return texto;
    }

    private static string NombreHoja(string s)
    {
        var limpio = new string(s.Where(c => "[]:*?/\\".IndexOf(c) < 0).ToArray()).Trim();
        if (limpio.Length == 0) limpio = "Datos";
        return limpio.Length > 31 ? limpio[..31] : limpio;
    }
}
