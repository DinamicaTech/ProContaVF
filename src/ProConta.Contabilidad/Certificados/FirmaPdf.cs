using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;

namespace ProConta.Contabilidad.Certificados;

/// <summary>Dónde va la firma visible: la página (desde 0) y el rectángulo en puntos PDF (origen abajo a la izquierda).</summary>
public sealed record ZonaFirma(int Pagina, double X, double Y, double Ancho, double Alto);

/// <summary>Una firma leída de un PDF: quién firma (el titular del certificado), cuándo y si el contenido sigue intacto.</summary>
public sealed record FirmaLeida(string Firmante, DateTime? Fecha, bool Integra, X509Certificate2? Certificado);

/// <summary>
/// Firma electrónica de un PDF (contabilidad/modelos-tributarios/certificados/firma-digital-pdf): firma CMS separada (SubFilter adbe.pkcs7.detached,
/// la que escriben PDFsharp 6.2 y por defecto AutoFirma) con SHA-256 y los atributos de una firma CAdES-BES (hora de firma y signing-certificate-v2,
/// RFC 5035), que es lo que VALIDe reconoce como firma PDF/PAdES básica. La firma visible se dibuja en el contenido de la página (así sale también al
/// imprimir) dentro del recuadro de firma del documento, y el campo de firma ocupa ese mismo recuadro, para que el lector de PDF enseñe los datos de la
/// firma al pulsarlo. Un PDF firmado no se puede retocar: volver a generarlo crea una versión nueva sin firma (o firmada otra vez).
/// <para>PDFsharp va fijado en la 6.2.4, la última con licencia MIT: desde la 6.5 es AGPL.</para>
/// </summary>
public static class FirmaPdf
{
    private const double Ancho = 300, Alto = 76;
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    static FirmaPdf()
    {
        // Sin resolutor propio, PDFsharp Core usa las fuentes de Windows (Arial para la firma visible).
        // Leer el ajuste ya lo bloquea, así que se fija sin mirarlo; si alguien lo fijó antes, se deja como está.
        try { GlobalFontSettings.UseWindowsFontsUnderWindows = true; }
        catch (InvalidOperationException) { }
    }

