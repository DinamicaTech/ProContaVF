using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Automatizaciones;

/// <summary>
/// Lectura y escritura de la agenda, el historial y el estado de las automatizaciones (tablas AutomatizacionesAgenda,
/// AutomatizacionesHistorial y AutomatizacionesEstado, esquema de plataforma/automatizaciones). Sin reglas: las pone el motor.
/// </summary>
public sealed class RepositorioAutomatizaciones(IBaseDatos bd)
{
    private const int IdEstado = 1;
    /// <summary>Un elemento del detalle puede tener varias líneas (la ficha de una reserva): dentro de él, el salto se guarda como U+2028.</summary>
    private const char SaltoDentro = '\u2028';

    private const string Columnas = "IdEjecucion, IdSociedad, CodigoAccion, Inicio, Fin, Operador, Resultado, Texto, Detalle, QueHaPasado, PorQue, QueHacer, " +
        "RutaRegistroErrores, Intentos, UltimoIntento, Preparado, EstadoPreparado, FechaResuelto, OperadorResuelto, IdEjecucionOrigen, Correo, ClaveRespuesta";

    public IBaseDatos Bd => bd;

    // ───────────── Agenda ─────────────

    /// <summary>Las acciones de la sociedad con su configuración: la de su fila o, sin fila, la de por defecto.</summary>
    public async Task<IReadOnlyList<EntradaAgenda>> AgendaAsync(string idSociedad, IEnumerable<IAccionAutomatizada> acciones, CancellationToken c = default)
    {
        var filas = await bd.EjecutarAsync(s => s.ConsultarAsync(
            "SELECT * FROM AutomatizacionesAgenda WHERE IdSociedad = ?", Leer, idSociedad), c);
        return acciones.Select(a => filas.FirstOrDefault(f => string.Equals(f.CodigoAccion, a.Codigo, StringComparison.OrdinalIgnoreCase))
            ?? new EntradaAgenda(idSociedad, a.Codigo, a.PorDefecto, false, 0, null, null, null, null)).ToList();
    }

    public async Task<EntradaAgenda> EntradaAsync(string idSociedad, IAccionAutomatizada accion, CancellationToken c = default) =>
        (await AgendaAsync(idSociedad, [accion], c))[0];

    /// <summary>Sociedades con alguna acción que no está apagada: son las que mira el agente.</summary>
    public Task<IReadOnlyList<string>> SociedadesActivasAsync(CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.ConsultarAsync("SELECT DISTINCT IdSociedad FROM AutomatizacionesAgenda WHERE Nivel <> ?",
            f => (f.Texto("IdSociedad") ?? "").Trim(), nameof(NivelAutomatizacion.Apagada)), c);

    private static string? CorreoAvisos(ConfiguracionAccion cfg) => cfg.DestinatariosAvisos is { Count: > 0 } d ? Recortar(string.Join("; ", d), 255) : null;

    private static EntradaAgenda Leer(IFilaDatos f)
    {
        var tipo = Enum.TryParse<TipoHorario>(f.Texto("Horario"), out var t) ? t : TipoHorario.CadaLatido;
        var horario = new Horario(tipo, Horario.LeerHora(f.Texto("Hora")), f.EnteroNulo("DiaSemana"), f.EnteroNulo("DiaMes"));
        var nivel = Enum.TryParse<NivelAutomatizacion>(f.Texto("Nivel"), out var n) ? n : NivelAutomatizacion.Apagada;
        return new EntradaAgenda((f.Texto("IdSociedad") ?? "").Trim(), (f.Texto("CodigoAccion") ?? "").Trim(),
            new ConfiguracionAccion(nivel, horario, f.Logico("CorreoHecho"), f.Texto("Parametros"), f.Texto("CorreoAvisos")), true, f.Entero("Version"),
            f.FechaNula("UltimaEjecucion"), f.Texto("UltimoResultado"), f.Texto("UltimoTexto"), f.FechaNula("UltimoPeriodo"));
    }

