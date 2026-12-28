using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Parámetros › Integraciones › «Nuki · Conexión» (integraciones/nuki; regla «Integraciones»): el token de Nuki Web (cifrado como los demás secretos), las
/// horas de validez del código, los días tras la salida para borrarlo y el texto del mensaje al huésped. «Probar la conexión» lee las cerraduras de la
/// cuenta y las deja en «Nuki · Cerraduras» para elegir el piso de cada una.
/// </summary>
public sealed class ProveedorConexionNuki(IBaseDatos bd, ServicioNuki nuki) : ProveedorBase, IConEstadoConexion
{
    private const string Tabla = ServicioNuki.Tabla;

    public override string Clave => "conexionnuki";
    public override string Titulo => "Nuki · Conexión";
    public override string Categoria => "Integraciones";
    public override string Finalidad => "Token de Nuki Web con que el programa crea, cambia y borra el código de acceso de cada reserva en la cerradura de su piso.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override IReadOnlyList<string> Sinonimos => ["nuki", "cerradura", "código de acceso", "keypad", "teclado", "smart lock", "token"];
    public override IReadOnlyList<AccionMantenimiento> Acciones =>
        [new("probar", "Probar la conexión", "Pide a Nuki las cerraduras de la cuenta, sin crear ni cambiar ningún código, y las deja en «Nuki · Cerraduras». Guarda antes los cambios.", Modifica: false)];

