using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.Programadas.Revision;

/// <summary>Índices con que se revisa la renta (facturacion/contratos 2026-12-04 19:12).</summary>
public static class IndicesRevision
{
    public const string Ipc = "IPC";
    public const string Irav = "IRAV";

    public static IReadOnlyList<string> Todos { get; } = [Ipc, Irav];

    /// <summary>El código normalizado («IPC», «IRAV») o null si no es ninguno.</summary>
    public static string? Normalizar(string? indice) =>
        indice?.Trim().ToUpperInvariant() switch { Ipc => Ipc, Irav => Irav, _ => null };

    /// <summary>Nombre largo para el aviso al inquilino.</summary>
    public static string Nombre(string indice) => indice == Irav
        ? "Índice de Referencia de Arrendamientos de Vivienda (IRAV)"
        : "Índice de Precios de Consumo (IPC)";
}

/// <summary>Cómo se avisa al inquilino: por correo con la plantilla, o a mano con un texto corto (WhatsApp, carta…).</summary>
public static class FormasAviso
{
    public const string Correo = "CORREO";
    public const string Mano = "MANO";

    public static string Texto(string forma) => forma == Mano ? "A mano" : "Canal del cliente";
}

/// <summary>Estados de una revisión (RevisionesRenta.Estado).</summary>
public static class EstadosRevision
{
    public const string PorAvisar = "POR_AVISAR";
    public const string Avisada = "AVISADA";
    public const string Aplicada = "APLICADA";
    public const string Aplazada = "APLAZADA";

    /// <summary>Pendientes de aplicar: se aplican solas en la primera factura de su fecha de efecto, se haya avisado o no.</summary>
    public static bool Pendiente(string estado) => estado is PorAvisar or Avisada;
}

/// <summary>Una línea de la programada en una revisión: su precio sin IVA antes y después.</summary>
public sealed record LineaRevision(int NumeroLinea, string Concepto, bool Revisa, bool EsSuplido, decimal Cantidad, decimal PrecioAnterior, decimal PrecioNuevo,
    decimal BaseAnterior, decimal BaseNueva, decimal TipoIva)
{
    public decimal Diferencia => BaseNueva - BaseAnterior;
}

/// <summary>
/// Cálculo sin BD de la revisión IPC/IRAV (facturacion/contratos 2026-12-04 19:12): plazos, nuevo precio por línea y sugerencia de
/// índice. El redondeo es por línea, del precio unitario sin IVA al céntimo, con AwayFromZero.
/// </summary>
public static class CalculoRevision
{
    /// <summary>La revisión se prepara (y se avisa) cuando su fecha de efecto cae en los próximos 50 días.</summary>
    public const int DiasPreparacion = 50;

    /// <summary>Por ley, el aviso al inquilino va al menos 30 días antes de la fecha de efecto.</summary>
    public const int DiasAvisoLegal = 30;

    /// <summary>Contratos de vivienda firmados desde esta fecha se actualizan con el IRAV; los anteriores y los locales, con el IPC.</summary>
    public static readonly DateTime InicioIrav = new(2023, 5, 26);

    /// <summary>Último día para avisar a tiempo: la fecha de efecto menos 30 días.</summary>
    public static DateTime AvisarAntesDel(DateTime efecto) => efecto.Date.AddDays(-DiasAvisoLegal);

    /// <summary>Por avisar con el plazo legal ya pasado.</summary>
    public static bool FueraDePlazo(string estado, DateTime efecto, DateTime hoy) => estado == EstadosRevision.PorAvisar && hoy.Date > AvisarAntesDel(efecto);

    /// <summary>Nuevo precio sin IVA: precio × (1 + porcentaje / 100), redondeado al céntimo (AwayFromZero). Un porcentaje negativo lo baja.</summary>
    public static decimal NuevoPrecio(decimal precio, decimal porcentaje) =>
        Math.Round(precio * (1m + porcentaje / 100m), 2, MidpointRounding.AwayFromZero);

    /// <summary>Día 1 del mes de una fecha.</summary>
    public static DateTime DiaUno(DateTime fecha) => new(fecha.Year, fecha.Month, 1);

