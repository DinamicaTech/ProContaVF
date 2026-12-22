using System.Text.Json;

namespace ProConta.Plataforma.Configuracion;

/// <summary>Configuración local del puesto, fuera de Access (RF-CFG-03). Nunca guarda secretos.</summary>
public sealed record ConfiguracionLocal
{
    /// <summary>Ruta completa del accdb elegido en este puesto.</summary>
    public string? RutaBaseDatos { get; init; }

    /// <summary>Último operador que entró en este puesto, para proponerlo en el acceso.</summary>
    public string? UltimoOperador { get; init; }

    /// <summary>Copia de pruebas de la BD de producción de este puesto (plataforma/entorno-pruebas); null si no se ha creado.</summary>
    public EntornoPruebasLocal? Pruebas { get; init; }

    /// <summary>Dónde ve este equipo la carpeta de documentos de la empresa (plataforma/configuracion/raices-documentos); null: donde dice la BD.</summary>
    public RaizEnEsteEquipo? RaizDocumentos { get; init; }

    /// <summary>Dónde ve este equipo la carpeta del NAS (plataforma/configuracion/raices-documentos); null: donde dice la BD.</summary>
    public RaizEnEsteEquipo? RaizNas { get; init; }
}

/// <summary>
/// Una raíz de documentos situada en este equipo: la carpeta tal como la guarda la BD (<paramref name="EnBd"/>) y dónde la ve este equipo
/// (<paramref name="EnEsteEquipo"/>). Solo vale mientras la BD guarde esa misma carpeta: en la copia de pruebas, cuya carpeta de documentos es
/// otra, no se aplica.
/// </summary>
public sealed record RaizEnEsteEquipo(string EnBd, string EnEsteEquipo);

/// <summary>Preferencias del puesto que no son la ubicación de datos.</summary>
public static class PreferenciasPuesto
{
    public static string? UltimoOperador(IAlmacenConfiguracionLocal almacen)
    {
        try { return almacen.Leer()?.UltimoOperador; }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return null; }
    }

    /// <summary>Recuerda el operador conservando el resto de la configuración; si no se puede guardar, no pasa nada.</summary>
    public static void RecordarOperador(IAlmacenConfiguracionLocal almacen, string nombre)
    {
        try { almacen.Guardar((almacen.Leer() ?? new ConfiguracionLocal()) with { UltimoOperador = nombre }); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { }
    }
}

public interface IAlmacenConfiguracionLocal
{
    /// <summary>Ruta del fichero, para mostrarla en los errores.</summary>
    string Ruta { get; }

    /// <summary>Lee la configuración; null si no existe. Lanza <see cref="InvalidDataException"/> si está dañada.</summary>
    ConfiguracionLocal? Leer();

    /// <summary>Guarda de forma atómica: o queda la configuración nueva completa o la anterior.</summary>
    void Guardar(ConfiguracionLocal configuracion);
}

/// <summary>
/// Configuración local en JSON dentro del perfil del usuario de Windows
/// (%LocalAppData%\ProContaVF\configuracion.json).
/// </summary>
public sealed class AlmacenConfiguracionLocalJson : IAlmacenConfiguracionLocal
{
    private static readonly JsonSerializerOptions _opciones = new() { WriteIndented = true };

    public AlmacenConfiguracionLocalJson(string? carpeta = null)
    {
        carpeta ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProContaVF");
        Ruta = Path.Combine(carpeta, "configuracion.json");
    }

    public string Ruta { get; }

    public ConfiguracionLocal? Leer()
    {
        if (!File.Exists(Ruta)) return null;
        try
        {
            return JsonSerializer.Deserialize<ConfiguracionLocal>(File.ReadAllText(Ruta), _opciones)
                ?? throw new InvalidDataException("El fichero está vacío.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(ex.Message, ex); // texto técnico: se relanza; quien la captura la explica y deja esto en el detalle
        }
    }

    public void Guardar(ConfiguracionLocal configuracion)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!);
        var temporal = Ruta + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(configuracion, _opciones));
        File.Move(temporal, Ruta, overwrite: true);
    }
}
