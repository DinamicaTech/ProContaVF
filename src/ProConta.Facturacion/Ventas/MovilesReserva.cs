namespace ProConta.Facturacion.Ventas;

/// <summary>El móvil de WhatsApp de una reserva (integraciones/whatsapp E5).</summary>
public static class MovilesReserva
{
    /// <summary>
    /// El teléfono como móvil para WhatsApp, «+» y las cifras con su prefijo de país, o null si no lo parece. Airbnb lo da sin «+» (de 11 a 15 cifras,
    /// ya con el prefijo) y Booking con él; un móvil español de 9 cifras (6 o 7) recibe el +34. Las mismas reglas que el número de WhatsApp.
    /// </summary>
    public static string? Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        if (t.Any(ch => !char.IsAsciiDigit(ch) && ch is not ('+' or ' ' or '-' or '.' or '(' or ')'))) return null;
        var conMas = t.StartsWith('+') || t.StartsWith("00", StringComparison.Ordinal);
        var cifras = new string(t.Where(char.IsAsciiDigit).ToArray());
        if (t.StartsWith("00", StringComparison.Ordinal)) cifras = cifras[2..];
        if (!conMas && cifras.Length == 9 && cifras[0] is '6' or '7') cifras = "34" + cifras;
        else if (!conMas && cifras.Length is < 11 or > 15) return null;
        else if (conMas && cifras.Length is < 8 or > 15) return null;
        return "+" + cifras;
    }
}
