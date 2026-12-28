using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Amazon;
using Amazon.CloudFormation;
using Amazon.CloudFormation.Model;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using ProConta.Compras.Reconocimiento;
using ProConta.Nucleo.Resultados;
using ProConta.WhatsApp;

namespace ProConta.Compras.Integraciones.WhatsApp;

/// <summary>Lo que necesita la pila del intermediario: los secretos van a la función como variables de entorno desde parámetros NoEcho.</summary>
public sealed record DatosIntermediario(string IdSociedad, string TokenVerificacion, string SecretoApp, string TokenAcceso)
{
    /// <summary>Token de Nuki (entrega 6): con él se instala también el aviso de llegadas; vacío, no.</summary>
    public string? TokenNuki { get; init; }

    /// <summary>Id del número de Meta desde el que se mandan los avisos de llegada.</summary>
    public string? IdNumero { get; init; }
}

/// <summary>Lo instalado: región, pila, bucket y URL pública del webhook.</summary>
public sealed record IntermediarioInstalado(string Region, string Pila, string Bucket, string UrlWebhook)
{
    /// <summary>Se ha instalado también el aviso de llegadas (la función que mira el registro de Nuki cada 2 minutos).</summary>
    public bool AvisoLlegadas { get; init; }
}

/// <summary>Instala, actualiza y desinstala el intermediario de WhatsApp en una cuenta de AWS (sustituible en las pruebas).</summary>
public interface IIntermediarioWhatsApp
{
    Task<Resultado<IntermediarioInstalado>> InstalarAsync(DatosIntermediario datos, CancellationToken ct = default);

    /// <summary>Vacía el bucket y borra la pila. Si la pila no existe, no hace nada.</summary>
    Task<Resultado> DesinstalarAsync(string idSociedad, CancellationToken ct = default);
}

/// <summary>
/// Intermediario de WhatsApp en la cuenta de AWS de la sociedad (integraciones/whatsapp, entrega 1): una pila de CloudFormation por sociedad
/// (proconta-whatsapp-&lt;sociedad&gt;) con un bucket S3 privado, una función Lambda en Python con Function URL pública y su rol mínimo. La plantilla y el
/// código van incrustados en el programa (Integraciones/WhatsApp/Aws). Se instala en dos pasos porque el código de la función se sube al propio bucket
/// de la pila: (1) la pila solo con el bucket, (2) se sube el zip y se actualiza la pila con su clave, que crea la función. Actualizar repite el paso 2.
/// </summary>
public sealed class IntermediarioWhatsAppAws : IIntermediarioWhatsApp
{
    public const string PrefijoPila = "proconta-whatsapp-";
    private const string Titulo = "WhatsApp · intermediario en AWS";
    private const string VerPermisos = "Haz clic en la etiqueta «Región de AWS» de la ficha «WhatsApp» para ver la política de permisos que hay que añadir al usuario de AWS del programa.";
    private static readonly TimeSpan Espera = TimeSpan.FromMinutes(15);
    private readonly string _region;
    private readonly IAmazonCloudFormation _cf;
    private readonly IAmazonS3 _s3;
    private readonly TimeSpan _intervalo;

    public IntermediarioWhatsAppAws(CredencialesOcr credenciales)
        : this(credenciales.Region, new AmazonCloudFormationClient(new BasicAWSCredentials(credenciales.ClaveAcceso, credenciales.Secreto), RegionEndpoint.GetBySystemName(credenciales.Region)),
            new AmazonS3Client(new BasicAWSCredentials(credenciales.ClaveAcceso, credenciales.Secreto), RegionEndpoint.GetBySystemName(credenciales.Region)), TimeSpan.FromSeconds(5))
    {
    }

    internal IntermediarioWhatsAppAws(string region, IAmazonCloudFormation cf, IAmazonS3 s3, TimeSpan intervalo)
    {
        _region = region;
        _cf = cf;
        _s3 = s3;
        _intervalo = intervalo;
    }

