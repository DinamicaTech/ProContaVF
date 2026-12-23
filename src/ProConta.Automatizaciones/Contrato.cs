using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Automatizaciones;

/// <summary>Lo que una acción tiene pendiente ahora: una frase para la lista y el detalle, una línea por elemento.</summary>
public sealed record Pendiente(string Resumen, IReadOnlyList<string> Detalle, int Cantidad = 1);

/// <summary>Fallo de una acción, con las palabras del operador: qué ha pasado, por qué y qué hacer (regla «Mensajes de error»).</summary>
public sealed record FalloAccion(string QueHaPasado, string PorQue, string QueHacer);

/// <summary>
/// Resultado de preparar o ejecutar una acción. Correcto: <see cref="Texto"/> dice qué hizo o qué dejó preparado y
/// <see cref="Preparado"/> guarda lo preparado (lo interpreta la propia acción al ejecutarlo). Fallido: <see cref="Fallo"/>.
/// </summary>
public sealed record ResultadoAccion(string Texto, IReadOnlyList<string> Detalle, string? Preparado = null, FalloAccion? Fallo = null)
{
    public bool Correcto => Fallo is null;

    public static ResultadoAccion Hecho(string texto, params string[] detalle) => new(texto, detalle);
    public static ResultadoAccion PreparadoParaRevisar(string texto, string preparado, params string[] detalle) => new(texto, detalle, preparado);
    public static ResultadoAccion Fallido(FalloAccion fallo) => new(fallo.QueHaPasado, [], null, fallo);
}

/// <summary>Con qué trabaja una acción en una ejecución.</summary>
/// <param name="UltimoPeriodo">Última vez que el motor la dejó al día (null: nunca).</param>
/// <param name="InicioPeriodo">Comienzo del periodo de su horario en curso.</param>
public sealed record ContextoAccion(
    IBaseDatos Bd, string IdSociedad, Actor Actor, DateTime Ahora, ConfiguracionAccion Configuracion, DateTime? UltimoPeriodo, DateTime InicioPeriodo);

/// <summary>
/// Contrato común de una acción automatizada (plataforma/automatizaciones 2026-12-23 09:40): dice qué tiene pendiente, lo prepara y lo
/// ejecuta según su nivel. Siempre idempotente y por pendientes, nunca «porque es día 1»: ejecutarla dos veces seguidas no repite el
/// trabajo, y tras un tiempo sin ejecutarse hace todo lo que quedó pendiente. La lógica es la del motor de su área, la misma que usa su
/// pantalla. Las acciones reales se definen en un borrador de su propio nodo y se añaden a <see cref="CatalogoAutomatizaciones"/>.
/// </summary>
public interface IAccionAutomatizada
{
    /// <summary>Código fijo (PRUEBA, AVAIBOOK…): es la clave de la agenda y del historial.</summary>
    string Codigo { get; }

    /// <summary>Nombre para el operador; también va en los asuntos de los correos, que no cambian.</summary>
    string Nombre { get; }

    /// <summary>Qué hace, en una frase (tooltip y ventana de configuración).</summary>
    string Descripcion { get; }

    /// <summary>
    /// Si emite o envía algo sin vuelta atrás (facturas, correos, remesas). Solo esas tienen «Preparar y avisar», y pasarlas a
    /// «Automática» pide confirmación (2026-12-23 10:05).
    /// </summary>
    bool EmiteOEnvia(string? parametros);

    /// <summary>Configuración que tiene en una sociedad mientras nadie la cambia.</summary>
    ConfiguracionAccion PorDefecto { get; }

    /// <summary>Lo que tiene pendiente ahora, o null si no hay nada que hacer. No cambia nada.</summary>
    Task<Pendiente?> PendienteAsync(ContextoAccion contexto, CancellationToken cancelacion);

    /// <summary>Deja preparado lo pendiente sin emitir ni enviar nada (nivel «Preparar y avisar»). Solo se llama si <see cref="EmiteOEnvia"/>.</summary>
    Task<ResultadoAccion> PrepararAsync(ContextoAccion contexto, Pendiente pendiente, CancellationToken cancelacion);

    /// <summary>Hace lo pendiente. Con <paramref name="preparado"/>, ejecuta tal cual lo que dejó preparado una ejecución anterior.</summary>
    Task<ResultadoAccion> EjecutarAsync(ContextoAccion contexto, Pendiente? pendiente, string? preparado, CancellationToken cancelacion);
}

/// <summary>Las acciones que conoce el motor. Hoy solo la de prueba; las reales se enganchan desde sus propios nodos.</summary>
public static class CatalogoAutomatizaciones
{
    public static IReadOnlyList<IAccionAutomatizada> Todas { get; } = [new AccionPrueba()];

