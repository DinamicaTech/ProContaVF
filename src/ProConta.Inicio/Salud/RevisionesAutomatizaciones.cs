using ProConta.Automatizaciones;

namespace ProConta.Inicio.Salud;

/// <summary>Lo que la salud necesita de las automatizaciones de una sociedad.</summary>
/// <param name="Activas">Nombres de las acciones de la sociedad que no están apagadas.</param>
/// <param name="Atencion">Fallos vivos y trabajo preparado que espera revisión, con el nombre de su acción.</param>
public sealed record SaludAutomatizaciones(IReadOnlyList<string> Activas, EstadoAutomatizaciones Estado, IReadOnlyList<(string Accion, LineaHistorial Linea)> Atencion);

/// <summary>
/// Avisos de las automatizaciones (plataforma/automatizaciones 2026-12-23 10:05): lo que ha fallado, lo preparado que espera la revisión del
/// operador y el agente en pausa, parado o atrasado. Lo que ha ido bien no sale: para eso están el correo de resumen y el historial. El
/// atraso se mira por el último latido guardado en la BD, así que se ve igual en los dos puestos; solo cuenta si hay alguna acción activa.
/// </summary>
public sealed class RevisionAutomatizaciones : IRevisionSalud
{
    private static readonly DestinoSalud Pantalla = new(PantallaSalud.Automatizaciones, "Configuración › Automatizaciones");

    public string Clave => "automatizaciones";
    public string Nombre => "Automatizaciones al día";
    public string Nodo => "plataforma/automatizaciones";

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c) =>
        Evaluar(await fuente.AutomatizacionesAsync(ctx.IdSociedad, c), DateTime.Now);

    public static HallazgosSalud Evaluar(SaludAutomatizaciones? s, DateTime ahora)
    {
        if (s is null) return HallazgosSalud.Nada;
        var elementos = new List<ElementoSalud>();
        var e = s.Estado;
        if (s.Activas.Count > 0 && e.Pausada)
            elementos.Add(new ElementoSalud("automatizaciones-pausa", TipoSalud.Aviso, GravedadSalud.Atencion, "Automatizaciones en pausa",
                $"Desde el {e.PausadaDesde:dd/MM HH:mm}{(e.PausadaPor is { Length: > 0 } p ? $" ({p})" : "")}: el agente despierta pero no ejecuta ninguna acción, aunque estén activas.",
                null, Pantalla, "plataforma/automatizaciones", "Alguien ha pulsado «Pausar todo» en Configuración › Automatizaciones y hay acciones activas.",
                "Pulsa «Reanudar» en Configuración › Automatizaciones: el agente hará en su siguiente latido todo lo que haya quedado pendiente."));
        else if (s.Activas.Count > 0 && e.Atrasado(ahora))
            elementos.Add(new ElementoSalud("automatizaciones-atraso", TipoSalud.Aviso, GravedadSalud.Atencion,
                e.UltimoLatido is DateTime u ? $"El agente de automatizaciones no despierta desde el {u:dd/MM HH:mm}" : "El agente de automatizaciones no ha despertado nunca",
                $"Hay {(s.Activas.Count == 1 ? "una acción activa" : $"{s.Activas.Count} acciones activas")} ({string.Join(", ", s.Activas)}), pero Windows no despierta al agente: " +
                (e.UltimoLatido is null ? "falta crear la tarea de Windows en el equipo principal." : "el equipo puede estar apagado o sin sesión iniciada, o la tarea de Windows se ha borrado o desactivado.") +
                " No se pierde nada: en cuanto despierte hará todo lo pendiente.",
                null, Pantalla, "plataforma/automatizaciones",
                $"Hay acciones activas y el último latido del agente es de hace más de {(int)EstadoAutomatizaciones.MargenAtraso.TotalMinutes} minutos (Windows lo despierta cada {(int)Horario.Latido.TotalMinutes}).",
                "En el equipo principal, abre Configuración › Automatizaciones: dice si la tarea de Windows existe y, si falta o está mal, la crea con «Crear la tarea de Windows». " +
                "Si el equipo se reinició, basta con iniciar sesión."));
        foreach (var (accion, l) in s.Atencion)
        {
            if (l.Resultado == ResultadoAutomatizacion.Fallo && l.Fallo is { } f)
                elementos.Add(new ElementoSalud($"automatizacion-fallo-{l.CodigoAccion}", TipoSalud.Aviso, GravedadSalud.Grave,
                    $"Automatización fallida: {accion} ({(l.UltimoIntento ?? l.Inicio):dd/MM HH:mm})",
                    f.QueHaPasado + (l.Intentos > 1 ? $" Lleva {l.Intentos} intentos." : "") + $" {f.PorQue}",
                    null, Pantalla, "plataforma/automatizaciones", "La última ejecución de esta automatización ha fallado.",
                    $"{f.QueHacer} El aviso desaparece cuando la acción vuelve a ejecutarse bien.") { Cantidad = l.Intentos });
            else if (l.EsperaRevision)
                elementos.Add(new ElementoSalud($"automatizacion-preparado-{l.CodigoAccion}", TipoSalud.Tarea, GravedadSalud.Atencion,
                    $"{accion}: {l.Texto}, espera tu revisión desde el {l.Inicio:dd/MM HH:mm}",
                    "Todavía no se ha emitido ni enviado nada." + (l.Detalle.Count > 0 ? " " + string.Join(" · ", l.Detalle.Take(3)) + (l.Detalle.Count > 3 ? "…" : "") : ""),
                    null, Pantalla, "plataforma/automatizaciones", "La acción está en «Preparar y avisar» y ha dejado trabajo preparado que espera tu revisión.",
                    "En Configuración › Automatizaciones, doble clic en su línea del historial: «Ejecutar» lo hace tal cual y «Descartar» lo deja para la próxima vez.")
                { Cantidad = Math.Max(1, l.Detalle.Count) });
        }
        return new HallazgosSalud(elementos, [], [], []);
    }
}
