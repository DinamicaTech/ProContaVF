using ProConta.UI.Base.Atajos;

namespace ProConta.Contabilidad.UI.Atajos;

/// <summary>Operativas del Diario, el Mayor y la pantalla Asientos en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30;
/// contabilidad/pantalla-de-asientos 2026-12-04 10:57; Tipologías de asientos, contabilidad/asientos/analisis-por-tipologia-de-asientos).</summary>
public static class OperativasContabilidad
{
    private static Operativa D(string id, string t, string d, string c, string tecla, string donde, string? antes = null) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Diario", Ruta = "Contabilidad › Diario", Donde = donde, Antes = antes };

    private static Operativa M(string id, string t, string d, string c, string tecla, string donde, string? antes = null) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Mayor", Ruta = "Contabilidad › Mayor", Donde = donde, Antes = antes };

    private static Operativa A(string id, string t, string d, string c, string tecla, string donde) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Asientos", Ruta = "Contabilidad › Asientos", Donde = donde };

    private static Operativa T(string id, string t, string d, string c, string tecla, string donde) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Tipologías de asientos", Ruta = "Contabilidad › Tipologías de asientos", Donde = donde };

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        D("Diario.ElegirCuenta", "Elegir la cuenta", "Abre el buscador de cuentas para filtrar el Diario", "—", "F3", "Cabecera"),
        D("Diario.Puntear", "Puntear", "Marca o desmarca los apuntes seleccionados como revisados", "Una o varias filas", "F4", "Menú contextual"),
        D("Diario.AsignarDocumento", "Asignar número de factura…", "Pone el número de factura o documento en los apuntes seleccionados", "Una o varias filas", "Ctrl+N", "Menú contextual"),
        D("Diario.Modificar", "Modificar el asiento…", "Abre el asiento para cambiarlo: pide el motivo y solo guarda si cuadra", "Una fila", "", "Menú contextual"),
        D("Diario.VerMayor", "Ver el Mayor", "Abre el Mayor de las cuentas seleccionadas", "Una o varias filas", "", "Menú contextual"),
        D("Diario.Contrapartida", "Ir a la contrapartida", "Selecciona el apunte de la contrapartida, en el mismo asiento", "Una fila", "", "Menú contextual"),
        new("Diario.Copiar", "Copiar los apuntes", "Copia los apuntes seleccionados para pegarlos en Excel", AmbitoAtajo.Fija, "Una o varias filas", "Ctrl+C") { Donde = "Menú contextual" },

