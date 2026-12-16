using ProConta.Organizacion.Sociedades;

namespace ProConta.Organizacion.Tests;

/// <summary>Regla del ejercicio actual y aviso de la cabecera (usabilidad 2026-11-29, criterio del año en curso 2026-12-16).</summary>
[Trait("Area", "Organizacion")]
public class EjercicioActualTests
{
    private static SociedadEjercicio E(int id, int anio, bool cerrado = false) => new(id, "S1", anio, "Sociedad de ejemplo SL", true, cerrado);

    private static readonly SociedadEjercicio[] _tres = [E(1, 2024, cerrado: true), E(2, 2025), E(3, 2026)];

    [Fact]
    public void ElActualEsElUltimoAbierto()
    {
        Assert.Equal(3, EjercicioActual.Determinar(_tres, 2026)!.IdSociedadEjercicio);
        // Cerrado el último, el actual pasa al abierto anterior.
        Assert.Equal(2, EjercicioActual.Determinar([E(1, 2024, true), E(2, 2025), E(3, 2026, true)], 2026)!.IdSociedadEjercicio);
        // El orden de la lista no influye.
        Assert.Equal(3, EjercicioActual.Determinar([E(3, 2026), E(1, 2024, true), E(2, 2025)], 2026)!.IdSociedadEjercicio);
    }

    [Fact]
    public void SinEjerciciosAbiertosNoHayActual()
    {
        Assert.Null(EjercicioActual.Determinar([E(1, 2024, true), E(2, 2025, true)], 2026));
        Assert.Null(EjercicioActual.Determinar([], 2026));
    }

    [Fact]
    public void EnElActualNoHayAviso()
    {
        var aviso = EjercicioActual.Evaluar(3, _tres, 2026);
        Assert.Equal(TipoAvisoEjercicio.Ninguno, aviso.Tipo);
        Assert.Equal(2026, aviso.Actual!.Ejercicio);
    }

    [Fact]
    public void OtroAbiertoAvisaYProponeElActual()
    {
        var aviso = EjercicioActual.Evaluar(2, _tres, 2026);
        Assert.Equal(TipoAvisoEjercicio.OtroAbierto, aviso.Tipo);
        Assert.Equal(3, aviso.Actual!.IdSociedadEjercicio);
    }

    [Fact]
    public void CerradoAvisaComoSoloConsulta()
    {
        var aviso = EjercicioActual.Evaluar(1, _tres, 2026);
        Assert.Equal(TipoAvisoEjercicio.Cerrado, aviso.Tipo);
        Assert.Equal(2026, aviso.Actual!.Ejercicio);

        // Todo cerrado: sigue siendo solo consulta, pero no hay actual al que volver.
        var todoCerrado = EjercicioActual.Evaluar(1, [E(1, 2024, true), E(2, 2025, true)], 2026);
        Assert.Equal(TipoAvisoEjercicio.Cerrado, todoCerrado.Tipo);
        Assert.Null(todoCerrado.Actual);
    }

    [Fact]
    public void EjercicioDeTrabajoDesconocidoNoAvisa() =>
        Assert.Equal(TipoAvisoEjercicio.Ninguno, EjercicioActual.Evaluar(99, _tres, 2026).Tipo);

    // Criterio 2026-12-16 (opción a): el actual es el abierto del año en curso; si no lo hay o está cerrado, el último abierto.
    private static readonly SociedadEjercicio[] _conSiguiente = [E(2, 2025, cerrado: true), E(3, 2026), E(4, 2027)];

    [Fact]
    public void ConElSiguienteAbiertoElDelAnioEnCursoNoAvisa()
    {
        // Diciembre de 2026 con 2027 ya abierto: en 2026 no sale aviso.
        var aviso = EjercicioActual.Evaluar(3, _conSiguiente, 2026);
        Assert.Equal(TipoAvisoEjercicio.Ninguno, aviso.Tipo);
        Assert.True(aviso.EsDelAnioEnCurso);

        // En 2027 sí: lo que se grabe va al año siguiente.
        var enSiguiente = EjercicioActual.Evaluar(4, _conSiguiente, 2026);
        Assert.Equal(TipoAvisoEjercicio.OtroAbierto, enSiguiente.Tipo);
        Assert.Equal(3, enSiguiente.Actual!.IdSociedadEjercicio);
        Assert.True(enSiguiente.EsDelAnioEnCurso);
    }

    [Fact]
    public void EnEneroElAnteriorAunAbiertoAvisa()
    {
        // Enero de 2027 con 2026 sin cerrar: el actual es 2027 y trabajar en 2026 avisa.
        var aviso = EjercicioActual.Evaluar(3, _conSiguiente, 2027);
        Assert.Equal(TipoAvisoEjercicio.OtroAbierto, aviso.Tipo);
        Assert.Equal(4, aviso.Actual!.IdSociedadEjercicio);
        Assert.Equal(TipoAvisoEjercicio.Ninguno, EjercicioActual.Evaluar(4, _conSiguiente, 2027).Tipo);
    }

    [Fact]
    public void SinElAnioEnCursoAbiertoSeUsaElUltimoAbierto()
    {
        // El año de hoy no existe (2028) o está cerrado: el actual es el último abierto, como antes.
        var sinAnio = EjercicioActual.Evaluar(4, _conSiguiente, 2028);
        Assert.Equal(TipoAvisoEjercicio.Ninguno, sinAnio.Tipo);
        Assert.False(sinAnio.EsDelAnioEnCurso);

        Assert.Equal(4, EjercicioActual.Determinar(_conSiguiente, 2025)!.IdSociedadEjercicio);
        Assert.False(EjercicioActual.Evaluar(3, _conSiguiente, 2025).EsDelAnioEnCurso);
    }
}
