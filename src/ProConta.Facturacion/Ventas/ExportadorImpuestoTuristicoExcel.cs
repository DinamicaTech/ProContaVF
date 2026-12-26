using ClosedXML.Excel;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Libro Excel del impuesto turístico de un semestre (informes/excel, derivado de facturacion/reservas/impuesto-turistico): la hoja «Reservas»
/// con una fila por reserva y su cálculo, y la hoja «Cifras 950» con una fila por piso y tarifa y el total a ingresar. Sin el nombre del huésped
/// (dato personal): la reserva se identifica por su venta. «Cobrado en la web» es lo que pagó el huésped en la web de huéspedes, IVA incluido; «Cobrado en metálico», lo apuntado a mano en el planning.
/// </summary>
public static class ExportadorImpuestoTuristicoExcel
{
    public const string FormatoImporte = "#,##0.00;[Red]-#,##0.00";

    /// <summary>Nombre de fichero propuesto, por ejemplo «ImpuestoTuristico_2026-10_20261214-1530.xlsx».</summary>
    public static string NombreFichero(SemestreTuristico semestre, DateTime ahora) => $"ImpuestoTuristico_{semestre.Inicio:yyyy-MM}_{ahora:yyyyMMdd-HHmm}.xlsx";

    public static void Exportar(InformeImpuestoTuristico informe, string razonSocial, string ruta)
    {
        ArgumentNullException.ThrowIfNull(informe);
        using var libro = new XLWorkbook();
        EscribirReservas(libro.Worksheets.Add("Reservas"), informe);
        EscribirCifras(libro.Worksheets.Add("Cifras 950"), informe, razonSocial);
        libro.Worksheet(1).SetTabActive();
        libro.SaveAs(ruta);
    }

    private static readonly string[] Columnas =
        ["Piso", "Municipio", "Venta", "Origen", "Entrada", "Salida", "Noches", "Noches gravadas", "Personas", "Menores", "Estancias", "Estancias exentas",
         "Tarifa general", "Recargo municipal", "Cuota", "Recargo", "Total", "Suma", "Observaciones", "Cobrado en la web", "Cobrado en metálico"];

    private static void EscribirReservas(IXLWorksheet ws, InformeImpuestoTuristico informe)
    {
        for (var c = 0; c < Columnas.Length; c++) ws.Cell(1, c + 1).Value = Columnas[c];
        var f = 1;
        foreach (var l in informe.Lineas)
        {
            f++;
            var fila = ws.Row(f);
            fila.Cell(1).Value = l.Piso;
            fila.Cell(2).Value = l.Municipio;
            fila.Cell(3).Value = l.IdVentaPorFacturar;
            fila.Cell(4).Value = l.Origen;
            fila.Cell(5).Value = l.Entrada;
            fila.Cell(6).Value = l.Salida;
            fila.Cell(7).Value = l.Noches;
            fila.Cell(8).Value = l.NochesGravadas;
            if (l.Personas is int p) fila.Cell(9).Value = p;
            fila.Cell(10).Value = l.Menores;
            fila.Cell(11).Value = l.Estancias;
            fila.Cell(12).Value = l.EstanciasExentas;
            fila.Cell(13).Value = l.TarifaGeneral;
            fila.Cell(14).Value = l.RecargoMunicipal;
            fila.Cell(15).Value = l.Cuota;
            fila.Cell(16).Value = l.Recargo;
            fila.Cell(17).Value = l.Total;
            fila.Cell(18).Value = l.Suma ? "Sí" : "No";
            fila.Cell(19).Value = string.Join("; ", l.Observaciones);
            if (l.Cobrado is decimal cobrado) fila.Cell(l.CobradoEnMetalico ? 21 : 20).Value = cobrado;
        }
        ws.Range(2, 5, Math.Max(2, f), 6).Style.DateFormat.Format = "dd/mm/yyyy";
        ws.Range(2, 13, Math.Max(2, f), 17).Style.NumberFormat.Format = FormatoImporte;
        ws.Range(2, 20, Math.Max(2, f), 21).Style.NumberFormat.Format = FormatoImporte;
        var tabla = ws.Range(1, 1, Math.Max(2, f), Columnas.Length).CreateTable("TablaReservasImpuestoTuristico");
        tabla.ShowTotalsRow = true;
        foreach (var c in new[] { "Estancias", "Estancias exentas", "Cuota", "Recargo", "Total", "Cobrado en la web", "Cobrado en metálico" }) tabla.Field(c).TotalsRowFunction = XLTotalsRowFunction.Sum;
        // Los totales de la tabla suman todas las filas: las que no suman (anuladas, sin personas) llevan 0 en estancias e importes.
        ws.Columns().AdjustToContents(1, Math.Min(f, 200));
        ws.SheetView.FreezeRows(1);
    }

    private static void EscribirCifras(IXLWorksheet ws, InformeImpuestoTuristico informe, string razonSocial)
    {
        ws.Cell(1, 1).Value = $"Impuesto sobre las estancias en establecimientos turísticos · modelo 950 · {informe.Semestre.TextoLargo}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Value = $"{razonSocial} · {informe.Semestre.TextoPlazo.ToLowerInvariant()}" + (informe.FechaPresentacion is DateTime fp ? $" · presentado el {fp:dd/MM/yyyy}" : "");
        string[] cab = ["Piso", "Municipio", "Tarifa", "Tarifa general", "Recargo municipal", "Estancias", "Exentas", "Cuota", "Recargo", "Total"];
        for (var c = 0; c < cab.Length; c++) ws.Cell(4, c + 1).Value = cab[c];
        ws.Row(4).Style.Font.Bold = true;
        var f = 4;
        foreach (var x in informe.Cifras950)
        {
            f++;
            var fila = ws.Row(f);
            fila.Cell(1).Value = x.Piso;
            fila.Cell(2).Value = x.Municipio;
            fila.Cell(3).Value = x.TextoTarifa;
            fila.Cell(4).Value = x.TarifaGeneral;
            fila.Cell(5).Value = x.RecargoMunicipal;
            fila.Cell(6).Value = x.Estancias;
            fila.Cell(7).Value = x.EstanciasExentas;
            fila.Cell(8).Value = x.Cuota;
            fila.Cell(9).Value = x.Recargo;
            fila.Cell(10).Value = x.Total;
        }
        f++;
        var total = ws.Row(f);
        total.Cell(1).Value = "Total a ingresar";
        total.Cell(6).Value = informe.Estancias;
        total.Cell(7).Value = informe.EstanciasExentas;
        total.Cell(8).Value = informe.Cuota;
        total.Cell(9).Value = informe.Recargo;
        total.Cell(10).Value = informe.Total;
        total.Style.Font.Bold = true;
        ws.Range(5, 4, f, 5).Style.NumberFormat.Format = FormatoImporte;
        ws.Range(5, 8, f, 10).Style.NumberFormat.Format = FormatoImporte;
        ws.Columns().AdjustToContents();
    }
}
