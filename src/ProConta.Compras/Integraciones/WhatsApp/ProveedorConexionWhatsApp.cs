using System.Globalization;
using System.Security.Cryptography;
using ProConta.Compras.Mantenimiento;
using ProConta.Compras.Reconocimiento;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.WhatsApp;

namespace ProConta.Compras.Integraciones.WhatsApp;

/// <summary>
/// Parámetros › Integraciones › «WhatsApp» (integraciones/whatsapp, entrega 1; regla «Integraciones»): la conexión de la sociedad con la API de WhatsApp
/// Business de Meta (identificador del número y de la cuenta, token permanente y App secret, cifrados como los demás secretos, que nunca vuelven a la
/// pantalla) y el intermediario que recibe el webhook en la cuenta de AWS de la sociedad, instalado desde aquí con la conexión de Integraciones › «AWS».
/// El token de verificación del webhook lo genera el programa y se enseña para pegarlo en Meta junto con la URL.
/// </summary>
public sealed class ProveedorConexionWhatsApp(IBaseDatos bd, ClienteWhatsApp? cliente = null, Func<CredencialesOcr, IIntermediarioWhatsApp>? intermediario = null)
    : ProveedorBase, IConEstadoConexion
{
    internal const string Tabla = "ConexionesWhatsApp";
    private static readonly HttpClient HttpCompartido = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly ClienteWhatsApp _cliente = cliente ?? new ClienteWhatsApp(HttpCompartido);
    private readonly Func<CredencialesOcr, IIntermediarioWhatsApp> _intermediario = intermediario ?? (c => new IntermediarioWhatsAppAws(c));

    public override string Clave => "conexionwhatsapp";
    public override string Titulo => "WhatsApp";
    public override string Categoria => "Integraciones";
    public override string Finalidad => "Número de WhatsApp Business de la empresa en la API de Meta y el intermediario en AWS que recibe sus mensajes. Con él se enviarán avisos y se recibirán documentos.";
    public override AmbitoMantenimiento Ambito => AmbitoMantenimiento.Sociedad;
    public override Cardinalidad Cardinalidad => Cardinalidad.Unico;
    public override bool PermiteAlta => false;
    public override bool PermiteBaja => false;
    public override string NombreRegistro => "conexión";
    public override IReadOnlyList<string> Sinonimos => ["whatsapp", "meta", "facebook", "mensajes", "webhook", "waba", "móvil", "token", "lambda"];

    public override IReadOnlyList<AccionMantenimiento> Acciones =>
    [
        new("probar", "Probar la conexión", "Pregunta a Meta por el número con el token guardado (sin enviar nada) y, si el intermediario está instalado, comprueba que su URL responde a la verificación del webhook. Guarda antes los cambios.", Modifica: false),
        new("enviarprueba", "Enviar mensaje de prueba", "Envía al «Móvil para la prueba» la plantilla hello_world de Meta (en inglés), que toda cuenta tiene aprobada, y dice el id del mensaje o el error de Meta.", Modifica: false),
        new("instalaraws", "Instalar o actualizar en AWS", "Instala en la cuenta de AWS de Integraciones › «AWS» el intermediario que recibe los mensajes (bucket privado, función y su URL), o lo pone al día con los datos de la ficha. Tarda entre 2 y 5 minutos: no cierres el programa hasta que salga el resultado.", ConPropuesta: true),
        new("desinstalaraws", "Desinstalar de AWS", "Borra de AWS el intermediario con su bucket, incluidos los mensajes y ficheros que no se hayan recogido.", ConPropuesta: true),
    ];

    public override IReadOnlyList<GrupoCampos> Grupos =>
    [
        new("meta", "Meta · WhatsApp Business") { Acciones = ["probar", "enviarprueba"], Descripcion = "Los datos de la app de Meta. Haz clic en cada etiqueta para ver de dónde sale." },
        new("webhook", "Webhook · lo que se pega en Meta") { Descripcion = "En developers.facebook.com › tu app › WhatsApp › Configuración › Webhook: «URL de devolución de llamada» y «Token de verificación», y suscribe el campo «messages»." },
        new("aws", "Intermediario en AWS") { Acciones = ["instalaraws", "desinstalaraws"], Descripcion = "Recibe los mensajes de WhatsApp y guarda los ficheros hasta que el programa los recoja. Usa la conexión de Integraciones › «AWS»." },
    ];

    // ------------------------------------------------------------------ explicaciones

    /// <summary>Cómo conseguir cada dato en Meta (lo pidió el propietario el 2026-12-26: «Necesitaré algo de ayuda para crear el app tipo Business»).</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoConfigurarMeta { get; } =
    [
        new("Qué necesitas", "Una cuenta de Meta Business (business.facebook.com) y una cuenta de desarrollador en developers.facebook.com. Para darte de alta como desarrollador " +
            "Meta pide verificar un móvil: si dice que lo añadas en el Centro de cuentas, entra en accountscenter.facebook.com › Datos personales › Información de contacto › " +
            "«Añadir nueva información de contacto» › «Añadir número de móvil», elige la cuenta de Facebook y confirma el código; después vuelve a developers.facebook.com. " +
            "Si el SMS no llega, prueba más tarde o con otro móvil: el de la verificación no tiene que ser el de la empresa."),
        new("1. Crear la app", "developers.facebook.com › «Mis apps» › «Crear app». Como caso de uso elige «Otro» y como tipo «Negocio» (Business); ponle un nombre (por ejemplo ProContaVF) " +
            "y vincúlala a la cuenta de Meta Business de la empresa. En la app, «Añadir producto» › WhatsApp › «Configurar»."),
        new("2. Número y cuenta (Id del número e Id de la cuenta)", "En la app › WhatsApp › Configuración de la API (API Setup). Al principio Meta da un número de prueba; con " +
            "«Añadir número de teléfono» se da de alta el de la empresa. Copia el «Identificador del número de teléfono» (Phone number ID) en «Id del número» y el " +
            "«Identificador de la cuenta de WhatsApp Business» (WhatsApp Business Account ID) en «Id de la cuenta». Son cifras largas, no el número de teléfono."),
        new("3. Usuario del sistema y token permanente (Token)", "El token temporal de Configuración de la API caduca en 24 horas: no lo uses. En business.facebook.com › " +
            "Configuración del negocio › Usuarios › Usuarios del sistema › «Añadir»: nombre (por ejemplo proconta) y rol Administrador. Con el usuario elegido, «Asignar activos»: " +
            "la app (control total) y la cuenta de WhatsApp (control total). Después «Generar nuevo token»: elige la app, caducidad «Nunca» y marca los permisos " +
            "whatsapp_business_messaging y whatsapp_business_management. Copia el token (empieza por EAA) en «Token»: Meta no lo vuelve a enseñar."),
        new("4. App secret (Clave secreta de la app)", "developers.facebook.com › tu app › Configuración de la app › Básica › «Clave secreta de la app» › «Mostrar» (pide la contraseña de Facebook). " +
            "Son 32 letras y cifras. El intermediario la usa para comprobar que cada aviso viene de verdad de Meta."),
        new("5. Webhook", "Guarda la ficha y pulsa «Instalar o actualizar en AWS». Después, en la app › WhatsApp › Configuración › Webhook › «Editar», pega la «URL del webhook» y el " +
            "«Token de verificación» que enseña esta ficha y pulsa «Verificar y guardar». Luego, en «Campos del webhook», suscribe «messages»."),
        new("6. Comprobarlo", "Pulsa «Probar la conexión» (lee el número en Meta y verifica la URL) y «Enviar mensaje de prueba» con tu móvil en «Móvil para la prueba». " +
            "Con el número de prueba de Meta, el móvil de destino tiene que estar antes en la lista «Para» de Configuración de la API."),
    ];

    /// <summary>Política IAM que necesita el usuario de AWS del programa para instalar, actualizar y desinstalar la pila del intermediario.</summary>
    public const string PoliticaIam = """
        {
          "Version": "2012-10-17",
          "Statement": [
            { "Sid": "PilaWhatsApp", "Effect": "Allow",
              "Action": ["cloudformation:CreateStack", "cloudformation:UpdateStack", "cloudformation:DeleteStack", "cloudformation:DescribeStacks", "cloudformation:DescribeStackEvents"],
              "Resource": "arn:aws:cloudformation:*:*:stack/proconta-whatsapp-*/*" },
            { "Sid": "BucketWhatsApp", "Effect": "Allow",
              "Action": ["s3:CreateBucket", "s3:DeleteBucket", "s3:ListBucket", "s3:GetBucketLocation", "s3:GetBucketAcl",
                         "s3:PutBucketPolicy", "s3:GetBucketPolicy", "s3:DeleteBucketPolicy", "s3:PutEncryptionConfiguration", "s3:GetEncryptionConfiguration",
                         "s3:PutBucketPublicAccessBlock", "s3:GetBucketPublicAccessBlock", "s3:PutBucketOwnershipControls", "s3:GetBucketOwnershipControls",
                         "s3:PutLifecycleConfiguration", "s3:GetLifecycleConfiguration", "s3:PutBucketTagging", "s3:GetBucketTagging"],
              "Resource": "arn:aws:s3:::proconta-whatsapp-*" },
            { "Sid": "FicherosWhatsApp", "Effect": "Allow",
              "Action": ["s3:PutObject", "s3:GetObject", "s3:GetObjectVersion", "s3:DeleteObject"],
              "Resource": "arn:aws:s3:::proconta-whatsapp-*/*" },
            { "Sid": "FuncionWhatsApp", "Effect": "Allow",
              "Action": ["lambda:CreateFunction", "lambda:DeleteFunction", "lambda:GetFunction", "lambda:GetFunctionConfiguration", "lambda:UpdateFunctionCode",
                         "lambda:UpdateFunctionConfiguration", "lambda:CreateFunctionUrlConfig", "lambda:UpdateFunctionUrlConfig", "lambda:DeleteFunctionUrlConfig",
                         "lambda:GetFunctionUrlConfig", "lambda:AddPermission", "lambda:RemovePermission", "lambda:GetPolicy", "lambda:TagResource",
                         "lambda:UntagResource", "lambda:ListTags"],
              "Resource": "arn:aws:lambda:*:*:function:proconta-whatsapp-*" },
            { "Sid": "RolWhatsApp", "Effect": "Allow",
              "Action": ["iam:CreateRole", "iam:DeleteRole", "iam:GetRole", "iam:PutRolePolicy", "iam:GetRolePolicy", "iam:DeleteRolePolicy",
                         "iam:ListRolePolicies", "iam:ListAttachedRolePolicies", "iam:TagRole", "iam:UntagRole"],
              "Resource": "arn:aws:iam::*:role/proconta-whatsapp-*" },
            { "Sid": "PasarRolALambda", "Effect": "Allow", "Action": "iam:PassRole",
              "Resource": "arn:aws:iam::*:role/proconta-whatsapp-*",
              "Condition": { "StringEquals": { "iam:PassedToService": "lambda.amazonaws.com" } } },
            { "Sid": "RegistroWhatsApp", "Effect": "Allow",
              "Action": ["logs:CreateLogGroup", "logs:DeleteLogGroup", "logs:PutRetentionPolicy", "logs:DeleteRetentionPolicy", "logs:TagResource", "logs:ListTagsForResource"],
              "Resource": "arn:aws:logs:*:*:log-group:/aws/lambda/proconta-whatsapp-*" },
            { "Sid": "ListarRegistros", "Effect": "Allow", "Action": "logs:DescribeLogGroups", "Resource": "*" },
            { "Sid": "ReglaLlegadas", "Effect": "Allow",
              "Action": ["events:PutRule", "events:DeleteRule", "events:DescribeRule", "events:EnableRule", "events:DisableRule", "events:PutTargets",
                         "events:RemoveTargets", "events:ListTargetsByRule", "events:TagResource", "events:UntagResource", "events:ListTagsForResource"],
              "Resource": "arn:aws:events:*:*:rule/proconta-whatsapp-*" }
          ]
        }
        """;

    /// <summary>Permisos de AWS para el intermediario y qué se instala.</summary>
    public static IReadOnlyList<ApartadoExplicacion> ComoPermisosAws { get; } =
    [
        new("Qué se instala", "En la región de Integraciones › «AWS», una pila de CloudFormation llamada proconta-whatsapp-<sociedad> con: un bucket de S3 privado y cifrado " +
            "(los mensajes que no se recojan se borran a los 90 días), una función Lambda en Python que recibe los avisos de Meta en una URL pública, comprueba su firma con " +
            "el App secret y guarda cada mensaje y su fichero en el bucket, y un rol que solo puede escribir en ese bucket y en su registro. Si la conexión de Nuki está " +
            "activa, también el aviso de llegadas: otra función que una regla de EventBridge lanza cada 2 minutos, mira el registro de Nuki y avisa por WhatsApp de la " +
            "primera entrada de cada huésped (también con el programa cerrado). El coste con pocos mensajes al mes es de céntimos (normalmente dentro de la capa gratuita de AWS)."),
        // Como política administrada, no insertada: pasa del límite de 2.048 caracteres de las insertadas de un usuario (propietario 2027-01-01 12:10).
        new("Permisos que hay que añadir", "El usuario de AWS del programa (el de Integraciones › «AWS», que ya puede usar Textract) necesita además esta política. " +
            "Créala como política administrada, no como «política insertada» (esa no admite más de 2.048 caracteres y esta es más larga):\n" +
            "1. console.aws.amazon.com › IAM › Políticas › «Crear política» › pestaña JSON: borra lo que haya y pega la política (botón «Copiar la política» de aquí abajo).\n" +
            "2. «Siguiente», nombre ProContaWhatsApp, «Crear política».\n" +
            "3. IAM › Usuarios › el usuario del programa › «Agregar permisos» › «Adjuntar políticas directamente», busca ProContaWhatsApp, márcala, «Siguiente» y «Agregar permisos».\n" +
            "Solo deja tocar recursos cuyo nombre empieza por proconta-whatsapp-.\n" + PoliticaIam)
        { Copiable = PoliticaIam, TextoCopiar = "Copiar la política" },
        new("Si falta algún permiso", "El aviso de error dice qué acción ha rechazado AWS (por ejemplo «not authorized to perform: iam:CreateRole»). Comprueba que la " +
            "política está entera y vuelve a pulsar «Instalar o actualizar en AWS»: el programa sigue donde se quedó."),
        new("Cuándo actualizar", "Vuelve a pulsar «Instalar o actualizar en AWS» si cambias el token o el App secret, el token de Nuki, o tras instalar una versión " +
            "nueva del programa: el intermediario guarda su propia copia de esos datos."),
    ];

    // ------------------------------------------------------------------ ficha

    public override IReadOnlyList<CampoMantenimiento> Campos =>
    [
        new("Activa", "Conexión activa", TipoCampo.Logico) { Grupo = "meta", Ayuda = "Desactivada, el programa no envía ni recoge nada por WhatsApp." },
        new("IdNumeroTelefono", "Id del número", TipoCampo.Codigo) { Grupo = "meta", Longitud = 30, Ancho = "m", NuevaFila = true, Explicacion = ComoConfigurarMeta,
            Sinonimos = ["phone number id", "identificador del número"],
            Ayuda = "El «Identificador del número de teléfono» (Phone number ID) de developers.facebook.com › tu app › WhatsApp › Configuración de la API. Son cifras, no el número. Haz clic en la etiqueta para ver los pasos." },
        new("IdCuentaWhatsApp", "Id de la cuenta", TipoCampo.Codigo) { Grupo = "meta", Longitud = 30, Ancho = "m", Explicacion = ComoConfigurarMeta, Sinonimos = ["waba", "business account id"],
            Ayuda = "El «Identificador de la cuenta de WhatsApp Business» (WABA ID), en el mismo sitio. Hará falta para las plantillas de los avisos." },
        new("Token", "Token", TipoCampo.Secreto) { Grupo = "meta", Longitud = 1000, Ancho = "l", NuevaFila = true, Explicacion = ComoConfigurarMeta, Sinonimos = ["access token", "usuario del sistema"],
            Ayuda = "Token permanente del usuario del sistema de Meta, con whatsapp_business_messaging y whatsapp_business_management. Se guarda cifrado y no se vuelve a mostrar; vacío, se conserva el guardado. Haz clic en la etiqueta para ver cómo se saca." },
        new("EstadoToken", "Token guardado") { Grupo = "meta", SoloLectura = true, Ancho = "s", Ayuda = "Dice si hay un token guardado, sin mostrarlo." },
        new("SecretoApp", "Clave secreta de la app", TipoCampo.Secreto) { Grupo = "meta", Longitud = 100, Ancho = "l", NuevaFila = true, Explicacion = ComoConfigurarMeta, Sinonimos = ["app secret"],
            Ayuda = "La «Clave secreta de la app» de developers.facebook.com › tu app › Configuración de la app › Básica. El intermediario la usa para comprobar que los avisos vienen de Meta. Se guarda cifrada; vacía, se conserva la guardada." },
        new("EstadoSecretoApp", "Clave secreta guardada") { Grupo = "meta", SoloLectura = true, Ancho = "s", Ayuda = "Dice si hay una clave secreta de la app guardada, sin mostrarla." },
        new("NumeroVisible", "Número") { Grupo = "meta", SoloLectura = true, Ancho = "m", NuevaFila = true, Ayuda = "El número de teléfono según Meta; lo rellena «Probar la conexión»." },
        new("NombreVisible", "Nombre en WhatsApp") { Grupo = "meta", SoloLectura = true, Ancho = "l", Ayuda = "El nombre verificado del número en WhatsApp; lo rellena «Probar la conexión»." },
        new("MovilPrueba", "Móvil para la prueba", TipoCampo.Codigo) { Grupo = "meta", Longitud = 20, Ancho = "m", NuevaFila = true, Sinonimos = ["prueba", "hello world"],
            Ayuda = "Móvil al que «Enviar mensaje de prueba» manda la plantilla hello_world, con prefijo de país (+34 630 000 000). Nueve cifras sin prefijo se toman de España." },
        // La firma de los WhatsApp a huéspedes y clientes (propietario 2027-01-01 13:07: «querría firmar con 'Marta'»).
        new("FirmaMensajes", "Firma de los mensajes") { Grupo = "meta", Longitud = 100, Ancho = "l", NuevaFila = true, Sinonimos = ["firma", "empresa", "saludo"],
            Ayuda = "Cómo acaban los WhatsApp a huéspedes y clientes («Un saludo, Marta.»): va en el hueco «Firma» de las plantillas. Vacía, firman con el nombre de la sociedad." },
        new("UrlWebhook", "URL del webhook") { Grupo = "webhook", SoloLectura = true, Ancho = "f",
            Ayuda = "Dirección pública del intermediario de AWS. Cópiala en Meta: tu app › WhatsApp › Configuración › Webhook › «URL de devolución de llamada». Sale al instalar el intermediario." },
        new("TokenVerificacion", "Token de verificación") { Grupo = "webhook", SoloLectura = true, Ancho = "l", NuevaFila = true,
            Ayuda = "Lo genera el programa al guardar la ficha. Cópialo en Meta junto a la URL del webhook, en «Token de verificación»." },
        new("RegionAws", "Región de AWS") { Grupo = "aws", SoloLectura = true, Ancho = "s", Explicacion = ComoPermisosAws,
            Ayuda = "Región donde está instalado el intermediario (la de Integraciones › «AWS»). Haz clic en la etiqueta para ver qué se instala y la política de permisos de AWS." },
        new("NombrePilaAws", "Pila de CloudFormation") { Grupo = "aws", SoloLectura = true, Ancho = "m", Explicacion = ComoPermisosAws, Ayuda = "Nombre de la pila del intermediario en AWS." },
        new("BucketAws", "Bucket de S3") { Grupo = "aws", SoloLectura = true, Ancho = "l", Ayuda = "Bucket privado donde el intermediario deja los mensajes y ficheros recibidos." },
        new("FechaInstalacion", "Instalado el") { Grupo = "aws", SoloLectura = true, Ancho = "m", Ayuda = "Cuándo se instaló o actualizó por última vez el intermediario." },
        new("UltimoCambio", "Último cambio") { SoloLectura = true, Ancho = "f", NuevaFila = true, Ayuda = "Cuándo y quién guardó la conexión por última vez." },
    ];

    public override IReadOnlyList<ColumnaLista> Columnas => [new("NumeroVisible", "Número")];

    public override string TituloRegistro(RegistroMantenimiento r) => "Conexión con WhatsApp";

    public string AccionProbar => "probar";

    public EstadoConexion EstadoGuardado(RegistroMantenimiento r)
    {
        const string sinProbar = "Sin probar desde que se abrió el programa: pulsa «Probar la conexión».";
        if (!r.Logico("Activa")) return new(NivelConexion.Neutro, "Desactivada", "El programa no envía ni recoge nada por WhatsApp mientras «Conexión activa» esté sin marcar.");
        if (r.Texto("IdNumeroTelefono") is null || r.Texto("EstadoToken") is "No" or null)
            return new(NivelConexion.Neutro, "Sin datos de Meta", "Escribe el «Id del número» y el «Token» de la app de Meta y guarda (haz clic en sus etiquetas para ver de dónde salen).");
        if (r.Texto("EstadoToken") != "Sí")
            return new(NivelConexion.Fallida, "El token no se puede usar", "El token guardado no se puede leer en este equipo: pégalo de nuevo en «Token» y guarda.");
        if (r.Texto("EstadoSecretoApp") is { } s && s != "Sí" && s != "No")
            return new(NivelConexion.Fallida, "La clave secreta de la app no se puede usar", "La clave guardada no se puede leer en este equipo: pégala de nuevo en «Clave secreta de la app» y guarda.");
        var numero = r.Texto("NumeroVisible") ?? $"id {r.Texto("IdNumeroTelefono")}";
        var aws = r.Texto("UrlWebhook") is null ? "intermediario sin instalar" : $"intermediario en AWS ({r.Texto("RegionAws")})";
        return new(NivelConexion.SinProbar, "Datos guardados", $"Número {numero} · {aws}. {sinProbar}");
    }

    public override async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento c) =>
        [await LeerAsync(c.Trabajo.IdSociedad) ?? await NuevoAsync(c)];

    public override Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento c) =>
        Task.FromResult(new RegistroMantenimiento(null, new Dictionary<string, object?>
        {
            ["Activa"] = true, ["IdNumeroTelefono"] = null, ["IdCuentaWhatsApp"] = null, ["Token"] = null, ["EstadoToken"] = "No", ["SecretoApp"] = null,
            ["EstadoSecretoApp"] = "No", ["NumeroVisible"] = null, ["NombreVisible"] = null, ["MovilPrueba"] = null, ["FirmaMensajes"] = null, ["UrlWebhook"] = null,
            ["TokenVerificacion"] = "Se genera al guardar", ["RegionAws"] = null, ["NombrePilaAws"] = null, ["BucketAws"] = null, ["FechaInstalacion"] = "Sin instalar",
            ["UltimoCambio"] = "Nunca",
        }));

    private sealed record Fila(string IdSociedad, bool Activa, string? IdNumero, string? IdCuenta, string? NumeroVisible, string? NombreVisible, string? Token,
        string? SecretoApp, string? TokenVerificacion, string? MovilPrueba, string? Region, string? Pila, string? Bucket, string? Url, DateTime? FechaInstalacion,
        DateTime? FechaModificacion, string? Operador, string? Firma);

    private Task<Fila?> LeerFilaAsync(string idSociedad) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, NumeroVisible, NombreVisible, TokenProtegido, SecretoAppProtegido, TokenVerificacionProtegido, " +
            $"MovilPrueba, RegionAws, NombrePilaAws, BucketAws, UrlWebhook, FechaInstalacion, FechaModificacion, OperadorModificacion, FirmaMensajes FROM {Tabla} WHERE IdSociedad = ?",
            f => new Fila((f.Texto("IdSociedad") ?? "").Trim(), f.Logico("Activa"), f.Texto("IdNumeroTelefono"), f.Texto("IdCuentaWhatsApp"), f.Texto("NumeroVisible"),
                f.Texto("NombreVisible"), f.Texto("TokenProtegido"), f.Texto("SecretoAppProtegido"), f.Texto("TokenVerificacionProtegido"), f.Texto("MovilPrueba"),
                f.Texto("RegionAws"), f.Texto("NombrePilaAws"), f.Texto("BucketAws"), f.Texto("UrlWebhook"), f.FechaNula("FechaInstalacion"), f.FechaNula("FechaModificacion"),
                f.Texto("OperadorModificacion"), f.Texto("FirmaMensajes")), idSociedad));

    private static string EstadoSecreto(string? protegido, string noLegible) =>
        string.IsNullOrWhiteSpace(protegido) ? "No" : SecretoProtegido.Desproteger(protegido) is null ? noLegible : "Sí";

    private static string Fecha(DateTime d) => d.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    private async Task<RegistroMantenimiento?> LeerAsync(string idSociedad) =>
        await LeerFilaAsync(idSociedad) is not { } f ? null : new RegistroMantenimiento(f.IdSociedad, new Dictionary<string, object?>
        {
            ["Activa"] = f.Activa, ["IdNumeroTelefono"] = f.IdNumero, ["IdCuentaWhatsApp"] = f.IdCuenta, ["Token"] = null,
            ["EstadoToken"] = EstadoSecreto(f.Token, "No se puede leer: escríbelo de nuevo"), ["SecretoApp"] = null,
            ["EstadoSecretoApp"] = EstadoSecreto(f.SecretoApp, "No se puede leer: escríbela de nuevo"),
            ["NumeroVisible"] = f.NumeroVisible, ["NombreVisible"] = f.NombreVisible, ["MovilPrueba"] = f.MovilPrueba, ["FirmaMensajes"] = f.Firma, ["UrlWebhook"] = f.Url,
            ["TokenVerificacion"] = SecretoProtegido.Desproteger(f.TokenVerificacion) ?? "Se genera al guardar",
            ["RegionAws"] = f.Region, ["NombrePilaAws"] = f.Pila, ["BucketAws"] = f.Bucket,
            ["FechaInstalacion"] = f.FechaInstalacion is { } fi ? Fecha(fi) : "Sin instalar",
            ["UltimoCambio"] = f.FechaModificacion is { } m ? $"{Fecha(m)} · {f.Operador}" : "Nunca",
        });

    public override IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento r)
    {
        var errores = ValidacionGenerica.Validar(Campos, r).ToList();
        var id = r.Texto("IdNumeroTelefono")?.Trim();
        if (r.Logico("Activa") && id is null)
            errores.Add(new("IdNumeroTelefono", "Falta el «Id del número»: cópialo de developers.facebook.com › tu app › WhatsApp › Configuración de la API (haz clic en la etiqueta para ver cómo)."));
        if (id is not null && !EsIdentificadorMeta(id))
            errores.Add(new("IdNumeroTelefono", "El «Id del número» son solo cifras (el Phone number ID de Meta, de unas 15), no el número de teléfono con prefijo ni espacios."));
        if (r.Texto("IdCuentaWhatsApp")?.Trim() is { } cuenta && !EsIdentificadorMeta(cuenta))
            errores.Add(new("IdCuentaWhatsApp", "El «Id de la cuenta» son solo cifras (el WhatsApp Business Account ID de Meta)."));
        if (r.Logico("Activa") && r.Texto("Token") is null && r.Texto("EstadoToken") != "Sí")
            errores.Add(new("Token", "Falta el token de Meta (o el guardado no se puede leer): genera el token permanente del usuario del sistema y pégalo aquí (haz clic en la etiqueta para ver cómo)."));
        if (r.Texto("Token")?.Trim() is { } t && (t.Length < 40 || t.Any(char.IsWhiteSpace)))
            errores.Add(new("Token", "Eso no parece un token de Meta: es una cadena larga (unos 200 caracteres) que empieza por EAA, sin espacios. Cópialo entero al generarlo."));
        if (r.Texto("SecretoApp")?.Trim() is { } sa && (sa.Length < 16 || sa.Any(char.IsWhiteSpace)))
            errores.Add(new("SecretoApp", "Eso no parece la clave secreta de la app: son 32 letras y cifras, sin espacios (Configuración de la app › Básica › «Mostrar»)."));
        if (r.Texto("MovilPrueba") is { } movil && ClienteWhatsApp.NormalizarMovil(movil) is null)
            errores.Add(new("MovilPrueba", $"«{movil}» no es un móvil: escríbelo con su prefijo de país, como +34 630 000 000."));
        return errores;
    }

    internal static bool EsIdentificadorMeta(string texto) => texto.Length is >= 5 and <= 30 && texto.All(char.IsAsciiDigit);

    /// <summary>Token de verificación del webhook: 32 caracteres aleatorios que se pueden pegar sin problemas en Meta.</summary>
    internal static string NuevoTokenVerificacion()
    {
        const string letras = "abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return string.Create(32, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = letras[RandomNumberGenerator.GetInt32(letras.Length)];
        });
    }

    public override async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento r, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        var token = r.Texto("Token")?.Trim();
        var secreto = r.Texto("SecretoApp")?.Trim();
        var movil = r.Texto("MovilPrueba") is { } m ? "+" + ClienteWhatsApp.NormalizarMovil(m) : null;
        var ahora = DateTime.Now;
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        await bd.EnTransaccionAsync(async s =>
        {
            var verificacion = await s.ConsultarPrimeroAsync($"SELECT TokenVerificacionProtegido FROM {Tabla} WHERE IdSociedad = ?", f => f.Texto("TokenVerificacionProtegido") ?? "", sociedad);
            if (verificacion is null)
                await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Activa) VALUES (?, ?)", sociedad, r.Logico("Activa"));
            await s.EjecutarAsync($"UPDATE {Tabla} SET Activa = ?, IdNumeroTelefono = ?, IdCuentaWhatsApp = ?, MovilPrueba = ?, FirmaMensajes = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdSociedad = ?",
                r.Logico("Activa"), r.Texto("IdNumeroTelefono")?.Trim(), r.Texto("IdCuentaWhatsApp")?.Trim(), movil, r.Texto("FirmaMensajes")?.Trim() is { Length: > 0 } firma ? firma : null,
                ahora, c.Actor.Nombre, sociedad);
            // El token de verificación se genera una vez (o si el guardado ya no se puede leer) y se conserva.
            if (SecretoProtegido.Desproteger(verificacion) is null)
                await s.EjecutarAsync($"UPDATE {Tabla} SET TokenVerificacionProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(NuevoTokenVerificacion()), sociedad);
            // Con un secreto nuevo, sustituye al guardado; vacío, se conserva. Un número nuevo deja de valer lo leído del anterior.
            if (!string.IsNullOrEmpty(token))
                await s.EjecutarAsync($"UPDATE {Tabla} SET TokenProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(token), sociedad);
            if (!string.IsNullOrEmpty(secreto))
                await s.EjecutarAsync($"UPDATE {Tabla} SET SecretoAppProtegido = ? WHERE IdSociedad = ?", SecretoProtegido.Proteger(secreto), sociedad);
            await s.EjecutarAsync($"UPDATE {Tabla} SET NumeroVisible = Null, NombreVisible = Null WHERE IdSociedad = ? AND (IdNumeroTelefono Is Null OR IdNumeroTelefono <> ?)",
                sociedad, r.Texto("IdNumeroTelefono")?.Trim() ?? "");
            return true;
        });
        return Resultado<RegistroMantenimiento>.Correcto((await LeerAsync(sociedad))!);
    }

    // ------------------------------------------------------------------ acciones

    private static Error Falta(string que, string hacer) => new("WhatsApp.FaltanDatos", que, "WhatsApp", null, hacer);

    /// <summary>Los datos guardados que pide una acción, descifrados; el error dice qué falta y dónde ponerlo.</summary>
    private async Task<Resultado<(Fila Fila, string Token)>> DatosMetaAsync(string sociedad)
    {
        var f = await LeerFilaAsync(sociedad);
        if (f is null || f.IdNumero is null)
            return Resultado<(Fila, string)>.Fallo(Falta("Aún no hay datos de Meta guardados.", "Escribe el «Id del número» y el «Token», y guarda la ficha antes de probar."));
        if (!f.Activa)
            return Resultado<(Fila, string)>.Fallo(Falta("La conexión con WhatsApp está desactivada.", "Marca «Conexión activa» y guarda."));
        if (SecretoProtegido.Desproteger(f.Token) is not { Length: > 0 } token)
            return Resultado<(Fila, string)>.Fallo(Falta("No hay token de Meta guardado o no se puede leer en este equipo.", "Pega el token en «Token» y guarda (haz clic en la etiqueta para ver cómo se saca)."));
        return Resultado<(Fila, string)>.Correcto((f, token));
    }

    public override async Task<Resultado<ResultadoAccion>> ProponerAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c)
    {
        var sociedad = c.Trabajo.IdSociedad;
        if (accion == "desinstalaraws")
        {
            var f = await LeerFilaAsync(sociedad);
            if (f?.Pila is null)
                return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("El intermediario no está instalado en AWS: no hay nada que desinstalar.") { NadaQueHacer = true });
            return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(
                $"Voy a borrar de AWS ({f.Region}) la pila {f.Pila} con su función, su URL y el bucket {f.Bucket}, incluidos los mensajes y ficheros que no se hayan recogido. " +
                "Meta dejará de poder entregar mensajes hasta que se vuelva a instalar (con otra URL, que habrá que pegar de nuevo en Meta).",
                Detalle: ["No se puede deshacer: lo que haya en el bucket se pierde."]));
        }
        if (accion != "instalaraws") return await base.ProponerAsync(accion, registro, c);

        var preparado = await PrepararInstalacionAsync(sociedad);
        if (!preparado.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(preparado.Errores);
        var (_, credenciales, fila) = preparado.Valor;
        var pila = IntermediarioWhatsAppAws.NombrePila(sociedad);
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(
            fila.Pila is null
                ? $"Voy a instalar el intermediario de WhatsApp en tu cuenta de AWS, región {credenciales.Region}: la pila {pila} con un bucket privado, una función con URL pública y su rol. Tarda unos minutos."
                : $"Voy a poner al día el intermediario de AWS (pila {pila}, región {credenciales.Region}) con el token, la clave secreta y el token de verificación de la ficha, y con el código de esta versión del programa.",
            Detalle:
            [
                "Usa las claves de Integraciones › «AWS»: su usuario necesita la política ProContaWhatsApp (haz clic en la etiqueta «Región de AWS» para verla).",
                "El coste con pocos mensajes es de céntimos al mes.",
                "Al acabar, pega en Meta la URL del webhook y el token de verificación que enseña la ficha.",
            ]));
    }

    private async Task<Resultado<(DatosIntermediario Datos, CredencialesOcr Credenciales, Fila Fila)>> PrepararInstalacionAsync(string sociedad)
    {
        var meta = await DatosMetaAsync(sociedad);
        if (!meta.EsCorrecto) return Resultado<(DatosIntermediario, CredencialesOcr, Fila)>.Fallo(meta.Errores);
        var (f, token) = meta.Valor;
        if (SecretoProtegido.Desproteger(f.SecretoApp) is not { Length: > 0 } secreto)
            return Resultado<(DatosIntermediario, CredencialesOcr, Fila)>.Fallo(Falta("Falta la clave secreta de la app de Meta (App secret), o la guardada no se puede leer.",
                "Cópiala de developers.facebook.com › tu app › Configuración de la app › Básica, pégala en «Clave secreta de la app» y guarda: el intermediario la necesita para comprobar los avisos de Meta."));
        if (SecretoProtegido.Desproteger(f.TokenVerificacion) is not { Length: > 0 } verificacion)
            return Resultado<(DatosIntermediario, CredencialesOcr, Fila)>.Fallo(Falta("Aún no hay token de verificación del webhook.", "Guarda la ficha: el programa lo genera al guardar."));
        var (credenciales, motivo) = await bd.EjecutarAsync(s => ProveedorConexionAws.CredencialesAsync(s, sociedad));
        if (motivo is not null)
            return Resultado<(DatosIntermediario, CredencialesOcr, Fila)>.Fallo(new Error("WhatsApp.ClavesAws", $"No puedo usar las claves de AWS: {motivo}.", "WhatsApp", null,
                "Corrígelas en Parámetros y tablas › Integraciones › «AWS» y guarda."));
        if (credenciales is null)
            return Resultado<(DatosIntermediario, CredencialesOcr, Fila)>.Fallo(new Error("WhatsApp.SinClavesAws", "No hay claves de AWS guardadas para esta empresa.", "WhatsApp",
                "El intermediario se instala en la cuenta de AWS de la empresa con las claves de Integraciones › «AWS» (el perfil de AWS del equipo no vale para esto).",
                "Escribe la región y las claves en Parámetros y tablas › Integraciones › «AWS», añade al usuario la política ProContaWhatsApp (etiqueta «Región de AWS» de esta ficha) y vuelve aquí."));
        // Aviso de llegadas (E6): con la conexión de Nuki activa, el intermediario lleva también su token para mirar el registro de las cerraduras.
        var tokenNuki = await bd.EjecutarAsync(s => TokenNukiAsync(s, sociedad));
        return Resultado<(DatosIntermediario, CredencialesOcr, Fila)>.Correcto((new DatosIntermediario(sociedad, verificacion, secreto, token)
            { TokenNuki = tokenNuki, IdNumero = f.IdNumero?.Trim() }, credenciales, f));
    }

    /// <summary>El token de Nuki de la sociedad, si la conexión está activa y se puede leer en este equipo; si no, null (sin aviso de llegadas).</summary>
    internal static async Task<string?> TokenNukiAsync(ISesionDatos s, string sociedad)
    {
        if (!s.LeerEsquema().ExisteTabla("ConexionesNuki")) return null;
        var fila = await s.ConsultarPrimeroAsync("SELECT Activa, TokenProtegido FROM ConexionesNuki WHERE IdSociedad = ?",
            r => (Activa: r.Logico("Activa"), Token: r.Texto("TokenProtegido")), sociedad);
        return fila.Activa && SecretoProtegido.Desproteger(fila.Token) is { Length: > 0 } t ? t : null;
    }

    public override async Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento c) => accion switch
    {
        "probar" => await ProbarAsync(c.Trabajo.IdSociedad),
        "enviarprueba" => await EnviarPruebaAsync(c.Trabajo.IdSociedad, registro.Texto("MovilPrueba")),
        "instalaraws" => await InstalarAsync(c.Trabajo.IdSociedad),
        "desinstalaraws" => await DesinstalarAsync(c.Trabajo.IdSociedad),
        _ => await base.EjecutarAsync(accion, registro, c),
    };

    private async Task<Resultado<ResultadoAccion>> ProbarAsync(string sociedad)
    {
        var meta = await DatosMetaAsync(sociedad);
        if (!meta.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(meta.Errores);
        var (f, token) = meta.Valor;
        var numero = await _cliente.LeerNumeroAsync(f.IdNumero!, token);
        if (!numero.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(numero.Errores);
        var n = numero.Valor;
        await bd.EjecutarAsync(s => s.EjecutarAsync($"UPDATE {Tabla} SET NumeroVisible = ?, NombreVisible = ? WHERE IdSociedad = ?",
            Recortar(n.NumeroVisible, 30), Recortar(n.NombreVerificado, 100), sociedad));
        var texto = $"Conexión correcta con Meta: número {n.NumeroVisible}{(n.NombreVerificado is null ? "" : $" («{n.NombreVerificado}»)")}" +
                    $"{(n.Calidad is null ? "" : $", calidad {TextoCalidad(n.Calidad)}")}.";
        if (f.Url is null) return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(texto + " El intermediario de AWS aún no está instalado: sin él no se reciben mensajes."));
        var verificacion = SecretoProtegido.Desproteger(f.TokenVerificacion) ?? "";
        var webhook = await _cliente.VerificarWebhookAsync(f.Url, verificacion);
        if (!webhook.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(webhook.Errores.Select(e => e with { Mensaje = $"{texto} Pero: {e.Mensaje}" }));
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(texto + " El intermediario de AWS responde a la verificación del webhook."));
    }

    internal static string TextoCalidad(string calidad) => calidad.ToUpperInvariant() switch
    {
        "GREEN" => "alta",
        "YELLOW" => "media",
        "RED" => "baja",
        _ => calidad,
    };

    private static string? Recortar(string? texto, int longitud) => texto is null ? null : texto.Length <= longitud ? texto : texto[..longitud];

    private async Task<Resultado<ResultadoAccion>> EnviarPruebaAsync(string sociedad, string? movilEscrito)
    {
        var meta = await DatosMetaAsync(sociedad);
        if (!meta.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(meta.Errores);
        var (f, token) = meta.Valor;
        var movil = ClienteWhatsApp.NormalizarMovil(movilEscrito ?? f.MovilPrueba);
        if (movil is null)
            return Resultado<ResultadoAccion>.Fallo(Falta(movilEscrito is null && f.MovilPrueba is null ? "Falta el móvil al que enviar la prueba." : $"«{movilEscrito ?? f.MovilPrueba}» no es un móvil.",
                "Escribe en «Móvil para la prueba» un móvil con prefijo de país (+34 630 000 000) y vuelve a pulsar «Enviar mensaje de prueba»."));
        var r = await _cliente.EnviarPlantillaPruebaAsync(f.IdNumero!, token, movil);
        return r.EsCorrecto
            ? Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"Mensaje de prueba enviado a +{movil} (plantilla hello_world, en inglés). Id del mensaje en Meta: {r.Valor}. " +
                "Debería llegar en unos segundos; si no llega, comprueba que ese móvil tiene WhatsApp."))
            : Resultado<ResultadoAccion>.Fallo(r.Errores);
    }

    private async Task<Resultado<ResultadoAccion>> InstalarAsync(string sociedad)
    {
        var preparado = await PrepararInstalacionAsync(sociedad);
        if (!preparado.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(preparado.Errores);
        var (datos, credenciales, _) = preparado.Valor;
        var r = await _intermediario(credenciales).InstalarAsync(datos);
        if (!r.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(r.Errores);
        var i = r.Valor;
        var ahora = DateTime.Now;
        ahora = ahora.AddTicks(-(ahora.Ticks % TimeSpan.TicksPerSecond));
        await bd.EjecutarAsync(s => s.EjecutarAsync($"UPDATE {Tabla} SET RegionAws = ?, NombrePilaAws = ?, BucketAws = ?, UrlWebhook = ?, FechaInstalacion = ? WHERE IdSociedad = ?",
            i.Region, i.Pila, Recortar(i.Bucket, 63), Recortar(i.UrlWebhook, 255), ahora, sociedad));
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion(
            $"Intermediario instalado en AWS ({i.Region}). Ahora, en developers.facebook.com › tu app › WhatsApp › Configuración › Webhook › «Editar», pega estos dos datos " +
            "(también están en la ficha), pulsa «Verificar y guardar» y suscribe el campo «messages».",
            Detalle:
            [
                $"URL de devolución de llamada: {i.UrlWebhook}", $"Token de verificación: {datos.TokenVerificacion}",
                i.AvisoLlegadas
                    ? "Aviso de llegadas instalado: cada 2 minutos mira el registro de Nuki y avisa por WhatsApp (plantilla aviso_llegada) a los terceros de Integraciones › Nuki › «Avisos por WhatsApp»."
                    : "Sin aviso de llegadas: hace falta la conexión de Nuki activa (Integraciones › «Nuki · Conexión»); después vuelve a pulsar «Instalar o actualizar en AWS».",
            ]));
    }

    private async Task<Resultado<ResultadoAccion>> DesinstalarAsync(string sociedad)
    {
        var f = await LeerFilaAsync(sociedad);
        if (f?.Pila is null) return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion("El intermediario no estaba instalado."));
        var (credenciales, motivo) = await bd.EjecutarAsync(s => ProveedorConexionAws.CredencialesAsync(s, sociedad));
        if (credenciales is null)
            return Resultado<ResultadoAccion>.Fallo(new Error("WhatsApp.SinClavesAws", "No puedo usar las claves de AWS para desinstalar el intermediario.", "WhatsApp",
                motivo ?? "No hay claves de AWS guardadas para esta empresa.", "Escribe las claves en Parámetros y tablas › Integraciones › «AWS» y vuelve a probar."));
        if (f.Region is { } region && !string.Equals(region, credenciales.Region, StringComparison.OrdinalIgnoreCase))
            credenciales = credenciales with { Region = region };
        var r = await _intermediario(credenciales).DesinstalarAsync(sociedad);
        if (!r.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(r.Errores);
        await bd.EjecutarAsync(s => s.EjecutarAsync($"UPDATE {Tabla} SET RegionAws = Null, NombrePilaAws = Null, BucketAws = Null, UrlWebhook = Null, FechaInstalacion = Null WHERE IdSociedad = ?", sociedad));
        return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"Intermediario desinstalado de AWS: la pila {f.Pila} y su bucket ya no existen. " +
            "Meta no podrá entregar mensajes hasta que se vuelva a instalar; quita también la URL del webhook en Meta si no lo vas a reinstalar."));
    }
}
