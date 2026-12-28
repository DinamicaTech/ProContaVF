using ProConta.Automatizaciones;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Lo que pasó al cerrar las reservas de una noche en cada piso (integraciones/avaibook): los que se han cerrado ahora, los que ya había cerrado el
/// programa antes ese día, los que ya estaban ocupados o cerrados en Avaibook (una reserva o un cierre del propietario, que no se tocan) y los que no
/// se han podido cerrar, con su motivo.
/// </summary>
public sealed record ResultadoCierreReservas(DateTime Noche, IReadOnlyList<string> Cerrados, IReadOnlyList<string> YaCerrados, IReadOnlyList<string> Ocupados,
    IReadOnlyList<(string Piso, Error Error)> Fallidos)
{
    /// <summary>Pisos que la noche queda sin poder reservarse: cerrados ahora, ya cerrados por el programa u ocupados.</summary>
    public int Protegidos => Cerrados.Count + YaCerrados.Count + Ocupados.Count;

    /// <summary>Una línea sin saltos, para el hueco de la plantilla de WhatsApp (Meta no admite saltos de línea en los huecos).</summary>
    public string Resumen
    {
        get
        {
            var partes = new List<string>();
            if (Cerrados.Count > 0) partes.Add("cerrados: " + string.Join(", ", Cerrados));
            if (YaCerrados.Count > 0) partes.Add("ya estaban cerrados: " + string.Join(", ", YaCerrados));
            if (Ocupados.Count > 0) partes.Add("ya ocupados o cerrados en Avaibook: " + string.Join(", ", Ocupados));
            if (Fallidos.Count > 0) partes.Add("SIN CERRAR (ciérralos a mano en Avaibook): " + string.Join(", ", Fallidos.Select(f => f.Piso)));
            return partes.Count == 0 ? "no hay ningún piso activo en Avaibook" : string.Join("; ", partes);
        }
    }

    /// <summary>Una línea por piso, para el historial de Automatizaciones y la respuesta al comando.</summary>
    public IReadOnlyList<string> Detalle =>
    [
        .. Cerrados.Select(p => $"Cerrado: {p}"),
        .. YaCerrados.Select(p => $"Ya estaba cerrado por el programa: {p}"),
        .. Ocupados.Select(p => $"Ya ocupado o cerrado en Avaibook, sin tocar: {p}"),
        .. Fallidos.Select(f => $"Sin cerrar: {f.Piso}. {f.Error.Mensaje} {f.Error.Causa} {f.Error.AccionCorrectora}".Replace("  ", " ").TrimEnd()),
    ];
}

/// <summary>Lo que pasó al liberar los bloqueos de noches ya pasadas.</summary>
public sealed record ResultadoLiberacionBloqueos(IReadOnlyList<string> Liberados, IReadOnlyList<string> Pendientes)
{
    public static ResultadoLiberacionBloqueos Nada { get; } = new([], []);
}

/// <summary>
/// Aviso por WhatsApp del cierre a los terceros elegidos en Integraciones › Nuki (función AVISO_CIERRE; integraciones/avaibook 2026-12-28). Devuelve
/// una línea por destinatario («Avisado Marta: WhatsApp a +34…» o el motivo por el que no).
/// </summary>
public interface IAvisoCierreReservas
{
    Task<IReadOnlyList<string>> AvisarAsync(string idSociedad, ResultadoCierreReservas cierre, CancellationToken cancelacion = default);

    /// <summary>Aviso de que no se ha podido cerrar ningún piso (Avaibook no responde, la conexión no vale…).</summary>
    Task<IReadOnlyList<string>> AvisarFalloAsync(string idSociedad, DateTime noche, Error error, CancellationToken cancelacion = default);
}

/// <summary>
/// Cierre de las reservas del día en Avaibook (integraciones/avaibook): bloquea en el calendario la noche que empieza hoy en cada piso libre, para que
/// nadie reserve para esa misma noche cuando ya no se puede preparar la llegada, y libera después solo esos bloqueos. Cada bloqueo queda en
/// BloqueosAvaibook; un cierre que puso el propietario no está ahí y nunca se libera. Lo usan la acción de Automatizaciones y el comando «bloquea».
/// </summary>
public sealed class ServicioCierreReservas
{
    public const string OrigenAutomatico = "AUTOMATICO";
    public const string OrigenComando = "COMANDO";

