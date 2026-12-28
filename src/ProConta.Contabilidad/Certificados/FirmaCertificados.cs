using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ProConta.Contabilidad.Presentacion;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Certificados;

/// <summary>Un PDF firmado: sus bytes y quién lo firma (el titular del certificado, en palabras).</summary>
public sealed record PdfFirmado(byte[] Pdf, string Firmante, DateTime Fecha);

/// <summary>
/// Firma electrónica de los certificados para terceros (contabilidad/modelos-tributarios/certificados/firma-digital-pdf): con el certificado digital de la
/// empresa, el mismo de la presentación a la AEAT y de VeriFactu (Parámetros y tablas › Empresas), los certificados definitivos de retenciones (trabajo,
/// profesionales, dividendos y alquileres) y el de alquiler para el empadronamiento; nunca los borradores, ni la relación de facturas de los inquilinos
/// ni las operaciones del 347, que no certifican nada. Se firma al generar si la casilla «Firmar los certificados al generarlos» de la empresa está
/// marcada, y con la acción «Firmar» de Contabilidad › Certificados los ya generados.
/// </summary>
public sealed class FirmaCertificados(IBaseDatos bd, IReloj? reloj = null, Func<string, Task<X509Certificate2?>>? certificado = null)
{
    private const string Ficha = "Configuración › Parámetros y tablas › Empresas, «Certificado digital»";
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    /// <summary>Los tipos que se firman: los que certifican algo en nombre de la sociedad (propietario 2026-12-27 20:36).</summary>
    public static bool SeFirma(TipoCertificado tipo) =>
        tipo is TipoCertificado.Trabajo or TipoCertificado.Profesionales or TipoCertificado.Dividendos or TipoCertificado.Alquileres or TipoCertificado.Empadronamiento;

    /// <summary>La palabra del documento debajo de la que va la firma: «Firma:» en el de empadronamiento y «Por» (Por &lt;sociedad&gt;) en los demás.</summary>
    public static string Ancla(TipoCertificado tipo) => tipo == TipoCertificado.Empadronamiento ? "Firma:" : "Por";

    /// <summary>Si la empresa tiene marcada la casilla de firmar los certificados al generarlos.</summary>
    public Task<bool> AlGenerarAsync(string idSociedad) => bd.EjecutarAsync(async s =>
        s.LeerEsquema().ExisteColumna("VeriFactuConfiguracion", "FirmarCertificados")
        && await s.EscalarAsync("SELECT FirmarCertificados FROM VeriFactuConfiguracion WHERE IdSociedad = ?", idSociedad) is bool b && b);

