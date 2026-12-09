using ProConta.Nucleo.Identificacion;

namespace ProConta.Nucleo.Tests;

// Propuesta de la zona fiscal del tercero (terceros/tercero/zona-fiscal). NIF sintéticos, no de personas ni empresas reales.
[Trait("Area", "Nucleo")]
public class ZonaFiscalTests
{
    [Theory]
    [InlineData("B12345674", null, null, null, ZonaFiscal.Peninsula)]
    [InlineData("ESB12345674", null, null, "08001", ZonaFiscal.Peninsula)]
    [InlineData("12345678Z", "NIF", "724", "07001", ZonaFiscal.Peninsula)]
    [InlineData("B12345674", null, "724", "35001", ZonaFiscal.Canarias)]
    [InlineData("B12345674", null, null, "38200", ZonaFiscal.Canarias)]
    [InlineData("B12345674", null, null, "51001", ZonaFiscal.Canarias)]
    [InlineData("B12345674", null, null, "52001", ZonaFiscal.Canarias)]
    [InlineData("IE1234567X", "VAT", null, null, ZonaFiscal.UnionEuropea)]
    [InlineData("FR12345678901", null, null, null, ZonaFiscal.UnionEuropea)]
    [InlineData("EL123456789", null, null, null, ZonaFiscal.UnionEuropea)]
    [InlineData("GB123456789", null, null, null, ZonaFiscal.FueraUe)]
    [InlineData("US123456789", null, null, null, ZonaFiscal.FueraUe)]
    [InlineData("ZZ123456", "VAT", null, null, ZonaFiscal.FueraUe)]
    [InlineData(null, null, "276", null, ZonaFiscal.UnionEuropea)]
    [InlineData(null, null, "PT", null, ZonaFiscal.UnionEuropea)]
    [InlineData(null, null, "840", null, ZonaFiscal.FueraUe)]
    [InlineData(null, null, "724", "38001", ZonaFiscal.Canarias)]
    [InlineData("", null, "ES", "28001", ZonaFiscal.Peninsula)]
    public void SeProponePorNifPaisYCodigoPostal(string? nif, string? tipo, string? pais, string? cp, ZonaFiscal esperada)
    {
        var p = ZonasFiscales.Proponer(nif, tipo, pais, cp);
        Assert.NotNull(p);
        Assert.Equal(esperada, p.Zona);
        Assert.False(string.IsNullOrWhiteSpace(p.Motivo));
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("B1234567X", "OTRO", null, null)]
    [InlineData("ZZ123456", null, null, null)]
    public void SinDatosQueLaDiganNoSePropone(string? nif, string? tipo, string? pais, string? cp) =>
        Assert.Null(ZonasFiscales.Proponer(nif, tipo, pais, cp));

    [Fact]
    public void ElViesValidoPoneUnionEuropeaAunqueElNifNoLleveElPrefijo() =>
        Assert.Equal(ZonaFiscal.UnionEuropea, ZonasFiscales.Proponer("123456789", "VAT", null, null, enVies: true)?.Zona);

    [Fact]
    public void UnNifEspanolConDomicilioFueraNoMiraElCodigoPostal() =>
        Assert.Equal(ZonaFiscal.Peninsula, ZonasFiscales.Proponer("B12345674", null, "620", "35001")?.Zona);

    [Fact]
    public void LosCodigosSeGuardanYSeLeen()
    {
        foreach (var z in ZonasFiscales.Todas)
        {
            Assert.Equal(z, ZonasFiscales.Desde(ZonasFiscales.Codigo(z)));
            Assert.True(ZonasFiscales.Codigo(z).Length <= 10);
            Assert.False(string.IsNullOrWhiteSpace(ZonasFiscales.Texto(z)));
        }
        Assert.Null(ZonasFiscales.Desde(null));
        Assert.Null(ZonasFiscales.Desde("OTRA"));
        Assert.Equal("", ZonasFiscales.Texto((ZonaFiscal?)null));
    }
}
