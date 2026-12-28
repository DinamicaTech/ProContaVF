using ProConta.Nucleo.Resultados;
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

/// <summary>Lo que se vuelve a leer al actualizar la ventana: los mensajes y los avisos de la cabecera.</summary>
public sealed record ContenidoMensajesReserva(IReadOnlyList<LineaMensajeReserva> Lineas, IReadOnlyList<string> Avisos);

/// <summary>
/// «Mensajes de la reserva…»: la conversación de Avaibook (leída al abrir, con Airbnb, Booking y las demás plataformas) y los WhatsApp de la reserva,
/// por fecha, cada uno con su canal. Con <see cref="Responder"/>, una caja al pie para contestar por Avaibook o por WhatsApp (propietario
/// 2026-12-28 12:04), por defecto por el canal del último mensaje del huésped, sin confirmación (2A); la ventana se actualiza cada minuto (3A).
/// </summary>
public sealed class MensajesReservaVM(string titulo, string resumen, IReadOnlyList<LineaMensajeReserva> lineas, IReadOnlyList<string> avisos, bool puedeEnviarWhatsApp)
{
    /// <summary>Cada cuánto se vuelve a leer la conversación con la ventana abierta.</summary>
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

    public string Titulo { get; } = titulo;
    public string Resumen { get; } = resumen;
    public IReadOnlyList<LineaMensajeReserva> Lineas { get; private set; } = Ordenar(lineas);
    public IReadOnlyList<string> Avisos { get; private set; } = avisos;
    public bool PuedeEnviarWhatsApp { get; } = puedeEnviarWhatsApp;
    public bool SinMensajes => Lineas.Count == 0;

    /// <summary>Canales por los que se puede responder (Avaibook si la reserva viene de su API; WhatsApp si la reserva tiene móvil y hay conexión).</summary>
    public IReadOnlyList<string> Canales { get; init; } = [];

    /// <summary>Vuelve a leer los mensajes (Avaibook y WhatsApp); null, la ventana no se actualiza sola.</summary>
    public Func<Task<ContenidoMensajesReserva>>? Recargar { get; init; }

    /// <summary>Manda una respuesta (canal, texto); devuelve lo que se dice debajo de la caja o el error. Null, no hay caja.</summary>
    public Func<string, string, Task<Resultado<string>>>? Responder { get; init; }

    /// <summary>Null si por WhatsApp se puede escribir texto libre ahora; si no, por qué (fuera de las 24 horas).</summary>
    public Func<Task<string?>>? MotivoSinWhatsApp { get; init; }

    /// <summary>Lo que hace la ventana tras cada relectura (mirar otra vez la ventana de 24 horas de WhatsApp).</summary>
    public Func<Task>? TrasRecargar { get; set; }

    public bool PuedeResponder => Responder is not null && Canales.Count > 0;

    /// <summary>El canal del último mensaje del huésped, si se puede responder por él; si no, el primero que haya.</summary>
    public string? CanalPorDefecto => CanalPorDefectoDe(Lineas, Canales);

    public static string? CanalPorDefectoDe(IReadOnlyList<LineaMensajeReserva> lineas, IReadOnlyList<string> canales) =>
        lineas.Where(l => l.DelHuesped).OrderBy(l => l.Fecha).LastOrDefault()?.Canal is { } c && canales.Contains(c) ? c : canales.FirstOrDefault();

    /// <summary>Vuelve a leer la conversación; true si ha cambiado algo.</summary>
    public async Task<bool> RecargarAsync()
    {
        if (Recargar is null) return false;
        var c = await Recargar();
        var nuevas = Ordenar(c.Lineas);
        var cambia = nuevas.Count != Lineas.Count || !nuevas.SequenceEqual(Lineas) || !c.Avisos.SequenceEqual(Avisos);
        Lineas = nuevas;
        Avisos = c.Avisos;
        return cambia;
    }

    /// <summary>Manda la respuesta por ese canal; si sale bien, vuelve a leer la conversación para que se vea.</summary>
    public async Task<Resultado<string>> ResponderAsync(string canal, string texto)
    {
        if (Responder is null) return Resultado<string>.Fallo(new Error("Ventas.SinRespuesta", "Desde aquí no se puede responder.", null, null, null));
        if (string.IsNullOrWhiteSpace(texto))
            return Resultado<string>.Fallo(new Error("Ventas.RespuestaVacia", "Escribe el mensaje antes de enviarlo.", null, "El mensaje está vacío.", "Escribe el texto en la caja de abajo."));
        var r = await Responder(canal, texto.Trim());
        if (r.EsCorrecto) await RecargarAsync();
        return r;
    }

    private static IReadOnlyList<LineaMensajeReserva> Ordenar(IReadOnlyList<LineaMensajeReserva> lineas) => lineas.OrderBy(l => l.Fecha).ToList();
}
