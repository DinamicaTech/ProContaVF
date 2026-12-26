using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Norma43.Cuaderno43;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;

namespace ProConta.Norma43.Importacion;

/// <summary>Situación de un fichero de la carpeta de bancos frente a lo importado.</summary>
public enum SituacionFicheroN43
{
    /// <summary>Norma 43 válido que aún no está importado (o es el de un lote revertido): se puede importar.</summary>
    Pendiente,
    /// <summary>Trae una cuenta bancaria que no está dada de alta: al importarlo se ofrece el alta.</summary>
    CuentaNueva,
    /// <summary>Ya importado: su contenido es el de un lote vivo.</summary>
    Importado,
    /// <summary>Otro fichero con movimientos que ya están todos importados (una copia o una descarga repetida).</summary>
    Repetido,
    /// <summary>Mezcla movimientos importados con otros nuevos: no se puede importar tal cual.</summary>
    Solape,
    /// <summary>Su cuenta es de otra sociedad.</summary>
    OtraSociedad,
    /// <summary>Parece un Norma 43 pero no se puede leer o no cuadra.</summary>
    Ilegible,
    /// <summary>No es un fichero Norma 43.</summary>
    NoEsN43,
}

/// <summary>Extracto (una cuenta y un periodo) de un fichero de la carpeta.</summary>
/// <remarks>Saldos con signo: a favor del titular en positivo.</remarks>
public sealed record ExtractoFicheroN43(int? IdCuentaBancaria, string Ccc, string? NombreEnFichero, DateTime Desde, DateTime Hasta, decimal SaldoInicial, decimal? SaldoFinal, int Movimientos);

/// <summary>Fichero de la carpeta de bancos con su situación.</summary>
public sealed record FicheroCarpetaN43(
    string Ruta, string RutaRelativa, DateTime Modificado, SituacionFicheroN43 Situacion, string Detalle, IReadOnlyList<ExtractoFicheroN43> Extractos, int? IdLote)
{
    public string Nombre => Path.GetFileName(Ruta);

    /// <summary>Se puede importar desde la pantalla (las cuentas nuevas, dándolas de alta al importar).</summary>
    public bool Pendiente => Situacion is SituacionFicheroN43.Pendiente or SituacionFicheroN43.CuentaNueva;

    /// <summary>Necesita que el operador haga algo distinto de importarlo, o no es un extracto.</summary>
    public bool ConAviso => Situacion is SituacionFicheroN43.Repetido or SituacionFicheroN43.Solape or SituacionFicheroN43.OtraSociedad
        or SituacionFicheroN43.Ilegible or SituacionFicheroN43.NoEsN43 or SituacionFicheroN43.CuentaNueva;

    public DateTime? Desde => Extractos.Count == 0 ? null : Extractos.Min(e => e.Desde);
    public DateTime? Hasta => Extractos.Count == 0 ? null : Extractos.Max(e => e.Hasta);
    public int Movimientos => Extractos.Sum(e => e.Movimientos);
}

/// <summary>
/// Tramo de una cuenta cubierto por un extracto, importado o pendiente en la carpeta, para la continuidad de saldos.
/// </summary>
public sealed record TramoExtractoN43(int IdCuentaBancaria, DateTime Desde, DateTime Hasta, decimal SaldoInicial, decimal SaldoFinal, string Fichero, bool Importado, int? IdLote = null);

