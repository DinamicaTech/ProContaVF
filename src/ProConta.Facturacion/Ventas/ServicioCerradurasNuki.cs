using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>Una cerradura guardada en el programa con el último estado leído de Nuki (CerradurasNuki, esquema 140).</summary>
/// <param name="FechaEstado">Cuándo se leyó el estado (hora de Madrid); null si nunca.</param>
public sealed record CerraduraGuardada(int IdCerraduraNuki, string IdSmartlock, string Nombre, int? IdActivo, bool Teclado, int? Estado, int? Puerta, bool EnLinea,
    DateTime? SinConexionDesde, int? Bateria, bool BateriaCritica, bool TecladoBateriaCritica, string? Firmware, string? Ajustes, string? UltimaActividad, DateTime? FechaEstado)
{
    public bool Vinculada => IdActivo is not null;
}

/// <summary>En qué momento está un código respecto a hoy.</summary>
public enum EstadoCodigoNuki { EnCurso, Futuro, Permanente, Caducado }

/// <summary>Un código (autorización) de una cerradura, con su reserva si es el de una, y su estado.</summary>
public sealed record CodigoCerradura(CerraduraGuardada Cerradura, AutorizacionNuki Autorizacion, VentaPorFacturar? Reserva, EstadoCodigoNuki Estado)
{
    public bool EsTeclado => Autorizacion.Tipo == ClienteNukiHttp.TipoCodigoTeclado;
}

/// <summary>Una entrada del registro de una cerradura, con la autorización y la reserva que la hicieron si se saben.</summary>
/// <param name="Llegada">Es el primer uso del código de la reserva desde su entrada: la hora de llegada.</param>
public sealed record AccesoCerradura(CerraduraGuardada Cerradura, RegistroNuki Registro, AutorizacionNuki? Autorizacion, VentaPorFacturar? Reserva, bool Llegada);

/// <summary>La hora de llegada apuntada en una reserva desde el primer uso de su código.</summary>
public sealed record LlegadaApuntada(int IdVentaPorFacturar, string Reserva, string Hora);

/// <summary>Lo que ha hecho «poner al día las cerraduras»: el estado leído, las horas de llegada apuntadas y lo que no ha podido.</summary>
public sealed record PuestaAlDiaCerraduras(DateTime Leido, IReadOnlyList<CerraduraGuardada> Cerraduras, IReadOnlyDictionary<string, IReadOnlyList<RegistroNuki>> Registro,
    IReadOnlyList<LlegadaApuntada> Llegadas, IReadOnlyList<string> Avisos)
{
    /// <summary>Texto corto para la información de la importación; null si no hay nada que contar.</summary>
    public string? Texto
    {
        get
        {
            var partes = new List<string>();
            if (Llegadas.Count > 0)
                partes.Add((Llegadas.Count == 1 ? "hora de llegada apuntada desde el primer uso del código en " : $"horas de llegada apuntadas desde el primer uso del código en {Llegadas.Count} reservas: ") +
                           string.Join(", ", Llegadas.Select(l => $"{l.Reserva} ({l.Hora})")));
            var texto = partes.Count == 0 ? "" : "Nuki: " + string.Join("; ", partes) + ".";
            if (Avisos.Count > 0) texto = (texto + " " + string.Join(" ", Avisos)).Trim();
            return texto.Length == 0 ? null : texto;
        }
    }
}

/// <summary>Todo lo que enseña la pestaña «Cerraduras»: las cerraduras vinculadas, sus códigos y su registro.</summary>
public sealed record PanelCerradurasNuki(DateTime Leido, IReadOnlyList<CerraduraGuardada> Cerraduras, IReadOnlyList<CodigoCerradura> Codigos, IReadOnlyList<AccesoCerradura> Registro,
    IReadOnlyList<LlegadaApuntada> Llegadas, IReadOnlyList<string> Avisos)
{
    /// <summary>Cuántas autorizaciones tiene una cerradura (de las 200 que caben).</summary>
    public int Autorizaciones(CerraduraGuardada c) => Codigos.Count(x => x.Cerradura.IdSmartlock == c.IdSmartlock);
}

/// <summary>Lo que pide «Nuevo código…»: en qué cerraduras, con qué nombre, de cuándo a cuándo (hora de Madrid), qué días y horas, y el código.</summary>
/// <param name="Hasta">Último día en que vale; null, sin fin.</param>
/// <param name="DiasSemana">127 todos los días; 124 de lunes a viernes.</param>
/// <param name="DesdeHora">Hora del día desde la que vale; null con <paramref name="HastaHora"/> null, todo el día.</param>
public sealed record CodigoLibreNuki(IReadOnlyList<string> Cerraduras, string Nombre, DateTime Desde, DateTime? Hasta, int DiasSemana, TimeSpan? DesdeHora, TimeSpan? HastaHora, string Codigo);

/// <summary>Lo que Inicio necesita para avisar de las cerraduras sin llamar a Nuki (pantalla-de-inicio): el último estado guardado y las reservas de mañana sin código.</summary>
/// <param name="Ahora">Cuándo se ha leído de la BD, para saber cuánto lleva una cerradura sin conexión.</param>
/// <param name="MananaSinCodigo">Las reservas que entran mañana en un piso con cerradura vinculada y no tienen código («HM1226 · Titular»).</param>
public sealed record SaludCerradurasNuki(DateTime Ahora, IReadOnlyList<CerraduraGuardada> Cerraduras, IReadOnlyList<string> MananaSinCodigo);

/// <summary>
/// Gestión de las cerraduras Nuki (integraciones/nuki/gestion-cerraduras, pestaña «Cerraduras» de Ventas por facturar): lee de Nuki el estado y la batería de
/// cada cerradura, sus códigos y su registro de accesos, guarda el último estado en la BD para los avisos de Inicio, apunta la hora de llegada de las reservas
/// desde el primer uso de su código (solo si está vacía) y crea, cambia de fechas, activa, desactiva y borra códigos. Nunca abre ni cierra a distancia (ninguna
/// llamada /action) ni llama a /sync; las lecturas automáticas no se repiten antes de <see cref="SegundosEntreLecturas"/>.
/// </summary>
public sealed class ServicioCerradurasNuki
{
    /// <summary>Segundos que deben pasar entre dos lecturas de Nuki de la pestaña (la API pide no sondear más deprisa).</summary>
    public const int SegundosEntreLecturas = 30;

    /// <summary>Por debajo de este porcentaje de batería se avisa.</summary>
    public const int BateriaBaja = 25;

