using ProConta.Nucleo.Identificacion;

namespace ProConta.Nucleo.Tests;

// Todos los NIF de estas pruebas son sintéticos (calculados), no de personas ni empresas reales.
[Trait("Area", "Nucleo")]
public class NifTests
{
    [Theory]
    [InlineData("12345678Z", TipoNif.Dni)]
    [InlineData("00000000T", TipoNif.Dni)]
    [InlineData("X1234567L", TipoNif.Nie)]
    [InlineData("Y1234567X", TipoNif.Nie)]
    [InlineData("K1234567L", TipoNif.Especial)]
    [InlineData("B12345674", TipoNif.Entidad)]
    [InlineData("Q1234567D", TipoNif.Entidad)]
    [InlineData("G1234567D", TipoNif.Entidad)]
    [InlineData("G12345674", TipoNif.Entidad)]
    public void NifValidoSeAcepta(string texto, TipoNif tipo)
    {
        var r = Nif.Validar(texto);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(texto, r.Valor.Valor);
        Assert.Equal(tipo, r.Valor.Tipo);
    }

    [Theory]
    [InlineData(" 12345678-z ", "12345678Z")]
    [InlineData("es b12345674", "B12345674")]
    [InlineData("x.1234567.l", "X1234567L")]
    public void SeNormalizaAntesDeValidar(string texto, string esperado)
    {
        var r = Nif.Validar(texto);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(esperado, r.Valor.Valor);
    }

    [Theory]
    [InlineData("12345678A", "NIF.Control")]
    [InlineData("X1234567A", "NIF.Control")]
    [InlineData("B1234567D", "NIF.Control")]   // B exige cifra
    [InlineData("Q12345674", "NIF.Control")]   // Q exige letra
    [InlineData("B12345675", "NIF.Control")]
    [InlineData("1234567Z", "NIF.Longitud")]
    [InlineData("", "NIF.Vacio")]
    [InlineData(null, "NIF.Vacio")]
    [InlineData("I12345674", "NIF.Formato")]
    [InlineData("1234A678Z", "NIF.Formato")]
    public void NifIncorrectoDaErrorExplicado(string? texto, string codigo)
    {
        var r = Nif.Validar(texto);
        Assert.False(r.EsCorrecto);
        Assert.Equal(codigo, r.Error!.Codigo);
        Assert.False(string.IsNullOrWhiteSpace(r.Error.Causa));
        Assert.False(string.IsNullOrWhiteSpace(r.Error.AccionCorrectora));
    }

    [Fact]
    public void ErrorDeControlIndicaElCaracterEsperado()
    {
        var r = Nif.Validar("12345678A");
        Assert.Contains("Z", r.Error!.Causa);
    }
    // Letra de control al salir del campo (terceros/tercero, propietario 2026-12-15 20:12).
    [Theory]
    [InlineData("12345678", "12345678Z")]
    [InlineData(" 12.345.678 ", "12345678Z")]
    [InlineData("00123456", "00123456S")]
    [InlineData("x1234567", "X1234567L")]
    [InlineData("Y1234567", "Y1234567X")]
    [InlineData("Z1234567", "Z1234567R")]
    public void CompletarLetraAnadeLaDelDniOElNie(string texto, string esperado)
    {
        var completo = Nif.CompletarLetra(texto);
        Assert.Equal(esperado, completo);
        Assert.True(Nif.EsValido(completo));
    }

    [Theory]
    [InlineData("12345678Z")]      // ya la lleva
    [InlineData("12345678A")]      // la lleva mal: no se toca (la comprobación la avisa al guardar)
    [InlineData("B12345674")]      // entidad
    [InlineData("B1234567")]       // entidad incompleta: no tiene letra que calcular
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("DE123456789")]    // IVA extranjero
    [InlineData("PASAPORTE1")]
    [InlineData("00000007")]       // relleno, no un DNI
    [InlineData("")]
    [InlineData(null)]
    public void CompletarLetraNoTocaLoQueNoEsUnDniONieSinLetra(string? texto) => Assert.Null(Nif.CompletarLetra(texto));

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("ES", true)]
    [InlineData("724", true)]
    [InlineData("España", true)]
    [InlineData("FR", false)]
    [InlineData("208", false)]
    public void PaisEspanolPorLaFicha(string? pais, bool esperado) => Assert.Equal(esperado, Nif.PaisEspanol(pais));

    [Theory]
    [InlineData(null, true)]
    [InlineData("NIF", true)]
    [InlineData("nie", true)]
    [InlineData("VAT", false)]
    [InlineData("OTRO", false)]
    [InlineData("PASAPORTE", false)]
    public void IdentificacionEspanolaPorElTipo(string? tipo, bool esperado) => Assert.Equal(esperado, Nif.IdentificacionEspanola(tipo));

    [Theory]
    [InlineData("NIF", null, true)]
    [InlineData("OTRO", null, true)]      // como quedaron al migrar los NIF españoles que no validaban
    [InlineData("OTRO", "ES", true)]
    [InlineData("OTRO", "FR", false)]
    [InlineData("NIF", "FR", false)]
    [InlineData("VAT", null, false)]
    [InlineData("PASAPORTE", "ESP", false)]
    public void AdmiteLetraSoloSiPuedeSerUnNifEspanol(string? tipo, string? pais, bool esperado) => Assert.Equal(esperado, Nif.AdmiteLetra(tipo, pais));
}
