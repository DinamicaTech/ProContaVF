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
    Task<byte[]> DescargarAsync(string bucket, string clave, CancellationToken ct = default);
    Task BorrarAsync(string bucket, IReadOnlyList<string> claves, CancellationToken ct = default);

    /// <summary>Escribe un fichero de texto (JSON) en el bucket: la lista de reservas del aviso de llegadas (E6).</summary>
    Task GuardarAsync(string bucket, string clave, string contenido, CancellationToken ct = default);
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

    public async Task<byte[]> DescargarAsync(string bucket, string clave, CancellationToken ct = default)
    {
        using var s3 = Cliente();
        using var r = await s3.GetObjectAsync(bucket, clave, ct);
        using var copia = new MemoryStream();
        await r.ResponseStream.CopyToAsync(copia, ct);
        return copia.ToArray();
    }

    public async Task GuardarAsync(string bucket, string clave, string contenido, CancellationToken ct = default)
    {
        using var s3 = Cliente();
        await s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = bucket, Key = clave, ContentBody = contenido, ContentType = "application/json", ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
        }, ct);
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
/// Un documento para mandar por WhatsApp en la cabecera de una plantilla (E4): el PDF, el nombre con que lo verá el cliente, de dónde sale y, si ya
/// está en el gestor documental, su documento. Las sugerencias rellenan los huecos de la plantilla que se llamen igual (nombre, numero, importe…).
/// </summary>
public sealed record DocumentoWhatsApp(byte[] Contenido, string NombreFichero, string Descripcion, string TipoOrigen, int? IdOrigen, int? IdDocumento)
{
    public string TipoContenido { get; init; } = "application/pdf";
    public IReadOnlyDictionary<string, string> Sugerencias { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// WhatsApp de la sociedad (integraciones/whatsapp E2): leer las plantillas de Meta, enviar una plantilla a un móvil del tercero y dejar el
/// mensaje en el historial, y recoger del bucket del intermediario los avisos de entregado, leído y fallido.
/// </summary>
public sealed class ServicioWhatsApp(IBaseDatos bd, ClienteWhatsApp cliente, Func<string, Task<CredencialesAwsWhatsApp?>>? credencialesAws = null,
    Func<CredencialesAwsWhatsApp, string, IAlmacenWhatsApp>? almacen = null, Func<DateTime>? reloj = null)
{
    private const string Titulo = "WhatsApp";
    /// <summary>Tamaño máximo de un documento en WhatsApp (100 MB).</summary>
    public const int TamanoMaximoDocumento = 100 * 1024 * 1024;
    public DateTime Ahora => (reloj ?? (() => DateTime.Now))();

    public Task<ConexionWhatsApp?> ConexionAsync(string idSociedad) => bd.EjecutarAsync(s => RepositorioWhatsApp.ConexionAsync(s, idSociedad));

    public Task<IReadOnlyList<PlantillaWhatsApp>> PlantillasAsync(string idSociedad) => bd.EjecutarAsync(s => RepositorioWhatsApp.PlantillasAsync(s, idSociedad));

    public Task<IReadOnlyList<MovilWhatsApp>> MovilesAsync(int idTercero) => bd.EjecutarAsync(s => RepositorioWhatsApp.MovilesAsync(s, idTercero));

    public Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeTerceroAsync(string idSociedad, int idTercero) =>
        bd.EjecutarAsync(s => RepositorioWhatsApp.MensajesDeTerceroAsync(s, idSociedad, idTercero));

    public Task<IReadOnlyList<ConversacionWhatsApp>> ConversacionesAsync(string idSociedad) =>
        bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.ConversacionesAsync(s, idSociedad));

    public Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeMovilAsync(string idSociedad, string movil) =>
        bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.MensajesDeMovilAsync(s, idSociedad, movil));