    /// <summary>De dónde sale el token.</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoConfigurar { get; } =
    [
        new("Token", "Entra en web.nuki.io con la cuenta de las cerraduras › menú API › «Generar token de API», con permisos de cerraduras y de autorizaciones. " +
            "No hace falta ninguna dirección de OAuth2: eso es para aplicaciones de terceros."),
        new("Cerraduras", "Deben estar en Nuki Web, conectadas a internet (wifi o Bridge) y con el Keypad emparejado. «Probar la conexión» las lee; " +
            "después elige el piso de cada una en «Nuki · Cerraduras»."),
        new("Códigos", "El programa elige un código de 6 cifras del 1 al 9, válido de la hora «desde» del día de llegada a la hora «hasta» del de salida, " +
            "y lo borra en Nuki unos días después de la salida."),
    ];

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Activa", "Conexión activa", TipoCampo.Logico) { Ayuda = "Desactivada, el programa no crea, cambia ni borra códigos en Nuki; el código se puede seguir apuntando a mano en el planning." },
        new("Token", "Token", TipoCampo.Secreto) { Longitud = 200, Ancho = "l", Sinonimos = ["clave", "api", "token de api"], Explicacion = ComoConfigurar,
            Ayuda = "El token de Nuki Web › API › «Generar token de API». Se guarda cifrado y no se vuelve a mostrar. Déjalo vacío para conservar el guardado. Haz clic en la etiqueta para ver cómo se saca." },
        new("EstadoToken", "Token guardado") { SoloLectura = true, Ancho = "m", Ayuda = "Dice si hay un token guardado, sin mostrarlo." },
        new("HoraDesde", "Vale desde las") { Obligatorio = true, Longitud = 5, Ancho = "xs", NuevaFila = true, Sinonimos = ["entrada", "check-in", "hora de llegada"],
            Ayuda = "Hora del día de llegada desde la que funciona el código, como 15:00 (hora de Madrid). Vale para los códigos que se creen o cambien después." },
        new("HoraHasta", "Hasta las") { Obligatorio = true, Longitud = 5, Ancho = "xs", Sinonimos = ["salida", "check-out"],
            Ayuda = "Hora del día de salida hasta la que funciona el código, como 12:00 (hora de Madrid)." },
        new("DiasBorrado", "Borrar días después de la salida", TipoCampo.Entero) { Obligatorio = true, Minimo = 0, Maximo = 60, Ancho = "xs", Sinonimos = ["caducados", "borrar"],
            Ayuda = "Cuántos días después de la salida el programa borra el código en Nuki (al importar de Avaibook). En la reserva se queda como histórico." },
        new("TextoMensaje", "Texto del mensaje", TipoCampo.TextoLargo) { Longitud = ServicioWebHuespedes.LongitudMaximaMensaje, Ancho = "f", NuevaFila = true,
            Sinonimos = ["mensaje", "plantilla", "chat"],
            Ayuda = "Mensaje con el código que recibe el huésped en el chat de la reserva. Usa {codigo}, {piso}, {entrada}, {salida}, {horaDesde} y {horaHasta}; si no pones {codigo}, va al final. " +
                    "Vacío: un texto en inglés y en castellano." },
        new("UltimaRevision", "Última puesta al día") { SoloLectura = true, Ancho = "f", NuevaFila = true, Ayuda = "Cuándo se pusieron al día por última vez los códigos en Nuki y qué cambió." },
        new("UltimoCambio", "Último cambio") { SoloLectura = true, Ancho = "f", Ayuda = "Cuándo y quién guardó la conexión por última vez." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("EstadoToken", "Token")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con Nuki";

    public string AccionProbar => "probar";

    public EstadoConexion EstadoGuardado(RegistroMantenimiento r)
    {
        if (!r.Logico("Activa")) return new(NivelConexion.Neutro, "Desactivada", "El programa no toca Nuki mientras «Conexión activa» esté sin marcar; el código se apunta a mano.");
        return r.Texto("EstadoToken") switch
        {
            "No" or null => new(NivelConexion.Neutro, "Sin token", "Pega el token de Nuki Web › API en «Token» y guarda."),
            "Sí" => new(NivelConexion.SinProbar, "Token guardado", "Sin probar desde que se abrió el programa: pulsa «Probar la conexión»."),
            _ => new(NivelConexion.Fallida, "El token no se puede usar", "El token guardado no se puede leer en este equipo: pégalo de nuevo en «Token» y guarda."),
        };
    }

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
        [await LeerAsync(c.Trabajo.IdSociedad) ?? await NuevoAsync(c)];

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["Activa"] = true, ["Token"] = null, ["EstadoToken"] = "No", ["HoraDesde"] = ServicioNuki.Hora(ServicioNuki.HoraDesdePorDefecto),
            ["HoraHasta"] = ServicioNuki.Hora(ServicioNuki.HoraHastaPorDefecto), ["DiasBorrado"] = ServicioNuki.DiasBorradoPorDefecto, ["TextoMensaje"] = null,
            ["UltimaRevision"] = "Nunca", ["UltimoCambio"] = "Nunca",
        }));

    private Task<RegistroMantenimiento?> LeerAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT IdSociedad, Activa, TokenProtegido, HoraDesde, HoraHasta, DiasBorrado, TextoMensaje, UltimaRevision, ResumenUltimaRevision, FechaModificacion, OperadorModificacion FROM {Tabla} WHERE IdSociedad = ?", f =>
            {
                var token = f.Texto("TokenProtegido");
                return new RegistroMantenimiento((f.Texto("IdSociedad") ?? "").Trim(), new Dictionary<string, object?>
                {
                    ["Activa"] = f.Logico("Activa"), ["Token"] = null,
                    ["EstadoToken"] = string.IsNullOrWhiteSpace(token) ? "No" : SecretoProtegido.Desproteger(token) is null ? "No se puede leer: escríbelo de nuevo" : "Sí",
                    ["HoraDesde"] = f.Texto("HoraDesde")?.Trim(), ["HoraHasta"] = f.Texto("HoraHasta")?.Trim(),
                    ["DiasBorrado"] = f.EnteroNulo("DiasBorrado") ?? ServicioNuki.DiasBorradoPorDefecto, ["TextoMensaje"] = f.Texto("TextoMensaje"),
                    ["UltimaRevision"] = f.FechaNula("UltimaRevision") is DateTime u
                        ? $"{u.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {f.Texto("ResumenUltimaRevision")}" : "Nunca",
                    ["UltimoCambio"] = f.FechaNula("FechaModificacion") is DateTime m ? $"{m.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {f.Texto("OperadorModificacion")}" : "Nunca",
                });
            }, idSociedad));

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        if (r.Logico("Activa") && r.Texto("Token") is null && r.Texto("EstadoToken") != "Sí")
            errores.Add(new("Token", "Falta el token de Nuki (o el guardado no se puede leer): genéralo en Nuki Web › API › «Generar token de API» y pégalo aquí."));
        if (r.Texto("Token") is { } t && (t.Trim().Length < 20 || t.Trim().Any(char.IsWhiteSpace)))
            errores.Add(new("Token", "Eso no parece un token de Nuki: es una cadena larga de letras y números sin espacios. Cópialo entero de Nuki Web › API."));
        foreach (var campo in new[] { "HoraDesde", "HoraHasta" })
            if (r.Texto(campo) is { Length: > 0 } h && ServicioNuki.LeerHora(h) is null)
                errores.Add(new(campo, $"«{h}» no es una hora: escríbela como 15:00."));
        if (r.Texto("TextoMensaje") is { Length: > ServicioWebHuespedes.LongitudMaximaMensaje - 100 })
            errores.Add(new("TextoMensaje", $"El mensaje es demasiado largo: no cabría en los {ServicioWebHuespedes.LongitudMaximaMensaje} caracteres de Avaibook. Acórtalo."));
        return errores;
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var token = (r["Token"] as string)?.Trim();
        var desde = ServicioNuki.Hora(ServicioNuki.LeerHora(r.Texto("HoraDesde")) ?? ServicioNuki.HoraDesdePorDefecto);
        var hasta = ServicioNuki.Hora(ServicioNuki.LeerHora(r.Texto("HoraHasta")) ?? ServicioNuki.HoraHastaPorDefecto);
        var ahora = DateTime.Now;
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        await bd.EnTransaccionAsync(async s =>
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", sociedad), CultureInfo.InvariantCulture) > 0;
            if (!existe)
                await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Activa, HoraDesde, HoraHasta, DiasBorrado) VALUES (?, ?, ?, ?, ?)", sociedad, r.Logico("Activa"), desde, hasta,
                    ServicioNuki.DiasBorradoPorDefecto);
            await s.EjecutarAsync($"UPDATE {Tabla} SET Activa = ?, HoraDesde = ?, HoraHasta = ?, DiasBorrado = ?, TextoMensaje = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ?",
                r.Logico("Activa"), desde, hasta, Convert.ToInt32(r["DiasBorrado"] ?? ServicioNuki.DiasBorradoPorDefecto, CultureInfo.InvariantCulture),
                string.IsNullOrWhiteSpace(r.Texto("TextoMensaje")) ? null : r.Texto("TextoMensaje")!.Trim(), ahora, c.Actor.Nombre, sociedad);
            // Con un token nuevo, sustituye al guardado; vacío, se conserva.
            if (!string.IsNullOrEmpty(token))
                await s.EjecutarAsync($"UPDATE {Tabla} SET TokenProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(token), sociedad);
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto((await LeerAsync(sociedad))!);
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        if (accion != "probar") return await base.EjecutarAsync(accion, registro, c);
        var r = await nuki.LeerCerradurasAsync(c.Trabajo.IdSociedad);
        if (!r.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(r.Errores);
        if (r.Valor.Count == 0)
            return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("Nuki acepta el token, pero la cuenta no tiene ninguna cerradura. Comprueba que el token es de la cuenta de las cerraduras de los pisos."));
        var estado = await nuki.EstadoAsync(c.Trabajo.IdSociedad);
        var sinTeclado = r.Valor.Where(x => !x.Teclado).Select(x => x.Nombre).ToList();
        var sinPiso = estado.Cerraduras.Where(x => x.IdActivo is null).Select(x => x.Nombre).ToList();
        var texto = $"Conexión correcta: {Formatos(r.Valor.Count, "cerradura", "cerraduras")} en la cuenta ({string.Join(", ", r.Valor.Select(x => x.Nombre))}).";
        texto += sinTeclado.Count == 0 ? " Todas tienen el Keypad emparejado." : $" Sin Keypad emparejado (no admiten códigos): {string.Join(", ", sinTeclado)}.";
        if (sinPiso.Count > 0) texto += $" Falta elegir el piso de {string.Join(", ", sinPiso)} en {ServicioNuki.DondeCerraduras}.";
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(texto));
    }

    private static string Formatos(int n, string uno, string varios) => n == 1 ? $"1 {uno}" : $"{n} {varios}";
}

