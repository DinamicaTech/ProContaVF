using System.Globalization;

namespace ProConta.Contabilidad.Iva;

/// <summary>
/// Un bien del libro registro de bienes de inversión (contabilidad/procesos/regularizacion-bienes-inversion): la compra copiada del libro de
/// IVA soportado, si es un inmueble (10 años) o no (5), el año de inicio de uso y la prorrata con la que se dedujo su IVA ese año
/// (<see cref="PorcentajeInicial"/>, en porcentaje: 14 = 14 %). <see cref="EsBienInversion"/> falso: el operador la marcó como «no es bien
/// de inversión» con <see cref="Motivo"/> y no se regulariza.
/// </summary>
public sealed record BienInversion(
    int Id, DateTime FechaCompra, string Proveedor, string? NumeroFactura, string? Cuenta, int? IdCentroCoste, string Descripcion, int? IdActivo,
    bool EsInmueble, int AnoInicioUso, decimal Base, decimal Cuota, decimal PorcentajeInicial, bool EsBienInversion, string? Motivo,
    DateTime? FechaTransmision = null)
{
    /// <summary>Asiento de la compra (para abrirlo desde el libro).</summary>
    public int? IdAsientoCompra { get; init; }

    /// <summary>
    /// Cómo salió del libro (venta-bien-inversion, esquema 97): venta sujeta, exenta o baja sin venta. Null con <see cref="FechaTransmision"/>: la
    /// salida sin venta que puso la baja de su activo.
    /// </summary>
    public TipoTransmisionBienInversion? Transmision { get; init; }

    /// <summary>Años del periodo de regularización: 10 los inmuebles y 5 los demás (art. 107 LIVA).</summary>
    public int Anos => EsInmueble ? 10 : 5;

    /// <summary>Año de compra (el de la fecha de la factura).</summary>
    public int AnoCompra => FechaCompra.Year;

    /// <summary>
    /// Primer año que se regulariza: el siguiente al de compra si empezó a usarse ese año (se dedujo con su prorrata), o el de inicio de uso si
    /// es posterior (art. 107 LIVA: entonces se regularizan los 5 o 10 años desde él).
    /// </summary>
    public int PrimerAnoRegularizable => AnoInicioUso > AnoCompra ? AnoInicioUso : AnoInicioUso + 1;

    /// <summary>Último año del periodo de regularización.</summary>
    public int UltimoAno => AnoInicioUso + Anos - 1;

    /// <summary>Salió del libro (vendido o dado de baja) en ese año o antes: ya no se regulariza ese año.</summary>
    public bool TransmitidoEn(int ejercicio) => FechaTransmision is DateTime t && t.Year <= ejercicio;

    /// <summary>IVA que se dedujo el año de compra: Redondear(cuota × % inicial, 2).</summary>
    public decimal Deducido => Calculo303.Redondear(Cuota * PorcentajeInicial / 100m);
}

/// <summary>En qué situación está un bien en un ejercicio.</summary>
public enum EstadoBienInversion
{
    /// <summary>El operador la marcó como «no es bien de inversión».</summary>
    NoEsBien,
    /// <summary>El ejercicio es anterior a su periodo o ya terminó.</summary>
    FueraDePeriodo,
    /// <summary>Se vendió o se dio de baja ese año o antes: la venta lleva su regularización única y ya no tiene regularización anual.</summary>
    Transmitido,
    /// <summary>Es el año de compra: se deduce con su prorrata y no se regulariza.</summary>
    AnoDeCompra,
    /// <summary>El ejercicio aún no tiene la prorrata definitiva: no se puede calcular.</summary>
    SinDefinitiva,
    /// <summary>La definitiva se aparta 10 puntos o menos del % inicial: no se regulariza.</summary>
    SinRegularizar,
    /// <summary>Se aparta más de 10 puntos: se regulariza.</summary>
    Regulariza,
}

