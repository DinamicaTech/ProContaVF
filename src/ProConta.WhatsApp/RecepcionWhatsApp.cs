using System.Globalization;
using System.Text.Json;
using ProConta.Datos.Persistencia;

namespace ProConta.WhatsApp;

/// <summary>Un mensaje del cliente tal como lo guarda el intermediario en entrantes/ (ya traducido a lo que se enseña).</summary>
public sealed record MensajeEntrante(string IdMeta, string Movil, DateTime Fecha, string Tipo, string Texto, string? NombrePerfil, string? Fichero);

/// <summary>Una reserva (venta por facturar) a la que se puede asignar una conversación.</summary>
public sealed record ReservaWhatsApp(int Id, string? Titular, string? Referencia, string? Piso, DateTime Entrada, DateTime? Salida, string? Telefono)
{
    public string Descripcion =>
        $"{(string.IsNullOrWhiteSpace(Titular) ? "Reserva sin titular" : Titular)} · {Entrada:dd/MM/yyyy}{(Salida is { } s ? $"–{s:dd/MM/yyyy}" : "")}" +
        (string.IsNullOrWhiteSpace(Piso) ? "" : $" · {Piso}") + (string.IsNullOrWhiteSpace(Referencia) ? "" : $" · {Referencia}");

    public override string ToString() => Descripcion;
}

/// <summary>Una conversación de la pantalla de WhatsApp: todos los mensajes de un móvil en la sociedad.</summary>
public sealed record ConversacionWhatsApp(string Movil, int? IdTercero, string? NombreTercero, int? IdReserva, string? DescripcionReserva, string? NombrePerfil,
    string UltimoTexto, DateTime UltimaFecha, bool UltimoEnviado, EstadoMensajeWhatsApp UltimoEstado, int NoVistos, DateTime? UltimoRecibido)
{
    public bool SinAsignar => IdTercero is null && IdReserva is null;

    /// <summary>El nombre con que se enseña: el tercero, el titular de la reserva, el perfil de WhatsApp o el número.</summary>
    public string Nombre => NombreTercero ?? (DescripcionReserva is { Length: > 0 } r ? r.Split(" · ")[0] : null) ?? NombrePerfil ?? MovilVisible(Movil);

    public static string MovilVisible(string movil) =>
        movil.StartsWith("34", StringComparison.Ordinal) && movil.Length == 11 ? $"+34 {movil[2..5]} {movil[5..8]} {movil[8..]}" : "+" + movil;
}

/// <summary>Lo que ha hecho una recogida: mensajes nuevos y estados actualizados.</summary>
public sealed record ResultadoRecogida(int Nuevos, int Estados)
{
    /// <summary>Avisos de llegada (E6) que ha mandado el intermediario y se han apuntado.</summary>
    public int AvisosLlegada { get; init; }
}

/// <summary>Ventana de 24 horas de WhatsApp: el texto libre solo se admite hasta 24 h después del último mensaje del cliente.</summary>
public static class Ventana24h
{
    public static readonly TimeSpan Duracion = TimeSpan.FromHours(24);

    /// <summary>Lo que queda de ventana; null si está cerrada (o el cliente no ha escrito nunca).</summary>
    public static TimeSpan? Restante(DateTime? ultimoRecibido, DateTime ahora) =>
        ultimoRecibido is { } u && ahora - u < Duracion ? Duracion - (ahora - u) : null;

    /// <summary>«Puedes escribirle durante 3 h 20 min» o, cerrada, por qué solo vale una plantilla.</summary>
    public static string Texto(DateTime? ultimoRecibido, DateTime ahora) => Restante(ultimoRecibido, ahora) is { } r
        ? $"Puedes escribirle texto libre durante {Duracion_(r)} más (24 h desde su último mensaje)."
        : ultimoRecibido is null
            ? "El cliente todavía no te ha escrito: el primer mensaje tiene que ser una plantilla aprobada."
            : "Han pasado más de 24 h desde su último mensaje: solo puedes escribirle con una plantilla aprobada.";

    private static string Duracion_(TimeSpan r) => r.TotalHours >= 1 ? $"{(int)r.TotalHours} h {r.Minutes} min" : $"{Math.Max(1, r.Minutes)} min";
}

