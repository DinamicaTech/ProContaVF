using System.Text.Json;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Confianza y avisos de cada campo reconocido, leídos del log del reconocimiento (FacturasCompra.LOGImportacion,
/// versión 1). Sin log (facturas del ERP o escritas a mano), no hay confianza que enseñar.
/// </summary>
public sealed record ConfianzaCampos(decimal? Nif, decimal? Numero, decimal? Fecha, decimal? Importes, decimal? Global, IReadOnlyList<string> Avisos, string? Fuente)
{
    public static ConfianzaCampos Ninguna { get; } = new(null, null, null, null, null, [], null);

    /// <summary>Campos leídos con una plantilla del proveedor (nif, numero, fecha, total).</summary>
    public IReadOnlyList<string> Plantilla { get; init; } = [];

    public bool EsPlantilla(string campo) => Plantilla.Contains(campo);

    /// <summary>Marcas del candidato que obligan a revisar (varias facturas en el PDF, OCR pendiente, divisa sin cambio).</summary>
    public bool PosiblesVariasFacturas { get; init; }
    public bool RequiereOcr { get; init; }
    public bool DivisaSinCambio { get; init; }

    /// <summary>Confianza mínima para aceptar una lectura sin revisar (la de la configuración por defecto del reconocimiento).</summary>
    public const decimal UmbralAceptacion = 0.9m;

    /// <summary>
    /// Por qué el reconocimiento dejó la factura «Por revisar» (compras/pantallas 2026-12-06), en palabras del operador: confianza
    /// baja (y en qué campos), varias facturas en el PDF, OCR o divisa. Los avisos del reconocimiento se enseñan aparte.
    /// </summary>
    public IReadOnlyList<string> MotivosRevision()
    {
        var l = new List<string>();
        if (PosiblesVariasFacturas) l.Add("el PDF parece traer más de una factura (si es así, usa «Separar facturas…»)");
        if (RequiereOcr) l.Add("el PDF no tiene texto y no se ha podido leer con OCR");
        if (DivisaSinCambio) l.Add("está en otra moneda y no hay cambio oficial para su fecha");
        var bajos = new[] { ("el NIF", Nif), ("el número", Numero), ("la fecha", Fecha), ("los importes", Importes) }
            .Where(x => x.Item2 is { } c && c < UmbralAceptacion)
            .Select(x => $"{x.Item1} ({Math.Round(x.Item2!.Value * 100m):0} %)").ToList();
        if (Global is { } g && g < UmbralAceptacion)
            l.Add($"la confianza del reconocimiento es del {Math.Round(g * 100m):0} %, por debajo del {UmbralAceptacion * 100m:0} %" +
                  (bajos.Count > 0 ? $"; los campos menos seguros son {string.Join(", ", bajos)}" : ""));
        else if (bajos.Count > 0)
            l.Add($"hay campos leídos con poca seguridad: {string.Join(", ", bajos)}");
        return l;
    }

    public static ConfianzaCampos DesdeLog(string? log)
    {
        if (string.IsNullOrWhiteSpace(log)) return Ninguna;
        try
        {
            using var doc = JsonDocument.Parse(log);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) return Ninguna;
            var candidato = raiz.TryGetProperty("candidato", out var c) && c.ValueKind == JsonValueKind.Object ? c : default;
            decimal? D(JsonElement e, string nombre) =>
                e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;
            var avisos = raiz.TryGetProperty("advertencias", out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                : [];
            var fuente = raiz.TryGetProperty("fuenteElegida", out var f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
            var plantilla = candidato.ValueKind == JsonValueKind.Object && candidato.TryGetProperty("CamposPlantilla", out var cp) && cp.ValueKind == JsonValueKind.Array
                ? cp.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                : [];
            bool B(JsonElement e, string nombre) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.True;
            bool Nulo(JsonElement e, string nombre) => e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(nombre, out var v) || v.ValueKind == JsonValueKind.Null;
            return new ConfianzaCampos(D(candidato, "ConfianzaNif"), D(candidato, "ConfianzaNumero"), D(candidato, "ConfianzaFecha"),
                D(candidato, "ConfianzaImportes"), D(raiz, "confianza"), avisos, fuente)
            {
                Plantilla = plantilla,
                PosiblesVariasFacturas = B(candidato, "PosiblesMultiplesFacturas"),
                RequiereOcr = B(candidato, "RequiereOcr") && !string.Equals(fuente, "ocr", StringComparison.OrdinalIgnoreCase),
                DivisaSinCambio = B(candidato, "RequiereConversionDivisa") && Nulo(candidato, "ImporteTotalEuros")
            };
        }
        catch (JsonException)
        {
            return Ninguna;
        }
    }
}
