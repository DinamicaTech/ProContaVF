using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ProConta.Norma43.Similares;

namespace ProConta.Norma43.FacturasPendientes;

/// <summary>Movimiento bancario con lo justo para estimar si espera una factura de compra (compras/facturas-pendientes-desde-banco), sin BD.</summary>
/// <param name="CodigoConcepto">Concepto común N43 de dos cifras (03 recibo, 04 transferencia, 12 tarjeta, 17 intereses e impuestos…).</param>
public sealed record MovimientoBancoN43(int Id, DateTime Fecha, bool EsCargo, string? CodigoConcepto, string? Concepto, decimal Importe, string? Banco = null)
{
    public string Texto => Concepto ?? "";
}

/// <summary>
/// Lo que se lee del texto del banco: la clase de movimiento, el emisor (y, en los cobros por PayPal, el que va al final del texto), el NIF del
/// identificador de acreedor SEPA, los NIF que aparecen, el comercio de un pago con tarjeta y la referencia con la que pedir la factura.
/// </summary>
public sealed record LecturaBancoN43(string Tipo, string Emisor, string? NifAcreedor, IReadOnlyList<string> Nifs, string? Comercio, string? NumeroFactura,
    string? Referencia, bool PayPal)
{
    /// <summary>El emisor sirve para una regla de texto: tiene alguna palabra de 4 letras o más.</summary>
    public bool EmisorUtil => Emisor.Length > 0 && Emisor != LectorTextoBancoN43.SinNombre;
}

/// <summary>
/// Lectura del texto de una línea N43 (compras/facturas-pendientes-desde-banco 2026-12-04 20:30): sin BD, para que las pruebas lo fijen. El texto
/// de cada banco es distinto; lo que se reconoce sale de los extractos reales de La Caixa y del Santander: identificador de acreedor SEPA
/// (ESnnZZZ + NIF), «.COR»/«CORE» de los adeudos, «.RECIBO … Nº RECIBO» del Santander, «COMPRA … EN comercio,» de las tarjetas, las
/// transferencias de La Caixa con el nombre de la sociedad como ordenante y los cobros de PayPal con el emisor al final.
/// </summary>
public static class LectorTextoBancoN43
{
    public const string SinNombre = "(sin nombre)";

    public const string Recibo = "Recibo";
    public const string Transferencia = "Transferencia";
    public const string Tarjeta = "Tarjeta";
    public const string Cargo = "Cargo";
    public const string Reintegro = "Reintegro";
    public const string Prestamo = "Préstamo";
    public const string SeguridadSocial = "Seguros sociales";
    public const string Otro = "Otro";

    private const RegexOptions Op = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>NIF español: letra de sociedad + 7 cifras + control, DNI (8 cifras + letra) o NIE.</summary>
    private const string PatronNif = @"(?:[ABCDEFGHJNPQRSUVW]\d{7}[0-9A-J]|\d{8}[A-Z]|[XYZ]\d{7}[A-Z])";

    /// <summary>Identificador de acreedor SEPA español: ES + 2 de control + sufijo de 3 + NIF.</summary>
    private static readonly Regex Sepa = new(@"ES\d{2}[A-Z0-9]{3}(" + PatronNif + @")(?![A-Z0-9])", RegexOptions.CultureInvariant);

    /// <summary>Cualquier identificador de acreedor SEPA (también los extranjeros, p. ej. LU96ZZZ… de PayPal).</summary>
    private static readonly Regex SepaCualquiera = new(@"(?<![A-Z0-9])[A-Z]{2}\d{2}(?:ZZZ|\d{3})[A-Z0-9]{8,}", RegexOptions.CultureInvariant);

    private static readonly Regex Nif = new(@"(?<![A-Z0-9])(" + PatronNif + @")(?![A-Z0-9])", RegexOptions.CultureInvariant);

    private static readonly Regex ReciboSantander = new(@"RECIBO\s+(.+?)\s+N\S{0,3}\s*RECIBO", Op);

    private static readonly Regex CompraTarjeta = new(
        @"(?:COMPRA(?:\s+INTERNET|\s+TELEFONICA)?\s+EN|TRANSACCION\s+CONTACTLESS\s+EN|COMPRA)\s+(.+?)\s*,", Op);

    private static readonly Regex AFavorDe = new(@"A\s+FAVOR\s+DE\s+(.+?)(?:\s+CONCEPTO\b|$)", Op);

    private static readonly Regex PayPalFinal = new(@"/PAYPAL\s+\d+\s+(.+)$", Op);

    private static readonly Regex Factura = new(@"\b(?:FACTURA|FRA\.?|FACT\.|INVOICE)\s*(?:N[ºO°]\.?\s*|NUM\.?\s*|:\s*)?([A-Z]{0,4}[0-9][A-Z0-9/\-.]{1,24})", Op);

    private static readonly Regex Presupuesto = new(@"\b((?:PRESUPUESTO|PROFORMA|PEDIDO|OFERTA|MINUTA)\b(?:\s+(?:N[ºO°]|NUMERO|NUM\.?))?\s*[A-Z0-9][A-Z0-9/\-. ]{0,24})", Op);