    public static IAccionAutomatizada? Buscar(IEnumerable<IAccionAutomatizada> acciones, string codigo) =>
        acciones.FirstOrDefault(a => string.Equals(a.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Comportamiento de la acción de prueba, que se elige en su ventana de configuración.</summary>
public enum ModoPrueba
{
    /// <summary>Anota una línea en el historial y nada más.</summary>
    Anotar,
    /// <summary>Falla a propósito, para ver el aviso en Inicio, el historial y el correo de fallo.</summary>
    Fallar,
    /// <summary>Se comporta como una acción que envía algo (un envío simulado): permite «Preparar y avisar».</summary>
    SimularEnvio,
}

/// <summary>
/// Acción de prueba (plataforma/automatizaciones): anota una línea en el historial y no toca ningún otro dato; sirve para comprobar
/// que el agente despierta, que no repite el trabajo, que recupera lo pendiente y que avisa. Tiene pendiente una anotación por cada
/// periodo de su horario que no se ha anotado: si la tarea de Windows estuvo parada, la siguiente ejecución lo recoge todo en una
/// sola anotación. Con «Fallar a propósito» falla, y con «Simular un envío» se comporta como una acción que envía (sin enviar nada).
/// </summary>
public sealed class AccionPrueba : IAccionAutomatizada
{
    public const string CodigoPrueba = "PRUEBA";

    public string Codigo => CodigoPrueba;
    public string Nombre => "Acción de prueba";
    public string Descripcion => "Anota una línea en el historial. No toca ningún dato: sirve para comprobar que el agente despierta y avisa.";
    public ConfiguracionAccion PorDefecto { get; } = new(NivelAutomatizacion.Apagada, Horario.CadaLatido, false);

    public static ModoPrueba Modo(string? parametros) =>
        Enum.TryParse<ModoPrueba>(parametros, true, out var m) ? m : ModoPrueba.Anotar;

    public static string TextoModo(ModoPrueba m) => m switch
    {
        ModoPrueba.Fallar => "Fallar a propósito",
        ModoPrueba.SimularEnvio => "Simular un envío",
        _ => "Anotar en el historial",
    };

    public bool EmiteOEnvia(string? parametros) => Modo(parametros) == ModoPrueba.SimularEnvio;

    public Task<Pendiente?> PendienteAsync(ContextoAccion c, CancellationToken cancelacion)
    {
        if (c.UltimoPeriodo is DateTime u && u >= c.InicioPeriodo) return Task.FromResult<Pendiente?>(null);
        var periodos = Periodos(c);
        var resumen = periodos <= 1 ? "1 anotación" : $"{periodos} anotaciones atrasadas, desde el {c.UltimoPeriodo:dd/MM HH:mm}";
        return Task.FromResult<Pendiente?>(new Pendiente(resumen, [], periodos));
    }

    /// <summary>Periodos de su horario sin anotar, contando el actual (como mucho 999).</summary>
    private static int Periodos(ContextoAccion c)
    {
        if (c.UltimoPeriodo is not DateTime u) return 1;
        var n = 0;
        for (var p = c.InicioPeriodo; p > u && n < 999; p = c.Configuracion.Horario.InicioPeriodo(p.AddTicks(-1))) n++;
        return Math.Max(1, n);
    }

    public Task<ResultadoAccion> PrepararAsync(ContextoAccion c, Pendiente pendiente, CancellationToken cancelacion) =>
        Task.FromResult(ResultadoAccion.PreparadoParaRevisar("1 envío simulado preparado, sin enviar", $"simulado:{c.Ahora:yyyyMMddHHmmss}",
            "Envío de prueba: al ejecutarlo no sale nada del programa"));

    public Task<ResultadoAccion> EjecutarAsync(ContextoAccion c, Pendiente? pendiente, string? preparado, CancellationToken cancelacion)
    {
        var modo = Modo(c.Configuracion.Parametros);
        if (modo == ModoPrueba.Fallar)
            return Task.FromResult(ResultadoAccion.Fallido(new FalloAccion(
                "La acción de prueba ha fallado a propósito.",
                "Está configurada en «Fallar a propósito», para comprobar el aviso en Inicio, el historial y el correo de fallo.",
                "Vuelve a ponerla en «Anotar en el historial» con «Configurar…». El aviso desaparece en cuanto vuelve a ejecutarse bien.")));
        if (preparado is not null || modo == ModoPrueba.SimularEnvio)
            return Task.FromResult(ResultadoAccion.Hecho("Envío simulado hecho (no ha salido nada del programa)"));
        var n = pendiente?.Cantidad ?? 1;
        return Task.FromResult(ResultadoAccion.Hecho(n <= 1 ? "Anotación de prueba escrita" : $"Anotación de prueba escrita: recoge {n} latidos atrasados"));
    }
}
