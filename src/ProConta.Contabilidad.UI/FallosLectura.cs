using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.UI;

/// <summary>
/// Textos comunes de las pantallas de contabilidad cuando falla la lectura o la grabación en la BD (regla «Mensajes de error»
/// de global-rules): qué no se ha podido hacer, por qué suele pasar y qué hacer, sin el texto técnico, que va al detalle copiable.
/// </summary>
internal static class FallosLectura
{
    /// <summary>Por qué suele fallar una lectura o una grabación en la BD.</summary>
    public const string CausaBd = "La base de datos no ha respondido: puede estar ocupada (otro operador haciendo una copia o una importación) o la carpeta de datos no está disponible en este momento.";

    /// <summary>
    /// Por qué ha fallado algo que no viene de la BD (un cálculo o un dato que el programa no esperaba): no se culpa a la BD de lo que no
    /// es suyo (contabilidad/procesos/cierre-ejercicio 2026-12-17).
    /// </summary>
    public const string CausaInesperada = "Ha fallado algo inesperado en el programa al calcularlo; no es un problema de la base de datos.";

    /// <summary>La causa según de dónde venga la excepción: la BD o el propio programa.</summary>
    public static string Causa(Exception ex) => ErrorDeExcepcion.EsDeBaseDatos(ex) ? CausaBd : CausaInesperada;

    /// <summary>Qué hacer cuando ha fallado una grabación.</summary>
    public const string AccionGrabar = "Pulsa Actualizar (F5) para ver cómo ha quedado y vuelve a intentarlo. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.";

    /// <summary>Línea para la barra de estado cuando no se ha podido leer lo que enseña la pantalla; <paramref name="que"/> va tras «No he podido».</summary>
    public static string Leer(Exception ex, string que, string tecla = "Actualizar (F5)") =>
        ErrorDeExcepcion.Texto(ex, $"No he podido {que}.", Causa(ex), ErrorDeExcepcion.EsDeBaseDatos(ex)
            ? $"Pulsa {tecla} para volver a intentarlo. Si se repite, comprueba que la carpeta de datos está accesible y avisa a quien te da soporte."
            : $"Pulsa {tecla} para volver a intentarlo. Si se repite, avisa a quien te da soporte y dile qué estabas haciendo.");

    /// <summary>Por qué suele fallar escribir o leer un fichero (PDF, XBRL, copia) según la excepción.</summary>
    public static string CausaFichero(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "No tengo permiso para escribir en esa carpeta.",
        System.IO.IOException => "El fichero está abierto en otro programa (por ejemplo, el visor de PDF) o la carpeta no está disponible en este momento.",
        ExcepcionDatos => CausaBd,
        _ => "Ha fallado algo al preparar el documento con los datos de este ejercicio.",
    };

    /// <summary>Línea para un aviso cuando no se ha podido generar o guardar un fichero; <paramref name="que"/> va tras «No he podido».</summary>
    public static string Fichero(Exception ex, string que, string reintento) =>
        ErrorDeExcepcion.Texto(ex, $"No he podido {que}.", CausaFichero(ex),
            $"Cierra el fichero si lo tienes abierto y {reintento}. Si se repite, avisa a quien te da soporte.");

    /// <summary>Error para el aviso común cuando no se ha podido generar o guardar un fichero.</summary>
    public static Error ErrorFichero(Exception ex, string codigo, string mensaje, string reintento, string? ruta = null) =>
        ErrorDeExcepcion.Explicar(ex, codigo, mensaje, CausaFichero(ex),
            $"Cierra el fichero si lo tienes abierto y {reintento}. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.", ruta);

    /// <summary>Error para el aviso común cuando ha fallado una grabación o una operación con la BD.</summary>
    public static Error Grabar(Exception ex, string codigo, string mensaje, string? accion = null) =>
        ErrorDeExcepcion.Explicar(ex, codigo, mensaje, Causa(ex), accion ?? AccionGrabar);
}
