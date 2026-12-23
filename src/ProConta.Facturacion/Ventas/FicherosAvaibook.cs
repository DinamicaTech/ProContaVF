using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Una fila del informe «Exportar reservas» de la web de Avaibook, solo con las columnas que se leen (facturacion/reservas/impuesto-turistico
/// 2026-12-14 09:45): el código de la reserva, su estado, las fechas, adultos, niños, bebés, la referencia de la plataforma y el nombre del
/// alojamiento. Las demás columnas del fichero (datos del huésped, importes) no se leen.
/// </summary>
public sealed record ReservaExcelAvaibook(string Id, string? Estado, DateTime Entrada, DateTime Salida, int Adultos, int Ninos, int Bebes, string? ReferenciaId, string? Alojamiento)
{
    /// <summary>Anulada o cancelada en Avaibook: no cuenta.</summary>
    public bool Cancelada => Estado is string e && (e.Contains("ANUL", StringComparison.OrdinalIgnoreCase) || e.Contains("CANCEL", StringComparison.OrdinalIgnoreCase));

    /// <summary>Personas que pagan antes de restar menores: adultos más niños (los bebés no cuentan, como en el API).</summary>
    public int Personas => Adultos + Ninos;
}

/// <summary>
/// Lector del informe «Exportar reservas» de Avaibook («Reservas a fecha AAAA-MM-DD.xlsx»: una hoja, cabecera en la primera fila,
/// fechas como aaaa-mm-dd).
/// </summary>
public static class InformeReservasAvaibook
{
    /// <summary>Columnas que identifican el fichero: con todas ellas en la primera fila, es el informe de reservas.</summary>
    public static readonly IReadOnlyList<string> ColumnasObligatorias = ["Id", "Estado", "Entrada", "Salida", "Adultos", "Niños", "Bebés", "Referencia ID"];

    public static bool EsInforme(IReadOnlyList<string?> cabecera)
    {
        var nombres = cabecera.Select(Clave).ToHashSet();
        return ColumnasObligatorias.All(c => nombres.Contains(Clave(c)));
    }

    /// <summary>Lee el informe de sus filas (la primera, la cabecera). Lanza <see cref="FormatException"/> si no lo es.</summary>
    public static IReadOnlyList<ReservaExcelAvaibook> Leer(IReadOnlyList<IReadOnlyList<string?>> filas)
    {
        if (filas.Count == 0 || !EsInforme(filas[0]))
            throw new FormatException("El fichero no es el informe de reservas de Avaibook: le faltan las columnas " +
                string.Join(", ", ColumnasObligatorias.Where(c => filas.Count == 0 || !filas[0].Select(Clave).Contains(Clave(c)))) + ".");
        var indice = filas[0].Select((c, i) => (Clave: Clave(c), i)).GroupBy(x => x.Clave).ToDictionary(g => g.Key, g => g.First().i);
        string? Celda(IReadOnlyList<string?> fila, string columna) =>
            indice.TryGetValue(Clave(columna), out var i) && i < fila.Count && !string.IsNullOrWhiteSpace(fila[i]) ? fila[i]!.Trim() : null;
        var r = new List<ReservaExcelAvaibook>();
        foreach (var fila in filas.Skip(1))
        {
            if (Celda(fila, "Id") is not string id || Fecha(Celda(fila, "Entrada")) is not DateTime entrada || Fecha(Celda(fila, "Salida")) is not DateTime salida) continue;
            r.Add(new ReservaExcelAvaibook(id.ToUpperInvariant(), Celda(fila, "Estado"), entrada, salida, Entero(Celda(fila, "Adultos")), Entero(Celda(fila, "Niños")),
                Entero(Celda(fila, "Bebés")), Celda(fila, "Referencia ID"), Celda(fila, "Alojamiento")));
        }
        return r;
    }

    private static int Entero(string? t) =>
        double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d >= 0 && d < 1000 ? (int)d : 0;

    internal static DateTime? Fecha(string? texto) =>
        DateTime.TryParseExact(texto, ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f.Date
        : double.TryParse(texto, NumberStyles.Float, CultureInfo.InvariantCulture, out var serie) && serie is > 20000 and < 80000 ? DateTime.FromOADate(serie).Date
        : null;

    internal static string Clave(string? columna) => string.Join(' ', (columna ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
}

/// <summary>Qué fichero de Avaibook es: el informe de reservas o el parte de viajeros.</summary>
public enum TipoFicheroAvaibook
{
    Reservas,
    Viajeros
}

/// <summary>Un fichero de Avaibook reconocido por sus columnas, con lo leído.</summary>
public sealed record FicheroAvaibook(string Ruta, TipoFicheroAvaibook Tipo, IReadOnlyList<ReservaExcelAvaibook> Reservas, IReadOnlyList<ReservaViajerosAvaibook> Viajeros)
{
    public string Nombre => Path.GetFileName(Ruta);

    public string TextoTipo => Tipo == TipoFicheroAvaibook.Reservas ? "Reservas · adultos y niños" : "Viajeros · edades y documento";

    /// <summary>Lee un .xlsx y lo reconoce por las columnas de su primera fila. Lanza <see cref="FormatException"/> si no es ninguno de los dos.</summary>
    public static FicheroAvaibook Leer(string ruta)
    {
        IReadOnlyList<IReadOnlyList<string?>> filas;
        try
        {
            using var flujo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            filas = LectorXlsx.PrimeraHoja(flujo);
        }
        catch (Exception ex) when (ex is not FormatException and not IOException and not UnauthorizedAccessException)
        {
            throw new FormatException("No es un libro de Excel (.xlsx) que se pueda leer.", ex);
        }
        if (filas.Count > 0 && ParteViajerosAvaibook.EsParte(filas[0]))
            return new FicheroAvaibook(ruta, TipoFicheroAvaibook.Viajeros, [], ParteViajerosAvaibook.Leer(filas));
        if (filas.Count > 0 && InformeReservasAvaibook.EsInforme(filas[0]))
            return new FicheroAvaibook(ruta, TipoFicheroAvaibook.Reservas, InformeReservasAvaibook.Leer(filas), []);
        throw new FormatException("No es ninguno de los dos informes de Avaibook: en la primera fila no están las columnas de «Exportar reservas» " +
            "(Id, Estado, Entrada, Salida, Adultos, Niños, Bebés, Referencia ID) ni las de «Exportar viajeros» (Id, Entrada, Salida, Nombre, Fecha nacimiento…).");
    }

    /// <summary>
    /// Los informes de Avaibook más recientes de una carpeta (la de Descargas): el último «Reservas a fecha…» y el último «Viajeros…», por fecha de
    /// modificación. No los abre: solo propone las rutas.
    /// </summary>
    public static IReadOnlyList<string> Recientes(string? carpeta) => Recientes([carpeta]);

    /// <summary>
    /// Carpetas de descarga elegidas en Firefox (browser.download.dir) en cada perfil de <paramref name="perfiles"/> (…\Mozilla\Firefox\Profiles).
    /// prefs.js está siempre en la raíz del perfil: solo se mira ahí, nunca dentro (un perfil tiene decenas de miles de ficheros de caché y
    /// recorrerlo tardaba más de un minuto). Devuelve solo las que existen.
    /// </summary>
    public static IReadOnlyList<string> CarpetasFirefox(string? perfiles)
    {
        var r = new List<string>();
        if (string.IsNullOrWhiteSpace(perfiles) || !Directory.Exists(perfiles)) return r;
        IEnumerable<string> carpetas;
        try { carpetas = Directory.GetDirectories(perfiles); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return r; }
        foreach (var perfil in carpetas)
        {
            try
            {
                var prefs = Path.Combine(perfil, "prefs.js");
                if (!File.Exists(prefs)) continue;
                foreach (var linea in File.ReadLines(prefs).Where(l => l.Contains("\"browser.download.dir\"", StringComparison.Ordinal)))
                    if (System.Text.RegularExpressions.Regex.Match(linea, "\"browser\\.download\\.dir\",\\s*\"(?<d>.*)\"\\)") is { Success: true } m)
                    {
                        var carpeta = m.Groups["d"].Value.Replace("\\\\", "\\");
                        if (Directory.Exists(carpeta)) r.Add(carpeta);
                    }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Un perfil que no se puede leer no impide mirar los demás.
            }
        }
        return r;
    }

    /// <summary>Lo mismo mirando varias carpetas de descargas (la de Windows y la del navegador): el más reciente de cada informe entre todas.</summary>
    public static IReadOnlyList<string> Recientes(IEnumerable<string?> carpetas)
    {
        var xlsx = new List<FileInfo>();
        foreach (var carpeta in carpetas.Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (Directory.Exists(carpeta))
                    xlsx.AddRange(new DirectoryInfo(carpeta!).EnumerateFiles("*.xlsx").Where(f => !f.Name.StartsWith("~$", StringComparison.Ordinal)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Una carpeta que no se puede leer no impide proponer las de las demás.
            }
        }
        return new[] { "Reservas a fecha", "Viajeros" }
            .Select(p => xlsx.Where(f => f.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.LastWriteTime).FirstOrDefault())
            .Where(f => f is not null).Select(f => f!.FullName).ToList();
    }
}

/// <summary>Personas y menores que se van a poner en una venta.</summary>
public sealed record CambioOcupacion(int IdVentaPorFacturar, string Rotulo, int? Personas, string? OrigenPersonas, int? Menores, string? OrigenMenores, string? IdAvaibook);

/// <summary>
/// Lo que haría (o ha hecho) «Importar ficheros de Avaibook», con las cifras de la tabla del diálogo. Sin datos personales: las filas no
/// encontradas se describen por código y fechas.
/// </summary>
public sealed record AnalisisFicherosAvaibook(
    int Cruzadas,
    int MenoresPorEdad,
    int MenoresPorNinos,
    int SinMenores,
    int Respetadas,
    int PersonasDistintas,
    int PersonasCompletadas,
    int DocumentoTitular,
    IReadOnlyList<string> NoEncontradas,
    int Anuladas,
    IReadOnlyList<CambioOcupacion> Cambios)
{
    public bool HayCambios => Cambios.Count > 0 || DocumentoTitular > 0;
}

/// <summary>
/// «Importar ficheros de Avaibook…» (facturacion/reservas/impuesto-turistico 2026-12-14 09:45): carga en las ventas por facturar las personas, los
/// menores y el código de reserva de los informes «Exportar reservas» y «Exportar viajeros» de la web de Avaibook, y completa con el segundo el
/// documento del titular en su ficha de huésped (<see cref="ServicioVentas.CompletarConViajerosAsync"/>).
/// <list type="bullet">
/// <item>Cruce: por el código de Avaibook ya guardado; si no, la fila de reservas por su «Referencia ID» (la parte tras el «_» del código externo)
/// con la misma entrada, y si no por entrada y salida (única, o la del alojamiento del mismo nombre); la de viajeros por entrada y salida.</item>
/// <item>Personas: adultos más niños. Si la venta ya tiene otras, «Personas distintas» y manda el Excel, salvo las apuntadas a mano.</item>
/// <item>Menores, de más a menos fiable: lo apuntado a mano no se toca nunca; con todos los viajeros registrados (tantos como personas, sin
/// contar los bebés de más), los menores de la edad exenta el día de entrada; si no, los «Niños» de la reserva o los menores registrados, si
/// son más. Un dato menos fiable nunca pisa uno más fiable.</item>
/// </list>
/// No guarda nombres ni edades: solo números.
/// </summary>
public sealed class ImportadorFicherosAvaibook
{
    private readonly IBaseDatos _bd;
    private readonly ServicioVentas _ventas;
    private readonly IAutorizadorAcciones _autorizador;

    public ImportadorFicherosAvaibook(IBaseDatos bd, ServicioVentas ventas, IAutorizadorAcciones? autorizador = null)
    {
        _bd = bd;
        _ventas = ventas;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
    }

    /// <summary>Página de reservas de la web de Avaibook de la conexión de la sociedad (o la de siempre).</summary>
    public async Task<string> WebReservasAsync(string idSociedad)
    {
        var web = await _bd.EjecutarAsync(s => s.EscalarAsync("SELECT WebReservas FROM ConexionesAvaibook WHERE IdSociedad = ?", idSociedad));
        return web is string w && !string.IsNullOrWhiteSpace(w) ? w.Trim() : WebReservasPorDefecto;
    }

    public const string WebReservasPorDefecto = "https://app.avaibook.com/reservas_gestionar.php";

    /// <summary>Calcula lo que cambiaría, sin escribir nada.</summary>
    public async Task<Resultado<AnalisisFicherosAvaibook>> AnalizarAsync(string idSociedad, IReadOnlyList<FicheroAvaibook> ficheros, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar))
            return Resultado<AnalisisFicherosAvaibook>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para cambiar las ventas por facturar.", null, null, "Pídeselo a quien administra los permisos."));
        var (ventas, alojamientos, edad) = await _bd.EjecutarAsync(async s =>
        {
            var v = (await RepositorioVentas.ListarAsync(s, idSociedad)).Where(x => !x.Anulada).ToList();
            var a = await RepositorioVentas.AlojamientosAsync(s, idSociedad);
            var e = await s.EscalarAsync("SELECT ImpuestoTuristicoEdadExenta FROM Configuracion WHERE IdConfiguracion = 1");
            return (v, a, e is null or DBNull ? 17 : Convert.ToInt32(e, CultureInfo.InvariantCulture));
        });
        var analisis = Analizar(ventas, alojamientos, ficheros.SelectMany(f => f.Reservas).ToList(), ficheros.SelectMany(f => f.Viajeros).ToList(), edad);
        var viajeros = ficheros.SelectMany(f => f.Viajeros).ToList();
        if (viajeros.Count > 0)
        {
            var simulado = await _ventas.CompletarConViajerosAsync(idSociedad, viajeros, actor, simular: true);
            if (simulado.EsCorrecto) analisis = analisis with { DocumentoTitular = simulado.Valor.Fichas };
        }
        return Resultado<AnalisisFicherosAvaibook>.Correcto(analisis);
    }

    /// <summary>
    /// Aplica lo analizado: guarda las personas y los menores de cada venta (sin tocar su versión ni lo que se factura) y completa las fichas de
    /// los huéspedes con el parte de viajeros. Una venta cuyos menores se han apuntado a mano entre el análisis y «Aplicar» no se toca.
    /// </summary>
    public async Task<Resultado<AnalisisFicherosAvaibook>> AplicarAsync(string idSociedad, IReadOnlyList<FicheroAvaibook> ficheros, Actor actor)
    {
        var analisis = await AnalizarAsync(idSociedad, ficheros, actor);
        if (!analisis.EsCorrecto) return analisis;
        var a = analisis.Valor;
        await _bd.EnTransaccionAsync(async s =>
        {
            foreach (var c in a.Cambios)
            {
                var v = await RepositorioVentas.CargarAsync(s, c.IdVentaPorFacturar);
                if (v is null) continue;
                if (v.OrigenPersonas is not (OrigenOcupacion.Mano or OrigenOcupacion.Web) && c.Personas is int personas && v.Personas != personas) { v.Personas = personas; v.OrigenPersonas = c.OrigenPersonas; }
                if (OrigenOcupacion.RangoMenores(v.OrigenMenores) <= OrigenOcupacion.RangoMenores(c.OrigenMenores) && v.OrigenMenores != OrigenOcupacion.Mano)
                {
                    v.Menores = c.Menores;
                    v.OrigenMenores = c.OrigenMenores;
                }
                v.IdAvaibook ??= c.IdAvaibook;
                await RepositorioVentas.GuardarOcupacionAsync(s, v);
            }
            return 0;
        });
        var viajeros = ficheros.SelectMany(f => f.Viajeros).ToList();
        if (viajeros.Count > 0)
        {
            var hecho = await _ventas.CompletarConViajerosAsync(idSociedad, viajeros, actor);
            if (!hecho.EsCorrecto) return Resultado<AnalisisFicherosAvaibook>.Fallo(hecho.Errores);
            a = a with { DocumentoTitular = hecho.Valor.Fichas };
        }
        return Resultado<AnalisisFicherosAvaibook>.Correcto(a);
    }

    /// <summary>El cálculo del análisis, sin base de datos (lo usan las pruebas).</summary>
    internal static AnalisisFicherosAvaibook Analizar(IReadOnlyList<VentaPorFacturar> ventas, IReadOnlyList<AlojamientoAvaibook> alojamientos,
        IReadOnlyList<ReservaExcelAvaibook> reservas, IReadOnlyList<ReservaViajerosAvaibook> viajeros, int edadExenta)
    {
        var estado = ventas.ToDictionary(v => v.IdVentaPorFacturar, v => new Estado(v));
        var porCodigo = ventas.Where(v => v.IdAvaibook is not null).GroupBy(v => v.IdAvaibook!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var porFechas = ventas.Where(v => v.FechaFin is not null).ToLookup(v => (v.FechaReferencia.Date, v.FechaFin!.Value.Date));
        var activoDe = alojamientos.Where(a => a.IdActivo is not null && !string.IsNullOrWhiteSpace(a.Nombre))
            .GroupBy(a => Normalizar(a.Nombre)).ToDictionary(g => g.Key, g => g.First().IdActivo);
        var noEncontradas = new List<string>();
        var cruzadas = new HashSet<int>();
        int anuladas = 0;

        VentaPorFacturar? PorFechas(DateTime entrada, DateTime salida, string? alojamiento)
        {
            var candidatas = porFechas[(entrada.Date, salida.Date)].Where(v => v.IdAvaibook is null || estado[v.IdVentaPorFacturar].IdAvaibook is null).ToList();
            if (candidatas.Count > 1 && alojamiento is not null && activoDe.TryGetValue(Normalizar(alojamiento), out var activo))
                candidatas = candidatas.Where(v => v.IdActivo == activo).ToList();
            return candidatas.Count == 1 ? candidatas[0] : null;
        }

        foreach (var r in reservas)
        {
            if (r.Cancelada) { anuladas++; continue; }
            var venta = porCodigo.GetValueOrDefault(r.Id)
                ?? (r.ReferenciaId is string refId
                    ? ventas.Where(v => string.Equals(v.Referencia?.Trim(), refId, StringComparison.OrdinalIgnoreCase) && v.FechaReferencia.Date == r.Entrada.Date).ToList() is { Count: 1 } l ? l[0] : null
                    : null)
                ?? PorFechas(r.Entrada, r.Salida, r.Alojamiento);
            if (venta is null)
            {
                noEncontradas.Add($"Reserva {r.Id} del Excel de reservas ({r.Entrada:dd/MM/yyyy}–{r.Salida:dd/MM/yyyy})");
                continue;
            }
            var e = estado[venta.IdVentaPorFacturar];
            cruzadas.Add(venta.IdVentaPorFacturar);
            e.IdAvaibook ??= r.Id;
            porCodigo.TryAdd(r.Id, venta);
            e.Ninos = r.Ninos;
            if (e.Personas is null) { e.Personas = r.Personas; e.OrigenPersonas = OrigenOcupacion.Excel; }
            else if (e.Personas != r.Personas && r.Personas > 0)
            {
                // Manda el Excel (propietario, 2026-12-14 17:48), salvo lo apuntado a mano.
                e.PersonasDistintas = true;
                if (e.OrigenPersonas is not (OrigenOcupacion.Mano or OrigenOcupacion.Web)) { e.Personas = r.Personas; e.OrigenPersonas = OrigenOcupacion.Excel; }
            }
            e.Proponer(r.Ninos, OrigenOcupacion.Ninos);
        }

        foreach (var r in viajeros)
        {
            var venta = porCodigo.GetValueOrDefault(r.IdAvaibook) ?? PorFechas(r.Entrada, r.Salida, null);
            if (venta is null)
            {
                noEncontradas.Add($"Reserva {r.IdAvaibook} del Excel de viajeros ({r.Entrada:dd/MM/yyyy}–{r.Salida:dd/MM/yyyy})");
                continue;
            }
            var e = estado[venta.IdVentaPorFacturar];
            cruzadas.Add(venta.IdVentaPorFacturar);
            e.IdAvaibook ??= r.IdAvaibook.ToUpperInvariant();
            porCodigo.TryAdd(r.IdAvaibook, venta);
            var bebes = r.Menores(2);
            var registrados = r.Viajeros.Count;
            var menoresRegistrados = Math.Max(0, r.Menores(edadExenta) - bebes);
            // Todos registrados: tantos viajeros como personas (o tantos más como bebés, que no cuentan en las personas).
            if (e.Personas is int p && (registrados == p || registrados - bebes == p))
                e.Proponer(registrados == p ? r.Menores(edadExenta) : menoresRegistrados, OrigenOcupacion.Edad);
            else
                e.Proponer(Math.Max(e.Ninos ?? (e.OrigenMenores == OrigenOcupacion.Ninos ? e.Menores ?? 0 : 0), menoresRegistrados), OrigenOcupacion.Registro);
        }

        int porEdad = 0, porNinos = 0, sinMenores = 0, respetadas = 0, distintas = 0, completadas = 0;
        var cambios = new List<CambioOcupacion>();
        foreach (var id in cruzadas)
        {
            var e = estado[id];
            if (e.PersonasDistintas) distintas++;
            if (e.Original.Personas is null && e.Personas is not null) completadas++;
            if (e.Respetada) respetadas++;
            else if (e.Menores is 0) sinMenores++;
            else if (e.OrigenMenores == OrigenOcupacion.Edad) porEdad++;
            else if (e.OrigenMenores is OrigenOcupacion.Ninos or OrigenOcupacion.Registro) porNinos++;
            if (e.Cambia)
                cambios.Add(new CambioOcupacion(id, e.Original.Rotulo, e.Personas, e.OrigenPersonas, e.Menores, e.OrigenMenores, e.IdAvaibook));
        }
        return new AnalisisFicherosAvaibook(cruzadas.Count, porEdad, porNinos, sinMenores, respetadas, distintas, completadas, 0, noEncontradas, anuladas, cambios);
    }

    private static string Normalizar(string? texto) => string.Join(' ', (texto ?? "").ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Estado de trabajo de una venta mientras se analizan los dos ficheros.</summary>
    private sealed class Estado(VentaPorFacturar v)
    {
        public VentaPorFacturar Original { get; } = v;
        public int? Personas { get; set; } = v.Personas;
        public string? OrigenPersonas { get; set; } = v.OrigenPersonas;
        public int? Menores { get; private set; } = v.Menores;
        public string? OrigenMenores { get; private set; } = v.OrigenMenores;
        public string? IdAvaibook { get; set; } = v.IdAvaibook;
        public int? Ninos { get; set; }
        public bool PersonasDistintas { get; set; }

        /// <summary>Los menores apuntados a mano no coinciden con lo que dicen los ficheros: se dejan.</summary>
        public bool Respetada { get; private set; }

        /// <summary>Pone unos menores si su origen es al menos tan fiable como el que hay; lo apuntado a mano no se toca.</summary>
        public void Proponer(int menores, string origen)
        {
            if (Personas is int p && menores > p) menores = p;
            if (OrigenMenores == OrigenOcupacion.Mano)
            {
                if (Menores != menores) Respetada = true;
                return;
            }
            if (OrigenOcupacion.RangoMenores(origen) < OrigenOcupacion.RangoMenores(OrigenMenores)) return;
            Menores = menores;
            OrigenMenores = origen;
        }

        public bool Cambia => Personas != Original.Personas || OrigenPersonas != Original.OrigenPersonas || Menores != Original.Menores
                              || OrigenMenores != Original.OrigenMenores || !string.Equals(IdAvaibook, Original.IdAvaibook, StringComparison.OrdinalIgnoreCase);
    }
}
