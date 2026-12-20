namespace ProConta.Nucleo.Resultados;

/// <summary>
/// Se ha pedido el valor de un <see cref="Resultado{T}"/> fallido. Lleva sus errores, ya explicados para el operador, para que quien la
/// capture enseñe la causa real (por ejemplo, la cuenta del ejercicio que falta y dónde asignarla) y no un fallo genérico de la BD
/// (contabilidad/procesos/cierre-ejercicio 2026-12-17).
/// </summary>
public sealed class ExcepcionResultado(IReadOnlyList<Error> errores)
    : InvalidOperationException($"No hay valor: la operación falló. {(errores.Count > 0 ? errores[0] : null)}")
{
    /// <summary>Errores del resultado fallido.</summary>
    public IReadOnlyList<Error> Errores { get; } = errores;

    /// <summary>Primer error.</summary>
    public Error Error => Errores[0];
}
