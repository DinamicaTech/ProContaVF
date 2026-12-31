using System.IO;
using ProConta.UI.Base.Envios;

namespace ProConta.App;

/// <summary>
/// El canal WhatsApp de los módulos que mandan documentos (integraciones/whatsapp E4): lee el PDF, busca su documento en el gestor documental si el
/// módulo no lo da (para abrirlo después desde la conversación) y abre «Enviar por WhatsApp…» con él.
/// </summary>
internal sealed class EnvioWhatsAppVentana(ProConta.WhatsApp.UI.ModuloWhatsApp whatsApp, ProConta.Documentos.ServicioDocumentos documentos, string idSociedad,
    Action<string>? abrirChat = null) : IEnvioWhatsApp
{
    public Task<bool> EnviarAReservaAsync(ReservaEnvio r) => whatsApp.EnviarAReservaAsync(r.IdReserva, r.Nombre, r.Movil, r.ValoresContacto, abrirChat);

    public async Task<IReadOnlyList<MensajeReservaWhatsApp>> MensajesDeReservaAsync(int idReserva, string? movil, DateTime entrada, DateTime salida) =>
        (await whatsApp.MensajesDeReservaAsync(idReserva, movil, entrada, salida))
            .Select(m => new MensajeReservaWhatsApp(m.Fecha, !m.Enviado, m.Texto, m.Enviado ? ProConta.WhatsApp.UI.ModuloWhatsApp.TextoEstado(m) : null)).ToList();

    private static void Fallo(string mensaje, string causa, string accion, string? detalle = null) =>
        ProConta.UI.Base.Controles.ServicioMensajes.MostrarErrores(System.Windows.Application.Current?.MainWindow, "Enviar por WhatsApp",
            [new ProConta.Nucleo.Resultados.Error("WhatsApp.SinPdf", mensaje, "WhatsApp", causa, accion, detalle)]);

    public Task<bool> DisponibleAsync() => whatsApp.DisponibleAsync();

    public Task<string?> MotivoSinTextoLibreAsync(string movil) => whatsApp.MotivoSinTextoLibreAsync(movil);

    public Task<ProConta.Nucleo.Resultados.Resultado<string>> ResponderAReservaAsync(int idReserva, string movil, string texto) =>
        whatsApp.ResponderAReservaAsync(idReserva, movil, texto);

    public async Task<ProConta.Nucleo.Resultados.Resultado<string>> EnviarAvisoAsync(AvisoEnvio a)
    {
        ProConta.WhatsApp.DocumentoWhatsApp? documento = null;
        if (a.Documento is { } d)
        {
            try
            {
                var idDocumento = d.IdDocumento;
                try { idDocumento ??= await documentos.IdEnRutaAsync(idSociedad, d.Ruta); }
                catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException) { }
                documento = new ProConta.WhatsApp.DocumentoWhatsApp(await File.ReadAllBytesAsync(d.Ruta), d.NombreFichero, d.Descripcion, d.TipoOrigen, d.IdOrigen, idDocumento);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return ProConta.Nucleo.Resultados.Resultado<string>.Fallo(new ProConta.Nucleo.Resultados.Error("WhatsApp.SinPdf", $"No he podido leer el PDF de {d.Descripcion}.", "WhatsApp",
                    "Está abierto en otro programa que lo bloquea o no tienes permiso para leerlo.", "Ciérralo y repite el envío.", ex.Message));
            }
        }
        return await whatsApp.EnviarAvisoAsync(a.IdTercero, a.Plantilla, a.Valores, a.TipoOrigen, a.IdOrigen, documento);
    }

    public async Task<bool> EnviarDocumentoAsync(DocumentoEnvio d)
    {
        var ruta = d.Ruta;
        var idDocumento = d.IdDocumento;
        if (string.IsNullOrWhiteSpace(ruta) && idDocumento is int id && await documentos.LeerAsync(id) is { Vigente: { } v }) ruta = v.RutaCompleta;
        if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
        {
            Fallo($"No encuentro el PDF de {d.Descripcion}.", string.IsNullOrWhiteSpace(ruta) ? "El documento no tiene ningún fichero." : $"No está el fichero {ruta}.",
                "Vuelve a generarlo y repite el envío.");
            return false;
        }
        byte[] contenido;
        try { contenido = await File.ReadAllBytesAsync(ruta); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fallo($"No he podido leer el PDF de {d.Descripcion}.", "Está abierto en otro programa que lo bloquea o no tienes permiso para leerlo.", "Ciérralo y repite el envío.", ex.Message);
            return false;
        }
        try { idDocumento ??= await documentos.IdEnRutaAsync(idSociedad, ruta); }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException) { }
        return await whatsApp.EnviarDocumentoAsync(d.IdTercero, d.NombreTercero,
            new ProConta.WhatsApp.DocumentoWhatsApp(contenido, d.NombreFichero, d.Descripcion, d.TipoOrigen, d.IdOrigen, idDocumento)
            {
                Sugerencias = d.Sugerencias,
                // Desde Documentos puede ir un Word o un Excel, no solo el PDF (integraciones/whatsapp E7c).
                TipoContenido = ProConta.WhatsApp.ServicioWhatsApp.TipoDocumentoAdmitido(d.NombreFichero) ?? "application/pdf",
            });
    }
}