/// <summary>
/// Hueco entre dos extractos de una cuenta: el saldo inicial del siguiente no casa con el saldo final del anterior, así que faltan
/// movimientos entre los dos. <see cref="Cubren"/> son los ficheros pendientes de la carpeta de ese tramo, que lo cerrarían al importarlos.
/// </summary>
/// <remarks><see cref="EntreImportados"/>: los dos extractos están importados (si no, el siguiente es un fichero pendiente de la carpeta).</remarks>
public sealed record HuecoExtractosN43(int IdCuentaBancaria, DateTime Desde, DateTime Hasta, decimal SaldoFinalAnterior, decimal SaldoInicialSiguiente,
    string FicheroAnterior, string FicheroSiguiente, bool EntreImportados, IReadOnlyList<string> Cubren)
{
    public decimal Diferencia => SaldoInicialSiguiente - SaldoFinalAnterior;

    /// <summary>Explicación para el operador: qué falta y qué hacer.</summary>
    public string Texto =>
        $"Hueco del {Desde:dd/MM/yyyy} al {Hasta:dd/MM/yyyy}: el extracto anterior acaba con {SaldoFinalAnterior.ToString("N2", Es)} € y el siguiente empieza con " +
        $"{SaldoInicialSiguiente.ToString("N2", Es)} € (diferencia de {Diferencia.ToString("N2", Es)} €). " +
        (Cubren.Count > 0
            ? $"En la carpeta hay {(Cubren.Count == 1 ? "un fichero" : $"{Cubren.Count} ficheros")} de ese tramo sin importar ({string.Join(", ", Cubren)}): impórtalo para cerrar el hueco."
            : "En la carpeta no hay ningún fichero de ese tramo: descárgalo del banco y guárdalo en la carpeta de bancos.");

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
}

/// <summary>Cómo está cubierto un mes del ejercicio en una cuenta.</summary>
public enum CoberturaMesN43 { Importado, Pendiente, Falta, EnCurso, SinExtractos }

/// <summary>Resultado de revisar la carpeta de bancos del ejercicio.</summary>
public sealed record BarridoCarpetaN43(string? Carpeta, string? Problema, IReadOnlyList<FicheroCarpetaN43> Ficheros, IReadOnlyList<TramoExtractoN43> Tramos,
    IReadOnlyList<HuecoExtractosN43> Huecos, DateTime Hecho)
{
    public IReadOnlyList<FicheroCarpetaN43> Pendientes => Ficheros.Where(f => f.Pendiente).ToList();

    /// <summary>Ficheros pendientes de una cuenta.</summary>
    public IReadOnlyList<FicheroCarpetaN43> PendientesDe(int idCuenta) =>
        Ficheros.Where(f => f.Pendiente && f.Extractos.Any(e => e.IdCuentaBancaria == idCuenta)).ToList();

    public IReadOnlyList<HuecoExtractosN43> HuecosDe(int idCuenta) => Huecos.Where(h => h.IdCuentaBancaria == idCuenta).ToList();
}

/// <summary>
/// Carpeta de bancos del ejercicio (norma43/bancos 2026-12-13 13:49): la carpeta de trabajo donde están todos los ficheros Norma 43
/// (SociedadesEjercicios.CarpetaBancos, relativa a la carpeta de documentos de la empresa; vacía, «&lt;año&gt;\Bancos»). El barrido lee
/// cada fichero, también de las subcarpetas, lo compara con lo importado (por huella y por contenido, con el mismo motor que la
/// importación) y busca huecos entre extractos: un saldo inicial que no casa con el saldo final del extracto anterior de la cuenta.
/// Los ficheros que llegan por correo o se importan desde otra carpeta se copian aquí (<see cref="GuardarCopiaAsync"/>).
/// </summary>
public sealed class CarpetaBancosN43(IBaseDatos bd, ServicioImportacionN43 importacion)
{
    /// <summary>Subcarpeta por defecto dentro de la del ejercicio.</summary>
    public const string SubcarpetaPorDefecto = "Bancos";

    /// <summary>Ficheros mayores no se leen (un extracto de un año de una cuenta con mucho movimiento no llega a 5 MB).</summary>
    public const long TamanoMaximo = 20 * 1024 * 1024;