    private static readonly Regex TarjetaNumero = new(@"TARJ(?:ETA)?\.?\s*:?\s*\*?\d*(\d{4})\b", Op);

    private static readonly Regex Referencia = new(@"^[A-Z0-9]{6,20}\.", RegexOptions.CultureInvariant);

    /// <summary>Tipo de movimiento a partir del concepto común N43 y, para los códigos genéricos (00, 99), del texto.</summary>
    public static string Tipo(string? codigo, string? texto, string? nombreSociedad = null)
    {
        var t = (texto ?? "").ToUpperInvariant();
        switch ((codigo ?? "").Trim())
        {
            case "03": return Recibo;
            case "04": return Transferencia;
            case "11" or "12": return t.Contains("REINTEGRO", StringComparison.Ordinal) ? Reintegro : Tarjeta;
            case "17": return Cargo;
            case "01": return Reintegro;
            case "05": return Prestamo;
            case "15": return SeguridadSocial;
        }
        if (t.Contains("RECIBO", StringComparison.Ordinal) || t.Contains(".COR", StringComparison.Ordinal)) return Recibo;
        if (t.Contains("TRANSFERENCIA", StringComparison.Ordinal)) return Transferencia;
        if (t.Contains("TARJ", StringComparison.Ordinal) || t.Contains("COMPRA", StringComparison.Ordinal)) return t.Contains("REINTEGRO", StringComparison.Ordinal) ? Reintegro : Tarjeta;
        if (t.Contains("REINTEGRO", StringComparison.Ordinal)) return Reintegro;
        if (t.Contains("LIQUIDACION", StringComparison.Ordinal)) return Cargo;
        if (PosicionSociedad(texto ?? "", nombreSociedad) >= 0) return Transferencia;
        return Otro;
    }

    /// <summary>Lee el texto de un movimiento. <paramref name="nifsPropios"/>: los de la sociedad (salen en algunos recibos y no son del emisor).</summary>
    public static LecturaBancoN43 Leer(MovimientoBancoN43 m, string? nombreSociedad, IReadOnlyCollection<string>? nifsPropios = null)
    {
        ArgumentNullException.ThrowIfNull(m);
        var texto = Limpiar(m.Texto);
        var mayus = texto.ToUpperInvariant();
        var propios = (nifsPropios ?? []).Select(n => n.Trim().ToUpperInvariant()).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        var tipo = Tipo(m.CodigoConcepto, texto, nombreSociedad);

        string? nifAcreedor = null;
        var sepa = Sepa.Match(mayus);
        if (sepa.Success && !propios.Contains(sepa.Groups[1].Value)) nifAcreedor = sepa.Groups[1].Value;
        // Los NIF con la etiqueta «NIF» delante son del deudor (la sociedad o el sujeto de un tributo), no del emisor.
        var nifs = Nif.Matches(mayus).Where(x => !Etiquetado(mayus, x.Index)).Select(x => x.Groups[1].Value).Where(n => !propios.Contains(n))
            .Distinct(StringComparer.Ordinal).ToList();
        if (nifAcreedor is not null && !nifs.Contains(nifAcreedor)) nifs.Insert(0, nifAcreedor);

        var paypal = mayus.Contains("PAYPAL", StringComparison.Ordinal);
        string? comercio = null;
        string emisor;
        if (paypal && PayPalFinal.Match(texto) is { Success: true } pp && Recortar(pp.Groups[1].Value) is { Length: > 0 } real)
            emisor = "PayPal → " + real;
        else if (SepaCualquiera.Match(mayus) is { Success: true } s && s.Index > 0)
            emisor = SinPrefijos(texto[..s.Index]);
        else if (ReciboSantander.Match(texto) is { Success: true } r)
            emisor = Recortar(r.Groups[1].Value);
        else if (tipo == Tarjeta && CompraTarjeta.Match(texto) is { Success: true } c)
            emisor = comercio = Recortar(c.Groups[1].Value);
        else if (AFavorDe.Match(texto) is { Success: true } a)
            emisor = Recortar(a.Groups[1].Value);
        else if (tipo == Reintegro)
            emisor = "Cajero";
        else if (PosicionSociedad(texto, nombreSociedad) is var p and >= 0)
        {
            var resto = Recortar(texto[(p + LargoSociedad(texto, p, nombreSociedad))..]);
            var guion = resto.LastIndexOf(" - ", StringComparison.Ordinal);
            emisor = guion >= 0 ? Recortar(resto[(guion + 3)..]) : resto;
        }
        else
            emisor = SinPrefijos(texto);
        if (emisor.Length > 80) emisor = emisor[..80].TrimEnd();
        if (!emisor.Any(char.IsLetter)) emisor = SinNombre;

        var factura = Factura.Match(texto) is { Success: true } f ? f.Groups[1].Value.TrimEnd('.', '-', '/') : null;
        string? referencia = factura is not null ? "Factura " + factura
            : Presupuesto.Match(texto) is { Success: true } pr ? Recortar(pr.Groups[1].Value)
            : paypal && Regex.Match(mayus, @"PAYPAL\s+(\d{8,})") is { Success: true } pid ? "PayPal " + pid.Groups[1].Value
            : TarjetaNumero.Match(texto) is { Success: true } tj ? "Tarjeta *" + tj.Groups[1].Value
            : null;
        return new LecturaBancoN43(tipo, emisor, nifAcreedor, nifs, comercio, factura, referencia, paypal);
    }

