using ProConta.UI.Base.Atajos;

namespace ProConta.Facturacion.UI.Atajos;

/// <summary>Operativas del editor de la factura de venta en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30).</summary>
public static class OperativasFacturacion
{
    private static Operativa F(string id, string t, string d, string tecla, string donde) =>
        new(id, t, d, AmbitoAtajo.Pantalla, "Borrador", tecla) { Pantalla = "Factura de venta", Ruta = "Editor de la factura de venta", Donde = donde };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        F("FacturaVenta.AnadirLinea", "Añadir línea", "Añade una línea vacía al final de la factura", "F2", "Botón de las líneas"),
        F("FacturaVenta.SubirLinea", "Subir la línea", "Sube la línea actual un puesto", "Alt+↑", "Menú contextual de la línea"),
        F("FacturaVenta.BajarLinea", "Bajar la línea", "Baja la línea actual un puesto", "Alt+↓", "Menú contextual de la línea"),
    ];
}