    /// <summary>
    /// Guarda la configuración de una acción. <paramref name="version"/> es la que se leyó: si otro la ha cambiado entretanto, no se pisa.
    /// </summary>
    public async Task<Resultado> GuardarConfiguracionAsync(string idSociedad, string codigo, ConfiguracionAccion cfg, int version, Actor actor, DateTime ahora,
        string nombreAccion, CancellationToken c = default)
    {
        var h = cfg.Horario;
        var hora = h.Tipo is TipoHorario.CadaDia or TipoHorario.CadaSemana or TipoHorario.CadaMes ? Horario.HoraTexto(h.Hora ?? new TimeSpan(7, 0, 0)) : null;
        var diaSemana = h.Tipo == TipoHorario.CadaSemana ? (short?)Math.Clamp(h.DiaSemana ?? 1, 1, 7) : null;
        var diaMes = h.Tipo == TipoHorario.CadaMes ? (short?)Math.Clamp(h.DiaMes ?? 1, 1, 28) : null;
        return await bd.EnTransaccionAsync(async s =>
        {
            var actual = await s.EscalarAsync("SELECT Version FROM AutomatizacionesAgenda WHERE IdSociedad = ? AND CodigoAccion = ?", idSociedad, codigo);
            var enBd = actual is null or DBNull ? 0 : Convert.ToInt32(actual, CultureInfo.InvariantCulture);
            if (enBd != version)
                return Resultado.Fallo(new Error("Automatizaciones.Cambiada", $"«{nombreAccion}» la ha cambiado otra persona mientras la configurabas.", nombreAccion,
                    "Otro operador (o el agente al crear su fila) guardó la configuración después de que la abrieras.",
                    "Cierra la ventana, vuelve a abrir «Configurar…» para ver lo que hay ahora y repite el cambio."));
            if (actual is null or DBNull)
                await s.EjecutarAsync(
                    "INSERT INTO AutomatizacionesAgenda (IdSociedad, CodigoAccion, Nivel, Horario, Hora, DiaSemana, DiaMes, CorreoHecho, Parametros, CorreoAvisos, FechaModificacion, " +
                    "OperadorModificacion, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 1)",
                    idSociedad, codigo, cfg.Nivel.ToString(), h.Tipo.ToString(), hora, diaSemana, diaMes, cfg.CorreoHecho, Recortar(cfg.Parametros, 255), CorreoAvisos(cfg), ahora, Recortar(actor.Nombre, 30));
            else
                await s.EjecutarAsync(
                    "UPDATE AutomatizacionesAgenda SET Nivel = ?, Horario = ?, Hora = ?, DiaSemana = ?, DiaMes = ?, CorreoHecho = ?, Parametros = ?, CorreoAvisos = ?, FechaModificacion = ?, " +
                    "OperadorModificacion = ?, Version = Version + 1 WHERE IdSociedad = ? AND CodigoAccion = ?",
                    cfg.Nivel.ToString(), h.Tipo.ToString(), hora, diaSemana, diaMes, cfg.CorreoHecho, Recortar(cfg.Parametros, 255), CorreoAvisos(cfg), ahora, Recortar(actor.Nombre, 30), idSociedad, codigo);
            return Resultado.Correcto();
        }, c);
    }

