using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.UI.Asientos;

namespace ProConta.Contabilidad.UI.Tests;

/// <summary>Opciones de origen por tipo de asiento (contabilidad/pantalla-de-asientos 2026-12-04 10:57), comunes al Diario, el Mayor y Asientos.</summary>
[Trait("Area", "Contabilidad")]
public class EnlacesOrigenAsientoTests
{
    private sealed class Documentos(Dictionary<int, DocumentosAsiento> mapa) : IDocumentosOrigenAsiento
    {
        public Task<IReadOnlyDictionary<int, DocumentosAsiento>> TodosAsync(CancellationToken cancelacion = default) =>
            Task.FromResult<IReadOnlyDictionary<int, DocumentosAsiento>>(mapa);
        public Task<DocumentosAsiento> DeAsync(int idAsiento, CancellationToken cancelacion = default) =>
            Task.FromResult(mapa.TryGetValue(idAsiento, out var d) ? d : DocumentosAsiento.Ninguno);
    }

    private static async Task<(EnlacesOrigenAsiento Enlaces, List<string> Hecho)> CrearAsync(bool conProceso = true)
    {
        var hecho = new List<string>();
        var enlaces = new EnlacesOrigenAsiento(new Documentos(new()
        {
            [1] = new([7], [], [], new IdentidadLote("facturacion/factura-venta", "CONTABILIZAR_FACTURA", "7")),
            [2] = new([], [9], [], new IdentidadLote("compras/factura-compra", "CONTABILIZAR_FACTURA", "9")),
            [3] = new([], [], [4], new IdentidadLote("norma43/conciliacion", "CONCILIAR", "4")),
            [4] = new([], [], [], new IdentidadLote("nominas", "NOMINAS", "12.1")),
            [5] = new([], [], [], new IdentidadLote("contabilidad/procesos/liquidacion-iva", "REGULARIZACION_PRORRATA", "2025.1")),
            [6] = new([], [], [], new IdentidadLote("compras/factura-compra", "CONTABILIZAR_FACTURA", "10")),   // factura ya desenlazada
        }), _ => { })
        {
            VerFacturaVenta = id => { hecho.Add($"pdf venta {id}"); return Task.CompletedTask; },
            VerFacturaCompra = id => { hecho.Add($"pdf compra {id}"); return Task.CompletedTask; },
            IrFacturaVenta = id => hecho.Add($"venta {id}"),
            IrFacturaCompra = id => hecho.Add($"compra {id}"),
            VerLineasN43 = ids => hecho.Add($"n43 {string.Join(",", ids)}"),
            IrNominas = l => hecho.Add($"nóminas {l.ClaveEjecucion}"),
            IrProceso = conProceso ? l => hecho.Add($"proceso {l.CodigoProceso}") : null,
            PorQueNoProceso = _ => null,
        };
        await enlaces.ActualizarAsync();
        return (enlaces, hecho);
    }

    private static string[] Textos(EnlacesOrigenAsiento e, int id) => e.Opciones(id).Select(o => o.Texto).ToArray();

    [Fact]
    public async Task Cada_tipo_ofrece_solo_sus_opciones()
    {
        var (e, _) = await CrearAsync();
        Assert.Equal(["Ver la factura de venta", "Ir a la factura de venta"], Textos(e, 1));
        Assert.Equal(["Ver la factura de compra", "Ir a la factura de compra"], Textos(e, 2));
        Assert.Equal(["Ir a la línea N43"], Textos(e, 3));
        Assert.Equal(["Ir a la importación de nóminas"], Textos(e, 4));
        Assert.Equal(["Ir al proceso: Regularización de la prorrata"], Textos(e, 5));
        Assert.Empty(e.Opciones(99));                                                  // manual: ninguna
    }

    [Fact]
    public async Task Las_opciones_abren_su_destino_y_las_que_no_pueden_dicen_por_que()
    {
        var (e, hecho) = await CrearAsync(conProceso: false);
        foreach (var id in new[] { 1, 2, 3, 4 })
            foreach (var o in e.Opciones(id))
                await o.Hacer();
        Assert.Equal(["pdf venta 7", "venta 7", "pdf compra 9", "compra 9", "n43 4", "nóminas 12.1"], hecho);

        Assert.Equal("No disponible aquí", e.Opciones(5).Single().PorQueNo);
        Assert.All(e.Opciones(6), o => Assert.Contains("no está enlazado con ninguna factura de compra", o.PorQueNo));
    }
}
