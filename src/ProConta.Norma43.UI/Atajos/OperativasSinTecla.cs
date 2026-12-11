using ProConta.UI.Base.Atajos;

namespace ProConta.Norma43.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Cuentas bancarias
        new("Bancos.EditarCuenta", "Editar cuenta…", "Abre la ficha de la cuenta en Parámetros y tablas › Cuentas bancarias: nombre, IBAN, su 572 y su 555 de pendientes (también con doble clic)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Cuentas bancarias", Ruta = "Bancos › Importar movimientos", Donde = "Menú contextual" },
        new("Bancos.Importar", "Importar N43…", "Elige un fichero Norma 43 (cuaderno 43) descargado del banco e impórtalo. Si ya está importado no se duplica; si se solapa con lo importado, no se importa nada", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Cuentas bancarias", Ruta = "Bancos › Importar movimientos", Donde = "Botón y menú contextual" },
        new("Bancos.Revertir", "Revertir lote…", "Deja los movimientos del lote fuera de las líneas bancarias y de los saldos, sin borrar nada, con tu nombre, la hora y el motivo. No se puede si sus líneas tienen cuenta asignada o asiento", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Cuentas bancarias", Ruta = "Bancos › Importar movimientos", Donde = "Menú contextual" },
        new("Bancos.AbrirFichero", "Abrir el fichero original", "Abre el fichero desde el que se importó el lote, si sigue en la misma carpeta", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Cuentas bancarias", Ruta = "Bancos › Importar movimientos", Donde = "Menú contextual" },
        // Líneas N43
        new("LineasN43.ConciliarDevueltas", "Conciliar facturas devueltas…", "Elige los recibos devueltos de la remesa anterior que suman el cargo: vuelven a la cuenta de su cliente y las facturas quedan pendientes de cobro", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.DeshacerExplosion", "Deshacer explosión", "Quita el desglose en recibos de la remesa o la devolución (o en pagos de dividendos) y deja sus facturas como estaban (no si alguna línea del desglose ya tiene asiento)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.PagoDividendos", "Pago de dividendos…", "Lleva el cargo a la 526 del socio que cobra o, si son varios, lo desglosa en una línea por socio con su importe y su 526", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.Activo", "Compra de activo…", "Concilia el movimiento con una compra (cargo) o venta (abono) de un activo financiero sin conciliar: genera su asiento y la deja conciliada", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.QuitarCobroPlataforma", "Quitar el cobro de la reserva", "Deshace la conciliación con plataformas de los cobros seleccionados y de todo su cruce (los demás trozos de la misma reserva y las demás reservas del mismo cobro): las facturas vuelven a estar pendientes de cobro; la cuenta de la línea no cambia", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.VerAsiento", "Ver el asiento", "Muestra el asiento de la línea o, si no está contabilizada, el que generaría (también con doble clic)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.Textos", "Actualizar textos del asiento", "Vuelve a calcular la descripción, el concepto y el documento del asiento sin cambiar su fecha, cuentas ni importes", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Menú contextual" },
        new("LineasN43.ContabilizarPendientes", "Contabilizar pendientes", "Contabiliza las líneas pendientes que se ven con los filtros: las que tienen cuenta, con su cuenta; las que no, contra la 555 de pendientes de su banco, para tener el banco cuadrado. Al ponerles después su cuenta, su asiento se regenera con el mismo número. Las remesas y recibos devueltos sin explotar no se tocan", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Botón de la pantalla" },
        new("LineasN43.ExplotarPendientes", "Explotar remesas pendientes", "Desglosa en recibos todas las remesas sin explotar de los ejercicios marcados cuyas facturas domiciliadas cuadran solas; las que no cuadran se abren una a una con «Explotar remesa…» (clic derecho)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Botón de la pantalla" },
        new("LineasN43.ConciliarPlataformas", "Conciliar plataformas…", "Cruza los cobros de Airbnb, Booking y demás plataformas de los ejercicios marcados con las facturas validadas de sus reservas, también los pagos a trozos y los que agrupan varias reservas, y concilia los que dejes marcados", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Botón de la pantalla" },
        new("LineasN43.QuitarFiltros", "Quitar todos", "Quita todos los filtros (los ejercicios marcados no cambian)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Botón de la pantalla" },
        new("LineasN43.VerTodosSimilares", "Ver todos", "Abre la lista completa de movimientos similares a esta línea, desde el 20 %", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Líneas N43", Ruta = "Bancos › Líneas N43", Donde = "Botón de la pantalla" },
    ];
}
