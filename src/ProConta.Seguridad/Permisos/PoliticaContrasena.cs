using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Seguridad.Permisos;

/// <summary>Una regla de la política, con si la contraseña escrita la cumple (la ventana la enseña con ✓ o ✗).</summary>
public sealed record ReglaContrasena(string Texto, bool Cumple);

/// <summary>
/// Política de contraseñas de los operadores (seguridad/permisos/politica-contrasenas 2026-11-30): parámetros de Configuración general ›
/// Acceso (Configuracion.ContrasenaObligatoria, ContrasenaLongitudMinima y ContrasenaTiposCaracter). Por defecto no exige nada, como el
/// criterio anterior (seguridad/permisos 2026-11-14 20:06). Los tipos de carácter son mayúsculas, minúsculas, números y símbolos (cualquier
/// otro carácter, espacio incluido); se cuentan los distintos que aparecen.
/// </summary>
public sealed record PoliticaContrasena(bool Obligatoria, int LongitudMinima, int TiposCaracter)
{
    public const int LongitudMaxima = 64;

    /// <summary>Sin requisitos: la contraseña es opcional y cualquiera vale.</summary>
    public static PoliticaContrasena Libre { get; } = new(false, 0, 0);

    /// <summary>Exige algo: obligatoria, longitud o tipos.</summary>
    public bool ExigeAlgo => Obligatoria || LongitudMinima > 0 || TiposCaracter > 0;

    /// <summary>
    /// Reglas que se aplican a <paramref name="contrasena"/>. Vacía, sin ser obligatoria, cumple todo (es «sin contraseña»): la longitud y
    /// los tipos se exigen a las contraseñas que se ponen.
    /// </summary>
    public IReadOnlyList<ReglaContrasena> Evaluar(string? contrasena)
    {
        var texto = contrasena ?? "";
        var vacia = texto.Length == 0;
        var reglas = new List<ReglaContrasena>();
        if (Obligatoria) reglas.Add(new("Hay que poner una contraseña", !vacia));
        if (LongitudMinima > 0) reglas.Add(new($"Al menos {LongitudMinima} caracteres", (vacia && !Obligatoria) || texto.Length >= LongitudMinima));
        if (TiposCaracter > 0)
            reglas.Add(new($"Al menos {TiposCaracter} {(TiposCaracter == 1 ? "tipo" : "tipos")} de carácter de estos: mayúsculas, minúsculas, números y símbolos",
                (vacia && !Obligatoria) || Tipos(texto) >= TiposCaracter));
        return reglas;
    }

    public bool Cumple(string? contrasena) => Evaluar(contrasena).All(r => r.Cumple);

    /// <summary>Error explicado si no la cumple (dice qué falta); null si la cumple.</summary>
    public Error? Validar(string? contrasena)
    {
        var faltan = Evaluar(contrasena).Where(r => !r.Cumple).Select(r => r.Texto.ToLowerInvariant()).ToList();
        return faltan.Count == 0 ? null : new Error("Seguridad.ContrasenaNoCumple", "La contraseña no cumple la política de contraseñas.", null,
            $"Falta: {string.Join("; ", faltan)}.",
            "Escribe otra que cumpla todas las reglas. Las fija un administrador en Configuración › Parámetros y tablas › General › Acceso.");
    }

    /// <summary>Tipos de carácter distintos: mayúsculas, minúsculas, números y símbolos.</summary>
    public static int Tipos(string texto) =>
        (texto.Any(char.IsUpper) ? 1 : 0) + (texto.Any(char.IsLower) ? 1 : 0) + (texto.Any(char.IsDigit) ? 1 : 0) +
        (texto.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);

    /// <summary>Política guardada en Configuración general; sin fila, la libre. Los valores fuera de rango se ajustan.</summary>
    public static async Task<PoliticaContrasena> LeerAsync(ISesionDatos s)
    {
        var p = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 ContrasenaObligatoria, ContrasenaLongitudMinima, ContrasenaTiposCaracter FROM Configuracion ORDER BY IdConfiguracion",
            f => new PoliticaContrasena(f.Logico("ContrasenaObligatoria"), f.EnteroNulo("ContrasenaLongitudMinima") ?? 0, f.EnteroNulo("ContrasenaTiposCaracter") ?? 0));
        return p is null ? Libre : p with { LongitudMinima = Math.Clamp(p.LongitudMinima, 0, LongitudMaxima), TiposCaracter = Math.Clamp(p.TiposCaracter, 0, 4) };
    }
}
