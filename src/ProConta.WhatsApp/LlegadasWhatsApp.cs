using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProConta.Datos.Persistencia;

namespace ProConta.WhatsApp;

/// <summary>A quién se avisa de las llegadas: un tercero de «Nuki · Avisos por WhatsApp» y su primer móvil activo con la casilla WhatsApp.</summary>
public sealed record DestinatarioLlegada(
    [property: JsonPropertyName("idTercero")] int IdTercero,
    [property: JsonPropertyName("nombre")] string Nombre,
    [property: JsonPropertyName("movil")] string Movil);

/// <summary>Una reserva con código de Nuki que el intermediario vigila: los datos del aviso y el código que hay que buscar en el registro.</summary>
public sealed record ReservaLlegada(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("huesped")] string Huesped,
    [property: JsonPropertyName("piso")] string Piso,
    [property: JsonPropertyName("referencia")] string Referencia,
    [property: JsonPropertyName("entrada")] string Entrada,
    [property: JsonPropertyName("salida")] string Salida,
    [property: JsonPropertyName("desdeUtc")] string DesdeUtc,
    [property: JsonPropertyName("hastaUtc")] string HastaUtc,
    [property: JsonPropertyName("cerradura")] string Cerradura,
    [property: JsonPropertyName("autorizacion")] string Autorizacion);

/// <summary>La plantilla con que se avisa (aviso_llegada, aprobada) y su idioma en Meta.</summary>
public sealed record PlantillaLlegada([property: JsonPropertyName("nombre")] string Nombre, [property: JsonPropertyName("idioma")] string Idioma);

/// <summary>Una cerradura de «Nuki · Cerraduras» cuyo estado vigila el intermediario: su id en Nuki y el piso (o su nombre en Nuki).</summary>
public sealed record CerraduraVigilada([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("nombre")] string Nombre);

/// <summary>Lo que el programa deja en llegadas/reservas.json para el intermediario.</summary>
public sealed record PublicacionLlegadas(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("idNumero")] string? IdNumero,
    [property: JsonPropertyName("plantilla")] PlantillaLlegada? Plantilla,
    [property: JsonPropertyName("destinatarios")] IReadOnlyList<DestinatarioLlegada> Destinatarios,
    [property: JsonPropertyName("reservas")] IReadOnlyList<ReservaLlegada> Reservas)
{
    /// <summary>Avisos de cerradura: las cerraduras que vigilar.</summary>
    [JsonPropertyName("cerraduras")] public IReadOnlyList<CerraduraVigilada> Cerraduras { get; init; } = [];
    /// <summary>Avisos de cerradura: a quién (función AVISO_CERRADURA).</summary>
    [JsonPropertyName("destinatariosCerradura")] public IReadOnlyList<DestinatarioLlegada> DestinatariosCerradura { get; init; } = [];
    /// <summary>Avisos de cerradura: la plantilla aviso_cerradura aprobada, en cada idioma que haya.</summary>
    [JsonPropertyName("plantillasCerradura")] public IReadOnlyList<PlantillaLlegada> PlantillasCerradura { get; init; } = [];
}

/// <summary>Un aviso de cerradura que ha mandado (o no) el intermediario, tal como lo deja en llegadas/avisos-cerradura/.</summary>
public sealed record AvisoCerraduraEnviado(string Cerradura, string Incidencia, string Movil, int? IdTercero, string Plantilla, string Idioma,
    IReadOnlyList<string> Valores, string? IdMeta, string? Error, DateTime Fecha);

/// <summary>Un aviso que ha mandado (o no ha podido mandar) el intermediario, tal como lo deja en llegadas/avisos/.</summary>
public sealed record AvisoLlegadaEnviado(int IdReserva, string Movil, int? IdTercero, string Plantilla, string Idioma, IReadOnlyList<string> Valores, string? IdMeta,
    string? Error, DateTime Fecha, DateTime? LlegadaUtc, string? Hora);

