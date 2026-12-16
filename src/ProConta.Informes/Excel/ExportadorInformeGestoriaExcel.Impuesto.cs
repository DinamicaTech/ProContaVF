using ClosedXML.Excel;
using ProConta.Contabilidad.Impuestos;

namespace ProConta.Informes.Excel;

/// <summary>
/// Hoja «Impuesto Sociedades» (maqueta validada por el propietario el 2026-12-16): la estimación del Impuesto sobre Sociedades que calcula
/// contabilidad/procesos/impuesto-sociedades en tres columnas (hasta el fin del trimestre, todo lo contabilizado y la estimación de la gestoría).
/// Los datos los pone el programa y la cuenta va con fórmulas; en la tercera columna, las celdas amarillas se pueden cambiar y se recalcula.
/// </summary>
public static partial class ExportadorInformeGestoriaExcel
{
    public const string HojaImpuesto = "Impuesto Sociedades";

    /// <summary>Columnas de la hoja: hasta el corte, todo el ejercicio y la estimación de la gestoría.</summary>
    public const int ColumnaImpuestoCorte = 3, ColumnaImpuestoAnio = 4, ColumnaImpuestoGestoria = 5;

    private static readonly XLColor Amarillo = XLColor.FromHtml("#FFF6CC");

    /// <summary>Filas fijas de «La cuenta»; las de los demás apartados dependen de los datos.</summary>
    private enum FilaIS
    {
        Ingresos = 10, Gastos, Amortizaciones, Resultado, AumentosPermanentes, DisminucionesPermanentes, AumentosTemporales, DisminucionesTemporales, BasesNegativas,
        BaseImponible, Limite, TipoTramo, TipoGeneral, CuotaIntegra, RentaViviendas, PorcentajeBonificacion, Bonificacion, Deducciones, CuotaLiquida,
        Retenciones, PagosFraccionados, ResultadoFinal = 32,
    }

    private static readonly Dictionary<string, string> TitulosAjuste = new(StringComparer.Ordinal)
    {
        ["666"] = "Pérdidas al vender valores", ["669"] = "Otros gastos financieros", ["678"] = "Gastos excepcionales",
        ["760"] = "Dividendos", ["766"] = "Ganancias al vender valores", ["778"] = "Ingresos excepcionales",
    };

