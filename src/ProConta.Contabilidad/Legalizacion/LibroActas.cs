using System.Globalization;
using System.IO;
using ProConta.Documentos;

namespace ProConta.Contabilidad.Legalizacion;

/// <summary>
/// Un acta del gestor documental (tipo <c>ACTA</c>) tal como la usa el libro de actas: su fecha (la de la junta), su título, el fichero que va
/// en el libro (la versión «Firmada» si la tiene) y si ese fichero está firmado y existe.
/// </summary>
/// <param name="PorClasificar">Sigue en la bandeja «Por clasificar»: no entra en el libro hasta archivarla.</param>
/// <param name="Firmada">El fichero elegido es el firmado: una versión «Firmada», o el PDF subido a mano (ya es el definitivo).</param>
/// <param name="Existe">El fichero está en disco.</param>
/// <param name="Paginas">Páginas del PDF; null si no se han contado o no se puede leer.</param>
public sealed record ActaDocumento(int IdDocumento, string Titulo, DateTime? Fecha, bool PorClasificar, string Ruta, bool Firmada, bool Existe, int? Paginas = null);

/// <summary>
/// Una fila de la tabla «Libro de actas» de la pantalla de legalización: las que entran, numeradas en el orden del libro, y las que se quedan
/// fuera, con el motivo (contabilidad/procesos/libro-de-actas 2026-12-13 19:30).
/// </summary>
/// <param name="Numero">Número de orden en el libro; null si no entra.</param>
/// <param name="Estado">«Entra», «Sin firma», «Falta el fichero», «Por clasificar», «Sin fecha» u «Otro ejercicio».</param>
/// <param name="Motivo">Por qué está así, en una frase.</param>
public sealed record FilaActaLibro(ActaDocumento Acta, int? Numero, string Estado, string Motivo)
{
    public bool Entra => Numero is not null;
}

/// <summary>
/// El libro de actas de la junta de un ejercicio (contabilidad/procesos/libro-de-actas): las actas archivadas con fecha de junta dentro del
/// ejercicio, en orden de fecha, y las que no entran por estar sin fecha o por clasificar, para avisar.
/// </summary>
public sealed record LibroActas(int Ejercicio, IReadOnlyList<ActaDocumento> Actas, IReadOnlyList<ActaDocumento> SinFecha, IReadOnlyList<ActaDocumento> PorClasificar)
{
    /// <summary>Actas archivadas con fecha del ejercicio anterior o del siguiente: no entran, pero se enseñan por si la fecha está mal puesta.</summary>
    public IReadOnlyList<ActaDocumento> DeEjerciciosVecinos { get; init; } = [];

    /// <summary>Páginas de las actas que entran, si se han podido contar todas; null si no.</summary>
    public int? Paginas => Actas.All(a => a.Paginas is not null) ? Actas.Sum(a => a.Paginas!.Value) : null;

    /// <summary>Las filas de la tabla: primero las que entran, en el orden del libro; después las que se quedan fuera, con el motivo.</summary>
    public IReadOnlyList<FilaActaLibro> Filas
    {
        get
        {
            var n = 0;
            var filas = Actas.Select(a => new FilaActaLibro(a, ++n,
                !a.Existe ? "Falta el fichero" : a.Firmada ? "Entra" : "Sin firma",
                !a.Existe ? $"No encuentro su PDF ({a.Ruta}): sin él no se genera el libro."
                : a.Firmada ? "Entra en el libro con su copia firmada."
                : "Entra como la generó el programa, sin las firmas: adjunta la copia firmada.")).ToList();
            filas.AddRange(PorClasificar.Select(a => new FilaActaLibro(a, null, "Por clasificar", "Está en la bandeja de Documentos: archívala con la fecha de la junta para que entre.")));
            filas.AddRange(SinFecha.Select(a => new FilaActaLibro(a, null, "Sin fecha", "No tiene fecha de junta: ponla en Documentos para que entre en el libro de su ejercicio.")));
            filas.AddRange(DeEjerciciosVecinos.Select(a => new FilaActaLibro(a, null, "Otro ejercicio",
                $"Fecha de {a.Fecha!.Value.Year}: va al libro de {a.Fecha.Value.Year}. Si la fecha está mal, corrígela en Documentos.")));
            return filas;
        }
    }

    public IReadOnlyList<ActaDocumento> SinFirmar => Actas.Where(a => !a.Firmada).ToList();
    public IReadOnlyList<ActaDocumento> SinFichero => Actas.Where(a => !a.Existe).ToList();

    /// <summary>Se puede generar el libro: hay alguna acta y todos sus ficheros están en disco.</summary>
    public bool SePuedeGenerar => Actas.Count > 0 && Actas.All(a => a.Existe);
}

