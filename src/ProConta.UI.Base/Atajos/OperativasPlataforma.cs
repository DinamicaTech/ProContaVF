namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Operativas de la plataforma en el catálogo inicial (plataforma/atajos-de-teclado 2026-11-29 10:30, maqueta v2): las globales del
/// contenedor, las comunes a las pantallas, las de todas las tablas, las de los campos con lupa y las teclas fijas de Windows y de edición.
/// Las de cada pantalla las publica su módulo.
/// </summary>
public static class OperativasPlataforma
{
    // Ids que usa el código además del catálogo.
    public const string Guardar = "Contenedor.Guardar";
    public const string CerrarPestana = "Contenedor.CerrarPestana";
    public const string CerrarTodas = "Contenedor.CerrarTodasMenosInicio";
    public const string PestanaSiguiente = "Contenedor.PestanaSiguiente";
    public const string PestanaAnterior = "Contenedor.PestanaAnterior";
    public const string AlternarMenu = "Contenedor.AlternarMenu";
    public const string BuscarAcciones = "Contenedor.BuscarAcciones";
    public const string AyudaTeclado = "Contenedor.AyudaTeclado";
    public const string Actualizar = "Pantalla.Actualizar";
    public const string Buscar = "Pantalla.Buscar";
    public const string AbrirSeleccion = "Pantalla.AbrirSeleccion";
    public const string Recalcular = "Pantalla.Recalcular";
    public const string Contabilizar = "Pantalla.Contabilizar";
    public const string Imprimir = "Pantalla.Imprimir";
    public const string ExportarExcel = "Tabla.ExportarExcel";
    public const string MoverColumnaIzquierda = "Tabla.MoverColumnaIzquierda";
    public const string MoverColumnaDerecha = "Tabla.MoverColumnaDerecha";
    public const string AbrirBuscador = "Campo.AbrirBuscador";
    public const string Vaciar = "Campo.Vaciar";

    /// <summary>Id de la operativa que abre el acceso rápido de la posición <paramref name="posicion"/> (1 a 9) de la cabecera.</summary>
    public static string AccesoRapido(int posicion) => $"Contenedor.AccesoRapido{posicion}";

    /// <summary>Cuántos accesos rápidos tienen tecla (Alt+1 … Alt+9).</summary>
    public const int AccesosRapidosConTecla = 9;

    private static Operativa G(string id, string t, string d, string c, string tecla, string donde, string? antes = null) =>
        new(id, t, d, AmbitoAtajo.Global, c, tecla) { Donde = donde, Antes = antes };

    private static Operativa C(string id, string t, string d, string c, string tecla, string donde, string? antes = null) =>
        new(id, t, d, AmbitoAtajo.Comun, c, tecla) { Donde = donde, Antes = antes };

    private static Operativa F(string id, string t, string d, string c, string tecla) =>
        new(id, t, d, AmbitoAtajo.Fija, c, tecla) { Donde = "—" };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        G(Guardar, "Guardar", "Guarda los cambios de la pestaña activa", "Con cambios", "Ctrl+G", "Botón Guardar del pie de cada pantalla", "Ctrl+G y Ctrl+S"),
        G(CerrarPestana, "Cerrar la pestaña", "Cierra la pestaña activa; si tiene cambios, pregunta", "—", "Ctrl+F4", "Aspa de la pestaña"),
        G(CerrarTodas, "Cerrar todas menos Inicio", "Cierra todas las pestañas salvo Inicio; pregunta por los cambios pendientes", "—", "Ctrl+Mayús+F4", "Botón al final de la tira de pestañas"),
        G(PestanaSiguiente, "Pestaña siguiente", "Pasa a la pestaña de la derecha", "—", "Ctrl+Tab", "Tira de pestañas"),
        G(PestanaAnterior, "Pestaña anterior", "Pasa a la pestaña de la izquierda", "—", "Ctrl+Mayús+Tab", "Tira de pestañas"),
        G(AlternarMenu, "Mostrar u ocultar el menú lateral", "Oculta el menú lateral para ganar espacio, o lo vuelve a mostrar", "—", "Ctrl+Mayús+M", "Separador del menú lateral"),
        G(BuscarAcciones, "Buscar pantallas y acciones", "Abrirá el buscador para ir a una pantalla o ejecutar una acción por su nombre (aún no existe)", "—", "Ctrl+Mayús+F", "Cabecera"),
        G(AyudaTeclado, "Atajos de esta pantalla", "Enseña las teclas de la pantalla activa y las globales", "—", "F1", "Cabecera"),

