using System.Globalization;
using System.Security.Cryptography;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>Conexión de una sociedad con Nuki (el token solo se descifra en memoria).</summary>
/// <param name="MotivoToken">Por qué el token guardado no se puede usar; null si se puede.</param>
public sealed record ConexionNuki(string IdSociedad, bool Activa, string? Token, string? MotivoToken, TimeSpan HoraDesde, TimeSpan HoraHasta, int DiasBorrado, string? TextoMensaje)
{
    /// <summary>La conexión por defecto, sin token: la usa el mensaje del código si la sociedad aún no ha guardado ninguna.</summary>
    public static ConexionNuki PorDefecto(string idSociedad) => new(idSociedad, false, null, "no hay token de Nuki guardado",
        ServicioNuki.HoraDesdePorDefecto, ServicioNuki.HoraHastaPorDefecto, ServicioNuki.DiasBorradoPorDefecto, null);
}

/// <summary>Una cerradura de Nuki guardada en el programa, con su piso.</summary>
public sealed record CerraduraNuki(int IdCerraduraNuki, string IdSmartlock, string Nombre, int? IdActivo, bool Teclado);

/// <summary>Lo que hace falta para decir, sin preguntar a Nuki, si se puede crear el código de una reserva (lo usa la pantalla para su ayuda).</summary>
public sealed record EstadoNuki(ConexionNuki? Conexion, IReadOnlyList<CerraduraNuki> Cerraduras);

/// <summary>El código creado en Nuki para una reserva.</summary>
/// <param name="IdAutorizacion">Id de la autorización en Nuki; <see cref="ServicioNuki.SinIdTodavia"/> si Nuki aún no lo había dado.</param>
/// <param name="Aviso">Algo que el operador debe saber (la cerradura se acerca al máximo, Nuki aún no enseña el código…); null si nada.</param>
public sealed record CodigoCreado(int IdVentaPorFacturar, string Rotulo, string Codigo, string Cerradura, DateTime Desde, DateTime Hasta, string IdAutorizacion, string? Aviso);

/// <summary>El mensaje del código de acceso para el huésped de una reserva.</summary>
public sealed record MensajeCodigoAcceso(string IdSociedad, int IdVentaPorFacturar, string Rotulo, string? Titular, string Codigo, string Mensaje, string? IdApiAvaibook, DateTime? EnviadoAntes)
{
    /// <summary>Móvil de WhatsApp de la reserva: con él, el código sale también por WhatsApp (integraciones/whatsapp E5).</summary>
    public string? MovilWhatsApp { get; init; }

    /// <summary>Los valores de la plantilla estancia_lista: huésped, piso, entrada, hora desde, salida, hora hasta y empresa (sin el código).</summary>
    public IReadOnlyList<string> ValoresWhatsApp { get; init; } = [];

    /// <summary>Los valores de codigo_puerta, que va justo después: solo el código.</summary>
    public IReadOnlyList<string> ValoresCodigoWhatsApp => [Codigo];

    /// <summary>Por dónde ha salido al enviarlo (Avaibook, WhatsApp o los dos) y, si un canal ha fallado, por qué.</summary>
    public string? Canales { get; init; }
}

/// <summary>Lo que ha hecho «poner al día los códigos en Nuki» (sin datos personales).</summary>
public sealed record ResumenNuki(int Cambiados, int Borrados, int Caducados, int Encontrados, IReadOnlyList<string> Avisos)
{
    public static ResumenNuki Vacio { get; } = new(0, 0, 0, 0, []);

    public bool HayCambios => Cambiados + Borrados + Caducados + Encontrados > 0;

    /// <summary>Texto corto para la barra de estado y la conexión; null si no ha cambiado nada ni hay avisos.</summary>
    public string? Texto
    {
        get
        {
            var partes = new List<string>();
            if (Cambiados > 0) partes.Add(Cambiados == 1 ? "1 código cambiado de fechas o de cifras" : $"{Cambiados} códigos cambiados de fechas o de cifras");
            if (Borrados > 0) partes.Add(Borrados == 1 ? "1 código borrado (reserva anulada, cambiada de piso o código quitado)" : $"{Borrados} códigos borrados (reservas anuladas, cambiadas de piso o códigos quitados)");
            if (Caducados > 0) partes.Add(Caducados == 1 ? "1 código caducado borrado" : $"{Caducados} códigos caducados borrados");
            if (Encontrados > 0) partes.Add(Encontrados == 1 ? "1 código recién creado ya localizado" : $"{Encontrados} códigos recién creados ya localizados");
            if (partes.Count == 0 && Avisos.Count == 0) return null;
            var texto = partes.Count == 0 ? "" : "Nuki: " + string.Join(", ", partes) + ".";
            if (Avisos.Count > 0) texto = (texto + " " + string.Join(" ", Avisos)).Trim();
            return texto;
        }
    }
}

/// <summary>
/// Códigos de acceso con Nuki (integraciones/nuki, entrega 3 de la planilla de reservas): crea en la cerradura del piso un código del teclado válido solo
/// durante la estancia (de <see cref="HoraDesdePorDefecto"/> del día de llegada a <see cref="HoraHastaPorDefecto"/> del de salida, en hora de Madrid), lo
/// guarda en la reserva, lo envía al huésped por el API de mensajes de Avaibook y lo mantiene al día después de cada importación: si la reserva se anula se
/// borra, si cambian las fechas se cambia su ventana y unos días después de la salida se borra en Nuki (en la reserva queda como histórico). Nada de esto
/// factura ni contabiliza. La API de Nuki es asíncrona: tras crear, el id del código se busca con unas pocas lecturas espaciadas, nunca con /sync.
/// </summary>
public sealed class ServicioNuki
{
    public const string Tabla = "ConexionesNuki";
    public const string TablaCerraduras = "CerradurasNuki";

