using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Ventas;

/// <summary>Una cerradura de la cuenta de Nuki (GET /smartlock), solo con lo que se usa.</summary>
/// <param name="Teclado">Tiene el Keypad emparejado (config.keypadPaired o keypad2Paired): sin él no admite códigos.</param>
public sealed record CerraduraNukiApi(string Id, string Nombre, bool Teclado)
{
    /// <summary>Estado de la cerradura en la misma lectura (integraciones/nuki/gestion-cerraduras); null si Nuki no lo da.</summary>
    public EstadoCerraduraNukiApi? Estado { get; init; }
}

/// <summary>
/// El estado de una cerradura según GET /smartlock (integraciones/nuki/gestion-cerraduras): state.state (1 cerrada, 3 abierta, 5 con el pestillo abierto…),
/// state.doorState (2 puerta cerrada, 3 abierta; sin sensor, 0 o 1), serverState (0 en línea; 4 sin conexión), batería y firmware.
/// </summary>
/// <param name="Ajustes">Lo que interesa de sus ajustes (cierre automático), en palabras; null si Nuki no lo da.</param>
public sealed record EstadoCerraduraNukiApi(int? Estado, int? Puerta, bool EnLinea, int? Bateria, bool BateriaCritica, bool TecladoBateriaCritica, string? Firmware, string? Ajustes);

/// <summary>Una autorización de una cerradura de Nuki (GET /smartlock/{id}/auth); el tipo 13 es un código del teclado.</summary>
public sealed record AutorizacionNuki(string Id, int Tipo, string? Nombre, string? Codigo, DateTime? DesdeUtc, DateTime? HastaUtc, bool Activa)
{
    /// <summary>Días en que vale (allowedWeekDays: lunes 64, martes 32… domingo 1; 127 o 0, todos).</summary>
    public int DiasSemana { get; init; } = ClienteNukiHttp.TodosLosDias;

    /// <summary>Desde qué minuto del día vale (allowedFromTime); 0 con <see cref="HastaMinutos"/> 0, todo el día.</summary>
    public int DesdeMinutos { get; init; }

    /// <summary>Hasta qué minuto del día vale (allowedUntilTime).</summary>
    public int HastaMinutos { get; init; }

    /// <summary>Cuándo se usó por última vez (lastActiveDate), en UTC; null si nunca.</summary>
    public DateTime? UltimoUsoUtc { get; init; }

    /// <summary>El id corto de la autorización en la propia cerradura (authId), con el que algunas entradas del registro la nombran.</summary>
    public string? IdEnCerradura { get; init; }
}

/// <summary>Lo que pide crear o cambiar un código del teclado en Nuki.</summary>
/// <param name="Nombre">Hasta 20 caracteres: la referencia de la reserva.</param>
public sealed record CodigoNuki(string Nombre, string Codigo, DateTime DesdeUtc, DateTime HastaUtc)
{
    /// <summary>Sin fecha de fin (un código que no es de ninguna reserva: limpieza, mantenimiento…): no se manda allowedUntilDate.</summary>
    public bool SinFin { get; init; }

    /// <summary>Días en que vale (127, todos; 124, lunes a viernes).</summary>
    public int DiasSemana { get; init; } = ClienteNukiHttp.TodosLosDias;

    /// <summary>Desde qué minuto del día vale; 0 y 0, todo el día.</summary>
    public int DesdeMinutos { get; init; }

    /// <summary>Hasta qué minuto del día vale.</summary>
    public int HastaMinutos { get; init; }
}

