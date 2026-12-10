using ProConta.Nucleo.Contexto;

namespace ProConta.Contabilidad.Asientos;

/// <summary>
/// Aviso de las subcuentas que ha tocado un guardado de asientos (contabilidad/asientos 2026-12-10, para la numeración automática de
/// facturas de contabilidad/mayor): el motor anota las cuentas de cada asiento que graba y, al confirmar la transacción de la operación
/// (un asiento manual, varios, una corrección o uno o varios lotes enteros), lanza <see cref="AlGuardar"/> una sola vez con todas ellas.
/// Si la operación falla no avisa. Una operación dentro de otra solo avisa al terminar la de fuera.
/// </summary>
public static class CuentasTocadas
{
    private sealed class Recolector
    {
        public readonly Dictionary<ContextoSociedadEjercicio, HashSet<string>> Cuentas = [];
    }

    private static readonly AsyncLocal<Recolector?> Actual = new();

    /// <summary>Después de guardar: el ejercicio y las subcuentas tocadas en él. Corre en el hilo que guardó: que no tarde.</summary>
    public static event Action<ContextoSociedadEjercicio, IReadOnlyCollection<string>>? AlGuardar;

    internal static void Anotar(ContextoSociedadEjercicio contexto, IEnumerable<string> cuentas)
    {
        if (Actual.Value is not { } r) return;
        if (!r.Cuentas.TryGetValue(contexto, out var set)) r.Cuentas[contexto] = set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in cuentas) if (!string.IsNullOrWhiteSpace(c)) set.Add(c.Trim());
    }

    internal static async Task<T> RecogerAsync<T>(Func<Task<T>> operacion, Func<T, bool> correcta)
    {
        if (Actual.Value is not null || AlGuardar is null) return await operacion();
        var r = new Recolector();
        Actual.Value = r;
        T resultado;
        try { resultado = await operacion(); }
        finally { Actual.Value = null; }
        if (correcta(resultado))
            foreach (var (contexto, cuentas) in r.Cuentas)
                try { AlGuardar?.Invoke(contexto, cuentas); }
                catch { /* Un aviso que falla nunca deshace ni estropea lo guardado. */ }
        return resultado;
    }
}
