using System.Globalization;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using ProConta.Nucleo.Identificacion;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Un viajero del parte de viajeros de Avaibook (facturacion/reservas 2026-12-14 09:38). Son datos personales: solo se usan para
/// completar la identificación del titular en la ficha de su huésped y contar menores; no se guardan ni salen en informes.
/// </summary>
public sealed record ViajeroAvaibook(string? Nombre, string? PrimerApellido, string? SegundoApellido, DateTime? Nacimiento,
    string? DocumentoEspanol, string? DocumentoExtranjero, string? Pais, string? Municipio, string? CodigoPostal)
{
    public string NombreCompleto => string.Join(' ', new[] { Nombre, PrimerApellido, SegundoApellido }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));

    /// <summary>Edad en años cumplidos en una fecha (la de entrada de la reserva), o null sin fecha de nacimiento.</summary>
    public int? EdadEn(DateTime fecha)
    {
        if (Nacimiento is not DateTime n) return null;
        var edad = fecha.Year - n.Year;
        if (fecha.Date < n.Date.AddYears(edad)) edad--;
        return edad;
    }

    /// <summary>La identificación del viajero para su ficha, o null si no trae ninguna utilizable.</summary>
    public IdentificacionViajero? Identificacion() => ParteViajerosAvaibook.Identificar(this);
}

/// <summary>
/// Identificación que se escribe en la ficha del huésped: el documento, su clase (la de Terceros.TipoIdentificacion: NIF, NIE o
/// PASAPORTE) y el país del parte (ISO 3166 alfa-3, como lo da Avaibook; Terceros guarda hasta 3 caracteres).
/// </summary>
public sealed record IdentificacionViajero(string Documento, string Tipo, string? Pais)
{
    /// <summary>Un DNI o NIE español válido, que va como NIF; el resto va como documento extranjero (IDOtro en VeriFactu).</summary>
    public bool EsNifEspanol => Tipo is "NIF" or "NIE";
}

/// <summary>Una reserva del parte de viajeros, con todos los viajeros registrados en ella.</summary>
public sealed record ReservaViajerosAvaibook(string IdAvaibook, DateTime Entrada, DateTime Salida, IReadOnlyList<ViajeroAvaibook> Viajeros)
{
    /// <summary>
    /// Viajeros menores de <paramref name="edad"/> años el día de entrada (impuesto turístico: exentos los menores de 17). Los que
    /// no traen fecha de nacimiento no cuentan.
    /// </summary>
    public int Menores(int edad = 17) => Viajeros.Count(v => v.EdadEn(Entrada) is int e && e < edad);
}

/// <summary>
/// Lector del parte de viajeros que se descarga de Avaibook («Exportar viajeros» en la pantalla de reservas, hoja «Mossos»): una
/// fila por viajero con el localizador de Avaibook de su reserva, entrada, salida, nombre, apellidos, fecha de nacimiento
/// (aaaammdd), documento español o extranjero, país (alfa-3), municipio y código postal (facturacion/reservas 2026-12-14 09:38).
/// </summary>
public static class ParteViajerosAvaibook
{
    /// <summary>Columnas que identifican el fichero: con todas ellas en la primera fila, es un parte de viajeros.</summary>
    public static readonly IReadOnlyList<string> ColumnasObligatorias =
        ["Id", "Entrada", "Salida", "Nombre", "1º apellido", "Fecha nacimiento", "Documento español", "Documento extranjero", "País"];

    /// <summary>¿Es la cabecera de un parte de viajeros? (sin distinguir mayúsculas ni espacios de más).</summary>
    public static bool EsParte(IReadOnlyList<string?> cabecera)
    {
        var nombres = cabecera.Select(Clave).ToHashSet();
        return ColumnasObligatorias.All(c => nombres.Contains(Clave(c)));
    }

    /// <summary>Lee el parte de un .xlsx (la primera hoja).</summary>
    public static IReadOnlyList<ReservaViajerosAvaibook> LeerExcel(string ruta)
    {
        using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return LeerExcel(flujo);
    }

    /// <summary>Lee el parte de un .xlsx (la primera hoja). Lanza <see cref="FormatException"/> si no es un parte de viajeros.</summary>
    public static IReadOnlyList<ReservaViajerosAvaibook> LeerExcel(Stream flujo) => Leer(LectorXlsx.PrimeraHoja(flujo));