        M("Mayor.ElegirCuenta", "Elegir la cuenta", "Abre el buscador para elegir las cuentas del Mayor", "—", "F3", "Cabecera", "Ctrl+F"),
        M("Mayor.CuentaAnterior", "Cuenta anterior", "Pasa a la cuenta anterior del plan", "—", "Alt+↑", "Botón ‹ de la cabecera", "Alt+←"),
        M("Mayor.CuentaSiguiente", "Cuenta siguiente", "Pasa a la cuenta siguiente del plan", "—", "Alt+↓", "Botón › de la cabecera", "Alt+→"),
        M("Mayor.Puntear", "Puntear", "Marca o desmarca los apuntes seleccionados como revisados", "Una o varias filas", "F4", "Menú contextual"),
        M("Mayor.AsignarDocumento", "Asignar número de factura…", "Pone el número de factura en los apuntes seleccionados", "Una o varias filas", "Ctrl+N", "Menú contextual"),
        M("Mayor.QuitarCuenta", "Quitar del Mayor", "Quita las cuentas seleccionadas del Mayor agrupado", "Una o varias filas", "Supr", "Menú contextual"),
        M("Mayor.VerHistorial", "Ver historial del apunte", "Cambios guardados del apunte: fecha, operador, motivo, campo, antes y después", "Una fila", "", "Menú contextual"),
        M("Mayor.VerFactura", "Ver la factura de venta o de compra", "Abre el PDF de la factura de venta o de compra que generó el asiento de la fila", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.IrFactura", "Ir a la factura de venta o de compra", "Abre Facturación o Compras › Facturas recibidas con la factura del asiento de la fila elegida", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.VerLineaN43", "Ir a la línea N43", "Abre Líneas N43 con el movimiento bancario que contabiliza el asiento de la fila", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.IrNominas", "Ir a la importación de nóminas", "Abre Nóminas con la importación que generó el asiento de la fila", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.IrProceso", "Ir al proceso", "Abre la pantalla del proceso que grabó el asiento de la fila", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.BuscarFactura", "Buscar la factura en todas las cuentas", "Muestra los apuntes de la factura de la selección en todas las cuentas de los ejercicios elegidos", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.FiltrarFactura", "Filtrar por la factura", "Deja solo las filas de la factura en las cuentas de la vista; el saldo pasa a ser parcial", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.CambiarConcepto", "Cambiar el concepto…", "Cambia el concepto de los apuntes de la selección, con su motivo en el historial", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.CambiarSubcuenta", "Cambiar la subcuenta…", "Pasa a otra subcuenta los apuntes de la selección (la del Mayor o la contrapartida), con su motivo en el historial", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.ModificarAsiento", "Modificar el asiento…", "Abre el asiento de la fila en la pantalla de asiento manual para cambiarlo, con su motivo en el historial", "Una fila", "", "Menú contextual"),
        // Pantalla Asientos: F4 marca como revisado (en el Diario y el Mayor F4 puntea; son pantallas distintas).
        A("Asientos.Revisado", "Marcar como revisado", "Marca los asientos seleccionados como revisados; quita «para revisar». No cambia el asiento", "Uno o varios asientos", "F4", "Menú contextual"),
        A("Asientos.ParaRevisar", "Marcar para revisar…", "Marca los asientos seleccionados para revisarlos, con una nota opcional; quita el revisado", "Uno o varios asientos", "", "Menú contextual"),
        A("Asientos.QuitarMarca", "Quitar la marca de revisión", "Quita el revisado o «para revisar» de los asientos seleccionados", "Uno o varios asientos", "", "Menú contextual"),
        A("Asientos.Modificar", "Modificar el asiento…", "Abre el asiento para cambiarlo: pide el motivo y solo guarda si cuadra", "Un asiento", "", "Menú contextual"),
        A("Asientos.Base", "Usar como base de uno nuevo…", "Abre un asiento nuevo con las mismas cuentas e importes, sin guardar hasta que lo confirmes", "Un asiento", "", "Menú contextual"),
        A("Asientos.Factura", "Ver la factura de venta o de compra", "Abre el PDF de la factura de venta o de compra que generó este asiento", "Un asiento", "", "Menú contextual"),
        A("Asientos.IrFactura", "Ir a la factura de venta o de compra", "Abre Facturación o Compras › Facturas recibidas con la factura de este asiento elegida", "Un asiento", "", "Menú contextual"),
        A("Asientos.LineaN43", "Ir a la línea N43", "Abre Líneas N43 con el movimiento bancario que contabiliza este asiento", "Un asiento", "", "Menú contextual"),
        A("Asientos.IrNominas", "Ir a la importación de nóminas", "Abre Nóminas con la importación que generó este asiento", "Un asiento", "", "Menú contextual"),
        A("Asientos.IrProceso", "Ir al proceso", "Abre la pantalla del proceso que grabó este asiento", "Un asiento", "", "Menú contextual"),
        A("Asientos.Diario", "Ver en el Diario", "Abre el Diario con solo este asiento", "Un asiento", "", "Menú contextual"),
        A("Asientos.Lote", "Ver los demás asientos del lote", "Deja en la lista solo los asientos del mismo proceso y ejecución", "Un asiento", "", "Menú contextual"),
        A("Asientos.Anular", "Anular el asiento…", "Graba el asiento inverso de un manual con la plantilla «Anular asiento»; pide la fecha y el motivo", "Un asiento", "", "Menú contextual"),
        A("Asientos.Eliminar", "Eliminar el asiento…", "Borra el asiento manual completo; pide el motivo y deja una copia en «Asientos borrados…»", "Un asiento", "", "Menú contextual"),
        A("Asientos.NuevoAsiento", "Nuevo asiento", "Abre la pantalla de asiento manual en una pestaña nueva", "—", "", "Botón de la pantalla"),
        A("Asientos.Exportar", "Exportar…", "Exporta a PDF o a Excel los asientos de la lista, con las columnas que se ven y sus totales", "—", "", "Botón de la pantalla"),
        A("Asientos.Borrados", "Asientos borrados…", "Consulta los asientos eliminados, con el motivo, quién y cuándo", "—", "", "Botón de la pantalla"),
        A("Asientos.QuitarFiltros", "Quitar los filtros", "Quita los filtros y vuelve a la vista «Todos»", "—", "", "Botón de la pantalla"),
        // Tipologías de asientos (contabilidad/asientos/analisis-por-tipologia-de-asientos 2026-12-04 18:05): F4 marca la forma como revisada.
        T("Tipologias.Revisada", "Marcar la forma como revisada", "Da por buenos los asientos de la forma y los que se graben después con la misma forma", "Una forma", "F4", "Menú contextual"),
        T("Tipologias.ParaRevisar", "Marcar la forma para revisar…", "Deja la forma pendiente con una nota de qué hay que mirar; quita el revisado", "Una forma", "", "Menú contextual"),
        T("Tipologias.QuitarMarca", "Quitar la marca de revisión", "Vuelve la forma a «Sin revisar» (o «Forma nueva»)", "Una forma", "", "Menú contextual"),
        T("Tipologias.OtraMuestra", "Ver otro asiento de muestra", "Enseña el siguiente asiento de la misma forma", "Una forma", "", "Menú contextual"),
        T("Tipologias.Comparar", "Comparar con las otras formas de la tipología", "Pone debajo las formas de la tipología con los apuntes distintos en rojo", "Una forma", "", "Menú contextual"),
        T("Tipologias.Contrastar", "Contrastar con ContaSol o ProConta", "Pone debajo el asiento de muestra del otro programa para la misma tipología", "Una forma", "", "Menú contextual"),
        T("Tipologias.VerAsientos", "Ver los asientos en la pantalla Asientos", "Abre la pantalla Asientos con solo los asientos de la forma", "Una forma", "", "Menú contextual"),
        T("Tipologias.Factura", "Ver la factura de venta o de compra", "Abre el PDF de la factura del asiento de muestra", "Una forma", "", "Menú contextual"),
        T("Tipologias.IrFactura", "Ir a la factura de venta o de compra", "Abre Facturación o Compras › Facturas recibidas con la factura del asiento de muestra", "Una forma", "", "Menú contextual"),
        T("Tipologias.LineaN43", "Ir a la línea N43", "Abre Líneas N43 con el movimiento bancario del asiento de muestra", "Una forma", "", "Menú contextual"),
        T("Tipologias.IrNominas", "Ir a la importación de nóminas", "Abre Nóminas con la importación del asiento de muestra", "Una forma", "", "Menú contextual"),
        T("Tipologias.IrProceso", "Ir al proceso", "Abre la pantalla del proceso que grabó el asiento de muestra", "Una forma", "", "Menú contextual"),
        T("Tipologias.Exportar", "Exportar…", "Exporta a Excel las formas de la lista con su firma, recuentos y revisión", "—", "", "Botón de la pantalla"),
        T("Tipologias.QuitarFiltros", "Quitar los filtros", "Quita la búsqueda, la vista y el filtro «Generado por»", "—", "", "Botón de la pantalla"),
    ];
}