/// <summary>
/// Aviso de la primera entrada de cada huésped por Nuki (integraciones/whatsapp E6, propietario 2026-12-28 09:22: sondeo desde AWS cada 2 minutos,
/// a los terceros que lo pidan, plantilla aviso_llegada, solo la primera entrada y a cualquier hora). El intermediario de AWS hace el trabajo,
/// también con el programa cerrado; el programa solo le deja la lista de reservas que vigilar y recoge lo que ha enviado.
/// </summary>
public static class LlegadasWhatsApp
{
    public const string NombrePlantilla = "aviso_llegada";
    public const string ClaveReservas = "llegadas/reservas.json";
    public const string PrefijoAvisos = "llegadas/avisos/";
    public const string TipoOrigen = "AvisoLlegada";
    /// <summary>Función de NukiTercerosWhatsApp de quien recibe el aviso (FuncionesTercerosNuki.AvisoLlegada).</summary>
    public const string FuncionAviso = "AVISO_LLEGADA";
    /// <summary>Función de NukiTercerosWhatsApp de quien recibe los avisos de batería baja y de cerradura sin conexión.</summary>
    public const string FuncionCerradura = "AVISO_CERRADURA";
    public const string NombrePlantillaCerradura = "aviso_cerradura";
    public const string PrefijoAvisosCerradura = "llegadas/avisos-cerradura/";
    public const string TipoOrigenCerradura = "AvisoCerradura";
    /// <summary>Reservas que se publican: las que están en curso y las que entran en los próximos 14 días (por si el programa no se abre en unos días).</summary>
    public const int DiasAntes = 14;
    private const string SinIdTodavia = "?";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly TimeZoneInfo Madrid = ZonaMadrid();

    // ---------- lo que se publica ----------

    /// <summary>La plantilla aprobada aviso_llegada, mejor en español; null si no está o no está aprobada (el intermediario no avisa).</summary>
    public static PlantillaLlegada? Plantilla(IEnumerable<PlantillaWhatsApp> plantillas) =>
        plantillas.Where(p => string.Equals(p.Nombre, NombrePlantilla, StringComparison.OrdinalIgnoreCase) && p.Aprobada)
            .OrderByDescending(p => p.EsDelIdioma("es")).Select(p => new PlantillaLlegada(p.Nombre, p.Idioma)).FirstOrDefault();

    /// <summary>
    /// Los terceros activos de la sociedad en «Nuki · Avisos por WhatsApp» (NukiTercerosWhatsApp) con esa función y un móvil activo con la casilla
    /// WhatsApp (el primero), con su nombre de pila. Sirve para cualquier función de la tabla.
    /// </summary>
    public static async Task<IReadOnlyList<DestinatarioLlegada>> DestinatariosAsync(ISesionDatos s, string idSociedad, string funcion = FuncionAviso)
    {
        if (!s.LeerEsquema().ExisteTabla("NukiTercerosWhatsApp")) return [];
        var terceros = await s.ConsultarAsync(
            "SELECT t.IdTercero, t.Nombre, t.NombrePersona, t.NombreComercial FROM NukiTercerosWhatsApp AS n INNER JOIN Terceros AS t ON t.IdTercero = n.IdTercero " +
            "WHERE n.IdSociedad = ? AND n.Funcion = ? AND n.Activo = True AND t.Activo = True ORDER BY n.IdNukiTerceroWhatsApp",
            f => (Id: f.Entero("IdTercero"), Nombre: f.Texto("Nombre"), Persona: f.Texto("NombrePersona"), Comercial: f.Texto("NombreComercial")), idSociedad, funcion);
        var lista = new List<DestinatarioLlegada>();
        foreach (var t in terceros)
        {
            var moviles = await RepositorioWhatsApp.MovilesAsync(s, t.Id);
            if (moviles.Count == 0) continue;
            var nombre = new[] { t.Persona, t.Comercial, t.Nombre }.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim() ?? "";
            lista.Add(new DestinatarioLlegada(t.Id, nombre, moviles[0].Movil));
        }
        return lista.DistinctBy(d => d.Movil).ToList();
    }

    private sealed record FilaReserva(int Id, string? Titular, string? Referencia, string? Origen, string? Piso, DateTime Entrada, DateTime? Fin, double Noches,
        string Cerradura, string Autorizacion);

