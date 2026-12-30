using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>Conexión de una sociedad con la web de huéspedes (la clave solo se descifra en memoria).</summary>
/// <param name="MotivoClave">Por qué la clave guardada no se puede usar; null si se puede.</param>
public sealed record ConexionWebHuespedes(string IdSociedad, bool Activa, string? Direccion, string? Clave, string? MotivoClave, int DiasAntes, string? TextoMensaje, int TipoIva)
{
    /// <summary>Plazas de cada piso para confirmar las personas (confirmar-personas); un bebé con cuna no ocupa plaza.</summary>
    public int Plazas { get; init; } = ServicioWebHuespedes.PlazasPorDefecto;

    /// <summary>Cunas de cada piso (confirmar-personas).</summary>
    public int Cunas { get; init; } = 1;

    /// <summary>Los pisos admiten mascotas (confirmar-personas).</summary>
    public bool AdmiteMascotas { get; init; } = true;
}

/// <summary>
/// Datos del enlace firmado de una reserva, con los nombres de campo del README de DinamicaTech/web-huespedes: <c>r</c> reserva, <c>c</c> código
/// visible, <c>p</c> piso, <c>mu</c> municipio, <c>e</c>/<c>s</c> entrada y salida, <c>a</c>/<c>m</c> adultos y menores conocidos, <c>tg</c>/<c>tm</c>
/// tarifas en céntimos, <c>i</c> IVA en %, <c>x</c> caducidad. El idioma no va: la web usa el del navegador del huésped.
/// </summary>
public sealed record DatosEnlaceTasa(string Reserva, string Codigo, string Piso, string Municipio, DateTime Entrada, DateTime Salida, int Adultos, int Menores,
    int TarifaGeneralCentimos, int RecargoCentimos, int TipoIva, DateTime Caducidad)
{
    /// <summary>
    /// Enlace para confirmar las personas en vez de pagar la tasa (confirmar-personas): lleva además <c>f</c> "p", <c>pl</c> plazas, <c>cu</c> cunas y
    /// <c>ma</c> si se admiten mascotas.
    /// </summary>
    public bool ConfirmarPersonas { get; init; }
    public int Plazas { get; init; }
    public int Cunas { get; init; }
    public bool AdmiteMascotas { get; init; }
}

/// <summary>Enlace de cobro de una venta, con el mensaje para el huésped.</summary>
/// <param name="AvisoCorto">Por qué va el enlace largo en vez del corto; null si va el corto (o no se ha pedido).</param>
public sealed record EnlaceTasa(string IdSociedad, int IdVentaPorFacturar, string Rotulo, string Url, string Mensaje, DatosEnlaceTasa Datos, string? IdApiAvaibook, DateTime? EnviadoAntes, decimal? Cobrado,
    string? AvisoCorto = null)
{
    /// <summary>Por dónde ha salido al enviarlo (Avaibook, WhatsApp o los dos) y, si un canal ha fallado, por qué (integraciones/whatsapp E5).</summary>
    public string? Canales { get; init; }
}

/// <summary>Pide a la web de huéspedes el enlace corto (/k/&lt;código&gt;) de un enlace firmado.</summary>
public interface IAcortadorEnlaces
{
    /// <summary>El enlace corto, o un fallo con el motivo (la web no responde, no acepta la firma…).</summary>
    Task<Resultado<string>> AcortarAsync(string direccion, string token, CancellationToken cancelacion = default);
}

/// <summary><c>POST &lt;dirección&gt;/api/corto</c> con <c>{"t": "&lt;enlace firmado&gt;"}</c>; la web responde <c>{"url": "…/k/&lt;código&gt;"}</c>.</summary>
public sealed class AcortadorEnlacesHttp(HttpClient http) : IAcortadorEnlaces
{
    public async Task<Resultado<string>> AcortarAsync(string direccion, string token, CancellationToken cancelacion = default)
    {
        var url = direccion.Trim().TrimEnd('/') + "/api/corto";
        try
        {
            using var contenido = new StringContent(JsonSerializer.Serialize(new { t = token }), Encoding.UTF8, "application/json");
            using var respuesta = await http.PostAsync(url, contenido, cancelacion);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (!respuesta.IsSuccessStatusCode)
                return Resultado<string>.Fallo(new Error("WebHuespedes.CortoRechazado", $"La web de huéspedes no ha acortado el enlace (respuesta {(int)respuesta.StatusCode}).", null,
                    (int)respuesta.StatusCode == 400 ? "La web no acepta la firma: la clave de los enlaces no es la misma en ProContaVF y en Cloudflare." : null,
                    $"Revisa la dirección y la clave en {DondeSeCambia}."));
            using var json = JsonDocument.Parse(cuerpo);
            var corto = json.RootElement.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (string.IsNullOrWhiteSpace(corto) || !corto.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return Resultado<string>.Fallo(new Error("WebHuespedes.CortoRaro", "La web de huéspedes ha respondido sin enlace corto.", null, null, null));
            return Resultado<string>.Correcto(corto);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return Resultado<string>.Fallo(new Error("WebHuespedes.SinRespuesta", "La web de huéspedes no responde.", null, ex.Message, "Comprueba la conexión a internet."));
        }
    }

    private const string DondeSeCambia = "Parámetros y tablas › Integraciones › «Web de huéspedes · Conexión»";
}

/// <summary>Lo que confirmó el huésped en la web sin pagar (confirmar-personas): adultos, niños (2 a 16), bebés, mascotas, cuna y cuándo (UTC).</summary>
public sealed record PersonasWeb(string Reserva, int Adultos, int Ninos, int Bebes, int Mascotas, bool Cuna, DateTime Fecha);

/// <summary>Respuesta de la web a la consulta de pagadas: las tasas pagadas y, desde confirmar-personas, lo que confirmaron los huéspedes.</summary>
public sealed record RespuestaWebHuespedes(IReadOnlyList<PagoTasaWeb> Pagadas, IReadOnlyList<PersonasWeb> Personas);

/// <summary>Una tasa pagada que recuerda la web de huéspedes (su almacén de reservas pagadas), sin datos personales.</summary>
/// <param name="Reserva">La <c>r</c> del enlace con que se pagó.</param>
/// <param name="Captura">Id de la captura de PayPal, que es el de la transacción que trae después «Descargar PayPal…»; null si la web no lo guardó.</param>
public sealed record PagoTasaWeb(string Reserva, decimal Importe, DateTime Fecha, string? Captura, int? Adultos, int? Menores);

/// <summary>Pregunta a la web de huéspedes qué reservas tienen la tasa pagada (planilla-de-reservas/planning).</summary>
public interface IConsultaPagosWeb
{
    /// <summary>Las pagadas de entre las reservas que van en la consulta firmada, o un fallo con el motivo (la web no responde, no acepta la firma…).</summary>
    Task<Resultado<RespuestaWebHuespedes>> PagadasAsync(string direccion, string token, CancellationToken cancelacion = default);
}

/// <summary>
/// <c>POST &lt;dirección&gt;/api/pagadas</c> con <c>{"t": "&lt;consulta firmada&gt;"}</c>; la web responde <c>{"pagadas": {"&lt;r&gt;": {"importe": "46.20",
/// "fecha": "2026-12-26", "captura": "…", "adultos": 2, "menores": 1}}, "personas": {"&lt;r&gt;": {"a": 2, "n": 1, "b": 1, "m": 0, "cuna": true,
/// "fecha": "2026-12-28T19:30:00Z"}}}</c> con solo las reservas pagadas y las confirmadas (una web anterior no manda «personas»).
/// </summary>
public sealed class ConsultaPagosWebHttp(HttpClient http) : IConsultaPagosWeb
{
    public async Task<Resultado<RespuestaWebHuespedes>> PagadasAsync(string direccion, string token, CancellationToken cancelacion = default)
    {
        var url = direccion.Trim().TrimEnd('/') + "/api/pagadas";
        try
        {
            using var contenido = new StringContent(JsonSerializer.Serialize(new { t = token }), Encoding.UTF8, "application/json");
            using var respuesta = await http.PostAsync(url, contenido, cancelacion);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancelacion);
            if (!respuesta.IsSuccessStatusCode)
                return Resultado<RespuestaWebHuespedes>.Fallo(new Error("WebHuespedes.ConsultaRechazada",
                    $"La web de huéspedes no ha dicho qué tasas están pagadas (respuesta {(int)respuesta.StatusCode}).", null,
                    (int)respuesta.StatusCode switch
                    {
                        400 => "La web no acepta la firma: la clave de los enlaces no es la misma en ProContaVF y en Cloudflare, o el reloj de este equipo va mal.",
                        404 => "La web aún no tiene la consulta de pagadas: hay que publicar en Cloudflare la versión nueva de la web de huéspedes.",
                        _ => null,
                    },
                    $"Revisa la dirección y la clave en {ServicioWebHuespedes.DondeSeCambia}. Mientras, «Descargar PayPal…» recoge los cobros."));
            return Resultado<RespuestaWebHuespedes>.Correcto(new RespuestaWebHuespedes(ServicioWebHuespedes.LeerPagadas(cuerpo), ServicioWebHuespedes.LeerPersonas(cuerpo)));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return Resultado<RespuestaWebHuespedes>.Fallo(new Error("WebHuespedes.SinRespuesta", "La web de huéspedes no responde.", null, ex.Message,
                "Comprueba la conexión a internet y pulsa «Actualizar». Mientras, «Descargar PayPal…» recoge los cobros."));
        }
    }
}

