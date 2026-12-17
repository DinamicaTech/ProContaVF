using ProConta.Informes.Excel;
using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Céntimos residuales tras lanzar el proceso y pasivo deudor de Inicio con el saldo de hoy (avisos del 2026-12-17), sin BD. Datos inventados.</summary>
[Trait("Area", "Inicio")]
public sealed class SaludAvisosPendientesTests
{
    private static readonly DateTime Hoy = new(2026, 12, 17);

    /// <summary>contabilidad/procesos/centimos-residuales/aviso-tras-el-proceso: el asiento del 31/12 del proceso cuenta ya hoy.</summary>
    [Fact]
    public void Los_centimos_saldados_por_el_proceso_a_31_12_ya_no_avisan()
    {
        var saldos = new Dictionary<string, decimal> { ["4100001"] = -0.01m, ["4300001"] = 0.03m };
        Assert.Equal(2, Assert.Single(RevisionCentimosResiduales.Evaluar(saldos, Hoy).Elementos).Cantidad);
        var posteriores = new Dictionary<string, decimal> { ["4100001"] = 0.01m };
        var e = Assert.Single(RevisionCentimosResiduales.Evaluar(RevisionCentimosResiduales.ConPosteriores(saldos, posteriores), Hoy).Elementos);
        Assert.Equal(1, e.Cantidad);
        Assert.Contains("4300001", e.Explicacion, StringComparison.Ordinal);
    }

    /// <summary>informes/informe-gestoria/pasivo-deudor-en-inicio: solo las que siguen deudoras hoy, con su saldo de hoy.</summary>
    [Fact]
    public void El_pasivo_deudor_de_Inicio_cuenta_solo_las_que_siguen_deudoras_hoy()
    {
        var deudoras = new List<ControlesGestoria.SubcuentaDeudora>
        {
            new("4100001 Proveedor A", "Acreedores", -500m, "4100001"),
            new("4100002 Proveedor B", "Acreedores", -100m, "4100002"),
        };
        var controles = new List<ControlInforme> { ControlesGestoria.ControlPasivoDeudor(deudoras) };
        var hoy = new Dictionary<string, decimal> { ["4100001"] = 0m, ["4100002"] = 40m };   // debe menos haber: la B sigue deudora con 40
        var c = Assert.Single(RevisionControlesGestoria.PasivoDeudorAlCorte(controles, deudoras, hoy, Hoy, 3));
        Assert.Equal(-40m, c.Valor);
        Assert.Equal(["4100002"], c.Subcuentas);
        Assert.Null(c.HojaDetalle);
        Assert.StartsWith("A fin del 3T eran deudoras 2; al 17/12/2026 siguen 1 y 1 ya están cuadradas", c.Nota, StringComparison.Ordinal);
        // Si todas siguen igual, el control no cambia.
        var iguales = new Dictionary<string, decimal> { ["4100001"] = 500m, ["4100002"] = 100m };
        Assert.Same(controles, RevisionControlesGestoria.PasivoDeudorAlCorte(controles, deudoras, iguales, Hoy, 3));
    }
}
