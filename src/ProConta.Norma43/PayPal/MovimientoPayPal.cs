using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProConta.Norma43.PayPal;

/// <summary>
/// Un movimiento de la cuenta PayPal tal como lo da el API de búsqueda de transacciones (GET /v1/reporting/transactions, fields=all),
/// solo con los campos que se guardan en MovimientosPayPal (norma43/integracion-con-paypal). <see cref="JsonBruto"/> guarda la
/// transacción entera para la entrega 2, que decidirá qué movimientos son de empresa.
/// </summary>
/// <param name="Fecha">Fecha y hora de inicio, en hora de Madrid.</param>
/// <param name="Importe">Importe con signo, en <paramref name="Moneda"/>: negativo, sale de PayPal; positivo, entra.</param>
/// <param name="Comision">Comisión de PayPal (negativa), si la hay.</param>
/// <param name="ImporteEur">Importe en euros: el mismo si la moneda es EUR; si no, el de la conversión de PayPal, cuando la hay.</param>
/// <param name="ReferenciaBanco">Referencia del banco: en una recarga desde la cuenta bancaria (T0300) es la del cargo en el extracto del banco.</param>
public sealed record MovimientoPayPal(
    string IdTransaccion,
    DateTime Fecha,
    DateTime? FechaActualizacion,
    string Evento,
    string? Estado,
    decimal Importe,
    string Moneda,
    decimal? Comision,
    decimal? ImporteEur,
    string? IdReferencia,
    string? TipoReferencia,
    string? ReferenciaBanco,
    string? NumeroFactura,
    string? NombreContraparte,
    string? CorreoContraparte,
    string? TipoInstrumento,
    string? SubtipoInstrumento,
    string? Articulo,
    string JsonBruto)
{
    /// <summary>Marca puesta a mano en la vista previa (EMPRESA o PARTICULAR); null si manda la regla.</summary>
    public string? Marca { get; init; }
    /// <summary>Línea del extracto de PayPal creada para este movimiento (de un lote no revertido); null si no tiene.</summary>
    public int? IdLineaExtracto { get; init; }
    /// <summary>Línea del banco cruzada con esta recarga o retirada por la referencia bancaria; null si no se ha cruzado.</summary>
    public int? IdLineaBanco { get; init; }
}

/// <summary>Lectura del JSON del API de transacciones de PayPal.</summary>
public static class LectorTransaccionesPayPal
{
    /// <summary>Una página de la búsqueda: sus movimientos y el total de páginas.</summary>
    public static (IReadOnlyList<MovimientoPayPal> Movimientos, int TotalPaginas) LeerPagina(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        if (raiz.ValueKind != JsonValueKind.Object) throw new JsonException("La respuesta no es un objeto.");
        var total = raiz.TryGetProperty("total_pages", out var tp) && tp.ValueKind == JsonValueKind.Number ? tp.GetInt32() : 1;
        var lista = new List<MovimientoPayPal>();
        if (raiz.TryGetProperty("transaction_details", out var detalles) && detalles.ValueKind == JsonValueKind.Array)
            foreach (var t in detalles.EnumerateArray())
                if (Leer(t) is { } m) lista.Add(m);
        return (lista, Math.Max(total, 1));
    }

