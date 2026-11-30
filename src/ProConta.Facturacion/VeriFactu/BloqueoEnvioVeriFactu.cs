namespace ProConta.Facturacion.VeriFactu;

/// <summary>
/// Un único envío a VeriFactu a la vez entre todas las sesiones y procesos que comparten la carpeta de datos (facturacion/verifactu,
/// «Lo que necesita el corte», corrige el punto débil 3): un fichero «envio.lock» abierto en exclusiva dentro de esa carpeta. Sirve también
/// entre sesiones de Escritorio remoto y con la carpeta en red, y Windows lo suelta solo si el proceso se cierra de golpe.
/// </summary>
public sealed class BloqueoEnvioVeriFactu : IDisposable
{
    private static readonly SemaphoreSlim EnProceso = new(1, 1);
    private readonly FileStream _fichero;

    private BloqueoEnvioVeriFactu(FileStream fichero) => _fichero = fichero;

    /// <summary>Espera el turno hasta <paramref name="espera"/>; null si otro envío lo sigue ocupando.</summary>
    public static async Task<BloqueoEnvioVeriFactu?> TomarAsync(string carpetaDatos, TimeSpan espera, CancellationToken cancelacion = default)
    {
        var limite = DateTime.UtcNow + espera;
        if (!await EnProceso.WaitAsync(espera, cancelacion)) return null;
        var ruta = Path.Combine(carpetaDatos, "envio.lock");
        try
        {
            Directory.CreateDirectory(carpetaDatos);
            while (true)
            {
                try
                {
                    return new BloqueoEnvioVeriFactu(new FileStream(ruta, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None));
                }
                catch (IOException) when (DateTime.UtcNow < limite)
                {
                    await Task.Delay(250, cancelacion);
                }
            }
        }
        catch (IOException)
        {
            EnProceso.Release();
            return null;
        }
        catch
        {
            EnProceso.Release();
            throw;
        }
    }

    public void Dispose()
    {
        _fichero.Dispose();
        EnProceso.Release();
    }
}
