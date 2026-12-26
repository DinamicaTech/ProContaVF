using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Ventas;

/// <summary>Una cerradura de la cuenta de Nuki (GET /smartlock), solo con lo que se usa.</summary>
/// <param name="Teclado">Tiene el Keypad emparejado (config.keypadPaired o keypad2Paired): sin él no admite códigos.</param>
public sealed record CerraduraNukiApi(string Id, string Nombre, bool Teclado);

/// <summary>Una autorización de una cerradura de Nuki (GET /smartlock/{id}/auth); el tipo 13 es un código del teclado.</summary>
public sealed record AutorizacionNuki(string Id, int Tipo, string? Nombre, string? Codigo, DateTime? DesdeUtc, DateTime? HastaUtc, bool Activa);

/// <summary>Lo que pide crear o cambiar un código del teclado en Nuki.</summary>
/// <param name="Nombre">Hasta 20 caracteres: la referencia de la reserva.</param>
public sealed record CodigoNuki(string Nombre, string Codigo, DateTime DesdeUtc, DateTime HastaUtc);

/// <summary>Acceso a la API web de Nuki (api.nuki.io), para poder probar el servicio sin red.</summary>
public interface IClienteNuki
{
    Task<Resultado<IReadOnlyList<CerraduraNukiApi>>> CerradurasAsync(string token, CancellationToken cancelacion = default);

    Task<Resultado<IReadOnlyList<AutorizacionNuki>>> AutorizacionesAsync(string token, string idCerradura, CancellationToken cancelacion = default);

    /// <summary>PUT /smartlock/{id}/auth: Nuki responde al aceptar la petición, sin el id; el código aparece después en <see cref="AutorizacionesAsync"/>.</summary>
    Task<Resultado> CrearCodigoAsync(string token, string idCerradura, CodigoNuki codigo, CancellationToken cancelacion = default);

    /// <summary>POST /smartlock/{id}/auth/{idAutorizacion}: cambia el nombre, el código y la ventana de validez.</summary>
    Task<Resultado> CambiarCodigoAsync(string token, string idCerradura, string idAutorizacion, CodigoNuki codigo, CancellationToken cancelacion = default);

    /// <summary>DELETE /smartlock/{id}/auth/{idAutorizacion}.</summary>
    Task<Resultado> BorrarAsync(string token, string idCerradura, string idAutorizacion, CancellationToken cancelacion = default);
}

/// <summary>
/// Cliente HTTP de la API web de Nuki con el token de Nuki Web (cabecera Authorization: Bearer). Sin paquetes externos. Nunca llama a /sync: la API ya
/// lleva los cambios a la cerradura por su cuenta (integraciones/nuki 2026-12-26 13:52).
/// </summary>
public sealed class ClienteNukiHttp(HttpClient http, string direccion = ClienteNukiHttp.DireccionApi) : IClienteNuki
{
    public const string DireccionApi = "https://api.nuki.io/";

    /// <summary>Días de la semana en que vale el código: todos (lunes a domingo = 127).</summary>
    public const int TodosLosDias = 127;

    /// <summary>Tipo de autorización de un código del teclado.</summary>
    public const int TipoCodigoTeclado = 13;

    /// <summary>Código del error de una cerradura o un código que Nuki no encuentra (404).</summary>
    public const string NoEncontrado = "Nuki.NoEncontrado";

    internal const string DondeSeCambia = "Parámetros y tablas › Integraciones › «Nuki · Conexión»";

    public async Task<Resultado<IReadOnlyList<CerraduraNukiApi>>> CerradurasAsync(string token, CancellationToken cancelacion = default)
    {
        var r = await PedirAsync(HttpMethod.Get, "smartlock", token, null, "leer las cerraduras", cancelacion);
        if (!r.EsCorrecto) return Resultado<IReadOnlyList<CerraduraNukiApi>>.Fallo(r.Errores);
        try
        {
            return Resultado<IReadOnlyList<CerraduraNukiApi>>.Correcto(LeerCerraduras(r.Valor));
        }
        catch (JsonException ex)
        {
            return Resultado<IReadOnlyList<CerraduraNukiApi>>.Fallo(Raro(ex));
        }
    }

