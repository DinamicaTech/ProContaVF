using System.Globalization;
using ProConta.Contabilidad.Amortizacion;
using ProConta.Contabilidad.Iva;

namespace ProConta.Activos.Baja;

/// <summary>Un apunte en firme del ejercicio en una subcuenta del activo (apertura incluida; sin regularización ni cierre).</summary>
public sealed record MovimientoBaja(string Cuenta, DateTime Fecha, decimal Debe, decimal Haber);

/// <summary>
/// Una factura de venta (no borrador) con alguna línea del activo: la base y la cuota de esas líneas y la cuenta de la primera, que es la que el
/// asiento de baja salda por el precio (activos 2026-12-02, P1 a).
/// </summary>
public sealed record FacturaVentaActivo(int IdFactura, string Numero, DateTime? Fecha, string Cliente, decimal Base, decimal Cuota, string? Cuenta)
{
    public string Texto => $"{Numero} · {(Fecha is DateTime f ? f.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "sin fecha")} · {Cliente} · " +
                           $"{Base.ToString("#,##0.00", CultureInfo.GetCultureInfo("es-ES"))} € de base";
}

/// <summary>
/// Lo que hace falta para proponer la baja de un activo, leído una vez: el activo, su plan, sus subcuentas en el ejercicio de trabajo con sus
/// apuntes, las facturas de venta con una línea suya, los bienes de inversión del libro que son suyos y las cuentas 671 y 771 del ejercicio.
/// <see cref="SoloFecha"/>: un activo ajeno o una cuenta corriente, que solo reciben la fecha de baja, sin asiento.
/// </summary>
public sealed record DatosBajaActivo(
    int IdActivo, string Codigo, string Nombre, int? IdCentroCoste, int Ejercicio, bool EjercicioCerrado, bool SoloFecha,
    PlanAmortizacion? Plan, string? ProblemaAmortizacion, string? CuentaGasto, string? CuentaAcumulada,
    IReadOnlyList<string> CuentasActivo, IReadOnlyList<string> CuentasTerreno, IReadOnlyList<string> Compartidas,
    IReadOnlyList<MovimientoBaja> Movimientos, IReadOnlyList<FacturaVentaActivo> Facturas, IReadOnlyList<BienInversion> Bienes,
    string? CuentaPerdidas, string? CuentaBeneficios);

/// <summary>
/// Lo que escribe el operador: la fecha, el precio de venta sin IVA (0 si no hay venta), la cuenta contra la que va el precio, la factura de
/// venta elegida (si la hay) y, si el activo tiene bienes de inversión en periodo, cómo afecta la baja a su IVA.
/// </summary>
public sealed record EntradaBaja(DateTime Fecha, decimal Precio, string? Contrapartida, int? IdFactura, TipoTransmisionBienInversion? Iva);

/// <summary>Una línea de la propuesta.</summary>
public sealed record LineaBaja(string Cuenta, decimal Debe, decimal Haber, string Concepto, int? IdCentroCoste);

/// <summary>
/// La propuesta: el asiento de la amortización hasta la fecha (vacío si no hay nada que amortizar) y el de la baja, con los valores que cancela,
/// el resultado (positivo, beneficio; negativo, pérdida), los errores que impiden grabar, los avisos y los bienes de inversión en periodo.
/// </summary>
public sealed record PropuestaBaja(
    IReadOnlyList<LineaBaja> Amortizacion, IReadOnlyList<LineaBaja> Baja, CuotaAmortizacion? Cuota, decimal ValorActivo, decimal ValorTerreno, decimal Acumulada,
    decimal Precio, decimal Resultado, IReadOnlyList<string> Errores, IReadOnlyList<string> Avisos, IReadOnlyList<BienInversion> BienesEnPeriodo)
{
    public bool Valida => Errores.Count == 0;

    /// <summary>Valor neto contable a la fecha: activo + terreno − amortización acumulada.</summary>
    public decimal ValorNeto => ValorActivo + ValorTerreno - Acumulada;

    public IEnumerable<LineaBaja> Todas => Amortizacion.Concat(Baja);

    /// <summary>Mismas líneas que otra propuesta (para no grabar una distinta de la que vio el operador).</summary>
    public bool Igual(PropuestaBaja otra) => Amortizacion.SequenceEqual(otra.Amortizacion) && Baja.SequenceEqual(otra.Baja);
}