/// <summary>
/// Regularización de un bien en un ejercicio: el año del periodo (1 = el de inicio de uso), la definitiva del ejercicio (en porcentaje), la
/// diferencia en puntos con el % inicial y el importe (positivo a favor, negativo en contra; 0 si no se regulariza).
/// </summary>
public sealed record RegularizacionBien(BienInversion Bien, int Ejercicio, int AnoDelPeriodo, decimal? Definitiva, decimal? Puntos, decimal Importe, EstadoBienInversion Estado)
{
    public bool EnPeriodo => Estado is EstadoBienInversion.AnoDeCompra or EstadoBienInversion.SinDefinitiva or EstadoBienInversion.SinRegularizar or EstadoBienInversion.Regulariza;
}

/// <summary>
/// Regularización única de la venta (o baja) de un bien dentro de su periodo (art. 110 LIVA): la fecha, cómo salió, los años que quedan, el
/// porcentaje que se toma (100 o 0) y el importe (positivo a favor, negativo en contra).
/// </summary>
public sealed record RegularizacionVenta(BienInversion Bien, DateTime Fecha, TipoTransmisionBienInversion Tipo, int AnosQueQuedan, decimal Porcentaje, decimal Importe)
{
    /// <summary>Trimestre de la venta: el del 303 que la declara en la casilla 43.</summary>
    public int Trimestre => (Fecha.Month - 1) / 3 + 1;
}

/// <summary>
/// Regularización anual del IVA de los bienes de inversión por la prorrata (arts. 107 a 109 LIVA), sin BD:
/// <list type="bullet">
/// <item>Solo entran los bienes de inversión (de 3.005,06 € o más de base, art. 108) de actividades en prorrata; los que el operador marca
/// como «no es bien de inversión» se quedan en el libro con su motivo y no se regularizan.</item>
/// <item>Periodo: el año de inicio de uso y los 4 siguientes, o los 9 siguientes si es un inmueble. Si es el de compra, no se regulariza: se
/// dedujo con su prorrata. Si empezó a usarse un año posterior, se regularizan los 5 o 10 (art. 107).</item>
/// <item>Venta o baja dentro del periodo (art. 110, <see cref="CalcularVenta"/>): regularización única de los años que quedan, y desde ese año
/// el bien ya no tiene regularización anual.</item>
/// <item>Cada año del periodo: si la prorrata definitiva del año se aparta más de 10 puntos del % inicial, regularización =
/// Redondear((cuota × definitiva − deducido el año de compra) / 5 o 10, 2), positiva a favor y negativa en contra. Con 10 puntos o menos, 0.</item>
/// <item>Asiento del 31/12 (<see cref="Lineas"/>): por cada bien que regulariza, la cuenta de ajustes positivos (6391) al Haber si es a favor o la
/// de ajustes negativos (6341) al Debe si es en contra, con el centro de coste de la compra, sumadas por centro y cuenta; y la cuenta de
/// regularización de la prorrata (4729) por la diferencia. La liquidación del 4T salda la 4729 y el 303 del 4T lo declara en la casilla 43.</item>
/// </list>
/// </summary>
public static class CalculoBienesInversion
{
    /// <summary>Base mínima de un bien de inversión a efectos del IVA (art. 108 LIVA).</summary>
    public const decimal ImporteMinimo = 3005.06m;

    /// <summary>Puntos que tiene que separarse la definitiva del % inicial para regularizar: más de 10 (art. 107 LIVA).</summary>
    public const decimal Margen = 10m;

    /// <summary>Código del proceso del lote del asiento del 31/12 (motor de la liquidación del IVA, clave el ejercicio).</summary>
    public const string CodigoProceso = "REGULARIZACION_BIENES_INVERSION";

    /// <summary>Código del proceso del lote del asiento de la venta de un bien (motor de la liquidación del IVA, clave el bien).</summary>
    public const string CodigoProcesoVenta = "VENTA_BIEN_INVERSION";

    public static DateTime FechaAsiento(int ejercicio) => new(ejercicio, 12, 31);

