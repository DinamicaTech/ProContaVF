using ProConta.Nucleo.Resultados;

namespace ProConta.Nucleo.Mensajeria;

/// <summary>
/// WhatsApp con la gente de la casa (integraciones/avaibook): avisos con plantilla a un tercero, respuestas en texto libre a quien acaba de escribir y la
/// recogida de lo recibido, para que las ventas (cierre de las reservas del día, comando «bloquea») lo usen sin depender del módulo de WhatsApp. Lo
/// implementa WhatsApp y lo pone quien arranca el programa o el agente.
/// </summary>
public interface IWhatsAppCasa
{
    /// <summary>Si la sociedad tiene WhatsApp activo para enviar.</summary>
    Task<bool> DisponibleAsync(string idSociedad);

    /// <summary>Manda la plantilla aprobada de ese nombre al primer móvil con la casilla WhatsApp del tercero. Devuelve «WhatsApp a +34…».</summary>
    Task<Resultado<string>> EnviarAvisoAsync(string idSociedad, int idTercero, string plantilla, IReadOnlyList<string> valores, string tipoOrigen, string operador,
        CancellationToken cancelacion = default);

    /// <summary>Texto libre a un móvil dentro de las 24 horas desde su último mensaje.</summary>
    Task<Resultado<string>> ResponderAsync(string idSociedad, string movil, string texto, string operador, CancellationToken cancelacion = default);

    /// <summary>Los móviles con la casilla WhatsApp del tercero, normalizados como los guarda la recepción (34600…).</summary>
    Task<IReadOnlyList<string>> MovilesAsync(int idTercero);

    /// <summary>Recoge del intermediario los mensajes recibidos (lo que hace el programa cada dos minutos).</summary>
    Task<Resultado> RecogerAsync(string idSociedad, CancellationToken cancelacion = default);
}
