using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Datos.Persistencia;
using ProConta.Datos.Persistencia.Access;
using ProConta.Nucleo.Resultados;

namespace ProConta.Implantacion.ContaSol;

/// <summary>
/// Carpetas de una instalación de ContaSol a partir de su contasol.exe (implantacion/importador-contasol 2026-11-29): junto al exe está
/// la carpeta Datos, con «Datos generales\General.accdb» (las empresas, tabla F_EMP) y «CS» (una BD por empresa y ejercicio,
/// «&lt;código de 3 caracteres&gt;&lt;año&gt;.accdb», p. ej. 0022026.accdb).
/// </summary>
public sealed record UbicacionContaSol(string Ejecutable)
{
    public string CarpetaInstalacion => Path.GetDirectoryName(Ejecutable) ?? "";
    public string CarpetaDatos => Path.Combine(CarpetaInstalacion, "Datos");
    public string General => Path.Combine(CarpetaDatos, "Datos generales", "General.accdb");
    public string CarpetaEjercicios => Path.Combine(CarpetaDatos, "CS");

    /// <summary>Carpetas de instalación habituales de ContaSol en Windows, para buscar el exe sin que el operador lo elija.</summary>
    public static IReadOnlyList<string> CandidatasHabituales()
    {
        var bases = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"C:\", @"D:\",
        }.Where(b => b.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        var rutas = new List<string>();
        foreach (var b in bases)
        {
            rutas.Add(Path.Combine(b, "Delsol", "CONTASOL", "contasol.exe"));
            rutas.Add(Path.Combine(b, "Software DELSOL", "CONTASOL", "contasol.exe"));
            rutas.Add(Path.Combine(b, "CONTASOL", "contasol.exe"));
        }
        return rutas;
    }

    /// <summary>Busca contasol.exe en las carpetas habituales; null si no está en ninguna.</summary>
    public static string? BuscarEnCarpetasHabituales() => CandidatasHabituales().FirstOrDefault(r => Comprobar(r).EsCorrecto);

    /// <summary>
    /// Comprueba que la ruta es un contasol.exe con sus datos al lado. Los errores dicen qué falta y cómo arreglarlo.
    /// </summary>
    public static Resultado<UbicacionContaSol> Comprobar(string? ruta)
    {
        ruta = ruta?.Trim().Trim('"');
        if (string.IsNullOrEmpty(ruta))
            return Fallo("ContaSol.UbicacionVacia", "Indica dónde está contasol.exe.", "", "Todavía no has elegido la ubicación de ContaSol.",
                "Pulsa «Examinar…» y elige el fichero contasol.exe, o «Buscar en las carpetas habituales».");
        if (Directory.Exists(ruta)) ruta = Path.Combine(ruta, "contasol.exe");
        var u = new UbicacionContaSol(Path.GetFullPath(ruta));
        if (!File.Exists(u.Ejecutable) && !Directory.Exists(u.CarpetaDatos))
            return Fallo("ContaSol.UbicacionNoExiste", "No encuentro ContaSol en esa ubicación.", u.Ejecutable,
                "No existe el fichero ni la carpeta Datos a su lado. Puede que ContaSol se haya movido o reinstalado, o que la unidad no esté conectada.",
                "Elige otra vez contasol.exe con «Examinar…».");
        if (!File.Exists(u.General))
            return Fallo("ContaSol.SinGeneral", "No encuentro las empresas de ContaSol.", u.General,
                $"Junto a contasol.exe tiene que estar {Path.Combine("Datos", "Datos generales", "General.accdb")}, con la lista de empresas.",
                "Comprueba que has elegido el contasol.exe de la instalación que tiene los datos (no una copia del programa sin ellos).");
        if (!Directory.Exists(u.CarpetaEjercicios))
            return Fallo("ContaSol.SinCarpetaCS", "No encuentro las BD de los ejercicios de ContaSol.", u.CarpetaEjercicios,
                $"Junto a contasol.exe tiene que estar la carpeta {Path.Combine("Datos", "CS")}, con una BD por empresa y ejercicio.",
                "Comprueba que has elegido el contasol.exe de la instalación que tiene los datos.");
        return Resultado<UbicacionContaSol>.Correcto(u);
    }

    private static Resultado<UbicacionContaSol> Fallo(string codigo, string mensaje, string valor, string causa, string solucion) =>
        Resultado<UbicacionContaSol>.Fallo(new Error(codigo, mensaje, valor, causa, solucion));
}