    /// <summary>Días de la semana de lunes a viernes en allowedWeekDays (lunes 64 … viernes 4).</summary>
    public const int LunesAViernes = 124;

    /// <summary>Páginas de 50 entradas del registro que se leen como mucho para buscar el primer uso de un código.</summary>
    public const int PaginasRegistroLlegada = 4;

    private const string Tabla = ServicioNuki.TablaCerraduras;

    private readonly IBaseDatos _bd;
    private readonly IClienteNuki _nuki;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly Func<int, int, int> _azar;

    public ServicioCerradurasNuki(IBaseDatos bd, IClienteNuki nuki, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null, Func<int, int, int>? azar = null)
    {
        _bd = bd;
        _nuki = nuki;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
        _esperar = esperar ?? ((t, c) => Task.Delay(t, c));
        _azar = azar ?? System.Security.Cryptography.RandomNumberGenerator.GetInt32;
    }

    // ---------- textos (sin red) ----------

    /// <summary>La cerradura en palabras según state.state de Nuki.</summary>
    public static string TextoEstado(int? estado) => estado switch
    {
        null => "Sin leer",
        1 => "Cerrada",
        2 => "Abriendo",
        3 or 6 => "Abierta",
        4 => "Cerrando",
        5 => "Pestillo abierto",
        7 => "Abriendo el pestillo",
        0 => "Sin calibrar",
        254 => "Motor bloqueado",
        _ => "Estado desconocido",
    };

    /// <summary>Si la cerradura está abierta (o abriéndose): la tarjeta lo enseña en naranja.</summary>
    public static bool EstaAbierta(int? estado) => estado is 2 or 3 or 5 or 6 or 7;

    /// <summary>La puerta en palabras según doorState de Nuki.</summary>
    public static string TextoPuerta(int? puerta) => puerta switch
    {
        null => "Sin leer",
        2 => "Puerta cerrada",
        3 => "Puerta abierta",
        0 or 1 => "Sin sensor de puerta",
        5 or 16 => "Sensor de puerta sin calibrar",
        240 => "Sensor de puerta quitado",
        _ => "Puerta: no se sabe",
    };

    /// <summary>Qué se hizo, según la acción de una entrada del registro.</summary>
    public static string TextoAccion(int accion) => accion switch
    {
        1 => "Abrir",
        2 => "Cerrar",
        3 => "Abrir el pestillo",
        4 => "Lock'n'Go",
        5 => "Lock'n'Go con pestillo",
        240 => "Puerta abierta",
        241 => "Puerta cerrada",
        242 => "Sensor de puerta atascado",
        243 => "Actualización del firmware",
        252 => "Puesta en marcha",
        253 => "Calibración",
        _ => $"Acción {accion}",
    };

    /// <summary>Cómo se hizo, según el disparador de una entrada del registro.</summary>
    public static string TextoDisparador(int disparador) => disparador switch
    {
        0 => "App o bluetooth",
        1 => "Manual (por dentro)",
        2 => "Botón",
        3 => "Automático",
        4 => "Web",
        5 => "App",
        6 => "Cierre automático",
        7 => "Accesorio",
        255 => "Teclado",
        _ => $"Otro ({disparador})",
    };

    /// <summary>Qué clase de autorización es, según su tipo en Nuki.</summary>
    public static string TextoTipo(int tipo) => tipo switch
    {
        0 => "App",
        1 => "Bridge",
        2 => "Mando",
        3 => "Teclado (aparato)",
        13 => "Teclado",
        14 => "Z-Key",
        15 => "Virtual",
        _ => $"Tipo {tipo}",
    };

    /// <summary>
    /// Si una entrada del registro es un uso de la cerradura (abrir, cerrar o pestillo) con la autorización aceptada: todo menos el código incorrecto (224)
    /// y el rechazo (9 y 10). El pestillo por teclado suele acabar en «motor bloqueado» (1) al llegar al tope, y el huésped ya ha llegado (prueba real del 26/12).
    /// </summary>
    public static bool EsUso(RegistroNuki r) => r.Accion is >= 1 and <= 5 && r.Resultado is not (9 or 10 or 224);

    /// <summary>Cómo acabó una entrada del registro (state); vacío si salió bien.</summary>
    public static string TextoResultado(int resultado) => resultado switch
    {
        0 => "",
        1 => "motor bloqueado",
        2 => "cancelado",
        3 => "demasiado seguido",
        4 => "cerradura ocupada",
        5 => "poca tensión en el motor",
        6 => "fallo del embrague",
        7 => "fallo de alimentación del motor",
        8 => "incompleto",
        9 => "rechazado",
        10 => "rechazado (modo noche)",
        224 => "código incorrecto",
        _ => $"error {resultado}",
    };

    /// <summary>En qué momento está un código: caducado si su fin ya pasó, futuro si aún no empieza, permanente si no tiene fin y en curso si no.</summary>
    public static EstadoCodigoNuki EstadoCodigo(AutorizacionNuki a, DateTime ahoraUtc)
    {
        if (a.HastaUtc is DateTime h && h < ahoraUtc) return EstadoCodigoNuki.Caducado;
        if (a.DesdeUtc is DateTime d && d > ahoraUtc) return EstadoCodigoNuki.Futuro;
        return a.HastaUtc is null ? EstadoCodigoNuki.Permanente : EstadoCodigoNuki.EnCurso;
    }

    /// <summary>La última actividad de una cerradura en palabras: «26/12 12:05 · Cerrar · Teclado · BK 4521».</summary>
    public static string? TextoActividad(RegistroNuki? r)
    {
        if (r is null) return null;
        var t = $"{ServicioNuki.AMadrid(r.FechaUtc).ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)} · {TextoAccion(r.Accion)} · {TextoDisparador(r.Disparador)}";
        return string.IsNullOrWhiteSpace(r.Nombre) ? t : $"{t} · {r.Nombre.Trim()}";
    }

    /// <summary>Si la entrada del registro es de esta autorización (por su id, su id en la cerradura o, en un código del teclado sin id, por su nombre).</summary>
    public static bool EsDe(RegistroNuki r, AutorizacionNuki a)
    {
        if (r.IdAutorizacion is { } id) return string.Equals(id, a.Id, StringComparison.Ordinal) || string.Equals(id, a.IdEnCerradura, StringComparison.Ordinal);
        return a.Tipo == ClienteNukiHttp.TipoCodigoTeclado && r.Disparador == 255 && !string.IsNullOrWhiteSpace(a.Nombre)
               && string.Equals(r.Nombre?.Trim(), a.Nombre.Trim(), StringComparison.Ordinal);
    }