    /// <summary>Días que se sigue intentando liberar un bloqueo pasado si Avaibook no lo deja; después se da por terminado (una noche pasada ya no se reserva).</summary>
    public const int DiasReintentoLiberar = 7;

    private readonly IBaseDatos _bd;
    private readonly IClienteAvaibook _cliente;
    private readonly IReloj _reloj;

    public ServicioCierreReservas(IBaseDatos bd, IClienteAvaibook cliente, IReloj? reloj = null)
    {
        _bd = bd;
        _cliente = cliente;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    private sealed record Alojamiento(int Id, string IdExterno, string Piso);

    private async Task<Resultado<(ConexionAvaibook Conexion, string Token)>> ConexionAsync(string idSociedad)
    {
        if (await ImportadorAvaibook.LeerConexionAsync(_bd, idSociedad) is { Activa: true, Token: { Length: > 0 } token } conexion)
            return Resultado<(ConexionAvaibook, string)>.Correcto((conexion, token));
        return Resultado<(ConexionAvaibook, string)>.Fallo(new Error("Avaibook.SinConexion", "No hay conexión activa con Avaibook para cerrar las reservas del día.", null,
            "La conexión de Avaibook de la sociedad está desactivada o no tiene la clave.",
            "Actívala y pega la clave «owner» en Parámetros y tablas › Integraciones › Avaibook · Conexión."));
    }

    private Task<IReadOnlyList<Alojamiento>> AlojamientosAsync(string idSociedad) =>
        _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdAlojamientoAvaibook, IdExterno, Nombre FROM AlojamientosAvaibook WHERE IdSociedad = ? AND Activo = True ORDER BY Nombre",
            f => new Alojamiento(f.Entero("IdAlojamientoAvaibook"), (f.Texto("IdExterno") ?? "").Trim(),
                string.IsNullOrWhiteSpace(f.Texto("Nombre")) ? (f.Texto("IdExterno") ?? "").Trim() : f.Texto("Nombre")!.Trim()), idSociedad));

    /// <summary>
    /// Cierra la noche que empieza en <paramref name="noche"/> en todos los pisos activos de Avaibook (propietario 2026-12-28 10:13, «Todos»). Un piso que
    /// el programa ya cerró esa noche no se vuelve a pedir; uno que Avaibook da por ocupado o cerrado (una reserva o un cierre del propietario) no se toca.
    /// Repetirlo no duplica bloqueos. Falla entero solo si no hay conexión; el fallo de un piso sale en <see cref="ResultadoCierreReservas.Fallidos"/>.
    /// </summary>
    public async Task<Resultado<ResultadoCierreReservas>> CerrarNocheAsync(string idSociedad, DateTime noche, string origen, string operador, CancellationToken cancelacion = default)
    {
        noche = noche.Date;
        var conexion = await ConexionAsync(idSociedad);
        if (!conexion.EsCorrecto) return Resultado<ResultadoCierreReservas>.Fallo(conexion.Errores);
        var (c, token) = conexion.Valor;
        var alojamientos = await AlojamientosAsync(idSociedad);
        var yaBloqueados = (await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT IdAlojamientoAvaibook FROM BloqueosAvaibook WHERE IdSociedad = ? AND Noche = ? AND FechaLiberado IS NULL",
            f => f.Entero("IdAlojamientoAvaibook"), idSociedad, noche))).ToHashSet();
        List<string> cerrados = [], ya = [], ocupados = [];
        var fallidos = new List<(string, Error)>();
        foreach (var a in alojamientos)
        {
            cancelacion.ThrowIfCancellationRequested();
            if (yaBloqueados.Contains(a.Id)) { ya.Add(a.Piso); continue; }
            var libre = await _cliente.DisponibilidadAsync(c.Direccion, token, a.IdExterno, noche, cancelacion);
            if (!libre.EsCorrecto) { fallidos.Add((a.Piso, libre.Errores[0])); continue; }
            if (libre.Valor != 1) { ocupados.Add(a.Piso); continue; }
            var r = await _cliente.BloquearNocheAsync(c.Direccion, token, a.IdExterno, noche, cancelacion);
            if (!r.EsCorrecto) { fallidos.Add((a.Piso, r.Errores[0])); continue; }
            var ahora = _reloj.Ahora;
            await _bd.EjecutarAsync(s => s.EjecutarAsync(
                "INSERT INTO BloqueosAvaibook (IdSociedad, IdAlojamientoAvaibook, Noche, Origen, FechaBloqueo, Operador) VALUES (?, ?, ?, ?, ?, ?)",
                idSociedad, a.Id, noche, origen, ahora, Recortar(operador, 100)));
            cerrados.Add(a.Piso);
        }
        return Resultado<ResultadoCierreReservas>.Correcto(new ResultadoCierreReservas(noche, cerrados, ya, ocupados, fallidos));
    }

    /// <summary>¿Hay bloqueos del programa de noches anteriores a <paramref name="hoy"/> sin liberar?</summary>
    public async Task<int> PorLiberarAsync(string idSociedad, DateTime hoy) =>
        Convert.ToInt32(await _bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT COUNT(*) FROM BloqueosAvaibook WHERE IdSociedad = ? AND FechaLiberado IS NULL AND Noche < ?", idSociedad, hoy.Date)));

    /// <summary>
    /// Libera en Avaibook los bloqueos del programa de noches ya pasadas, para que el calendario no se quede con cierres que nadie puso a mano. Si Avaibook
    /// no lo deja, se reintenta en la siguiente ejecución durante <see cref="DiasReintentoLiberar"/> días y después se da por terminado: la noche ya pasó
    /// y no se puede reservar. Nunca toca la noche de hoy ni las siguientes.
    /// </summary>
    public async Task<ResultadoLiberacionBloqueos> LiberarPasadosAsync(string idSociedad, DateTime hoy, CancellationToken cancelacion = default)
    {
        hoy = hoy.Date;
        var pendientes = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT b.IdBloqueoAvaibook, b.Noche, a.IdExterno, a.Nombre FROM BloqueosAvaibook AS b INNER JOIN AlojamientosAvaibook AS a ON a.IdAlojamientoAvaibook = b.IdAlojamientoAvaibook " +
            "WHERE b.IdSociedad = ? AND b.FechaLiberado IS NULL AND b.Noche < ? ORDER BY b.Noche",
            f => (Id: f.Entero("IdBloqueoAvaibook"), Noche: f.Fecha("Noche").Date, IdExterno: (f.Texto("IdExterno") ?? "").Trim(),
                Piso: string.IsNullOrWhiteSpace(f.Texto("Nombre")) ? (f.Texto("IdExterno") ?? "").Trim() : f.Texto("Nombre")!.Trim()), idSociedad, hoy));
        if (pendientes.Count == 0) return ResultadoLiberacionBloqueos.Nada;
        var conexion = await ConexionAsync(idSociedad);
        List<string> liberados = [], quedan = [];
        foreach (var p in pendientes)
        {
            cancelacion.ThrowIfCancellationRequested();
            Error? error = conexion.EsCorrecto ? null : conexion.Errores[0];
            if (error is null)
            {
                var r = await _cliente.LiberarNocheAsync(conexion.Valor.Conexion.Direccion, conexion.Valor.Token, p.IdExterno, p.Noche, cancelacion);
                if (!r.EsCorrecto) error = r.Errores[0];
            }
            var ahora = _reloj.Ahora;
            if (error is null)
            {
                await _bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE BloqueosAvaibook SET FechaLiberado = ?, Nota = Null WHERE IdBloqueoAvaibook = ?", ahora, p.Id));
                liberados.Add($"{p.Piso}, noche del {p.Noche:dd/MM}");
                continue;
            }
            var abandonar = (hoy - p.Noche).TotalDays >= DiasReintentoLiberar;
            var nota = Recortar((abandonar ? "No se pudo liberar y se da por terminado (la noche ya pasó): " : "No se pudo liberar: ") + error.Mensaje, 255);
            await _bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE BloqueosAvaibook SET FechaLiberado = ?, Nota = ? WHERE IdBloqueoAvaibook = ?",
                abandonar ? ahora : null, nota, p.Id));
            quedan.Add($"{p.Piso}, noche del {p.Noche:dd/MM}: {nota}");
        }
        return new ResultadoLiberacionBloqueos(liberados, quedan);
    }

    private static string Recortar(string t, int n) => t.Length <= n ? t : t[..n];
}

