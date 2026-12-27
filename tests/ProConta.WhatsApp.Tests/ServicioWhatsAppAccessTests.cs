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