    /// <summary>Un elemento de «transaction_details»; null si no trae identificador, fecha o importe.</summary>
    public static MovimientoPayPal? Leer(JsonElement t)
    {
        if (!t.TryGetProperty("transaction_info", out var i) || i.ValueKind != JsonValueKind.Object) return null;
        var id = Texto(i, "transaction_id");
        var fecha = Fecha(Texto(i, "transaction_initiation_date"));
        if (id is null || fecha is null || !i.TryGetProperty("transaction_amount", out var importe) || Importe(importe) is not { } valor) return null;
        var moneda = (Texto(importe, "currency_code") ?? "EUR").ToUpperInvariant();
        decimal? comision = i.TryGetProperty("fee_amount", out var fee) ? Importe(fee) : null;

        string? nombre = null, correo = null;
        if (t.TryGetProperty("payer_info", out var p) && p.ValueKind == JsonValueKind.Object)
        {
            correo = Texto(p, "email_address");
            if (p.TryGetProperty("payer_name", out var n) && n.ValueKind == JsonValueKind.Object)
                nombre = Texto(n, "alternate_full_name") ?? Unir(" ", Texto(n, "given_name"), Texto(n, "surname"));
        }
        if (nombre is null && t.TryGetProperty("shipping_info", out var envio) && envio.ValueKind == JsonValueKind.Object) nombre = Texto(envio, "name");

        var articulos = new List<string>();
        if (t.TryGetProperty("cart_info", out var carro) && carro.TryGetProperty("item_details", out var items) && items.ValueKind == JsonValueKind.Array)
            foreach (var it in items.EnumerateArray())
                if (Texto(it, "item_name") is { } nombreArticulo && !articulos.Contains(nombreArticulo)) articulos.Add(nombreArticulo);
        var articulo = articulos.Count > 0 ? string.Join("; ", articulos) : Texto(i, "transaction_subject") ?? Texto(i, "transaction_note");

        return new MovimientoPayPal(
            id, fecha.Value, Fecha(Texto(i, "transaction_updated_date")), Texto(i, "transaction_event_code") ?? "", Texto(i, "transaction_status"),
            valor, moneda, comision, moneda == "EUR" ? valor : null,
            Texto(i, "paypal_reference_id"), Texto(i, "paypal_reference_id_type"), Texto(i, "bank_reference_id"), Recortar(Texto(i, "invoice_id"), 127),
            Recortar(nombre, 150), Recortar(correo, 150), Recortar(Texto(i, "instrument_type"), 50), Recortar(Texto(i, "instrument_sub_type"), 80),
            Recortar(articulo, 255), t.GetRawText());
    }

    /// <summary>
    /// Fecha del API («2026-01-02T10:11:12+0000») en hora de Madrid, la zona del proyecto; null si no se entiende.
    /// </summary>
    public static DateTime? Fecha(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var normal = Regex.Replace(texto.Trim(), @"([+-]\d{2})(\d{2})$", "$1:$2");
        return DateTimeOffset.TryParse(normal, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? TimeZoneInfo.ConvertTime(d, ZonaMadrid).DateTime : null;
    }

    /// <summary>Europe/Madrid (o su equivalente de Windows).</summary>
    public static TimeZoneInfo ZonaMadrid { get; } = BuscarZona();

    private static TimeZoneInfo BuscarZona()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"); }
        catch (TimeZoneNotFoundException) { }
        try { return TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Local; }
    }

    private static decimal? Importe(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("value", out var v)) return null;
        var texto = v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : null;
        return decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static string? Texto(JsonElement e, string nombre) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && s.Trim().Length > 0
            ? s.Trim() : null;

    private static string? Unir(string separador, params string?[] partes)
    {
        var r = string.Join(separador, partes.Where(p => !string.IsNullOrWhiteSpace(p)));
        return r.Length == 0 ? null : r;
    }

    private static string? Recortar(string? s, int maximo) => s is null || s.Length <= maximo ? s : s[..maximo];
}

/// <summary>Troceo del periodo de descarga: el API no admite más de 31 días por búsqueda.</summary>
public static class TramosPayPal
{
    public const int DiasMaximos = 31;

    /// <summary>Tramos consecutivos [desde, hasta) de como mucho <see cref="DiasMaximos"/> días que cubren el periodo; vacío si no hay periodo.</summary>
    public static IReadOnlyList<(DateTime Desde, DateTime Hasta)> Trocear(DateTime desde, DateTime hasta)
    {
        var r = new List<(DateTime, DateTime)>();
        for (var d = desde; d < hasta; d = d.AddDays(DiasMaximos))
            r.Add((d, d.AddDays(DiasMaximos) < hasta ? d.AddDays(DiasMaximos) : hasta));
        return r;
    }
}

