using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Un mensaje del historial conjunto de una reserva: de Avaibook (y sus plataformas) o de WhatsApp (integraciones/whatsapp E5).</summary>
public sealed record LineaMensajeReserva(DateTime Fecha, string Canal, bool DelHuesped, string Texto, string? Detalle)
{
    public const string Avaibook = "Avaibook", WhatsApp = "WhatsApp";

    public bool EsWhatsApp => Canal == WhatsApp;

    /// <summary>«WhatsApp · Huésped · 27/12/2026 18:30 · Leído».</summary>
    public string Cabecera => $"{Canal} · {(DelHuesped ? "Huésped" : "Nosotros")} · {Formatos.Fecha(Fecha)} {Fecha:HH:mm}" + (Detalle is { Length: > 0 } d ? $" · {d}" : "");
}

/// <summary>
/// «Mensajes de la reserva…»: la conversación de Avaibook (leída al abrir, con Airbnb, Booking y las demás plataformas) y los WhatsApp de la reserva,
/// por fecha, cada uno con su canal.
/// </summary>
public sealed class MensajesReservaVM(string titulo, string resumen, IReadOnlyList<LineaMensajeReserva> lineas, IReadOnlyList<string> avisos, bool puedeEnviarWhatsApp)
{
    public string Titulo { get; } = titulo;
    public string Resumen { get; } = resumen;
    public IReadOnlyList<LineaMensajeReserva> Lineas { get; } = lineas.OrderBy(l => l.Fecha).ToList();
    public IReadOnlyList<string> Avisos { get; } = avisos;
    public bool PuedeEnviarWhatsApp { get; } = puedeEnviarWhatsApp;
    public bool SinMensajes => Lineas.Count == 0;
}
