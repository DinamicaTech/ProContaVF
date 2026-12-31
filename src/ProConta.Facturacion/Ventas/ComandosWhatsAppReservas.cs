using System.Globalization;
using System.Text;
using ProConta.Automatizaciones;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Ventas;

/// <summary>Terceros de «Nuki · Avisos por WhatsApp» con una función (NukiTercerosWhatsApp; integraciones/whatsapp E6).</summary>
internal static class TercerosWhatsAppCasa
{
    public static async Task<IReadOnlyList<(int Id, string Nombre)>> ConFuncionAsync(IBaseDatos bd, string idSociedad, string funcion) =>
        await bd.EjecutarAsync(async s => !s.LeerEsquema().ExisteTabla("NukiTercerosWhatsApp") ? (IReadOnlyList<(int, string)>)[] : await s.ConsultarAsync(
            "SELECT t.IdTercero, t.Nombre, t.NombrePersona FROM NukiTercerosWhatsApp AS n INNER JOIN Terceros AS t ON t.IdTercero = n.IdTercero " +
            "WHERE n.IdSociedad = ? AND n.Funcion = ? AND n.Activo = True AND t.Activo = True ORDER BY n.IdNukiTerceroWhatsApp",
            f => (f.Entero("IdTercero"), (string.IsNullOrWhiteSpace(f.Texto("NombrePersona")) ? f.Texto("Nombre") : f.Texto("NombrePersona"))?.Trim() ?? ""), idSociedad, funcion));
}

/// <summary>
/// Aviso por WhatsApp del cierre de las reservas del día (integraciones/avaibook) a los terceros con la función «Aviso del cierre de reservas»: plantilla
/// cierre_reservas con la fecha y la lista de pisos, o cierre_reservas_fallo si no se ha podido cerrar ninguno.
/// </summary>
public sealed class AvisoCierreWhatsApp(IBaseDatos bd, IWhatsAppCasa whatsApp) : IAvisoCierreReservas
{
    public const string Plantilla = "cierre_reservas";
    public const string PlantillaFallo = "cierre_reservas_fallo";
    public const string TipoOrigen = "CierreReservas";

    public async Task<IReadOnlyList<string>> AvisarAsync(string idSociedad, ResultadoCierreReservas cierre, CancellationToken cancelacion = default) =>
        await EnviarAsync(idSociedad, Plantilla, [$"{cierre.Noche:dd/MM}", Hueco(cierre.Resumen)], cancelacion);

    public async Task<IReadOnlyList<string>> AvisarFalloAsync(string idSociedad, DateTime noche, Error error, CancellationToken cancelacion = default) =>
        await EnviarAsync(idSociedad, PlantillaFallo, [$"{noche:dd/MM}", Hueco(error.Mensaje)], cancelacion);

    private async Task<IReadOnlyList<string>> EnviarAsync(string idSociedad, string plantilla, IReadOnlyList<string> valores, CancellationToken cancelacion)
    {
        var destinatarios = await TercerosWhatsAppCasa.ConFuncionAsync(bd, idSociedad, FuncionesTercerosNuki.AvisoCierre);
        if (destinatarios.Count == 0)
            return ["Sin aviso por WhatsApp: nadie tiene la función «Aviso del cierre de reservas» en Parámetros y tablas › Integraciones › Nuki › «Avisos por WhatsApp»."];
        if (!await whatsApp.DisponibleAsync(idSociedad))
            return ["Sin aviso por WhatsApp: la conexión de WhatsApp de la sociedad no está activa (Parámetros y tablas › Integraciones › «WhatsApp»)."];
        var lineas = new List<string>();
        foreach (var (id, nombre) in destinatarios)
        {
            cancelacion.ThrowIfCancellationRequested();
            var r = await whatsApp.EnviarAvisoAsync(idSociedad, id, plantilla, valores, TipoOrigen, "Agente", cancelacion);
            lineas.Add(r.EsCorrecto ? $"Avisado {nombre}: {r.Valor}" : $"No avisado {nombre}: {r.Errores[0].Mensaje} {r.Errores[0].AccionCorrectora}".TrimEnd());
        }
        return lineas;
    }

    /// <summary>Meta no admite en un hueco saltos de línea, tabuladores ni más de cuatro espacios seguidos, y lo corta a 1.024 caracteres.</summary>
    internal static string Hueco(string texto)
    {
        var t = System.Text.RegularExpressions.Regex.Replace((texto ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' '), " {2,}", " ").Trim();
        return t.Length <= 1000 ? t : t[..997] + "...";
    }
}

