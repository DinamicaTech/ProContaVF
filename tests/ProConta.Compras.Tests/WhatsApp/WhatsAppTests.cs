using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using ProConta.Compras.Integraciones.WhatsApp;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Resultados;
using ProConta.WhatsApp;

namespace ProConta.Compras.Tests.WhatsApp;

/// <summary>Respuestas falsas de Meta: apunta cada petición y contesta lo que diga la prueba.</summary>
internal sealed class MetaFalsa(Func<HttpRequestMessage, string?, (HttpStatusCode, string)> responder) : HttpMessageHandler
{
    public List<(HttpRequestMessage Peticion, string? Cuerpo)> Peticiones { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Peticiones.Add((request, cuerpo));
        var (estado, texto) = responder(request, cuerpo);
        return new HttpResponseMessage(estado) { Content = new StringContent(texto, Encoding.UTF8, "application/json") };
    }
}

/// <summary>
/// Integración con WhatsApp, entrega 1 (integraciones/whatsapp), sin BD ni servicios reales: peticiones a la Graph API, errores de Meta explicados,
/// móvil de prueba, verificación del webhook, piezas de la pila de AWS (nombre, plantilla, zip, parámetros, permisos), banda de estado y validaciones.
/// </summary>
[Trait("Area", "Compras")]
public sealed class WhatsAppTests
{
    private const string Token = "EAAprueba0000000000000000000000000000000000000000000000";

