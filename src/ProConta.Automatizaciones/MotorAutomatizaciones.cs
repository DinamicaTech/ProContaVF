using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Plataforma.Configuracion;

namespace ProConta.Automatizaciones;

/// <summary>Qué ha pasado con una acción en una pasada.</summary>
public enum Desenlace
{
    /// <summary>No le tocaba (su horario) o no tenía nada pendiente: no deja línea en el historial.</summary>
    Nada,
    Hecho,
    Preparado,
    Fallo,
    /// <summary>El mismo fallo que la vez anterior: suma un intento a su línea, sin otra línea ni otro correo.</summary>
    FalloRepetido,
    /// <summary>Tiene algo preparado que espera la revisión del operador: no prepara otra vez.</summary>
    EsperaRevision,
    /// <summary>Está apagada: no se ejecuta de ninguna forma, tampoco con «Ejecutar ahora» (propietario 2026-12-23 11:35).</summary>
    Apagada,
}

/// <summary>Resumen de una pasada (un latido del agente o «Ejecutar ahora»).</summary>
public sealed record ResumenPasada(IReadOnlyList<(string IdSociedad, string Accion, Desenlace Desenlace)> Acciones, bool Pausada = false)
{
    public int Cuantas(Desenlace d) => Acciones.Count(a => a.Desenlace == d);

    /// <summary>«El agente: 1 acción hecha, 1 preparada.» / «Ejecutado ahora: no había nada pendiente y no se ha hecho nada.»</summary>
    public string Texto(string quien)
    {
        if (Pausada) return $"{quien}: las automatizaciones están en pausa y no se ha ejecutado nada.";
        var p = new List<string>();
        void Sumar(int n, string uno, string varios) { if (n > 0) p.Add($"{n} {(n == 1 ? uno : varios)}"); }
        Sumar(Cuantas(Desenlace.Hecho), "acción hecha", "acciones hechas");
        Sumar(Cuantas(Desenlace.Preparado), "preparada", "preparadas");
        Sumar(Cuantas(Desenlace.Fallo) + Cuantas(Desenlace.FalloRepetido), "con fallo", "con fallo");
        Sumar(Cuantas(Desenlace.EsperaRevision), "esperando tu revisión", "esperando tu revisión");
        var apagadas = Cuantas(Desenlace.Apagada);
        var resto = apagadas == 0 ? "" : $" {(apagadas == 1 ? "Se ha saltado 1 acción apagada" : $"Se han saltado {apagadas} acciones apagadas")}: para ejecutarlas, cámbiales antes el nivel.";
        if (apagadas > 0 && apagadas == Acciones.Count) return $"{quien}: no se ha ejecutado nada.{resto}";
        return $"{quien}: " + (p.Count > 0 ? string.Join(", ", p) + "." : "no había nada pendiente y no se ha hecho nada.") + resto;
    }
}

/// <summary>
/// Motor de las automatizaciones (plataforma/automatizaciones). Lo usan el agente sin pantalla en cada latido y la pantalla en «Ejecutar
/// ahora»: el mismo código, así que hace lo mismo. Por cada acción activa de cada sociedad mira si le toca por su horario (o si falló y
/// hay que reintentarla), le pregunta qué tiene pendiente y, según su nivel, lo ejecuta o lo deja preparado. Solo deja línea en el
/// historial cuando ha hecho, preparado o fallado algo; un fallo repetido suma intentos a su línea y no manda otro correo. Un turno en
/// la BD impide que dos ejecuciones trabajen a la vez.
/// </summary>
public sealed class MotorAutomatizaciones
{
    /// <summary>Operador con el que trabaja el agente: la auditoría distingue lo que hizo él de lo que hizo una persona.</summary>
    public const string OperadorAgente = "Agente";

    /// <summary>Lo que dura el turno sin renovarlo; se renueva antes de cada acción, y caduca solo si quien lo tenía se cerró de golpe.</summary>
    public static readonly TimeSpan DuracionTurno = TimeSpan.FromMinutes(30);

    private readonly IReloj _reloj;
    private readonly IEmisorAvisos? _avisos;
    private readonly RegistroErrores? _registro;

