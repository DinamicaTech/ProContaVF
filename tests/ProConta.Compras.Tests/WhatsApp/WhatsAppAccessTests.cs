using System.Net;
using ProConta.Compras.Integraciones.WhatsApp;
using ProConta.Compras.Mantenimiento;
using ProConta.Compras.Reconocimiento;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.Pruebas.Access;
using ProConta.WhatsApp;

namespace ProConta.Compras.Tests.WhatsApp;

/// <summary>
/// Ficha «WhatsApp» de Integraciones contra una copia con datos sintéticos (integraciones/whatsapp, entrega 1), con Meta y AWS falsos: la tabla
/// ConexionesWhatsApp existe, los secretos se guardan cifrados y no vuelven, el token de verificación se genera una vez, «Probar la conexión» guarda el
/// número, la instalación guarda lo instalado y la desinstalación lo quita.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class WhatsAppAccessTests : IDisposable
{
    private const string Token = "EAAprueba0000000000000000000000000000000000000000000000";
    private const string SecretoApp = "0123456789abcdef0123456789abcdef";
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoMantenimiento _c = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"));

    public void Dispose() => _copia.Dispose();

    private sealed class IntermediarioFalso : IIntermediarioWhatsApp
    {
        public CredencialesOcr? Credenciales { get; set; }
        public DatosIntermediario? Instalado { get; private set; }
        public string? Desinstalado { get; private set; }

        public Task<Resultado<IntermediarioInstalado>> InstalarAsync(DatosIntermediario datos, CancellationToken ct = default)
        {
            Instalado = datos;
            return Task.FromResult(Resultado<IntermediarioInstalado>.Correcto(new IntermediarioInstalado(Credenciales!.Region, IntermediarioWhatsAppAws.NombrePila(datos.IdSociedad),
                "proconta-whatsapp-t01-almacen-abc", "https://abc.lambda-url.eu-west-1.on.aws/")));
        }

        public Task<Resultado> DesinstalarAsync(string idSociedad, CancellationToken ct = default)
        {
            Desinstalado = idSociedad;
            return Task.FromResult(Resultado.Correcto());
        }
    }

    [Fact]
    public async Task Guardar_probar_instalar_y_desinstalar_con_Meta_y_AWS_falsos()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        string? verificacionPedida = null;
        var meta = new MetaFalsa((p, _) =>
        {
            if (p.RequestUri!.Host.EndsWith("on.aws", StringComparison.Ordinal))
            {
                var q = System.Web.HttpUtility.ParseQueryString(p.RequestUri.Query);
                verificacionPedida = q["hub.verify_token"];
                return (HttpStatusCode.OK, q["hub.challenge"]!);
            }
            return (HttpStatusCode.OK, """{"display_phone_number":"+34 699 00 00 00","verified_name":"Sociedad de prueba","quality_rating":"GREEN","id":"1234567890"}""");
        });
        var aws = new IntermediarioFalso();
        var p = new ProveedorConexionWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)), c => { aws.Credenciales = c; return aws; });

        // Sin datos: ficha nueva y banda gris.
        var r = Assert.Single(await p.ListarAsync(_c));
        Assert.True(r.EsNuevo);
        Assert.Equal(NivelConexion.Neutro, p.EstadoGuardado(r).Nivel);

        r["IdNumeroTelefono"] = "1234567890";
        r["IdCuentaWhatsApp"] = "9876543210";
        r["Token"] = Token;
        r["MovilPrueba"] = "630 00 00 00";
        r["FirmaMensajes"] = " Marta ";
        Assert.Empty(p.Validar(r));
        var guardado = (await p.GuardarAsync(r, _c)).Valor!;
        Assert.Equal("Marta", guardado["FirmaMensajes"]);
        Assert.Equal((null, "Sí", "No"), (guardado["Token"], guardado["EstadoToken"], guardado["EstadoSecretoApp"]));
        Assert.Equal("+34630000000", guardado["MovilPrueba"]);
        var verificacion = guardado.Texto("TokenVerificacion")!;
        Assert.Matches("^[A-Za-z0-9]{32}$", verificacion);
        Assert.Equal(NivelConexion.SinProbar, p.EstadoGuardado(guardado).Nivel);
        var enBd = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT TokenProtegido, TokenVerificacionProtegido FROM ConexionesWhatsApp WHERE IdSociedad = ?",
            f => f.Texto("TokenProtegido") + "|" + f.Texto("TokenVerificacionProtegido"), "T01"));
        Assert.DoesNotContain(Token, enBd);
        Assert.DoesNotContain(verificacion, enBd);

        // Volver a guardar con los secretos vacíos los conserva, y el token de verificación no cambia.
        guardado["SecretoApp"] = SecretoApp;
        var otra = (await p.GuardarAsync(guardado, _c)).Valor!;
        Assert.Equal("Marta", otra["FirmaMensajes"]);
        Assert.Equal(("Sí", "Sí", verificacion), (otra.Texto("EstadoToken"), otra.Texto("EstadoSecretoApp"), otra.Texto("TokenVerificacion")));

        // Probar sin intermediario: lee el número y lo guarda.
        var probado = await p.EjecutarAsync("probar", otra, _c);
        Assert.True(probado.EsCorrecto, probado.Error?.Mensaje);
        Assert.Contains("+34 699 00 00 00", probado.Valor!.Mensaje);
        Assert.Contains("aún no está instalado", probado.Valor.Mensaje);
        var leido = Assert.Single(await p.ListarAsync(_c));
        Assert.Equal(("+34 699 00 00 00", "Sociedad de prueba"), (leido.Texto("NumeroVisible"), leido.Texto("NombreVisible")));

        // Instalar sin claves de AWS: dice dónde ponerlas.
        var sinClaves = await p.ProponerAsync("instalaraws", leido, _c);
        Assert.Equal("WhatsApp.SinClavesAws", sinClaves.Error!.Codigo);
        Assert.Contains("Integraciones › «AWS»", sinClaves.Error.AccionCorrectora);

        // Con claves: propone, instala con los secretos descifrados y guarda lo instalado.
        var conexionAws = new ProveedorConexionAws(bd);
        var claves = Assert.Single(await conexionAws.ListarAsync(_c));
        claves["Region"] = "eu-west-1";
        claves["ClaveAcceso"] = "AKIAPRUEBA";
        claves["Secreto"] = "secreto-aws";
        await conexionAws.GuardarAsync(claves, _c);
        var propuesta = await p.ProponerAsync("instalaraws", leido, _c);
        Assert.True(propuesta.EsCorrecto, propuesta.Error?.Mensaje);
        Assert.Contains("proconta-whatsapp-t01", propuesta.Valor!.Mensaje);
        var instalado = await p.EjecutarAsync("instalaraws", leido, _c);
        Assert.True(instalado.EsCorrecto, instalado.Error?.Mensaje);
        // Sin conexión de Nuki no lleva su token: el aviso de llegadas no se instala (E6).
        Assert.Equal(new DatosIntermediario("T01", verificacion, SecretoApp, Token) { IdNumero = "1234567890" }, aws.Instalado);
        Assert.Contains(instalado.Valor!.Detalle!, d => d.Contains("Sin aviso de llegadas"));
        Assert.Equal(("eu-west-1", "AKIAPRUEBA", "secreto-aws"), (aws.Credenciales!.Region, aws.Credenciales.ClaveAcceso, aws.Credenciales.Secreto));
        Assert.Contains(instalado.Valor!.Detalle!, d => d.Contains("https://abc.lambda-url.eu-west-1.on.aws/"));
        Assert.Contains(instalado.Valor.Detalle!, d => d.Contains(verificacion));
        var conAws = Assert.Single(await p.ListarAsync(_c));
        Assert.Equal(("eu-west-1", "proconta-whatsapp-t01", "proconta-whatsapp-t01-almacen-abc", "https://abc.lambda-url.eu-west-1.on.aws/"),
            (conAws.Texto("RegionAws"), conAws.Texto("NombrePilaAws"), conAws.Texto("BucketAws"), conAws.Texto("UrlWebhook")));
        Assert.NotEqual("Sin instalar", conAws.Texto("FechaInstalacion"));

        // Probar con intermediario: verifica la URL con el token de verificación.
        Assert.True((await p.EjecutarAsync("probar", conAws, _c)).EsCorrecto);
        Assert.Equal(verificacion, verificacionPedida);

        // Desinstalar: propone, borra y limpia lo instalado.
        Assert.False((await p.ProponerAsync("desinstalaraws", conAws, _c)).Valor!.NadaQueHacer);
        Assert.True((await p.EjecutarAsync("desinstalaraws", conAws, _c)).EsCorrecto);
        Assert.Equal("T01", aws.Desinstalado);
        var sinAws = Assert.Single(await p.ListarAsync(_c));
        Assert.Null(sinAws.Texto("UrlWebhook"));
        Assert.True((await p.ProponerAsync("desinstalaraws", sinAws, _c)).Valor!.NadaQueHacer);
    }

    [Fact]
    public async Task Enviar_la_prueba_usa_el_movil_escrito_en_la_ficha()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.OK, """{"messages":[{"id":"wamid.PRUEBA"}]}"""));
        var p = new ProveedorConexionWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)));
        var r = Assert.Single(await p.ListarAsync(_c));

        // Sin guardar nada: dice qué falta.
        var sinDatos = await p.EjecutarAsync("enviarprueba", r, _c);
        Assert.Equal("WhatsApp.FaltanDatos", sinDatos.Error!.Codigo);

        r["IdNumeroTelefono"] = "1234567890";
        r["Token"] = Token;
        var guardado = (await p.GuardarAsync(r, _c)).Valor!;
        Assert.Contains("móvil", (await p.EjecutarAsync("enviarprueba", guardado, _c)).Error!.Mensaje);
        guardado["MovilPrueba"] = "+34 630 00 00 00";
        var enviado = await p.EjecutarAsync("enviarprueba", guardado, _c);
        Assert.True(enviado.EsCorrecto, enviado.Error?.Mensaje);
        Assert.Contains("wamid.PRUEBA", enviado.Valor!.Mensaje);
        Assert.Contains("\"to\":\"34630000000\"", Assert.Single(meta.Peticiones).Cuerpo);
    }

    [Fact]
    public async Task La_tabla_tiene_las_columnas_de_la_entrega_1_con_su_descripcion()
    {
        var bd = _copia.Bd();
        var columnas = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT TOP 1 * FROM ConexionesWhatsApp", f => 0));
        Assert.Empty(columnas);
        var migracion = ProConta.Datos.Esquema.Migraciones.MigracionesPlataforma.ConexionesWhatsApp;
        Assert.Equal("integraciones/whatsapp", migracion.NodoSolicitante);
        foreach (var c in new[] { "IdSociedad", "Activa", "IdNumeroTelefono", "IdCuentaWhatsApp", "NumeroVisible", "NombreVisible", "TokenProtegido", "SecretoAppProtegido",
                     "TokenVerificacionProtegido", "MovilPrueba", "RegionAws", "NombrePilaAws", "BucketAws", "UrlWebhook", "FechaInstalacion" })
            Assert.Contains(migracion.Descripciones, d => d.Tabla == "ConexionesWhatsApp" && d.Columna == c);
    }

    [Fact]
    public async Task El_token_de_Nuki_va_al_intermediario_solo_con_la_conexion_activa()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética");
        Assert.Null(await bd.EjecutarAsync(s => ProveedorConexionWhatsApp.TokenNukiAsync(s, "T01")));
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO ConexionesNuki (IdSociedad, Activa, TokenProtegido, HoraDesde, HoraHasta, DiasBorrado) VALUES ('T01', False, ?, '15:00', '12:00', 3)",
            ProConta.Nucleo.Seguridad.SecretoProtegido.Proteger("token-nuki-sintetico")));
        Assert.Null(await bd.EjecutarAsync(s => ProveedorConexionWhatsApp.TokenNukiAsync(s, "T01")));
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConexionesNuki SET Activa = True WHERE IdSociedad = 'T01'"));
        Assert.Equal("token-nuki-sintetico", await bd.EjecutarAsync(s => ProveedorConexionWhatsApp.TokenNukiAsync(s, "T01")));
    }
}
