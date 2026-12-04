using System.Globalization;
using System.Text.Json;

namespace ProConta.Facturacion.Programadas.Revision;

/// <summary>Un dato publicado de un índice: el mes al que corresponde (día 1) y la variación anual en tanto por cien.</summary>
public sealed record DatoIndice(string Indice, DateTime Mes, decimal Porcentaje, string Serie);

/// <summary>Consulta del último dato publicado de un índice. Null si la fuente no lo da.</summary>
public interface IClienteIndices
{
    Task<DatoIndice?> UltimoAsync(string indice, CancellationToken c = default);
}

/// <summary>
/// Servicio público JSON del INE (Tempus3, sin claves): IPC general nacional, variación anual (serie IPC290750, base 2025, tabla
/// 76134) e IRAV, variación anual (serie IRAV1, operación 481). Pide los últimos datos de la serie y toma el más reciente
/// definitivo o provisional: el avance (FK_TipoDato 3, el IPC adelantado de fin de mes) no se usa, porque no es el índice publicado.
/// </summary>
public sealed class ClienteIndicesIne(HttpClient http) : IClienteIndices
{
    public const string SerieIpc = "IPC290750";
    public const string SerieIrav = "IRAV1";
    public const string UrlBase = "https://servicios.ine.es/wstempus/js/ES/DATOS_SERIE/";

    public static string Serie(string indice) => indice == IndicesRevision.Irav ? SerieIrav : SerieIpc;

    public async Task<DatoIndice?> UltimoAsync(string indice, CancellationToken c = default)
    {
        var serie = Serie(indice);
        var json = await http.GetStringAsync($"{UrlBase}{serie}?nult=3", c).ConfigureAwait(false);
        return LectorIne.Ultimo(indice, serie, json);
    }
}

/// <summary>Lectura del JSON de DATOS_SERIE del INE (sin red, para las pruebas).</summary>
public static class LectorIne
{
    /// <summary>Tipo de dato «avance» del INE: no se usa para revisar rentas.</summary>
    public const int TipoAvance = 3;

    private static readonly TimeZoneInfo Madrid = BuscarMadrid();

    private static TimeZoneInfo BuscarMadrid()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"); }
    }

    /// <summary>El dato más reciente que no es avance; null si la serie no trae ninguno.</summary>
    public static DatoIndice? Ultimo(string indice, string serie, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().FirstOrDefault() : doc.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object || !raiz.TryGetProperty("Data", out var datos) || datos.ValueKind != JsonValueKind.Array) return null;
        DatoIndice? mejor = null;
        foreach (var d in datos.EnumerateArray())
        {
            if (d.TryGetProperty("FK_TipoDato", out var tipo) && tipo.ValueKind == JsonValueKind.Number && tipo.GetInt32() == TipoAvance) continue;
            if (d.TryGetProperty("Secreto", out var secreto) && secreto.ValueKind == JsonValueKind.True) continue;
            if (!d.TryGetProperty("Valor", out var valor) || valor.ValueKind != JsonValueKind.Number) continue;
            var mes = Mes(d);
            if (mes is null) continue;
            var dato = new DatoIndice(indice, mes.Value, valor.GetDecimal(), serie);
            if (mejor is null || dato.Mes > mejor.Mes) mejor = dato;
        }
        return mejor;
    }

    /// <summary>Mes del dato: año y periodo (1 a 12) o, si faltan, la fecha en milisegundos pasada a la hora de Madrid.</summary>
    private static DateTime? Mes(JsonElement d)
    {
        if (d.TryGetProperty("Anyo", out var anyo) && anyo.ValueKind == JsonValueKind.Number &&
            d.TryGetProperty("FK_Periodo", out var periodo) && periodo.ValueKind == JsonValueKind.Number && periodo.GetInt32() is >= 1 and <= 12)
            return new DateTime(anyo.GetInt32(), periodo.GetInt32(), 1);
        if (d.TryGetProperty("Fecha", out var fecha) && fecha.ValueKind == JsonValueKind.Number)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(fecha.GetInt64()).UtcDateTime, Madrid);
            return new DateTime(local.Year, local.Month, 1);
        }
        return null;
    }

    /// <summary>Texto del dato para la pantalla: «IPC de octubre 2026: 4,9 %».</summary>
    public static string Texto(DatoIndice d) =>
        $"{d.Indice} de {CalculoRevision.TextoMes(d.Mes)}: {d.Porcentaje.ToString("0.0#", CultureInfo.GetCultureInfo("es-ES"))} %";
}