    public MotorAutomatizaciones(IBaseDatos bd, IEnumerable<IAccionAutomatizada>? acciones = null, IEmisorAvisos? avisos = null, IReloj? reloj = null,
        RegistroErrores? registro = null, string? propietario = null)
    {
        Repositorio = new RepositorioAutomatizaciones(bd);
        Acciones = (acciones ?? CatalogoAutomatizaciones.Todas).ToList();
        _avisos = avisos;
        _reloj = reloj ?? RelojSistema.Instancia;
        _registro = registro;
        Propietario = RepositorioAutomatizaciones.Recortar(propietario ?? $"{Environment.MachineName}/{Environment.UserName}/{Environment.ProcessId}/{Guid.NewGuid():N}", 100)!;
    }

    public RepositorioAutomatizaciones Repositorio { get; }
    public IReadOnlyList<IAccionAutomatizada> Acciones { get; }

    /// <summary>Quién es esta ejecución en el turno.</summary>
    public string Propietario { get; }

    /// <summary>
    /// Se consulta antes de cada acción del latido: si devuelve true (por ejemplo, ha aparecido el aviso de actualización), el agente
    /// deja lo que queda para el siguiente latido y se cierra.
    /// </summary>
    public Func<bool>? DebeParar { get; init; }

    public IAccionAutomatizada? Accion(string codigo) => CatalogoAutomatizaciones.Buscar(Acciones, codigo);

    // ───────────── Latido del agente ─────────────

    /// <summary>
    /// Un latido: anota que el agente ha despertado y, si no está en pausa ni otro tiene el turno, hace lo que toca en cada sociedad.
    /// Devuelve null si otro tiene el turno (otra ejecución sigue trabajando: no se pisa).
    /// </summary>
    public async Task<ResumenPasada?> LatidoAsync(CancellationToken c = default)
    {
        await Repositorio.AnotarLatidoAsync(_reloj.Ahora, Environment.MachineName, c);
        if ((await Repositorio.EstadoAsync(c)).Pausada) return new ResumenPasada([], Pausada: true);
        if (!await Repositorio.TomarTurnoAsync(Propietario, _reloj.Ahora, DuracionTurno, c)) return null;
        var hechas = new List<(string, string, Desenlace)>();
        try
        {
            var actor = new Actor(OperadorAgente, EsProceso: true);
            foreach (var sociedad in await Repositorio.SociedadesActivasAsync(c))
                foreach (var entrada in await Repositorio.AgendaAsync(sociedad, Acciones, c))
                {
                    if (entrada.Configuracion.Nivel == NivelAutomatizacion.Apagada) continue;
                    var reintento = entrada.UltimoResultado == nameof(ResultadoAutomatizacion.Fallo);
                    if (!reintento && !entrada.Configuracion.Horario.Toca(entrada.UltimoPeriodo, _reloj.Ahora)) continue;
                    if (DebeParar?.Invoke() == true) return new ResumenPasada(hechas);
                    if ((await Repositorio.EstadoAsync(c)).Pausada) return new ResumenPasada(hechas, Pausada: true);
                    await Repositorio.TomarTurnoAsync(Propietario, _reloj.Ahora, DuracionTurno, c);
                    hechas.Add((sociedad, entrada.CodigoAccion, await ProcesarAsync(Accion(entrada.CodigoAccion)!, entrada, actor, c)));
                }
        }
        finally
        {
            await Repositorio.SoltarTurnoAsync(Propietario, CancellationToken.None);
        }
        return new ResumenPasada(hechas);
    }

    // ───────────── Ejecutar ahora (pantalla) ─────────────

