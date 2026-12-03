using ProConta.Nucleo.Resultados;

namespace ProConta.Datos.Persistencia;

/// <summary>
/// Convierte una excepción capturada en un <see cref="Error"/> explicado para el operador (regla «Mensajes de error» de
/// global-rules; usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida): el mensaje, la causa y «qué hacer» los da
/// quien la captura, con las palabras del operador, y el texto de la excepción va siempre al detalle técnico, nunca al mensaje.
/// Si la excepción es de la BD (<see cref="ExcepcionDatos"/>), su error ya traducido (qué dato falla y qué hacer) manda.
/// </summary>
public static class ErrorDeExcepcion
{
    /// <summary>
    /// Error para enseñar con el aviso común. <paramref name="mensaje"/> dice qué no se ha podido hacer; <paramref name="causa"/>,
    /// por qué suele pasar; <paramref name="accionCorrectora"/>, el paso concreto para resolverlo.
    /// </summary>
    public static Error Explicar(Exception ex, string codigo, string mensaje, string causa, string accionCorrectora, string? registroAfectado = null)
    {
        if (ex is ExcepcionDatos d)
        {
            var e = d.Error;
            var causaDatos = string.IsNullOrWhiteSpace(e.Causa) ? e.Mensaje : $"{e.Mensaje} {e.Causa}";
            return new Error(e.Codigo, mensaje, registroAfectado ?? e.RegistroAfectado, causaDatos,
                string.IsNullOrWhiteSpace(e.AccionCorrectora) ? accionCorrectora : e.AccionCorrectora, e.DetalleTecnico ?? Tecnico(ex));
        }
        return new Error(codigo, mensaje, registroAfectado, causa, accionCorrectora, Tecnico(ex));
    }

    /// <summary>
    /// Texto de una línea para una barra de estado o una lista de incidencias: el del error de la BD si lo es; si no, el
    /// mensaje, la causa y «qué hacer» dados (el texto técnico queda fuera).
    /// </summary>
    public static string Texto(Exception ex, string mensaje, string causa, string accionCorrectora) =>
        Explicar(ex, "Excepcion", mensaje, causa, accionCorrectora).TextoOperador();

    /// <summary>Texto técnico de la excepción (tipo y mensaje, también de la interna) para el detalle copiable.</summary>
    public static string Tecnico(Exception ex)
    {
        var texto = $"{ex.GetType().Name}: {ex.Message}"; // texto técnico: va al detalle copiable
        if (ex.InnerException is { } interna) texto += $" → {interna.GetType().Name}: {interna.Message}"; // texto técnico: va al detalle copiable
        return texto;
    }
}
