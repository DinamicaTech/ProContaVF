using ProConta.UI.Base.Atajos;

namespace ProConta.Documentos.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Documentos
        new("Documentos.Clasificar", "Clasificar y archivar…", "Elige el tipo, la fecha y el título del documento seleccionado y lo archiva en su carpeta (solo con uno seleccionado)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.ArchivarMarcados", "Archivar", "Archiva los seleccionados que tienen tipo, fecha, título y algún vínculo; los demás se quedan aquí y se dice qué les falta", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.Vincular", "Vincular a…", "Busca un modelo, ejercicio, tercero, activo, factura o asiento; con varios seleccionados, el vínculo se añade a todos", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.PonerTipo", "Poner tipo…", "Pone el mismo tipo a todos los seleccionados (por ejemplo, «Notificación de Hacienda»)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.CopiarRuta", "Copiar ruta", "Copia al portapapeles la ruta completa del fichero (solo con uno seleccionado)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.EnviarCompras", "Enviar a Facturas recibidas…", "Para las facturas de compra que se han colado: las copia a la carpeta de facturas del ejercicio para que Compras las registre, y las quita de aquí", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.Eliminar", "Quitar de la bandeja…", "Quita los seleccionados de «Por clasificar» y manda su copia a la papelera de Windows", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.Carpeta", "Mostrar en la carpeta", "Abre el Explorador en la carpeta del documento, con su fichero seleccionado", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.NuevaVersion", "Nueva versión…", "Guarda otro fichero como versión nueva (por ejemplo, el firmado); la anterior se conserva intacta", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Menú contextual" },
        new("Documentos.Anadir", "Añadir documentos…", "Elige uno o varios ficheros: entran en «Por clasificar» con el tipo, la fecha, el título y el vínculo que propone el programa al leerlos. También puedes arrastrarlos aquí", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Botón de la pantalla" },
        new("Documentos.AnadirCarpeta", "Añadir carpeta…", "Añade todos los ficheros de una carpeta (y sus subcarpetas) a «Por clasificar»", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Botón de la pantalla" },
        new("Documentos.ArchivarListos", "Archivar los  listos", "Archiva de una vez los de «Por clasificar» que tienen tipo, fecha, título y algún vínculo, en la carpeta de su año y tipo; los demás se quedan aquí", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Documentos", Ruta = "Datos maestros › Documentos", Donde = "Botón de la pantalla" },
        // Documentos de un registro
        new("PanelDocumentos.Clasificar", "Clasificar y archivar…", "Para los que están «Por clasificar»: elige el tipo y la fecha, y el documento se archiva en su carpeta. También con doble clic", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.Carpeta", "Mostrar en la carpeta", "Abre el Explorador con el fichero seleccionado", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.CopiarRuta", "Copiar ruta", "Copia al portapapeles la ruta completa del fichero", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.VerEnDocumentos", "Ver en Documentos", "Abre la pantalla Documentos con este documento a la vista", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.Vincular", "Vincular a…", "Ve y cambia todos sus vínculos (este y otros)", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.NuevaVersion", "Nueva versión…", "Guarda otro fichero como versión nueva; la anterior se conserva intacta", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.Desvincular", "Desvincular de aquí", "Quita el vínculo con esta ficha; el documento, su fichero y sus otros vínculos se quedan como están", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Menú contextual" },
        new("PanelDocumentos.Anadir", "Añadir…", "Elige ficheros: se archivan en la carpeta de documentos y quedan vinculados a esta ficha (si falta el tipo o la fecha, quedan en Documentos › Por clasificar, ya vinculados)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Botón de la pantalla" },
        new("PanelDocumentos.VincularArchivado", "Vincular uno archivado…", "Busca entre los documentos ya archivados y vincula a esta ficha los que elijas (siguen también en sus otros vínculos)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Documentos de un registro", Ruta = "Panel de documentos dentro de una ficha", Donde = "Botón de la pantalla" },
    ];
}
