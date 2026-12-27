using System.Globalization;
using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.WhatsApp;

/// <summary>El bucket del intermediario: listar, leer y borrar ficheros (en pruebas, uno en memoria).</summary>
public interface IAlmacenWhatsApp
{
    Task<IReadOnlyList<string>> ListarAsync(string bucket, string prefijo, CancellationToken ct = default);
    Task<string> LeerAsync(string bucket, string clave, CancellationToken ct = default);
    Task BorrarAsync(string bucket, IReadOnlyList<string> claves, CancellationToken ct = default);
}

/// <summary>El bucket de S3 con las claves del usuario de AWS del programa (permisos FicherosWhatsApp y BucketWhatsApp de la política).</summary>
public sealed class AlmacenWhatsAppS3(CredencialesAwsWhatsApp credenciales, string region) : IAlmacenWhatsApp
{
    private AmazonS3Client Cliente() =>
        new(new BasicAWSCredentials(credenciales.ClaveAcceso, credenciales.Secreto), RegionEndpoint.GetBySystemName(region));

    public async Task<IReadOnlyList<string>> ListarAsync(string bucket, string prefijo, CancellationToken ct = default)
    {
        using var s3 = Cliente();
        var claves = new List<string>();
        var peticion = new ListObjectsV2Request { BucketName = bucket, Prefix = prefijo };
        ListObjectsV2Response r;
        do
        {
            r = await s3.ListObjectsV2Async(peticion, ct);
            claves.AddRange((r.S3Objects ?? []).Select(o => o.Key));
            peticion.ContinuationToken = r.NextContinuationToken;
        }
        while (r.IsTruncated == true);
        return claves;
    }

    public async Task<string> LeerAsync(string bucket, string clave, CancellationToken ct = default)
    {
        using var s3 = Cliente();
        using var r = await s3.GetObjectAsync(bucket, clave, ct);
        using var lector = new StreamReader(r.ResponseStream);
        return await lector.ReadToEndAsync(ct);
    }

    public async Task BorrarAsync(string bucket, IReadOnlyList<string> claves, CancellationToken ct = default)
    {
        using var s3 = Cliente();
        foreach (var lote in claves.Chunk(1000))
            await s3.DeleteObjectsAsync(new DeleteObjectsRequest { BucketName = bucket, Objects = lote.Select(k => new KeyVersion { Key = k }).ToList() }, ct);
    }
}

/// <summary>Un aviso de estado de Meta tal como lo guarda el intermediario en estados/.</summary>
internal sealed record AvisoEstado(string IdMeta, EstadoMensajeWhatsApp Estado, DateTime Fecha, string? Error);

/// <summary>Cuánto ha hecho una recogida de estados.</summary>
public sealed record ResultadoEstados(int Leidos, int Actualizados);

