namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Cierre mensual guiado (contabilidad/procesos/cierre-mensual, 2026-12-26).</summary>
public static class MigracionesCierreMensual
{
    /// <summary>Meses marcados como revisados y puntos de la lista dados por buenos a mano con su nota.</summary>
    /// <remarks>Sin relación con Sociedades: Access no admite más índices en esa tabla (como Tareas).</remarks>
    public static Migracion CierreMensual { get; } = new(
        "20261226_1200_CIERRE_MENSUAL", 261226120,
        "Cierre mensual guiado: meses revisados con su operador y fecha, y puntos de la lista dados por buenos con una nota.",
        "contabilidad/procesos/cierre-mensual",
        new CrearTabla("CierresMensuales",
            "CREATE TABLE CierresMensuales (IdCierreMensual COUNTER CONSTRAINT PK_CierresMensuales PRIMARY KEY, IdSociedad TEXT(10) NOT NULL, " +
            "Ejercicio SHORT NOT NULL, Mes SHORT NOT NULL, FechaRevision DATETIME NOT NULL, OperadorRevision TEXT(30))"),
        new CrearIndice("CierresMensuales", "UX_CierresMensuales_Mes",
            "CREATE UNIQUE INDEX UX_CierresMensuales_Mes ON CierresMensuales (IdSociedad, Ejercicio, Mes)"),
        new CrearTabla("CierresMensualesPuntos",
            "CREATE TABLE CierresMensualesPuntos (IdCierreMensualPunto COUNTER CONSTRAINT PK_CierresMensualesPuntos PRIMARY KEY, IdSociedad TEXT(10) NOT NULL, " +
            "Ejercicio SHORT NOT NULL, Mes SHORT NOT NULL, Punto TEXT(20) NOT NULL, Nota TEXT(200) NOT NULL, Operador TEXT(30), FechaHora DATETIME NOT NULL)"),
        new CrearIndice("CierresMensualesPuntos", "UX_CierresMensualesPuntos_Punto",
            "CREATE UNIQUE INDEX UX_CierresMensualesPuntos_Punto ON CierresMensualesPuntos (IdSociedad, Ejercicio, Mes, Punto)"))
    {
        Descripciones =
        [
            new("CierresMensuales", null, "Meses marcados como revisados en Contabilidad › Cierre mensual. Quitar la marca borra la fila."),
            new("CierresMensuales", "IdCierreMensual", "Identificador de la revisión."),
            new("CierresMensuales", "IdSociedad", "Sociedad del mes (sin relación: Sociedades está en el máximo de Access)."),
            new("CierresMensuales", "Ejercicio", "Año del ejercicio."),
            new("CierresMensuales", "Mes", "Mes revisado, de 1 a 12."),
            new("CierresMensuales", "FechaRevision", "Fecha y hora en que se marcó como revisado: los asientos del mes grabados después lo dejan «Cambiado tras revisar»."),
            new("CierresMensuales", "OperadorRevision", "Operador que lo marcó como revisado."),
            new("CierresMensualesPuntos", null, "Puntos de la lista del cierre mensual dados por buenos a mano en un mes, con la nota que lo explica."),
            new("CierresMensualesPuntos", "IdCierreMensualPunto", "Identificador de la nota."),
            new("CierresMensualesPuntos", "IdSociedad", "Sociedad del mes (sin relación: Sociedades está en el máximo de Access)."),
            new("CierresMensualesPuntos", "Ejercicio", "Año del ejercicio."),
            new("CierresMensualesPuntos", "Mes", "Mes en que vale la nota, de 1 a 12: no vale para otros meses."),
            new("CierresMensualesPuntos", "Punto", "Clave del punto de la lista (por ejemplo «mov»: movimientos bancarios con asiento)."),
            new("CierresMensualesPuntos", "Nota", "Por qué se da por bueno sin estar hecho."),
            new("CierresMensualesPuntos", "Operador", "Operador que lo dio por bueno."),
            new("CierresMensualesPuntos", "FechaHora", "Fecha y hora en que se dio por bueno."),
        ],
    };
}
