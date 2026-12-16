namespace ProConta.Terceros.Busqueda;

/// <summary>
/// Lo que una pantalla pide a la ventana común «Buscar tercero» (terceros/pantallas 2026-12-15 22:33): el título, qué terceros se
/// pueden elegir y el texto con el que se abre (<see cref="FiltroTerceros.Texto"/>).
/// </summary>
public sealed record PeticionTercero(string Titulo)
{
    /// <summary>Frase bajo el título que dice para qué se elige; null, no se enseña.</summary>
    public string? Explicacion { get; init; }

    /// <summary>Filtro de partida. Su <see cref="FiltroTerceros.Maximo"/> no se usa: la ventana enseña hasta <see cref="SeleccionTerceros.MaximoFilas"/>.</summary>
    public FiltroTerceros Filtro { get; init; } = new();

    /// <summary>Condición propia de la pantalla (proveedores de la empresa, los que aún no están en el contrato…); null, valen todos.</summary>
    public Func<TerceroEncontrado, bool>? Admite { get; init; }

    /// <summary>Terceros que salen los primeros (por ejemplo, los representantes de la empresa).</summary>
    public IReadOnlySet<int>? Primero { get; init; }

    /// <summary>Cómo se llaman en el recuento, en singular y en plural.</summary>
    public (string Uno, string Varios) Nombre { get; init; } = ("tercero", "terceros");

    /// <summary>Qué hacer si no aparece el que se busca.</summary>
    public string SiNoEsta { get; init; } = "Si es nuevo, dalo de alta en Datos maestros › Terceros.";

    /// <summary>Solo quienes tienen este rol, aunque esté de baja (entonces sale marcado); null, no se mira el rol.</summary>
    public RolBusqueda? Rol { get; init; }

    /// <summary>Petición para elegir entre quienes tienen el rol, también los de baja (las facturas antiguas los necesitan).</summary>
    public static PeticionTercero DeRol(string titulo, RolBusqueda rol, string? texto = null) => new(titulo) { Rol = rol, Filtro = new FiltroTerceros(texto, IncluirInactivos: true) };

    internal bool Vale(TerceroEncontrado t) => (Rol is not { } rol || t.Roles.Any(r => r.Rol == rol)) && (Admite?.Invoke(t) ?? true);

    /// <summary>El tercero está de baja o lo está el rol que se pide.</summary>
    public bool EsBaja(TerceroEncontrado t) => !t.Activo || (Rol is { } rol && !t.Roles.Any(r => r.Rol == rol && r.Activo));
}

/// <summary>Ventana modal de búsqueda rápida con la que todas las pantallas eligen un tercero; null si se cancela.</summary>
public interface ISelectorTerceros
{
    TerceroEncontrado? Elegir(PeticionTercero peticion);
}

/// <summary>Filas que enseña la ventana y el texto de su recuento.</summary>
public sealed record SeleccionTerceros(IReadOnlyList<TerceroEncontrado> Filas, int Total, string Estado)
{
    public const int MaximoFilas = 300;

    /// <summary>Busca lo escrito según la petición: los «primero» delante, los de baja al final y el resto por nombre.</summary>
    public static async Task<SeleccionTerceros> BuscarAsync(IBuscadorTerceros buscador, PeticionTercero p, string? texto, CancellationToken cancelacion = default)
    {
        var r = await buscador.BuscarAsync(p.Filtro with { Texto = texto, Maximo = int.MaxValue }, cancelacion);
        var todos = r.Filas.Where(p.Vale)
            .OrderBy(t => p.Primero?.Contains(t.IdTercero) == true ? 0 : 1).ThenBy(t => p.EsBaja(t) ? 1 : 0).ToList();
        var estado = todos.Count switch
        {
            0 => (string.IsNullOrWhiteSpace(texto) ? $"No hay ningún {p.Nombre.Uno} que elegir. " : $"Ningún {p.Nombre.Uno} coincide con «{texto.Trim()}». Prueba con otra parte del nombre o con el NIF. ") + p.SiNoEsta,
            1 => $"1 {p.Nombre.Uno}",
            > MaximoFilas => $"{todos.Count} {p.Nombre.Varios}; se muestran los {MaximoFilas} primeros: escribe algo más para afinar",
            _ => $"{todos.Count} {p.Nombre.Varios}",
        };
        return new SeleccionTerceros(todos.Take(MaximoFilas).ToList(), todos.Count, estado);
    }
}

public static class RolesEncontrados
{
    /// <summary>Id del rol del tercero (IdCliente, IdProveedor…): el activo si lo hay; null si no tiene ese rol.</summary>
    public static int? IdDelRol(this TerceroEncontrado t, RolBusqueda rol) =>
        t.Roles.Where(r => r.Rol == rol).OrderBy(r => r.Activo ? 0 : 1).ThenBy(r => r.Id).Select(r => (int?)r.Id).FirstOrDefault();
}
