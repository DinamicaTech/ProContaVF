using ProConta.UI.Base.Atajos;

namespace ProConta.Contabilidad.UI.Atajos;

/// <summary>Operativas del Diario y del Mayor en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30).</summary>
public static class OperativasContabilidad
{
    private static Operativa D(string id, string t, string d, string c, string tecla, string donde, string? antes = null) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Diario", Ruta = "Contabilidad › Diario", Donde = donde, Antes = antes };

    private static Operativa M(string id, string t, string d, string c, string tecla, string donde, string? antes = null) =>
        new(id, t, d, AmbitoAtajo.Pantalla, c, tecla) { Pantalla = "Mayor", Ruta = "Contabilidad › Mayor", Donde = donde, Antes = antes };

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
        M("Mayor.VerFactura", "Ver la factura", "Abre el PDF de la factura de venta o de compra que generó el asiento de la fila", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.VerLineaN43", "Ver la línea N43", "Abre Líneas N43 con el movimiento bancario que contabiliza el asiento de la fila", "Filas de un asiento", "", "Menú contextual"),
        M("Mayor.BuscarFactura", "Buscar la factura en todas las cuentas", "Muestra los apuntes de la factura de la selección en todas las cuentas de los ejercicios elegidos", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.FiltrarFactura", "Filtrar por la factura", "Deja solo las filas de la factura en las cuentas de la vista; el saldo pasa a ser parcial", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.CambiarConcepto", "Cambiar el concepto…", "Cambia el concepto de los apuntes de la selección, con su motivo en el historial", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.CambiarSubcuenta", "Cambiar la subcuenta…", "Pasa a otra subcuenta los apuntes de la selección (la del Mayor o la contrapartida), con su motivo en el historial", "Una o varias filas", "", "Menú contextual"),
        M("Mayor.ModificarAsiento", "Modificar el asiento…", "Abre el asiento de la fila en la pantalla de asiento manual para cambiarlo, con su motivo en el historial", "Una fila", "", "Menú contextual"),
    ];
}