/// <summary>
/// Asignación de los mensajes recibidos por el número (integraciones/whatsapp E3): primero la última asignación de ese móvil (también la
/// hecha a mano desde «Sin asignar»), después el tercero con ese teléfono y por último la reserva con ese móvil del titular. Si dos terceros
/// tienen el mismo número, gana el que lo tiene con la casilla WhatsApp; si sigue habiendo más de uno, queda sin asignar.
/// </summary>
public static class AsignadorWhatsApp
{
    public sealed record TelefonoTercero(int IdTercero, string Movil, bool WhatsApp);

    public static (int? IdTercero, int? IdReserva) Asignar(string movil, DateTime fecha, IReadOnlyDictionary<string, (int? IdTercero, int? IdReserva)> previas,
        IReadOnlyList<TelefonoTercero> telefonos, IReadOnlyList<ReservaWhatsApp> reservas)
    {
        if (previas.TryGetValue(movil, out var previa) && (previa.IdTercero is not null || previa.IdReserva is not null)) return previa;
        var terceros = telefonos.Where(t => t.Movil == movil).ToList();
        var ids = terceros.Select(t => t.IdTercero).Distinct().ToList();
        if (ids.Count > 1) ids = terceros.Where(t => t.WhatsApp).Select(t => t.IdTercero).Distinct().ToList();
        if (ids.Count == 1) return (ids[0], null);
        if (terceros.Count > 0) return (null, null);
        var candidatas = reservas.Where(r => r.Telefono is { } t && ClienteWhatsApp.NormalizarMovil(t) == movil).ToList();
        if (candidatas.Count == 0) return (null, null);
        // La reserva en curso (con una semana de margen antes de la entrada y después de la salida); si no, la más cercana a la fecha del mensaje.
        var elegida = candidatas
            .OrderBy(r => fecha >= r.Entrada.AddDays(-7) && fecha <= (r.Salida ?? r.Entrada).AddDays(7) ? 0 : 1)
            .ThenBy(r => Math.Abs((r.Entrada - fecha).TotalDays))
            .First();
        return (null, elegida.Id);
    }
}

