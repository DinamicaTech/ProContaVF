using ProConta.UI.Base.Atajos;

namespace ProConta.Norma43.UI.Atajos;

/// <summary>Operativas de Líneas N43 en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30).</summary>
public static class OperativasNorma43
{
    private static Operativa N(string id, string t, string d, string c, string tecla) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        N("LineasN43.AsignarCuenta", "Asignar cuenta…", "Pone la cuenta de destino de las líneas seleccionadas con el buscador de subcuentas", "Una o varias filas", "F2"),
        N("LineasN43.PalabrasClave", "Palabras clave de la línea…", "Crea, corrige o borra las palabras clave que asignan la cuenta a movimientos como este", "Una fila", "Ctrl+K"),
        N("LineasN43.BuscarPorImporte", "Buscar por importe…", "Busca para cada línea seleccionada las facturas de su importe", "Una o varias filas", "Ctrl+B"),
        N("LineasN43.Similares", "Movimientos similares…", "Busca las líneas con cuenta cuyo concepto se parece al de esta", "Una fila", ""),
        N("LineasN43.Reasignar", "Reasignar por palabras clave", "Vuelve a buscar palabra clave para las líneas sin asiento", "Una o varias filas", ""),
        N("LineasN43.Traspaso", "Traspaso entre bancos", "Imputa el cargo de un banco y el abono del otro a la cuenta puente de traspasos", "Dos filas", ""),
        N("LineasN43.ExplotarRemesa", "Explotar remesa…", "Desglosa la remesa del banco en un recibo por factura domiciliada del mes", "Una fila", ""),
        N("LineasN43.DeshacerAsiento", "Deshacer el asiento…", "Borra el asiento generado y la línea vuelve a estar pendiente", "Una o varias filas", ""),
    ];
}