    /// <summary>
    /// «Ejecutar ahora»: comprueba ya las acciones pedidas y hace lo pendiente, igual que el agente pero sin esperar a su horario (y
    /// también en pausa: es el operador quien la lanza). Las apagadas no se ejecutan (propietario 2026-12-23 11:35). Si el agente está trabajando, no empieza y lo dice.
    /// </summary>
    public async Task<Resultado<ResumenPasada>> EjecutarAhoraAsync(string idSociedad, IEnumerable<string> codigos, Actor actor, CancellationToken c = default)
    {
        if (!await Repositorio.TomarTurnoAsync(Propietario, _reloj.Ahora, DuracionTurno, c))
            return Resultado<ResumenPasada>.Fallo(Ocupado());
        var hechas = new List<(string, string, Desenlace)>();
        try
        {
            var agenda = await Repositorio.AgendaAsync(idSociedad, Acciones, c);
            foreach (var codigo in codigos)
            {
                if (Accion(codigo) is not { } accion || agenda.FirstOrDefault(a => string.Equals(a.CodigoAccion, codigo, StringComparison.OrdinalIgnoreCase)) is not { } entrada) continue;
                if (entrada.Configuracion.Nivel == NivelAutomatizacion.Apagada) { hechas.Add((idSociedad, accion.Codigo, Desenlace.Apagada)); continue; }
                await Repositorio.TomarTurnoAsync(Propietario, _reloj.Ahora, DuracionTurno, c);
                hechas.Add((idSociedad, accion.Codigo, await ProcesarAsync(accion, entrada, actor, c)));
            }
        }
        finally
        {
            await Repositorio.SoltarTurnoAsync(Propietario, CancellationToken.None);
        }
        return Resultado<ResumenPasada>.Correcto(new ResumenPasada(hechas));
    }

    private static Error Ocupado() => new("Automatizaciones.Ocupado", "Ahora mismo el agente (u otra pantalla) está ejecutando automatizaciones en esta base de datos.", null,
        "Dos ejecuciones a la vez podrían hacer dos veces el mismo trabajo, así que solo trabaja una.",
        "Espera un momento a que termine y vuelve a pulsar «Ejecutar ahora»; lo que haga el agente saldrá en el historial.");

    // ───────────── Una acción ─────────────

    internal async Task<Desenlace> ProcesarAsync(IAccionAutomatizada accion, EntradaAgenda entrada, Actor actor, CancellationToken c)
    {
        var inicio = _reloj.Ahora;
        var cfg = entrada.Configuracion;
        var ctx = new ContextoAccion(Repositorio.Bd, entrada.IdSociedad, actor, inicio, cfg, entrada.UltimoPeriodo, cfg.Horario.InicioPeriodo(inicio));
        var preparar = accion.EmiteOEnvia(cfg.Parametros) && cfg.Nivel != NivelAutomatizacion.Automatica;
        ResultadoAccion resultado;
        string? rutaError = null;
        try
        {
            if (preparar && await Repositorio.PreparadoPendienteAsync(entrada.IdSociedad, accion.Codigo, c) is not null) return Desenlace.EsperaRevision;
            var pendiente = await accion.PendienteAsync(ctx, c);
            if (pendiente is null)
            {
                // Al día: no deja línea en el historial. Si venía de un fallo, el fallo deja de estar vivo (ya no hay nada que reintentar).
                var veniaDeFallo = entrada.UltimoResultado == nameof(ResultadoAutomatizacion.Fallo);
                await Repositorio.AnotarAsync(entrada.IdSociedad, accion.Codigo, cfg, veniaDeFallo ? inicio : null, veniaDeFallo ? "AlDia" : null,
                    veniaDeFallo ? "Nada pendiente" : null, inicio, c);
                return Desenlace.Nada;
            }
            resultado = preparar ? await accion.PrepararAsync(ctx, pendiente, c) : await accion.EjecutarAsync(ctx, pendiente, null, c);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            rutaError = _registro?.Registrar(ex, $"Automatización «{accion.Nombre}»", x => x with { Sociedad = entrada.IdSociedad });
            resultado = ResultadoAccion.Fallido(FalloInesperado(accion.Nombre, rutaError));
        }
        var fin = _reloj.Ahora;
        if (resultado.Correcto)
        {
            var r = preparar ? ResultadoAutomatizacion.Preparado : ResultadoAutomatizacion.Hecho;
            await RegistrarAsync(accion, entrada.IdSociedad, cfg, new LineaHistorial(0, entrada.IdSociedad, accion.Codigo, inicio, fin, actor.Nombre, r, resultado.Texto,
                resultado.Detalle, null, null, 1, null, preparar ? resultado.Preparado ?? "" : null, preparar ? EstadoPreparado.Pendiente : null, null, null, null, null,
                preparar ? ClaveRespuesta.Nueva() : null),
                inicio, preparar || cfg.CorreoHecho, c); // lo preparado avisa siempre: espera la revisión del operador
            return preparar ? Desenlace.Preparado : Desenlace.Hecho;
        }
        return await FalloAsync(accion, entrada, cfg, actor, inicio, fin, resultado.Fallo!, rutaError, null, c);
    }