/// <summary>Un cobro de la web de huéspedes leído de los movimientos de PayPal descargados.</summary>
/// <param name="Reserva">La <c>r</c> del enlace (del <c>invoice_id</c> TT-&lt;reserva&gt; o del <c>custom_id</c>).</param>
public sealed record CobroTasaWeb(string Reserva, string IdTransaccion, DateTime Fecha, decimal Importe, int? Adultos, int? Menores);

/// <summary>Lo que ha hecho «recoger los cobros de la web» tras descargar PayPal (sin datos personales).</summary>
public sealed record ResumenCobrosTasa(int Apuntados, decimal Importe, int SinCambios, IReadOnlyList<string> SinVenta, IReadOnlyList<string> Avisos)
{
    /// <summary>Reservas en que se ha apuntado lo que confirmó el huésped (confirmar-personas).</summary>
    public int Confirmadas { get; init; }

    /// <summary>Texto corto para la barra de estado; null si no hay nada de la web.</summary>
    public string? Texto
    {
        get
        {
            if (Apuntados == 0 && Confirmadas == 0 && SinVenta.Count == 0 && Avisos.Count == 0) return null;
            var partes = new List<string>();
            if (Confirmadas > 0) partes.Add($"{(Confirmadas == 1 ? "1 reserva" : $"{Confirmadas} reservas")} con las personas confirmadas por el huésped");
            if (Apuntados > 0) partes.Add($"{(Apuntados == 1 ? "1 cobro" : $"{Apuntados} cobros")} de la tasa turística en la web apuntado{(Apuntados == 1 ? "" : "s")} en su reserva ({ServicioImpuestoTuristico.Euros(Importe)} €)");
            if (SinVenta.Count > 0) partes.Add($"{(SinVenta.Count == 1 ? "1 cobro" : $"{SinVenta.Count} cobros")} de la web sin venta que lo reconozca ({string.Join(", ", SinVenta)})");
            if (Avisos.Count > 0) partes.Add(string.Join(" ", Avisos));
            return string.Join(". ", partes) + ".";
        }
    }
}

/// <summary>
/// Enlace para el huésped (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped, entrega 2): firma el enlace de cobro de la tasa turística de
/// una venta para la web de huéspedes, lo envía al huésped por el API de mensajes de Avaibook y recoge los cobros de la web entre los movimientos de
/// PayPal descargados, apuntando en la venta lo cobrado y las personas declaradas. Nada de esto factura ni contabiliza.
/// </summary>
public sealed class ServicioWebHuespedes
{
    public const string Tabla = "ConexionesWebHuespedes";

    /// <summary>Prefijo del <c>invoice_id</c> de los pedidos de la web.</summary>
    public const string PrefijoFactura = "TT-";

    /// <summary>Días que sigue valiendo el enlace después de la salida.</summary>
    public const int DiasCaducidad = 30;

    /// <summary>Máximo de caracteres de un mensaje en el API de Avaibook.</summary>
    public const int LongitudMaximaMensaje = 3200;

    public const int TipoIvaPorDefecto = 10;

    /// <summary>Texto del mensaje si la conexión no tiene uno propio.</summary>
    /// <remarks>Texto de Ronald (2026-12-23), con la versión en inglés delante y un solo enlace al final.</remarks>
    public const string MensajePorDefecto =
        "Hello! We hope you enjoy your stay.\n" +
        "Current regulations require us to charge a tourist tax for each adult guest per night. At this link you can pay securely and see how the tax is calculated, with more information:\n\n" +
        "¡Hola! Esperamos que disfrutes de tu estancia.\n" +
        "Te recordamos que la normativa actual nos exige cobrar una tasa turística a cada huésped adulto por cada noche de estancia. En este enlace puedes pagar de forma segura y encontrar el cálculo de la tasa turística así como más información:\n\n" +
        "{enlace}";

    /// <summary>Texto del mensaje con el enlace para confirmar las personas (confirmar-personas, mensaje 1b), en inglés y en español.</summary>
    public const string MensajePersonasPorDefecto =
        "Hello! To get the flat ready, please tell us who is coming: adults, children, infants and pets. It only takes a minute at this link:\n\n" +
        "¡Hola! Para preparar el piso, cuéntanos quién viene: adultos, niños, bebés y mascotas. Es un momento, en este enlace:\n\n" +
        "{enlace}";

    /// <summary>Plazas de cada piso si la conexión no dice otra cosa (propietario 2026-12-28: 4 plazas, dos habitaciones).</summary>
    public const int PlazasPorDefecto = 4;

    internal const string DondeSeCambia = "Parámetros y tablas › Integraciones › «Web de huéspedes · Conexión»";

    private readonly IBaseDatos _bd;
    private readonly IClienteAvaibook? _avaibook;
    private readonly IAcortadorEnlaces? _acortador;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;
    private readonly IConsultaPagosWeb? _consulta;