/// <summary>
/// Automatización «Cerrar las reservas del día» (integraciones/avaibook; propietario 2026-12-27 21:00, opción B): cada día, a su hora (20:00 por defecto),
/// bloquea en Avaibook la noche de hoy en todos los pisos libres y avisa por WhatsApp a los terceros elegidos; antes libera los bloqueos que el programa
/// puso en noches ya pasadas. Si a la hora el equipo estaba apagado y se ejecuta al día siguiente, no cierra nada (la noche ya pasó) y solo libera.
/// No envía nada sin vuelta atrás a los clientes: no tiene «Preparar y avisar».
/// </summary>
public sealed class AccionCierreReservas : IAccionAutomatizada
{
    public const string CodigoAccion = "CIERREDIA";

    private readonly ServicioCierreReservas _servicio;
    private readonly IAvisoCierreReservas? _aviso;

    /// <param name="aviso">Aviso por WhatsApp del resultado; null: sin aviso (solo el historial).</param>
    public AccionCierreReservas(ServicioCierreReservas servicio, IAvisoCierreReservas? aviso)
    {
        _servicio = servicio;
        _aviso = aviso;
    }

    /// <summary>La acción con el cliente HTTP de Avaibook, para el agente y la pantalla de Automatizaciones.</summary>
    public static AccionCierreReservas Crear(IBaseDatos bd, HttpClient http, IAvisoCierreReservas? aviso = null) =>
        new(new ServicioCierreReservas(bd, new ClienteAvaibookHttp(http)), aviso);