    // ------------------------------------------------------------------ piezas puras (probadas sin AWS)

    /// <summary>Nombre de la pila de la sociedad: proconta-whatsapp-&lt;sociedad en minúsculas, solo letras, cifras y guiones&gt;.</summary>
    public static string NombrePila(string idSociedad)
    {
        var limpio = new string(idSociedad.Trim().ToLowerInvariant().Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-').ToArray()).Trim('-');
        return PrefijoPila + (limpio.Length == 0 ? "sociedad" : limpio);
    }

    internal static string Recurso(string nombre)
    {
        using var s = typeof(IntermediarioWhatsAppAws).Assembly.GetManifestResourceStream($"ProConta.Compras.WhatsApp.{nombre}")
                      ?? throw new System.InvalidOperationException($"Falta el recurso incrustado {nombre}.");
        using var lector = new StreamReader(s, System.Text.Encoding.UTF8);
        return lector.ReadToEnd();
    }

    /// <summary>La plantilla de CloudFormation de la pila.</summary>
    public static string Plantilla => Recurso("plantilla.yaml");

    /// <summary>El código de la función Lambda (Python 3.12).</summary>
    public static string CodigoFuncion => Recurso("lambda_function.py");

    /// <summary>El código de la función del aviso de llegadas (entrega 6), en el mismo zip.</summary>
    public static string CodigoLlegadas => Recurso("llegadas.py");

    /// <summary>Zip del código, con fecha fija para que el mismo código dé el mismo zip.</summary>
    internal static byte[] ZipCodigo()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (nombre, codigo) in new[] { ("lambda_function.py", CodigoFuncion), ("llegadas.py", CodigoLlegadas) })
            {
                var entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal);
                entrada.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var w = entrada.Open();
                w.Write(System.Text.Encoding.UTF8.GetBytes(codigo));
            }
        }
        return ms.ToArray();
    }

    /// <summary>Clave del zip en el bucket: cambia con el código, así CloudFormation sabe que hay que actualizar la función.</summary>
    internal static string ClaveCodigo() =>
        $"codigo/whatsapp-{Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(CodigoFuncion + "\n" + CodigoLlegadas)))[..16].ToLowerInvariant()}.zip";

    internal static List<Parameter> Parametros(DatosIntermediario d, string claveCodigo) =>
    [
        new() { ParameterKey = "CodigoClave", ParameterValue = claveCodigo },
        new() { ParameterKey = "TokenVerificacion", ParameterValue = d.TokenVerificacion },
        new() { ParameterKey = "SecretoApp", ParameterValue = d.SecretoApp },
        new() { ParameterKey = "TokenAcceso", ParameterValue = d.TokenAcceso },
        new() { ParameterKey = "VersionGraph", ParameterValue = ClienteWhatsApp.VersionGraph },
        new() { ParameterKey = "TokenNuki", ParameterValue = d.TokenNuki ?? "" },
        new() { ParameterKey = "IdNumero", ParameterValue = d.IdNumero ?? "" },
    ];

    // ------------------------------------------------------------------ instalar y actualizar

    public async Task<Resultado<IntermediarioInstalado>> InstalarAsync(DatosIntermediario datos, CancellationToken ct = default)
    {
        var pila = NombrePila(datos.IdSociedad);
        try
        {
            var actual = await LeerPilaAsync(pila, ct);
            if (actual is not null && actual.StackStatus.Value.EndsWith("_IN_PROGRESS", StringComparison.Ordinal))
                return Resultado<IntermediarioInstalado>.Fallo(new Error("WhatsApp.PilaOcupada", $"La pila {pila} de AWS está a medio cambiar ({actual.StackStatus.Value}).", Titulo,
                    "Hay una instalación o desinstalación en marcha (puede que de otro equipo o de un intento anterior).", "Espera unos minutos y vuelve a pulsar «Instalar o actualizar en AWS»."));
            if (actual is not null && (actual.StackStatus == StackStatus.ROLLBACK_COMPLETE || actual.StackStatus == StackStatus.ROLLBACK_FAILED || actual.StackStatus == StackStatus.DELETE_FAILED))
            {
                // Un primer intento fallido deja la pila sin nada útil: se borra y se empieza de cero.
                var borrada = await BorrarPilaAsync(pila, actual, ct);
                if (!borrada.EsCorrecto) return Resultado<IntermediarioInstalado>.Fallo(borrada.Errores);
                actual = null;
            }

            // Paso 1: la pila solo con el bucket.
            if (actual is null)
            {
                await _cf.CreateStackAsync(new CreateStackRequest
                {
                    StackName = pila,
                    TemplateBody = Plantilla,
                    Parameters = Parametros(datos, ""),
                    Capabilities = ["CAPABILITY_NAMED_IAM"],
                    Tags = [new Amazon.CloudFormation.Model.Tag { Key = "proconta", Value = "whatsapp" }],
                }, ct);
                var creada = await EsperarAsync(pila, StackStatus.CREATE_COMPLETE, "crear", ct);
                if (!creada.EsCorrecto) return Resultado<IntermediarioInstalado>.Fallo(creada.Errores);
                actual = creada.Valor;
            }

            var bucket = Salida(actual, "Bucket");
            if (bucket is null)
                return Resultado<IntermediarioInstalado>.Fallo(new Error("WhatsApp.SinBucket", $"La pila {pila} no dice cuál es su bucket.", Titulo,
                    "La pila no la ha creado esta versión del programa o se ha cambiado a mano.", "Pulsa «Desinstalar de AWS» y vuelve a instalarlo."));

            // Paso 2: subir el código y actualizar la pila, que crea o cambia la función.
            var clave = ClaveCodigo();
            using (var zip = new MemoryStream(ZipCodigo()))
                await _s3.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = clave, InputStream = zip, ContentType = "application/zip" }, ct);
            var cambio = true;
            try
            {
                await _cf.UpdateStackAsync(new UpdateStackRequest
                {
                    StackName = pila,
                    TemplateBody = Plantilla,
                    Parameters = Parametros(datos, clave),
                    Capabilities = ["CAPABILITY_NAMED_IAM"],
                }, ct);
            }
            catch (AmazonCloudFormationException e) when (e.Message.Contains("No updates are to be performed", StringComparison.OrdinalIgnoreCase))
            {
                cambio = false;
            }
            if (cambio)
            {
                var actualizada = await EsperarAsync(pila, StackStatus.UPDATE_COMPLETE, "actualizar", ct);
                if (!actualizada.EsCorrecto) return Resultado<IntermediarioInstalado>.Fallo(actualizada.Errores);
                actual = actualizada.Valor;
            }

            var url = Salida(actual, "UrlWebhook");
            if (url is null)
                return Resultado<IntermediarioInstalado>.Fallo(new Error("WhatsApp.SinUrl", $"La pila {pila} se ha instalado, pero no da la URL del webhook.", Titulo,
                    "La función no se ha creado.", "Vuelve a pulsar «Instalar o actualizar en AWS»; si sigue igual, desinstálalo y vuelve a instalarlo."));
            return Resultado<IntermediarioInstalado>.Correcto(new IntermediarioInstalado(_region, pila, bucket, url) { AvisoLlegadas = Salida(actual, "AvisoLlegadas") is not null });
        }
        catch (AmazonServiceException e)
        {
            return Resultado<IntermediarioInstalado>.Fallo(ErrorDeAws(e, "instalar el intermediario"));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or AmazonClientException)
        {
            return Resultado<IntermediarioInstalado>.Fallo(SinConexion(e, "instalar el intermediario"));
        }
    }

    // ------------------------------------------------------------------ desinstalar

    public async Task<Resultado> DesinstalarAsync(string idSociedad, CancellationToken ct = default)
    {
        var pila = NombrePila(idSociedad);
        try
        {
            var actual = await LeerPilaAsync(pila, ct);
            return actual is null ? Resultado.Correcto() : await BorrarPilaAsync(pila, actual, ct);
        }
        catch (AmazonServiceException e)
        {
            return Resultado.Fallo(ErrorDeAws(e, "desinstalar el intermediario"));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or AmazonClientException)
        {
            return Resultado.Fallo(SinConexion(e, "desinstalar el intermediario"));
        }
    }

    private async Task<Resultado> BorrarPilaAsync(string pila, Stack actual, CancellationToken ct)
    {
        // CloudFormation no borra un bucket con ficheros: se vacía antes.
        if (Salida(actual, "Bucket") is { } bucket) await VaciarBucketAsync(bucket, ct);
        await _cf.DeleteStackAsync(new DeleteStackRequest { StackName = pila }, ct);
        var r = await EsperarAsync(pila, StackStatus.DELETE_COMPLETE, "borrar", ct);
        return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
    }

    private async Task VaciarBucketAsync(string bucket, CancellationToken ct)
    {
        string? siguiente = null;
        do
        {
            ListObjectsV2Response lista;
            try
            {
                lista = await _s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, ContinuationToken = siguiente }, ct);
            }
            catch (AmazonS3Exception e) when (e.ErrorCode == "NoSuchBucket")
            {
                return;
            }
            var claves = (lista.S3Objects ?? []).Select(o => new KeyVersion { Key = o.Key }).ToList();
            if (claves.Count > 0) await _s3.DeleteObjectsAsync(new DeleteObjectsRequest { BucketName = bucket, Objects = claves }, ct);
            siguiente = lista.IsTruncated == true ? lista.NextContinuationToken : null;
        } while (siguiente is not null);
    }

    // ------------------------------------------------------------------ pila

    private async Task<Stack?> LeerPilaAsync(string pila, CancellationToken ct)
    {
        try
        {
            var r = await _cf.DescribeStacksAsync(new DescribeStacksRequest { StackName = pila }, ct);
            return r.Stacks?.FirstOrDefault();
        }
        catch (AmazonCloudFormationException e) when (e.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
    }

    private async Task<Resultado<Stack?>> EsperarAsync(string pila, StackStatus objetivo, string que, CancellationToken ct)
    {
        var limite = DateTime.UtcNow + Espera;
        while (true)
        {
            var actual = await LeerPilaAsync(pila, ct);
            if (actual is null && objetivo == StackStatus.DELETE_COMPLETE) return Resultado<Stack?>.Correcto(null);
            if (actual is not null && actual.StackStatus == objetivo) return Resultado<Stack?>.Correcto(actual);
            if (actual is null || !actual.StackStatus.Value.EndsWith("_IN_PROGRESS", StringComparison.Ordinal))
                return Resultado<Stack?>.Fallo(await ErrorDePilaAsync(pila, actual, que, ct));
            if (DateTime.UtcNow > limite)
                return Resultado<Stack?>.Fallo(new Error("WhatsApp.PilaTarda", $"AWS sigue sin terminar de {que} la pila {pila} tras {Espera.TotalMinutes:0} minutos.", Titulo,
                    "CloudFormation va más lento de lo normal.", "Espera unos minutos y vuelve a pulsar la acción: el programa continuará donde se quedó."));
            await Task.Delay(_intervalo, ct);
        }
    }

    /// <summary>Por qué ha fallado la pila: la primera razón de error de sus eventos, con los permisos que faltan si es eso.</summary>
    private async Task<Error> ErrorDePilaAsync(string pila, Stack? actual, string que, CancellationToken ct)
    {
        var razones = new List<string>();
        try
        {
            var eventos = await _cf.DescribeStackEventsAsync(new DescribeStackEventsRequest { StackName = pila }, ct);
            razones = (eventos.StackEvents ?? [])
                .Where(e => e.ResourceStatus?.Value?.EndsWith("_FAILED", StringComparison.Ordinal) == true && !string.IsNullOrWhiteSpace(e.ResourceStatusReason))
                .OrderBy(e => e.Timestamp)
                .Select(e => $"{e.LogicalResourceId}: {e.ResourceStatusReason}")
                .Distinct().Take(5).ToList();
        }
        catch (AmazonServiceException)
        {
        }
        return ErrorDeRazones(pila, actual?.StackStatus?.Value ?? "desaparecida", que, razones);
    }

    internal static Error ErrorDeRazones(string pila, string estado, string que, IReadOnlyList<string> razones)
    {
        var permisos = razones.Any(EsFaltaDePermiso);
        var detalle = razones.Count == 0 ? "AWS no ha dado la razón." : string.Join(" · ", razones);
        return permisos
            ? new Error("WhatsApp.PermisosAws", $"AWS no ha dejado {que} la pila {pila}: al usuario de AWS del programa le faltan permisos.", Titulo,
                $"Lo que dice AWS: {detalle}", $"Añade al usuario la política de permisos del intermediario de WhatsApp y vuelve a probar. {VerPermisos}", detalle)
            : new Error("WhatsApp.PilaFallida", $"AWS no ha podido {que} la pila {pila} (estado {estado}).", Titulo,
                $"Lo que dice AWS: {detalle}", "Corrige lo que dice AWS y vuelve a pulsar la acción; si no se entiende, copia este mensaje para consultarlo.", detalle);
    }

    internal static bool EsFaltaDePermiso(string texto) =>
        texto.Contains("not authorized", StringComparison.OrdinalIgnoreCase) || texto.Contains("AccessDenied", StringComparison.OrdinalIgnoreCase)
        || texto.Contains("Access Denied", StringComparison.OrdinalIgnoreCase) || texto.Contains("UnauthorizedOperation", StringComparison.OrdinalIgnoreCase);

    internal static Error ErrorDeAws(AmazonServiceException e, string que) => e.ErrorCode switch
    {
        "InvalidClientTokenId" or "SignatureDoesNotMatch" or "UnrecognizedClientException" or "InvalidAccessKeyId" =>
            new Error("WhatsApp.ClavesAws", $"AWS no acepta las claves del programa al {que}.", Titulo,
                "La clave de acceso o la secreta de Integraciones › «AWS» no son correctas o se han desactivado.",
                "Revisa las claves en Parámetros y tablas › Integraciones › «AWS» y pulsa allí «Probar la conexión».", e.Message),
        _ when e.ErrorCode is "AccessDenied" or "AccessDeniedException" || EsFaltaDePermiso(e.Message) =>
            new Error("WhatsApp.PermisosAws", $"AWS no ha dejado {que}: al usuario de AWS del programa le faltan permisos.", Titulo,
                $"Lo que dice AWS: {e.Message}", $"Añade al usuario la política de permisos del intermediario de WhatsApp y vuelve a probar. {VerPermisos}", e.Message),
        _ => new Error("WhatsApp.ErrorAws", $"AWS ha dado un error al {que}: {e.Message}", Titulo, $"Código de AWS: {e.ErrorCode ?? "sin código"}.",
            "Vuelve a probar dentro de un momento; si sigue, copia este mensaje para consultarlo.", e.ToString()),
    };

    private static Error SinConexion(Exception e, string que) =>
        new("WhatsApp.SinConexionAws", $"No he podido llegar a AWS para {que}.", Titulo, "No hay conexión a internet o la región de AWS no es correcta.",
            "Comprueba la conexión y la región en Parámetros y tablas › Integraciones › «AWS», y vuelve a probar.", e.Message);

    private static string? Salida(Stack? pila, string clave) =>
        pila?.Outputs?.FirstOrDefault(o => o.OutputKey == clave)?.OutputValue is { Length: > 0 } v ? v : null;
}
