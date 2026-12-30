using System.Globalization;
using System.IO;
using ClosedXML.Excel;
using ProConta.Contabilidad.Mayor;

namespace ProConta.Informes.Excel;

/// <summary>
/// Libro «Mayor en Excel» para la gestoría (informes/informe-gestoria/mayor-en-excel, maqueta v1 aceptada el 2026-12-30): Portada (sociedad, periodo,
/// sello, índice y controles), Sumas y saldos (todas las subcuentas con saldo anterior, sumas del periodo y saldo final, con filas de grupo y de cuenta
/// plegables y un enlace al mayor de cada subcuenta), Mayor (una sección plegable por subcuenta con saldo acumulado) y Apuntes (los mismos apuntes en la
/// tabla «TablaMayor» con filtros). Los saldos del Mayor y los controles van con fórmulas; Excel recalcula todo al abrir el libro.
/// </summary>
public static class ExportadorMayorExcel
{
    public const string HojaPortada = "Portada", HojaSumas = "Sumas y saldos", HojaMayor = "Mayor", HojaApuntes = "Apuntes";
    public const string NombreTabla = "TablaMayor";
    public const string FormatoImporte = "#,##0.00;[Red]-#,##0.00;\"\"";
    public const string FormatoSaldo = "#,##0.00;[Red]-#,##0.00;0.00";

    /// <summary>Hojas del libro, en orden.</summary>
    public static readonly IReadOnlyList<string> Hojas = [HojaPortada, HojaSumas, HojaMayor, HojaApuntes];

    /// <summary>Columnas de la tabla «TablaMayor» de la hoja «Apuntes».</summary>
    public static readonly IReadOnlyList<string> ColumnasApuntes =
        ["Subcuenta", "Nombre", "Fecha", "Mes", "Asiento", "Concepto", "Documento", "Contrapartida", "Centro de coste", "Debe", "Haber", "Saldo", "Saldo anterior"];

    /// <summary>Columnas de la hoja «Sumas y saldos», desde la B.</summary>
    public static readonly IReadOnlyList<string> ColumnasSumas =
        ["Cuenta", "Nombre", "Nivel", "Saldo anterior", "Debe", "Haber", "Saldo deudor", "Saldo acreedor", "Mayor"];

    /// <summary>Columnas de la hoja «Mayor», desde la B.</summary>
    public static readonly IReadOnlyList<string> ColumnasMayor =
        ["Fecha", "Asiento", "Concepto", "Documento", "Contrapartida", "Centro de coste", "Debe", "Haber", "Saldo"];

    private static readonly XLColor Azul = XLColor.FromHtml("#1F3A5F"), AzulClaro = XLColor.FromHtml("#C9D6E8"), Verde = XLColor.FromHtml("#2A9D8F"),
        Gris = XLColor.FromHtml("#5B6775"), Fondo = XLColor.FromHtml("#F3F6FA"), Total = XLColor.FromHtml("#E8F4F2"), Resultado = XLColor.FromHtml("#DCEBFA"),
        Enlace = XLColor.FromHtml("#1D4ED8"), Rojo = XLColor.FromHtml("#B93A1C"), Ok = XLColor.FromHtml("#18794E");

    private const int FilaCabeceraSumas = 5, FilaCabeceraMayor = 5;

    /// <summary>Texto de la contrapartida: «código nombre» si es una sola cuenta, si no «Varias» o «—».</summary>
    public static string TextoContrapartida(MovimientoMayorCompleto m) =>
        m.NombreContrapartida.Length > 0 ? $"{m.Contrapartida} {m.NombreContrapartida}" : m.Contrapartida;

    /// <summary>Concepto de la fila del saldo anterior: la apertura, o todo lo anterior a «Desde» si el periodo no empieza el 1 de enero.</summary>
    public static string TextoSaldoAnterior(ResultadoMayorCompleto r) =>
        r.Parametros.Desde.Month == 1 && r.Parametros.Desde.Day == 1 ? "Saldo anterior (apertura)" : $"Saldo anterior al {r.Parametros.Desde:dd/MM/yyyy}";

