using ProConta.Nucleo.Resultados;

namespace ProConta.Nucleo.Mensajeria;

/// <summary>
/// Envío por WhatsApp al móvil de una reserva (integraciones/whatsapp E5), para que las ventas (enlace de la tasa, código de acceso) lo usen sin
/// depender del módulo de WhatsApp: lo implementa WhatsApp y lo pone quien arranca el programa o el agente.
/// </summary>
public interface IEnvioWhatsAppReservas
{
    /// <summary>Si la sociedad tiene WhatsApp activo para enviar: sin él, los mensajes van solo por Avaibook, sin avisar de nada.</summary>
    Task<bool> DisponibleAsync(string idSociedad);

    /// <summary>
    /// Manda la plantilla aprobada de ese nombre, en el idioma del móvil (español si es +34; si no, inglés), con los valores en el orden de sus huecos,
    /// y la apunta en la conversación de la reserva con su origen. Devuelve «WhatsApp a +34…».
    /// </summary>
    Task<Resultado<string>> EnviarPlantillaAsync(string idSociedad, int idReserva, string movil, string plantilla, IReadOnlyList<string> valores,
        string tipoOrigen, string operador, CancellationToken cancelacion = default);
}
