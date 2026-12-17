using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Ficheros;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Facturas;

/// <summary>Un PDF que ha cambiado de sitio y las facturas que lo usan.</summary>
public sealed record PdfReubicado(string Origen, string Destino, IReadOnlyList<int> Facturas);

/// <summary>
/// Resultado de «Cambiar carpeta…» o «Cambiar nombre de carpeta…» (compras/pantallas 2026-12-12): los PDF que han cambiado de sitio,
/// cuántas facturas tienen ya la ruta nueva y lo que no se ha podido hacer, con qué hacer.
/// </summary>
public sealed record CambioCarpetaPdf(IReadOnlyList<PdfReubicado> Movidos, int FacturasActualizadas, IReadOnlyList<string> Avisos, string Destino);

/// <summary>
/// Cambiar la carpeta del PDF de una factura de compra y renombrar la carpeta que lo contiene (compras/pantallas 2026-12-12). Las rutas se
/// actualizan en todas las facturas que usan los PDF afectados (también las antiguas del ERP, que se localizan como en la lista), en el gestor
/// documental y, al renombrar una carpeta de proveedor, en las plantillas aprendidas. Si la BD falla, los ficheros vuelven a su sitio.
/// En el entorno de pruebas, un PDF de una carpeta de producción no se mueve: se copia a datospruebas\externas, como al mover desde la raíz.
/// </summary>
public sealed partial class ServicioFacturasCompra
{
    /// <summary>Código del fallo de «Cambiar nombre de carpeta…» cuando ya hay una carpeta con el nombre nuevo: la pantalla pregunta si fusionarlas.</summary>
    public const string CodigoCarpetaYaExiste = "Compras.CarpetaYaExiste";

    /// <summary>Subcarpetas de la carpeta de compras (hasta dos niveles), relativas a ella y ordenadas, para proponerlas en «Cambiar carpeta…».</summary>
    public static IReadOnlyList<string> Subcarpetas(string carpetaCompras)
    {
        if (string.IsNullOrWhiteSpace(carpetaCompras) || !Directory.Exists(carpetaCompras)) return [];
        var raiz = Path.TrimEndingDirectorySeparator(carpetaCompras);
        try
        {
            return Directory.EnumerateDirectories(raiz, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true })
                .Select(d => d[(raiz.Length + 1)..])
                .OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Carpeta relativa escrita por el operador, limpia: cada tramo sin caracteres que Windows no admite ni espacios o puntos al final, sin «.» ni «..»
    /// y sin «\» al principio ni al final. Falla si queda vacía o es una ruta completa.
    /// </summary>
    public static Resultado<string> CarpetaRelativa(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (t.Length > 1 && (Path.IsPathFullyQualified(t) || t.StartsWith(@"\\", StringComparison.Ordinal) || t[1] == ':'))
            return Resultado<string>.Fallo(new Error("Compras.CarpetaCompleta", "Escribe la carpeta relativa a la carpeta de compras del ejercicio, no una ruta completa.",
                t, null, "Por ejemplo «AMAZON» o «AMAZON\\Devoluciones»."));
        var tramos = t.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim()).Where(p => p.Length > 0 && p != "." && p != "..")
            .Select(NombreTramo).Where(p => p.Length > 0).ToList();
        if (tramos.Count == 0)
            return Resultado<string>.Fallo(new Error("Compras.CarpetaVacia", "Escribe el nombre de la carpeta a la que quieres mover el PDF.", null, null,
                "Por ejemplo «AMAZON» o «AMAZON\\Devoluciones»; si no existe, la creo."));
        return Resultado<string>.Correcto(string.Join('\\', tramos));
    }

    /// <summary>Nombre nuevo de una carpeta: un solo tramo limpio (sin «\»).</summary>
    public static Resultado<string> NombreCarpetaNuevo(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (t.IndexOfAny(['\\', '/']) >= 0)
            return Resultado<string>.Fallo(new Error("Compras.NombreConBarra", "El nombre de la carpeta no puede llevar «\\» ni «/».", t, null,
                "Escribe solo el nombre nuevo; para llevar el PDF a otra carpeta usa «Cambiar carpeta…»."));
        var limpio = NombreTramo(t);
        if (limpio.Length == 0 || limpio is "." or "..")
            return Resultado<string>.Fallo(new Error("Compras.NombreVacio", "Escribe el nombre nuevo de la carpeta.", null, null, "Escribe un nombre en el campo y vuelve a pulsar Aceptar."));
        return Resultado<string>.Correcto(limpio);
    }