/// <summary>Una BD de ejercicio que hay en Datos\CS.</summary>
public sealed record FicheroEjercicioContaSol(string CodigoEmpresa, int Ejercicio, string Ruta, DateTime Modificado, long Bytes)
{
    public string Nombre => Path.GetFileName(Ruta);

    private static readonly Regex Patron = new(@"^(?<emp>[A-Za-z0-9]{3})(?<anio>(19|20)\d{2})\.accdb$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Empresa y ejercicio de un nombre de fichero «0022026.accdb»; null si no sigue la forma de ContaSol.</summary>
    public static (string Empresa, int Ejercicio)? Interpretar(string nombreFichero)
    {
        var m = Patron.Match(nombreFichero);
        return m.Success ? (m.Groups["emp"].Value.ToUpperInvariant(), int.Parse(m.Groups["anio"].Value, CultureInfo.InvariantCulture)) : null;
    }
}

/// <summary>Una empresa de ContaSol: su fila de F_EMP (si la tiene) y sus BD de ejercicio.</summary>
public sealed record EmpresaListadaContaSol(string Codigo, string Nombre, string Nif, bool EnGeneral, IReadOnlyList<FicheroEjercicioContaSol> Ejercicios)
{
    public bool Importable => Ejercicios.Count > 0;
}

/// <summary>Situación de un ejercicio de ContaSol en esta BD de ProContaVF.</summary>
public enum SituacionEjercicioContaSol
{
    SinImportar,
    Importado,
    ImportadoConIncidencias,
    CambiadoEnContaSol,
    Fallida,
    Interrumpida,
    OtraVersion,
}

/// <summary>La última importación de un ejercicio (ImportacionesContaSol).</summary>
public sealed record ImportacionRegistrada(int Id, string IdSociedad, int Ejercicio, string Version, string Estado, DateTime Inicio, DateTime? Fin, string Huella,
    int Asientos, int Bloqueantes, int Advertencias, int Informativas)
{
    public int Incidencias => Bloqueantes + Advertencias + Informativas;
}

/// <summary>Una incidencia guardada de una importación.</summary>
public sealed record IncidenciaRegistrada(string Severidad, string Fase, string Tabla, string? Clave, string Explicacion, string Codigo);

/// <summary>La sociedad de ProContaVF a la que va una empresa de ContaSol (el código de ContaSol es el IdSociedad).</summary>
public sealed record DestinoEmpresa(string Codigo, string? Nombre, string? Cif)
{
    public bool Existe => Nombre is not null;

    /// <summary>El CIF de ProContaVF y el NIF de ContaSol son distintos: el importador no la importa (ContaSol.EmpresaDistinta).</summary>
    public bool Choca(string nifContaSol) => Existe && (Cif ?? "").Trim().Length > 0 && nifContaSol.Trim().Length > 0
        && PlanificadorContaSol.NormalizarNif(Cif!) != PlanificadorContaSol.NormalizarNif(nifContaSol);
}

/// <summary>
/// Explora una instalación de ContaSol y la compara con lo importado en ProContaVF (implantacion/importador-contasol 2026-11-29): las
/// empresas de F_EMP con sus BD de ejercicio, los asientos de cada BD, la última importación de cada ejercicio y su situación. Nunca
/// escribe en ContaSol.
/// </summary>
public sealed class ExploradorContaSol(IBaseDatos bd)
{
    private readonly IBaseDatos _bd = bd;

    // ---------- ubicación guardada (ConfiguracionContaSol) ----------

    /// <summary>La ruta de contasol.exe guardada en esta BD; null si no hay.</summary>
    public Task<string?> LeerUbicacionAsync() => _bd.EjecutarAsync(s =>
        s.ConsultarPrimeroAsync("SELECT RutaEjecutable FROM ConfiguracionContaSol WHERE IdConfiguracionContaSol = 1", f => f.Texto("RutaEjecutable")));

    /// <summary>Guarda la ruta de contasol.exe (una sola fila, común a todos los operadores).</summary>
    public Task GuardarUbicacionAsync(string ejecutable) => _bd.EnTransaccionAsync(async s =>
    {
        var hay = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM ConfiguracionContaSol WHERE IdConfiguracionContaSol = 1"), CultureInfo.InvariantCulture) > 0;
        if (hay) await s.EjecutarAsync("UPDATE ConfiguracionContaSol SET RutaEjecutable = ? WHERE IdConfiguracionContaSol = 1", ejecutable);
        else await s.EjecutarAsync("INSERT INTO ConfiguracionContaSol (IdConfiguracionContaSol, RutaEjecutable) VALUES (1, ?)", ejecutable);
        return true;
    });

