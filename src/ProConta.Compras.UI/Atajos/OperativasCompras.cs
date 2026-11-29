using ProConta.UI.Base.Atajos;

namespace ProConta.Compras.UI.Atajos;

/// <summary>Operativas de Facturas recibidas en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30).</summary>
public static class OperativasCompras
{
    private static Operativa C(string id, string t, string d, string c, string tecla, string donde) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = donde };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        C("Compras.OcultarLista", "Ocultar o mostrar la lista", "Oculta la lista de facturas para ver la ficha y el PDF más grandes", "—", "Ctrl+L", "Botón de la lista"),
        C("Compras.VolverAReconocer", "Volver a reconocer", "Vuelve a leer el PDF con el reconocimiento de texto y propone los datos", "Una fila", "Ctrl+R", "Menú contextual"),
        C("Compras.DeshacerExportacion", "Deshacer exportación", "Borra el asiento y el registro del libro de IVA de la factura", "Una o varias filas", "", "Menú contextual"),
    ];
}
