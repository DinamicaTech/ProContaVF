using ProConta.Facturacion.Ventas;
using ProConta.Inicio.Bloques;
using ProConta.Inicio.Salud;

namespace ProConta.Inicio.Tests;

/// <summary>Agenda y aviso de salud del impuesto turístico (facturacion/reservas/impuesto-turistico 2026-12-14). Datos inventados.</summary>
[Trait("Area", "Inicio")]
public sealed class ImpuestoTuristicoInicioTests
{
    [Fact]
    public void LaAgendaPoneElUltimoDiaDelPlazoConElImporteYAbreElInformeEnSuSemestre()
    {
        var semestre = SemestreTuristico.De(new DateTime(2026, 10, 1));
        var hoy = new DateTime(2027, 3, 20);
        var aviso = new AvisoImpuestoTuristico(semestre, 123.45m, semestre.PlazoHasta, 2);
        var agenda = CalculoAgenda.Calcular(hoy, new HashSet<int> { 2026, 2027 }, [], [], null, aviso);
        var e = Assert.Single(agenda, x => x.Tipo == TipoAgenda.ImpuestoTuristico);
        Assert.Equal(new DateTime(2027, 4, 20), e.Fecha);
        Assert.Equal(123.45m, e.Importe);
        Assert.Contains("2 reservas sin número de personas", e.Detalle);
        Assert.Equal(PantallaSalud.ImpuestoTuristico, e.Destino.Pantalla);
        Assert.Equal("2026-10", e.Destino.Periodo);
        Assert.DoesNotContain(CalculoAgenda.Calcular(hoy, new HashSet<int> { 2026, 2027 }, [], []), x => x.Tipo == TipoAgenda.ImpuestoTuristico);
    }

    [Fact]
    public void ElAvisoDeSaludSaleSoloConReservasSinPersonas()
    {
        var semestre = SemestreTuristico.De(new DateTime(2026, 12, 14));
        Assert.Null(RevisionImpuestoTuristicoSinPersonas.Evaluar(semestre, 0));
        var e = RevisionImpuestoTuristicoSinPersonas.Evaluar(semestre, 3)!;
        Assert.Equal("3 reservas sin número de personas", e.Titulo);
        Assert.Equal(TipoSalud.Aviso, e.Tipo);
        Assert.Equal(PantallaSalud.ImpuestoTuristico, e.Destino.Pantalla);
        Assert.Equal(3, e.Cantidad);
    }
}