    /// <summary>Organismo público: el NIF empieza por P (corporación local), Q (organismo autónomo) o S (órgano de la Administración del Estado).</summary>
    public static bool EsOrganismoPublico(string? nif) => nif is { Length: > 0 } && nif.Trim().ToUpperInvariant()[0] is 'P' or 'Q' or 'S';

    /// <summary>Comunidad de propietarios o de bienes (NIF por H o E): suele pasar cuotas sin factura con IVA.</summary>
    public static bool EsComunidad(string? nif) => nif is { Length: > 0 } && nif.Trim().ToUpperInvariant()[0] is 'H' or 'E';

    /// <summary>Palabras significativas del texto, como en Movimientos similares, sin las del nombre de la sociedad (que es el ordenante, no el emisor).</summary>
    public static IReadOnlyList<string> PalabrasEmisor(string? texto, IEnumerable<string>? palabrasExcluidas = null)
    {
        var fuera = (palabrasExcluidas ?? []).ToHashSet(StringComparer.Ordinal);
        return ReglasSimilaresN43.Palabras(texto).Where(p => !fuera.Contains(p)).ToList();
    }

    /// <summary>Texto normalizado para buscar un nombre dentro de otro: sin acentos, en mayúsculas y con un solo espacio entre palabras.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return "";
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.ToUpperInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    // ---------- ayudas ----------

    private static bool Etiquetado(string texto, int posicion)
    {
        var antes = texto[..posicion].TrimEnd(' ', ':', '.');
        return antes.EndsWith("NIF", StringComparison.Ordinal) || antes.EndsWith("DNI", StringComparison.Ordinal) || antes.EndsWith("CIF", StringComparison.Ordinal);
    }

    /// <summary>Quita los caracteres de control y el punto inicial que pone el Santander.</summary>
    private static string Limpiar(string texto) => Recortar(new string(texto.Where(c => !char.IsControl(c)).ToArray()).TrimStart('.', ' '));

    private static string Recortar(string texto) => Regex.Replace(texto, @"\s+", " ").Trim(' ', ',', '.', '-', ':', ';');

    /// <summary>Sin la referencia del adeudo («C0217796.», «000095129792.») ni el «COR»/«CORE» de los adeudos SEPA.</summary>
    private static string SinPrefijos(string texto)
    {
        var t = Recortar(texto);
        var r = Referencia.Match(t);
        if (r.Success) t = t[r.Length..];
        t = Regex.Replace(t, @"^(?:CORE\s*|COR\s+|RECIBO\s+)", "", RegexOptions.CultureInvariant);
        if (t.StartsWith("CORE", StringComparison.Ordinal) && t.Length > 4 && char.IsUpper(t[4])) t = t[4..];
        return Recortar(t);
    }

    /// <summary>Posición en el texto de la primera palabra del nombre de la sociedad (ordenante de las transferencias de La Caixa); -1 si no está.</summary>
    private static int PosicionSociedad(string texto, string? nombreSociedad)
    {
        var primera = ReglasSimilaresN43.Palabras(nombreSociedad).FirstOrDefault(p => p.Length >= 4);
        if (primera is null) return -1;
        var m = Regex.Match(texto, @"\b" + Regex.Escape(primera) + @"\b", Op);
        return m.Success ? m.Index : -1;
    }

    /// <summary>Largo del nombre de la sociedad en el texto: las palabras seguidas que son del nombre (y sus siglas sueltas «S», «L», «Y»).</summary>
    private static int LargoSociedad(string texto, int desde, string? nombreSociedad)
    {
        var nombre = Normalizar(nombreSociedad).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        nombre.UnionWith(["S", "L", "SL", "SA", "SLU", "Y"]);
        var i = desde;
        while (i < texto.Length)
        {
            var m = Regex.Match(texto[i..], @"^\s*([^\s]+)");
            if (!m.Success) break;
            var palabra = Normalizar(m.Groups[1].Value).Replace(" ", "", StringComparison.Ordinal);
            // El nombre de la sociedad puede estar abreviado («SUM. Y SER.»): vale la palabra que empieza por una abreviatura de 3 letras o más.
            if (!nombre.Contains(palabra) && !nombre.Any(n => n.Length >= 3 && palabra.Length > n.Length && palabra.StartsWith(n, StringComparison.Ordinal))) break;
            i += m.Length;
        }
        return i - desde;
    }
}
