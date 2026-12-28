using ProConta.Facturacion.UI.VistaModelos;
using ProConta.Nucleo.Resultados;

namespace ProConta.UI.Base.Tests;

/// <summary>
/// Caja de respuesta de «Mensajes de la reserva…» (propietario 2026-12-28 12:04-12:05): canal por defecto el del último mensaje del huésped, envío
/// sin confirmación y relectura de la conversación tras enviar y cada minuto. Envío y lectura falsos, en memoria.
/// </summary>
[Trait("Area", "UIBase")]
public class MensajesReservaVMTests
{
    private static LineaMensajeReserva L(int hora, string canal, bool huesped, string texto = "x") => new(new DateTime(2027, 1, 10, hora, 0, 0), canal, huesped, texto, null);

    [Fact]
    public void ElCanalPorDefectoEsElDelUltimoMensajeDelHuesped()
    {
        string[] ambos = [LineaMensajeReserva.Avaibook, LineaMensajeReserva.WhatsApp];
        Assert.Equal(LineaMensajeReserva.WhatsApp, MensajesReservaVM.CanalPorDefectoDe(
            [L(9, LineaMensajeReserva.Avaibook, true), L(10, LineaMensajeReserva.WhatsApp, true), L(11, LineaMensajeReserva.Avaibook, false)], ambos));
        Assert.Equal(LineaMensajeReserva.Avaibook, MensajesReservaVM.CanalPorDefectoDe(
            [L(12, LineaMensajeReserva.Avaibook, true), L(10, LineaMensajeReserva.WhatsApp, true)], ambos));
        // Sin mensajes del huésped, o si su canal no está disponible, el primero que haya.
        Assert.Equal(LineaMensajeReserva.Avaibook, MensajesReservaVM.CanalPorDefectoDe([L(9, LineaMensajeReserva.WhatsApp, false)], ambos));
        Assert.Equal(LineaMensajeReserva.Avaibook, MensajesReservaVM.CanalPorDefectoDe([L(9, LineaMensajeReserva.WhatsApp, true)], [LineaMensajeReserva.Avaibook]));
        Assert.Null(MensajesReservaVM.CanalPorDefectoDe([L(9, LineaMensajeReserva.WhatsApp, true)], []));
    }

    [Fact]
    public async Task AlResponderSeEnviaPorElCanalYSeVuelveALeerLaConversacion()
    {
        var conversacion = new List<LineaMensajeReserva> { L(9, LineaMensajeReserva.Avaibook, true, "¿Hay cuna?") };
        var enviados = new List<(string, string)>();
        var vm = new MensajesReservaVM("t", "r", conversacion.ToList(), [], true)
        {
            Canales = [LineaMensajeReserva.Avaibook, LineaMensajeReserva.WhatsApp],
            Recargar = () => Task.FromResult(new ContenidoMensajesReserva(conversacion.ToList(), [])),
            Responder = (canal, texto) =>
            {
                enviados.Add((canal, texto));
                conversacion.Add(L(13, canal, false, texto));
                return Task.FromResult(Resultado<string>.Correcto("Enviado por Avaibook."));
            },
        };
        Assert.True(vm.PuedeResponder);
        Assert.Equal(LineaMensajeReserva.Avaibook, vm.CanalPorDefecto);

        Assert.Equal("Ventas.RespuestaVacia", (await vm.ResponderAsync(LineaMensajeReserva.Avaibook, "  ")).Errores.Single().Codigo);
        Assert.Empty(enviados);

        var r = await vm.ResponderAsync(LineaMensajeReserva.Avaibook, " Sí, la dejamos montada. ");
        Assert.True(r.EsCorrecto);
        Assert.Equal((LineaMensajeReserva.Avaibook, "Sí, la dejamos montada."), Assert.Single(enviados));
        Assert.Equal("Sí, la dejamos montada.", vm.Lineas[^1].Texto);
        Assert.False(vm.Lineas[^1].DelHuesped);
    }

    [Fact]
    public async Task LaRelecturaDiceSiHaCambiadoAlgo()
    {
        var conversacion = new List<LineaMensajeReserva> { L(9, LineaMensajeReserva.Avaibook, true) };
        var vm = new MensajesReservaVM("t", "r", conversacion.ToList(), [], false)
        {
            Recargar = () => Task.FromResult(new ContenidoMensajesReserva(conversacion.ToList(), [])),
        };
        Assert.False(vm.PuedeResponder);
        Assert.False(await vm.RecargarAsync());
        conversacion.Add(L(8, LineaMensajeReserva.WhatsApp, true, "antes"));
        Assert.True(await vm.RecargarAsync());
        Assert.Equal("antes", vm.Lineas[0].Texto);
        Assert.False(await vm.RecargarAsync());
    }
}
