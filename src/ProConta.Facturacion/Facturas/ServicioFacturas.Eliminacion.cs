using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Facturacion.Programadas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Ficheros;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Facturas;

/// <summary>Programada cuya última facturación se quiere deshacer: lo que pasará con su factura o por qué no se puede.</summary>
public sealed record ExamenProgramada(int IdFacturaProgramada, string Rotulo, ExamenFactura? Factura, string? Impide);

/// <summary>
/// «Eliminar factura…» y «Deshacer última facturación…» (propietario 2027-01-01 10:42 y 10:47). Una validada se elimina con su asiento si es la
/// última de su serie, no se ha enviado a VeriFactu y su asiento no es de un trimestre cerrado; si no, se anula con una rectificativa que se valida
/// en el momento. En los dos casos, si la generó una programada y es su última, la programada retrocede.
/// </summary>
public sealed partial class ServicioFacturas
{
    /// <summary>
    /// Qué pasará con cada factura, sin cambiar nada y en el orden en que hay que hacerlo: de la última a la primera de cada serie por su número (no
    /// por IdFactura, que no sigue el orden de numeración), contando con que las anteriores de la lista que se pueden eliminar ya no están.
    /// Con <paramref name="deshacer"/>, una ya rectificada solo hace retroceder su programada.
    /// </summary>
    public async Task<IReadOnlyList<ExamenFactura>> ExaminarEliminarAsync(IReadOnlyCollection<int> ids, bool deshacer = false)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var facturas = new List<FacturaVenta>();
        foreach (var id in ids.Distinct())
            if (await ObtenerAsync(id) is { } f) facturas.Add(f);
        var series = new Dictionary<int, NumerosDeSerie?>();
        foreach (var id in facturas.Where(f => f.NumeroFactura is not null).Select(f => f.IdSerie).Distinct())
            series[id] = await _bd.EjecutarAsync(s => NumerosDeSerie.LeerAsync(s, id));

