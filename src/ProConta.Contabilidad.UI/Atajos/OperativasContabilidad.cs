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
    ];
}