    /// <summary>
    /// El primer uso del código de una reserva desde el día de su entrada (en UTC), o null si aún no lo ha usado: la entrada más antigua del registro de
    /// esa autorización, de abrir, cerrar o pestillo, que ha salido bien.
    /// </summary>
    public static RegistroNuki? PrimerUso(IEnumerable<RegistroNuki> registro, string idAutorizacion, string? idEnCerradura, DateTime desdeUtc) =>
        registro.Where(r => r.FechaUtc >= desdeUtc && EsUso(r) && r.IdAutorizacion is { } id && (id == idAutorizacion || (idEnCerradura is not null && id == idEnCerradura)))
            .OrderBy(r => r.FechaUtc).FirstOrDefault();

    /// <summary>Lo que se apunta en la columna Hora del planning: la hora de Madrid del primer uso, HH:mm.</summary>
    public static string HoraLlegada(RegistroNuki primerUso) => ServicioNuki.AMadrid(primerUso.FechaUtc).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Cómo se nombra una reserva en la pestaña: su referencia y el titular.</summary>
    public static string NombreReserva(VentaPorFacturar v)
    {
        var refe = new[] { v.Referencia, v.IdAvaibook, v.IdExterno }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim() ?? v.Rotulo;
        return string.IsNullOrWhiteSpace(v.Titular) ? refe : $"{refe} · {v.Titular.Trim()}";
    }

    /// <summary>Lee «10:00–14:00» (también con guion o «a»); vacío, todo el día. Null en Desde y Hasta si está vacío; false si no se entiende.</summary>
    public static bool LeerHoras(string? texto, out TimeSpan? desde, out TimeSpan? hasta)
    {
        desde = hasta = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        var partes = texto.Split(['–', '—', '-', 'a'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (partes.Length != 2 || ServicioNuki.LeerHora(partes[0]) is not TimeSpan d || ServicioNuki.LeerHora(partes[1]) is not TimeSpan h || h <= d) return false;
        desde = d;
        hasta = h;
        return true;
    }

    // ---------- conexión ----------

    private async Task<Resultado<(ConexionNuki Conexion, IReadOnlyList<CerraduraGuardada> Cerraduras)>> ConexionAsync(string idSociedad)
    {
        var (conexion, cerraduras) = await _bd.EjecutarAsync(async s => (await ServicioNuki.ConexionAsync(s, idSociedad), await GuardadasAsync(s, idSociedad)));
        if (conexion is null)
            return Resultado<(ConexionNuki, IReadOnlyList<CerraduraGuardada>)>.Fallo(new Error("Nuki.SinConexion", "Aún no está configurada la conexión con Nuki.", null,
                "Las cerraduras se leen con el token de Nuki Web.", $"Pega el token en {ServicioNuki.DondeSeCambia}, guarda y pulsa «Probar la conexión»."));
        if (!conexion.Activa)
            return Resultado<(ConexionNuki, IReadOnlyList<CerraduraGuardada>)>.Fallo(new Error("Nuki.Desactivada", "La conexión con Nuki está desactivada.", null,
                "Mientras «Conexión activa» esté sin marcar, el programa no habla con Nuki.", $"Márcala en {ServicioNuki.DondeSeCambia} y guarda."));
        if (conexion.Token is null)
            return Resultado<(ConexionNuki, IReadOnlyList<CerraduraGuardada>)>.Fallo(new Error("Nuki.SinToken", $"No puedo hablar con Nuki: {conexion.MotivoToken}.", null,
                "El token se guarda cifrado para este equipo y usuario de Windows.", $"Pégalo de nuevo en {ServicioNuki.DondeSeCambia} y guarda."));
        return Resultado<(ConexionNuki, IReadOnlyList<CerraduraGuardada>)>.Correcto((conexion, cerraduras));
    }

    /// <summary>Las cerraduras guardadas de la sociedad con su último estado.</summary>
    public Task<IReadOnlyList<CerraduraGuardada>> GuardadasAsync(string idSociedad) => _bd.EjecutarAsync(s => GuardadasAsync(s, idSociedad));

    internal static Task<IReadOnlyList<CerraduraGuardada>> GuardadasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync($"SELECT IdCerraduraNuki, IdSmartlock, NombreNuki, IdActivo, Teclado, EstadoCerradura, EstadoPuerta, EnLinea, SinConexionDesde, Bateria, BateriaCritica, " +
                         $"TecladoBateriaCritica, Firmware, Ajustes, UltimaActividad, FechaEstado FROM {Tabla} WHERE IdSociedad = ? ORDER BY NombreNuki", f =>
            new CerraduraGuardada(f.Entero("IdCerraduraNuki"), (f.Texto("IdSmartlock") ?? "").Trim(), f.Texto("NombreNuki")?.Trim() ?? "", f.EnteroNulo("IdActivo"), f.Logico("Teclado"),
                f.EnteroNulo("EstadoCerradura"), f.EnteroNulo("EstadoPuerta"), f.Logico("EnLinea"), f.FechaNula("SinConexionDesde"), f.EnteroNulo("Bateria"), f.Logico("BateriaCritica"),
                f.Logico("TecladoBateriaCritica"), f.Texto("Firmware")?.Trim(), f.Texto("Ajustes")?.Trim(), f.Texto("UltimaActividad")?.Trim(), f.FechaNula("FechaEstado")), idSociedad);

    // ---------- poner al día: estado, última actividad y hora de llegada ----------

    /// <summary>
    /// Lee de Nuki el estado de las cerraduras (GET /smartlock) y el registro de las vinculadas (las 50 últimas entradas con <paramref name="conRegistro"/>;
    /// si no, solo la última), lo guarda en la BD y apunta en las reservas con código de Nuki cuya entrada ya ha pasado y sin hora de llegada la hora del
    /// primer uso de su código. Nunca pisa una hora escrita a mano. Una cerradura nueva en la cuenta se añade sin piso.
    /// </summary>
    public async Task<Resultado<PuestaAlDiaCerraduras>> PonerAlDiaAsync(string idSociedad, bool conRegistro, CancellationToken cancelacion = default)
    {
        var con = await ConexionAsync(idSociedad);
        if (!con.EsCorrecto) return Resultado<PuestaAlDiaCerraduras>.Fallo(con.Errores);
        var (conexion, guardadas) = con.Valor;
        var token = conexion.Token!;
        var leidas = await _nuki.CerradurasAsync(token, cancelacion);
        if (!leidas.EsCorrecto) return Resultado<PuestaAlDiaCerraduras>.Fallo(leidas.Errores);
        var ahora = AlSegundo(_reloj.Ahora);
        var avisos = new List<string>();
        var registro = new Dictionary<string, IReadOnlyList<RegistroNuki>>(StringComparer.Ordinal);
        foreach (var c in leidas.Valor)
        {
            var guardada = guardadas.FirstOrDefault(g => g.IdSmartlock == c.Id);
            if (guardada?.Vinculada != true) continue;
            var r = await _nuki.RegistroAsync(token, c.Id, new ConsultaRegistroNuki(conRegistro ? ClienteNukiHttp.MaximoRegistro : 1), cancelacion);
            if (r.EsCorrecto) registro[c.Id] = r.Valor;
            else avisos.Add($"No he podido leer el registro de «{c.Nombre}»: {r.Errores[0].Mensaje}");
        }
        await _bd.EnTransaccionAsync(async s =>
        {
            foreach (var c in leidas.Valor)
            {
                var guardada = guardadas.FirstOrDefault(g => g.IdSmartlock == c.Id);
                if (guardada is null)
                {
                    await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, IdSmartlock, NombreNuki, IdActivo, Teclado, FechaLectura) VALUES (?, ?, ?, ?, ?, ?)",
                        idSociedad, Recortar(c.Id, 20), Recortar(c.Nombre, 100), DBNull.Value, c.Teclado, ahora);
                }
                var e = c.Estado;
                var ultima = registro.TryGetValue(c.Id, out var lista) ? TextoActividad(lista.OrderByDescending(x => x.FechaUtc).FirstOrDefault()) : guardada?.UltimaActividad;
                var enLinea = e?.EnLinea ?? true;
                var sinConexion = enLinea ? (DateTime?)null : guardada?.SinConexionDesde is DateTime antes && guardada.FechaEstado is not null && !guardada.EnLinea ? antes : ahora;
                await s.EjecutarAsync($"UPDATE {Tabla} SET NombreNuki = ?, Teclado = ?, FechaLectura = ?, EstadoCerradura = ?, EstadoPuerta = ?, EnLinea = ?, SinConexionDesde = ?, Bateria = ?, " +
                                      "BateriaCritica = ?, TecladoBateriaCritica = ?, Firmware = ?, Ajustes = ?, UltimaActividad = ?, FechaEstado = ? WHERE IdSociedad = ? AND IdSmartlock = ?",
                    Recortar(c.Nombre, 100), c.Teclado, ahora, (object?)e?.Estado ?? DBNull.Value, (object?)e?.Puerta ?? DBNull.Value, enLinea, (object?)sinConexion ?? DBNull.Value,
                    (object?)e?.Bateria ?? DBNull.Value, e?.BateriaCritica ?? false, e?.TecladoBateriaCritica ?? false, (object?)Recortar(e?.Firmware, 20) ?? DBNull.Value,
                    (object?)Recortar(e?.Ajustes, 255) ?? DBNull.Value, (object?)Recortar(ultima, 255) ?? DBNull.Value, ahora, idSociedad, c.Id);
            }
            return true;
        });
        var actuales = await GuardadasAsync(idSociedad);
        var llegadas = await ApuntarLlegadasAsync(idSociedad, token, actuales, registro, avisos, cancelacion);
        return Resultado<PuestaAlDiaCerraduras>.Correcto(new PuestaAlDiaCerraduras(ahora, actuales, registro, llegadas, avisos));
    }

