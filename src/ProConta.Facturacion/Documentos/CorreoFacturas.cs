using System.Globalization;
using ProConta.Correo;
using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;
using ProConta.Terceros.Contactos;

namespace ProConta.Facturacion.Documentos;

/// <summary>Mensaje preparado para una factura y, si no se han podido elegir destinatarios, por qué (el compositor lo muestra).</summary>
public sealed record CorreoFacturaPreparado(MensajeNuevo Mensaje, Error? AvisoDestinatarios, FacturaEnCorreo? Factura = null);

/// <summary>Lo que el correo conjunto de varias facturas cuenta de cada una.</summary>
public sealed record FacturaEnCorreo(int IdFactura, string Numero, DateTime? Fecha, decimal Importe, string Empresa);

/// <summary>
/// Prepara el correo de una factura validada (facturacion/pantallas 2026-11-10 19:40): su PDF archivado como adjunto, los
/// destinatarios del cliente para el envío de facturas (resolución de terceros/contactos) y el asunto y texto de la
/// plantilla «Factura» de la empresa. El transporte, la cola y el historial son de correo/envio: aquí solo se prepara.
/// </summary>
public sealed class PreparadorCorreoFacturas(ServicioFacturas facturas, ServicioPdfFacturas pdf, ServicioPlantillasCorreo plantillas, IServicioSociedades sociedades)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public async Task<Resultado<CorreoFacturaPreparado>> PrepararAsync(int idFactura, Actor actor)
    {
        var f = await facturas.ObtenerAsync(idFactura);
        if (f is null) return Resultado<CorreoFacturaPreparado>.Fallo(new Error("Facturas.NoExiste", "La factura ya no existe.", FacturaVenta.RotuloBorrador(idFactura), null, "Actualiza el listado."));
        if (f.NumeroFactura is null)
            return Resultado<CorreoFacturaPreparado>.Fallo(new Error("Correo.FacturaBorrador", $"{f.Rotulo} es un borrador: solo se envían facturas validadas.", f.Rotulo, null,
                "Valídala con «Validar…» y vuelve a enviarla."));
        // Sin la aceptación de la AEAT no tiene QR ni validez fiscal: no se entrega al cliente (facturacion/verifactu/pdf-qr).
        if (f.Estado == EstadoFactura.PendienteValidar)
            return Resultado<CorreoFacturaPreparado>.Fallo(MotivoPendienteAeat(f.NumeroFactura));
        var ejercicio = await sociedades.ObtenerEjercicioAsync(f.IdSociedadEjercicio);
        if (ejercicio is null) return Resultado<CorreoFacturaPreparado>.Fallo(new Error("Facturas.SinEjercicio", "El ejercicio de la factura no existe.", f.Rotulo,
            "Se ha borrado de la configuración después de crear la factura.", "Comprueba en Configuración › Parámetros y tablas › Ejercicios que sigue el ejercicio de la factura; si falta, avisa a quien te da soporte con «Copiar»."));

        var documento = await pdf.ObtenerAsync(idFactura, actor);
        if (!documento.EsCorrecto) return Resultado<CorreoFacturaPreparado>.Fallo(documento.Errores);
        AdjuntoNuevo adjunto;
        try
        {
            adjunto = AdjuntoNuevo.DesdeFichero(documento.Valor.Ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<CorreoFacturaPreparado>.Fallo(new Error("Correo.PdfNoLeido", $"No he podido leer el PDF de {f.Rotulo} para adjuntarlo.", f.Rotulo,
                ex is UnauthorizedAccessException ? "No tienes permiso para leer la carpeta de documentos de la empresa." : "Está abierto en otro programa que lo bloquea o se ha movido.",
                "Ciérralo y vuelve a enviar; si se ha movido, usa «Regenerar PDF».", ProConta.Datos.Persistencia.ErrorDeExcepcion.Tecnico(ex)));
        }

        var destinatarios = new List<Destinatario>();
        Error? aviso = null;
        var tercero = f.IdCliente is int idCliente ? await facturas.TerceroDeClienteAsync(idCliente) : null;
        if (tercero is not null)
        {
            var r = ResolutorDestinatarios.Resolver(tercero.DatosContacto, FinalidadEnvio.Facturas, f.Rotulo);
            destinatarios.AddRange(r.Emails.Select(e => new Destinatario(TipoDestinatario.Para, e, f.Cliente.NombreVisible)));
            aviso = r.Incidencia;
        }
        // Solo a la lista de emails del cliente (facturacion/pantallas 2026-11-30 22:15): el email congelado en la factura sale de la
        // ficha antigua, que no se ve ni se quita, y envió una factura de una empresa al email que Booking inventa para un huésped.
        if (destinatarios.Count == 0 && aviso is null)
            aviso = new Error("Contactos.SinEmail", $"El cliente de {f.Rotulo} no tiene email.", f.Rotulo, "No hay a quién enviarla.", "Añade un email en la lista de emails de la ficha del cliente (pestaña Contacto) y márcalo para el envío de facturas.");

        var plantilla = await plantillas.ObtenerAsync(ejercicio.IdSociedad, TiposCorreo.Factura);
        var empresa = string.IsNullOrWhiteSpace(f.NombreEmisor) ? ejercicio.RazonSocial : f.NombreEmisor!;
        var valores = new Dictionary<string, string?>
        {
            ["NumeroFactura"] = f.NumeroFactura,
            ["FechaFactura"] = f.FechaFactura?.ToString("dd/MM/yyyy", Es),
            ["Importe"] = f.Totales.ImporteTotal.Valor.ToString("#,##0.00", Es) + " €",
            ["Cliente"] = f.Cliente.NombreVisible,
            ["Empresa"] = empresa,
            ["Ejercicio"] = ejercicio.Ejercicio.ToString(CultureInfo.InvariantCulture),
        };
        var cuerpo = ServicioPlantillasCorreo.Rellenar(plantilla.Cuerpo, valores, plantilla.EsHtml);
        var mensaje = new MensajeNuevo
        {
            IdSociedadEjercicio = f.IdSociedadEjercicio,
            TipoCorreo = TiposCorreo.Factura,
            TipoOrigen = "Factura",
            IdOrigen = idFactura,
            ReferenciaOrigen = $"{f.NumeroFactura} · {f.Cliente.NombreVisible}",
            Destinatarios = destinatarios,
            Asunto = ServicioPlantillasCorreo.Rellenar(plantilla.Asunto, valores, false),
            CuerpoHtml = plantilla.EsHtml ? cuerpo : ServicioPlantillasCorreo.HtmlDeTexto(cuerpo),
            CuerpoTexto = plantilla.EsHtml ? null : cuerpo,
            Adjuntos = [adjunto],
        };
        return Resultado<CorreoFacturaPreparado>.Correcto(new CorreoFacturaPreparado(mensaje, aviso,
            new FacturaEnCorreo(idFactura, f.NumeroFactura!, f.FechaFactura, f.Totales.ImporteTotal.Valor, empresa)));
    }

    /// <summary>Por qué no se envía por correo una factura numerada que la AEAT aún no ha aceptado, y qué hacer.</summary>
    public static Error MotivoPendienteAeat(string numero) =>
        new("Correo.FacturaPendienteAeat", $"La factura {numero} no se envía por correo: tiene número, pero la AEAT aún no la ha aceptado.", numero,
            "Hasta que la AEAT la acepte no lleva el QR tributario ni tiene validez fiscal.",
            "Envíala a la AEAT con «Enviar a VeriFactu» (en su ficha) o «Enviar pendientes a VeriFactu» (en Facturas) y, cuando esté validada, vuelve a enviarla por correo.");

    /// <summary>
    /// Un solo correo para varias facturas (facturacion/pantallas 2026-12-02 19:34): solo si todas tienen destinatarios, sin
    /// avisos, y van exactamente a los mismos emails desde el mismo ejercicio; si no, null y se envían una a una como siempre.
    /// Lleva todos los PDF, el asunto en plural y la lista de facturas con su fecha e importe; el registro lo enlaza con todas.
    /// </summary>
    public static MensajeNuevo? Conjunto(IReadOnlyList<CorreoFacturaPreparado> preparados)
    {
        if (preparados.Count < 2 || preparados.Any(p => p.AvisoDestinatarios is not null || p.Factura is null || p.Mensaje.Destinatarios.Count == 0)) return null;
        static string Clave(MensajeNuevo m) => string.Join(";", m.Destinatarios
            .Select(d => $"{d.Tipo}:{d.Direccion.Trim().ToLowerInvariant()}").Distinct().Order(StringComparer.Ordinal));
        var primero = preparados[0];
        if (preparados.Any(p => Clave(p.Mensaje) != Clave(primero.Mensaje) || p.Mensaje.IdSociedadEjercicio != primero.Mensaje.IdSociedadEjercicio)) return null;

        var facturas = preparados.Select(p => p.Factura!).ToList();
        var empresa = facturas[0].Empresa;
        string Linea(FacturaEnCorreo x) =>
            $"{x.Numero}{(x.Fecha is DateTime d ? " del " + d.ToString("dd/MM/yyyy", Es) : "")}, por un importe de {x.Importe.ToString("#,##0.00", Es)} €";
        var total = facturas.Sum(x => x.Importe).ToString("#,##0.00", Es) + " €";
        static string H(string t) => System.Net.WebUtility.HtmlEncode(t);
        var html = "<p>Hola:</p><p>Te enviamos adjuntas las facturas siguientes:</p><ul>" + string.Concat(facturas.Select(x => $"<li>{H(Linea(x))}</li>")) +
                   $"</ul><p>Total: {H(total)}.</p><p>Un saludo,<br>{H(empresa)}</p>";
        return primero.Mensaje with
        {
            Asunto = $"Facturas {string.Join(", ", facturas.Select(x => x.Numero))} de {empresa}",
            CuerpoHtml = html,
            CuerpoTexto = null,
            ReferenciaOrigen = "Facturas " + string.Join(", ", facturas.Select(x => x.Numero)),
            OrigenesAdicionales = preparados.Skip(1).Select(p => new OrigenMensaje(p.Mensaje.TipoOrigen ?? "Factura", p.Factura!.IdFactura, p.Mensaje.ReferenciaOrigen)).ToList(),
            Adjuntos = preparados.SelectMany(p => p.Mensaje.Adjuntos).ToList(),
        };
    }
}
