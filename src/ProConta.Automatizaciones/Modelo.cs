using System.Globalization;

namespace ProConta.Automatizaciones;

/// <summary>
/// Nivel de una acción (plataforma/automatizaciones 2026-12-23 10:05): automática (lo hace sola y avisa), preparar y avisar (deja el
/// trabajo listo y espera la revisión del operador; solo en las acciones que emiten o envían algo) o apagada (el agente no la toca).
/// </summary>
public enum NivelAutomatizacion { Automatica, PrepararYAvisar, Apagada }

/// <summary>Cada cuánto comprueba el agente si la acción tiene algo pendiente.</summary>
public enum TipoHorario { CadaLatido, CadaHora, CadaDia, CadaSemana, CadaMes }

/// <summary>Resultado de una ejecución que deja línea en el historial (los latidos sin nada pendiente no dejan ninguna).</summary>
public enum ResultadoAutomatizacion { Hecho, Preparado, Fallo }

/// <summary>Qué ha sido de lo que una acción dejó preparado.</summary>
public enum EstadoPreparado { Pendiente, Ejecutado, Descartado }

/// <summary>
/// Horario de una acción. En los de día, semana y mes la hora es «a partir de»: si a esa hora el equipo está apagado o sin sesión,
/// se hace en el primer latido siguiente, así que no se pierde ninguna ejecución.
/// </summary>
/// <param name="DiaSemana">1 lunes … 7 domingo (horario semanal).</param>
/// <param name="DiaMes">1 a 28 (horario mensual), para que exista en todos los meses.</param>
public sealed record Horario(TipoHorario Tipo, TimeSpan? Hora = null, int? DiaSemana = null, int? DiaMes = null)
{
    /// <summary>Cada cuánto despierta Windows al agente (propietario 2026-12-23 09:56: cada 15 minutos y al iniciar sesión).</summary>
    public static readonly TimeSpan Latido = TimeSpan.FromMinutes(15);

    public static Horario CadaLatido { get; } = new(TipoHorario.CadaLatido);

    private TimeSpan HoraEfectiva => Hora ?? new TimeSpan(7, 0, 0);
    private int DiaSemanaEfectivo => Math.Clamp(DiaSemana ?? 1, 1, 7);
    private int DiaMesEfectivo => Math.Clamp(DiaMes ?? 1, 1, 28);

    /// <summary>Comienzo del periodo en curso: la acción está al día si el agente la dejó al día después de este momento.</summary>
    public DateTime InicioPeriodo(DateTime ahora)
    {
        switch (Tipo)
        {
            case TipoHorario.CadaLatido:
                var minutos = (int)Latido.TotalMinutes;
                return ahora.Date.AddHours(ahora.Hour).AddMinutes(ahora.Minute / minutos * minutos);
            case TipoHorario.CadaHora:
                return ahora.Date.AddHours(ahora.Hour);
            case TipoHorario.CadaDia:
            {
                var t = ahora.Date + HoraEfectiva;
                return ahora >= t ? t : t.AddDays(-1);
            }
            case TipoHorario.CadaSemana:
            {
                var dia = ahora.Date;
                while (DiaIso(dia) != DiaSemanaEfectivo || dia + HoraEfectiva > ahora) dia = dia.AddDays(-1);
                return dia + HoraEfectiva;
            }
            default:
            {
                var t = new DateTime(ahora.Year, ahora.Month, DiaMesEfectivo) + HoraEfectiva;
                return ahora >= t ? t : t.AddMonths(-1);
            }
        }
    }

    /// <summary>Comienzo del periodo siguiente al que contiene <paramref name="ahora"/>.</summary>
    public DateTime InicioSiguiente(DateTime ahora)
    {
        var inicio = InicioPeriodo(ahora);
        return Tipo switch
        {
            TipoHorario.CadaLatido => inicio + Latido,
            TipoHorario.CadaHora => inicio.AddHours(1),
            TipoHorario.CadaDia => inicio.AddDays(1),
            TipoHorario.CadaSemana => inicio.AddDays(7),
            _ => inicio.AddMonths(1),
        };
    }

    /// <summary>¿Le toca? Sí si nunca se ha dejado al día o se dejó antes de que empezara el periodo en curso.</summary>
    public bool Toca(DateTime? ultimoPeriodo, DateTime ahora) => ultimoPeriodo is not DateTime u || u < InicioPeriodo(ahora);

