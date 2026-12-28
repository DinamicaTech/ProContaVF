using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>Reserva tal como la da la API de propietario de Avaibook (GET /api/owner/bookings/), solo con los campos que se usan.</summary>
public sealed record ReservaAvaibook(
    string Id,
    string? ExternalId,
    string? Status,
    string? Origin,
    string? PartnerName,
    DateTime CheckIn,
    DateTime? CheckOut,
    string? AccommodationId,
    string? AccommodationName,
    decimal TotalAmount,
    decimal? PartnerFee,
    string? TravellerName,
    string? TravellerEmail = null,
    string? TravellerPhone = null,
    int? NumberOfGuests = null)
{
    public bool Cancelada => string.Equals(Status, "CANCELLED", StringComparison.OrdinalIgnoreCase);

    /// <summary>Confirmada o cancelada; las pendientes de propietario o de pago aún no son una venta.</summary>
    public bool Firme => Cancelada || string.Equals(Status, "CONFIRMED", StringComparison.OrdinalIgnoreCase);

    /// <summary>Identificador estable de la reserva: el externalId de la plataforma o, si no lo tiene, el id de Avaibook.</summary>
    public string Clave => string.IsNullOrWhiteSpace(ExternalId) ? $"AB-{Id}" : ExternalId.Trim();

    /// <summary>
    /// El id de Avaibook, si tiene la forma del código de reserva de su web (10 cifras hexadecimales, la columna Id de sus informes); si no, null
    /// (facturacion/reservas/impuesto-turistico).
    /// </summary>
    public string? CodigoWeb => System.Text.RegularExpressions.Regex.IsMatch(Id ?? "", "^[0-9A-Fa-f]{10}$") ? Id.ToUpperInvariant() : null;

    public int Noches => CheckOut is DateTime s && s.Date > CheckIn.Date ? (s.Date - CheckIn.Date).Days : 1;

    /// <summary>Huella de los datos que importan para facturar: si cambia, la reserva ha cambiado en Avaibook.</summary>
    public string Huella()
    {
        var texto = string.Join("|", Status, PartnerName, CheckIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            CheckOut?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), AccommodationId,
            TotalAmount.ToString("0.00", CultureInfo.InvariantCulture), PartnerFee?.ToString("0.00", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)))[..32];
    }
}

/// <summary>Acceso a la API de Avaibook (para poder probar el importador sin red).</summary>
public interface IClienteAvaibook
{
    /// <summary>Reservas con fecha de entrada entre las dos fechas (incluidas); como mucho un año por consulta.</summary>
    Task<Resultado<IReadOnlyList<ReservaAvaibook>>> ReservasAsync(string direccion, string token, DateTime entradaDesde, DateTime entradaHasta, CancellationToken cancelacion = default);

    /// <summary>
    /// Deja un mensaje en la conversación de una reserva (POST /api/owner/messages/ con booking_id y message, hasta 3.200 caracteres;
    /// enlace-para-el-huesped 2026-12-23 09:35). Por defecto no está disponible.
    /// </summary>
    Task<Resultado> EnviarMensajeAsync(string direccion, string token, string idReserva, string mensaje, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado.Fallo(new Error("Avaibook.SinMensajes", "Este acceso a Avaibook no envía mensajes.", null, null,
            "Usa «Copiar enlace de cobro» y pégalo en el chat de la reserva.")));

    /// <summary>
    /// Una página de la conversación de una reserva (GET /api/owner/messages/booking/{id}?page=&amp;limit=, hasta 100 por página; integraciones/whatsapp
    /// E5, comprobado en vivo el 2026-12-27: trae lo hablado en Airbnb y Booking). Por defecto no está disponible.
    /// </summary>
    Task<Resultado<PaginaMensajesAvaibook>> MensajesAsync(string direccion, string token, string idReserva, int pagina, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado<PaginaMensajesAvaibook>.Fallo(new Error("Avaibook.SinMensajes", "Este acceso a Avaibook no lee mensajes.", null, null,
            "Consulta la conversación en Avaibook.")));

    /// <summary>
    /// Si un alojamiento está libre la noche que empieza en <paramref name="noche"/> (GET /accommodations/{id}/availability/ con la salida al día siguiente:
    /// 1 libre, 0 ocupado, 2 parcial; integraciones/avaibook). Por defecto no está disponible.
    /// </summary>
    Task<Resultado<int>> DisponibilidadAsync(string direccion, string token, string idAlojamiento, DateTime noche, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado<int>.Fallo(SinCalendario()));

    /// <summary>Bloquea esa noche en el calendario (POST /accommodations/{id}/calendar/ con la misma fecha de inicio y fin; 201). Por defecto no está disponible.</summary>
    Task<Resultado> BloquearNocheAsync(string direccion, string token, string idAlojamiento, DateTime noche, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado.Fallo(SinCalendario()));

    /// <summary>Libera esa noche (DELETE /accommodations/{id}/calendar/?startDate=&amp;endDate=, la misma fecha; 200). Por defecto no está disponible.</summary>
    Task<Resultado> LiberarNocheAsync(string direccion, string token, string idAlojamiento, DateTime noche, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado.Fallo(SinCalendario()));

    private static Error SinCalendario() => new("Avaibook.SinCalendario", "Este acceso a Avaibook no cambia el calendario.", null, null,
        "Cierra la noche a mano en el calendario de Avaibook.");
}

/// <summary>Un mensaje de la conversación de una reserva en Avaibook: solo trae fecha, remitente (GUEST, OWNER o DEFAULT) y texto.</summary>
public sealed record MensajeAvaibookApi(DateTime Fecha, string Remitente, string Texto);

/// <summary>Una página de mensajes y si hay más detrás.</summary>
public sealed record PaginaMensajesAvaibook(IReadOnlyList<MensajeAvaibookApi> Mensajes, bool HayMas);

/// <summary>Cliente HTTP de la API de propietario de Avaibook (cabecera X-AUTH-TOKEN).</summary>
public sealed class ClienteAvaibookHttp(HttpClient http) : IClienteAvaibook
{
    public const string DireccionProduccion = "https://api.avaibook.com/api/owner/";

