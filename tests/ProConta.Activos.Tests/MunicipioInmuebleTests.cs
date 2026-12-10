using ProConta.Activos.Gestion;

namespace ProConta.Activos.Tests;

/// <summary>
/// Provincia y municipio de la dirección del inmueble (activos/ficha-de-activo 2026-12-10 18:41): la provincia del código postal y el municipio solo
/// cuando es seguro (otros inmuebles con ese código postal o un nombre que solo tiene un municipio en la provincia). Datos sintéticos.
/// </summary>
[Trait("Area", "Activos")]
public sealed class MunicipioInmuebleTests
{
    [Theory]
    [InlineData("08860", "08")]
    [InlineData("28001", "28")]
    [InlineData("53000", null)]
    [InlineData("0886", null)]
    [InlineData("", null)]
    public void La_provincia_sale_del_codigo_postal(string cp, string? provincia) => Assert.Equal(provincia, MunicipioInmueble.ProvinciaDe(cp));

    [Fact]
    public void Se_propone_el_municipio_de_otros_inmuebles_con_el_mismo_codigo_postal()
    {
        Assert.Equal("08056", MunicipioInmueble.Proponer("08860", null, ["08056", "08056"])!.Codigo);
        Assert.Null(MunicipioInmueble.Proponer("08860", null, ["08056", "08001"]));                // dos distintos: no es seguro
        Assert.Null(MunicipioInmueble.Proponer("08860", null, ["28079"]));                         // de otra provincia: no
        Assert.Null(MunicipioInmueble.Proponer("08860", null, []));
    }

    [Fact]
    public void Se_propone_el_municipio_por_el_nombre_ya_escrito()
    {
        Assert.Equal("08056", MunicipioInmueble.Proponer("08860", "Castelldefels", [])!.Codigo);
        Assert.Equal("08056", MunicipioInmueble.Proponer("08860", "Castelldefels", ["08056", "08001"])!.Codigo);
        Assert.Null(MunicipioInmueble.Proponer("28001", "Castelldefels", []));                     // no está en esa provincia
    }

    [Fact]
    public void Lo_elegido_en_el_desplegable_da_codigo_y_nombre()
    {
        Assert.Equal("08056", MunicipioInmueble.Resolver("08056 · CASTELLDEFELS", "08")!.Codigo);
        Assert.Equal("08056", MunicipioInmueble.Resolver("08056", null)!.Codigo);
        Assert.Equal("08056", MunicipioInmueble.Resolver("castelldefels", "08")!.Codigo);
        Assert.Null(MunicipioInmueble.Resolver("Pueblo inventado", "08"));
    }

    [Fact]
    public void Al_guardar_se_completa_la_provincia_y_el_municipio_seguro()
    {
        var d = MunicipioInmueble.Completar(new DomicilioInmueble(CodigoPostal: "08860", Municipio: "CASTELLDEFELS"), []);
        Assert.Equal(("08", "08056", "CASTELLDEFELS"), (d.CodigoProvincia, d.CodigoMunicipio, d.Municipio));
        // Con código de municipio no se toca, aunque el nombre no coincida.
        var guardado = MunicipioInmueble.Completar(new DomicilioInmueble(CodigoPostal: "08860", Municipio: "OTRO", CodigoMunicipio: "99999"), ["08056"]);
        Assert.Equal(("99999", "OTRO"), (guardado.CodigoMunicipio, guardado.Municipio));
        // Sin código postal, la provincia sale del municipio.
        Assert.Equal("28", MunicipioInmueble.Completar(new DomicilioInmueble(CodigoMunicipio: "28079"), []).CodigoProvincia);
        // Los nombres de más de 30 caracteres se cortan a lo que cabe en la columna.
        var largo = ProConta.Contabilidad.Modelos.TablasDomicilios.Municipios.First(m => m.Nombre.Length > 30);
        Assert.InRange(MunicipioInmueble.Nombre(largo).Length, 1, 30);
    }

    [Fact]
    public void La_direccion_se_valida_igual_en_la_ficha_y_en_parametros()
    {
        Assert.Empty(new DomicilioInmueble("CALLE", "MAYOR", "NUM", "7", CodigoPostal: "08860", CodigoMunicipio: "08056", CodigoProvincia: "08").Validar());
        var e = new DomicilioInmueble(NumeroCasa: "123456", CodigoPostal: "8860", CodigoMunicipio: "8056", CodigoProvincia: "8").Validar();
        Assert.Equal(["NumeroCasa", "CodigoProvincia", "CodigoMunicipio", "CodigoPostal"], e.Select(x => x.Columna));
    }
}
