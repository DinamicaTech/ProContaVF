using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Documentos;

/// <summary>
/// Gestor documental sobre Access y el disco (documentos 2026-11-18): un catálogo de los documentos de cada sociedad con sus versiones (ficheros
/// inmutables en la carpeta de documentos de la empresa) y sus vínculos. Los que se suben a mano entran en la bandeja «Por clasificar» con una
/// propuesta leída del fichero y se archivan en «Documentos\…»; los módulos productores guardan los suyos con <see cref="GuardarAsync"/> o
/// <see cref="RegistrarAsync"/>, decidiendo ellos el nombre y la subcarpeta. Nunca se sobrescribe un fichero ni se borra uno vinculado; desvincular
/// no toca el fichero.
/// </summary>
public sealed partial class ServicioDocumentos
{
    /// <summary>Por qué no se ha podido escribir o mover un fichero de documentos, con las palabras del operador.</summary>
    internal static string CausaFichero(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "No tienes permiso para escribir en la carpeta de documentos de la empresa.",
        IOException => "El fichero está abierto en otro programa, o la carpeta de documentos no está disponible o no tiene espacio.",
        _ => "La base de datos no estaba disponible o el documento ha cambiado a la vez en otro puesto.",
    };

    private readonly IBaseDatos _bd;
    private readonly string _operador;
    private readonly IReloj _reloj;
    private readonly Func<Task<bool>>? _puede;

    public ServicioDocumentos(IBaseDatos bd, string operador, IReloj? reloj = null, Func<Task<bool>>? puede = null)
    {
        _bd = bd;
        _operador = operador;
        _reloj = reloj ?? RelojSistema.Instancia;
        _puede = puede;
    }

    /// <summary>Si el operador puede añadir, archivar, vincular y eliminar documentos (verlos lo puede cualquiera).</summary>
    public async Task<bool> PuedeAsync() => _puede is null || await _puede();

    private static Error SinPermiso(string registro) => new("Documentos.SinPermiso", "No tienes permiso para añadir, archivar, vincular ni eliminar documentos.", registro,
        "La acción «Documentos» tiene grupos asignados y el tuyo no está entre ellos.", "Pídeselo a quien administra los permisos.");

    private static Error SinCarpeta(string idSociedad) => new("Documentos.SinCarpeta", "La empresa no tiene carpeta de documentos, así que no sé dónde guardar los ficheros.",
        $"Sociedad {idSociedad}", "El campo «Carpeta de documentos» de la empresa está vacío.",
        "Escríbelo en Parámetros y tablas › Empresas › Carpeta de documentos (por ejemplo, una carpeta compartida junto a la BD) y vuelve a intentarlo.");

    private static Error NoEncontrado(int id) => new("Documentos.NoEncontrado", "No encuentro el documento: puede que otro operador lo haya eliminado.", $"Documento {id}",
        null, "Pulsa Actualizar (F5) para volver a leer la lista.");

    // ---------- carpeta y catálogo ----------

    /// <summary>Carpeta de documentos de la empresa (ruta completa) o null si no está configurada.</summary>
    public Task<string?> RaizAsync(string idSociedad) => _bd.EjecutarAsync(s => RaizAsync(s, idSociedad));

    private async Task<string?> RaizAsync(ISesionDatos s, string idSociedad)
    {
        var ruta = await s.EscalarAsync("SELECT RutaDocumentos FROM Sociedades WHERE IdSociedad = ?", idSociedad) as string;
        return string.IsNullOrWhiteSpace(ruta) ? null : RutasDocumentos.Raiz(ruta, _bd.Ruta);
    }

    public Task<IReadOnlyList<TipoDocumento>> TiposAsync() => _bd.EjecutarAsync(TiposAsync);

    private static Task<IReadOnlyList<TipoDocumento>> TiposAsync(ISesionDatos s) =>
        s.ConsultarAsync("SELECT Codigo, Nombre, Carpeta, Orden, PorAnio, Manual FROM TiposDocumento WHERE Activo = True ORDER BY Orden, Nombre",
            f => new TipoDocumento(f.Texto("Codigo")!, f.Texto("Nombre") ?? "", f.Texto("Carpeta") ?? "Otros", f.Entero("Orden"), f.Logico("PorAnio"), f.Logico("Manual")));

    // ---------- lectura ----------

    /// <summary>Documentos de la sociedad en un estado (bandeja o archivados), con su versión vigente y sus vínculos.</summary>
    public Task<IReadOnlyList<DocumentoListado>> ListarAsync(string idSociedad, string estado) => _bd.EjecutarAsync(async s =>
    {
        var raiz = await RaizAsync(s, idSociedad) ?? "";
        return await LeerDocumentosAsync(s, raiz, "d.IdSociedad = ? AND d.Estado = ?", idSociedad, estado);
    });

    /// <summary>Documentos vinculados a un registro (el panel Documentos de una ficha), archivados o por clasificar.</summary>
    public Task<IReadOnlyList<DocumentoListado>> DeAsync(string idSociedad, Vinculo destino) => _bd.EjecutarAsync(async s =>
    {
        var raiz = await RaizAsync(s, idSociedad) ?? "";
        var (filtro, p) = FiltroDestino(destino);
        var ids = await s.ConsultarAsync($"SELECT DISTINCT v.IdDocumento FROM DocumentosVinculos v INNER JOIN Documentos d ON v.IdDocumento = d.IdDocumento WHERE d.IdSociedad = ? AND {filtro}",
            f => f.Entero("IdDocumento"), [idSociedad, .. p]);
        if (ids.Count == 0) return (IReadOnlyList<DocumentoListado>)[];
        return await LeerDocumentosAsync(s, raiz, $"d.IdDocumento IN ({string.Join(",", ids)})");
    });

