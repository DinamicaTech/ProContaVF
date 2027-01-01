using System.Net;
using System.Net.Http;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// WhatsApp, entrega 5 (integraciones/whatsapp): mensajes a las reservas contra una copia con datos sintéticos y Meta falso: la plantilla en el
/// idioma del móvil, el mensaje queda en la conversación de la reserva, su historial y la recepción que asigna por el WhatsApp de la ficha.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class ReservasWhatsAppAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private readonly BdPruebas _copia = BdPruebas.Nueva();

    public void Dispose() => _copia.Dispose();

    private const string ListaPlantillas = """
        {"data":[
          {"name":"contacto_reserva_llegada","language":"es","status":"APPROVED","category":"UTILITY","id":"301","components":[
            {"type":"BODY","text":"¡Hola, {{1}}! Te escribimos por tu reserva en {{2}} del {{3}} al {{4}}. Si te va bien que nos comuniquemos por Whatsapp, por favor, contesta a este mensaje. Un saludo, {{5}}."}]},
          {"name":"contacto_reserva_llegada","language":"en","status":"APPROVED","category":"UTILITY","id":"302","components":[
            {"type":"BODY","text":"Hi {{1}}! We are writing to you about your booking at {{2}} from {{3}} to {{4}}. If you are happy for us to talk on WhatsApp, please reply to this message. Best regards, {{5}}."}]}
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
            await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES (?, 'AIRBNB', 'Airbnb', False, True)", Sociedad);
            return 0;
        });
        var meta = new MetaFalsa((p, _) => p.Method == HttpMethod.Get ? (HttpStatusCode.OK, ListaPlantillas) : (HttpStatusCode.OK, """{"messages":[{"id":"wamid.RESERVA"}]}"""));
        return (bd, new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta))), meta);
    }

    private static async Task<int> ReservaAsync(Datos.Persistencia.IBaseDatos bd, string? telefono, string? movilWhatsApp)
    {
        var origen = Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta")));
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, Titular, TelefonoTitular, MovilWhatsApp, FechaAlta, Version) " +
            "VALUES (?, ?, ?, ?, 3, 600, False, False, 'AVAIBOOK', 'HM1', 'Jane Doe', ?, ?, ?, 0)",
            Sociedad, origen, new DateTime(2027, 1, 10), new DateTime(2027, 1, 13), telefono, movilWhatsApp, new DateTime(2026, 12, 1)));
        return Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    private static readonly string[] Valores = ["Jane Doe", "Piso sintético", "10/01/2027", "13/01/2027", "Sociedad sintética"];

    [Fact]
    public async Task El_saludo_a_un_movil_extranjero_va_en_ingles_y_queda_en_la_reserva_aunque_no_haya_plantillas_leidas()
    {
        var (bd, servicio, meta) = await PrepararAsync();
        var id = await ReservaAsync(bd, "447700900123", "+447700900123");

        var r = await new EnvioWhatsAppReservas(servicio).EnviarPlantillaAsync(Sociedad, id, "+447700900123", "contacto_reserva_llegada", Valores, "Reserva", "Pruebas");

        Assert.True(r.EsCorrecto, r.EsCorrecto ? "" : r.Errores[0].Mensaje);
        Assert.Equal("WhatsApp a +447700900123", r.Valor);
        Assert.Contains("\"code\":\"en\"", meta.Peticiones.Last().Cuerpo);
        var m = Assert.Single(await servicio.MensajesDeReservaAsync(Sociedad, id, "+447700900123", new DateTime(2027, 1, 10), new DateTime(2027, 1, 13)));
        Assert.Equal(id, m.IdReserva);
        Assert.Null(m.IdTercero);
        Assert.Equal("Hi Jane Doe! We are writing to you about your booking at Piso sintético from 10/01/2027 to 13/01/2027. If you are happy for us to talk on WhatsApp, please reply to this message. Best regards, Sociedad sintética.", m.Texto);
        Assert.Equal(("Reserva", id), (m.TipoOrigen, m.IdOrigen));
    }

    [Fact]
    public async Task Un_movil_espanol_recibe_el_saludo_en_espanol_y_un_movil_no_valido_no_llama_a_Meta()
    {
        var (bd, servicio, meta) = await PrepararAsync();
        var id = await ReservaAsync(bd, null, "+34600000001");

        var r = await servicio.EnviarPlantillaAReservaAsync(Sociedad, id, "+34600000001", "contacto_reserva_llegada", Valores, "Reserva", "Pruebas");
        Assert.True(r.EsCorrecto);
        Assert.Equal("es", r.Valor.Idioma);
        Assert.StartsWith("¡Hola, Jane Doe! Te escribimos por tu reserva en Piso sintético del 10/01/2027 al 13/01/2027.", r.Valor.Texto);

        var peticiones = meta.Peticiones.Count;
        var malo = await servicio.EnviarPlantillaAReservaAsync(Sociedad, id, "hola", "contacto_reserva_llegada", Valores, "Reserva", "Pruebas");
        Assert.Equal("WhatsApp.MovilNoValido", malo.Errores[0].Codigo);
        Assert.Equal(peticiones, meta.Peticiones.Count);
        Assert.False(await new EnvioWhatsAppReservas(new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)))).DisponibleAsync("T99"));
    }

    [Fact]
    public async Task La_recepcion_asigna_por_el_WhatsApp_de_la_ficha_antes_que_por_el_telefono_de_Avaibook()
    {
        var (bd, _, _) = await PrepararAsync();
        var conFicha = await ReservaAsync(bd, "34611111111", "+34622222222");
        var soloAvaibook = await ReservaAsync(bd, "34633333333", null);

        var reservas = await bd.EjecutarAsync(s => RepositorioRecepcionWhatsApp.ReservasConTelefonoAsync(s, Sociedad));

        Assert.Equal("+34622222222", reservas.Single(r => r.Id == conFicha).Telefono);
        Assert.Equal("34633333333", reservas.Single(r => r.Id == soloAvaibook).Telefono);
    }
}
