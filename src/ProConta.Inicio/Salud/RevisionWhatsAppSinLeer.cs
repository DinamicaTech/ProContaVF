using System.Globalization;

namespace ProConta.Inicio.Salud;

/// <summary>Una conversación de WhatsApp con mensajes sin leer: a quién es (o el número) y cuántos.</summary>
public sealed record WhatsAppSinLeer(string Nombre, int Mensajes, bool SinAsignar);

/// <summary>Mensajes de WhatsApp recibidos que nadie ha abierto en la pantalla de WhatsApp ni en la ficha (integraciones/whatsapp E3).</summary>
public sealed class RevisionWhatsAppSinLeer : IRevisionSalud
{
    public const string Nodo_ = "integraciones/whatsapp";

    public string Clave => "whatsapp-sin-leer";
    public string Nombre => "WhatsApp sin leer";
    public string Nodo => Nodo_;

    private static readonly DestinoSalud Destino = new(PantallaSalud.WhatsApp, "Correo › WhatsApp");

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c) =>
        Evaluar(await fuente.WhatsAppSinLeerAsync(ctx.IdSociedad, c));

    public static HallazgosSalud Evaluar(IReadOnlyList<WhatsAppSinLeer>? sinLeer)
    {
        if (sinLeer is null) return HallazgosSalud.Nada;
        if (sinLeer.Count == 0) return HallazgosSalud.Correcta("WhatsApp al día: no hay mensajes sin leer", Nodo_);
        var mensajes = sinLeer.Sum(x => x.Mensajes);
        var sinAsignar = sinLeer.Count(x => x.SinAsignar);
        var lista = string.Join(", ", sinLeer.Take(3).Select(x => $"{x.Nombre} ({x.Mensajes.ToString(CultureInfo.InvariantCulture)})")) + (sinLeer.Count > 3 ? $" y {sinLeer.Count - 3} más" : "");
        return HallazgosSalud.De(new ElementoSalud("whatsapp-sin-leer", TipoSalud.Aviso, GravedadSalud.Atencion,
            mensajes == 1 ? "Un WhatsApp sin leer" : $"{mensajes} WhatsApp sin leer",
            $"{lista}." + (sinAsignar == 0 ? "" : sinAsignar == 1 ? " Uno es de un número sin asignar." : $" {sinAsignar} son de números sin asignar."),
            null, Destino, Nodo_,
            "Han llegado mensajes al número de WhatsApp de la sociedad que todavía no se han abierto en la pantalla de WhatsApp ni en la ficha del tercero.",
            "Abre Correo › WhatsApp y elige cada conversación con número verde; si es de un número sin asignar, asígnala a su tercero o a su reserva. " +
            "Recuerda que solo puedes contestar con texto libre dentro de las 24 horas desde su último mensaje.")
        { Cantidad = mensajes });
    }
}
