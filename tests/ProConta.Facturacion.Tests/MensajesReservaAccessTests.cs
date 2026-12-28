using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Reservas y WhatsApp (integraciones/whatsapp E5) contra una copia con datos sintéticos y un Avaibook falso: el móvil de WhatsApp sale del teléfono de
/// Avaibook sin pisar lo puesto a mano, y la conversación de Avaibook se copia sin repetir mensajes y con «visto» según si ya se contestó.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class MensajesReservaAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly RelojFijo _reloj = new(new DateTime(2027, 1, 10, 12, 0, 0));

    public void Dispose() => _copia.Dispose();

    private IBaseDatos Bd => _copia.Bd();

    private async Task<int> PrepararAsync(bool conexion = true)
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("INSERT INTO OrigenesVenta (IdSociedad, Codigo, Nombre, EsDirecta, Activo) VALUES ('T01', 'AIRBNB', 'Airbnb', False, True)"));
        if (conexion)
            await Bd.EjecutarAsync(s => s.EjecutarAsync(
                "INSERT INTO ConexionesAvaibook (IdSociedad, Activa, Direccion, SecretoProtegido) VALUES ('T01', True, 'https://api.avaibook.biz/api/owner/', ?)", SecretoProtegido.Proteger("token-avaibook-sintetico")));
        return Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdOrigenVenta) FROM OrigenesVenta")));
    }

    private async Task<int> VentaAsync(int origen, DateTime entrada, int noches, string? idApi, string? telefono = null)
    {
        await Bd.EjecutarAsync(s => s.EjecutarAsync(
            "INSERT INTO VentasPorFacturar (IdSociedad, IdOrigenVenta, FechaReferencia, FechaFin, Cantidad, Importe, Anulada, FacturadaFuera, Fuente, Referencia, IdApiAvaibook, Titular, TelefonoTitular, FechaAlta, Version) " +
            "VALUES ('T01', ?, ?, ?, ?, 600, False, False, 'AVAIBOOK', ?, ?, 'Huésped sintético', ?, ?, 0)",
            origen, entrada, entrada.AddDays(noches), noches, $"HM{entrada:MMdd}", idApi, telefono, new DateTime(2026, 12, 1)));
        return Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(IdVentaPorFacturar) FROM VentasPorFacturar")));
    }

    private Task<VentaPorFacturar> LeerAsync(int id) => Bd.EjecutarAsync(async s => (await RepositorioVentas.CargarAsync(s, id))!);

    [Theory]
    [InlineData("447700900123", "+447700900123")]
    [InlineData("+34 600 000 001", "+34600000001")]
    [InlineData("600000001", "+34600000001")]
    [InlineData("0033 6 12 34 56 78", "+33612345678")]
    [InlineData("912345678", null)]
    [InlineData("hola", null)]
    [InlineData("", null)]
    public void ElMovilDeLaReservaLlevaSuMasYSuPrefijo(string texto, string? esperado) => Assert.Equal(esperado, MovilesReserva.Normalizar(texto));

    [Fact]
    public void LosMensajesEnHtmlDeAvaibookSeLeenEnTextoPlano()
    {
        // Como llegan de Avaibook (Venta 576 de la copia 08): bloques div, una página entera de check-in y texto sin etiquetas.
        Assert.Equal("Gracias por tu reserva.\nSerá un placer recibirte en nuestro apartamento el 28/12/2026\nTe agradecería que me confirmes cuántas personas vendréis.",
            TextoMensajeAvaibook.Plano("<div>Gracias por tu reserva.</div><div>Será un placer recibirte en nuestro apartamento el 28/12/2026</div><div>Te agradecer&iacute;a que me confirmes cu&aacute;ntas personas vendr&eacute;is.</div>"));
        Assert.Equal("Fast check-in\nHola Eda, rellena tus datos aquí:\n• Nombre y apellidos\n• Documento",
            TextoMensajeAvaibook.Plano("""
                <br><!DOCTYPE html><html><head>    <meta charset="utf-8">    <title>Fast check-in / Agiliza tu entrada al alojamiento en Apartamento Playa Parking</title>
                <style>body { font-family: Arial; } .x{color:red}</style><!-- cabecera --></head><body><h1>Fast check-in</h1><p>Hola&nbsp;Eda,   rellena tus datos <b>aquí</b>:</p>
                <ul><li>Nombre y apellidos</li><li>Documento</li></ul><script>var a = 1 < 2;</script></body></html>
                """));
        Assert.Equal("Buenos días Eda Muñoz De Alban\nAquí tienes la información básica",
            TextoMensajeAvaibook.Plano("<div>Buenos días&nbsp; Eda Muñoz De Alban </div><div><span>Aquí tienes la información básica</span></div>"));
        Assert.Equal("Mensajería de Airbnb\n\nHola Eda.", TextoMensajeAvaibook.Plano("Mensajería de Airbnb\r\n\r\n\r\nHola Eda.  "));
        Assert.Equal("Recibido a través de Airbnb. 3 < 5 y 7 > 2", TextoMensajeAvaibook.Plano("Recibido a través de Airbnb. 3 < 5 y 7 > 2"));
        Assert.Equal("", TextoMensajeAvaibook.Plano("<div><br></div> &nbsp; "));
        Assert.Equal("", TextoMensajeAvaibook.Plano(null));
    }

    [Fact]
    public async Task ElWhatsAppSeRellenaDelTelefonoDeAvaibookYNoPisaLoPuestoAMano()
    {
        var origen = await PrepararAsync();
        var airbnb = await VentaAsync(origen, new DateTime(2027, 1, 12), 2, "1", "447700900123");
        var manual = await VentaAsync(origen, new DateTime(2027, 1, 14), 2, "2", "34600000001");
        var quitado = await VentaAsync(origen, new DateTime(2027, 1, 16), 2, "3", "34600000002");
        var fijo = await VentaAsync(origen, new DateTime(2027, 1, 18), 2, "4", "912345678");
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarMovilWhatsAppAsync(s, manual, "+34699999999").ContinueWith(_ => true));
        await Bd.EjecutarAsync(s => RepositorioVentas.GuardarMovilWhatsAppAsync(s, quitado, null).ContinueWith(_ => true));

        await Bd.EjecutarAsync(s => RepositorioVentas.RellenarMovilesWhatsAppAsync(s, "T01").ContinueWith(_ => true));

        Assert.Equal(("+447700900123", false), ((await LeerAsync(airbnb)).MovilWhatsApp, (await LeerAsync(airbnb)).MovilWhatsAppManual));
        Assert.Equal(("+34699999999", true), ((await LeerAsync(manual)).MovilWhatsApp, (await LeerAsync(manual)).MovilWhatsAppManual));
        Assert.Equal(((string?)null, true), ((await LeerAsync(quitado)).MovilWhatsApp, (await LeerAsync(quitado)).MovilWhatsAppManual));
        Assert.Null((await LeerAsync(fijo)).MovilWhatsApp);
    }

    [Fact]
    public void LaPaginaDeMensajesSeLeeConSuRemitenteYSiHayMas()
    {
        var p = ClienteAvaibookHttp.LeerMensajes("""
            {"items":[{"date":"2027-01-09 18:30:00","sender":"guest","content":"¿A qué hora puedo llegar?"},{"date":"2027-01-09 19:00:00","sender":"OWNER","content":"Desde las 15:00."},
            {"sender":"GUEST","content":"sin fecha"}],"paginator":{"page":1,"pages":2}}
            """);
        Assert.Equal(2, p.Mensajes.Count);
        Assert.Equal(new MensajeAvaibookApi(new DateTime(2027, 1, 9, 18, 30, 0), "GUEST", "¿A qué hora puedo llegar?"), p.Mensajes[0]);
        Assert.True(p.HayMas);
        Assert.False(ClienteAvaibookHttp.LeerMensajes("""{"items":[],"paginator":{"page":2,"pages":2}}""").HayMas);
        Assert.False(ClienteAvaibookHttp.LeerMensajes("""{"items":[{"date":"2027-01-09 18:30:00","sender":"GUEST","content":"x"}]}""").HayMas);
    }

    [Fact]
    public async Task LaConversacionSeCopiaSinRepetirYSoloQuedaSinVerLoQueNoSeHaContestado()
    {
        var origen = await PrepararAsync();
        var id = await VentaAsync(origen, new DateTime(2027, 1, 12), 3, "998877");
        var avaibook = new AvaibookFalso();
        avaibook.Conversaciones["998877"] =
        [
            new(new DateTime(2027, 1, 8, 10, 0, 0), "DEFAULT", "Gracias por tu reserva."),
            new(new DateTime(2027, 1, 8, 11, 0, 0), "GUEST", "¿Hay cuna?"),
            new(new DateTime(2027, 1, 8, 12, 0, 0), "OWNER", "Sí, la dejamos montada."),
            new(new DateTime(2027, 1, 9, 18, 0, 0), "GUEST", "¿Puedo llegar a las 22:00?"),
        ];
        var servicio = new ServicioMensajesAvaibook(Bd, avaibook, _reloj);

        var r = await servicio.ActualizarReservaAsync(id);
        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Equal((4, 1), (r.Valor.Nuevos, r.Valor.NuevosDelHuesped));
        var otraVez = await servicio.ActualizarReservaAsync(id);
        Assert.Equal(0, otraVez.Valor.Nuevos);
        Assert.Equal(4, (await servicio.MensajesAsync(id)).Count);
        var sinVer = Assert.Single(await servicio.NoVistosAsync("T01"));
        Assert.Equal("¿Puedo llegar a las 22:00?", sinVer.Texto);

        // Contestado desde la plataforma: al volver a leer, lo anterior queda visto.
        avaibook.Conversaciones["998877"].Add(new(new DateTime(2027, 1, 9, 18, 30, 0), "OWNER", "Sí, sin problema."));
        await servicio.ActualizarReservaAsync(id);
        Assert.Empty(await servicio.NoVistosAsync("T01"));

        // Uno nuevo sin contestar, y abrir «Mensajes de la reserva…» lo da por visto.
        avaibook.Conversaciones["998877"].Add(new(new DateTime(2027, 1, 10, 9, 0, 0), "GUEST", "¿Dónde aparco?"));
        await servicio.ActualizarReservaAsync(id);
        Assert.Single(await servicio.NoVistosAsync("T01"));
        await servicio.MarcarVistosAsync(id);
        Assert.Empty(await servicio.NoVistosAsync("T01"));
    }

    [Fact]
    public async Task LaRespuestaSeEnviaAlChatDeLaReservaYSaleEnLaConversacion()
    {
        var origen = await PrepararAsync();
        var id = await VentaAsync(origen, new DateTime(2027, 1, 12), 3, "998877");
        var avaibook = new AvaibookFalso { FechaEnvio = _reloj.Ahora };
        avaibook.Conversaciones["998877"] = [new(new DateTime(2027, 1, 9, 18, 0, 0), "GUEST", "¿Puedo llegar a las 22:00?")];
        var servicio = new ServicioMensajesAvaibook(Bd, avaibook, _reloj);
        await servicio.ActualizarReservaAsync(id);
        Assert.Single(await servicio.NoVistosAsync("T01"));

        var r = await servicio.ResponderAsync(id, "  Sí, sin problema.  ");
        Assert.True(r.EsCorrecto, string.Join(" ", r.Errores.Select(e => e.Mensaje)));
        Assert.Equal("Enviado por Avaibook.", r.Valor);
        Assert.Equal(("998877", "Sí, sin problema."), Assert.Single(avaibook.Enviados));
        var mensajes = await servicio.MensajesAsync(id);
        Assert.Equal(2, mensajes.Count);
        Assert.Equal((MensajeAvaibook.Nosotros, "Sí, sin problema."), (mensajes[^1].Remitente, mensajes[^1].Texto));
        Assert.Empty(await servicio.NoVistosAsync("T01"));
    }

    [Fact]
    public async Task LaRespuestaVaciaLargaSinApiOSinConexionNoSeEnvia()
    {
        var origen = await PrepararAsync();
        var conApi = await VentaAsync(origen, new DateTime(2027, 1, 12), 3, "998877");
        var sinApi = await VentaAsync(origen, new DateTime(2027, 1, 14), 2, null);
        var avaibook = new AvaibookFalso();
        var servicio = new ServicioMensajesAvaibook(Bd, avaibook, _reloj);

        Assert.Equal("Avaibook.RespuestaVacia", (await servicio.ResponderAsync(conApi, "   ")).Errores.Single().Codigo);
        Assert.Equal("Avaibook.RespuestaLarga", (await servicio.ResponderAsync(conApi, new string('a', ServicioMensajesAvaibook.LongitudMaximaRespuesta + 1))).Errores.Single().Codigo);
        Assert.Equal("Avaibook.SinIdReserva", (await servicio.ResponderAsync(sinApi, "Hola")).Errores.Single().Codigo);
        Assert.Equal("Ventas.NoExiste", (await servicio.ResponderAsync(999999, "Hola")).Errores.Single().Codigo);
        avaibook.FalloEnvio = new Error("Avaibook.TokenNoValido", "No vale.", null, null, null);
        Assert.Equal("Avaibook.TokenNoValido", (await servicio.ResponderAsync(conApi, "Hola")).Errores.Single().Codigo);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConexionesAvaibook SET Activa = False"));
        Assert.Equal("Avaibook.SinConexion", (await servicio.ResponderAsync(conApi, "Hola")).Errores.Single().Codigo);
        Assert.Empty(avaibook.Enviados);
    }

    [Fact]
    public async Task CadaDiezMinutosSeLeenLasLlegadasDeUnMesLasEnCursoYLasSalidasDeUnaSemana()
    {
        var origen = await PrepararAsync();
        await VentaAsync(origen, new DateTime(2027, 1, 30), 3, "llega-en-20-dias");
        await VentaAsync(origen, new DateTime(2027, 1, 8), 5, "en-curso");
        await VentaAsync(origen, new DateTime(2026, 12, 30), 6, "salio-hace-5-dias");
        await VentaAsync(origen, new DateTime(2027, 3, 1), 3, "llega-en-50-dias");
        await VentaAsync(origen, new DateTime(2026, 12, 20), 3, "salio-hace-18-dias");
        await VentaAsync(origen, new DateTime(2027, 1, 15), 3, null);
        var avaibook = new AvaibookFalso();

        var r = await new ServicioMensajesAvaibook(Bd, avaibook, _reloj).ActualizarRecientesAsync("T01");

        Assert.Equal(3, r.Reservas);
        Assert.Equal(["salio-hace-5-dias", "en-curso", "llega-en-20-dias"], avaibook.Leidas);

        // El token rechazado para la vuelta en la primera reserva; sin conexión activa, ni se intenta.
        avaibook.Leidas.Clear();
        avaibook.Fallo = new Error("Avaibook.TokenNoValido", "Avaibook no acepta el token.", null, null, "Cámbialo.");
        var fallo = await new ServicioMensajesAvaibook(Bd, avaibook, _reloj).ActualizarRecientesAsync("T01");
        Assert.Equal((0, 1), (fallo.Reservas, fallo.Errores.Count));
        Assert.Single(avaibook.Leidas);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ConexionesAvaibook SET Activa = False"));
        avaibook.Leidas.Clear();
        Assert.Equal(0, (await new ServicioMensajesAvaibook(Bd, avaibook, _reloj).ActualizarRecientesAsync("T01")).Reservas);
        Assert.Empty(avaibook.Leidas);
    }

    [Fact]
    public async Task ElWhatsAppDeLaFichaSeGuardaNormalizadoOSeRechaza()
    {
        var origen = await PrepararAsync();
        var id = await VentaAsync(origen, new DateTime(2027, 1, 12), 2, "1");
        var ventas = new ServicioVentas(Bd, null!, null!, null!);

        Assert.True((await ventas.GuardarMovilWhatsAppAsync(id, "+44 7700 900123")).EsCorrecto);
        Assert.Equal(("+447700900123", true), ((await LeerAsync(id)).MovilWhatsApp, (await LeerAsync(id)).MovilWhatsAppManual));
        Assert.Equal("Ventas.WhatsAppNoValido", (await ventas.GuardarMovilWhatsAppAsync(id, "91 234 56 78")).Errores.Single().Codigo);
        Assert.Equal("+447700900123", (await LeerAsync(id)).MovilWhatsApp);
        Assert.True((await ventas.GuardarMovilWhatsAppAsync(id, " ")).EsCorrecto);
        Assert.Null((await LeerAsync(id)).MovilWhatsApp);
    }

    private sealed class AvaibookFalso : IClienteAvaibook
    {
        public Dictionary<string, List<MensajeAvaibookApi>> Conversaciones { get; } = [];
        public List<string> Leidas { get; } = [];
        public Error? Fallo { get; set; }

        public Task<Resultado<IReadOnlyList<ReservaAvaibook>>> ReservasAsync(string direccion, string token, DateTime d, DateTime h, CancellationToken c = default) =>
            throw new InvalidOperationException("La prueba no importa.");

        /// <summary>Lo «enviado»: no sale nada a Avaibook, se apunta y, si no falla, aparece en la conversación como nuestro.</summary>
        public List<(string IdReserva, string Mensaje)> Enviados { get; } = [];
        public Error? FalloEnvio { get; set; }
        public DateTime FechaEnvio { get; set; }

        public Task<Resultado> EnviarMensajeAsync(string direccion, string token, string idReserva, string mensaje, CancellationToken c = default)
        {
            if (FalloEnvio is { } f) return Task.FromResult(Resultado.Fallo(f));
            Enviados.Add((idReserva, mensaje));
            if (!Conversaciones.TryGetValue(idReserva, out var conv)) Conversaciones[idReserva] = conv = [];
            conv.Add(new(FechaEnvio, "OWNER", mensaje));
            return Task.FromResult(Resultado.Correcto());
        }

        public Task<Resultado<PaginaMensajesAvaibook>> MensajesAsync(string direccion, string token, string idReserva, int pagina, CancellationToken c = default)
        {
            Leidas.Add(idReserva);
            if (Fallo is { } f) return Task.FromResult(Resultado<PaginaMensajesAvaibook>.Fallo(f));
            return Task.FromResult(Resultado<PaginaMensajesAvaibook>.Correcto(new(Conversaciones.GetValueOrDefault(idReserva)?.ToList() ?? [], false)));
        }
    }
}
