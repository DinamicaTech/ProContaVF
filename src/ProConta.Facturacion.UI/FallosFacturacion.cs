using System.IO;
using ProConta.Datos.Persistencia;

namespace ProConta.Facturacion.UI;

/// <summary>
/// Textos comunes de las pantallas de facturación cuando falla una lectura de la BD o de un fichero (regla «Mensajes de error»
/// de global-rules): qué no se ha podido hacer, por qué suele pasar y qué hacer, sin el texto técnico de la excepción.
/// </summary>
internal static class FallosFacturacion
{
    /// <summary>Por qué suele fallar una lectura o una grabación en la BD.</summary>
    public const string CausaBd = "La base de datos no ha respondido: puede estar ocupada (otro operador haciendo una copia o una importación) o la carpeta de datos no está disponible en este momento.";

    /// <summary>Línea de aviso cuando no se ha podido leer de la BD; <paramref name="que"/> va tras «No he podido».</summary>
    public static string Leer(Exception ex, string que, string tecla = "Actualizar (F5)") =>
        ErrorDeExcepcion.Texto(ex, $"No he podido {que}.", CausaBd,
            $"Pulsa {tecla} para volver a intentarlo. Si se repite, comprueba que la carpeta de datos está accesible y avisa a quien te da soporte.");

    /// <summary>Por qué suele fallar abrir o leer un fichero o una carpeta.</summary>
    public static string CausaFichero(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "No tengo permiso para leer en esa carpeta.",
        IOException => "El fichero está abierto en otro programa o la carpeta no está disponible en este momento.",
        ExcepcionDatos => CausaBd,
        _ => "Windows no ha podido abrirlo.",
    };
}
