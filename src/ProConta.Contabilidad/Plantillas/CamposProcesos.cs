using System.Collections.Concurrent;

namespace ProConta.Contabilidad.Plantillas;

/// <summary>
/// Campos que da cada proceso a las fórmulas de su plantilla de sistema (contabilidad/plantillas-asiento/mantenimiento 2026-12-04 19:31). Cada
/// proceso vive en su proyecto (nóminas, Norma 43, compras), que contabilidad no ve: los registra la aplicación al arrancar con
/// <see cref="Registrar"/>, y el comprobador de plantillas dice entonces qué nombre de una fórmula no da el proceso. De un proceso sin registrar
/// no se comprueban los nombres.
/// </summary>
public static class CamposProcesos
{
    private static readonly ConcurrentDictionary<string, IReadOnlySet<string>> _campos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Los campos de cada registro del proceso (además de Clave y Fecha, que pone el motor de plantillas).</summary>
    public static void Registrar(string claveProceso, IEnumerable<string> campos) =>
        _campos[claveProceso] = new HashSet<string>(campos.Where(c => !string.IsNullOrWhiteSpace(c)).Concat(["Clave", "Fecha"]), StringComparer.OrdinalIgnoreCase);

    /// <summary>Los campos registrados del proceso, o null si no está registrado.</summary>
    public static IReadOnlySet<string>? De(string? claveProceso) =>
        claveProceso is not null && _campos.TryGetValue(claveProceso, out var c) ? c : null;
}
