using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Asientos;
using ProConta.Contabilidad.UI.Mayor;
using ProConta.UI.Base.Preferencias;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>
/// El Mayor lee el origen de los asientos (las opciones «Ver la factura», «Ir a la línea N43»…) al abrir y con F5, pero no al cambiar de
/// subcuenta: esa lectura es de toda la BD (datos/persistencia/lecturas-pantallas-red 2026-12-23). Datos inventados.
/// </summary>
[Trait("Area", "Contabilidad")]
public class MayorOrigenesVMTests
{
    private sealed class Documentos : IDocumentosOrigenAsiento
    {
        public int Lecturas { get; private set; }
        public Task<IReadOnlyDictionary<int, DocumentosAsiento>> TodosAsync(CancellationToken cancelacion = default)
        {
            Lecturas++;
            return Task.FromResult<IReadOnlyDictionary<int, DocumentosAsiento>>(new Dictionary<int, DocumentosAsiento> { [1] = new([7], [], []) });
        }
        public Task<DocumentosAsiento> DeAsync(int idAsiento, CancellationToken cancelacion = default) => Task.FromResult(DocumentosAsiento.Ninguno);
    }

    private static (MayorVM Vm, Documentos Docs) Mayor()
    {
        var f = new FuenteMayorMemoria("S01").Ejercicio(1, 2026);
        f.Cuenta(1, "7000001", "Ventas").Cuenta(1, "4300001", "Cliente de prueba").Cuenta(1, "5720001", "Banco de prueba");
        f.Asiento(new(1, 1, new DateTime(2026, 1, 10), "Factura 1", [new("4300001", 121m, 0m), new("7000001", 0m, 121m)]));
        f.Asiento(new(2, 1, new DateTime(2026, 1, 20), "Cobro 1", [new("5720001", 121m, 0m), new("4300001", 0m, 121m)]));
        var docs = new Documentos();
        var vm = new MayorVM(new ContextoMayor(f, "S01", 2026, "Sociedad de prueba"), new MayorEmbebidoVMTests.SinDialogos(), _ => { },
            preferencias: new PreferenciasEnMemoria())
        { Enlaces = new EnlacesOrigenAsiento(docs, _ => { }) { VerFacturaVenta = _ => Task.CompletedTask } };
        return (vm, docs);
    }

    [Fact]
    public async Task Lee_el_origen_al_abrir_y_con_F5_pero_no_al_cambiar_de_subcuenta()
    {
        var (vm, docs) = Mayor();

        await vm.IniciarAsync(["4300001"]);
        Assert.Equal(1, docs.Lecturas);
        // Las opciones salen con lo leído al abrir.
        Assert.Contains(vm.Enlaces!.Opciones(1), o => o.Texto == "Ver la factura de venta" && o.Habilitada);

        await vm.VerCuentasAsync(["5720001"]);
        await vm.VerCuentasAsync(["4300001"]);
        Assert.Equal(1, docs.Lecturas);

        await vm.RefrescarAsync();
        Assert.Equal(2, docs.Lecturas);
    }
}