    [Fact]
    public void La_peticion_del_numero_pide_los_campos_con_el_token_y_la_version_fija()
    {
        using var p = ClienteWhatsApp.PeticionNumero(" 1234567890 ", Token);
        Assert.Equal(HttpMethod.Get, p.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/1234567890?fields=display_phone_number,verified_name,quality_rating", p.RequestUri!.ToString());
        Assert.Equal(("Bearer", Token), (p.Headers.Authorization!.Scheme, p.Headers.Authorization.Parameter));
    }

    [Fact]
    public async Task La_plantilla_de_prueba_es_hello_world_en_ingles_por_POST_a_messages()
    {
        using var p = ClienteWhatsApp.PeticionPlantillaPrueba("1234567890", Token, "34630000000");
        Assert.Equal(HttpMethod.Post, p.Method);
        Assert.Equal("https://graph.facebook.com/v23.0/1234567890/messages", p.RequestUri!.ToString());
        using var json = JsonDocument.Parse(await p.Content!.ReadAsStringAsync());
        var r = json.RootElement;
        Assert.Equal("whatsapp", r.GetProperty("messaging_product").GetString());
        Assert.Equal("34630000000", r.GetProperty("to").GetString());
        Assert.Equal("template", r.GetProperty("type").GetString());
        Assert.Equal("hello_world", r.GetProperty("template").GetProperty("name").GetString());
        Assert.Equal("en_US", r.GetProperty("template").GetProperty("language").GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("+34 630 10 11 25", "34630101125")]
    [InlineData("630101125", "34630101125")]
    [InlineData("0034630101125", "34630101125")]
    [InlineData("34630101125", "34630101125")]
    [InlineData("+44 7700 900123", "447700900123")]
    [InlineData("93 123 45 67", null)]
    [InlineData("hola", null)]
    [InlineData("", null)]
    [InlineData("12345", null)]
    public void El_movil_se_deja_en_cifras_con_prefijo_y_sin_mas(string texto, string? esperado) =>
        Assert.Equal(esperado, ClienteWhatsApp.NormalizarMovil(texto));

    [Theory]
    [InlineData(190, "token")]
    [InlineData(100, "Identificador del número")]
    [InlineData(131030, "lista")]
    [InlineData(10, "whatsapp_business_messaging")]
    [InlineData(132001, "Plantillas de mensajes")]
    public void Los_errores_de_Meta_salen_explicados_con_que_hacer(int codigo, string pista)
    {
        var e = ClienteWhatsApp.ErrorDeMeta(400, $$$"""{"error":{"message":"Mensaje de Meta","type":"OAuthException","code":{{{codigo}}},"fbtrace_id":"x"}}""", "enviar el mensaje de prueba");
        Assert.Contains($"error {codigo}", e.Mensaje);
        Assert.Contains("«Mensaje de Meta»", e.Mensaje);
        Assert.False(string.IsNullOrWhiteSpace(e.Causa));
        Assert.Contains(pista, e.Causa + e.AccionCorrectora, StringComparison.OrdinalIgnoreCase);
    }

    // Meta explica la regla en error_user_title/error_user_msg con su subcódigo (respuesta real del 2027-01-01 a contacto_reserva).
    [Fact]
    public void Un_rechazo_de_plantilla_ensena_la_explicacion_de_Meta_y_que_corregir()
    {
        var e = ClienteWhatsApp.ErrorDeMeta(400, """{"error":{"message":"Invalid parameter","type":"OAuthException","code":100,"error_subcode":2388299,"is_transient":false,"error_user_title":"Los parámetros al principio o al final no están permitidos","error_user_msg":"Las variables no pueden estar al principio ni al final de la plantilla.","fbtrace_id":"x"}}""", "crear la plantilla «contacto_reserva»");
        Assert.Contains("error 100/2388299", e.Mensaje);
        Assert.Contains("Los parámetros al principio o al final no están permitidos: Las variables no pueden estar al principio ni al final de la plantilla.", e.Mensaje);
        Assert.DoesNotContain("Invalid parameter", e.Mensaje);
        Assert.Contains("palabras fijas", e.AccionCorrectora);
        var p = ClienteWhatsApp.ErrorDeMeta(400, """{"error":{"message":"Invalid parameter","code":100,"error_subcode":2388293,"error_user_title":"La proporción entre parámetros y palabras es superior al límite","error_user_msg":"Esta plantilla tiene demasiadas variables para su longitud."}}""", "crear la plantilla");
        Assert.Contains("demasiados huecos", p.Causa);
        Assert.DoesNotContain("Id del número", p.Causa);
    }

    [Fact]
    public void Un_error_que_no_es_JSON_tambien_se_explica()
    {
        var e = ClienteWhatsApp.ErrorDeMeta(502, "<html>Bad gateway</html>", "leer el número de WhatsApp");
        Assert.StartsWith("Meta no ha dejado leer el número de WhatsApp (HTTP 502).", e.Mensaje);
        Assert.NotNull(e.AccionCorrectora);
    }

    [Fact]
    public async Task Leer_el_numero_y_enviar_la_prueba_con_Meta_falsa()
    {
        var meta = new MetaFalsa((p, _) => p.Method == HttpMethod.Get
            ? (HttpStatusCode.OK, """{"display_phone_number":"+34 699 00 00 00","verified_name":"Sociedad de prueba","quality_rating":"GREEN","id":"1234567890"}""")
            : (HttpStatusCode.OK, """{"messaging_product":"whatsapp","contacts":[{"input":"34630000000","wa_id":"34630000000"}],"messages":[{"id":"wamid.PRUEBA"}]}"""));
        var cliente = new ClienteWhatsApp(new HttpClient(meta));
        var n = await cliente.LeerNumeroAsync("1234567890", Token);
        Assert.Equal(new DatosNumeroWhatsApp("+34 699 00 00 00", "Sociedad de prueba", "GREEN"), n.Valor);
        var m = await cliente.EnviarPlantillaPruebaAsync("1234567890", Token, "34630000000");
        Assert.Equal("wamid.PRUEBA", m.Valor);
        Assert.Equal(2, meta.Peticiones.Count);
    }

    [Fact]
    public async Task Enviar_a_un_movil_no_permitido_da_el_error_de_Meta_explicado()
    {
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.BadRequest,
            """{"error":{"message":"(#131030) Recipient phone number not in allowed list","type":"OAuthException","code":131030,"fbtrace_id":"A"}}"""));
        var r = await new ClienteWhatsApp(new HttpClient(meta)).EnviarPlantillaPruebaAsync("1234567890", Token, "34630000000");
        Assert.False(r.EsCorrecto);
        Assert.Contains("lista", r.Error!.Causa);
        Assert.Contains("Configuración de la API", r.Error.AccionCorrectora);
    }