    /// <summary>
    /// El recuadro de firma: debajo de la última línea del documento que empieza por <paramref name="ancla"/> («Por» en los certificados de retenciones,
    /// «Firma:» en el de empadronamiento), en la última página que la tiene. Null si no está (un PDF que no es de los nuestros).
    /// </summary>
    public static ZonaFirma? BuscarZona(byte[] pdf, string ancla, double separacion = 4)
    {
        try
        {
            using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
            for (var i = doc.NumberOfPages; i >= 1; i--)
            {
                var pagina = doc.GetPage(i);
                var palabra = pagina.GetWords().LastOrDefault(w => string.Equals(w.Text, ancla, StringComparison.Ordinal));
                if (palabra is null) continue;
                var caja = palabra.BoundingBox;
                var y = Math.Max(4, caja.Bottom - separacion - Alto);
                var x = Math.Max(4, Math.Min(caja.Left, pagina.Width - Ancho - 4));
                return new ZonaFirma(i - 1, x, y, Ancho, Alto);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        return null;
    }

    /// <summary>Si el PDF ya lleva una firma electrónica (un diccionario /Type /Sig con su /ByteRange).</summary>
    public static bool EstaFirmado(byte[] pdf)
    {
        var texto = Encoding.Latin1.GetString(pdf);
        return Regex.IsMatch(texto, @"/Type\s*/Sig\b") && texto.Contains("/ByteRange", StringComparison.Ordinal);
    }

    /// <summary>
    /// Firma el PDF con el certificado (que debe tener su clave privada): dibuja la firma visible en <paramref name="zona"/> («Firmado
    /// electrónicamente por …», el NIF y la fecha) y añade la firma. Lanza <see cref="CryptographicException"/> si Windows no deja usar la clave.
    /// </summary>
    public static byte[] Firmar(byte[] pdf, X509Certificate2 certificado, ZonaFirma zona, string motivo, string? lugar, DateTime ahora)
    {
        using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        var pagina = doc.Pages[zona.Pagina];
        var titular = Presentacion.TitularCertificado.De(certificado);
        using (var g = XGraphics.FromPdfPage(pagina, XGraphicsPdfPageOptions.Append))
        {
            // XGraphics mide desde arriba; la zona, desde abajo.
            var arriba = pagina.Height.Point - zona.Y - zona.Alto;
            g.DrawRectangle(new XPen(XColor.FromArgb(120, 120, 120), 0.6), new XSolidBrush(XColor.FromArgb(246, 247, 249)), zona.X, arriba, zona.Ancho, zona.Alto);
            var gris = new XSolidBrush(XColor.FromArgb(60, 60, 60));
            var nombre = (titular.Nombre ?? certificado.GetNameInfo(X509NameType.SimpleName, false)) + (titular.Nif is { } nif ? $" ({nif})" : "");
            var emisor = certificado.GetNameInfo(X509NameType.SimpleName, true);
            var lineas = new List<(string Texto, bool Negrita)> { ("Firmado electrónicamente por", false), (nombre, true) };
            if (titular.Representada is { } r)
            {
                // Con un nombre largo, la sociedad pasa a su propia línea para que se lea entera con su NIF.
                var representada = r + (titular.NifRepresentada is { } nr ? $" ({nr})" : "");
                if (g.MeasureString("en representación de " + representada, new XFont("Arial", 7)).Width <= zona.Ancho - 10)
                    lineas.Add(("en representación de " + representada, false));
                else { lineas.Add(("en representación de", false)); lineas.Add((representada, false)); }
            }
            lineas.Add(($"Fecha: {ahora.ToString("dd/MM/yyyy HH:mm", Es)}", false));
            lineas.Add(($"Certificado: {emisor} · n.º de serie {certificado.SerialNumber}", false));
            lineas.Add(("Verificable en https://valide.redsara.es", false));
            var y = arriba + 10;
            foreach (var (texto, negrita) in lineas)
            {
                // Cada línea cabe en el recuadro: si es larga se reduce la letra y, como último recurso, se recorta.
                var (t, fuente) = Encajar(g, texto, negrita, zona.Ancho - 10);
                g.DrawString(t, fuente, gris, zona.X + 5, y);
                y += 9.5;
            }
        }
        var opciones = new DigitalSignatureOptions
        {
            Reason = motivo,
            Location = lugar ?? "",
            ContactInfo = titular.Descripcion,
            AppName = "ProContaVF",
            PageIndex = zona.Pagina,
            Rectangle = new XRect(zona.X, zona.Y, zona.Ancho, zona.Alto),
            AppearanceHandler = new SinApariencia(),
        };
        DigitalSignatureHandler.ForDocument(doc, new FirmanteCms(certificado, ahora), opciones);
        using var salida = new MemoryStream();
        doc.Save(salida, false);
        return salida.ToArray();
    }

    /// <summary>
    /// Lee la firma del PDF y comprueba que el contenido firmado no ha cambiado (no comprueba la confianza en el certificado: eso lo dice VALIDe).
    /// Null si no está firmado.
    /// </summary>
    public static FirmaLeida? Leer(byte[] pdf)
    {
        var texto = Encoding.Latin1.GetString(pdf);
        var m = Regex.Matches(texto, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]").LastOrDefault();
        if (m is null) return null;
        long a = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
             c = long.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), d = long.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        if (a != 0 || a + b > pdf.Length || c + d > pdf.Length || c <= b) return new FirmaLeida("", null, false, null);
        var hex = texto.Substring((int)b + 1, (int)(c - b - 2)).TrimEnd('0');
        if (hex.Length % 2 == 1) hex += "0";
        var firmado = new byte[b + d];
        Array.Copy(pdf, 0, firmado, 0, b);
        Array.Copy(pdf, c, firmado, b, d);
        try
        {
            var cms = new SignedCms(new ContentInfo(firmado), detached: true);
            cms.Decode(Convert.FromHexString(hex));
            var firmante = cms.SignerInfos[0];
            var cert = firmante.Certificate;
            DateTime? fecha = firmante.SignedAttributes.Cast<CryptographicAttributeObject>()
                .Where(x => x.Oid.Value == "1.2.840.113549.1.9.5").SelectMany(x => x.Values.Cast<AsnEncodedData>())
                .Select(x => (DateTime?)new Pkcs9SigningTime(x.RawData).SigningTime.ToLocalTime()).FirstOrDefault();
            var nombre = cert is null ? "" : Presentacion.TitularCertificado.De(cert).Descripcion;
            try { cms.CheckSignature(verifySignatureOnly: true); }
            catch (CryptographicException) { return new FirmaLeida(nombre, fecha, false, cert); }
            return new FirmaLeida(nombre, fecha, true, cert);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return new FirmaLeida("", null, false, null); }
    }

    private static (string Texto, XFont Fuente) Encajar(XGraphics g, string texto, bool negrita, double ancho)
    {
        var estilo = negrita ? XFontStyleEx.Bold : XFontStyleEx.Regular;
        XFont fuente = null!;
        for (var tam = negrita ? 7.5 : 7.0; tam >= 6.0; tam -= 0.25)
        {
            fuente = new XFont("Arial", tam, estilo);
            if (g.MeasureString(texto, fuente).Width <= ancho) return (texto, fuente);
        }
        while (texto.Length > 1 && g.MeasureString(texto + "…", fuente).Width > ancho) texto = texto[..^1];
        return (texto.TrimEnd() + "…", fuente);
    }

    /// <summary>La firma visible ya está en la página: el campo de firma no dibuja nada encima.</summary>
    private sealed class SinApariencia : IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics gfx, XRect rect) { }
    }

    /// <summary>
    /// Firma CMS separada con SHA-256 y los atributos firmados de CAdES-BES: tipo de contenido, resumen, hora de firma y signing-certificate-v2
    /// (que ata la firma a este certificado). Lleva la cadena del certificado que haya en el equipo.
    /// </summary>
    private sealed class FirmanteCms(X509Certificate2 certificado, DateTime ahora) : IDigitalSigner
    {
        public string CertificateName => certificado.GetNameInfo(X509NameType.SimpleName, false);

        // Hueco de la firma en el PDF: sobra con 16 KB para el certificado, su cadena y la firma RSA.
        public Task<int> GetSignatureSizeAsync() => Task.FromResult(16 * 1024);

        public Task<byte[]> GetSignatureAsync(Stream stream)
        {
            // El flujo de PDFsharp no admite Length ni CopyTo: se lee a mano desde el principio.
            stream.Position = 0;
            using var contenido = new MemoryStream();
            var bufer = new byte[81920];
            int n;
            while ((n = stream.Read(bufer, 0, bufer.Length)) > 0) contenido.Write(bufer, 0, n);
            var cms = new SignedCms(new ContentInfo(contenido.ToArray()), detached: true);
            var firmante = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificado)
            {
                DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),
                IncludeOption = X509IncludeOption.WholeChain,
            };
            firmante.SignedAttributes.Add(new Pkcs9SigningTime(ahora.ToUniversalTime()));
            firmante.SignedAttributes.Add(new AsnEncodedData(new Oid("1.2.840.113549.1.9.16.2.47"), SigningCertificateV2(certificado)));
            cms.ComputeSignature(firmante, silent: false);
            return Task.FromResult(cms.Encode());
        }

        /// <summary>SigningCertificateV2 ::= SEQUENCE { certs SEQUENCE OF ESSCertIDv2 } con ESSCertIDv2 ::= SEQUENCE { certHash } (SHA-256 por defecto).</summary>
        private static byte[] SigningCertificateV2(X509Certificate2 c)
        {
            var w = new AsnWriter(AsnEncodingRules.DER);
            using (w.PushSequence())
            using (w.PushSequence())
            using (w.PushSequence())
                w.WriteOctetString(SHA256.HashData(c.RawData));
            return w.Encode();
        }
    }
}
