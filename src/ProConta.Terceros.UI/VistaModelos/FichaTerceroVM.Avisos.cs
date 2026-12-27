using ProConta.Terceros.UI.Logica;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>
/// Canal de los avisos del tercero (integraciones/whatsapp E4b, propietario 2026-12-27 17:31): correo o WhatsApp, para la subida IPC/IRAV, el
/// recibo devuelto y el mandato SEPA. Con WhatsApp hace falta un móvil con la casilla WhatsApp; si no lo tiene, el aviso va por correo.
/// </summary>
public sealed partial class FichaTerceroVM
{
    public IReadOnlyList<Opcion> CanalesAvisoLista { get; } =
        [new(CanalesAviso.Correo, "Correo"), new(CanalesAviso.WhatsApp, "WhatsApp")];

    /// <summary>Correo o WhatsApp.</summary>
    public string AvisosPor
    {
        get => CanalesAviso.Texto(T.AvisosPor);
        set
        {
            var nuevo = CanalesAviso.Guardar(value);
            if (nuevo == CanalesAviso.Guardar(T.AvisosPor)) return;
            T.AvisosPor = nuevo;
            Avisar(nameof(AvisosPor), nameof(AyudaAvisosPor));
            CambiadoAqui(nameof(AvisosPor));
        }
    }

    /// <summary>Lo que pasará con los avisos, según el canal y los móviles con la casilla WhatsApp.</summary>
    public string AyudaAvisosPor => CanalesAviso.Guardar(T.AvisosPor) is null
        ? "Los avisos (subida IPC/IRAV, recibo devuelto, mandato SEPA) le llegan por correo, a los emails marcados para facturas."
        : Telefonos.Any(t => t.WhatsApp && t.Activo)
            ? "Los avisos (subida IPC/IRAV, recibo devuelto, mandato SEPA) le llegan por WhatsApp, al primer móvil activo con la casilla WhatsApp."
            : "⚠ Ningún teléfono activo tiene la casilla WhatsApp: mientras no la marques, los avisos le llegarán por correo.";
}
