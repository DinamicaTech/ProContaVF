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
/// El canal WhatsApp para los módulos que mandan documentos (facturación, contratos, certificados): lo da la ventana principal cuando la
/// sociedad tiene WhatsApp; sin él, los botones «Enviar por WhatsApp…» no aparecen.
/// </summary>
public interface IEnvioWhatsApp
{
    /// <summary>La sociedad tiene la conexión de WhatsApp activa y lista para enviar.</summary>
    Task<bool> DisponibleAsync();

    /// <summary>Abre «Enviar por WhatsApp…» con el documento en la cabecera de la plantilla; true si se ha enviado.</summary>
    Task<bool> EnviarDocumentoAsync(DocumentoEnvio documento);
}