/// <summary>
/// Un cambio de una autorización (POST /smartlock/{id}/auth/{idAutorizacion}): activarla o desactivarla, o sus fechas. Va con la autorización entera
/// (<see cref="Actual"/>: nombre, código, días, horas, fechas y si está activa) y lo que cambia encima, porque Nuki borra las fechas que no llegan en el
/// cuerpo, también al cambiar solo «enabled» (prueba real del 26/12/2026).
/// </summary>
/// <param name="SinFin">Con fechas: true quita la fecha de fin (vale sin fin).</param>
public sealed record CambioAutorizacionNuki(bool? Activa = null, DateTime? DesdeUtc = null, DateTime? HastaUtc = null, bool SinFin = false)
{
    /// <summary>La autorización como está ahora en Nuki; sin ella solo se manda lo que cambia (y Nuki borraría las fechas que falten).</summary>
    public AutorizacionNuki? Actual { get; init; }
}

/// <summary>Una entrada del registro de una cerradura (GET /smartlock/{id}/log).</summary>
/// <param name="Accion">1 abrir, 2 cerrar, 3 abrir el pestillo, 4 y 5 lock'n'go, 240 puerta abierta, 241 puerta cerrada…</param>
/// <param name="Disparador">Cómo: 0 sistema o bluetooth, 1 a mano, 2 botón, 3 automático, 4 web, 5 app, 6 cierre automático, 7 accesorio, 255 teclado.</param>
/// <param name="Resultado">0 bien; otro, error (por ejemplo, código equivocado).</param>
public sealed record RegistroNuki(string Id, string? IdAutorizacion, string? Nombre, int Accion, int Disparador, int Resultado, DateTime FechaUtc);