/// <summary>
/// Reglas del libro de actas (contabilidad/procesos/libro-de-actas), sin BD: qué actas entran, qué fichero de cada una y las comprobaciones.
/// Marco legal: Instrucción de la DGRN de 12/02/2015 (apartados séptima y octava, Anexo I): un libro por ejercicio con las actas de las juntas
/// celebradas en él, fichero <c>ACTASCON_NNN</c>, presentado con el Diario y el de Inventarios dentro de los cuatro meses siguientes al cierre.
/// </summary>
public static class LibroActasReglas
{
    /// <summary>Nombre oficial del fichero del libro de actas de la junta (tipo «ACTASCON» del Anexo I).</summary>
    public const string Fichero = "ACTASCON_001.pdf";

    /// <summary>Tipo de documento de las actas en el gestor documental.</summary>
    public const string TipoActa = "ACTA";

    /// <summary>
    /// El acta tal como entra en el libro: de sus versiones, la última «Firmada»; si no tiene, la vigente, que cuenta como firmada si el acta se
    /// subió a mano (ya es el PDF definitivo) y como sin firmar si la generó el programa (contabilidad/procesos/libro-de-actas 2026-12-13).
    /// </summary>
    public static ActaDocumento Acta(DocumentoListado d, IReadOnlyList<VersionDocumento> versiones, Func<string, bool> existe)
    {
        var firmada = versiones.Where(v => string.Equals(v.Motivo, ServicioDocumentos.MotivoFirmada, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.NumeroVersion).FirstOrDefault();
        var version = firmada ?? d.Vigente ?? versiones.OrderByDescending(v => v.NumeroVersion).FirstOrDefault();
        var ruta = version?.RutaCompleta ?? "";
        var esFirmada = firmada is not null || string.Equals(d.Origen, OrigenesDocumento.Manual, StringComparison.OrdinalIgnoreCase);
        return new ActaDocumento(d.IdDocumento, d.Titulo, d.FechaDocumento?.Date, d.PorClasificar, ruta, esFirmada, ruta.Length > 0 && existe(ruta));
    }

    /// <summary>
    /// El libro del ejercicio: las actas archivadas con fecha de junta del 1 de enero al 31 de diciembre, por fecha (a igualdad, por orden de
    /// alta); aparte, las archivadas sin fecha y las que siguen por clasificar con fecha del ejercicio o sin fecha.
    /// </summary>
    public static LibroActas Libro(int ejercicio, IEnumerable<ActaDocumento> actas)
    {
        var lista = actas.ToList();
        bool DelEjercicio(ActaDocumento a) => a.Fecha is { } f && f.Year == ejercicio;
        return new LibroActas(ejercicio,
            lista.Where(a => !a.PorClasificar && DelEjercicio(a)).OrderBy(a => a.Fecha).ThenBy(a => a.IdDocumento).ToList(),
            lista.Where(a => !a.PorClasificar && a.Fecha is null).OrderBy(a => a.IdDocumento).ToList(),
            lista.Where(a => a.PorClasificar && (a.Fecha is null || DelEjercicio(a))).OrderBy(a => a.IdDocumento).ToList())
        {
            DeEjerciciosVecinos = lista.Where(a => !a.PorClasificar && a.Fecha is { } f && Math.Abs(f.Year - ejercicio) == 1)
                .OrderBy(a => a.Fecha).ThenBy(a => a.IdDocumento).ToList(),
        };
    }

    private static string Lista(IEnumerable<ActaDocumento> actas, CultureInfo es) =>
        string.Join("; ", actas.Take(6).Select(a => a.Fecha is { } f ? $"«{a.Titulo}» ({f.ToString("dd/MM/yyyy", es)})" : $"«{a.Titulo}»"))
        + (actas.Count() > 6 ? "…" : "");

    /// <summary>Las comprobaciones del libro de actas, que la pantalla enseña junto a las de los otros dos libros.</summary>
    public static IReadOnlyList<ComprobacionLegalizacion> Comprobar(LibroActas libro)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var r = new List<ComprobacionLegalizacion>();
        if (libro.Actas.Count == 0)
            r.Add(new(GravedadLegalizacion.Aviso, $"No hay actas de juntas de {libro.Ejercicio}",
                $"No hay en el gestor documental ningún acta con fecha de {libro.Ejercicio}: el libro de actas no se genera, porque no se legalizan libros en blanco.",
                "La junta ordinaria se celebra cada año: sube su acta firmada en Datos maestros › Documentos, con el tipo «Acta» y la fecha de la junta, y pulsa Actualizar."));
        else
            r.Add(new(GravedadLegalizacion.Correcta,
                libro.Actas.Count == 1 ? "1 acta para el libro de actas" : $"{libro.Actas.Count} actas para el libro de actas",
                $"Por fecha de la junta: {Lista(libro.Actas, es)}."));
        if (libro.SinFichero is { Count: > 0 } sinFichero)
            r.Add(new(GravedadLegalizacion.Error, sinFichero.Count == 1 ? "No encuentro el fichero de un acta" : $"No encuentro el fichero de {sinFichero.Count} actas",
                $"{Lista(sinFichero, es)}: sin ellos no se puede generar el libro de actas ({string.Join("; ", sinFichero.Take(3).Select(a => a.Ruta))}).",
                "Ábrelas en Datos maestros › Documentos y vuelve a adjuntar su PDF con «Nueva versión…», o devuelve el fichero a su carpeta; luego pulsa Actualizar."));
        if (libro.SinFirmar is { Count: > 0 } sinFirmar)
            r.Add(new(GravedadLegalizacion.Aviso, sinFirmar.Count == 1 ? "Un acta va sin la copia firmada" : $"{sinFirmar.Count} actas van sin la copia firmada",
                $"{Lista(sinFirmar, es)}: el libro llevará el acta tal como la generó el programa, sin las firmas del presidente y del secretario.",
                "Adjunta la firmada: la del reparto de dividendos, en Reparto de dividendos con clic derecho sobre el reparto › «Adjuntar el acta firmada…»; la de la junta ordinaria, " +
                "en Fin de ejercicio › Aplicación del resultado › «Adjuntar el acta firmada…»; o suéltala en la bandeja de Datos maestros › Documentos."));
        if (libro.PorClasificar is { Count: > 0 } porClasificar)
            r.Add(new(GravedadLegalizacion.Aviso,
                porClasificar.Count == 1 ? "Un acta sigue por clasificar" : $"{porClasificar.Count} actas siguen por clasificar",
                $"{Lista(porClasificar, es)}: están en la bandeja y no entran en el libro hasta archivarlas.",
                "Archívalas en Datos maestros › Documentos, con la fecha de la junta, y pulsa Actualizar."));
        if (libro.SinFecha is { Count: > 0 } sinFecha)
            r.Add(new(GravedadLegalizacion.Aviso, sinFecha.Count == 1 ? "Un acta no tiene fecha" : $"{sinFecha.Count} actas no tienen fecha",
                $"{Lista(sinFecha, es)}: el libro elige las actas por la fecha de la junta, así que estas no entran en ninguno.",
                "Pon la fecha de la junta en Datos maestros › Documentos (detalle del documento) y pulsa Actualizar."));
        return r;
    }

