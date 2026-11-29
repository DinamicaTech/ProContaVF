using ProConta.Datos.Persistencia;

namespace ProConta.Mantenimiento.Atajos;

/// <summary>
/// Teclas personalizadas de los atajos de teclado (plataforma/atajos-de-teclado 2026-11-29 10:30), tabla AtajosTeclado: solo las operativas
/// cuya tecla difiere de la de por defecto del catálogo, con la Tecla vacía si se le quitó. Comunes a todos los operadores, sin sociedad.
/// </summary>
public sealed class RepositorioAtajosTeclado(IBaseDatos bd) : IAlmacenAtajos
{
    /// <summary>Longitudes de la tabla.</summary>
    public const int LongitudId = 100, LongitudTecla = 40;

    /// <summary>Las teclas guardadas: id de operativa → tecla (vacía = sin tecla).</summary>
    public Task<IReadOnlyDictionary<string, string>> LeerAsync(CancellationToken cancelacion = default) =>
        bd.EjecutarAsync<IReadOnlyDictionary<string, string>>(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT IdOperativa, Tecla FROM AtajosTeclado", f => (Id: f.Texto("IdOperativa") ?? "", Tecla: f.Texto("Tecla") ?? ""));
            return filas.Where(f => f.Id.Length > 0).ToDictionary(f => f.Id, f => f.Tecla.Trim(), StringComparer.Ordinal);
        }, cancelacion);

    /// <summary>Sustituye todas las teclas guardadas por <paramref name="diferencias"/> (las que difieren de la de por defecto), en una transacción.</summary>
    public Task GuardarAsync(IReadOnlyDictionary<string, string> diferencias, CancellationToken cancelacion = default)
    {
        foreach (var (id, tecla) in diferencias)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > LongitudId) throw new ArgumentException($"El id de operativa «{id}» no es válido (máximo {LongitudId} caracteres).", nameof(diferencias));
            if (tecla.Length > LongitudTecla) throw new ArgumentException($"La tecla «{tecla}» de {id} es demasiado larga (máximo {LongitudTecla} caracteres).", nameof(diferencias));
        }
        return bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM AtajosTeclado");
            foreach (var (id, tecla) in diferencias)
                // Sin tecla se guarda como nulo (la tecla vacía): no depende de si la columna admite texto de longitud cero.
                await s.EjecutarAsync("INSERT INTO AtajosTeclado (IdOperativa, Tecla) VALUES (?, ?)", id, tecla.Length == 0 ? null : tecla);
            return true;
        }, cancelacion);
    }
}
