namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Dónde funciona la tecla de una operativa (plataforma/atajos-de-teclado 2026-11-29 10:30). Decide los choques: ver <see cref="ReglaAtajos"/>.
/// </summary>
public enum AmbitoAtajo
{
    /// <summary>En cualquier pantalla (Guardar, Cerrar la pestaña…).</summary>
    Global,
    /// <summary>Común a las pantallas: una sola tecla que cada pantalla que la admite ejecuta a su manera (Actualizar, Ir a la búsqueda…).</summary>
    Comun,
    /// <summary>En cualquier tabla con el foco (Exportar a Excel, mover la columna).</summary>
    Tabla,
    /// <summary>En el campo con lupa que tiene el foco (abrir el buscador, vaciar).</summary>
    Campo,
    /// <summary>En una pantalla concreta (<see cref="Operativa.Pantalla"/>).</summary>
    Pantalla,
    /// <summary>Teclas de Windows y de edición: se listan para saber que existen, pero no se cambian.</summary>
    Fija
}

/// <summary>
/// Una operativa que el operador ejecuta a mano y que puede tener tecla (plataforma/atajos-de-teclado). Cada módulo publica las suyas al
/// arrancar en el <see cref="CatalogoAtajos"/>; las pantallas la enlazan con su comando mediante <see cref="Atajo"/> y los menús, botones
/// y tooltips muestran su tecla con <see cref="TeclaExtension"/>.
/// </summary>
/// <param name="Id">Id único «Pantalla o área.Operativa» (por ejemplo «LineasN43.BuscarPorImporte»). Es la clave de la tabla AtajosTeclado.</param>
/// <param name="Texto">Nombre corto, el del menú («Buscar por importe…»).</param>
/// <param name="Descripcion">Qué hace, para el tooltip y la ayuda de teclado.</param>
/// <param name="Ambito">Dónde funciona.</param>
/// <param name="Condicion">Cuándo se puede ejecutar («Una o varias filas», «Con cambios»… o «—» si siempre).</param>
/// <param name="TeclaPorDefecto">Tecla del catálogo en texto español canónico («Ctrl+Mayús+F4»); vacía si no tiene.</param>
public sealed record Operativa(string Id, string Texto, string Descripcion, AmbitoAtajo Ambito, string Condicion, string TeclaPorDefecto)
{
    /// <summary>Nombre de la pantalla para el ámbito <see cref="AmbitoAtajo.Pantalla"/> («Diario», «Líneas N43»).</summary>
    public string? Pantalla { get; init; }

    /// <summary>Dónde está la pantalla en el menú («Contabilidad › Diario»), para el subtítulo del grupo.</summary>
    public string? Ruta { get; init; }

    /// <summary>Dónde sale la operativa en la interfaz (menú contextual, botón…).</summary>
    public string Donde { get; init; } = "—";

    /// <summary>Tecla que tenía antes en el programa, si cambió con el catálogo inicial (solo informativo en la ficha).</summary>
    public string? Antes { get; init; }

    public bool EsFija => Ambito == AmbitoAtajo.Fija;

    /// <summary>Clave del ámbito para los choques: «global», «comun», «tabla», «campo», «fija» o «p:» y el nombre de la pantalla.</summary>
    public string ClaveAmbito => Ambito switch
    {
        AmbitoAtajo.Global => "global",
        AmbitoAtajo.Comun => "comun",
        AmbitoAtajo.Tabla => "tabla",
        AmbitoAtajo.Campo => "campo",
        AmbitoAtajo.Fija => "fija",
        _ => "p:" + Pantalla
    };

    /// <summary>Nombre del grupo en la pantalla de atajos y en la ayuda de teclado.</summary>
    public string NombreAmbito => Ambito switch
    {
        AmbitoAtajo.Global => "Global",
        AmbitoAtajo.Comun => "Común a las pantallas",
        AmbitoAtajo.Tabla => "Todas las tablas",
        AmbitoAtajo.Campo => "Campos con lupa",
        AmbitoAtajo.Fija => "Windows y edición",
        _ => Pantalla ?? "Pantalla"
    };

    /// <summary>Explicación del grupo.</summary>
    public string DescripcionAmbito => Ambito switch
    {
        AmbitoAtajo.Global => "Funcionan en cualquier pantalla",
        AmbitoAtajo.Comun => "Cada pantalla que la admite la ejecuta a su manera",
        AmbitoAtajo.Tabla => "En cualquier tabla con el foco",
        AmbitoAtajo.Campo => "En el campo que tiene el foco",
        AmbitoAtajo.Fija => "No se cambian: las usa Windows o el control que tiene el foco",
        _ => Ruta ?? Pantalla ?? ""
    };

    /// <summary>Condición en palabras para la ficha («Siempre» si no tiene).</summary>
    public string CondicionTexto => Condicion is "—" or "" ? "Siempre" : Condicion;
}
