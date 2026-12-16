using ProConta.Informes.Excel;
using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Controles del informe para la gestoría en la salud de Inicio (pantalla-de-inicio 2026-12-13 14:20), sin BD.</summary>
[Trait("Area", "Inicio")]
public sealed class SaludControlesGestoriaTests
{
    private static ControlInforme C(string nombre, decimal valor, decimal? referencia, ReglaControl regla = ReglaControl.Igual, EstadoControl siFalla = EstadoControl.Revisar,
        bool esImporte = true) => new(nombre, valor, referencia, regla, siFalla, "Qué hacer.", EsImporte: esImporte);

    [Fact]
    public void CadaControlQueNoEstaOkEsUnAvisoConSuNotaYAbreElInforme()
    {
        var h = RevisionControlesGestoria.Evaluar(
        [
            C("Balance cuadrado: activo frente a patrimonio neto y pasivo", 6904510.57m, 7150810.01m),
            C("Ventas con cuota de IVA en actividades sin deducción plena", 3, 0m, ReglaControl.Cero, EstadoControl.Aviso, esImporte: false),
            C("Facturas emitidas sin contabilizar", 0, 0m, ReglaControl.Cero),
        ], 2026, 3);
        Assert.Equal(2, h.Elementos.Count);
        var balance = h.Elementos[0];
        Assert.Equal(GravedadSalud.Atencion, balance.Gravedad);
        Assert.Equal("gestoria-balance-cuadrado-activo-frente-a-patrimonio-neto-y-pasivo", balance.Clave);
        Assert.Contains("diferencia −246.299,44 €", balance.Explicacion);
        Assert.StartsWith("Qué hacer.", balance.ComoSeResuelve);
        Assert.Equal(PantallaSalud.InformeGestoria, balance.Destino.Pantalla);
        Assert.Equal("3", balance.Destino.Periodo);
        var ventas = h.Elementos[1];
        Assert.Equal(GravedadSalud.Aviso, ventas.Gravedad);
        Assert.Equal(3, ventas.Cantidad);
        Assert.Equal("Valor 3, referencia 0, diferencia 3.", ventas.Explicacion);
    }

    [Fact]
    public void NoRepiteLosControlesQueLaSaludYaRevisaYSinFallosVaACorrectas()
    {
        var h = RevisionControlesGestoria.Evaluar(
        [
            C("Libro de IVA soportado frente a las 472 · 1T", 3206.43m, 3204.53m),
            C("Amortizaciones contabilizadas (referencia: activos amortizables)", 0, 4m, ReglaControl.ConActivos),
            C("Facturas emitidas sin contabilizar", 0, 0m, ReglaControl.Cero),
        ], 2026, 3);
        Assert.Empty(h.Elementos);
        Assert.Single(h.Correctas);
        Assert.Empty(RevisionControlesGestoria.Evaluar(null, 2026, 3).Elementos);
    }

    [Fact]
    public void ElAvisoLlevaLasSubcuentasDelControlParaAbrirlasEnElMayor()
    {
        // «Mayor de todas las subcuentas» (pantalla-de-inicio 2026-12-16): el destino sigue siendo el informe, con las subcuentas del control.
        var h = RevisionControlesGestoria.Evaluar(
        [
            new("Pasivo corriente con saldo deudor (subcuentas en negativo)", -80m, 0m, ReglaControl.Cero, EstadoControl.Revisar, "Qué hacer.",
                Subcuentas: ["5550002", "4100007"]),
            C("Facturas emitidas sin contabilizar", 2, 0m, ReglaControl.Cero, esImporte: false),
        ], 2026, 3);
        Assert.Equal(PantallaSalud.InformeGestoria, h.Elementos[0].Destino.Pantalla);
        Assert.Equal("3", h.Elementos[0].Destino.Periodo);
        Assert.Equal(["5550002", "4100007"], h.Elementos[0].Destino.Cuentas);
        Assert.Null(h.Elementos[1].Destino.Cuentas);
    }

    [Fact]
    public void EstaEnLasRevisionesDeLaSalud() =>
        Assert.Contains(ServicioSalud.Todas, r => r.Clave == "controles-gestoria");

    [Fact]
    public async Task UnaFuenteSinLaLecturaNoAvisaNiFalla()
    {
        var informe = await new ServicioSalud(new FuenteSaludFija(), hoy: () => new DateTime(2026, 11, 15)).RevisarAsync("T01", 2026);
        var r = Assert.Single(informe.Revisiones, x => x.Clave == "controles-gestoria");
        Assert.Null(r.Error);
        Assert.Empty(r.Hallazgos.Elementos);
    }
}
