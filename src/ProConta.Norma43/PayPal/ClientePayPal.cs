using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.PayPal;

/// <summary>Una página de la búsqueda de transacciones.</summary>
public sealed record PaginaPayPal(IReadOnlyList<MovimientoPayPal> Movimientos, int TotalPaginas);

/// <summary>Acceso al API REST de PayPal (para poder probar la descarga sin red).</summary>
public interface IClientePayPal
{
    /// <summary>Token de acceso OAuth (client_credentials) con el Client ID y el Secret de la app.</summary>
    Task<Resultado<string>> TokenAsync(string clienteId, string secreto, CancellationToken cancelacion = default);

    /// <summary>Una página de transacciones entre dos instantes UTC (como mucho 31 días), con todos los campos.</summary>
    Task<Resultado<PaginaPayPal>> PaginaAsync(string token, DateTime desdeUtc, DateTime hastaUtc, int pagina, CancellationToken cancelacion = default);
}

/// <summary>
/// Cliente HTTP del API de PayPal en producción (api-m.paypal.com): token OAuth y búsqueda de transacciones (permiso «Transaction
/// Search» de la app). Ante un 429 espera y lo reintenta hasta tres veces.
/// </summary>
public sealed class ClientePayPalHttp(HttpClient http, Func<TimeSpan, CancellationToken, Task>? esperar = null) : IClientePayPal
{
    public const string DireccionProduccion = "https://api-m.paypal.com";
    public const int TamanoPagina = 500;
    private const string DondeSeCambia = "Parámetros y tablas › Integraciones › «PayPal · Conexión»";
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar = esperar ?? Task.Delay;

    public string Direccion { get; init; } = DireccionProduccion;

    public async Task<Resultado<string>> TokenAsync(string clienteId, string secreto, CancellationToken cancelacion = default)
    {
        var r = await EnviarAsync(() =>
        {
            var p = new HttpRequestMessage(HttpMethod.Post, $"{Direccion}/v1/oauth2/token")
            {
                Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")]),
            };
            p.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{clienteId}:{secreto}")));
            return p;
        }, cancelacion);
        if (!r.EsCorrecto) return Resultado<string>.Fallo(r.Errores);
        var (estado, cuerpo) = r.Valor;
        if (estado is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest or HttpStatusCode.Forbidden)
            return Resultado<string>.Fallo(new Error("PayPal.ClavesNoValidas", "PayPal no acepta el Client ID o el Secret guardados.", null,
                "Son de otra app o del entorno de pruebas (Sandbox), o el Secret se ha regenerado en PayPal.",
                $"Copia el Client ID y el Secret de tu app «Live» en developer.paypal.com › Apps & Credentials y guárdalos en {DondeSeCambia}.", Recortar(cuerpo)));
        if (estado != HttpStatusCode.OK) return Resultado<string>.Fallo(Inesperado(estado, cuerpo));
        try
        {
            using var doc = JsonDocument.Parse(cuerpo);
            return doc.RootElement.TryGetProperty("access_token", out var t) && t.GetString() is { Length: > 0 } token
                ? Resultado<string>.Correcto(token)
                : Resultado<string>.Fallo(NoValida(new JsonException("Sin access_token.")));
        }
        catch (JsonException ex) { return Resultado<string>.Fallo(NoValida(ex)); }
    }