/// <summary>
/// Parámetros › Integraciones › «Nuki · Cerraduras» (integraciones/nuki): las cerraduras de la cuenta de Nuki, que lee «Probar la conexión», con el piso
/// (activo) de cada una. Solo se elige el piso: el resto viene de Nuki.
/// </summary>
public sealed class ProveedorCerradurasNuki : ProveedorTablaAccess
{
    private readonly ServicioVentas _ventas;
    private IReadOnlyList<OpcionCampo> _activos = [];

    public ProveedorCerradurasNuki(IBaseDatos bd, ServicioVentas ventas) : base(bd, "cerradurasnuki", "Nuki · Cerraduras", "Integraciones",
        "Cada cerradura de la cuenta de Nuki con el piso (activo) donde está: sus reservas reciben el código en ella.", AmbitoMantenimiento.Sociedad, "cerradura",
        ServicioNuki.TablaCerraduras, "IdCerraduraNuki", ClaveNueva.Autonumerica, [], [])
    {
        _ventas = ventas;
        ColumnaAmbito = "IdSociedad";
        Orden = "NombreNuki";
        Alta = false;
        Alias = ["nuki", "cerradura", "smart lock", "piso", "activo", "código de acceso"];
        Titular = r => r.Texto("NombreNuki") ?? "Cerradura de Nuki";
        Subtitular = r => r.Texto("IdSmartlock");
        AntesDeGuardar = async (s, r, c) =>
            r["IdActivo"] is { } activo && Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {ServicioNuki.TablaCerraduras} WHERE IdSociedad = ? AND IdActivo = ? AND IdCerraduraNuki <> ?",
                c.Trabajo.IdSociedad, Convert.ToInt32(activo, CultureInfo.InvariantCulture), r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) > 0
                ? new Error("Nuki.PisoRepetido", "Ese piso ya tiene otra cerradura de Nuki vinculada.", null, "Cada piso lleva una cerradura: el programa no sabría en cuál crear el código.",
                    "Quita el piso de la otra cerradura antes, o elige otro.")
                : null;
    }

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("NombreNuki", "Nombre en Nuki") { SoloLectura = true, Longitud = 100, Ancho = "l", Ayuda = "Nombre de la cerradura en la aplicación de Nuki. Se cambia allí; «Probar la conexión» lo vuelve a leer." },
        new("IdSmartlock", "Id en Nuki", TipoCampo.Codigo) { SoloLectura = true, Longitud = 20, Ancho = "s", Ayuda = "Número de la cerradura en Nuki (smartlockId)." },
        new("IdActivo", "Piso (activo)", TipoCampo.Lista) { Opciones = _activos, Ancho = "l",
            Ayuda = "Piso donde está la cerradura: las reservas de este activo reciben su código en ella. Sin piso, la cerradura no se usa." },
        new("Teclado", "Keypad emparejado", TipoCampo.Logico) { SoloLectura = true, Ayuda = "Si la cerradura tiene el teclado emparejado, según la última lectura. Sin él no admite códigos." },
        new("FechaLectura", "Leída de Nuki", TipoCampo.Fecha) { SoloLectura = true, Ancho = "s", Ayuda = "Cuándo se leyó de Nuki por última vez." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("NombreNuki", "Nombre en Nuki"), new("IdActivo", "Piso"), new("Teclado", "Keypad", 70)];

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        _activos = [new OpcionCampo(null, "Sin asignar"), .. (await _ventas.ActivosAsync(c.Trabajo.IdSociedad)).Select(a => new OpcionCampo(a.IdActivo, a.Nombre))];
        return await base.ListarAsync(c);
    }
}

