using System.Globalization;

namespace ProConta.Facturacion.Contratos;

/// <summary>Género gramatical con que se escribe un número en letra («un año», «una mensualidad»).</summary>
public enum Genero
{
    Masculino,
    Femenino,
}

/// <summary>
/// Números, importes y fechas en letra para el documento del contrato (facturacion/contratos/generacion): «setecientos ochenta euros»,
/// «una mensualidad», «1 de enero de 2027», «Primera». Sin BD ni cultura del equipo: siempre en castellano.
/// </summary>
public static class TextosContrato
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private static readonly string[] Unidades =
    [
        "cero", "uno", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez", "once", "doce", "trece", "catorce", "quince",
        "dieciséis", "diecisiete", "dieciocho", "diecinueve", "veinte", "veintiuno", "veintidós", "veintitrés", "veinticuatro", "veinticinco",
        "veintiséis", "veintisiete", "veintiocho", "veintinueve",
    ];

    private static readonly string[] Decenas = ["", "", "", "treinta", "cuarenta", "cincuenta", "sesenta", "setenta", "ochenta", "noventa"];

    private static readonly string[] Centenas =
        ["", "ciento", "doscientos", "trescientos", "cuatrocientos", "quinientos", "seiscientos", "setecientos", "ochocientos", "novecientos"];

    private static readonly string[] Meses =
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    private static readonly string[] Ordinales =
    [
        "Primera", "Segunda", "Tercera", "Cuarta", "Quinta", "Sexta", "Séptima", "Octava", "Novena", "Décima", "Undécima", "Duodécima",
        "Decimotercera", "Decimocuarta", "Decimoquinta", "Decimosexta", "Decimoséptima", "Decimoctava", "Decimonovena", "Vigésima",
    ];

    /// <summary>
    /// El número en letra, en minúsculas. Delante de un nombre (<paramref name="apocopar"/>), «uno» pasa a «un» (o «una» en femenino):
    /// «veintiún euros», «una mensualidad», «treinta y un días»; suelto, «uno».
    /// </summary>
    public static string EnLetra(long n, Genero genero = Genero.Masculino, bool apocopar = true)
    {
        if (n < 0) return "menos " + EnLetra(-n, genero, apocopar);
        var texto = Letra(n, genero);
        if (!apocopar && genero == Genero.Masculino)
        {
            if (texto.EndsWith("veintiún", StringComparison.Ordinal)) texto = texto[..^"veintiún".Length] + "veintiuno";
            else if (texto.EndsWith(" un", StringComparison.Ordinal) || texto == "un") texto = texto[..^2] + "uno";
        }
        return texto;
    }

    private static string Letra(long n, Genero g)
    {
        if (n < 30) return n switch
        {
            1 => g == Genero.Femenino ? "una" : "un",
            21 => g == Genero.Femenino ? "veintiuna" : "veintiún",
            _ => Unidades[n],
        };
        if (n < 100)
        {
            var u = n % 10;
            return Decenas[n / 10] + (u == 0 ? "" : " y " + Letra(u, g));
        }
        if (n < 1000)
        {
            if (n == 100) return "cien";
            var c = Centenas[n / 100];
            if (g == Genero.Femenino && n / 100 > 1) c = c.Replace("ientos", "ientas", StringComparison.Ordinal);
            return c + (n % 100 == 0 ? "" : " " + Letra(n % 100, g));
        }
        if (n < 1_000_000)
        {
            var miles = n / 1000;
            var resto = n % 1000;
            var m = miles == 1 ? "mil" : Letra(miles, g) + " mil";
            return m + (resto == 0 ? "" : " " + Letra(resto, g));
        }
        var millones = n / 1_000_000;
        var r = n % 1_000_000;
        var mm = millones == 1 ? "un millón" : Letra(millones, Genero.Masculino) + " millones";
        return mm + (r == 0 ? "" : " " + Letra(r, g));
    }

    /// <summary>
    /// Importe en letra y en mayúsculas, como en los contratos: «SETECIENTOS OCHENTA EUROS», «UN EURO CON CINCO CÉNTIMOS». Se redondea
    /// antes al céntimo (AwayFromZero).
    /// </summary>
    public static string Euros(decimal importe)
    {
        var v = Math.Round(Math.Abs(importe), 2, MidpointRounding.AwayFromZero);
        var euros = (long)decimal.Truncate(v);
        var centimos = (long)((v - euros) * 100m);
        var texto = EnLetra(euros) + (euros == 1 ? " euro" : euros > 0 && euros % 1_000_000 == 0 ? " de euros" : " euros");
        if (centimos > 0) texto += " con " + EnLetra(centimos) + (centimos == 1 ? " céntimo" : " céntimos");
        return (importe < 0 ? "menos " + texto : texto).ToUpper(Es);
    }

    /// <summary>Importe en cifras con separador de miles y dos decimales: «1.100,00».</summary>
    public static string Cifra(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero).ToString("#,##0.00", Es);

    /// <summary>Porcentaje sin ceros de más: «21», «10,5».</summary>
    public static string Porcentaje(decimal p) => p.ToString("0.##", Es);

    /// <summary>Superficie en m²: «52,40».</summary>
    public static string Superficie(decimal m2) => m2.ToString("#,##0.00", Es);

    /// <summary>Fecha larga: «1 de enero de 2027».</summary>
    public static string FechaLarga(DateTime fecha) => $"{fecha.Day} de {Meses[fecha.Month - 1]} de {fecha.Year}";

    /// <summary>Nombre del mes en minúsculas («enero»).</summary>
    public static string Mes(int mes) => Meses[mes - 1];

    /// <summary>Ordinal femenino con mayúscula de un bloque de cláusulas: 1 → «Primera». Más allá de veinte, «Cláusula 21».</summary>
    public static string Ordinal(int n) => n >= 1 && n <= Ordinales.Length ? Ordinales[n - 1] : $"Cláusula {n}";

    /// <summary>«una mensualidad», «dos mensualidades».</summary>
    public static string Mensualidades(int n) => n == 1 ? "una mensualidad" : EnLetra(n, Genero.Femenino) + " mensualidades";

    /// <summary>Une una lista con comas y «y» antes del último: «el IBI, la comunidad y los suministros».</summary>
    public static string Lista(IReadOnlyList<string> elementos) => elementos.Count switch
    {
        0 => "",
        1 => elementos[0],
        _ => string.Join(", ", elementos.Take(elementos.Count - 1)) + " y " + elementos[^1],
    };

    /// <summary>La primera letra en mayúscula.</summary>
    public static string Capitalizar(string texto) => string.IsNullOrEmpty(texto) ? texto : char.ToUpper(texto[0], Es) + texto[1..];
}