    /// <summary>Un documento con su versión vigente y sus vínculos; null si no existe.</summary>
    public Task<DocumentoListado?> LeerAsync(int idDocumento) => _bd.EjecutarAsync(s => LeerAsync(s, idDocumento));

    private async Task<DocumentoListado?> LeerAsync(ISesionDatos s, int idDocumento)
    {
        var soc = await s.EscalarAsync("SELECT IdSociedad FROM Documentos WHERE IdDocumento = ?", idDocumento) as string;
        if (soc is null) return null;
        var raiz = await RaizAsync(s, soc) ?? "";
        return (await LeerDocumentosAsync(s, raiz, "d.IdDocumento = ?", idDocumento)).FirstOrDefault();
    }

    /// <summary>Todas las versiones de un documento, de la más nueva a la más antigua.</summary>
    public Task<IReadOnlyList<VersionDocumento>> VersionesAsync(int idDocumento) => _bd.EjecutarAsync(async s =>
    {
        var soc = await s.EscalarAsync("SELECT IdSociedad FROM Documentos WHERE IdDocumento = ?", idDocumento) as string;
        var raiz = soc is null ? "" : await RaizAsync(s, soc) ?? "";
        return await s.ConsultarAsync("SELECT * FROM DocumentosVersiones WHERE IdDocumento = ? ORDER BY NumeroVersion DESC", f => Version(f, raiz), idDocumento);
    });

    /// <summary>
    /// Otro módulo ha movido o renombrado ficheros (p. ej. «Cambiar carpeta…» de Facturas recibidas, compras/pantallas 2026-12-12): graba la ruta
    /// nueva en las versiones de documento que apuntan a cada ruta vieja de <paramref name="cambios"/> (ruta completa vieja → nueva), relativa a la
    /// carpeta de documentos de su empresa cuando cae dentro. Va en la transacción del que llama. Devuelve cuántas versiones ha cambiado.
    /// </summary>
    public static async Task<int> ReubicarFicherosAsync(ISesionDatos s, string rutaBd, IReadOnlyDictionary<string, string> cambios)
    {
        if (cambios.Count == 0) return 0;
        var nombres = new HashSet<string>(cambios.Keys.Select(Path.GetFileName).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        var raices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (soc, ruta) in await s.ConsultarAsync("SELECT IdSociedad, RutaDocumentos FROM Sociedades", f => ((f.Texto("IdSociedad") ?? "").Trim(), f.Texto("RutaDocumentos"))))
            if (!string.IsNullOrWhiteSpace(ruta)) raices[soc] = RutasDocumentos.Raiz(ruta, rutaBd);
        var versiones = await s.ConsultarAsync(
            "SELECT v.IdVersionDocumento, v.Ruta, d.IdSociedad FROM DocumentosVersiones v INNER JOIN Documentos d ON v.IdDocumento = d.IdDocumento",
            f => (Id: f.Entero("IdVersionDocumento"), Ruta: f.Texto("Ruta") ?? "", Soc: (f.Texto("IdSociedad") ?? "").Trim()));
        var n = 0;
        foreach (var v in versiones)
        {
            if (v.Ruta.Length == 0 || !nombres.Contains(Path.GetFileName(v.Ruta))) continue;
            var raiz = raices.GetValueOrDefault(v.Soc);
            var expandida = ProConta.Nucleo.Ficheros.RaicesFicheros.Completa(v.Ruta);
            if (raiz is null && !Path.IsPathFullyQualified(expandida)) continue;
            var completa = raiz is null ? Path.GetFullPath(expandida) : RutasDocumentos.Completa(raiz, v.Ruta);
            if (!cambios.TryGetValue(completa, out var nueva)) continue;
            await s.EjecutarAsync("UPDATE DocumentosVersiones SET Ruta = ? WHERE IdVersionDocumento = ?",
                raiz is null ? ProConta.Nucleo.Ficheros.RaicesFicheros.ParaGuardar(nueva) : RutasDocumentos.ParaGuardar(raiz, nueva), v.Id);
            n++;
        }
        return n;
    }

    private static (string Filtro, object?[] Parametros) FiltroDestino(Vinculo v) => v.IdEntidad is int id
        ? ("v.TipoEntidad = ? AND v.IdEntidad = ?", [v.TipoEntidad, id])
        : ("v.TipoEntidad = ? AND v.ClaveEntidad = ?", [v.TipoEntidad, v.Clave ?? ""]);

    private static VersionDocumento Version(IFilaDatos f, string raiz) => new(f.Entero("IdVersionDocumento"), f.Entero("NumeroVersion"), f.Texto("Ruta") ?? "",
        raiz.Length == 0 && !Path.IsPathFullyQualified(ProConta.Nucleo.Ficheros.RaicesFicheros.Completa(f.Texto("Ruta"))) ? f.Texto("Ruta") ?? ""
            : RutasDocumentos.Completa(raiz, f.Texto("Ruta") ?? ""),
        f.Texto("NombreOriginal"), f.EnteroLargo("TamanoBytes"), f.Texto("Huella") ?? "", f.Fecha("FechaAlta"), f.Texto("Operador"), f.Texto("Motivo"));