        var examenes = new List<ExamenFactura>();
        foreach (var f in facturas.OrderBy(f => f.NumeroFactura is null ? 0 : 1).ThenBy(f => f.IdSerie)
                     .ThenByDescending(f => f.NumeroFactura is null ? f.IdFactura : series[f.IdSerie]?.Correlativo(f.IdFactura) ?? 0))
        {
            var serie = f.NumeroFactura is null ? null : series[f.IdSerie];
            var e = await ExaminarAsync(f, serie, deshacer);
            if (e.Destino == DestinoFactura.Eliminar) serie!.Quitar(f.IdFactura);
            examenes.Add(e);
        }
        return examenes;
    }

    /// <summary>La última factura generada por cada programada y qué pasará con ella, en el orden en que hay que deshacerlas.</summary>
    public async Task<IReadOnlyList<ExamenProgramada>> ExaminarUltimasProgramadasAsync(IReadOnlyCollection<int> idsProgramadas)
    {
        ArgumentNullException.ThrowIfNull(idsProgramadas);
        var impedidas = new List<ExamenProgramada>();
        var ultimas = new Dictionary<int, (int Id, string Rotulo)>();
        foreach (var id in idsProgramadas.Distinct())
        {
            var (rotulo, idFactura, impide) = await _bd.EjecutarAsync(s => UltimaFacturaAsync(s, id));
            if (idFactura is int f) ultimas[f] = (id, rotulo);
            else impedidas.Add(new ExamenProgramada(id, rotulo, null, impide));
        }
        var examenes = await ExaminarEliminarAsync(ultimas.Keys, deshacer: true);
        return [.. examenes.Select(e => new ExamenProgramada(ultimas[e.Factura.IdFactura].Id, ultimas[e.Factura.IdFactura].Rotulo, e, null)), .. impedidas];
    }

    private static async Task<(string Rotulo, int? IdFactura, string? Impide)> UltimaFacturaAsync(ISesionDatos s, int idProgramada)
    {
        var rotulo = FacturaProgramada.RotuloDe(idProgramada);
        if (await RepositorioProgramadas.CargarAsync(s, idProgramada) is not { } p) return (rotulo, null, "ya no existe: otro operador la ha borrado");
        var ultima = await s.ConsultarPrimeroAsync(
            "SELECT TOP 1 IdFactura, FechaProgramadaOrigen FROM Facturas WHERE IdFacturaProgramada = ? AND FechaProgramadaOrigen IS NOT NULL ORDER BY FechaProgramadaOrigen DESC, IdFactura DESC",
            r => Tuple.Create(r.Entero("IdFactura"), r.Fecha("FechaProgramadaOrigen").Date), idProgramada);
        if (ultima is null) return (rotulo, null, "no ha generado ninguna factura que siga existiendo");
        if (!p.EsUltimaGeneracion(ultima.Item2, ultima.Item2))
            return (rotulo, null, $"después de su última factura, la del vencimiento del {ultima.Item2:dd/MM/yyyy}, contó otro vencimiento cuya factura ya no existe; ponle la fecha buena con «Cambiar la próxima emisión…»");
        return (rotulo, ultima.Item1, null);
    }

    private async Task<ExamenFactura> ExaminarAsync(FacturaVenta f, NumerosDeSerie? serie, bool deshacer)
    {
        ExamenFactura Con(DestinoFactura destino, string explicacion, IReadOnlyList<string>? enlaces = null) => new(f, destino, explicacion, enlaces ?? []);

        if (f.EsBorrador)
            return f.NumeroFactura is not null
                ? Con(DestinoFactura.Nada, "es un borrador que ya tiene número, y borrarlo dejaría un hueco en la serie; valídala otra vez y después rectifícala")
                : Con(DestinoFactura.EliminarBorrador, f.EsRectificativa ? $"es un borrador: se elimina y la factura {f.NumeroFacturaRectificada} vuelve a «Validada»" : "es un borrador: se elimina");
        switch (f.Estado)
        {
            case EstadoFactura.PendienteValidar:
                return Con(DestinoFactura.Nada, "está pendiente de que la AEAT la acepte; usa «Volver a borrador…» o espera a que quede validada");
            case EstadoFactura.RectificacionPendiente:
                return Con(DestinoFactura.Nada, "tiene una rectificativa en borrador; valídala o elimínala antes");
            case EstadoFactura.Rectificada:
                return deshacer ? Con(DestinoFactura.SoloProgramada, "ya está rectificada: solo retrocede la programada")
                    : Con(DestinoFactura.Nada, "ya está anulada con su rectificativa");
        }

        var impide = await ImpideEliminarAsync(f, serie);
        if (impide.Count == 0)
        {
            var (idAsiento, _) = await _contabilizador.ComprobarEliminarAsync(f);
            var texto = $"es la última de su serie: se elimina{(idAsiento is int a ? $" con su asiento {a}" : "")} y su número queda libre para la siguiente";
            if (f.EsRectificativa) texto += $". La factura {f.NumeroFacturaRectificada} vuelve a «Validada»";
            return Con(DestinoFactura.Eliminar, texto, await _bd.EjecutarAsync(s => EnlacesFacturaVenta.LeerAsync(s, f.IdFactura)));
        }
        var motivos = string.Join("; ", impide);
        return f.EsRectificativa ? Con(DestinoFactura.Nada, $"no se puede eliminar porque {motivos}, y una rectificativa no se rectifica")
            : Con(DestinoFactura.Rectificar, $"no se puede eliminar porque {motivos}");
    }

    /// <summary>Lo que impide eliminar una validada: hueco en la serie, VeriFactu, trimestre o ejercicio cerrado y comisión compensada.</summary>
    private async Task<IReadOnlyList<string>> ImpideEliminarAsync(FacturaVenta f, NumerosDeSerie? serie)
    {
        var r = new List<string>();
        if (serie?.Correlativo(f.IdFactura) is null) r.Add("su número no sigue el formato de su serie y no sé si dejaría un hueco");
        else if (serie.Posterior(f.IdFactura) is { } posterior) r.Add($"dejaría un hueco en la serie, que ya va por la {posterior}");
        if (await _bd.EjecutarAsync(s => RepositorioFacturas.TieneEnvioVeriFactuAsync(s, f.IdFactura))) r.Add("se ha enviado a VeriFactu");
        if ((await _contabilizador.ComprobarEliminarAsync(f)).Impide is { } asiento) r.Add(asiento);
        else if (await _sociedades.ObtenerEjercicioAsync(f.IdSociedadEjercicio) is not { } ejercicio || !(await _sociedades.ComprobarEjercicioAbiertoAsync(ejercicio.Contexto)).EsCorrecto)
            r.Add("su ejercicio está cerrado");
        if (await _bd.EjecutarAsync(s => EnlacesFacturaVenta.ComisionCompensadaAsync(s, f.IdFactura)))
            r.Add("tiene compensada la comisión de la plataforma, con su propio asiento (si quieres eliminarla, deshaz antes la compensación)");
        return r;
    }

    /// <summary>
    /// Elimina una factura validada con su asiento y deja libre su número. En la misma transacción la desenlaza de cobros, remesas y envíos, su
    /// original vuelve a Validada si es una rectificativa, y su programada retrocede si es la última que generó. Vuelve a comprobar todo lo que lo impide.
    /// </summary>
    public async Task<Resultado<FacturaEliminada>> EliminarValidadaAsync(int idFactura, int versionLeida, Actor actor)
    {
        static Resultado<FacturaEliminada> Fallo(string codigo, string mensaje, string registro, string? causa, string accion) =>
            Resultado<FacturaEliminada>.Fallo(new Error(codigo, mensaje, registro, causa, accion));

        var registro = FacturaVenta.RotuloBorrador(idFactura);
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar) || !await _autorizador.PuedeAsync(Acciones.FacturasRectificar)) return SinPermiso<FacturaEliminada>("eliminar facturas validadas", registro);
        try
        {
            if (await ObtenerAsync(idFactura) is not { } f) return Fallo("Facturas.NoExiste", "La factura ya no existe.", registro, "Otro operador la ha borrado.", "Actualiza el listado.");
            if (f.Version != versionLeida) return Fallo("Facturas.Conflicto", "Otro operador ha cambiado esta factura después de leerla.", f.Rotulo, "Lo que ves no es lo último guardado.", "Actualiza el listado y repite la operación.");
            var examen = await ExaminarAsync(f, await _bd.EjecutarAsync(s => NumerosDeSerie.LeerAsync(s, f.IdSerie)), deshacer: false);
            if (examen.Destino != DestinoFactura.Eliminar)
                return Fallo("Facturas.NoEliminable", $"No he eliminado la factura {f.Rotulo}.", f.Rotulo, $"La factura {examen.Explicacion}.", "Actualiza el listado y vuelve a intentarlo: te propondrá lo que se puede hacer con ella.");

            var documentos = await PdfPropiosAsync(f);
            var avisos = new List<string>();
            GeneracionDeshecha? programada = null;
            var r = await _contabilizador.EliminarAsync(f, actor, async s =>
            {
                avisos.Clear();
                var ahora = _reloj.Ahora;
                var actual = await RepositorioFacturas.CargarAsync(s, idFactura);
                var numeros = await NumerosDeSerie.LeerAsync(s, f.IdSerie);
                if (actual is not { Estado: EstadoFactura.Validada } || numeros?.Correlativo(idFactura) is not int correlativo || numeros.Posterior(idFactura) is not null ||
                    await RepositorioFacturas.TieneEnvioVeriFactuAsync(s, idFactura) || !await RepositorioFacturas.LiberarNumeroAsync(s, numeros.Serie, correlativo))
                    throw new ConflictoConcurrenciaException(new Error("Facturas.Conflicto", "Otro operador ha cambiado la factura o ha numerado otra de su serie mientras la eliminabas.", f.Rotulo,
                        null, "Actualiza el listado y vuelve a intentarlo."));
                if (actual.IdFacturaRectificada is int idOriginal) await RecuperarOriginalAsync(s, idOriginal, f.Rotulo, actor, ahora, avisos);
                programada = await RepositorioProgramadas.DeshacerGeneracionAsync(s, idFactura, $"se elimina la factura {f.Rotulo}", actor.Nombre, ahora);
                await EnlacesFacturaVenta.QuitarAsync(s, idFactura, actor.Nombre, ahora);
                await RepositorioFacturas.BorrarAsync(s, idFactura);
            });
            if (!r.EsCorrecto) return Resultado<FacturaEliminada>.Fallo(r.Errores);
            if (await BorrarPdfAsync(documentos, actor) is { } aviso) avisos.Add(aviso);
            return Resultado<FacturaEliminada>.Correcto(new FacturaEliminada(f.Rotulo, programada, avisos));
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<FacturaEliminada>.Fallo(ex.Error);
        }
    }

    /// <summary>La factura que anulaba la rectificativa que se elimina vuelve a Validada.</summary>
    private static async Task RecuperarOriginalAsync(ISesionDatos s, int idOriginal, string rectificativa, Actor actor, DateTime ahora, List<string> avisos)
    {
        if (await RepositorioFacturas.CargarAsync(s, idOriginal) is not { } original) return;
        original.Anotar(ahora, actor.Nombre, $"Se elimina su rectificativa {rectificativa}; vuelve a Validada");
        if (!await RepositorioFacturas.CambiarEstadoAsync(s, idOriginal, EstadoFactura.Rectificada, EstadoFactura.Validada, original.Historial))
            throw new ConflictoConcurrenciaException(new Error("Facturas.Conflicto", "Otro operador ha cambiado la factura original mientras eliminabas su rectificativa.", original.Rotulo, null, "Actualiza el listado y comprueba su estado."));
        // Al anularla se deshizo su facturación programada: la programada puede haberla emitido otra vez.
        if (original.IdFacturaProgramada is int p && await s.EscalarAsync("SELECT FechaProgramadaOrigen FROM Facturas WHERE IdFactura = ?", idOriginal) is not DateTime)
            avisos.Add($"La factura {original.Rotulo} vuelve a estar validada, pero al rectificarla la programada {FacturaProgramada.RotuloDe(p)} volvió a tener pendiente ese vencimiento: comprueba que no se facture dos veces.");
    }

    /// <summary>
    /// Anula la factura con una rectificativa completa que se valida en el momento (propietario 2027-01-01 10:47, Q1) y hace retroceder su programada
    /// si es la última que generó. Si la rectificativa no se puede validar, se elimina su borrador y todo queda como estaba. Si la AEAT aún no la
    /// ha aceptado, la factura sigue «Rectificación pendiente» y la programada no cambia todavía.
    /// </summary>
    public async Task<Resultado<FacturaAnulada>> AnularConRectificativaAsync(int idFactura, string motivo, string? tipo, ContextoSociedadEjercicio trabajo, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasValidar)) return SinPermiso<FacturaAnulada>("validar la rectificativa", FacturaVenta.RotuloBorrador(idFactura));
        var creada = await CrearRectificativaAsync(idFactura, motivo, trabajo, actor, tipo);
        if (!creada.EsCorrecto) return Resultado<FacturaAnulada>.Fallo(creada.Errores);
        var original = creada.Valor.NumeroFacturaRectificada ?? FacturaVenta.RotuloBorrador(idFactura);
        var v = await ValidarAsync(creada.Valor.IdFactura, creada.Valor.Version, actor, aceptarAvisos: true, trabajo);
        if (v.Factura is not { } rectificativa)
        {
            var causa = string.Join(" ", v.Incidencias.Where(i => !i.EsAviso).Select(i => i.Mensaje));
            var quitado = await EliminarBorradorAsync(creada.Valor.IdFactura, creada.Valor.Version, actor);
            return Resultado<FacturaAnulada>.Fallo([new Error("Facturas.RectificativaNoValidada", $"No he rectificado la factura {original}: su rectificativa no se puede validar.", original, causa,
                quitado.EsCorrecto ? "No ha cambiado nada. Corrige lo que se indica y vuelve a intentarlo." : $"Ha quedado en borrador ({creada.Valor.Rotulo}): corrígela y valídala, o elimínala."), .. quitado.EsCorrecto ? [] : quitado.Errores]);
        }
        if (v.PendienteAeat)
            return Resultado<FacturaAnulada>.Correcto(new FacturaAnulada(original, rectificativa, null,
                $"{v.MotivoPendiente} La programada que la generó, si la tiene, no retrocede hasta entonces: cuando la AEAT la acepte, usa «Deshacer última facturación…» en la programada."));
        var aviso = v.Contabilizada ? null : $"La rectificativa {rectificativa.Rotulo} está validada, pero sin asiento: {string.Join(" ", v.ErrorContabilizacion!.Select(e => e.Mensaje))} Contabilízala desde Facturas.";
        var programada = await DeshacerProgramadaDeRectificadaAsync(idFactura, actor);
        if (!programada.EsCorrecto) aviso = $"{aviso} La programada no ha retrocedido: {programada.Error!.TextoOperador()}".Trim();
        return Resultado<FacturaAnulada>.Correcto(new FacturaAnulada(original, rectificativa, programada.EsCorrecto ? programada.Valor : null, aviso));
    }

    /// <summary>
    /// Hace retroceder la programada de una factura ya rectificada si es la última que generó. La factura sigue contando como suya, pero suelta el
    /// vencimiento, que así se puede volver a generar. Valor null si la factura no viene de una programada o ya lo había soltado.
    /// </summary>
    public async Task<Resultado<GeneracionDeshecha?>> DeshacerProgramadaDeRectificadaAsync(int idFactura, Actor actor)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<GeneracionDeshecha?>("cambiar facturas programadas", FacturaVenta.RotuloBorrador(idFactura));
        try
        {
            return await _bd.EnTransaccionAsync(async s =>
            {
                var f = await RepositorioFacturas.CargarAsync(s, idFactura);
                if (f is not { Estado: EstadoFactura.Rectificada })
                    return Resultado<GeneracionDeshecha?>.Fallo(new Error("Facturas.NoRectificada", "La factura no está rectificada.", f?.Rotulo ?? FacturaVenta.RotuloBorrador(idFactura),
                        "Otro operador la ha cambiado.", "Actualiza el listado y vuelve a intentarlo."));
                var hecha = await RepositorioProgramadas.DeshacerGeneracionAsync(s, idFactura, $"se ha rectificado la factura {f.Rotulo}", actor.Nombre, _reloj.Ahora);
                if (hecha is { Retrocede: true }) await s.EjecutarAsync("UPDATE Facturas SET FechaProgramadaOrigen = NULL WHERE IdFactura = ?", idFactura);
                return Resultado<GeneracionDeshecha?>.Correcto(hecha);
            });
        }
        catch (ExcepcionDatos ex)
        {
            return Resultado<GeneracionDeshecha?>.Fallo(ex.Error);
        }
    }

    // ---------- PDF de la eliminada ----------

    /// <summary>
    /// Documentos del gestor con el PDF de la factura, que se irán con ella. Ninguno si se envió al cliente: el PDF se queda como constancia de lo enviado.
    /// </summary>
    private Task<IReadOnlyList<int>> PdfPropiosAsync(FacturaVenta f) => _bd.EjecutarAsync<IReadOnlyList<int>>(async s =>
        await EnlacesFacturaVenta.EnviosAsync(s, f.IdFactura) is not null ? []
            : await s.ConsultarAsync("SELECT DISTINCT d.IdDocumento FROM Documentos AS d INNER JOIN DocumentosVinculos AS v ON d.IdDocumento = v.IdDocumento " +
                "WHERE v.TipoEntidad = ? AND v.IdEntidad = ? AND d.Tipo = ?", r => r.Entero("IdDocumento"), TiposEntidad.FacturaVenta, f.IdFactura, "FACTURA_VENTA"));

    /// <summary>Con la factura ya eliminada, manda su PDF a la papelera de Windows; devuelve el aviso si no se puede.</summary>
    private async Task<string?> BorrarPdfAsync(IReadOnlyList<int> ids, Actor actor)
    {
        if (ids.Count == 0) return null;
        try
        {
            var documentos = new ServicioDocumentos(_bd, actor.Nombre, _reloj);
            var propios = new List<int>();
            foreach (var id in ids)
                // En la copia de pruebas, los PDF de la carpeta de producción no se tocan.
                if (!(await documentos.VersionesAsync(id)).Any(v => EntornoFicheros.Protegida(v.RutaCompleta))) propios.Add(id);
            var r = await documentos.EliminarAsync(propios, quitarVinculos: true);
            return r.EsCorrecto ? null : "La factura está eliminada, pero su PDF sigue en Documentos: " + r.Error!.Mensaje;
        }
        catch (ExcepcionDatos ex)
        {
            return "La factura está eliminada, pero su PDF sigue en Documentos: " + ex.Error.Mensaje;
        }
    }
}
