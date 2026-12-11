using System.Globalization;
using System.IO;
using System.Text;

namespace ProConta.UI.Base.Espera;

/// <summary>Una espera de más del umbral: cuándo empezó, en qué pantalla, qué hacía el programa y cuánto duró.</summary>
public sealed record EsperaDetectada(DateTime Inicio, string? Pantalla, string? QueHacia, TimeSpan Duracion);

/// <summary>
/// Registro de esperas (usabilidad/splash-screen): un CSV por mes en Documentos\ProContaVF\Registro de esperas, que Excel abre
/// tal cual (punto y coma, UTF-8 con BOM, coma decimal), con fecha y hora, pantalla, qué hacía y segundos. Sirve para saber
/// dónde poner mensajes concretos y qué pantallas conviene acelerar. Si el fichero está abierto en Excel (bloqueado), las
/// líneas esperan en memoria y se escriben en la próxima espera.
/// </summary>
public sealed class RegistroEsperas
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    internal const string Cabecera = "Fecha y hora;Pantalla;Qué hacía;Segundos";
    private readonly Queue<EsperaDetectada> _pendientes = new();
    private readonly object _cerrojo = new();

    public RegistroEsperas(string? carpeta = null) => Carpeta = carpeta ?? CarpetaPorDefecto;

    /// <summary>Documentos\ProContaVF\Registro de esperas.</summary>
    public static string CarpetaPorDefecto => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ProContaVF", "Registro de esperas");

    public string Carpeta { get; }

    /// <summary>esperas-aaaa-mm.csv del mes en que empezó la espera.</summary>
    public string Ruta(DateTime cuando) => Path.Combine(Carpeta, $"esperas-{cuando:yyyy-MM}.csv");

    /// <summary>La línea del CSV: «11/12/2026 09:12:40;Modelos tributarios;Abrir la pantalla;5,4».</summary>
    internal static string Linea(EsperaDetectada e) => string.Join(';',
        e.Inicio.ToString("dd/MM/yyyy HH:mm:ss", Es), Campo(e.Pantalla), Campo(e.QueHacia), e.Duracion.TotalSeconds.ToString("0.0", Es));

    private static string Campo(string? texto)
    {
        var t = (texto ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return t.IndexOfAny([';', '"']) >= 0 ? "\"" + t.Replace("\"", "\"\"") + "\"" : t;
    }

    /// <summary>Anota la espera (y las que quedaron pendientes). Nunca lanza: si no se puede escribir, lo intentará en la próxima.</summary>
    public void Anotar(EsperaDetectada espera)
    {
        lock (_cerrojo)
        {
            _pendientes.Enqueue(espera);
            while (_pendientes.Count > 200) _pendientes.Dequeue();
            try
            {
                Directory.CreateDirectory(Carpeta);
                while (_pendientes.TryPeek(out var e))
                {
                    var ruta = Ruta(e.Inicio);
                    var nuevo = !File.Exists(ruta);
                    using (var f = new StreamWriter(ruta, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
                    {
                        if (nuevo) f.WriteLine(Cabecera);
                        f.WriteLine(Linea(e));
                    }
                    _pendientes.Dequeue();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Esperas que aún no se han podido escribir (fichero abierto en Excel).</summary>
    internal int Pendientes { get { lock (_cerrojo) return _pendientes.Count; } }
}
