using System.Diagnostics;
using System.Security.Cryptography;
using ProConta.Datos.Esquema.Migraciones;
using ProConta.Datos.Persistencia;
using ProConta.Datos.Persistencia.Access;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Datos.Esquema;

/// <summary>Resultado de una actualización.</summary>
/// <param name="CopiaSeguridad">Copia hecha antes de cambiar nada; null si no hacía falta actualizar.</param>
/// <param name="Avisos">Lo que no ha impedido actualizar pero conviene saber (p. ej. descripciones de campo que no se han podido escribir).</param>
public sealed record InformeActualizacion(
    string RutaBd,
    int VersionInicial,
    int VersionFinal,
    IReadOnlyList<string> Aplicadas,
    string? CopiaSeguridad,
    IReadOnlyList<string>? Avisos = null);

/// <summary>
/// Aplica a una instalación las migraciones pendientes del catálogo (RF-ESQ-01/02): abre la BD en
/// exclusiva, hace y verifica una copia de seguridad, y registra cada intento en
/// LogMigracionesEsquema y cada migración terminada en VersionesEsquema. Access no deshace el DDL,
/// así que si una migración falla se para, queda registrada como ERROR y se indica la copia a restaurar.
/// </summary>
public sealed class ActualizadorEsquema
{
    private readonly IReadOnlyList<Migracion> _catalogo;
    private readonly Actor _actor;
    private readonly IReloj _reloj;
    private readonly string _versionAplicacion;
    private ContextoMigracion _contexto;

    public ActualizadorEsquema(Actor actor, IReadOnlyList<Migracion>? catalogo = null, IReloj? reloj = null, string? versionAplicacion = null,
        IReadOnlyDictionary<string, string>? parametros = null)
    {
        _contexto = parametros is null ? ContextoMigracion.Vacio : new ContextoMigracion(parametros);
        _catalogo = catalogo ?? CatalogoMigraciones.Todas;
        _actor = actor;
        _reloj = reloj ?? RelojSistema.Instancia;
        _versionAplicacion = versionAplicacion ?? VersionAplicacion();
        ComprobarCatalogo(_catalogo);
    }

