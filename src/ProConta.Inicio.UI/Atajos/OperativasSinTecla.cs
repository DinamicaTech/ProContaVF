using ProConta.UI.Base.Atajos;

namespace ProConta.Inicio.UI.Atajos;

/// <summary>
/// Operativas de los menús contextuales y los botones de las pantallas de este módulo, publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado, respuesta «Todas» del propietario): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// Cada pantalla las enlaza con su comando con pc:Atajo y su menú enseña la tecla con pc:Tecla.
/// </summary>
public static class OperativasSinTecla
{
    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        // Inicio
        new("Inicio.PorQue", "¿Por qué aparece?", "Qué lo detecta, la condición por la que aparece y cómo se resuelve", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Inicio", Ruta = "Inicio", Donde = "Menú contextual" },
        new("Inicio.MayorSubcuentas", "Mayor de todas las subcuentas", "Abre el Mayor y sustituye tus recientes por las subcuentas afectadas por los avisos seleccionados, para repasarlas una a una", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Inicio", Ruta = "Inicio", Donde = "Menú contextual" },
        new("Inicio.Copiar", "Copiar el texto", "Copia al portapapeles el texto de los elementos seleccionados", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = "Inicio", Ruta = "Inicio", Donde = "Menú contextual" },
        new("Inicio.AbrirCertificado", "Certificado de la empresa", "Certificado de la empresa", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Inicio", Ruta = "Inicio", Donde = "Botón de la pantalla" },
        new("Inicio.Personalizar", "Personalizar…", "Elige qué bloques se ven en Inicio. La elección se guarda para tu operador", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Inicio", Ruta = "Inicio", Donde = "Botón de la pantalla" },
        new("Inicio.Actualizar", "Actualizar", "Vuelve a leer la base de datos, a calcular los indicadores y a revisar la salud de la contabilidad (se hace solo al abrir Inicio; cambiar «Comparar con» no vuelve a leer lo ya leído)", AmbitoAtajo.Pantalla, "—", "") { Pantalla = "Inicio", Ruta = "Inicio", Donde = "Botón de la pantalla" },
    ];
}
