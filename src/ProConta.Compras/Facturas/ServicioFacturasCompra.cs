using System.Globalization;
using System.Text;
using ProConta.Compras.Reconocimiento;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Facturas;

/// <summary>PDF de la carpeta de compras que aún no está registrado.</summary>
public sealed record PdfPendiente(string Ruta, string Carpeta, string Md5);

/// <summary>Un campo en el modo «Probar»: lo grabado, lo leído ahora y si coinciden. <c>SinGrabar</c>: no había nada grabado.</summary>
public sealed record ComparacionCampo(string Campo, string Grabado, string Leido, bool Igual, bool SinGrabar);

/// <summary>Resultado de importar un PDF: la factura registrada o el motivo por el que no se registró.</summary>
public sealed record ImportacionPdf(string Ruta, FacturaCompra? Factura, Error? Error)
{
    public bool Registrada => Factura is not null;
}

/// <summary>
/// Facturas de compra de una empresa a partir de su carpeta de PDF (compras/reconocimiento 2026-11-05 11:24):
/// <c>&lt;carpeta de documentos de la empresa&gt;\&lt;ejercicio&gt;\Proveedores\&lt;carpeta del proveedor&gt;\*.pdf</c>.
/// Un PDF es nuevo si su MD5 no está en FacturasCompra. Leer el PDF, el OCR y el cambio de divisa se hacen sin conexión
/// abierta (RF-TEC-01); la inserción comprueba otra vez el MD5 en su transacción, así que repetir no duplica.
/// </summary>
public sealed partial class ServicioFacturasCompra(
    IBaseDatos bd,
    ServicioReconocimientoFacturaCompra reconocimiento,
    IReloj? reloj = null)
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    /// <summary>Activos propios de cada subcuenta del ejercicio, para proponer el centro del activo al elegir la cuenta de gasto.</summary>
    public Task<IReadOnlyDictionary<string, IReadOnlyList<ActivoDeCuenta>>> ActivosDeCuentasAsync(ContextoSociedadEjercicio ctx) => CentroActivoCompra.LeerAsync(bd, ctx);

    /// <summary>Carpeta de compras del ejercicio, o el error que explica por qué no la hay.</summary>
    public async Task<Resultado<string>> CarpetaComprasAsync(ContextoSociedadEjercicio ctx, CancellationToken cancelacion = default)
    {
        var (nombre, raiz) = await bd.EjecutarAsync(s => RepositorioFacturasCompra.EmpresaAsync(s, ctx.IdSociedad), cancelacion);
        var relativa = await bd.EjecutarAsync(s => RepositorioFacturasCompra.CarpetaComprasEjercicioAsync(s, ctx.IdSociedadEjercicio), cancelacion);
        // Una carpeta de ejercicio absoluta no necesita la carpeta de documentos de la empresa.
        if (CarpetaEjercicio(string.IsNullOrWhiteSpace(raiz) ? null : RaizEmpresa(raiz), relativa, ctx.Ejercicio) is not { } carpeta)
            return Resultado<string>.Fallo(new Error("Compras.SinCarpetaDocumentos",
                $"La empresa {nombre ?? ctx.IdSociedad} no tiene carpeta de documentos, y es donde busco los PDF de compra.", ctx.ToString(), null,
                "Escríbela en Configuración › Parámetros y tablas › Empresas (grupo «Rutas y bases de datos») y vuelve a buscar los PDF."));
        if (!Directory.Exists(carpeta))
            return Resultado<string>.Fallo(new Error("Compras.CarpetaNoExiste", $"No encuentro la carpeta de compras. Ruta intentada: {carpeta}.", ctx.ToString(),
                "La carpeta no existe o la unidad compartida no está conectada.", "Comprueba que la carpeta compartida esté conectada o crea la carpeta del ejercicio."));
        return Resultado<string>.Correcto(carpeta);
    }

    /// <summary>
    /// Carpeta de la empresa: Sociedades.RutaDocumentos tal cual si es una ruta completa; si es solo un nombre o una ruta
    /// relativa, dentro de la carpeta de datos, que es la que contiene la BD compartida (compras/reconocimiento 2026-11-05 11:24).
    /// </summary>
    internal string RaizEmpresa(string rutaDocumentos) => RaizEmpresa(bd.Ruta, rutaDocumentos);

    /// <summary>Carpeta de la empresa para la BD de <paramref name="rutaBd"/> (ver <see cref="RaizEmpresa(string)"/>).</summary>
    internal static string RaizEmpresa(string rutaBd, string rutaDocumentos) =>
        // Tal como la ve este equipo (plataforma/configuracion/raices-documentos): otro puesto puede situarla en otro sitio.
        ProConta.Nucleo.Ficheros.RaicesFicheros.RaizDocumentos(rutaDocumentos, rutaBd);

    /// <summary>
    /// Carpeta de compras de un ejercicio (compras/factura-compra 2026-11-11 17:33): la carpeta de documentos de la empresa más la
    /// carpeta de facturas de compra del ejercicio (por defecto «&lt;año&gt;\Proveedores»); si esta es una ruta completa, se usa tal cual.
    /// </summary>
    /// <remarks>Null si la carpeta del ejercicio es relativa y la empresa no tiene carpeta de documentos.</remarks>
    public static string? CarpetaEjercicio(string? raizEmpresa, string? carpetaCompras, int ejercicio)
    {
        // Con marca (%NAS%\…, %DOCUMENTOS%\…) o ruta completa, ya resuelta para este equipo (plataforma/configuracion/raices-documentos).
        var c = string.IsNullOrWhiteSpace(carpetaCompras) ? Path.Combine(ejercicio.ToString(CultureInfo.InvariantCulture), "Proveedores")
            : ProConta.Nucleo.Ficheros.RaicesFicheros.Completa(carpetaCompras);
        if (Path.IsPathFullyQualified(c)) return c;
        return string.IsNullOrWhiteSpace(raizEmpresa) ? null : Path.Combine(raizEmpresa, c);
    }

    /// <summary>Ruta de un PDF guardado: si es completa, tal cual; si no (la migración del ERP las guarda así), dentro de la carpeta del ejercicio.</summary>
    public static string Resolver(string guardada, string? carpetaEjercicio)
    {
        guardada = ProConta.Nucleo.Ficheros.RaicesFicheros.Completa(guardada); // marcas de raíz y rutas de otro equipo (plataforma/configuracion/raices-documentos)
        return Path.IsPathFullyQualified(guardada) || string.IsNullOrWhiteSpace(carpetaEjercicio) ? guardada : Path.Combine(carpetaEjercicio, guardada);
    }

    /// <summary>PDF de las carpetas de proveedor cuyo MD5 no está registrado, en orden de carpeta y fichero.</summary>
    public async Task<Resultado<IReadOnlyList<PdfPendiente>>> BuscarPdfNuevosAsync(ContextoSociedadEjercicio ctx, CancellationToken cancelacion = default)
    {
        var carpeta = await CarpetaComprasAsync(ctx, cancelacion);
        if (!carpeta.EsCorrecto) return Resultado<IReadOnlyList<PdfPendiente>>.Fallo(carpeta.Errores);
        var registrados = await bd.EjecutarAsync(RepositorioFacturasCompra.Md5RegistradosAsync, cancelacion);
        var nuevos = new List<PdfPendiente>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ruta in EnumerarPdf(carpeta.Valor))
        {
            cancelacion.ThrowIfCancellationRequested();
            var md5 = ServicioReconocimientoFacturaCompra.CalcularMd5(ruta);
            // Dos copias idénticas en carpetas distintas son un solo PDF: se ofrece la primera.
            if (registrados.Contains(md5) || !vistos.Add(md5)) continue;
            nuevos.Add(new PdfPendiente(ruta, FacturaCompra.CarpetaDe(ruta), md5));
        }
        return Resultado<IReadOnlyList<PdfPendiente>>.Correcto(nuevos);
    }

    /// <summary>
    /// Los PDF de la carpeta raíz («Proveedores», sin carpeta de proveedor) y después todos los de las carpetas de proveedor
    /// (cada carpeta de primer nivel es un proveedor).
    /// </summary>
    internal static IEnumerable<string> EnumerarPdf(string carpetaProveedores) =>
        Directory.EnumerateFiles(carpetaProveedores, "*.pdf", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Concat(Directory.EnumerateDirectories(carpetaProveedores)
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.pdf", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive })
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)));

    /// <summary>El PDF está en la carpeta raíz: directamente en «&lt;ejercicio&gt;\Proveedores».</summary>
    public static bool EnRaiz(string rutaPdf) =>
        !string.IsNullOrWhiteSpace(rutaPdf) && string.Equals(Path.GetFileName(Path.GetDirectoryName(rutaPdf)), "Proveedores", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Mueve un PDF de la carpeta raíz a la carpeta de su proveedor (<see cref="RepositorioFacturasCompra.CarpetaProveedorAsync"/>),
    /// creándola si no existe, y graba la ruta nueva. Sin proveedor, o si no se puede mover (abierto en otro programa, sin
    /// permisos), el PDF se queda en la raíz y se intentará al guardar la ficha. Con otro PDF del mismo nombre en el destino,
    /// se añade « (2)», « (3)»… Devuelve si lo ha movido.
    /// </summary>
    internal async Task<bool> MoverDesdeRaizAsync(FacturaCompra f, CancellationToken cancelacion = default)
    {
        if (f.IdRegistro <= 0 || f.IdProveedor is not int prov || !EnRaiz(f.RutaPdf) || !File.Exists(f.RutaPdf)) return false;
        var carpeta = await bd.EjecutarAsync(s => RepositorioFacturasCompra.CarpetaProveedorAsync(s, f.Ejercicio.IdSociedad, prov), cancelacion);
        if (carpeta is null) return false;
        var origen = f.RutaPdf;
        // En pruebas, si el PDF está en la carpeta de producción (el NAS), no se mueve: se copia a datospruebas\externas (EntornoFicheros).
        var protegido = ProConta.Nucleo.Ficheros.EntornoFicheros.Protegida(origen);
        var destino = ProConta.Nucleo.Ficheros.EntornoFicheros.ParaEscribir(Path.Combine(Path.GetDirectoryName(origen)!, carpeta, Path.GetFileName(origen)));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
            for (var n = 2; File.Exists(destino); n++)
                destino = Path.Combine(Path.GetDirectoryName(destino)!, $"{Path.GetFileNameWithoutExtension(origen)} ({n}){Path.GetExtension(origen)}");
            if (protegido) { File.Copy(origen, destino); File.SetAttributes(destino, FileAttributes.Normal); }
            else File.Move(origen, destino);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        try
        {
            await bd.EnTransaccionAsync(async s => { await RepositorioFacturasCompra.ReubicarPdfAsync(s, f.IdRegistro, destino, carpeta); return Resultado.Correcto(); }, cancelacion);
        }
        catch
        {
            // Sin la ruta grabada, el PDF vuelve a la raíz para que la factura no lo pierda (en pruebas, el original no se movió).
            if (protegido) File.Delete(destino);
            else File.Move(destino, origen);
            throw;
        }
        f.RutaPdf = destino;
        f.Carpeta = carpeta;
        return true;
    }

    /// <summary>
    /// Deja el PDF de la factura en el gestor documental (documentos 2026-11-18, parte c): registrado donde está, sin moverlo, como «Factura
    /// recibida» vinculada a la factura y a su proveedor; si Compras lo ha movido a la carpeta del proveedor, se actualiza la ruta, y si se ha
    /// partido, la primera parte es una versión nueva. Si falla, no detiene a Compras: la factura sigue registrada y se reintenta al guardarla.
    /// </summary>
    internal async Task SincronizarDocumentoAsync(FacturaCompra f, CancellationToken cancelacion = default)
    {
        if (f.IdRegistro <= 0 || string.IsNullOrWhiteSpace(f.RutaPdf) || !File.Exists(f.RutaPdf)) return;
        try
        {
            var proveedor = f.IdProveedor is int idp
                ? await bd.EjecutarAsync(s => s.EscalarAsync("SELECT Nombre FROM Terceros WHERE IdTercero = ?", idp), cancelacion) as string
                : null;
            proveedor = (proveedor ?? f.NombreProveedorAeat ?? "").Trim();
            var numero = string.IsNullOrWhiteSpace(f.NumeroFactura) ? f.NombreFichero : f.NumeroFactura.Trim();
            var clave = new ProConta.Documentos.Vinculo(ProConta.Documentos.TiposEntidad.FacturaCompra, f.IdRegistro, null, proveedor.Length > 0 ? $"{numero} · {proveedor}" : numero);
            var vinculos = new List<ProConta.Documentos.Vinculo> { clave };
            if (f.IdProveedor is int idProv) vinculos.Add(new(ProConta.Documentos.TiposEntidad.Tercero, idProv, null, proveedor.Length > 0 ? proveedor : $"Proveedor {idProv}"));
            await new ProConta.Documentos.ServicioDocumentos(bd, "Compras", _reloj).SincronizarAsync(new ProConta.Documentos.SolicitudDocumento(
                f.Ejercicio.IdSociedad, "FACTURA_COMPRA", proveedor.Length > 0 ? $"Factura {numero} {proveedor}" : $"Factura {numero}", "", f.NombreFichero, f.Fecha?.Date,
                f.Ejercicio.Ejercicio, "FACTURA_COMPRA", vinculos), f.RutaPdf, clave, cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // El gestor documental es secundario aquí: la factura ya está registrada.
        }
    }

    /// <summary>Contexto del reconocimiento para un PDF: configuración de la empresa, NIF conocidos, proveedor de la carpeta e histórico.</summary>
    public Task<(ContextoProcesamiento Contexto, ProveedorCarpeta? Proveedor)> CargarContextoAsync(
        ContextoSociedadEjercicio ctx, string rutaPdf, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            var configuracion = await RepositorioFacturasCompra.ConfiguracionAsync(s, ctx.IdSociedad);
            var proveedores = await RepositorioFacturasCompra.ProveedoresAsync(s, ctx.IdSociedad, ctx.IdSociedadEjercicio);
            var historicas = await RepositorioFacturasCompra.CarpetasHistoricasAsync(s, ctx.IdSociedad);
            var alias = ResolverCarpetas(historicas, proveedores);

            // En la carpeta raíz no hay carpeta de proveedor: el proveedor sale solo del NIF leído.
            var elegido = EnRaiz(rutaPdf) ? null : ElegirCarpeta(rutaPdf, alias);
            var numeros = (IReadOnlyList<string>)[];
            var completas = 0;
            ProveedorCarpeta? proveedor = null;
            if (elegido is not null)
            {
                var codigos = elegido.Proveedor?.Codigos.ToList() ?? (elegido.Cuenta is { } c ? [c] : []);
                (numeros, completas) = await RepositorioFacturasCompra.HistoricoProveedorAsync(s, ctx.IdSociedad, elegido.Proveedor?.IdProveedor, codigos);
                proveedor = new ProveedorCarpeta(elegido.Proveedor?.IdProveedor, elegido.Proveedor?.CuentaPara(elegido.Cuenta) ?? elegido.Cuenta, Vacio(elegido.Nif), elegido.Carpeta);
            }

            var carpetaPdf = FacturaCompra.CarpetaDe(rutaPdf);
            var contexto = new ContextoProcesamiento
            {
                Configuracion = configuracion,
                FacturasAceptadasProveedor = completas,
                Plantillas = carpetaPdf.Length == 0 ? [] : await RepositorioPlantillasCompra.ListarAsync(s, ctx.IdSociedad, carpetaPdf),
                PlantillasPorNif = await RepositorioPlantillasCompra.PorNifAsync(s, ctx.IdSociedad),
                Reconocimiento = new ContextoReconocimientoFacturaCompra
                {
                    NifsProveedoresConocidos = proveedores.Select(p => p.Nif).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                    NifsSociedades = await RepositorioFacturasCompra.NifsEmpresasAsync(s),
                    NifsPorAliasProveedor = alias.Where(a => !string.IsNullOrEmpty(a.Nif))
                        .GroupBy(a => a.Carpeta, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First().Nif!, StringComparer.OrdinalIgnoreCase),
                    NumerosFacturaProveedor = numeros,
                    SociedadTieneVies = configuracion.SociedadTieneVies
                }
            };
            return (contexto, proveedor);
        }, cancelacion);

    /// <summary>Lee el PDF sin registrar nada (modo «Probar» y paso previo de <see cref="ImportarAsync"/>).</summary>
    public Task<(FacturaReconocida Reconocida, FacturaCompra Factura)> ProbarAsync(
        ContextoSociedadEjercicio ctx, string rutaPdf, CancellationToken cancelacion = default) => ProbarAsync(ctx, rutaPdf, altaAutomatica: false, cancelacion);

    /// <summary>
    /// Alta del proveedor al leer la factura (compras/pantallas 2026-11-07): la usan la importación y «Reconocer de nuevo»;
    /// el modo prueba no, porque no escribe nada. Sin ella, la factura no consulta la AEAT.
    /// </summary>
    public Proveedores.ServicioAltaProveedorCompra? AltaProveedor { get; init; }

    /// <param name="altaAutomatica">
    /// Con un NIF sin proveedor en la empresa, consulta la razón social en la AEAT (queda en NombreProveedorAeat) y, si
    /// aparece en el PDF, da de alta el proveedor como acreedor. Solo al importar y al reconocer de nuevo: escribe en la BD.
    /// </param>
    public async Task<(FacturaReconocida Reconocida, FacturaCompra Factura)> ProbarAsync(
        ContextoSociedadEjercicio ctx, string rutaPdf, bool altaAutomatica, CancellationToken cancelacion = default)
    {
        var (contexto, proveedor) = await CargarContextoAsync(ctx, rutaPdf, cancelacion);
        var reconocida = await reconocimiento.ReconocerAsync(rutaPdf, contexto, cancelacion);
        var factura = FacturaCompra.DesdeReconocimiento(reconocida, ctx, proveedor);
        // Sin proveedor por la carpeta, el del NIF leído si solo hay uno en la empresa (como hace la ficha al guardar).
        if (factura.IdProveedor is null && factura.NifProveedor is { Length: > 0 } nif)
        {
            var conNif = (await ProveedoresAsync(ctx, cancelacion)).Where(p => MismoNif(p.Nif, nif)).Select(p => p.IdProveedor).Distinct().ToList();
            if (conNif.Count == 1) factura.IdProveedor = conNif[0];
            else if (conNif.Count == 0 && altaAutomatica && AltaProveedor is { } alta)
            {
                var (aeat, creado, _) = await alta.AltaAutomaticaAsync(ctx, nif, reconocida.Texto, reconocida.Lectura.ProveedorIdentificado, cancelacion,
                    nombreComercial: FacturaCompra.CarpetaDe(rutaPdf));
                if (aeat.Identificado && !string.IsNullOrWhiteSpace(aeat.RazonSocial)) factura.NombreProveedorAeat = aeat.RazonSocial.Trim();
                if (creado is not null)
                {
                    factura.IdProveedor = creado.IdProveedor;
                    factura.CuentaContableProveedor = creado.Cuenta;
                }
            }
        }
        await AsignarImputacionAsync(factura, reconocida.Texto, cancelacion);
        return (reconocida, factura);
    }

    /// <summary>
    /// Lee un PDF sin OCR y sin escribir nada (Facturas en el correo, integraciones/eudora-quickmail 2026-12-07): el reconocimiento con la configuración
    /// de la empresa pero con el OCR apagado (un escaneado sale con <c>Lectura.RequiereOcr</c>), y el proveedor de la empresa con el NIF leído si hay
    /// uno solo. No da de alta proveedores ni consulta la AEAT.
    /// </summary>
    public async Task<(FacturaReconocida Reconocida, FacturaCompra Factura, ProveedorFicha? Proveedor)> LeerSinOcrAsync(
        ContextoSociedadEjercicio ctx, string rutaPdf, IReadOnlyList<ProveedorFicha>? proveedores = null, CancellationToken cancelacion = default)
    {
        var (contexto, proveedor) = await CargarContextoAsync(ctx, rutaPdf, cancelacion);
        var c = contexto.Configuracion;
        var sinOcr = new ContextoProcesamiento
        {
            Configuracion = new ConfiguracionReconocimiento
            {
                Activo = c.Activo, SociedadTieneVies = c.SociedadTieneVies, UsarOcr = false, UmbralAceptacion = c.UmbralAceptacion,
                UmbralDiscrepanciaImporte = c.UmbralDiscrepanciaImporte,
            },
            Reconocimiento = contexto.Reconocimiento,
            FacturasAceptadasProveedor = contexto.FacturasAceptadasProveedor,
            Plantillas = contexto.Plantillas,
            PlantillasPorNif = contexto.PlantillasPorNif,
        };
        var reconocida = await reconocimiento.ReconocerAsync(rutaPdf, sinOcr, cancelacion);
        var factura = FacturaCompra.DesdeReconocimiento(reconocida, ctx, proveedor);
        ProveedorFicha? ficha = null;
        if (factura.NifProveedor is { Length: > 0 } nif)
        {
            var conNif = (proveedores ?? await ProveedoresAsync(ctx, cancelacion)).Where(p => MismoNif(p.Nif, nif)).ToList();
            if (conNif.Select(p => p.IdProveedor).Distinct().Count() == 1) { ficha = conNif[0]; factura.IdProveedor ??= ficha.IdProveedor; }
        }
        return (reconocida, factura, ficha);
    }

    /// <summary>Texto del PDF (sin OCR), para buscar en él el número del DUA; null si no existe o no se puede leer.</summary>
    public async Task<string?> TextoPdfAsync(string rutaPdf, CancellationToken cancelacion = default)
    {
        try
        {
            return File.Exists(rutaPdf) ? await Task.Run(() => reconocimiento.Extraer(rutaPdf).TextoCompleto, cancelacion) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos) { return null; }
    }

    /// <summary>
    /// Al abrir una factura con un NIF sin proveedor (compras/pantallas 2026-11-07 20:10): consulta la razón social en la
    /// AEAT y, si aparece en el texto del PDF, da de alta el proveedor como acreedor, como al importarla. El PDF sin texto
    /// (escaneado) no se pasa por el OCR: solo se consulta la razón social.
    /// </summary>
    public async Task<(Proveedores.ResultadoNifAeat Aeat, Proveedores.ProveedorCreado? Creado)> RazonSocialYAltaAsync(ContextoSociedadEjercicio ctx, string nif,
        string rutaPdf, string? nombreLeido, CancellationToken cancelacion = default)
    {
        if (AltaProveedor is not { } alta) return (Proveedores.ResultadoNifAeat.SinConsultar("Sin alta de proveedores."), null);
        string? texto = null;
        try
        {
            if (File.Exists(rutaPdf)) texto = await Task.Run(() => reconocimiento.Extraer(rutaPdf).TextoCompleto, cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos) { texto = null; }
        if (string.IsNullOrWhiteSpace(texto)) return (await alta.ConsultarAsync(ctx, nif, nombreLeido, cancelacion), null);
        var (aeat, creado, _) = await alta.AltaAutomaticaAsync(ctx, nif, texto, nombreLeido, cancelacion, nombreComercial: FacturaCompra.CarpetaDe(rutaPdf));
        return (aeat, creado);
    }

    /// <summary>
    /// Textos clave del proveedor de una factura y lo que le asignan según el contenido (sin OCR) y la ruta de su PDF (compras/pantallas
    /// 2026-12-22). No escribe nada: es para enseñarlos en la ficha y decir qué texto clave ha puesto cada campo.
    /// </summary>
    public async Task<TextosClaveFactura> TextosClaveDeFacturaAsync(ContextoSociedadEjercicio ctx, int idProveedor, string rutaPdf, CancellationToken cancelacion = default)
    {
        var textos = await bd.EjecutarAsync(async s =>
        {
            var lista = await CatalogoTextosClaveCompra.ListarAsync(s, ctx, idProveedor);
            var activos = new List<TextoClaveCompra>(lista.Count);
            foreach (var t in lista)
                activos.Add(t.IdCentroCoste is int c && !await RepositorioFacturasCompra.CentroImputableAsync(s, ctx.IdSociedad, c) ? t with { IdCentroCoste = null, NombreCentro = null } : t);
            return (Todos: lista, Activos: (IReadOnlyList<TextoClaveCompra>)activos);
        }, cancelacion);
        if (textos.Todos.Count == 0) return new TextosClaveFactura([], ReglasTextosClave.Elegir([], null, null));
        var contenido = await TextoPdfAsync(rutaPdf, cancelacion);
        return new TextosClaveFactura(textos.Todos, ReglasTextosClave.Elegir(textos.Activos, contenido, rutaPdf));
    }

    /// <summary>
    /// Cuenta de gasto, centro de coste y concepto abreviado de una factura leída (compras/pantallas 2026-11-06 17:02 y 2026-12-22): primero
    /// los textos clave de su proveedor que aparezcan en el contenido o en la ruta del PDF (gana el más largo; con empate no se asigna y se
    /// avisa); si no, los del proveedor por defecto; el centro, por último, el de la cuenta. Sin proveedor no hay textos clave. Lo que ya tiene
    /// la factura no se toca; lo que viene de un texto clave queda marcado para que «Reconocer de nuevo» lo ponga en la ficha.
    /// </summary>
    internal Task AsignarImputacionAsync(FacturaCompra factura, string? texto, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            var ctx = factura.Ejercicio;
            var textos = factura.IdProveedor is int idProveedor ? await CatalogoTextosClaveCompra.ListarAsync(s, ctx, idProveedor) : [];
            var activos = new List<TextoClaveCompra>(textos.Count);
            foreach (var t in textos)
                activos.Add(t.IdCentroCoste is int c && !await RepositorioFacturasCompra.CentroImputableAsync(s, ctx.IdSociedad, c) ? t with { IdCentroCoste = null } : t);
            var porTexto = ReglasTextosClave.Elegir(activos, texto, factura.RutaPdf);
            var (cuentaProveedor, centroProveedor) = await RepositorioFacturasCompra.ImputacionDefectoAsync(s, ctx, factura.IdProveedor);
            if (string.IsNullOrWhiteSpace(factura.CuentaGasto))
            {
                factura.CuentaGasto = porTexto.Cuenta ?? (porTexto.EmpateCuenta ? null : cuentaProveedor);
                factura.CuentaPorTextoClave = porTexto.Cuenta is not null;
            }
            if (factura.IdCentroCoste is null)
            {
                factura.IdCentroCoste = porTexto.IdCentroCoste ?? (porTexto.EmpateCentro ? null : centroProveedor
                    ?? (factura.CuentaGasto is { Length: > 0 } cuenta ? await RepositorioFacturasCompra.CentroDeCuentaAsync(s, ctx, cuenta) : null));
                factura.CentroPorTextoClave = porTexto.IdCentroCoste is not null;
            }
            factura.AnadirAvisos(porTexto.Avisos);
            // El abreviado de un texto clave gana al del proveedor por defecto (compras/pantallas 2026-12-22), y este al del concepto leído
            // (propietario 2026-11-07 19:21).
            if (porTexto.ConceptoAbreviado is { } porClave)
            {
                factura.ConceptoAbreviado = porClave;
                factura.AbreviadoPorTextoClave = true;
            }
            else if (await RepositorioFacturasCompra.ConceptoAbreviadoDefectoAsync(s, ctx.IdSociedad, factura.IdProveedor) is { } abreviado)
                factura.ConceptoAbreviado = abreviado;
            // Tipo de factura y «¿Es activo?» propuestos (tipo-de-operacion y activos/alta-desde-compra 2026-12-09); el operador los cambia en la ficha.
            PropuestaTipoCompra.Aplicar(factura, await PropuestaTipoCompra.DatosAsync(s, ctx.IdSociedad, factura.IdProveedor, factura.IdRegistro), texto);
            return true;
        }, cancelacion);

    /// <summary>
    /// Por qué no se ha podido leer un PDF y qué hacer, según el tipo de fallo (regla «Mensajes de error»): el texto técnico
    /// va al detalle copiable, nunca al mensaje.
    /// </summary>
    public static (string Causa, string Accion) CausaLecturaPdf(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException =>
            ("El fichero ya no está en la carpeta (lo han movido o borrado) o la carpeta compartida no está conectada.",
             "Comprueba que el PDF sigue en la carpeta de compras y que la carpeta está conectada, y vuelve a buscar los PDF nuevos."),
        UnauthorizedAccessException =>
            ("No tienes permiso para leer el fichero o su carpeta.",
             "Pide permiso de lectura sobre la carpeta de compras a quien administra el equipo o la red, y vuelve a intentarlo."),
        IOException =>
            ("El PDF está abierto en otro programa o la carpeta compartida no está disponible.",
             "Cierra el PDF si lo tienes abierto, comprueba que la carpeta de compras está conectada y vuelve a intentarlo."),
        InvalidOperationException { InnerException: Amazon.Runtime.AmazonServiceException } or Amazon.Runtime.AmazonClientException or HttpRequestException or TaskCanceledException =>
            ("El reconocimiento (OCR de Amazon Textract) no ha respondido: no hay conexión a internet o las claves de AWS no son válidas.",
             "Comprueba la conexión a internet y prueba las claves con «Probar la conexión» en Parámetros y tablas › Integraciones › «AWS»; luego vuelve a intentarlo."),
        _ =>
            ("El fichero no es un PDF válido o está dañado.",
             "Ábrelo con un visor de PDF; si no se abre, pide al proveedor otra copia y sustituye el fichero en la carpeta de compras."),
    };

    private static bool MismoNif(string a, string b) => ComparadorNif.Mismo(a, b);

    /// <summary>Reconoce un PDF y lo registra con sus desgloses en una sola transacción. Un PDF ya registrado no crea otra factura.</summary>
    public async Task<ImportacionPdf> ImportarAsync(ContextoSociedadEjercicio ctx, string rutaPdf, CancellationToken cancelacion = default)
    {
        FacturaCompra factura;
        try
        {
            (_, factura) = await ProbarAsync(ctx, rutaPdf, altaAutomatica: true, cancelacion);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos)
        {
            var (causa, accion) = CausaLecturaPdf(ex);
            return new ImportacionPdf(rutaPdf, null, ErrorDeExcepcion.Explicar(ex, "Compras.PdfIlegible", "No he podido leer el PDF.", causa, accion, Path.GetFileName(rutaPdf)));
        }
        factura.OrigenDocumento ??= EnRaiz(rutaPdf) ? OrigenesDocumento.Raiz : OrigenesDocumento.Carpeta;
        var registrada = await RegistrarAsync(factura, cancelacion);
        if (registrada.Factura is { } f)
        {
            await MoverDesdeRaizAsync(f, cancelacion);
            await SincronizarDocumentoAsync(f, cancelacion);
        }
        return registrada;
    }

    /// <summary>Registra una factura ya leída (también la que el operador ha corregido en la pantalla).</summary>
    public async Task<ImportacionPdf> RegistrarAsync(FacturaCompra factura, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        // Lo que se registra es lo leído (o lo corregido en la pantalla del modo prueba): los signos distintos se corrigen después en la ficha.
        var validacion = factura.Validar(deLectura: true);
        if (!validacion.EsCorrecto) return new ImportacionPdf(factura.RutaPdf, null, validacion.Error);
        if (factura.SignosDistintos) factura.RequiereRevision = true;
        var ahora = _reloj.Ahora;
        var id = await bd.EnTransaccionAsync(s => RepositorioFacturasCompra.InsertarAsync(s, factura, ahora), cancelacion);
        if (!id.EsCorrecto) return new ImportacionPdf(factura.RutaPdf, null, id.Error);
        factura.IdRegistro = id.Valor;
        factura.FechaHoraRegistro = ahora;
        return new ImportacionPdf(factura.RutaPdf, factura, null);
    }

    /// <summary>Busca los PDF nuevos y los importa uno a uno; un PDF que falla no detiene a los demás.</summary>
    public async Task<Resultado<IReadOnlyList<ImportacionPdf>>> ImportarNuevosAsync(
        ContextoSociedadEjercicio ctx, IProgress<ImportacionPdf>? progreso = null, CancellationToken cancelacion = default)
    {
        var nuevos = await BuscarPdfNuevosAsync(ctx, cancelacion);
        if (!nuevos.EsCorrecto) return Resultado<IReadOnlyList<ImportacionPdf>>.Fallo(nuevos.Errores);
        var resultado = new List<ImportacionPdf>();
        foreach (var pdf in nuevos.Valor)
        {
            cancelacion.ThrowIfCancellationRequested();
            var r = await ImportarAsync(ctx, pdf.Ruta, cancelacion);
            resultado.Add(r);
            progreso?.Report(r);
        }
        return Resultado<IReadOnlyList<ImportacionPdf>>.Correcto(resultado);
    }

    /// <summary>
    /// El asistente de «¿Es activo?» (activos/alta-desde-compra 2026-12-09) guarda al momento la marca, el activo y la cuenta de la factura, sin cambiar su
    /// versión: la ficha abierta los lleva ya y la guarda después sin conflicto.
    /// </summary>
    public Task EnlazarActivoAsync(int idRegistro, bool esActivo, int? idActivo, string? cuenta, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE FacturasCompra SET EsActivo = ?, IdActivo = ?, CuentaGasto = ? WHERE IdRegistro = ?",
            esActivo, idActivo, string.IsNullOrWhiteSpace(cuenta) ? null : cuenta.Trim(), idRegistro), cancelacion);

    /// <summary>Importe mínimo para activar de la sociedad (Sociedades.ImporteMinimoActivar; 300 € sin él).</summary>
    public Task<decimal> ImporteMinimoActivarAsync(string idSociedad, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s => (await PropuestaTipoCompra.DatosAsync(s, idSociedad, null)).ImporteMinimoActivar, cancelacion);

    public Task<FacturaCompra?> CargarAsync(int idRegistro, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            var f = await RepositorioFacturasCompra.CargarAsync(s, idRegistro);
            if (f is null || f.RutasGuardadas.Count == 0) return f;
            var raiz = await RaizAsync(s, f.Ejercicio.IdSociedad);
            f.RutaPdf = LocalizarPdf(f.RutasGuardadas, raiz, await CarpetaAsync(s, raiz, f.Ejercicio));
            return f;
        }, cancelacion);

    /// <summary>Facturas de compra del ejercicio para la lista de la pantalla, con el PDF localizado.</summary>
    public Task<IReadOnlyList<FilaFacturaCompra>> ListarAsync(ContextoSociedadEjercicio ctx, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            var filas = await RepositorioFacturasCompra.ListarAsync(s, ctx);
            var raiz = await RaizAsync(s, ctx.IdSociedad);
            var carpeta = await CarpetaAsync(s, raiz, ctx);
            foreach (var f in filas.Where(f => f.RutasGuardadas.Count > 0)) f.RutaPdf = LocalizarPdf(f.RutasGuardadas, raiz, carpeta);
            return filas;
        }, cancelacion);

    /// <summary>
    /// «Es una factura duplicada, anular asiento» de una factura sin contabilizar (compras/factura-compra 2026-12-16): solo la marca como duplicada.
    /// La contabilizada pasa por <see cref="ContabilizadorCompras.DeshacerAsync"/> con comoDuplicada, que anula antes su asiento. Si estaba
    /// conciliada con el banco, el movimiento pasa a la buena de <paramref name="buenas"/> o se desenlaza (compras/factura-compra 2026-12-23);
    /// devuelve qué ha hecho con él ("" si no estaba conciliada).
    /// </summary>
    public Task<Resultado<string>> MarcarDuplicadaAsync(int idRegistro, IReadOnlyCollection<int>? buenas = null, CancellationToken cancelacion = default) =>
        bd.EnTransaccionAsync(async s =>
        {
            if (await s.EscalarAsync("SELECT Exportada FROM FacturasCompra WHERE IdRegistro = ?", idRegistro) is true)
                return Resultado<string>.Fallo(new Error("Compras.DuplicadaExportada", "La factura está contabilizada: no la marco como duplicada sin anular antes su asiento.",
                    $"Registro {idRegistro.ToString(CultureInfo.InvariantCulture)}", "Otro operador la ha contabilizado mientras tanto.",
                    "Pulsa Actualizar (F5) y vuelve a elegir «Es una factura duplicada, anular asiento»: anulará su asiento."));
            await ContabilizadorCompras.MarcarDuplicadaAsync(s, idRegistro);
            return Resultado<string>.Correcto(await TrasladoBancoDuplicada.TrasladarAsync(s, idRegistro, buenas ?? []));
        }, cancelacion);

    /// <summary>
    /// «Es correcta. Suprimir aviso» (compras/factura-compra 2026-12-16, propietario: que ya no aparezca en S10): marca la factura y sus posibles
    /// duplicadas como revisadas; entre ellas ya no se avisan, y una factura nueva que se les parezca vuelve a avisar.
    /// </summary>
    public Task MarcarCorrectasAsync(IReadOnlyCollection<int> idsRegistro, CancellationToken cancelacion = default) =>
        idsRegistro.Count == 0 ? Task.CompletedTask : bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE FacturasCompra SET DuplicadaRevisada = True WHERE IdRegistro IN (" +
            string.Join(", ", idsRegistro.Select(i => i.ToString(CultureInfo.InvariantCulture))) + ")"), cancelacion);

    /// <summary>Facturas de compra de la empresa de todos los ejercicios, para buscar duplicadas (compras/factura-compra 2026-12-12).</summary>
    public Task<IReadOnlyList<FacturaParaDuplicados>> ParaDuplicadosAsync(string idSociedad, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(s => RepositorioFacturasCompra.ParaDuplicadosAsync(s, idSociedad), cancelacion);

    /// <summary>
    /// Facturas recibidas de un tercero (sus proveedores en la sociedad, o su NIF si la factura no tiene proveedor) en unos
    /// ejercicios, con el PDF localizado: pestaña Compras de la ficha del tercero (terceros/pantallas 2026-12-01).
    /// </summary>
    public Task<IReadOnlyList<FilaFacturaCompra>> ListarDeTerceroAsync(IReadOnlyList<ContextoSociedadEjercicio> ejercicios, IReadOnlyList<int> idsProveedor, string? nif,
        CancellationToken cancelacion = default) =>
        bd.EjecutarAsync<IReadOnlyList<FilaFacturaCompra>>(async s =>
        {
            var todas = new List<FilaFacturaCompra>();
            if (ejercicios.Count == 0) return todas;
            var raiz = await RaizAsync(s, ejercicios[0].IdSociedad);
            foreach (var ctx in ejercicios)
            {
                var filas = await RepositorioFacturasCompra.ListarAsync(s, ctx, idsProveedor, nif);
                var carpeta = await CarpetaAsync(s, raiz, ctx);
                foreach (var f in filas.Where(f => f.RutasGuardadas.Count > 0)) f.RutaPdf = LocalizarPdf(f.RutasGuardadas, raiz, carpeta);
                todas.AddRange(filas);
            }
            return todas;
        }, cancelacion);

    /// <summary>Ejercicios de la sociedad, del más antiguo al más reciente.</summary>
    public Task<IReadOnlyList<ContextoSociedadEjercicio>> EjerciciosAsync(string idSociedad, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync<IReadOnlyList<ContextoSociedadEjercicio>>(async s =>
        {
            var filas = await s.ConsultarAsync("SELECT IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ?",
                r => (Id: r.Entero("IdSociedadEjercicio"), Anio: (r.Texto("Ejercicio") ?? "").Trim()), idSociedad);
            return filas.Where(f => int.TryParse(f.Anio, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                .Select(f => new ContextoSociedadEjercicio(idSociedad, f.Id, int.Parse(f.Anio, CultureInfo.InvariantCulture)))
                .OrderBy(c => c.Ejercicio).ToList();
        }, cancelacion);

    private async Task<string?> RaizAsync(ISesionDatos s, string idSociedad)
    {
        var (_, raiz) = await RepositorioFacturasCompra.EmpresaAsync(s, idSociedad);
        return string.IsNullOrWhiteSpace(raiz) ? null : RaizEmpresa(raiz);
    }

    private static async Task<string?> CarpetaAsync(ISesionDatos s, string? raiz, ContextoSociedadEjercicio ctx) =>
        CarpetaEjercicio(raiz, await RepositorioFacturasCompra.CarpetaComprasEjercicioAsync(s, ctx.IdSociedadEjercicio), ctx.Ejercicio);

    /// <summary>
    /// PDF de una factura ya registrada: la primera ruta grabada que exista (una ruta sin unidad, dentro de la carpeta de compras
    /// del ejercicio, <paramref name="carpetaEjercicio"/>); si ninguna existe (el ERP guardaba rutas
    /// completas de unidades que han cambiado, p. ej. D:\SynologyBox\2025\Proveedores\…), la misma factura dentro de la
    /// carpeta de la empresa: lo que va desde «&lt;ejercicio&gt;\Proveedores\» se busca en «&lt;raíz&gt;\&lt;ejercicio&gt;\Proveedores\».
    /// No cambia lo grabado. Sin ninguna, la primera ruta grabada (la fila sale como «PDF no encontrado»).
    /// </summary>
    internal static string LocalizarPdf(IReadOnlyList<string> guardadas, string? raiz, string? carpetaEjercicio = null)
    {
        if (guardadas.Count == 0) return string.Empty;
        guardadas = guardadas.Select(g => Resolver(g, carpetaEjercicio)).ToList();
        if (guardadas.FirstOrDefault(File.Exists) is { } existente) return existente;
        if (raiz is not null)
            foreach (var ruta in guardadas)
                if (Reubicar(ruta, raiz) is { } nueva && File.Exists(nueva)) return nueva;
        return guardadas[0];
    }

    /// <summary>
    /// La ruta grabada dentro de otra raíz: busca el último tramo «&lt;año&gt;\Proveedores» (sin distinguir mayúsculas) y
    /// conserva lo que hay a partir de él. Null si la ruta no sigue esa estructura.
    /// </summary>
    internal static string? Reubicar(string ruta, string raiz)
    {
        var tramos = ruta.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = tramos.Length - 3; i >= 0; i--)
        {
            if (tramos[i].Length == 4 && tramos[i].All(char.IsAsciiDigit) && tramos[i + 1].Equals("Proveedores", StringComparison.OrdinalIgnoreCase))
                return Path.Combine([raiz, tramos[i], "Proveedores", .. tramos[(i + 2)..]]);
        }
        return null;
    }

    /// <summary>Proveedores de la empresa con su tercero, su NIF y su nombre (buscar por NIF y abrir la ficha).</summary>
    public Task<IReadOnlyList<ProveedorFicha>> ProveedoresAsync(ContextoSociedadEjercicio ctx, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(s => RepositorioFacturasCompra.ProveedoresFichaAsync(s, ctx.IdSociedad), cancelacion);

    /// <summary>Si cada factura se puede eliminar, en el orden dado (compras/pantallas 2026-11-25); las que ya no existen no salen.</summary>
    public Task<IReadOnlyList<ComprobacionEliminacion>> ComprobarEliminarAsync(IReadOnlyList<int> idsRegistro, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(async s =>
        {
            var r = new List<ComprobacionEliminacion>();
            foreach (var id in idsRegistro)
                if (await EliminacionFacturaCompra.ComprobarAsync(s, id, _reloj.Ahora.Date) is { } c) r.Add(c);
            return (IReadOnlyList<ComprobacionEliminacion>)r;
        }, cancelacion);

    /// <summary>
    /// Elimina una factura de compra registrada por error que no ha llegado a la contabilidad (<see cref="ClaseEliminacion.Directa"/>; una
    /// exportada en el trimestre activo, después de deshacer su exportación): su registro, su desglose y sus vínculos del gestor documental, en
    /// una transacción. Su PDF va a la papelera de Windows (Q2 a), así se puede recuperar y «Buscar PDF nuevos» no lo vuelve a registrar; no va
    /// si otra factura usa el mismo PDF o, en el entorno de pruebas, si está en una carpeta de producción. Conciliada con un movimiento del banco,
    /// solo se elimina con <paramref name="desenlazar"/> (el operador ha aceptado desenlazarlo, compras/pantallas 2026-12-20 19:34): el enlace
    /// se va con la factura y el movimiento conserva su cuenta y su asiento.
    /// </summary>
    public async Task<Resultado<FacturaCompraEliminada>> EliminarAsync(int idRegistro, CancellationToken cancelacion = default, bool desenlazar = false)
    {
        var factura = await CargarAsync(idRegistro, cancelacion);
        if (factura is null)
            return Resultado<FacturaCompraEliminada>.Fallo(new Error("Compras.NoEncontrada", "La factura ya no existe: puede que otro puesto la haya eliminado.",
                $"Factura de compra {idRegistro}", null, "Pulsa F5 para actualizar la lista."));
        var comprobacion = await bd.EnTransaccionAsync(async s =>
        {
            var c = await EliminacionFacturaCompra.ComprobarAsync(s, idRegistro, _reloj.Ahora.Date);
            if (c is { Clase: ClaseEliminacion.Directa } && (desenlazar || c.LineaN43 is null)) await EliminacionFacturaCompra.BorrarAsync(s, idRegistro);
            return c;
        });
        if (comprobacion is { Clase: ClaseEliminacion.Directa, LineaN43: not null } && !desenlazar)
            return Resultado<FacturaCompraEliminada>.Fallo(new Error("Compras.NoEliminableConciliada", $"No he eliminado la {factura.Rotulo.ToLowerInvariant()}: " +
                $"está conciliada con el {comprobacion.Movimiento}.", factura.Rotulo, "Al eliminarla, ese movimiento se queda sin su factura.",
                "Vuelve a eliminarla y acepta desenlazar la línea N43."));
        if (comprobacion is not { Clase: ClaseEliminacion.Directa })
            return Resultado<FacturaCompraEliminada>.Fallo(new Error("Compras.NoEliminable", $"No he eliminado la {factura.Rotulo.ToLowerInvariant()}: " +
                (comprobacion?.Clase == ClaseEliminacion.DeshacerAntes ? "está exportada." : comprobacion?.Motivo ?? "ya no existe."), factura.Rotulo, null,
                comprobacion?.Clase == ClaseEliminacion.DeshacerAntes ? "Deshaz antes su exportación." : comprobacion?.QueHacer));

        var ruta = factura.RutaPdf;
        string? aviso = null;
        var papelera = false;
        if (ruta.Length > 0 && File.Exists(ruta))
        {
            var otras = Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM FacturasCompra WHERE MD5 = ?", factura.Md5)), CultureInfo.InvariantCulture);
            if (otras > 0) aviso = "Otra factura registrada usa el mismo PDF: lo he dejado en su carpeta.";
            else if (ProConta.Nucleo.Ficheros.EntornoFicheros.Protegida(ruta)) aviso = "Estás en el entorno de pruebas y el PDF está en una carpeta de producción: lo he dejado donde estaba.";
            else if (ProConta.Documentos.Papelera.Enviar(ruta)) papelera = true;
            else aviso = $"No he podido mandar el PDF a la papelera (¿está abierto en otro programa?). Bórralo a mano si no lo quieres: {ruta}. Si lo dejas, «Buscar PDF nuevos» lo volverá a registrar.";
        }
        return Resultado<FacturaCompraEliminada>.Correcto(new FacturaCompraEliminada(idRegistro, factura.Rotulo, ruta, papelera, aviso));
    }

    /// <summary>
    /// Guarda lo que el operador ha revisado o corregido en una factura sin contabilizar. Con proveedor, número, fecha e
    /// importes que cuadran, deja de pedir revisión. Si otro operador la cambió mientras tanto, no se pisa.
    /// </summary>
    /// <remarks>
    /// <paramref name="elegidos"/>: dónde eligió el operador cada campo en el visor, para que la plantilla aprenda de ahí.
    /// <paramref name="revisada"/> false (volver a reconocer varias, compras/pantallas 2026-12-06): guarda la lectura nueva tal cual,
    /// sin quitar la marca de revisión ni enseñar las plantillas, porque nadie la ha revisado.
    /// </remarks>
    public async Task<Resultado> GuardarAsync(FacturaCompra factura, IReadOnlyDictionary<string, PuntoDocumento>? elegidos = null, CancellationToken cancelacion = default, bool revisada = true)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (factura.IdRegistro <= 0) throw new ArgumentException("Solo se guardan facturas ya registradas.", nameof(factura));
        var validacion = factura.Validar(deLectura: !revisada);
        if (!validacion.EsCorrecto) return validacion;
        if (!revisada && factura.SignosDistintos) factura.RequiereRevision = true;
        if (revisada && factura.Lista) factura.RequiereRevision = false;
        var r = await bd.EnTransaccionAsync(s => RepositorioFacturasCompra.ActualizarAsync(s, factura), cancelacion);
        if (!r.EsCorrecto) return Resultado.Fallo(r.Errores);
        factura.Version = r.Valor;
        await MoverDesdeRaizAsync(factura, cancelacion);
        await SincronizarDocumentoAsync(factura, cancelacion);
        if (revisada) await AprenderAsync(factura, elegidos, cancelacion);
        return Resultado.Correcto();
    }

    /// <summary>
    /// Enseña las plantillas con los valores de una factura sin cambiar sus datos: para las contabilizadas, que no se
    /// modifican desde aquí hasta la entrega 3 (compras/pantallas 2026-11-05 20:29).
    /// </summary>
    public Task EnsenarAsync(FacturaCompra factura, IReadOnlyDictionary<string, PuntoDocumento>? elegidos = null, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return AprenderAsync(factura, elegidos, cancelacion);
    }

    /// <summary>
    /// «Separar facturas» (compras/pantallas 2026-11-05 20:29): el PDF tiene dos facturas y la segunda empieza en
    /// <paramref name="paginaSegunda"/>. El original pasa a .BAK, la primera parte se queda con el nombre original y en el
    /// mismo registro (se reconoce de nuevo; se conservan la imputación y las notas) y la segunda se escribe con
    /// <paramref name="nombreSegunda"/> y se registra como factura nueva. No se hace con facturas contabilizadas.
    /// </summary>
    public async Task<Resultado<ImportacionPdf>> SepararAsync(ContextoSociedadEjercicio ctx, FacturaCompra factura, int paginaSegunda, string nombreSegunda, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        Resultado<ImportacionPdf> Fallo(string codigo, string mensaje, string? accion = null) =>
            Resultado<ImportacionPdf>.Fallo(new Error(codigo, mensaje, factura.Rotulo, null, accion));
        if (factura.Contabilizada) return Fallo("Compras.SepararContabilizada", "La factura está contabilizada y no se separa desde aquí.", "Deshaz antes su contabilización.");
        var ruta = factura.RutaPdf;
        if (!File.Exists(ruta)) return Fallo("Compras.PdfNoEncontrado", $"No encuentro el PDF. Ruta intentada: {ruta}.",
            "Puede que lo hayan movido o borrado de la carpeta de compras: vuelve a dejarlo allí y pulsa Actualizar (F5) en Facturas de compra.");
        // En pruebas, un PDF de la carpeta de producción (el NAS) se separa sobre su copia en datospruebas\externas, que pasa a ser su ruta.
        var editable = ProConta.Nucleo.Ficheros.EntornoFicheros.CopiaEditable(ruta);
        if (!string.Equals(editable, ruta, StringComparison.OrdinalIgnoreCase))
        {
            await bd.EnTransaccionAsync(async s => { await RepositorioFacturasCompra.ReubicarPdfAsync(s, factura.IdRegistro, editable, factura.Carpeta); return Resultado.Correcto(); }, cancelacion);
            factura.RutaPdf = ruta = editable;
        }
        var nombre = (nombreSegunda ?? "").Trim();
        if (!nombre.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) nombre += ".pdf";
        if (nombre.Length <= 4 || nombre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nombre.Contains('\\') || nombre.Contains('/'))
            return Fallo("Compras.NombreNoValido", $"«{nombre}» no vale como nombre de fichero.", "Escribe solo el nombre, sin carpeta ni caracteres como \\ / : * ? \" < > |.");
        var carpeta = Path.GetDirectoryName(ruta)!;
        var ruta2 = Path.Combine(carpeta, nombre);
        if (File.Exists(ruta2) || string.Equals(ruta2, ruta, StringComparison.OrdinalIgnoreCase))
            return Fallo("Compras.NombreExiste", $"Ya hay un fichero {nombre} en la carpeta.", "Elige otro nombre para la segunda factura.");

        byte[] primera, segunda;
        try
        {
            var bytes = await File.ReadAllBytesAsync(ruta, cancelacion);
            var paginas = Integraciones.DivisorPdf.ContarPaginas(bytes);
            if (paginas < 2) return Fallo("Compras.UnaPagina", "El PDF solo tiene una página: no hay nada que separar.", "Regístrala como una sola factura.");
            if (paginaSegunda < 2 || paginaSegunda > paginas)
                return Fallo("Compras.PaginaNoValida", $"La segunda factura tiene que empezar entre la página 2 y la {paginas}.",
                    $"Escribe en «La segunda factura empieza en la página» un número del 2 al {paginas} y vuelve a separarla.");
            (primera, segunda) = Integraciones.DivisorPdf.Dividir(bytes, paginaSegunda);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ArgumentOutOfRangeException)
        {
            var (causa, accion) = CausaLecturaPdf(ex);
            return Resultado<ImportacionPdf>.Fallo(ErrorDeExcepcion.Explicar(ex, "Compras.PdfIlegible", "No he podido partir el PDF en dos facturas.", causa, accion, factura.Rotulo));
        }

        var bak = Path.ChangeExtension(ruta, ".BAK");
        for (var n = 2; File.Exists(bak); n++) bak = Path.ChangeExtension(ruta, $".{n}.BAK");
        var temporal = ruta + ".separando";
        try
        {
            await File.WriteAllBytesAsync(temporal, primera, cancelacion);
            await File.WriteAllBytesAsync(ruta2, segunda, cancelacion);
            File.Move(ruta, bak);
            File.Move(temporal, ruta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Se deja la carpeta como estaba.
            if (!File.Exists(ruta) && File.Exists(bak)) File.Move(bak, ruta);
            if (File.Exists(temporal)) File.Delete(temporal);
            if (File.Exists(ruta2)) File.Delete(ruta2);
            return Resultado<ImportacionPdf>.Fallo(ErrorDeExcepcion.Explicar(ex, "Compras.SepararCarpeta", "No he podido guardar las dos facturas separadas en la carpeta: la he dejado como estaba.",
                ex is UnauthorizedAccessException ? "No tienes permiso para escribir en la carpeta de compras." : "El PDF está abierto en otro programa o la carpeta compartida no está disponible.",
                "Cierra el PDF si lo tienes abierto, comprueba que la carpeta de compras está conectada y vuelve a separar.", factura.Rotulo));
        }

        // La primera parte sigue en el mismo registro con su nueva lectura; la imputación y las notas se conservan.
        var (_, leida) = await ProbarAsync(ctx, ruta, cancelacion);
        leida.IdRegistro = factura.IdRegistro;
        leida.Version = factura.Version;
        leida.CuentaGasto = factura.CuentaGasto;
        leida.IdCentroCoste = factura.IdCentroCoste;
        leida.CuentaFormaPago = factura.CuentaFormaPago;
        leida.IdFormaPago = factura.IdFormaPago;
        leida.Notas = factura.Notas;
        leida.Operacion = factura.Operacion;
        leida.Producto = factura.Producto;
        leida.TipoFactura = factura.TipoFactura;
        leida.IvaCobradoPorError = factura.IvaCobradoPorError;
        leida.LlevaNuestroNif = factura.LlevaNuestroNif;
        // Es una lectura nueva: queda pendiente de revisar aunque la factura se hubiera guardado antes.
        leida.RequiereRevision = true;
        var reemplazo = await bd.EnTransaccionAsync(s => RepositorioFacturasCompra.ReemplazarPdfAsync(s, leida), cancelacion);
        if (!reemplazo.EsCorrecto) return Resultado<ImportacionPdf>.Fallo(reemplazo.Errores);
        await SincronizarDocumentoAsync(leida, cancelacion);
        return Resultado<ImportacionPdf>.Correcto(await ImportarAsync(ctx, ruta2, cancelacion));
    }

    /// <summary>
    /// Asiento de la factura, si está contabilizada. Las del ERP se encuentran por el apunte del proveedor con su número de
    /// factura y la ruta del PDF; las de ProContaVF, por FacturasCompra.IdAsientoContable.
    /// </summary>
    public Task<AsientoFactura?> AsientoAsync(ContextoSociedadEjercicio ctx, FacturaCompra factura, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        var idSe = factura.Ejercicio.IdSociedadEjercicio > 0 ? factura.Ejercicio.IdSociedadEjercicio : ctx.IdSociedadEjercicio;
        if (factura.IdAsientoContable is int propio)
            return bd.EjecutarAsync(s => RepositorioFacturasCompra.AsientoPorIdAsync(s, idSe, propio), cancelacion);
        if (!factura.Contabilizada || string.IsNullOrWhiteSpace(factura.NumeroFactura) || string.IsNullOrWhiteSpace(factura.CuentaContableProveedor))
            return Task.FromResult<AsientoFactura?>(null);
        return bd.EjecutarAsync(s => RepositorioFacturasCompra.AsientoErpAsync(s, idSe, factura.NumeroFactura.Trim(), factura.CuentaContableProveedor.Trim()), cancelacion);
    }

    /// <summary>Máximo de plantillas por proveedor y campo (formatos distintos de factura).</summary>
    internal const int MaxPlantillasPorCampo = 5;

    /// <summary>
    /// Guardar enseña (compras/reconocimiento 2026-11-05 18:42): los valores guardados de NIF, número, fecha y total son los
    /// buenos. Cada plantilla del proveedor que en este PDF lee el valor bueno suma un acierto; la que lee otro se descarta;
    /// si ninguna lo lee, se aprende una nueva. Un fallo al leer el PDF no impide guardar: simplemente no se aprende.
    /// </summary>
    internal async Task AprenderAsync(FacturaCompra factura, IReadOnlyDictionary<string, PuntoDocumento>? elegidos, CancellationToken cancelacion)
    {
        var carpeta = FacturaCompra.CarpetaDe(factura.RutaPdf);
        var nif = RepositorioPlantillasCompra.Clave(factura.NifProveedor);
        if (carpeta.Length == 0 && nif is null || !File.Exists(factura.RutaPdf)) return;
        DocumentoFacturaExtraido documento;
        try { documento = reconocimiento.Extraer(factura.RutaPdf); }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos) { return; }
        var valores = ValoresGuardados(factura);
        if (valores.Count == 0) return;
        var ahora = _reloj.Ahora;
        await bd.EnTransaccionAsync(async s =>
        {
            var existentes = await RepositorioPlantillasCompra.DelProveedorAsync(s, factura.Ejercicio.IdSociedad, nif, carpeta);
            foreach (var (campo, valor) in valores)
            {
                var delCampo = existentes.Where(p => p.Campo == campo).ToList();
                // Si el operador eligió en el visor dónde está el valor, manda ese sitio: las plantillas que leen de otro se quitan
                // aunque hoy acierten (por ejemplo, una fecha de vencimiento que coincide con la de la factura).
                var elegida = elegidos?.GetValueOrDefault(campo) is { } punto ? PlantillasReconocimiento.Aprender(documento, campo, valor, punto, soloAhi: true) : null;
                var acertada = false;
                foreach (var p in delCampo)
                {
                    var leido = PlantillasReconocimiento.Leer(documento, p);
                    if (leido is null) continue;
                    var vale = PlantillasReconocimiento.Coincide(campo, leido, valor) && (elegida is null || PlantillasReconocimiento.MismoSitio(p, elegida));
                    if (vale) { await RepositorioPlantillasCompra.AcertarAsync(s, p.IdPlantilla, nif, ahora); acertada = true; }
                    else await RepositorioPlantillasCompra.BorrarAsync(s, p.IdPlantilla);
                }
                if (acertada || (elegida ?? PlantillasReconocimiento.Aprender(documento, campo, valor)) is not { } nueva) continue;
                await RepositorioPlantillasCompra.InsertarAsync(s, factura.Ejercicio.IdSociedad, nif, carpeta, nueva, ahora);
                var sobrantes = (await RepositorioPlantillasCompra.DelProveedorAsync(s, factura.Ejercicio.IdSociedad, nif, carpeta))
                    .Where(p => p.Campo == campo).Skip(MaxPlantillasPorCampo).ToList();
                foreach (var p in sobrantes) await RepositorioPlantillasCompra.BorrarAsync(s, p.IdPlantilla);
            }
            return true;
        }, cancelacion);
    }

    /// <summary>
    /// Dónde leen en el PDF las plantillas del proveedor el valor de cada campo de la factura (compras/pantallas 2026-11-07):
    /// el visor marca en verde esa aparición. Solo los campos cuya plantilla lee el valor que tiene la factura.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, PuntoDocumento>> PuntosPlantillaAsync(FacturaCompra factura, CancellationToken cancelacion = default)
    {
        ArgumentNullException.ThrowIfNull(factura);
        var vacio = new Dictionary<string, PuntoDocumento>();
        var carpeta = FacturaCompra.CarpetaDe(factura.RutaPdf);
        if (!File.Exists(factura.RutaPdf)) return vacio;
        var plantillas = await bd.EjecutarAsync(s => RepositorioPlantillasCompra.DelProveedorAsync(s, factura.Ejercicio.IdSociedad, factura.NifProveedor, carpeta), cancelacion);
        if (plantillas.Count == 0) return vacio;
        DocumentoFacturaExtraido documento;
        try { documento = reconocimiento.Extraer(factura.RutaPdf); }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcepcionDatos) { return vacio; }
        var puntos = new Dictionary<string, PuntoDocumento>();
        foreach (var (campo, valor) in ValoresGuardados(factura))
            foreach (var p in plantillas.Where(p => p.Campo == campo).OrderByDescending(p => p.Aciertos))
                // La primera plantilla que lee el valor guardado: puede haber otra más antigua que lea en otro sitio.
                if (PlantillasReconocimiento.LeerConPunto(documento, p) is { } leido && PlantillasReconocimiento.Coincide(campo, leido.Valor, valor))
                {
                    puntos[campo] = leido.Punto;
                    break;
                }
        return puntos;
    }

    /// <summary>Valores guardados que sirven de verdad para las plantillas; en moneda extranjera, el total en esa moneda.</summary>
    internal static IReadOnlyList<(string Campo, string Valor)> ValoresGuardados(FacturaCompra f)
    {
        var valores = new List<(string, string)>();
        if (!string.IsNullOrWhiteSpace(f.NifProveedor)) valores.Add((PlantillasReconocimiento.Nif, f.NifProveedor));
        if (!string.IsNullOrWhiteSpace(f.NumeroFactura)) valores.Add((PlantillasReconocimiento.Numero, f.NumeroFactura));
        if (f.Fecha is { } fecha) valores.Add((PlantillasReconocimiento.Fecha, fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        var total = f.Divisa != "EUR" ? f.ImporteTotalDivisa ?? f.ImporteTotal : f.ImporteTotal;
        if (total is { } t) valores.Add((PlantillasReconocimiento.Total, t.ToString("0.00", CultureInfo.InvariantCulture)));
        if (!string.IsNullOrWhiteSpace(f.ConceptoFactura)) valores.Add((PlantillasReconocimiento.Concepto, f.ConceptoFactura.Trim()));
        return valores;
    }

    /// <summary>
    /// Modo «Probar»: compara campo a campo lo grabado con lo que el motor lee ahora del mismo PDF. Los números se comparan
    /// limpios (solo letras y dígitos), las fechas por día y los importes al céntimo. No escribe nada.
    /// </summary>
    public static IReadOnlyList<ComparacionCampo> Comparar(FacturaCompra grabada, FacturaCompra leida)
    {
        ArgumentNullException.ThrowIfNull(grabada);
        ArgumentNullException.ThrowIfNull(leida);
        static string Imp(decimal? v) => v is { } x ? x.ToString("N2", CultureInfo.GetCultureInfo("es-ES")) : "";
        static string Fec(DateTime? v) => v is { } x ? x.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
        static string Num(string? v) => new((v ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        static string Nif(string? v) => MotorReconocimientoFacturaCompra.CompactarNif(v);
        // Al céntimo: el ERP grabó algunos importes con cuatro decimales (14,0154 frente a 14,02 leído).
        static decimal? Cent(decimal? v) => v is { } x ? MotorReconocimientoFacturaCompra.Redondear(x) : null;
        ComparacionCampo C(string campo, string g, string l, bool igual) => new(campo, g, l, igual, g.Length == 0);
        return
        [
            C("NIF", grabada.NifProveedor ?? "", leida.NifProveedor ?? "", Nif(grabada.NifProveedor) == Nif(leida.NifProveedor)),
            C("Número", grabada.NumeroFactura, leida.NumeroFactura, Num(grabada.NumeroFactura) == Num(leida.NumeroFactura)),
            C("Fecha", Fec(grabada.Fecha), Fec(leida.Fecha), grabada.Fecha?.Date == leida.Fecha?.Date),
            C("Base", Imp(grabada.BaseImponible), Imp(leida.BaseImponible), Cent(grabada.BaseImponible) == Cent(leida.BaseImponible)),
            C("IVA", Imp(grabada.CuotaIva), Imp(leida.CuotaIva), Cent(grabada.CuotaIva) == Cent(leida.CuotaIva)),
            C("Total", Imp(grabada.ImporteTotal), Imp(leida.ImporteTotal), Cent(grabada.ImporteTotal) == Cent(leida.ImporteTotal))
        ];
    }

    /// <summary>Carpeta histórica con su cuenta o proveedor y el NIF del catálogo de terceros.</summary>
    internal sealed record AliasCarpeta(string Carpeta, string? Cuenta, ProveedorEmpresa? Proveedor, string? Nif);

    /// <summary>
    /// Une cada carpeta histórica con su proveedor: por IdProveedor si la factura lo tiene, o por el código de cuenta en
    /// cualquier ejercicio de la empresa. El NIF sale del tercero (el NIF grabado en las facturas del ERP no es fiable).
    /// </summary>
    internal static List<AliasCarpeta> ResolverCarpetas(
        IEnumerable<(string Carpeta, string? Cuenta, int? IdProveedor)> historicas, IReadOnlyList<ProveedorEmpresa> proveedores)
    {
        var porId = proveedores.ToDictionary(p => p.IdProveedor);
        var porCodigo = proveedores.SelectMany(p => p.Codigos.Select(c => (c, p)))
            .GroupBy(x => x.c, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(x => x.p.IdProveedor).Distinct().Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().p, StringComparer.OrdinalIgnoreCase);
        var lista = new List<AliasCarpeta>();
        foreach (var (carpeta, cuenta, idProveedor) in historicas)
        {
            if (carpeta.Length == 0) continue;
            var p = idProveedor is { } id && porId.TryGetValue(id, out var pi) ? pi
                : cuenta is not null && porCodigo.TryGetValue(cuenta, out var pc) ? pc : null;
            lista.Add(new AliasCarpeta(carpeta, cuenta, p, Vacio(p?.Nif)));
        }
        return lista;
    }

    /// <summary>
    /// Carpeta histórica que corresponde a la ruta: la que coincide exactamente con algún tramo de la ruta, sin acentos ni signos, y solo si
    /// no hay dos proveedores distintos con ella. Sin coincidencias parciales: «Miele» no es «Mielectro» (compras/pantallas 2026-12-12).
    /// </summary>
    internal static AliasCarpeta? ElegirCarpeta(string rutaPdf, IReadOnlyList<AliasCarpeta> alias)
    {
        var partes = rutaPdf.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Select(Normalizar).Where(p => p.Length >= 3).ToArray();
        if (partes.Length == 0) return null;
        var candidatos = alias.Where(a => Normalizar(a.Carpeta) is { Length: > 0 } n && partes.Contains(n, StringComparer.Ordinal)).ToList();
        if (candidatos.Count == 0) return null;
        return candidatos.Select(Clave).Distinct().Count() > 1 ? null : candidatos[0];
    }

    private static string Clave(AliasCarpeta a) => a.Proveedor is { } p ? $"P{p.IdProveedor}" : $"C{a.Cuenta?.ToUpperInvariant()}";

    private static string Normalizar(string valor)
    {
        var sb = new StringBuilder();
        foreach (var c in valor.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    private static string? Vacio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
