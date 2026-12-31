using System.IO;
using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Documentos.UI;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Envios;

namespace ProConta.App;

/// <summary>
/// «Enviar por correo…» y «Enviar por WhatsApp…» de Documentos (integraciones/whatsapp E7c, propietario 2026-12-31 12:13). El destinatario es el
/// tercero de la ficha o los vinculados a los documentos (y los arrendatarios de su contrato); si no hay ninguno, el buscador de terceros. Por correo,
/// un mensaje con todos los documentos y el email principal de cada destinatario, que se puede cambiar en el compositor. Por WhatsApp, un mensaje
/// por documento con la ventana de siempre (sin plantilla si el cliente escribió hace menos de 24 horas; si no, envio_documento).
/// </summary>
internal sealed class EnvioDocumentosVentana(IBaseDatos bd, IEnvioCorreoInteractivo correo, IEnvioWhatsApp? whatsApp, int idSociedadEjercicio, string razonSocial,
    Func<string, (int IdTercero, string Nombre)?> elegirTercero, Func<System.Windows.Window?> propietario)
{
    private void Error(string titulo, string mensaje, string causa, string accion, string? detalle = null) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, [new Error("Documentos.EnvioNoPosible", mensaje, "Documentos", causa, accion, detalle)]);

    private int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalle, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalle, opciones);

    private static string Lista(IReadOnlyList<DocumentoListado> docs) => docs.Count == 1 ? $"«{docs[0].Titulo}»" : $"{docs.Count} documentos";

    // ---------- correo ----------

    public async Task PorCorreoAsync(EnvioDocumentos envio)
    {
        var docs = envio.Documentos;
        var destinos = await DestinatariosDocumentos.DeAsync(bd, docs, envio.Ficha);
        if (destinos.Count == 0)
        {
            if (elegirTercero($"Enviar {Lista(docs)} por correo: elige el destinatario") is not { } t) return;
            destinos = [new DestinatarioDocumento(t.IdTercero, t.Nombre, await DestinatariosDocumentos.EmailAsync(bd, t.IdTercero))];
        }
        List<AdjuntoNuevo> adjuntos;
        try { adjuntos = docs.Select(d => AdjuntoNuevo.DesdeFichero(d.Vigente!.RutaCompleta)).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error("Enviar por correo", "No he podido leer los ficheros para adjuntarlos.", "Alguno está abierto en otro programa que lo bloquea o no tienes permiso para leerlo.",
                "Ciérralo y vuelve a pulsar «Enviar por correo…».", ex.Message);
            return;
        }
        var cuerpo = docs.Count == 1
            ? $"Buenos días:\n\nOs adjuntamos {docs[0].Titulo}.\n\nUn saludo,\n{razonSocial}"
            : $"Buenos días:\n\nOs adjuntamos los documentos siguientes:\n{string.Join("\n", docs.Select(d => "- " + d.Titulo))}\n\nUn saludo,\n{razonSocial}";
        var mensaje = new MensajeNuevo
        {
            IdSociedadEjercicio = idSociedadEjercicio,
            TipoCorreo = TiposCorreo.Otro,
            TipoOrigen = "Documento",
            IdOrigen = docs[0].IdDocumento,
            ReferenciaOrigen = docs[0].Titulo,
            OrigenesAdicionales = docs.Skip(1).Select(d => new OrigenMensaje("Documento", d.IdDocumento, d.Titulo)).ToList(),
            Destinatarios = destinos.Where(d => d.Email is not null).Select(d => new Destinatario(TipoDestinatario.Para, d.Email!, d.Nombre)).ToList(),
            Asunto = docs.Count == 1 ? docs[0].Titulo : $"Documentos de {razonSocial}",
            CuerpoTexto = cuerpo,
            CuerpoHtml = ServicioPlantillasCorreo.HtmlDeTexto(cuerpo),
            Adjuntos = adjuntos,
        };
        var sinEmail = destinos.Where(d => d.Email is null).Select(d => d.Nombre).ToList();
        var aviso = sinEmail.Count == 0 ? null
            : $"{string.Join(", ", sinEmail)} no {(sinEmail.Count == 1 ? "tiene" : "tienen")} email en su ficha: escribe el destinatario a mano o añádelo en la pestaña Tercero de su ficha.";
        try { await correo.ComponerAsync(mensaje, aviso); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Error("Enviar por correo", "No he podido preparar el correo.", "Ha fallado al guardar los adjuntos o al abrir el compositor.",
                "Comprueba la cuenta en Configuración › Parámetros y tablas › Correo › Cuenta de correo y vuelve a pulsar «Enviar por correo…».", ex.Message);
        }
    }

    // ---------- WhatsApp ----------

    public async Task PorWhatsAppAsync(EnvioDocumentos envio)
    {
        var docs = envio.Documentos;
        if (whatsApp is null || !await whatsApp.DisponibleAsync())
        {
            Error("Enviar por WhatsApp", "WhatsApp no está activo en esta empresa.", "Hace falta la conexión de WhatsApp Business activa y con todos sus datos.",
                "Actívala en Configuración › Parámetros y tablas › Integraciones › «WhatsApp» y vuelve a pulsar «Enviar por WhatsApp…».");
            return;
        }
        var noAdmitidos = docs.Where(d => ProConta.WhatsApp.ServicioWhatsApp.TipoDocumentoAdmitido(Path.GetFileName(d.Vigente!.RutaCompleta)) is null).ToList();
        if (noAdmitidos.Count > 0)
        {
            Error("Enviar por WhatsApp", noAdmitidos.Count == 1 ? $"WhatsApp no admite «{Path.GetFileName(noAdmitidos[0].Vigente!.RutaCompleta)}» como documento."
                    : $"WhatsApp no admite {noAdmitidos.Count} de estos ficheros como documento.",
                "Como documento solo admite PDF, Word, Excel, PowerPoint o texto.", "Mándalo por correo con «Enviar por correo…» o guárdalo en PDF con «Nueva versión…» y vuelve a enviarlo.",
                string.Join("\n", noAdmitidos.Select(d => Path.GetFileName(d.Vigente!.RutaCompleta))));
            return;
        }
        var destinos = await DestinatariosDocumentos.DeAsync(bd, docs, envio.Ficha);
        (int IdTercero, string Nombre) destino;
        if (destinos.Count == 0)
        {
            if (elegirTercero($"Enviar {Lista(docs)} por WhatsApp: elige el destinatario") is not { } t) return;
            destino = t;
        }
        else if (destinos.Count == 1) destino = (destinos[0].IdTercero, destinos[0].Nombre);
        else
        {
            var elegibles = destinos.Take(3).ToList();
            var o = Preguntar("Enviar por WhatsApp", $"¿A quién mando {Lista(docs)}?",
                ["Se manda al móvil con la casilla WhatsApp de su ficha. Para mandarlo a otro, vuelve a pulsar «Enviar por WhatsApp…»."],
                [.. elegibles.Select((d, i) => new OpcionMensaje(d.Nombre, $"Lo manda a {d.Nombre}", Principal: i == 0)),
                 new OpcionMensaje("Otro…", "Abre el buscador de terceros"), new OpcionMensaje("Cancelar", "No hace nada", Cancelar: true)]);
            if (o >= 0 && o < elegibles.Count) destino = (elegibles[o].IdTercero, elegibles[o].Nombre);
            else if (o == elegibles.Count && elegirTercero($"Enviar {Lista(docs)} por WhatsApp: elige el destinatario") is { } t) destino = t;
            else return;
        }
        if (docs.Count > 1 && Preguntar("Enviar por WhatsApp", $"Va un WhatsApp por documento: {docs.Count} mensajes a {destino.Nombre}.",
                [.. docs.Select(d => d.Titulo), "Se abre la ventana de envío de cada uno, uno tras otro; si cierras una sin enviar, se paran los siguientes."],
                new OpcionMensaje("Seguir", "Abre el envío del primero", Principal: true), new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true)) != 0)
            return;
        var enviados = 0;
        foreach (var d in docs)
        {
            var nombre = Path.GetFileName(d.Vigente!.RutaCompleta);
            var ok = await whatsApp.EnviarDocumentoAsync(new DocumentoEnvio(destino.IdTercero, destino.Nombre, d.Vigente.RutaCompleta, nombre, $"«{d.Titulo}»", "Documento", d.IdDocumento)
            {
                IdDocumento = d.IdDocumento,
                Sugerencias = new Dictionary<string, string>
                {
                    ["nombre"] = destino.Nombre, ["cliente"] = destino.Nombre, ["documento"] = d.Titulo, ["empresa"] = razonSocial,
                },
            });
            if (!ok) break;
            enviados++;
        }
        if (docs.Count > 1 && enviados < docs.Count)
            Error("Enviar por WhatsApp", $"Enviados {enviados} de {docs.Count} documentos.", "Se ha cerrado una ventana sin enviar o ha fallado un envío.",
                "Los que faltan se pueden volver a enviar marcándolos y pulsando «Enviar por WhatsApp…»; lo enviado está en la pestaña WhatsApp del tercero.",
                string.Join("\n", docs.Skip(enviados).Select(x => x.Titulo)));
    }
}