    // ---------- ContaSol ----------

    /// <summary>
    /// Las empresas de ContaSol: las de F_EMP de General.accdb y las que solo tienen BD en Datos\CS, cada una con sus BD de ejercicio
    /// ordenadas por año. Falla con un error explicado si General.accdb no se puede leer.
    /// </summary>
    public static async Task<Resultado<IReadOnlyList<EmpresaListadaContaSol>>> LeerEmpresasAsync(UbicacionContaSol u, CancellationToken cancelacion = default)
    {
        IReadOnlyList<(string Codigo, string Nombre, string Nif)>? filas;
        try
        {
            filas = await new BaseDatosAccess(u.General, ModoApertura.SoloLectura).EjecutarAsync(async s =>
            {
                var esquema = s.LeerEsquema();
                if (!esquema.ExisteTabla("F_EMP") || !esquema.ExisteColumna("F_EMP", "CODEMP")) return null;
                string? nombre = new[] { "DENEMP", "NOMEMP", "NCOEMP" }.FirstOrDefault(c => esquema.ExisteColumna("F_EMP", c));
                string? nif = new[] { "NIFEMP", "CIFEMP" }.FirstOrDefault(c => esquema.ExisteColumna("F_EMP", c));
                return await s.ConsultarAsync("SELECT * FROM F_EMP", f => (
                    Codigo: Txt(f, "CODEMP")?.ToUpperInvariant() ?? "",
                    Nombre: nombre is null ? "" : Txt(f, nombre) ?? "",
                    Nif: nif is null ? "" : Txt(f, nif) ?? ""));
            }, cancelacion);
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<IReadOnlyList<EmpresaListadaContaSol>>.Fallo(new Error("ContaSol.GeneralIlegible", "No he podido leer las empresas de ContaSol.", u.General,
                ex.Error.Mensaje, "Comprueba que General.accdb no está dañado y que ContaSol no lo tiene abierto en exclusiva; después pulsa «Volver a leer»."));
        }
        if (filas is null)
            return Resultado<IReadOnlyList<EmpresaListadaContaSol>>.Fallo(new Error("ContaSol.GeneralSinEmpresas", "General.accdb no tiene la lista de empresas de ContaSol.", u.General,
                "Le falta la tabla F_EMP o su columna CODEMP.", "Comprueba que has elegido el contasol.exe de la instalación que tiene los datos."));
        var ficheros = ListarFicheros(u.CarpetaEjercicios);
        return Resultado<IReadOnlyList<EmpresaListadaContaSol>>.Correcto(Agrupar(filas, ficheros));
    }

    /// <summary>Las BD de ejercicio de la carpeta CS (solo las que siguen la forma «código + año.accdb»).</summary>
    public static IReadOnlyList<FicheroEjercicioContaSol> ListarFicheros(string carpeta) =>
        !Directory.Exists(carpeta) ? [] :
        [.. new DirectoryInfo(carpeta).EnumerateFiles("*.accdb")
            .Select(f => (f, Clave: FicheroEjercicioContaSol.Interpretar(f.Name)))
            .Where(x => x.Clave is not null)
            .Select(x => new FicheroEjercicioContaSol(x.Clave!.Value.Empresa, x.Clave.Value.Ejercicio, x.f.FullName, x.f.LastWriteTime, x.f.Length))];