    public string Codigo => CodigoAccion;
    public string Nombre => "Cerrar las reservas del día";
    public string Descripcion =>
        "A su hora bloquea en Avaibook la noche de hoy en todos los pisos libres, para que nadie reserve para esa misma noche, y avisa por WhatsApp del resultado. " +
        "Al día siguiente libera solo esos bloqueos; los cierres que pongas tú no se tocan.";

    public bool EmiteOEnvia(string? parametros) => false;

    /// <summary>Cada día a las 20:00 (propietario 2026-12-27 20:53, «por ejemplo, las 20:00»); nace apagada hasta que el propietario la activa.</summary>
    public ConfiguracionAccion PorDefecto { get; } = new(NivelAutomatizacion.Apagada, new Horario(TipoHorario.CadaDia, new TimeSpan(20, 0, 0)), false);

    /// <summary>La noche a cerrar en esta ejecución: la de hoy, si su hora ya ha llegado hoy; null si el periodo empezó otro día (se ejecuta con retraso).</summary>
    internal static DateTime? NocheACerrar(ContextoAccion c) => c.InicioPeriodo.Date == c.Ahora.Date ? c.Ahora.Date : null;

    public async Task<Pendiente?> PendienteAsync(ContextoAccion c, CancellationToken cancelacion)
    {
        var liberar = await _servicio.PorLiberarAsync(c.IdSociedad, c.Ahora.Date);
        var noche = NocheACerrar(c);
        var alDia = c.UltimoPeriodo is DateTime u && u >= c.InicioPeriodo;
        if ((noche is null || alDia) && liberar == 0) return null;
        var detalle = new List<string>();
        if (noche is DateTime n && !alDia) detalle.Add($"Cerrar la noche del {n:dd/MM/yyyy} en los pisos libres");
        if (liberar > 0) detalle.Add(liberar == 1 ? "Liberar 1 bloqueo de una noche ya pasada" : $"Liberar {liberar} bloqueos de noches ya pasadas");
        return new Pendiente(string.Join("; ", detalle), detalle, detalle.Count);
    }

    public Task<ResultadoAccion> PrepararAsync(ContextoAccion c, Pendiente pendiente, CancellationToken cancelacion) =>
        Task.FromResult(ResultadoAccion.Hecho("Nada que preparar: esta acción no envía nada a los clientes"));

