namespace ProConta.UI.Base.Envios;

/// <summary>
/// Un documento para mandar por WhatsApp a un tercero (integraciones/whatsapp E4): el PDF en disco, el nombre con que lo verá el cliente, qué es
/// («la factura F2026-0142»), de dónde sale (Factura, Contrato, CertificadoEmpadronamiento, Certificado) y valores para los huecos de la plantilla
/// que se llamen igual (nombre, numero, importe, fecha…). Si el PDF está en el gestor documental y se sabe su documento, va en IdDocumento; si no,
/// se busca por la ruta.
/// </summary>
public sealed record DocumentoEnvio(int IdTercero, string NombreTercero, string Ruta, string NombreFichero, string Descripcion, string TipoOrigen, int? IdOrigen)
{
    public int? IdDocumento { get; init; }
    public IReadOnlyDictionary<string, string> Sugerencias { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// Un aviso por WhatsApp sin ventana (integraciones/whatsapp E4b): la plantilla por su nombre (aviso_revision_renta, aviso_recibo_devuelto,
/// mandato_sepa), sus valores en el orden de los huecos {{1}}, {{2}}… y de dónde sale (RevisionRenta, ReciboDevuelto, MandatoSepa). El mandato
/// lleva el PDF en <see cref="Documento"/>.
/// </summary>
public sealed record AvisoEnvio(int IdTercero, string Plantilla, IReadOnlyList<string> Valores, string TipoOrigen, int? IdOrigen)
{
    public DocumentoEnvio? Documento { get; init; }
}

/// <summary>
/// El canal WhatsApp para los módulos que mandan documentos (facturación, contratos, certificados): lo da la ventana principal cuando la
/// sociedad tiene WhatsApp; sin él, los botones «Enviar por WhatsApp…» no aparecen.
/// </summary>
/// <summary>
/// «Enviar WhatsApp…» desde una reserva (integraciones/whatsapp E5): su móvil de WhatsApp, el nombre del huésped y los valores de la plantilla de
/// saludo contacto_reserva_llegada (huésped, piso, entrada, salida y empresa) por si han pasado más de 24 horas desde su último mensaje.
/// </summary>
public sealed record ReservaEnvio(int IdReserva, string Nombre, string Movil, IReadOnlyList<string> ValoresContacto);

/// <summary>Un WhatsApp de una reserva para su historial conjunto con Avaibook: cuándo, si lo escribió el huésped, el texto y su estado.</summary>
public sealed record MensajeReservaWhatsApp(DateTime Fecha, bool DelHuesped, string Texto, string? Estado);

public interface IEnvioWhatsApp
{
    /// <summary>
    /// «Enviar WhatsApp…» a una reserva: dentro de las 24 horas desde el último mensaje del huésped, abre su conversación para escribir; fuera, enseña
    /// la plantilla de saludo y la manda si se confirma. Devuelve true si se ha enviado o abierto.
    /// </summary>
    Task<bool> EnviarAReservaAsync(ReservaEnvio reserva);

    /// <summary>Los WhatsApp de una reserva: los asignados a ella y los de su móvil cerca de sus fechas.</summary>
    Task<IReadOnlyList<MensajeReservaWhatsApp>> MensajesDeReservaAsync(int idReserva, string? movil, DateTime entrada, DateTime salida);

    /// <summary>La sociedad tiene la conexión de WhatsApp activa y lista para enviar.</summary>
    Task<bool> DisponibleAsync();

    /// <summary>
    /// Ventana de 24 horas del móvil de una reserva: null si se le puede escribir texto libre ahora; si no, el motivo para enseñarlo junto a la caja
    /// de respuesta de «Mensajes de la reserva…».
    /// </summary>
    Task<string?> MotivoSinTextoLibreAsync(string movil) => Task.FromResult<string?>("No se puede escribir por WhatsApp desde aquí.");

    /// <summary>
    /// Responde con texto libre al móvil de una reserva desde «Mensajes de la reserva…» (dentro de las 24 horas): lo deja en la conversación de la
    /// reserva. Devuelve el medio («WhatsApp a +34…») o el error.
    /// </summary>
    Task<ProConta.Nucleo.Resultados.Resultado<string>> ResponderAReservaAsync(int idReserva, string movil, string texto) =>
        Task.FromResult(ProConta.Nucleo.Resultados.Resultado<string>.Fallo(new ProConta.Nucleo.Resultados.Error("WhatsApp.NoDisponible", "WhatsApp no está disponible.", "WhatsApp", null, null)));

    /// <summary>Abre «Enviar por WhatsApp…» con el documento en la cabecera de la plantilla; true si se ha enviado.</summary>
    Task<bool> EnviarDocumentoAsync(DocumentoEnvio documento);

    /// <summary>
    /// Manda un aviso sin ventana al primer móvil del tercero con la casilla WhatsApp; devuelve el medio («WhatsApp a +34…») o el error. Si no tiene
    /// móvil con la casilla, el error lleva el código <see cref="ErrorSinMovil"/> para mandarlo por correo.
    /// </summary>
    Task<ProConta.Nucleo.Resultados.Resultado<string>> EnviarAvisoAsync(AvisoEnvio aviso);

    public const string ErrorSinMovil = "WhatsApp.SinMovil";
}
