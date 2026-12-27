using ProConta.Facturacion.Contratos;

namespace ProConta.Facturacion.Tests;

/// <summary>Certificado de alquiler para el empadronamiento (facturacion/contratos/certificado-empadronamiento), sin BD y con datos sintéticos.</summary>
[Trait("Area", "Facturacion")]
public sealed class CertificadoEmpadronamientoTests
{
    private static DatosCertificadoEmpadronamiento Datos(string? nifSociedad = "B00000000", string? nifArrendatario = "00000000T", string? direccion = "Calle Prueba 1, 2º 1ª") => new(
        new SociedadContrato("Sociedad Sintética SL", nifSociedad, "Calle Sede 9", null, null, null, new PersonaFirma(1, "Rosa Firmante", "11111111H")),
        new ActivoContrato(5, "Piso Prueba", direccion, "Pueblo", "Pueblo", "0000000AA0000A0001AA", null, null, null, null, null, null),
        [new TerceroContrato(7, "Ana Inquilina", nifArrendatario, false, null, null, null, null), new TerceroContrato(8, "Luis <Inquilino>", "22222222J", false, null, null, null, null)],
        new DateTime(2026, 1, 10), new DateTime(2026, 2, 1), new DateTime(2027, 1, 31), "Pueblo", new DateTime(2026, 12, 27), "CA-0004");

    [Fact]
    public void Completo_lleva_sociedad_firmante_inmueble_arrendatarios_y_fechas()
    {
        var d = Datos();
        Assert.Empty(CertificadoEmpadronamiento.Faltan(d));
        var crudo = CertificadoEmpadronamiento.Html(d);
        Assert.Contains("Luis &lt;Inquilino&gt;", crudo);
        var html = System.Net.WebUtility.HtmlDecode(crudo);
        Assert.Contains("EMPADRONAMIENTO", html);
        Assert.Contains("Sociedad Sintética SL", html);
        Assert.Contains("Rosa Firmante", html);
        Assert.Contains("Calle Prueba 1, 2º 1ª", html);
        Assert.Contains("0000000AA0000A0001AA", html);
        Assert.Contains("00000000T", html);
        Assert.Contains("1 de febrero de 2026", html);
        Assert.Contains("27 de diciembre de 2026", html);
    }

    [Fact]
    public void Dice_lo_que_falta()
    {
        var f = CertificadoEmpadronamiento.Faltan(Datos(nifSociedad: null, nifArrendatario: " ", direccion: null));
        Assert.Contains("el NIF de la sociedad", f);
        Assert.Contains("la dirección del inmueble", f);
        Assert.Contains("el NIF o NIE de Ana Inquilina", f);
        Assert.Equal(3, f.Count);
    }
}