    [Fact]
    public async Task La_verificacion_del_webhook_manda_modo_token_y_reto_y_comprueba_que_vuelve_el_reto()
    {
        string? token = null;
        var bien = new MetaFalsa((p, _) =>
        {
            var q = System.Web.HttpUtility.ParseQueryString(p.RequestUri!.Query);
            token = q["hub.verify_token"];
            return q["hub.mode"] == "subscribe" && token == "verifica-123" ? (HttpStatusCode.OK, q["hub.challenge"]!) : (HttpStatusCode.Forbidden, "no");
        });
        Assert.True((await new ClienteWhatsApp(new HttpClient(bien)).VerificarWebhookAsync("https://abc.lambda-url.eu-west-1.on.aws/", "verifica-123")).EsCorrecto);
        Assert.Equal("verifica-123", token);

        var r = await new ClienteWhatsApp(new HttpClient(bien)).VerificarWebhookAsync("https://abc.lambda-url.eu-west-1.on.aws/", "otro");
        Assert.False(r.EsCorrecto);
        Assert.Contains("token de verificación", r.Error!.Causa);
        Assert.Contains("Instalar o actualizar en AWS", r.Error.AccionCorrectora);

        var otroReto = new MetaFalsa((_, _) => (HttpStatusCode.OK, "123"));
        Assert.False((await new ClienteWhatsApp(new HttpClient(otroReto)).VerificarWebhookAsync("https://abc.lambda-url.eu-west-1.on.aws", "verifica-123")).EsCorrecto);
    }

    // ------------------------------------------------------------------ pila de AWS

    [Theory]
    [InlineData("T01", "proconta-whatsapp-t01")]
    [InlineData(" A_B ", "proconta-whatsapp-a-b")]
    [InlineData("__", "proconta-whatsapp-sociedad")]
    public void La_pila_se_llama_por_la_sociedad(string sociedad, string esperado) => Assert.Equal(esperado, IntermediarioWhatsAppAws.NombrePila(sociedad));

    [Fact]
    public void El_zip_lleva_el_codigo_de_la_funcion_y_sale_igual_cada_vez()
    {
        var zip = IntermediarioWhatsAppAws.ZipCodigo();
        Assert.Equal(zip, IntermediarioWhatsAppAws.ZipCodigo());
        using var archivo = new ZipArchive(new MemoryStream(zip));
        var entrada = archivo.Entries.Single(e => e.FullName == "lambda_function.py");
        using var lector = new StreamReader(entrada.Open());
        var codigo = lector.ReadToEnd();
        Assert.Contains("def lambda_handler(", codigo);
        Assert.Contains("x-hub-signature-256", codigo);
        Assert.Matches("^codigo/whatsapp-[0-9a-f]{16}\\.zip$", IntermediarioWhatsAppAws.ClaveCodigo());
    }

    [Fact]
    public void La_plantilla_tiene_bucket_privado_funcion_con_URL_y_secretos_NoEcho()
    {
        var p = IntermediarioWhatsAppAws.Plantilla;
        foreach (var trozo in new[]
                 {
                     "Type: AWS::S3::Bucket", "BlockPublicAcls: true", "RestrictPublicBuckets: true", "SSEAlgorithm: AES256", "ExpirationInDays: 90",
                     "Type: AWS::Lambda::Function", "Runtime: python3.12", "Handler: lambda_function.lambda_handler", "Type: AWS::Lambda::Url", "AuthType: NONE",
                     "FunctionUrlAuthType: NONE", "InvokedViaFunctionUrl: true", "RoleName: !Sub \"${AWS::StackName}-lambda\"", "UrlWebhook:", "Bucket:",
                 })
            Assert.Contains(trozo, p);
        foreach (var secreto in new[] { "TokenVerificacion", "SecretoApp", "TokenAcceso" })
            Assert.Matches($"{secreto}:\\s*\\n\\s*Type: String\\s*\\n\\s*NoEcho: true", p.Replace("\r", ""));
        // El rol solo escribe en su bucket: ninguna acción de S3 con comodín.
        Assert.DoesNotContain("s3:*\"\n            Resource: \"*\"", p);
    }