    /// <summary>Texto para la lista: «Cada latido (15 min)», «Cada día, 07:00», «Cada lunes, 07:00», «Cada mes, día 1, 06:00».</summary>
    public string Texto => Tipo switch
    {
        TipoHorario.CadaLatido => $"Cada latido ({(int)Latido.TotalMinutes} min)",
        TipoHorario.CadaHora => "Cada hora",
        TipoHorario.CadaDia => $"Cada día, {HoraTexto(HoraEfectiva)}",
        TipoHorario.CadaSemana => $"Cada {NombreDia(DiaSemanaEfectivo)}, {HoraTexto(HoraEfectiva)}",
        _ => $"Cada mes, día {DiaMesEfectivo}, {HoraTexto(HoraEfectiva)}",
    };

    public static string HoraTexto(TimeSpan h) => $"{h.Hours:00}:{h.Minutes:00}";

    public static TimeSpan? LeerHora(string? texto) =>
        TimeSpan.TryParseExact((texto ?? "").Trim(), [@"hh\:mm", @"h\:mm"], CultureInfo.InvariantCulture, out var h) && h >= TimeSpan.Zero && h < TimeSpan.FromDays(1) ? h : null;

    /// <summary>1 lunes … 7 domingo.</summary>
    public static int DiaIso(DateTime fecha) => fecha.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fecha.DayOfWeek;

    public static string NombreDia(int diaIso) => diaIso switch
    {
        1 => "lunes", 2 => "martes", 3 => "miércoles", 4 => "jueves", 5 => "viernes", 6 => "sábado", _ => "domingo",
    };
}

/// <summary>Configuración de una acción en una sociedad, como la guarda la agenda (o sus valores por defecto si no tiene fila).</summary>
/// <param name="CorreoAvisos">Direcciones de los avisos de esta acción, separadas por «;»; null o vacío, los operadores administradores.</param>
public sealed record ConfiguracionAccion(NivelAutomatizacion Nivel, Horario Horario, bool CorreoHecho, string? Parametros = null, string? CorreoAvisos = null)
{
    /// <summary>Las direcciones de <see cref="CorreoAvisos"/>, sin vacías ni repetidas.</summary>
    public IReadOnlyList<string> DestinatariosAvisos =>
        (CorreoAvisos ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>Una acción de la agenda de una sociedad con su configuración y lo último que hizo.</summary>
public sealed record EntradaAgenda(
    string IdSociedad, string CodigoAccion, ConfiguracionAccion Configuracion, bool TieneFila, int Version,
    DateTime? UltimaEjecucion, string? UltimoResultado, string? UltimoTexto, DateTime? UltimoPeriodo);

/// <summary>Una línea del historial.</summary>
public sealed record LineaHistorial(
    int IdEjecucion, string IdSociedad, string CodigoAccion, DateTime Inicio, DateTime Fin, string Operador, ResultadoAutomatizacion Resultado, string Texto,
    IReadOnlyList<string> Detalle, FalloAccion? Fallo, string? RutaRegistroErrores, int Intentos, DateTime? UltimoIntento, string? Preparado,
    EstadoPreparado? EstadoPreparado, DateTime? FechaResuelto, string? OperadorResuelto, int? IdEjecucionOrigen, string? Correo, string? ClaveRespuesta = null)
{
    public TimeSpan Duracion => Fin - Inicio;

    /// <summary>Lo preparado sigue esperando la revisión del operador.</summary>
    public bool EsperaRevision => Resultado == ResultadoAutomatizacion.Preparado && EstadoPreparado == Automatizaciones.EstadoPreparado.Pendiente;
}

/// <summary>Estado común de las automatizaciones de la BD.</summary>
public sealed record EstadoAutomatizaciones(bool Pausada, DateTime? PausadaDesde, string? PausadaPor, DateTime? UltimoLatido, string? EquipoLatido, string? EquipoAgente)
{
    public static EstadoAutomatizaciones Vacio { get; } = new(false, null, null, null, null, null);

    /// <summary>Margen tras el que un latido se da por atrasado: dos latidos y un poco (Windows puede retrasar la tarea unos minutos).</summary>
    public static readonly TimeSpan MargenAtraso = TimeSpan.FromMinutes(40);

    public bool Atrasado(DateTime ahora) => UltimoLatido is not DateTime u || ahora - u > MargenAtraso;
}