/// <summary>
/// Nombre legible de los códigos de evento de PayPal (T0000…), por grupos. Los que no están aquí se ven por su grupo
/// o por el código.
/// </summary>
public static class EventosPayPal
{
    private static readonly Dictionary<string, string> Nombres = new(StringComparer.OrdinalIgnoreCase)
    {
        ["T0000"] = "Pago", ["T0001"] = "Pago masivo", ["T0002"] = "Pago de suscripción", ["T0003"] = "Pago autorizado a comercio",
        ["T0004"] = "Pago en eBay", ["T0005"] = "Pago directo", ["T0006"] = "Pago con PayPal Checkout", ["T0007"] = "Pago en tienda",
        ["T0011"] = "Pago desde el móvil", ["T0013"] = "Donación",
        ["T0200"] = "Conversión de moneda", ["T0300"] = "Recarga desde la cuenta bancaria", ["T0400"] = "Retirada a la cuenta bancaria",
        ["T0403"] = "Retirada a la cuenta bancaria", ["T0600"] = "Abono en la tarjeta", ["T0700"] = "Cargo en la tarjeta",
        ["T0800"] = "Bonificación", ["T0805"] = "Reembolso de compra", ["T1000"] = "Pago de factura",
        ["T1105"] = "Liberación de una retención", ["T1106"] = "Anulación de pago", ["T1107"] = "Devolución de pago",
        ["T1201"] = "Ajuste por contracargo", ["T1501"] = "Retención temporal", ["T1503"] = "Retención liberada",
    };

    private static readonly Dictionary<string, string> Grupos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["T00"] = "Pago", ["T01"] = "Comisión", ["T02"] = "Conversión de moneda", ["T03"] = "Recarga desde el banco", ["T04"] = "Retirada al banco",
        ["T05"] = "Tarjeta de débito", ["T06"] = "Abono en tarjeta", ["T07"] = "Cargo en tarjeta", ["T08"] = "Bonificación", ["T09"] = "Incentivo",
        ["T10"] = "Pago de factura", ["T11"] = "Devolución o anulación", ["T12"] = "Ajuste", ["T13"] = "Autorización", ["T14"] = "Dividendo",
        ["T15"] = "Retención", ["T16"] = "Crédito", ["T17"] = "Retirada", ["T18"] = "Crédito", ["T19"] = "Corrección de cuenta", ["T20"] = "Transferencia",
        ["T21"] = "Reserva", ["T22"] = "Transferencia", ["T30"] = "Financiación", ["T50"] = "Pago", ["T97"] = "Otro", ["T98"] = "Otro", ["T99"] = "Otro",
    };

    /// <summary>«Pago autorizado a comercio (T0003)»; con un código desconocido, su grupo y el código.</summary>
    public static string Nombre(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return "Sin código";
        if (Nombres.TryGetValue(codigo, out var n)) return $"{n} ({codigo})";
        return codigo.Length >= 3 && Grupos.TryGetValue(codigo[..3], out var g) ? $"{g} ({codigo})" : codigo;
    }

    /// <summary>Grupo para filtrar la vista previa.</summary>
    public static GrupoEventoPayPal Grupo(string? codigo) => codigo is null || codigo.Length < 3 ? GrupoEventoPayPal.Otros : codigo[..3].ToUpperInvariant() switch
    {
        "T00" or "T10" or "T50" => GrupoEventoPayPal.PagosYCobros,
        "T03" or "T05" or "T06" or "T07" or "T04" or "T17" => GrupoEventoPayPal.BancoYTarjetas,
        "T02" => GrupoEventoPayPal.Conversiones,
        "T11" or "T12" or "T15" or "T08" => GrupoEventoPayPal.DevolucionesYRetenciones,
        _ => GrupoEventoPayPal.Otros,
    };

    /// <summary>Recarga con la que PayPal cubre un pago: T0300 desde la cuenta bancaria, T0700 con tarjeta.</summary>
    public static bool EsRecarga(string? codigo) => codigo is "T0300" or "T0700";
}

/// <summary>Grupos de eventos de la vista previa.</summary>
public enum GrupoEventoPayPal { PagosYCobros, BancoYTarjetas, Conversiones, DevolucionesYRetenciones, Otros }