    [Fact]
    public void Los_parametros_llevan_los_secretos_y_la_version_de_la_Graph_API()
    {
        var ps = IntermediarioWhatsAppAws.Parametros(new DatosIntermediario("T01", "verif", "secreto", "token"), "codigo/x.zip")
            .ToDictionary(p => p.ParameterKey, p => p.ParameterValue);
        Assert.Equal(("codigo/x.zip", "verif", "secreto", "token", ClienteWhatsApp.VersionGraph),
            (ps["CodigoClave"], ps["TokenVerificacion"], ps["SecretoApp"], ps["TokenAcceso"], ps["VersionGraph"]));
        Assert.Contains($"Default: {ClienteWhatsApp.VersionGraph}", IntermediarioWhatsAppAws.Plantilla);
        Assert.Equal(("", ""), (ps["TokenNuki"], ps["IdNumero"]));
        var conNuki = IntermediarioWhatsAppAws.Parametros(new DatosIntermediario("T01", "verif", "secreto", "token") { TokenNuki = "nuki", IdNumero = "111" }, "codigo/x.zip")
            .ToDictionary(p => p.ParameterKey, p => p.ParameterValue);
        Assert.Equal(("nuki", "111"), (conNuki["TokenNuki"], conNuki["IdNumero"]));
    }

