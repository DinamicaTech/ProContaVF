using System.Globalization;

namespace ProConta.UI.Base.Formato;

/// <summary>
/// Formatos de presentación comunes (docs/plataforma/ui-base.md): todo importe se muestra en euros con separador
/// de miles y dos decimales (1.234,56 €), también en los campos de entrada; las fechas como dd/MM/aaaa.
/// </summary>
public static class Formatos
{
    /// <summary>Cultura de presentación de ProConta (España).</summary>
    public static readonly CultureInfo Cultura = CrearCultura();

    /// <summary>Signo menos tipográfico, igual que en las maquetas.</summary>
    public const string Menos = "−";

    private static CultureInfo CrearCultura()
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo("es-ES").Clone();
        c.NumberFormat.NumberGroupSeparator = ".";
        c.NumberFormat.NumberDecimalSeparator = ",";
        c.NumberFormat.CurrencyGroupSeparator = ".";
        c.NumberFormat.CurrencyDecimalSeparator = ",";
        // es-ES no agrupa los números de cuatro cifras; ProConta sí (1.234,56 €).
        c.NumberFormat.NumberGroupSizes = new[] { 3 };
        c.NumberFormat.CurrencyGroupSizes = new[] { 3 };
        return CultureInfo.ReadOnly(c);
    }

    /// <summary>Número con dos decimales y separador de miles, sin símbolo: 1.234,56 (negativos con «−»).</summary>
    public static string Numero(decimal valor)
    {
        valor = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        var abs = Math.Abs(valor).ToString("#,##0.00", Cultura);
        return valor < 0 ? Menos + abs : abs;
    }

    /// <summary>Importe en euros: 1.234,56 € (negativos con «−»).</summary>
    public static string Importe(decimal valor) => Numero(valor) + " €";

    /// <summary>
    /// Lee un importe escrito por el operador: con o sin «€», con o sin separador de miles, con «-» o «−».
    /// La coma es el decimal; un único punto seguido de una o dos cifras al final también (punto del teclado numérico).
    /// </summary>
    public static bool LeerImporte(string? texto, out decimal valor)
    {
        valor = 0;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var t = texto.Replace("€", "").Replace(" ", "").Replace("\u00A0", "").Replace(Menos, "-").Trim();
        if (t.Length == 0) return false;
        if (!t.Contains(',') && t.Count(c => c == '.') == 1)
        {
            var i = t.IndexOf('.');
            var dec = t.Length - i - 1;
            if (dec is 1 or 2) t = t[..i] + "," + t[(i + 1)..];
        }
        if (!decimal.TryParse(t, System.Globalization.NumberStyles.Number, Cultura, out valor)) return false;
        valor = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        return true;
    }

    /// <summary>Importe o texto vacío cuando es cero (columnas Debe y Haber).</summary>
    public static string ImporteOVacio(decimal valor) => Math.Round(valor, 2) == 0 ? string.Empty : Importe(valor);

    /// <summary>Saldo contable con signo: deudor en positivo, acreedor en negativo, sin sufijo D/H.</summary>
    public static string Saldo(decimal saldo) => Importe(saldo);

    /// <summary>Fecha corta: 31/10/2026.</summary>
    public static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", Cultura);

    /// <summary>Fecha corta o vacío.</summary>
    public static string Fecha(DateOnly? fecha) => fecha is { } f ? Fecha(f) : string.Empty;

    /// <summary>Fecha corta de un instante (se ignora la hora).</summary>
    public static string Fecha(DateTime fecha) => fecha.ToString("dd/MM/yyyy", Cultura);

    /// <summary>
    /// Año que toma una fecha escrita sin año («1/3»): el del ejercicio de trabajo. Lo fija la ventana principal al abrir
    /// el ejercicio; sin él (pruebas, diálogos sueltos), el año en curso (usabilidad 2026-12-21).
    /// </summary>
    public static int? EjercicioDeTrabajo { get; set; }

    /// <summary>Ejemplo de fecha para los mensajes y las ayudas: «día/mes/año, por ejemplo 1/3/2027».</summary>
    public const string EjemploFecha = "día/mes/año, por ejemplo 1/3/2027";

    private static readonly string[] FormatosConAnio =
    [
        "d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "d/M/yy", "d-M-yy", "d.M.yy", "ddMMyyyy", "ddMMyy", "yyyy-M-d",
    ];

    private static readonly string[] FormatosSinAnio = ["d/M", "d-M", "d.M"];

    /// <summary>
    /// Lee una fecha escrita por el operador, igual en todo el programa (usabilidad 2026-12-21): 1/3/2027, 01/03/2027,
    /// 1/3/27, 1-3-2027, 1.3.2027, 01032027, 010327, 2027-03-01 y, sin año, 1/3 (año <paramref name="anioSinAnio"/>,
    /// si no el del ejercicio de trabajo, si no el actual). Los años de dos cifras van de 1950 a 2049. Devuelve solo el día.
    /// </summary>
    public static bool LeerFecha(string? texto, out DateTime fecha, int? anioSinAnio = null)
    {
        fecha = default;
        var t = (texto ?? "").Trim();
        if (t.Length == 0) return false;
        if (DateTime.TryParseExact(t, FormatosConAnio, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
        {
            fecha = f.Date;
            return true;
        }
        // Sin año se le añade el que toca antes de leerla: TryParseExact con «d/M» usaría el año en curso y rechazaría el
        // 29/2 en un ejercicio bisiesto cuando el año en curso no lo es.
        var anio = anioSinAnio ?? EjercicioDeTrabajo ?? DateTime.Today.Year;
        var conAnio = t + "/" + anio.ToString("0000", CultureInfo.InvariantCulture);
        var formatos = Array.ConvertAll(FormatosSinAnio, f => f + "/yyyy");
        if (!DateTime.TryParseExact(conAnio, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var leida)) return false;
        fecha = leida.Date;
        return true;
    }

    /// <summary>Como <see cref="LeerFecha(string?, out DateTime, int?)"/>, pero un texto vacío vale y da null.</summary>
    public static bool LeerFechaOpcional(string? texto, out DateTime? fecha, int? anioSinAnio = null)
    {
        fecha = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!LeerFecha(texto, out var f, anioSinAnio)) return false;
        fecha = f;
        return true;
    }

    /// <summary>La fecha leída o null (texto vacío o que no es una fecha).</summary>
    public static DateTime? FechaONula(string? texto, int? anioSinAnio = null) => LeerFecha(texto, out var f, anioSinAnio) ? f : null;

    /// <summary>Recuento con separador de miles: 5.242.</summary>
    public static string Recuento(int n) => n.ToString("#,##0", Cultura);

    /// <summary>Recuento con su palabra en singular o plural: «1 apunte», «5.242 apuntes».</summary>
    public static string Plural(int n, string singular, string plural) => Recuento(n) + " " + (n == 1 ? singular : plural);
}