/// <summary>Para qué está un tercero en «Nuki · Avisos por WhatsApp». Otras funciones (p. ej. mandar órdenes por WhatsApp) se añaden aquí.</summary>
public static class FuncionesTercerosNuki
{
    public const string AvisoLlegada = "AVISO_LLEGADA";
    public const string AvisoCerradura = "AVISO_CERRADURA";
    /// <summary>Recibe el aviso del cierre de las reservas del día (integraciones/avaibook).</summary>
    public const string AvisoCierre = "AVISO_CIERRE";
    /// <summary>Puede mandar comandos por WhatsApp, como «bloquea» (integraciones/avaibook).</summary>
    public const string Comandos = "COMANDOS";

    public static IReadOnlyList<OpcionCampo> Opciones { get; } =
    [
        new(AvisoLlegada, "Aviso de llegada"),
        new(AvisoCerradura, "Aviso de cerradura"),
        new(AvisoCierre, "Aviso del cierre de reservas"),
        new(Comandos, "Comandos por WhatsApp («bloquea»)"),
    ];
}

/// <summary>
/// «Nuki · Avisos por WhatsApp» (integraciones/whatsapp E6): los terceros a los que se escribe por WhatsApp por lo de Nuki, cada uno con su función.
/// Hoy, quién recibe el aviso de la primera entrada de cada huésped; la tabla y la lista sirven para otras funciones.
/// </summary>
public sealed class ProveedorTercerosWhatsAppNuki : ProveedorTablaAccess
{
    private readonly IBaseDatos _bd;
    private IReadOnlyList<OpcionCampo> _terceros = [];

