using System.Net.Http;
using System.Net;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;
using ProConta.WhatsApp;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// WhatsApp, entrega 2 (integraciones/whatsapp), contra una copia con datos sintéticos y Meta y AWS falsos: plantillas leídas y guardadas, envío
/// a un móvil con la casilla WhatsApp apuntado en el historial (también si Meta lo rechaza) y avisos de entregado y leído recogidos del bucket.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class ServicioWhatsAppAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private sealed class AlmacenFalso : IAlmacenWhatsApp
    {
        public Dictionary<string, string> Ficheros { get; } = [];
        public List<string> Borrados { get; } = [];

        public Task<IReadOnlyList<string>> ListarAsync(string bucket, string prefijo, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Ficheros.Keys.Where(k => k.StartsWith(prefijo, StringComparison.Ordinal)).ToList());

        public Task<string> LeerAsync(string bucket, string clave, CancellationToken ct = default) => Task.FromResult(Ficheros[clave]);

        public Task<byte[]> DescargarAsync(string bucket, string clave, CancellationToken ct = default) => Task.FromResult(System.Text.Encoding.UTF8.GetBytes(Ficheros[clave]));

        public Task GuardarAsync(string bucket, string clave, string contenido, CancellationToken ct = default)
        {
            Ficheros[clave] = contenido;
            return Task.CompletedTask;
        }

        public Task BorrarAsync(string bucket, IReadOnlyList<string> claves, CancellationToken ct = default)
        {
            Borrados.AddRange(claves);
            foreach (var k in claves) Ficheros.Remove(k);
            return Task.CompletedTask;
        }
    }

    private async Task<(Datos.Persistencia.IBaseDatos Bd, int IdTercero)> PrepararAsync(bool conIntermediario = true)
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, Sociedad, "Sociedad sintética");
        var id = await DatosSinteticos.TerceroPersonaAsync(bd, "Ana", "Prueba");
        await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO ConexionesWhatsApp (IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido, RegionAws, BucketAws) VALUES (?, ?, ?, ?, ?, ?, ?)",
                Sociedad, true, "1000001", "2000002", SecretoProtegido.Proteger("EAAprueba"), conIntermediario ? "eu-west-1" : null, conIntermediario ? "proconta-whatsapp-t01-almacen" : null);
            await s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos, WhatsApp) VALUES (?, 'TELEFONO', ?, ?, True, False, False, ?)",
                id, "Móvil", "600 000 001", true);
            await s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos, WhatsApp) VALUES (?, 'TELEFONO', ?, ?, True, False, False, ?)",
                id, "Fijo", "930 000 000", false);
            return 0;
        });
        return (bd, id);
    }

    [Fact]
    public async Task Lee_las_plantillas_envia_y_apunta_el_mensaje()
    {
        var (bd, id) = await PrepararAsync();
        var meta = new MetaFalsa((p, _) => p.Method == HttpMethod.Get
            ? (HttpStatusCode.OK, Plantillas.Lista)
            : (HttpStatusCode.OK, """{"messaging_product":"whatsapp","contacts":[{"input":"34600000001","wa_id":"34600000001"}],"messages":[{"id":"wamid.UNO"}]}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)), reloj: () => new DateTime(2026, 12, 27, 10, 0, 0));

        var leidas = await servicio.ActualizarPlantillasAsync(Sociedad);
        Assert.True(leidas.EsCorrecto);
        Assert.Equal(5, (await servicio.PlantillasAsync(Sociedad)).Count);
        Assert.Contains("/2000002/message_templates", meta.Peticiones[0].Peticion.RequestUri!.ToString());

        var moviles = await servicio.MovilesAsync(id);
        Assert.Equal("34600000001", Assert.Single(moviles).Movil);

        var plantilla = (await servicio.PlantillasAsync(Sociedad)).Single(p => p.Nombre == "bienvenida");
        var vacio = await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", plantilla, new Dictionary<string, string> { ["cuerpo:nombre"] = "Ana" }, "Pruebas");
        Assert.Equal("WhatsApp.HuecosVacios", vacio.Errores[0].Codigo);

        var r = await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", plantilla,
            new Dictionary<string, string> { ["cuerpo:nombre"] = "Ana", ["cuerpo:codigo"] = "1234" }, "Pruebas");
        Assert.True(r.EsCorrecto);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id));
        Assert.Equal("wamid.UNO", m.IdMeta);
        Assert.Equal(EstadoMensajeWhatsApp.Enviado, m.Estado);
        Assert.Equal("Hola Ana, tu código es *1234*.", m.Texto);
        Assert.Equal("Pruebas", m.Operador);
        Assert.Single(meta.Peticiones, p => p.Peticion.Method == HttpMethod.Get);
    }

    [Fact]
    public async Task Manda_un_documento_subiendolo_antes_y_lo_apunta_con_su_origen()
    {
        var (bd, id) = await PrepararAsync();
        var meta = new MetaFalsa((p, _) => p.RequestUri!.AbsolutePath.EndsWith("/media", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"id":"media.UNO"}""")
            : (HttpStatusCode.OK, """{"messages":[{"id":"wamid.DOC"}]}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)));
        var plantilla = Plantillas.Una("factura");
        var documento = new DocumentoWhatsApp([1, 2, 3], "Factura F1-7.pdf", "la factura F1-7", "Factura", 7, null);

        // Sin documento la plantilla con cabecera «Documento» no se manda; con documento sí.
        var sin = await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", plantilla, new Dictionary<string, string> { ["cuerpo:1"] = "F1-7" }, "Pruebas");
        Assert.Equal("WhatsApp.PlantillaNoEnviable", sin.Errores[0].Codigo);
        Assert.Empty(meta.Peticiones);

        var r = await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", plantilla, new Dictionary<string, string> { ["cuerpo:1"] = "F1-7" }, "Pruebas",
            documento: documento);
        Assert.True(r.EsCorrecto);
        Assert.Equal(2, meta.Peticiones.Count);
        Assert.EndsWith("/1000001/media", meta.Peticiones[0].Peticion.RequestUri!.AbsolutePath);
        Assert.Contains("\"document\":{\"id\":\"media.UNO\",\"filename\":\"Factura F1-7.pdf\"}", meta.Peticiones[1].Cuerpo);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id));
        Assert.Equal("wamid.DOC", m.IdMeta);
        Assert.Equal("Factura", m.TipoOrigen);
        Assert.Equal(7, m.IdOrigen);
        Assert.StartsWith(PlantillaWhatsApp.PrefijoDocumento + "Factura F1-7.pdf", m.Texto);
    }

    [Fact]
    public async Task Si_la_subida_falla_no_manda_la_plantilla_y_queda_fallido()
    {
        var (bd, id) = await PrepararAsync();
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.BadRequest, """{"error":{"message":"Invalid file","code":131053}}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)));
        var r = await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", Plantillas.Una("factura"), new Dictionary<string, string> { ["cuerpo:1"] = "F1-7" }, "Pruebas",
            documento: new DocumentoWhatsApp([1], "F.pdf", "la factura", "Factura", 7, null));
        Assert.False(r.EsCorrecto);
        Assert.Single(meta.Peticiones);
        Assert.Equal(EstadoMensajeWhatsApp.Fallido, Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id)).Estado);
    }

    [Fact]
    public async Task Si_Meta_lo_rechaza_queda_apuntado_como_fallido()
    {
        var (bd, id) = await PrepararAsync();
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.BadRequest, """{"error":{"message":"Recipient phone number not in allowed list","code":131030}}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)));
        var r = await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", Plantillas.Una("aviso_cobro", "en"), new Dictionary<string, string> { ["cuerpo:1"] = "Ana" }, "Pruebas");
        Assert.False(r.EsCorrecto);
        Assert.Equal("WhatsApp.ErrorMeta", r.Errores[0].Codigo);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id));
        Assert.Equal(EstadoMensajeWhatsApp.Fallido, m.Estado);
        Assert.Contains("131030", m.Error);
    }

    [Fact]
    public async Task Recoge_los_avisos_de_entrega_y_borra_solo_los_suyos()
    {
        var (bd, id) = await PrepararAsync();
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.OK, """{"messages":[{"id":"wamid.UNO"}]}"""));
        var almacen = new AlmacenFalso();
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)),
            _ => Task.FromResult<CredencialesAwsWhatsApp?>(new CredencialesAwsWhatsApp("eu-west-1", "clave-de-prueba", "secreto-de-prueba")), (_, _) => almacen);
        await servicio.EnviarPlantillaAsync(Sociedad, id, "600000001", Plantillas.Una("aviso_cobro", "en"), new Dictionary<string, string> { ["cuerpo:1"] = "Ana" }, "Pruebas");

        almacen.Ficheros["estados/1000001/2026/12/wamid.UNO-delivered.json"] = """{"status":{"id":"wamid.UNO","status":"delivered","timestamp":"1798358400"}}""";
        almacen.Ficheros["estados/1000001/2026/12/wamid.UNO-read.json"] = """{"status":{"id":"wamid.UNO","status":"read","timestamp":"1798358460"}}""";
        almacen.Ficheros["estados/1000001/2026/12/wamid.OTRO-read.json"] = """{"status":{"id":"wamid.OTRO","status":"read","timestamp":"1798358460"}}""";
        almacen.Ficheros["estados/9999999/2026/12/wamid.UNO-failed.json"] = """{"status":{"id":"wamid.UNO","status":"failed","timestamp":"1798358460"}}""";

        var r = await servicio.ActualizarEstadosAsync(Sociedad);
        Assert.True(r.EsCorrecto);
        Assert.Equal(3, r.Valor.Leidos);
        Assert.Equal(2, r.Valor.Actualizados);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id));
        Assert.Equal(EstadoMensajeWhatsApp.Leido, m.Estado);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1798358460).LocalDateTime, m.FechaEstado);
        Assert.Equal(2, almacen.Borrados.Count);
        Assert.Contains("estados/1000001/2026/12/wamid.OTRO-read.json", almacen.Ficheros.Keys);
    }

    private static string Entrante(string id, string de, long segundos, string mensaje, string? perfil = "Ana P.", string? fichero = null) =>
        "{\"recibido\":\"2026-12-27T10:00:00Z\",\"metadata\":{\"phone_number_id\":\"1000001\"},\"contacts\":[{\"profile\":{\"name\":\"" + perfil + "\"},\"wa_id\":\"" + de + "\"}]," +
        "\"message\":{\"from\":\"" + de + "\",\"id\":\"" + id + "\",\"timestamp\":\"" + segundos + "\"," + mensaje.Replace('\'', '"') + "}" +
        (fichero is null ? "" : ",\"fichero\":\"" + fichero + "\"") + "}";

    private (ServicioWhatsApp Servicio, AlmacenFalso Almacen, MetaFalsa Meta) Servicio(Datos.Persistencia.IBaseDatos bd, DateTime ahora)
    {
        var almacen = new AlmacenFalso();
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.OK, """{"messages":[{"id":"wamid.RESPUESTA"}]}"""));
        return (new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)),
            _ => Task.FromResult<CredencialesAwsWhatsApp?>(new CredencialesAwsWhatsApp("eu-west-1", "clave-de-prueba", "secreto-de-prueba")), (_, _) => almacen, () => ahora), almacen, meta);
    }

    private static async Task<int> ReservaAsync(Datos.Persistencia.IBaseDatos bd, DateTime entrada, string telefono, string titular)
    {
        await bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM OrigenesVenta WHERE IdSociedad = ?", Sociedad)) == 0)
                await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES (?, 'AIRBNB', 'Airbnb', False, True)", Sociedad);
            var origen = Convert.ToInt32(await s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta"));
            await s.EjecutarAsync(
                "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, Titular, TelefonoTitular, FechaAlta, Version) " +
                "VALUES (?, ?, ?, ?, 2, 300, False, False, 'AVAIBOOK', ?, ?, ?, ?, 0)",
                Sociedad, origen, entrada, entrada.AddDays(2), $"HM{entrada:MMdd}", titular, telefono, new DateTime(2026, 12, 1));
            return 0;
        });
        return Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    [Fact]
    public async Task Recoge_los_mensajes_recibidos_y_los_asigna_por_el_numero()
    {
        var (bd, id) = await PrepararAsync();
        var ahora = new DateTime(2026, 12, 27, 12, 0, 0);
        var reserva = await ReservaAsync(bd, new DateTime(2026, 12, 28), "+44 7700 900123", "John Sample");
        var (servicio, almacen, _) = Servicio(bd, ahora);
        var t = new DateTimeOffset(new DateTime(2026, 12, 27, 11, 0, 0)).ToUnixTimeSeconds();
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.A.json"] = Entrante("wamid.A", "34600000001", t, "'type':'text','text':{'body':'Hola, ¿me mandáis la factura?'}");
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.B.json"] = Entrante("wamid.B", "447700900123", t + 60, "'type':'text','text':{'body':'What time is check-in?'}", "John");
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.C.json"] = Entrante("wamid.C", "34611111111", t + 120,
            "'type':'document','document':{'id':'9','mime_type':'application/pdf','filename':'dni.pdf','caption':'Mi DNI'}", "Desconocido",
            "entrantes/1000001/2026/12/wamid.C.pdf");
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.C.pdf"] = "%PDF";
        almacen.Ficheros["entrantes/9999999/2026/12/wamid.Z.json"] = Entrante("wamid.Z", "34600000001", t, "'type':'text','text':{'body':'De otro número'}");

        var r = await servicio.RecogerAsync(Sociedad);
        Assert.True(r.EsCorrecto, r.Errores.FirstOrDefault()?.Mensaje);
        Assert.Equal(3, r.Valor.Nuevos);
        Assert.Empty(almacen.Borrados);

        var delTercero = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id));
        Assert.Equal("Hola, ¿me mandáis la factura?", delTercero.Texto);
        Assert.False(delTercero.Enviado);
        Assert.False(delTercero.Visto);
        Assert.Equal("Ana P.", delTercero.NombrePerfil);

        var conversaciones = await servicio.ConversacionesAsync(Sociedad);
        Assert.Equal(3, conversaciones.Count);
        Assert.Equal("34611111111", conversaciones[0].Movil);
        Assert.True(conversaciones[0].SinAsignar);
        Assert.Equal("Desconocido", conversaciones[0].Nombre);
        Assert.Equal("[Documento] dni.pdf\nMi DNI", conversaciones[0].UltimoTexto);
        var huesped = conversaciones.Single(c => c.Movil == "447700900123");
        Assert.Equal(reserva, huesped.IdReserva);
        Assert.Equal("John Sample", huesped.Nombre);
        Assert.Equal(3, await servicio.NoVistosAsync(Sociedad));

        // Una segunda recogida no repite nada.
        Assert.Equal(0, (await servicio.RecogerAsync(Sociedad)).Valor.Nuevos);

        // El documento se descarga del bucket.
        var doc = (await servicio.MensajesDeMovilAsync(Sociedad, "34611111111")).Single();
        Assert.Equal("%PDF", System.Text.Encoding.UTF8.GetString((await servicio.DescargarFicheroAsync(Sociedad, doc.Fichero!)).Valor));

        // Asignado a mano, el siguiente mensaje de ese móvil va al mismo tercero.
        await servicio.AsignarAsync(Sociedad, "34611111111", id, null);
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.D.json"] = Entrante("wamid.D", "34611111111", t + 300, "'type':'text','text':{'body':'¿Lo tenéis?'}");
        Assert.Equal(1, (await servicio.RecogerAsync(Sociedad)).Valor.Nuevos);
        Assert.Equal(3, (await servicio.MensajesDeTerceroAsync(Sociedad, id)).Count);

        await servicio.MarcarVistosAsync(Sociedad, "34611111111");
        Assert.Equal(2, await servicio.NoVistosAsync(Sociedad));
    }

    [Fact]
    public async Task El_texto_libre_solo_sale_dentro_de_las_24_horas()
    {
        var (bd, id) = await PrepararAsync();
        var t = new DateTime(2026, 12, 27, 9, 0, 0);
        var (servicio, almacen, meta) = Servicio(bd, t.AddHours(25));
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.A.json"] = Entrante("wamid.A", "34600000001", new DateTimeOffset(t).ToUnixTimeSeconds(),
            "'type':'text','text':{'body':'Hola'}");
        Assert.True((await servicio.RecogerAsync(Sociedad)).EsCorrecto);

        var tarde = await servicio.EnviarTextoAsync(Sociedad, "34600000001", "Buenos días", "Pruebas");
        Assert.Equal("WhatsApp.VentanaCerrada", tarde.Errores[0].Codigo);
        Assert.Empty(meta.Peticiones);

        var (aTiempo, _, meta2) = Servicio(bd, t.AddHours(2));
        var r = await aTiempo.EnviarTextoAsync(Sociedad, "34600000001", "Buenos días, ahora te la mando.", "Pruebas");
        Assert.True(r.EsCorrecto, r.Errores.FirstOrDefault()?.Mensaje);
        var cuerpo = meta2.Peticiones[0].Cuerpo!;
        Assert.Contains("\"type\":\"text\"", cuerpo);
        Assert.Contains("Buenos días, ahora te la mando.", System.Text.RegularExpressions.Regex.Unescape(cuerpo));
        var enviados = (await servicio.MensajesDeTerceroAsync(Sociedad, id)).Where(m => m.Enviado).ToList();
        Assert.Equal("wamid.RESPUESTA", Assert.Single(enviados).IdMeta);
        Assert.True(enviados[0].Visto);
        var conversacion = Assert.Single(await servicio.ConversacionesAsync(Sociedad));
        Assert.Equal("Buenos días, ahora te la mando.", conversacion.UltimoTexto);
        Assert.True(conversacion.UltimoEnviado);
        Assert.Equal(0, conversacion.NoVistos - 1);
    }

    [Fact]
    public async Task El_documento_sin_plantilla_solo_sale_dentro_de_las_24_horas_y_queda_en_el_historial()
    {
        var (bd, id) = await PrepararAsync();
        var t = new DateTime(2026, 12, 27, 9, 0, 0);
        var (servicio, almacen, _) = Servicio(bd, t.AddHours(25));
        almacen.Ficheros["entrantes/1000001/2026/12/wamid.A.json"] = Entrante("wamid.A", "34600000001", new DateTimeOffset(t).ToUnixTimeSeconds(),
            "'type':'text','text':{'body':'¿Me mandas la cédula?'}");
        Assert.True((await servicio.RecogerAsync(Sociedad)).EsCorrecto);
        var doc = new DocumentoWhatsApp("%PDF-1.4"u8.ToArray(), "cedula.pdf", "«Cédula de habitabilidad»", "Documento", 7, null);

        var meta = new MetaFalsa((p, _) => p.RequestUri!.AbsolutePath.EndsWith("/media")
            ? (HttpStatusCode.OK, """{"id":"MEDIA1"}""") : (HttpStatusCode.OK, """{"messages":[{"id":"wamid.DOC"}]}"""));
        ServicioWhatsApp Con(DateTime ahora) => new(bd, new ClienteWhatsApp(new HttpClient(meta)),
            _ => Task.FromResult<CredencialesAwsWhatsApp?>(new CredencialesAwsWhatsApp("eu-west-1", "clave-de-prueba", "secreto-de-prueba")), (_, _) => almacen, () => ahora);

        var tarde = await Con(t.AddHours(25)).EnviarDocumentoLibreAsync(Sociedad, id, "34600000001", doc, null, "Pruebas");
        Assert.Equal("WhatsApp.VentanaCerrada", tarde.Errores[0].Codigo);
        Assert.Empty(meta.Peticiones);

        var r = await Con(t.AddHours(2)).EnviarDocumentoLibreAsync(Sociedad, id, "34600000001", doc, "Aquí la tienes", "Pruebas");
        Assert.True(r.EsCorrecto, r.Errores.FirstOrDefault()?.Mensaje);
        var envio = meta.Peticiones.Single(x => x.Peticion.RequestUri!.AbsolutePath.EndsWith("/messages")).Cuerpo!;
        Assert.Contains("\"type\":\"document\"", envio);
        Assert.Contains("MEDIA1", envio);
        Assert.Contains("cedula.pdf", envio);
        Assert.Contains("Aquí la tienes", System.Text.RegularExpressions.Regex.Unescape(envio));
        var enviado = Assert.Single((await servicio.MensajesDeTerceroAsync(Sociedad, id)).Where(m => m.Enviado));
        Assert.Equal("Documento", enviado.Tipo);
        Assert.Equal(("Documento", (int?)7), (enviado.TipoOrigen, enviado.IdOrigen));
        Assert.StartsWith("[Documento] cedula.pdf", enviado.Texto);
    }

    [Theory]
    [InlineData("cedula.pdf", "application/pdf")]
    [InlineData("contrato.DOCX", "application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData("foto.jpg", null)]
    public void WhatsApp_solo_admite_como_documento_pdf_office_y_texto(string fichero, string? tipo) =>
        Assert.Equal(tipo, ServicioWhatsApp.TipoDocumentoAdmitido(fichero));

    [Fact]
    public async Task Sin_intermediario_se_explica_que_falta()
    {
        var (bd, _) = await PrepararAsync(conIntermediario: false);
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(new MetaFalsa((_, _) => (HttpStatusCode.OK, "{}")))));
        var r = await servicio.ActualizarEstadosAsync(Sociedad);
        Assert.Equal("WhatsApp.SinIntermediario", r.Errores[0].Codigo);
        Assert.Contains("Instalar o actualizar en AWS", r.Errores[0].AccionCorrectora);
    }

    [Fact]
    public void Las_tablas_nuevas_tienen_descripcion_y_relacion_con_el_tercero()
    {
        var m = MigracionesPlataforma.MensajesWhatsApp;
        Assert.Equal("integraciones/whatsapp", m.NodoSolicitante);
        foreach (var tabla in new[] { "PlantillasWhatsApp", "MensajesWhatsApp" })
            Assert.Contains(m.Descripciones, d => d.Tabla == tabla && d.Columna is null);
        Assert.Contains(m.Descripciones, d => d.Tabla == "DatosContacto" && d.Columna == "WhatsApp");
        Assert.Contains(("MensajesWhatsApp", "IdTercero", "Terceros"), ProConta.Terceros.BajasFusionesTerceros.Referencias);
    }
}