    public static string Descripcion(int ejercicio) => $"Regularización de los bienes de inversión {ejercicio}";

    /// <param name="definitiva">Prorrata definitiva del ejercicio en porcentaje (20 = 20 %); null si aún no está fijada.</param>
    public static RegularizacionBien Calcular(BienInversion b, int ejercicio, decimal? definitiva)
    {
        var ano = ejercicio - b.AnoInicioUso + 1;
        if (!b.EsBienInversion) return new(b, ejercicio, ano, definitiva, null, 0m, EstadoBienInversion.NoEsBien);
        if (b.TransmitidoEn(ejercicio)) return new(b, ejercicio, ano, definitiva, null, 0m, EstadoBienInversion.Transmitido);
        if (ejercicio == b.AnoCompra) return new(b, ejercicio, ano, b.PorcentajeInicial, 0m, 0m, EstadoBienInversion.AnoDeCompra);
        if (ejercicio < b.PrimerAnoRegularizable || ejercicio > b.UltimoAno)
            return new(b, ejercicio, ano, definitiva, null, 0m, EstadoBienInversion.FueraDePeriodo);
        if (definitiva is not decimal d) return new(b, ejercicio, ano, null, null, 0m, EstadoBienInversion.SinDefinitiva);
        var puntos = d - b.PorcentajeInicial;
        if (Math.Abs(puntos) <= Margen) return new(b, ejercicio, ano, d, puntos, 0m, EstadoBienInversion.SinRegularizar);
        var importe = Calculo303.Redondear((b.Cuota * d / 100m - b.Deducido) / b.Anos);
        return new(b, ejercicio, ano, d, puntos, importe, importe == 0m ? EstadoBienInversion.SinRegularizar : EstadoBienInversion.Regulariza);
    }

    /// <summary>
    /// Regularización única de la venta o baja de un bien dentro de su periodo (art. 110 LIVA): con una venta sujeta y no exenta se toma un 100 %
    /// y con una exenta un 0 %, por los años regularizables del periodo desde el de la venta, incluido, hasta el último:
    /// Redondear((cuota × 100 % o 0 % − deducido el año de compra) × años que quedan / 5 o 10, 2). Sin la regla de los 10 puntos. Una baja sin
    /// venta no regulariza (0 años). Una venta después del último año del periodo tampoco.
    /// </summary>
    public static RegularizacionVenta CalcularVenta(BienInversion b, DateTime fecha, TipoTransmisionBienInversion tipo)
    {
        if (tipo == TipoTransmisionBienInversion.SinVenta || !b.EsBienInversion) return new(b, fecha.Date, tipo, 0, 0m, 0m);
        var desde = Math.Max(fecha.Year, b.PrimerAnoRegularizable);
        var anos = Math.Max(0, b.UltimoAno - desde + 1);
        var porcentaje = tipo == TipoTransmisionBienInversion.VentaSujeta ? 100m : 0m;
        var importe = anos == 0 ? 0m : Calculo303.Redondear((b.Cuota * porcentaje / 100m - b.Deducido) * anos / b.Anos);
        return new(b, fecha.Date, tipo, anos, porcentaje, importe);
    }

    /// <summary>
    /// Asiento de la venta, en su fecha: a favor, la 472 en la que se dedujo la compra al Debe y la cuenta de ajustes positivos (6391) al Haber; en
    /// contra, la de ajustes negativos (6341) al Debe y la 472 al Haber. Las 6391/6341 llevan el centro de coste de la compra. Vacío si no hay importe.
    /// </summary>
    public static IReadOnlyList<LineaRegularizacionProrrata> LineasVenta(RegularizacionVenta r, string cuentaIva, CuentasRegularizacionProrrata cuentas, string? nombreCentro = null)
    {
        if (r.Importe == 0m) return [];
        var concepto = DescripcionVenta(r.Bien);
        var centro = r.Bien.IdCentroCoste;
        return r.Importe > 0m
            ? [new(cuentaIva, r.Importe, 0m, concepto), new(cuentas.AjustesPositivos, 0m, r.Importe, concepto, centro, nombreCentro)]
            : [new(cuentas.AjustesNegativos, -r.Importe, 0m, concepto, centro, nombreCentro), new(cuentaIva, 0m, -r.Importe, concepto)];
    }

