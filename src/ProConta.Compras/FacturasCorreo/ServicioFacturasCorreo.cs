using System.Diagnostics;
using System.Globalization;
using ProConta.Compras.Facturas;
using ProConta.Compras.Integraciones;
using ProConta.Compras.Reconocimiento;
using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.FacturasCorreo;

/// <summary>Qué pasa con un PDF del correo (integraciones/eudora-quickmail 2026-12-07, maqueta v1).</summary>
public enum EstadoPdfCorreo
{
    /// <summary>Falta en Facturas recibidas.</summary>
    Nueva,
    /// <summary>Mismo proveedor y número que una ya registrada, con otro PDF.</summary>
    PosibleDuplicada,
    /// <summary>PDF sin texto nativo (escaneado): se leerá con el OCR al traerlo.</summary>
    SinTexto,
    /// <summary>Sin NIF de proveedor ni total, o sin palabras de factura: presupuesto, albarán, publicidad…</summary>
    NoPareceFactura,
    /// <summary>QuickMail no da el fichero (no está en el disco o es mayor que el tamaño máximo).</summary>
    NoDisponible,
    /// <summary>Traída en esta sesión: registrada sin contabilizar.</summary>
    Traida,
    /// <summary>El mismo PDF (misma huella) ya está en Facturas recibidas o en la carpeta de compras.</summary>
    YaRegistrada,
    /// <summary>Descartada por el operador: no se vuelve a proponer.</summary>
    Descartada,
}

/// <summary>Lo que el reconocimiento (sin OCR) ha leído de un PDF del correo.</summary>
public sealed record LecturaPdfCorreo(string? Proveedor, bool ProveedorNuevo, string? Nif, string? Numero, DateTime? Fecha,
    decimal? Base, decimal? Iva, decimal? Retencion, decimal? Total, decimal? Confianza, bool Intracomunitario);

/// <summary>
/// Un PDF distinto del barrido: el correo más reciente que lo trae (y cuántos más), su huella MD5 y su estado. La clave es el MD5 o, si no se ha
/// podido leer el fichero, la del correo y el adjunto.
/// </summary>
public sealed class PdfCorreo
{
    public required string Clave { get; init; }
    public string? Md5 { get; init; }
    public required CorreoEncontrado Correo { get; init; }
    public required AdjuntoCorreo Adjunto { get; init; }
    /// <summary>Ruta del fichero en el disco de QuickMail, si la da.</summary>
    public string? RutaLocal { get; init; }
    /// <summary>Copia temporal de trabajo (la que se lee y se trae).</summary>
    public string? RutaTemporal { get; internal set; }
    /// <summary>Otros correos con el mismo PDF (reenvíos, copias en varias carpetas o cuentas).</summary>
    public int OtrosCorreos { get; internal set; }
    public EstadoPdfCorreo Estado { get; internal set; }
    public LecturaPdfCorreo? Lectura { get; internal set; }
    /// <summary>Explicación del estado: la factura registrada o duplicada, el motivo del descarte o por qué no está disponible.</summary>
    public string? Nota { get; internal set; }
    /// <summary>Factura de compra que ya tiene este PDF, la del mismo número (posible duplicada) o la traída.</summary>
    public int? IdRegistro { get; internal set; }

    /// <summary>La ruta que se abre o se copia: la de QuickMail si existe; si no, la copia temporal.</summary>
    public string? Ruta => RutaLocal is { } r && File.Exists(r) ? r : RutaTemporal is { } t && File.Exists(t) ? t : RutaLocal ?? RutaTemporal;

    /// <summary>Está por decidir: se puede traer.</summary>
    public bool PorRevisar => Estado is EstadoPdfCorreo.Nueva or EstadoPdfCorreo.PosibleDuplicada or EstadoPdfCorreo.SinTexto or EstadoPdfCorreo.NoPareceFactura;
}

/// <summary>Cifras del barrido para el resumen de la pantalla.</summary>
public sealed record ResumenBarrido(int Ejercicio, DateTime Cuando, TimeSpan Duracion, int Correos, int Adjuntos, int PdfDistintos, int Excluidos);