/// <summary>Lectura de los mensajes del cliente que guarda el intermediario y las tablas de la recepción (integraciones/whatsapp E3).</summary>
public static class RepositorioRecepcionWhatsApp
{
    /// <summary>
    /// Traduce el JSON del intermediario ({"metadata","contacts","message","fichero"}) a lo que se enseña: el texto, o qué es lo que ha mandado si
    /// no es texto (documento, imagen, ubicación, reacción…). Null si no se entiende o no trae id ni remitente.
    /// </summary>
    public static MensajeEntrante? Leer(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var raiz = doc.RootElement;
            if (!raiz.TryGetProperty("message", out var m) || m.ValueKind != JsonValueKind.Object) return null;
            var id = Cadena(m, "id");
            var de = ClienteWhatsApp.NormalizarMovil("+" + Cadena(m, "from"));
            if (string.IsNullOrWhiteSpace(id) || de is null) return null;
            var fecha = long.TryParse(Cadena(m, "timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var seg)
                ? DateTimeOffset.FromUnixTimeSeconds(seg).LocalDateTime : DateTime.Now;
            string? perfil = null;
            if (raiz.TryGetProperty("contacts", out var cs) && cs.ValueKind == JsonValueKind.Array)
                foreach (var c in cs.EnumerateArray())
                    if (c.TryGetProperty("profile", out var p) && Cadena(p, "name") is { Length: > 0 } n) { perfil = n; break; }
            var tipo = Cadena(m, "type") ?? "unknown";
            var (tipoProConta, texto) = Describir(tipo, m);
            return new MensajeEntrante(id, de, fecha, tipoProConta, texto, perfil, Cadena(raiz, "fichero"));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static (string Tipo, string Texto) Describir(string tipo, JsonElement m)
    {
        JsonElement Parte(string nombre) => m.TryGetProperty(nombre, out var x) && x.ValueKind == JsonValueKind.Object ? x : default;
        string? Pie(JsonElement x) => x.ValueKind == JsonValueKind.Object ? Cadena(x, "caption") : null;
        string ConPie(string que, JsonElement x) => Pie(x) is { Length: > 0 } pie ? $"{que}\n{pie}" : que;
        switch (tipo)
        {
            case "text":
                return ("Texto", Cadena(Parte("text"), "body") ?? "");
            case "document":
                var d = Parte("document");
                return ("Documento", ConPie($"[Documento] {Cadena(d, "filename") ?? "sin nombre"}", d));
            case "image": return ("Imagen", ConPie("[Imagen]", Parte("image")));
            case "video": return ("Video", ConPie("[Vídeo]", Parte("video")));
            case "audio": return ("Audio", Parte("audio") is var a && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("voice", out var v) && v.ValueKind == JsonValueKind.True ? "[Nota de voz]" : "[Audio]");
            case "sticker": return ("Sticker", "[Sticker]");
            case "location":
                var l = Parte("location");
                var lugar = string.Join(", ", new[] { Cadena(l, "name"), Cadena(l, "address") }.Where(x => !string.IsNullOrWhiteSpace(x)));
                var coords = l.ValueKind == JsonValueKind.Object && l.TryGetProperty("latitude", out var la) && l.TryGetProperty("longitude", out var lo)
                    ? $"{la.GetRawText()}, {lo.GetRawText()}" : "";
                return ("Ubicacion", $"[Ubicación] {(lugar.Length > 0 ? lugar + " " : "")}{coords}".TrimEnd());
            case "contacts":
                var nombres = m.TryGetProperty("contacts", out var cc) && cc.ValueKind == JsonValueKind.Array
                    ? string.Join(", ", cc.EnumerateArray().Select(c => c.TryGetProperty("name", out var nm) ? Cadena(nm, "formatted_name") : null).Where(x => x is not null))
                    : "";
                return ("Contacto", $"[Contacto] {nombres}".TrimEnd());
            case "reaction":
                var emoji = Cadena(Parte("reaction"), "emoji");
                return ("Reaccion", string.IsNullOrEmpty(emoji) ? "[Ha quitado su reacción a un mensaje]" : $"[Ha reaccionado con {emoji} a un mensaje]");
            case "button":
                return ("Texto", Cadena(Parte("button"), "text") ?? "[Botón]");
            case "interactive":
                var i = Parte("interactive");
                var r = i.ValueKind == JsonValueKind.Object && i.TryGetProperty("button_reply", out var br) ? br
                    : i.ValueKind == JsonValueKind.Object && i.TryGetProperty("list_reply", out var lr) ? lr : default;
                return ("Texto", r.ValueKind == JsonValueKind.Object ? Cadena(r, "title") ?? "[Respuesta]" : "[Respuesta]");
            default:
                return ("Otro", $"[Mensaje de tipo «{tipo}» que el programa todavía no enseña; míralo en el móvil de la sociedad]");
        }
    }

    private static string? Cadena(JsonElement e, string nombre) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    // ---------- tablas ----------

    public static async Task<DateTime?> UltimaRecogidaAsync(ISesionDatos s, string idSociedad) =>
        await s.EscalarAsync("SELECT UltimaRecogida FROM ConexionesWhatsApp WHERE IdSociedad = ?", idSociedad) is DateTime d ? d : null;

    public static Task FijarUltimaRecogidaAsync(ISesionDatos s, string idSociedad, DateTime cuando) =>
        s.EjecutarAsync("UPDATE ConexionesWhatsApp SET UltimaRecogida = ? WHERE IdSociedad = ?", cuando, idSociedad);

    /// <summary>Claves del bucket ya recogidas desde esa fecha (para no leerlas otra vez).</summary>
    public static async Task<HashSet<string>> ClavesRecogidasAsync(ISesionDatos s, string idSociedad, DateTime desde) =>
        (await s.ConsultarAsync("SELECT ClaveAlmacen FROM MensajesWhatsApp WHERE IdSociedad = ? AND ClaveAlmacen IS NOT NULL AND FechaMensaje >= ?",
            f => f.Texto("ClaveAlmacen") ?? "", idSociedad, desde)).ToHashSet(StringComparer.Ordinal);

    /// <summary>La última asignación de cada móvil en la sociedad (tercero o reserva).</summary>
    public static async Task<Dictionary<string, (int? IdTercero, int? IdReserva)>> AsignacionesAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT Movil, IdTercero, IdVentaPorFacturar, FechaMensaje, IdMensajeWhatsApp FROM MensajesWhatsApp WHERE IdSociedad = ? AND (IdTercero IS NOT NULL OR IdVentaPorFacturar IS NOT NULL) " +
            "ORDER BY FechaMensaje, IdMensajeWhatsApp",
            f => (Movil: f.Texto("Movil") ?? "", T: f.EnteroNulo("IdTercero"), R: f.EnteroNulo("IdVentaPorFacturar")), idSociedad);
        var d = new Dictionary<string, (int?, int?)>(StringComparer.Ordinal);
        foreach (var f in filas) d[f.Movil] = (f.T, f.R);
        return d;
    }

    /// <summary>Teléfonos activos de los terceros, normalizados al formato de Meta.</summary>
    public static async Task<IReadOnlyList<AsignadorWhatsApp.TelefonoTercero>> TelefonosAsync(ISesionDatos s)
    {
        var filas = await s.ConsultarAsync("SELECT IdTercero, Valor, WhatsApp FROM DatosContacto WHERE Tipo = 'TELEFONO' AND Activo = True",
            f => (Id: f.Entero("IdTercero"), Valor: f.Texto("Valor"), W: f.Logico("WhatsApp")));
        return filas.Select(f => ClienteWhatsApp.NormalizarMovil(f.Valor) is { } m ? new AsignadorWhatsApp.TelefonoTercero(f.Id, m, f.W) : null)
            .OfType<AsignadorWhatsApp.TelefonoTercero>().ToList();
    }

    // El móvil de la reserva es el de WhatsApp (E5) y, si no lo tiene, el teléfono de Avaibook.
    private const string SelectReservas =
        "SELECT v.IdVentaPorFacturar, v.Titular, v.Referencia, v.FechaReferencia, v.FechaFin, IIf(v.MovilWhatsApp Is Null, v.TelefonoTitular, v.MovilWhatsApp) AS TelefonoTitular, a.Nombre AS Piso " +
        "FROM VentasPorFacturar AS v LEFT JOIN Activos AS a ON a.IdActivo = v.IdActivo ";

    private static ReservaWhatsApp LeerReserva(IFilaDatos f) => new(f.Entero("IdVentaPorFacturar"), f.Texto("Titular"), f.Texto("Referencia"), f.Texto("Piso"),
        f.Fecha("FechaReferencia"), f.FechaNula("FechaFin"), f.Texto("TelefonoTitular"));

    /// <summary>Reservas de la sociedad con móvil del titular (para asignar por número).</summary>
    public static Task<IReadOnlyList<ReservaWhatsApp>> ReservasConTelefonoAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync(SelectReservas + "WHERE v.IdSociedad = ? AND (v.MovilWhatsApp IS NOT NULL OR v.TelefonoTitular IS NOT NULL) AND v.Anulada = False", LeerReserva, idSociedad);

    /// <summary>Reservas de la sociedad con entrada entre dos fechas, para elegir a mano.</summary>
    public static Task<IReadOnlyList<ReservaWhatsApp>> ReservasEntreAsync(ISesionDatos s, string idSociedad, DateTime desde, DateTime hasta) =>
        s.ConsultarAsync(SelectReservas + "WHERE v.IdSociedad = ? AND v.Anulada = False AND v.FechaReferencia >= ? AND v.FechaReferencia <= ? ORDER BY v.FechaReferencia DESC",
            LeerReserva, idSociedad, desde, hasta);

    public static Task<ReservaWhatsApp?> ReservaAsync(ISesionDatos s, int id) =>
        s.ConsultarPrimeroAsync(SelectReservas + "WHERE v.IdVentaPorFacturar = ?", LeerReserva, id);

    /// <summary>Mensajes de una reserva: los asignados a ella y los de su móvil entre dos fechas (E5), del más antiguo al más reciente.</summary>
    public static Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeReservaAsync(ISesionDatos s, string idSociedad, int idReserva, string? movil, DateTime desde, DateTime hasta) =>
        movil is null
            ? s.ConsultarAsync($"SELECT {RepositorioWhatsApp.Columnas} FROM MensajesWhatsApp WHERE IdSociedad = ? AND IdVentaPorFacturar = ? ORDER BY FechaMensaje, IdMensajeWhatsApp",
                RepositorioWhatsApp.Leer, idSociedad, idReserva)
            : s.ConsultarAsync($"SELECT {RepositorioWhatsApp.Columnas} FROM MensajesWhatsApp WHERE IdSociedad = ? AND (IdVentaPorFacturar = ? OR (Movil = ? AND FechaMensaje BETWEEN ? AND ?)) " +
                "ORDER BY FechaMensaje, IdMensajeWhatsApp", RepositorioWhatsApp.Leer, idSociedad, idReserva, movil, desde, hasta);

    /// <summary>Mensajes de un móvil en la sociedad, del más antiguo al más reciente.</summary>
    public static Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeMovilAsync(ISesionDatos s, string idSociedad, string movil) =>
        s.ConsultarAsync($"SELECT {RepositorioWhatsApp.Columnas} FROM MensajesWhatsApp WHERE IdSociedad = ? AND Movil = ? ORDER BY FechaMensaje, IdMensajeWhatsApp",
            RepositorioWhatsApp.Leer, idSociedad, movil);

    /// <summary>Último mensaje recibido de ese móvil (para la ventana de 24 h).</summary>
    public static async Task<DateTime?> UltimoRecibidoAsync(ISesionDatos s, string idSociedad, string movil) =>
        await s.EscalarAsync("SELECT MAX(FechaMensaje) FROM MensajesWhatsApp WHERE IdSociedad = ? AND Movil = ? AND Sentido = 'Recibido'", idSociedad, movil) is DateTime d ? d : null;

    public static async Task<int> NoVistosAsync(ISesionDatos s, string idSociedad) =>
        Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM MensajesWhatsApp WHERE IdSociedad = ? AND Visto = False AND Sentido = 'Recibido'", idSociedad) ?? 0, CultureInfo.InvariantCulture);

    public static Task MarcarVistosAsync(ISesionDatos s, string idSociedad, string movil, DateTime cuando) =>
        s.EjecutarAsync("UPDATE MensajesWhatsApp SET Visto = True, FechaVisto = ? WHERE IdSociedad = ? AND Movil = ? AND Visto = False", cuando, idSociedad, movil);

    /// <summary>Asigna todos los mensajes del móvil en la sociedad a un tercero o a una reserva (uno de los dos), o los deja sin asignar.</summary>
    public static Task AsignarAsync(ISesionDatos s, string idSociedad, string movil, int? idTercero, int? idReserva) =>
        s.EjecutarAsync("UPDATE MensajesWhatsApp SET IdTercero = ?, IdVentaPorFacturar = ? WHERE IdSociedad = ? AND Movil = ?", idTercero, idReserva, idSociedad, movil);

    /// <summary>Una conversación por móvil, la más reciente primero, con su último mensaje, los no vistos y a quién está asignada.</summary>
    public static async Task<IReadOnlyList<ConversacionWhatsApp>> ConversacionesAsync(ISesionDatos s, string idSociedad)
    {
        var mensajes = await s.ConsultarAsync(
            $"SELECT m.{RepositorioWhatsApp.Columnas.Replace(", ", ", m.")}, t.Nombre AS NombreTercero FROM MensajesWhatsApp AS m LEFT JOIN Terceros AS t ON t.IdTercero = m.IdTercero " +
            "WHERE m.IdSociedad = ? ORDER BY m.FechaMensaje, m.IdMensajeWhatsApp",
            f => (M: RepositorioWhatsApp.Leer(f), Tercero: f.Texto("NombreTercero")), idSociedad);
        var reservas = new Dictionary<int, ReservaWhatsApp?>();
        var lista = new List<ConversacionWhatsApp>();
        foreach (var g in mensajes.GroupBy(x => x.M.Movil))
        {
            var ultimo = g.Last();
            // La asignación vigente es la del último mensaje asignado (todos los del móvil se asignan juntos).
            var asignado = g.LastOrDefault(x => x.M.IdTercero is not null || x.M.IdReserva is not null);
            string? descReserva = null;
            if (asignado.M?.IdReserva is { } idR)
            {
                if (!reservas.TryGetValue(idR, out var r)) reservas[idR] = r = await ReservaAsync(s, idR);
                descReserva = r?.Descripcion;
            }
            lista.Add(new ConversacionWhatsApp(g.Key, asignado.M?.IdTercero, asignado.M?.IdTercero is null ? null : asignado.Tercero, asignado.M?.IdReserva, descReserva,
                g.LastOrDefault(x => !string.IsNullOrWhiteSpace(x.M.NombrePerfil)).M?.NombrePerfil, ultimo.M.Texto, ultimo.M.Fecha, ultimo.M.Enviado, ultimo.M.Estado,
                g.Count(x => !x.M.Visto && !x.M.Enviado), g.Where(x => !x.M.Enviado).Select(x => (DateTime?)x.M.Fecha).LastOrDefault()));
        }
        return lista.OrderByDescending(c => c.UltimaFecha).ToList();
    }
}
