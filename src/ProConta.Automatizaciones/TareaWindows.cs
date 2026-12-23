using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;

namespace ProConta.Automatizaciones;

/// <summary>Cómo está la tarea de Windows que despierta al agente.</summary>
public enum SituacionTarea
{
    /// <summary>Existe, está activa y lanza este agente con esta BD.</summary>
    Correcta,
    /// <summary>No existe en este equipo (se habrá borrado, o es la primera vez).</summary>
    NoExiste,
    /// <summary>Existe pero alguien la ha desactivado en el Programador de tareas.</summary>
    Desactivada,
    /// <summary>Existe pero lanza otro programa u otra BD (por ejemplo, tras mover la carpeta del programa).</summary>
    Distinta,
    /// <summary>No se ha podido consultar el Programador de tareas.</summary>
    Ilegible,
}

/// <summary>La tarea tal como la ve el Programador de tareas.</summary>
public sealed record EstadoTarea(SituacionTarea Situacion, string Nombre, DateTime? UltimaEjecucion = null, DateTime? ProximaEjecucion = null, string? Detalle = null);

/// <summary>
/// Tarea programada de Windows que hace de latido (plataforma/automatizaciones 2026-12-23 09:40 y 09:56): una sola por instalación, cada
/// 15 minutos y al iniciar sesión, con el usuario actual y su sesión iniciada (aunque esté bloqueada), sin guardar su contraseña. La crea
/// y la repara el programa desde Configuración › Automatizaciones con el Programador de tareas de Windows por COM, sin librerías nuevas.
/// Su nombre lleva el entorno y una huella de la ruta de la BD, para que la de pruebas no choque con la de producción.
/// </summary>
public static class TareaWindows
{
    private const string Espacio = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const int CrearOActualizar = 6;       // TASK_CREATE_OR_UPDATE
    private const int SesionInteractiva = 3;      // TASK_LOGON_INTERACTIVE_TOKEN: sin contraseña, solo con la sesión iniciada
    private const int Desactivada = 1;            // TASK_STATE_DISABLED

