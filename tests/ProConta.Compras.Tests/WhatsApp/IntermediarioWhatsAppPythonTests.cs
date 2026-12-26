using System.Diagnostics;

namespace ProConta.Compras.Tests.WhatsApp;

/// <summary>
/// Lanza las pruebas en Python del intermediario de WhatsApp (test_lambda_function.py: verificación del webhook, firma X-Hub-Signature-256 y
/// guardado de mensajes y ficheros) si el equipo tiene Python; si no lo tiene, no falla (las piezas en C# se prueban en WhatsAppTests).
/// </summary>
[Trait("Area", "Compras")]
public sealed class IntermediarioWhatsAppPythonTests
{
    [Fact]
    public void Las_pruebas_de_la_funcion_Lambda_pasan_en_Python()
    {
        var raiz = AppContext.BaseDirectory;
        while (raiz is not null && !File.Exists(Path.Combine(raiz, "ProContaVF.slnx"))) raiz = Path.GetDirectoryName(raiz);
        if (raiz is null) return;
        var carpeta = Path.Combine(raiz, "tests", "ProConta.Compras.Tests", "WhatsApp");
        Process? proceso;
        try
        {
            proceso = Process.Start(new ProcessStartInfo("python", ["-I", "-B", "-m", "unittest", "discover", "-s", carpeta, "-p", "test_*.py"])
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return; // Sin Python en el equipo.
        }
        if (proceso is null) return;
        var salida = proceso.StandardError.ReadToEndAsync();
        proceso.StandardOutput.ReadToEnd();
        if (!proceso.WaitForExit(60_000)) { proceso.Kill(); Assert.Fail("Las pruebas de Python no han acabado en un minuto."); }
        var texto = salida.Result;
        // El alias de la Microsoft Store («python» sin instalar) sale con error 9009 y sin ejecutar nada.
        if (proceso.ExitCode == 9009 || texto.Contains("Microsoft Store", StringComparison.OrdinalIgnoreCase)) return;
        Assert.True(proceso.ExitCode == 0, texto);
        Assert.Contains("OK", texto);
    }
}
