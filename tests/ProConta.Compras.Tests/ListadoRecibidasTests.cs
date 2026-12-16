using ProConta.Compras.Facturas;

namespace ProConta.Compras.Tests;

/// <summary>Base que una factura recibida lleva al libro de soportado, para el aviso del informe para la gestoría.</summary>
[Trait("Area", "Compras")]
public sealed class ListadoRecibidasTests
{
    [Theory]
    [InlineData(TipoFacturaCompra.Nacional, true, 12, 0, 12)]
    [InlineData(TipoFacturaCompra.Ticket, true, 16.16, 0, 16.16)]
    [InlineData(TipoFacturaCompra.Ticket, false, 16.16, 0, 0)]
    [InlineData(TipoFacturaCompra.IvaOtroPais, true, 50, 0, 0)]
    [InlineData(TipoFacturaCompra.DespachoAduanas, true, 12, 15.90, 27.90)]
    [InlineData(TipoFacturaCompra.IntraServicios, true, 100, 0, 100)]
    public void LaBaseDelLibroSigueAlTipoDeFactura(TipoFacturaCompra tipo, bool nuestroNif, double @base, double baseDua, double esperada) =>
        Assert.Equal((decimal)esperada, ListadoRecibidas.BaseEnLibro((int)tipo, nuestroNif, (decimal)@base, (decimal)baseDua));

    [Fact]
    public void SinTipoCuentaSuBase() => Assert.Equal(7.5m, ListadoRecibidas.BaseEnLibro(null, false, 7.5m, 3m));
}
