using ProConta.Facturacion.CobrosCliente;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.RemesasSepa;

namespace ProConta.Facturacion.Tests;

/// <summary>Reglas de la pestaña Cobros de la ficha del cliente (facturacion/cobros-cliente 2026-12-13), sin BD.</summary>
[Trait("Area", "Facturacion")]
public sealed class CobrosClienteTests
{
    private static MovimientoCobro M(int id, string fecha, TipoMovimientoCobro tipo, decimal importe)
    {
        var f = DateTime.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture);
        return new(id, f, f.Year, "Banco ficticio", "TRANSFERENCIA", tipo, null, [], importe, null, null);
    }

    private static ReciboCliente R(int? idRecibo, string fecha, decimal importe, EstadoReciboCliente estado, int? linea = null,
        int? lineaDevolucion = null, string? fechaDevolucion = null, string? estadoRemesa = EstadosRemesaSepa.Cargada)
    {
        var f = DateTime.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture);
        return new(idRecibo, f, f.Year, idRecibo is null ? null : "R-1", idRecibo is null ? null : 1, 1, "F1", "Alquiler", 1, importe, estado, null,
            linea, linea is null ? null : f, lineaDevolucion,
            fechaDevolucion is null ? null : DateTime.Parse(fechaDevolucion, System.Globalization.CultureInfo.InvariantCulture),
            idRecibo is null ? null : estadoRemesa);
    }

    [Theory]
    [InlineData(true, true, true, 10, TipoMovimientoCobro.Devolucion)]
    [InlineData(false, true, true, 10, TipoMovimientoCobro.CobroParcial)]
    [InlineData(false, false, true, 10, TipoMovimientoCobro.Cobro)]
    [InlineData(false, false, false, 10, TipoMovimientoCobro.ACuenta)]
    [InlineData(false, false, false, -10, TipoMovimientoCobro.Cargo)]
    public void ElTipoDelMovimientoSaleDeSusEnlaces(bool devuelve, bool parcial, bool cobra, int importe, TipoMovimientoCobro esperado) =>
        Assert.Equal(esperado, ReglasCobrosCliente.Tipo(devuelve, parcial, cobra, importe));

    [Fact]
    public void UnaSubcuentaCompartidaConOtroClienteNoCuentaComoPropia()
    {
        var cuentas = new[] { (7, 100), (7, 200), (8, 200), (8, 300) };
        Assert.Equal(new HashSet<int> { 100 }, ReglasCobrosCliente.CuentasPropias(cuentas, 7));
    }

    [Theory]
    [InlineData(EstadosRemesaSepa.Generada, EstadoReciboCliente.Pendiente, true)]
    [InlineData(EstadosRemesaSepa.Enviada, EstadoReciboCliente.Pendiente, true)]
    [InlineData(EstadosRemesaSepa.Cargada, EstadoReciboCliente.Cobrado, true)]
    [InlineData(EstadosRemesaSepa.Cargada, EstadoReciboCliente.Devuelto, false)]
    [InlineData(EstadosRemesaSepa.Borrador, EstadoReciboCliente.Pendiente, false)]
    public void SoloSeMarcaDevueltoUnReciboDeRemesaEmitidaQueNoLoEste(string estadoRemesa, EstadoReciboCliente estado, bool esperado) =>
        Assert.Equal(esperado, ReglasCobrosCliente.SePuedeMarcarDevuelto(R(1, "2026-05-01", 50m, estado, estadoRemesa: estadoRemesa)));

    [Fact]
    public void UnReciboDeRemesaDelBancoNoSeMarcaDevuelto() =>
        Assert.False(ReglasCobrosCliente.SePuedeMarcarDevuelto(R(null, "2026-05-01", 50m, EstadoReciboCliente.Cobrado, linea: 4)));

    [Fact]
    public void ElResumenSumaLoCobradoDelEjercicioYCuentaSinConciliarYDevoluciones()
    {
        var cobros = new CobrosDeCliente(
            [
                M(1, "2026-02-10", TipoMovimientoCobro.Cobro, 100m),
                M(2, "2026-03-10", TipoMovimientoCobro.ACuenta, 20m),
                M(3, "2025-12-10", TipoMovimientoCobro.Cobro, 999m), // otro ejercicio
                M(4, "2026-04-10", TipoMovimientoCobro.Devolucion, -50m), // devolución del recibo 11
                M(5, "2026-06-10", TipoMovimientoCobro.Devolucion, -30m), // devolución suelta
            ],
            [
                R(10, "2026-05-01", 50m, EstadoReciboCliente.Cobrado, linea: 40),
                R(11, "2026-04-01", 50m, EstadoReciboCliente.Devuelto, linea: 41, lineaDevolucion: 4, fechaDevolucion: "2026-04-10"),
                R(12, "2026-07-01", 70m, EstadoReciboCliente.Cobrado), // sin conciliar
                R(13, "2026-08-01", 80m, EstadoReciboCliente.Devuelto, linea: 43, fechaDevolucion: "2026-08-05"), // devolución marcada a mano, sin su línea N43
                R(null, "2026-01-01", 40m, EstadoReciboCliente.Cobrado, linea: 42), // remesa del banco: siempre conciliado
            ]);
        var r = ReglasCobrosCliente.Resumir(cobros, [], new Dictionary<int, SituacionCobro>(), 2026);
        Assert.Equal(100m + 20m + 50m + 70m + 40m, r.Cobrado);
        Assert.Equal(1, r.SinConciliar);
        Assert.Equal(70m, r.ImporteSinConciliar);
        Assert.Equal(3, r.Devoluciones);
        Assert.Equal(50m + 80m + 30m, r.ImporteDevoluciones);
    }
}
