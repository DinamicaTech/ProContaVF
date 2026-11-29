using ProConta.UI.Base.Atajos;

namespace ProConta.App;

/// <summary>
/// Operativas de la pestaña «Importar ContaSol» (implantacion/importador-contasol 2026-11-29), publicadas sin tecla en el catálogo de atajos
/// (plataforma/atajos-de-teclado): el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
/// </summary>
internal static class OperativasImportarContaSol
{
    public const string Simular = "ImportarContaSol.Simular";
    public const string Importar = "ImportarContaSol.Importar";
    public const string VerIncidencias = "ImportarContaSol.VerIncidencias";
    public const string AbrirCarpeta = "ImportarContaSol.AbrirCarpeta";
    public const string CambiarUbicacion = "ImportarContaSol.CambiarUbicacion";
    public const string VolverALeer = "ImportarContaSol.VolverALeer";
    public const string Cancelar = "ImportarContaSol.Cancelar";

    private const string Pantalla = "Importar ContaSol";
    private const string Ruta = "Configuración › Importar ContaSol";

    public static IReadOnlyList<Operativa> Todas { get; } =
    [
        new(Simular, "Simular", "Lee y comprueba los ejercicios seleccionados sin escribir nada en ProContaVF, y enseña sus incidencias", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Menú contextual" },
        new(Importar, "Importar", "Graba en ProContaVF los ejercicios seleccionados, en orden de ejercicio; los ya importados se sustituyen sin duplicar", AmbitoAtajo.Pantalla, "Lo seleccionado", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Menú contextual" },
        new(VerIncidencias, "Ver incidencias", "Enseña las incidencias de la última importación del ejercicio seleccionado", AmbitoAtajo.Pantalla, "Una fila", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Menú contextual" },
        new(AbrirCarpeta, "Abrir la carpeta de la BD", "Abre en el Explorador la carpeta de ContaSol con la BD del ejercicio seleccionado", AmbitoAtajo.Pantalla, "Una fila", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Menú contextual" },
        new(CambiarUbicacion, "Cambiar ubicación…", "Elige otro contasol.exe; la nueva ubicación se guarda en la BD para las próximas veces", AmbitoAtajo.Pantalla, "—", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Botón de la pantalla" },
        new(VolverALeer, "Volver a leer", "Vuelve a leer las empresas y las BD de ContaSol, por ejemplo después de crear un ejercicio en ContaSol", AmbitoAtajo.Pantalla, "—", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Botón de la pantalla" },
        new(Cancelar, "Cancelar", "Detiene la importación al acabar el paso en curso; lo grabado se conserva y la siguiente importación sigue sin duplicar", AmbitoAtajo.Pantalla, "Importando", "") { Pantalla = Pantalla, Ruta = Ruta, Donde = "Botón de la pantalla" },
    ];
}
