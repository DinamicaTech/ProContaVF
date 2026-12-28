using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;

namespace ProConta.WhatsApp;

/// <summary>
/// El envío por WhatsApp que usan las ventas para el enlace de la tasa y el código de acceso (integraciones/whatsapp E5), en el programa y en el agente.
/// </summary>
public sealed class EnvioWhatsAppReservas(ServicioWhatsApp servicio) : IEnvioWhatsAppReservas
{
    public async Task<bool> DisponibleAsync(string idSociedad) => (await servicio.ConexionAsync(idSociedad))?.PuedeEnviar == true;

    public async Task<Resultado<string>> EnviarPlantillaAsync(string idSociedad, int idReserva, string movil, string plantilla, IReadOnlyList<string> valores,
        string tipoOrigen, string operador, CancellationToken cancelacion = default)
    {
        var r = await servicio.EnviarPlantillaAReservaAsync(idSociedad, idReserva, movil, plantilla, valores, tipoOrigen, operador, cancelacion);
        return r.EsCorrecto ? Resultado<string>.Correcto($"WhatsApp a {ConversacionWhatsApp.MovilVisible(r.Valor.Movil)}") : Resultado<string>.Fallo(r.Errores);
    }
}