    public async Task<Resultado<PaginaPayPal>> PaginaAsync(string token, DateTime desdeUtc, DateTime hastaUtc, int pagina, CancellationToken cancelacion = default)
    {
        var url = $"{Direccion}/v1/reporting/transactions?start_date={Instante(desdeUtc)}&end_date={Instante(hastaUtc)}" +
            $"&fields=all&page_size={TamanoPagina}&page={pagina.ToString(CultureInfo.InvariantCulture)}";
        var r = await EnviarAsync(() =>
        {
            var p = new HttpRequestMessage(HttpMethod.Get, url);
            p.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            p.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            return p;
        }, cancelacion);
        if (!r.EsCorrecto) return Resultado<PaginaPayPal>.Fallo(r.Errores);
        var (estado, cuerpo) = r.Valor;
        if (estado is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            return Resultado<PaginaPayPal>.Fallo(new Error("PayPal.SinPermisoBusqueda", "PayPal acepta las claves, pero no deja consultar los movimientos.", null,
                "La app de PayPal no tiene el permiso «Transaction search», o se acaba de activar y PayPal tarda hasta unas horas en aplicarlo.",
                "En developer.paypal.com › Apps & Credentials › tu app «Live» › Features, marca «Transaction search», guarda y vuelve a probar más tarde.", Recortar(cuerpo)));
        if (estado != HttpStatusCode.OK) return Resultado<PaginaPayPal>.Fallo(Inesperado(estado, cuerpo));
        try
        {
            var (movimientos, total) = LectorTransaccionesPayPal.LeerPagina(cuerpo);
            return Resultado<PaginaPayPal>.Correcto(new PaginaPayPal(movimientos, total));
        }
        catch (JsonException ex) { return Resultado<PaginaPayPal>.Fallo(NoValida(ex)); }
    }

    /// <summary>Instante UTC como lo pide el API (ISO 8601 con zona, sin «+» que habría que escapar).</summary>
    internal static string Instante(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "-0000";

    /// <summary>Manda la petición; ante un 429 (demasiadas peticiones) espera lo que diga PayPal (o 2, 4 y 8 s) y la repite hasta tres veces.</summary>
    private async Task<Resultado<(HttpStatusCode Estado, string Cuerpo)>> EnviarAsync(Func<HttpRequestMessage> crear, CancellationToken cancelacion)
    {
        try
        {
            for (var intento = 1; ; intento++)
            {
                using var peticion = crear();
                using var respuesta = await http.SendAsync(peticion, cancelacion);
                var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
                if (respuesta.StatusCode != HttpStatusCode.TooManyRequests)
                    return Resultado<(HttpStatusCode, string)>.Correcto((respuesta.StatusCode, cuerpo));
                if (intento > 3)
                    return Resultado<(HttpStatusCode, string)>.Fallo(new Error("PayPal.DemasiadasPeticiones", "PayPal está limitando las consultas y no ha contestado.", null,
                        "Se han hecho muchas consultas seguidas y PayPal pide esperar.", "Espera unos minutos y vuelve a intentarlo: lo ya descargado se conserva y no se duplica."));
                var pausa = respuesta.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, intento));
                await _esperar(pausa > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : pausa, cancelacion);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return Resultado<(HttpStatusCode, string)>.Fallo(new Error("PayPal.SinConexion", "No he podido conectar con PayPal.", null,
                ex is TaskCanceledException ? "PayPal no ha contestado a tiempo." : "No hay conexión a Internet o PayPal no está disponible ahora.",
                "Comprueba la conexión a Internet y vuelve a intentarlo en unos minutos: lo ya descargado se conserva.", ErrorDeExcepcion.Tecnico(ex)));
        }
    }

    private static Error Inesperado(HttpStatusCode estado, string cuerpo) =>
        new("PayPal.Error", $"PayPal ha respondido {(int)estado} ({estado}).", null, "PayPal ha rechazado la consulta por un motivo que no reconozco.",
            $"Vuelve a intentarlo en unos minutos; si sigue, pulsa «Copiar» en este aviso y envíaselo a quien te da soporte (revisa también {DondeSeCambia}).", Recortar(cuerpo));

    private static Error NoValida(Exception ex) =>
        new("PayPal.RespuestaNoValida", "La respuesta de PayPal no tiene el formato esperado.", null, "Puede que PayPal haya cambiado la forma en que entrega los movimientos.",
            "No se ha guardado nada de esta consulta. Pulsa «Copiar» en este aviso y envíaselo a quien te da soporte.", ErrorDeExcepcion.Tecnico(ex));

    private static string Recortar(string s) => s.Length <= 500 ? s : s[..500];
}

/// <summary>Descarga de un periodo entero: tramos de 31 días y todas sus páginas.</summary>
public static class DescargadorPayPal
{
    public static async Task<Resultado<IReadOnlyList<MovimientoPayPal>>> DescargarAsync(IClientePayPal cliente, string token, DateTime desdeUtc, DateTime hastaUtc,
        CancellationToken cancelacion = default)
    {
        var todos = new Dictionary<string, MovimientoPayPal>(StringComparer.Ordinal);
        foreach (var (desde, hasta) in TramosPayPal.Trocear(desdeUtc, hastaUtc))
        {
            for (int pagina = 1, total = 1; pagina <= total; pagina++)
            {
                var r = await cliente.PaginaAsync(token, desde, hasta, pagina, cancelacion);
                if (!r.EsCorrecto) return Resultado<IReadOnlyList<MovimientoPayPal>>.Fallo(r.Errores);
                total = r.Valor.TotalPaginas;
                // La misma transacción puede volver en dos tramos (si cambia de estado): vale la última.
                foreach (var m in r.Valor.Movimientos) todos[m.IdTransaccion] = m;
            }
        }
        return Resultado<IReadOnlyList<MovimientoPayPal>>.Correcto(todos.Values.OrderBy(m => m.Fecha).ToList());
    }
}