    /// <summary>
    /// Un fallo: si es el mismo que dejó vivo la ejecución anterior (el último resultado de la acción es ese fallo), suma un intento a
    /// su línea; si no, abre una línea nueva y manda el correo de fallo, que se manda siempre.
    /// </summary>
    private async Task<Desenlace> FalloAsync(IAccionAutomatizada accion, EntradaAgenda entrada, ConfiguracionAccion cfg, Actor actor, DateTime inicio, DateTime fin,
        FalloAccion fallo, string? rutaError, int? origen, CancellationToken c)
    {
        if (entrada.UltimoResultado == nameof(ResultadoAutomatizacion.Fallo)
            && await Repositorio.UltimaLineaAsync(entrada.IdSociedad, accion.Codigo, c) is { Resultado: ResultadoAutomatizacion.Fallo, Fallo: { } anterior } linea
            && string.Equals(anterior.QueHaPasado, fallo.QueHaPasado, StringComparison.Ordinal))
        {
            await Repositorio.SumarIntentoAsync(linea.IdEjecucion, inicio, c);
            await Repositorio.AnotarAsync(entrada.IdSociedad, accion.Codigo, cfg, inicio, nameof(ResultadoAutomatizacion.Fallo),
                $"{fallo.QueHaPasado} ({linea.Intentos + 1} intentos)", null, c);
            return Desenlace.FalloRepetido;
        }
        await RegistrarAsync(accion, entrada.IdSociedad, cfg, new LineaHistorial(0, entrada.IdSociedad, accion.Codigo, inicio, fin, actor.Nombre, ResultadoAutomatizacion.Fallo,
            fallo.QueHaPasado, [], fallo, rutaError, 1, null, null, null, null, null, origen, null), null, true, c);
        return Desenlace.Fallo;
    }

    private async Task<int> RegistrarAsync(IAccionAutomatizada accion, string idSociedad, ConfiguracionAccion cfg, LineaHistorial linea, DateTime? alDia, bool correo, CancellationToken c)
    {
        var id = await Repositorio.InsertarAsync(linea, c);
        await Repositorio.AnotarAsync(idSociedad, accion.Codigo, cfg, linea.Inicio, linea.Resultado.ToString(), linea.Texto, alDia, c);
        if (correo && _avisos is not null)
        {
            string texto;
            try { texto = await _avisos.EnviarAsync(new AvisoAutomatizacion(idSociedad, accion.Nombre, linea with { IdEjecucion = id }, cfg.DestinatariosAvisos), c); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var ruta = _registro?.Registrar(ex, $"Correo de resumen de «{accion.Nombre}»", x => x with { Sociedad = idSociedad });
                texto = "Correo no enviado: ha fallado algo inesperado al enviarlo" + (ruta is null ? "." : $"; el detalle está en {ruta}.");
            }
            await Repositorio.AnotarCorreoAsync(id, texto, c);
        }
        return id;
    }

    internal static FalloAccion FalloInesperado(string accion, string? ruta) => new(
        $"«{accion}» ha fallado por un error inesperado.",
        "El programa no esperaba este error" + (ruta is null ? "." : $"; su detalle técnico está en el registro de errores ({ruta})."),
        "El agente lo reintenta en cada latido. Si sigue fallando, abre Configuración › Registro de errores y envía el detalle a soporte.");

    // ───────────── Lo preparado ─────────────

