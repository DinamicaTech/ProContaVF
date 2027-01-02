using System.Globalization;
using System.Text.Json;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.WhatsApp;

/// <summary>Estado de un mensaje: los enviados avanzan de Enviado a Entregado y Leido, o pasan a Fallido; los del cliente son Recibido.</summary>
public enum EstadoMensajeWhatsApp { Enviado, Entregado, Leido, Fallido, Recibido }

/// <summary>Un mensaje del historial (tabla MensajesWhatsApp).</summary>
public sealed record MensajeWhatsApp(int Id, int? IdTercero, string Movil, bool Enviado, string Tipo, string? Plantilla, string? Idioma, string Texto,
    string? IdMeta, EstadoMensajeWhatsApp Estado, string? Error, DateTime Fecha, DateTime? FechaEstado, string? Operador)
{
    /// <summary>Reserva a la que está asignado (E3); null si es de un tercero o está sin asignar.</summary>
    public int? IdReserva { get; init; }

    /// <summary>El operador ya lo ha visto (los enviados, siempre).</summary>
    public bool Visto { get; init; } = true;

    /// <summary>Nombre del perfil de WhatsApp del cliente (los recibidos).</summary>
    public string? NombrePerfil { get; init; }

    /// <summary>Fichero adjunto en el bucket del intermediario (los recibidos con documento, imagen, audio o vídeo).</summary>
    public string? Fichero { get; init; }

    /// <summary>Clave del JSON del mensaje recibido en el bucket.</summary>
    public string? ClaveAlmacen { get; init; }

    /// <summary>Origen de un documento enviado (Factura, Contrato, CertificadoEmpadronamiento, Certificado) y su registro (E4).</summary>
    public string? TipoOrigen { get; init; }
    public int? IdOrigen { get; init; }

    /// <summary>PDF enviado, guardado en el gestor documental (E4).</summary>
    public int? IdDocumento { get; init; }
}

/// <summary>Un móvil del tercero con la casilla WhatsApp marcada, ya en el formato de Meta.</summary>
public sealed record MovilWhatsApp(string Movil, string Valor, string? Etiqueta)
{
    public string Descripcion => string.IsNullOrWhiteSpace(Etiqueta) ? Valor : $"{Valor} · {Etiqueta}";
    public override string ToString() => Descripcion;
}

/// <summary>La conexión de la sociedad con lo que necesitan el envío y la recogida de estados (token ya descifrado).</summary>
public sealed record ConexionWhatsApp(string IdSociedad, bool Activa, string? IdNumero, string? IdCuenta, string? Token, string? RegionAws, string? BucketAws)
{
    /// <summary>Firma de los mensajes a huéspedes y clientes (hueco «Firma»); null, el nombre de la sociedad que pone cada proceso.</summary>
    public string? Firma { get; init; }

    /// <summary>Lista para enviar: activa, con número y con token legible.</summary>
    public bool PuedeEnviar => Activa && !string.IsNullOrWhiteSpace(IdNumero) && !string.IsNullOrWhiteSpace(Token);

    /// <summary>Con intermediario instalado en AWS, del que se recogen los estados.</summary>
    public bool TieneIntermediario => !string.IsNullOrWhiteSpace(RegionAws) && !string.IsNullOrWhiteSpace(BucketAws);
}

/// <summary>Credenciales de AWS para leer el bucket del intermediario (las de Integraciones › «AWS»; las da el arranque del programa).</summary>
public sealed record CredencialesAwsWhatsApp(string Region, string ClaveAcceso, string Secreto);

/// <summary>Lectura y escritura de las tablas de WhatsApp (integraciones/whatsapp E2).</summary>
public static class RepositorioWhatsApp
{
    private const string Donde = "Configuración › Parámetros y tablas › Integraciones › «WhatsApp»";

    public static async Task<ConexionWhatsApp?> ConexionAsync(ISesionDatos s, string idSociedad) =>
        await s.ConsultarPrimeroAsync(
            "SELECT IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido, RegionAws, BucketAws, FirmaMensajes FROM ConexionesWhatsApp WHERE IdSociedad = ?",
            f => new ConexionWhatsApp(f.Texto("IdSociedad") ?? idSociedad, f.Logico("Activa"), f.Texto("IdNumeroTelefono"), f.Texto("IdCuentaWhatsApp"),
                SecretoProtegido.Desproteger(f.Texto("TokenProtegido")), f.Texto("RegionAws"), f.Texto("BucketAws")) { Firma = f.Texto("FirmaMensajes")?.Trim() is { Length: > 0 } fm ? fm : null }, idSociedad);