    /// <summary>
    /// Para cada reserva no anulada con código de Nuki, cuya entrada ya ha llegado y sin hora de llegada, busca el primer uso de su código en el registro de la
    /// cerradura de su piso desde el día de entrada y apunta su hora en HoraLlegada, solo si sigue vacía.
    /// </summary>
    private async Task<IReadOnlyList<LlegadaApuntada>> ApuntarLlegadasAsync(string idSociedad, string token, IReadOnlyList<CerraduraGuardada> cerraduras,
        IReadOnlyDictionary<string, IReadOnlyList<RegistroNuki>> cargado, List<string> avisos, CancellationToken cancelacion)
    {
        var hoy = _reloj.Ahora.Date;
        var ventas = await _bd.EjecutarAsync(s => RepositorioVentas.ListarConNukiAsync(s, idSociedad));
        var pendientes = ventas.Where(v => !v.Anulada && v.IdAutorizacionNuki is { Length: > 0 } id && id != ServicioNuki.SinIdTodavia && string.IsNullOrWhiteSpace(v.HoraLlegada)
                                           && CalendarioReservas.Entrada(v) <= hoy && CalendarioReservas.Salida(v) >= hoy.AddDays(-7)).ToList();
        var apuntadas = new List<LlegadaApuntada>();
        foreach (var v in pendientes)
        {
            cancelacion.ThrowIfCancellationRequested();
            if (v.IdActivo is not int activo || cerraduras.FirstOrDefault(c => c.IdActivo == activo) is not { } cerradura) continue;
            var desdeUtc = ServicioNuki.AUtc(CalendarioReservas.Entrada(v));
            var primero = cargado.TryGetValue(cerradura.IdSmartlock, out var lista) ? PrimerUso(lista, v.IdAutorizacionNuki!, null, desdeUtc) : null;
            // Lo cargado son las últimas 50 entradas: si no llega hasta el día de entrada, se pide el registro de ese código desde ese día, página a página.
            if (lista is null || lista.Count >= ClienteNukiHttp.MaximoRegistro && lista.Min(x => x.FechaUtc) > desdeUtc)
            {
                var r = await PrimerUsoAsync(token, cerradura.IdSmartlock, v.IdAutorizacionNuki!, desdeUtc, cancelacion);
                if (!r.EsCorrecto)
                {
                    avisos.Add($"No he podido leer el registro de «{cerradura.Nombre}» para la hora de llegada de {NombreReserva(v)}: {r.Errores[0].Mensaje}");
                    continue;
                }
                primero = r.Valor;
            }
            if (primero is null) continue;
            var hora = HoraLlegada(primero);
            var escritas = await _bd.EjecutarAsync(s => RepositorioVentas.ProponerHoraLlegadaAsync(s, v.IdVentaPorFacturar, hora));
            if (escritas > 0) apuntadas.Add(new LlegadaApuntada(v.IdVentaPorFacturar, NombreReserva(v), hora));
        }
        return apuntadas;
    }