/// <summary>
/// Comandos por WhatsApp de la gente de la casa (integraciones/avaibook; propietario 2026-12-27 21:00): «bloquea», desde el móvil de un tercero con la
/// función «Comandos por WhatsApp», cierra en ese momento la noche de hoy en todos los pisos libres y le contesta con el resultado (texto libre: acaba
/// de escribir). Cada mensaje se atiende una sola vez (MensajesWhatsApp.ComandoAtendido), aunque lo miren a la vez el programa y el agente. Un
/// «bloquea» que se ve con más de <see cref="MinutosValidez"/> minutos de retraso, o de otro día, no hace nada y se le dice.
/// </summary>
public sealed class ComandosWhatsAppReservas
{
    public const string ComandoBloquea = "bloquea";
    public const int MinutosValidez = 60;

    private readonly IBaseDatos _bd;
    private readonly IWhatsAppCasa _whatsApp;
    private readonly ServicioCierreReservas _cierre;
    private readonly IReloj _reloj;

    public ComandosWhatsAppReservas(IBaseDatos bd, IWhatsAppCasa whatsApp, ServicioCierreReservas cierre, IReloj? reloj = null)
    {
        _bd = bd;
        _whatsApp = whatsApp;
        _cierre = cierre;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    /// <summary>Lo que se hace al recoger los WhatsApp: con el cliente HTTP de Avaibook.</summary>
    public static ComandosWhatsAppReservas Crear(IBaseDatos bd, HttpClient http, IWhatsAppCasa whatsApp) =>
        new(bd, whatsApp, new ServicioCierreReservas(bd, new ClienteAvaibookHttp(http)));

    /// <summary>«Bloquea», «BLOQUEA.», « bloquéa! »: sin mayúsculas, acentos, signos ni espacios alrededor.</summary>
    public static bool EsBloquea(string? texto)
    {
        var t = new string((texto ?? "").Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
            .Trim().Trim('.', '!', '¡', '?', '¿', ',', ';', ' ', '"', '\'', '«', '»').ToLowerInvariant();
        return t == ComandoBloquea;
    }

    private sealed record Recibido(int Id, string Movil, string Texto, DateTime Fecha);

    /// <summary>Los móviles de los terceros que pueden mandar comandos, con su nombre.</summary>
    private async Task<Dictionary<string, string>> AutorizadosAsync(string idSociedad)
    {
        var moviles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, nombre) in await TercerosWhatsAppCasa.ConFuncionAsync(_bd, idSociedad, FuncionesTercerosNuki.Comandos))
            foreach (var m in await _whatsApp.MovilesAsync(id)) moviles.TryAdd(m, nombre);
        return moviles;
    }

    /// <summary>¿Hay algún tercero con la función «Comandos por WhatsApp»? Sin ninguno no hace falta ni recoger.</summary>
    public async Task<bool> HayAutorizadosAsync(string idSociedad) =>
        (await TercerosWhatsAppCasa.ConFuncionAsync(_bd, idSociedad, FuncionesTercerosNuki.Comandos)).Count > 0;

    private async Task<IReadOnlyList<Recibido>> PendientesAsync(string idSociedad, IReadOnlyDictionary<string, string> autorizados)
    {
        if (autorizados.Count == 0) return [];
        var desde = _reloj.Ahora.AddDays(-1);
        var filas = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdMensajeWhatsApp, Movil, Texto, FechaMensaje FROM MensajesWhatsApp WHERE IdSociedad = ? AND Sentido = 'Recibido' AND ComandoAtendido IS NULL " +
            "AND FechaMensaje >= ? ORDER BY FechaMensaje, IdMensajeWhatsApp",
            f => new Recibido(f.Entero("IdMensajeWhatsApp"), (f.Texto("Movil") ?? "").Trim(), f.Texto("Texto") ?? "", f.Fecha("FechaMensaje")), idSociedad, desde));
        return filas.Where(f => autorizados.ContainsKey(f.Movil) && EsBloquea(f.Texto)).ToList();
    }

    /// <summary>Cuántos «bloquea» de terceros autorizados quedan por atender.</summary>
    public async Task<int> PorAtenderAsync(string idSociedad) => (await PendientesAsync(idSociedad, await AutorizadosAsync(idSociedad))).Count;

    /// <summary>
    /// Atiende los «bloquea» pendientes. Devuelve una línea por comando (para el historial). Los mensajes que no son un comando, o de quien no está
    /// autorizado, no se tocan.
    /// </summary>
    public async Task<IReadOnlyList<string>> AtenderAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var autorizados = await AutorizadosAsync(idSociedad);
        var lineas = new List<string>();
        foreach (var m in await PendientesAsync(idSociedad, autorizados))
        {
            cancelacion.ThrowIfCancellationRequested();
            var ahora = _reloj.Ahora;
            // Se reserva el mensaje antes de hacer nada: si el agente y el programa lo ven a la vez, solo uno lo atiende.
            var tomado = await _bd.EjecutarAsync(s => s.EjecutarAsync(
                "UPDATE MensajesWhatsApp SET ComandoAtendido = ? WHERE IdMensajeWhatsApp = ? AND ComandoAtendido IS NULL", ahora, m.Id));
            if (tomado != 1) continue;
            var quien = autorizados[m.Movil];
            string respuesta;
            if (m.Fecha.Date != ahora.Date || (ahora - m.Fecha).TotalMinutes > MinutosValidez)
            {
                respuesta = $"He visto tarde tu «bloquea» de las {m.Fecha:HH:mm} del {m.Fecha:dd/MM} y no he cerrado nada. Si aún quieres cerrar la noche de hoy, vuelve a mandarlo.";
                lineas.Add($"«bloquea» de {quien} ({m.Fecha:dd/MM HH:mm}) visto tarde: no se ha cerrado nada.");
            }
            else
            {
                var r = await _cierre.CerrarNocheAsync(idSociedad, ahora.Date, ServicioCierreReservas.OrigenComando, $"WhatsApp {quien}", cancelacion);
                if (r.EsCorrecto)
                {
                    respuesta = $"Hecho. Noche del {ahora:dd/MM}: {r.Valor.Resumen}.";
                    lineas.Add($"«bloquea» de {quien}: {r.Valor.Resumen}.");
                }
                else
                {
                    var e = r.Errores[0];
                    respuesta = $"No he podido cerrar la noche de hoy: {e.Mensaje} {e.AccionCorrectora} Ciérrala a mano en Avaibook.".Replace("  ", " ");
                    lineas.Add($"«bloquea» de {quien}: no se ha podido cerrar. {e.Mensaje}");
                }
            }
            var envio = await _whatsApp.ResponderAsync(idSociedad, m.Movil, respuesta, "Agente", cancelacion);
            if (!envio.EsCorrecto) lineas.Add($"No se ha podido contestar a {quien}: {envio.Errores[0].Mensaje}");
        }
        return lineas;
    }
}