    /// <summary>«ProContaVF Automatizaciones - Pruebas - ProConta-automatizaciones-01 - 1a2b3c4d».</summary>
    public static string Nombre(string rutaBd, bool esPruebas)
    {
        var ruta = Path.GetFullPath(rutaBd).TrimEnd('\\').ToUpperInvariant();
        var huella = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ruta)))[..8].ToLowerInvariant();
        var fichero = string.Concat(Path.GetFileNameWithoutExtension(rutaBd).Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or ' ' or '.'));
        if (fichero.Length > 40) fichero = fichero[..40];
        return $"ProContaVF Automatizaciones - {(esPruebas ? "Pruebas" : "Produccion")} - {fichero} - {huella}";
    }

    /// <summary>Argumentos con los que la tarea lanza al agente.</summary>
    public static string Argumentos(string rutaBd) => $"--bd \"{rutaBd}\"";

    /// <summary>Definición XML de la tarea (esquema 1.2 del Programador de tareas).</summary>
    public static string Xml(string agente, string rutaBd, string usuario, DateTime inicio, string descripcion)
    {
        XNamespace ns = Espacio;
        var doc = new XDocument(
            new XElement(ns + "Task", new XAttribute("version", "1.2"),
                new XElement(ns + "RegistrationInfo", new XElement(ns + "Author", "ProContaVF"), new XElement(ns + "Description", descripcion)),
                new XElement(ns + "Triggers",
                    new XElement(ns + "TimeTrigger",
                        new XElement(ns + "Repetition", new XElement(ns + "Interval", $"PT{(int)Horario.Latido.TotalMinutes}M"), new XElement(ns + "StopAtDurationEnd", "false")),
                        new XElement(ns + "StartBoundary", inicio.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
                        new XElement(ns + "Enabled", "true")),
                    new XElement(ns + "LogonTrigger", new XElement(ns + "Enabled", "true"), new XElement(ns + "UserId", usuario))),
                new XElement(ns + "Principals",
                    new XElement(ns + "Principal", new XAttribute("id", "Author"),
                        new XElement(ns + "UserId", usuario), new XElement(ns + "LogonType", "InteractiveToken"), new XElement(ns + "RunLevel", "LeastPrivilege"))),
                new XElement(ns + "Settings",
                    new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                    new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                    new XElement(ns + "StopIfGoingOnBatteries", "false"),
                    new XElement(ns + "AllowHardTerminate", "true"),
                    new XElement(ns + "StartWhenAvailable", "true"),
                    new XElement(ns + "RunOnlyIfNetworkAvailable", "false"),
                    new XElement(ns + "IdleSettings", new XElement(ns + "StopOnIdleEnd", "false"), new XElement(ns + "RestartOnIdle", "false")),
                    new XElement(ns + "AllowStartOnDemand", "true"),
                    new XElement(ns + "Enabled", "true"),
                    new XElement(ns + "Hidden", "false"),
                    new XElement(ns + "RunOnlyIfIdle", "false"),
                    new XElement(ns + "WakeToRun", "false"),
                    new XElement(ns + "ExecutionTimeLimit", "PT1H"),
                    new XElement(ns + "Priority", "7")),
                new XElement(ns + "Actions", new XAttribute("Context", "Author"),
                    new XElement(ns + "Exec",
                        new XElement(ns + "Command", agente),
                        new XElement(ns + "Arguments", Argumentos(rutaBd)),
                        new XElement(ns + "WorkingDirectory", Path.GetDirectoryName(agente) ?? "")))));
        return doc.ToString();
    }

    /// <summary>Usuario de Windows actual (DOMINIO\usuario).</summary>
    public static string UsuarioActual() => WindowsIdentity.GetCurrent().Name;

    /// <summary>Lee la tarea y la compara con el agente y la BD de esta instalación.</summary>
    public static EstadoTarea Consultar(string nombre, string agente, string rutaBd)
    {
        try
        {
            dynamic servicio = Servicio();
            dynamic carpeta = servicio.GetFolder("\\");
            dynamic tarea;
            try { tarea = carpeta.GetTask(nombre); }
            catch (Exception ex) when (NoExiste(ex)) { return new EstadoTarea(SituacionTarea.NoExiste, nombre); }
            DateTime? Fecha(object v) => v is DateTime d && d.Year > 2000 ? d : null; // sin ejecutar, Windows da el 30/11/1999
            DateTime? ultima = Fecha(tarea.LastRunTime), proxima = Fecha(tarea.NextRunTime);
            var xml = (string)tarea.Xml;
            if ((int)tarea.State == Desactivada || !(bool)tarea.Enabled)
                return new EstadoTarea(SituacionTarea.Desactivada, nombre, ultima, proxima);
            var (comando, argumentos) = Accion(xml);
            var mismaRuta = string.Equals(Path.GetFullPath(comando.Trim('"')), Path.GetFullPath(agente), StringComparison.OrdinalIgnoreCase);
            var mismaBd = argumentos.Contains(rutaBd, StringComparison.OrdinalIgnoreCase);
            return mismaRuta && mismaBd
                ? new EstadoTarea(SituacionTarea.Correcta, nombre, ultima, proxima)
                : new EstadoTarea(SituacionTarea.Distinta, nombre, ultima, proxima, $"Lanza {comando} {argumentos}");
        }
        catch (Exception ex) when (ex is COMException or IOException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or UnauthorizedAccessException or ArgumentException)
        {
            return new EstadoTarea(SituacionTarea.Ilegible, nombre, Detalle: Motivo(ex, "leer"));
        }
    }

    /// <summary>Comando y argumentos de la primera acción de una definición XML.</summary>
    public static (string Comando, string Argumentos) Accion(string xml)
    {
        XNamespace ns = Espacio;
        var exec = XDocument.Parse(xml).Descendants(ns + "Exec").FirstOrDefault();
        return ((string?)exec?.Element(ns + "Command") ?? "", (string?)exec?.Element(ns + "Arguments") ?? "");
    }

    /// <summary>Crea la tarea o la rehace si ya existe (repara una desactivada o que lanza otro programa). Devuelve null si va bien, o el motivo.</summary>
    public static string? Crear(string nombre, string agente, string rutaBd, string descripcion, DateTime ahora)
    {
        try
        {
            dynamic servicio = Servicio();
            dynamic carpeta = servicio.GetFolder("\\");
            var usuario = UsuarioActual();
            // El primer latido, al minuto siguiente; desde ahí, cada 15 minutos.
            var inicio = ahora.AddSeconds(-ahora.Second).AddMinutes(1);
            carpeta.RegisterTask(nombre, Xml(agente, rutaBd, usuario, inicio, descripcion), CrearOActualizar, usuario, null, SesionInteractiva, null);
            return null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or ArgumentException)
        {
            return Motivo(ex, "crear");
        }
    }

    /// <summary>Borra la tarea (pruebas y limpieza). Devuelve null si va bien o ya no existía.</summary>
    public static string? Borrar(string nombre)
    {
        try
        {
            dynamic servicio = Servicio();
            dynamic carpeta = servicio.GetFolder("\\");
            carpeta.DeleteTask(nombre, 0);
            return null;
        }
        catch (Exception ex) when (NoExiste(ex)) { return null; }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return Motivo(ex, "borrar"); }
    }

    /// <summary>
    /// Windows dice que la tarea (o su carpeta) no existe. Con las llamadas dinámicas a COM ese código no llega como COMException sino
    /// traducido a FileNotFoundException o DirectoryNotFoundException, así que se mira el código y no el tipo.
    /// </summary>
    internal static bool NoExiste(Exception ex) => (uint)ex.HResult is 0x80070002 or 0x80070003;

    /// <summary>El motivo en palabras del operador, con el código de Windows para soporte (el texto de la excepción va en inglés o vacío).</summary>
    internal static string Motivo(Exception ex, string que) => ex switch
    {
        UnauthorizedAccessException => $"Windows no te deja {que} la tarea con tu usuario: hace falta poder crear tareas programadas propias (lo puede cualquier usuario salvo que una directiva lo impida).",
        COMException c when (uint)c.HResult == 0x80070005 => $"Windows no te deja {que} la tarea con tu usuario (acceso denegado, 0x80070005): pide a quien administre el equipo que permita las tareas programadas.",
        COMException c when (uint)c.HResult == 0x80041315 => $"No se puede {que} la tarea porque el Programador de tareas de Windows está parado (0x80041315): arráncalo en Servicios de Windows.",
        COMException or IOException => $"El Programador de tareas de Windows ha rechazado la operación (código 0x{(uint)ex.HResult:X8}). Vuelve a intentarlo; si sigue, envía este código a soporte.",
        _ => $"No he podido {que} la tarea: este Windows no tiene el Programador de tareas que espera ProContaVF ({ex.GetType().Name}).",
    };

    private static object Servicio()
    {
        var tipo = Type.GetTypeFromProgID("Schedule.Service") ?? throw new COMException("El Programador de tareas de Windows no está disponible en este equipo.");
        dynamic servicio = Activator.CreateInstance(tipo)!;
        servicio.Connect();
        return servicio;
    }
}
