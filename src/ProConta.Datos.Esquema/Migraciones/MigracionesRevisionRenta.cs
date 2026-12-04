using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>
/// Revisión anual IPC/IRAV de la renta en la factura programada (facturacion/contratos 2026-12-04 19:12, facturacion/programadas
/// 2026-12-04 19:12).
/// </summary>
public static partial class MigracionesRevisionRenta
{
    /// <summary>
    /// Índice, próxima revisión y forma de aviso de cada programada; marca «Revisa» de cada línea; las revisiones (una por
    /// programada y anualidad, con sus líneas), los índices consultados al INE y la plantilla del aviso de cada empresa. Rellena
    /// la próxima revisión de las programadas migradas del ERP desde su nota «Revisión del IPC (ERP, Referencia1): MMNOMBREDD».
    /// </summary>
    public static Migracion RevisionRenta { get; } = new(
        "20261204_1930_REVISION_RENTA_IPC_IRAV", 261204193,
        "Revisión anual IPC/IRAV de la renta: índice, próxima revisión y aviso en la programada, revisiones, índices del INE y plantilla del aviso.",
        "facturacion/contratos",
        new AnadirColumna("FacturasProgramadas", "IndiceRevision", "TEXT(4)"),
        new AnadirColumna("FacturasProgramadas", "FechaProximaRevision", "DATETIME"),
        new AnadirColumnaObligatoria("FacturasProgramadas", "AvisoRevision", "TEXT(10)", "'CORREO'"),
        // Un YESNO nuevo de Access nace a No en las filas que ya hay (nunca es NULL): las líneas existentes se marcan a mano, una sola vez.
        new PasoPersonalizado(
            "Añadir LineasFacturasProgramadas.RevisaIndice obligatoria, marcada en todas las líneas que ya existen",
            "ALTER TABLE [LineasFacturasProgramadas] ADD COLUMN [RevisaIndice] YESNO DEFAULT True; UPDATE [LineasFacturasProgramadas] SET [RevisaIndice] = True; " +
            "ALTER TABLE [LineasFacturasProgramadas] ALTER COLUMN [RevisaIndice] YESNO NOT NULL DEFAULT True",
            (_, e) => Task.FromResult(e.ExisteColumna("LineasFacturasProgramadas", "RevisaIndice")),
            async (s, _) =>
            {
                await s.EjecutarAsync("ALTER TABLE [LineasFacturasProgramadas] ADD COLUMN [RevisaIndice] YESNO DEFAULT True");
                await s.EjecutarAsync("UPDATE [LineasFacturasProgramadas] SET [RevisaIndice] = True");
                await s.EjecutarAsync("ALTER TABLE [LineasFacturasProgramadas] ALTER COLUMN [RevisaIndice] YESNO NOT NULL DEFAULT True");
            }),
        new CrearTabla("RevisionesRenta",
            "CREATE TABLE RevisionesRenta (IdRevisionRenta COUNTER CONSTRAINT PK_RevisionesRenta PRIMARY KEY, " +
            "IdFacturaProgramada LONG NOT NULL CONSTRAINT FK_RevisionesRenta_Programada REFERENCES FacturasProgramadas (IdFacturaProgramada), " +
            "FechaRevision DATETIME NOT NULL, FechaEfecto DATETIME NOT NULL, Indice TEXT(4) NOT NULL, MesIndice DATETIME, Porcentaje CURRENCY, PorcentajeManual YESNO NOT NULL, " +
            "Estado TEXT(12) NOT NULL, FormaAviso TEXT(10) NOT NULL, FechaAviso DATETIME, MedioAviso TEXT(60), IdMensajeCorreo LONG, IdFacturaAplicada LONG, FechaAplicacion DATETIME, " +
            "Historial MEMO, FechaAlta DATETIME NOT NULL, Operador TEXT(30), Version LONG NOT NULL)"),
        new CrearIndice("RevisionesRenta", "UX_RevisionesRenta_ProgramadaFecha",
            "CREATE UNIQUE INDEX UX_RevisionesRenta_ProgramadaFecha ON RevisionesRenta (IdFacturaProgramada, FechaRevision)"),
        new CrearIndice("RevisionesRenta", "IX_RevisionesRenta_Estado", "CREATE INDEX IX_RevisionesRenta_Estado ON RevisionesRenta (Estado)"),
        new CrearIndice("RevisionesRenta", "IX_RevisionesRenta_Factura", "CREATE INDEX IX_RevisionesRenta_Factura ON RevisionesRenta (IdFacturaAplicada)"),
        new CrearTabla("RevisionesRentaLineas",
            "CREATE TABLE RevisionesRentaLineas (IdRevisionRenta LONG NOT NULL CONSTRAINT FK_RevisionesRentaLineas_Revision REFERENCES RevisionesRenta (IdRevisionRenta) ON DELETE CASCADE, " +
            "NumeroLinea SHORT NOT NULL, Concepto TEXT(255), Revisa YESNO NOT NULL, PrecioAnterior CURRENCY NOT NULL, PrecioNuevo CURRENCY NOT NULL, " +
            "CONSTRAINT PK_RevisionesRentaLineas PRIMARY KEY (IdRevisionRenta, NumeroLinea))"),
        new CrearTabla("IndicesRevisionRenta",
            "CREATE TABLE IndicesRevisionRenta (Indice TEXT(4) NOT NULL, Mes DATETIME NOT NULL, Porcentaje CURRENCY NOT NULL, Serie TEXT(20), FechaConsulta DATETIME NOT NULL, " +
            "CONSTRAINT PK_IndicesRevisionRenta PRIMARY KEY (Indice, Mes))"),
        new CrearTabla("PlantillasAvisoRevision",
            "CREATE TABLE PlantillasAvisoRevision (IdSociedad TEXT(3) NOT NULL CONSTRAINT PK_PlantillasAvisoRevision PRIMARY KEY, Asunto TEXT(255) NOT NULL, Cuerpo MEMO NOT NULL, " +
            "TextoCorto MEMO NOT NULL, FechaModificacion DATETIME, OperadorModificacion TEXT(30))"),
        new PasoPersonalizado(
            "Rellenar FacturasProgramadas.FechaProximaRevision desde la nota del ERP «Revisión del IPC (ERP, Referencia1): MMNOMBREDD»",
            "UPDATE FacturasProgramadas SET FechaProximaRevision = <día 1 del próximo mes MM> WHERE FechaProximaRevision IS NULL AND NotasInternas con Referencia1",
            async (s, e) => e.ExisteColumna("FacturasProgramadas", "FechaProximaRevision") && (await PendientesAsync(s)).Count == 0,
            async (s, _) =>
            {
                var hoy = DateTime.Today;
                foreach (var (id, mes) in await PendientesAsync(s))
                    await s.EjecutarAsync("UPDATE FacturasProgramadas SET FechaProximaRevision = ? WHERE IdFacturaProgramada = ? AND FechaProximaRevision IS NULL",
                        ProximoDiaUno(mes, hoy), id);
            }))
    {
        Descripciones =
        [
            new("FacturasProgramadas", "IndiceRevision", "Índice con que se revisa la renta cada año: «IPC» (locales y pisos con contrato anterior al 26/05/2023), «IRAV» (pisos con contrato desde esa fecha) o vacío, sin revisión."),
            new("FacturasProgramadas", "FechaProximaRevision", "Día 1 del mes de la próxima revisión anual de la renta (un año desde la firma). Al aplicar o aplazar un año la revisión pasa al año siguiente. Vacío: sin revisión."),
            new("FacturasProgramadas", "AvisoRevision", "Cómo se avisa al inquilino de la revisión: «CORREO» (correo con la plantilla «Aviso de revisión de renta») o «MANO» (WhatsApp, carta…: el programa da un texto corto para copiar)."),
            new("LineasFacturasProgramadas", "RevisaIndice", "Si la línea se actualiza con el índice en la revisión anual (marcada por defecto). Los suplidos nunca se revisan."),
            new("RevisionesRenta", null, "Revisiones anuales IPC/IRAV de la renta: una por programada y anualidad (FechaRevision), con su porcentaje, su aviso al inquilino y la factura en la que se aplicó."),
            new("RevisionesRenta", "IdRevisionRenta", "Identificador de la revisión."),
            new("RevisionesRenta", "IdFacturaProgramada", "Programada cuya renta se revisa (FacturasProgramadas)."),
            new("RevisionesRenta", "FechaRevision", "Anualidad: el día 1 del mes de revisión de la programada cuando se preparó. Con la programada, identifica la revisión (no se repite)."),
            new("RevisionesRenta", "FechaEfecto", "Día 1 del mes desde el que rige la nueva renta: la primera factura cuyo periodo empieza en esa fecha o después la lleva. «Aplazar un mes» la mueve."),
            new("RevisionesRenta", "Indice", "Índice aplicado: IPC (variación anual del índice general) o IRAV, del INE."),
            new("RevisionesRenta", "MesIndice", "Día 1 del mes al que corresponde el índice publicado por el INE que se aplica. Vacío si el porcentaje se escribió a mano sin índice."),
            new("RevisionesRenta", "Porcentaje", "Incremento en tanto por cien (negativo, baja la renta). Vacío mientras no se conoce el índice."),
            new("RevisionesRenta", "PorcentajeManual", "Marcado si el porcentaje lo ha escrito el operador («Modificar incremento»): ya no se actualiza con el último índice del INE."),
            new("RevisionesRenta", "Estado", "POR_AVISAR (preparada), AVISADA, APLICADA (la nueva renta ya está en la programada) o APLAZADA (no se aplica esta anualidad)."),
            new("RevisionesRenta", "FormaAviso", "Cómo se avisa al inquilino, copiado de la programada al prepararla: CORREO o MANO."),
            new("RevisionesRenta", "FechaAviso", "Fecha y hora en que se avisó al inquilino (correo enviado o aviso a mano anotado). Vacío: sin aviso anotado; la revisión se aplica igual."),
            new("RevisionesRenta", "MedioAviso", "Cómo se avisó: «Correo» o lo que anote el operador (WhatsApp, carta…)."),
            new("RevisionesRenta", "IdMensajeCorreo", "Correo del aviso (MensajesCorreo), si se envió por correo."),
            new("RevisionesRenta", "IdFacturaAplicada", "Factura en cuya generación se aplicó la nueva renta (Facturas)."),
            new("RevisionesRenta", "FechaAplicacion", "Fecha y hora en que se aplicó la nueva renta a la programada."),
            new("RevisionesRenta", "Historial", "Lo que ha pasado con la revisión (preparada, avisada, aplicada, aplazada, modificada), una línea por hecho con fecha y operador."),
            new("RevisionesRenta", "FechaAlta", "Fecha y hora en que se preparó la revisión."),
            new("RevisionesRenta", "Operador", "Operador del último cambio (o «sistema» si la preparó el programa al abrirse)."),
            new("RevisionesRenta", "Version", "Versión de la fila para la concurrencia optimista."),
            new("RevisionesRentaLineas", null, "Precio de cada línea de la programada antes y después de una revisión IPC/IRAV, con la marca de si se revisa en esa revisión."),
            new("RevisionesRentaLineas", "IdRevisionRenta", "Revisión a la que pertenece (RevisionesRenta)."),
            new("RevisionesRentaLineas", "NumeroLinea", "Número de la línea en la programada (LineasFacturasProgramadas.NumeroLinea)."),
            new("RevisionesRentaLineas", "Concepto", "Nombre de la línea cuando se preparó o aplicó la revisión, para el historial."),
            new("RevisionesRentaLineas", "Revisa", "Si la línea se actualiza en esta revisión (se puede desmarcar solo para esta vez)."),
            new("RevisionesRentaLineas", "PrecioAnterior", "Precio unitario sin IVA antes de la revisión."),
            new("RevisionesRentaLineas", "PrecioNuevo", "Precio unitario sin IVA después: anterior × (1 + porcentaje/100), redondeado al céntimo (igual al anterior si no se revisa)."),
            new("IndicesRevisionRenta", null, "Índices de revisión de rentas consultados al INE (IPC general, variación anual; IRAV) o escritos a mano, uno por índice y mes."),
            new("IndicesRevisionRenta", "Indice", "IPC o IRAV."),
            new("IndicesRevisionRenta", "Mes", "Día 1 del mes al que corresponde el dato."),
            new("IndicesRevisionRenta", "Porcentaje", "Variación anual en tanto por cien publicada por el INE."),
            new("IndicesRevisionRenta", "Serie", "Serie del INE de la que viene el dato (IPC290750, IRAV1) o «MANO» si se escribió a mano."),
            new("IndicesRevisionRenta", "FechaConsulta", "Fecha y hora de la última consulta que devolvió el dato."),
            new("PlantillasAvisoRevision", null, "Plantilla del aviso de revisión de renta de cada empresa (Parámetros y tablas › Facturación › «Aviso de revisión de renta»); sin fila, la del programa."),
            new("PlantillasAvisoRevision", "IdSociedad", "Empresa (Sociedades.IdSociedad)."),
            new("PlantillasAvisoRevision", "Asunto", "Asunto del correo, con marcadores como %INMUEBLE%."),
            new("PlantillasAvisoRevision", "Cuerpo", "Texto del correo, con los marcadores %CLIENTE%, %INMUEBLE%, %INDICE%, %MESINDICE%, %PORCENTAJE%, %RENTAACTUAL%, %RENTANUEVA%, %FECHAEFECTO% y %EMPRESA%."),
            new("PlantillasAvisoRevision", "TextoCorto", "Texto corto para avisar a mano (WhatsApp, SMS…), con los mismos marcadores."),
            new("PlantillasAvisoRevision", "FechaModificacion", "Fecha y hora del último cambio."),
            new("PlantillasAvisoRevision", "OperadorModificacion", "Operador del último cambio."),
        ],
    };