    public static readonly TimeSpan HoraDesdePorDefecto = new(15, 0, 0);
    public static readonly TimeSpan HoraHastaPorDefecto = new(12, 0, 0);
    public const int DiasBorradoPorDefecto = 3;

    /// <summary>Autorizaciones que admite una cerradura de Nuki.</summary>
    public const int MaximoAutorizaciones = 200;

    /// <summary>A partir de cuántas autorizaciones se avisa de que la cerradura se acerca al máximo.</summary>
    public const int AvisoAutorizaciones = 180;

    /// <summary>Caracteres del nombre de una autorización en Nuki.</summary>
    public const int LongitudNombre = 20;

    /// <summary>IdAutorizacionNuki de un código que Nuki ha aceptado pero aún no enseñaba al acabar de crearlo: se localiza al poner al día los códigos.</summary>
    public const string SinIdTodavia = "?";

    /// <summary>Esperas entre las lecturas que buscan el código recién creado (30 s en total; nunca más seguidas).</summary>
    public static readonly IReadOnlyList<TimeSpan> EsperasTrasCrear = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15)];

    /// <summary>Texto del mensaje si la conexión no tiene uno propio.</summary>
    public const string MensajePorDefecto =
        "Hello! Your door code for {piso} is {codigo}. It works from {entrada} at {horaDesde} until {salida} at {horaHasta}: type it on the keypad at the door.\n\n" +
        "¡Hola! Tu código de acceso para {piso} es {codigo}. Vale desde el {entrada} a las {horaDesde} hasta el {salida} a las {horaHasta}: márcalo en el teclado de la puerta.";

    internal const string DondeSeCambia = ClienteNukiHttp.DondeSeCambia;
    internal const string DondeCerraduras = "Parámetros y tablas › Integraciones › «Nuki · Cerraduras»";

    private static readonly TimeZoneInfo Madrid = ZonaMadrid();

    private readonly IBaseDatos _bd;
    private readonly IClienteNuki? _nuki;
    private readonly IClienteAvaibook? _avaibook;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;
    private readonly Func<int, int, int> _azar;

    /// <param name="esperar">Cómo se espera entre lecturas tras crear (las pruebas no esperan).</param>
    /// <param name="azar">Número al azar entre dos límites (el segundo excluido); por defecto, el generador criptográfico.</param>
    public ServicioNuki(IBaseDatos bd, IClienteNuki? nuki, IClienteAvaibook? avaibook = null, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null, Func<int, int, int>? azar = null)
    {
        _bd = bd;
        _nuki = nuki;
        _avaibook = avaibook;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
        _esperar = esperar ?? ((t, c) => Task.Delay(t, c));
        _azar = azar ?? RandomNumberGenerator.GetInt32;
    }

    /// <summary>Si se puede enviar por Avaibook (la aplicación da el cliente del API).</summary>
    public bool PuedeEnviar => _avaibook is not null;

    /// <summary>La gestión de las cerraduras (pestaña «Cerraduras», integraciones/nuki/gestion-cerraduras); null si el equipo no puede hablar con Nuki.</summary>
    public ServicioCerradurasNuki? Cerraduras => _cerraduras ??= _nuki is null ? null : new ServicioCerradurasNuki(_bd, _nuki, _autorizador, _reloj, _esperar, _azar);

    private ServicioCerradurasNuki? _cerraduras;

    // ---------- conexión y cerraduras ----------

    public Task<ConexionNuki?> ConexionAsync(string idSociedad) => _bd.EjecutarAsync(s => ConexionAsync(s, idSociedad));

    internal static Task<ConexionNuki?> ConexionAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarPrimeroAsync($"SELECT IdSociedad, Activa, TokenProtegido, HoraDesde, HoraHasta, DiasBorrado, TextoMensaje FROM {Tabla} WHERE IdSociedad = ?", f =>
        {
            var protegido = f.Texto("TokenProtegido");
            var token = SecretoProtegido.Desproteger(protegido);
            return new ConexionNuki((f.Texto("IdSociedad") ?? "").Trim(), f.Logico("Activa"), token,
                string.IsNullOrWhiteSpace(protegido) ? "no hay token de Nuki guardado" : token is null ? "el token guardado no se puede descifrar en este equipo" : null,
                LeerHora(f.Texto("HoraDesde")) ?? HoraDesdePorDefecto, LeerHora(f.Texto("HoraHasta")) ?? HoraHastaPorDefecto,
                f.EnteroNulo("DiasBorrado") ?? DiasBorradoPorDefecto, f.Texto("TextoMensaje"));
        }, idSociedad);

    internal static Task<IReadOnlyList<CerraduraNuki>> CerradurasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync($"SELECT IdCerraduraNuki, IdSmartlock, NombreNuki, IdActivo, Teclado FROM {TablaCerraduras} WHERE IdSociedad = ? ORDER BY NombreNuki", f =>
            new CerraduraNuki(f.Entero("IdCerraduraNuki"), (f.Texto("IdSmartlock") ?? "").Trim(), f.Texto("NombreNuki")?.Trim() ?? "", f.EnteroNulo("IdActivo"), f.Logico("Teclado")), idSociedad);

    /// <summary>La conexión y las cerraduras de la sociedad, para la ayuda de la pantalla.</summary>
    public Task<EstadoNuki> EstadoAsync(string idSociedad) =>
        _bd.EjecutarAsync(async s => new EstadoNuki(await ConexionAsync(s, idSociedad), await CerradurasAsync(s, idSociedad)));

    /// <summary>
    /// «Probar la conexión»: lee las cerraduras de la cuenta de Nuki y las deja en «Nuki · Cerraduras» (añade las nuevas sin piso, pone al día el nombre y el
    /// teclado, y no toca el piso elegido). Devuelve lo leído para decirlo al operador.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<CerraduraNukiApi>>> LeerCerradurasAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        if (_nuki is null) return Resultado<IReadOnlyList<CerraduraNukiApi>>.Fallo(SinCliente());
        var conexion = await ConexionAsync(idSociedad);
        if (conexion?.Token is not { Length: > 0 } token)
            return Resultado<IReadOnlyList<CerraduraNukiApi>>.Fallo(new Error("Nuki.SinToken", conexion?.MotivoToken is { } m ? $"No puedo hablar con Nuki: {m}." : "Aún no hay token de Nuki guardado.",
                null, null, $"Pega el token de Nuki Web › API en {DondeSeCambia}, guarda y vuelve a probar."));
        var r = await _nuki.CerradurasAsync(token, cancelacion);
        if (!r.EsCorrecto) return r;
        var ahora = AlSegundo(_reloj.Ahora);
        await _bd.EnTransaccionAsync(async s =>
        {
            foreach (var c in r.Valor)
            {
                var hay = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {TablaCerraduras} WHERE IdSociedad = ? AND IdSmartlock = ?", idSociedad, c.Id), CultureInfo.InvariantCulture) > 0;
                if (hay)
                    await s.EjecutarAsync($"UPDATE {TablaCerraduras} SET NombreNuki = ?, Teclado = ?, FechaLectura = ? WHERE IdSociedad = ? AND IdSmartlock = ?",
                        Recortar(c.Nombre, 100), c.Teclado, ahora, idSociedad, c.Id);
                else
                    await s.EjecutarAsync($"INSERT INTO {TablaCerraduras} (IdSociedad, IdSmartlock, NombreNuki, IdActivo, Teclado, FechaLectura) VALUES (?, ?, ?, ?, ?, ?)",
                        idSociedad, Recortar(c.Id, 20), Recortar(c.Nombre, 100), DBNull.Value, c.Teclado, ahora);
            }
            return true;
        });
        return r;
    }

    // ---------- reglas sin red ----------

    /// <summary>
    /// Por qué no se puede crear el código de acceso de esta reserva (qué pasa, por qué y qué hacer), o null si se puede: conexión activa con token,
    /// reserva no anulada que no ha acabado, sin código, con piso y con la cerradura de ese piso vinculada y con teclado.
    /// </summary>
    public static Error? MotivoNoCrear(VentaPorFacturar v, DateTime hoy, ConexionNuki? conexion, IReadOnlyList<CerraduraNuki> cerraduras)
    {
        static Error E(string mensaje, string? porque, string queHacer) => new("Nuki.NoSeCrea", mensaje, null, porque, queHacer);
        if (conexion is null)
            return E("Aún no está configurada la conexión con Nuki.", "El código se crea en la cerradura con el token de Nuki Web.", $"Pega el token en {DondeSeCambia}, guarda y pulsa «Probar la conexión».");
        if (!conexion.Activa) return E("La conexión con Nuki está desactivada.", null, $"Marca «Conexión activa» en {DondeSeCambia} y guarda.");
        if (conexion.Token is null)
            return E($"No puedo hablar con Nuki: {conexion.MotivoToken}.", "El token se guarda cifrado para este equipo y usuario de Windows.", $"Pégalo de nuevo en {DondeSeCambia} y guarda.");
        if (v.Anulada) return E($"{v.Rotulo} está anulada: no hace falta código.", null, "Si la reserva sigue en pie, reactívala antes.");
        if (CalendarioReservas.Salida(v) < hoy.Date) return E($"La estancia de {v.Rotulo} ya ha acabado: no hace falta código.", null, "Solo se crea para reservas por llegar o en curso.");
        if (!string.IsNullOrWhiteSpace(v.IdAutorizacionNuki))
            return E($"{v.Rotulo} ya tiene su código creado en Nuki ({v.CodigoAcceso}).", "Cada reserva lleva un solo código, que el programa mantiene al día.",
                "Para enviárselo al huésped, usa «Enviar el código de acceso al huésped…».");
        if (!string.IsNullOrWhiteSpace(v.CodigoAcceso))
            return E($"{v.Rotulo} ya tiene el código {v.CodigoAcceso} apuntado a mano.", "El programa no sabe si ese código está en la cerradura, así que no crea otro encima.",
                "Si quieres que lo cree el programa en Nuki, borra antes el código de la columna «Código» del planning.");
        if (v.IdActivo is not int activo)
            return E($"{v.Rotulo} no tiene piso (activo relacionado).", "El código se crea en la cerradura del piso.", "Pon el activo en la ficha de la venta y guarda.");
        var cerradura = cerraduras.FirstOrDefault(c => c.IdActivo == activo);
        if (cerradura is null)
            return E("El piso de esta reserva no tiene cerradura de Nuki vinculada.", "El programa necesita saber en qué cerradura crear el código.",
                $"Pulsa «Probar la conexión» en «Nuki · Conexión» para leer las cerraduras y elige el piso de cada una en {DondeCerraduras}.");
        if (!cerradura.Teclado)
            return E($"La cerradura «{cerradura.Nombre}» no tiene el Keypad emparejado.", "Los códigos se marcan en el teclado: sin él la cerradura no los admite.",
                "Empareja el Keypad desde la aplicación de Nuki y pulsa «Probar la conexión» en «Nuki · Conexión».");
        return null;
    }

    /// <summary>
    /// De cuándo a cuándo vale el código: de la hora «desde» del día de llegada a la hora «hasta» del de salida, en hora de Madrid, y lo mismo en UTC, que es
    /// como lo pide Nuki.
    /// </summary>
    public static (DateTime Desde, DateTime Hasta, DateTime DesdeUtc, DateTime HastaUtc) Ventana(VentaPorFacturar v, TimeSpan horaDesde, TimeSpan horaHasta)
    {
        var desde = CalendarioReservas.Entrada(v) + horaDesde;
        var hasta = CalendarioReservas.Salida(v) + horaHasta;
        if (hasta <= desde) hasta = desde.AddHours(1);
        return (desde, hasta, AUtc(desde), AUtc(hasta));
    }

    /// <summary>Una hora UTC (la de la API de Nuki) en hora de Madrid.</summary>
    public static DateTime AMadrid(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Madrid);

    /// <summary>Una hora de Madrid en UTC (lo que llega en una hora que no existe por el cambio de hora, se adelanta una hora).</summary>
    public static DateTime AUtc(DateTime madrid)
    {
        var local = DateTime.SpecifyKind(madrid, DateTimeKind.Unspecified);
        if (Madrid.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, Madrid);
    }

    /// <summary>El nombre de la autorización en Nuki: la referencia de la reserva (o su código de Avaibook, o «Venta N»), hasta 20 caracteres.</summary>
    public static string NombreAutorizacion(VentaPorFacturar v)
    {
        var texto = new[] { v.Referencia, v.IdAvaibook, v.IdExterno }.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim() ?? v.Rotulo;
        return texto.Length <= LongitudNombre ? texto : texto[..LongitudNombre];
    }

    /// <summary>Si el código vale para el teclado de Nuki: 6 cifras del 1 al 9 que no empiezan por «12».</summary>
    public static bool EsCodigoNuki(string? codigo) =>
        codigo is { Length: 6 } c && c.All(x => x is >= '1' and <= '9') && !c.StartsWith("12", StringComparison.Ordinal);

    /// <summary>Un código al azar de 6 cifras del 1 al 9, que no empieza por «12» y que no tiene ya la cerradura.</summary>
    public static string GenerarCodigo(Func<int, int, int> azar, IEnumerable<string?> existentes)
    {
        ArgumentNullException.ThrowIfNull(azar);
        var usados = existentes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()).ToHashSet(StringComparer.Ordinal);
        for (var intento = 0; intento < 1000; intento++)
        {
            var cifras = new char[6];
            for (var i = 0; i < 6; i++) cifras[i] = (char)('0' + azar(1, 10));
            var codigo = new string(cifras);
            if (EsCodigoNuki(codigo) && !usados.Contains(codigo)) return codigo;
        }
        throw new InvalidOperationException("No he encontrado un código libre para la cerradura.");
    }

    /// <summary>El mensaje para el huésped: el texto de la conexión (o el de por defecto) con {codigo}, {piso}, {entrada}, {salida}, {horaDesde} y {horaHasta}.</summary>
    public static string Mensaje(string? plantilla, string codigo, string piso, DateTime entrada, DateTime salida, TimeSpan horaDesde, TimeSpan horaHasta)
    {
        var texto = string.IsNullOrWhiteSpace(plantilla) ? MensajePorDefecto : plantilla.Trim();
        if (!texto.Contains("{codigo}", StringComparison.Ordinal)) texto += "\n{codigo}";
        return texto.Replace("{codigo}", codigo, StringComparison.Ordinal)
            .Replace("{piso}", piso, StringComparison.Ordinal)
            .Replace("{entrada}", entrada.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{salida}", salida.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{horaDesde}", Hora(horaDesde), StringComparison.Ordinal)
            .Replace("{horaHasta}", Hora(horaHasta), StringComparison.Ordinal);
    }

    public static string Hora(TimeSpan t) => $"{t.Hours:00}:{t.Minutes:00}";

    /// <summary>Lee «HH:mm»; null si no es una hora.</summary>
    public static TimeSpan? LeerHora(string? texto) =>
        TimeSpan.TryParseExact(texto?.Trim(), [@"hh\:mm", @"h\:mm"], CultureInfo.InvariantCulture, out var t) && t >= TimeSpan.Zero && t < TimeSpan.FromDays(1) ? t : null;

    // ---------- crear el código ----------

    /// <summary>
    /// «Crear el código de acceso»: elige un código al azar que no tenga la cerradura, lo crea en Nuki válido solo durante la estancia y, cuando Nuki lo
    /// enseña, guarda en la reserva el código y el id de su autorización. Si Nuki aún no lo enseña tras unos 30 s, guarda el código igual y lo localiza
    /// al poner al día los códigos.
    /// </summary>
    public async Task<Resultado<CodigoCreado>> CrearCodigoAsync(int idVentaPorFacturar, CancellationToken cancelacion = default)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<CodigoCreado>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para crear el código de acceso.", null, "Pide el permiso de editar ventas.",
                "Pídeselo a quien administra los permisos."));
        if (_nuki is null) return Resultado<CodigoCreado>.Fallo(SinCliente());
        var (v, conexion, cerraduras) = await _bd.EjecutarAsync(async s =>
        {
            var v = await RepositorioVentas.CargarAsync(s, idVentaPorFacturar);
            if (v is null) return (null, null, (IReadOnlyList<CerraduraNuki>)[]);
            return (v, await ConexionAsync(s, v.IdSociedad), await CerradurasAsync(s, v.IdSociedad));
        });
        if (v is null) return Resultado<CodigoCreado>.Fallo(NoExiste(idVentaPorFacturar));
        if (MotivoNoCrear(v, _reloj.Ahora, conexion, cerraduras) is Error motivo) return Resultado<CodigoCreado>.Fallo(motivo with { RegistroAfectado = v.Rotulo });
        var c = conexion!;
        var cerradura = cerraduras.First(x => x.IdActivo == v.IdActivo);
        var actuales = await _nuki.AutorizacionesAsync(c.Token!, cerradura.IdSmartlock, cancelacion);
        if (!actuales.EsCorrecto) return Resultado<CodigoCreado>.Fallo(actuales.Errores);
        if (actuales.Valor.Count >= MaximoAutorizaciones)
            return Resultado<CodigoCreado>.Fallo(new Error("Nuki.CerraduraLlena", $"La cerradura «{cerradura.Nombre}» ya tiene {actuales.Valor.Count} autorizaciones, el máximo que admite Nuki.",
                v.Rotulo, "Cada código, usuario o mando cuenta como una autorización.", "Borra en la aplicación de Nuki los códigos que ya no se usan y vuelve a intentarlo."));
        var codigo = GenerarCodigo(_azar, actuales.Valor.Select(a => a.Codigo));
        var nombre = NombreAutorizacion(v);
        var (desde, hasta, desdeUtc, hastaUtc) = Ventana(v, c.HoraDesde, c.HoraHasta);
        var crear = await _nuki.CrearCodigoAsync(c.Token!, cerradura.IdSmartlock, new CodigoNuki(nombre, codigo, desdeUtc, hastaUtc), cancelacion);
        if (!crear.EsCorrecto) return Resultado<CodigoCreado>.Fallo(crear.Errores);
        // La API es asíncrona: el código aparece en la lista unos segundos después. Pocas lecturas, espaciadas.
        string? id = null;
        foreach (var espera in EsperasTrasCrear)
        {
            await _esperar(espera, cancelacion);
            var lista = await _nuki.AutorizacionesAsync(c.Token!, cerradura.IdSmartlock, cancelacion);
            if (lista.EsCorrecto && Localizar(lista.Valor, nombre, codigo) is { } a) { id = a.Id; break; }
        }
        var aviso = id is null
            ? "Nuki ha aceptado el código pero aún no lo enseña en la cerradura (tarda cuando la cerradura está ocupada o lejos de la wifi); queda apuntado en la reserva " +
              "y el programa lo localiza al importar de Avaibook. Si dentro de unos minutos no aparece en la aplicación de Nuki, avisa a quien te da soporte."
            : actuales.Valor.Count + 1 >= AvisoAutorizaciones
                ? $"La cerradura «{cerradura.Nombre}» tiene ya {actuales.Valor.Count + 1} de las {MaximoAutorizaciones} autorizaciones que admite: borra en la aplicación de Nuki los códigos viejos."
                : null;
        await _bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarCodigoNukiAsync(s, v.IdVentaPorFacturar, codigo, id ?? SinIdTodavia); return true; });
        return Resultado<CodigoCreado>.Correcto(new CodigoCreado(v.IdVentaPorFacturar, v.Rotulo, codigo, cerradura.Nombre, desde, hasta, id ?? SinIdTodavia, aviso));
    }

    private static AutorizacionNuki? Localizar(IEnumerable<AutorizacionNuki> lista, string nombre, string? codigo) =>
        lista.FirstOrDefault(a => a.Tipo == ClienteNukiHttp.TipoCodigoTeclado && a.Codigo == codigo && string.Equals(a.Nombre?.Trim(), nombre, StringComparison.Ordinal));

    // ---------- el mensaje y su envío ----------

    /// <summary>El mensaje con el código de acceso para el huésped (sin enviarlo), con las horas y el texto de la conexión con Nuki o los de por defecto.</summary>
    public async Task<Resultado<MensajeCodigoAcceso>> MensajeAsync(int idVentaPorFacturar)
    {
        var (v, conexion, pisos, empresa) = await _bd.EjecutarAsync(async s =>
        {
            var v = await RepositorioVentas.CargarAsync(s, idVentaPorFacturar);
            if (v is null) return (null, null, (IReadOnlyDictionary<int, (string Nombre, string? Municipio)>)new Dictionary<int, (string, string?)>(), "");
            return (v, await ConexionAsync(s, v.IdSociedad), await ServicioImpuestoTuristico.PisosAsync(s, v.IdSociedad), await EnvioReservaWhatsApp.EmpresaAsync(s, v.IdSociedad));
        });
        if (v is null) return Resultado<MensajeCodigoAcceso>.Fallo(NoExiste(idVentaPorFacturar));
        if (v.Anulada)
            return Resultado<MensajeCodigoAcceso>.Fallo(new Error("Nuki.Anulada", $"{v.Rotulo} está anulada: no hay código que enviar.", v.Rotulo, null, "Si la reserva sigue en pie, reactívala antes."));
        if (string.IsNullOrWhiteSpace(v.CodigoAcceso))
            return Resultado<MensajeCodigoAcceso>.Fallo(new Error("Nuki.SinCodigo", $"{v.Rotulo} aún no tiene código de acceso.", v.Rotulo, null,
                "Créalo con «Crear el código de acceso» o escríbelo a mano en la columna «Código» del planning."));
        var c = conexion ?? ConexionNuki.PorDefecto(v.IdSociedad);
        var piso = v.IdActivo is int a && pisos.TryGetValue(a, out var p) ? p.Nombre : "el piso";
        var (entrada, salida) = (CalendarioReservas.Entrada(v), CalendarioReservas.Salida(v));
        var mensaje = Mensaje(c.TextoMensaje, v.CodigoAcceso, piso, entrada, salida, c.HoraDesde, c.HoraHasta);
        return Resultado<MensajeCodigoAcceso>.Correcto(new MensajeCodigoAcceso(v.IdSociedad, v.IdVentaPorFacturar, v.Rotulo, v.Titular, v.CodigoAcceso, mensaje, v.IdApiAvaibook, v.CodigoAccesoEnviado)
        {
            MovilWhatsApp = v.MovilWhatsApp,
            ValoresWhatsApp = [EnvioReservaWhatsApp.Huesped(v.Titular), piso, entrada.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), Hora(c.HoraDesde),
                salida.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), Hora(c.HoraHasta), empresa],
        });
    }

    /// <summary>
    /// «Enviar el código de acceso al huésped…»: deja el mensaje en la conversación de la reserva por el API de mensajes de Avaibook y apunta cuándo se ha
    /// enviado. Sale fuera del programa y no se puede deshacer: la pantalla lo confirma antes.
    /// </summary>
    public async Task<Resultado<MensajeCodigoAcceso>> EnviarAsync(int idVentaPorFacturar, CancellationToken cancelacion = default, string? operador = null)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<MensajeCodigoAcceso>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para enviar el código de acceso.", null, "Pide el permiso de editar ventas.",
                "Pídeselo a quien administra los permisos."));
        var previo = await MensajeAsync(idVentaPorFacturar);
        if (!previo.EsCorrecto) return previo;
        var m = previo.Valor;
        // Por Avaibook y, si la reserva tiene móvil de WhatsApp, también por WhatsApp (integraciones/whatsapp E5): si uno falla, el otro sigue.
        var errorAvaibook = await EnviarPorAvaibookAsync(m, cancelacion);
        // Por WhatsApp, dos mensajes seguidos: el aviso de la estancia y, después, los dígitos; los dígitos salen aunque falle el aviso.
        var explicacion = await EnvioReservaWhatsApp.EnviarAsync(WhatsApp, m.IdSociedad, idVentaPorFacturar, m.MovilWhatsApp, EnvioReservaWhatsApp.PlantillaCodigoAcceso,
            m.ValoresWhatsApp, EnvioReservaWhatsApp.OrigenCodigoAcceso, operador ?? "ProContaVF", cancelacion);
        var digitos = explicacion is null ? null : await EnvioReservaWhatsApp.EnviarAsync(WhatsApp, m.IdSociedad, idVentaPorFacturar, m.MovilWhatsApp,
            EnvioReservaWhatsApp.PlantillaCodigoPuerta, m.ValoresCodigoWhatsApp, EnvioReservaWhatsApp.OrigenCodigoAcceso, operador ?? "ProContaVF", cancelacion);
        var whatsApp = EnvioReservaWhatsApp.JuntarCodigo(explicacion, digitos);
        var canales = EnvioReservaWhatsApp.Juntar(errorAvaibook, whatsApp);
        if (!canales.Alguno) return Resultado<MensajeCodigoAcceso>.Fallo(errorAvaibook!);
        var ahora = AlSegundo(_reloj.Ahora);
        await _bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarEnvioCodigoAccesoAsync(s, idVentaPorFacturar, ahora); return true; });
        return Resultado<MensajeCodigoAcceso>.Correcto(m with { EnviadoAntes = ahora, Canales = canales.Texto });
    }

    /// <summary>Envío por WhatsApp a la reserva (integraciones/whatsapp E5); sin él, solo por Avaibook.</summary>
    public IEnvioWhatsAppReservas? WhatsApp { get; set; }

    /// <summary>Deja el mensaje con el código en la conversación de Avaibook; null si ha salido, o el motivo.</summary>
    private async Task<Error?> EnviarPorAvaibookAsync(MensajeCodigoAcceso m, CancellationToken cancelacion)
    {
        if (_avaibook is null)
            return new Error("Nuki.SinAvaibook", "Este equipo no puede enviar mensajes por Avaibook.", null, null,
                "Copia el código de la columna «Código» del planning y pégalo en el chat de la reserva.");
        if (string.IsNullOrWhiteSpace(m.IdApiAvaibook))
            return (new Error("Nuki.SinReservaAvaibook", $"{m.Rotulo} no tiene el id de su reserva en Avaibook.", m.Rotulo,
                "Avaibook solo deja escribir en la conversación de una reserva que ha importado el programa por su API.",
                "Pulsa «Importar de Avaibook…» y vuelve a intentarlo; si sigue igual, copia el código y pégalo en el chat de la reserva."));
        if (m.Mensaje.Length > ServicioWebHuespedes.LongitudMaximaMensaje)
            return new Error("Nuki.MensajeLargo", $"El mensaje tiene {m.Mensaje.Length} caracteres y Avaibook admite {ServicioWebHuespedes.LongitudMaximaMensaje}.",
                m.Rotulo, null, $"Acorta «Texto del mensaje» en {DondeSeCambia}.");
        var avaibook = await ImportadorAvaibook.LeerConexionAsync(_bd, m.IdSociedad);
        if (avaibook is null || !avaibook.Activa || string.IsNullOrWhiteSpace(avaibook.Token))
            return new Error("Avaibook.SinConexion", "La conexión con Avaibook no está activa o no tiene token.", m.Rotulo,
                "El mensaje se envía con el mismo token con que se importan las reservas.", "Revísala en Parámetros y tablas › Integraciones › Avaibook · Conexión.");
        var r = await _avaibook.EnviarMensajeAsync(avaibook.Direccion, avaibook.Token, m.IdApiAvaibook, m.Mensaje, cancelacion);
        return r.EsCorrecto ? null : r.Errores[0];
    }

    // ---------- mantenerlos al día ----------

    /// <summary>
    /// Pone al día en Nuki los códigos creados por el programa (tras «Importar de Avaibook…» y en la acción del agente que reimporta): reserva anulada →
    /// se borra en Nuki y en la reserva; cambiada de piso → se borra (hay que crearlo otra vez); código quitado a mano → se borra en Nuki; salida hace más
    /// de «días para borrar» → se borra en Nuki y en la reserva queda el código como histórico; fechas o cifras cambiadas → se cambia en Nuki. Lo que ya
    /// está al día no se toca, así que repetirlo no cambia nada. Sin conexión activa no hace nada.
    /// </summary>
    public async Task<Resultado<ResumenNuki>> MantenerAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        if (_nuki is null) return Resultado<ResumenNuki>.Correcto(ResumenNuki.Vacio);
        var (conexion, cerraduras, ventas) = await _bd.EjecutarAsync(async s =>
            (await ConexionAsync(s, idSociedad), await CerradurasAsync(s, idSociedad), await RepositorioVentas.ListarConNukiAsync(s, idSociedad)));
        if (conexion is not { Activa: true, Token: { Length: > 0 } token } || ventas.Count == 0) return Resultado<ResumenNuki>.Correcto(ResumenNuki.Vacio);
        // Los códigos de todas las cerraduras guardadas: así se encuentra también el de una reserva que ha cambiado de piso.
        var codigos = new Dictionary<string, (CerraduraNuki Cerradura, AutorizacionNuki Autorizacion)>(StringComparer.Ordinal);
        var porCerradura = new Dictionary<string, IReadOnlyList<AutorizacionNuki>>(StringComparer.Ordinal);
        foreach (var cerradura in cerraduras)
        {
            var r = await _nuki.AutorizacionesAsync(token, cerradura.IdSmartlock, cancelacion);
            if (!r.EsCorrecto)
            {
                // Una cerradura quitada de la cuenta (404) no impide poner al día las demás; cualquier otro fallo, sí (token, red…).
                if (r.Errores.Any(e => e.Codigo == ClienteNukiHttp.NoEncontrado)) continue;
                return Resultado<ResumenNuki>.Fallo(r.Errores);
            }
            porCerradura[cerradura.IdSmartlock] = r.Valor;
            foreach (var a in r.Valor) codigos.TryAdd(a.Id, (cerradura, a));
        }
        var hoy = _reloj.Ahora.Date;
        int cambiados = 0, borrados = 0, caducados = 0, encontrados = 0;
        var avisos = new List<string>();
        foreach (var v in ventas.OrderBy(x => x.FechaReferencia).ThenBy(x => x.IdVentaPorFacturar))
        {
            cancelacion.ThrowIfCancellationRequested();
            var destino = v.IdActivo is int activo ? cerraduras.FirstOrDefault(c => c.IdActivo == activo) : null;
            var id = v.IdAutorizacionNuki!;
            if (id == SinIdTodavia)
            {
                var a = destino is not null && porCerradura.TryGetValue(destino.IdSmartlock, out var lista) ? Localizar(lista, NombreAutorizacion(v), v.CodigoAcceso) : null;
                if (a is null)
                {
                    if (v.Anulada || CalendarioReservas.Salida(v).AddDays(conexion.DiasBorrado) < hoy) await Guardar(v, v.Anulada ? null : v.CodigoAcceso, null);
                    else avisos.Add($"El código de {v.Rotulo} aún no aparece en Nuki: compruébalo en la aplicación de Nuki y, si no está, bórralo de la reserva y créalo de nuevo.");
                    continue;
                }
                id = a.Id;
                await Guardar(v, v.CodigoAcceso, id);
                encontrados++;
            }
            if (!codigos.TryGetValue(id, out var actual))
            {
                // Ya no está en Nuki (borrado desde su aplicación): la reserva se queda con el código (o sin él, si está anulada), pero ya sin autorización.
                await Guardar(v, v.Anulada ? null : v.CodigoAcceso, null);
                if (!v.Anulada && CalendarioReservas.Salida(v) >= hoy)
                    avisos.Add($"El código de {v.Rotulo} ya no está en Nuki (se ha borrado desde su aplicación): si el huésped aún lo necesita, bórralo de la reserva y créalo de nuevo.");
                continue;
            }
            var (cerradura, auth) = actual;
            string? motivoBorrar = null;
            var quedaCodigo = v.CodigoAcceso;
            if (v.Anulada) { motivoBorrar = "anulada"; quedaCodigo = null; }
            else if (CalendarioReservas.Salida(v).AddDays(conexion.DiasBorrado) < hoy) motivoBorrar = "caducado";
            else if (destino?.IdSmartlock != cerradura.IdSmartlock)
            {
                motivoBorrar = "piso";
                quedaCodigo = null;
                avisos.Add($"{v.Rotulo} ha cambiado de piso: he borrado su código de la cerradura «{cerradura.Nombre}»; créalo de nuevo con «Crear el código de acceso».");
            }
            else if (string.IsNullOrWhiteSpace(v.CodigoAcceso)) motivoBorrar = "quitado";
            if (motivoBorrar is not null)
            {
                var b = await _nuki.BorrarAsync(token, cerradura.IdSmartlock, auth.Id, cancelacion);
                if (!b.EsCorrecto && b.Errores.All(e => e.Codigo != ClienteNukiHttp.NoEncontrado))
                {
                    avisos.Add($"No he podido borrar en Nuki el código de {v.Rotulo}: {b.Errores[0].Mensaje} Se volverá a intentar en la próxima importación.");
                    continue;
                }
                await Guardar(v, quedaCodigo, null);
                if (motivoBorrar == "caducado") caducados++;
                else borrados++;
                continue;
            }
            if (!EsCodigoNuki(v.CodigoAcceso))
            {
                avisos.Add($"El código {v.CodigoAcceso} de {v.Rotulo} no vale para el teclado de Nuki (6 cifras del 1 al 9, sin empezar por 12): en la cerradura sigue el {auth.Codigo}.");
                continue;
            }
            var (_, _, desdeUtc, hastaUtc) = Ventana(v, conexion.HoraDesde, conexion.HoraHasta);
            var nombre = NombreAutorizacion(v);
            if (auth.Codigo == v.CodigoAcceso && Igual(auth.DesdeUtc, desdeUtc) && Igual(auth.HastaUtc, hastaUtc)) continue;
            var cambio = await _nuki.CambiarCodigoAsync(token, cerradura.IdSmartlock, auth.Id, new CodigoNuki(nombre, v.CodigoAcceso!, desdeUtc, hastaUtc), cancelacion);
            if (!cambio.EsCorrecto)
            {
                avisos.Add($"No he podido cambiar en Nuki el código de {v.Rotulo}: {cambio.Errores[0].Mensaje} Se volverá a intentar en la próxima importación.");
                continue;
            }
            cambiados++;
        }
        var resumen = new ResumenNuki(cambiados, borrados, caducados, encontrados, avisos);
        var ahora = AlSegundo(_reloj.Ahora);
        await _bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync($"UPDATE {Tabla} SET UltimaRevision = ?, ResumenUltimaRevision = ? WHERE IdSociedad = ?", ahora,
                Recortar(resumen.HayCambios || avisos.Count > 0 ? resumen.Texto : "Todo al día.", 255), idSociedad);
            return true;
        });
        return Resultado<ResumenNuki>.Correcto(resumen);

        Task Guardar(VentaPorFacturar v, string? codigo, string? idAutorizacion) =>
            _bd.EjecutarAsync(async s => { await RepositorioVentas.GuardarCodigoNukiAsync(s, v.IdVentaPorFacturar, codigo, idAutorizacion); return true; });
    }

    /// <summary>
    /// Tras importar de Avaibook: pone al día los códigos de Nuki y añade a la información de la importación lo que ha cambiado o por qué no ha podido.
    /// Nunca falla: si Nuki no responde, se vuelve a intentar en la siguiente importación.
    /// </summary>
    public async Task<ResultadoImportacionAvaibook> TrasImportarAsync(string idSociedad, ResultadoImportacionAvaibook importacion, CancellationToken cancelacion = default)
    {
        string? texto;
        try
        {
            var r = await MantenerAsync(idSociedad, cancelacion);
            texto = r.EsCorrecto ? r.Valor.Texto
                : $"No he podido poner al día los códigos de Nuki: {r.Errores[0].Mensaje} {r.Errores[0].AccionCorrectora} Se volverá a intentar en la próxima importación.".Trim();
        }
        catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException or HttpRequestException)
        {
            texto = "No he podido poner al día los códigos de Nuki: " + (ex is ExcepcionDatos d ? d.Error.TextoOperador() : ex.Message) + " Se volverá a intentar en la próxima importación.";
        }
        var informacion = importacion.Informacion.ToList();
        if (texto is not null) informacion.Add(texto);
        // El estado de las cerraduras y la hora de llegada desde el primer uso del código (integraciones/nuki/gestion-cerraduras); nunca rompe la importación.
        if (Cerraduras is { } cerraduras && await cerraduras.TrasImportarAsync(idSociedad, cancelacion) is { } estado) informacion.Add(estado);
        return informacion.Count == importacion.Informacion.Count ? importacion : importacion with { Informacion = informacion };
    }

    private static bool Igual(DateTime? a, DateTime b) => a is DateTime x && Math.Abs((x - b).TotalMinutes) < 1;

    // ---------- comunes ----------

    private static Error SinCliente() => new("Nuki.SinCliente", "Este equipo no puede hablar con Nuki.", null, null,
        "Crea el código en la aplicación de Nuki y apúntalo a mano en la columna «Código» del planning.");

    private static Error NoExiste(int id) => new("Ventas.NoExiste", $"{VentaPorFacturar.RotuloDe(id)} ya no existe.", null, "Otra persona la ha borrado.", "Actualiza la lista de ventas.");

    private static DateTime AlSegundo(DateTime d) => d.AddTicks(-(d.Ticks % TimeSpan.TicksPerSecond));

    private static string? Recortar(string? t, int n) => t is null ? null : t.Length <= n ? t : t[..n];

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
}
