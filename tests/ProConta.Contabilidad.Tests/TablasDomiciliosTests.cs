using ProConta.Contabilidad.Modelos;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Tablas auxiliares de domicilios de la AEAT embebidas en el programa y los códigos de la dirección del inmueble (activos/ficha-de-activo
/// 2026-12-10 18:37 y 18:41): tipos de vía, tipo de numeración, calificador, municipios y provincias.
/// </summary>
[Trait("Area", "Contabilidad")]
public sealed class TablasDomiciliosTests
{
    [Fact]
    public void Las_tablas_oficiales_estan_completas()
    {
        Assert.Equal(322, CodigosDireccion.TiposVia.Count);
        Assert.Equal(8132, TablasDomicilios.Municipios.Count);
        Assert.Equal(TablasDomicilios.Municipios.Count, TablasDomicilios.Municipios.Select(m => m.Codigo).Distinct().Count());
        Assert.All(TablasDomicilios.Municipios, m => Assert.Matches("^[0-9]{5}$", m.Codigo));
        Assert.Equal("BARCELONA", TablasDomicilios.Provincia("08"));
        Assert.Null(TablasDomicilios.Provincia("99"));
        Assert.Contains(CodigosDireccion.TiposVia, c => c.Texto == "CALLE · Calle");
        Assert.Contains(CodigosDireccion.TiposVia, c => c.Texto == "PSMAR · Paseo marítimo");
        Assert.All(CodigosDireccion.TiposVia, c => Assert.InRange(c.Codigo.Length, 1, 5));
    }

    [Theory]
    [InlineData("AVDA · Avenida", "AVDA")]
    [InlineData("avda", "AVDA")]
    [InlineData("Avenida", "AVDA")]
    [InlineData("  CALLE ", "CALLE")]
    [InlineData("xyz", "XYZ")]          // lo que no está en la lista se conserva
    [InlineData("", null)]
    public void El_tipo_de_via_se_guarda_como_codigo(string escrito, string? codigo) =>
        Assert.Equal(codigo, CodigosDireccion.Codigo(CodigosDireccion.TiposVia, escrito));

    [Theory]
    [InlineData("NÚM", "NUM")]
    [InlineData("KM. · Punto kilométrico", "KM.")]
    [InlineData("sin número", "S/N")]
    public void La_numeracion_admite_el_codigo_y_el_nombre(string escrito, string codigo) =>
        Assert.Equal(codigo, CodigosDireccion.Codigo(CodigosDireccion.TiposNumeracion, escrito));

    [Fact]
    public void El_calificador_admite_los_metros_de_un_punto_kilometrico()
    {
        Assert.Equal("BIS", CodigosDireccion.Codigo(CodigosDireccion.Calificadores, "bis"));
        Assert.Equal("250", CodigosDireccion.Codigo(CodigosDireccion.Calificadores, "250"));
        Assert.Equal("DUP · Duplicado", CodigosDireccion.Texto(CodigosDireccion.Calificadores, "DUP"));
        Assert.Equal("250", CodigosDireccion.Texto(CodigosDireccion.Calificadores, "250"));
    }

    [Theory]
    [InlineData("CALLE", "Calle")]
    [InlineData("AVDA", "Avenida")]
    [InlineData("TRVA", "Travesía")]
    [InlineData("CL", "Calle")]       // códigos antiguos de dos letras de la AEAT
    [InlineData("AV", "Avenida")]
    [InlineData("PZ", "Plaza")]
    [InlineData("QQQ", "Qqq")]
    public void El_nombre_del_tipo_de_via_para_los_documentos(string codigo, string nombre) =>
        Assert.Equal(nombre, CodigosDireccion.NombreTipoVia(codigo));

    [Fact]
    public void El_municipio_se_busca_por_codigo_y_por_nombre_en_su_provincia()
    {
        Assert.Equal("CASTELLDEFELS", TablasDomicilios.MunicipioDe("08056")!.Nombre);
        Assert.Equal("08056", TablasDomicilios.MunicipioPorNombre("08", "castelldefels")!.Codigo);
        Assert.Null(TablasDomicilios.MunicipioPorNombre("28", "castelldefels"));                   // en otra provincia no
        Assert.Equal("35016", TablasDomicilios.MunicipioPorNombre("35", "Las Palmas de Gran Canaria")!.Codigo);
        Assert.Equal("03014", TablasDomicilios.MunicipioPorNombre("03", "Alicante")!.Codigo);      // los bilingües, por cualquiera de los dos
        Assert.All(TablasDomicilios.MunicipiosDe("08"), m => Assert.StartsWith("08", m.Codigo));
    }
}