    [GeneratedRegex(@"Referencia1\):\s*(\d{2})", RegexOptions.CultureInvariant)]
    private static partial Regex NotaReferencia1();

    /// <summary>Mes (1 a 12) de la revisión que guarda la nota del ERP, o null si la nota no lo trae.</summary>
    public static int? MesDeNota(string? notas) =>
        notas is not null && NotaReferencia1().Match(notas) is { Success: true } m && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var mes) && mes is >= 1 and <= 12
            ? mes : null;

    /// <summary>El día 1 de la próxima vez que llega el mes <paramref name="mes"/> desde <paramref name="hoy"/> (hoy incluido si es día 1 de ese mes).</summary>
    public static DateTime ProximoDiaUno(int mes, DateTime hoy)
    {
        var este = new DateTime(hoy.Year, mes, 1);
        return este >= hoy.Date ? este : este.AddYears(1);
    }

    private static async Task<IReadOnlyList<(int Id, int Mes)>> PendientesAsync(ISesionDatos s)
    {
        if (!s.LeerEsquema().ExisteColumna("FacturasProgramadas", "FechaProximaRevision")) return [];
        var filas = await s.ConsultarAsync("SELECT IdFacturaProgramada, NotasInternas FROM FacturasProgramadas WHERE FechaProximaRevision IS NULL AND NotasInternas IS NOT NULL",
            f => (Id: f.Entero("IdFacturaProgramada"), Notas: f.Texto("NotasInternas")));
        return filas.Where(f => MesDeNota(f.Notas) is not null).Select(f => (f.Id, MesDeNota(f.Notas)!.Value)).ToList();
    }
}