/// <summary>Qué entradas del registro se piden: como mucho 50, desde y hasta una fecha (UTC) y de una autorización.</summary>
public sealed record ConsultaRegistroNuki(int Limite = ClienteNukiHttp.MaximoRegistro, DateTime? DesdeUtc = null, DateTime? HastaUtc = null, string? IdAutorizacion = null);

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

    /// <summary>GET /smartlock/{id}/log: las últimas entradas del registro, las más recientes primero (integraciones/nuki/gestion-cerraduras).</summary>
    Task<Resultado<IReadOnlyList<RegistroNuki>>> RegistroAsync(string token, string idCerradura, ConsultaRegistroNuki consulta, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado<IReadOnlyList<RegistroNuki>>.Fallo(new Error("Nuki.SinRegistro", "Este equipo no puede leer el registro de Nuki.", null, null, "Míralo en la aplicación de Nuki.")));

    /// <summary>POST /smartlock/{id}/auth/{idAutorizacion} con solo lo que cambia: activarla o desactivarla, o sus fechas.</summary>
    Task<Resultado> ActualizarAsync(string token, string idCerradura, string idAutorizacion, CambioAutorizacionNuki cambio, CancellationToken cancelacion = default) =>
        Task.FromResult(Resultado.Fallo(new Error("Nuki.SinCambio", "Este equipo no puede cambiar códigos en Nuki.", null, null, "Cámbialo en la aplicación de Nuki.")));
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

    /// <summary>Entradas del registro que da Nuki como mucho en cada petición.</summary>
    public const int MaximoRegistro = 50;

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

    public async Task<Resultado<IReadOnlyList<RegistroNuki>>> RegistroAsync(string token, string idCerradura, ConsultaRegistroNuki consulta, CancellationToken cancelacion = default)
    {
        var r = await PedirAsync(HttpMethod.Get, RutaRegistro(idCerradura, consulta), token, null, "leer el registro de la cerradura", cancelacion);
        if (!r.EsCorrecto) return Resultado<IReadOnlyList<RegistroNuki>>.Fallo(r.Errores);
        try
        {
            return Resultado<IReadOnlyList<RegistroNuki>>.Correcto(LeerRegistro(r.Valor));
        }
        catch (JsonException ex)
        {
            return Resultado<IReadOnlyList<RegistroNuki>>.Fallo(Raro(ex));
        }
    }

    public async Task<Resultado> ActualizarAsync(string token, string idCerradura, string idAutorizacion, CambioAutorizacionNuki cambio, CancellationToken cancelacion = default) =>
        Simple(await PedirAsync(HttpMethod.Post, $"smartlock/{Uri.EscapeDataString(idCerradura)}/auth/{Uri.EscapeDataString(idAutorizacion)}", token, CuerpoCambio(cambio),
            cambio.Activa is bool a ? a ? "activar el código" : "desactivar el código" : "cambiar las fechas del código", cancelacion));

    /// <summary>La ruta del registro con sus filtros: limit (1 a 50), fromDate, toDate y authId.</summary>
    internal static string RutaRegistro(string idCerradura, ConsultaRegistroNuki c)
    {
        var partes = new List<string> { "limit=" + Math.Clamp(c.Limite, 1, MaximoRegistro).ToString(CultureInfo.InvariantCulture) };
        if (c.DesdeUtc is DateTime d) partes.Add("fromDate=" + Uri.EscapeDataString(FechaApi(d)));
        if (c.HastaUtc is DateTime h) partes.Add("toDate=" + Uri.EscapeDataString(FechaApi(h)));
        if (!string.IsNullOrWhiteSpace(c.IdAutorizacion)) partes.Add("authId=" + Uri.EscapeDataString(c.IdAutorizacion.Trim()));
        return $"smartlock/{Uri.EscapeDataString(idCerradura)}/log?" + string.Join("&", partes);
    }

    /// <summary>
    /// El cuerpo de un cambio: la autorización entera como está (<see cref="CambioAutorizacionNuki.Actual"/>) con lo que cambia encima; allowedUntilDate
    /// null, sin fin. Sin la autorización actual, solo lo que cambia.
    /// </summary>
    internal static string CuerpoCambio(CambioAutorizacionNuki c)
    {
        using var memoria = new MemoryStream();
        using (var w = new Utf8JsonWriter(memoria))
        {
            w.WriteStartObject();
            var a = c.Actual;
            if (a is not null)
            {
                if (!string.IsNullOrWhiteSpace(a.Nombre)) w.WriteString("name", a.Nombre.Trim());
                if (a.Tipo == TipoCodigoTeclado && int.TryParse(a.Codigo, NumberStyles.None, CultureInfo.InvariantCulture, out var codigo)) w.WriteNumber("code", codigo);
                w.WriteNumber("allowedWeekDays", a.DiasSemana is > 0 and <= TodosLosDias ? a.DiasSemana : TodosLosDias);
                w.WriteNumber("allowedFromTime", a.DesdeMinutos);
                w.WriteNumber("allowedUntilTime", a.HastaMinutos);
            }
            if ((c.Activa ?? a?.Activa) is bool activa) w.WriteBoolean("enabled", activa);
            var cambiaFechas = c.DesdeUtc is not null || c.HastaUtc is not null || c.SinFin;
            if ((c.DesdeUtc ?? a?.DesdeUtc) is DateTime d) w.WriteString("allowedFromDate", FechaApi(d));
            var hasta = c.SinFin ? null : c.HastaUtc ?? a?.HastaUtc;
            if (hasta is DateTime h) w.WriteString("allowedUntilDate", FechaApi(h));
            else if (c.SinFin || (a is not null && !cambiaFechas && a.DesdeUtc is not null)) w.WriteNull("allowedUntilDate");
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(memoria.ToArray());
    }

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
            if (!c.SinFin) w.WriteString("allowedUntilDate", FechaApi(c.HastaUtc));
            w.WriteNumber("allowedWeekDays", c.DiasSemana is > 0 and <= TodosLosDias ? c.DiasSemana : TodosLosDias);
            w.WriteNumber("allowedFromTime", c.DesdeMinutos);
            w.WriteNumber("allowedUntilTime", c.HastaMinutos);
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
            lista.Add(new CerraduraNukiApi(id, Texto(e, "name")?.Trim() ?? id, teclado) { Estado = LeerEstado(e) });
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
            lista.Add(new AutorizacionNuki(id, Entero(e, "type") ?? -1, Texto(e, "name"), Texto(e, "code"),
                Fecha(e, "allowedFromDate"), Fecha(e, "allowedUntilDate"), !e.TryGetProperty("enabled", out var en) || en.ValueKind != JsonValueKind.False)
            {
                DiasSemana = Entero(e, "allowedWeekDays") is int dias and > 0 ? dias : TodosLosDias,
                DesdeMinutos = Entero(e, "allowedFromTime") ?? 0,
                HastaMinutos = Entero(e, "allowedUntilTime") ?? 0,
                UltimoUsoUtc = Fecha(e, "lastActiveDate"),
                IdEnCerradura = Texto(e, "authId"),
            });
        }
        return lista;
    }

    /// <summary>
    /// El estado de la cerradura en GET /smartlock: state (state, doorState, batteryCharge, batteryCritical, keypadBatteryCritical), serverState,
    /// firmwareVersion (entero con las tres cifras: 0x040308 = 4.3.8) y el cierre automático de advancedConfig (autoLock y autoLockTimeout). Null si no viene nada de eso.
    /// </summary>
    internal static EstadoCerraduraNukiApi? LeerEstado(JsonElement e)
    {
        var hayEstado = e.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.Object;
        var servidor = Entero(e, "serverState");
        if (!hayEstado && servidor is null) return null;
        string? firmware = Entero(e, "firmwareVersion") is int f and > 0 ? $"{(f >> 16) & 0xFF}.{(f >> 8) & 0xFF}.{f & 0xFF}" : Texto(e, "firmwareVersion");
        string? ajustes = null;
        if (e.TryGetProperty("advancedConfig", out var ac) && ac.ValueKind == JsonValueKind.Object)
        {
            // La API da «autoLock» (prueba real del 26/12/2026); «autoLockEnabled» se acepta también.
            if ((ac.TryGetProperty("autoLock", out var al) || ac.TryGetProperty("autoLockEnabled", out al)) && al.ValueKind is JsonValueKind.True or JsonValueKind.False)
                ajustes = al.ValueKind == JsonValueKind.True
                    ? Entero(ac, "autoLockTimeout") is int segundos and > 0 ? $"Cierre automático a los {TextoEspera(segundos)}" : "Cierre automático"
                    : "Sin cierre automático";
        }
        if (e.TryGetProperty("config", out var cf) && cf.ValueKind == JsonValueKind.Object && Logico(cf, "autoUnlatch"))
            ajustes = ajustes is null ? "Abre el pestillo al abrir" : $"{ajustes} · abre el pestillo al abrir";
        var bateria = hayEstado ? Entero(st, "batteryCharge") : null;
        return new EstadoCerraduraNukiApi(hayEstado ? Entero(st, "state") : null, hayEstado ? Entero(st, "doorState") : null, servidor is null or 0,
            bateria is int b ? Math.Clamp(b, 0, 100) : null, hayEstado && Logico(st, "batteryCritical"), hayEstado && Logico(st, "keypadBatteryCritical"), firmware, ajustes);
    }

    private static string TextoEspera(int segundos) => segundos % 60 == 0 ? $"{segundos / 60} min" : segundos < 60 ? $"{segundos} s" : $"{segundos / 60} min {segundos % 60} s";

    internal static IReadOnlyList<RegistroNuki> LeerRegistro(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var lista = new List<RegistroNuki>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return lista;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object || Fecha(e, "date") is not DateTime fecha) continue;
            lista.Add(new RegistroNuki(Texto(e, "id") ?? "", Texto(e, "authId") is { Length: > 0 } a ? a : null, Texto(e, "name")?.Trim(),
                Entero(e, "action") ?? 0, Entero(e, "trigger") ?? 0, Entero(e, "state") ?? 0, fecha));
        }
        return lista;
    }

    private static int? Entero(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var n) ? n : null;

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