    private static string NombreTramo(string tramo)
    {
        var limpio = new string(tramo.Select(c => Path.GetInvalidFileNameChars().Contains(c) || "<>:\"|?*".Contains(c) ? ' ' : c).ToArray());
        return string.Join(' ', limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
    }

    /// <summary>
    /// «Cambiar carpeta…»: mueve el PDF de cada factura a <paramref name="carpetaRelativa"/> dentro de la carpeta de compras de su ejercicio
    /// (creándola si no existe; con otro PDF del mismo nombre, « (2)»…) y graba la ruta nueva en todas las facturas que usan ese PDF.
    /// Las que no se pueden mover (sin PDF, ya están allí, PDF abierto) se dicen en los avisos y no detienen a las demás.
    /// </summary>
    public async Task<Resultado<CambioCarpetaPdf>> CambiarCarpetaAsync(IReadOnlyList<int> idsRegistro, string carpetaRelativa, CancellationToken cancelacion = default)
    {
        var rel = CarpetaRelativa(carpetaRelativa);
        if (!rel.EsCorrecto) return Resultado<CambioCarpetaPdf>.Fallo(rel.Errores);
        var movidos = new List<PdfReubicado>();
        var avisos = new List<string>();
        var actualizadas = 0;
        var hechos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string destinoMostrado = rel.Valor;
        foreach (var id in idsRegistro.Distinct())
        {
            cancelacion.ThrowIfCancellationRequested();
            var f = await CargarAsync(id, cancelacion);
            if (f is null) { avisos.Add($"La factura {id} ya no existe: puede que otro puesto la haya eliminado."); continue; }
            var origen = f.RutaPdf;
            if (hechos.Contains(origen)) continue; // otra seleccionada con el mismo PDF: ya se ha movido con la primera
            if (string.IsNullOrWhiteSpace(origen) || !File.Exists(origen))
            {
                avisos.Add($"{f.Rotulo}: no encuentro su PDF ({(origen.Length == 0 ? "no tiene ruta" : origen)}); vuelve a dejarlo en la carpeta de compras y pulsa F5.");
                continue;
            }
            origen = Path.GetFullPath(origen);
            var carpetaEjercicio = await bd.EjecutarAsync(async s => await CarpetaAsync(s, await RaizAsync(s, f.Ejercicio.IdSociedad), f.Ejercicio), cancelacion);
            if (carpetaEjercicio is null)
            {
                avisos.Add($"{f.Rotulo}: la empresa no tiene carpeta de documentos; escríbela en Parámetros y tablas › Empresas.");
                continue;
            }
            var carpetaDestino = Path.Combine(carpetaEjercicio, rel.Valor);
            destinoMostrado = carpetaDestino;
            if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(origen)!), Path.TrimEndingDirectorySeparator(carpetaDestino), StringComparison.OrdinalIgnoreCase))
            {
                avisos.Add($"{f.Rotulo}: su PDF ya está en «{rel.Valor}».");
                continue;
            }
            if (Bloqueado(origen))
            {
                avisos.Add($"{f.Rotulo}: su PDF está abierto en otro programa ({Path.GetFileName(origen)}); ciérralo y vuelve a intentarlo.");
                continue;
            }
            var usan = await FacturasConPdfAsync(origen, carpeta: false, cancelacion);
            var protegido = EntornoFicheros.Protegida(origen);
            var destino = RutaLibre(EntornoFicheros.ParaEscribir(Path.Combine(carpetaDestino, Path.GetFileName(origen))));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                if (protegido) { File.Copy(origen, destino); File.SetAttributes(destino, FileAttributes.Normal); }
                else File.Move(origen, destino);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                avisos.Add($"{f.Rotulo}: no he podido mover el PDF a «{rel.Valor}». {CausaFichero(ex)}");
                continue;
            }
            var cambios = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [origen] = destino };
            try
            {
                if (usan.Count == 0) usan.Add((f.IdRegistro, origen, carpetaEjercicio));
                actualizadas += await GrabarRutasAsync(usan, cambios, null, cancelacion);
            }
            catch
            {
                Deshacer(cambios, protegido, carpetaNueva: null, carpetaVieja: null);
                throw;
            }
            hechos.Add(origen);
            movidos.Add(new PdfReubicado(origen, destino, usan.Select(u => u.Id).ToList()));
            if (protegido) avisos.Add($"{f.Rotulo}: estás en el entorno de pruebas y el PDF está en una carpeta de producción; he movido una copia y el original sigue donde estaba.");
        }
        return Resultado<CambioCarpetaPdf>.Correcto(new CambioCarpetaPdf(movidos, actualizadas, avisos, destinoMostrado));
    }

    /// <summary>
    /// «Cambiar nombre de carpeta…»: renombra la carpeta que contiene el PDF de la factura y graba las rutas nuevas en todas las facturas cuyo PDF
    /// está dentro de ella (también en subcarpetas), en el gestor documental y, si es una carpeta de proveedor, en las plantillas aprendidas.
    /// Si ya hay una carpeta con ese nombre, falla con <see cref="CodigoCarpetaYaExiste"/>, salvo con <paramref name="fusionar"/>: entonces sus
    /// PDF pasan a la existente (con « (2)»… si coincide algún nombre) y la vieja se borra si queda vacía.
    /// No se renombra la carpeta de compras del ejercicio ni una carpeta con algún fichero abierto en otro programa.
    /// </summary>
    public async Task<Resultado<CambioCarpetaPdf>> RenombrarCarpetaAsync(int idRegistro, string nombreNuevo, bool fusionar = false, CancellationToken cancelacion = default)
    {
        var f = await CargarAsync(idRegistro, cancelacion);
        if (f is null)
            return Fallo("Compras.NoEncontrada", "La factura ya no existe: puede que otro puesto la haya eliminado.", null, null, "Pulsa F5 para actualizar la lista.");
        var nombre = NombreCarpetaNuevo(nombreNuevo);
        if (!nombre.EsCorrecto) return Resultado<CambioCarpetaPdf>.Fallo(nombre.Errores);
        if (string.IsNullOrWhiteSpace(f.RutaPdf) || !File.Exists(f.RutaPdf))
            return Fallo("Compras.PdfNoEncontrado", $"No encuentro el PDF de la factura, así que no sé qué carpeta renombrar. Ruta intentada: {f.RutaPdf}.", f.Rotulo,
                "Lo han movido o borrado, o la carpeta compartida no está conectada.", "Vuelve a dejarlo en la carpeta de compras y pulsa Actualizar (F5).");
        var carpetaEjercicio = await bd.EjecutarAsync(async s => await CarpetaAsync(s, await RaizAsync(s, f.Ejercicio.IdSociedad), f.Ejercicio), cancelacion);
        var vieja = Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(Path.GetFullPath(f.RutaPdf))!);
        var compras = carpetaEjercicio is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(carpetaEjercicio));
        if (compras is not null && string.Equals(vieja, compras, StringComparison.OrdinalIgnoreCase))
            return Fallo("Compras.RenombrarRaiz", "El PDF está en la carpeta de compras del ejercicio, que no se puede renombrar desde aquí.", f.Rotulo,
                "Esa carpeta es la que se configura en Parámetros y tablas › Ejercicios.", "Para llevar el PDF a una carpeta de proveedor usa «Cambiar carpeta…».");
        if (compras is null || !vieja.StartsWith(compras + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return Fallo("Compras.CarpetaFuera", $"El PDF está fuera de la carpeta de compras del ejercicio ({vieja}), así que no renombro su carpeta desde aquí.", f.Rotulo,
                null, "Llévalo antes a la carpeta de compras con «Cambiar carpeta…».");
        var padre = Path.GetDirectoryName(vieja)!;
        var nueva = Path.Combine(padre, nombre.Valor);
        if (string.Equals(vieja, nueva, StringComparison.Ordinal))
            return Fallo("Compras.MismoNombre", "La carpeta ya se llama así.", vieja, null, "Escribe un nombre distinto.");
        var soloMayusculas = string.Equals(vieja, nueva, StringComparison.OrdinalIgnoreCase);
        var existe = !soloMayusculas && Directory.Exists(nueva);
        if (existe && !fusionar)
            return Fallo(CodigoCarpetaYaExiste, $"Ya hay una carpeta «{nombre.Valor}» junto a «{Path.GetFileName(vieja)}».", nueva, null,
                "Elige otro nombre o fusiona las dos carpetas: los PDF de «" + Path.GetFileName(vieja) + "» pasarían a «" + nombre.Valor + "».");

        var ficheros = Directory.EnumerateFiles(vieja, "*", SearchOption.AllDirectories).ToList();
        var bloqueados = ficheros.Where(Bloqueado).ToList();
        if (bloqueados.Count > 0)
            return Fallo("Compras.CarpetaEnUso", $"No puedo renombrar la carpeta: {(bloqueados.Count == 1 ? "hay un fichero abierto" : $"hay {bloqueados.Count} ficheros abiertos")} en otro programa.",
                vieja, "Windows no deja mover una carpeta mientras un programa tiene abierto algo de dentro.",
                "Cierra " + string.Join(", ", bloqueados.Take(10).Select(b => b[(vieja.Length + 1)..])) + (bloqueados.Count > 10 ? "…" : "") + " y vuelve a intentarlo.");

        // Las facturas afectadas se buscan antes de mover nada: las del ERP se localizan con la carpeta tal como está ahora.
        var usan = await FacturasConPdfAsync(vieja, carpeta: true, cancelacion);
        var protegido = EntornoFicheros.Protegida(vieja);
        var cambios = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var destinoReal = EntornoFicheros.ParaEscribir(nueva);
        try
        {
            if (protegido || existe)
            {
                // Fichero a fichero: en pruebas se copia (el original de producción se queda); al fusionar se mueve sin pisar nada.
                foreach (var origen in ficheros)
                {
                    var destino = RutaLibre(EntornoFicheros.ParaEscribir(nueva + origen[vieja.Length..]), cambios.Values);
                    Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                    if (protegido) { File.Copy(origen, destino); File.SetAttributes(destino, FileAttributes.Normal); }
                    else File.Move(origen, destino);
                    cambios[origen] = destino;
                }
                if (!protegido) BorrarSiVacia(vieja);
            }
            else
            {
                if (soloMayusculas)
                {
                    var temporal = vieja + ".renombrando-" + Guid.NewGuid().ToString("N")[..6];
                    Directory.Move(vieja, temporal);
                    Directory.Move(temporal, nueva);
                }
                else Directory.Move(vieja, nueva);
                foreach (var origen in ficheros) cambios[origen] = nueva + origen[vieja.Length..];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (protegido || existe) Deshacer(cambios, protegido, null, null);
            return Fallo("Compras.RenombrarFallo", $"No he podido renombrar la carpeta «{Path.GetFileName(vieja)}».", vieja, CausaFichero(ex),
                "Cierra los PDF y las ventanas del Explorador que estén dentro de la carpeta y vuelve a intentarlo.", ex.Message); // texto técnico: va al DetalleTecnico del error
        }

        // Plantillas: solo cuando se renombra una carpeta de proveedor (la de primer nivel), que es su clave junto con la empresa.
        (string Vieja, string Nueva, string Sociedad)? plantillas = null;
        if (!protegido && string.Equals(Path.TrimEndingDirectorySeparator(padre), compras, StringComparison.OrdinalIgnoreCase))
            plantillas = (Path.GetFileName(vieja), nombre.Valor, f.Ejercicio.IdSociedad);
        int actualizadas;
        try
        {
            actualizadas = await GrabarRutasAsync(usan, cambios, plantillas, cancelacion);
        }
        catch
        {
            if (protegido || existe) Deshacer(cambios, protegido, null, null);
            else Deshacer(cambios, null, nueva, vieja);
            throw;
        }
        var avisos = new List<string>();
        if (protegido) avisos.Add("Estás en el entorno de pruebas y la carpeta está en producción: he copiado sus ficheros con el nombre nuevo y la original sigue como estaba.");
        if (existe && !protegido && Directory.Exists(vieja)) avisos.Add($"La carpeta «{Path.GetFileName(vieja)}» no ha quedado vacía y no la he borrado: {vieja}.");
        var movidos = cambios.Select(c => new PdfReubicado(c.Key, c.Value, usan.Where(u => string.Equals(u.Ruta, c.Key, StringComparison.OrdinalIgnoreCase)).Select(u => u.Id).ToList())).ToList();
        return Resultado<CambioCarpetaPdf>.Correcto(new CambioCarpetaPdf(movidos, actualizadas, avisos, protegido ? destinoReal : nueva));
    }

    private static Resultado<CambioCarpetaPdf> Fallo(string codigo, string mensaje, string? registro, string? causa, string? accion, string? detalle = null) =>
        Resultado<CambioCarpetaPdf>.Fallo(new Error(codigo, mensaje, registro, causa, accion, detalle));

    private static string CausaFichero(Exception ex) => ex is UnauthorizedAccessException
        ? "No tienes permiso para escribir en esa carpeta."
        : "Algún fichero está abierto en otro programa, o la carpeta compartida no está disponible o no tiene espacio.";

    /// <summary>Un fichero que otro programa tiene abierto (no se puede abrir en exclusiva).</summary>
    internal static bool Bloqueado(string ruta)
    {
        try
        {
            using var _ = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return false; } // solo lectura: se mueve igual
    }

    /// <summary>La ruta tal cual si está libre; si no, con « (2)», « (3)»… antes de la extensión.</summary>
    internal static string RutaLibre(string ruta, IEnumerable<string>? ocupadas = null)
    {
        var usadas = new HashSet<string>(ocupadas ?? [], StringComparer.OrdinalIgnoreCase);
        var destino = ruta;
        for (var n = 2; File.Exists(destino) || usadas.Contains(destino); n++)
            destino = Path.Combine(Path.GetDirectoryName(ruta)!, $"{Path.GetFileNameWithoutExtension(ruta)} ({n}){Path.GetExtension(ruta)}");
        return destino;
    }

    private static void BorrarSiVacia(string carpeta)
    {
        try
        {
            foreach (var d in Directory.EnumerateDirectories(carpeta, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
            if (!Directory.EnumerateFileSystemEntries(carpeta).Any()) Directory.Delete(carpeta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Vuelve a dejar los ficheros donde estaban si la BD no ha podido grabar las rutas: con una carpeta renombrada entera, la renombra de vuelta;
    /// fichero a fichero, mueve cada uno a su sitio (o, si eran copias de pruebas, las borra).
    /// </summary>
    private static void Deshacer(IReadOnlyDictionary<string, string> cambios, bool? copias, string? carpetaNueva, string? carpetaVieja)
    {
        try
        {
            if (carpetaNueva is not null && carpetaVieja is not null) { Directory.Move(carpetaNueva, carpetaVieja); return; }
            foreach (var (origen, destino) in cambios)
            {
                if (!File.Exists(destino)) continue;
                if (copias == true) File.Delete(destino);
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(origen)!);
                    File.Move(destino, origen);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Facturas cuyo PDF localizado es <paramref name="ruta"/> (un fichero) o está dentro de ella (una carpeta), en cualquier empresa y ejercicio,
    /// con la carpeta de compras de su ejercicio. Las rutas grabadas se filtran primero por el nombre para no localizar todas.
    /// </summary>
    internal Task<List<(int Id, string Ruta, string? CarpetaEjercicio)>> FacturasConPdfAsync(string ruta, bool carpeta, CancellationToken cancelacion) =>
        bd.EjecutarAsync(async s =>
        {
            var objetivo = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ruta));
            var nombre = Path.GetFileName(objetivo);
            var raices = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (soc, doc) in await s.ConsultarAsync("SELECT IdSociedad, RutaDocumentos FROM Sociedades", r => ((r.Texto("IdSociedad") ?? "").Trim(), r.Texto("RutaDocumentos"))))
                raices[soc] = string.IsNullOrWhiteSpace(doc) ? null : RaizEmpresa(doc);
            var carpetas = new Dictionary<(string, int), string?>();
            foreach (var (soc, anio, c) in await s.ConsultarAsync("SELECT IdSociedad, Ejercicio, CarpetaFacturasCompra FROM SociedadesEjercicios",
                         r => ((r.Texto("IdSociedad") ?? "").Trim(), int.TryParse((r.Texto("Ejercicio") ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : 0, r.Texto("CarpetaFacturasCompra"))))
                carpetas[(soc, anio)] = c;
            var filas = await s.ConsultarAsync("SELECT IdRegistro, ArchivoOriginal, Archivo, Sociedad, Ejercicio FROM FacturasCompra",
                r => (Id: r.Entero("IdRegistro"),
                    Rutas: new[] { r.Texto("ArchivoOriginal"), r.Texto("Archivo") }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Distinct().ToList(),
                    Sociedad: (r.Texto("Sociedad") ?? "").Trim(),
                    Ejercicio: int.TryParse((r.Texto("Ejercicio") ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var e) ? e : 0));
            var resultado = new List<(int Id, string Ruta, string? CarpetaEjercicio)>();
            foreach (var fila in filas)
            {
                if (fila.Rutas.Count == 0 || !fila.Rutas.Any(x => x.Contains(nombre, StringComparison.OrdinalIgnoreCase))) continue;
                var raiz = raices.GetValueOrDefault(fila.Sociedad);
                var carpetaEjercicio = CarpetaEjercicio(raiz, carpetas.GetValueOrDefault((fila.Sociedad, fila.Ejercicio)), fila.Ejercicio);
                var localizada = LocalizarPdf(fila.Rutas, raiz, carpetaEjercicio);
                if (localizada.Length == 0) continue;
                var completa = Path.GetFullPath(localizada);
                if (carpeta ? completa.StartsWith(objetivo + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                            : string.Equals(completa, objetivo, StringComparison.OrdinalIgnoreCase))
                    resultado.Add((fila.Id, completa, carpetaEjercicio));
            }
            return resultado;
        }, cancelacion);

    /// <summary>
    /// Graba en una transacción la ruta nueva de cada factura afectada (con su carpeta de proveedor), la del gestor documental y, si se da, el
    /// nombre nuevo de la carpeta en las plantillas aprendidas. Devuelve cuántas facturas se han actualizado.
    /// </summary>
    private Task<int> GrabarRutasAsync(IReadOnlyList<(int Id, string Ruta, string? CarpetaEjercicio)> facturas, IReadOnlyDictionary<string, string> cambios,
        (string Vieja, string Nueva, string Sociedad)? plantillas, CancellationToken cancelacion) =>
        bd.EnTransaccionAsync(async s =>
        {
            var n = 0;
            foreach (var (id, ruta, carpetaEjercicio) in facturas)
            {
                if (!cambios.TryGetValue(ruta, out var nueva)) continue;
                await RepositorioFacturasCompra.ReubicarPdfAsync(s, id, nueva, CarpetaProveedor(nueva, carpetaEjercicio));
                n++;
            }
            if (plantillas is { } p)
                await s.EjecutarAsync("UPDATE PlantillasReconocimientoCompra SET Carpeta = ? WHERE IdSociedad = ? AND Carpeta = ?", p.Nueva, p.Sociedad, p.Vieja);
            await ProConta.Documentos.ServicioDocumentos.ReubicarFicherosAsync(s, bd.Ruta, cambios);
            return n;
        }, cancelacion);

    /// <summary>Carpeta de proveedor de una ruta: el primer tramo dentro de la carpeta de compras del ejercicio (vacía en la raíz); fuera de ella, como al importar.</summary>
    internal static string CarpetaProveedor(string ruta, string? carpetaEjercicio)
    {
        if (!string.IsNullOrWhiteSpace(carpetaEjercicio))
        {
            var raiz = Path.TrimEndingDirectorySeparator(Path.GetFullPath(carpetaEjercicio)) + Path.DirectorySeparatorChar;
            var completa = Path.GetFullPath(ruta);
            if (completa.StartsWith(raiz, StringComparison.OrdinalIgnoreCase))
            {
                var tramos = completa[raiz.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                return tramos.Length > 1 ? tramos[0] : string.Empty;
            }
        }
        return FacturaCompra.CarpetaDe(ruta);
    }
}
