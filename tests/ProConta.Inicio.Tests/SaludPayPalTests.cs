using ProConta.Inicio.Salud;
using ProConta.Norma43.PayPal;

namespace ProConta.Inicio.Tests;

/// <summary>Aviso de salud del cuadre de PayPal con el banco (norma43/integracion-con-paypal 2026-12-06 09:05), sin BD. Datos inventados.</summary>
[Trait("Area", "Inicio")]
public sealed class SaludPayPalTests
{
    private static DescuadrePayPal D(MotivoCuadrePayPal motivo, decimal importe) => new(motivo, new DateTime(2026, 2, 3), importe, "Detalle ficticio.", "Qué hacer ficticio.");

    [Fact]
    public void Sin_PayPal_no_dice_nada_y_si_cuadra_sale_como_correcta()
    {
        Assert.Same(HallazgosSalud.Nada, RevisionCuadrePayPal.Evaluar(null));
        Assert.Same(HallazgosSalud.Nada, RevisionCuadrePayPal.Evaluar(new ResultadoCuadrePayPal([], []) { HayPayPal = false }));
        var h = RevisionCuadrePayPal.Evaluar(new ResultadoCuadrePayPal([], []));
        Assert.Empty(h.Elementos);
        Assert.StartsWith("PayPal cuadra con el banco", Assert.Single(h.Correctas).Texto);
        Assert.Contains("paypal-cuadre", ServicioSalud.Todas.Select(r => r.Clave));
    }

    [Fact]
    public void Movimientos_sin_pareja_avisan_y_llevan_a_Bancos()
    {
        var e = Assert.Single(RevisionCuadrePayPal.Evaluar(new ResultadoCuadrePayPal([],
            [D(MotivoCuadrePayPal.RecargaSinBanco, 24.19m), D(MotivoCuadrePayPal.CargoSinRecarga, 9.99m)])).Elementos);
        Assert.Equal(("PayPal: 2 movimientos sin pareja", GravedadSalud.Atencion, PantallaSalud.Bancos, 2, 34.18m),
            (e.Titulo, e.Gravedad, e.Destino.Pantalla, e.Cantidad, e.Importe));
        Assert.Contains("Comprobar el cuadre con el banco", e.ComoSeResuelve, StringComparison.Ordinal);
        // Con descuadres que no son de falta de pareja, el título lo dice.
        var otro = Assert.Single(RevisionCuadrePayPal.Evaluar(new ResultadoCuadrePayPal([], [D(MotivoCuadrePayPal.UnLadoContabilizado, 5m)])).Elementos);
        Assert.Equal("PayPal: 1 movimiento sin pareja o descuadrado", otro.Titulo);
    }

    /// <summary>norma43/integracion-con-paypal/mensajes-del-cuadre: con pocos descuadres, el aviso dice cada uno y, con uno, qué hacer.</summary>
    [Fact]
    public void Con_pocos_descuadres_el_aviso_dice_cada_uno_y_que_hacer()
    {
        var e = Assert.Single(RevisionCuadrePayPal.Evaluar(new ResultadoCuadrePayPal([], [D(MotivoCuadrePayPal.BancoSinTraspaso, 10m)])).Elementos);
        Assert.StartsWith("Detalle ficticio.", e.Explicacion, StringComparison.Ordinal);
        Assert.StartsWith("Qué hacer ficticio.", e.ComoSeResuelve, StringComparison.Ordinal);
        var muchos = Assert.Single(RevisionCuadrePayPal.Evaluar(new ResultadoCuadrePayPal([],
            [D(MotivoCuadrePayPal.RecargaSinBanco, 1m), D(MotivoCuadrePayPal.RecargaSinBanco, 2m), D(MotivoCuadrePayPal.RecargaSinBanco, 3m), D(MotivoCuadrePayPal.CargoSinRecarga, 4m)])).Elementos);
        Assert.DoesNotContain("Detalle ficticio", muchos.Explicacion, StringComparison.Ordinal);
    }
}