    public async Task<Resultado<IReadOnlyList<AutorizacionNuki>>> AutorizacionesAsync(string token, string idCerradura, CancellationToken cancelacion = default)
    {
        var r = await PedirAsync(HttpMethod.Get, $"smartlock/{Uri.EscapeDataString(idCerradura)}/auth", token, null, "leer los códigos de la cerradura", cancelacion);
        if (!r.EsCorrecto) return Resultado<IReadOnlyList<AutorizacionNuki>>.Fallo(r.Errores);
        try
        {
            return Resultado<IReadOnlyList<AutorizacionNuki>>.Correcto(LeerAutorizaciones(r.Valor));
        }
        catch (JsonException ex)
        {
            return Resultado<IReadOnlyList<AutorizacionNuki>>.Fallo(Raro(ex));
        }
    }

    public async Task<Resultado> CrearCodigoAsync(string token, string idCerradura, CodigoNuki codigo, CancellationToken cancelacion = default) =>
        Simple(await PedirAsync(HttpMethod.Put, $"smartlock/{Uri.EscapeDataString(idCerradura)}/auth", token, Cuerpo(codigo, alta: true), "crear el código", cancelacion));

    public async Task<Resultado> CambiarCodigoAsync(string token, string idCerradura, string idAutorizacion, CodigoNuki codigo, CancellationToken cancelacion = default) =>
        Simple(await PedirAsync(HttpMethod.Post, $"smartlock/{Uri.EscapeDataString(idCerradura)}/auth/{Uri.EscapeDataString(idAutorizacion)}", token, Cuerpo(codigo, alta: false),
            "cambiar el código", cancelacion));

    public async Task<Resultado> BorrarAsync(string token, string idCerradura, string idAutorizacion, CancellationToken cancelacion = default) =>
        Simple(await PedirAsync(HttpMethod.Delete, $"smartlock/{Uri.EscapeDataString(idCerradura)}/auth/{Uri.EscapeDataString(idAutorizacion)}", token, null, "borrar el código", cancelacion));