    [Fact]
    public void El_zip_lleva_las_dos_funciones_y_la_plantilla_el_aviso_de_llegadas_cada_2_minutos()
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(IntermediarioWhatsAppAws.ZipCodigo()));
        Assert.Equal(["lambda_function.py", "llegadas.py"], zip.Entries.Select(e => e.FullName).Order());
        var p = IntermediarioWhatsAppAws.Plantilla;
        Assert.Contains("rate(2 minutes)", p);
        Assert.Contains("llegadas.lambda_handler", p);
        Assert.Contains("TieneLlegadas", p);
        using var json = JsonDocument.Parse(ProveedorConexionWhatsApp.PoliticaIam);
        Assert.Contains(json.RootElement.GetProperty("Statement").EnumerateArray(), s => s.GetProperty("Sid").GetString() == "ReglaLlegadas");
    }

    [Fact]
    public void La_politica_IAM_es_JSON_y_solo_toca_recursos_proconta_whatsapp()
    {
        using var json = JsonDocument.Parse(ProveedorConexionWhatsApp.PoliticaIam);
        var sentencias = json.RootElement.GetProperty("Statement").EnumerateArray().ToList();
        Assert.True(sentencias.Count >= 6);
        foreach (var s in sentencias)
        {
            var recurso = s.GetProperty("Resource").GetString()!;
            if (s.GetProperty("Sid").GetString() == "ListarRegistros") { Assert.Equal("*", recurso); continue; }
            Assert.Contains("proconta-whatsapp-", recurso);
        }
        var acciones = sentencias.SelectMany(s => s.GetProperty("Action").ValueKind == JsonValueKind.Array
            ? s.GetProperty("Action").EnumerateArray().Select(a => a.GetString()!) : [s.GetProperty("Action").GetString()!]).ToList();
        foreach (var a in new[] { "cloudformation:CreateStack", "cloudformation:DeleteStack", "lambda:CreateFunctionUrlConfig", "iam:CreateRole", "iam:PassRole", "s3:PutObject", "s3:DeleteObject" })
            Assert.Contains(a, acciones);
        Assert.DoesNotContain(acciones, a => a.EndsWith(":*", StringComparison.Ordinal));
        Assert.Contains(ProveedorConexionWhatsApp.PoliticaIam, string.Join("\n", ProveedorConexionWhatsApp.ComoPermisosAws.Select(a => a.Texto)));
    }

    // La política pasa del límite de las insertadas de usuario (2.048 sin espacios): se crea administrada y se adjunta (propietario 2027-01-01 12:10).
    [Fact]
    public void La_politica_se_explica_como_administrada_y_se_puede_copiar_sola()
    {
        var sinEspacios = System.Text.RegularExpressions.Regex.Replace(ProveedorConexionWhatsApp.PoliticaIam, @"\s", "").Length;
        Assert.InRange(sinEspacios, 2049, 6144);
        var apartado = ProveedorConexionWhatsApp.ComoPermisosAws.Single(a => a.Copiable is not null);
        Assert.Equal(ProveedorConexionWhatsApp.PoliticaIam, apartado.Copiable);
        Assert.Equal("Copiar la política", apartado.TextoCopiar);
        Assert.Contains("IAM › Políticas › «Crear política»", apartado.Texto);
        Assert.Contains("«Adjuntar políticas directamente»", apartado.Texto);
    }

    [Fact]
    public void Un_fallo_de_la_pila_por_permisos_dice_que_falta_y_remite_a_la_explicacion()
    {
        var e = IntermediarioWhatsAppAws.ErrorDeRazones("proconta-whatsapp-t01", "ROLLBACK_COMPLETE", "crear",
            ["Rol: User: arn:aws:iam::1:user/proconta is not authorized to perform: iam:CreateRole on resource: proconta-whatsapp-t01-lambda"]);
        Assert.Equal("WhatsApp.PermisosAws", e.Codigo);
        Assert.Contains("iam:CreateRole", e.Causa);
        Assert.Contains("Región de AWS", e.AccionCorrectora);

        var otro = IntermediarioWhatsAppAws.ErrorDeRazones("proconta-whatsapp-t01", "ROLLBACK_COMPLETE", "crear", ["Funcion: Runtime no admitido"]);
        Assert.Equal("WhatsApp.PilaFallida", otro.Codigo);
        Assert.Contains("Runtime no admitido", otro.Causa);
    }

    [Fact]
    public void Un_error_de_AWS_por_claves_o_permisos_dice_que_hacer()
    {
        var claves = IntermediarioWhatsAppAws.ErrorDeAws(new Amazon.CloudFormation.AmazonCloudFormationException("The security token included in the request is invalid.") { ErrorCode = "InvalidClientTokenId" }, "instalar");
        Assert.Equal("WhatsApp.ClavesAws", claves.Codigo);
        Assert.Contains("Integraciones › «AWS»", claves.AccionCorrectora);
        var permisos = IntermediarioWhatsAppAws.ErrorDeAws(new Amazon.CloudFormation.AmazonCloudFormationException("User: x is not authorized to perform: cloudformation:CreateStack") { ErrorCode = "AccessDenied" }, "instalar");
        Assert.Equal("WhatsApp.PermisosAws", permisos.Codigo);
        Assert.Contains("cloudformation:CreateStack", permisos.Causa);
    }

    // ------------------------------------------------------------------ ficha

    private static ProveedorConexionWhatsApp Proveedor() => new(new BdSinUso());

    private static RegistroMantenimiento Registro(params (string Clave, object? Valor)[] valores)
    {
        var r = Proveedor().NuevoAsync(null!).Result;
        foreach (var (c, v) in valores) r[c] = v;
        return r;
    }

    [Fact]
    public void La_ficha_esta_en_Integraciones_por_sociedad_con_sus_acciones_en_botones()
    {
        var p = Proveedor();
        Assert.Equal(("Integraciones", "WhatsApp", AmbitoMantenimiento.Sociedad, Cardinalidad.Unico), (p.Categoria, p.Titulo, p.Ambito, p.Cardinalidad));
        Assert.Equal(["probar", "enviarprueba", "instalaraws", "desinstalaraws"], p.Acciones.Select(a => a.Clave));
        Assert.Equal(["probar", "enviarprueba", "instalaraws", "desinstalaraws"], p.Grupos.SelectMany(g => g.Acciones));
        Assert.All(p.Acciones, a => Assert.False(string.IsNullOrWhiteSpace(a.Ayuda)));
        Assert.All(p.Campos, c => Assert.False(string.IsNullOrWhiteSpace(c.Ayuda)));
        Assert.Equal(TipoCampo.Secreto, p.Campos.Single(c => c.Clave == "Token").Tipo);
        Assert.Equal(TipoCampo.Secreto, p.Campos.Single(c => c.Clave == "SecretoApp").Tipo);
        Assert.Contains(p.Campos, c => c.Clave == "IdNumeroTelefono" && c.Explicacion.Count >= 6);
        Assert.Contains(p.Campos, c => c.Clave == "RegionAws" && c.Explicacion.Any(a => a.Texto.Contains("\"Version\": \"2012-10-17\"")));
        // La explicación de Meta cubre cada dato que pide la ficha.
        var meta = string.Join("\n", ProveedorConexionWhatsApp.ComoConfigurarMeta.Select(a => a.Titulo + " " + a.Texto));
        foreach (var pista in new[] { "Negocio", "Identificador del número de teléfono", "Usuarios del sistema", "whatsapp_business_messaging", "whatsapp_business_management",
                     "Configuración de la app › Básica", "Webhook", "messages", "accountscenter.facebook.com" })
            Assert.Contains(pista, meta);
    }

    [Fact]
    public void La_banda_dice_gris_ambar_o_rojo_segun_lo_guardado()
    {
        var p = Proveedor();
        Assert.Equal(NivelConexion.Neutro, p.EstadoGuardado(Registro(("Activa", false))).Nivel);
        Assert.Equal(NivelConexion.Neutro, p.EstadoGuardado(Registro()).Nivel);
        Assert.Equal("Sin datos de Meta", p.EstadoGuardado(Registro(("IdNumeroTelefono", "1234567890"))).Titulo);
        Assert.Equal(NivelConexion.Fallida, p.EstadoGuardado(Registro(("IdNumeroTelefono", "1234567890"), ("EstadoToken", "No se puede leer: escríbelo de nuevo"))).Nivel);
        Assert.Equal(NivelConexion.Fallida, p.EstadoGuardado(Registro(("IdNumeroTelefono", "1234567890"), ("EstadoToken", "Sí"), ("EstadoSecretoApp", "No se puede leer: escríbela de nuevo"))).Nivel);
        var ambar = p.EstadoGuardado(Registro(("IdNumeroTelefono", "1234567890"), ("EstadoToken", "Sí")));
        Assert.Equal(NivelConexion.SinProbar, ambar.Nivel);
        Assert.Contains("intermediario sin instalar", ambar.Detalle);
        var instalado = p.EstadoGuardado(Registro(("IdNumeroTelefono", "1234567890"), ("EstadoToken", "Sí"), ("NumeroVisible", "+34 699 00 00 00"),
            ("UrlWebhook", "https://x.lambda-url.eu-west-1.on.aws/"), ("RegionAws", "eu-west-1")));
        Assert.Contains("+34 699 00 00 00", instalado.Detalle);
        Assert.Contains("eu-west-1", instalado.Detalle);
    }

    [Fact]
    public void Las_validaciones_senalan_el_campo_con_que_hacer()
    {
        var p = Proveedor();
        Assert.Contains(p.Validar(Registro()), e => e.Campo == "IdNumeroTelefono");
        Assert.Contains(p.Validar(Registro()), e => e.Campo == "Token");
        Assert.Contains(p.Validar(Registro(("IdNumeroTelefono", "+34 699 000 000"))), e => e.Campo == "IdNumeroTelefono" && e.Mensaje.Contains("solo cifras"));
        Assert.Contains(p.Validar(Registro(("IdNumeroTelefono", "1234567890"), ("Token", "corto"))), e => e.Campo == "Token" && e.Mensaje.Contains("EAA"));
        Assert.Contains(p.Validar(Registro(("IdNumeroTelefono", "1234567890"), ("Token", Token), ("SecretoApp", "abc"))), e => e.Campo == "SecretoApp");
        Assert.Contains(p.Validar(Registro(("IdNumeroTelefono", "1234567890"), ("Token", Token), ("MovilPrueba", "93 123 45 67"))), e => e.Campo == "MovilPrueba");
        Assert.Contains(p.Validar(Registro(("IdNumeroTelefono", "1234567890"), ("Token", Token), ("IdCuentaWhatsApp", "WABA-1"))), e => e.Campo == "IdCuentaWhatsApp");
        Assert.Empty(p.Validar(Registro(("IdNumeroTelefono", "1234567890"), ("Token", Token), ("SecretoApp", "0123456789abcdef0123456789abcdef"),
            ("MovilPrueba", "+34 630 00 00 00"), ("IdCuentaWhatsApp", "9876543210"))));
        // Desactivada se puede guardar sin datos.
        Assert.Empty(p.Validar(Registro(("Activa", false))));
    }

    [Fact]
    public void El_token_de_verificacion_es_aleatorio_de_32_caracteres_sin_simbolos()
    {
        var a = ProveedorConexionWhatsApp.NuevoTokenVerificacion();
        Assert.Matches("^[A-Za-z0-9]{32}$", a);
        Assert.NotEqual(a, ProveedorConexionWhatsApp.NuevoTokenVerificacion());
    }

    /// <summary>La ficha sin BD: solo para metadatos, estados y validaciones.</summary>
    private sealed class BdSinUso : IBaseDatos
    {
        public string Ruta => "";
        public Task<T> EjecutarAsync<T>(Func<ISesionDatos, Task<T>> trabajo, CancellationToken cancelacion = default) => throw new NotSupportedException();
        public Task<T> EnTransaccionAsync<T>(Func<ISesionDatos, Task<T>> trabajo, CancellationToken cancelacion = default) => throw new NotSupportedException();
    }
}
