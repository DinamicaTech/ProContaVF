using System.Globalization;

namespace ProConta.Tareas;

/// <summary>A qué puede estar vinculada una tarea.</summary>
public enum TipoVinculoTarea { Ninguno, Activo, Tercero, Contrato }

/// <summary>Registro al que está vinculada una tarea: su tipo, su Id y cómo se llama.</summary>
public sealed record VinculoTarea(TipoVinculoTarea Tipo, int Id, string Nombre)
{
    public string NombreTipo => Tipo switch { TipoVinculoTarea.Activo => "Activo", TipoVinculoTarea.Tercero => "Tercero", TipoVinculoTarea.Contrato => "Contrato", _ => "" };
}

/// <summary>Cómo está una tarea un día concreto.</summary>
public enum EstadoTarea
{
    /// <summary>Su vencimiento ha pasado sin hacerla.</summary>
    Vencida,
    /// <summary>Ha empezado su antelación de aviso: sale en la agenda de Inicio.</summary>
    EnAviso,
    /// <summary>Aún no toca avisar.</summary>
    Programada,
    Hecha,
}

/// <summary>Una tarea de la sociedad (tabla Tareas). No es de un ejercicio: un vencimiento puede estar a años vista.</summary>
public sealed record Tarea
{
    public int Id { get; init; }
    public string IdSociedad { get; init; } = "";
    public string Titulo { get; init; } = "";
    public string? Notas { get; init; }
    public DateTime Vencimiento { get; init; }

    /// <summary>
    /// Vencimiento que le tocaba por su cadencia. Aplazar cambia <see cref="Vencimiento"/> y no este, así que la siguiente conserva su fecha de siempre.
    /// </summary>
    public DateTime VencimientoOriginal { get; init; }

    /// <summary>Día del mes de la cadencia: una tarea mensual del día 31 vence el 28 en febrero y vuelve al 31 en marzo.</summary>
    public int DiaCadencia { get; init; }

    /// <summary>Días antes del vencimiento en que empieza a salir en Inicio.</summary>
    public int DiasAviso { get; init; }

    /// <summary>Cada cuántos meses se repite (12, cada año); null, no se repite.</summary>
    public int? CadaMeses { get; init; }

    public VinculoTarea? Vinculo { get; init; }
    public int? IdDocumento { get; init; }
    public string? TituloDocumento { get; init; }
    public DateTime? FechaHecha { get; init; }

    /// <summary>La tarea periódica que, al hacerse, creó esta.</summary>
    public int? IdTareaAnterior { get; init; }

    public int Version { get; init; }

    public DateTime AvisaDesde => Vencimiento.AddDays(-DiasAviso);
    public bool SeRepite => CadaMeses is > 0;

    public EstadoTarea Estado(DateTime hoy) =>
        FechaHecha is not null ? EstadoTarea.Hecha
        : Vencimiento.Date < hoy.Date ? EstadoTarea.Vencida
        : AvisaDesde.Date <= hoy.Date ? EstadoTarea.EnAviso
        : EstadoTarea.Programada;

    /// <summary>Sale en la agenda de Inicio: vencida sin hacer o dentro de su antelación.</summary>
    public bool EnAgenda(DateTime hoy) => Estado(hoy) is EstadoTarea.Vencida or EstadoTarea.EnAviso;
}

/// <summary>Reglas de fechas y textos de las tareas (docs/tareas.md, maqueta validada el 2026-12-15).</summary>
public static class ReglasTareas
{
    public const int MaximoTitulo = 120, MaximoDiasAviso = 999, MaximoMeses = 120;

    /// <summary>La fecha <paramref name="meses"/> meses después, en el día de la cadencia o el último del mes si no lo tiene.</summary>
    public static DateTime SumarMeses(DateTime fecha, int meses, int? dia = null)
    {
        var mes = new DateTime(fecha.Year, fecha.Month, 1).AddMonths(meses);
        return mes.AddDays(Math.Min(dia ?? fecha.Day, DateTime.DaysInMonth(mes.Year, mes.Month)) - 1);
    }

    /// <summary>
    /// Vencimiento de la siguiente tarea de una periódica: cuenta desde el vencimiento que le tocaba, no desde el día en que se hace ni desde el
    /// aplazado; si ese ya ha pasado, el primero de su cadencia posterior a hoy.
    /// </summary>
    public static DateTime Siguiente(Tarea t, DateTime hoy) => Siguiente(t.VencimientoOriginal, t.DiaCadencia, t.CadaMeses ?? 12, hoy);

    public static DateTime Siguiente(DateTime vencimiento, int diaCadencia, int cadaMeses, DateTime hoy)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cadaMeses, 1);
        for (var i = 1; ; i++)
            if (SumarMeses(vencimiento.Date, cadaMeses * i, diaCadencia) is var f && f > hoy.Date) return f;
    }

    /// <summary>Aplazar cuenta desde el vencimiento, o desde hoy si ya ha pasado.</summary>
    private static DateTime Desde(Tarea t, DateTime hoy) => t.Vencimiento.Date > hoy.Date ? t.Vencimiento.Date : hoy.Date;
    public static DateTime AplazarUnaSemana(Tarea t, DateTime hoy) => Desde(t, hoy).AddDays(7);
    public static DateTime AplazarUnMes(Tarea t, DateTime hoy) => SumarMeses(Desde(t, hoy), 1);

    /// <summary>Orden de la lista: las pendientes por vencimiento y detrás las hechas, la última hecha primero.</summary>
    public static IReadOnlyList<Tarea> Ordenar(IEnumerable<Tarea> tareas) =>
        [.. tareas.OrderBy(t => t.FechaHecha is null ? 0 : 1).ThenBy(t => t.FechaHecha is { } h ? -h.Ticks : t.Vencimiento.Ticks).ThenBy(t => t.Id)];

    public static string Fecha(DateTime f) => f.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    public static string Dias(int n) => n == 1 ? "1 día" : $"{n} días";

    /// <summary>«Vencida hace 5 días», «Quedan 7 días», «Avisará el 09/12/2026», «Hecha el 02/10/2026».</summary>
    public static string TextoEstado(Tarea t, DateTime hoy)
    {
        var n = (t.Vencimiento.Date - hoy.Date).Days;
        return t.Estado(hoy) switch
        {
            EstadoTarea.Hecha => $"Hecha el {Fecha(t.FechaHecha!.Value)}",
            EstadoTarea.Vencida => $"Vencida hace {Dias(-n)}",
            EstadoTarea.EnAviso => n switch { 0 => "Vence hoy", 1 => "Vence mañana", _ => $"Quedan {Dias(n)}" },
            _ => $"Avisará el {Fecha(t.AvisaDesde)}",
        };
    }

    public static string TextoRepeticion(int? meses) => meses switch
    {
        null or <= 0 => "No",
        1 => "Cada mes",
        12 => "Cada año",
        _ when meses % 12 == 0 => $"Cada {meses / 12} años",
        _ => $"Cada {meses} meses",
    };
}

/// <summary>Elemento que se puede elegir como vínculo (un activo o un contrato de la sociedad).</summary>
public sealed record ElementoVinculo(int Id, string Nombre)
{
    public override string ToString() => Nombre;
}

/// <summary>
/// Lo que ha hecho una operación: cómo estaban las tareas que ha cambiado o eliminado (<see cref="Antes"/>) y las que ha creado (una nueva o las
/// siguientes de las periódicas). Con él se deshace (<see cref="ServicioTareas.DeshacerAsync"/>).
/// </summary>
public sealed record CambioTareas(IReadOnlyList<Tarea> Antes, IReadOnlyList<Tarea> Creadas);
