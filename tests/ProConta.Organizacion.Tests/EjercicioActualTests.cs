using ProConta.Organizacion.Sociedades;

namespace ProConta.Organizacion.Tests;

/// <summary>Regla del ejercicio actual y aviso de la cabecera (usabilidad 2026-11-29).</summary>
[Trait("Area", "Organizacion")]
public class EjercicioActualTests
{
    private static SociedadEjercicio E(int id, int anio, bool cerrado = false) => new(id, "S1", anio, "Sociedad de ejemplo SL", true, cerrado);

    private static readonly SociedadEjercicio[] _tres = [E(1, 2024, cerrado: true), E(2, 2025), E(3, 2026)];

    [Fact]
    public void ElActualEsElUltimoAbierto()
    {
        Assert.Equal(3, EjercicioActual.Determinar(_tres)!.IdSociedadEjercicio);
        // Cerrado el último, el actual pasa al abierto anterior.
        Assert.Equal(2, EjercicioActual.Determinar([E(1, 2024, true), E(2, 2025), E(3, 2026, true)])!.IdSociedadEjercicio);
        // El orden de la lista no influye.
        Assert.Equal(3, EjercicioActual.Determinar([E(3, 2026), E(1, 2024, true), E(2, 2025)])!.IdSociedadEjercicio);
    }

    [Fact]
    public void SinEjerciciosAbiertosNoHayActual()
    {
        Assert.Null(EjercicioActual.Determinar([E(1, 2024, true), E(2, 2025, true)]));
        Assert.Null(EjercicioActual.Determinar([]));
    }

    [Fact]
    public void EnElActualNoHayAviso()
    {
        var aviso = EjercicioActual.Evaluar(3, _tres);
        Assert.Equal(TipoAvisoEjercicio.Ninguno, aviso.Tipo);
        Assert.Equal(2026, aviso.Actual!.Ejercicio);
    }

    [Fact]
    public void OtroAbiertoAvisaYProponeElActual()
    {
        var aviso = EjercicioActual.Evaluar(2, _tres);
        Assert.Equal(TipoAvisoEjercicio.OtroAbierto, aviso.Tipo);
        Assert.Equal(3, aviso.Actual!.IdSociedadEjercicio);
    }

    [Fact]
    public void CerradoAvisaComoSoloConsulta()
    {
        var aviso = EjercicioActual.Evaluar(1, _tres);
        Assert.Equal(TipoAvisoEjercicio.Cerrado, aviso.Tipo);
        Assert.Equal(2026, aviso.Actual!.Ejercicio);

        // Todo cerrado: sigue siendo solo consulta, pero no hay actual al que volver.
        var todoCerrado = EjercicioActual.Evaluar(1, [E(1, 2024, true), E(2, 2025, true)]);
        Assert.Equal(TipoAvisoEjercicio.Cerrado, todoCerrado.Tipo);
        Assert.Null(todoCerrado.Actual);
    }

    [Fact]
    public void EjercicioDeTrabajoDesconocidoNoAvisa() =>
        Assert.Equal(TipoAvisoEjercicio.Ninguno, EjercicioActual.Evaluar(99, _tres).Tipo);
}
