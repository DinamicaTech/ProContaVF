using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using ProConta.Contabilidad.Certificados;
using ProConta.Contabilidad.Presentacion;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>Un certificado de prueba hecho al vuelo (autofirmado, con clave privada) y un PDF como los del programa, con su línea «Por …».</summary>
internal static class FirmaPrueba
{
    public static X509Certificate2 Certificado(DateTime? caduca = null)
    {
        using var rsa = RSA.Create(2048);
        var peticion = new CertificateRequest("CN=PRUEBA FIRMANTE, SERIALNUMBER=IDCES-00000000T, 2.5.4.97=VATES-B12345674, O=SOCIEDAD SINTETICA SL, C=ES",
            rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var fin = caduca ?? DateTime.Now.AddYears(1);
        using var c = peticion.CreateSelfSigned(fin.AddYears(-2), fin);
        // Con la clave exportada a PFX y vuelta a cargar, como un certificado instalado.
        return X509CertificateLoader.LoadPkcs12(c.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>Un PDF de una página con el texto del documento y, al final, «Por &lt;sociedad&gt;» o «Firma:», donde va la firma.</summary>
    public static byte[] Pdf(string texto, string ancla = "Por Sociedad sintética")
    {
        if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        var doc = new PdfSharp.Pdf.PdfDocument();
        var pagina = doc.AddPage();
        using (var g = XGraphics.FromPdfPage(pagina))
        {
            var f = new XFont("Arial", 10);
            g.DrawString(texto.Length > 80 ? texto[..80] : texto, f, XBrushes.Black, 60, 100);
            g.DrawString(ancla, f, XBrushes.Black, 60, 500);
        }
        using var ms = new MemoryStream();
        doc.Save(ms, false);
        return ms.ToArray();
    }
}

/// <summary>Firma de un PDF (contabilidad/modelos-tributarios/certificados/firma-digital-pdf) sin BD: firma, recuadro y que detecta un cambio.</summary>
[Trait("Area", "Contabilidad")]
public sealed class FirmaPdfTests
{
    [Fact]
    public void FirmaElPdfEnSuRecuadroYLaFirmaEsIntegra()
    {
        using var cert = FirmaPrueba.Certificado();
        var pdf = FirmaPrueba.Pdf("Certificado de retenciones");
        var zona = FirmaPdf.BuscarZona(pdf, "Por");
        Assert.NotNull(zona);
        Assert.Equal(0, zona.Pagina);
        // Debajo de la línea «Por …» (que está a 500 pt desde arriba en una página de 842).
        Assert.True(zona.Y + zona.Alto < 842 - 500 + 2, $"La firma va debajo de «Por»: {zona}");

        var firmado = FirmaPdf.Firmar(pdf, cert, zona, "Certificado de retenciones del trabajo", "Barcelona", new DateTime(2026, 12, 28, 11, 0, 0));
        Assert.False(FirmaPdf.EstaFirmado(pdf));
        Assert.True(FirmaPdf.EstaFirmado(firmado));
        Assert.Contains("/SubFilter /adbe.pkcs7.detached", System.Text.Encoding.Latin1.GetString(firmado).Replace("/SubFilter/", "/SubFilter /"));
        var leida = FirmaPdf.Leer(firmado);
        Assert.NotNull(leida);
        Assert.True(leida.Integra);
        Assert.Contains("00000000T", leida.Firmante);
        Assert.Contains("SOCIEDAD SINTETICA SL", leida.Firmante);
        Assert.Equal(cert.Thumbprint, leida.Certificado!.Thumbprint);

        // El texto del documento y la firma visible siguen en la página.
        using var lector = UglyToad.PdfPig.PdfDocument.Open(firmado);
        var texto = string.Join(" ", lector.GetPage(1).GetWords().Select(w => w.Text));
        Assert.Contains("retenciones", texto);
        Assert.Contains("electrónicamente", texto);
    }

    [Fact]
    public void UnCambioEnElPdfFirmadoRompeLaFirma()
    {
        using var cert = FirmaPrueba.Certificado();
        var pdf = FirmaPrueba.Pdf("Certificado");
        var firmado = FirmaPdf.Firmar(pdf, cert, FirmaPdf.BuscarZona(pdf, "Por")!, "Prueba", null, DateTime.Now);
        firmado[200] ^= 0x20;
        Assert.False(FirmaPdf.Leer(firmado)!.Integra);
    }

    [Fact]
    public void SinLaLineaDeFirmaNoHayRecuadro()
    {
        Assert.Null(FirmaPdf.BuscarZona(FirmaPrueba.Pdf("Sin ancla", "Atentamente"), "Por"));
        Assert.Null(FirmaPdf.BuscarZona("%PDF-1.4 sintetico"u8.ToArray(), "Por"));
        Assert.NotNull(FirmaPdf.BuscarZona(FirmaPrueba.Pdf("Empadronamiento", "Firma:"), "Firma:"));
    }

    [Theory]
    [InlineData(TipoCertificado.Trabajo, true)]
    [InlineData(TipoCertificado.Profesionales, true)]
    [InlineData(TipoCertificado.Dividendos, true)]
    [InlineData(TipoCertificado.Alquileres, true)]
    [InlineData(TipoCertificado.Empadronamiento, true)]
    [InlineData(TipoCertificado.Inquilinos, false)]
    [InlineData(TipoCertificado.Operaciones347, false)]
    public void SoloSeFirmanLosQueCertifican(TipoCertificado tipo, bool firma) => Assert.Equal(firma, FirmaCertificados.SeFirma(tipo));
}

/// <summary>
/// Firma de los certificados con la BD (firma-digital-pdf): con la casilla de la empresa, el definitivo sale firmado y el borrador no; sin ella, nada;
/// «Firmar» firma uno ya generado como versión nueva; sin certificado o caducado, no se genera y el error dice qué hacer. Datos y certificado sintéticos.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed class FirmaCertificadosAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly Actor _actor = new("operador.prueba");
    private readonly X509Certificate2 _cert = FirmaPrueba.Certificado();
    private static readonly DateTime Hoy = new(2026, 12, 28);

    private sealed class RelojFijo(DateTime ahora) : IReloj { public DateTime Ahora => ahora; }

    public void Dispose()
    {
        _cert.Dispose();
        _copia.Dispose();
    }

    private IBaseDatos Bd => _copia.Bd();

    private ServicioCertificados Servicio(X509Certificate2? cert) => new(Bd, new ServicioTgvi(Bd, new ClienteTgviHttp(), null, new RelojFijo(Hoy)), new RelojFijo(Hoy))
    {
        Firma = new FirmaCertificados(Bd, new RelojFijo(Hoy), cert is null ? null : _ => Task.FromResult<X509Certificate2?>(cert)),
    };

    /// <summary>Sin carpeta de documentos en la empresa, las versiones se guardan junto a la BD con la ruta relativa.</summary>
    private string Completa(string ruta) => Path.IsPathFullyQualified(ruta) ? ruta : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Bd.Ruta))!, ruta);

    private static byte[] Pdf(string html) => FirmaPrueba.Pdf("Certificado " + html.Length);

    private async Task SociedadAsync(bool firmar)
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética");
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await Bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Sociedades SET CIF = 'B12345674', PoblacionFiscal = 'Barcelona' WHERE IdSociedad = 'T01'");
            var siguiente = Convert.ToInt32(await s.EscalarAsync("SELECT IIf(MAX(IdVeriFactuConfiguracion) Is Null, 0, MAX(IdVeriFactuConfiguracion)) + 1 FROM VeriFactuConfiguracion"));
            return await s.EjecutarAsync("INSERT INTO VeriFactuConfiguracion (IdVeriFactuConfiguracion, IdSociedad, Entorno, FirmarCertificados) VALUES (?, 'T01', 'PRUEBAS', ?)",
                siguiente, firmar);
        });
    }

    private static (ListaCertificados Lista, FilaCertificado Fila) Uno(TipoCertificado tipo, bool definitivo)
    {
        var cal = new Certificado(tipo, "00000001R", tipo == TipoCertificado.Trabajo ? "A" : "", "Perceptor sintético", null, "Clave A", 1000m, 150m,
            [new LineaCertificado("Dinerarias", 1000m, 150m)], []);
        var fila = new FilaCertificado(cal, EstadoCertificado.SinGenerar, null, null, null, false, null, null, false);
        return (new ListaCertificados(2026, [fila], new Dictionary<TipoCertificado, EstadoTipoCertificado>
        {
            [tipo] = new(tipo, definitivo, definitivo ? "Modelo presentado" : "Modelo sin presentar", ""),
        }), fila);
    }

    private async Task<FilaCertificado> GuardadaAsync(ServicioCertificados s, TipoCertificado tipo, int idCertificado)
    {
        var (fecha, firmante, idDoc, definitivo) = await Bd.EjecutarAsync(x => x.ConsultarPrimeroAsync(
            "SELECT FechaFirma, Firmante, IdDocumento, Definitivo FROM CertificadosTerceros WHERE IdCertificadoTercero = ?",
            f => (f.FechaNula("FechaFirma"), f.Texto("Firmante"), f.EnteroNulo("IdDocumento"), f.Logico("Definitivo")), idCertificado));
        var (_, fila) = Uno(tipo, definitivo);
        return fila with { Estado = definitivo ? EstadoCertificado.Definitivo : EstadoCertificado.Borrador, IdCertificadoTercero = idCertificado, IdDocumento = idDoc,
            FechaGeneracion = Hoy, Definitivo = definitivo, FechaFirma = fecha, Firmante = firmante };
    }

    [Fact]
    public async Task ConLaCasillaElDefinitivoSaleFirmadoYSeAnota()
    {
        await SociedadAsync(firmar: true);
        var s = Servicio(_cert);
        var (lista, fila) = Uno(TipoCertificado.Trabajo, definitivo: true);
        var g = await s.GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.True(g.Valor.Firmado);
        var leida = FirmaPdf.Leer(await File.ReadAllBytesAsync(g.Valor.RutaCompleta));
        Assert.NotNull(leida);
        Assert.True(leida.Integra);
        var guardada = await GuardadaAsync(s, TipoCertificado.Trabajo, g.Valor.IdCertificadoTercero);
        Assert.True(guardada.Firmado);
        Assert.Contains("00000000T", guardada.Firmante);
    }

    [Fact]
    public async Task ElBorradorNuncaSeFirmaNiConLaCasilla()
    {
        await SociedadAsync(firmar: true);
        var (lista, fila) = Uno(TipoCertificado.Trabajo, definitivo: false);
        var g = await Servicio(_cert).GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.False(g.Valor.Firmado);
        Assert.False(FirmaPdf.EstaFirmado(await File.ReadAllBytesAsync(g.Valor.RutaCompleta)));
    }

    [Fact]
    public async Task LaRelacionDeInquilinosYEl347NoSeFirman()
    {
        await SociedadAsync(firmar: true);
        var (lista, fila) = Uno(TipoCertificado.Operaciones347, definitivo: true);
        var g = await Servicio(_cert).GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.False(g.Valor.Firmado);
    }

    [Fact]
    public async Task SinLaCasillaNoSeFirmaYFirmarLoFirmaComoVersionNueva()
    {
        await SociedadAsync(firmar: false);
        var s = Servicio(_cert);
        var (lista, fila) = Uno(TipoCertificado.Dividendos, definitivo: true);
        var g = await s.GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.True(g.EsCorrecto, g.Error?.TextoOperador());
        Assert.False(g.Valor.Firmado);
        var generada = await GuardadaAsync(s, TipoCertificado.Dividendos, g.Valor.IdCertificadoTercero);
        Assert.False(generada.Firmado);

        var f = await s.FirmarAsync(_ctx, generada, _actor);
        Assert.True(f.EsCorrecto, f.Error?.TextoOperador());
        Assert.Equal(g.Valor.IdDocumento, f.Valor.IdDocumento);
        var versiones = await new ProConta.Documentos.ServicioDocumentos(Bd, "").VersionesAsync(g.Valor.IdDocumento);
        Assert.Equal(2, versiones.Count);
        Assert.Equal("Firmado electrónicamente", versiones[0].Motivo);
        Assert.True(FirmaPdf.Leer(await File.ReadAllBytesAsync(Completa(versiones[0].RutaCompleta)))!.Integra);
        Assert.False(FirmaPdf.EstaFirmado(await File.ReadAllBytesAsync(Completa(versiones[1].RutaCompleta))));

        var firmada = await GuardadaAsync(s, TipoCertificado.Dividendos, g.Valor.IdCertificadoTercero);
        Assert.True(firmada.Firmado);
        // Otra vez: ya está firmado, y no crea otra versión.
        var otra = await s.FirmarAsync(_ctx, firmada with { FechaFirma = null }, _actor);
        Assert.Equal("Firma.YaFirmado", otra.Error?.Codigo);
        Assert.Equal(2, (await new ProConta.Documentos.ServicioDocumentos(Bd, "").VersionesAsync(g.Valor.IdDocumento)).Count);
    }

    [Fact]
    public async Task FirmarNoFirmaBorradoresNiDesactualizados()
    {
        await SociedadAsync(firmar: false);
        var s = Servicio(_cert);
        var (lista, fila) = Uno(TipoCertificado.Alquileres, definitivo: false);
        var g = await s.GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        var borrador = await GuardadaAsync(s, TipoCertificado.Alquileres, g.Valor.IdCertificadoTercero);
        Assert.Equal("Firma.Borrador", (await s.FirmarAsync(_ctx, borrador, _actor)).Error?.Codigo);
        var desactualizado = borrador with { Definitivo = true, Estado = EstadoCertificado.Desactualizado };
        Assert.Equal("Firma.Desactualizado", (await s.FirmarAsync(_ctx, desactualizado, _actor)).Error?.Codigo);
    }

    [Fact]
    public async Task SinCertificadoNoSeGeneraYElErrorDiceQueHacer()
    {
        await SociedadAsync(firmar: true);
        var (lista, fila) = Uno(TipoCertificado.Profesionales, definitivo: true);
        var g = await Servicio(null).GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.False(g.EsCorrecto);
        Assert.Equal("Firma.SinCertificado", g.Error!.Codigo);
        Assert.StartsWith("No lo he generado porque no he podido firmarlo.", g.Error.Mensaje);
        Assert.Contains("Parámetros y tablas › Empresas", g.Error.AccionCorrectora);
        Assert.Contains("desmarca «Firmar los certificados al generarlos»", g.Error.AccionCorrectora);
        Assert.Equal(0, Convert.ToInt32(await Bd.EjecutarAsync(x => x.EscalarAsync("SELECT COUNT(*) FROM CertificadosTerceros"))));
    }

    [Fact]
    public async Task ConElCertificadoCaducadoNoSeFirma()
    {
        await SociedadAsync(firmar: true);
        using var caducado = FirmaPrueba.Certificado(new DateTime(2026, 6, 30));
        var (lista, fila) = Uno(TipoCertificado.Trabajo, definitivo: true);
        var g = await Servicio(caducado).GenerarAsync(_ctx, lista, fila, Pdf, _actor);
        Assert.Equal("Firma.CertificadoCaducado", g.Error?.Codigo);
        Assert.Contains("30/06/2026", g.Error!.Mensaje);
    }
}
