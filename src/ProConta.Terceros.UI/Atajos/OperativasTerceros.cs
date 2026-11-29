using ProConta.UI.Base.Atajos;

namespace ProConta.Terceros.UI.Atajos;

/// <summary>Operativas de Terceros en el catálogo de atajos (plataforma/atajos-de-teclado 2026-11-29 10:30).</summary>
public static class OperativasTerceros
{
    public const string BuscarTercero = "Terceros.BuscarTercero";

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        new(BuscarTercero, "Buscar un tercero", "Abre el buscador de terceros para ir a otra ficha sin cerrar la que tienes", AmbitoAtajo.Pantalla, "—", "F3")
            { Pantalla = "Terceros", Ruta = "Datos maestros › Terceros", Donde = "Cabecera de Terceros", Antes = "sin tecla" },
    ];
}
