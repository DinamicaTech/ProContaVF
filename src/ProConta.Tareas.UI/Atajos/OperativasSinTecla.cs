using ProConta.UI.Base.Atajos;

namespace ProConta.Tareas.UI.Atajos;

/// <summary>
/// Operativas de las tareas, publicadas sin tecla en el catálogo de atajos (plataforma/atajos-de-teclado): el operador les puede dar una en
/// Parámetros y tablas › Atajos de teclado. Valen en la pantalla Tareas y en el apartado «Tareas» de las fichas. En la tabla, además, Espacio marca
/// como hecha y Supr elimina (teclas fijas, como en otras tablas).
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        O("Tareas.Nueva", "Nueva tarea…", "Apunta una tarea con su vencimiento y su aviso", "Siempre", "Cabecera"),
        O("Tareas.Hecha", "Marcar como hecha", "Marca como hechas las seleccionadas; si se repiten, crea la siguiente", "Tareas pendientes", "Menú contextual"),
        O("Tareas.AplazarSemana", "Aplazar una semana", "Mueve el vencimiento una semana, solo esta vez", "Tareas pendientes", "Menú contextual"),
        O("Tareas.AplazarMes", "Aplazar un mes", "Mueve el vencimiento un mes, solo esta vez", "Tareas pendientes", "Menú contextual"),
        O("Tareas.AplazarFecha", "Aplazar a otra fecha…", "Mueve el vencimiento a la fecha que elijas, solo esta vez", "Tareas pendientes", "Menú contextual"),
        O("Tareas.Pendiente", "Volver a pendiente", "Deja pendientes tareas que estaban hechas", "Tareas hechas", "Menú contextual"),
        O("Tareas.AbrirVinculo", "Abrir lo vinculado", "Abre la ficha del activo, el tercero o el contrato de la tarea", "Una tarea con vínculo", "Menú contextual"),
        O("Tareas.AbrirDocumento", "Abrir el documento", "Abre el documento enlazado con la tarea", "Una tarea con documento", "Menú contextual"),
        O("Tareas.Eliminar", "Eliminar…", "Elimina las tareas seleccionadas; pide confirmación", "Una o varias tareas", "Menú contextual"),
        O("Tareas.Deshacer", "Deshacer", "Deshace el último cambio hecho en las tareas", "Después de un cambio", "Aviso de la pantalla"),
    ];

    private static Operativa O(string id, string texto, string descripcion, string condicion, string donde) =>
        new(id, texto, descripcion, AmbitoAtajo.Pantalla, condicion, "") { Pantalla = "Tareas", Ruta = "Tareas", Donde = donde };
}