    /// <summary>«Ejecutar» lo preparado tal cual: lo marca primero (para que nadie lo ejecute dos veces) y, si falla, lo deja otra vez pendiente.</summary>
    public async Task<Resultado<Desenlace>> EjecutarPreparadoAsync(int idEjecucion, Actor actor, CancellationToken c = default)
    {
        if (await Repositorio.LineaAsync(idEjecucion, c) is not { EsperaRevision: true } linea || Accion(linea.CodigoAccion) is not { } accion)
            return Resultado<Desenlace>.Fallo(YaResuelto());
        if (!await Repositorio.TomarTurnoAsync(Propietario, _reloj.Ahora, DuracionTurno, c)) return Resultado<Desenlace>.Fallo(Ocupado());
        try
        {
            var inicio = _reloj.Ahora;
            if (!await Repositorio.ResolverPreparadoAsync(idEjecucion, EstadoPreparado.Ejecutado, actor, inicio, c)) return Resultado<Desenlace>.Fallo(YaResuelto());
            var entrada = await Repositorio.EntradaAsync(linea.IdSociedad, accion, c);
            var cfg = entrada.Configuracion;
            var ctx = new ContextoAccion(Repositorio.Bd, linea.IdSociedad, actor, inicio, cfg, entrada.UltimoPeriodo, cfg.Horario.InicioPeriodo(inicio));
            ResultadoAccion resultado;
            string? rutaError = null;
            try { resultado = await accion.EjecutarAsync(ctx, null, linea.Preparado, c); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                rutaError = _registro?.Registrar(ex, $"Automatización «{accion.Nombre}», al ejecutar lo preparado", x => x with { Sociedad = linea.IdSociedad });
                resultado = ResultadoAccion.Fallido(FalloInesperado(accion.Nombre, rutaError));
            }
            var fin = _reloj.Ahora;
            if (!resultado.Correcto)
            {
                await Repositorio.Bd.EjecutarAsync(s => s.EjecutarAsync(
                    "UPDATE AutomatizacionesHistorial SET EstadoPreparado = ?, FechaResuelto = Null, OperadorResuelto = Null WHERE IdEjecucion = ?",
                    nameof(EstadoPreparado.Pendiente), idEjecucion), c);
                return Resultado<Desenlace>.Correcto(await FalloAsync(accion, entrada, cfg, actor, inicio, fin, resultado.Fallo!, rutaError, idEjecucion, c));
            }
            await RegistrarAsync(accion, linea.IdSociedad, cfg, new LineaHistorial(0, linea.IdSociedad, accion.Codigo, inicio, fin, actor.Nombre, ResultadoAutomatizacion.Hecho,
                resultado.Texto, resultado.Detalle, null, null, 1, null, null, null, null, null, idEjecucion, null), null, cfg.CorreoHecho, c);
            return Resultado<Desenlace>.Correcto(Desenlace.Hecho);
        }
        finally
        {
            await Repositorio.SoltarTurnoAsync(Propietario, CancellationToken.None);
        }
    }

    /// <summary>«Descartar» lo preparado: no se hace esta vez; el agente lo volverá a preparar cuando toque (en el siguiente periodo de su horario).</summary>
    public async Task<Resultado> DescartarPreparadoAsync(int idEjecucion, Actor actor, CancellationToken c = default)
    {
        if (await Repositorio.LineaAsync(idEjecucion, c) is not { EsperaRevision: true } linea || Accion(linea.CodigoAccion) is not { } accion)
            return Resultado.Fallo(YaResuelto());
        if (!await Repositorio.ResolverPreparadoAsync(idEjecucion, EstadoPreparado.Descartado, actor, _reloj.Ahora, c)) return Resultado.Fallo(YaResuelto());
        var entrada = await Repositorio.EntradaAsync(linea.IdSociedad, accion, c);
        await Repositorio.AnotarAsync(linea.IdSociedad, accion.Codigo, entrada.Configuracion, _reloj.Ahora, "Descartado", $"Descartado por {actor.Nombre}", null, c);
        return Resultado.Correcto();
    }

    private static Error YaResuelto() => new("Automatizaciones.YaResuelto", "Esto ya no está esperando tu revisión.", null,
        "Otro operador (o tú en otra ventana) lo ha ejecutado o descartado ya.", "Pulsa «Actualizar» para ver el historial como está ahora.");
}