    public async Task<Resultado<IReadOnlyList<ReservaAvaibook>>> ReservasAsync(string direccion, string token, DateTime entradaDesde, DateTime entradaHasta, CancellationToken cancelacion = default)
    {
        var url = $"{direccion.TrimEnd('/')}/bookings/?checkinStartDate={entradaDesde:yyyy-MM-dd}&checkinEndDate={entradaHasta:yyyy-MM-dd}";
        using var peticion = new HttpRequestMessage(HttpMethod.Get, url);
        peticion.Headers.Add("X-AUTH-TOKEN", token);
        peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            using var respuesta = await http.SendAsync(peticion, cancelacion);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Resultado<IReadOnlyList<ReservaAvaibook>>.Fallo(new Error("Avaibook.TokenNoValido", "Avaibook no acepta el token.", null,
                    "El token no es el de producción, ha caducado o se ha borrado en Avaibook.", "Copia la clave «owner» de app.avaibook.com › API y pégala en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
            if (!respuesta.IsSuccessStatusCode)
                return Resultado<IReadOnlyList<ReservaAvaibook>>.Fallo(new Error("Avaibook.Error", $"Avaibook ha respondido {(int)respuesta.StatusCode} ({respuesta.ReasonPhrase}).", null, null,
                    "Vuelve a intentarlo en unos minutos; si sigue, revisa la dirección de la API en Parámetros y tablas › Integraciones › Avaibook · Conexión.", Recortar(cuerpo, 500)));
            return Resultado<IReadOnlyList<ReservaAvaibook>>.Correcto(Leer(cuerpo));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Resultado<IReadOnlyList<ReservaAvaibook>>.Fallo(new Error("Avaibook.SinConexion", "No he podido conectar con Avaibook.", null,
                ex is TaskCanceledException ? "Avaibook no ha contestado a tiempo." : "No hay conexión a Internet o Avaibook no está disponible ahora.",
                "Comprueba la conexión a Internet y vuelve a intentarlo en unos minutos.", ErrorDeExcepcion.Tecnico(ex)));
        }
        catch (JsonException ex)
        {
            return Resultado<IReadOnlyList<ReservaAvaibook>>.Fallo(new Error("Avaibook.RespuestaNoValida", "La respuesta de Avaibook no tiene el formato esperado.", null,
                "Puede que Avaibook haya cambiado la forma en que entrega las reservas.",
                "No se ha importado nada. Pulsa «Copiar» en este aviso y envíaselo a quien te da soporte.", ErrorDeExcepcion.Tecnico(ex)));
        }
    }

    public async Task<Resultado> EnviarMensajeAsync(string direccion, string token, string idReserva, string mensaje, CancellationToken cancelacion = default)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, $"{direccion.TrimEnd('/')}/messages/");
        peticion.Headers.Add("X-AUTH-TOKEN", token);
        peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        // booking_id como número si lo es (el id del API suele serlo) y si no como texto.
        object reserva = long.TryParse(idReserva, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : idReserva;
        peticion.Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, object> { ["booking_id"] = reserva, ["message"] = mensaje }), Encoding.UTF8, "application/json");
        try
        {
            using var respuesta = await http.SendAsync(peticion, cancelacion);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Resultado.Fallo(new Error("Avaibook.TokenNoValido", "Avaibook no acepta el token para enviar mensajes.", null,
                    "El token no es el de producción, ha caducado o no tiene permiso de mensajes.",
                    "Copia la clave «owner» de app.avaibook.com › API y pégala en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
                return Resultado.Fallo(new Error("Avaibook.ReservaNoEncontrada", $"Avaibook no encuentra la reserva {idReserva} para dejarle el mensaje.", null,
                    "Puede que la reserva se haya borrado en Avaibook.", "Usa «Copiar enlace de cobro» y pégalo en el chat de la reserva.", Recortar(cuerpo, 500)));
            if (!respuesta.IsSuccessStatusCode)
                return Resultado.Fallo(new Error("Avaibook.Error", $"Avaibook no ha aceptado el mensaje: ha respondido {(int)respuesta.StatusCode} ({respuesta.ReasonPhrase}).", null, null,
                    "Vuelve a intentarlo en unos minutos; si sigue, usa «Copiar enlace de cobro» y pégalo en el chat de la reserva.", Recortar(cuerpo, 500)));
            return Resultado.Correcto();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Resultado.Fallo(new Error("Avaibook.SinConexion", "No he podido conectar con Avaibook para enviar el mensaje.", null,
                ex is TaskCanceledException ? "Avaibook no ha contestado a tiempo." : "No hay conexión a Internet o Avaibook no está disponible ahora.",
                "Comprueba la conexión a Internet y vuelve a intentarlo; no se ha enviado nada.", ErrorDeExcepcion.Tecnico(ex)));
        }
    }

    /// <summary>Mensajes por página que se piden a Avaibook (el máximo que admite).</summary>
    public const int MensajesPorPagina = 100;

    public async Task<Resultado<PaginaMensajesAvaibook>> MensajesAsync(string direccion, string token, string idReserva, int pagina, CancellationToken cancelacion = default)
    {
        var url = $"{direccion.TrimEnd('/')}/messages/booking/{Uri.EscapeDataString(idReserva)}?page={pagina}&limit={MensajesPorPagina}";
        using var peticion = new HttpRequestMessage(HttpMethod.Get, url);
        peticion.Headers.Add("X-AUTH-TOKEN", token);
        peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            using var respuesta = await http.SendAsync(peticion, cancelacion);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Resultado<PaginaMensajesAvaibook>.Fallo(new Error("Avaibook.TokenNoValido", "Avaibook no acepta el token para leer los mensajes.", null,
                    "El token no es el de producción, ha caducado o no tiene permiso de mensajes.",
                    "Copia la clave «owner» de app.avaibook.com › API y pégala en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
                return Resultado<PaginaMensajesAvaibook>.Correcto(new PaginaMensajesAvaibook([], false));
            if (!respuesta.IsSuccessStatusCode)
                return Resultado<PaginaMensajesAvaibook>.Fallo(new Error("Avaibook.Error", $"Avaibook no ha dado los mensajes: ha respondido {(int)respuesta.StatusCode} ({respuesta.ReasonPhrase}).", null, null,
                    "Vuelve a intentarlo en unos minutos.", Recortar(cuerpo, 500)));
            return Resultado<PaginaMensajesAvaibook>.Correcto(LeerMensajes(cuerpo));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Resultado<PaginaMensajesAvaibook>.Fallo(new Error("Avaibook.SinConexion", "No he podido conectar con Avaibook para leer los mensajes.", null,
                ex is TaskCanceledException ? "Avaibook no ha contestado a tiempo." : "No hay conexión a Internet o Avaibook no está disponible ahora.",
                "Comprueba la conexión a Internet y vuelve a intentarlo.", ErrorDeExcepcion.Tecnico(ex)));
        }
        catch (JsonException ex)
        {
            return Resultado<PaginaMensajesAvaibook>.Fallo(new Error("Avaibook.RespuestaNoValida", "Los mensajes de Avaibook no tienen el formato esperado.", null,
                "Puede que Avaibook haya cambiado la forma en que entrega los mensajes.", "Pulsa «Copiar» en este aviso y envíaselo a quien te da soporte.", ErrorDeExcepcion.Tecnico(ex)));
        }
    }

    public Task<Resultado<int>> DisponibilidadAsync(string direccion, string token, string idAlojamiento, DateTime noche, CancellationToken cancelacion = default) =>
        CalendarioAsync(HttpMethod.Get, $"{Alojamiento(direccion, idAlojamiento)}/availability/?startDate={noche:yyyy-MM-dd}&endDate={noche.AddDays(1):yyyy-MM-dd}",
            token, null, idAlojamiento, noche, "ver si está libre", LeerDisponibilidad, cancelacion);

    public async Task<Resultado> BloquearNocheAsync(string direccion, string token, string idAlojamiento, DateTime noche, CancellationToken cancelacion = default)
    {
        var cuerpo = JsonSerializer.Serialize(new Dictionary<string, string> { ["startDate"] = $"{noche:yyyy-MM-dd}", ["endDate"] = $"{noche:yyyy-MM-dd}" });
        var r = await CalendarioAsync(HttpMethod.Post, $"{Alojamiento(direccion, idAlojamiento)}/calendar/", token, cuerpo, idAlojamiento, noche, "bloquear la noche",
            _ => 0, cancelacion);
        return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
    }

    public async Task<Resultado> LiberarNocheAsync(string direccion, string token, string idAlojamiento, DateTime noche, CancellationToken cancelacion = default)
    {
        var r = await CalendarioAsync(HttpMethod.Delete, $"{Alojamiento(direccion, idAlojamiento)}/calendar/?startDate={noche:yyyy-MM-dd}&endDate={noche:yyyy-MM-dd}",
            token, null, idAlojamiento, noche, "liberar la noche", _ => 0, cancelacion);
        return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
    }

    private static string Alojamiento(string direccion, string id) => $"{direccion.TrimEnd('/')}/accommodations/{Uri.EscapeDataString(id)}";

    /// <summary>La disponibilidad es un número suelto (1, 0 o 2); se admite también entre comillas o dentro de un objeto con «availability».</summary>
    public static int LeerDisponibilidad(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("availability", out var v)) e = v;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n)) return n;
        if (e.ValueKind == JsonValueKind.String && int.TryParse(e.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
        throw new JsonException("La disponibilidad no es un número.");
    }

    /// <summary>Una llamada al calendario de un alojamiento, con los errores en palabras del operador (qué piso, qué noche y qué hacer).</summary>
    private async Task<Resultado<int>> CalendarioAsync(HttpMethod metodo, string url, string token, string? cuerpo, string idAlojamiento, DateTime noche, string que,
        Func<string, int> leer, CancellationToken cancelacion)
    {
        using var peticion = new HttpRequestMessage(metodo, url);
        peticion.Headers.Add("X-AUTH-TOKEN", token);
        peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (cuerpo is not null) peticion.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json");
        var cual = $"el alojamiento {idAlojamiento} la noche del {noche:dd/MM/yyyy}";
        try
        {
            using var respuesta = await http.SendAsync(peticion, cancelacion);
            var texto = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (respuesta.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return Resultado<int>.Fallo(new Error("Avaibook.TokenNoValido", $"Avaibook no acepta el token para {que} en {cual}.", null,
                    "El token no es el de producción, ha caducado o no tiene permiso para el calendario.",
                    "Copia la clave «owner» de app.avaibook.com › API y pégala en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
                return Resultado<int>.Fallo(new Error("Avaibook.AlojamientoNoEncontrado", $"Avaibook no encuentra el alojamiento {idAlojamiento} para {que}.", null,
                    "Puede que el alojamiento se haya borrado en Avaibook.",
                    "Desactívalo en Parámetros y tablas › Integraciones › Avaibook · Alojamientos si ya no se alquila.", Recortar(texto, 500)));
            if (!respuesta.IsSuccessStatusCode)
                return Resultado<int>.Fallo(new Error("Avaibook.Error", $"Avaibook no ha dejado {que} en {cual}: ha respondido {(int)respuesta.StatusCode} ({respuesta.ReasonPhrase}).", null, null,
                    "Vuelve a intentarlo en unos minutos; si sigue, ciérrala a mano en el calendario de Avaibook.", Recortar(texto, 500)));
            return Resultado<int>.Correcto(leer(texto));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Resultado<int>.Fallo(new Error("Avaibook.SinConexion", $"No he podido conectar con Avaibook para {que} en {cual}.", null,
                ex is TaskCanceledException ? "Avaibook no ha contestado a tiempo." : "No hay conexión a Internet o Avaibook no está disponible ahora.",
                "Comprueba la conexión a Internet; se reintenta en el siguiente latido.", ErrorDeExcepcion.Tecnico(ex)));
        }
        catch (JsonException ex)
        {
            return Resultado<int>.Fallo(new Error("Avaibook.RespuestaNoValida", $"La respuesta de Avaibook al intentar {que} no tiene el formato esperado.", null,
                "Puede que Avaibook haya cambiado su API.", "Pulsa «Copiar» en este aviso y envíaselo a quien te da soporte.", ErrorDeExcepcion.Tecnico(ex)));
        }
    }

    /// <summary>
    /// Lee una página de mensajes: {"items":[{"date","sender","content"}],"paginator":{…}}. Hay más si el paginador lo dice (página siguiente o
    /// total de páginas) o, si no lo dice, si la página viene llena.
    /// </summary>
    public static PaginaMensajesAvaibook LeerMensajes(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        var lista = raiz.ValueKind == JsonValueKind.Array ? raiz
            : raiz.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array ? items
            : throw new JsonException("No es una lista de mensajes.");
        var mensajes = new List<MensajeAvaibookApi>();
        foreach (var m in lista.EnumerateArray())
        {
            if (Texto(m, "date") is not string t || !DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)) continue;
            mensajes.Add(new MensajeAvaibookApi(fecha, (Texto(m, "sender") ?? "").Trim().ToUpperInvariant(), Texto(m, "content") ?? ""));
        }
        bool? hayMas = null;
        if (raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("paginator", out var p) && p.ValueKind == JsonValueKind.Object)
        {
            var actual = Numero(p, "page") ?? Numero(p, "currentPage") ?? Numero(p, "current");
            var paginas = Numero(p, "pages") ?? Numero(p, "totalPages") ?? Numero(p, "lastPage") ?? Numero(p, "last");
            if (actual is decimal a && paginas is decimal n) hayMas = a < n;
            else if (p.TryGetProperty("next", out var sig)) hayMas = sig.ValueKind is not (JsonValueKind.Null or JsonValueKind.False or JsonValueKind.Undefined);
        }
        return new PaginaMensajesAvaibook(mensajes, hayMas ?? mensajes.Count >= MensajesPorPagina);
    }

    /// <summary>Lee la lista de reservas del JSON de la API (un array de «Booking (full)»).</summary>
    public static IReadOnlyList<ReservaAvaibook> Leer(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        var lista = raiz.ValueKind == JsonValueKind.Array ? raiz
            : raiz.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array ? items
            : raiz.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array ? data
            : throw new JsonException("No es una lista de reservas.");
        var r = new List<ReservaAvaibook>();
        foreach (var b in lista.EnumerateArray())
        {
            if (Fecha(b, "checkInDate") is not DateTime entrada) continue;
            r.Add(new ReservaAvaibook(Texto(b, "id") ?? "", Texto(b, "externalId"), Texto(b, "status"), Texto(b, "origin"), Texto(b, "partnerName"),
                entrada, Fecha(b, "checkOutDate"), Texto(b, "accommodationId"), Texto(b, "accommodationName"),
                Numero(b, "totalAmount") ?? 0m, Numero(b, "partnerFee"), Texto(b, "travellerName"), Texto(b, "travellerEmail"), Texto(b, "defaultLeaderPhone"),
                Numero(b, "numberOfguests") is decimal h && h > 0 && h == decimal.Truncate(h) ? (int)h : null));
        }
        return r;
    }

    private static string? Texto(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        } : null;

    private static decimal? Numero(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) ? v.ValueKind switch
        {
            JsonValueKind.Number => Math.Round(v.GetDecimal(), 2, MidpointRounding.AwayFromZero),
            JsonValueKind.String when decimal.TryParse(v.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => Math.Round(d, 2, MidpointRounding.AwayFromZero),
            _ => null
        } : null;

    private static DateTime? Fecha(JsonElement e, string nombre) =>
        Texto(e, nombre) is string t && DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;

    private static string Recortar(string t, int n) => t.Length <= n ? t : t[..n];
}

/// <summary>Conexión de una sociedad con Avaibook (el token solo se descifra en memoria).</summary>
public sealed record ConexionAvaibook(string IdSociedad, bool Activa, string Direccion, string? Token, DateTime? ImportarDesde, DateTime? UltimaImportacion, string? ResumenUltimaImportacion);

/// <summary>
/// Resultado de una importación de Avaibook (sin datos personales). <paramref name="Omitidas"/> son las que no entran sin que
/// haya nada que hacer (sin confirmar, canceladas antes de importarse); <paramref name="Incidencias"/>, lo que pide una acción
/// del operador; <paramref name="OrigenesNuevos"/>, los portales dados de alta en esta importación;
/// <paramref name="SinRegla"/>, cuántas ventas pendientes no tienen regla de venta que les dé cliente y concepto.
/// </summary>
public sealed record ResultadoImportacionAvaibook(int Leidas, int Nuevas, int Actualizadas, int Anuladas, int SinCambios, int Omitidas, IReadOnlyList<string> Incidencias)
{
    public IReadOnlyList<string> OrigenesNuevos { get; init; } = [];
    public IReadOnlyList<string> Informacion { get; init; } = [];
    public IReadOnlyList<string> SinRegla { get; init; } = [];
    public int AlojamientosSinActivo { get; init; }

    public string Resumen
    {
        get
        {
            static string N(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n} {varios}";
            var partes = new List<string>();
            if (Nuevas > 0) partes.Add(N(Nuevas, "nueva", "nuevas"));
            if (Actualizadas > 0) partes.Add(N(Actualizadas, "actualizada", "actualizadas"));
            if (Anuladas > 0) partes.Add(N(Anuladas, "anulada por cancelación", "anuladas por cancelación"));
            if (SinCambios > 0) partes.Add(N(SinCambios, "que ya estaba y no ha cambiado", "que ya estaban y no han cambiado"));
            if (Omitidas > 0) partes.Add(N(Omitidas, "que no entra", "que no entran"));
            return $"{N(Leidas, "reserva leída", "reservas leídas")} de Avaibook" + (partes.Count == 0 ? "." : ": " + string.Join(", ", partes) + ".");
        }
    }

    /// <summary>¿Queda algo por hacer en Reglas de venta para poder facturar lo importado?</summary>
    public bool FaltanReglas => SinRegla.Count > 0;

    /// <summary>¿Queda algún alojamiento por vincular con su activo?</summary>
    public bool FaltanAlojamientos => AlojamientosSinActivo > 0;
}

/// <summary>
/// Importación de reservas de Avaibook como ventas por facturar (facturacion/reservas 2026-11-14 11:45). Cada reserva se
/// reconoce por su externalId: la nueva se crea pendiente; la ya importada y pendiente se actualiza si ha cambiado; la
/// cancelada pasa a anulada si está pendiente; una venta facturada no se toca y su cambio queda como incidencia. Las
/// reservas de un alojamiento sin activo relacionado se omiten con una incidencia (y el alojamiento se da de alta para
/// asignarlo). La venta solo guarda los datos de la reserva: el concepto, el IVA y el cliente salen de las reglas de venta al facturar.
/// Una reserva que coincide con una venta del ERP (mismo origen, fecha de entrada e importe) se reconoce como esa venta.
/// </summary>
public sealed class ImportadorAvaibook
{
    private readonly IBaseDatos _bd;
    private readonly ServicioVentas _ventas;
    private readonly IClienteAvaibook _cliente;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;

    public ImportadorAvaibook(IBaseDatos bd, ServicioVentas ventas, IClienteAvaibook cliente, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null)
    {
        _bd = bd;
        _ventas = ventas;
        _cliente = cliente;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    public Task<ConexionAvaibook?> ConexionAsync(string idSociedad) => LeerConexionAsync(_bd, idSociedad);

    /// <summary>La conexión de la sociedad con Avaibook, con el token descifrado (también la usa el envío de mensajes de la web de huéspedes).</summary>
    internal static Task<ConexionAvaibook?> LeerConexionAsync(IBaseDatos bd, string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT IdSociedad, Activa, Direccion, SecretoProtegido, ImportarDesde, UltimaImportacion, ResumenUltimaImportacion FROM ConexionesAvaibook WHERE IdSociedad = ?",
            f => new ConexionAvaibook((f.Texto("IdSociedad") ?? "").Trim(), f.Logico("Activa"), f.Texto("Direccion") ?? ClienteAvaibookHttp.DireccionProduccion,
                SecretoProtegido.Desproteger(f.Texto("SecretoProtegido")), f.FechaNula("ImportarDesde"), f.FechaNula("UltimaImportacion"), f.Texto("ResumenUltimaImportacion")), idSociedad));

    /// <summary>
    /// Importa las reservas con fecha de entrada entre las dos fechas (por tramos de un año como mucho). Si no se dan, desde
    /// la fecha «Importar desde» de la conexión (o el 1 de enero del año pasado) hasta dentro de un año.
    /// </summary>
    public async Task<Resultado<ResultadoImportacionAvaibook>> ImportarAsync(string idSociedad, Actor actor, DateTime? desde = null, DateTime? hasta = null, CancellationToken cancelacion = default)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<ResultadoImportacionAvaibook>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para importar ventas.", null, null, "Pídeselo a quien administra los permisos."));
        var conexion = await ConexionAsync(idSociedad);
        if (conexion is null || !conexion.Activa)
            return Resultado<ResultadoImportacionAvaibook>.Fallo(new Error("Avaibook.SinConexion", "La sociedad no tiene la conexión con Avaibook activa.", null, null,
                "Dala de alta en Parámetros y tablas › Integraciones › Avaibook · Conexión, con el token de la API."));
        if (string.IsNullOrWhiteSpace(conexion.Token))
            return Resultado<ResultadoImportacionAvaibook>.Fallo(new Error("Avaibook.SinToken", "Falta el token de Avaibook (o el guardado no se puede leer en este equipo).", null, null,
                "Escríbelo en Parámetros y tablas › Integraciones › Avaibook · Conexión."));

        var hoy = _reloj.Ahora.Date;
        var inicio = (desde ?? conexion.ImportarDesde ?? new DateTime(hoy.Year - 1, 1, 1)).Date;
        var fin = (hasta ?? hoy.AddYears(1)).Date;
        var reservas = new List<ReservaAvaibook>();
        for (var d = inicio; d <= fin; d = d.AddYears(1))
        {
            var h = d.AddYears(1).AddDays(-1) < fin ? d.AddYears(1).AddDays(-1) : fin;
            var r = await _cliente.ReservasAsync(conexion.Direccion, conexion.Token, d, h, cancelacion);
            if (!r.EsCorrecto) return Resultado<ResultadoImportacionAvaibook>.Fallo(r.Errores);
            reservas.AddRange(r.Valor);
        }

        var resultado = await AplicarAsync(idSociedad, reservas.GroupBy(x => x.Clave).Select(g => g.Last()).ToList(), actor);
        await _bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE ConexionesAvaibook SET UltimaImportacion = ?, OperadorUltimaImportacion = ?, ResumenUltimaImportacion = ? WHERE IdSociedad = ?",
            _reloj.Ahora, actor.Nombre, $"Entradas del {inicio:dd/MM/yyyy} al {fin:dd/MM/yyyy}. {resultado.Resumen}", idSociedad));
        return Resultado<ResultadoImportacionAvaibook>.Correcto(resultado);
    }

    /// <summary>Aplica una lista de reservas leídas de Avaibook a las ventas de la sociedad (sin red; lo usan las pruebas).</summary>
    public async Task<ResultadoImportacionAvaibook> AplicarAsync(string idSociedad, IReadOnlyList<ReservaAvaibook> reservas, Actor actor)
    {
        var origenes = (await _ventas.OrigenesAsync(idSociedad)).ToList();
        var directa = origenes.FirstOrDefault(o => o.EsDirecta && o.Activo);
        var incidencias = new List<string>();
        var informacion = new List<string>();
        var origenesNuevos = new List<string>();
        int nuevas = 0, actualizadas = 0, anuladas = 0, sinCambios = 0, omitidas = 0, sinConfirmar = 0, canceladas = 0, delErpReconocidas = 0, sinAlojamiento = 0;

        await _bd.EnTransaccionAsync(async s =>
        {
            var alojamientos = (await RepositorioVentas.AlojamientosAsync(s, idSociedad)).ToDictionary(a => a.IdExterno, StringComparer.OrdinalIgnoreCase);
            // Alojamientos nuevos: se dan de alta sin activo, para asignarlo en Parámetros y tablas.
            foreach (var g in reservas.Where(r => !string.IsNullOrWhiteSpace(r.AccommodationId) && !alojamientos.ContainsKey(r.AccommodationId!)).GroupBy(r => r.AccommodationId!))
            {
                var a = new AlojamientoAvaibook(0, idSociedad, g.Key, g.First().AccommodationName, null, true);
                var id = await RepositorioVentas.InsertarAlojamientoAsync(s, a);
                alojamientos[g.Key] = a with { IdAlojamientoAvaibook = id };
            }
            var existentes = (await RepositorioVentas.PorExternoAsync(s, idSociedad, FuenteVenta.Avaibook)).ToDictionary(v => v.IdExterno!.Trim(), StringComparer.OrdinalIgnoreCase);
            var delErp = (await RepositorioVentas.PorExternoAsync(s, idSociedad, FuenteVenta.Erp)).ToList();
            var ahora = _reloj.Ahora;
            var sinPiso = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var r in reservas.OrderBy(x => x.CheckIn))
            {
                if (!r.Firme) { omitidas++; sinConfirmar++; continue; }
                var origen = origenes.FirstOrDefault(o => o.Activo && o.Reconoce(r.PartnerName))
                             ?? (string.Equals(r.Origin, "PARTNER", StringComparison.OrdinalIgnoreCase) ? null : directa);
                // Un portal que aún no es origen de venta se da de alta solo (facturacion/reservas 2026-11-14 17:15): sus reservas
                // entran pendientes y quedan a falta de su regla de venta.
                if (origen is null && !string.IsNullOrWhiteSpace(r.PartnerName) && !origenes.Any(o => o.Reconoce(r.PartnerName)))
                {
                    var nuevo = OrigenNuevo(idSociedad, r.PartnerName, origenes);
                    origen = nuevo with { IdOrigenVenta = await RepositorioVentas.InsertarOrigenAsync(s, nuevo) };
                    origenes.Add(origen);
                    origenesNuevos.Add(origen.Nombre);
                }
                existentes.TryGetValue(r.Clave, out var venta);

                // Las personas del API (y el código de la web) se guardan aparte, sin contar como cambio ni tocar la huella: valen también en
                // las ventas facturadas y rellenan las importadas antes de existir el campo (facturacion/reservas/impuesto-turistico).
                string? textoPersonas = null;
                if (venta is not null && await PersonasDelApiAsync(s, venta, r, ahora) is string tp)
                {
                    textoPersonas = tp;
                    if (venta.Incidencia != tp)
                    {
                        await RepositorioVentas.AnotarIncidenciaAsync(s, venta.IdVentaPorFacturar, tp);
                        incidencias.Add($"{venta.Rotulo} (reserva {r.Clave}): {tp}");
                        venta.Incidencia = tp;
                    }
                }

                if (venta is not null)
                {
                    var huella = r.Huella();
                    if (venta.Huella == huella)
                    {
                        // Las importadas antes de guardar el contacto del huésped lo reciben ahora, sin contar como cambio.
                        // El email ficticio que pone Avaibook a las de Airbnb no se guarda (facturacion/reservas 2026-12-04 13:40).
                        var emailReserva = ServicioVentas.EmailDelHuesped(r.TravellerEmail);
                        if (venta.EsEditable && (venta.EmailTitular is null && emailReserva is not null || venta.TelefonoTitular is null && !string.IsNullOrWhiteSpace(r.TravellerPhone)))
                            await RepositorioVentas.CompletarContactoTitularAsync(s, venta.IdVentaPorFacturar, venta.EmailTitular ?? emailReserva, venta.TelefonoTitular ?? r.TravellerPhone);
                        sinCambios++;
                        continue;
                    }
                    if (!venta.EsEditable && venta.Estado != EstadoVenta.Anulada)
                    {
                        var texto = r.Cancelada
                            ? $"{ahora:dd/MM/yyyy}: Avaibook la da por cancelada, pero ya está {VentaPorFacturar.TextoEstado(venta.Estado).ToLowerInvariant()} ({venta.RotuloFactura ?? "en el ERP"}). Si procede, rectifica la factura."
                            : $"{ahora:dd/MM/yyyy}: ha cambiado en Avaibook (importe {r.TotalAmount:N2} €, entrada {r.CheckIn:dd/MM/yyyy}), pero ya está {VentaPorFacturar.TextoEstado(venta.Estado).ToLowerInvariant()}. Si procede, rectifica la factura.";
                        if (venta.Incidencia != texto)
                        {
                            await RepositorioVentas.AnotarIncidenciaAsync(s, venta.IdVentaPorFacturar, texto);
                            incidencias.Add($"{venta.Rotulo} (reserva {r.Clave}): {texto}");
                        }
                        continue;
                    }
                    if (r.Cancelada)
                    {
                        if (!venta.Anulada) anuladas++; else sinCambios++;
                        venta.Anulada = true;
                        venta.MotivoAnulacion ??= "Cancelada en Avaibook";
                    }
                    else
                    {
                        if (venta.Anulada && venta.MotivoAnulacion == "Cancelada en Avaibook") { venta.Anulada = false; venta.MotivoAnulacion = null; }
                        Copiar(r, venta, origen, alojamientos);
                        actualizadas++;
                    }
                    venta.Huella = huella;
                    venta.Incidencia = textoPersonas;
                    venta.FechaModificacion = ahora;
                    await RepositorioVentas.ActualizarAsync(s, venta);
                    continue;
                }

                if (origen is null)
                {
                    var texto = r.PartnerName ?? r.Origin ?? "sin origen";
                    if (sinPiso.Add("origen:" + texto))
                        incidencias.Add($"Hay reservas de «{texto}», un origen de venta que está inactivo o que no puedo reconocer (la primera, del {r.CheckIn:dd/MM/yyyy}): no se han importado. Actívalo o añade ese texto a un origen en Parámetros y tablas › Orígenes de venta y vuelve a importar.");
                    continue;
                }
                if (r.AccommodationId is not string idAloj || !alojamientos.TryGetValue(idAloj, out var aloj) || aloj.IdActivo is null || !aloj.Activo)
                {
                    sinAlojamiento++;
                    if (r.AccommodationId is string idA && sinPiso.Add(idA) && !(alojamientos.TryGetValue(idA, out var al) && !al.Activo))
                        incidencias.Add($"El alojamiento «{r.AccommodationName}» ({idA}) de Avaibook no tiene activo relacionado: sus reservas no se han importado. Asígnaselo en Parámetros y tablas › Integraciones › Avaibook · Alojamientos y vuelve a importar.");
                    continue;
                }
                // Una reserva ya cargada desde el ERP (mismo origen, fecha de entrada e importe) es la misma venta.
                if (delErp.FirstOrDefault(v => v.IdOrigenVenta == origen.IdOrigenVenta && v.FechaReferencia.Date == r.CheckIn.Date && v.Importe == r.TotalAmount) is { } erp)
                {
                    delErp.Remove(erp);
                    if (await PersonasDelApiAsync(s, erp, r, ahora) is string te && erp.Incidencia != te)
                    {
                        await RepositorioVentas.AnotarIncidenciaAsync(s, erp.IdVentaPorFacturar, te);
                        incidencias.Add($"{erp.Rotulo} (reserva {r.Clave}): {te}");
                    }
                    sinCambios++;
                    delErpReconocidas++;
                    continue;
                }
                if (r.Cancelada) { omitidas++; canceladas++; continue; }

                var nueva = new VentaPorFacturar
                {
                    IdSociedad = idSociedad,
                    Fuente = FuenteVenta.Avaibook,
                    IdExterno = r.Clave,
                    Huella = r.Huella(),
                    FechaAlta = ahora,
                    OperadorAlta = actor.Nombre,
                    FechaModificacion = ahora,
                    Personas = r.NumberOfGuests,
                    PersonasAvaibook = r.NumberOfGuests,
                    OrigenPersonas = r.NumberOfGuests is null ? null : OrigenOcupacion.Avaibook,
                    IdAvaibook = r.CodigoWeb,
                    IdApiAvaibook = string.IsNullOrWhiteSpace(r.Id) ? null : r.Id.Trim(),
                };
                Copiar(r, nueva, origen, alojamientos);
                await RepositorioVentas.InsertarAsync(s, nueva);
                nuevas++;
            }
            // El móvil de WhatsApp de las reservas sale del teléfono de Avaibook si aún no lo tienen (integraciones/whatsapp E5).
            await RepositorioVentas.RellenarMovilesWhatsAppAsync(s, idSociedad);
            return 0;
        });
        if (sinConfirmar > 0) informacion.Add($"{sinConfirmar} {(sinConfirmar == 1 ? "no entra porque aún no está confirmada" : "no entran porque aún no están confirmadas")} en Avaibook (pendiente de pago o de tu aceptación): {(sinConfirmar == 1 ? "entrará" : "entrarán")} sola{(sinConfirmar == 1 ? "" : "s")} al confirmarse.");
        if (canceladas > 0) informacion.Add($"{canceladas} {(canceladas == 1 ? "no entra porque ya estaba cancelada" : "no entran porque ya estaban canceladas")} cuando se {(canceladas == 1 ? "ha leído" : "han leído")}: no hay nada que facturar.");
        if (delErpReconocidas > 0) informacion.Add($"{delErpReconocidas} {(delErpReconocidas == 1 ? "es una reserva que ya venía del ERP" : "son reservas que ya venían del ERP")} (mismo origen, fecha de entrada e importe): no se {(delErpReconocidas == 1 ? "duplica" : "duplican")}.");
        if (sinAlojamiento > 0) informacion.Add($"{sinAlojamiento} {(sinAlojamiento == 1 ? "espera" : "esperan")} a que su alojamiento tenga activo relacionado.");

        // Con la regla «Factura nominal al huésped», cada huésped pasa a ser cliente (facturacion/reservas 2026-11-25 14:13).
        var huespedes = await _ventas.AsegurarClientesHuespedAsync(idSociedad, actor);
        if (huespedes.Altas > 0) informacion.Add(huespedes.Altas == 1 ? "He dado de alta 1 huésped como cliente." : $"He dado de alta {huespedes.Altas} huéspedes como clientes.");
        incidencias.AddRange(huespedes.Incidencias);

        // Lo importado que aún no se puede facturar por falta de regla (cliente o concepto), por origen y activo.
        var (datos, _) = await _ventas.DatosAsync(idSociedad);
        var pendientes = await _bd.EjecutarAsync(s => RepositorioVentas.PendientesAsync(s, idSociedad));
        var sinRegla = pendientes.Where(v => v.Fuente == FuenteVenta.Avaibook)
            .Select(v => (Venta: v, Res: AgrupadorVentas.Resolver(v, datos.Reglas)))
            .Where(x => x.Res.IdCliente is null || x.Res.IdConcepto is null)
            .GroupBy(x => (x.Venta.IdOrigenVenta, x.Venta.IdActivo))
            .Select(g =>
            {
                var origen = datos.Origenes.TryGetValue(g.Key.IdOrigenVenta, out var o) ? o.Nombre : $"origen {g.Key.IdOrigenVenta}";
                var activo = g.Key.IdActivo is int a && datos.Activos.TryGetValue(a, out var act) ? act.Nombre : "sin activo";
                var falta = string.Join(" y ", new[] { g.Any(x => x.Res.IdCliente is null) ? "cliente" : null, g.Any(x => x.Res.IdConcepto is null) ? "concepto" : null }.Where(t => t is not null));
                return $"{origen} · {activo}: {g.Count()} {(g.Count() == 1 ? "venta pendiente" : "ventas pendientes")} sin {falta}.";
            }).ToList();
        var alojamientosSinActivo = (await _ventas.AlojamientosAsync(idSociedad)).Count(a => a.Activo && a.IdActivo is null);
        return new ResultadoImportacionAvaibook(reservas.Count, nuevas, actualizadas, anuladas, sinCambios, omitidas + sinAlojamiento, incidencias)
        {
            OrigenesNuevos = origenesNuevos, Informacion = informacion, SinRegla = sinRegla, AlojamientosSinActivo = alojamientosSinActivo,
        };
    }

    /// <summary>
    /// Origen para un portal que llega por primera vez: el nombre es el texto de Avaibook sin la coletilla técnica
    /// («Vrbo [XML]» → «Vrbo») y el código, sus letras y cifras en mayúsculas, sin repetir uno que ya exista.
    /// </summary>
    internal static OrigenVenta OrigenNuevo(string idSociedad, string partnerName, IReadOnlyList<OrigenVenta> existentes)
    {
        var texto = partnerName.Trim();
        var corchete = texto.IndexOf('[', StringComparison.Ordinal);
        var nombre = (corchete > 0 ? texto[..corchete] : texto).Trim();
        if (nombre.Length == 0) nombre = texto;
        if (nombre.Length > 60) nombre = nombre[..60];
        var codigo = new string(nombre.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        if (codigo.Length == 0) codigo = "ORIGEN";
        if (codigo.Length > 17) codigo = codigo[..17];
        var libre = codigo;
        for (var n = 2; existentes.Any(o => string.Equals(o.Codigo, libre, StringComparison.OrdinalIgnoreCase)); n++) libre = $"{codigo}{n}";
        return new OrigenVenta(0, idSociedad, libre, nombre, texto.Length <= 255 ? texto : texto[..255], false, true);
    }

    /// <summary>
    /// Lleva a la venta las personas que da el API (numberOfguests) y el código de la web, y lo guarda si cambia (sin tocar la versión ni la huella).
    /// Unas personas apuntadas a mano no se pisan: si Avaibook da después otro número, devuelve el texto de la incidencia. Nunca toca los menores
    /// ni la estancia exenta (facturacion/reservas/impuesto-turistico 2026-12-14 09:45). Las que declaró el huésped al pagar la tasa en la web
    /// tampoco se pisan. Apunta además el id de la reserva en el API, que pide el envío de mensajes (enlace-para-el-huesped).
    /// </summary>
    internal static async Task<string?> PersonasDelApiAsync(ISesionDatos s, VentaPorFacturar v, ReservaAvaibook r, DateTime ahora)
    {
        if (!string.IsNullOrWhiteSpace(r.Id) && !string.Equals(v.IdApiAvaibook, r.Id.Trim(), StringComparison.Ordinal))
        {
            v.IdApiAvaibook = r.Id.Trim();
            await RepositorioVentas.GuardarIdApiAvaibookAsync(s, v.IdVentaPorFacturar, v.IdApiAvaibook);
        }
        var antes = (v.Personas, v.PersonasAvaibook, v.OrigenPersonas, v.IdAvaibook);
        string? incidencia = null;
        if (r.CodigoWeb is string codigo && v.IdAvaibook is null) v.IdAvaibook = codigo;
        if (r.NumberOfGuests is int huespedes)
        {
            var anterior = v.PersonasAvaibook;
            v.PersonasAvaibook = huespedes;
            if (v.OrigenPersonas == OrigenOcupacion.Mano)
            {
                if (anterior is int a && a != huespedes && v.Personas != huespedes)
                    incidencia = $"{ahora:dd/MM/yyyy}: Avaibook da ahora {huespedes} personas (antes {a}) y en la venta hay {v.Personas} apuntadas a mano. {ServicioVentas.TextoIncidenciaPersonas}";
            }
            else if (v.OrigenPersonas == OrigenOcupacion.Web)
            {
                // Las declaró el huésped al pagar la tasa: no bajan de las reservadas, así que mandan (enlace-para-el-huesped).
            }
            else if (v.OrigenPersonas == OrigenOcupacion.Excel && (anterior is null || anterior == huespedes))
            {
                // Las del Excel mandan mientras Avaibook no cambie la reserva (impuesto-turistico, propietario 2026-12-14 17:48).
            }
            else
            {
                v.Personas = huespedes;
                v.OrigenPersonas = OrigenOcupacion.Avaibook;
            }
        }
        if (antes != (v.Personas, v.PersonasAvaibook, v.OrigenPersonas, v.IdAvaibook))
            await RepositorioVentas.GuardarOcupacionAsync(s, v);
        return incidencia;
    }

    private static void Copiar(ReservaAvaibook r, VentaPorFacturar v, OrigenVenta? origen, IReadOnlyDictionary<string, AlojamientoAvaibook> alojamientos)
    {
        if (origen is not null) v.IdOrigenVenta = origen.IdOrigenVenta;
        if (r.AccommodationId is string id && alojamientos.TryGetValue(id, out var a))
        {
            v.IdActivo = a.IdActivo ?? v.IdActivo;
        }
        v.FechaReferencia = r.CheckIn.Date;
        v.FechaFin = r.CheckOut?.Date;
        v.Cantidad = r.Noches;
        v.Importe = r.TotalAmount;
        v.Comision = r.PartnerFee;
        v.Referencia = r.ExternalId is string e && e.Contains('_') ? e[(e.LastIndexOf('_') + 1)..] : r.ExternalId;
        v.Titular = r.TravellerName;
        v.EmailTitular = ServicioVentas.EmailDelHuesped(r.TravellerEmail) ?? ServicioVentas.EmailDelHuesped(v.EmailTitular);
        v.TelefonoTitular = string.IsNullOrWhiteSpace(r.TravellerPhone) ? v.TelefonoTitular : r.TravellerPhone.Trim();
    }
}
