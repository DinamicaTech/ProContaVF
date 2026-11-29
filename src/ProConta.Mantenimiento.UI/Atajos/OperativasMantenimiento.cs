using ProConta.UI.Base.Atajos;

namespace ProConta.Mantenimiento.UI.Atajos;

/// <summary>
/// Operativas de Parámetros y tablas en el catálogo de atajos (plataforma/mantenimiento 2026-11-29 14:20, Ronald: «3. Ok»): sin tecla, salvo
/// Guardar (Ctrl+G) e Ir a la búsqueda (Ctrl+F), que son del catálogo común. El operador les puede dar una en Atajos de teclado.
/// Las acciones de cada mantenimiento («Copiar la serie al ejercicio siguiente»…) se publican al abrir la pantalla, una por acción.
/// </summary>
public static class OperativasMantenimiento
{
    public const string Pantalla = "Parámetros y tablas";
    public const string Ruta = "Configuración › Parámetros y tablas";

    public const string Nuevo = "ParametrosYTablas.Nuevo";
    public const string Descartar = "ParametrosYTablas.Descartar";
    public const string Borrar = "ParametrosYTablas.Borrar";
    public const string Acciones = "ParametrosYTablas.Acciones";
    public const string AnadirFila = "ParametrosYTablas.AnadirFila";
    public const string QuitarFila = "ParametrosYTablas.QuitarFila";

    private static Operativa P(string id, string texto, string descripcion, string condicion, string donde) =>
        new(id, texto, descripcion, AmbitoAtajo.Pantalla, condicion, "") { Pantalla = Pantalla, Ruta = Ruta, Donde = donde };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        P(Nuevo, "Nuevo…", "Crea un registro nuevo en el mantenimiento abierto; en una tabla editable, añade una fila al final", "Mantenimiento que admite altas", "Botón de la cabecera"),
        P(Descartar, "Descartar", "Vuelve a los valores guardados del registro y de sus tablas, o de toda la tabla editable", "Con cambios", "Pie de la pantalla"),
        P(Borrar, "Borrar", "Borra el registro de la ficha si nada lo usa", "Registro guardado que se puede borrar", "«Acciones» de la ficha y menú contextual de la lista"),
        P(Acciones, "Acciones", "Abre el menú «Acciones» de la ficha, con las acciones del mantenimiento y «Borrar»", "Registro con acciones", "Botón de la ficha"),
        P(AnadirFila, "Añadir fila", "Añade una fila a la tabla con el foco (o a la tabla del mantenimiento); en una tabla de enlaces, abre el selector para elegir uno que ya existe", "Tabla que admite altas", "Botón «Añadir…» de la tabla"),
        P(QuitarFila, "Quitar la fila", "Borra al guardar la fila con el foco o, en una tabla de enlaces, la quita de aquí", "Fila con el foco", "Menú de la fila"),
    ];

    /// <summary>Id de la operativa de una acción de un mantenimiento.</summary>
    public static string IdAccion(string proveedor, string accion) => $"ParametrosYTablas.{proveedor}.{accion}";

    /// <summary>Una operativa por cada acción de cada mantenimiento: (clave del mantenimiento, su título, sus acciones).</summary>
    public static IEnumerable<Operativa> DeAcciones(IEnumerable<(string Clave, string Titulo, IReadOnlyList<ProConta.Mantenimiento.AccionMantenimiento> Acciones)> mantenimientos) =>
        mantenimientos.SelectMany(m => m.Acciones.Select(a =>
            P(IdAccion(m.Clave, a.Clave), $"{m.Titulo}: {a.Texto}", a.Ayuda, "Registro guardado", "«Acciones» de la ficha y menú contextual")));
}