    public Task<DateTime?> UltimoRecibidoAsync(string idSociedad, string movil) =>
        bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.UltimoRecibidoAsync(s, idSociedad, movil));

    public Task<int> NoVistosAsync(string idSociedad) => bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.NoVistosAsync(s, idSociedad));

    public Task MarcarVistosAsync(string idSociedad, string movil) =>
        bd.EnTransaccionAsync(async s => { await RepositorioRecepcionWhatsApp.MarcarVistosAsync(s, idSociedad, movil, Ahora); return true; });

    /// <summary>Asigna la conversación de un móvil a un tercero o a una reserva (o la deja sin asignar si los dos son null).</summary>
    public Task AsignarAsync(string idSociedad, string movil, int? idTercero, int? idReserva) =>
        bd.EnTransaccionAsync(async s => { await RepositorioRecepcionWhatsApp.AsignarAsync(s, idSociedad, movil, idTercero, idTercero is null ? idReserva : null); return true; });

    /// <summary>Reservas con entrada desde dos meses antes hasta dos meses después de hoy (las que se ofrecen al asignar a mano).</summary>
    public Task<IReadOnlyList<ReservaWhatsApp>> ReservasCercanasAsync(string idSociedad) =>
        bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.ReservasEntreAsync(s, idSociedad, Ahora.Date.AddMonths(-2), Ahora.Date.AddMonths(2)));

    public Task<ReservaWhatsApp?> ReservaAsync(int id) => bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.ReservaAsync(s, id));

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

    /// <summary>La conexión con su cuenta (WABA) lista para gestionar plantillas, o por qué no.</summary>
    private async Task<Resultado<ConexionWhatsApp>> ConexionConCuentaAsync(string idSociedad)
    {
        var c = await ConexionAsync(idSociedad);
        if (RepositorioWhatsApp.MotivoSinEnvio(c) is { } motivo) return Resultado<ConexionWhatsApp>.Fallo(motivo);
        if (string.IsNullOrWhiteSpace(c!.IdCuenta))
            return Resultado<ConexionWhatsApp>.Fallo(new Error("WhatsApp.SinCuenta", "Falta el «Id de la cuenta» de WhatsApp Business: sin él no puedo gestionar las plantillas.", Titulo,
                "Las plantillas son de la cuenta (WABA), no del número.",
                "Copia el «Identificador de la cuenta de WhatsApp Business» de developers.facebook.com › tu app › WhatsApp › Configuración de la API en Configuración › Parámetros y tablas › Integraciones › «WhatsApp»."));
        return Resultado<ConexionWhatsApp>.Correcto(c);
    }

    /// <summary>
    /// Crea en Meta una plantilla en un idioma (integraciones/whatsapp E7b) y vuelve a leer las de Meta para que su estado quede al día.
    /// </summary>
    public async Task<Resultado<PlantillaCreadaMeta>> CrearPlantillaEnMetaAsync(string idSociedad, PlantillaParaMeta plantilla, CancellationToken ct = default)
    {
        var c = await ConexionConCuentaAsync(idSociedad);
        if (!c.EsCorrecto) return Resultado<PlantillaCreadaMeta>.Fallo(c.Errores);
        var r = await cliente.CrearPlantillaAsync(c.Valor.IdCuenta!, c.Valor.Token!, plantilla, ct);
        if (r.EsCorrecto) await ActualizarPlantillasAsync(idSociedad, ct);
        return r;
    }

    /// <summary>Cambia en Meta el texto de una plantilla que ya existe (vuelve a revisión) y vuelve a leer las de Meta.</summary>
    public async Task<Resultado> CambiarPlantillaEnMetaAsync(string idSociedad, string idMeta, PlantillaParaMeta plantilla, CancellationToken ct = default)
    {
        var c = await ConexionConCuentaAsync(idSociedad);
        if (!c.EsCorrecto) return Resultado.Fallo(c.Errores);
        var r = await cliente.CambiarPlantillaAsync(idMeta, c.Valor.Token!, plantilla, ct);
        if (r.EsCorrecto) await ActualizarPlantillasAsync(idSociedad, ct);
        return r;
    }

    /// <summary>Borra en Meta la plantilla de ese nombre (todos sus idiomas) y vuelve a leer las de Meta.</summary>
    public async Task<Resultado> BorrarPlantillaEnMetaAsync(string idSociedad, string nombre, CancellationToken ct = default)
    {
        var c = await ConexionConCuentaAsync(idSociedad);
        if (!c.EsCorrecto) return Resultado.Fallo(c.Errores);
        var r = await cliente.BorrarPlantillaAsync(c.Valor.IdCuenta!, c.Valor.Token!, nombre, ct);
        if (r.EsCorrecto) await ActualizarPlantillasAsync(idSociedad, ct);
        return r;
    }

    /// <summary>
    /// Envía una plantilla aprobada a un móvil y la apunta en el historial, también si Meta la rechaza (queda como Fallido con su motivo, para
    /// que se vea qué se intentó). Antes comprueba que estén todos los huecos.
    /// </summary>
    public async Task<Resultado<MensajeWhatsApp>> EnviarPlantillaAsync(string idSociedad, int? idTercero, string movil, PlantillaWhatsApp plantilla,
        IReadOnlyDictionary<string, string> valores, string operador, CancellationToken ct = default, DocumentoWhatsApp? documento = null,
        string? tipoOrigen = null, int? idOrigen = null, int? idReserva = null)
    {
        var c = await ConexionAsync(idSociedad);
        if (RepositorioWhatsApp.MotivoSinEnvio(c) is { } motivo) return Resultado<MensajeWhatsApp>.Fallo(motivo);
        if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.MovilNoValido", $"«{movil}» no parece un móvil.", Titulo,
                "Para WhatsApp hace falta un móvil con su prefijo de país (+34 si es de España).", "Corrige el número en la ficha del tercero."));
        if (plantilla.MotivoNoEnviablePara(documento is not null) is { } noEnviable)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.PlantillaNoEnviable", $"No se puede enviar «{plantilla.Descripcion}».", Titulo, noEnviable,
                "Elige otra plantilla o revísala en el Administrador de WhatsApp de Meta y pulsa «Leer plantillas de Meta»."));
        if (plantilla.HuecosVacios(valores) is { Count: > 0 } vacios)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.HuecosVacios",
                vacios.Count == 1 ? $"Falta rellenar «{vacios[0].Rotulo}»." : $"Faltan {vacios.Count} huecos por rellenar: {string.Join(", ", vacios.Select(h => $"«{h.Rotulo}»"))}.",
                Titulo, "Meta no acepta una plantilla con huecos vacíos.", "Escribe un valor en cada hueco de la plantilla."));

        if (documento is not null && (documento.Contenido.Length == 0 || documento.Contenido.Length > TamanoMaximoDocumento))
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.DocumentoNoValido",
                documento.Contenido.Length == 0 ? $"«{documento.NombreFichero}» está vacío." : $"«{documento.NombreFichero}» ocupa más de 100 MB.", Titulo,
                "WhatsApp admite documentos de hasta 100 MB.", "Vuelve a generar el documento; si es demasiado grande, mándalo por correo."));

        var texto = plantilla.Componer(valores, documento?.NombreFichero);
        Resultado<string> envio;
        if (documento is null) envio = await cliente.EnviarPlantillaAsync(c!.IdNumero!, c.Token!, destino, plantilla, valores, ct);
        else
        {
            // El PDF se sube primero a Meta (lo guarda 30 días) y la plantilla lo lleva en la cabecera por su identificador.
            var subida = await cliente.SubirFicheroAsync(c!.IdNumero!, c.Token!, documento.Contenido, documento.NombreFichero, documento.TipoContenido, ct);
            envio = subida.EsCorrecto
                ? await cliente.EnviarPlantillaAsync(c.IdNumero!, c.Token!, destino, plantilla, valores, ct, subida.Valor)
                : Resultado<string>.Fallo(subida.Errores);
        }
        var ahora = Ahora;
        var mensaje = new MensajeWhatsApp(0, idTercero, destino, true, "Plantilla", plantilla.Nombre, plantilla.Idioma, texto,
            envio.EsCorrecto ? envio.Valor : null, envio.EsCorrecto ? EstadoMensajeWhatsApp.Enviado : EstadoMensajeWhatsApp.Fallido,
            envio.EsCorrecto ? null : envio.Errores[0].Mensaje, ahora, envio.EsCorrecto ? null : ahora, operador)
        {
            TipoOrigen = tipoOrigen ?? documento?.TipoOrigen, IdOrigen = tipoOrigen is null ? documento?.IdOrigen : idOrigen, IdDocumento = documento?.IdDocumento,
        };
        if (idReserva is not null) mensaje = mensaje with { IdReserva = idReserva };
        else if (idTercero is null)
        {
            // Desde la pantalla de WhatsApp, a un móvil sin tercero: va con la conversación (su reserva o su tercero, si ya está asignada).
            var asignaciones = await bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.AsignacionesAsync(s, idSociedad));
            if (asignaciones.TryGetValue(destino, out var a)) mensaje = mensaje with { IdTercero = a.IdTercero, IdReserva = a.IdTercero is null ? a.IdReserva : null };
        }
        var id = await bd.EnTransaccionAsync(s => RepositorioWhatsApp.InsertarAsync(s, idSociedad, mensaje, valores));
        return envio.EsCorrecto ? Resultado<MensajeWhatsApp>.Correcto(mensaje with { Id = id }) : Resultado<MensajeWhatsApp>.Fallo(envio.Errores);
    }

    /// <summary>Código del error de <see cref="EnviarAvisoAsync"/> cuando el tercero no tiene ningún móvil activo con la casilla WhatsApp.</summary>
    public const string ErrorSinMovil = "WhatsApp.SinMovil";

    /// <summary>
    /// Aviso sin ventana (integraciones/whatsapp E4b): busca la plantilla por su nombre, aprobada y en el idioma del móvil (español si es +34;
    /// si no, inglés), y si no la hay en ese idioma, en el otro; rellena sus huecos numerados en orden ({{1}}, {{2}}…) y la manda al primer móvil
    /// activo con la casilla WhatsApp del tercero. Queda en el historial con su origen, como los documentos.
    /// </summary>
    public async Task<Resultado<MensajeWhatsApp>> EnviarAvisoAsync(string idSociedad, int idTercero, string nombrePlantilla, IReadOnlyList<string> valores,
        string tipoOrigen, int? idOrigen, string operador, DocumentoWhatsApp? documento = null, CancellationToken ct = default)
    {
        var moviles = await MovilesAsync(idTercero);
        if (moviles.Count == 0)
            return Resultado<MensajeWhatsApp>.Fallo(new Error(ErrorSinMovil, "No tiene ningún móvil activo con la casilla WhatsApp.", Titulo,
                "El WhatsApp solo va a los móviles cuyo titular ha aceptado recibirlo.", "Marca la casilla WhatsApp de su móvil en la ficha del tercero, o cambia «Avisos por» a Correo."));
        var movil = moviles[0].Movil;
        var plantilla = await PlantillaParaAsync(idSociedad, nombrePlantilla, movil);
        if (!plantilla.EsCorrecto) return Resultado<MensajeWhatsApp>.Fallo(plantilla.Errores);
        var huecos = ValoresAviso(plantilla.Valor, await ConFirmaAsync(idSociedad, nombrePlantilla, valores));
        var r = await EnviarPlantillaAsync(idSociedad, idTercero, movil, plantilla.Valor, huecos, operador, ct, documento, tipoOrigen, idOrigen);
        return r;
    }

    /// <summary>La plantilla aprobada de ese nombre en el idioma del móvil (por su prefijo) o, si no la hay, en inglés y después en español.</summary>
    public async Task<Resultado<PlantillaWhatsApp>> PlantillaParaAsync(string idSociedad, string nombrePlantilla, string movil)
    {
        var idioma = PlantillaWhatsApp.IdiomaParaMovil(movil);
        var candidatas = (await PlantillasAsync(idSociedad)).Where(p => string.Equals(p.Nombre, nombrePlantilla, StringComparison.OrdinalIgnoreCase)).ToList();
        // El idioma del móvil; si no está aprobada en él, inglés y después español (integraciones/whatsapp E7b).
        var plantilla = candidatas.Where(p => p.Aprobada).OrderBy(p => p.EsDelIdioma(idioma) ? 0 : p.EsDelIdioma("en") ? 1 : p.EsDelIdioma("es") ? 2 : 3).FirstOrDefault();
        return plantilla is not null ? Resultado<PlantillaWhatsApp>.Correcto(plantilla) : Resultado<PlantillaWhatsApp>.Fallo(new Error("WhatsApp.SinPlantilla",
            candidatas.Count == 0 ? $"No está la plantilla «{nombrePlantilla}»." : $"La plantilla «{nombrePlantilla}» no está aprobada por Meta.", Titulo,
            candidatas.Count == 0 ? "Se da de alta en el Administrador de WhatsApp de Meta con ese nombre y el programa la lee con «Leer plantillas de Meta»."
                                  : $"Estado en Meta: {string.Join(", ", candidatas.Select(p => $"{PlantillaWhatsApp.TextoIdioma(p.Idioma)} {PlantillaWhatsApp.TextoEstado(p.Estado)}"))}.",
            "Créala o espera a que Meta la apruebe, pulsa «Leer plantillas de Meta» en la pantalla de WhatsApp y repite el envío."));
    }

    /// <summary>
    /// Manda una plantilla al móvil de una reserva (integraciones/whatsapp E5: enlace de la tasa, código de acceso, saludo) y la deja en la conversación
    /// de esa reserva. Si la plantilla no está guardada, se leen las de Meta una vez.
    /// </summary>
    public async Task<Resultado<MensajeWhatsApp>> EnviarPlantillaAReservaAsync(string idSociedad, int idReserva, string movil, string nombrePlantilla,
        IReadOnlyList<string> valores, string tipoOrigen, string operador, CancellationToken ct = default)
    {
        if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.MovilNoValido", $"«{movil}» no parece un móvil.", Titulo,
                "Para WhatsApp hace falta un móvil con su prefijo de país (+34 si es de España).", "Corrige el móvil de WhatsApp en la ficha de la reserva."));
        var plantilla = await PlantillaParaAsync(idSociedad, nombrePlantilla, destino);
        if (!plantilla.EsCorrecto && plantilla.Errores[0].Codigo == "WhatsApp.SinPlantilla" && (await ActualizarPlantillasAsync(idSociedad, ct)).EsCorrecto)
            plantilla = await PlantillaParaAsync(idSociedad, nombrePlantilla, destino);
        if (!plantilla.EsCorrecto) return Resultado<MensajeWhatsApp>.Fallo(plantilla.Errores);
        return await EnviarPlantillaAsync(idSociedad, null, destino, plantilla.Valor, ValoresAviso(plantilla.Valor, await ConFirmaAsync(idSociedad, nombrePlantilla, valores)),
            operador, ct, null, tipoOrigen, idReserva, idReserva);
    }

    /// <summary>La firma de la ficha de WhatsApp; null si está vacía (firma cada proceso con el nombre de la sociedad).</summary>
    public async Task<string?> FirmaAsync(string idSociedad) => (await ConexionAsync(idSociedad))?.Firma;

    /// <summary>
    /// Los valores de un proceso con la firma de la ficha en el hueco «Firma» de su plantilla (propietario 2027-01-01 13:07): los procesos siguen
    /// poniendo ahí el nombre de la sociedad, que vale si la firma está vacía.
    /// </summary>
    public async Task<IReadOnlyList<string>> ConFirmaAsync(string idSociedad, string nombrePlantilla, IReadOnlyList<string> valores) =>
        CatalogoPlantillasWhatsApp.PosicionFirma(nombrePlantilla) is null ? valores : CatalogoPlantillasWhatsApp.ConFirma(nombrePlantilla, valores, await FirmaAsync(idSociedad));

    /// <summary>
    /// Los mensajes de WhatsApp de una reserva (E5): los asignados a ella y los de su móvil entre un mes antes de la entrada y un mes después de la
    /// salida, del más antiguo al más reciente.
    /// </summary>
    public Task<IReadOnlyList<MensajeWhatsApp>> MensajesDeReservaAsync(string idSociedad, int idReserva, string? movil, DateTime entrada, DateTime salida) =>
        bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.MensajesDeReservaAsync(s, idSociedad, idReserva, ClienteWhatsApp.NormalizarMovil(movil), entrada.AddDays(-31), salida.AddDays(32)));

    /// <summary>Los valores del aviso en los huecos del cuerpo, por su número ({{1}} el primero) o, si tienen nombre, por su orden.</summary>
    public static IReadOnlyDictionary<string, string> ValoresAviso(PlantillaWhatsApp plantilla, IReadOnlyList<string> valores)
    {
        var huecos = new Dictionary<string, string>();
        var cuerpo = plantilla.Huecos.Where(h => h.Parte == ParteHueco.Cuerpo).ToList();
        for (var i = 0; i < cuerpo.Count; i++)
        {
            var n = int.TryParse(cuerpo[i].Nombre, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var k) ? k - 1 : i;
            if (n >= 0 && n < valores.Count) huecos[cuerpo[i].Clave] = valores[n];
        }
        // El botón «Copiar código» de una de Autenticación lleva el mismo código que el cuerpo.
        if (plantilla.EsAutenticacion && valores.Count > 0)
            foreach (var h in plantilla.Huecos.Where(h => h.Parte == ParteHueco.Boton)) huecos[h.Clave] = valores[0];
        return huecos;
    }

    /// <summary>
    /// Recoge del bucket los avisos de estado del número de la sociedad y los aplica a los mensajes enviados. Borra del bucket los que son de
    /// mensajes de esta BD; los demás (de otra copia de la BD o del mensaje de prueba) se dejan y el bucket los borra solo a los 90 días.
    /// </summary>
    public async Task<Resultado<ResultadoEstados>> ActualizarEstadosAsync(string idSociedad, CancellationToken ct = default)
    {
        var (c, s3, sinAlmacen) = await AlmacenAsync(idSociedad, "saber si los WhatsApp han llegado");
        if (sinAlmacen is not null) return Resultado<ResultadoEstados>.Fallo(sinAlmacen);
        if (c is null || s3 is null) return Resultado<ResultadoEstados>.Correcto(new ResultadoEstados(0, 0));
        var bucket = c.BucketAws!;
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
        catch (Exception e) when (ErrorAws(e, "los avisos de entrega") is { } error)
        {
            return Resultado<ResultadoEstados>.Fallo(error);
        }
    }

    /// <summary>
    /// La conexión y el bucket del intermediario. Sin conexión activa con número devuelve (null, null, null): no hay nada que recoger y no es un
    /// error. Sin intermediario o sin claves de AWS, el error que lo explica.
    /// </summary>
    private async Task<(ConexionWhatsApp? Conexion, IAlmacenWhatsApp? Almacen, Error? Error)> AlmacenAsync(string idSociedad, string para)
    {
        var c = await ConexionAsync(idSociedad);
        if (c is null || !c.Activa || string.IsNullOrWhiteSpace(c.IdNumero)) return (null, null, null);
        if (!c.TieneIntermediario)
            return (c, null, new Error("WhatsApp.SinIntermediario", $"No puedo {para}: el intermediario de AWS no está instalado.", Titulo,
                "Los mensajes del cliente y los avisos de entregado y leído los recibe el intermediario.",
                "Instálalo con «Instalar o actualizar en AWS» en Configuración › Parámetros y tablas › Integraciones › «WhatsApp»."));
        if (credencialesAws is null || await credencialesAws(idSociedad) is not { } credenciales)
            return (c, null, new Error("WhatsApp.SinClavesAws", $"No puedo {para}: faltan las claves de AWS de la sociedad.", Titulo,
                "Los mensajes y los avisos están en el bucket del intermediario, en AWS.", "Revisa las claves en Configuración › Parámetros y tablas › Integraciones › «AWS»."));
        return (c, (almacen ?? ((k, r) => new AlmacenWhatsAppS3(k, r)))(credenciales, c.RegionAws!), null);
    }

    private static Error? ErrorAws(Exception e, string que) => e switch
    {
        AmazonServiceException a when a.StatusCode == System.Net.HttpStatusCode.Forbidden || a.ErrorCode is "AccessDenied" =>
            new Error("WhatsApp.BucketNoAccesible", $"No he podido leer {que} del bucket del intermediario.", Titulo, "El usuario de AWS del programa no tiene permiso sobre el bucket.",
                "Añade la política ProContaWhatsApp que se explica en la pestaña «Intermediario en AWS» de la ficha de WhatsApp.", a.Message),
        AmazonServiceException a => new Error("WhatsApp.BucketNoAccesible", $"No he podido leer {que} del bucket del intermediario.", Titulo, "AWS ha devuelto un error.",
            "Vuelve a probar en un momento; si sigue, copia este mensaje para consultarlo.", a.Message),
        HttpRequestException or TaskCanceledException or AmazonClientException =>
            new Error("WhatsApp.SinConexionAws", $"No he podido llegar a AWS para leer {que}.", Titulo, "No hay conexión a internet o AWS no contesta.",
                "Comprueba la conexión y vuelve a pulsar «Actualizar».", e.Message),
        _ => null,
    };

    /// <summary>
    /// Recoge del intermediario los mensajes nuevos del cliente (entrantes/ de los meses desde la última recogida) y los avisos de estado. Cada
    /// mensaje se asigna por el número (<see cref="AsignadorWhatsApp"/>) y nace sin ver. Los mensajes no se borran del bucket, para que otra copia
    /// de la BD también los vea; el bucket los borra solo a los 90 días. No se recoge dos veces el mismo fichero ni el mismo mensaje.
    /// </summary>
    public async Task<Resultado<ResultadoRecogida>> RecogerAsync(string idSociedad, CancellationToken ct = default)
    {
        var (c, s3, sinAlmacen) = await AlmacenAsync(idSociedad, "recoger los WhatsApp recibidos");
        if (sinAlmacen is not null) return Resultado<ResultadoRecogida>.Fallo(sinAlmacen);
        if (c is null || s3 is null) return Resultado<ResultadoRecogida>.Correcto(new ResultadoRecogida(0, 0));
        var bucket = c.BucketAws!;
        var ahora = Ahora;
        try
        {
            var ultima = await bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.UltimaRecogidaAsync(s, idSociedad));
            var desde = (ultima?.AddDays(-2) ?? ahora.AddDays(-90)).Date;
            var ya = await bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.ClavesRecogidasAsync(s, idSociedad, desde.AddDays(-40)));
            var nuevas = new List<(string Clave, MensajeEntrante Mensaje)>();
            for (var mes = new DateTime(desde.Year, desde.Month, 1); mes <= ahora; mes = mes.AddMonths(1))
            {
                var claves = await s3.ListarAsync(bucket, $"entrantes/{c.IdNumero!.Trim()}/{mes:yyyy}/{mes:MM}/", ct);
                foreach (var clave in claves.Where(k => k.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !ya.Contains(k)))
                    if (RepositorioRecepcionWhatsApp.Leer(await s3.LeerAsync(bucket, clave, ct)) is { } m) nuevas.Add((clave, m));
            }
            var insertados = await bd.EnTransaccionAsync(async s =>
            {
                var n = 0;
                if (nuevas.Count > 0)
                {
                    var previas = await RepositorioRecepcionWhatsApp.AsignacionesAsync(s, idSociedad);
                    var telefonos = await RepositorioRecepcionWhatsApp.TelefonosAsync(s);
                    var reservas = await RepositorioRecepcionWhatsApp.ReservasConTelefonoAsync(s, idSociedad);
                    foreach (var (clave, m) in nuevas.OrderBy(x => x.Mensaje.Fecha))
                    {
                        if (await RepositorioWhatsApp.MensajePorIdMetaAsync(s, idSociedad, m.IdMeta) is not null) continue;
                        var (idTercero, idReserva) = AsignadorWhatsApp.Asignar(m.Movil, m.Fecha, previas, telefonos, reservas);
                        await RepositorioWhatsApp.InsertarAsync(s, idSociedad, new MensajeWhatsApp(0, idTercero, m.Movil, false, m.Tipo, null, null, m.Texto, m.IdMeta,
                            EstadoMensajeWhatsApp.Recibido, null, m.Fecha, null, null)
                        { IdReserva = idReserva, Visto = false, NombrePerfil = m.NombrePerfil, Fichero = m.Fichero, ClaveAlmacen = clave }, null);
                        if (idTercero is not null || idReserva is not null) previas[m.Movil] = (idTercero, idReserva);
                        n++;
                    }
                }
                await RepositorioRecepcionWhatsApp.FijarUltimaRecogidaAsync(s, idSociedad, ahora);
                return n;
            });
            var llegadas = await LlegadasAsync(c, s3, ahora, ct);
            var estados = await ActualizarEstadosAsync(idSociedad, ct);
            if (!estados.EsCorrecto) return Resultado<ResultadoRecogida>.Fallo(estados.Errores);
            return Resultado<ResultadoRecogida>.Correcto(new ResultadoRecogida(insertados, estados.Valor.Actualizados) { AvisosLlegada = llegadas });
        }
        catch (Exception e) when (ErrorAws(e, "los WhatsApp recibidos") is { } error)
        {
            return Resultado<ResultadoRecogida>.Fallo(error);
        }
    }

    // Lo último publicado en cada bucket: se vuelve a escribir solo si cambia (una vez al arrancar el programa).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Publicado = new();

    /// <summary>
    /// Aviso de llegadas (E6), en cada recogida: apunta los avisos que ha mandado el intermediario (llegadas/avisos/, que después se borran) y le deja
    /// al día la lista de reservas que vigilar (llegadas/reservas.json), solo si ha cambiado. Devuelve cuántos avisos ha apuntado.
    /// </summary>
    private async Task<int> LlegadasAsync(ConexionWhatsApp c, IAlmacenWhatsApp s3, DateTime ahora, CancellationToken ct)
    {
        var bucket = c.BucketAws!;
        var avisos = new List<(string Clave, AvisoLlegadaEnviado Aviso)>();
        foreach (var clave in (await s3.ListarAsync(bucket, LlegadasWhatsApp.PrefijoAvisos, ct)).Where(k => k.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            if (LlegadasWhatsApp.LeerAviso(await s3.LeerAsync(bucket, clave, ct)) is { } a) avisos.Add((clave, a));
        if (avisos.Count > 0)
        {
            var aplicados = await bd.EnTransaccionAsync(async s =>
            {
                var plantillas = await RepositorioWhatsApp.PlantillasAsync(s, c.IdSociedad);
                var lista = new List<string>();
                foreach (var (clave, a) in avisos.OrderBy(x => x.Aviso.Fecha))
                {
                    // Un aviso de una reserva que no es de esta BD (otra copia con el mismo intermediario) se deja para la otra.
                    if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM VentasPorFacturar WHERE IdVentaPorFacturar = ? AND IdSociedad = ?", a.IdReserva, c.IdSociedad) ?? 0) == 0)
                        continue;
                    var plantilla = plantillas.FirstOrDefault(p => string.Equals(p.Nombre, a.Plantilla, StringComparison.OrdinalIgnoreCase) && p.Idioma == a.Idioma);
                    await LlegadasWhatsApp.AplicarAsync(s, c.IdSociedad, a, plantilla);
                    lista.Add(clave);
                }
                return lista;
            });
            if (aplicados.Count > 0) await s3.BorrarAsync(bucket, aplicados, ct);
            avisos.RemoveAll(x => !aplicados.Contains(x.Clave));
        }
        // Avisos de cerradura (batería baja, sin conexión): al historial de quien los recibe, y se borran del bucket.
        var deCerradura = new List<(string Clave, AvisoCerraduraEnviado Aviso)>();
        foreach (var clave in (await s3.ListarAsync(bucket, LlegadasWhatsApp.PrefijoAvisosCerradura, ct)).Where(k => k.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            if (LlegadasWhatsApp.LeerAvisoCerradura(await s3.LeerAsync(bucket, clave, ct)) is { } a) deCerradura.Add((clave, a));
        if (deCerradura.Count > 0)
        {
            await bd.EnTransaccionAsync(async s =>
            {
                var plantillas = await RepositorioWhatsApp.PlantillasAsync(s, c.IdSociedad);
                foreach (var (_, a) in deCerradura.OrderBy(x => x.Aviso.Fecha))
                    await LlegadasWhatsApp.AplicarAsync(s, c.IdSociedad, a,
                        plantillas.FirstOrDefault(p => string.Equals(p.Nombre, a.Plantilla, StringComparison.OrdinalIgnoreCase) && p.Idioma == a.Idioma));
                return 0;
            });
            await s3.BorrarAsync(bucket, deCerradura.Select(x => x.Clave).ToList(), ct);
        }
        var publicacion = LlegadasWhatsApp.Serializar(await bd.EjecutarAsync(s => LlegadasWhatsApp.PublicacionAsync(s, c.IdSociedad, c.IdNumero, ahora)));
        if (!Publicado.TryGetValue(bucket, out var antes) || antes != publicacion)
        {
            await s3.GuardarAsync(bucket, LlegadasWhatsApp.ClaveReservas, publicacion, ct);
            Publicado[bucket] = publicacion;
        }
        return avisos.Count;
    }

    /// <summary>Olvida lo publicado (pruebas): la siguiente recogida vuelve a escribir la lista.</summary>
    internal static void OlvidarPublicado() => Publicado.Clear();

    /// <summary>Descarga del bucket el fichero adjunto de un mensaje recibido.</summary>
    public async Task<Resultado<byte[]>> DescargarFicheroAsync(string idSociedad, string clave, CancellationToken ct = default)
    {
        var (c, s3, sinAlmacen) = await AlmacenAsync(idSociedad, "abrir el fichero");
        if (sinAlmacen is not null) return Resultado<byte[]>.Fallo(sinAlmacen);
        if (c is null || s3 is null) return Resultado<byte[]>.Fallo(RepositorioWhatsApp.MotivoSinEnvio(c)!);
        try
        {
            return Resultado<byte[]>.Correcto(await s3.DescargarAsync(c.BucketAws!, clave, ct));
        }
        catch (Exception e) when (ErrorAws(e, "el fichero") is { } error)
        {
            return Resultado<byte[]>.Fallo(error.Codigo == "WhatsApp.BucketNoAccesible" && e is AmazonS3Exception { StatusCode: System.Net.HttpStatusCode.NotFound }
                ? new Error("WhatsApp.FicheroBorrado", "El fichero ya no está en el bucket del intermediario.", Titulo,
                    "El intermediario borra los ficheros a los 90 días, o no se pudo descargar de Meta al recibirlo.", "Pide al cliente que te lo vuelva a mandar.")
                : error);
        }
    }

    /// <summary>
    /// Envía un texto libre a un móvil si está abierta la ventana de 24 horas desde el último mensaje del cliente, y lo apunta en el historial
    /// (también si Meta lo rechaza, como fallido). Se asigna como el resto de la conversación.
    /// </summary>
    public async Task<Resultado<MensajeWhatsApp>> EnviarTextoAsync(string idSociedad, string movil, string texto, string operador, CancellationToken ct = default)
    {
        var c = await ConexionAsync(idSociedad);
        if (RepositorioWhatsApp.MotivoSinEnvio(c) is { } motivo) return Resultado<MensajeWhatsApp>.Fallo(motivo);
        texto = (texto ?? "").Trim();
        if (texto.Length == 0)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.TextoVacio", "Escribe el mensaje antes de enviarlo.", Titulo, "El mensaje está vacío.", "Escribe el texto en la caja de abajo."));
        if (texto.Length > 4096)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.TextoLargo", $"El mensaje tiene {texto.Length} caracteres y WhatsApp admite 4096.", Titulo,
                "Meta rechaza los textos de más de 4096 caracteres.", "Acórtalo o pártelo en dos mensajes."));
        var ultimo = await UltimoRecibidoAsync(idSociedad, movil);
        if (Ventana24h.Restante(ultimo, Ahora) is null)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.VentanaCerrada", Ventana24h.Texto(ultimo, Ahora), Titulo,
                "WhatsApp solo deja escribir texto libre hasta 24 horas después del último mensaje del cliente.", "Pulsa «Enviar plantilla…» y elige una plantilla aprobada."));
        var asignacion = await bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.AsignacionesAsync(s, idSociedad));
        asignacion.TryGetValue(movil, out var a);
        var envio = await cliente.EnviarTextoAsync(c!.IdNumero!, c.Token!, movil, texto, ct);
        var ahora = Ahora;
        var mensaje = new MensajeWhatsApp(0, a.IdTercero, movil, true, "Texto", null, null, texto, envio.EsCorrecto ? envio.Valor : null,
            envio.EsCorrecto ? EstadoMensajeWhatsApp.Enviado : EstadoMensajeWhatsApp.Fallido, envio.EsCorrecto ? null : envio.Errores[0].Mensaje, ahora,
            envio.EsCorrecto ? null : ahora, operador) { IdReserva = a.IdTercero is null ? a.IdReserva : null };
        var id = await bd.EnTransaccionAsync(s => RepositorioWhatsApp.InsertarAsync(s, idSociedad, mensaje, null));
        return envio.EsCorrecto ? Resultado<MensajeWhatsApp>.Correcto(mensaje with { Id = id }) : Resultado<MensajeWhatsApp>.Fallo(envio.Errores);
    }

    /// <summary>
    /// Tipo de contenido con que WhatsApp admite un fichero como documento (PDF, Word, Excel, PowerPoint o texto), por su extensión; null si no lo
    /// admite (imágenes, comprimidos…), y entonces hay que mandarlo por correo o pasarlo a PDF.
    /// </summary>
    public static string? TipoDocumentoAdmitido(string nombreFichero) => Path.GetExtension(nombreFichero).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".ppt" => "application/vnd.ms-powerpoint",
        ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ".txt" => "text/plain",
        _ => null,
    };

    /// <summary>
    /// Envía un documento sin plantilla (integraciones/whatsapp E7c) si está abierta la ventana de 24 horas desde el último mensaje del cliente, con
    /// un texto al pie opcional, y lo apunta en el historial con su origen y su documento (también si Meta lo rechaza, como fallido).
    /// </summary>
    public async Task<Resultado<MensajeWhatsApp>> EnviarDocumentoLibreAsync(string idSociedad, int? idTercero, string movil, DocumentoWhatsApp documento, string? pie,
        string operador, CancellationToken ct = default)
    {
        var c = await ConexionAsync(idSociedad);
        if (RepositorioWhatsApp.MotivoSinEnvio(c) is { } motivo) return Resultado<MensajeWhatsApp>.Fallo(motivo);
        if (ClienteWhatsApp.NormalizarMovil(movil) is not { } destino)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.MovilNoValido", $"«{movil}» no parece un móvil.", Titulo,
                "Para WhatsApp hace falta un móvil con su prefijo de país (+34 si es de España).", "Corrige el número en la ficha del tercero."));
        if (documento.Contenido.Length == 0 || documento.Contenido.Length > TamanoMaximoDocumento)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.DocumentoNoValido",
                documento.Contenido.Length == 0 ? $"«{documento.NombreFichero}» está vacío." : $"«{documento.NombreFichero}» ocupa más de 100 MB.", Titulo,
                "WhatsApp admite documentos de hasta 100 MB.", "Si es demasiado grande, mándalo por correo."));
        pie = string.IsNullOrWhiteSpace(pie) ? null : pie.Trim();
        if (pie is { Length: > 1024 })
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.TextoLargo", $"El texto tiene {pie.Length} caracteres y WhatsApp admite 1024 al pie de un documento.", Titulo,
                "Meta rechaza los textos de más de 1024 caracteres junto a un documento.", "Acórtalo o mándalo aparte como texto."));
        var ultimo = await UltimoRecibidoAsync(idSociedad, destino);
        if (Ventana24h.Restante(ultimo, Ahora) is null)
            return Resultado<MensajeWhatsApp>.Fallo(new Error("WhatsApp.VentanaCerrada", Ventana24h.Texto(ultimo, Ahora), Titulo,
                "WhatsApp solo deja mandar un documento sin plantilla hasta 24 horas después del último mensaje del cliente.",
                "Desmarca «Sin plantilla» y elige una plantilla aprobada con cabecera «Documento» (envio_documento)."));
        var subida = await cliente.SubirFicheroAsync(c!.IdNumero!, c.Token!, documento.Contenido, documento.NombreFichero, documento.TipoContenido, ct);
        var envio = subida.EsCorrecto
            ? await cliente.EnviarDocumentoAsync(c.IdNumero!, c.Token!, destino, subida.Valor, pie, ct)
            : Resultado<string>.Fallo(subida.Errores);
        var ahora = Ahora;
        var texto = $"[Documento] {documento.NombreFichero}" + (pie is null ? "" : "\n" + pie);
        var mensaje = new MensajeWhatsApp(0, idTercero, destino, true, "Documento", null, null, texto, envio.EsCorrecto ? envio.Valor : null,
            envio.EsCorrecto ? EstadoMensajeWhatsApp.Enviado : EstadoMensajeWhatsApp.Fallido, envio.EsCorrecto ? null : envio.Errores[0].Mensaje, ahora,
            envio.EsCorrecto ? null : ahora, operador)
        {
            TipoOrigen = documento.TipoOrigen, IdOrigen = documento.IdOrigen, IdDocumento = documento.IdDocumento,
        };
        if (idTercero is null)
        {
            var asignaciones = await bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.AsignacionesAsync(s, idSociedad));
            if (asignaciones.TryGetValue(destino, out var a)) mensaje = mensaje with { IdTercero = a.IdTercero, IdReserva = a.IdTercero is null ? a.IdReserva : null };
        }
        var id = await bd.EnTransaccionAsync(s => RepositorioWhatsApp.InsertarAsync(s, idSociedad, mensaje, null));
        return envio.EsCorrecto ? Resultado<MensajeWhatsApp>.Correcto(mensaje with { Id = id }) : Resultado<MensajeWhatsApp>.Fallo(envio.Errores);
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