/// <summary>
/// Automatización «Atender los comandos de WhatsApp» (integraciones/avaibook): en cada latido del agente, si alguien puede mandar comandos, recoge los
/// WhatsApp recibidos y atiende los «bloquea», para que funcione también con ProContaVF cerrado (con el programa abierto, lo hace cada dos minutos al
/// recoger los WhatsApp). Nace automática: sin terceros con la función «Comandos por WhatsApp» no hace nada.
/// </summary>
public sealed class AccionComandosWhatsApp(ComandosWhatsAppReservas comandos, IWhatsAppCasa whatsApp) : IAccionAutomatizada
{
    public const string CodigoAccion = "COMANDOSWA";

    public string Codigo => CodigoAccion;
    public string Nombre => "Atender los comandos de WhatsApp";
    public string Descripcion => "Recoge los WhatsApp recibidos y atiende «bloquea» de quien tiene la función «Comandos por WhatsApp» en Integraciones › Nuki › «Avisos por WhatsApp»: cierra la noche de hoy en todos los pisos y le contesta.";
    public bool EmiteOEnvia(string? parametros) => false;
    public ConfiguracionAccion PorDefecto { get; } = new(NivelAutomatizacion.Automatica, Horario.CadaLatido, false);

    public async Task<Pendiente?> PendienteAsync(ContextoAccion c, CancellationToken cancelacion)
    {
        if (!await comandos.HayAutorizadosAsync(c.IdSociedad) || !await whatsApp.DisponibleAsync(c.IdSociedad)) return null;
        var recogida = await whatsApp.RecogerAsync(c.IdSociedad, cancelacion);
        var n = await comandos.PorAtenderAsync(c.IdSociedad);
        if (n == 0 && !recogida.EsCorrecto)
            return new Pendiente("No se han podido recoger los WhatsApp", [recogida.Errores[0].Mensaje, recogida.Errores[0].Causa ?? "", recogida.Errores[0].AccionCorrectora ?? ""], 0);
        return n == 0 ? null : new Pendiente(n == 1 ? "1 «bloquea» por atender" : $"{n} «bloquea» por atender", [], n);
    }

    public Task<ResultadoAccion> PrepararAsync(ContextoAccion c, Pendiente pendiente, CancellationToken cancelacion) =>
        Task.FromResult(ResultadoAccion.Hecho("Nada que preparar"));

    public async Task<ResultadoAccion> EjecutarAsync(ContextoAccion c, Pendiente? pendiente, string? preparado, CancellationToken cancelacion)
    {
        if (pendiente is { Cantidad: 0 })
            return ResultadoAccion.Fallido(new FalloAccion(pendiente.Resumen + ".", pendiente.Detalle.ElementAtOrDefault(1) ?? "",
                pendiente.Detalle.ElementAtOrDefault(2) is { Length: > 0 } q ? q : "Revisa la ficha «WhatsApp» y la de «AWS» en Parámetros y tablas › Integraciones."));
        var lineas = await comandos.AtenderAsync(c.IdSociedad, cancelacion);
        return lineas.Count == 0 ? ResultadoAccion.Hecho("Ningún comando por atender") : new ResultadoAccion(lineas.Count == 1 ? "1 comando atendido" : $"{lineas.Count} comandos atendidos", lineas);
    }
}
