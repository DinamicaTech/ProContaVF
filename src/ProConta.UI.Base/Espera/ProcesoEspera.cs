using System.Diagnostics;

namespace ProConta.UI.Base.Espera;

/// <summary>
/// Un proceso largo declarado por quien lo hace (usabilidad/splash-screen, fase 2): lleva el título, el contador
/// («Factura 3 de 10 · F-2026-0143») y el paso de ahora («Esperando respuesta de la AEAT») que enseña el aviso de espera.
/// Se crea con <see cref="VigilanteEsperas.Proceso"/> y se cierra con <c>using</c>. Se puede actualizar desde cualquier hilo.
/// </summary>
public sealed class ProcesoEspera : IDisposable
{
    private readonly VigilanteEsperas? _vigilante;
    private volatile Estado _estado;
    private int _terminado;

    private sealed record Estado(string Titulo, int Hechos, string? Elemento, string? Paso);

    internal ProcesoEspera(VigilanteEsperas? vigilante, string titulo, int? total, string? unidad, string? anotacion)
    {
        _vigilante = vigilante;
        _total = total;
        Unidad = string.IsNullOrWhiteSpace(unidad) ? null : unidad.Trim();
        Anotacion = string.IsNullOrWhiteSpace(anotacion) ? titulo : anotacion;
        Inicio = DateTime.Now;
        Marca = Stopwatch.GetTimestamp();
        _estado = new Estado(titulo, 0, null, null);
    }

    internal DateTime Inicio { get; }
    internal long Marca { get; }
    private volatile object? _total;
    internal int? Total => _total as int?;
    internal string? Unidad { get; }
    internal string Anotacion { get; }
    /// <summary>Diálogos modales abiertos al empezar: si luego se abre otro encima, el aviso se esconde mientras dure.</summary>
    internal int Modales { get; init; }

    private long _modalDesde;
    private TimeSpan _enModal;
    internal void EmpiezaModal() => _modalDesde = Stopwatch.GetTimestamp();
    internal void AcabaModal() { if (_modalDesde != 0) _enModal += Stopwatch.GetElapsedTime(_modalDesde); _modalDesde = 0; }
    /// <summary>Tiempo con un diálogo abierto encima (no cuenta en el registro de esperas).</summary>
    internal TimeSpan TiempoEnModal => _enModal + (_modalDesde != 0 ? Stopwatch.GetElapsedTime(_modalDesde) : TimeSpan.Zero);

    /// <summary>Va por el elemento <paramref name="numero"/> (de 1 a Total), con su nombre («F-2026-0143»); borra el paso anterior.</summary>
    public void Elemento(int numero, string? nombre = null) => _estado = _estado with { Hechos = Math.Max(0, numero), Elemento = Limpio(nombre), Paso = null };

    /// <summary>El paso de ahora dentro del elemento o del proceso («Esperando respuesta de la AEAT»); null lo quita.</summary>
    public void Paso(string? paso) => _estado = _estado with { Paso = Limpio(paso) };

    /// <summary>Empieza a contar otra vez con otro total (p. ej. de preparar a enviar los correos).</summary>
    public void Contar(int? total) { _total = total; _estado = _estado with { Hechos = 0, Elemento = null }; }

    /// <summary>Cambia el título (p. ej. «Validando la factura F-2026-0151» cuando ya se sabe el número).</summary>
    public void Titulo(string titulo) { if (!string.IsNullOrWhiteSpace(titulo)) _estado = _estado with { Titulo = titulo.Trim() }; }

    /// <summary>Lo que enseña el aviso: título; «Factura 3 de 10 · F-2026-0143» (o el paso si no hay contador); el paso; y el progreso.</summary>
    internal TextoEspera Texto()
    {
        var e = _estado;
        string? contador = null;
        if (Total is > 0 && e.Hechos > 0)
            contador = $"{Unidad ?? "Paso"} {Math.Min(e.Hechos, Total.Value)} de {Total}" + (e.Elemento is { } n ? $" · {n}" : "");
        else if (e.Elemento is { } solo) contador = solo;
        double? progreso = Total is > 0 ? Math.Clamp((e.Hechos - 0.5) / Total.Value, 0, 1) : null;
        if (contador is null) return new TextoEspera(e.Titulo, e.Paso ?? "Un momento, por favor", null, progreso);
        return new TextoEspera(e.Titulo, contador, e.Paso, progreso);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _terminado, 1) == 0) _vigilante?.Terminar(this);
    }

    private static string? Limpio(string? t)
    {
        if (string.IsNullOrWhiteSpace(t)) return null;
        t = t.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return t.Length > 90 ? t[..90] + "…" : t;
    }
}
