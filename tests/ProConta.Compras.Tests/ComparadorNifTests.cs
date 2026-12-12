using ProConta.Compras.Facturas;

namespace ProConta.Compras.Tests;

/// <summary>Regla de «mismo NIF» del proveedor en compras (compras/pantallas 2026-12-12), con datos inventados.</summary>
[Trait("Area", "Compras")]
public sealed class ComparadorNifTests
{
    [Theory]
    [InlineData("ESW0184081H", "W0184081H")]      // la factura de Amazon: el PDF trae el prefijo, el tercero no
    [InlineData("W0184081H", "es-W0184081H")]     // al revés, con guion y en minúsculas
    [InlineData("ES B-22.222.222", "B22222222")]  // separadores
    [InlineData("b22222222", "B22222222")]
    public void El_prefijo_ES_y_los_separadores_no_cuentan(string a, string b)
    {
        Assert.True(ComparadorNif.Mismo(a, b));
        Assert.True(ComparadorNif.Mismo(b, a));
    }

    [Theory]
    [InlineData("FR12345678901", "12345678901")]  // otro país: su número de IVA es otro
    [InlineData("ESB22222222", "B22222223")]
    [InlineData("", "")]                          // dos vacíos no son el mismo
    [InlineData(null, "B22222222")]
    public void Otros_paises_o_numeros_distintos_no_coinciden(string? a, string? b) => Assert.False(ComparadorNif.Mismo(a, b));

    [Fact]
    public void La_carpeta_no_se_descarta_si_el_pdf_trae_el_nif_con_ES() =>
        Assert.True(FacturaCompra.MismoNif("W0184081H", "ESW0184081H"));
}