    /// <summary>Por qué no se puede enviar con esta conexión, con qué hacer; null si se puede.</summary>
    public static Error? MotivoSinEnvio(ConexionWhatsApp? c) =>
        c is null || !c.Activa
            ? new Error("WhatsApp.ConexionInactiva", "La sociedad no tiene activa la conexión con WhatsApp.", "WhatsApp", "No hay ficha de WhatsApp o está desactivada.",
                $"Rellénala y marca «Conexión activa» en {Donde}.")
            : string.IsNullOrWhiteSpace(c.IdNumero) || string.IsNullOrWhiteSpace(c.Token)
                ? new Error("WhatsApp.SinToken", "Falta el número o el token de WhatsApp de la sociedad, o el token no se puede leer en este equipo.", "WhatsApp",
                    "El token se guarda cifrado para el usuario de Windows que lo escribió.", $"Escribe otra vez el token en {Donde} y guarda.")
                : null;

    // ---------- plantillas ----------

    /// <summary>Sustituye las plantillas guardadas de la sociedad por las leídas de Meta.</summary>
    public static async Task GuardarPlantillasAsync(ISesionDatos s, string idSociedad, IReadOnlyList<PlantillaWhatsApp> plantillas, DateTime ahora)
    {
        await s.EjecutarAsync("DELETE FROM PlantillasWhatsApp WHERE IdSociedad = ?", idSociedad);
        foreach (var p in plantillas.GroupBy(p => (p.Nombre, p.Idioma)).Select(g => g.First()))
            await s.EjecutarAsync(
                "INSERT INTO PlantillasWhatsApp (IdSociedad, Nombre, Idioma, Categoria, Estado, IdMeta, HuecosConNombre, Componentes, FechaLectura, Motivo) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                idSociedad, Recortar(p.Nombre, 255), Recortar(p.Idioma, 15), Recortar(p.Categoria, 30), Recortar(p.Estado, 30), p.IdMeta, p.HuecosConNombre,
                p.ComponentesJson, ahora, Recortar(p.Motivo, 255));
    }

    public static Task<IReadOnlyList<PlantillaWhatsApp>> PlantillasAsync(ISesionDatos s, string idSociedad) =>
        s.ConsultarAsync("SELECT Nombre, Idioma, Categoria, Estado, IdMeta, HuecosConNombre, Componentes, Motivo FROM PlantillasWhatsApp WHERE IdSociedad = ? ORDER BY Nombre, Idioma",
            f => new PlantillaWhatsApp(f.Texto("Nombre") ?? "", f.Texto("Idioma") ?? "", f.Texto("Categoria") ?? "", f.Texto("Estado") ?? "", f.Texto("IdMeta"),
                f.Texto("Componentes") ?? "[]", f.Logico("HuecosConNombre"), f.Texto("Motivo")), idSociedad);

    public static async Task<DateTime?> UltimaLecturaPlantillasAsync(ISesionDatos s, string idSociedad) =>
        await s.EscalarAsync("SELECT MAX(FechaLectura) FROM PlantillasWhatsApp WHERE IdSociedad = ?", idSociedad) is DateTime d ? d : null;

    // ---------- móviles del tercero ----------

    /// <summary>Móviles activos del tercero con la casilla WhatsApp marcada (los únicos a los que se envía).</summary>
    public static async Task<IReadOnlyList<MovilWhatsApp>> MovilesAsync(ISesionDatos s, int idTercero)
    {
        var filas = await s.ConsultarAsync(
            "SELECT Valor, Etiqueta FROM DatosContacto WHERE IdTercero = ? AND Tipo = 'TELEFONO' AND Activo = True AND WhatsApp = True ORDER BY IdDatoContacto",
            f => (Valor: f.Texto("Valor") ?? "", Etiqueta: f.Texto("Etiqueta")), idTercero);
        return filas.Select(f => ClienteWhatsApp.NormalizarMovil(f.Valor) is { } m ? new MovilWhatsApp(m, f.Valor.Trim(), f.Etiqueta) : null)
            .OfType<MovilWhatsApp>().DistinctBy(m => m.Movil).ToList();
    }

    // ---------- mensajes ----------

    public static async Task<int> InsertarAsync(ISesionDatos s, string idSociedad, MensajeWhatsApp m, IReadOnlyDictionary<string, string>? parametros)
    {
        await s.EjecutarAsync(
            "INSERT INTO MensajesWhatsApp (IdSociedad, IdTercero, Movil, Sentido, Tipo, Plantilla, IdiomaPlantilla, Parametros, Texto, IdMeta, Estado, Error, FechaMensaje, FechaEstado, Operador, " +
            "IdVentaPorFacturar, Visto, FechaVisto, NombrePerfil, ClaveAlmacen, Fichero, TipoOrigen, IdOrigen, IdDocumento) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            idSociedad, m.IdTercero, m.Movil, m.Enviado ? "Enviado" : "Recibido", m.Tipo, m.Plantilla, m.Idioma,
            parametros is null ? null : JsonSerializer.Serialize(parametros), m.Texto, m.IdMeta, m.Estado.ToString(), m.Error, m.Fecha, m.FechaEstado,
            Recortar(m.Operador, 100), m.IdReserva, m.Visto, m.Visto ? m.Fecha : null, Recortar(m.NombrePerfil, 255), Recortar(m.ClaveAlmacen, 255), Recortar(m.Fichero, 255),
            Recortar(m.TipoOrigen, 30), m.IdOrigen, m.IdDocumento);
        return await s.UltimoIdAsync();
    }

