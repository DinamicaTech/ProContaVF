using System.Net;
using System.Net.Http;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;
using ProConta.UI.Base.Controles;
using ProConta.WhatsApp.UI;

namespace ProConta.WhatsApp.Tests;

/// <summary>
/// Responder por WhatsApp desde «Mensajes de la reserva…» (propietario 2026-12-28 12:04): texto libre dentro de las 24 horas, que queda en la
/// conversación de la reserva; fuera de ellas, no se envía y se dice que hace falta una plantilla. Copia sintética y Meta falsa.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "WhatsApp")]
public sealed class RespuestaReservaWhatsAppAccessTests : IDisposable
{
    private const string Sociedad = "T01";
    private static readonly DateTime Ahora = new(2026, 12, 28, 16, 0, 0);
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    public void Dispose() => _copia.Dispose();

    private sealed class DialogosFalsos : IDialogosWhatsApp
    {
        public int MostrarErrores(string titulo, IReadOnlyList<Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) => 0;
        public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) => 0;
        public bool Enviar(EnviarWhatsAppVM envio) => false;
        public ReservaWhatsApp? ElegirReserva(string titulo, IReadOnlyList<ReservaWhatsApp> reservas) => null;
        public void AbrirFichero(string ruta) { }
    }

    private async Task<(ServicioWhatsApp Servicio, ModuloWhatsApp Modulo, MetaFalsa Meta, int Reserva)> PrepararAsync(DateTime ultimoDelHuesped)
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, Sociedad, "Sociedad sintética");
        var reserva = await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("INSERT INTO ConexionesWhatsApp (IdSociedad, Activa, IdNumeroTelefono, IdCuentaWhatsApp, TokenProtegido, RegionAws, BucketAws) VALUES (?, True, '1000001', '2000002', ?, 'eu-west-1', 'bucket')",
                Sociedad, SecretoProtegido.Proteger("EAAprueba"));
            await s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES (?, 'AIRBNB', 'Airbnb', False, True)", Sociedad);
            var origen = await s.UltimoIdAsync();
            await s.EjecutarAsync(
                "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, Titular, MovilWhatsApp, FechaAlta, Version) " +
                "VALUES (?, ?, ?, ?, 2, 600, False, False, 'AVAIBOOK', 'HM0102', 'Huésped sintético', '+447700900123', ?, 0)",
                Sociedad, origen, new DateTime(2027, 1, 2), new DateTime(2027, 1, 4), new DateTime(2026, 12, 1));
            return await s.UltimoIdAsync();
        });
        await bd.EjecutarAsync(s => RepositorioWhatsApp.InsertarAsync(s, Sociedad, new MensajeWhatsApp(0, null, "447700900123", false, "Texto", null, null, "Hi, can I arrive at 22:00?",
            "wamid.in", EstadoMensajeWhatsApp.Recibido, null, ultimoDelHuesped, null, null), null));
        var meta = new MetaFalsa((_, _) => (HttpStatusCode.OK, """{"messages":[{"id":"wamid.R"}]}"""));
        var servicio = new ServicioWhatsApp(bd, new ClienteWhatsApp(new HttpClient(meta)), _ => Task.FromResult<CredencialesAwsWhatsApp?>(null), null, () => Ahora);
        var modulo = new ModuloWhatsApp(new ContextoWhatsApp(servicio, Sociedad, "Pruebas", _ => { }), new DialogosFalsos());
        return (servicio, modulo, meta, reserva);
    }

    [Fact]
    public async Task Dentro_de_las_24_horas_se_envia_y_queda_en_la_reserva()
    {
        var (servicio, modulo, meta, reserva) = await PrepararAsync(Ahora.AddHours(-2));
        Assert.Null(await modulo.MotivoSinTextoLibreAsync("+44 7700 900123"));

        var r = await modulo.ResponderAReservaAsync(reserva, "+447700900123", "Yes, no problem.");
        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Equal("WhatsApp a +447700900123", r.Valor);
        Assert.Single(meta.Peticiones);
        var mensajes = await servicio.MensajesDeReservaAsync(Sociedad, reserva, null, Ahora, Ahora);
        var enviado = Assert.Single(mensajes, m => m.Enviado);
        Assert.Equal("Yes, no problem.", enviado.Texto);
    }

    [Fact]
    public async Task Pasadas_las_24_horas_no_se_envia_y_se_pide_plantilla()
    {
        var (_, modulo, meta, reserva) = await PrepararAsync(Ahora.AddHours(-30));
        Assert.Contains("Enviar WhatsApp…", await modulo.MotivoSinTextoLibreAsync("+447700900123"));

        var r = await modulo.ResponderAReservaAsync(reserva, "+447700900123", "Yes, no problem.");
        Assert.Equal("WhatsApp.VentanaCerrada", r.Errores.Single().Codigo);
        Assert.Empty(meta.Peticiones);
        Assert.Equal("WhatsApp.MovilNoValido", (await modulo.ResponderAReservaAsync(reserva, "hola", "x")).Errores.Single().Codigo);
    }
}