    /// <summary>
    /// Reservas no anuladas, sin avisar todavía, con código de Nuki ya creado en la cerradura vinculada a su piso, que están en curso o entran en los
    /// próximos <see cref="DiasAntes"/> días. La estancia va del principio del día de entrada al final del de salida, en hora de Madrid.
    /// </summary>
    public static async Task<IReadOnlyList<ReservaLlegada>> ReservasAsync(ISesionDatos s, string idSociedad, DateTime hoy)
    {
        var filas = await s.ConsultarAsync(
            "SELECT v.IdVentaPorFacturar, v.Titular, v.Referencia, o.Nombre AS Origen, a.Nombre AS Piso, v.FechaReferencia, v.FechaFin, v.Cantidad, " +
            "c.IdSmartlock, v.IdAutorizacionNuki " +
            "FROM ((VentasPorFacturar AS v INNER JOIN CerradurasNuki AS c ON (c.IdActivo = v.IdActivo AND c.IdSociedad = v.IdSociedad)) " +
            "LEFT JOIN Activos AS a ON a.IdActivo = v.IdActivo) LEFT JOIN OrigenesVenta AS o ON o.IdOrigenVenta = v.IdOrigenVenta " +
            "WHERE v.IdSociedad = ? AND v.Anulada = False AND v.AvisoLlegada IS NULL AND v.IdAutorizacionNuki IS NOT NULL AND v.IdAutorizacionNuki <> '' " +
            "AND v.IdAutorizacionNuki <> ? AND v.FechaReferencia >= ? AND v.FechaReferencia <= ? ORDER BY v.FechaReferencia, v.IdVentaPorFacturar",
            f => new FilaReserva(f.Entero("IdVentaPorFacturar"), f.Texto("Titular"), f.Texto("Referencia"), f.Texto("Origen"), f.Texto("Piso"), f.Fecha("FechaReferencia"),
                f.FechaNula("FechaFin"), f.DecimalNulo("Cantidad") is decimal n ? (double)n : 1, f.Texto("IdSmartlock")?.Trim() ?? "", f.Texto("IdAutorizacionNuki")?.Trim() ?? ""),
            idSociedad, SinIdTodavia, hoy.Date.AddDays(-60), hoy.Date.AddDays(DiasAntes));
        return filas.Select(f => (f, Salida: Salida(f.Entrada, f.Fin, f.Noches))).Where(x => x.Salida >= hoy.Date && x.f.Cerradura.Length > 0)
            .Select(x => new ReservaLlegada(x.f.Id, Texto(x.f.Titular, "Huésped sin nombre"), Texto(x.f.Piso, "su piso"), Referencia(x.f.Referencia, x.f.Origen, x.f.Id),
                x.f.Entrada.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), x.Salida.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                FechaApi(AUtc(x.f.Entrada.Date)), FechaApi(AUtc(x.Salida.AddDays(1)).AddMilliseconds(-1)), x.f.Cerradura, x.f.Autorizacion))
            .ToList();
    }

    /// <summary>Día de salida: la fecha de salida o, sin ella, la entrada más sus noches (al menos una), como CalendarioReservas.Salida.</summary>
    public static DateTime Salida(DateTime entrada, DateTime? fin, double noches) =>
        fin is DateTime f && f.Date > entrada.Date ? f.Date : entrada.Date.AddDays(Math.Max(1, (int)Math.Round(noches)));

    /// <summary>Referencia y plataforma: «HM5Q8 (Airbnb)»; sin referencia, el número de la venta.</summary>
    public static string Referencia(string? referencia, string? origen, int id)
    {
        var r = string.IsNullOrWhiteSpace(referencia) ? $"venta {id}" : referencia.Trim();
        return string.IsNullOrWhiteSpace(origen) ? r : $"{r} ({origen.Trim()})";
    }

    private static string Texto(string? t, string siVacio) => string.IsNullOrWhiteSpace(t) ? siVacio : t.Trim();

    /// <summary>Todo lo que se publica para la sociedad.</summary>
    public static async Task<PublicacionLlegadas> PublicacionAsync(ISesionDatos s, string idSociedad, string? idNumero, DateTime hoy)
    {
        var plantillas = await RepositorioWhatsApp.PlantillasAsync(s, idSociedad);
        return new(1, idNumero?.Trim(), Plantilla(plantillas), await DestinatariosAsync(s, idSociedad), await ReservasAsync(s, idSociedad, hoy))
        {
            Cerraduras = await CerradurasAsync(s, idSociedad),
            DestinatariosCerradura = await DestinatariosAsync(s, idSociedad, FuncionCerradura),
            PlantillasCerradura = plantillas.Where(p => string.Equals(p.Nombre, NombrePlantillaCerradura, StringComparison.OrdinalIgnoreCase) && p.Aprobada)
                .Select(p => new PlantillaLlegada(p.Nombre, p.Idioma)).ToList(),
        };
    }

    /// <summary>Las cerraduras de «Nuki · Cerraduras» de la sociedad, con el nombre del piso o, sin piso, el de Nuki.</summary>
    public static Task<IReadOnlyList<CerraduraVigilada>> CerradurasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync(
            "SELECT c.IdSmartlock, c.NombreNuki, a.Nombre AS Piso FROM CerradurasNuki AS c LEFT JOIN Activos AS a ON a.IdActivo = c.IdActivo " +
            "WHERE c.IdSociedad = ? ORDER BY c.IdSmartlock",
            f => new CerraduraVigilada(f.Texto("IdSmartlock")?.Trim() ?? "", Texto(f.Texto("Piso"), Texto(f.Texto("NombreNuki"), "la cerradura"))), idSociedad);

    public static string Serializar(PublicacionLlegadas p) => JsonSerializer.Serialize(p, Json);

    // ---------- lo que se recoge ----------

    /// <summary>Lee un aviso de llegadas/avisos/; null si no se entiende.</summary>
    public static AvisoLlegadaEnviado? LeerAviso(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || Entero(r, "reserva") is not int reserva || Cadena(r, "movil") is not { Length: > 0 } movil) return null;
            var valores = r.TryGetProperty("parametros", out var ps) && ps.ValueKind == JsonValueKind.Array
                ? ps.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : p.GetRawText()).ToList() : [];
            return new AvisoLlegadaEnviado(reserva, movil, Entero(r, "idTercero"), Cadena(r, "plantilla") ?? NombrePlantilla, Cadena(r, "idioma") ?? "es", valores,
                Cadena(r, "wamid"), Cadena(r, "error"), FechaLocal(Cadena(r, "fecha")) ?? DateTime.Now, FechaUtc(Cadena(r, "llegadaUtc")), Cadena(r, "hora"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Apunta un aviso en la BD: el mensaje en el historial (en la conversación de la destinataria, con su estado), la fecha del aviso en la reserva y,
    /// si la reserva aún no tiene hora de llegada, la del primer uso del código. Si el mensaje ya estaba (mismo id de Meta), no lo repite.
    /// </summary>
    public static async Task AplicarAsync(ISesionDatos s, string idSociedad, AvisoLlegadaEnviado a, PlantillaWhatsApp? plantilla)
    {
        if (a.IdMeta is { Length: > 0 } wamid && await RepositorioWhatsApp.MensajePorIdMetaAsync(s, idSociedad, wamid) is not null) return;
        var texto = plantilla is not null ? plantilla.Componer(ServicioWhatsApp.ValoresAviso(plantilla, a.Valores)) : string.Join(" · ", a.Valores);
        var valores = plantilla is not null ? ServicioWhatsApp.ValoresAviso(plantilla, a.Valores) : null;
        var existeTercero = a.IdTercero is int t && Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", t) ?? 0) > 0;
        await RepositorioWhatsApp.InsertarAsync(s, idSociedad, new MensajeWhatsApp(0, existeTercero ? a.IdTercero : null, a.Movil, true, "Plantilla", a.Plantilla, a.Idioma, texto,
            a.IdMeta, a.IdMeta is null ? EstadoMensajeWhatsApp.Fallido : EstadoMensajeWhatsApp.Enviado, a.Error, a.Fecha, a.IdMeta is null ? a.Fecha : null, "Intermediario de AWS")
        { TipoOrigen = TipoOrigen, IdOrigen = a.IdReserva }, valores);
        await s.EjecutarAsync("UPDATE VentasPorFacturar SET AvisoLlegada = ? WHERE IdVentaPorFacturar = ? AND AvisoLlegada IS NULL", a.Fecha, a.IdReserva);
        if (a.LlegadaUtc is DateTime llegada)
            await s.EjecutarAsync("UPDATE VentasPorFacturar SET HoraLlegada = ? WHERE IdVentaPorFacturar = ? AND (HoraLlegada IS NULL OR HoraLlegada = '')",
                AMadrid(llegada).ToString("HH:mm", CultureInfo.InvariantCulture), a.IdReserva);
    }

    /// <summary>Lee un aviso de llegadas/avisos-cerradura/; null si no se entiende.</summary>
    public static AvisoCerraduraEnviado? LeerAvisoCerradura(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || Cadena(r, "cerradura") is not { Length: > 0 } cerradura || Cadena(r, "movil") is not { Length: > 0 } movil) return null;
            var valores = r.TryGetProperty("parametros", out var ps) && ps.ValueKind == JsonValueKind.Array
                ? ps.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : p.GetRawText()).ToList() : [];
            return new AvisoCerraduraEnviado(cerradura, Cadena(r, "incidencia") ?? "", movil, Entero(r, "idTercero"), Cadena(r, "plantilla") ?? NombrePlantillaCerradura,
                Cadena(r, "idioma") ?? "es", valores, Cadena(r, "wamid"), Cadena(r, "error"), FechaLocal(Cadena(r, "fecha")) ?? DateTime.Now);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Apunta un aviso de cerradura en el historial de WhatsApp de quien lo recibe (origen AvisoCerradura, con la cerradura). No lo repite.</summary>
    public static async Task AplicarAsync(ISesionDatos s, string idSociedad, AvisoCerraduraEnviado a, PlantillaWhatsApp? plantilla)
    {
        if (a.IdMeta is { Length: > 0 } wamid && await RepositorioWhatsApp.MensajePorIdMetaAsync(s, idSociedad, wamid) is not null) return;
        var valores = plantilla is not null ? ServicioWhatsApp.ValoresAviso(plantilla, a.Valores) : null;
        var texto = plantilla is not null ? plantilla.Componer(valores!) : string.Join(" · ", a.Valores);
        var existeTercero = a.IdTercero is int t && Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", t) ?? 0) > 0;
        var idCerradura = await s.EscalarAsync("SELECT MIN(IdCerraduraNuki) FROM CerradurasNuki WHERE IdSociedad = ? AND IdSmartlock = ?", idSociedad, a.Cerradura);
        await RepositorioWhatsApp.InsertarAsync(s, idSociedad, new MensajeWhatsApp(0, existeTercero ? a.IdTercero : null, a.Movil, true, "Plantilla", a.Plantilla, a.Idioma, texto,
            a.IdMeta, a.IdMeta is null ? EstadoMensajeWhatsApp.Fallido : EstadoMensajeWhatsApp.Enviado, a.Error, a.Fecha, a.IdMeta is null ? a.Fecha : null, "Intermediario de AWS")
        { TipoOrigen = TipoOrigenCerradura, IdOrigen = idCerradura is null or DBNull ? null : Convert.ToInt32(idCerradura, CultureInfo.InvariantCulture) }, valores);
    }

    // ---------- fechas ----------

    public static DateTime AUtc(DateTime madrid)
    {
        var local = DateTime.SpecifyKind(madrid, DateTimeKind.Unspecified);
        if (Madrid.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, Madrid);
    }

    public static DateTime AMadrid(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Madrid);

    public static string FechaApi(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static DateTime? FechaUtc(string? texto) =>
        DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.UtcDateTime : null;

    private static DateTime? FechaLocal(string? texto) => FechaUtc(texto) is DateTime u ? AMadrid(u) : null;

    private static TimeZoneInfo ZonaMadrid()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        }
    }

    private static string? Cadena(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null } : null;

    private static int? Entero(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) && (v.ValueKind == JsonValueKind.Number ? v.TryGetInt32(out var n) : int.TryParse(v.GetString(), out n)) ? n : null;
}
