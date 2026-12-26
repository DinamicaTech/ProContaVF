using System.Globalization;
using System.Text.RegularExpressions;

namespace ProConta.Facturacion.Ventas;

/// <summary>Cuánto apremia una tarea del planning: aviso (ámbar), en curso (azul) o alerta (rojo), como las pastillas de la maqueta.</summary>
public enum NivelTareaReserva
{
    Aviso,
    EnCurso,
    Alerta
}

/// <summary>Algo que queda por hacer en una reserva («Apuntar el código», «Cobrar la tasa»…).</summary>
public sealed record TareaReserva(NivelTareaReserva Nivel, string Texto);

/// <summary>Qué reservas enseña el planning.</summary>
public enum RangoPlanning
{
    /// <summary>En curso, futuras y las finalizadas que aún tienen algo por hacer.</summary>
    PorAtender,

    /// <summary>Las que tocan algún día del mes de hoy.</summary>
    MesEnCurso,

    /// <summary>Todas las del ejercicio (por fecha de entrada).</summary>
    Ejercicio
}

/// <summary>
/// Cálculos de la pestaña «Planning» de Ventas por facturar sin pantalla (facturacion/reservas/planilla-de-reservas/planning, entrega 2): lo que queda por
/// hacer en cada reserva, qué reservas enseña cada rango y cómo se leen el código de acceso y la hora de llegada que se escriben en la celda. «Hoy» se pasa
/// siempre, para probarlo.
/// </summary>
public static class PlanningReservas
{
    /// <summary>Días antes de la entrada en que avisa de apuntar el código de acceso.</summary>
    public const int DiasApuntarCodigo = 7;

    /// <summary>Días antes de la entrada en que avisa de enviar el código ya apuntado.</summary>
    public const int DiasEnviarCodigo = 3;

    /// <summary>Días antes de la entrada en que avisa de enviar el enlace de cobro de la tasa.</summary>
    public const int DiasEnviarEnlace = 1;

    /// <summary>Máximo de cifras del código de acceso (la columna es TEXT(10)).</summary>
    public const int LongitudMaximaCodigo = 10;

    /// <summary>
    /// Lo que queda por hacer en una reserva, en el orden de la maqueta. Con la reserva por llegar o en curso: apuntar el código (a 7 días o menos de la
    /// entrada) o enviarlo (a 3 días o menos), y enviar el enlace de la tasa (a 1 día o menos). En curso sin pagar, cobrar la tasa. Finalizada: la tasa sin
    /// cobrar y facturarla si sigue pendiente. Una anulada no tiene nada que hacer.
    /// </summary>
    public static IReadOnlyList<TareaReserva> PorHacer(VentaPorFacturar v, ClaseTasa tasa, DateTime hoy)
    {
        var tareas = new List<TareaReserva>();
        var estado = CalendarioReservas.Estado(v, hoy);
        if (estado == EstadoReserva.Anulada) return tareas;
        var dias = (CalendarioReservas.Entrada(v) - hoy.Date).Days;
        if (estado != EstadoReserva.Finalizada)
        {
            if (string.IsNullOrWhiteSpace(v.CodigoAcceso))
            {
                if (dias <= DiasApuntarCodigo) tareas.Add(new(NivelTareaReserva.Aviso, "Apuntar el código"));
            }
            else if (v.CodigoAccesoEnviado is null && dias <= DiasEnviarCodigo) tareas.Add(new(NivelTareaReserva.Aviso, "Enviar el código"));
            if (tasa == ClaseTasa.Pendiente && dias <= DiasEnviarEnlace) tareas.Add(new(NivelTareaReserva.Aviso, "Enviar el enlace"));
        }
        if (estado == EstadoReserva.EnCurso && tasa is ClaseTasa.Pendiente or ClaseTasa.EnlaceEnviado) tareas.Add(new(NivelTareaReserva.EnCurso, "Cobrar la tasa"));
        if (estado == EstadoReserva.Finalizada)
        {
            if (tasa == ClaseTasa.SinCobrarTrasSalida) tareas.Add(new(NivelTareaReserva.Alerta, "Tasa sin cobrar"));
            if (v.Estado == EstadoVenta.Pendiente) tareas.Add(new(NivelTareaReserva.Aviso, "Facturar"));
        }
        return tareas;
    }

    /// <summary>¿Entra la reserva en el rango? «Por atender»: no finalizada, o finalizada con algo por hacer.</summary>
    public static bool EnRango(VentaPorFacturar v, RangoPlanning rango, bool conTareas, DateTime hoy, int ejercicio) => rango switch
    {
        RangoPlanning.PorAtender => CalendarioReservas.Estado(v, hoy) != EstadoReserva.Finalizada || conTareas,
        RangoPlanning.MesEnCurso => CalendarioReservas.Toca(v, CalendarioReservas.InicioMes(hoy.Year, hoy.Month), CalendarioReservas.InicioMes(hoy.Year, hoy.Month).AddMonths(1).AddDays(-1)),
        _ => CalendarioReservas.Entrada(v).Year == ejercicio,
    };

    /// <summary>
    /// Lee el código de acceso escrito en la celda: solo cifras (las de un teclado de cerradura), hasta <see cref="LongitudMaximaCodigo"/>; se quitan los
    /// espacios y los guiones de en medio. Vacío es «sin código». Devuelve false si lleva otra cosa.
    /// </summary>
    public static bool LeerCodigo(string? texto, out string? codigo)
    {
        codigo = null;
        var t = Regex.Replace(texto ?? "", @"[\s\-]", "");
        if (t.Length == 0) return true;
        if (t.Length > LongitudMaximaCodigo || !t.All(char.IsAsciiDigit)) return false;
        codigo = t;
        return true;
    }

    private static readonly Regex _hora = new(@"^(?<h>\d{1,2})(?:\s*[:.,h']\s*(?<m>\d{2}))?\s*(?:h|hs|horas)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Lee la hora de llegada escrita en la celda y la deja como «HH:mm»: vale «18», «18:30», «18.30», «18,30», «18h», «18h30» o «1830». Vacío es «sin hora».
    /// Devuelve false si no es una hora del día.
    /// </summary>
    public static bool LeerHora(string? texto, out string? hora)
    {
        hora = null;
        var t = (texto ?? "").Trim();
        if (t.Length == 0) return true;
        int h, m;
        if (t.Length is 3 or 4 && t.All(char.IsAsciiDigit))
        {
            h = int.Parse(t[..^2], CultureInfo.InvariantCulture);
            m = int.Parse(t[^2..], CultureInfo.InvariantCulture);
        }
        else
        {
            var x = _hora.Match(t);
            if (!x.Success) return false;
            h = int.Parse(x.Groups["h"].Value, CultureInfo.InvariantCulture);
            m = x.Groups["m"].Success ? int.Parse(x.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        }
        if (h > 23 || m > 59) return false;
        hora = $"{h:00}:{m:00}";
        return true;
    }
}