    private static void Impuesto(XLWorkbook libro, InformeGestoria inf)
    {
        var ws = libro.Worksheet(HojaImpuesto);
        var e = inf.Impuesto;
        Anchos(ws, [2, 76, 17, 17, 18, 2, 95]);
        if (e is null)
        {
            Cabecera(ws, $"Estimación del Impuesto sobre Sociedades {inf.Ejercicio}", inf.RazonSocial, 7);
            Nota(ws.Cell(5, 2), "El informe se ha generado sin el cálculo del impuesto: vuelve a generarlo desde Informes › Informe para la gestoría.");
            return;
        }
        var ultimo = e.UltimoAsiento is DateTime u ? $" · último asiento del {u:dd/MM/yyyy}, más los que ya haya a 31/12" : "";
        Cabecera(ws, $"Estimación del Impuesto sobre Sociedades {inf.Ejercicio}", $"{inf.RazonSocial} · " +
            (e.Contabilizado is DateTime k ? $"con lo contabilizado en la pantalla Impuesto sobre Sociedades el {k:dd/MM/yyyy}" : "cálculo provisional de ProConta, sin contabilizar") +
            (e.EjercicioTerminado ? "" : ultimo), 7);

        (PropuestaImpuestoSociedades P, DatosImpuestoSociedades D, int Col)[] programa = [(e.AlCorte, e.DatosCorte, ColumnaImpuestoCorte), (e.Anio, e.DatosAnio, ColumnaImpuestoAnio)];
        int[] columnas = [ColumnaImpuestoCorte, ColumnaImpuestoAnio, ColumnaImpuestoGestoria];
        var corte = $"{e.Corte:dd/MM}";
        static string A(int col, FilaIS fila) => $"{XLHelper.GetColumnLetterFromNumber(col)}{(int)fila}";
        static string R(int col, int fila) => $"{XLHelper.GetColumnLetterFromNumber(col)}{fila}";

        void Editable(int fila, string? formato = null)
        {
            var c = ws.Cell(fila, ColumnaImpuestoGestoria);
            c.Style.Fill.SetBackgroundColor(Amarillo).Font.SetFontColor(Enlace).NumberFormat.SetFormat(formato ?? FormatoImporte);
        }
        void Titulos(int fila, string concepto, string c, string d, string g, string nota)
        {
            string[] t = [concepto, c, d, g, "", nota];
            for (var i = 0; i < t.Length; i++) ws.Cell(fila, 2 + i).Value = t[i];
            ws.Range(fila, 2, fila, 7).Style.Fill.SetBackgroundColor(Azul).Font.SetBold().Font.SetFontColor(XLColor.White).Alignment.SetWrapText();
            ws.Range(fila, 3, fila, 5).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        }
        void Texto(int fila, string texto, int sangria = 0, string nota = "", bool gris = false)
        {
            ws.Cell(fila, 2).Value = texto;
            ws.Cell(fila, 2).Style.Alignment.SetIndent(sangria);
            if (gris) ws.Range(fila, 2, fila, 5).Style.Font.SetFontColor(Gris);
            if (nota.Length == 0) return;
            Nota(ws.Cell(fila, 7), nota);
            ws.Cell(fila, 7).Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        }
        void Destacar(int fila, XLColor color) => ws.Range(fila, 2, fila, 5).Style.Fill.SetBackgroundColor(color).Font.SetBold();
        void Dato(int fila, int col, decimal v) { ws.Cell(fila, col).Value = v; Importe(ws.Cell(fila, col)); }

        // ---------- 2 · cuentas que pueden llevar ajuste ----------
        var f = (int)FilaIS.ResultadoFinal + 2;
        Seccion(ws, f++, 2, 7, "2 · Cuentas que pueden llevar ajuste fiscal");
        Titulos(f++, "Subcuenta", $"Saldo al {corte}", "Saldo del año", "Ajuste a aplicar", "Cuándo lleva ajuste · el ajuste se escribe en positivo, también en las cuentas de ingreso");
        List<string> aumentos = [], disminuciones = [];
        var permanentes = e.Anio.Entrada.Ajustes.Where(x => !x.Temporal).ToList();
        var saldos = e.DatosAnio.PosiblesAjustes.Concat(e.DatosCorte.PosiblesAjustes).GroupBy(x => x.Cuenta, StringComparer.Ordinal).Select(g => g.First())
            .OrderBy(x => x.Cuenta, StringComparer.Ordinal).ToList();
        static decimal Saldo(DatosImpuestoSociedades d, string cuenta) => d.PosiblesAjustes.Where(x => x.Cuenta == cuenta).Sum(x => x.Saldo);
        foreach (var grupo in saldos.GroupBy(x => x.Cuenta[..3]))
        {
            var cabecera = f++;
            Texto(cabecera, $"{grupo.Key} · {TitulosAjuste.GetValueOrDefault(grupo.Key, "Otras cuentas a revisar")}", nota: GuiaAjusteImpuesto.Para(grupo.Key).Cuando);
            foreach (var x in grupo)
            {
                Texto(f, $"{x.Cuenta}  {x.Nombre}", 2);
                foreach (var (_, d, col) in programa) Dato(f, col, Saldo(d, x.Cuenta));
                Editable(f);
                // Lo que ya se ajustó en la pantalla, si va en el sentido natural de la cuenta (gasto, aumento; ingreso, disminución).
                var propios = permanentes.Where(a => a.Cuenta == x.Cuenta && a.Aumento == x.EsGasto).ToList();
                if (propios.Count > 0) ws.Cell(f, ColumnaImpuestoGestoria).Value = propios.Sum(a => a.Importe);
                permanentes.RemoveAll(propios.Contains);
                f++;
            }
            foreach (var col in columnas) Formula(ws, cabecera, col, $"SUM({R(col, cabecera + 1)}:{R(col, f - 1)})");
            Destacar(cabecera, Fondo);
            (grupo.First().EsGasto ? aumentos : disminuciones).Add(R(ColumnaImpuestoGestoria, cabecera));
        }
        // Los demás ajustes permanentes: los de la pantalla sin cuenta de la lista y una fila libre de cada sentido.
        foreach (var aumento in new[] { true, false })
        {
            var otros = permanentes.Where(a => a.Aumento == aumento).ToList();
            var texto = aumento ? "Otros aumentos permanentes" : "Otras disminuciones permanentes";
            Texto(f, texto, nota: otros.Count > 0 ? string.Join("; ", otros.Select(a => a.Descripcion.Trim())) : "Para un ajuste que no sale de las cuentas de arriba.");
            Editable(f);
            if (otros.Count > 0) ws.Cell(f, ColumnaImpuestoGestoria).Value = otros.Sum(a => a.Importe);
            (aumento ? aumentos : disminuciones).Add(R(ColumnaImpuestoGestoria, f++));
        }

        // ---------- 3 · retenciones y pagos fraccionados ----------
        Seccion(ws, ++f, 2, 7, "3 · Retenciones y pagos fraccionados (473)");
        Titulos(++f, "Subcuenta", $"Hasta el {corte}", "Todo el año", "A deducir", "Observaciones");
        var pagos = e.CuentasPagosFraccionados.ToHashSet(StringComparer.Ordinal);
        var retenciones = e.Anio.Retenciones.Concat(e.AlCorte.Retenciones).GroupBy(r => r.Cuenta, StringComparer.Ordinal).Select(g => g.First())
            .OrderBy(r => pagos.Contains(r.Cuenta)).ThenBy(r => r.Cuenta, StringComparer.Ordinal).ToList();
        var primera = ++f;
        foreach (var r in retenciones)
        {
            var notas = new List<string>();
            if (EstimacionImpuestoSociedades.SaldoAnterior(e.DatosAnio, r.Cuenta) is var anterior && anterior != 0m)
                notas.Add($"Incluye {CalculoImpuestoSociedades.Euros(anterior)} que vienen del asiento de apertura (saldo de {inf.Ejercicio - 1}).");
            if (e.Anio.Retenciones.FirstOrDefault(x => x.Cuenta == r.Cuenta) is { } a && a.Deducido != a.Saldo)
                notas.Add($"El saldo de la cuenta es {CalculoImpuestoSociedades.Euros(a.Saldo)}.");
            if (pagos.Contains(r.Cuenta)) notas.Add("Pagos fraccionados (modelo 202).");
            Texto(f, $"{r.Cuenta}  {r.Nombre}", 2, string.Join(" ", notas));
            foreach (var (p, _, col) in programa) Dato(f, col, p.Retenciones.Where(x => x.Cuenta == r.Cuenta).Sum(x => x.Deducido));
            Editable(f);
            ws.Cell(f, ColumnaImpuestoGestoria).FormulaA1 = R(ColumnaImpuestoAnio, f);
            f++;
        }
        var totalRet = f;
        Texto(totalRet, "Total", nota: e.Anio.TotalAeat is null ? $"Sin los datos fiscales de Hacienda de {inf.Ejercicio} se propone lo contabilizado." : "Con los datos fiscales de Hacienda importados en ProConta.");
        Destacar(totalRet, Total);
        var sinPagos = retenciones.Count(r => !pagos.Contains(r.Cuenta));
        string SumaRet(int col, int desde, int cuantas) => cuantas == 0 ? "0" : $"SUM({R(col, desde)}:{R(col, desde + cuantas - 1)})";
        foreach (var col in columnas) Formula(ws, totalRet, col, SumaRet(col, primera, retenciones.Count));

        // ---------- 4 · renta de las viviendas ----------
        f = totalRet + 2;
        Seccion(ws, f++, 2, 7, "4 · Renta de las viviendas (art. 49.2 LIS)");
        Titulos(f++, "Concepto", $"Hasta el {corte}", "Todo el año", "", "De dónde sale");
        var viv = f;
        Texto(viv, "Ingresos de los pisos", nota: e.DatosAnio.HayActividadBonificada ? "Centros cuya actividad tiene la bonificación."
            : "Ninguna actividad tiene marcada la bonificación: se marca en Contabilidad e IVA › Actividades (IVA).");
        Texto(viv + 1, "− Gastos propios de los pisos", nota: "Con sus amortizaciones, que se contabilizan a 31/12.");
        Texto(viv + 2, "Gastos generales de la sociedad", 2, "Sin centro o de la actividad general.", gris: true);
        Texto(viv + 3, "Ingresos ordinarios de los pisos (70 a 75)", 2, gris: true);
        Texto(viv + 4, "Ingresos ordinarios de toda la sociedad (70 a 75)", 2, gris: true);
        Texto(viv + 5, "− Parte de los gastos generales", nota: "En proporción a los ingresos ordinarios de los pisos sobre los de toda la sociedad.");
        Texto(viv + 6, "Renta de las viviendas");
        Destacar(viv + 6, Total);
        foreach (var (_, d, col) in programa)
        {
            var v = d.Viviendas;
            decimal[] datosViv = [v?.Ingresos ?? 0m, v?.GastosDirectos ?? 0m, v?.GastosIndirectos ?? 0m, v?.IngresosOrdinariosViviendas ?? 0m, v?.IngresosOrdinariosTotales ?? 0m];
            for (var i = 0; i < datosViv.Length; i++) Dato(viv + i, col, datosViv[i]);
            Formula(ws, viv + 5, col, $"IF({R(col, viv + 4)}<=0,0,ROUND({R(col, viv + 2)}*{R(col, viv + 3)}/{R(col, viv + 4)},2))");
            Formula(ws, viv + 6, col, $"{R(col, viv)}-{R(col, viv + 1)}-{R(col, viv + 5)}");
        }

        // ---------- 5 · avisos ----------
        f = viv + 8;
        Seccion(ws, f, 2, 7, "5 · Avisos del cálculo (con todo lo contabilizado)");
        foreach (var aviso in e.Anio.Avisos.DefaultIfEmpty("Sin avisos."))
        {
            f++;
            ws.Cell(f, 2).Value = aviso;
            ws.Range(f, 2, f, 7).Merge().Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            // Excel no ajusta solo el alto de las celdas combinadas.
            ws.Row(f).Height = 15 * (1 + aviso.Length / 190);
        }

        // ---------- 1 · la cuenta ----------
        Titulos(8, "Concepto", $"Hasta el {e.Corte:dd/MM/yyyy}", "Todo lo contabilizado", "Estimación de la gestoría", "De dónde sale · las celdas amarillas se pueden cambiar");
        Seccion(ws, 9, 2, 7, "1 · La cuenta");
        void Linea(FilaIS fila, string texto, int sangria = 0, string nota = "", bool gris = false) => Texto((int)fila, texto, sangria, nota, gris);
        Linea(FilaIS.Ingresos, "Ingresos (grupo 7)", nota: "Primera columna: la misma fecha que las hojas «PyG» y «Situación». Segunda: todo el ejercicio, igual que la pantalla Impuesto sobre Sociedades.");
        Linea(FilaIS.Gastos, "Gastos (grupo 6, sin las cuentas del impuesto)");
        Linea(FilaIS.Amortizaciones, "de ellos, amortizaciones (68)", 2, "Se contabilizan a 31/12: hasta entonces la primera columna no las lleva y su base sale más alta de lo que le toca.", gris: true);
        Linea(FilaIS.Resultado, "Resultado contable antes de impuestos");
        Linea(FilaIS.AumentosPermanentes, "+ Aumentos permanentes", 2, "En la estimación, los ajustes del apartado 2 en cuentas de gasto.");
        Linea(FilaIS.DisminucionesPermanentes, "− Disminuciones permanentes", 2, "En la estimación, los ajustes del apartado 2 en cuentas de ingreso.");
        Linea(FilaIS.AumentosTemporales, "+ Aumentos temporales", 2);
        Linea(FilaIS.DisminucionesTemporales, "− Disminuciones temporales", 2);
        Linea(FilaIS.BasesNegativas, "− Bases negativas de años anteriores", 2, "Las que queden por compensar según Hacienda.");
        Linea(FilaIS.BaseImponible, "Base imponible");
        Linea(FilaIS.Limite, "Límite del tramo reducido", 2, "De Configuración › Parámetros y tablas › Ejercicios.", gris: true);
        Linea(FilaIS.TipoTramo, "Tipo hasta el límite", 2, gris: true);
        Linea(FilaIS.TipoGeneral, "Tipo general (resto de la base)", 2, gris: true);
        Linea(FilaIS.CuotaIntegra, "Cuota íntegra");
        Linea(FilaIS.RentaViviendas, "Renta de viviendas a aplicar", 2, "La calculada en el apartado 4.", gris: true);
        Linea(FilaIS.PorcentajeBonificacion, "Bonificación por alquiler de viviendas (%)", 2, gris: true);
        Linea(FilaIS.Bonificacion, "− Bonificación por alquiler de viviendas", nota: "Cuota íntegra × parte de la base que viene de las viviendas × porcentaje.");
        Linea(FilaIS.Deducciones, "− Deducciones");
        Linea(FilaIS.CuotaLiquida, "Cuota líquida (impuesto del año)");
        Linea(FilaIS.Retenciones, "− Retenciones soportadas", nota: "Apartado 3.");
        Linea(FilaIS.PagosFraccionados, "− Pagos fraccionados (modelo 202)", nota: "Apartado 3.");
        Linea(FilaIS.ResultadoFinal, "Resultado: a ingresar (+) / a devolver (−)", nota: e.EjercicioTerminado ? "" : "Estimación: cambiará con lo que falte por contabilizar hasta fin de año.");
        void Cuenta(FilaIS fila, int col, string formula, string formato = FormatoImporte)
        {
            var c = ws.Cell((int)fila, col);
            c.FormulaA1 = formula;
            c.Style.NumberFormat.Format = formato;
        }
        const string tipo = "0.00%", sinInformar = "sin informar";
        foreach (var (p, d, col) in programa)
        {
            Dato((int)FilaIS.Ingresos, col, d.Ingresos ?? d.ResultadoContable);
            Dato((int)FilaIS.Gastos, col, d.Gastos ?? 0m);
            Dato((int)FilaIS.Amortizaciones, col, d.Amortizaciones);
            Dato((int)FilaIS.AumentosPermanentes, col, p.AumentosPermanentes);
            Dato((int)FilaIS.DisminucionesPermanentes, col, p.DisminucionesPermanentes);
            Dato((int)FilaIS.AumentosTemporales, col, p.AumentosTemporales);
            Dato((int)FilaIS.DisminucionesTemporales, col, p.DisminucionesTemporales);
            Dato((int)FilaIS.BasesNegativas, col, p.BasesNegativas);
            Dato((int)FilaIS.Deducciones, col, p.Deducciones);
            foreach (var (fila, valor, formato) in new[] { (FilaIS.Limite, d.Parametros.LimiteTramo, FormatoImporte), (FilaIS.TipoTramo, d.Parametros.TipoTramo, tipo),
                         (FilaIS.TipoGeneral, (decimal?)d.Parametros.TipoGeneral, tipo), (FilaIS.PorcentajeBonificacion, (decimal?)d.Parametros.Bonificacion, tipo) })
            {
                var c = ws.Cell((int)fila, col);
                if (valor is decimal v) c.Value = v; else c.Value = sinInformar;
                c.Style.NumberFormat.Format = formato;
                c.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                if (valor is null) c.Style.Font.SetFontColor(Rojo);
            }
            if (p.RentaViviendas == p.RentaViviendasCalculada) Cuenta(FilaIS.RentaViviendas, col, R(col, viv + 6));
            else Dato((int)FilaIS.RentaViviendas, col, p.RentaViviendas);
        }
        if (!e.DatosAnio.Parametros.TieneTramo)
        {
            Nota(ws.Cell((int)FilaIS.TipoTramo, 7), $"Sin tramo reducido completo en el ejercicio {inf.Ejercicio}: toda la base va al tipo general.");
            ws.Cell((int)FilaIS.TipoTramo, 7).Style.Font.SetFontColor(Rojo);
        }

        // Estimación de la gestoría: parte de lo del programa; lo amarillo se puede cambiar.
        const int g5 = ColumnaImpuestoGestoria;
        foreach (var fila in new[] { FilaIS.Ingresos, FilaIS.Gastos, FilaIS.Amortizaciones }) Cuenta(fila, g5, A(ColumnaImpuestoAnio, fila));
        Cuenta(FilaIS.AumentosPermanentes, g5, string.Join("+", aumentos));
        Cuenta(FilaIS.DisminucionesPermanentes, g5, string.Join("+", disminuciones));
        foreach (var fila in new[] { FilaIS.AumentosTemporales, FilaIS.DisminucionesTemporales, FilaIS.BasesNegativas, FilaIS.Limite, FilaIS.TipoTramo, FilaIS.TipoGeneral,
                     FilaIS.RentaViviendas, FilaIS.PorcentajeBonificacion, FilaIS.Deducciones })
        {
            Editable((int)fila, fila is FilaIS.TipoTramo or FilaIS.TipoGeneral or FilaIS.PorcentajeBonificacion ? tipo : null);
            // Sin límite o sin tipo en el ejercicio, la celda queda vacía para escribirlo.
            if (ws.Cell((int)fila, ColumnaImpuestoAnio).Value.IsText) continue;
            ws.Cell((int)fila, g5).FormulaA1 = A(ColumnaImpuestoAnio, fila);
        }

        foreach (var col in columnas)
        {
            string X(FilaIS fila) => A(col, fila);
            var p = col == ColumnaImpuestoCorte ? e.AlCorte : e.Anio;
            var delPrograma = col != g5;
            Cuenta(FilaIS.Resultado, col, $"{X(FilaIS.Ingresos)}-{X(FilaIS.Gastos)}");
            Cuenta(FilaIS.BaseImponible, col, $"{X(FilaIS.Resultado)}+{X(FilaIS.AumentosPermanentes)}-{X(FilaIS.DisminucionesPermanentes)}+{X(FilaIS.AumentosTemporales)}-" +
                $"{X(FilaIS.DisminucionesTemporales)}-{X(FilaIS.BasesNegativas)}");
            Cuenta(FilaIS.CuotaIntegra, col, $"IF({X(FilaIS.BaseImponible)}<=0,0,IF(AND(ISNUMBER({X(FilaIS.Limite)}),ISNUMBER({X(FilaIS.TipoTramo)})),ROUND(MIN({X(FilaIS.BaseImponible)}," +
                $"{X(FilaIS.Limite)})*{X(FilaIS.TipoTramo)},2)+ROUND(MAX(0,{X(FilaIS.BaseImponible)}-{X(FilaIS.Limite)})*{X(FilaIS.TipoGeneral)},2)," +
                $"ROUND({X(FilaIS.BaseImponible)}*{X(FilaIS.TipoGeneral)},2)))");
            // Lo fijado a mano en la pantalla manda en las columnas del programa.
            if (delPrograma && p.Bonificaciones != p.BonificacionPropuesta) Dato((int)FilaIS.Bonificacion, col, p.Bonificaciones);
            else
                Cuenta(FilaIS.Bonificacion, col, $"IF(OR({X(FilaIS.BaseImponible)}<=0,{X(FilaIS.RentaViviendas)}<=0),0,ROUND({X(FilaIS.CuotaIntegra)}*MIN(1,{X(FilaIS.RentaViviendas)}/" +
                    $"{X(FilaIS.BaseImponible)})*{X(FilaIS.PorcentajeBonificacion)},2))");
            if (delPrograma && p.CuotaFijada) Dato((int)FilaIS.CuotaLiquida, col, p.CuotaLiquida);
            else Cuenta(FilaIS.CuotaLiquida, col, $"MAX(0,{X(FilaIS.CuotaIntegra)}-{X(FilaIS.Bonificacion)}-{X(FilaIS.Deducciones)})");
            Cuenta(FilaIS.Retenciones, col, SumaRet(col, primera, sinPagos));
            Cuenta(FilaIS.PagosFraccionados, col, SumaRet(col, primera + sinPagos, retenciones.Count - sinPagos));
            Cuenta(FilaIS.ResultadoFinal, col, $"{X(FilaIS.CuotaLiquida)}-{X(FilaIS.Retenciones)}-{X(FilaIS.PagosFraccionados)}");
        }
        foreach (var fila in new[] { FilaIS.Resultado, FilaIS.BaseImponible, FilaIS.CuotaLiquida }) Destacar((int)fila, Total);
        Destacar((int)FilaIS.ResultadoFinal, Resultado);

        // ---------- cifras clave (todo lo contabilizado) ----------
        (int Col, string Etiqueta, bool EsFormula, string Valor)[] cifras =
        [
            (2, "Resultado contable", false, A(ColumnaImpuestoAnio, FilaIS.Resultado)), (3, "Cuota líquida", false, A(ColumnaImpuestoAnio, FilaIS.CuotaLiquida)),
            (5, "Ya adelantado", false, R(ColumnaImpuestoAnio, totalRet)),
            (7, $"IF({A(ColumnaImpuestoAnio, FilaIS.ResultadoFinal)}>=0,\"A ingresar, con lo contabilizado\",\"A devolver, con lo contabilizado\")", true,
                $"ABS({A(ColumnaImpuestoAnio, FilaIS.ResultadoFinal)})"),
        ];
        ws.Range(5, 2, 6, 7).Style.Fill.SetBackgroundColor(Fondo);
        ws.Range(6, 3, 6, 4).Merge();
        foreach (var (col, etiqueta, esFormula, valor) in cifras)
        {
            if (esFormula) ws.Cell(5, col).FormulaA1 = etiqueta; else ws.Cell(5, col).Value = etiqueta;
            ws.Cell(5, col).Style.Font.SetFontColor(Gris).Font.SetFontSize(9);
            ws.Cell(6, col).FormulaA1 = valor;
            ws.Cell(6, col).Style.NumberFormat.Format = FormatoEuros;
            ws.Cell(6, col).Style.Font.SetBold().Font.SetFontSize(16).Font.SetFontColor(Azul).Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);
        }
        ws.Range(9, 2, viv + 6, 7).Style.Alignment.SetVertical(XLAlignmentVerticalValues.Center);
        ws.SheetView.FreezeRows(8);
    }
}