    /// <summary>
    /// Firma un certificado ya hecho en PDF. Falla, diciendo qué hacer, si la empresa no tiene certificado, si no está en este equipo, si ha
    /// caducado, si Windows no deja usar su clave o si el PDF no tiene el recuadro de firma.
    /// </summary>
    public async Task<Resultado<PdfFirmado>> FirmarAsync(string idSociedad, TipoCertificado tipo, byte[] pdf, string registro, string? lugar = null)
    {
        if (!SeFirma(tipo))
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.TipoSinFirma", "Este documento no se firma.", registro,
                "Solo se firman los certificados de retenciones y el de empadronamiento: la relación de facturas de los inquilinos y las operaciones del 347 no certifican nada.",
                "Envíalo tal cual."));
        if (FirmaPdf.EstaFirmado(pdf))
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.YaFirmado", "Este documento ya está firmado.", registro, "Su PDF vigente ya lleva la firma electrónica.",
                "No hace falta hacer nada. Si ha cambiado algo, vuelve a generarlo y se firmará otra vez."));
        var hayHuella = await bd.EjecutarAsync(async s =>
            await s.ConsultarPrimeroAsync("SELECT CertificateThumbprint, CertificateSerial FROM VeriFactuConfiguracion WHERE IdSociedad = ?",
                f => !string.IsNullOrWhiteSpace(f.Texto("CertificateThumbprint")) || !string.IsNullOrWhiteSpace(f.Texto("CertificateSerial")), idSociedad));
        if (!hayHuella && certificado is null)
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.SinCertificado", "No puedo firmar: la empresa no tiene certificado digital.", registro,
                "La firma se hace con el certificado de la empresa, el mismo de la presentación a la AEAT, y no hay ninguno elegido.",
                $"Elígelo en {Ficha} y guarda; después vuelve a firmar."));
        X509Certificate2? cert;
        try { cert = certificado is not null ? await certificado(idSociedad) : await CertificadosAeat.DeSociedadAsync(bd, idSociedad); }
        catch (CryptographicException ex)
        {
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.AlmacenCertificados", "No puedo leer los certificados de Windows.", registro,
                "Windows no ha dejado abrir el almacén de certificados.", "Cierra y vuelve a abrir el programa y repite; si se repite, pulsa «Copiar» y pásaselo a soporte.",
                ex.ToString()));
        }
        if (cert is null)
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.CertificadoNoInstalado", "No puedo firmar: el certificado de la empresa no está instalado en este equipo.", registro,
                "La empresa tiene elegido un certificado, pero en este equipo no está en el almacén de Windows con su clave privada.",
                $"Instálalo en este equipo (doble clic en el fichero .pfx o .p12 y sigue el asistente) o firma desde el equipo que lo tiene. Puedes comprobarlo en {Ficha}."));
        var ahora = _reloj.Ahora;
        if (cert.NotAfter < ahora)
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.CertificadoCaducado", $"No puedo firmar: el certificado de la empresa caducó el {cert.NotAfter:dd/MM/yyyy}.", registro,
                "Una firma con un certificado caducado no es válida.",
                $"Renuévalo en la sede de la FNMT (o de quien lo emitió), instálalo en este equipo y elígelo en {Ficha}."));
        if (cert.NotBefore > ahora)
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.CertificadoNoVigente", $"No puedo firmar: el certificado de la empresa no es válido hasta el {cert.NotBefore:dd/MM/yyyy}.", registro,
                "La fecha de este equipo es anterior al inicio de validez del certificado.", "Comprueba la fecha y la hora de Windows y vuelve a firmar."));
        var zona = FirmaPdf.BuscarZona(pdf, Ancla(tipo));
        if (zona is null)
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.SinRecuadro", "No encuentro dónde poner la firma en el PDF.", registro,
                "El PDF vigente no es el que genera el programa (no tiene el recuadro de la firma), o no se puede leer.",
                "Vuelve a generar el certificado y fírmalo otra vez."));
        var titular = TitularCertificado.De(cert);
        try
        {
            var firmado = await Task.Run(() => FirmaPdf.Firmar(pdf, cert, zona, Motivo(tipo), lugar, ahora));
            return Resultado<PdfFirmado>.Correcto(new PdfFirmado(firmado, titular.Descripcion, ahora));
        }
        catch (CryptographicException ex)
        {
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.ClaveNoDisponible", "No he podido firmar con el certificado de la empresa.", registro,
                "Windows no ha dejado usar la clave privada del certificado: se ha cancelado la petición del PIN o de permiso, la tarjeta no está puesta, o la clave no se puede usar para firmar.",
                "Vuelve a firmar y acepta la petición de Windows; si el certificado está en una tarjeta, ponla antes. Si se repite, pulsa «Copiar» y pásaselo a soporte.",
                ex.ToString()));
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or NotImplementedException or IOException or ArgumentException)
        {
            return Resultado<PdfFirmado>.Fallo(new Error("Firma.Pdf", "No he podido firmar el PDF.", registro, "El PDF no se ha podido preparar para la firma.",
                "Vuelve a generar el certificado y fírmalo otra vez; si se repite, pulsa «Copiar» y pásaselo a soporte.", ex.ToString()));
        }
    }

    /// <summary>Lo que dice la firma como motivo (Reason), por tipo.</summary>
    private static string Motivo(TipoCertificado tipo) => tipo switch
    {
        TipoCertificado.Empadronamiento => "Certificado de alquiler para el empadronamiento",
        TipoCertificado.Trabajo => "Certificado de retenciones del trabajo",
        TipoCertificado.Profesionales => "Certificado de retenciones de actividades profesionales",
        TipoCertificado.Dividendos => "Certificado de retenciones de dividendos",
        TipoCertificado.Alquileres => "Certificado de retenciones de alquileres",
        _ => "Certificado",
    };

    /// <summary>
    /// Anota en los certificados generados con ese documento si su PDF vigente está firmado (fecha y firmante) o no (vacíos). Lo usa también la ficha
    /// del contrato al generar el de empadronamiento, que guarda una versión nueva del mismo documento.
    /// </summary>
    public static async Task AnotarAsync(ISesionDatos s, int idDocumento, DateTime? fecha, string? firmante)
    {
        if (!s.LeerEsquema().ExisteColumna("CertificadosTerceros", "FechaFirma")) return;
        await s.EjecutarAsync("UPDATE CertificadosTerceros SET FechaFirma = ?, Firmante = ? WHERE IdDocumento = ?",
            fecha, firmante is null ? null : firmante.Length <= 150 ? firmante : firmante[..150], idDocumento);
    }

    /// <summary>Texto corto del lugar para la firma: la población de la sociedad, si la tiene.</summary>
    internal static string? Lugar(string? poblacion) => string.IsNullOrWhiteSpace(poblacion) ? null : CultureInfo.GetCultureInfo("es-ES").TextInfo.ToTitleCase(poblacion.Trim().ToLowerInvariant());
}