    public async Task<Resultado<InformeActualizacion>> ActualizarAsync(string rutaBd, string carpetaCopias)
    {
        var exclusiva = new BaseDatosAccess(rutaBd, ModoApertura.Exclusivo);
        DiagnosticoEsquema diagnostico;
        try
        {
            diagnostico = await DiagnosticadorEsquema.DiagnosticarAsync(exclusiva, _catalogo);
        }
        catch (BloqueoException ex)
        {
            return Resultado<InformeActualizacion>.Fallo(ex.Error with
            {
                Mensaje = "No puedo actualizar la base de datos porque hay alguien usándola.",
                AccionCorrectora = "Pide que cierren ProContaVF en las demás ventanas o sesiones que la usan, cierra también Claude Desktop si su conector trabaja con esta BD, y vuelve a intentarlo."
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<InformeActualizacion>.Fallo(ex.Error);
        }

        if (diagnostico.Estado == EstadoEsquema.Actualizada)
            return Resultado<InformeActualizacion>.Correcto(new(exclusiva.Ruta, diagnostico.VersionBd, diagnostico.VersionBd, [], null));
        if (!diagnostico.SePuedeActualizar)
            return Resultado<InformeActualizacion>.Fallo(diagnostico.ComoError()!);

        foreach (var migracion in diagnostico.Pendientes.Where(m => m.Precondicion is not null))
        {
            var error = await exclusiva.EjecutarAsync(s => migracion.Precondicion!(s, _contexto));
            if (error is not null) return Resultado<InformeActualizacion>.Fallo(error);
        }

        var copia = HacerCopia(exclusiva.Ruta, carpetaCopias, $"pre-esquema-v{diagnostico.VersionBd}");
        if (!copia.EsCorrecto) return Resultado<InformeActualizacion>.Fallo(copia.Errores);

        var aplicadas = new List<string>();
        var avisos = new List<string>();
        // Cada actualización lleva su propio contexto: la ruta de la BD y los avisos que dejan los pasos (p. ej. rutas que no se han podido convertir).
        _contexto = _contexto with { RutaBd = exclusiva.Ruta, Avisos = avisos };
        foreach (var migracion in diagnostico.Pendientes)
        {
            var aplicada = await AplicarAsync(exclusiva, migracion, copia.Valor);
            if (!aplicada.EsCorrecto) return Resultado<InformeActualizacion>.Fallo(aplicada.Errores);
            aplicadas.Add(migracion.Id);
            // Las descripciones de campo se escriben con DAO, con la BD ya cerrada por OLE DB (cada sesión abre y cierra su conexión).
            if (EscritorDescripciones.Escribir(exclusiva.Ruta, migracion.Descripciones) is { } motivo)
                avisos.Add($"{migracion.Id}: no he podido escribir las descripciones de sus tablas y campos ({motivo}). La estructura está bien; solo faltan en el diccionario.");
        }

        // Y las del catálogo de descripciones (tablas y campos heredados que no las traen de su migración).
        if (EscritorDescripciones.Completar(exclusiva.Ruta, CatalogoDescripciones.Todas.Select(d => d.ComoEsquema)) is { Motivo: { } motivoCatalogo })
            avisos.Add($"No he podido escribir las descripciones del catálogo ({motivoCatalogo}). La estructura está bien; solo faltan en el diccionario.");

        var final = await DiagnosticadorEsquema.DiagnosticarAsync(exclusiva, _catalogo);
        if (!final.EsCompatible) return Resultado<InformeActualizacion>.Fallo(final.ComoError()!);
        return Resultado<InformeActualizacion>.Correcto(new(exclusiva.Ruta, diagnostico.VersionBd, final.VersionBd, aplicadas, copia.Valor, avisos));
    }

    /// <summary>
    /// Escribe en una BD ya actualizada las descripciones del catálogo que le faltan o tiene distintas (comando «descripciones»).
    /// Como actualizar, abre la BD en exclusiva y hace antes una copia verificada; no cambia la estructura ni los datos.
    /// </summary>
    /// <returns>Cuántas descripciones ha escrito y la copia previa (null si no había nada que escribir).</returns>
    public async Task<Resultado<(int Escritas, string? CopiaSeguridad)>> CompletarDescripcionesAsync(string rutaBd, string carpetaCopias)
    {
        var exclusiva = new BaseDatosAccess(rutaBd, ModoApertura.Exclusivo);
        DiagnosticoEsquema diagnostico;
        try
        {
            diagnostico = await DiagnosticadorEsquema.DiagnosticarAsync(exclusiva, _catalogo);
        }
        catch (BloqueoException ex)
        {
            return Resultado<(int, string?)>.Fallo(ex.Error with
            {
                Mensaje = "No puedo escribir las descripciones porque hay alguien usando la base de datos.",
                AccionCorrectora = "Pide que cierren ProContaVF en las demás ventanas o sesiones que la usan, cierra también Claude Desktop si su conector trabaja con esta BD, y vuelve a intentarlo."
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<(int, string?)>.Fallo(ex.Error);
        }
        if (diagnostico.Estado != EstadoEsquema.Actualizada)
            return Resultado<(int, string?)>.Fallo(new Error("Esquema.DescripcionesSinActualizar",
                "La BD no está en la versión del programa, así que no escribo las descripciones.", exclusiva.Ruta,
                $"La BD está en la versión {diagnostico.VersionBd} y el programa espera la {CatalogoMigraciones.VersionPrograma}.",
                "Actualízala primero con «ActualizadorEsquema actualizar»: al terminar escribe también las descripciones."));

        var pendientes = Pendientes(exclusiva.Ruta);
        if (pendientes is { Motivo: { } motivoLectura })
            return Resultado<(int, string?)>.Fallo(new Error("Esquema.DescripcionesSinDao", "No he podido leer las descripciones de la BD.", exclusiva.Ruta,
                motivoLectura, "Comprueba que está instalado el motor de Access de 64 bits y vuelve a intentarlo."));
        if (pendientes.Cuantas == 0) return Resultado<(int, string?)>.Correcto((0, null));

        var copia = HacerCopia(exclusiva.Ruta, carpetaCopias, $"pre-descripciones-v{diagnostico.VersionBd}");
        if (!copia.EsCorrecto) return Resultado<(int, string?)>.Fallo(copia.Errores);
        var (escritas, motivo) = EscritorDescripciones.Completar(exclusiva.Ruta, CatalogoDescripciones.Todas.Select(d => d.ComoEsquema));
        if (motivo is not null)
            return Resultado<(int, string?)>.Fallo(new Error("Esquema.DescripcionesAMedias",
                $"He escrito {escritas} descripciones y me he parado.", exclusiva.Ruta, motivo,
                $"La estructura y los datos no han cambiado. Vuelve a ejecutar el comando; si se repite, restaura la copia {copia.Valor}."));
        return Resultado<(int, string?)>.Correcto((escritas, copia.Valor));
    }

    /// <summary>Cuántas descripciones del catálogo faltan o son distintas en la BD, sin escribir nada (lectura con DAO).</summary>
    private static (int Cuantas, string? Motivo) Pendientes(string rutaBd)
    {
        var tipo = Type.GetTypeFromProgID("DAO.DBEngine.120");
        if (tipo is null) return (0, "No está DAO (DAO.DBEngine.120) del motor de Access en este equipo.");
        dynamic? motor = null;
        dynamic? bd = null;
        try
        {
            motor = Activator.CreateInstance(tipo)!;
            bd = motor.OpenDatabase(rutaBd, false, true);
            var actuales = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (dynamic t in bd.TableDefs)
            {
                actuales[(string)t.Name] = EscritorDescripciones.Leer(t);
                foreach (dynamic f in t.Fields) actuales[$"{t.Name}.{f.Name}"] = EscritorDescripciones.Leer(f);
            }
            var cuantas = CatalogoDescripciones.Todas.Count(d =>
                actuales.TryGetValue(d.Columna is null ? d.Tabla : $"{d.Tabla}.{d.Columna}", out var actual)
                && !string.Equals(actual, d.Texto.Length <= 255 ? d.Texto : d.Texto[..255], StringComparison.Ordinal));
            return (cuantas, null);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return (0, ex.Message); // texto técnico: motivo para el comando «descripciones» de la consola de soporte
        }
        finally
        {
            try { bd?.Close(); } catch (System.Runtime.InteropServices.COMException) { /* ya cerrada */ }
            if (bd is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(bd);
            if (motor is not null) System.Runtime.InteropServices.Marshal.FinalReleaseComObject(motor);
        }
    }

    private async Task<Resultado> AplicarAsync(IBaseDatos bd, Migracion migracion, string copia)
    {
        var inicio = _reloj.Ahora;
        var cronometro = Stopwatch.StartNew();
        var idEjecucion = await bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync(
                "INSERT INTO LogMigracionesEsquema (IdMigracion, FechaHoraInicio, Estado, PasoActual, VersionAplicacion, Equipo, Operador, CopiaSeguridad) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                migracion.Id, inicio, "INICIADA", "Preparando la migración", _versionAplicacion, Environment.MachineName, _actor.ToString(), copia);
            return await s.UltimoIdAsync();
        });

        var pasoActual = "Preparando la migración";
        try
        {
            await bd.EjecutarAsync(async s =>
            {
                foreach (var paso in migracion.Pasos)
                {
                    pasoActual = paso.Descripcion;
                    await s.EjecutarAsync("UPDATE LogMigracionesEsquema SET PasoActual = ? WHERE IdEjecucion = ?", Recortar(pasoActual, 255), idEjecucion);
                    if (await paso.YaAplicadoAsync(s, s.LeerEsquema())) continue;
                    await paso.AplicarAsync(s, _contexto);
                }
                await s.EjecutarAsync(
                    "INSERT INTO VersionesEsquema (IdMigracion, OrdenMigracion, Descripcion, FechaHoraAplicacion, VersionAplicacion, HashMigracion, DuracionMilisegundos, CopiaSeguridad) VALUES (?, ?, ?, ?, ?, ?, ?, ?)",
                    migracion.Id, migracion.Orden, Recortar(migracion.Descripcion, 255), _reloj.Ahora, _versionAplicacion, migracion.Hash, (int)cronometro.ElapsedMilliseconds, Recortar(copia, 255));
                await s.EjecutarAsync("UPDATE LogMigracionesEsquema SET Estado = ?, PasoActual = ?, FechaHoraFin = ? WHERE IdEjecucion = ?",
                    "COMPLETADA", "Finalizada", _reloj.Ahora, idEjecucion);
                return true;
            });
            return Resultado.Correcto();
        }
        catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException or ArgumentException)
        {
            var mensaje = ex is ExcepcionDatos datos ? datos.Error.Causa ?? datos.Error.Mensaje : ex.Message; // texto técnico: va a LogMigracionesEsquema.DescripcionError
            var causa = ex is ExcepcionDatos datosOperador ? datosOperador.Error.Causa ?? datosOperador.Error.Mensaje : "el cambio no se ha podido aplicar sobre los datos de esta BD.";
            try
            {
                await bd.EjecutarAsync(s => s.EjecutarAsync(
                    "UPDATE LogMigracionesEsquema SET Estado = ?, FechaHoraFin = ?, DescripcionError = ?, DetalleTecnico = ? WHERE IdEjecucion = ?",
                    "ERROR", _reloj.Ahora, mensaje, ex.ToString(), idEjecucion));
            }
            catch (ExcepcionDatos)
            {
                // Si ni siquiera se puede registrar el error, el diagnóstico verá la migración INICIADA.
            }
            return Resultado.Fallo(new Error("Esquema.MigracionFallida",
                $"No he podido terminar el cambio de estructura {migracion.Id}.",
                bd.Ruta,
                $"Falló el paso «{pasoActual}»: {causa}",
                $"La BD ha quedado a medias. Restaura la copia de seguridad {copia} sobre la BD y avisa al responsable antes de repetir la actualización.",
                ex.ToString()));
        }
    }

    private Resultado<string> HacerCopia(string rutaBd, string carpetaCopias, string etiqueta)
    {
        try
        {
            Directory.CreateDirectory(carpetaCopias);
            var nombre = $"{Path.GetFileNameWithoutExtension(rutaBd)}.{etiqueta}-{_reloj.Ahora:yyyyMMdd-HHmmss}{Path.GetExtension(rutaBd)}";
            var destino = Path.Combine(carpetaCopias, nombre);
            File.Copy(rutaBd, destino, overwrite: false);
            if (!string.Equals(Sha256(rutaBd), Sha256(destino), StringComparison.Ordinal))
                return Resultado<string>.Fallo(new Error("Esquema.CopiaDistinta",
                    "La copia de seguridad no es idéntica a la base de datos; no cambio nada.", destino,
                    "La huella SHA-256 de la copia no coincide con la del original.",
                    "Comprueba el espacio libre y el disco de la carpeta de copias y vuelve a ejecutar el ActualizadorEsquema."));
            return Resultado<string>.Correcto(destino);
        }
        catch (IOException ex)
        {
            return Resultado<string>.Fallo(new Error("Esquema.SinCopia",
                "No he podido hacer la copia de seguridad, así que no cambio nada.", carpetaCopias,
                "La carpeta de copias no existe o no está disponible, no tiene espacio, o alguien tiene abierta la BD.",
                "Comprueba que la carpeta de copias existe, tiene espacio y permiso de escritura, y que nadie tiene abierta la BD.", ex.ToString()));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Resultado<string>.Fallo(new Error("Esquema.SinCopia",
                "No tengo permiso para hacer la copia de seguridad, así que no cambio nada.", carpetaCopias,
                "Tu usuario de Windows no puede escribir en la carpeta de copias o leer la BD.", "Usa una carpeta de copias en la que tengas permiso de escritura.", ex.ToString()));
        }
    }

    public static string Sha256(string ruta)
    {
        using var fichero = File.OpenRead(ruta);
        return Convert.ToHexString(SHA256.HashData(fichero));
    }

    private static void ComprobarCatalogo(IReadOnlyList<Migracion> catalogo)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordenAnterior = 261001002; // última migración heredada
        foreach (var m in catalogo)
        {
            if (!ids.Add(m.Id)) throw new InvalidOperationException($"Migración repetida en el catálogo: {m.Id}.");
            if (m.Orden <= ordenAnterior) throw new InvalidOperationException($"El orden de {m.Id} debe ser mayor que {ordenAnterior}.");
            ordenAnterior = m.Orden;
        }
    }

    private static string Recortar(string texto, int longitud) => texto.Length <= longitud ? texto : texto[..longitud];

    private static string VersionAplicacion() =>
        typeof(ActualizadorEsquema).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion ?? "ProContaVF-local";
}