/// <summary>
/// Baja o venta de un activo, sin base de datos (activos 2026-12-02; Decisions 2026-11-11 18:21, Q6 a). En la fecha de la baja:
/// <list type="number">
/// <item>Asiento de amortización (P2 b: primero, en el mismo lote): lo que falta de la cuota del año hasta la fecha, con el cálculo del proceso de
/// amortización (<see cref="CalculoAmortizacion.Calcular"/>, días reales, menos lo ya cargado en su 68x en el año, con tope en lo pendiente).</item>
/// <item>Asiento de baja: la amortización acumulada (28x) al Debe, el activo y el terreno al Haber por sus saldos, el precio al Debe de su
/// contrapartida (P1 a: la cuenta de la línea de la factura de venta, que así se queda a cero; sin factura, la elegida) y la diferencia a la 671
/// (pérdida, al Debe) o a la 771 (beneficio, al Haber).</item>
/// </list>
/// Todas las líneas llevan el centro de coste del activo salvo la de la contrapartida. Importes a céntimos: los saldos son sumas de apuntes y la
/// cuota se redondea como en el proceso de amortización.
/// </summary>
public static class CalculoBajaActivo
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>
    /// Cómo afecta al IVA, propuesto a partir de la factura elegida: con cuota, venta sujeta; sin cuota, exenta; sin factura y sin precio, baja sin
    /// venta; sin factura y con precio, sin propuesta (lo elige el operador).
    /// </summary>
    public static TipoTransmisionBienInversion? IvaPropuesto(FacturaVentaActivo? factura, decimal precio) =>
        factura is not null ? (factura.Cuota != 0m ? TipoTransmisionBienInversion.VentaSujeta : TipoTransmisionBienInversion.VentaExenta)
        : precio == 0m ? TipoTransmisionBienInversion.SinVenta : null;

    /// <summary>Los bienes de inversión del activo que aún están en su periodo de regularización el año de la baja y no han salido del libro.</summary>
    public static IReadOnlyList<BienInversion> BienesEnPeriodo(IEnumerable<BienInversion> bienes, DateTime fecha) =>
        bienes.Where(b => b.EsBienInversion && b.FechaTransmision is null && fecha.Year >= b.AnoInicioUso && fecha.Year <= b.UltimoAno).OrderBy(b => b.FechaCompra).ToList();

    public static PropuestaBaja Proponer(DatosBajaActivo d, EntradaBaja e)
    {
        var errores = new List<string>();
        var avisos = new List<string>();
        var fecha = e.Fecha.Date;
        var bienes = BienesEnPeriodo(d.Bienes, fecha);

        if (fecha.Year != d.Ejercicio)
            errores.Add($"La fecha de baja ({F(fecha)}) tiene que estar en el ejercicio de trabajo, {d.Ejercicio}. Escribe una fecha de {d.Ejercicio} o cambia de ejercicio y vuelve a abrir la baja.");
        if (d.EjercicioCerrado)
            errores.Add($"El ejercicio {d.Ejercicio} está cerrado: no admite asientos. Reábrelo en Fin de ejercicio › Cierre del ejercicio si de verdad hay que dar de baja el activo en {d.Ejercicio}.");
        if (bienes.Count > 0 && e.Iva is null)
            errores.Add("El activo tiene bienes de inversión en su periodo de regularización: indica si la venta está sujeta y no exenta de IVA, si está exenta o si no hay venta.");

        if (d.SoloFecha)
            return new PropuestaBaja([], [], null, 0m, 0m, 0m, 0m, 0m, errores, avisos, bienes);

        if (e.Precio < 0m) errores.Add("El precio de venta no puede ser negativo. Escribe 0 si el activo se retira sin venderlo.");
        var contrapartida = (e.Contrapartida ?? "").Trim();
        if (e.Precio > 0m && contrapartida.Length == 0)
            errores.Add("Falta la cuenta contra la que va el precio de venta: elige la factura de venta o escribe la cuenta (el banco, 543…).");
        var propias = d.CuentasActivo.Concat(d.CuentasTerreno).Append(d.CuentaAcumulada).Append(d.CuentaGasto).OfType<string>().ToHashSet(StringComparer.Ordinal);
        if (contrapartida.Length > 0 && propias.Contains(contrapartida))
            errores.Add($"El precio no puede ir contra la {contrapartida}, que es una subcuenta del propio activo: el asiento de baja la deja a cero. Elige el banco, el deudor o la cuenta de la factura.");
        foreach (var c in d.Compartidas) errores.Add(c);

        var posteriores = d.Movimientos.Where(m => propias.Contains(m.Cuenta) && m.Fecha.Date > fecha).OrderBy(m => m.Fecha).ToList();
        if (posteriores.Count > 0)
            errores.Add($"Sus subcuentas tienen {(posteriores.Count == 1 ? "un apunte posterior" : $"{posteriores.Count} apuntes posteriores")} a la fecha de baja " +
                        $"(el primero, del {F(posteriores[0].Fecha)} en la {posteriores[0].Cuenta}). Si es la amortización de un periodo que acaba después, deshazla en " +
                        "Fin de ejercicio › Amortización de activos y vuelve a intentarlo; si no, pon como fecha de baja la del último apunte o posterior.");

        decimal Saldo(IEnumerable<string> cuentas)
        {
            var set = cuentas.ToHashSet(StringComparer.Ordinal);
            return d.Movimientos.Where(m => set.Contains(m.Cuenta) && m.Fecha.Date <= fecha).Sum(m => m.Debe - m.Haber);
        }

        // 1. Amortización hasta la fecha.
        var lineasAmortizacion = new List<LineaBaja>();
        CuotaAmortizacion? cuota = null;
        var acumulada = d.CuentaAcumulada is string acu ? -Saldo([acu]) : 0m;
        if (d.ProblemaAmortizacion is string problema)
            avisos.Add($"No se calcula la amortización hasta la fecha: {problema}.");
        else if (d.Plan is { } plan && d.CuentaGasto is string gasto && d.CuentaAcumulada is string acumuladaCuenta && fecha.Year == d.Ejercicio)
        {
            var periodo = new PeriodoAmortizacion(d.Ejercicio, PeriodicidadAmortizacion.Anual, 1, new DateTime(d.Ejercicio, 1, 1), fecha);
            var ya = Saldo([gasto]);
            cuota = CalculoAmortizacion.Calcular(plan with { FechaBaja = fecha }, periodo, ya, acumulada);
            if (cuota.Importe > 0m)
            {
                var concepto = $"Amortización de {d.Codigo} hasta su baja";
                lineasAmortizacion.Add(new LineaBaja(gasto, cuota.Importe, 0m, concepto, d.IdCentroCoste));
                lineasAmortizacion.Add(new LineaBaja(acumuladaCuenta, 0m, cuota.Importe, concepto, d.IdCentroCoste));
                acumulada += cuota.Importe;
            }
        }

        // 2. Baja: cancela la 28x, el activo y el terreno; el precio contra su contrapartida y la diferencia a 671/771.
        var valorActivo = Saldo(d.CuentasActivo);
        var valorTerreno = Saldo(d.CuentasTerreno);
        var factura = e.IdFactura is int idf ? d.Facturas.FirstOrDefault(f => f.IdFactura == idf) : null;
        var conceptoBaja = (e.Precio > 0m ? $"Venta de {d.Codigo}" : $"Baja de {d.Codigo}") + (factura is null ? "" : $" (factura {factura.Numero})");
        var baja = new List<LineaBaja>();
        void Linea(string cuenta, decimal importe, bool alDebe, int? centro)
        {
            if (importe == 0m) return;
            if (importe < 0m) { importe = -importe; alDebe = !alDebe; }
            baja.Add(alDebe ? new LineaBaja(cuenta, importe, 0m, conceptoBaja, centro) : new LineaBaja(cuenta, 0m, importe, conceptoBaja, centro));
        }
        if (d.CuentaAcumulada is string a28) Linea(a28, acumulada, alDebe: true, d.IdCentroCoste);
        foreach (var c in d.CuentasActivo) Linea(c, Saldo([c]), alDebe: false, d.IdCentroCoste);
        foreach (var c in d.CuentasTerreno) Linea(c, Saldo([c]), alDebe: false, d.IdCentroCoste);
        if (contrapartida.Length > 0 && e.Precio > 0m) Linea(contrapartida, e.Precio, alDebe: true, null);
        var resultado = e.Precio + acumulada - valorActivo - valorTerreno;
        if (resultado > 0m)
        {
            if (string.IsNullOrWhiteSpace(d.CuentaBeneficios)) errores.Add(FaltaCuenta("Beneficios", "771"));
            else Linea(d.CuentaBeneficios.Trim(), resultado, alDebe: false, d.IdCentroCoste);
        }
        else if (resultado < 0m)
        {
            if (string.IsNullOrWhiteSpace(d.CuentaPerdidas)) errores.Add(FaltaCuenta("Pérdidas", "671"));
            else Linea(d.CuentaPerdidas.Trim(), -resultado, alDebe: true, d.IdCentroCoste);
        }
        if (d.CuentasActivo.Count == 0)
            avisos.Add("El activo no tiene subcuenta del valor del bien (rol ACTIVO) en el ejercicio: la baja no cancela su valor. Añádela con «Generar las que falten…» si debería tenerla.");
        if (baja.Count == 0 && lineasAmortizacion.Count == 0)
            avisos.Add("No hay nada que contabilizar: sus subcuentas están a cero y no hay precio. La baja solo pone la fecha.");
        if (factura is not null && factura.Base != e.Precio)
            avisos.Add($"El precio ({Euros(e.Precio)}) no coincide con la base de las líneas del activo en la factura {factura.Numero} ({Euros(factura.Base)}): la cuenta de la factura no se quedará a cero.");

        return new PropuestaBaja(lineasAmortizacion, baja, cuota, valorActivo, valorTerreno, acumulada, e.Precio, resultado, errores, avisos, bienes);
    }

    private static string FaltaCuenta(string etiqueta, string habitual) =>
        $"Falta la cuenta «{etiqueta}» (compras y ventas › Baja o venta de activos) del ejercicio. Asígnala en Configuración › Parámetros y tablas › Ejercicios con «Auto» (propone la {habitual}0000) y vuelve a intentarlo.";

    public static string Euros(decimal v) => v.ToString("#,##0.00", Es) + " €";

    private static string F(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