/// <summary>
/// WhatsApp de la sociedad (integraciones/whatsapp E2): leer las plantillas de Meta, enviar una plantilla a un móvil del tercero y dejar el
/// mensaje en el historial, y recoger del bucket del intermediario los avisos de entregado, leído y fallido.
/// </summary>
public sealed class ServicioWhatsApp(IBaseDatos bd, ClienteWhatsApp cliente, Func<string, Task<CredencialesAwsWhatsApp?>>? credencialesAws = null,
    Func<CredencialesAwsWhatsApp, string, IAlmacenWhatsApp>? almacen = null, Func<DateTime>? reloj = null)
{
    private const string Titulo = "WhatsApp";
    private DateTime Ahora => (reloj ?? (() => DateTime.Now))();

    public Task<ConexionWhatsApp?> ConexionAsync(string idSociedad) => bd.EjecutarAsync(s => RepositorioWhatsApp.ConexionAsync(s, idSociedad));

    public Task<IReadOnlyList<PlantillaWhatsApp>> PlantillasAsync(string idSociedad) => bd.EjecutarAsync(s => RepositorioWhatsApp.PlantillasAsync(s, idSociedad));

    public Task<IReadOnlyList<MovilWhatsApp>> MovilesAsync(int idTercero) => bd.EjecutarAsync(s => RepositorioWhatsApp.MovilesAsync(s, idTercero));

    public Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeTerceroAsync(string idSociedad, int idTercero) =>
        bd.EjecutarAsync(s => RepositorioWhatsApp.MensajesDeTerceroAsync(s, idSociedad, idTercero));

    /// <summary>Lee de Meta todas las plantillas de la cuenta y sustituye las guardadas. Devuelve cuántas hay aprobadas.</summary>
    public async Task<Resultado<IReadOnlyList<PlantillaWhatsApp>>> ActualizarPlantillasAsync(string idSociedad, CancellationToken ct = default)
    {
        var c = await ConexionAsync(idSociedad);
        if (RepositorioWhatsApp.MotivoSinEnvio(c) is { } motivo) return Resultado<IReadOnlyList<PlantillaWhatsApp>>.Fallo(motivo);
        if (string.IsNullOrWhiteSpace(c!.IdCuenta))
            return Resultado<IReadOnlyList<PlantillaWhatsApp>>.Fallo(new Error("WhatsApp.SinCuenta", "Falta el «Id de la cuenta» de WhatsApp Business: sin él no puedo leer las plantillas.", Titulo,
                "Las plantillas son de la cuenta (WABA), no del número.",
                "Copia el «Identificador de la cuenta de WhatsApp Business» de developers.facebook.com › tu app › WhatsApp › Configuración de la API en Configuración › Parámetros y tablas › Integraciones › «WhatsApp»."));
        var r = await cliente.LeerPlantillasAsync(c.IdCuenta, c.Token!, ct);
        if (!r.EsCorrecto) return r;
        await bd.EnTransaccionAsync(async s => { await RepositorioWhatsApp.GuardarPlantillasAsync(s, idSociedad, r.Valor, Ahora); return true; });
        return r;
    }

    /// <summary>
    /// Envía una plantilla aprobada a un móvil y la apunta en el historial, también si Meta la rechaza (queda como Fallido con su motivo, para
    /// que se vea qué se intentó). Antes comprueba que estén todos los huecos.
    /// </summary>
    public async Task<Resultado<MensajeWhatsApp>> EnviarPlantillaAsync(string idSociedad, int? idTercero, string movil, PlantillaWhatsApp plantilla,
        IReadOnlyDictionary<string, string> valores, string operador, CancellationToken ct = default)
    {
        var c = await ConexionAsync(idSociedad);
        if (RepositorioWhatsApp.MotivoSinEnvio(c) is { } motivo) return Resultado<MensajeWhatsApp>.Fallo(motivo);
        if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.MovilNoValido", $"«{movil}» no parece un móvil.", Titulo,
                "Para WhatsApp hace falta un móvil con su prefijo de país (+34 si es de España).", "Corrige el número en la ficha del tercero."));
        if (plantilla.MotivoNoEnviable is { } noEnviable)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.PlantillaNoEnviable", $"No se puede enviar «{plantilla.Descripcion}».", Titulo, noEnviable,
                "Elige otra plantilla o revísala en el Administrador de WhatsApp de Meta y pulsa «Leer plantillas de Meta»."));
        if (plantilla.HuecosVacios(valores) is { Count: > 0 } vacios)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.HuecosVacios",
                vacios.Count == 1 ? $"Falta rellenar «{vacios[0].Rotulo}»." : $"Faltan {vacios.Count} huecos por rellenar: {string.Join(", ", vacios.Select(h => $"«{h.Rotulo}»"))}.",
                Titulo, "Meta no acepta una plantilla con huecos vacíos.", "Escribe un valor en cada hueco de la plantilla."));

        var texto = plantilla.Componer(valores);
        var envio = await cliente.EnviarPlantillaAsync(c!.IdNumero!, c.Token!, destino, plantilla, valores, ct);
        var ahora = Ahora;
        var mensaje = new MensajeWhatsApp(0, idTercero, destino, true, "Plantilla", plantilla.Nombre, plantilla.Idioma, texto,
            envio.EsCorrecto ? envio.Valor : null, envio.EsCorrecto ? EstadoMensajeWhatsApp.Enviado : EstadoMensajeWhatsApp.Fallido,
            envio.EsCorrecto ? null : envio.Errores[0].Mensaje, ahora, envio.EsCorrecto ? null : ahora, operador);
        var id = await bd.EnTransaccionAsync(s => RepositorioWhatsApp.InsertarAsync(s, idSociedad, mensaje, valores));
        return envio.EsCorrecto ? Resultado<MensajeWhatsApp>.Correcto(mensaje with { Id = id }) : Resultado<MensajeWhatsApp>.Fallo(envio.Errores);
    }

    /// <summary>
    /// Recoge del bucket los avisos de estado del número de la sociedad y los aplica a los mensajes enviados. Borra del bucket los que son de
    /// mensajes de esta BD; los demás (de otra copia de la BD o del mensaje de prueba) se dejan y el bucket los borra solo a los 90 días.
    /// </summary>
    public async Task<Resultado<ResultadoEstados>> ActualizarEstadosAsync(string idSociedad, CancellationToken ct = default)
    {
        var c = await ConexionAsync(idSociedad);
        if (c is null || !c.Activa || string.IsNullOrWhiteSpace(c.IdNumero)) return Resultado<ResultadoEstados>.Correcto(new ResultadoEstados(0, 0));
        if (!c.TieneIntermediario)
            return Resultado<ResultadoEstados>.Fallo(new Error("WhatsApp.SinIntermediario", "No puedo saber si los WhatsApp han llegado: el intermediario de AWS no está instalado.", Titulo,
                "Los avisos de entregado y leído los recibe el intermediario.", "Instálalo con «Instalar o actualizar en AWS» en Configuración › Parámetros y tablas › Integraciones › «WhatsApp»."));
        if (credencialesAws is null || await credencialesAws(idSociedad) is not { } credenciales)
            return Resultado<ResultadoEstados>.Fallo(new Error("WhatsApp.SinClavesAws", "No puedo leer los avisos de entrega: faltan las claves de AWS de la sociedad.", Titulo,
                "Los avisos están en el bucket del intermediario, en AWS.", "Revisa las claves en Configuración › Parámetros y tablas › Integraciones › «AWS»."));
        var bucket = c.BucketAws!;
        var s3 = (almacen ?? ((k, r) => new AlmacenWhatsAppS3(k, r)))(credenciales, c.RegionAws!);
        try
        {
            var claves = await s3.ListarAsync(bucket, $"estados/{c.IdNumero!.Trim()}/", ct);
            var avisos = new List<(string Clave, AvisoEstado Aviso)>();
            foreach (var clave in claves.Where(k => k.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
                if (LeerAviso(await s3.LeerAsync(bucket, clave, ct)) is { } a) avisos.Add((clave, a));
            var actualizados = 0;
            var aplicados = new List<string>();
            await bd.EnTransaccionAsync(async s =>
            {
                foreach (var (clave, a) in avisos.OrderBy(x => x.Aviso.Fecha))
                {
                    if (await RepositorioWhatsApp.MensajePorIdMetaAsync(s, idSociedad, a.IdMeta) is null) continue;
                    aplicados.Add(clave);
                    if (await RepositorioWhatsApp.ActualizarEstadoAsync(s, idSociedad, a.IdMeta, a.Estado, a.Fecha, a.Error)) actualizados++;
                }
                return true;
            });
            if (aplicados.Count > 0) await s3.BorrarAsync(bucket, aplicados, ct);
            return Resultado<ResultadoEstados>.Correcto(new ResultadoEstados(avisos.Count, actualizados));
        }
        catch (AmazonServiceException e)
        {
            var permiso = e.StatusCode == System.Net.HttpStatusCode.Forbidden || e.ErrorCode is "AccessDenied";
            return Resultado<ResultadoEstados>.Fallo(new Error("WhatsApp.BucketNoAccesible", "No he podido leer los avisos de entrega del bucket del intermediario.", Titulo,
                permiso ? "El usuario de AWS del programa no tiene permiso sobre el bucket." : "AWS ha devuelto un error.",
                permiso ? "Añade la política ProContaWhatsApp que se explica en la pestaña «Intermediario en AWS» de la ficha de WhatsApp."
                        : "Vuelve a probar en un momento; si sigue, copia este mensaje para consultarlo.", e.Message));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or AmazonClientException)
        {
            return Resultado<ResultadoEstados>.Fallo(new Error("WhatsApp.SinConexionAws", "No he podido llegar a AWS para leer los avisos de entrega.", Titulo,
                "No hay conexión a internet o AWS no contesta.", "Comprueba la conexión y vuelve a pulsar «Actualizar».", e.Message));
        }
    }

    /// <summary>Lee un aviso de estado guardado por el intermediario ({"status":{"id","status","timestamp","errors"}}); null si no se entiende.</summary>
    internal static AvisoEstado? LeerAviso(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("status", out var st) || st.ValueKind != JsonValueKind.Object) return null;
            var id = st.TryGetProperty("id", out var i) ? i.GetString() : null;
            var estado = (st.TryGetProperty("status", out var e) ? e.GetString() : null)?.ToLowerInvariant() switch
            {
                "sent" => EstadoMensajeWhatsApp.Enviado,
                "delivered" => EstadoMensajeWhatsApp.Entregado,
                "read" => EstadoMensajeWhatsApp.Leido,
                "failed" => EstadoMensajeWhatsApp.Fallido,
                _ => (EstadoMensajeWhatsApp?)null,
            };
            if (string.IsNullOrWhiteSpace(id) || estado is null) return null;
            var fecha = st.TryGetProperty("timestamp", out var t) && long.TryParse(t.ValueKind == JsonValueKind.String ? t.GetString() : t.GetRawText(),
                NumberStyles.None, CultureInfo.InvariantCulture, out var segundos)
                ? DateTimeOffset.FromUnixTimeSeconds(segundos).LocalDateTime : DateTime.Now;
            string? error = null;
            if (st.TryGetProperty("errors", out var errs) && errs.ValueKind == JsonValueKind.Array && errs.GetArrayLength() > 0)
            {
                var x = errs[0];
                var codigo = x.TryGetProperty("code", out var c) ? c.GetRawText() : null;
                var titulo = x.TryGetProperty("title", out var tt) ? tt.GetString() : null;
                var detalle = x.TryGetProperty("error_data", out var d) && d.TryGetProperty("details", out var dd) ? dd.GetString() : null;
                error = $"Meta no ha podido entregarlo{(codigo is null ? "" : $" (error {codigo})")}: {detalle ?? titulo ?? "sin más detalle"}.";
            }
            return new AvisoEstado(id, estado.Value, fecha, error);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
