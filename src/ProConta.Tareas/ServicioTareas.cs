using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Tareas;

/// <summary>
/// Tareas y recordatorios de una sociedad sobre Access (tabla Tareas). Marcar como hecha una periódica crea la siguiente en la misma transacción.
/// Cada cambio comprueba la versión leída, para no pisar lo que haya hecho otro operador.
/// </summary>
public sealed class ServicioTareas(IBaseDatos bd, string operador, IReloj? reloj = null)
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    public DateTime Hoy => _reloj.Ahora.Date;

    private const string Columnas =
        "SELECT t.*, a.Nombre AS NombreActivo, p.Nombre AS NombreTercero, ac.Nombre AS NombreActivoContrato, d.Titulo AS TituloDocumento " +
        "FROM ((((Tareas AS t LEFT JOIN Activos AS a ON t.IdActivo = a.IdActivo) LEFT JOIN Terceros AS p ON t.IdTercero = p.IdTercero) " +
        "LEFT JOIN ContratosAlquiler AS c ON t.IdContratoAlquiler = c.IdContratoAlquiler) LEFT JOIN Activos AS ac ON c.IdActivo = ac.IdActivo) " +
        "LEFT JOIN Documentos AS d ON t.IdDocumento = d.IdDocumento ";

    // ---------- lectura ----------

    /// <summary>Todas las tareas de la sociedad, pendientes y hechas.</summary>
    public Task<IReadOnlyList<Tarea>> ListarAsync(string idSociedad) => bd.EjecutarAsync(s => LeerAsync(s, "t.IdSociedad = ?", idSociedad));

    /// <summary>Las vinculadas a un registro (el apartado «Tareas» de su ficha).</summary>
    public Task<IReadOnlyList<Tarea>> DeAsync(string idSociedad, TipoVinculoTarea tipo, int id) =>
        bd.EjecutarAsync(s => LeerAsync(s, $"t.IdSociedad = ? AND t.{Columna(tipo)} = ?", idSociedad, id));

    /// <summary>Las que salen en la agenda de Inicio: vencidas sin hacer y las que están en su antelación de aviso, por vencimiento.</summary>
    public async Task<IReadOnlyList<Tarea>> AgendaAsync(string idSociedad, DateTime? hoy = null)
    {
        var dia = hoy ?? Hoy;
        var pendientes = await bd.EjecutarAsync(s => LeerAsync(s, "t.IdSociedad = ? AND t.FechaHecha IS NULL", idSociedad));
        return [.. pendientes.Where(t => t.EnAgenda(dia))];
    }

    public Task<Tarea?> LeerAsync(int id) => bd.EjecutarAsync(async s => (await LeerAsync(s, "t.IdTarea = ?", id)).FirstOrDefault());

    /// <summary>Activos que se pueden vincular: los de la sociedad en uso y el que ya tiene la tarea aunque esté de baja.</summary>
    public Task<IReadOnlyList<ElementoVinculo>> ActivosAsync(string idSociedad, int? incluir = null) => bd.EjecutarAsync<IReadOnlyList<ElementoVinculo>>(async s =>
        (await s.ConsultarAsync("SELECT IdActivo, Nombre, FechaBaja FROM Activos WHERE IdSociedad = ? ORDER BY Nombre",
            f => (E: new ElementoVinculo(f.Entero("IdActivo"), (f.Texto("Nombre") ?? "").Trim()), Baja: f.FechaNula("FechaBaja") is not null), idSociedad))
        .Where(x => !x.Baja || x.E.Id == incluir).Select(x => x.E).ToList());

    /// <summary>Contratos de alquiler de la sociedad, con su primer arrendatario y su activo.</summary>
    public Task<IReadOnlyList<ElementoVinculo>> ContratosAsync(string idSociedad) => bd.EjecutarAsync<IReadOnlyList<ElementoVinculo>>(async s =>
    {
        var arrendatarios = await ArrendatariosAsync(s);
        return (await s.ConsultarAsync("SELECT c.IdContratoAlquiler, a.Nombre FROM ContratosAlquiler AS c LEFT JOIN Activos AS a ON c.IdActivo = a.IdActivo WHERE c.IdSociedad = ?",
                f => (Id: f.Entero("IdContratoAlquiler"), Activo: f.Texto("Nombre")), idSociedad))
            .Select(c => new ElementoVinculo(c.Id, NombreContrato(c.Id, arrendatarios.GetValueOrDefault(c.Id), c.Activo)))
            .OrderBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    // ---------- cambios ----------

    /// <summary>
    /// Da de alta o modifica una tarea. Si cambia el vencimiento, la cadencia pasa a contar desde el nuevo; si no, conserva el que le tocaba aunque
    /// esté aplazada.
    /// </summary>
    public async Task<Resultado<CambioTareas>> GuardarAsync(Tarea t)
    {
        t = t with { Titulo = t.Titulo.Trim(), Notas = string.IsNullOrWhiteSpace(t.Notas) ? null : t.Notas.Trim(), Vencimiento = t.Vencimiento.Date };
        var registro = t.Id == 0 ? "Tarea nueva" : $"Tarea «{t.Titulo}»";
        var errores = Validar(t, registro);
        if (errores.Count > 0) return Resultado<CambioTareas>.Fallo([.. errores]);
        return await HacerAsync(registro, async s =>
        {
            if (t.Id == 0)
                return new CambioTareas([], [await InsertarAsync(s, t with { VencimientoOriginal = t.Vencimiento, DiaCadencia = t.Vencimiento.Day })]);
            var antes = await ExigirAsync(s, t.Id, t.Version);
            await ActualizarAsync(s, antes.Vencimiento.Date == t.Vencimiento
                ? t with { VencimientoOriginal = antes.VencimientoOriginal, DiaCadencia = antes.DiaCadencia, FechaHecha = antes.FechaHecha }
                : t with { VencimientoOriginal = t.Vencimiento, DiaCadencia = t.Vencimiento.Day, FechaHecha = antes.FechaHecha });
            return new CambioTareas([antes], []);
        });
    }

    /// <summary>Marca como hechas hoy las pendientes; cada periódica crea la siguiente con la misma antelación, notas y vínculo, sin el documento.</summary>
    public Task<Resultado<CambioTareas>> HechasAsync(IReadOnlyList<Tarea> tareas) => HacerAsync("Marcar tareas como hechas", async s =>
    {
        var (antes, creadas) = (new List<Tarea>(), new List<Tarea>());
        foreach (var leida in tareas.Where(t => t.FechaHecha is null))
        {
            var t = await ExigirAsync(s, leida.Id, leida.Version);
            await ActualizarAsync(s, t with { FechaHecha = Hoy });
            antes.Add(t);
            if (!t.SeRepite) continue;
            var v = ReglasTareas.Siguiente(t, Hoy);
            creadas.Add(await InsertarAsync(s, t with { Vencimiento = v, VencimientoOriginal = v, IdDocumento = null, TituloDocumento = null, IdTareaAnterior = t.Id }));
        }
        return new CambioTareas(antes, creadas);
    });

    /// <summary>
    /// Vuelve a dejar pendientes tareas hechas. Si al hacerla se creó la siguiente y nadie la ha tocado, se quita: se volverá a crear al hacerla otra vez.
    /// </summary>
    public Task<Resultado<CambioTareas>> PendientesAsync(IReadOnlyList<Tarea> tareas) => HacerAsync("Volver tareas a pendientes", async s =>
    {
        var antes = new List<Tarea>();
        foreach (var leida in tareas.Where(t => t.FechaHecha is not null))
        {
            var t = await ExigirAsync(s, leida.Id, leida.Version);
            await ActualizarAsync(s, t with { FechaHecha = null });
            antes.Add(t);
            foreach (var siguiente in await LeerAsync(s, "t.IdTareaAnterior = ? AND t.FechaHecha IS NULL AND t.Version = 0", t.Id))
            {
                await BorrarAsync(s, siguiente);
                antes.Add(siguiente);
            }
        }
        return new CambioTareas(antes, []);
    });

    /// <summary>Mueve el vencimiento de las pendientes. La cadencia de las periódicas no cambia.</summary>
    public Task<Resultado<CambioTareas>> AplazarAsync(IReadOnlyList<Tarea> tareas, Func<Tarea, DateTime> nueva) => HacerAsync("Aplazar tareas", async s =>
    {
        var antes = new List<Tarea>();
        foreach (var leida in tareas.Where(t => t.FechaHecha is null))
        {
            var t = await ExigirAsync(s, leida.Id, leida.Version);
            await ActualizarAsync(s, t with { Vencimiento = nueva(t).Date });
            antes.Add(t);
        }
        return new CambioTareas(antes, []);
    });

    /// <summary>Elimina tareas. El documento vinculado se queda en el gestor documental.</summary>
    public Task<Resultado<CambioTareas>> EliminarAsync(IReadOnlyList<Tarea> tareas) => HacerAsync("Eliminar tareas", async s =>
    {
        var antes = new List<Tarea>();
        foreach (var leida in tareas)
        {
            var t = await ExigirAsync(s, leida.Id, leida.Version);
            await BorrarAsync(s, t);
            antes.Add(t);
        }
        return new CambioTareas(antes, []);
    });

    /// <summary>
    /// Deshace la última operación: quita las que creó y deja las demás como estaban (una eliminada vuelve con otro Id). Si otro operador ha tocado alguna
    /// después, no deshace nada.
    /// </summary>
    public Task<Resultado<CambioTareas>> DeshacerAsync(CambioTareas cambio) => HacerAsync("Deshacer el último cambio de tareas", async s =>
    {
        foreach (var c in cambio.Creadas) await BorrarAsync(s, await ExigirAsync(s, c.Id, c.Version));
        foreach (var a in cambio.Antes)
        {
            if (await ExisteAsync(s, a.Id))
            {
                await ExigirAsync(s, a.Id, a.Version + 1);
                await ActualizarAsync(s, a);
            }
            else await InsertarAsync(s, a with { IdTareaAnterior = a.IdTareaAnterior is int x && await ExisteAsync(s, x) ? x : null });
        }
        return new CambioTareas([], []);
    });

    // ---------- interno ----------

    private static List<Error> Validar(Tarea t, string registro)
    {
        var e = new List<Error>();
        if (t.Titulo.Length == 0)
            e.Add(new Error("Tareas.SinTitulo", "Falta decir qué hay que hacer.", registro, "El campo «Tarea» está vacío.", "Escríbelo: es lo que saldrá en la lista y en Inicio."));
        if (t.Titulo.Length > ReglasTareas.MaximoTitulo)
            e.Add(new Error("Tareas.TituloLargo", $"La tarea tiene {t.Titulo.Length} caracteres y caben {ReglasTareas.MaximoTitulo}.", registro, null, "Acórtala y pasa el detalle a las notas."));
        if (t.Vencimiento.Year is < 2000 or > 2199)
            e.Add(new Error("Tareas.SinVencimiento", "Falta la fecha de vencimiento o no es una fecha válida.", registro, "Sin ella no se puede avisar.", "Escribe la fecha en «Vence el»."));
        if (t.DiasAviso is < 0 or > ReglasTareas.MaximoDiasAviso)
            e.Add(new Error("Tareas.Aviso", "Los días de aviso no son válidos.", registro, null, $"Escribe un número entre 0 (avisa el mismo día) y {ReglasTareas.MaximoDiasAviso}."));
        if (t.CadaMeses is < 1 or > ReglasTareas.MaximoMeses)
            e.Add(new Error("Tareas.Repeticion", "El número de meses de la repetición no es válido.", registro, null, $"Escribe un número entre 1 y {ReglasTareas.MaximoMeses}, o elige «No se repite»."));
        return e;
    }

    private async Task<Resultado<CambioTareas>> HacerAsync(string registro, Func<ISesionDatos, Task<CambioTareas>> cambio)
    {
        try { return Resultado<CambioTareas>.Correcto(await bd.EnTransaccionAsync(cambio)); }
        catch (TareaCambiadaException)
        {
            return Resultado<CambioTareas>.Fallo(new Error("Tareas.Cambiada", "No he cambiado nada: alguna de las tareas ya no está como la estabas viendo.", registro,
                "Otro operador, u otra pantalla abierta, la ha cambiado o eliminado después de leerla.", "Pulsa Actualizar (F5) para ver cómo está ahora y repítelo si hace falta."));
        }
        catch (ExcepcionDatos ex) { return Resultado<CambioTareas>.Fallo(ex.Error); }
    }

    private sealed class TareaCambiadaException : Exception;

    private static async Task<Tarea> ExigirAsync(ISesionDatos s, int id, int version) =>
        (await LeerAsync(s, "t.IdTarea = ? AND t.Version = ?", id, version)).FirstOrDefault() ?? throw new TareaCambiadaException();

    private static async Task<bool> ExisteAsync(ISesionDatos s, int id) => await s.EscalarAsync("SELECT IdTarea FROM Tareas WHERE IdTarea = ?", id) is not (null or DBNull);

    private static string Columna(TipoVinculoTarea tipo) => tipo switch
    {
        TipoVinculoTarea.Activo => "IdActivo",
        TipoVinculoTarea.Tercero => "IdTercero",
        TipoVinculoTarea.Contrato => "IdContratoAlquiler",
        _ => throw new ArgumentOutOfRangeException(nameof(tipo)),
    };

    private static object? Id(Tarea t, TipoVinculoTarea tipo) => t.Vinculo is { } v && v.Tipo == tipo ? v.Id : null;

    private string Operador => operador.Length > 30 ? operador[..30] : operador;

    private async Task<Tarea> InsertarAsync(ISesionDatos s, Tarea t)
    {
        await s.EjecutarAsync("INSERT INTO Tareas (IdSociedad, Titulo, Notas, Vencimiento, VencimientoOriginal, DiaCadencia, DiasAviso, CadaMeses, IdActivo, IdTercero, IdContratoAlquiler, " +
                              "IdDocumento, FechaHecha, IdTareaAnterior, FechaAlta, OperadorAlta, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0)",
            t.IdSociedad, t.Titulo, t.Notas, t.Vencimiento.Date, t.VencimientoOriginal.Date, (short)t.DiaCadencia, t.DiasAviso, t.CadaMeses, Id(t, TipoVinculoTarea.Activo),
            Id(t, TipoVinculoTarea.Tercero), Id(t, TipoVinculoTarea.Contrato), t.IdDocumento, t.FechaHecha, t.IdTareaAnterior, _reloj.Ahora, Operador);
        return t with { Id = await s.UltimoIdAsync(), Version = 0 };
    }

    private Task ActualizarAsync(ISesionDatos s, Tarea t) =>
        s.EjecutarAsync("UPDATE Tareas SET Titulo = ?, Notas = ?, Vencimiento = ?, VencimientoOriginal = ?, DiaCadencia = ?, DiasAviso = ?, CadaMeses = ?, IdActivo = ?, IdTercero = ?, " +
                        "IdContratoAlquiler = ?, IdDocumento = ?, FechaHecha = ?, FechaModificacion = ?, OperadorModificacion = ?, Version = Version + 1 WHERE IdTarea = ?",
            t.Titulo, t.Notas, t.Vencimiento.Date, t.VencimientoOriginal.Date, (short)t.DiaCadencia, t.DiasAviso, t.CadaMeses, Id(t, TipoVinculoTarea.Activo),
            Id(t, TipoVinculoTarea.Tercero), Id(t, TipoVinculoTarea.Contrato), t.IdDocumento, t.FechaHecha, _reloj.Ahora, Operador, t.Id);

    private static async Task BorrarAsync(ISesionDatos s, Tarea t)
    {
        await s.EjecutarAsync("UPDATE Tareas SET IdTareaAnterior = NULL WHERE IdTareaAnterior = ?", t.Id);
        await s.EjecutarAsync("DELETE FROM Tareas WHERE IdTarea = ?", t.Id);
    }

    private static async Task<IReadOnlyList<Tarea>> LeerAsync(ISesionDatos s, string filtro, params object?[] p)
    {
        var filas = await s.ConsultarAsync(Columnas + "WHERE " + filtro, f => (T: new Tarea
        {
            Id = f.Entero("IdTarea"), IdSociedad = (f.Texto("IdSociedad") ?? "").Trim(), Titulo = f.Texto("Titulo") ?? "", Notas = f.Texto("Notas"),
            Vencimiento = f.Fecha("Vencimiento"), VencimientoOriginal = f.Fecha("VencimientoOriginal"), DiaCadencia = f.Entero("DiaCadencia"), DiasAviso = f.Entero("DiasAviso"),
            CadaMeses = f.EnteroNulo("CadaMeses"), IdDocumento = f.EnteroNulo("IdDocumento"), TituloDocumento = f.Texto("TituloDocumento"), FechaHecha = f.FechaNula("FechaHecha"),
            IdTareaAnterior = f.EnteroNulo("IdTareaAnterior"), Version = f.Entero("Version"),
            Vinculo = f.EnteroNulo("IdActivo") is int a ? new VinculoTarea(TipoVinculoTarea.Activo, a, (f.Texto("NombreActivo") ?? "").Trim())
                : f.EnteroNulo("IdTercero") is int tercero ? new VinculoTarea(TipoVinculoTarea.Tercero, tercero, (f.Texto("NombreTercero") ?? "").Trim())
                : f.EnteroNulo("IdContratoAlquiler") is int c ? new VinculoTarea(TipoVinculoTarea.Contrato, c, "") : null,
        }, Activo: f.Texto("NombreActivoContrato")), p);
        var arrendatarios = filas.Any(x => x.T.Vinculo?.Tipo == TipoVinculoTarea.Contrato) ? await ArrendatariosAsync(s) : [];
        return ReglasTareas.Ordenar(filas.Select(x => x.T.Vinculo is { Tipo: TipoVinculoTarea.Contrato } v
            ? x.T with { Vinculo = v with { Nombre = NombreContrato(v.Id, arrendatarios.GetValueOrDefault(v.Id), x.Activo) } } : x.T));
    }

    /// <summary>El primer arrendatario de cada contrato.</summary>
    private static async Task<Dictionary<int, string>> ArrendatariosAsync(ISesionDatos s) =>
        (await s.ConsultarAsync("SELECT x.IdContratoAlquiler, t.Nombre FROM ContratosAlquilerPersonas AS x INNER JOIN Terceros AS t ON x.IdTercero = t.IdTercero " +
                                "WHERE x.Papel = 'ARRENDATARIO' ORDER BY x.IdContratoAlquiler, x.Orden",
            f => (Id: f.Entero("IdContratoAlquiler"), Nombre: (f.Texto("Nombre") ?? "").Trim())))
        .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Nombre);

    private static string NombreContrato(int id, string? arrendatario, string? activo) =>
        string.Join(" · ", new[] { $"C-{id:0000}", arrendatario, activo?.Trim() }.Where(x => !string.IsNullOrEmpty(x)));
}