    public static void Exportar(ResultadoMayorCompleto r, string ruta)
    {
        ArgumentNullException.ThrowIfNull(r);
        using var libro = new XLWorkbook();
        foreach (var h in Hojas) libro.Worksheets.Add(h);
        var filasMayor = Mayor(libro, r);
        Sumas(libro, r, filasMayor);
        Apuntes(libro, r);
        Portada(libro, r);
        foreach (var ws in libro.Worksheets)
        {
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
        }
        libro.Worksheet(HojaPortada).SetTabActive();
        libro.CalculateMode = XLCalculateMode.Auto;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(ruta))!);
        libro.SaveAs(ruta);
    }

    // ---------- estilo ----------

    private static void Cabecera(IXLWorksheet ws, string titulo, string subtitulo, int ultimaColumna)
    {
        ws.ShowGridLines = false;
        ws.Column(1).Width = 2;
        ws.Range(2, 2, 3, ultimaColumna).Style.Fill.BackgroundColor = Azul;
        ws.Cell(2, 2).Value = titulo;
        ws.Cell(2, 2).Style.Font.SetBold().Font.SetFontSize(15).Font.SetFontColor(XLColor.White);
        ws.Row(2).Height = 24;
        ws.Cell(3, 2).Value = subtitulo;
        ws.Cell(3, 2).Style.Font.SetFontColor(AzulClaro);
    }

    private static void CabeceraTabla(IXLWorksheet ws, int fila, int desde, IReadOnlyList<string> columnas, params int[] numericas)
    {
        for (var i = 0; i < columnas.Count; i++) ws.Cell(fila, desde + i).Value = columnas[i];
        var r = ws.Range(fila, desde, fila, desde + columnas.Count - 1);
        r.Style.Fill.BackgroundColor = Azul;
        r.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
        foreach (var n in numericas) ws.Cell(fila, n).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    private static void Vinculo(IXLCell c, string texto, string hoja, int fila)
    {
        c.Value = texto;
        c.SetHyperlink(new XLHyperlink($"'{hoja}'!A{fila}"));
        c.Style.Font.SetFontColor(Enlace).Font.SetUnderline(XLFontUnderlineValues.Single);
    }

    private static string Col(int c) => XLHelper.GetColumnLetterFromNumber(c);

    // ---------- Mayor ----------

    /// <summary>Hoja «Mayor»: devuelve la fila de cabecera de la sección de cada subcuenta, para los enlaces de «Sumas y saldos».</summary>
    private static Dictionary<string, int> Mayor(XLWorkbook libro, ResultadoMayorCompleto r)
    {
        var ws = libro.Worksheet(HojaMayor);
        const int ultima = 10; // B..J
        Cabecera(ws, $"Mayor · {r.Ejercicio}", $"{r.RazonSocial} · {r.Descripcion} · una sección por subcuenta, en orden de código; pliégala con el «−» del margen", ultima);
        CabeceraTabla(ws, FilaCabeceraMayor, 2, ColumnasMayor, 3, 8, 9, 10);
        ws.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
        var filas = new Dictionary<string, int>(StringComparer.Ordinal);
        var textoAnterior = TextoSaldoAnterior(r);
        var fila = FilaCabeceraMayor + 1;
        foreach (var s in r.Subcuentas)
        {
            filas[s.Codigo] = fila;
            var cab = ws.Range(fila, 2, fila, ultima);
            cab.Style.Fill.BackgroundColor = Fondo;
            cab.Style.Font.SetBold().Font.SetFontColor(Azul);
            cab.Style.Border.TopBorder = XLBorderStyleValues.Medium;
            cab.Style.Border.TopBorderColor = Azul;
            ws.Cell(fila, 2).Value = $"{s.Codigo}  {s.Nombre}";
            Vinculo(ws.Cell(fila, ultima), "↑ Sumas y saldos", HojaSumas, FilaCabeceraSumas);
            ws.Cell(fila, ultima).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            var primera = ++fila;

            ws.Cell(fila, 2).Value = r.Parametros.Desde.Date;
            ws.Cell(fila, 4).Value = textoAnterior;
            ws.Cell(fila, 10).Value = s.SaldoAnterior;
            ws.Range(fila, 2, fila, ultima).Style.Font.SetItalic().Font.SetFontColor(Gris);
            var filaAnterior = fila++;

            foreach (var m in s.Movimientos)
            {
                ws.Cell(fila, 2).Value = m.Fecha;
                ws.Cell(fila, 3).Value = m.Asiento;
                ws.Cell(fila, 4).Value = m.Concepto;
                ws.Cell(fila, 5).Value = m.Documento ?? "";
                ws.Cell(fila, 6).Value = TextoContrapartida(m);
                ws.Cell(fila, 7).Value = m.CentroCoste;
                if (m.Debe != 0m) ws.Cell(fila, 8).Value = m.Debe;
                if (m.Haber != 0m) ws.Cell(fila, 9).Value = m.Haber;
                ws.Cell(fila, 10).FormulaA1 = $"J{fila - 1}+H{fila}-I{fila}";
                fila++;
            }

            var tot = ws.Range(fila, 2, fila, ultima);
            tot.Style.Fill.BackgroundColor = Total;
            tot.Style.Font.SetBold();
            ws.Cell(fila, 4).Value = $"Total {s.Codigo} · {s.Movimientos.Count} apuntes";
            ws.Cell(fila, 8).FormulaA1 = s.Movimientos.Count == 0 ? "0" : $"SUM(H{filaAnterior + 1}:H{fila - 1})";
            ws.Cell(fila, 9).FormulaA1 = s.Movimientos.Count == 0 ? "0" : $"SUM(I{filaAnterior + 1}:I{fila - 1})";
            ws.Cell(fila, 10).FormulaA1 = $"J{filaAnterior}+H{fila}-I{fila}";
            ws.Rows(primera, fila).Group();
            fila += 2;
        }
        var datos = ws.Range(FilaCabeceraMayor + 1, 2, Math.Max(FilaCabeceraMayor + 1, fila), ultima);
        ws.Range(FilaCabeceraMayor + 1, 2, Math.Max(FilaCabeceraMayor + 1, fila), 2).Style.DateFormat.Format = "dd/MM/yyyy";
        ws.Range(FilaCabeceraMayor + 1, 8, Math.Max(FilaCabeceraMayor + 1, fila), 9).Style.NumberFormat.Format = FormatoImporte;
        ws.Range(FilaCabeceraMayor + 1, 10, Math.Max(FilaCabeceraMayor + 1, fila), 10).Style.NumberFormat.Format = FormatoSaldo;
        datos.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        if (r.Subcuentas.Count == 0) ws.Cell(FilaCabeceraMayor + 1, 2).Value = "No hay apuntes contabilizados entre esas fechas.";
        ws.Column(2).Width = 11;
        ws.Column(3).Width = 8;
        ws.Column(4).Width = 46;
        ws.Column(5).Width = 14;
        ws.Column(6).Width = 34;
        ws.Column(7).Width = 24;
        for (var c = 8; c <= 10; c++) ws.Column(c).Width = 14;
        ws.SheetView.FreezeRows(FilaCabeceraMayor);
        ws.PageSetup.SetRowsToRepeatAtTop(FilaCabeceraMayor, FilaCabeceraMayor);
        return filas;
    }

    // ---------- Sumas y saldos ----------

    private static void Sumas(XLWorkbook libro, ResultadoMayorCompleto r, IReadOnlyDictionary<string, int> filasMayor)
    {
        var ws = libro.Worksheet(HojaSumas);
        const int ultima = 10; // B..J
        Cabecera(ws, $"Sumas y saldos · {r.Ejercicio}", $"{r.RazonSocial} · {r.Descripcion} · el saldo anterior va aparte de las sumas del periodo", ultima);
        CabeceraTabla(ws, FilaCabeceraSumas, 2, ColumnasSumas, 5, 6, 7, 8, 9);
        ws.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
        var fila = FilaCabeceraSumas + 1;

        void Fila(string codigo, string nombre, string nivel, decimal anterior, decimal debe, decimal haber, decimal deudor, decimal acreedor)
        {
            ws.Cell(fila, 2).Value = codigo;
            ws.Cell(fila, 3).Value = nombre;
            ws.Cell(fila, 4).Value = nivel;
            ws.Cell(fila, 5).Value = anterior;
            ws.Cell(fila, 6).Value = debe;
            ws.Cell(fila, 7).Value = haber;
            ws.Cell(fila, 8).Value = deudor;
            ws.Cell(fila, 9).Value = acreedor;
        }

        foreach (var grupo in r.Subcuentas.GroupBy(s => s.Codigo[..1], StringComparer.Ordinal))
        {
            var l = grupo.ToList();
            Fila(grupo.Key, r.NombreAgrupacion(grupo.Key), "Grupo", l.Sum(s => s.SaldoAnterior), l.Sum(s => s.Debe), l.Sum(s => s.Haber),
                l.Sum(s => s.SaldoDeudor), l.Sum(s => s.SaldoAcreedor));
            var rg = ws.Range(fila, 2, fila, ultima);
            rg.Style.Fill.BackgroundColor = Resultado;
            rg.Style.Font.SetBold().Font.SetFontColor(Azul);
            var inicioGrupo = ++fila;
            foreach (var cuenta in l.GroupBy(s => s.Codigo.Length > 3 ? s.Codigo[..3] : s.Codigo, StringComparer.Ordinal))
            {
                var lc = cuenta.ToList();
                var conFila = lc.Count > 1 || lc[0].Codigo != cuenta.Key;
                var inicioCuenta = fila;
                if (conFila)
                {
                    Fila(cuenta.Key, r.NombreAgrupacion(cuenta.Key), "Cuenta", lc.Sum(s => s.SaldoAnterior), lc.Sum(s => s.Debe), lc.Sum(s => s.Haber),
                        lc.Sum(s => s.SaldoDeudor), lc.Sum(s => s.SaldoAcreedor));
                    var rc = ws.Range(fila, 2, fila, ultima);
                    rc.Style.Fill.BackgroundColor = Fondo;
                    rc.Style.Font.SetBold();
                    inicioCuenta = ++fila;
                }
                foreach (var s in lc)
                {
                    Fila(s.Codigo, s.Nombre, "Subcuenta", s.SaldoAnterior, s.Debe, s.Haber, s.SaldoDeudor, s.SaldoAcreedor);
                    ws.Cell(fila, 3).Style.Alignment.Indent = 1;
                    if (filasMayor.TryGetValue(s.Codigo, out var destino)) Vinculo(ws.Cell(fila, 10), "Ver mayor →", HojaMayor, destino);
                    fila++;
                }
                if (conFila) ws.Rows(inicioCuenta, fila - 1).Group();
            }
            ws.Rows(inicioGrupo, fila - 1).Group();
        }
        var ultimaDato = Math.Max(fila - 1, FilaCabeceraSumas + 1);
        var primera = FilaCabeceraSumas + 1;
        foreach (var (nombre, c) in new[] { ("SyS_Cuenta", 2), ("SyS_Nivel", 4), ("SyS_Anterior", 5), ("SyS_Debe", 6), ("SyS_Haber", 7), ("SyS_Deudor", 8), ("SyS_Acreedor", 9) })
            libro.DefinedNames.Add(nombre, ws.Range(primera, c, ultimaDato, c));

        // Total de las subcuentas, con fórmulas sobre la hoja; «Cuadra» si el Debe es igual al Haber y los saldos deudores a los acreedores.
        var tot = fila + 1;
        ws.Cell(tot, 2).Value = "Total";
        ws.Cell(tot, 3).Value = $"{r.Subcuentas.Count} subcuentas";
        for (var c = 5; c <= 9; c++)
            ws.Cell(tot, c).FormulaA1 = $"SUMIFS({Col(c)}{primera}:{Col(c)}{ultimaDato},$D${primera}:$D${ultimaDato},\"Subcuenta\")";
        ws.Cell(tot, 10).FormulaA1 = $"IF(AND(ROUND(F{tot}-G{tot},2)=0,ROUND(H{tot}-I{tot},2)=0),\"Cuadra\",\"Revisar\")";
        var rt = ws.Range(tot, 2, tot, ultima);
        rt.Style.Fill.BackgroundColor = Total;
        rt.Style.Font.SetBold();
        rt.Style.Border.TopBorder = XLBorderStyleValues.Medium;
        ws.Range(primera, 2, tot, 2).Style.NumberFormat.Format = "@";
        ws.Range(primera, 5, tot, 9).Style.NumberFormat.Format = FormatoImporte;
        ws.Column(2).Width = 11;
        ws.Column(3).Width = 44;
        ws.Column(4).Width = 10;
        for (var c = 5; c <= 9; c++) ws.Column(c).Width = 15;
        ws.Column(10).Width = 16;
        ws.SheetView.FreezeRows(FilaCabeceraSumas);
        ws.PageSetup.SetRowsToRepeatAtTop(FilaCabeceraSumas, FilaCabeceraSumas);
    }

    // ---------- Apuntes ----------

    private static void Apuntes(XLWorkbook libro, ResultadoMayorCompleto r)
    {
        var ws = libro.Worksheet(HojaApuntes);
        for (var c = 0; c < ColumnasApuntes.Count; c++) ws.Cell(1, c + 1).Value = ColumnasApuntes[c];
        var textoAnterior = TextoSaldoAnterior(r);
        var fila = 2;
        foreach (var s in r.Subcuentas)
        {
            void Comun(DateTime fecha)
            {
                ws.Cell(fila, 1).Value = s.Codigo;
                ws.Cell(fila, 2).Value = s.Nombre;
                ws.Cell(fila, 3).Value = fecha;
                ws.Cell(fila, 4).Value = fecha.Month;
            }
            if (s.SaldoAnterior != 0m)
            {
                Comun(r.Parametros.Desde.Date);
                ws.Cell(fila, 6).Value = textoAnterior;
                if (s.SaldoAnterior > 0) ws.Cell(fila, 10).Value = s.SaldoAnterior;
                else ws.Cell(fila, 11).Value = -s.SaldoAnterior;
                ws.Cell(fila, 12).Value = s.SaldoAnterior;
                ws.Cell(fila, 13).Value = "Sí";
                fila++;
            }
            foreach (var m in s.Movimientos)
            {
                Comun(m.Fecha);
                ws.Cell(fila, 5).Value = m.Asiento;
                ws.Cell(fila, 6).Value = m.Concepto;
                ws.Cell(fila, 7).Value = m.Documento ?? "";
                ws.Cell(fila, 8).Value = TextoContrapartida(m);
                ws.Cell(fila, 9).Value = m.CentroCoste;
                if (m.Debe != 0m) ws.Cell(fila, 10).Value = m.Debe;
                if (m.Haber != 0m) ws.Cell(fila, 11).Value = m.Haber;
                ws.Cell(fila, 12).Value = m.Saldo;
                ws.Cell(fila, 13).Value = "No";
                fila++;
            }
        }
        var ultima = Math.Max(fila - 1, 2);
        var tabla = ws.Range(1, 1, ultima, ColumnasApuntes.Count).CreateTable(NombreTabla);
        tabla.Theme = XLTableTheme.TableStyleLight9;
        tabla.ShowAutoFilter = true;
        tabla.ShowTotalsRow = true;
        tabla.Field("Subcuenta").TotalsRowLabel = "Total";
        tabla.Field("Debe").TotalsRowFunction = XLTotalsRowFunction.Sum;
        tabla.Field("Haber").TotalsRowFunction = XLTotalsRowFunction.Sum;
        foreach (var (nombre, c) in new[] { ("Apu_Subcuenta", 1), ("Apu_Centro", 9), ("Apu_Debe", 10), ("Apu_Haber", 11), ("Apu_Anterior", 13) })
            libro.DefinedNames.Add(nombre, ws.Range(2, c, ultima, c));
        ws.Column(1).Style.NumberFormat.Format = "@";
        ws.Range(2, 3, ultima, 3).Style.DateFormat.Format = "dd/MM/yyyy";
        ws.Range(2, 10, ultima + 1, 11).Style.NumberFormat.Format = FormatoImporte;
        ws.Range(2, 12, ultima, 12).Style.NumberFormat.Format = FormatoSaldo;
        int[] anchos = [11, 34, 11, 6, 8, 44, 14, 34, 24, 13, 13, 14, 9];
        for (var c = 0; c < anchos.Length; c++) ws.Column(c + 1).Width = anchos[c];
        ws.SheetView.FreezeRows(1);
    }

    // ---------- Portada ----------

    private static void Portada(XLWorkbook libro, ResultadoMayorCompleto r)
    {
        var ws = libro.Worksheet(HojaPortada);
        const int ultima = 5; // B..E
        var sociedad = r.Nif is { } nif ? $"{r.RazonSocial} · {nif}" : r.RazonSocial;
        Cabecera(ws, $"Mayor de todas las subcuentas · ejercicio {r.Ejercicio}", $"{sociedad} · {r.Descripcion}", ultima);
        ws.Range(4, 2, 4, ultima).Style.Fill.BackgroundColor = Azul;
        ws.Cell(4, 2).Value = $"Datos del {r.Generado:dd/MM/yyyy} a las {r.Generado:HH:mm}" +
                              (r.UltimoAsiento is { } u ? $" · último asiento nº {u} del {r.FechaUltimoAsiento:dd/MM/yyyy}" : " · sin asientos en el periodo");
        ws.Cell(4, 2).Style.Font.SetFontColor(AzulClaro);

        void Seccion(int fila, string texto)
        {
            ws.Range(fila, 2, fila, ultima).Style.Fill.BackgroundColor = Verde;
            ws.Cell(fila, 2).Value = texto;
            ws.Cell(fila, 2).Style.Font.SetBold().Font.SetFontColor(XLColor.White);
        }

        Seccion(6, "Contenido");
        var es = CultureInfo.GetCultureInfo("es-ES");
        (string Hoja, string Cuantos, string Texto)[] indice =
        [
            (HojaSumas, $"{r.Subcuentas.Count.ToString("N0", es)} subcuentas", "Saldo anterior, sumas del periodo y saldo final; cada subcuenta enlaza con su mayor."),
            (HojaMayor, $"{r.Subcuentas.Count.ToString("N0", es)} secciones", "Una por subcuenta, plegable, con saldo acumulado."),
            (HojaApuntes, $"{r.NumeroApuntes.ToString("N0", es)} apuntes", "Tabla con filtros para filtrar por subcuenta, mes o centro, o hacer una tabla dinámica."),
        ];
        var fila = 7;
        foreach (var (hoja, cuantos, texto) in indice)
        {
            Vinculo(ws.Cell(fila, 2), hoja, hoja, 1);
            ws.Cell(fila, 3).Value = cuantos;
            ws.Cell(fila, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            ws.Cell(fila, 4).Value = texto;
            ws.Cell(fila, 4).Style.Font.SetFontColor(Gris);
            fila++;
        }

        Seccion(11, "Controles");
        var cab = ws.Range(12, 2, 12, ultima);
        cab.Style.Fill.BackgroundColor = Azul;
        cab.Style.Font.SetBold().Font.SetFontColor(XLColor.White);
        ws.Cell(12, 2).Value = "Control";
        ws.Cell(12, 3).Value = "Valor";
        ws.Cell(12, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        ws.Cell(12, 4).Value = "Estado";
        ws.Cell(12, 5).Value = "Qué hacer si no está OK";

        void Control(int f, string texto, string formula, string? estado, string ayuda, bool importe = true)
        {
            ws.Cell(f, 2).Value = texto;
            ws.Cell(f, 3).FormulaA1 = formula;
            ws.Cell(f, 3).Style.NumberFormat.Format = importe ? FormatoSaldo : "0";
            if (estado is not null) ws.Cell(f, 4).FormulaA1 = estado;
            ws.Cell(f, 5).Value = ayuda;
            ws.Cell(f, 5).Style.Font.SetFontColor(Gris);
        }

        Control(13, "Sumas del Debe (con el saldo anterior)", "SUM(Apu_Debe)", null, "");
        Control(14, "Sumas del Haber (con el saldo anterior)", "SUM(Apu_Haber)", null, "");
        Control(15, "Debe = Haber", "ROUND(C13-C14,2)", "IF(C15=0,\"OK\",\"Revisar\")",
            "Algún asiento no cuadra: búscalo en Contabilidad › Diario y corrígelo.");
        Control(16, "Sumas y saldos frente al mayor (Debe del periodo)", "ROUND(SUMIFS(SyS_Debe,SyS_Nivel,\"Subcuenta\")-SUMIFS(Apu_Debe,Apu_Anterior,\"No\"),2)",
            "IF(C16=0,\"OK\",\"Revisar\")", "Las dos hojas no coinciden: vuelve a generar el libro y, si sigue, pide que se revise en un hilo.");
        ws.Cell(17, 2).Value = "Apuntes de gastos e ingresos (6 y 7) sin centro de coste, sin la regularización";
        ws.Cell(17, 3).Value = r.ApuntesSinCentro;
        ws.Cell(17, 4).FormulaA1 = "IF(C17=0,\"OK\",\"Revisar\")";
        ws.Cell(17, 5).Value = "Filtra en «Apuntes» las subcuentas 6 y 7 con el centro vacío y asígnalo desde el Mayor (Asignar centro de coste…).";
        ws.Cell(17, 5).Style.Font.SetFontColor(Gris);
        var estados = ws.Range(13, 4, 17, 4);
        estados.Style.Font.SetBold();
        estados.AddConditionalFormat().WhenEquals("\"OK\"").Font.SetFontColor(Ok);
        estados.AddConditionalFormat().WhenEquals("\"Revisar\"").Font.SetFontColor(Rojo);

        ws.Cell(19, 2).Value = "Generado por ProContaVF · Informes › Mayor en Excel… · los saldos son deudores en positivo y acreedores en negativo.";
        ws.Cell(19, 2).Style.Font.SetFontColor(Gris);
        ws.Column(2).Width = 62;
        ws.Column(3).Width = 18;
        ws.Column(4).Width = 12;
        ws.Column(5).Width = 70;
    }
}