        // Accesos rápidos de la cabecera (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45).
        .. Enumerable.Range(1, AccesosRapidosConTecla).Select(n => G(AccesoRapido(n), $"Acceso rápido {n}",
            $"Abre la opción que está en la posición {n} de los accesos rápidos de la cabecera (los añades con clic derecho en el menú lateral)", "Con acceso en esa posición",
            $"Alt+{n}", "Accesos rápidos de la cabecera")),

        C(Actualizar, "Actualizar", "Vuelve a leer los datos de la pantalla", "—", "F5", "Menú contextual y cabecera de las pantallas"),
        C(Buscar, "Ir a la búsqueda", "Pone el cursor en la caja de búsqueda de la pantalla", "—", "Ctrl+F", "Caja de búsqueda", "Ctrl+K en Parámetros y tablas"),
        C(AbrirSeleccion, "Abrir lo seleccionado", "Abre el elemento seleccionado (también con doble clic)", "Una fila", "Intro", "Menú contextual"),
        C(Recalcular, "Volver a calcular", "Recalcula la propuesta (liquidación de IVA, prorrata, IS, dividendos)", "—", "F9", "Menú contextual"),
        C(Contabilizar, "Contabilizar lo seleccionado", "Genera el asiento de lo seleccionado: líneas N43, nóminas o facturas recibidas", "Una o varias filas", "Ctrl+E", "Menú contextual", "F12 en Compras"),
        C(Imprimir, "Imprimir", "Imprime o genera el PDF de lo que se ve", "—", "Ctrl+P", "Cabecera"),

        new(ExportarExcel, "Exportar a Excel", "Exporta a Excel la tabla con el foco: sus filas filtradas y las columnas visibles", AmbitoAtajo.Tabla, "Tabla con filas", "F11")
            { Donde = "Menú del título de la tabla" },
        new(MoverColumnaIzquierda, "Mover la columna a la izquierda", "Mueve la columna de la celda actual un puesto a la izquierda", AmbitoAtajo.Tabla, "Celda con foco", "Alt+←")
            { Donde = "Menú del título de la columna" },
        new(MoverColumnaDerecha, "Mover la columna a la derecha", "Mueve la columna de la celda actual un puesto a la derecha", AmbitoAtajo.Tabla, "Celda con foco", "Alt+→")
            { Donde = "Menú del título de la columna" },

        new(AbrirBuscador, "Abrir el buscador del campo", "Abre el buscador de cuentas, clientes o tablas del campo con lupa", AmbitoAtajo.Campo, "Campo con lupa", "F4")
            { Donde = "Lupa del campo", Antes = "F3 en el asiento manual y la factura de venta" },
        new(Vaciar, "Vaciar el campo", "Quita el valor del campo con lupa", AmbitoAtajo.Campo, "Campo con lupa", "Supr") { Donde = "—" },

        F("Windows.Copiar", "Copiar, cortar, pegar, deshacer", "Teclas de edición de Windows en los campos", "Campo con foco", "Ctrl+C · X · V · Z"),
        F("Windows.MenuContextual", "Abrir el menú contextual", "Abre el menú de acciones de lo seleccionado", "—", "Mayús+F10"),
        F("Windows.Seleccion", "Seleccionar varias filas", "Selección estándar de Windows: Ctrl+clic añade o quita una fila, Mayús+clic selecciona un tramo, Mayús+↑ ↓ amplía el tramo, Ctrl+A todas y Ctrl+Espacio añade o quita la fila actual", "Tabla", "Ctrl+A"),
        F("Windows.CerrarVentana", "Cerrar ProContaVF", "Tecla de Windows", "—", "Alt+F4"),
    ];
}