    /// <summary>
    /// Anota en la agenda lo último que hizo la acción (si <paramref name="resultado"/> no es null) y hasta cuándo está al día (si
    /// <paramref name="ultimoPeriodo"/> no es null). Sin fila, la crea con la configuración que tenía (la de por defecto).
    /// </summary>
    public Task AnotarAsync(string idSociedad, string codigo, ConfiguracionAccion cfg, DateTime? ejecucion, string? resultado, string? texto, DateTime? ultimoPeriodo,
        CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM AutomatizacionesAgenda WHERE IdSociedad = ? AND CodigoAccion = ?", idSociedad, codigo),
                    CultureInfo.InvariantCulture) == 0)
            {
                var h = cfg.Horario;
                await s.EjecutarAsync(
                    "INSERT INTO AutomatizacionesAgenda (IdSociedad, CodigoAccion, Nivel, Horario, Hora, DiaSemana, DiaMes, CorreoHecho, Parametros, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, 1)",
                    idSociedad, codigo, cfg.Nivel.ToString(), h.Tipo.ToString(), h.Hora is { } hh ? Horario.HoraTexto(hh) : null, (short?)h.DiaSemana, (short?)h.DiaMes,
                    cfg.CorreoHecho, Recortar(cfg.Parametros, 255));
            }
            if (resultado is not null)
                await s.EjecutarAsync("UPDATE AutomatizacionesAgenda SET UltimaEjecucion = ?, UltimoResultado = ?, UltimoTexto = ? WHERE IdSociedad = ? AND CodigoAccion = ?",
                    ejecucion, resultado, Recortar(texto, 255), idSociedad, codigo);
            if (ultimoPeriodo is not null)
                await s.EjecutarAsync("UPDATE AutomatizacionesAgenda SET UltimoPeriodo = ? WHERE IdSociedad = ? AND CodigoAccion = ?", ultimoPeriodo, idSociedad, codigo);
            return 0;
        }, c);

    // ───────────── Historial ─────────────

    /// <summary>Historial de la sociedad (de una acción si se da), del más reciente al más antiguo.</summary>
    public Task<IReadOnlyList<LineaHistorial>> HistorialAsync(string idSociedad, string? codigo = null, int maximo = 500, CancellationToken c = default) =>
        bd.EjecutarAsync(s => codigo is null
            ? s.ConsultarAsync($"SELECT TOP {Math.Clamp(maximo, 1, 5000)} {Columnas} FROM AutomatizacionesHistorial WHERE IdSociedad = ? ORDER BY Inicio DESC, IdEjecucion DESC", LeerLinea, idSociedad)
            : s.ConsultarAsync($"SELECT TOP {Math.Clamp(maximo, 1, 5000)} {Columnas} FROM AutomatizacionesHistorial WHERE IdSociedad = ? AND CodigoAccion = ? ORDER BY Inicio DESC, IdEjecucion DESC",
                LeerLinea, idSociedad, codigo), c);

    public Task<LineaHistorial?> LineaAsync(int idEjecucion, CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM AutomatizacionesHistorial WHERE IdEjecucion = ?", LeerLinea, idEjecucion), c);

    /// <summary>La línea más reciente de la acción, o null si no tiene ninguna.</summary>
    public async Task<LineaHistorial?> UltimaLineaAsync(string idSociedad, string codigo, CancellationToken c = default) =>
        (await HistorialAsync(idSociedad, codigo, 1, c)).FirstOrDefault();

    /// <summary>Lo preparado de la acción que sigue esperando la revisión, o null.</summary>
    public Task<LineaHistorial?> PreparadoPendienteAsync(string idSociedad, string codigo, CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT TOP 1 {Columnas} FROM AutomatizacionesHistorial WHERE IdSociedad = ? AND CodigoAccion = ? AND Resultado = ? AND EstadoPreparado = ? ORDER BY Inicio DESC, IdEjecucion DESC",
            LeerLinea, idSociedad, codigo, nameof(ResultadoAutomatizacion.Preparado), nameof(EstadoPreparado.Pendiente)), c);

    /// <summary>¿Hay algo preparado, de cualquier sociedad, esperando revisión con clave de respuesta por correo?</summary>
    public async Task<bool> HayPreparadosAsync(CancellationToken c = default) =>
        await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM AutomatizacionesHistorial WHERE Resultado = ? AND EstadoPreparado = ? AND ClaveRespuesta Is Not Null",
            nameof(ResultadoAutomatizacion.Preparado), nameof(EstadoPreparado.Pendiente)), c) is { } n && Convert.ToInt32(n, System.Globalization.CultureInfo.InvariantCulture) > 0;

    /// <summary>Lo preparado de todas las acciones que espera revisión y los fallos vivos (el último resultado es un fallo), para Inicio.</summary>
    public async Task<IReadOnlyList<LineaHistorial>> PendientesDeAtencionAsync(string idSociedad, CancellationToken c = default)
    {
        var agenda = await bd.EjecutarAsync(s => s.ConsultarAsync("SELECT * FROM AutomatizacionesAgenda WHERE IdSociedad = ?", Leer, idSociedad), c);
        var lista = new List<LineaHistorial>();
        foreach (var a in agenda)
        {
            if (a.UltimoResultado == nameof(ResultadoAutomatizacion.Fallo) && await UltimaLineaAsync(idSociedad, a.CodigoAccion, c) is { Resultado: ResultadoAutomatizacion.Fallo } fallo)
                lista.Add(fallo);
            if (await PreparadoPendienteAsync(idSociedad, a.CodigoAccion, c) is { } prep) lista.Add(prep);
        }
        return lista;
    }

    public Task<int> InsertarAsync(LineaHistorial l, CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            await s.EjecutarAsync(
                "INSERT INTO AutomatizacionesHistorial (IdSociedad, CodigoAccion, Inicio, Fin, Operador, Resultado, Texto, Detalle, QueHaPasado, PorQue, QueHacer, RutaRegistroErrores, " +
                "Intentos, UltimoIntento, Preparado, EstadoPreparado, IdEjecucionOrigen, Correo, ClaveRespuesta) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                l.IdSociedad, l.CodigoAccion, l.Inicio, l.Fin, Recortar(l.Operador, 30), l.Resultado.ToString(), Recortar(l.Texto, 255) ?? "",
                l.Detalle.Count == 0 ? null : string.Join("\n", l.Detalle.Select(d => d.Replace("\r", "").Replace('\n', SaltoDentro))), Recortar(l.Fallo?.QueHaPasado, 255), l.Fallo?.PorQue, l.Fallo?.QueHacer,
                Recortar(l.RutaRegistroErrores, 255), l.Intentos, l.UltimoIntento, l.Preparado, l.EstadoPreparado?.ToString(), l.IdEjecucionOrigen, Recortar(l.Correo, 255), l.ClaveRespuesta);
            return await s.UltimoIdAsync();
        }, c);

    /// <summary>Un fallo que se repite: suma un intento a su línea en vez de abrir otra.</summary>
    public Task SumarIntentoAsync(int idEjecucion, DateTime ahora, CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AutomatizacionesHistorial SET Intentos = Intentos + 1, UltimoIntento = ? WHERE IdEjecucion = ?", ahora, idEjecucion), c);

    public Task AnotarCorreoAsync(int idEjecucion, string texto, CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AutomatizacionesHistorial SET Correo = ? WHERE IdEjecucion = ?", Recortar(texto, 255), idEjecucion), c);

    /// <summary>Marca lo preparado como ejecutado o descartado; false si ya no estaba pendiente (otro lo resolvió antes).</summary>
    public async Task<bool> ResolverPreparadoAsync(int idEjecucion, EstadoPreparado estado, Actor actor, DateTime ahora, CancellationToken c = default) =>
        await bd.EjecutarAsync(s => s.EjecutarAsync(
            "UPDATE AutomatizacionesHistorial SET EstadoPreparado = ?, FechaResuelto = ?, OperadorResuelto = ? WHERE IdEjecucion = ? AND EstadoPreparado = ?",
            estado.ToString(), ahora, Recortar(actor.Nombre, 30), idEjecucion, nameof(EstadoPreparado.Pendiente)), c) > 0;

    private static LineaHistorial LeerLinea(IFilaDatos f)
    {
        var resultado = Enum.TryParse<ResultadoAutomatizacion>(f.Texto("Resultado"), out var r) ? r : ResultadoAutomatizacion.Hecho;
        var que = f.Texto("QueHaPasado");
        var fallo = resultado == ResultadoAutomatizacion.Fallo ? new FalloAccion(que ?? f.Texto("Texto") ?? "", f.Texto("PorQue") ?? "", f.Texto("QueHacer") ?? "") : null;
        var detalle = f.Texto("Detalle") is { Length: > 0 } d ? d.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => x.TrimEnd('\r').Replace(SaltoDentro, '\n')).ToList() : [];
        return new LineaHistorial(f.Entero("IdEjecucion"), (f.Texto("IdSociedad") ?? "").Trim(), (f.Texto("CodigoAccion") ?? "").Trim(), f.Fecha("Inicio"), f.Fecha("Fin"),
            f.Texto("Operador") ?? "", resultado, f.Texto("Texto") ?? "", detalle, fallo, f.Texto("RutaRegistroErrores"), f.Entero("Intentos"), f.FechaNula("UltimoIntento"),
            f.Texto("Preparado"), Enum.TryParse<EstadoPreparado>(f.Texto("EstadoPreparado"), out var e) ? e : null, f.FechaNula("FechaResuelto"),
            f.Texto("OperadorResuelto"), f.EnteroNulo("IdEjecucionOrigen"), f.Texto("Correo"), f.Texto("ClaveRespuesta"));
    }

    // ───────────── Estado común ─────────────

    public Task<EstadoAutomatizaciones> EstadoAsync(CancellationToken c = default) =>
        bd.EjecutarAsync(async s => await s.ConsultarPrimeroAsync(
            "SELECT Pausada, PausadaDesde, PausadaPor, UltimoLatido, EquipoLatido, EquipoAgente FROM AutomatizacionesEstado WHERE IdEstado = ?",
            f => new EstadoAutomatizaciones(f.Logico("Pausada"), f.FechaNula("PausadaDesde"), f.Texto("PausadaPor"), f.FechaNula("UltimoLatido"),
                f.Texto("EquipoLatido"), f.Texto("EquipoAgente")), IdEstado) ?? EstadoAutomatizaciones.Vacio, c);

    private static async Task AsegurarEstadoAsync(ISesionDatos s)
    {
        if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM AutomatizacionesEstado WHERE IdEstado = ?", IdEstado), CultureInfo.InvariantCulture) > 0) return;
        try { await s.EjecutarAsync("INSERT INTO AutomatizacionesEstado (IdEstado, Pausada) VALUES (?, False)", IdEstado); }
        catch (ExcepcionDatos) { /* otra sesión la ha creado a la vez */ }
    }

    public Task PausarAsync(bool pausar, Actor actor, DateTime ahora, CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            await AsegurarEstadoAsync(s);
            return await s.EjecutarAsync("UPDATE AutomatizacionesEstado SET Pausada = ?, PausadaDesde = ?, PausadaPor = ? WHERE IdEstado = ?",
                pausar, pausar ? ahora : null, pausar ? Recortar(actor.Nombre, 30) : null, IdEstado);
        }, c);

    public Task AnotarLatidoAsync(DateTime ahora, string equipo, CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            await AsegurarEstadoAsync(s);
            return await s.EjecutarAsync("UPDATE AutomatizacionesEstado SET UltimoLatido = ?, EquipoLatido = ? WHERE IdEstado = ?", ahora, Recortar(equipo, 60), IdEstado);
        }, c);

    public Task AnotarEquipoAgenteAsync(string equipo, CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            await AsegurarEstadoAsync(s);
            return await s.EjecutarAsync("UPDATE AutomatizacionesEstado SET EquipoAgente = ? WHERE IdEstado = ?", Recortar(equipo, 60), IdEstado);
        }, c);

    /// <summary>
    /// Turno contra dos ejecuciones a la vez sobre la misma BD: lo toma si está libre o caducado, o lo renueva si ya es suyo. La
    /// condición va en el propio UPDATE, así que de dos que lo piden a la vez solo uno lo consigue.
    /// </summary>
    public Task<bool> TomarTurnoAsync(string propietario, DateTime ahora, TimeSpan duracion, CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            await AsegurarEstadoAsync(s);
            return await s.EjecutarAsync(
                "UPDATE AutomatizacionesEstado SET TurnoPropietario = ?, TurnoCaduca = ? WHERE IdEstado = ? AND (TurnoPropietario Is Null OR TurnoPropietario = ? OR TurnoCaduca Is Null OR TurnoCaduca < ?)",
                Recortar(propietario, 100), ahora + duracion, IdEstado, Recortar(propietario, 100), ahora) > 0;
        }, c);

    public Task SoltarTurnoAsync(string propietario, CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE AutomatizacionesEstado SET TurnoPropietario = Null, TurnoCaduca = Null WHERE IdEstado = ? AND TurnoPropietario = ?",
            IdEstado, Recortar(propietario, 100)), c);

    /// <summary>Quién tiene ahora el turno (si no ha caducado), para decirlo.</summary>
    public Task<string?> TurnoDeAsync(DateTime ahora, CancellationToken c = default) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync("SELECT TurnoPropietario, TurnoCaduca FROM AutomatizacionesEstado WHERE IdEstado = ?",
            f => f.FechaNula("TurnoCaduca") is DateTime cad && cad >= ahora ? f.Texto("TurnoPropietario") : null, IdEstado), c);

    // ───────────── Correo ─────────────

    /// <summary>Direcciones de los operadores administradores activos (grupo ADMINISTRADORES activo) que tienen correo en su tercero.</summary>
    public Task<IReadOnlyList<string>> CorreosAdministradoresAsync(CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            var lista = await s.ConsultarAsync(
                "SELECT t.Email FROM ((OperadoresSeguridad AS o INNER JOIN Terceros AS t ON o.IdTercero = t.IdTercero) INNER JOIN OperadoresGrupos AS og ON og.IdOperador = o.IdOperador) " +
                "INNER JOIN GruposOperadores AS g ON g.IdGrupoOperadores = og.IdGrupoOperadores WHERE g.Codigo = 'ADMINISTRADORES' AND g.Activo = True AND o.Activo = True",
                f => (f.Texto("Email") ?? "").Trim());
            return (IReadOnlyList<string>)lista.Where(e => e.Contains('@')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }, c);

    /// <summary>
    /// Ejercicio cuya cuenta de correo envía los resúmenes de la sociedad: el del año en curso, o el más reciente anterior, con
    /// cuenta de correo activa; si ninguno la tiene, el del año en curso (el aviso dirá que falta la cuenta).
    /// </summary>
    public Task<(int IdSociedadEjercicio, string Ejercicio, string NombreSociedad)?> EjercicioCorreoAsync(string idSociedad, int anio, CancellationToken c = default) =>
        bd.EjecutarAsync(async s =>
        {
            var filas = await s.ConsultarAsync(
                "SELECT se.IdSociedadEjercicio, se.Ejercicio, so.Nombre, (SELECT COUNT(*) FROM CuentasCorreo AS cc WHERE cc.IdSociedadEjercicio = se.IdSociedadEjercicio AND cc.Activa = True) AS Cuentas " +
                "FROM SociedadesEjercicios AS se LEFT JOIN Sociedades AS so ON se.IdSociedad = so.IdSociedad WHERE se.IdSociedad = ?",
                f => (Id: f.Entero("IdSociedadEjercicio"), Ejercicio: (f.Texto("Ejercicio") ?? "").Trim(), Nombre: (f.Texto("Nombre") ?? "").Trim(),
                    Cuentas: Convert.ToInt32(f.Valor("Cuentas"), CultureInfo.InvariantCulture)), idSociedad);
            int Anio(string e) => int.TryParse(e, out var a) ? a : 0;
            var orden = filas.Where(x => Anio(x.Ejercicio) <= anio).OrderByDescending(x => Anio(x.Ejercicio)).ToList();
            var elegido = orden.FirstOrDefault(x => x.Cuentas > 0);
            if (elegido == default) elegido = orden.FirstOrDefault();
            if (elegido == default) elegido = filas.OrderByDescending(x => Anio(x.Ejercicio)).FirstOrDefault();
            return elegido == default ? ((int, string, string)?)null : (elegido.Id, elegido.Ejercicio, elegido.Nombre);
        }, c);

    internal static string? Recortar(string? texto, int maximo) =>
        texto is null ? null : texto.Length <= maximo ? texto : texto[..(maximo - 1)] + "…";
}
