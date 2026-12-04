using ProConta.Datos.Persistencia;

namespace ProConta.Mantenimiento.AccesosRapidos;

/// <summary>Dónde se guardan los accesos rápidos de cada operador (la tabla AccesosRapidos; en las pruebas, memoria).</summary>
public interface IAlmacenAccesosRapidos
{
    /// <summary>Las opciones que el operador tiene como acceso rápido, en su orden de la cabecera.</summary>
    Task<IReadOnlyList<string>> LeerAsync(int idOperador, CancellationToken cancelacion = default);

    /// <summary>Sustituye los accesos rápidos del operador por estos, en este orden.</summary>
    Task GuardarAsync(int idOperador, IReadOnlyList<string> opciones, CancellationToken cancelacion = default);
}

/// <summary>
/// Accesos rápidos de cada operador (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45), tabla AccesosRapidos: las opciones del
/// menú lateral que ha marcado, por su título, con su posición en la cabecera. Por operador y sin sociedad.
/// </summary>
public sealed class RepositorioAccesosRapidos(IBaseDatos bd) : IAlmacenAccesosRapidos
{
    /// <summary>Longitud de IdOpcion.</summary>
    public const int LongitudOpcion = 100;

    /// <summary>Las opciones del operador, por su orden.</summary>
    public Task<IReadOnlyList<string>> LeerAsync(int idOperador, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync<IReadOnlyList<string>>(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT IdOpcion, Orden FROM AccesosRapidos WHERE IdOperador = ? ORDER BY Orden, IdOpcion",
                f => f.Texto("IdOpcion") ?? "", idOperador);
            return filas.Where(o => o.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        }, cancelacion);

    /// <summary>Sustituye los accesos del operador por <paramref name="opciones"/>, numerados desde 1, en una transacción.</summary>
    public Task GuardarAsync(int idOperador, IReadOnlyList<string> opciones, CancellationToken cancelacion = default)
    {
        foreach (var o in opciones)
            if (string.IsNullOrWhiteSpace(o) || o.Length > LongitudOpcion)
                throw new ArgumentException($"La opción «{o}» no es válida para un acceso rápido (máximo {LongitudOpcion} caracteres).", nameof(opciones));
        var unicas = opciones.Distinct(StringComparer.Ordinal).ToList();
        return bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM AccesosRapidos WHERE IdOperador = ?", idOperador);
            for (var i = 0; i < unicas.Count; i++)
                await s.EjecutarAsync("INSERT INTO AccesosRapidos (IdOperador, IdOpcion, Orden) VALUES (?, ?, ?)", idOperador, unicas[i], i + 1);
            return true;
        }, cancelacion);
    }
}