    /// <summary>Extensiones que nunca son Norma 43 y no se enseñan (PDF y Excel de los bancos, imágenes, comprimidos…).</summary>
    private static readonly HashSet<string> Ignoradas = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".xls", ".xlsx", ".xlsm", ".ods", ".csv", ".doc", ".docx", ".odt", ".rtf", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp",
        ".zip", ".rar", ".7z", ".msg", ".eml", ".htm", ".html", ".xml", ".json", ".ini", ".db", ".lnk", ".tmp", ".url", ".ofx", ".qif",
    };

    /// <summary>Ruta completa de la carpeta de bancos del ejercicio, o el motivo por el que no se puede usar (qué ha pasado y qué hacer).</summary>
    public async Task<(string? Carpeta, string? Problema)> CarpetaAsync(ContextoSociedadEjercicio contexto, CancellationToken cancelacion = default)
    {
        var (guardada, rutaDocumentos) = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT se.CarpetaBancos, so.RutaDocumentos FROM SociedadesEjercicios AS se INNER JOIN Sociedades AS so ON se.IdSociedad = so.IdSociedad WHERE se.IdSociedadEjercicio = ?",
            f => (f.Texto("CarpetaBancos"), f.Texto("RutaDocumentos")), contexto.IdSociedadEjercicio), cancelacion);
        var raiz = string.IsNullOrWhiteSpace(rutaDocumentos) ? null : RutasDocumentos.Raiz(rutaDocumentos, bd.Ruta);
        var carpeta = Resolver(raiz, guardada, contexto.Ejercicio);
        if (carpeta is null)
            return (null, "No sé dónde está la carpeta de bancos: la empresa no tiene carpeta de documentos y la del ejercicio no es una ruta completa. " +
                "Pon la carpeta de documentos en Parámetros y tablas › Empresas, o una ruta completa en Parámetros y tablas › Ejercicios › «Carpeta de bancos».");
        if (!Directory.Exists(carpeta))
            return (carpeta, $"La carpeta de bancos «{carpeta}» no existe o no está disponible (¿la unidad no está conectada?). " +
                "Créala, o cambia la ruta en Parámetros y tablas › Ejercicios › «Carpeta de bancos».");
        return (carpeta, null);
    }

    /// <summary>
    /// Carpeta de bancos de un ejercicio: la guardada si es una ruta completa; si es relativa (o vacía, «&lt;año&gt;\Bancos»), dentro de la carpeta
    /// de documentos de la empresa. Null si es relativa y la empresa no tiene carpeta de documentos.
    /// </summary>
    public static string? Resolver(string? raizEmpresa, string? guardada, int ejercicio)
    {
        // Con marca de raíz o ruta completa, ya resuelta para este equipo (plataforma/configuracion/raices-documentos).
        var c = string.IsNullOrWhiteSpace(guardada) ? Path.Combine(ejercicio.ToString(CultureInfo.InvariantCulture), SubcarpetaPorDefecto)
            : ProConta.Nucleo.Ficheros.RaicesFicheros.Completa(guardada);
        if (Path.IsPathFullyQualified(c) || c.StartsWith(@"\\", StringComparison.Ordinal)) return c;
        return string.IsNullOrWhiteSpace(raizEmpresa) ? null : Path.Combine(raizEmpresa, c);
    }

    /// <summary>
    /// Revisa la carpeta de bancos: cada fichero (también de las subcarpetas) con su situación, los tramos de cada cuenta (importados y
    /// pendientes) y los huecos entre extractos que tocan el ejercicio. No escribe nada.
    /// </summary>
    public async Task<BarridoCarpetaN43> BarrerAsync(ContextoSociedadEjercicio contexto, CancellationToken cancelacion = default)
    {
        var (carpeta, problema) = await CarpetaAsync(contexto, cancelacion);
        var ficheros = new List<FicheroCarpetaN43>();
        var (cuentas, lotes, importados, virtuales) = await LeerBdAsync(contexto, cancelacion);
        if (carpeta is not null && problema is null)
        {
            var opciones = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            foreach (var ruta in Directory.EnumerateFiles(carpeta, "*", opciones).OrderBy(r => r, StringComparer.OrdinalIgnoreCase))
            {
                cancelacion.ThrowIfCancellationRequested();
                var nombre = Path.GetFileName(ruta);
                if (nombre.StartsWith("~$", StringComparison.Ordinal) || Ignoradas.Contains(Path.GetExtension(ruta))) continue;
                var fichero = await RevisarAsync(contexto, carpeta, ruta, cuentas, lotes, cancelacion);
                if (fichero is not null) ficheros.Add(fichero);
            }
        }
        var tramos = importados.Concat(ficheros.Where(f => f.Pendiente).SelectMany(f => f.Extractos
                .Where(e => e.IdCuentaBancaria is not null && e.SaldoFinal is not null)
                .Select(e => new TramoExtractoN43(e.IdCuentaBancaria!.Value, e.Desde, e.Hasta, e.SaldoInicial, e.SaldoFinal!.Value, f.Nombre, false))))
            .ToList();
        var anio = new DateTime(contexto.Ejercicio, 1, 1);
        // Las cuentas virtuales (remesas, devueltos, divisiones: norma43/bancos 2026-12-23 19:12) no tienen extractos seguidos del banco: no dan huecos.
        var huecos = Huecos(tramos.Where(t => !virtuales.Contains(t.IdCuentaBancaria)), anio, anio.AddYears(1).AddDays(-1));
        return new BarridoCarpetaN43(carpeta, problema, ficheros, tramos, huecos, DateTime.Now);
    }

    private async Task<FicheroCarpetaN43?> RevisarAsync(ContextoSociedadEjercicio contexto, string carpeta, string ruta,
        IReadOnlyDictionary<string, (int Id, string? Nombre)> cuentas, IReadOnlyDictionary<string, (int Id, string Estado)> lotes, CancellationToken cancelacion)
    {
        var relativa = Path.GetRelativePath(carpeta, ruta);
        FicheroCarpetaN43 Fichero(SituacionFicheroN43 s, string detalle, IReadOnlyList<ExtractoFicheroN43>? e = null, int? lote = null) =>
            new(ruta, relativa, File.GetLastWriteTime(ruta), s, detalle, e ?? [], lote);
        byte[] contenido;
        try
        {
            if (new FileInfo(ruta).Length > TamanoMaximo) return null;
            contenido = await File.ReadAllBytesAsync(ruta, cancelacion);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fichero(SituacionFicheroN43.Ilegible,
                $"No he podido leerlo ({(ex is UnauthorizedAccessException ? "sin permiso" : "abierto por otro programa o no disponible")}): ciérralo en el otro programa y pulsa «Comprobar carpeta».");
        }
        if (!LectorCuaderno43.Parece(contenido))
            return Fichero(SituacionFicheroN43.NoEsN43, "No es un fichero Norma 43 (cuaderno 43): no se importa. Si es un extracto, descárgalo del banco en formato Norma 43.");
        var leido = LectorCuaderno43.Leer(contenido);
        var extractos = leido.Extractos.Select(e =>
        {
            var c = cuentas.TryGetValue(Clave(e.Entidad, e.Oficina, e.Cuenta, e.Divisa), out var x) ? x : default;
            return new ExtractoFicheroN43(c.Id > 0 ? c.Id : null, e.Ccc, c.Nombre ?? e.Nombre, e.FechaInicio, e.FechaFin, e.SaldoInicialFirmado, e.SaldoFinal, e.Movimientos.Count);
        }).ToList();
        if (lotes.TryGetValue(ServicioImportacionN43.Huella(contenido), out var lote) && lote.Estado != ServicioImportacionN43.EstadoRevertido)
            return Fichero(SituacionFicheroN43.Importado, $"Importado (lote {lote.Id}).", extractos, lote.Id);
        var a = await importacion.AnalizarAsync(contexto, contenido);
        return a.Veredicto switch
        {
            VeredictoImportacion.Importable => Fichero(SituacionFicheroN43.Pendiente, "Sin importar.", extractos),
            VeredictoImportacion.Reactivable => Fichero(SituacionFicheroN43.Pendiente, $"Es el del lote {a.IdLoteExistente}, que se revirtió: al importarlo se vuelve a activar.", extractos, a.IdLoteExistente),
            VeredictoImportacion.CuentasDesconocidas => Fichero(SituacionFicheroN43.CuentaNueva,
                $"Trae {(a.Desconocidas.Count == 1 ? "la cuenta" : "las cuentas")} {string.Join(", ", a.Desconocidas.Select(d => d.Ccc))}, que no está dada de alta. Al importarlo se ofrece el alta.", extractos),
            VeredictoImportacion.YaImportado => Fichero(SituacionFicheroN43.Repetido, "Todos sus movimientos ya están importados desde otro fichero: no hace falta importarlo.", extractos),
            VeredictoImportacion.Solape => Fichero(SituacionFicheroN43.Solape, a.Explicacion, extractos),
            VeredictoImportacion.OtraSociedad => Fichero(SituacionFicheroN43.OtraSociedad, a.Explicacion, extractos),
            _ => Fichero(SituacionFicheroN43.Ilegible, a.Explicacion, extractos),
        };
    }

    /// <summary>
    /// Tramos importados y cuentas virtuales, como los usan <see cref="Huecos"/> y <see cref="Cobertura"/>, sin barrer la carpeta: para la lista del
    /// cierre mensual (contabilidad/procesos/cierre-mensual 2026-12-26).
    /// </summary>
    public async Task<(IReadOnlyList<TramoExtractoN43> Tramos, IReadOnlySet<int> Virtuales)> ImportadosAsync(ContextoSociedadEjercicio contexto, CancellationToken cancelacion = default)
    {
        var (_, _, tramos, virtuales) = await LeerBdAsync(contexto, cancelacion);
        return (tramos, virtuales);
    }

    /// <summary>
    /// Cuentas de la sociedad, lotes Norma 43 por huella, tramos importados (sin lotes revertidos, extractos virtuales ni descuadrados) y las
    /// cuentas bancarias marcadas como virtuales.
    /// </summary>
    private Task<(IReadOnlyDictionary<string, (int Id, string? Nombre)> Cuentas, IReadOnlyDictionary<string, (int Id, string Estado)> Lotes, IReadOnlyList<TramoExtractoN43> Tramos,
        IReadOnlySet<int> Virtuales)>
        LeerBdAsync(ContextoSociedadEjercicio contexto, CancellationToken cancelacion) => bd.EjecutarAsync(async s =>
    {
        var filas = await s.ConsultarAsync("SELECT IdCuentaBancaria, EntidadOriginal, Oficina, Cuenta, Divisa, Nombre, EsVirtual FROM CuentasBancarias WHERE IdSociedad = ?",
                f => (Clave: Clave(f.Texto("EntidadOriginal"), f.Texto("Oficina"), f.Texto("Cuenta"), f.Texto("Divisa") ?? "EUR"), Id: f.Entero("IdCuentaBancaria"), Nombre: f.Texto("Nombre"),
                    Virtual: f.Logico("EsVirtual")),
                contexto.IdSociedad);
        var cuentas = filas.GroupBy(x => x.Clave).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Nombre));
        var virtuales = filas.Where(x => x.Virtual).Select(x => x.Id).ToHashSet();
        var lotes = (await s.ConsultarAsync("SELECT IdLoteImportacionBancaria, HashSha256Contenido, Estado FROM LotesImportacionBancaria WHERE IdSociedad = ? AND Formato = ?",
                f => (Hash: f.Texto("HashSha256Contenido") ?? "", Id: f.Entero("IdLoteImportacionBancaria"), Estado: f.Texto("Estado") ?? ""),
                contexto.IdSociedad, ServicioImportacionN43.Formato))
            .GroupBy(x => x.Hash).ToDictionary(g => g.Key, g => g.OrderBy(x => x.Estado == ServicioImportacionN43.EstadoRevertido).Select(x => (x.Id, x.Estado)).First());
        // Los extractos virtuales de las remesas (IdLineaExtractoOrigen) y los descuadrados (algunos del ERP) no dicen el saldo de la cuenta.
        var tramos = await s.ConsultarAsync(
            "SELECT e.IdCuentaBancaria, e.FechaInicio, e.FechaFin, e.SentidoSaldoInicial, e.SaldoInicial, e.SaldoFinal, lo.NombreFichero, lo.IdLoteImportacionBancaria " +
            "FROM ExtractosBancarios AS e INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria " +
            "WHERE lo.IdSociedad = ? AND lo.Estado <> ? AND e.IdCuentaBancaria IS NOT NULL AND e.IdLineaExtractoOrigen IS NULL AND e.EstadoCuadre = 'CUADRADO'",
            f => new TramoExtractoN43(f.Entero("IdCuentaBancaria"), f.Fecha("FechaInicio"), f.Fecha("FechaFin"),
                (f.Texto("SentidoSaldoInicial") ?? "H").Trim() == "D" ? -f.Decimal("SaldoInicial") : f.Decimal("SaldoInicial"), f.Decimal("SaldoFinal"), f.Texto("NombreFichero") ?? "", true,
                f.Entero("IdLoteImportacionBancaria")),
            contexto.IdSociedad, ServicioImportacionN43.EstadoRevertido);
        return ((IReadOnlyDictionary<string, (int, string?)>)cuentas, (IReadOnlyDictionary<string, (int, string)>)lotes, tramos, (IReadOnlySet<int>)virtuales);
    }, cancelacion);

    /// <summary>
    /// Huecos entre extractos de cada cuenta que tocan el periodo [<paramref name="desde"/>, <paramref name="hasta"/>]: dos extractos seguidos en
    /// los que el saldo inicial del siguiente no es el saldo final del anterior. Se buscan primero entre los importados (el hueco dice qué
    /// ficheros pendientes de la carpeta lo cerrarían) y después contando también los pendientes, para avisar de lo que falta descargar del
    /// banco aunque aún no se haya importado lo posterior. Un extracto contenido en otro no cuenta y dos que se solapan no se comparan.
    /// </summary>
    public static IReadOnlyList<HuecoExtractosN43> Huecos(IEnumerable<TramoExtractoN43> tramos, DateTime desde, DateTime hasta)
    {
        var resultado = new List<HuecoExtractosN43>();
        foreach (var cuenta in tramos.GroupBy(t => t.IdCuentaBancaria).OrderBy(g => g.Key))
        {
            var todos = cuenta.ToList();
            var pendientes = todos.Where(t => !t.Importado).ToList();
            var importados = Cadena(todos.Where(t => t.Importado), desde, hasta)
                .Select(h => h with { Cubren = pendientes.Where(p => p.Desde <= h.Hasta && p.Hasta >= h.Desde).Select(p => p.Fichero).Distinct().ToList() })
                .ToList();
            resultado.AddRange(importados);
            if (pendientes.Count > 0)
                resultado.AddRange(Cadena(todos, desde, hasta).Where(h => !importados.Any(i => i.Desde <= h.Hasta && i.Hasta >= h.Desde)));
        }
        return resultado.OrderBy(h => h.IdCuentaBancaria).ThenBy(h => h.Desde).ToList();
    }

    private static IEnumerable<HuecoExtractosN43> Cadena(IEnumerable<TramoExtractoN43> tramos, DateTime desde, DateTime hasta)
    {
        TramoExtractoN43? anterior = null;
        foreach (var t in tramos.OrderBy(t => t.Desde).ThenBy(t => t.Hasta).ThenBy(t => t.Importado ? 0 : 1))
        {
            if (anterior is null) { anterior = t; continue; }
            if (t.Hasta <= anterior.Hasta && t.Desde >= anterior.Desde) continue;
            if (t.Desde > anterior.Hasta && Math.Abs(t.SaldoInicial - anterior.SaldoFinal) >= 0.005m)
            {
                var (d, h) = (anterior.Hasta.Date.AddDays(1), t.Desde.Date.AddDays(-1));
                if (d > h) (d, h) = (anterior.Hasta.Date, t.Desde.Date);
                if (d <= hasta && h >= desde.AddDays(-1))
                    yield return new HuecoExtractosN43(t.IdCuentaBancaria, d, h, anterior.SaldoFinal, t.SaldoInicial, anterior.Fichero, t.Fichero, anterior.Importado && t.Importado, []);
            }
            anterior = t;
        }
    }

    /// <summary>
    /// Hasta qué día están importados los extractos de una cuenta sin huecos: el final del extracto anterior al primer hueco de los importados,
    /// o el del último importado. Null si no hay ninguno.
    /// </summary>
    public static DateTime? ImportadoHasta(IEnumerable<TramoExtractoN43> tramos, IEnumerable<HuecoExtractosN43> huecos, int idCuenta)
    {
        var importados = tramos.Where(t => t.IdCuentaBancaria == idCuenta && t.Importado).ToList();
        if (importados.Count == 0) return null;
        var primero = huecos.Where(h => h.IdCuentaBancaria == idCuenta && h.EntreImportados).OrderBy(h => h.Desde).FirstOrDefault();
        return primero is null ? importados.Max(t => t.Hasta) : importados.Where(t => t.Hasta < primero.Desde).Select(t => (DateTime?)t.Hasta).Max() ?? primero.Desde;
    }

    /// <summary>
    /// Cobertura de cada mes del ejercicio en una cuenta: importado (todos sus días dentro de extractos importados), pendiente (cubierto si se
    /// cuentan los ficheros sin importar de la carpeta), falta, en curso (el mes de <paramref name="hoy"/>, salvo que tenga ficheros pendientes)
    /// o sin extractos (antes del primer extracto de la cuenta o después de hoy). Dos extractos seguidos cuyos saldos casan cubren también los
    /// días entre ellos, que no tuvieron movimientos.
    /// </summary>
    public static IReadOnlyList<CoberturaMesN43> Cobertura(IEnumerable<TramoExtractoN43> tramos, int idCuenta, int ejercicio, DateTime hoy)
    {
        var deCuenta = tramos.Where(t => t.IdCuentaBancaria == idCuenta).ToList();
        var importados = Intervalos(deCuenta.Where(t => t.Importado));
        var conPendientes = Intervalos(deCuenta);
        var primero = deCuenta.Count == 0 ? (DateTime?)null : deCuenta.Min(t => t.Desde.Date);
        var r = new List<CoberturaMesN43>(12);
        for (var m = 1; m <= 12; m++)
        {
            var ini = new DateTime(ejercicio, m, 1);
            var fin = ini.AddMonths(1).AddDays(-1);
            if (primero is null || fin < primero || ini > hoy.Date) { r.Add(CoberturaMesN43.SinExtractos); continue; }
            var desde = primero > ini ? primero.Value : ini;
            if (hoy.Date <= fin)
            {
                var hayPendiente = deCuenta.Any(t => !t.Importado && t.Hasta >= desde && t.Desde <= fin &&
                    !importados.Any(i => i.Desde <= t.Desde.Date && i.Hasta >= t.Hasta.Date));
                r.Add(hayPendiente ? CoberturaMesN43.Pendiente : CoberturaMesN43.EnCurso);
            }
            else if (Cubre(importados, desde, fin)) r.Add(CoberturaMesN43.Importado);
            else if (Cubre(conPendientes, desde, fin)) r.Add(CoberturaMesN43.Pendiente);
            else r.Add(CoberturaMesN43.Falta);
        }
        return r;
    }

    /// <summary>Intervalos cubiertos: cada extracto, y los días entre dos seguidos cuyos saldos casan.</summary>
    private static List<(DateTime Desde, DateTime Hasta)> Intervalos(IEnumerable<TramoExtractoN43> tramos)
    {
        var r = new List<(DateTime Desde, DateTime Hasta)>();
        TramoExtractoN43? anterior = null;
        foreach (var t in tramos.OrderBy(t => t.Desde).ThenBy(t => t.Hasta))
        {
            var unido = anterior is not null && r.Count > 0 && (t.Desde.Date <= r[^1].Hasta.AddDays(1) || Math.Abs(t.SaldoInicial - anterior.SaldoFinal) < 0.005m);
            // Seguidos (o solapados) se juntan siempre: los días quedan cubiertos aunque los saldos no casen (ese hueco lo avisa Huecos).
            if (unido) r[^1] = (r[^1].Desde, t.Hasta.Date > r[^1].Hasta ? t.Hasta.Date : r[^1].Hasta);
            else r.Add((t.Desde.Date, t.Hasta.Date));
            if (anterior is null || t.Hasta >= anterior.Hasta) anterior = t;
        }
        return r;
    }

    private static bool Cubre(List<(DateTime Desde, DateTime Hasta)> intervalos, DateTime desde, DateTime hasta) =>
        intervalos.Any(i => i.Desde <= desde && i.Hasta >= hasta);

    /// <summary>
    /// Importa un fichero de la carpeta con el motor de siempre (<paramref name="altas"/>: las cuentas nuevas que el operador da de alta).
    /// </summary>
    public async Task<ResultadoImportacionN43> ImportarAsync(ContextoSociedadEjercicio contexto, FicheroCarpetaN43 fichero, Actor actor,
        IReadOnlyList<AltaCuentaBancaria>? altas = null, CancellationToken cancelacion = default)
    {
        var contenido = await File.ReadAllBytesAsync(fichero.Ruta, cancelacion);
        return await importacion.ImportarAsync(contexto, contenido, fichero.Nombre, fichero.Ruta, actor, altas, cancelacion);
    }

    /// <summary>
    /// Guarda en la carpeta de bancos una copia de un fichero Norma 43 que viene de fuera (un adjunto de correo o uno importado desde otra
    /// carpeta), para que la carpeta tenga todos los extractos. No copia si el fichero ya está dentro de la carpeta, si ya hay uno con el mismo
    /// nombre y contenido, si no es un Norma 43 o si la carpeta no se puede usar. Nunca sobrescribe: con otro contenido añade « (2)».
    /// Devuelve la ruta de la copia (o la del que ya estaba), o null si no se ha copiado.
    /// </summary>
    public async Task<string?> GuardarCopiaAsync(ContextoSociedadEjercicio contexto, byte[] contenido, string nombre, string? rutaOrigen = null, CancellationToken cancelacion = default)
    {
        if (!LectorCuaderno43.Parece(contenido)) return null;
        var (carpeta, problema) = await CarpetaAsync(contexto, cancelacion);
        if (carpeta is null || problema is not null) return null;
        if (rutaOrigen is not null && Dentro(carpeta, rutaOrigen)) return rutaOrigen;
        var limpio = RutasDocumentos.NombreLimpio(string.IsNullOrWhiteSpace(nombre) ? "extracto.n43" : Path.GetFileName(nombre));
        var mismo = Path.Combine(carpeta, limpio);
        var huella = ServicioImportacionN43.Huella(contenido);
        if (File.Exists(mismo) && ServicioImportacionN43.Huella(await File.ReadAllBytesAsync(mismo, cancelacion)) == huella) return mismo;
        var destino = RutasDocumentos.RutaLibre(carpeta, limpio);
        await File.WriteAllBytesAsync(destino, contenido, cancelacion);
        return destino;
    }

    /// <summary>Si <paramref name="ruta"/> está dentro de <paramref name="carpeta"/> o de sus subcarpetas.</summary>
    public static bool Dentro(string carpeta, string ruta)
    {
        var c = Path.GetFullPath(carpeta).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(ruta).StartsWith(c, StringComparison.OrdinalIgnoreCase);
    }

    private static string Clave(string? entidad, string? oficina, string? cuenta, string? divisa) =>
        $"{(entidad ?? "").Trim()}|{(oficina ?? "").Trim()}|{(cuenta ?? "").Trim()}|{(divisa ?? "EUR").Trim()}";
}
