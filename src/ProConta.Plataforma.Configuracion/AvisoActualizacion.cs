using System.Globalization;
using System.Text;

namespace ProConta.Plataforma.Configuracion;

/// <summary>
/// Fichero de aviso de actualización (plataforma/entrega/cierre-para-actualizar): mientras existe, los ProContaVF abiertos
/// avisan y se cierran en un minuto y ninguno deja entrar. Lo deja «Actualizar ahora» junto a la BD e <c>instalar.cmd</c> junto
/// al programa (no sabe dónde está la BD); cada ProContaVF mira las dos carpetas. El fichero es de texto, una clave=valor por
/// línea, para que también lo escriba el script de PowerShell.
/// </summary>
public sealed record AvisoActualizacion(string Equipo, string Usuario, DateTime Inicio, int Proceso, string Motivo)
{
    /// <summary>Nombre del fichero, igual en <c>instalar.ps1</c>.</summary>
    public const string NombreFichero = "ProContaVF-actualizando.txt";

    /// <summary>Cada cuánto mira un ProContaVF abierto si ha aparecido el aviso.</summary>
    public static readonly TimeSpan IntervaloComprobacion = TimeSpan.FromSeconds(10);

    /// <summary>Tiempo que tiene el operador para guardar antes de que el programa se cierre.</summary>
    public static readonly TimeSpan PlazoCierre = TimeSpan.FromMinutes(1);

    /// <summary>Un aviso más antiguo es de una actualización que se ha quedado a medias: se ofrece quitarlo para entrar.</summary>
    public static readonly TimeSpan Caducidad = TimeSpan.FromMinutes(30);

    /// <summary>Lo ha dejado este mismo proceso («Actualizar ahora» espera a los demás sin cerrarse a sí mismo).</summary>
    public bool EsDeEsteProceso =>
        string.Equals(Equipo, Environment.MachineName, StringComparison.OrdinalIgnoreCase) && Proceso == Environment.ProcessId;

    public bool EstaCaducado(DateTime ahora) => ahora - Inicio > Caducidad;