    private static Resultado Simple(Resultado<string> r) => r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);

    /// <summary>El cuerpo de PUT y POST: nombre, código, ventana en UTC con milisegundos («2027-03-10T14:00:00.000Z»), todos los días y a cualquier hora.</summary>
    internal static string Cuerpo(CodigoNuki c, bool alta)
    {
        using var memoria = new MemoryStream();
        using (var w = new Utf8JsonWriter(memoria))
        {
            w.WriteStartObject();
            w.WriteString("name", c.Nombre);
            if (alta) w.WriteNumber("type", TipoCodigoTeclado);
            w.WriteNumber("code", int.Parse(c.Codigo, CultureInfo.InvariantCulture));
            w.WriteString("allowedFromDate", FechaApi(c.DesdeUtc));
            w.WriteString("allowedUntilDate", FechaApi(c.HastaUtc));
            w.WriteNumber("allowedWeekDays", TodosLosDias);
            w.WriteNumber("allowedFromTime", 0);
            w.WriteNumber("allowedUntilTime", 0);
            w.WriteBoolean("remoteAllowed", false);
            if (alta) w.WriteBoolean("smartActionsEnabled", false);
            else w.WriteBoolean("enabled", true);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(memoria.ToArray());
    }

    internal static string FechaApi(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    internal static IReadOnlyList<CerraduraNukiApi> LeerCerraduras(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var lista = new List<CerraduraNukiApi>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return lista;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object || Texto(e, "smartlockId") is not { Length: > 0 } id) continue;
            var teclado = e.TryGetProperty("config", out var c) && c.ValueKind == JsonValueKind.Object && (Logico(c, "keypadPaired") || Logico(c, "keypad2Paired"));
            lista.Add(new CerraduraNukiApi(id, Texto(e, "name")?.Trim() ?? id, teclado));
        }
        return lista;
    }

    internal static IReadOnlyList<AutorizacionNuki> LeerAutorizaciones(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var lista = new List<AutorizacionNuki>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return lista;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object || Texto(e, "id") is not { Length: > 0 } id) continue;
            lista.Add(new AutorizacionNuki(id, e.TryGetProperty("type", out var t) && t.TryGetInt32(out var tipo) ? tipo : -1, Texto(e, "name"), Texto(e, "code"),
                Fecha(e, "allowedFromDate"), Fecha(e, "allowedUntilDate"), !e.TryGetProperty("enabled", out var en) || en.ValueKind != JsonValueKind.False));
        }
        return lista;
    }

    private static string? Texto(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var x) ? x.ValueKind switch { JsonValueKind.String => x.GetString(), JsonValueKind.Number => x.GetRawText(), _ => null } : null;

    private static bool Logico(JsonElement e, string nombre) => e.TryGetProperty(nombre, out var x) && x.ValueKind == JsonValueKind.True;

    private static DateTime? Fecha(JsonElement e, string nombre) =>
        Texto(e, nombre) is { Length: > 0 } t && DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
            ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : null;

    private async Task<Resultado<string>> PedirAsync(HttpMethod metodo, string ruta, string token, string? cuerpo, string que, CancellationToken cancelacion)
    {
        try
        {
            using var peticion = new HttpRequestMessage(metodo, direccion.TrimEnd('/') + "/" + ruta);
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            peticion.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (cuerpo is not null) peticion.Content = new StringContent(cuerpo, Encoding.UTF8, "application/json");
            using var respuesta = await http.SendAsync(peticion, cancelacion);
            var texto = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (respuesta.IsSuccessStatusCode) return Resultado<string>.Correcto(texto);
            return Resultado<string>.Fallo(ErrorHttp(respuesta.StatusCode, que));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancelacion.IsCancellationRequested)
        {
            return Resultado<string>.Fallo(new Error("Nuki.SinRespuesta", $"Nuki no responde: no he podido {que}.", null, ex.Message,
                "Comprueba la conexión a internet y vuelve a intentarlo. Mientras, puedes crear el código en la aplicación de Nuki y apuntarlo a mano en la columna «Código» del planning."));
        }
    }

    /// <summary>Qué ha pasado, por qué y qué hacer, según la respuesta de Nuki.</summary>
    internal static Error ErrorHttp(HttpStatusCode estado, string que)
    {
        var n = (int)estado;
        var (porque, hacer) = n switch
        {
            401 => ("Nuki no acepta el token: está mal copiado, se ha borrado en Nuki Web o ha caducado.", $"Genera uno nuevo en Nuki Web › API › «Generar token de API», pégalo en {DondeSeCambia} y guarda."),
            403 => ("El token no tiene permiso para esta cerradura o esta operación.", $"Al generar el token en Nuki Web, marca los permisos de cerraduras y de autorizaciones, y pégalo de nuevo en {DondeSeCambia}."),
            404 => ("Nuki no encuentra la cerradura o el código: puede que se haya quitado de la cuenta o que el código ya esté borrado.", "Pulsa «Probar la conexión» en «Nuki · Conexión» para volver a leer las cerraduras."),
            409 => ("Nuki dice que choca con otra autorización (por ejemplo, el mismo código ya está en la cerradura).", "Vuelve a intentarlo: el programa elegirá otro código."),
            429 => ("Se han hecho demasiadas peticiones a Nuki seguidas.", "Espera unos minutos y vuelve a intentarlo."),
            >= 500 => ("El servicio de Nuki tiene un problema en este momento.", "Vuelve a intentarlo más tarde. Mientras, puedes crear el código en la aplicación de Nuki y apuntarlo a mano en el planning."),
            _ => ((string?)null, "Vuelve a intentarlo. Si sigue, copia el aviso y pásalo a quien te da soporte."),
        };
        return new Error(n switch { 401 => "Nuki.TokenRechazado", 404 => NoEncontrado, _ => "Nuki.Rechazado" }, $"Nuki no ha dejado {que} (respuesta {n}).", null, porque, hacer);
    }

    private static Error Raro(JsonException ex) =>
        new("Nuki.RespuestaRara", "Nuki ha respondido algo que el programa no entiende.", null, ex.Message, "Vuelve a intentarlo. Si sigue, copia el aviso y pásalo a quien te da soporte.");
}