    /// <summary>
    /// Líneas de la revisión a partir de las de la programada: se revisan las marcadas (o la marca de esta revisión, si la tiene) y
    /// nunca los suplidos. Sin porcentaje, el precio nuevo es el actual.
    /// </summary>
    public static IReadOnlyList<LineaRevision> Lineas(IEnumerable<LineaFacturaVenta> lineas, decimal? porcentaje, IReadOnlyDictionary<int, bool>? revisaEnEsta = null)
    {
        var r = new List<LineaRevision>();
        foreach (var l in lineas)
        {
            var revisa = !l.EsSuplido && (revisaEnEsta is not null && revisaEnEsta.TryGetValue(l.NumeroLinea, out var marca) ? marca : l.RevisaIndice);
            var nuevo = revisa && porcentaje is decimal pct ? NuevoPrecio(l.PrecioUnitario, pct) : l.PrecioUnitario;
            r.Add(new LineaRevision(l.NumeroLinea, l.Nombre, revisa, l.EsSuplido, l.Cantidad, l.PrecioUnitario, nuevo, Base(l, l.PrecioUnitario), Base(l, nuevo), l.TipoIva));
        }
        return r;
    }

    /// <summary>Base imponible de la línea con otro precio (con sus descuentos).</summary>
    public static decimal Base(LineaFacturaVenta l, decimal precio)
    {
        var c = l.Copiar();
        c.PrecioUnitario = precio;
        c.Recalcular();
        return c.BaseImponible.Valor;
    }

    /// <summary>Renta sin IVA (sin suplidos) antes y después.</summary>
    public static (decimal Actual, decimal Nueva) Rentas(IReadOnlyList<LineaRevision> lineas) =>
        (lineas.Where(l => !l.EsSuplido).Sum(l => l.BaseAnterior), lineas.Where(l => !l.EsSuplido).Sum(l => l.BaseNueva));

    /// <summary>
    /// Índice sugerido para una programada y por qué: con IVA en la renta es un local → IPC; exenta es un piso → IPC si el cliente tiene
    /// alguna factura anterior al 26/05/2023 (contrato anterior al IRAV), si no IRAV. Null si no tiene líneas de renta.
    /// </summary>
    public static (string Indice, string Motivo)? SugerirIndice(IEnumerable<LineaFacturaVenta> lineas, bool facturaAnteriorAlIrav)
    {
        var renta = lineas.Where(l => !l.EsSuplido && l.RevisaIndice).OrderByDescending(l => l.BaseImponible.Valor).FirstOrDefault()
                    ?? lineas.FirstOrDefault(l => !l.EsSuplido);
        if (renta is null) return null;
        if (renta.TipoIva > 0m)
            return (IndicesRevision.Ipc, $"La renta lleva IVA ({renta.TipoIva.ToString("0.##", CultureInfo.GetCultureInfo("es-ES"))} %): es un local, que se revisa con el IPC.");
        return facturaAnteriorAlIrav
            ? (IndicesRevision.Ipc, "Es un piso (renta exenta de IVA) y el cliente tiene facturas anteriores al 26/05/2023: su contrato es anterior al IRAV y sigue con el IPC.")
            : (IndicesRevision.Irav, "Es un piso (renta exenta de IVA) y el cliente no tiene facturas anteriores al 26/05/2023: su contrato se revisa con el IRAV.");
    }

    private static readonly Regex Referencia = new(@"^\s*(\d{2})", RegexOptions.CultureInvariant);

    /// <summary>
    /// Próxima revisión desde la Referencia1 del ERP («06JUNIO01»: mes 06): el día 1 de la próxima vez que llega ese mes desde
    /// <paramref name="hoy"/> (hoy incluido si es día 1 de ese mes). Null si la referencia no empieza por un mes válido.
    /// </summary>
    public static DateTime? ProximaRevisionDesdeReferencia(string? referencia1, DateTime hoy)
    {
        if (referencia1 is null || Referencia.Match(referencia1) is not { Success: true } m
            || !int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var mes) || mes is < 1 or > 12) return null;
        var este = new DateTime(hoy.Year, mes, 1);
        return este >= hoy.Date ? este : este.AddYears(1);
    }

    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    /// <summary>«octubre 2026».</summary>
    public static string TextoMes(DateTime mes) => $"{Meses[mes.Month - 1]} {mes.Year.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>«+2,36 %», «-0,5 %».</summary>
    public static string TextoPorcentaje(decimal pct) =>
        (pct > 0 ? "+" : "") + pct.ToString("0.0#", CultureInfo.GetCultureInfo("es-ES")) + " %";
}