    public static string DescripcionVenta(BienInversion b)
    {
        var texto = $"Regularización del IVA por la venta de {b.Descripcion}";
        return texto.Length <= 255 ? texto : texto[..255];
    }

    /// <summary>Texto para las notas del asiento de la venta.</summary>
    public static string NotasVenta(RegularizacionVenta r)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var texto = $"Art. 110 LIVA: venta {(r.Tipo == TipoTransmisionBienInversion.VentaSujeta ? "sujeta y no exenta (100 %)" : "exenta (0 %)")} el {r.Fecha:dd/MM/yyyy}. " +
                    $"({r.Bien.Cuota.ToString("#,##0.00", es)} × {r.Porcentaje.ToString("0", es)} % − {r.Bien.Deducido.ToString("#,##0.00", es)}) × {r.AnosQueQuedan} / {r.Bien.Anos} = " +
                    $"{r.Importe.ToString("#,##0.00", es)} €.";
        return texto.Length <= 255 ? texto : texto[..255];
    }

    /// <summary>Asiento del 31/12 con lo que regulariza cada bien. Vacío si nada regulariza.</summary>
    public static IReadOnlyList<LineaRegularizacionProrrata> Lineas(int ejercicio, IEnumerable<RegularizacionBien> regularizaciones, CuentasRegularizacionProrrata cuentas,
        IReadOnlyDictionary<int, string>? nombresCentros = null)
    {
        var con = regularizaciones.Where(r => r.Estado == EstadoBienInversion.Regulariza && r.Importe != 0m).ToList();
        if (con.Count == 0) return [];
        string? Nombre(int? centro) => centro is int c && nombresCentros is not null && nombresCentros.TryGetValue(c, out var n) ? n : null;
        var concepto = Descripcion(ejercicio);
        var lineas = new List<LineaRegularizacionProrrata>();
        var total = con.Sum(r => r.Importe);
        if (total > 0m) lineas.Add(new(cuentas.Regularizacion, total, 0m, concepto));
        foreach (var g in con.Where(r => r.Importe < 0m).GroupBy(r => r.Bien.IdCentroCoste).OrderBy(g => g.Key ?? int.MaxValue))
            lineas.Add(new(cuentas.AjustesNegativos, -g.Sum(r => r.Importe), 0m, concepto, g.Key, Nombre(g.Key)));
        foreach (var g in con.Where(r => r.Importe > 0m).GroupBy(r => r.Bien.IdCentroCoste).OrderBy(g => g.Key ?? int.MaxValue))
            lineas.Add(new(cuentas.AjustesPositivos, 0m, g.Sum(r => r.Importe), concepto, g.Key, Nombre(g.Key)));
        if (total < 0m) lineas.Add(new(cuentas.Regularizacion, 0m, -total, concepto));
        return lineas;
    }

    /// <summary>Texto para las notas del asiento: la definitiva y lo regularizado de cada bien.</summary>
    public static string Notas(decimal definitiva, IEnumerable<RegularizacionBien> regularizaciones)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var partes = regularizaciones.Where(r => r.Estado == EstadoBienInversion.Regulariza)
            .Select(r => $"{r.Bien.Descripcion} ({r.Bien.PorcentajeInicial.ToString("0.##", es)} % → {definitiva.ToString("0.##", es)} %): {r.Importe.ToString("#,##0.00", es)} €");
        var texto = $"Prorrata definitiva {definitiva.ToString("0.##", es)} %. " + string.Join("; ", partes) + ".";
        return texto.Length <= 255 ? texto : texto[..255];
    }
}
