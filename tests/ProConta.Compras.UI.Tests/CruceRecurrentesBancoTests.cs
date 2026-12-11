using ProConta.Compras.Recurrentes;
using ProConta.Compras.UI.VistaModelos;
using ProConta.Norma43.FacturasPendientes;
using ProConta.Norma43.Lineas;
using ProConta.Terceros.Roles;

namespace ProConta.Compras.UI.Tests;

/// <summary>
/// Compras › Facturas pendientes (compras/facturas-pendientes-desde-banco 2026-12-11): el periodo recurrente que ya tiene su cargo del banco va en
/// la fila del cargo y no sale dos veces; los demás periodos salen solos. Datos inventados.
/// </summary>
[Trait("Area", "Compras")]
public sealed class CruceRecurrentesBancoTests
{
    private const int IdTercero = 70;

    private static FacturaPendienteBanco Cargo(int id, DateTime fecha, int? idTercero = IdTercero, SituacionFacturaBanco situacion = SituacionFacturaBanco.FaltaFactura)
    {
        var linea = new LineaN43(id, 1, 1, "Banco ficticio", "0000", "0000", fecha, fecha, fecha.Year, false, "D", 50m, null, "RECIBO", null, null, null,
            null, null, [], null, false, "Recibo");
        var mov = new MovimientoBancoN43(id, fecha, true, "03", "RECIBO SUMINISTROS FICTICIOS SL", 50m, "Banco ficticio");
        var lectura = LectorTextoBancoN43.Leer(mov, "EMPRESA FICTICIA SL", ["B00000001"]);
        var tercero = idTercero is int t ? new TerceroEncontrado(new TerceroFacturaBanco(t, 7, "SUMINISTROS FICTICIOS SL", null, "B00000002", null, new HashSet<int> { 41 }), true, false) : null;
        return new FacturaPendienteBanco(linea, mov, lectura, tercero, null, null, null, null, new ClasificacionFacturaBanco(situacion, 70, [], null));
    }

    private static FacturaRecurrentePendiente Periodo(DateTime esperada, bool descartada = false, int idTercero = IdTercero) =>
        new(7, idTercero, "SUMINISTROS FICTICIOS SL", PeriodicidadFacturas.Mensual, false, new DateTime(esperada.Year, esperada.Month, 1), esperada,
            50m, esperada.AddMonths(-1), 900, descartada);

    [Fact]
    public void El_periodo_con_su_cargo_va_en_la_fila_del_cargo_y_no_sale_solo()
    {
        var (porLinea, sueltas) = CruceRecurrentesBanco.Cruzar([Cargo(1, new DateTime(2026, 10, 8))], [Periodo(new DateTime(2026, 10, 5))]);

        Assert.Equal(new DateTime(2026, 10, 1), porLinea[1].Periodo);
        Assert.Empty(sueltas);
    }

    [Fact]
    public void Cada_periodo_se_queda_con_el_cargo_mas_cercano_y_un_cargo_cubre_un_solo_periodo()
    {
        var cargos = new[] { Cargo(1, new DateTime(2026, 9, 6)), Cargo(2, new DateTime(2026, 10, 7)) };
        var periodos = new[] { Periodo(new DateTime(2026, 9, 5)), Periodo(new DateTime(2026, 10, 5)), Periodo(new DateTime(2026, 11, 5)) };

        var (porLinea, sueltas) = CruceRecurrentesBanco.Cruzar(cargos, periodos);

        Assert.Equal(9, porLinea[1].Periodo.Month);
        Assert.Equal(10, porLinea[2].Periodo.Month);
        Assert.Equal(11, Assert.Single(sueltas).Periodo.Month);
    }

    [Fact]
    public void No_cruza_con_otro_tercero_lejos_de_la_fecha_con_cargos_que_no_necesitan_factura_ni_periodos_descartados()
    {
        var cargos = new[]
        {
            Cargo(1, new DateTime(2026, 10, 6), idTercero: 99),
            Cargo(2, new DateTime(2026, 12, 1)),
            Cargo(3, new DateTime(2026, 10, 6), situacion: SituacionFacturaBanco.NoNecesita),
            Cargo(4, new DateTime(2026, 8, 6)),
        };
        var periodos = new[] { Periodo(new DateTime(2026, 10, 5)), Periodo(new DateTime(2026, 8, 5), descartada: true) };

        var (porLinea, sueltas) = CruceRecurrentesBanco.Cruzar(cargos, periodos);

        Assert.Empty(porLinea);
        Assert.Equal(2, sueltas.Count);
    }
}
