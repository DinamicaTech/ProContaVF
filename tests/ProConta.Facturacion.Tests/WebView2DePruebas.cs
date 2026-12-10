using System.Runtime.CompilerServices;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Las pruebas generan los PDF con su propia carpeta de datos de WebView2: con la del programa (%LocalAppData%\ProContaVF\WebView2)
/// fallan con 0x8007139F si el ProContaVF de producción está abierto en el mismo equipo.
/// </summary>
internal static class WebView2DePruebas
{
    [ModuleInitializer]
    internal static void Iniciar() =>
        ProConta.Informes.ConversorHtmlPdf.CarpetaDatosPorOmision = Path.Combine(Path.GetTempPath(), "ProContaVF-pruebas", "WebView2-ProConta.Facturacion.Tests");
}
