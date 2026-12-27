using System.IO;
using ProConta.Datos.Persistencia;
using System.Windows.Input;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Contactos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Envios;

namespace ProConta.Terceros.UI.VistaModelos;

/// <summary>
/// «Enviar mandato…» junto a «Mandato SEPA…» (integraciones/whatsapp E4b, propietario 2026-12-27 17:31): genera la orden de domiciliación con el
/// mandato guardado y la manda al cliente por el canal de «Avisos por»: por WhatsApp con la plantilla mandato_sepa y el PDF en la cabecera, o por
/// correo, en el compositor con el PDF adjunto. Si prefiere WhatsApp y no tiene móvil con la casilla, o la sociedad no tiene WhatsApp, va por correo.
/// </summary>
public sealed partial class FichaTerceroVM
{
    /// <summary>Plantilla de WhatsApp del mandato: huecos nombre, últimos 4 dígitos del IBAN y empresa; cabecera «Documento».</summary>
    public const string PlantillaMandato = "mandato_sepa";
    public const string OrigenMandato = "MandatoSepa";

    private ICommand? _enviarMandatoCommand;
    public ICommand EnviarMandatoCommand => _enviarMandatoCommand ??= new ComandoDelegado(() => _ = EnviarMandatoAsync(),
        () => PuedeEnviarMandato && ClienteActivo && !string.IsNullOrWhiteSpace(T.Roles.Cliente?.Iban));

    /// <summary>El contenedor ha conectado el envío (WhatsApp o correo) y se puede generar el PDF.</summary>
    public bool PuedeEnviarMandato => _modulo is { HtmlAPdf: not null } m && Servicios.AcreedorSepa is not null && (m.EnvioWhatsApp is not null || m.ComponerCorreoConAdjunto is not null);

    public string AyudaEnviarMandato => CanalesAviso.Guardar(T.AvisosPor) is null
        ? "Manda al cliente la orden de domiciliación de su mandato para que la firme: por correo (lo abre en el compositor con el PDF adjunto), como dice «Avisos por»"
        : "Manda al cliente la orden de domiciliación de su mandato para que la firme: por WhatsApp con la plantilla mandato_sepa, como dice «Avisos por»";

    /// <summary>Asunto y texto del correo del mandato (el equivalente a la plantilla de WhatsApp): nombre, últimos dígitos del IBAN y empresa.</summary>
    public static (string Asunto, string Texto) TextosCorreoMandato(string nombre, string ultimos, string empresa) =>
        ("Orden de domiciliación SEPA para firmar",
         $"Buenos días, {nombre}:\n\nTe adjunto la orden de domiciliación SEPA para poder girar los recibos de alquiler en tu cuenta {ultimos}. Por favor, envíamela firmada.\n\nGracias de antemano.\n{empresa}");

    /// <summary>Los cuatro últimos dígitos del IBAN, como en las facturas: «…1234».</summary>
    public static string UltimosIban(string? iban) => Ibanes.Normalizar(iban) is { Length: >= 4 } i ? "…" + i[^4..] : "";

    private async Task EnviarMandatoAsync()
    {
        if (_modulo is null || !PuedeEnviarMandato) return;
        if (T.EsNuevo || TieneCambios || T.Roles.Cliente?.IdCliente is null)
        {
            Dialogos.Preguntar("Guarda la ficha antes", "El mandato se hace con los datos guardados del cliente (nombre, domicilio e IBAN). Guarda la ficha y vuelve a pulsar «Enviar mandato…».",
                null, new OpcionMensaje("Entendido", "Vuelve a la ficha", Principal: true, Cancelar: true));
            return;
        }
        var idCliente = T.Roles.Cliente.IdCliente.Value;
        try
        {
            var referencia = idCliente.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int? idOrigen = idCliente;
            if (Servicios.Mandatos is { } repo)
            {
                var m = await repo.ActivoAsync(Servicios.Contexto.IdSociedad, idCliente);
                if (m is null)
                {
                    Dialogos.Preguntar("Aún no tiene mandato", $"{NombreCabecera} no tiene mandato SEPA en {NombreSociedad}. Pulsa «Mandato SEPA…», guarda su referencia y vuelve a «Enviar mandato…».",
                        null, new OpcionMensaje("Entendido", "Vuelve a la ficha", Principal: true, Cancelar: true));
                    return;
                }
                referencia = m.Referencia;
                idOrigen = m.Id;
            }
            if (await PdfMandatoAsync(referencia) is not { } ruta) return;
            var ultimos = UltimosIban(T.Roles.Cliente.Iban);
            string? nota = null;
            if (CanalesAviso.Guardar(T.AvisosPor) is not null)
            {
                if (_modulo.EnvioWhatsApp is { } wa && await wa.DisponibleAsync())
                {
                    var envio = await wa.EnviarAvisoAsync(new AvisoEnvio(T.IdTercero, PlantillaMandato, [NombreCabecera, ultimos, NombreSociedad], OrigenMandato, idOrigen)
                    {
                        Documento = new DocumentoEnvio(T.IdTercero, NombreCabecera, ruta, Path.GetFileName(ruta), $"el mandato SEPA {referencia}", OrigenMandato, idOrigen),
                    });
                    if (envio.EsCorrecto) { _modulo.Avisar($"Mandato SEPA enviado por {envio.Valor}."); return; }
                    if (envio.Errores[0].Codigo != IEnvioWhatsApp.ErrorSinMovil) { Dialogos.MostrarErrores("No he podido enviar el mandato por WhatsApp", envio.Errores); return; }
                    nota = "Prefiere WhatsApp, pero ningún móvil activo tiene la casilla WhatsApp: va por correo.";
                }
                else nota = "Prefiere WhatsApp, pero la sociedad no tiene WhatsApp activo: va por correo.";
            }
            if (_modulo.ComponerCorreoConAdjunto is not { } componer)
            {
                Dialogos.MostrarErrores("No he podido enviar el mandato", [new Error("Terceros.SinCorreo", "El correo no está disponible en esta pantalla.", Titulo, nota,
                    "Ábrelo con «Mandato SEPA…» y mándalo a mano.")]);
                return;
            }
            var d = ResolutorDestinatarios.Resolver(T.DatosContacto, FinalidadEnvio.Facturas, Titulo);
            if (nota is not null) _modulo.Avisar(nota);
            var (asunto, texto) = TextosCorreoMandato(NombreCabecera, ultimos, NombreSociedad);
            await componer(new CorreoConAdjunto(T.IdTercero, NombreCabecera, d.Emails, asunto, texto, ruta, OrigenMandato, idOrigen));
        }
        catch (Exception ex)
        {
            MostrarError("No he podido enviar el mandato", ErrorDeExcepcion.Explicar(ex, "Terceros.EnviarMandato",
                "No he podido generar o enviar el mandato SEPA.",
                ex is IOException or UnauthorizedAccessException
                    ? "No he podido escribir el PDF en la carpeta temporal: puede que un mandato anterior con el mismo nombre siga abierto en otro programa."
                    : "Ha fallado la lectura del mandato, la creación del PDF o el envío.",
                "Cierra el PDF del mandato si lo tienes abierto y vuelve a pulsar «Enviar mandato…». Si sigue fallando, pulsa «Copiar» y pásaselo a quien te da soporte.", Titulo));
        }
    }
}
