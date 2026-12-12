namespace ProConta.Compras.Facturas;

/// <summary>
/// Regla única de «mismo NIF» para reconocer al proveedor en compras (compras/pantallas 2026-12-12): sin espacios, puntos,
/// guiones ni otros separadores, sin distinguir mayúsculas y sin el prefijo de país ES delante de un NIF español
/// («ESW0184081H» es el mismo que «W0184081H»). Los prefijos de otros países se conservan: ahí el número de IVA es otro.
/// </summary>
public static class ComparadorNif
{
    /// <summary>Clave de comparación del NIF: solo letras y cifras, en mayúsculas y sin el prefijo ES; vacía si no hay NIF.</summary>
    public static string Clave(string? nif)
    {
        var t = new string((nif ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return t.Length == 11 && t.StartsWith("ES", StringComparison.Ordinal) ? t[2..] : t;
    }

    /// <summary>¿Es el mismo NIF? Dos NIF vacíos no son el mismo.</summary>
    public static bool Mismo(string? a, string? b)
    {
        var x = Clave(a);
        return x.Length > 0 && x == Clave(b);
    }
}