    /// <summary>Carpetas donde se busca el aviso: la de la BD y la del programa, sin repetir.</summary>
    public static IReadOnlyList<string> Carpetas(string rutaBaseDatos, string carpetaPrograma)
    {
        var lista = new List<string>();
        foreach (var c in new[] { Path.GetDirectoryName(Path.GetFullPath(rutaBaseDatos)), carpetaPrograma })
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            var normal = Path.GetFullPath(c).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!lista.Contains(normal, StringComparer.OrdinalIgnoreCase)) lista.Add(normal);
        }
        return lista;
    }

    /// <summary>Primer aviso que exista en esas carpetas, con la ruta de su fichero; null si no hay ninguno.</summary>
    public static (AvisoActualizacion Aviso, string Ruta)? Buscar(IEnumerable<string> carpetas)
    {
        foreach (var carpeta in carpetas)
        {
            var ruta = Path.Combine(carpeta, NombreFichero);
            try
            {
                if (!File.Exists(ruta)) continue;
                using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var lector = new StreamReader(flujo, Encoding.UTF8);
                return (Leer(lector.ReadToEnd(), File.GetLastWriteTime(ruta)), ruta);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Se está escribiendo o borrando: si sigue ahí, se verá en la siguiente comprobación. Mientras, cuenta como aviso.
                if (File.Exists(ruta)) return (new AvisoActualizacion("", "", DateTime.Now, 0, ""), ruta);
            }
        }
        return null;
    }

    /// <summary>Interpreta el contenido; lo que falte se completa (la fecha, con la del fichero) para que el aviso valga igual.</summary>
    public static AvisoActualizacion Leer(string texto, DateTime fechaFichero)
    {
        var valores = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var linea in texto.Split('\n'))
        {
            var i = linea.IndexOf('=');
            if (i > 0) valores[linea[..i].Trim()] = linea[(i + 1)..].Trim();
        }
        var inicio = valores.TryGetValue("inicio", out var f) && DateTime.TryParse(f, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? d : fechaFichero;
        var proceso = valores.TryGetValue("proceso", out var p) && int.TryParse(p, out var n) ? n : 0;
        return new AvisoActualizacion(valores.GetValueOrDefault("equipo", ""), valores.GetValueOrDefault("usuario", ""), inicio, proceso, valores.GetValueOrDefault("motivo", ""));
    }

    /// <summary>Texto del fichero.</summary>
    public string Escribir() =>
        $"equipo={Equipo}\r\nusuario={Usuario}\r\ninicio={Inicio.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}\r\nproceso={Proceso}\r\nmotivo={Motivo}\r\n";

    /// <summary>Deja el aviso de este proceso en la carpeta y devuelve la ruta del fichero.</summary>
    public static string Crear(string carpeta, string motivo)
    {
        var aviso = new AvisoActualizacion(Environment.MachineName, Environment.UserName, DateTime.Now, Environment.ProcessId, motivo);
        var ruta = Path.Combine(carpeta, NombreFichero);
        File.WriteAllText(ruta, aviso.Escribir(), new UTF8Encoding(false));
        return ruta;
    }

    /// <summary>Quita el aviso; si no se puede, se queda y caduca solo.</summary>
    public static void Borrar(string ruta)
    {
        try { if (File.Exists(ruta)) File.Delete(ruta); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Quién y desde cuándo, para los avisos: «desde PC-RONALD (Ronald) a las 11:40».</summary>
    public string Origen
    {
        get
        {
            var quien = string.IsNullOrEmpty(Equipo) ? "otro equipo" : Equipo + (string.IsNullOrEmpty(Usuario) ? "" : $" ({Usuario})");
            return $"desde {quien} a las {Inicio:HH:mm}";
        }
    }
}

/// <summary>
/// Quién tiene abierta la BD de Access, para «Actualizar ahora» (plataforma/entrega/cierre-para-actualizar). Lo exacto es si
/// la BD se puede abrir en exclusiva; los equipos salen del fichero de bloqueo (.laccdb), que Access no siempre limpia al salir
/// un equipo si otros siguen dentro: la lista puede incluir alguno que ya ha cerrado.
/// </summary>
public static class BloqueoAccess
{
    /// <summary>Cada entrada del .laccdb ocupa 64 bytes: 32 del nombre del equipo y 32 del usuario de Access, rellenos con ceros.</summary>
    private const int Entrada = 64;
    private const int Nombre = 32;

    /// <summary>true si alguien tiene abierta la BD (no se puede abrir en exclusiva).</summary>
    public static bool EnUso(string rutaBaseDatos)
    {
        try
        {
            using (new FileStream(rutaBaseDatos, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            return false;
        }
        catch (FileNotFoundException) { return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Equipos anotados en el fichero de bloqueo de la BD, sin repetir; vacía si no hay fichero.</summary>
    public static IReadOnlyList<string> Equipos(string rutaBaseDatos)
    {
        var bloqueo = Path.ChangeExtension(rutaBaseDatos, ".laccdb");
        try
        {
            if (!File.Exists(bloqueo)) return [];
            using var flujo = new FileStream(bloqueo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memoria = new MemoryStream();
            flujo.CopyTo(memoria);
            return EquiposDe(memoria.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Lee los nombres de equipo del contenido de un .laccdb.</summary>
    public static IReadOnlyList<string> EquiposDe(byte[] contenido)
    {
        var equipos = new List<string>();
        for (var i = 0; i + Nombre <= contenido.Length; i += Entrada)
        {
            var nombre = Encoding.ASCII.GetString(contenido, i, Nombre).Split('\0')[0].Trim();
            if (nombre.Length > 0 && !equipos.Contains(nombre, StringComparer.OrdinalIgnoreCase)) equipos.Add(nombre);
        }
        return equipos;
    }
}

/// <summary>Un proceso de este equipo que puede tener abierta la BD: nombre del ejecutable, id y título de su ventana.</summary>
public sealed record ProcesoLocal(string Nombre, int Id, string Titulo);

/// <summary>
/// Programas de este equipo que pueden tener abierta la BD (plataforma/entrega/cierre-para-actualizar 2026-12-23): el aviso de
/// actualización solo cierra ProContaVF, así que si la tiene Access u otro programa propio hay que decir cuál, para cerrarlo a mano.
/// </summary>
public static class ProgramasEnEsteEquipo
{
    private static readonly string[] Nombres = ["MSACCESS", "ProContaVF", "ProContaConector", "ProContaAgente", "ActualizadorEsquema"];

    /// <summary>Los procesos de este equipo con esos nombres.</summary>
    public static IReadOnlyList<ProcesoLocal> Leer()
    {
        var lista = new List<ProcesoLocal>();
        foreach (var nombre in Nombres)
            foreach (var p in System.Diagnostics.Process.GetProcessesByName(nombre))
                using (p)
                {
                    string titulo;
                    try { titulo = p.MainWindowTitle; } catch (InvalidOperationException) { titulo = ""; }
                    lista.Add(new ProcesoLocal(nombre, p.Id, titulo));
                }
        return lista;
    }

    /// <summary>Qué cerrar, en palabras del operador, sin contar este mismo proceso.</summary>
    public static IReadOnlyList<string> Describir(IEnumerable<ProcesoLocal> procesos, string rutaBaseDatos, int procesoPropio)
    {
        var bd = Path.GetFileNameWithoutExtension(rutaBaseDatos);
        var textos = new List<string>();
        foreach (var p in procesos.Where(p => p.Id != procesoPropio))
        {
            var texto = p.Nombre.ToUpperInvariant() switch
            {
                "MSACCESS" => p.Titulo.Contains(bd, StringComparison.OrdinalIgnoreCase)
                    ? $"Microsoft Access, con esta base de datos abierta (ventana «{p.Titulo}»)"
                    : "Microsoft Access (puede que con esta base de datos)",
                "PROCONTAVF" => "otro ProContaVF de este equipo",
                "PROCONTACONECTOR" => "el conector de Claude Desktop (cierra Claude Desktop del todo)",
                "PROCONTAAGENTE" => "el agente de automatizaciones (ProContaAgente)",
                _ => "el ActualizadorEsquema",
            };
            if (!textos.Contains(texto)) textos.Add(texto);
        }
        return textos;
    }
}