    public ProveedorTercerosWhatsAppNuki(IBaseDatos bd) : base(bd, "tercerosnukiwhatsapp", "Nuki · Avisos por WhatsApp", "Integraciones",
        "Quién recibe por WhatsApp los avisos de Nuki y del cierre de reservas (por ejemplo, la primera entrada de cada huésped) y quién puede mandar comandos como «bloquea», por su primer móvil activo con la casilla WhatsApp.",
        AmbitoMantenimiento.Sociedad, "destinatario", "NukiTercerosWhatsApp", "IdNukiTerceroWhatsApp", ClaveNueva.Autonumerica, [], [])
    {
        _bd = bd;
        ColumnaAmbito = "IdSociedad";
        Orden = "Funcion, IdTercero";
        Alias = ["nuki", "whatsapp", "aviso de llegada", "llegadas", "primera entrada", "marta", "operadora", "bloquea", "comandos", "cierre de reservas"];
        Titular = r => r["IdTercero"] is { } id ? _terceros.FirstOrDefault(o => Equals(o.Valor, Convert.ToInt32(id, CultureInfo.InvariantCulture)))?.Texto ?? $"Tercero {id}" : "Nuevo destinatario";
        Subtitular = r => FuncionesTercerosNuki.Opciones.FirstOrDefault(o => Equals(o.Valor, r.Texto("Funcion")))?.Texto;
        AntesDeGuardar = async (s, r, c) =>
            r["IdTercero"] is { } tercero && Convert.ToInt32(await s.EscalarAsync(
                "SELECT COUNT(*) FROM NukiTercerosWhatsApp WHERE IdSociedad = ? AND IdTercero = ? AND Funcion = ? AND IdNukiTerceroWhatsApp <> ?",
                c.Trabajo.IdSociedad, Convert.ToInt32(tercero, CultureInfo.InvariantCulture), r.Texto("Funcion") ?? "",
                r.Clave is null ? -1 : Convert.ToInt32(r.Clave, CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture) > 0
                ? new Error("Nuki.DestinatarioRepetido", "Ese tercero ya está con esa función.", null, "Cada tercero recibe cada aviso una vez.", "Elige otro tercero u otra función.")
                : null;
    }

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("IdTercero", "Tercero", TipoCampo.Lista) { Obligatorio = true, Opciones = _terceros, Ancho = "l", EligeTercero = true,
            Ayuda = "A quién se le escribe: a su primer móvil activo con la casilla WhatsApp de su ficha. Sin esa casilla no recibe nada." },
        new("Funcion", "Función", TipoCampo.Lista) { Obligatorio = true, Opciones = FuncionesTercerosNuki.Opciones, Ancho = "m",
            Ayuda = "Aviso de llegada: un WhatsApp (plantilla aviso_llegada) la primera vez que un huésped usa su código de Nuki, a cualquier hora y con el programa cerrado. " +
                    "Aviso de cerradura: un WhatsApp (plantilla aviso_cerradura) cuando una cerradura o su teclado tienen la batería baja o la cerradura lleva más de una hora sin conexión (se mira cada 15 minutos; una vez por incidencia). " +
                    "Aviso del cierre de reservas: un WhatsApp (plantillas cierre_reservas y cierre_reservas_fallo) cuando la automatización «Cerrar las reservas del día» cierra la noche en Avaibook. " +
                    "Comandos por WhatsApp: puede escribir «bloquea» para cerrar en ese momento la noche de hoy en todos los pisos; se le contesta con el resultado. " +
                    "Hace falta el intermediario de AWS instalado con la conexión de Nuki activa (ficha «WhatsApp», «Instalar o actualizar en AWS»)." },
        new("Activo", "Activo", TipoCampo.Logico) { Ayuda = "Desactivado, se conserva pero no se le escribe." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("IdTercero", "Tercero"), new("Funcion", "Función"), new("Activo", "Activo", 70)];

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c)
    {
        await CargarTercerosAsync();
        return await base.ListarAsync(c);
    }

    public override async Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c)
    {
        if (_terceros.Count == 0) await CargarTercerosAsync();
        var r = await base.NuevoAsync(c);
        r["Funcion"] = FuncionesTercerosNuki.AvisoLlegada;
        r["Activo"] = true;
        return r;
    }

    private async Task CargarTercerosAsync() =>
        _terceros = await _bd.EjecutarAsync(s => s.ConsultarAsync("SELECT IdTercero, Nombre FROM Terceros WHERE Activo = True ORDER BY Nombre",
            f => new OpcionCampo(f.Entero("IdTercero"), f.Texto("Nombre")?.Trim() ?? "")));
}