    /// <summary>El primer uso de un código desde una fecha: pide su registro (authId y fromDate) y, si viene lleno, las páginas anteriores, como mucho <see cref="PaginasRegistroLlegada"/>.</summary>
    private async Task<Resultado<RegistroNuki?>> PrimerUsoAsync(string token, string idCerradura, string idAutorizacion, DateTime desdeUtc, CancellationToken cancelacion)
    {
        var todas = new List<RegistroNuki>();
        DateTime? hasta = null;
        for (var pagina = 0; pagina < PaginasRegistroLlegada; pagina++)
        {
            var r = await _nuki.RegistroAsync(token, idCerradura, new ConsultaRegistroNuki(ClienteNukiHttp.MaximoRegistro, desdeUtc, hasta, idAutorizacion), cancelacion);
            if (!r.EsCorrecto) return Resultado<RegistroNuki?>.Fallo(r.Errores);
            todas.AddRange(r.Valor);
            if (r.Valor.Count < ClienteNukiHttp.MaximoRegistro) break;
            hasta = r.Valor.Min(x => x.FechaUtc).AddMilliseconds(-1);
        }
        return Resultado<RegistroNuki?>.Correcto(PrimerUso(todas, idAutorizacion, null, desdeUtc));
    }

    /// <summary>
    /// Tras importar de Avaibook (y en la acción del agente): pone al día el estado de las cerraduras y las horas de llegada. Nunca falla: devuelve lo que
    /// contar en la información de la importación (o por qué no ha podido), o null si no hay nada (sin conexión con Nuki o sin cerraduras vinculadas).
    /// </summary>
    public async Task<string?> TrasImportarAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        try
        {
            var previas = await _bd.EjecutarAsync(async s => (await ServicioNuki.ConexionAsync(s, idSociedad), await GuardadasAsync(s, idSociedad)));
            if (previas.Item1 is not { Activa: true, Token: { Length: > 0 } } || !previas.Item2.Any(c => c.Vinculada)) return null;
            var r = await PonerAlDiaAsync(idSociedad, conRegistro: false, cancelacion);
            return r.EsCorrecto ? r.Valor.Texto
                : $"No he podido leer el estado de las cerraduras de Nuki: {r.Errores[0].Mensaje} {r.Errores[0].AccionCorrectora} Inicio avisa con el último estado guardado; se volverá a leer en la próxima importación o al abrir la pestaña «Cerraduras».".Trim();
        }
        catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException or HttpRequestException)
        {
            return "No he podido leer el estado de las cerraduras de Nuki: " + (ex is ExcepcionDatos d ? d.Error.TextoOperador() : ex.Message) +
                   " Se volverá a leer en la próxima importación o al abrir la pestaña «Cerraduras».";
        }
    }

    // ---------- la pestaña ----------

    /// <summary>
    /// Todo lo de la pestaña «Cerraduras»: pone al día el estado y las horas de llegada, y lee los códigos de cada cerradura vinculada; los códigos de reserva
    /// se cruzan con sus ventas y el registro marca el primer uso de cada uno («llegada»).
    /// </summary>
    public async Task<Resultado<PanelCerradurasNuki>> LeerPanelAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var puesta = await PonerAlDiaAsync(idSociedad, conRegistro: true, cancelacion);
        if (!puesta.EsCorrecto) return Resultado<PanelCerradurasNuki>.Fallo(puesta.Errores);
        var p = puesta.Valor;
        var conexion = (await _bd.EjecutarAsync(s => ServicioNuki.ConexionAsync(s, idSociedad)))!;
        var vinculadas = p.Cerraduras.Where(c => c.Vinculada).ToList();
        var avisos = p.Avisos.ToList();
        var autorizaciones = new Dictionary<string, IReadOnlyList<AutorizacionNuki>>(StringComparer.Ordinal);
        foreach (var c in vinculadas)
        {
            var r = await _nuki.AutorizacionesAsync(conexion.Token!, c.IdSmartlock, cancelacion);
            if (r.EsCorrecto) autorizaciones[c.IdSmartlock] = r.Valor;
            else avisos.Add($"No he podido leer los códigos de «{c.Nombre}»: {r.Errores[0].Mensaje} {r.Errores[0].AccionCorrectora}".Trim());
        }
        var ventas = await _bd.EjecutarAsync(s => RepositorioVentas.ListarConNukiAsync(s, idSociedad));
        return Resultado<PanelCerradurasNuki>.Correcto(Componer(p.Leido, vinculadas, autorizaciones, p.Registro, ventas, p.Llegadas, avisos));
    }

    /// <summary>Junta lo leído (sin red ni BD): cada código con su reserva y su estado, y el registro con quién y la marca de llegada.</summary>
    public static PanelCerradurasNuki Componer(DateTime leido, IReadOnlyList<CerraduraGuardada> cerraduras, IReadOnlyDictionary<string, IReadOnlyList<AutorizacionNuki>> autorizaciones,
        IReadOnlyDictionary<string, IReadOnlyList<RegistroNuki>> registro, IReadOnlyList<VentaPorFacturar> ventas, IReadOnlyList<LlegadaApuntada> llegadas, IReadOnlyList<string> avisos)
    {
        var ahoraUtc = ServicioNuki.AUtc(leido);
        var codigos = new List<CodigoCerradura>();
        foreach (var c in cerraduras)
        {
            if (!autorizaciones.TryGetValue(c.IdSmartlock, out var lista)) continue;
            foreach (var a in lista)
            {
                var reserva = ventas.FirstOrDefault(v => v.IdAutorizacionNuki == a.Id)
                              ?? (a.Tipo == ClienteNukiHttp.TipoCodigoTeclado
                                  ? ventas.FirstOrDefault(v => v.IdAutorizacionNuki == ServicioNuki.SinIdTodavia && v.CodigoAcceso == a.Codigo && v.IdActivo == c.IdActivo
                                                               && ServicioNuki.NombreAutorizacion(v) == a.Nombre?.Trim())
                                  : null);
                codigos.Add(new CodigoCerradura(c, a, reserva, EstadoCodigo(a, ahoraUtc)));
            }
        }
        var orden = new Dictionary<EstadoCodigoNuki, int> { [EstadoCodigoNuki.EnCurso] = 0, [EstadoCodigoNuki.Futuro] = 1, [EstadoCodigoNuki.Permanente] = 2, [EstadoCodigoNuki.Caducado] = 3 };
        codigos = codigos.OrderBy(x => orden[x.Estado]).ThenBy(x => x.Autorizacion.DesdeUtc ?? DateTime.MinValue).ThenBy(x => x.Cerradura.Nombre).ToList();

        // Primer uso de cada código de reserva desde su entrada, en lo leído: la marca «llegada».
        var primeros = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cod in codigos.Where(x => x.Reserva is not null))
            if (registro.TryGetValue(cod.Cerradura.IdSmartlock, out var lr)
                && PrimerUso(lr, cod.Autorizacion.Id, cod.Autorizacion.IdEnCerradura, ServicioNuki.AUtc(CalendarioReservas.Entrada(cod.Reserva!))) is { } pu)
                primeros.Add(cod.Cerradura.IdSmartlock + "|" + pu.Id + "|" + pu.FechaUtc.Ticks);
        var accesos = new List<AccesoCerradura>();
        foreach (var c in cerraduras)
        {
            if (!registro.TryGetValue(c.IdSmartlock, out var lr)) continue;
            var propias = codigos.Where(x => x.Cerradura.IdSmartlock == c.IdSmartlock).ToList();
            foreach (var r in lr)
            {
                var cod = propias.FirstOrDefault(x => EsDe(r, x.Autorizacion));
                accesos.Add(new AccesoCerradura(c, r, cod?.Autorizacion, cod?.Reserva, primeros.Contains(c.IdSmartlock + "|" + r.Id + "|" + r.FechaUtc.Ticks)));
            }
        }
        return new PanelCerradurasNuki(leido, cerraduras, codigos, accesos.OrderByDescending(x => x.Registro.FechaUtc).ToList(), llegadas, avisos);
    }

    // ---------- acciones sobre los códigos ----------

    private async Task<Resultado<(ConexionNuki Conexion, CerraduraGuardada Cerradura)>> PrepararAsync(string idSociedad, string idCerradura, string que)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<(ConexionNuki, CerraduraGuardada)>.Fallo(new Error("Seguridad.SinPermiso", $"No tienes permiso para {que}.", null, "Pide el permiso de editar ventas.",
                "Pídeselo a quien administra los permisos."));
        var con = await ConexionAsync(idSociedad);
        if (!con.EsCorrecto) return Resultado<(ConexionNuki, CerraduraGuardada)>.Fallo(con.Errores);
        var cerradura = con.Valor.Cerraduras.FirstOrDefault(c => c.IdSmartlock == idCerradura);
        if (cerradura is null)
            return Resultado<(ConexionNuki, CerraduraGuardada)>.Fallo(new Error("Nuki.CerraduraDesconocida", "Esa cerradura ya no está en el programa.", null,
                "Se ha quitado de «Nuki · Cerraduras» o de la cuenta de Nuki.", "Pulsa «Actualizar de Nuki» para volver a leer las cerraduras."));
        return Resultado<(ConexionNuki, CerraduraGuardada)>.Correcto((con.Valor.Conexion, cerradura));
    }

    /// <summary>
    /// «Nuevo código…»: crea el código, que no es de ninguna reserva, en cada cerradura elegida, con su nombre, de un día a otro (sin fin si no hay «hasta»),
    /// los días y horas elegidos. Antes comprueba que el código vale para Nuki y que ninguna de esas cerraduras ya lo tiene ni está llena.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<string>>> CrearCodigoLibreAsync(string idSociedad, CodigoLibreNuki c, CancellationToken cancelacion = default)
    {
        var errores = ValidarCodigoLibre(c, _reloj.Ahora.Date);
        if (errores.Count > 0) return Resultado<IReadOnlyList<string>>.Fallo(errores);
        var creadas = new List<string>();
        var preparadas = new List<(ConexionNuki Conexion, CerraduraGuardada Cerradura)>();
        foreach (var id in c.Cerraduras.Distinct())
        {
            var p = await PrepararAsync(idSociedad, id, "crear códigos en Nuki");
            if (!p.EsCorrecto) return Resultado<IReadOnlyList<string>>.Fallo(p.Errores);
            if (!p.Valor.Cerradura.Teclado)
                return Resultado<IReadOnlyList<string>>.Fallo(new Error("Nuki.SinTeclado", $"La cerradura «{p.Valor.Cerradura.Nombre}» no tiene el Keypad emparejado.", null,
                    "Los códigos se marcan en el teclado: sin él la cerradura no los admite.", "Empareja el Keypad desde la aplicación de Nuki y pulsa «Actualizar de Nuki»."));
            var actuales = await _nuki.AutorizacionesAsync(p.Valor.Conexion.Token!, id, cancelacion);
            if (!actuales.EsCorrecto) return Resultado<IReadOnlyList<string>>.Fallo(actuales.Errores);
            if (actuales.Valor.Count >= ServicioNuki.MaximoAutorizaciones)
                return Resultado<IReadOnlyList<string>>.Fallo(new Error("Nuki.CerraduraLlena", $"La cerradura «{p.Valor.Cerradura.Nombre}» ya tiene {actuales.Valor.Count} autorizaciones, el máximo que admite Nuki.",
                    null, "Cada código, usuario o mando cuenta como una autorización.", "Pulsa «Borrar caducados» o borra en Nuki los códigos que ya no se usan, y vuelve a intentarlo."));
            if (actuales.Valor.Any(a => a.Codigo == c.Codigo))
                return Resultado<IReadOnlyList<string>>.Fallo(new Error("Nuki.CodigoRepetido", $"La cerradura «{p.Valor.Cerradura.Nombre}» ya tiene el código {c.Codigo}.", null,
                    "Nuki no admite dos códigos iguales en la misma cerradura.", "Pulsa «Otro al azar» o escribe otro código."));
            preparadas.Add(p.Valor);
        }
        var desdeUtc = ServicioNuki.AUtc(c.Desde.Date);
        var hastaUtc = c.Hasta is DateTime h ? ServicioNuki.AUtc(h.Date.AddDays(1).AddMinutes(-1)) : desdeUtc;
        foreach (var (conexion, cerradura) in preparadas)
        {
            var r = await _nuki.CrearCodigoAsync(conexion.Token!, cerradura.IdSmartlock, new CodigoNuki(c.Nombre.Trim(), c.Codigo, desdeUtc, hastaUtc)
            {
                SinFin = c.Hasta is null, DiasSemana = c.DiasSemana, DesdeMinutos = (int)(c.DesdeHora?.TotalMinutes ?? 0), HastaMinutos = (int)(c.HastaHora?.TotalMinutes ?? 0),
            }, cancelacion);
            if (!r.EsCorrecto)
            {
                var hecho = creadas.Count == 0 ? "" : $" Sí se ha creado en {string.Join(", ", creadas)}.";
                return Resultado<IReadOnlyList<string>>.Fallo(r.Errores.Select(e => e with { Mensaje = $"«{cerradura.Nombre}»: {e.Mensaje}{hecho}" }).ToList());
            }
            creadas.Add($"«{cerradura.Nombre}»");
        }
        return Resultado<IReadOnlyList<string>>.Correcto(creadas);
    }

    /// <summary>Principio del código de los errores de un campo del diálogo: «Nuki.Campo.» y el campo (Nombre, Codigo, Hasta, Horas…).</summary>
    public const string CodigoCampo = "Nuki.Campo.";

    /// <summary>Lo que no vale de un código nuevo, campo a campo (qué, por qué y qué hacer).</summary>
    public static IReadOnlyList<Error> ValidarCodigoLibre(CodigoLibreNuki c, DateTime hoy)
    {
        var errores = new List<Error>();
        static Error E(string campo, string mensaje, string queHacer) => new(CodigoCampo + campo, mensaje, null, null, queHacer);
        if (c.Cerraduras.Count == 0) errores.Add(E("Cerradura", "Falta elegir la cerradura.", "Elige una cerradura o las dos."));
        if (string.IsNullOrWhiteSpace(c.Nombre)) errores.Add(E("Nombre", "Falta el nombre del código.", "Escribe para quién es (Limpieza, Mantenimiento…): es lo que sale en el registro."));
        else if (c.Nombre.Trim().Length > ServicioNuki.LongitudNombre) errores.Add(E("Nombre", $"El nombre tiene más de {ServicioNuki.LongitudNombre} caracteres, los que admite Nuki.", "Acórtalo."));
        if (!ServicioNuki.EsCodigoNuki(c.Codigo)) errores.Add(E("Codigo", $"«{c.Codigo}» no vale como código del teclado de Nuki.", "Escribe 6 cifras del 1 al 9 (sin ceros) que no empiecen por 12, o pulsa «Otro al azar»."));
        if (c.Hasta is DateTime h && h.Date < c.Desde.Date) errores.Add(E("Hasta", "El último día es anterior al primero.", "Corrige las fechas, o deja «Hasta» vacío para que valga sin fin."));
        if (c.Hasta is DateTime h2 && h2.Date < hoy.Date) errores.Add(E("Hasta", "El código ya estaría caducado: su último día ya ha pasado.", "Pon un último día de hoy en adelante, o déjalo vacío."));
        if (c.DiasSemana is not (ClienteNukiHttp.TodosLosDias or LunesAViernes)) errores.Add(E("Dias", "Los días no son válidos.", "Elige «Todos» o «Lunes a viernes»."));
        if ((c.DesdeHora is null) != (c.HastaHora is null) || c.DesdeHora is TimeSpan d && c.HastaHora is TimeSpan hh && hh <= d)
            errores.Add(E("Horas", "Las horas no son válidas.", "Escríbelas como 10:00–14:00 (la segunda, después de la primera), o déjalas vacías para todo el día."));
        return errores;
    }

    /// <summary>Un código al azar que no tiene ninguna de las cerraduras elegidas.</summary>
    public string CodigoAlAzar(IEnumerable<string?> existentes) => ServicioNuki.GenerarCodigo(_azar, existentes);

    /// <summary>«Cambiar fechas…»: cambia en Nuki desde cuándo y hasta cuándo vale (hora de Madrid; sin «hasta», sin fin). No toca la reserva.</summary>
    public async Task<Resultado> CambiarFechasAsync(string idSociedad, string idCerradura, string idAutorizacion, DateTime desde, DateTime? hasta, CancellationToken cancelacion = default)
    {
        if (hasta is DateTime h && h <= desde)
            return Resultado.Fallo(new Error(CodigoCampo + "Hasta", "El final es anterior al principio.", null, null, "Corrige las fechas, o deja «Hasta» vacío para que valga sin fin."));
        var p = await PrepararAsync(idSociedad, idCerradura, "cambiar códigos en Nuki");
        if (!p.EsCorrecto) return Resultado.Fallo(p.Errores);
        var actual = await ActualAsync(p.Valor.Conexion.Token!, idCerradura, idAutorizacion, cancelacion);
        if (!actual.EsCorrecto) return Resultado.Fallo(actual.Errores);
        return await _nuki.ActualizarAsync(p.Valor.Conexion.Token!, idCerradura, idAutorizacion,
            new CambioAutorizacionNuki(DesdeUtc: ServicioNuki.AUtc(desde), HastaUtc: hasta is DateTime x ? ServicioNuki.AUtc(x) : null, SinFin: hasta is null) { Actual = actual.Valor },
            cancelacion);
    }

    /// <summary>
    /// La autorización como está ahora en Nuki: los cambios la mandan entera con lo que cambia encima, porque Nuki borra las fechas que no llegan en el
    /// cuerpo (prueba real del 26/12/2026).
    /// </summary>
    private async Task<Resultado<AutorizacionNuki>> ActualAsync(string token, string idCerradura, string idAutorizacion, CancellationToken cancelacion)
    {
        var actuales = await _nuki.AutorizacionesAsync(token, idCerradura, cancelacion);
        if (!actuales.EsCorrecto) return Resultado<AutorizacionNuki>.Fallo(actuales.Errores);
        return actuales.Valor.FirstOrDefault(a => a.Id == idAutorizacion) is { } actual
            ? Resultado<AutorizacionNuki>.Correcto(actual)
            : Resultado<AutorizacionNuki>.Fallo(new Error("Nuki.CodigoDesaparecido", "Ese código ya no está en la cerradura.", null,
                "Se ha borrado desde la aplicación de Nuki o desde otro equipo.", "Pulsa «Actualizar de Nuki» para ver los códigos como están ahora."));
    }

    /// <summary>«Desactivar» o «Activar»: lo deja en Nuki pero sin que abra, o vuelve a dejarlo abrir.</summary>
    public async Task<Resultado> ActivarAsync(string idSociedad, string idCerradura, string idAutorizacion, bool activa, CancellationToken cancelacion = default)
    {
        var p = await PrepararAsync(idSociedad, idCerradura, activa ? "activar códigos en Nuki" : "desactivar códigos en Nuki");
        if (!p.EsCorrecto) return Resultado.Fallo(p.Errores);
        var actual = await ActualAsync(p.Valor.Conexion.Token!, idCerradura, idAutorizacion, cancelacion);
        if (!actual.EsCorrecto) return Resultado.Fallo(actual.Errores);
        return await _nuki.ActualizarAsync(p.Valor.Conexion.Token!, idCerradura, idAutorizacion, new CambioAutorizacionNuki(Activa: activa) { Actual = actual.Valor }, cancelacion);
    }

    /// <summary>
    /// «Borrar en Nuki…»: lo borra de la cerradura. Si es el código de una reserva, en ella se queda anotado el código como histórico y deja de tener
    /// autorización de Nuki (el programa ya no lo pone al día).
    /// </summary>
    public async Task<Resultado> BorrarAsync(string idSociedad, string idCerradura, string idAutorizacion, int? idReserva, CancellationToken cancelacion = default)
    {
        var p = await PrepararAsync(idSociedad, idCerradura, "borrar códigos en Nuki");
        if (!p.EsCorrecto) return Resultado.Fallo(p.Errores);
        var r = await _nuki.BorrarAsync(p.Valor.Conexion.Token!, idCerradura, idAutorizacion, cancelacion);
        if (!r.EsCorrecto && r.Errores.All(e => e.Codigo != ClienteNukiHttp.NoEncontrado)) return r;
        if (idReserva is int id) await _bd.EjecutarAsync(async s => { await RepositorioVentas.QuitarAutorizacionNukiAsync(s, id); return true; });
        return Resultado.Correcto();
    }

    /// <summary>Los códigos del teclado caducados del panel, de reserva o no: los que borra «Borrar caducados».</summary>
    public static IReadOnlyList<CodigoCerradura> Caducados(PanelCerradurasNuki panel) =>
        panel.Codigos.Where(c => c.EsTeclado && c.Estado == EstadoCodigoNuki.Caducado).ToList();

    /// <summary>«Borrar caducados»: borra en Nuki cada código de la lista (ya confirmada); dice cuántos ha borrado y cuáles no ha podido.</summary>
    public async Task<(int Borrados, IReadOnlyList<string> Fallos)> BorrarCaducadosAsync(string idSociedad, IReadOnlyList<CodigoCerradura> codigos, CancellationToken cancelacion = default)
    {
        var borrados = 0;
        var fallos = new List<string>();
        foreach (var c in codigos)
        {
            cancelacion.ThrowIfCancellationRequested();
            var r = await BorrarAsync(idSociedad, c.Cerradura.IdSmartlock, c.Autorizacion.Id, c.Reserva?.IdVentaPorFacturar, cancelacion);
            if (r.EsCorrecto) borrados++;
            else fallos.Add($"{c.Autorizacion.Nombre} en «{c.Cerradura.Nombre}»: {r.Errores[0].Mensaje}");
        }
        return (borrados, fallos);
    }

    /// <summary>Tras un cambio: espera unos segundos (la API es asíncrona) y vuelve a leer la pestaña una sola vez.</summary>
    public async Task<Resultado<PanelCerradurasNuki>> LeerTrasCambioAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        await _esperar(ServicioNuki.EsperasTrasCrear[0], cancelacion);
        return await LeerPanelAsync(idSociedad, cancelacion);
    }

    /// <summary>«Desvincular del piso…»: quita el piso de la cerradura; sus reservas dejan de recibir código en ella. No toca nada en Nuki.</summary>
    public async Task<Resultado> DesvincularAsync(string idSociedad, int idCerraduraNuki)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para desvincular la cerradura.", null, "Pide el permiso de editar ventas.", "Pídeselo a quien administra los permisos."));
        await _bd.EjecutarAsync(s => s.EjecutarAsync($"UPDATE {Tabla} SET IdActivo = Null WHERE IdSociedad = ? AND IdCerraduraNuki = ?", idSociedad, idCerraduraNuki));
        return Resultado.Correcto();
    }

    // ---------- Inicio ----------

    /// <summary>
    /// Lo guardado para los avisos de Inicio, sin llamar a Nuki: las cerraduras vinculadas con su último estado y las reservas que entran mañana en un piso
    /// con cerradura vinculada sin código. Null si la BD aún no tiene el estado de las cerraduras (esquema anterior al 140) o no hay ninguna vinculada.
    /// </summary>
    public static async Task<SaludCerradurasNuki?> SaludAsync(IBaseDatos bd, string idSociedad, DateTime ahora, CancellationToken cancelacion = default) =>
        await bd.EjecutarAsync(async s =>
        {
            if (!s.LeerEsquema().ExisteColumna(Tabla, "FechaEstado")) return null;
            var cerraduras = (await GuardadasAsync(s, idSociedad)).Where(c => c.Vinculada).ToList();
            if (cerraduras.Count == 0) return null;
            var manana = ahora.Date.AddDays(1);
            var pisos = cerraduras.Select(c => c.IdActivo!.Value).ToHashSet();
            var reservas = await s.ConsultarAsync(
                "SELECT IdActivo, Referencia, Titular, IdVentaPorFacturar FROM VentasPorFacturar WHERE IdSociedad = ? AND Anulada = False AND FechaReferencia >= ? AND FechaReferencia < ? " +
                "AND (CodigoAcceso IS NULL OR CodigoAcceso = '') AND IdActivo IS NOT NULL",
                f => (Activo: f.Entero("IdActivo"), Texto: Nombre(f.Texto("Referencia"), f.Texto("Titular"), f.Entero("IdVentaPorFacturar"))), idSociedad, manana, manana.AddDays(1));
            return (SaludCerradurasNuki?)new SaludCerradurasNuki(ahora, cerraduras, reservas.Where(r => pisos.Contains(r.Activo)).Select(r => r.Texto).ToList());
        }, cancelacion);

    private static string Nombre(string? referencia, string? titular, int id)
    {
        var r = string.IsNullOrWhiteSpace(referencia) ? VentaPorFacturar.RotuloDe(id) : referencia.Trim();
        return string.IsNullOrWhiteSpace(titular) ? r : $"{r} · {titular.Trim()}";
    }

    private static DateTime AlSegundo(DateTime d) => d.AddTicks(-(d.Ticks % TimeSpan.TicksPerSecond));

    private static string? Recortar(string? t, int n) => t is null ? null : t.Length <= n ? t : t[..n];
}