    private static Vinculo VinculoDe(IFilaDatos f) =>
        new(f.Texto("TipoEntidad") ?? "", f.EnteroNulo("IdEntidad"), f.Texto("ClaveEntidad"), f.Texto("Etiqueta") ?? f.Texto("ClaveEntidad") ?? "");

    private static async Task<IReadOnlyList<DocumentoListado>> LeerDocumentosAsync(ISesionDatos s, string raiz, string filtro, params object?[] p)
    {
        var docs = await s.ConsultarAsync(
            "SELECT d.IdDocumento, d.IdSociedad, d.Tipo, t.Nombre AS NombreTipo, d.Titulo, d.FechaDocumento, d.Ejercicio, d.Estado, d.Origen, d.Notas, d.Propuesta, d.FechaAlta " +
            $"FROM Documentos d LEFT JOIN TiposDocumento t ON d.Tipo = t.Codigo WHERE {filtro}",
            f => (Id: f.Entero("IdDocumento"), Soc: f.Texto("IdSociedad") ?? "", Tipo: f.Texto("Tipo"), NombreTipo: f.Texto("NombreTipo"), Titulo: f.Texto("Titulo") ?? "",
                Fecha: f.FechaNula("FechaDocumento"), Ejercicio: f.EnteroNulo("Ejercicio"), Estado: f.Texto("Estado") ?? "", Origen: f.Texto("Origen") ?? "",
                Notas: f.Texto("Notas"), Propuesta: f.Texto("Propuesta"), Alta: f.Fecha("FechaAlta")), p);
        if (docs.Count == 0) return [];
        var ids = string.Join(",", docs.Select(d => d.Id));
        var versiones = (await s.ConsultarAsync($"SELECT * FROM DocumentosVersiones WHERE IdDocumento IN ({ids})", f => (Id: f.Entero("IdDocumento"), V: Version(f, raiz))))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.Select(x => x.V).OrderByDescending(v => v.NumeroVersion).ToList());
        var vinculos = (await s.ConsultarAsync($"SELECT * FROM DocumentosVinculos WHERE IdDocumento IN ({ids}) ORDER BY IdVinculoDocumento",
                f => (Id: f.Entero("IdDocumento"), V: VinculoDe(f))))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => (IReadOnlyList<Vinculo>)g.Select(x => x.V).ToList());
        return docs.Select(d =>
            {
                var (confianza, motivo) = Propuesta.Leer(d.Propuesta);
                var vs = versiones.GetValueOrDefault(d.Id) ?? [];
                return new DocumentoListado(d.Id, d.Soc, d.Tipo, d.NombreTipo, d.Titulo, d.Fecha, d.Ejercicio, d.Estado, d.Origen, d.Notas, confianza, motivo, d.Alta,
                    vs.FirstOrDefault(), vs.Count, vinculos.GetValueOrDefault(d.Id) ?? []);
            })
            .OrderByDescending(d => d.FechaDocumento ?? DateTime.MinValue).ThenByDescending(d => d.IdDocumento).ToList();
    }

    // ---------- bandeja ----------

    /// <summary>
    /// Añade ficheros (o carpetas, con todo lo que tengan dentro) a la bandeja «Por clasificar»: copia cada uno a «Documentos\Por clasificar», lee su
    /// texto y guarda la propuesta de tipo, fecha, título y vínculos. Un fichero cuyo contenido ya está en el gestor no se añade otra vez. Con
    /// <paramref name="moverOriginal"/>, el original va a la papelera de Windows una vez copiado. Con <paramref name="vinculosFijos"/> (soltar en el panel
    /// de una ficha) se vincula además a ese registro y, si la propuesta está completa, se archiva en el acto.
    /// </summary>
    public async Task<Resultado<ResultadoAnadir>> AnadirABandejaAsync(string idSociedad, IReadOnlyList<string> rutas, bool moverOriginal,
        IReadOnlyList<Vinculo>? vinculosFijos = null, bool archivarSiListo = false, CancellationToken cancelacion = default)
    {
        if (!await PuedeAsync()) return Resultado<ResultadoAnadir>.Fallo(SinPermiso("Añadir documentos"));
        var raiz = await RaizAsync(idSociedad);
        if (raiz is null) return Resultado<ResultadoAnadir>.Fallo(SinCarpeta(idSociedad));
        var ficheros = Expandir(rutas);
        var datos = await DatosPropuestaAsync(idSociedad);
        var anadidos = new List<int>();
        var repetidos = new List<string>();
        var errores = new List<string>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var carpeta = Path.Combine(raiz, RutasDocumentos.CarpetaManuales, RutasDocumentos.CarpetaBandeja);
        foreach (var origen in ficheros)
        {
            cancelacion.ThrowIfCancellationRequested();
            var nombre = Path.GetFileName(origen);
            string? copia = null;
            try
            {
                var huella = await RutasDocumentos.HuellaAsync(origen, cancelacion);
                if (!vistos.Add(huella)) { repetidos.Add($"«{nombre}» está repetido entre los ficheros elegidos: se añade una sola vez."); continue; }
                if (await DuplicadoAsync(idSociedad, huella) is { } ya)
                {
                    repetidos.Add(ya.Estado == EstadosDocumento.Archivado
                        ? $"«{nombre}» ya está archivado como «{ya.Titulo}»."
                        : $"«{nombre}» ya está en «Por clasificar» como «{ya.Titulo}».");
                    continue;
                }
                var propuesta = LectorPropuestas.Proponer(TextoFichero.Leer(origen), nombre, datos);
                Directory.CreateDirectory(carpeta);
                copia = RutasDocumentos.RutaLibre(carpeta, $"{_reloj.Ahora:yyyyMMdd-HHmmss} {nombre}");
                File.Copy(origen, copia);
                var tamano = new FileInfo(copia).Length;
                var vinculos = propuesta.Vinculos.ToList();
                foreach (var v in vinculosFijos ?? [])
                    if (!vinculos.Any(x => x.MismoDestino(v))) vinculos.Add(v);
                var tipo = propuesta.Confianza == Confianza.FacturaCompra ? null : propuesta.Tipo;
                var ruta = RutasDocumentos.ParaGuardar(raiz, copia);
                var id = await _bd.EnTransaccionAsync(async s =>
                {
                    var ahora = _reloj.Ahora;
                    await s.EjecutarAsync("INSERT INTO Documentos (IdSociedad, Tipo, Titulo, FechaDocumento, Ejercicio, Estado, Origen, Propuesta, FechaAlta, OperadorAlta) " +
                                          "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                        idSociedad, tipo, Recortar(propuesta.Titulo, 200), propuesta.Fecha, (object?)EjercicioDe(vinculos, propuesta.Fecha), EstadosDocumento.PorClasificar,
                        OrigenesDocumento.Manual, propuesta.Serializar(), ahora, _operador);
                    var nuevo = await s.UltimoIdAsync();
                    await InsertarVersionAsync(s, nuevo, 1, ruta, nombre, tamano, huella, "Alta");
                    foreach (var v in vinculos) await InsertarVinculoAsync(s, nuevo, v);
                    return nuevo;
                }, cancelacion);
                anadidos.Add(id);
                if (moverOriginal && !Papelera.Enviar(origen))
                    errores.Add($"«{nombre}» se ha añadido, pero el original no se ha podido mandar a la papelera (¿abierto en otro programa?). Bórralo a mano si no lo quieres.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Data.Common.DbException)
            {
                if (copia is not null) try { File.Delete(copia); } catch (IOException) { }
                errores.Add(ErrorDeExcepcion.Texto(ex, $"«{nombre}» no se ha añadido.", CausaFichero(ex),
                    "Cierra el fichero si está abierto en otro programa, comprueba que tienes permiso en la carpeta de documentos y vuelve a añadirlo."));
            }
        }
        if (archivarSiListo && anadidos.Count > 0)
        {
            var r = await ArchivarAsync(anadidos, soloListos: true);
            if (!r.EsCorrecto) errores.AddRange(r.Errores.Select(e => e.TextoOperador()));
            else errores.AddRange(r.Valor.Errores);
        }
        return Resultado<ResultadoAnadir>.Correcto(new ResultadoAnadir(anadidos, repetidos, errores));
    }

    private static IReadOnlyList<string> Expandir(IReadOnlyList<string> rutas)
    {
        var lista = new List<string>();
        foreach (var r in rutas)
        {
            if (Directory.Exists(r))
                lista.AddRange(Directory.EnumerateFiles(r, "*", SearchOption.AllDirectories)
                    .Where(f => (File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
            else if (File.Exists(r)) lista.Add(r);
        }
        return lista;
    }

    private Task<(string Titulo, string Estado)?> DuplicadoAsync(string idSociedad, string huella) => _bd.EjecutarAsync(async s =>
        await s.ConsultarPrimeroAsync<(string Titulo, string Estado)?>(
            "SELECT TOP 1 d.Titulo, d.Estado FROM DocumentosVersiones v INNER JOIN Documentos d ON v.IdDocumento = d.IdDocumento WHERE d.IdSociedad = ? AND v.Huella = ?",
            f => (f.Texto("Titulo") ?? "", f.Texto("Estado") ?? ""), idSociedad, huella));

    /// <summary>Lo que el lector necesita: CIF de la sociedad, presentaciones grabadas y terceros con NIF.</summary>
    public Task<DatosPropuesta> DatosPropuestaAsync(string idSociedad) => _bd.EjecutarAsync(async s =>
    {
        var soc = await s.ConsultarPrimeroAsync("SELECT Nombre, CIF FROM Sociedades WHERE IdSociedad = ?", f => (Nombre: f.Texto("Nombre") ?? idSociedad, Cif: f.Texto("CIF")), idSociedad);
        var presentaciones = await s.ConsultarAsync(
            "SELECT Modelo, Ejercicio, Periodo, Justificante, Csv, FechaHora FROM PresentacionesAeat WHERE IdSociedad = ?",
            f => new PresentacionConocida((f.Texto("Modelo") ?? "").Trim(), f.Entero("Ejercicio"), (f.Texto("Periodo") ?? "").Trim(), (f.Texto("Justificante") ?? "").Trim(),
                f.Texto("Csv"), f.Fecha("FechaHora")), idSociedad);
        var terceros = await s.ConsultarAsync("SELECT IdTercero, NIF, Nombre FROM Terceros WHERE NIF IS NOT NULL AND NIF <> ''",
            f => new TerceroConocido(f.Entero("IdTercero"), f.Texto("NIF") ?? "", f.Texto("Nombre") ?? ""));
        IReadOnlyList<RepartoConocido> repartos = [];
        if (s.LeerEsquema().ExisteTabla("RepartosDividendos"))
        {
            var actas = await ActasDeRepartosAsync(s, idSociedad);
            repartos = (await s.ConsultarAsync("SELECT r.IdRepartoDividendos, r.Fecha FROM RepartosDividendos r INNER JOIN SociedadesEjercicios e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio " +
                                               "WHERE e.IdSociedad = ?", f => (Id: f.Entero("IdRepartoDividendos"), Fecha: f.Fecha("Fecha").Date), idSociedad))
                .Select(r => new RepartoConocido(r.Id, r.Fecha, actas.TryGetValue(r.Id, out var a) ? a : null)).ToList();
        }
        return new DatosPropuesta(soc.Cif, Empresa(idSociedad, soc.Nombre ?? idSociedad), presentaciones, terceros, repartos);
    });

    /// <summary>
    /// Acta archivada de cada reparto de dividendos de la sociedad (el documento de tipo ACTA más reciente vinculado a él; contabilidad/procesos/
    /// aplicacion-resultado 2026-12-04): IdReparto → IdDocumento.
    /// </summary>
    public Task<IReadOnlyDictionary<int, int>> ActasDeRepartosAsync(string idSociedad) => _bd.EjecutarAsync(s => ActasDeRepartosAsync(s, idSociedad));

    private static async Task<IReadOnlyDictionary<int, int>> ActasDeRepartosAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT v.IdEntidad, v.IdDocumento FROM DocumentosVinculos v INNER JOIN Documentos d ON v.IdDocumento = d.IdDocumento " +
            "WHERE d.IdSociedad = ? AND v.TipoEntidad = ? AND d.Tipo = ? AND d.Estado = ? AND v.IdEntidad IS NOT NULL ORDER BY v.IdDocumento",
            f => (Reparto: f.Entero("IdEntidad"), Doc: f.Entero("IdDocumento")), idSociedad, TiposEntidad.RepartoDividendos, "ACTA", EstadosDocumento.Archivado);
        var r = new Dictionary<int, int>();
        foreach (var (reparto, doc) in filas) r[reparto] = doc;
        return r;
    }

    /// <summary>Vínculo con la empresa (la sociedad).</summary>
    public static Vinculo Empresa(string idSociedad, string nombre) => new(TiposEntidad.Empresa, null, idSociedad, nombre);

    /// <summary>Cambia los datos de un documento: tipo, título, fecha y notas. El título de uno archivado cambia también el nombre de su fichero.</summary>
    public async Task<Resultado> ActualizarAsync(int idDocumento, string? tipo, string titulo, DateTime? fecha, string? notas)
    {
        var registro = $"Documento {idDocumento}";
        if (!await PuedeAsync()) return Resultado.Fallo(SinPermiso(registro));
        if (string.IsNullOrWhiteSpace(titulo))
            return Resultado.Fallo(new Error("Documentos.SinTitulo", "Falta el título del documento.", registro, null, "Escribe un título: será también el nombre del fichero."));
        var doc = await LeerAsync(idDocumento);
        if (doc is null) return Resultado.Fallo(NoEncontrado(idDocumento));
        await _bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("UPDATE Documentos SET Tipo = ?, Titulo = ?, FechaDocumento = ?, Ejercicio = ?, Notas = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdDocumento = ?",
                string.IsNullOrWhiteSpace(tipo) ? null : tipo, Recortar(titulo.Trim(), 200), fecha, (object?)EjercicioDe(doc.Vinculos, fecha),
                string.IsNullOrWhiteSpace(notas) ? null : notas, _reloj.Ahora, _operador, idDocumento);
            return true;
        });
        return Resultado.Correcto();
    }

    /// <summary>
    /// Vincula documentos a unos registros. Con <paramref name="reemplazar"/>, los vínculos de cada documento pasan a ser exactamente esos; sin él, se
    /// añaden (sin repetir los que ya tiene).
    /// </summary>
    public async Task<Resultado> VincularAsync(IReadOnlyList<int> ids, IReadOnlyList<Vinculo> vinculos, bool reemplazar)
    {
        if (!await PuedeAsync()) return Resultado.Fallo(SinPermiso("Vincular documentos"));
        if (ids.Count == 0) return Resultado.Correcto();
        await _bd.EnTransaccionAsync(async s =>
        {
            foreach (var id in ids)
            {
                var actuales = await s.ConsultarAsync("SELECT * FROM DocumentosVinculos WHERE IdDocumento = ?", VinculoDe, id);
                if (reemplazar)
                {
                    foreach (var v in actuales.Where(a => !vinculos.Any(n => n.MismoDestino(a))))
                        await BorrarVinculoAsync(s, id, v);
                }
                foreach (var v in vinculos.Where(n => !actuales.Any(a => a.MismoDestino(n))))
                    await InsertarVinculoAsync(s, id, v);
                var fecha = await s.EscalarAsync("SELECT FechaDocumento FROM Documentos WHERE IdDocumento = ?", id) as DateTime?;
                var todos = reemplazar ? vinculos : [.. actuales, .. vinculos];
                await s.EjecutarAsync("UPDATE Documentos SET Ejercicio = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdDocumento = ?",
                    (object?)EjercicioDe(todos, fecha), _reloj.Ahora, _operador, id);
            }
            return true;
        });
        return Resultado.Correcto();
    }

    /// <summary>Quita un vínculo. El documento y su fichero se quedan como estaban.</summary>
    public async Task<Resultado> DesvincularAsync(int idDocumento, Vinculo vinculo)
    {
        if (!await PuedeAsync()) return Resultado.Fallo(SinPermiso($"Documento {idDocumento}"));
        await _bd.EnTransaccionAsync(async s =>
        {
            await BorrarVinculoAsync(s, idDocumento, vinculo);
            await s.EjecutarAsync("UPDATE Documentos SET FechaModificacion = ?, OperadorModificacion = ? WHERE IdDocumento = ?", _reloj.Ahora, _operador, idDocumento);
            return true;
        });
        return Resultado.Correcto();
    }

    /// <summary>
    /// Archiva documentos de la bandeja: mueve cada fichero a «Documentos\&lt;año&gt;\&lt;carpeta del tipo&gt;» (o la común del tipo) con el título
    /// como nombre, sin sobrescribir, y lo marca como archivado. Los que no están listos (sin tipo, título, fecha o vínculo, o que son facturas de
    /// compra) se quedan en la bandeja y se dicen en <see cref="ResultadoArchivar.NoListos"/>.
    /// </summary>
    public async Task<Resultado<ResultadoArchivar>> ArchivarAsync(IReadOnlyList<int> ids, bool soloListos = true)
    {
        if (!await PuedeAsync()) return Resultado<ResultadoArchivar>.Fallo(SinPermiso("Archivar documentos"));
        var tipos = (await TiposAsync()).ToDictionary(t => t.Codigo, StringComparer.OrdinalIgnoreCase);
        var archivados = 0;
        var noListos = new List<string>();
        var errores = new List<string>();
        foreach (var id in ids)
        {
            var d = await LeerAsync(id);
            if (d is null || !d.PorClasificar || d.Vigente is null) continue;
            if (!d.Listo || !tipos.TryGetValue(d.Tipo!, out var tipo))
            {
                noListos.Add($"«{d.Titulo}»: {QueFalta(d)}");
                continue;
            }
            var raiz = await RaizAsync(d.IdSociedad);
            if (raiz is null) return Resultado<ResultadoArchivar>.Fallo(SinCarpeta(d.IdSociedad));
            var origen = d.Vigente.RutaCompleta;
            if (!File.Exists(origen))
            {
                errores.Add($"«{d.Titulo}»: no encuentro su fichero en {origen}. Quítalo de la bandeja y vuelve a añadirlo.");
                continue;
            }
            // El acta de un reparto que ya tiene la suya: es su copia firmada, una versión «Firmada» de esa acta (contabilidad/procesos/aplicacion-resultado 2026-12-04).
            if (string.Equals(d.Tipo, "ACTA", StringComparison.OrdinalIgnoreCase)
                && d.Vinculos.FirstOrDefault(v => v.TipoEntidad == TiposEntidad.RepartoDividendos && v.IdEntidad is not null) is { IdEntidad: int idReparto }
                && (await ActasDeRepartosAsync(d.IdSociedad)).TryGetValue(idReparto, out var acta) && acta != id)
            {
                var version = await NuevaVersionAsync(acta, origen, MotivoFirmada);
                if (!version.EsCorrecto) { errores.Add($"«{d.Titulo}»: {version.Error!.TextoOperador()}"); continue; }
                await _bd.EnTransaccionAsync(async s =>
                {
                    await s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE IdDocumento = ?", id);
                    await s.EjecutarAsync("DELETE FROM DocumentosVersiones WHERE IdDocumento = ?", id);
                    await s.EjecutarAsync("UPDATE Tareas SET IdDocumento = ?, Version = Version + 1 WHERE IdDocumento = ?", acta, id);
                    await s.EjecutarAsync("DELETE FROM Documentos WHERE IdDocumento = ?", id);
                    return true;
                });
                try { File.Delete(origen); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                archivados++;
                continue;
            }
            var carpeta = Path.Combine(raiz, RutasDocumentos.SubcarpetaManual(tipo, d.Ejercicio ?? d.FechaDocumento?.Year));
            string? destino = null;
            try
            {
                Directory.CreateDirectory(carpeta);
                destino = RutasDocumentos.RutaLibre(carpeta, d.Titulo + Path.GetExtension(origen));
                // En pruebas, un fichero de una carpeta de producción (el NAS) se copia y el original se queda donde estaba.
                ProConta.Nucleo.Ficheros.EntornoFicheros.Mover(origen, destino);
                destino = ProConta.Nucleo.Ficheros.EntornoFicheros.ParaEscribir(destino);
                var ruta = RutasDocumentos.ParaGuardar(raiz, destino);
                await _bd.EnTransaccionAsync(async s =>
                {
                    await s.EjecutarAsync("UPDATE DocumentosVersiones SET Ruta = ? WHERE IdVersionDocumento = ?", ruta, d.Vigente.IdVersionDocumento);
                    await s.EjecutarAsync("UPDATE Documentos SET Estado = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdDocumento = ?",
                        EstadosDocumento.Archivado, _reloj.Ahora, _operador, id);
                    return true;
                });
                archivados++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException or InvalidOperationException)
            {
                if (destino is not null && File.Exists(destino) && !File.Exists(origen)) try { File.Move(destino, origen); } catch (IOException) { }
                else if (destino is not null && File.Exists(destino) && ProConta.Nucleo.Ficheros.EntornoFicheros.Protegida(origen)) try { File.Delete(destino); } catch (IOException) { }
                errores.Add(ErrorDeExcepcion.Texto(ex, $"«{d.Titulo}» no se ha archivado.", CausaFichero(ex), "Cierra el fichero si está abierto en otro programa y vuelve a archivarlo."));
            }
        }
        return Resultado<ResultadoArchivar>.Correcto(new ResultadoArchivar(archivados, noListos, errores));
    }

    /// <summary>Motivo de la versión que es la copia firmada de un acta.</summary>
    public const string MotivoFirmada = "Firmada";

    /// <summary>Qué le falta a un documento de la bandeja para archivarlo, en palabras.</summary>
    public static string QueFalta(DocumentoListado d)
    {
        if (d.Confianza == Confianza.FacturaCompra) return "es una factura de compra; regístrala en Compras › Facturas de compra.";
        var falta = new List<string>();
        if (string.IsNullOrWhiteSpace(d.Tipo)) falta.Add("el tipo");
        if (d.FechaDocumento is null) falta.Add("la fecha");
        if (string.IsNullOrWhiteSpace(d.Titulo)) falta.Add("el título");
        if (d.Vinculos.Count == 0) falta.Add("a qué se vincula");
        return falta.Count == 0 ? "listo para archivar." : "falta " + Unir(falta) + ".";
    }

    private static string Unir(IReadOnlyList<string> partes) => partes.Count <= 1 ? string.Concat(partes) : string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1];

    /// <summary>
    /// Guarda una versión nueva de un documento archivado a partir de un fichero: se copia junto a la vigente con « (v2)», « (v3)»… y la anterior se
    /// conserva intacta (los envíos que la usaron siguen apuntando a ella).
    /// </summary>
    public async Task<Resultado<DocumentoGuardado>> NuevaVersionAsync(int idDocumento, string rutaFichero, string? motivo)
    {
        var registro = $"Documento {idDocumento}";
        if (!await PuedeAsync()) return Resultado<DocumentoGuardado>.Fallo(SinPermiso(registro));
        var d = await LeerAsync(idDocumento);
        if (d is null) return Resultado<DocumentoGuardado>.Fallo(NoEncontrado(idDocumento));
        var raiz = await RaizAsync(d.IdSociedad);
        if (raiz is null) return Resultado<DocumentoGuardado>.Fallo(SinCarpeta(d.IdSociedad));
        var huella = await RutasDocumentos.HuellaAsync(rutaFichero);
        if (d.Vigente is { } vigente && vigente.Huella == huella)
            return Resultado<DocumentoGuardado>.Fallo(new Error("Documentos.MismaVersion", "Ese fichero es igual que la versión vigente: no hace falta otra versión.", registro, null,
                "Elige el fichero modificado (por ejemplo, el firmado)."));
        var numero = d.NumeroVersiones + 1;
        var carpeta = d.Vigente is { } v ? Path.GetDirectoryName(v.RutaCompleta)! : Path.Combine(raiz, RutasDocumentos.CarpetaManuales);
        string? destino = null;
        try
        {
            Directory.CreateDirectory(carpeta);
            destino = RutasDocumentos.RutaLibre(carpeta, $"{d.Titulo} (v{numero}){Path.GetExtension(rutaFichero)}");
            File.Copy(rutaFichero, destino);
            var ruta = RutasDocumentos.ParaGuardar(raiz, destino);
            var tamano = new FileInfo(destino).Length;
            var idVersion = await _bd.EnTransaccionAsync(async s =>
            {
                var nueva = await InsertarVersionAsync(s, idDocumento, numero, ruta, Path.GetFileName(rutaFichero), tamano, huella,
                    string.IsNullOrWhiteSpace(motivo) ? $"Versión {numero}" : motivo.Trim());
                await s.EjecutarAsync("UPDATE Documentos SET FechaModificacion = ?, OperadorModificacion = ? WHERE IdDocumento = ?", _reloj.Ahora, _operador, idDocumento);
                return nueva;
            });
            return Resultado<DocumentoGuardado>.Correcto(new DocumentoGuardado(idDocumento, idVersion, numero, ruta, destino, false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Data.Common.DbException or InvalidOperationException)
        {
            if (destino is not null) try { File.Delete(destino); } catch (IOException) { }
            return Resultado<DocumentoGuardado>.Fallo(ErrorDeExcepcion.Explicar(ex, "Documentos.NoGuardado", "No he podido guardar la versión nueva.", CausaFichero(ex),
                "Cierra el fichero si está abierto en otro programa, comprueba que tienes permiso en la carpeta de documentos y vuelve a intentarlo.", registro));
        }
    }

    /// <summary>
    /// Documentos que son el justificante de una presentación a la AEAT (PresentacionesAeat.IdDocumento), con qué presentación: no se eliminan
    /// nunca, porque son la prueba de lo presentado (documentos 2026-11-25, Q3 a).
    /// </summary>
    public async Task<IReadOnlyDictionary<int, string>> JustificantesAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return new Dictionary<int, string>();
        var lista = string.Join(",", ids.Distinct().Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var filas = await _bd.EjecutarAsync(s => s.ConsultarAsync(
            $"SELECT IdDocumento, Modelo, Ejercicio, Periodo FROM PresentacionesAeat WHERE IdDocumento IN ({lista})",
            f => (Id: f.Entero("IdDocumento"), Texto: $"modelo {f.Texto("Modelo")?.Trim()} {f.Texto("Periodo")?.Trim()} {f.Valor("Ejercicio")}".TrimEnd())));
        return filas.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.Texto).Distinct()));
    }

    /// <summary>
    /// Elimina documentos: los de la bandeja siempre; los archivados sin vínculos también, y con vínculos solo con <paramref name="quitarVinculos"/>
    /// (documentos 2026-11-25): se quitan todos sus vínculos en la misma operación (lo vinculado no cambia). Los justificantes de una presentación
    /// a la AEAT no se eliminan nunca (<see cref="JustificantesAsync"/>). Sus ficheros van a la papelera de Windows.
    /// Devuelve cuántos se han eliminado; los que no se pueden se explican en el error.
    /// </summary>
    public async Task<Resultado<int>> EliminarAsync(IReadOnlyList<int> ids, bool quitarVinculos = false)
    {
        if (!await PuedeAsync()) return Resultado<int>.Fallo(SinPermiso("Eliminar documentos"));
        var hechos = 0;
        var noSe = new List<string>();
        var justificantes = await JustificantesAsync(ids);
        foreach (var id in ids)
        {
            var d = await LeerAsync(id);
            if (d is null) continue;
            if (justificantes.TryGetValue(id, out var presentacion))
            {
                noSe.Add($"«{d.Titulo}» es el justificante de la presentación del {presentacion}");
                continue;
            }
            if (!d.PorClasificar && d.Vinculos.Count > 0 && !quitarVinculos)
            {
                noSe.Add($"«{d.Titulo}» tiene {d.Vinculos.Count} vínculo(s)");
                continue;
            }
            var versiones = await VersionesAsync(id);
            await _bd.EnTransaccionAsync(async s =>
            {
                await s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE IdDocumento = ?", id);
                await s.EjecutarAsync("DELETE FROM DocumentosVersiones WHERE IdDocumento = ?", id);
                await s.EjecutarAsync("UPDATE Tareas SET IdDocumento = NULL, Version = Version + 1 WHERE IdDocumento = ?", id);
                await s.EjecutarAsync("DELETE FROM Documentos WHERE IdDocumento = ?", id);
                return true;
            });
            foreach (var v in versiones) Papelera.Enviar(v.RutaCompleta);
            hechos++;
        }
        if (noSe.Count > 0)
            return Resultado<int>.Fallo(new Error("Documentos.ConVinculos",
                $"He eliminado {hechos} documento(s), pero no estos: {string.Join("; ", noSe)}.", null,
                "Un justificante de la AEAT es la prueba de lo presentado y se queda siempre; un documento vinculado puede ser el respaldo de un modelo, una factura o un asiento.",
                "Si un documento vinculado de verdad sobra, elimínalo con «Quitar los vínculos y eliminar»; un justificante equivocado se sustituye con «Nueva versión…»."));
        return Resultado<int>.Correcto(hechos);
    }

    // ---------- comunes ----------

    private async Task<int> InsertarVersionAsync(ISesionDatos s, int idDocumento, int numero, string ruta, string? nombreOriginal, long tamano, string huella, string? motivo)
    {
        await s.EjecutarAsync("INSERT INTO DocumentosVersiones (IdDocumento, NumeroVersion, Ruta, NombreOriginal, Extension, TamanoBytes, Huella, FechaAlta, Operador, Motivo) " +
                              "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
            idDocumento, (short)numero, Recortar(ruta, 255), Recortar(nombreOriginal, 255), Recortar(Path.GetExtension(ruta).ToLowerInvariant(), 10),
            (int)Math.Min(tamano, int.MaxValue), huella, _reloj.Ahora, _operador, Recortar(motivo, 255));
        return await s.UltimoIdAsync();
    }

    private async Task InsertarVinculoAsync(ISesionDatos s, int idDocumento, Vinculo v) =>
        await s.EjecutarAsync("INSERT INTO DocumentosVinculos (IdDocumento, TipoEntidad, IdEntidad, ClaveEntidad, Etiqueta, FechaAlta, Operador) VALUES (?, ?, ?, ?, ?, ?, ?)",
            idDocumento, v.TipoEntidad, (object?)v.IdEntidad, Recortar(v.Clave, 40), Recortar(v.Etiqueta, 200), _reloj.Ahora, _operador);

    private static Task<int> BorrarVinculoAsync(ISesionDatos s, int idDocumento, Vinculo v) => v.IdEntidad is int idE
        ? s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE IdDocumento = ? AND TipoEntidad = ? AND IdEntidad = ?", idDocumento, v.TipoEntidad, idE)
        : s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE IdDocumento = ? AND TipoEntidad = ? AND ClaveEntidad = ?", idDocumento, v.TipoEntidad, v.Clave ?? "");

    /// <summary>Año del documento: el del modelo vinculado si lo hay; si no, el de su fecha.</summary>
    internal static int? EjercicioDe(IEnumerable<Vinculo> vinculos, DateTime? fecha)
    {
        foreach (var v in vinculos.Where(v => v.TipoEntidad == TiposEntidad.Modelo && v.Clave is not null))
            if (v.Clave!.Split('|') is [_, var a, _] && int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var anio)) return anio;
        return fecha?.Year;
    }

    internal static string? Recortar(string? texto, int largo) => texto is null ? null : texto.Length <= largo ? texto : texto[..largo];
}
