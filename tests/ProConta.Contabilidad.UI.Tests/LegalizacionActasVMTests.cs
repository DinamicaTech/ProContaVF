using ProConta.Contabilidad.Legalizacion;
using ProConta.Contabilidad.UI.Legalizacion;
using ProConta.Nucleo.Contexto;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>
/// Menú contextual de la tabla de actas de Legalización de libros sin BD (contabilidad/procesos/libro-de-actas 2026-12-14): «Eliminar acta…» con
/// selección múltiple y «Ver en Documentos» con el título del acta para el buscador.
/// </summary>
[Trait("Area", "Contabilidad")]
public class LegalizacionActasVMTests
{
    private static FilaActaVM Fila(int id, string titulo, bool firmada = true) =>
        new(new FilaActaLibro(new ActaDocumento(id, titulo, new DateTime(2026, 12, 4), false, $@"C:\sintetico\{id}.pdf", firmada, true, 3), id, "Entra", ""));

    private static (LegalizacionVM Vm, List<IReadOnlyList<int>> Eliminadas, List<(int Id, bool Bandeja, string Titulo)> Vistas) Crear(bool confirma = true)
    {
        var eliminadas = new List<IReadOnlyList<int>>();
        var vistas = new List<(int, bool, string)>();
        var ctx = new ContextoLegalizacion(null!, new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", _ => { })
        {
            EliminarDocumentos = ids => { eliminadas.Add(ids); return Task.FromResult(confirma); },
            VerDocumento = (id, bandeja, titulo) => vistas.Add((id, bandeja, titulo)),
        };
        return (new LegalizacionVM(ctx), eliminadas, vistas);
    }

    [Fact]
    public void EliminarActaBorraTodasLasElegidas()
    {
        var (vm, eliminadas, _) = Crear();
        vm.ActaSeleccionada = Fila(2, "RepartoDividendos04-12-2026");
        vm.ActasSeleccionadas = [Fila(2, "RepartoDividendos04-12-2026"), Fila(3, "ActaDividendosDinamica20261204")];

        Assert.Equal("Eliminar 2 actas…", vm.TextoEliminarActa);
        Assert.True(vm.EliminarActaCommand.CanExecute(null));
        vm.EliminarActaCommand.Execute(null);

        Assert.Equal([2, 3], Assert.Single(eliminadas));
    }

    [Fact]
    public void SinSeleccionMultipleEliminaLaFilaActual()
    {
        var (vm, eliminadas, _) = Crear();
        Assert.False(vm.EliminarActaCommand.CanExecute(null));

        vm.ActaSeleccionada = Fila(4, "Acta de la junta del reparto de dividendos 13-12-2026", firmada: false);
        Assert.Equal("Eliminar acta…", vm.TextoEliminarActa);
        vm.EliminarActaCommand.Execute(null);

        Assert.Equal([4], Assert.Single(eliminadas));
    }

    [Fact]
    public void VerEnDocumentosPasaElTituloParaElBuscador()
    {
        var (vm, _, vistas) = Crear();
        vm.ActaSeleccionada = Fila(5, "ActaDividendosDinamica20261213");

        vm.VerActaCommand.Execute(null);

        Assert.Equal((5, false, "ActaDividendosDinamica20261213"), Assert.Single(vistas));
    }
}