    internal const string Columnas =
        "IdMensajeWhatsApp, IdTercero, Movil, Sentido, Tipo, Plantilla, IdiomaPlantilla, Texto, IdMeta, Estado, Error, FechaMensaje, FechaEstado, Operador, " +
        "IdVentaPorFacturar, Visto, NombrePerfil, Fichero, ClaveAlmacen, TipoOrigen, IdOrigen, IdDocumento";

    internal static MensajeWhatsApp Leer(IFilaDatos f) => new(f.Entero("IdMensajeWhatsApp"), f.EnteroNulo("IdTercero"), f.Texto("Movil") ?? "",
        !string.Equals(f.Texto("Sentido"), "Recibido", StringComparison.OrdinalIgnoreCase), f.Texto("Tipo") ?? "", f.Texto("Plantilla"), f.Texto("IdiomaPlantilla"),
        f.Texto("Texto") ?? "", f.Texto("IdMeta"), Enum.TryParse<EstadoMensajeWhatsApp>(f.Texto("Estado"), out var e) ? e : EstadoMensajeWhatsApp.Enviado,
        f.Texto("Error"), f.Fecha("FechaMensaje"), f.FechaNula("FechaEstado"), f.Texto("Operador"))
    {
        IdReserva = f.EnteroNulo("IdVentaPorFacturar"), Visto = f.Logico("Visto"), NombrePerfil = f.Texto("NombrePerfil"), Fichero = f.Texto("Fichero"),
        ClaveAlmacen = f.Texto("ClaveAlmacen"), TipoOrigen = f.Texto("TipoOrigen"), IdOrigen = f.EnteroNulo("IdOrigen"), IdDocumento = f.EnteroNulo("IdDocumento"),
    };

    /// <summary>Mensajes del tercero en la sociedad, del más antiguo al más reciente.</summary>
    public static Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeTerceroAsync(ISesionDatos s, string idSociedad, int idTercero) =>
        s.ConsultarAsync($"SELECT {Columnas} FROM MensajesWhatsApp WHERE IdSociedad = ? AND IdTercero = ? ORDER BY FechaMensaje, IdMensajeWhatsApp", Leer, idSociedad, idTercero);

    public static Task<MensajeWhatsApp?> MensajePorIdMetaAsync(ISesionDatos s, string idSociedad, string idMeta) =>
        s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM MensajesWhatsApp WHERE IdSociedad = ? AND IdMeta = ?", Leer, idSociedad, idMeta);

    /// <summary>Pone el estado nuevo si avanza (Enviado → Entregado → Leido; Fallido manda sobre todos). Devuelve si ha cambiado.</summary>
    public static async Task<bool> ActualizarEstadoAsync(ISesionDatos s, string idSociedad, string idMeta, EstadoMensajeWhatsApp estado, DateTime fecha, string? error)
    {
        if (await MensajePorIdMetaAsync(s, idSociedad, idMeta) is not { Enviado: true } m || !Avanza(m.Estado, estado)) return false;
        await s.EjecutarAsync("UPDATE MensajesWhatsApp SET Estado = ?, FechaEstado = ?, Error = ? WHERE IdMensajeWhatsApp = ?",
            estado.ToString(), fecha, estado == EstadoMensajeWhatsApp.Fallido ? error : m.Error, m.Id);
        return true;
    }

    internal static bool Avanza(EstadoMensajeWhatsApp actual, EstadoMensajeWhatsApp nuevo) =>
        actual != EstadoMensajeWhatsApp.Fallido && (nuevo == EstadoMensajeWhatsApp.Fallido || Rango(nuevo) > Rango(actual));

    private static int Rango(EstadoMensajeWhatsApp e) => e switch
    {
        EstadoMensajeWhatsApp.Enviado => 1, EstadoMensajeWhatsApp.Entregado => 2, EstadoMensajeWhatsApp.Leido => 3, _ => 0,
    };

    internal static string? Recortar(string? texto, int largo) => texto is null ? null : texto.Length <= largo ? texto : texto[..largo];

    public static string Fecha(DateTime d) => d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