    /// <summary>Junta las filas de F_EMP con las BD de cada empresa. Sin BD de C/S la empresa sigue en la lista, pero no es importable.</summary>
    public static IReadOnlyList<EmpresaListadaContaSol> Agrupar(IEnumerable<(string Codigo, string Nombre, string Nif)> filas, IEnumerable<FicheroEjercicioContaSol> ficheros)
    {
        var porEmpresa = ficheros.GroupBy(f => f.CodigoEmpresa, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<FicheroEjercicioContaSol>)[.. g.OrderBy(f => f.Ejercicio)], StringComparer.OrdinalIgnoreCase);
        var lista = new List<EmpresaListadaContaSol>();
        foreach (var f in filas.Where(f => f.Codigo.Length > 0).GroupBy(f => f.Codigo, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            lista.Add(new EmpresaListadaContaSol(f.Codigo, f.Nombre, f.Nif, true, porEmpresa.GetValueOrDefault(f.Codigo) ?? []));
        foreach (var (codigo, ejercicios) in porEmpresa.Where(p => lista.All(e => !string.Equals(e.Codigo, p.Key, StringComparison.OrdinalIgnoreCase))))
            lista.Add(new EmpresaListadaContaSol(codigo, "", "", false, ejercicios));
        return [.. lista.OrderByDescending(e => e.Importable).ThenBy(e => e.Codigo, StringComparer.Ordinal)];
    }

    /// <summary>Número de asientos (diario + asiento distintos) de una BD de ejercicio; null si no se puede leer.</summary>
    public static async Task<int?> ContarAsientosAsync(string ruta, CancellationToken cancelacion = default)
    {
        try
        {
            return await new BaseDatosAccess(ruta, ModoApertura.SoloLectura).EjecutarAsync(async s =>
                Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM (SELECT DISTINCT DIAAPU, ASIAPU FROM F_APU)"), CultureInfo.InvariantCulture), cancelacion);
        }
        catch (ExcepcionDatos)
        {
            return null;
        }
    }

    // ---------- ProContaVF ----------

    /// <summary>La sociedad de ProContaVF con ese código (null en nombre si no existe).</summary>
    public Task<DestinoEmpresa> LeerDestinoAsync(string codigo) => _bd.EjecutarAsync(async s =>
        await s.ConsultarPrimeroAsync("SELECT Nombre, CIF FROM Sociedades WHERE IdSociedad = ?", f => new DestinoEmpresa(codigo, f.Texto("Nombre") ?? codigo, f.Texto("CIF")), codigo)
        ?? new DestinoEmpresa(codigo, null, null));

    /// <summary>La última importación de cada ejercicio de la empresa, con sus asientos importados y sus incidencias.</summary>
    public Task<IReadOnlyDictionary<int, ImportacionRegistrada>> LeerImportacionesAsync(string codigo) => _bd.EjecutarAsync<IReadOnlyDictionary<int, ImportacionRegistrada>>(async s =>
    {
        var todas = await s.ConsultarAsync(
            "SELECT i.IdImportacionContaSol, i.VersionImportador, i.Estado, i.FechaHoraInicio, i.FechaHoraFin, i.HuellaOrigen, se.Ejercicio " +
            "FROM ImportacionesContaSol AS i INNER JOIN SociedadesEjercicios AS se ON i.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE i.IdSociedad = ? " +
            "ORDER BY i.IdImportacionContaSol",
            f => (Id: f.Entero("IdImportacionContaSol"), Version: f.Texto("VersionImportador") ?? "", Estado: f.Texto("Estado") ?? "", Inicio: f.Fecha("FechaHoraInicio"),
                Fin: f.FechaNula("FechaHoraFin"), Huella: f.Texto("HuellaOrigen") ?? "", Ejercicio: int.TryParse(f.Texto("Ejercicio"), out var e) ? e : 0),
            codigo);
        var resultado = new Dictionary<int, ImportacionRegistrada>();
        foreach (var u in todas.GroupBy(t => t.Ejercicio).Select(g => g.Last()))
        {
            var asientos = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM MapasIdentidadContaSol WHERE IdImportacionContaSol = ? AND TipoEntidad = ?",
                u.Id, TiposMapa.Asiento), CultureInfo.InvariantCulture);
            var porSeveridad = await s.ConsultarAsync("SELECT Severidad, COUNT(*) AS N FROM IncidenciasImportacionContaSol WHERE IdImportacionContaSol = ? GROUP BY Severidad",
                f => (Severidad: f.Texto("Severidad") ?? "", N: f.Entero("N")), u.Id);
            int Cuenta(string sev) => porSeveridad.Where(p => string.Equals(p.Severidad, sev, StringComparison.OrdinalIgnoreCase)).Sum(p => p.N);
            resultado[u.Ejercicio] = new ImportacionRegistrada(u.Id, codigo, u.Ejercicio, u.Version, u.Estado, u.Inicio, u.Fin, u.Huella, asientos,
                Cuenta("BLOQUEANTE"), Cuenta("ADVERTENCIA"), Cuenta("INFORMATIVA"));
        }
        return resultado;
    });

