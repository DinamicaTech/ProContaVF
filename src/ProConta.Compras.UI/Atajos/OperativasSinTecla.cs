using ProConta.UI.Base.Atajos;

namespace ProConta.Compras.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Facturas recibidas
        new("Compras.BuscarPdfNuevos", "Buscar PDF nuevos", "Recorre la carpeta de compras del ejercicio y registra los PDF cuyo contenido no está registrado", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.CompararTodas", "Comparar todas con lo grabado", "Reconoce de nuevo los PDF de la lista y cuenta, campo a campo, cuántos coinciden con lo grabado. No guarda nada", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.DarDeAltaProveedor", "Dar de alta el proveedor…", "Crea el proveedor con el NIF de la factura (confirmado con la AEAT si la empresa tiene certificado) y su cuenta de acreedor 410", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.VerRelacionadas", "Ver relacionadas", "Muestra la factura original y sus rectificativas, en los dos sentidos", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.AbrirPdf", "Abrir el PDF", "Abre el PDF con el programa de Windows", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.AbrirCarpeta", "Abrir la carpeta", "Abre la carpeta del PDF en el Explorador", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.CopiarRuta", "Copiar ruta", "Copia al portapapeles la ruta completa del PDF", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.Separar", "Separar facturas…", "El PDF trae dos facturas: pregunta desde qué página empieza la segunda y su nombre, deja el original como .BAK y registra la segunda", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.Eliminar", "Eliminar factura…", "Para una factura registrada por error: la quita con su PDF (a la papelera de Windows). Si está exportada en el trimestre activo, borra antes su asiento y su libro de IVA; si su asiento es de un trimestre cerrado o del ERP, no se puede", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Menú contextual" },
        new("Compras.LimpiarFiltros", "Limpiar filtros", "Vacía la búsqueda y quita todos los filtros", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Botón de la pantalla" },
        new("Compras.QuitarRelacionadas", "Ver todas", "Vuelve a la lista completa", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Botón de la pantalla" },
        new("Compras.GuardarYExportar", "Guardar y exportar", "Guarda los cambios y genera el asiento y el registro del libro de IVA soportado", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Botón de la pantalla" },
        new("Compras.GuardarYReexportar", "Guardar y re-exportar", "Guarda los cambios y regenera el asiento; si es de un trimestre cerrado, hace contra-asiento y asiento nuevo en el trimestre activo", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Facturas recibidas", Ruta = "Compras › Facturas recibidas", Donde = "Botón de la pantalla" },
        // Facturas recurrentes pendientes
        new("RecurrentesPendientes.AbrirPdf", "Abrir el PDF de la última factura", "Abre con el visor de Windows el PDF de la última factura registrada de ese proveedor, para ver qué factura y qué importe se esperan (solo con una seleccionada). También con doble clic", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recurrentes pendientes", Ruta = "Compras › Facturas recurrentes pendientes", Donde = "Menú contextual" },
        new("RecurrentesPendientes.VerFactura", "Ver en Facturas recibidas", "Abre Compras › Facturas recibidas con la última factura del proveedor a la vista (solo con una seleccionada; si es de otro ejercicio, te dice cómo verla)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recurrentes pendientes", Ruta = "Compras › Facturas recurrentes pendientes", Donde = "Menú contextual" },
        new("RecurrentesPendientes.AbrirFicha", "Abrir la ficha del proveedor", "Abre la ficha del proveedor (solo con una seleccionada). En Roles › Proveedor › «Facturas periódicas» puedes fijar su periodicidad o dejarlo fuera del control", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recurrentes pendientes", Ruta = "Compras › Facturas recurrentes pendientes", Donde = "Menú contextual" },
        new("RecurrentesPendientes.NoLlegara", "No llegará", "Descarta los periodos seleccionados de esos proveedores: dejan de salir aquí y en Inicio, con tu nombre y la hora. Se puede deshacer con «Volver a esperarla»", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recurrentes pendientes", Ruta = "Compras › Facturas recurrentes pendientes", Donde = "Menú contextual" },
        new("RecurrentesPendientes.VolverAEsperar", "Volver a esperarla", "Quita el descarte de los periodos seleccionados que dijiste que no llegarían: vuelven a salir como pendientes (marca «Mostrar descartadas» para verlos)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Facturas recurrentes pendientes", Ruta = "Compras › Facturas recurrentes pendientes", Donde = "Menú contextual" },
    ];
}
