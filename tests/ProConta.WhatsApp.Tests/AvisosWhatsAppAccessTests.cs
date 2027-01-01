using System.Net;
using System.Net.Http;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// WhatsApp, entrega 4b (integraciones/whatsapp): avisos sin ventana (subida IPC/IRAV, recibo devuelto, mandato SEPA) contra una copia con datos
/// sintéticos y Meta falso: la plantilla por su nombre en el idioma del móvil, los huecos en orden, el origen en el historial y los errores que
/// hacen que el aviso vaya por correo.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class AvisosWhatsAppAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private const string ListaPlantillas = """
        {"data":[
          {"name":"aviso_recibo_devuelto","language":"es","status":"APPROVED","category":"UTILITY","id":"201","components":[
            {"type":"BODY","text":"Buenos días, {{1}}, para informarte que nos ha llegado devuelto el recibo de la factura {{2}} por importe de {{3}}. Por favor, confírmame si quieres que volvamos a pasar el recibo o si prefieres hacer una transferencia a {{4}}. Un cordial saludo, {{5}}."}]},
          {"name":"aviso_recibo_devuelto","language":"en","status":"APPROVED","category":"UTILITY","id":"202","components":[
            {"type":"BODY","text":"Good morning, {{1}}. The direct debit for invoice {{2}} ({{3}}) has been returned to us. Transfer to {{4}}. Kind regards, {{5}}."}]},
          {"name":"mandato_sepa","language":"es","status":"PENDING","category":"UTILITY","id":"203","components":[{"type":"HEADER","format":"DOCUMENT"},{"type":"BODY","text":"Hola {{1}} {{2}} {{3}}"}]}
        ]}
        """;

    private async Task<(Datos.Persistencia.IBaseDatos Bd, ServicioWhatsApp Servicio, MetaFalsa Meta)> PrepararAsync()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, Sociedad, "Sociedad sintética");
        await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO ConexionesWhatsApp (IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido) VALUES (?, ?, ?, ?, ?)",
                Sociedad, true, "1000001", "2000002", SecretoProtegido.Proteger("EAAprueba"));
            return 0;
        });
        var meta = new MetaFalsa((p, _) => p.Method == HttpMethod.Get ? (HttpStatusCode.OK, ListaPlantillas) : (HttpStatusCode.OK, """{"messages":[{"id":"wamid.AVISO"}]}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)));
        Assert.True((await servicio.ActualizarPlantillasAsync(Sociedad)).EsCorrecto);
        return (bd, servicio, meta);
    }

    private static async Task<int> TerceroAsync(Datos.Persistencia.IBaseDatos bd, string movil, bool whatsApp = true)
    {
        var id = await DatosSinteticos.TerceroPersonaAsync(bd, "Ana", "Prueba");
        await bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO DatosContacto (IdTercero, Tipo, Etiqueta, Valor, Activo, EnvioFacturas, EnviosAdministrativos, WhatsApp) VALUES (?, 'TELEFONO', ?, ?, True, False, False, ?)",
            id, "Móvil", movil, whatsApp));
        return id;
    }

    private static readonly string[] Valores = ["Ana", "F1-7", "650,00 €", "ES12 0049 0001 5000 0000 0001", "Sociedad sintética"];

    [Fact]
    public async Task Un_movil_espanol_recibe_la_plantilla_en_espanol_con_los_huecos_en_orden_y_su_origen()
    {
        var (bd, servicio, meta) = await PrepararAsync();
        var id = await TerceroAsync(bd, "600 000 001");

        var r = await servicio.EnviarAvisoAsync(Sociedad, id, "aviso_recibo_devuelto", Valores, "ReciboDevuelto", 42, "Pruebas");

        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);
        Assert.Equal("34600000001", r.Valor.Movil);
        Assert.Equal("es", r.Valor.Idioma);
        var m = Assert.Single(await servicio.MensajesDeTerceroAsync(Sociedad, id));
        Assert.Equal("ReciboDevuelto", m.TipoOrigen);
        Assert.Equal(42, m.IdOrigen);
        Assert.Contains("la factura F1-7 por importe de 650,00 €", m.Texto);
        Assert.Contains("transferencia a ES12 0049 0001 5000 0000 0001. Un cordial saludo, Sociedad sintética.", m.Texto);
        Assert.Contains("\"code\":\"es\"", meta.Peticiones.Last().Cuerpo);
    }

    // Firma de los mensajes (propietario 2027-01-01 13:07): con firma en la ficha va en el hueco «Firma»; vacía, el nombre de la sociedad del proceso.
    [Fact]
    public async Task Con_firma_en_la_ficha_el_aviso_firma_con_ella_y_sin_firma_con_la_sociedad()
    {
        var (bd, servicio, meta) = await PrepararAsync();
        var id = await TerceroAsync(bd, "600 000 001");
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConexionesWhatsApp SET FirmaMensajes = ? WHERE IdSociedad = ?", "Marta", Sociedad));

        var r = await servicio.EnviarAvisoAsync(Sociedad, id, "aviso_recibo_devuelto", Valores, "ReciboDevuelto", 42, "Pruebas");

        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);
        Assert.EndsWith("Un cordial saludo, Marta.", r.Valor.Texto);
        Assert.Contains("\"text\":\"Marta\"", meta.Peticiones.Last().Cuerpo);
        Assert.DoesNotContain("Sociedad sintética", meta.Peticiones.Last().Cuerpo);

        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConexionesWhatsApp SET FirmaMensajes = Null WHERE IdSociedad = ?", Sociedad));
        var sinFirma = await servicio.EnviarAvisoAsync(Sociedad, id, "aviso_recibo_devuelto", Valores, "ReciboDevuelto", 43, "Pruebas");
        Assert.EndsWith("Un cordial saludo, Sociedad sintética.", sinFirma.Valor.Texto);
    }

    [Fact]
    public async Task Un_movil_extranjero_recibe_la_plantilla_en_ingles()
    {
        var (bd, servicio, meta) = await PrepararAsync();
        var id = await TerceroAsync(bd, "+44 7700 900123");

        var r = await servicio.EnviarAvisoAsync(Sociedad, id, "aviso_recibo_devuelto", Valores, "ReciboDevuelto", 42, "Pruebas");

        Assert.True(r.EsCorrecto);
        Assert.Equal("en", r.Valor.Idioma);
        Assert.StartsWith("Good morning, Ana.", r.Valor.Texto);
    }

    [Fact]
    public async Task Sin_movil_con_la_casilla_devuelve_el_error_que_lo_manda_por_correo_y_no_llama_a_Meta()
    {
        var (bd, servicio, meta) = await PrepararAsync();
        var id = await TerceroAsync(bd, "600 000 001", whatsApp: false);
        var antes = meta.Peticiones.Count;

        var r = await servicio.EnviarAvisoAsync(Sociedad, id, "aviso_recibo_devuelto", Valores, "ReciboDevuelto", 42, "Pruebas");

        Assert.Equal(ServicioWhatsApp.ErrorSinMovil, r.Errores[0].Codigo);
        Assert.Equal(antes, meta.Peticiones.Count);
        Assert.Empty(await servicio.MensajesDeTerceroAsync(Sociedad, id));
    }

    [Fact]
    public async Task Sin_la_plantilla_o_sin_aprobar_lo_explica()
    {
        var (bd, servicio, _) = await PrepararAsync();
        var id = await TerceroAsync(bd, "600 000 001");

        var falta = await servicio.EnviarAvisoAsync(Sociedad, id, "aviso_revision_renta", Valores, "RevisionRenta", 1, "Pruebas");
        Assert.Equal("WhatsApp.SinPlantilla", falta.Errores[0].Codigo);
        Assert.Contains("No está la plantilla «aviso_revision_renta»", falta.Errores[0].Mensaje);

        var pendiente = await servicio.EnviarAvisoAsync(Sociedad, id, "mandato_sepa", ["Ana", "…0001", "Sociedad"], "MandatoSepa", 1, "Pruebas");
        Assert.Equal("WhatsApp.SinPlantilla", pendiente.Errores[0].Codigo);
        Assert.Contains("no está aprobada", pendiente.Errores[0].Mensaje);
    }
}