    /// <summary>Las incidencias de una importación, las más graves primero.</summary>
    public Task<IReadOnlyList<IncidenciaRegistrada>> LeerIncidenciasAsync(int idImportacion) => _bd.EjecutarAsync(s => s.ConsultarAsync(
        "SELECT Severidad, Fase, TablaOrigen, ClaveOrigen, Explicacion, Codigo FROM IncidenciasImportacionContaSol WHERE IdImportacionContaSol = ? ORDER BY IdIncidenciaImportacionContaSol",
        f => new IncidenciaRegistrada(f.Texto("Severidad") ?? "", f.Texto("Fase") ?? "", f.Texto("TablaOrigen") ?? "", f.Texto("ClaveOrigen"), f.Texto("Explicacion") ?? "",
            f.Texto("Codigo") ?? ""),
        idImportacion));

    /// <summary>
    /// Situación de un ejercicio. «Cambiado en ContaSol»: la BD se ha modificado después de la última importación y su huella ya no es
    /// la importada (la huella evita el falso aviso cuando ContaSol solo ha abierto la BD; propietario 2026-11-29). <paramref name="huella"/>
    /// calcula la huella del fichero solo cuando hace falta.
    /// </summary>
    public static SituacionEjercicioContaSol Situacion(FicheroEjercicioContaSol fichero, ImportacionRegistrada? ultima, Func<string, string> huella)
    {
        if (ultima is null) return SituacionEjercicioContaSol.SinImportar;
        if (ultima.Version != ImportadorContaSol.VersionImportador) return SituacionEjercicioContaSol.OtraVersion;
        switch (ultima.Estado)
        {
            case EstadosImportacion.Fallida: return SituacionEjercicioContaSol.Fallida;
            case EstadosImportacion.Cancelada or EstadosImportacion.EnCurso: return SituacionEjercicioContaSol.Interrumpida;
        }
        if (fichero.Modificado > ultima.Inicio && !string.Equals(huella(fichero.Ruta), ultima.Huella, StringComparison.OrdinalIgnoreCase))
            return SituacionEjercicioContaSol.CambiadoEnContaSol;
        return ultima.Estado == EstadosImportacion.ConIncidencias ? SituacionEjercicioContaSol.ImportadoConIncidencias : SituacionEjercicioContaSol.Importado;
    }

    /// <summary>Texto de la situación para la pantalla.</summary>
    public static string Texto(SituacionEjercicioContaSol s) => s switch
    {
        SituacionEjercicioContaSol.SinImportar => "Sin importar",
        SituacionEjercicioContaSol.Importado => "Importado",
        SituacionEjercicioContaSol.ImportadoConIncidencias => "Importado con incidencias",
        SituacionEjercicioContaSol.CambiadoEnContaSol => "Cambiado en ContaSol",
        SituacionEjercicioContaSol.Fallida => "Fallida",
        SituacionEjercicioContaSol.Interrumpida => "Interrumpida",
        _ => "Bloqueado",
    };

    /// <summary>Explicación de la situación, para el tooltip.</summary>
    public static string Explicacion(SituacionEjercicioContaSol s, FicheroEjercicioContaSol f) => s switch
    {
        SituacionEjercicioContaSol.SinImportar => "Este ejercicio aún no se ha importado en esta BD de ProContaVF.",
        SituacionEjercicioContaSol.Importado => "Importado sin incidencias bloqueantes y sin cambios en ContaSol desde entonces.",
        SituacionEjercicioContaSol.ImportadoConIncidencias => "Importado, pero algunos registros no se grabaron por incidencias bloqueantes: míralas abajo, corrígelas en ContaSol y vuelve a importarlo.",
        SituacionEjercicioContaSol.CambiadoEnContaSol => $"La BD se ha modificado en ContaSol ({f.Modificado:dd/MM/yyyy HH:mm}) después de la última importación: conviene volver a importarlo (no duplica nada).",
        SituacionEjercicioContaSol.Fallida => "La última importación no grabó el ejercicio: mira sus incidencias, corrige la causa y vuelve a importarlo.",
        SituacionEjercicioContaSol.Interrumpida => "La última importación se canceló o se cortó: lo grabado se conserva y al volver a importarlo sigue sin duplicar.",
        _ => "Lo importó otra versión del importador: si tiene asientos manuales, no se puede sustituir sin duplicarlos. Simúlalo para ver el detalle.",
    };

    private static string? Txt(IFilaDatos f, string campo) => f.Valor(campo) is { } v && v is not DBNull && v.ToString()!.Trim() is { Length: > 0 } t ? t : null;
}
