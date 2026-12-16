namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Tareas y recordatorios (tareas 2026-12-15).</summary>
public static class MigracionesTareas
{
    /// <summary>Tareas de la sociedad con su vencimiento, aviso, repetición y vínculo opcional con un activo, un tercero o un contrato.</summary>
    /// <remarks>Sin relación con Sociedades: Access no admite más índices en esa tabla (como ImpuestoTuristicoSemestres).</remarks>
    public static Migracion Tareas { get; } = new(
        "20261215_2300_TAREAS", 261215230,
        "Tareas y recordatorios de la sociedad: vencimiento, antelación de aviso propia, repetición y vínculo opcional con un activo, un tercero, un contrato y un documento.",
        "tareas",
        new CrearTabla("Tareas",
            "CREATE TABLE Tareas (IdTarea COUNTER CONSTRAINT PK_Tareas PRIMARY KEY, IdSociedad TEXT(10) NOT NULL, Titulo TEXT(120) NOT NULL, Notas MEMO, " +
            "Vencimiento DATETIME NOT NULL, VencimientoOriginal DATETIME NOT NULL, DiaCadencia SHORT NOT NULL, DiasAviso LONG NOT NULL, CadaMeses LONG, " +
            "IdActivo LONG CONSTRAINT FK_Tareas_Activo REFERENCES Activos (IdActivo), IdTercero LONG CONSTRAINT FK_Tareas_Tercero REFERENCES Terceros (IdTercero), " +
            "IdContratoAlquiler LONG CONSTRAINT FK_Tareas_Contrato REFERENCES ContratosAlquiler (IdContratoAlquiler), " +
            "IdDocumento LONG CONSTRAINT FK_Tareas_Documento REFERENCES Documentos (IdDocumento), FechaHecha DATETIME, IdTareaAnterior LONG, " +
            "FechaAlta DATETIME NOT NULL, OperadorAlta TEXT(30), FechaModificacion DATETIME, OperadorModificacion TEXT(30), Version LONG NOT NULL)"),
        new CrearIndice("Tareas", "IX_Tareas_Sociedad", "CREATE INDEX IX_Tareas_Sociedad ON Tareas (IdSociedad, Vencimiento)"))
    {
        Descripciones =
        [
            new("Tareas", null, "Tareas y recordatorios de cada sociedad, pendientes y hechas. No son de un ejercicio: un vencimiento puede estar a años vista."),
            new("Tareas", "IdTarea", "Identificador de la tarea."),
            new("Tareas", "IdSociedad", "Sociedad de la tarea (sin relación: Sociedades está en el máximo de Access)."),
            new("Tareas", "Titulo", "Qué hay que hacer: es lo que sale en la lista y en la agenda de Inicio."),
            new("Tareas", "Notas", "Detalle de la tarea."),
            new("Tareas", "Vencimiento", "Fecha en que vence, ya aplazada si se ha aplazado."),
            new("Tareas", "VencimientoOriginal", "Vencimiento que le tocaba por su repetición: aplazar no lo cambia, y de él sale la fecha de la siguiente."),
            new("Tareas", "DiaCadencia", "Día del mes en que se repite (1 a 31); en los meses que no lo tienen, vence el último día."),
            new("Tareas", "DiasAviso", "Días antes del vencimiento en que empieza a salir en la agenda de Inicio."),
            new("Tareas", "CadaMeses", "Cada cuántos meses se repite (12: cada año); vacío: no se repite."),
            new("Tareas", "IdActivo", "Activo al que está vinculada; vacío si no es de un activo. Como mucho tiene uno de los tres vínculos."),
            new("Tareas", "IdTercero", "Tercero al que está vinculada; vacío si no es de un tercero."),
            new("Tareas", "IdContratoAlquiler", "Contrato de alquiler al que está vinculada; vacío si no es de un contrato."),
            new("Tareas", "IdDocumento", "Documento del gestor documental enlazado con la tarea; si se elimina, la tarea se queda sin él."),
            new("Tareas", "FechaHecha", "Día en que se marcó como hecha; vacío: pendiente."),
            new("Tareas", "IdTareaAnterior", "Tarea periódica que creó esta al marcarse como hecha."),
            new("Tareas", "FechaAlta", "Fecha y hora de alta."),
            new("Tareas", "OperadorAlta", "Operador que la dio de alta."),
            new("Tareas", "FechaModificacion", "Fecha y hora del último cambio."),
            new("Tareas", "OperadorModificacion", "Operador del último cambio."),
            new("Tareas", "Version", "Número de cambios: evita que dos operadores se pisen."),
        ],
    };
}
