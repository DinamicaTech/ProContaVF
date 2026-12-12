using ProConta.Compras.Facturas;
using ProConta.Nucleo.Contexto;

namespace ProConta.Compras.Tests;

/// <summary>
/// Qué supone cada cambio en una factura de compra contabilizada (compras/pantallas 2026-12-12, propietario 11:36): solo guardar,
/// actualizar el asiento en su sitio o re-exportar. Sin BD.
/// </summary>
[Trait("Area", "Compras")]
public sealed class EfectoCambioCompraTests
{
    private static readonly ContextoSociedadEjercicio Ctx = new("T01", 9001, 2026);

    private static FacturaCompra F() => new()
    {
        Ejercicio = Ctx, IdRegistro = 100, IdProveedor = 7, NifProveedor = "B00000000", NumeroFactura = "FA1", Fecha = new DateTime(2026, 6, 1),
        BaseImponible = 100m, CuotaIva = 21m, ImporteTotal = 121m, CuentaGasto = "6290000", IdCentroCoste = 1, Concepto = "Prov Fact: FA1",
        ConceptoAbreviado = "Luz", Notas = "nota", IdFormaPago = 1, RutaPdf = @"X:\f.pdf", Md5 = "0123456789abcdef0123456789abcdef",
    };

    private static string? Actividad(int centro) => centro switch { 1 or 2 => "GEN", 3 => "TUR", _ => null };

    private static EfectoCambioCompra Efecto(Action<FacturaCompra> cambio)
    {
        var antes = F();
        var despues = F();
        cambio(despues);
        return FacturaCompra.Efecto(antes, despues, Actividad);
    }

    [Fact]
    public void Sin_cambios_es_ninguno() => Assert.Equal(EfectoCambioCompra.Ninguno, Efecto(_ => { }));

    [Fact]
    public void Notas_forma_de_pago_y_factura_que_rectifica_no_tocan_el_asiento()
    {
        Assert.Equal(EfectoCambioCompra.SinAsiento, Efecto(f => f.Notas = "otra"));
        Assert.Equal(EfectoCambioCompra.SinAsiento, Efecto(f => f.IdFormaPago = 2));
        Assert.Equal(EfectoCambioCompra.SinAsiento, Efecto(f => f.IdRegistroFacturaRectificada = 50));
        Assert.False(FacturaCompra.AfectaAlAsiento(F(), new Func<FacturaCompra>(() => { var f = F(); f.Notas = "x"; f.IdRegistroFacturaRectificada = 50; return f; })()));
    }

    [Fact]
    public void Textos_numero_cuenta_del_mismo_grupo_y_centro_de_la_misma_actividad_no_tienen_efecto_fiscal()
    {
        Assert.Equal(EfectoCambioCompra.AsientoSinEfectoFiscal, Efecto(f => f.ConceptoAbreviado = "Gas"));
        Assert.Equal(EfectoCambioCompra.AsientoSinEfectoFiscal, Efecto(f => f.ConceptoFactura = "Suministro"));
        Assert.Equal(EfectoCambioCompra.AsientoSinEfectoFiscal, Efecto(f => f.NumeroFactura = "FA2"));
        Assert.Equal(EfectoCambioCompra.AsientoSinEfectoFiscal, Efecto(f => f.CuentaGasto = "6280000"));
        Assert.Equal(EfectoCambioCompra.AsientoSinEfectoFiscal, Efecto(f => f.IdCentroCoste = 2));
        Assert.True(FacturaCompra.AfectaAlAsiento(F(), new Func<FacturaCompra>(() => { var f = F(); f.ConceptoAbreviado = "Gas"; return f; })()));
    }

    [Fact]
    public void Lo_fiscal_pide_reexportar_y_manda_sobre_lo_demas()
    {
        Assert.Equal(EfectoCambioCompra.Fiscal, Efecto(f => f.CuentaGasto = "2160000"));   // otro grupo
        Assert.Equal(EfectoCambioCompra.Fiscal, Efecto(f => f.IdCentroCoste = 3));         // otra actividad
        Assert.Equal(EfectoCambioCompra.Fiscal, Efecto(f => f.Fecha = new DateTime(2026, 6, 2)));
        Assert.Equal(EfectoCambioCompra.Fiscal, Efecto(f => f.ImporteTotal = 122m));
        Assert.Equal(EfectoCambioCompra.Fiscal, Efecto(f => { f.ConceptoAbreviado = "Gas"; f.IdProveedor = 8; }));
        // Sin saber las actividades, cambiar de centro es fiscal.
        var d = F();
        d.IdCentroCoste = 2;
        Assert.Equal(EfectoCambioCompra.Fiscal, FacturaCompra.Efecto(F(), d));
    }

    [Fact]
    public void Dice_que_campos_cambian()
    {
        var d = F();
        d.ConceptoAbreviado = "Gas";
        d.Notas = "otra";
        Assert.Equal(["abreviado", "notas"], FacturaCompra.Cambios(F(), d, Actividad).Select(c => c.Campo));
    }
}
