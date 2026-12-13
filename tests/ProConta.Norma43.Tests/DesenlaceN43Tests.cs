using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;

namespace ProConta.Norma43.Tests;

/// <summary>Cuándo se puede desenlazar una línea desde la ficha del cliente (facturacion/cobros-cliente 2026-12-13), sin BD.</summary>
[Trait("Area", "Norma43")]
public sealed class DesenlaceN43Tests
{
    private static LineaN43 L(bool cerrado = false, int? especial = null, int? idExtractoDesglose = null, int? idLineaOrigen = null,
        int? idAsiento = null, bool propio = true) =>
        new(1, 1, 1, "Banco ficticio", "0000", "0000", new DateTime(2026, 5, 4), new DateTime(2026, 5, 4), 2026, cerrado, "H", 121m, null,
            "TRANSFERENCIA CLIENTE FICTICIO", null, null, null, null, null, [], idAsiento, propio, "Transferencia", null, especial, idExtractoDesglose, idLineaOrigen);

    [Fact]
    public void UnaTransferenciaNormalSePuedeDesenlazar()
    {
        Assert.Null(DesenlaceLineaN43.Bloqueo(L(), false, false));
        Assert.Null(DesenlaceLineaN43.Bloqueo(L(idAsiento: 10), false, false));
    }

    [Fact]
    public void LosCasosQueTienenSuPropiaAccionSeRechazanDiciendoCual()
    {
        Assert.Equal("Desenlace.EjercicioCerrado", DesenlaceLineaN43.Bloqueo(L(cerrado: true), false, false)?.Codigo);
        Assert.Equal("Desenlace.Recibo", DesenlaceLineaN43.Bloqueo(L(idLineaOrigen: 9), false, false)?.Codigo);
        Assert.Equal("Desenlace.Remesa", DesenlaceLineaN43.Bloqueo(L(idExtractoDesglose: 3), false, false)?.Codigo);
        Assert.Equal("Desenlace.Remesa", DesenlaceLineaN43.Bloqueo(L(especial: 5), false, false)?.Codigo);
        Assert.Equal("Desenlace.Devolucion", DesenlaceLineaN43.Bloqueo(L(), true, false)?.Codigo);
        Assert.Equal("Desenlace.Devolucion", DesenlaceLineaN43.Bloqueo(L(especial: 6), false, false)?.Codigo);
        Assert.Equal("Desenlace.CobroReserva", DesenlaceLineaN43.Bloqueo(L(), false, true)?.Codigo);
    }

    [Fact]
    public void UnAsientoDelErpCompartidoOBloqueadoNoSeBorraDesdeLaFicha()
    {
        Assert.Equal("Desenlace.AsientoCompartido",
            DesenlaceLineaN43.Bloqueo(L(idAsiento: 10, propio: false) with { LineasMismoAsiento = [2] }, false, false)?.Codigo);
        Assert.Equal("Desenlace.AsientoErp",
            DesenlaceLineaN43.Bloqueo(L(idAsiento: 10, propio: false) with { BloqueoDeshacerErp = "Lleva apuntes de otras cuentas." }, false, false)?.Codigo);
        Assert.Null(DesenlaceLineaN43.Bloqueo(L(idAsiento: 10, propio: false), false, false));
    }
}