    /// <summary>Lee el parte de sus filas (la primera, la cabecera). Lanza <see cref="FormatException"/> si no es un parte de viajeros.</summary>
    public static IReadOnlyList<ReservaViajerosAvaibook> Leer(IReadOnlyList<IReadOnlyList<string?>> filas)
    {
        if (filas.Count == 0 || !EsParte(filas[0]))
            throw new FormatException("El fichero no es el parte de viajeros de Avaibook: le faltan las columnas " +
                string.Join(", ", ColumnasObligatorias.Where(c => filas.Count == 0 || !filas[0].Select(Clave).Contains(Clave(c)))) + ".");
        var indice = filas[0].Select((c, i) => (Clave: Clave(c), i)).GroupBy(x => x.Clave).ToDictionary(g => g.Key, g => g.First().i);
        string? Celda(IReadOnlyList<string?> fila, string columna) =>
            indice.TryGetValue(Clave(columna), out var i) && i < fila.Count && !string.IsNullOrWhiteSpace(fila[i]) ? fila[i]!.Trim() : null;

        var reservas = new List<ReservaViajerosAvaibook>();
        var porId = new Dictionary<string, (DateTime Entrada, DateTime Salida, List<ViajeroAvaibook> Viajeros)>(StringComparer.OrdinalIgnoreCase);
        var orden = new List<string>();
        foreach (var fila in filas.Skip(1))
        {
            var id = Celda(fila, "Id");
            if (id is null || Fecha(Celda(fila, "Entrada")) is not DateTime entrada || Fecha(Celda(fila, "Salida")) is not DateTime salida) continue;
            if (!porId.TryGetValue(id, out var r))
            {
                r = (entrada, salida, []);
                porId[id] = r;
                orden.Add(id);
            }
            r.Viajeros.Add(new ViajeroAvaibook(Celda(fila, "Nombre"), Celda(fila, "1º apellido"), Celda(fila, "2º apellido"), Nacimiento(Celda(fila, "Fecha nacimiento")),
                Celda(fila, "Documento español"), Celda(fila, "Documento extranjero"), Celda(fila, "País")?.ToUpperInvariant(), Celda(fila, "Municipio"), Celda(fila, "Código postal")));
        }
        foreach (var id in orden)
        {
            var (entrada, salida, viajeros) = porId[id];
            reservas.Add(new ReservaViajerosAvaibook(id, entrada, salida, viajeros));
        }
        return reservas;
    }

    /// <summary>
    /// Identificación del viajero: un DNI o NIE español válido va como NIF (o NIE); si no, el documento extranjero (o el español que no
    /// es un NIF válido, si el país no es España) va como pasaporte con su país. Un documento español que no valida y sin país
    /// extranjero no sirve (sería un NIF mal escrito).
    /// </summary>
    public static IdentificacionViajero? Identificar(ViajeroAvaibook v)
    {
        var pais = string.IsNullOrWhiteSpace(v.Pais) ? null : v.Pais.Trim().ToUpperInvariant();
        var espanol = Limpiar(v.DocumentoEspanol);
        if (espanol is not null && Nif.EsValido(espanol))
        {
            var nif = Nif.Normalizar(espanol);
            return new IdentificacionViajero(nif, nif[0] is 'X' or 'Y' or 'Z' ? "NIE" : "NIF", pais ?? "ESP");
        }
        var extranjero = Limpiar(v.DocumentoExtranjero);
        if (extranjero is not null) return new IdentificacionViajero(extranjero, "PASAPORTE", pais);
        if (espanol is not null && pais is not null && pais is not "ESP" and not "ES" and not "724") return new IdentificacionViajero(espanol, "PASAPORTE", pais);
        return null;
    }

    private static string? Limpiar(string? documento)
    {
        var d = new string((documento ?? "").Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.').ToArray()).ToUpperInvariant();
        return d.Length == 0 ? null : d.Length <= 25 ? d : d[..25];
    }

    private static DateTime? Fecha(string? texto) =>
        DateTime.TryParseExact(texto, ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f.Date
        : double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var serie) && serie is > 20000 and < 80000 ? DateTime.FromOADate(serie).Date
        : null;

    /// <summary>Fecha de nacimiento en aaaammdd (como la da Avaibook) o como fecha.</summary>
    private static DateTime? Nacimiento(string? texto) =>
        texto is { Length: 8 } t && t.All(char.IsAsciiDigit) && DateTime.TryParseExact(t, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f
        : Fecha(texto);

    private static string Clave(string? columna) => string.Join(' ', (columna ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}

/// <summary>Lectura mínima de un .xlsx (la primera hoja, como texto) con OpenXml, sin dependencias nuevas.</summary>
internal static class LectorXlsx
{
    public static IReadOnlyList<IReadOnlyList<string?>> PrimeraHoja(Stream flujo)
    {
        using var doc = SpreadsheetDocument.Open(flujo, false);
        var libro = doc.WorkbookPart ?? throw new FormatException("El fichero no es un libro de Excel (.xlsx).");
        var hoja = libro.Workbook.Sheets?.Elements<Sheet>().FirstOrDefault() ?? throw new FormatException("El libro de Excel no tiene hojas.");
        var parte = (WorksheetPart)libro.GetPartById(hoja.Id!);
        var compartidas = libro.SharedStringTablePart?.SharedStringTable.Elements<SharedStringItem>().Select(i => i.InnerText).ToList() ?? [];
        var filas = new List<IReadOnlyList<string?>>();
        foreach (var fila in parte.Worksheet.Descendants<Row>())
        {
            var celdas = new List<string?>();
            foreach (var c in fila.Elements<Cell>())
            {
                var columna = Columna(c.CellReference?.Value);
                while (columna >= 0 && celdas.Count < columna) celdas.Add(null);
                celdas.Add(Valor(c, compartidas));
            }
            filas.Add(celdas);
        }
        return filas;
    }

    private static string? Valor(Cell c, IReadOnlyList<string> compartidas)
    {
        if (c.DataType?.Value == CellValues.InlineString) return c.InlineString?.InnerText;
        var texto = c.CellValue?.InnerText;
        if (texto is null) return null;
        if (c.DataType?.Value == CellValues.SharedString)
            return int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i < compartidas.Count ? compartidas[i] : null;
        return texto;
    }

    /// <summary>Índice de columna (0 para A) de una referencia como «C12»; -1 sin referencia.</summary>
    private static int Columna(string? referencia)
    {
        if (string.IsNullOrEmpty(referencia)) return -1;
        var n = 0;
        foreach (var ch in referencia)
        {
            if (!char.IsAsciiLetter(ch)) break;
            n = n * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return n - 1;
    }
}