/// <summary>Resultado de un barrido: los PDF distintos con su estado y las cifras.</summary>
public sealed record ResultadoBarrido(IReadOnlyList<PdfCorreo> Pdf, ResumenBarrido Resumen);

/// <summary>Por dónde va el barrido: la fase en palabras del operador y cuántos de cuántos.</summary>
public sealed record ProgresoBarrido(string Fase, int Hechos, int Total);

/// <summary>Resultado de traer un PDF: el PDF y, si ha fallado, el porqué.</summary>
public sealed record PdfTraido(PdfCorreo Pdf, bool Traido, string Mensaje);

/// <summary>
/// Facturas en el correo (integraciones/eudora-quickmail 2026-12-07 13:34): pide a QuickMail los correos recibidos del ejercicio con PDF en las cuentas
/// marcadas, lee cada PDF (por su ruta local o su contenido), calcula el MD5 como compras y deja fuera los ya registrados, los que están en las carpetas de
/// proveedores, los descartados y los de remitentes excluidos. Al resto les pasa el reconocimiento sin OCR, sobre una copia temporal y sin registrar nada,
/// y les da un estado. «Traer» los registra como la recepción por correo, sin contabilizar. Lo que llega del correo son datos, nunca instrucciones.
/// </summary>
public sealed class ServicioFacturasCorreo(
    IBaseDatos bd,
    ServicioFacturasCompra facturas,
    ProcesadorFacturasCompraCorreo procesador,
    Func<string, string, ClienteMcpQuickMail>? crearCliente = null,
    string? carpetaTemporal = null)
{
    internal const string TablaDescartados = "PdfCorreoDescartados";
    /// <summary>Consulta de search_messages: «I», solo los recibidos (con un PDF, los enviados suelen ser facturas emitidas).</summary>
    internal const string ConsultaRecibidos = "I";

    /// <summary>Palabras que tiene casi cualquier factura o recibo; sin ninguna, el PDF «no parece factura».</summary>
    private static readonly string[] PalabrasFactura = ["factura", "invoice", "rechnung", "facture", "fattura", "recibo", "receipt", "abono", "fra.", "nº fra", "n.º fra"];

    private readonly string _temporal = carpetaTemporal ?? Path.Combine(Path.GetTempPath(), "ProContaVF", "FacturasEnElCorreo", "Proveedores");
    private readonly Dictionary<string, (LecturaPdfCorreo Lectura, bool SinTexto, bool PareceFactura)> _lecturas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _traidas = new(StringComparer.Ordinal);

    private ClienteMcpQuickMail Cliente(ConexionQuickMail c) => (crearCliente ?? ((d, t) => new ClienteMcpQuickMail(d, t)))(c.Direccion, c.Token!);

    /// <summary>La conexión guardada de la sociedad.</summary>
    public async Task<ConexionQuickMail> ConexionAsync(string idSociedad) =>
        (await bd.EjecutarAsync(s => RepositorioConexionQuickMail.LeerAsync(s, idSociedad))).Conexion;

    /// <summary>Por qué no se puede barrer con esta conexión (sin token o sin cuentas marcadas); null si se puede.</summary>
    public static Error? Incompleta(ConexionQuickMail c) =>
        c.Token is null
            ? new Error("QuickMail.SinConexion", c.TokenIlegible ? "No puedo leer el token de QuickMail guardado en este equipo." : "Falta configurar la conexión con Eudora QuickMail.", null,
                "Sin la dirección y el token de lectura no puedo pedir a QuickMail los correos.",
                $"Pulsa «Conexión…» (o ve a {ErroresQuickMail.RutaConexion}), pega el token de QuickMail, guarda, pulsa «Probar la conexión» y marca las cuentas que reciben facturas.")
            : c.CuentasRevisadas.Count == 0
                ? new Error("QuickMail.SinCuentas", "No hay ninguna cuenta de QuickMail marcada para revisar.", null,
                    "Solo se buscan facturas en las cuentas marcadas, para no leer las personales.",
                    $"Pulsa «Conexión…», «Probar la conexión», marca las cuentas donde llegan facturas de proveedores y guarda.")
                : null;

    /// <summary>
    /// El barrido del ejercicio de <paramref name="ctx"/>. Un fallo de conexión con QuickMail o de la BD lo devuelve como error (sin lista); un PDF que
    /// no se puede leer queda como «No disponible» y no para a los demás.
    /// </summary>
    public async Task<Resultado<ResultadoBarrido>> BarrerAsync(ContextoSociedadEjercicio ctx, IProgress<ProgresoBarrido>? progreso = null, CancellationToken cancelacion = default)
    {
        var reloj = Stopwatch.StartNew();
        var con = await ConexionAsync(ctx.IdSociedad);
        if (Incompleta(con) is { } incompleta) return Resultado<ResultadoBarrido>.Fallo(incompleta);
        var desde = new DateTime(ctx.Ejercicio, 1, 1);
        var hasta = new DateTime(ctx.Ejercicio, 12, 31);
        var cliente = Cliente(con);

        // 1. Correos recibidos del ejercicio con PDF, cuenta a cuenta, sin repetir el mismo correo (Message-ID o cuenta, carpeta e id).
        var correos = new Dictionary<string, CorreoEncontrado>(StringComparer.Ordinal);
        try
        {
            foreach (var cuenta in con.CuentasRevisadas)
            {
                int? offset = 0;
                while (offset is int o)
                {
                    cancelacion.ThrowIfCancellationRequested();
                    progreso?.Report(new ProgresoBarrido($"Buscando en QuickMail los correos de {ctx.Ejercicio} con PDF ({con.TextoCuenta(cuenta)})…", correos.Count, 0));
                    var pagina = await cliente.BuscarAsync(cuenta, desde, hasta, "pdf", o, ConsultaRecibidos, 100, cancelacion);
                    foreach (var c in pagina.Correos) correos.TryAdd(c.Clave, c);
                    offset = pagina.HayMas && pagina.Siguiente is int sig && sig > o ? sig : null;
                }
            }
        }
        catch (Exception ex) when (ex is ExcepcionQuickMail or ArgumentException)
        {
            return Resultado<ResultadoBarrido>.Fallo(ErroresQuickMail.Explicar(ex, "Facturas en el correo"));
        }

        // 2. Lo que ya sabe ProContaVF: registradas, carpetas de proveedores, descartadas y remitentes excluidos.
        progreso?.Report(new ProgresoBarrido("Comparando con Facturas recibidas…", 0, 0));
        var (registradas, porNumero, descartados) = await bd.EjecutarAsync(async s =>
            (await RegistradasAsync(s), await PorNumeroAsync(s, ctx.IdSociedad), await DescartadosAsync(s, ctx.IdSociedad)), cancelacion);
        var enCarpetas = new HashSet<string>(StringComparer.Ordinal);
        var carpeta = await facturas.BuscarPdfNuevosAsync(ctx, cancelacion);
        if (carpeta.EsCorrecto) enCarpetas.UnionWith(carpeta.Valor.Select(p => p.Md5));
        var excluidos = con.RemitentesExcluidos.ToHashSet(StringComparer.Ordinal);
        var proveedores = await facturas.ProveedoresAsync(ctx, cancelacion);

        // 3. Cada adjunto PDF: el fichero, su MD5 y su estado.
        var adjuntos = correos.Values.OrderByDescending(c => c.Fecha ?? DateTimeOffset.MinValue)
            .SelectMany(c => c.Adjuntos.Where(EsPdf).Select(a => (Correo: c, Adjunto: a))).ToList();
        var pdf = new Dictionary<string, PdfCorreo>(StringComparer.Ordinal);
        var excluidosN = 0;
        var maximo = (long)Math.Max(1, con.TamanoMaximoMiB) * 1024 * 1024;
        Directory.CreateDirectory(_temporal);
        for (var i = 0; i < adjuntos.Count; i++)
        {
            cancelacion.ThrowIfCancellationRequested();
            var (correo, adjunto) = adjuntos[i];
            progreso?.Report(new ProgresoBarrido($"Leyendo los PDF de {ctx.Ejercicio}…", i, adjuntos.Count));
            if (excluidos.Contains(correo.Remitente)) { excluidosN++; continue; }
            var claveAdjunto = $"k:{correo.Clave}|{adjunto.Id}";
            if (adjunto.Tamano > maximo)
            {
                pdf.TryAdd(claveAdjunto, new PdfCorreo
                {
                    Clave = claveAdjunto, Correo = correo, Adjunto = adjunto, Estado = EstadoPdfCorreo.NoDisponible,
                    Nota = $"Ocupa {Mib(adjunto.Tamano)}, más que el tamaño máximo ({con.TamanoMaximoMiB} MiB): no se ha comparado. Si es una factura, sube el tamaño en {ErroresQuickMail.RutaConexion} o guárdalo a mano en la carpeta de compras.",
                });
                continue;
            }
            FicheroAdjunto fichero;
            try
            {
                fichero = await cliente.AdjuntoAsync(correo.Cuenta, correo.Carpeta, correo.Id, adjunto.Id, cancelacion);
            }
            catch (ExcepcionQuickMail ex) when (ex.Fallo == FalloQuickMail.ErrorHerramienta)
            {
                pdf.TryAdd(claveAdjunto, new PdfCorreo
                {
                    Clave = claveAdjunto, Correo = correo, Adjunto = adjunto, Estado = EstadoPdfCorreo.NoDisponible,
                    Nota = "QuickMail aún no tiene este PDF en el disco (no lo ha descargado). Abre el correo en QuickMail para que lo descargue y pulsa «Buscar de nuevo».",
                });
                continue;
            }
            catch (Exception ex) when (ex is ExcepcionQuickMail)
            {
                return Resultado<ResultadoBarrido>.Fallo(ErroresQuickMail.Explicar(ex, "Facturas en el correo"));
            }
            byte[]? bytes = null;
            try
            {
                if (fichero.RutaLocal is { } ruta && File.Exists(ruta)) bytes = await File.ReadAllBytesAsync(ruta, cancelacion);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            bytes ??= fichero.Contenido;
            if (bytes is null)
            {
                pdf.TryAdd(claveAdjunto, new PdfCorreo
                {
                    Clave = claveAdjunto, Correo = correo, Adjunto = adjunto, RutaLocal = fichero.RutaLocal, Estado = EstadoPdfCorreo.NoDisponible,
                    Nota = "No puedo leer el PDF: QuickMail no lo tiene en el disco y no lo entrega entero. Abre el correo en QuickMail y pulsa «Buscar de nuevo».",
                });
                continue;
            }
            var md5 = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(bytes)).ToLowerInvariant();
            if (pdf.TryGetValue(md5, out var visto)) { visto.OtrosCorreos++; continue; }
            var temporal = Path.Combine(_temporal, md5 + ".pdf");
            if (!File.Exists(temporal)) await File.WriteAllBytesAsync(temporal, bytes, cancelacion);
            var p = new PdfCorreo { Clave = md5, Md5 = md5, Correo = correo, Adjunto = adjunto, RutaLocal = fichero.RutaLocal, RutaTemporal = temporal };
            pdf[md5] = p;
            await ClasificarAsync(ctx, p, registradas, enCarpetas, descartados, porNumero, proveedores, cancelacion);
        }
        progreso?.Report(new ProgresoBarrido("Barrido terminado.", adjuntos.Count, adjuntos.Count));
        var lista = pdf.Values.OrderByDescending(x => x.Correo.Fecha ?? DateTimeOffset.MinValue).ToList();
        return Resultado<ResultadoBarrido>.Correcto(new ResultadoBarrido(lista,
            new ResumenBarrido(ctx.Ejercicio, DateTime.Now, reloj.Elapsed, correos.Count, adjuntos.Count, lista.Count(x => x.Md5 is not null), excluidosN)));
    }

    private async Task ClasificarAsync(ContextoSociedadEjercicio ctx, PdfCorreo p, IReadOnlyDictionary<string, Registrada> registradas, IReadOnlySet<string> enCarpetas,
        IReadOnlyDictionary<string, string> descartados, IReadOnlyDictionary<string, Registrada> porNumero, IReadOnlyList<ProveedorFicha> proveedores, CancellationToken cancelacion)
    {
        var md5 = p.Md5!;
        if (registradas.TryGetValue(md5, out var reg))
        {
            p.IdRegistro = reg.IdRegistro;
            p.Estado = _traidas.ContainsKey(md5) ? EstadoPdfCorreo.Traida : EstadoPdfCorreo.YaRegistrada;
            p.Nota = p.Estado == EstadoPdfCorreo.Traida
                ? "Traída: registrada en Facturas recibidas sin contabilizar. Revísala y contabilízala allí."
                : $"Ya está en Facturas recibidas: {reg.Texto}.";
            return;
        }
        if (enCarpetas.Contains(md5))
        {
            p.Estado = EstadoPdfCorreo.YaRegistrada;
            p.Nota = "Ya está en la carpeta de compras del ejercicio, sin registrar: lo registrará «Buscar PDF nuevos» de Facturas recibidas.";
            return;
        }
        if (descartados.TryGetValue(md5, out var motivo))
        {
            p.Estado = EstadoPdfCorreo.Descartada;
            p.Nota = $"Descartada: {motivo}. «Volver a mostrar» la devuelve a Por revisar.";
            return;
        }
        if (!_lecturas.TryGetValue(md5, out var leida))
        {
            try
            {
                var (reconocida, factura, ficha) = await facturas.LeerSinOcrAsync(ctx, p.RutaTemporal!, proveedores, cancelacion);
                var r = reconocida.Lectura;
                var nif = factura.NifProveedor;
                var nombre = ficha?.NombreCompleto ?? (string.IsNullOrWhiteSpace(r.ProveedorIdentificado) ? null : r.ProveedorIdentificado.Trim());
                var lectura = new LecturaPdfCorreo(nombre, ficha is null && nif is not null, nif, string.IsNullOrWhiteSpace(factura.NumeroFactura) ? null : factura.NumeroFactura,
                    factura.Fecha, factura.BaseImponible, factura.CuotaIva, factura.ImporteRetencion, factura.ImporteTotal,
                    r.RequiereOcr ? null : reconocida.Confianza, factura.Operacion != OperacionCompra.Nacional && (factura.CuotaIva ?? 0m) == 0m);
                var texto = reconocida.Texto ?? "";
                leida = (lectura, r.RequiereOcr, PalabrasFactura.Any(w => texto.Contains(w, StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos)
            {
                leida = (new LecturaPdfCorreo(null, false, null, null, null, null, null, null, null, null, false), false, false);
            }
            _lecturas[md5] = leida;
        }
        p.Lectura = leida.Lectura;
        var l = leida.Lectura;
        if (leida.SinTexto)
        {
            p.Estado = EstadoPdfCorreo.SinTexto;
            p.Nota = "PDF sin texto. No se ha leído para no gastar OCR: al traerlo se lee con el OCR de AWS (coste por página) y se queda en Facturas recibidas para revisar.";
        }
        else if (l.Total is null || (l.Nif is null && l.Numero is null) || !leida.PareceFactura)
        {
            // Sin total, sin NIF ni número, o sin ninguna palabra de factura: presupuestos, albaranes, entradas, condiciones… (prueba real 2026-12-07:
            // exigir también el NIF dejaba aquí facturas de tiendas que no lo ponen legible).
            p.Estado = EstadoPdfCorreo.NoPareceFactura;
            p.Nota = "No se ha encontrado un total con NIF o número de factura. Puede ser un presupuesto, un albarán o publicidad. Descártalo o, si es una factura, tráelo igualmente.";
        }
        else if (l is { Nif: { } nifLeido, Numero: { } num } && porNumero.TryGetValue(ClaveNumero(nifLeido, num), out var mismo))
        {
            p.Estado = EstadoPdfCorreo.PosibleDuplicada;
            p.IdRegistro = mismo.IdRegistro;
            p.Nota = $"Ya hay una factura de este proveedor con el número {num}: {mismo.Texto} (otro PDF). Si es la misma, descártala; si es otra (p. ej. una rectificativa), tráela.";
        }
        else
        {
            p.Estado = EstadoPdfCorreo.Nueva;
            p.Nota = null;
        }
    }

    internal static bool EsPdf(AdjuntoCorreo a) =>
        a.Nombre.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || string.Equals(a.TipoMime, "application/pdf", StringComparison.OrdinalIgnoreCase);

    internal static string ClaveNumero(string nif, string numero) =>
        new string(nif.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray()).TrimStart() is var n && n.Length > 9 && n.StartsWith("ES", StringComparison.Ordinal) ? n[2..] + "|" + Num(numero) : n + "|" + Num(numero);

    private static string Num(string numero) => new(numero.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static string Mib(long bytes) => (bytes / 1024m / 1024m).ToString("0.0", CultureInfo.GetCultureInfo("es-ES")) + " MiB";

    // ---------- lo que ya sabe ProContaVF ----------

    internal sealed record Registrada(int IdRegistro, string Texto);

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    private static Registrada Leer(IFilaDatos r)
    {
        var numero = r.Texto("NumeroFactura")?.Trim();
        var fecha = r.FechaNula("Fecha");
        var asiento = r.EnteroNulo("IdAsientoContable");
        var texto = $"{(string.IsNullOrWhiteSpace(numero) ? "sin número" : numero)}{(fecha is { } f ? " del " + f.ToString("dd/MM/yyyy", Es) : "")}"
                    + $" · {r.Texto("Sociedad")?.Trim()}/{r.Texto("Ejercicio")?.Trim()}"
                    + (r.Logico("Exportada") ? asiento is int a ? $" · contabilizada (asiento {a})" : " · contabilizada" : " · sin contabilizar");
        return new Registrada(r.Entero("IdRegistro"), texto);
    }

    /// <summary>Facturas de compra por MD5 (de cualquier sociedad, como Md5RegistradosAsync).</summary>
    private static async Task<IReadOnlyDictionary<string, Registrada>> RegistradasAsync(ISesionDatos s)
    {
        var filas = await s.ConsultarAsync("SELECT MD5, IdRegistro, NumeroFactura, Fecha, Sociedad, Ejercicio, Exportada, IdAsientoContable FROM FacturasCompra WHERE MD5 Is Not Null",
            r => (Md5: r.Texto("MD5")!.Trim().ToLowerInvariant(), Reg: Leer(r)));
        var d = new Dictionary<string, Registrada>(StringComparer.Ordinal);
        foreach (var f in filas) d.TryAdd(f.Md5, f.Reg);
        return d;
    }

    /// <summary>Facturas de compra de la sociedad por NIF y número, para «Posible duplicada».</summary>
    private static async Task<IReadOnlyDictionary<string, Registrada>> PorNumeroAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync("SELECT NIF, IdRegistro, NumeroFactura, Fecha, Sociedad, Ejercicio, Exportada, IdAsientoContable FROM FacturasCompra " +
                                           "WHERE Sociedad = ? AND NIF Is Not Null AND NumeroFactura Is Not Null",
            r => (Clave: ClaveNumero(r.Texto("NIF") ?? "", r.Texto("NumeroFactura") ?? ""), Reg: Leer(r)), idSociedad);
        var d = new Dictionary<string, Registrada>(StringComparer.Ordinal);
        foreach (var f in filas.Where(f => !f.Clave.StartsWith('|') && !f.Clave.EndsWith('|'))) d.TryAdd(f.Clave, f.Reg);
        return d;
    }

    private static async Task<IReadOnlyDictionary<string, string>> DescartadosAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync($"SELECT Md5, Motivo, Operador, FechaHora FROM {TablaDescartados} WHERE IdSociedad = ?",
            r => (Md5: r.Texto("Md5")!.Trim().ToLowerInvariant(), Texto: $"{r.Texto("Motivo")} ({r.Texto("Operador")}, {r.FechaNula("FechaHora"):dd/MM/yyyy})"), idSociedad);
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in filas) d.TryAdd(f.Md5, f.Texto);
        return d;
    }

    // ---------- acciones ----------

    /// <summary>Descarta los PDF con su motivo; con <paramref name="excluirRemitentes"/>, además no se proponen más PDF de sus remitentes.</summary>
    public async Task DescartarAsync(string idSociedad, IReadOnlyList<PdfCorreo> pdf, string motivo, bool excluirRemitentes, Actor actor)
    {
        var ahora = DateTime.Now;
        motivo = Recortar(motivo.Trim(), 255)!;
        await bd.EnTransaccionAsync(async s =>
        {
            foreach (var p in pdf.Where(p => p.Md5 is not null))
            {
                await s.EjecutarAsync($"DELETE FROM {TablaDescartados} WHERE IdSociedad = ? AND Md5 = ?", idSociedad, p.Md5);
                await s.EjecutarAsync($"INSERT INTO {TablaDescartados} (IdSociedad, Md5, NombrePdf, Remitente, Asunto, FechaCorreo, Motivo, FechaHora, Operador) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    idSociedad, p.Md5, Recortar(p.Adjunto.Nombre, 255), Recortar(p.Correo.Remitente, 255), Recortar(p.Correo.Asunto, 255),
                    p.Correo.Fecha?.LocalDateTime, motivo, ahora, Recortar(actor.Nombre, 100));
            }
            if (excluirRemitentes)
            {
                var actuales = (await RepositorioConexionQuickMail.RemitentesAsync(s, idSociedad)).ToHashSet(StringComparer.Ordinal);
                foreach (var remitente in pdf.Select(p => p.Correo.Remitente).Where(r => r.Length > 0).Distinct(StringComparer.Ordinal).Where(r => !actuales.Contains(r)))
                    await s.EjecutarAsync($"INSERT INTO {RepositorioConexionQuickMail.TablaRemitentes} (IdSociedad, Remitente, Motivo, FechaHora, Operador) VALUES (?, ?, ?, ?, ?)",
                        idSociedad, Recortar(remitente, 255), motivo, ahora, Recortar(actor.Nombre, 100));
            }
            return true;
        });
        foreach (var p in pdf.Where(p => p.Md5 is not null))
        {
            p.Estado = EstadoPdfCorreo.Descartada;
            p.Nota = $"Descartada: {motivo} ({actor.Nombre}, {ahora:dd/MM/yyyy}). «Volver a mostrar» la devuelve a Por revisar.";
        }
    }

    /// <summary>Quita la marca de descartado: vuelven al estado que les da el reconocimiento.</summary>
    public async Task VolverAMostrarAsync(ContextoSociedadEjercicio ctx, IReadOnlyList<PdfCorreo> pdf, CancellationToken cancelacion = default)
    {
        var descartados = pdf.Where(p => p.Md5 is not null && p.Estado == EstadoPdfCorreo.Descartada).ToList();
        if (descartados.Count == 0) return;
        await bd.EnTransaccionAsync(async s =>
        {
            foreach (var p in descartados) await s.EjecutarAsync($"DELETE FROM {TablaDescartados} WHERE IdSociedad = ? AND Md5 = ?", ctx.IdSociedad, p.Md5);
            return true;
        }, cancelacion);
        var (registradas, porNumero) = await bd.EjecutarAsync(async s => (await RegistradasAsync(s), await PorNumeroAsync(s, ctx.IdSociedad)), cancelacion);
        var proveedores = await facturas.ProveedoresAsync(ctx, cancelacion);
        foreach (var p in descartados)
        {
            if (p.RutaTemporal is null || !File.Exists(p.RutaTemporal)) { p.Estado = EstadoPdfCorreo.Nueva; p.Nota = "Pulsa «Buscar de nuevo» para volver a leerlo."; continue; }
            await ClasificarAsync(ctx, p, registradas, new HashSet<string>(), new Dictionary<string, string>(), porNumero, proveedores, cancelacion);
        }
    }

    /// <summary>
    /// Trae los PDF a Facturas recibidas como la recepción por correo: copia a la raíz «&lt;ejercicio&gt;\Proveedores» (en pruebas, a datospruebas\externas),
    /// reconoce (con OCR si hace falta), registra con alta automática del proveedor y lo mueve a su carpeta. Nunca contabiliza. Uno que falla no para a los demás.
    /// </summary>
    public async Task<IReadOnlyList<PdfTraido>> TraerAsync(ContextoSociedadEjercicio ctx, IReadOnlyList<PdfCorreo> pdf, IProgress<ProgresoBarrido>? progreso = null,
        CancellationToken cancelacion = default)
    {
        var resultado = new List<PdfTraido>();
        for (var i = 0; i < pdf.Count; i++)
        {
            cancelacion.ThrowIfCancellationRequested();
            var p = pdf[i];
            progreso?.Report(new ProgresoBarrido($"Trayendo {p.Adjunto.Nombre}…", i, pdf.Count));
            var ruta = p.RutaTemporal is { } t && File.Exists(t) ? t : p.Ruta;
            if (ruta is null || !File.Exists(ruta))
            {
                resultado.Add(new PdfTraido(p, false, $"{p.Adjunto.Nombre}: ya no encuentro el PDF. Pulsa «Buscar de nuevo» y vuelve a traerlo."));
                continue;
            }
            ResultadoFacturaRecibida r;
            try
            {
                r = await procesador.RegistrarSinContabilizarAsync(ctx, ruta, p.Adjunto.Nombre, cancelacion);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                resultado.Add(new PdfTraido(p, false, $"{p.Adjunto.Nombre}: no he podido copiarlo a la carpeta de compras ({(ex is UnauthorizedAccessException ? "no tengo permiso para escribir en ella" : "la carpeta no responde o el fichero está en uso")}). Comprueba que la carpeta compartida está conectada y vuelve a traerlo."));
                continue;
            }
            if (r.IdFacturaCompra is int id)
            {
                p.IdRegistro = id;
                p.Estado = EstadoPdfCorreo.Traida;
                p.Nota = "Traída: registrada en Facturas recibidas sin contabilizar. Revísala y contabilízala allí.";
                if (p.Md5 is { } md5) _traidas[md5] = id;
                resultado.Add(new PdfTraido(p, true, r.Explicacion));
            }
            else resultado.Add(new PdfTraido(p, false, $"{p.Adjunto.Nombre}: {r.Explicacion}"));
        }
        progreso?.Report(new ProgresoBarrido("Hecho.", pdf.Count, pdf.Count));
        return resultado;
    }

    /// <summary>El correo entero del PDF, sin marcarlo como leído.</summary>
    public async Task<Resultado<CorreoCompleto>> CorreoAsync(string idSociedad, PdfCorreo p, CancellationToken cancelacion = default)
    {
        var con = await ConexionAsync(idSociedad);
        if (Incompleta(con) is { } e && con.Token is null) return Resultado<CorreoCompleto>.Fallo(e);
        try
        {
            return Resultado<CorreoCompleto>.Correcto(await Cliente(con).CorreoAsync(p.Correo.Cuenta, p.Correo.Carpeta, p.Correo.Id, 30000, cancelacion));
        }
        catch (Exception ex) when (ex is ExcepcionQuickMail or ArgumentException)
        {
            return Resultado<CorreoCompleto>.Fallo(ErroresQuickMail.Explicar(ex, p.Adjunto.Nombre));
        }
    }

    private static string? Recortar(string? t, int n) => t is null ? null : t.Length > n ? t[..n] : t;
}