    public async Task<ResultadoAccion> EjecutarAsync(ContextoAccion c, Pendiente? pendiente, string? preparado, CancellationToken cancelacion)
    {
        var detalle = new List<string>();
        var liberacion = await _servicio.LiberarPasadosAsync(c.IdSociedad, c.Ahora.Date, cancelacion);
        detalle.AddRange(liberacion.Liberados.Select(l => "Liberado: " + l));
        detalle.AddRange(liberacion.Pendientes.Select(l => "Sin liberar: " + l));
        if (NocheACerrar(c) is not DateTime noche || (c.UltimoPeriodo is DateTime u && u >= c.InicioPeriodo))
            return new ResultadoAccion(Liberados(liberacion) ?? "Nada que cerrar hoy", detalle);

        var r = await _servicio.CerrarNocheAsync(c.IdSociedad, noche, ServicioCierreReservas.OrigenAutomatico, c.Actor.Nombre, cancelacion);
        if (!r.EsCorrecto)
        {
            var e = r.Errores[0];
            // Solo el primer fallo de la noche avisa por WhatsApp: el motor reintenta cada latido y no debe repetir el mensaje.
            if (_aviso is not null && !await HuboFalloAsync(c)) await _aviso.AvisarFalloAsync(c.IdSociedad, noche, e, cancelacion);
            return ResultadoAccion.Fallido(new FalloAccion($"No se han podido cerrar las reservas de la noche del {noche:dd/MM}. {e.Mensaje}", e.Causa ?? "",
                (e.AccionCorrectora ?? "") + " Mientras tanto, ciérrala a mano en el calendario de Avaibook o manda «bloquea» por WhatsApp."));
        }
        var cierre = r.Valor;
        detalle.AddRange(cierre.Detalle);
        if (cierre.Protegidos == 0 && cierre.Fallidos.Count > 0)
        {
            // Ningún piso cerrado: es un fallo, y el motor lo reintenta en el siguiente latido.
            if (_aviso is not null && !await HuboFalloAsync(c)) await _aviso.AvisarFalloAsync(c.IdSociedad, noche, cierre.Fallidos[0].Error, cancelacion);
            return ResultadoAccion.Fallido(new FalloAccion($"No se ha podido cerrar ningún piso la noche del {noche:dd/MM}.",
                string.Join(" ", cierre.Fallidos.Select(f => $"{f.Piso}: {f.Error.Mensaje}")),
                "Ciérralos a mano en el calendario de Avaibook o manda «bloquea» por WhatsApp; el agente lo reintenta en el siguiente latido."));
        }
        if (_aviso is not null) detalle.AddRange(await _aviso.AvisarAsync(c.IdSociedad, cierre, cancelacion));
        var texto = $"Noche del {noche:dd/MM}: " + (cierre.Cerrados.Count == 1 ? "1 piso cerrado" : $"{cierre.Cerrados.Count} pisos cerrados") +
            (cierre.Ocupados.Count > 0 ? $", {cierre.Ocupados.Count} ya ocupados" : "") + (cierre.Fallidos.Count > 0 ? $", {cierre.Fallidos.Count} sin cerrar" : "") +
            (Liberados(liberacion) is { } l ? $"; {l}" : "");
        return new ResultadoAccion(texto, detalle);
    }

    private static string? Liberados(ResultadoLiberacionBloqueos l) =>
        l.Liberados.Count == 0 ? null : l.Liberados.Count == 1 ? "1 bloqueo pasado liberado" : $"{l.Liberados.Count} bloqueos pasados liberados";

    /// <summary>¿Ya falló esta acción en el periodo en curso? (los reintentos no vuelven a avisar por WhatsApp).</summary>
    private static async Task<bool> HuboFalloAsync(ContextoAccion c) =>
        Convert.ToInt32(await c.Bd.EjecutarAsync(s => s.EscalarAsync(
            "SELECT COUNT(*) FROM AutomatizacionesHistorial WHERE IdSociedad = ? AND CodigoAccion = ? AND Resultado = 'Fallo' AND Inicio >= ?",
            c.IdSociedad, CodigoAccion, c.InicioPeriodo))) > 0;
}