    public ServicioWebHuespedes(IBaseDatos bd, IClienteAvaibook? avaibook = null, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null,
        IAcortadorEnlaces? acortador = null, IConsultaPagosWeb? consulta = null)
    {
        _acortador = acortador;
        _consulta = consulta;
        _bd = bd;
        _avaibook = avaibook;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    /// <summary>Si se puede enviar por Avaibook (la aplicación da el cliente del API).</summary>
    public bool PuedeEnviar => _avaibook is not null;

    public Task<ConexionWebHuespedes?> ConexionAsync(string idSociedad) => _bd.EjecutarAsync(s => ConexionAsync(s, idSociedad));

    internal static Task<ConexionWebHuespedes?> ConexionAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarPrimeroAsync($"SELECT IdSociedad, Activa, Direccion, ClaveProtegida, DiasAntes, TextoMensaje, TipoIva, Plazas, Cunas, SinMascotas FROM {Tabla} WHERE IdSociedad = ?", f =>
        {
            var protegida = f.Texto("ClaveProtegida");
            var clave = SecretoProtegido.Desproteger(protegida);
            return new ConexionWebHuespedes((f.Texto("IdSociedad") ?? "").Trim(), f.Logico("Activa"), f.Texto("Direccion")?.Trim(), clave,
                string.IsNullOrWhiteSpace(protegida) ? "no hay clave de enlaces guardada" : clave is null ? "la clave guardada no se puede descifrar en este equipo" : null,
                f.EnteroNulo("DiasAntes") ?? 0, f.Texto("TextoMensaje"), f.EnteroNulo("TipoIva") ?? TipoIvaPorDefecto)
            {
                Plazas = f.EnteroNulo("Plazas") is int pl and > 0 ? Math.Min(pl, 30) : PlazasPorDefecto,
                Cunas = f.EnteroNulo("Cunas") is int cu and >= 0 ? Math.Min(cu, 5) : 1,
                AdmiteMascotas = !f.Logico("SinMascotas"),
            };
        }, idSociedad);

    // ---------- el enlace ----------

    /// <summary>Enlace de cobro de la tasa turística de una venta y el mensaje para el huésped.</summary>
    /// <remarks>Con acortador, el enlace es el corto de la web (/k/&lt;código&gt;); si la web no lo da, va el largo y <see cref="EnlaceTasa.AvisoCorto"/> dice por qué.</remarks>
    public Task<Resultado<EnlaceTasa>> EnlaceAsync(int idVentaPorFacturar, CancellationToken cancelacion = default) => EnlaceAsync(idVentaPorFacturar, false, cancelacion);

    /// <summary>
    /// Enlace para que el huésped confirme las personas sin pagar (confirmar-personas): el mismo enlace firmado con <c>f</c> "p" y las plazas, cunas y
    /// mascotas de la conexión, y el mensaje <see cref="MensajePersonasPorDefecto"/>.
    /// </summary>
    public Task<Resultado<EnlaceTasa>> EnlacePersonasAsync(int idVentaPorFacturar, CancellationToken cancelacion = default) => EnlaceAsync(idVentaPorFacturar, true, cancelacion);

    private async Task<Resultado<EnlaceTasa>> EnlaceAsync(int idVentaPorFacturar, bool personas, CancellationToken cancelacion)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<EnlaceTasa>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para preparar el enlace de cobro de la tasa turística.", null, null,
                "Pídeselo a quien administra los permisos."));
        var r = await _bd.EjecutarAsync(async s =>
        {
            var v = await RepositorioVentas.CargarAsync(s, idVentaPorFacturar);
            if (v is null)
                return Resultado<Preparado>.Fallo(new Error("Ventas.NoExiste", $"{VentaPorFacturar.RotuloDe(idVentaPorFacturar)} ya no existe.", null,
                    "Otra persona la ha borrado.", "Actualiza la lista de ventas."));
            var conexion = await ConexionAsync(s, v.IdSociedad);
            if (ComprobarConexion(conexion) is Error e) return Resultado<Preparado>.Fallo(e);
            var parametros = await ServicioImpuestoTuristico.ParametrosAsync(s);
            var pisos = await ServicioImpuestoTuristico.PisosAsync(s, v.IdSociedad);
            var datos = Datos(v, pisos, parametros, conexion!.TipoIva, _reloj.Ahora.Date);
            if (!datos.EsCorrecto) return Resultado<Preparado>.Fallo(datos.Errores);
            var d = personas ? ParaPersonas(datos.Valor, conexion) : datos.Valor;
            return Resultado<Preparado>.Correcto(new Preparado(v, conexion, d, Token(d, conexion.Clave!)));
        });
        if (!r.EsCorrecto) return Resultado<EnlaceTasa>.Fallo(r.Errores);
        // Fuera de la sesión de datos, para no tener la BD abierta mientras responde la web.
        var (venta, cx, d, token) = r.Valor;
        var url = Url(cx.Direccion!, token);
        string? aviso = null;
        if (_acortador is not null)
        {
            var corto = await _acortador.AcortarAsync(cx.Direccion!, token, cancelacion);
            if (corto.EsCorrecto) url = corto.Valor;
            else aviso = corto.Errores.FirstOrDefault() is { } f ? string.Join(" ", new[] { f.Mensaje, f.Causa }.Where(t => !string.IsNullOrWhiteSpace(t)))
                : "La web de huéspedes no ha dado el enlace corto.";
        }
        // El texto del 1b se cambia en la pestaña «Mensajes» de Ventas › Avaibook; sin texto propio vale el de fábrica.
        var textoPersonas = personas ? await _bd.EjecutarAsync(s => ServicioMensajesHuespedes.TextoPersonasAsync(s, venta.IdSociedad)) : null;
        var mensaje = personas ? Mensaje(textoPersonas ?? MensajePersonasPorDefecto, url, d, venta.Titular) : Mensaje(cx.TextoMensaje, url, d, venta.Titular);
        return Resultado<EnlaceTasa>.Correcto(new EnlaceTasa(venta.IdSociedad, venta.IdVentaPorFacturar, venta.Rotulo, url, mensaje, d,
            venta.IdApiAvaibook, personas ? venta.EnlacePersonasEnviado : venta.EnlaceTasaEnviado, venta.TasaCobrada, aviso));
    }

    /// <summary>Los datos del enlace para confirmar las personas: los del enlace de cobro con las plazas, cunas y mascotas de la conexión.</summary>
    public static DatosEnlaceTasa ParaPersonas(DatosEnlaceTasa d, ConexionWebHuespedes c) =>
        d with { ConfirmarPersonas = true, Plazas = Math.Clamp(c.Plazas, 1, 30), Cunas = Math.Clamp(c.Cunas, 0, 5), AdmiteMascotas = c.AdmiteMascotas };

    private sealed record Preparado(VentaPorFacturar Venta, ConexionWebHuespedes Conexion, DatosEnlaceTasa Datos, string Token);

    private static Error? ComprobarConexion(ConexionWebHuespedes? c)
    {
        if (c is null || string.IsNullOrWhiteSpace(c.Direccion))
            return new Error("WebHuespedes.SinConexion", "Aún no está configurada la web de huéspedes.", null,
                "El enlace necesita la dirección de la web y la clave con que se firman los enlaces.", $"Ponlas en {DondeSeCambia} y guarda.");
        if (!c.Activa)
            return new Error("WebHuespedes.Desactivada", "La conexión con la web de huéspedes está desactivada.", null, null, $"Marca «Conexión activa» en {DondeSeCambia} y guarda.");
        if (c.Clave is null)
            return new Error("WebHuespedes.SinClave", $"No puedo firmar el enlace: {c.MotivoClave}.", null,
                "La clave se guarda cifrada para este equipo y usuario de Windows, y debe ser la misma que CLAVE_ENLACES de la web en Cloudflare.",
                $"Escríbela de nuevo en «Clave de los enlaces» de {DondeSeCambia} y guarda.");
        return null;
    }

    /// <summary>
    /// Los datos del enlace de una venta, sin base de datos (lo usan las pruebas): adultos = personas − menores; tarifa vigente el día de entrada en el
    /// municipio del piso; caduca <see cref="DiasCaducidad"/> días después de la salida.
    /// </summary>
    public static Resultado<DatosEnlaceTasa> Datos(VentaPorFacturar v, IReadOnlyDictionary<int, (string Nombre, string? Municipio)> pisos, ParametrosImpuestoTuristico parametros,
        int tipoIva, DateTime hoy)
    {
        static Resultado<DatosEnlaceTasa> Fallo(string mensaje, string? porque, string queHacer) =>
            Resultado<DatosEnlaceTasa>.Fallo(new Error("WebHuespedes.SinEnlace", mensaje, null, porque, queHacer));
        if (v.Anulada) return Fallo($"{v.Rotulo} está anulada: no hay tasa que cobrar.", null, "Si la reserva sigue en pie, reactívala antes.");
        if (v.EstanciaExenta) return Fallo($"{v.Rotulo} es una estancia exenta del impuesto turístico: no hay tasa que cobrar.", null, "Si no es exenta, quita la marca en su ficha.");
        if (v.IdActivo is not int idActivo || !pisos.TryGetValue(idActivo, out var piso))
            return Fallo($"{v.Rotulo} no tiene piso (activo relacionado).", "El enlace lleva el piso y su municipio, que da la tarifa.", "Pon el activo en la ficha de la venta y guarda.");
        var tarifa = parametros.Vigente(piso.Municipio, v.FechaReferencia);
        if (tarifa is null)
            return Fallo($"No hay tarifa del impuesto turístico para {piso.Municipio ?? "el municipio de " + piso.Nombre} el {v.FechaReferencia:dd/MM/yyyy}.",
                string.IsNullOrWhiteSpace(piso.Municipio) ? $"El piso {piso.Nombre} no tiene municipio en su dirección." : "Las tarifas son por municipio y fecha de entrada.",
                string.IsNullOrWhiteSpace(piso.Municipio) ? "Pon la población en la dirección del activo (Activos › ficha › Dirección)."
                    : "Añádela en Parámetros y tablas › Modelos tributarios › Impuesto turístico.");
        var entrada = v.FechaReferencia.Date;
        var salida = v.FechaFin is DateTime f && f.Date > entrada ? f.Date : entrada.AddDays(Math.Max(1, (int)Math.Round(v.Cantidad)));
        var caducidad = salida.AddDays(DiasCaducidad);
        if (caducidad < hoy.Date)
            return Fallo($"La estancia de {v.Rotulo} acabó el {salida:dd/MM/yyyy}: el enlace ya habría caducado.", $"Los enlaces valen hasta {DiasCaducidad} días después de la salida.",
                "Cobra la tasa por otra vía (por ejemplo, en metálico) y apúntalo en la venta.");
        var menores = Math.Max(0, v.Menores ?? 0);
        var adultos = v.Personas is int p ? Math.Max(0, p - menores) : 0;
        var codigo = Primero(v.Referencia, v.IdExterno, v.IdAvaibook) ?? v.Rotulo;
        return Resultado<DatosEnlaceTasa>.Correcto(new DatosEnlaceTasa(Referencia(v), Recortar(codigo, 40), Recortar(piso.Nombre, 80),
            Recortar(ServicioImpuestoTuristico.MunicipioBonito(piso.Municipio!, parametros), 60), entrada, salida, Math.Min(adultos, 30), Math.Min(menores, 30),
            Centimos(tarifa.TarifaGeneral), Centimos(tarifa.RecargoMunicipal), Math.Clamp(tipoIva, 0, 50), caducidad));
    }

    /// <summary>
    /// La <c>r</c> del enlace, que la web usa en el pedido de PayPal (TT-&lt;r&gt;) y para recordar las pagadas: el código de la reserva en la web de
    /// Avaibook si la venta lo tiene; si no, «V» y el número de la venta.
    /// </summary>
    public static string Referencia(VentaPorFacturar v) =>
        v.IdAvaibook is { } a && System.Text.RegularExpressions.Regex.IsMatch(a.Trim(), "^[A-Za-z0-9_-]{1,40}$") ? a.Trim().ToUpperInvariant()
        : $"V{v.IdVentaPorFacturar.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>¿Es <paramref name="referencia"/> la de esta venta? Vale tanto el código de Avaibook como «V» y su número, por si la venta tuvo uno u otro al firmar.</summary>
    public static bool EsDeLaVenta(VentaPorFacturar v, string referencia) =>
        string.Equals(referencia, $"V{v.IdVentaPorFacturar.ToString(CultureInfo.InvariantCulture)}", StringComparison.OrdinalIgnoreCase)
        || (v.IdAvaibook is { } a && string.Equals(referencia, a.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>El token del enlace: base64url(JSON de los datos) + «.» + base64url(HMAC-SHA256 de esa primera parte con la clave compartida).</summary>
    public static string Token(DatosEnlaceTasa d, string clave)
    {
        using var memoria = new MemoryStream();
        using (var w = new Utf8JsonWriter(memoria, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 1);
            w.WriteString("r", d.Reserva);
            w.WriteString("c", d.Codigo);
            w.WriteString("p", d.Piso);
            w.WriteString("mu", d.Municipio);
            w.WriteString("e", d.Entrada.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteString("s", d.Salida.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteNumber("a", d.Adultos);
            w.WriteNumber("m", d.Menores);
            w.WriteNumber("tg", d.TarifaGeneralCentimos);
            w.WriteNumber("tm", d.RecargoCentimos);
            w.WriteNumber("i", d.TipoIva);
            w.WriteString("x", d.Caducidad.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (d.ConfirmarPersonas)
            {
                w.WriteString("f", "p");
                w.WriteNumber("pl", d.Plazas);
                w.WriteNumber("cu", d.Cunas);
                w.WriteNumber("ma", d.AdmiteMascotas ? 1 : 0);
            }
            w.WriteEndObject();
        }
        var cuerpo = Base64Url(memoria.ToArray());
        var firma = HMACSHA256.HashData(Encoding.UTF8.GetBytes(clave), Encoding.ASCII.GetBytes(cuerpo));
        return cuerpo + "." + Base64Url(firma);
    }

    /// <summary>La dirección de la web con el token: https://tasa.dinamica.tech/?t=…</summary>
    public static string Url(string direccion, string token) => direccion.Trim().TrimEnd('/') + "/?t=" + token;

    /// <summary>El mensaje para el huésped: el texto de la conexión (o el de por defecto) con {enlace}, {huesped}, {piso}, {entrada} y {salida}.</summary>
    public static string Mensaje(string? plantilla, string url, DatosEnlaceTasa d, string? huesped = null)
    {
        var texto = string.IsNullOrWhiteSpace(plantilla) ? MensajePorDefecto : plantilla.Trim();
        if (!texto.Contains("{enlace}", StringComparison.Ordinal)) texto += "\n{enlace}";
        return texto.Replace("{enlace}", url, StringComparison.Ordinal)
            .Replace("{huesped}", huesped?.Trim() ?? "", StringComparison.Ordinal)
            .Replace("{piso}", d.Piso, StringComparison.Ordinal)
            .Replace("{entrada}", d.Entrada.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{salida}", d.Salida.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // ---------- el envío automático (entrega 3) ----------

    /// <summary>Días hacia atrás en que se buscan entradas para el envío automático (estancias más largas no reciben el envío automático).</summary>
    internal const int DiasBusqueda = 60;

    /// <summary>
    /// Lo que pagará el huésped con los adultos conocidos, en céntimos: el mismo cálculo que la web (web-huespedes, src/calculo.js), solo para
    /// enseñarlo en el aviso; el importe que vale es el que calcula la web.
    /// </summary>
    public static (int Noches, int NochesQuePagan, int Cuota, int Iva, int Total) Importe(DatosEnlaceTasa d)
    {
        var noches = Math.Max(0, (d.Salida.Date - d.Entrada.Date).Days);
        var pagan = Math.Min(noches, 7);
        var cuota = d.Adultos * pagan * (d.TarifaGeneralCentimos + d.RecargoCentimos);
        var iva = (cuota * d.TipoIva + 50) / 100;
        return (noches, pagan, cuota, iva, cuota + iva);
    }

    /// <summary>
    /// ¿Le toca hoy el envío automático? Desde «Días antes» de la entrada (0, el mismo día; −1, el día siguiente) hasta el día de salida incluido
    /// (propietario 2026-12-23 19:25: se envía también con el huésped ya en el piso), y solo si no se le ha enviado ni ha pagado.
    /// </summary>
    public static bool TocaEnviar(VentaPorFacturar v, DatosEnlaceTasa d, int diasAntes, DateTime hoy) =>
        !string.IsNullOrWhiteSpace(v.IdApiAvaibook) && v.EnlaceTasaEnviado is null && (v.TasaCobrada ?? 0) <= 0
        && hoy.Date >= d.Entrada.AddDays(-diasAntes) && hoy.Date <= d.Salida;

    /// <summary>
    /// Las ventas de la sociedad a las que toca enviar hoy el enlace (<see cref="TocaEnviar"/>), con sus datos. Vacío si la conexión con la web
    /// no está activa. Solo mira; no envía nada.
    /// </summary>
    public Task<IReadOnlyList<(VentaPorFacturar Venta, DatosEnlaceTasa Datos)>> PorEnviarAsync(string idSociedad, DateTime hoy) =>
        _bd.EjecutarAsync<IReadOnlyList<(VentaPorFacturar, DatosEnlaceTasa)>>(async s =>
        {
            var conexion = await ConexionAsync(s, idSociedad);
            if (conexion is not { Activa: true } || ComprobarConexion(conexion) is not null) return [];
            var parametros = await ServicioImpuestoTuristico.ParametrosAsync(s);
            var pisos = await ServicioImpuestoTuristico.PisosAsync(s, idSociedad);
            var ventas = await RepositorioVentas.ListarAsync(s, idSociedad, hoy.Date.AddDays(-DiasBusqueda), hoy.Date.AddDays(Math.Max(0, conexion.DiasAntes) + 1));
            var lista = new List<(VentaPorFacturar, DatosEnlaceTasa)>();
            foreach (var v in ventas.OrderBy(v => v.FechaReferencia).ThenBy(v => v.IdVentaPorFacturar))
                if (Datos(v, pisos, parametros, conexion.TipoIva, hoy) is { EsCorrecto: true } d && TocaEnviar(v, d.Valor, conexion.DiasAntes, hoy))
                    lista.Add((v, d.Valor));
            return lista;
        });

    // ---------- el envío por Avaibook ----------

    /// <summary>
    /// «Enviar enlace de cobro al huésped»: deja el mensaje con el enlace en la conversación de la reserva por el API de mensajes de Avaibook y apunta
    /// cuándo se ha enviado. Sale fuera del programa y no se puede deshacer: la pantalla lo confirma antes.
    /// </summary>
    public async Task<Resultado<EnlaceTasa>> EnviarAsync(int idVentaPorFacturar, Actor actor, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var enlace = await EnlaceAsync(idVentaPorFacturar, cancelacion);
        if (!enlace.EsCorrecto) return enlace;
        var e = enlace.Valor;
        // Por Avaibook y, si la reserva tiene móvil de WhatsApp, también por WhatsApp (integraciones/whatsapp E5): si uno falla, el otro sigue.
        var errorAvaibook = await EnviarPorAvaibookAsync(e, cancelacion);
        var (movil, titular, empresa) = await _bd.EjecutarAsync(async s =>
        {
            var v = await RepositorioVentas.CargarAsync(s, idVentaPorFacturar);
            return (v?.MovilWhatsApp, v?.Titular, await EnvioReservaWhatsApp.EmpresaAsync(s, e.IdSociedad));
        });
        var whatsApp = await EnvioReservaWhatsApp.EnviarAsync(WhatsApp, e.IdSociedad, idVentaPorFacturar, movil, EnvioReservaWhatsApp.PlantillaEnlaceTasa,
            [EnvioReservaWhatsApp.Huesped(titular), e.Datos.Piso, e.Url, empresa], EnvioReservaWhatsApp.OrigenEnlaceTasa, actor.Nombre, cancelacion);
        var canales = EnvioReservaWhatsApp.Juntar(errorAvaibook, whatsApp);
        if (!canales.Alguno) return Resultado<EnlaceTasa>.Fallo(errorAvaibook!);
        var ahora = _reloj.Ahora;
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        await _bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarEnvioEnlaceTasaAsync(s, idVentaPorFacturar, ahora); return true; });
        return Resultado<EnlaceTasa>.Correcto(e with { EnviadoAntes = ahora, Canales = canales.Texto });
    }

    /// <summary>
    /// «Enviar enlace para confirmar las personas…» (confirmar-personas): deja el mensaje con el enlace en la conversación de la reserva por el API de
    /// Avaibook y apunta cuándo. Solo por Avaibook: no hay plantilla de WhatsApp aprobada para este mensaje. No se puede deshacer: la pantalla lo confirma antes.
    /// </summary>
    public async Task<Resultado<EnlaceTasa>> EnviarPersonasAsync(int idVentaPorFacturar, Actor actor, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var enlace = await EnlacePersonasAsync(idVentaPorFacturar, cancelacion);
        if (!enlace.EsCorrecto) return enlace;
        if (await EnviarPorAvaibookAsync(enlace.Valor, cancelacion) is Error error) return Resultado<EnlaceTasa>.Fallo(error);
        var ahora = _reloj.Ahora;
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        await _bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarEnvioEnlacePersonasAsync(s, idVentaPorFacturar, ahora); return true; });
        return Resultado<EnlaceTasa>.Correcto(enlace.Valor with { EnviadoAntes = ahora, Canales = "Enviado por Avaibook." });
    }

    /// <summary>Envío por WhatsApp a la reserva (integraciones/whatsapp E5); sin él, solo por Avaibook.</summary>
    public IEnvioWhatsAppReservas? WhatsApp { get; set; }

    /// <summary>Deja el mensaje en la conversación de Avaibook; null si ha salido, o el motivo.</summary>
    private async Task<Error?> EnviarPorAvaibookAsync(EnlaceTasa e, CancellationToken cancelacion)
    {
        if (_avaibook is null)
            return new Error("WebHuespedes.SinAvaibook", "Este equipo no puede enviar mensajes por Avaibook.", null, null,
                "Usa «Copiar enlace de cobro» y pégalo en el chat de la reserva.");
        if (string.IsNullOrWhiteSpace(e.IdApiAvaibook))
            return (new Error("WebHuespedes.SinReservaAvaibook", $"{e.Rotulo} no tiene el id de su reserva en Avaibook.", null,
                "Avaibook solo deja escribir en la conversación de una reserva que ha importado el programa, y esta venta no viene de su API (o se importó antes de guardar ese id).",
                "Pulsa «Importar de Avaibook…» y vuelve a intentarlo; si sigue igual, usa «Copiar enlace de cobro» y pégalo en el chat de la reserva."));
        if (e.Mensaje.Length > LongitudMaximaMensaje)
            return new Error("WebHuespedes.MensajeLargo", $"El mensaje tiene {e.Mensaje.Length} caracteres y Avaibook admite {LongitudMaximaMensaje}.", null, null,
                $"Acorta «Texto del mensaje» en {DondeSeCambia}.");
        var conexion = await ImportadorAvaibook.LeerConexionAsync(_bd, e.IdSociedad);
        if (conexion is null || !conexion.Activa || string.IsNullOrWhiteSpace(conexion.Token))
            return new Error("Avaibook.SinConexion", "La conexión con Avaibook no está activa o no tiene token.", null,
                "El mensaje se envía con el mismo token con que se importan las reservas.", "Revísala en Parámetros y tablas › Integraciones › Avaibook · Conexión.");
        var r = await _avaibook.EnviarMensajeAsync(conexion.Direccion, conexion.Token, e.IdApiAvaibook, e.Mensaje, cancelacion);
        return r.EsCorrecto ? null : r.Errores[0];
    }

    // ---------- los cobros de la web ----------

    /// <summary>
    /// Lee los cobros de la web entre los movimientos de PayPal de la sociedad (<c>invoice_id</c> TT-&lt;reserva&gt;): por reserva, suma los movimientos
    /// completados (un reembolso con la misma referencia resta) y toma adultos y menores del <c>custom_id</c> del último cobro.
    /// </summary>
    public static IReadOnlyList<CobroTasaWeb> LeerCobros(IEnumerable<(string IdTransaccion, DateTime Fecha, string? Estado, decimal Importe, string? Moneda, string? NumeroFactura, string? Json)> movimientos)
    {
        var cobros = new List<(string Reserva, string Id, DateTime Fecha, decimal Importe, int? A, int? M)>();
        foreach (var m in movimientos)
        {
            if (!string.Equals(m.Estado, "S", StringComparison.OrdinalIgnoreCase) || !string.Equals(m.Moneda ?? "EUR", "EUR", StringComparison.OrdinalIgnoreCase)) continue;
            var (r, a, me) = LeerCustom(CampoPersonalizado(m.Json));
            var reserva = m.NumeroFactura?.Trim() is { } nf && nf.StartsWith(PrefijoFactura, StringComparison.OrdinalIgnoreCase) && nf.Length > PrefijoFactura.Length
                ? nf[PrefijoFactura.Length..] : r;
            if (string.IsNullOrWhiteSpace(reserva)) continue;
            cobros.Add((reserva.Trim(), m.IdTransaccion, m.Fecha, m.Importe, a, me));
        }
        return cobros.GroupBy(c => c.Reserva, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var ultimo = g.Where(c => c.Importe > 0).OrderBy(c => c.Fecha).LastOrDefault();
            if (ultimo.Id is null) ultimo = g.OrderBy(c => c.Fecha).Last();
            return new CobroTasaWeb(g.Key, ultimo.Id, ultimo.Fecha, g.Sum(c => c.Importe), ultimo.A, ultimo.M);
        }).ToList();
    }

    /// <summary>El <c>custom_field</c> de una transacción del API de búsqueda de PayPal (lo que la web puso en <c>custom_id</c>).</summary>
    public static string? CampoPersonalizado(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("transaction_info", out var i) && i.ValueKind == JsonValueKind.Object
                   && i.TryGetProperty("custom_field", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Lee «r=&lt;reserva&gt;;a=&lt;adultos&gt;;m=&lt;menores&gt;»; lo que falte o no se entienda, null.</summary>
    public static (string? Reserva, int? Adultos, int? Menores) LeerCustom(string? custom)
    {
        string? r = null;
        int? a = null, m = null;
        foreach (var parte in (custom ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var i = parte.IndexOf('=', StringComparison.Ordinal);
            if (i <= 0) continue;
            var valor = parte[(i + 1)..].Trim();
            switch (parte[..i].Trim().ToLowerInvariant())
            {
                case "r": r = valor.Length > 0 ? valor : null; break;
                case "a": a = int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var x) ? x : null; break;
                case "m": m = int.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : null; break;
            }
        }
        return (r, a, m);
    }

    /// <summary>
    /// Tras «Descargar PayPal…»: apunta en cada venta lo cobrado en la web (importe con IVA, fecha y transacción) y las personas que declaró el huésped
    /// (personas = adultos + menores, con origen «web»), salvo las apuntadas a mano. No factura ni contabiliza nada (enlace-para-el-huesped 2026-12-23 09:10).
    /// </summary>
    public async Task<ResumenCobrosTasa> RecogerCobrosAsync(string idSociedad)
    {
        return await _bd.EnTransaccionAsync(async s =>
        {
            var filas = await s.ConsultarAsync(
                "SELECT IdTransaccion, Fecha, Estado, Importe, Moneda, NumeroFactura, JsonBruto FROM MovimientosPayPal WHERE IdSociedad = ? AND NumeroFactura LIKE 'TT-%'",
                f => (f.Texto("IdTransaccion") ?? "", f.Fecha("Fecha"), f.Texto("Estado"), f.Decimal("Importe"), f.Texto("Moneda"), f.Texto("NumeroFactura"), f.Texto("JsonBruto")), idSociedad);
            var cobros = LeerCobros(filas);
            if (cobros.Count == 0) return new ResumenCobrosTasa(0, 0m, 0, [], []);
            var ventas = await RepositorioVentas.ListarAsync(s, idSociedad);
            int apuntados = 0, iguales = 0;
            decimal importe = 0m;
            var sinVenta = new List<string>();
            var avisos = new List<string>();
            foreach (var c in cobros)
            {
                var candidatas = ventas.Where(v => EsDeLaVenta(v, c.Reserva)).ToList();
                var v = candidatas.FirstOrDefault(x => !x.Anulada) ?? candidatas.FirstOrDefault();
                if (v is null) { sinVenta.Add(PrefijoFactura + c.Reserva); continue; }
                var cobrado = c.Importe > 0m ? c.Importe : (decimal?)null;
                // Marcada a mano como cobrada en metálico: el cobro de la web no la pisa, pero se avisa (planilla-de-reservas/planning).
                if (v.TasaEnMetalico)
                {
                    if (cobrado is not null) avisos.Add($"{v.Rotulo} tiene la tasa apuntada como cobrada en metálico y el huésped también la ha pagado en la web: devuélvele uno de los dos cobros.");
                    else iguales++;
                    continue;
                }
                var cambia = v.TasaCobrada != cobrado || !string.Equals(v.TasaTransaccion, cobrado is null ? null : c.IdTransaccion, StringComparison.Ordinal);
                if (cambia)
                {
                    await RepositorioVentas.GuardarCobroTasaAsync(s, v.IdVentaPorFacturar, cobrado, cobrado is null ? null : c.Fecha, cobrado is null ? null : c.IdTransaccion);
                    if (cobrado is decimal d) { apuntados++; importe += d; }
                    else avisos.Add($"El cobro de la web de {v.Rotulo} se ha devuelto: queda sin cobrar.");
                }
                else iguales++;
                if (cobrado is not null && c.Adultos is int a && AplicarPersonas(v, a, c.Menores ?? 0) is { } aviso)
                {
                    await RepositorioVentas.GuardarOcupacionAsync(s, v);
                    if (aviso.Length > 0) avisos.Add(aviso);
                }
            }
            return new ResumenCobrosTasa(apuntados, importe, iguales, sinVenta, avisos);
        });
    }

    // ---------- la consulta de pagadas (planilla-de-reservas/planning) ----------

    /// <summary>Reservas que van en cada consulta a la web.</summary>
    public const int ReservasPorConsulta = 100;

    /// <summary>Minutos que la web acepta una consulta firmada (por si el reloj de este equipo o el de Cloudflare se adelantan).</summary>
    public const int MinutosValidezConsulta = 10;

    /// <summary>Si la aplicación da el cliente de la consulta (si no, solo «Descargar PayPal…» sabe qué tasas están pagadas).</summary>
    public bool PuedeConsultar => _consulta is not null;

    /// <summary>
    /// La consulta firmada de las tasas pagadas: base64url(JSON {v, q: "pagadas", r: [reservas], h: hora UTC}) + «.» + base64url(HMAC-SHA256 con la clave de
    /// los enlaces), el mismo formato que el enlace. La web la rechaza si la hora se aleja más de <see cref="MinutosValidezConsulta"/> minutos de la suya.
    /// </summary>
    public static string TokenConsulta(IReadOnlyList<string> reservas, DateTime ahoraUtc, string clave)
    {
        using var memoria = new MemoryStream();
        using (var w = new Utf8JsonWriter(memoria, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 1);
            w.WriteString("q", "pagadas");
            w.WriteStartArray("r");
            foreach (var r in reservas) w.WriteStringValue(r);
            w.WriteEndArray();
            w.WriteString("h", ahoraUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
            w.WriteEndObject();
        }
        var cuerpo = Base64Url(memoria.ToArray());
        var firma = HMACSHA256.HashData(Encoding.UTF8.GetBytes(clave), Encoding.ASCII.GetBytes(cuerpo));
        return cuerpo + "." + Base64Url(firma);
    }

    /// <summary>Lee la respuesta de la web: <c>{"pagadas": {"&lt;r&gt;": {"importe", "fecha", "captura", "adultos", "menores"}}}</c>; lo que no se entienda se salta.</summary>
    public static IReadOnlyList<PagoTasaWeb> LeerPagadas(string json)
    {
        var pagos = new List<PagoTasaWeb>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("pagadas", out var pagadas) || pagadas.ValueKind != JsonValueKind.Object) return pagos;
        foreach (var p in pagadas.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Object) continue;
            var o = p.Value;
            string? Texto(string n) => o.TryGetProperty(n, out var x) ? x.ValueKind switch { JsonValueKind.String => x.GetString(), JsonValueKind.Number => x.GetRawText(), _ => null } : null;
            int? Entero(string n) => o.TryGetProperty(n, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var i) ? i : null;
            // La web guarda «sinDetalle» si PayPal dijo que ya estaba cobrada sin dar el cobro: pagada, pero sin importe; se deja para «Descargar PayPal…».
            if (!decimal.TryParse(Texto("importe"), NumberStyles.Number, CultureInfo.InvariantCulture, out var importe) || importe <= 0m) continue;
            if (!string.Equals(Texto("moneda") ?? "EUR", "EUR", StringComparison.OrdinalIgnoreCase)) continue;
            var fecha = DateTime.TryParseExact(Texto("fecha"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : DateTime.Today;
            pagos.Add(new PagoTasaWeb(p.Name, importe, fecha, Texto("captura") is { Length: > 0 and <= 30 } c ? c : null, Entero("adultos"), Entero("menores")));
        }
        return pagos;
    }

    /// <summary>Lo que confirmaron los huéspedes, del bloque «personas» de la respuesta de /api/pagadas (confirmar-personas); vacío si no viene.</summary>
    public static IReadOnlyList<PersonasWeb> LeerPersonas(string json)
    {
        var lista = new List<PersonasWeb>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("personas", out var personas) || personas.ValueKind != JsonValueKind.Object) return lista;
        foreach (var p in personas.EnumerateObject())
        {
            if (p.Value.ValueKind != JsonValueKind.Object) continue;
            var o = p.Value;
            int? Entero(string n) => o.TryGetProperty(n, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var i) && i is >= 0 and <= 30 ? i : null;
            if (Entero("a") is not int a || a < 1 || Entero("n") is not int n || Entero("b") is not int b || Entero("m") is not int m) continue;
            var cuna = o.TryGetProperty("cuna", out var c) && c.ValueKind == JsonValueKind.True;
            var fecha = o.TryGetProperty("fecha", out var f) && f.ValueKind == JsonValueKind.String
                && DateTime.TryParse(f.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var fu) ? fu : DateTime.UtcNow;
            lista.Add(new PersonasWeb(p.Name, a, n, b, m, cuna && b > 0, DateTime.SpecifyKind(fecha, DateTimeKind.Utc)));
        }
        return lista;
    }

    /// <summary>
    /// Lleva a la venta lo que confirmó el huésped (confirmar-personas): personas = adultos + niños (sin bebés, como el resto del programa), menores =
    /// niños, y bebés, mascotas, cuna y cuándo (hora de Madrid). Las personas o menores puestos a mano no se pisan. Devuelve null si ya estaba apuntado;
    /// si no, un aviso (vacío si no hay nada que decir).
    /// </summary>
    public static string? AplicarConfirmadas(VentaPorFacturar v, PersonasWeb p)
    {
        var cuando = TimeZoneInfo.ConvertTimeFromUtc(p.Fecha, ZonaMadrid);
        cuando = cuando.AddTicks(-(cuando.Ticks % TimeSpan.TicksPerSecond));
        if (v.PersonasConfirmadas == cuando) return null;
        var personas = p.Adultos + p.Ninos;
        var respetadas = false;
        if (v.OrigenPersonas == OrigenOcupacion.Mano) respetadas |= v.Personas != personas;
        else { v.Personas = personas; v.OrigenPersonas = OrigenOcupacion.Web; }
        if (OrigenOcupacion.RangoMenores(v.OrigenMenores) <= OrigenOcupacion.RangoMenores(OrigenOcupacion.Web)) { v.Menores = p.Ninos; v.OrigenMenores = OrigenOcupacion.Web; }
        else respetadas |= v.Menores != p.Ninos;
        v.Bebes = p.Bebes;
        v.Mascotas = p.Mascotas;
        v.Cuna = p.Cuna;
        v.PersonasConfirmadas = cuando;
        return respetadas
            ? $"En {v.Rotulo} el huésped confirmó {p.Adultos} adulto{(p.Adultos == 1 ? "" : "s")} y {p.Ninos} niño{(p.Ninos == 1 ? "" : "s")}, " +
              "pero la venta tiene otras personas apuntadas a mano: las dejo como están."
            : "";
    }

    private static readonly TimeZoneInfo ZonaMadrid = BuscarZonaMadrid();

    private static TimeZoneInfo BuscarZonaMadrid()
    {
        foreach (var id in new[] { "Romance Standard Time", "Europe/Madrid" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { }
        return TimeZoneInfo.Local;
    }

    /// <summary>Las ventas de las que se pregunta: no anuladas ni exentas, sin la tasa cobrada y cuyo enlace aún valdría (salida hace menos de 30 días).</summary>
    public static bool SePregunta(VentaPorFacturar v, DateTime hoy) =>
        !v.Anulada && !v.EstanciaExenta && !v.TasaPagada && CalendarioReservas.Salida(v) >= hoy.Date.AddDays(-DiasCaducidad);

    /// <summary>
    /// Pregunta a la web de huéspedes qué tasas están pagadas (al abrir el calendario o el planning y al actualizar; propietario 2026-12-26 13:40) y apunta
    /// en cada venta lo pagado (importe con IVA, fecha y captura de PayPal) y las personas que declaró el huésped, como «Descargar PayPal…», que lo
    /// encontrará igual después. Sin conexión con la web activa, no pregunta nada (Correcto con resumen vacío). No factura ni contabiliza.
    /// </summary>
    public async Task<Resultado<ResumenCobrosTasa>> ConsultarPagadasAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var vacio = new ResumenCobrosTasa(0, 0m, 0, [], []);
        if (_consulta is null) return Resultado<ResumenCobrosTasa>.Correcto(vacio);
        var hoy = _reloj.Ahora.Date;
        var (conexion, candidatas) = await _bd.EjecutarAsync(async s =>
        {
            var c = await ConexionAsync(s, idSociedad);
            if (c is not { Activa: true } || ComprobarConexion(c) is not null) return (c, (IReadOnlyList<VentaPorFacturar>)[]);
            var ventas = await RepositorioVentas.ListarAsync(s, idSociedad, hoy.AddDays(-DiasCaducidad - DiasBusqueda), hoy.AddYears(2));
            return (c, (IReadOnlyList<VentaPorFacturar>)ventas.Where(v => SePregunta(v, hoy)).ToList());
        });
        if (candidatas.Count == 0) return Resultado<ResumenCobrosTasa>.Correcto(vacio);
        // Cada venta va con su referencia y, si tiene código de Avaibook, también con «V» y su número, por si se firmó antes de tenerlo.
        var referencias = candidatas.SelectMany(v => new[] { Referencia(v), $"V{v.IdVentaPorFacturar.ToString(CultureInfo.InvariantCulture)}" })
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var pagos = new List<PagoTasaWeb>();
        var confirmadas = new List<PersonasWeb>();
        for (var i = 0; i < referencias.Count; i += ReservasPorConsulta)
        {
            var lote = referencias.Skip(i).Take(ReservasPorConsulta).ToList();
            var r = await _consulta.PagadasAsync(conexion!.Direccion!, TokenConsulta(lote, _reloj.Ahora.ToUniversalTime(), conexion.Clave!), cancelacion);
            if (!r.EsCorrecto) return Resultado<ResumenCobrosTasa>.Fallo(r.Errores);
            pagos.AddRange(r.Valor.Pagadas.Where(p => lote.Contains(p.Reserva, StringComparer.OrdinalIgnoreCase)));
            confirmadas.AddRange(r.Valor.Personas.Where(p => lote.Contains(p.Reserva, StringComparer.OrdinalIgnoreCase)));
        }
        if (pagos.Count == 0 && confirmadas.Count == 0) return Resultado<ResumenCobrosTasa>.Correcto(vacio);
        var resumen = await _bd.EnTransaccionAsync(async s =>
        {
            int apuntados = 0, conPersonas = 0;
            decimal importe = 0m;
            var avisos = new List<string>();
            // Primero lo confirmado (confirmar-personas) y después los cobros: si ya pagó, las personas que declaró al pagar son las que valen.
            foreach (var p in confirmadas)
            {
                if (candidatas.FirstOrDefault(v => EsDeLaVenta(v, p.Reserva)) is not { } c) continue;
                if (await RepositorioVentas.CargarAsync(s, c.IdVentaPorFacturar) is not { } v || AplicarConfirmadas(v, p) is not { } aviso) continue;
                await RepositorioVentas.GuardarPersonasConfirmadasAsync(s, v);
                conPersonas++;
                if (aviso.Length > 0) avisos.Add(aviso);
            }
            foreach (var p in pagos)
            {
                if (candidatas.FirstOrDefault(v => EsDeLaVenta(v, p.Reserva)) is not { } c) continue;
                // Se vuelve a leer: otro puesto o «Descargar PayPal…» puede haberla apuntado mientras respondía la web.
                if (await RepositorioVentas.CargarAsync(s, c.IdVentaPorFacturar) is not { } v || v.TasaPagada) continue;
                await RepositorioVentas.GuardarCobroTasaAsync(s, v.IdVentaPorFacturar, p.Importe, p.Fecha, p.Captura);
                apuntados++;
                importe += p.Importe;
                if (p.Adultos is int a && AplicarPersonas(v, a, p.Menores ?? 0) is { } aviso)
                {
                    await RepositorioVentas.GuardarOcupacionAsync(s, v);
                    if (aviso.Length > 0) avisos.Add(aviso);
                }
            }
            return new ResumenCobrosTasa(apuntados, importe, 0, [], avisos) { Confirmadas = conPersonas };
        });
        return Resultado<ResumenCobrosTasa>.Correcto(resumen);
    }

    /// <summary>
    /// Lleva a la venta las personas que declaró el huésped al pagar (personas = adultos + menores). Lo apuntado a mano no se pisa. Devuelve null si no
    /// cambia nada; si cambia, un aviso (vacío si no hay nada que decir).
    /// </summary>
    public static string? AplicarPersonas(VentaPorFacturar v, int adultos, int menores)
    {
        var personas = adultos + menores;
        var antes = (v.Personas, v.OrigenPersonas, v.Menores, v.OrigenMenores);
        var respetadas = false;
        if (v.OrigenPersonas == OrigenOcupacion.Mano) respetadas |= v.Personas != personas;
        else { v.Personas = personas; v.OrigenPersonas = OrigenOcupacion.Web; }
        if (OrigenOcupacion.RangoMenores(v.OrigenMenores) <= OrigenOcupacion.RangoMenores(OrigenOcupacion.Web)) { v.Menores = menores; v.OrigenMenores = OrigenOcupacion.Web; }
        else respetadas |= v.Menores != menores;
        if (antes == (v.Personas, v.OrigenPersonas, v.Menores, v.OrigenMenores)) return respetadas ? Aviso() : null;
        return respetadas ? Aviso() : "";

        string Aviso() => $"En {v.Rotulo} el huésped pagó por {adultos} adulto{(adultos == 1 ? "" : "s")} y {menores} menor{(menores == 1 ? "" : "es")}, " +
                          "pero la venta tiene otras personas apuntadas a mano: las dejo como están.";
    }

    private static int Centimos(decimal euros) => (int)Math.Round(euros * 100m, 0, MidpointRounding.AwayFromZero);

    private static string? Primero(params string?[] textos) => textos.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim();

    private static string Recortar(string t, int n) => t.Length <= n ? t : t[..n];

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