    /// <summary>
    /// Lee las actas de la sociedad en el gestor documental (archivadas y por clasificar) con sus versiones y monta el libro del ejercicio.
    /// </summary>
    /// <param name="paginas">Cuenta las páginas del PDF de un acta (null si no se puede leer); null, no se cuentan.</param>
    public static async Task<LibroActas> LeerAsync(ServicioDocumentos documentos, string idSociedad, int ejercicio, Func<string, int?>? paginas = null)
    {
        var actas = new List<ActaDocumento>();
        foreach (var estado in new[] { EstadosDocumento.Archivado, EstadosDocumento.PorClasificar })
            foreach (var d in (await documentos.ListarAsync(idSociedad, estado)).Where(d => string.Equals(d.Tipo, TipoActa, StringComparison.OrdinalIgnoreCase)))
            {
                var a = Acta(d, await documentos.VersionesAsync(d.IdDocumento), File.Exists);
                actas.Add(a.Existe && paginas is not null ? a with { Paginas = paginas(a.Ruta) } : a);
            }
        return Libro(ejercicio, actas);
    }

    /// <summary>Título que se propone al añadir un acta a mano desde la pantalla de legalización.</summary>
    public static string TituloPropuesto(DateTime fecha) =>
        $"Acta de la junta general de {fecha.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}";

    /// <summary>Subcarpeta (relativa a la carpeta de documentos de la empresa) donde se guarda un acta: la del año de la junta, como las del reparto.</summary>
    public static string Subcarpeta(DateTime fecha) => Path.Combine(fecha.Year.ToString(CultureInfo.InvariantCulture), "Actas");

    /// <summary>
    /// El resultado de «Generar los libros» en una frase que se queda en pantalla: cuántos de los libros se han generado y, si falta el de actas,
    /// por qué (contabilidad/procesos/libro-de-actas 2026-12-13 19:30).
    /// </summary>
    public static string Resultado(int ejercicio, LibroActas? libro, IReadOnlyCollection<string> ficheros, string carpeta)
    {
        var hayActas = ficheros.Contains(Fichero, StringComparer.OrdinalIgnoreCase);
        var esperados = libro is null ? 2 : 3;
        var texto = $"Generados {ficheros.Count} de {esperados} libros de {ejercicio} en {carpeta}.";
        if (libro is null || hayActas) return texto;
        return texto + (libro.Actas.Count == 0
            ? $" Falta el libro de actas porque no hay actas con fecha de {ejercicio}: añádelas con «Añadir acta…» y vuelve a generar."
            : " Falta el libro de actas porque no encuentro el fichero de alguna acta (mira la tabla «Libro de actas»).");
    }
}
