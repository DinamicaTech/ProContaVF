using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.RemesasSepa;

/// <summary>Recibo devuelto, para «Recibos devueltos».</summary>
/// <param name="CobradoN43">El banco lo cobró con la remesa (su línea N43 se explotó con él).</param>
/// <param name="ReintentadoEn">Remesa posterior en que se ha vuelto a girar la factura; null si no.</param>
public sealed record ReciboDevueltoSepa(int IdRecibo, int IdRemesa, string Remesa, string EstadoRemesa, int IdFactura, string Factura, string Cliente, int IdTercero,
    decimal Importe, int Intento, string Iban, string ReferenciaMandato, string Identificador, DateTime? FechaDevolucion, string? Motivo, string? Origen, string? Decision,
    bool CobradoN43, int? LineaN43Devolucion, string? ReintentadoEn)
{
    public MotivoDevolucionSepa? DatosMotivo => MotivosDevolucionSepa.Buscar(Motivo);
    public bool Reintentado => ReintentadoEn is not null;
    /// <summary>Aún hay que esperar la línea N43 de la devolución: el banco lo cobró (o aún no ha abonado la remesa) y no se ha conciliado.</summary>
    public bool FaltaN43 => LineaN43Devolucion is null && (CobradoN43 || EstadoRemesa != EstadosRemesaSepa.Cargada);
    public string TextoN43 => LineaN43Devolucion is int l ? $"Conciliada (línea {l})" : FaltaN43 ? "Pendiente" : "No hace falta: el banco no lo abonó";
    public string TextoDecision => ReintentadoEn is { } r ? $"Reintentado en {r}" : DecisionesDevolucionSepa.Texto(Decision);

    /// <summary>Último aviso al cliente (integraciones/whatsapp E4b): «WhatsApp 27/12/2026», «Correo 27/12/2026» o null si no se le ha avisado.</summary>
    public string? Aviso { get; init; }
}

/// <summary>Recibo de una remesa enviada que se puede marcar como devuelto («Marcar una devolución…»).</summary>
public sealed record ReciboParaDevolver(int IdRecibo, string Remesa, DateTime FechaCargo, string Factura, string Cliente, decimal Importe, string Identificador);

/// <summary>Devolución de un recibo: cuándo y con qué motivo.</summary>
public sealed record DevolucionRecibo(int IdRecibo, DateTime Fecha, string Motivo);

/// <summary>Una devolución del fichero del banco, con el recibo con que casa y qué se hará con ella.</summary>
public sealed record DevolucionFichero(DevolucionLeida Leida, int? IdRecibo, string? Factura, string? Cliente, string? Remesa, string Resultado, bool SeMarca);

/// <summary>Lo leído del fichero de devoluciones y cómo casa cada devolución con los recibos.</summary>
public sealed record AnalisisDevoluciones(FicheroDevolucionesLeido Fichero, IReadOnlyList<DevolucionFichero> Devoluciones)
{
    public IReadOnlyList<DevolucionFichero> AMarcar => Devoluciones.Where(d => d.SeMarca).ToList();
}

/// <summary>
/// Recibos devueltos (facturacion/remesas-sepa, maqueta aprobada 2026-12-11; propietario 2026-12-12). Una devolución se marca a mano
/// o con el fichero del banco, también con la remesa solo enviada (el N43 llega a principios del mes siguiente). Marcarla no hace
/// asientos: los hace la línea N43 de la devolución al conciliarla, y entonces sus recibos vienen ya elegidos. La factura devuelta se
/// puede volver a girar en la próxima remesa, salvo que se decida cobrarla por otra vía.
/// </summary>
public sealed partial class ServicioRemesasSepa
{
    private sealed record ReciboLeido(int Id, int IdRemesa, string Remesa, string EstadoRemesa, DateTime FechaCargo, int IdFactura, string Factura, string Cliente, int IdTercero,
        decimal Importe, int Intento, string Iban, string ReferenciaMandato, string Identificador, string Estado, int? LineaN43, DateTime? FechaDevolucion, string? Motivo,
        string? Origen, string? Decision, int? LineaN43Devolucion)
    {
        public string Texto => $"{Factura} · {Cliente} · {Euros(Importe)} (remesa {Remesa})";
    }

    /// <summary>Recibos de las remesas emitidas (no borradores) de la empresa, del más antiguo al más reciente.</summary>
    private static async Task<IReadOnlyList<ReciboLeido>> RecibosEmitidosAsync(ISesionDatos s, string idSociedad) =>
        await s.ConsultarAsync(
            "SELECT r.IdReciboSEPA, r.IdRemesaSEPA, r.IdFactura, r.Intento, r.Importe, r.Iban, r.ReferenciaMandato, r.IdentificadorRecibo, r.Estado, r.LineaN43, r.FechaDevolucion, " +
            "r.MotivoDevolucion, r.OrigenDevolucion, r.Decision, r.LineaN43Devolucion, m.Numero, m.Estado AS EstadoRemesa, m.FechaCargo, sf.Prefijo, f.NumeroFactura, f.RazonSocial, " +
            "f.Nombre, c.IdTercero FROM (((RecibosSEPA AS r INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA) LEFT JOIN Facturas AS f ON r.IdFactura = f.IdFactura) " +
            "LEFT JOIN SeriesFacturacion AS sf ON f.IdSerie = sf.IdSerie) LEFT JOIN Clientes AS c ON f.IdCliente = c.IdCliente WHERE m.IdSociedad = ? AND m.Estado <> ? " +
            "ORDER BY r.IdReciboSEPA",
            f => new ReciboLeido(f.Entero("IdReciboSEPA"), f.Entero("IdRemesaSEPA"), f.Texto("Numero") ?? "", f.Texto("EstadoRemesa") ?? "", f.Fecha("FechaCargo").Date,
                f.Entero("IdFactura"), NumeroFactura(f), Cliente(f), f.EnteroNulo("IdTercero") ?? 0, f.Decimal("Importe"), f.Entero("Intento"), f.Texto("Iban") ?? "",
                f.Texto("ReferenciaMandato") ?? "", f.Texto("IdentificadorRecibo") ?? "", f.Texto("Estado") ?? "", f.EnteroNulo("LineaN43"),
                f.EsNulo("FechaDevolucion") ? null : f.Fecha("FechaDevolucion").Date, f.Texto("MotivoDevolucion"), f.Texto("OrigenDevolucion"), f.Texto("Decision"),
                f.EnteroNulo("LineaN43Devolucion")),
            idSociedad, EstadosRemesaSepa.Borrador);

    /// <summary>Remesa posterior en que se ha vuelto a girar la factura del recibo; null si no.</summary>
    private static string? Reintentado(ReciboLeido r, IReadOnlyList<ReciboLeido> todos) =>
        todos.Where(x => x.IdFactura == r.IdFactura && x.Id > r.Id).Select(x => x.Remesa).FirstOrDefault();

    /// <summary>Recibos devueltos de la empresa, del más reciente al más antiguo.</summary>
    public Task<IReadOnlyList<ReciboDevueltoSepa>> DevueltosAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var todos = await RecibosEmitidosAsync(s, idSociedad);
        var avisos = await AvisosDevueltosAsync(s, idSociedad);
        return (IReadOnlyList<ReciboDevueltoSepa>)todos.Where(r => r.Estado == EstadosRemesaSepa.ReciboDevuelto)
            .Select(r => new ReciboDevueltoSepa(r.Id, r.IdRemesa, r.Remesa, r.EstadoRemesa, r.IdFactura, r.Factura, r.Cliente, r.IdTercero, r.Importe, r.Intento, r.Iban,
                r.ReferenciaMandato, r.Identificador, r.FechaDevolucion, r.Motivo, r.Origen, r.Decision, r.LineaN43 is not null, r.LineaN43Devolucion, Reintentado(r, todos))
                { Aviso = avisos.GetValueOrDefault(r.Id) })
            .OrderByDescending(r => r.FechaDevolucion).ThenByDescending(r => r.IdRecibo).ToList();
    });

    /// <summary>Recibos que se pueden marcar como devueltos: pendientes del cargo o cobrados, de remesas generadas, enviadas o cargadas.</summary>
    public Task<IReadOnlyList<ReciboParaDevolver>> RecibosParaDevolverAsync(string idSociedad) => bd.EjecutarAsync(async s =>
        (IReadOnlyList<ReciboParaDevolver>)(await RecibosEmitidosAsync(s, idSociedad))
            .Where(r => r.Estado is EstadosRemesaSepa.ReciboPendiente or EstadosRemesaSepa.ReciboCobrado)
            .OrderByDescending(r => r.FechaCargo).ThenBy(r => r.Identificador, StringComparer.Ordinal)
            .Select(r => new ReciboParaDevolver(r.Id, r.Remesa, r.FechaCargo, r.Factura, r.Cliente, r.Importe, r.Identificador)).ToList());

    /// <summary>
    /// Marca recibos como devueltos con su fecha y motivo (a mano o del fichero del banco). Vale con la remesa generada, enviada o ya
    /// cargada; no hace asientos. Todo o nada. Devuelve cuántos se han marcado.
    /// </summary>
    public async Task<Resultado<int>> MarcarDevueltosAsync(string idSociedad, IReadOnlyList<DevolucionRecibo> devoluciones, string origen)
    {
        ArgumentNullException.ThrowIfNull(devoluciones);
        if (origen is not (OrigenesDevolucionSepa.Manual or OrigenesDevolucionSepa.Fichero)) throw new ArgumentOutOfRangeException(nameof(origen));
        var hoy = _reloj.Ahora.Date;
        return await bd.EnTransaccionAsync(async s =>
        {
            var recibos = (await RecibosEmitidosAsync(s, idSociedad)).ToDictionary(r => r.Id);
            var n = 0;
            foreach (var d in devoluciones.GroupBy(d => d.IdRecibo).Select(g => g.First()))
            {
                if (!recibos.TryGetValue(d.IdRecibo, out var r))
                    return Resultado<int>.Fallo(new Error("Devolucion.NoExiste", "Uno de los recibos ya no existe o su remesa ha vuelto a borrador.", null, null, "Actualiza la lista (F5) y vuelve a elegirlos."));
                if (r.Estado is not (EstadosRemesaSepa.ReciboPendiente or EstadosRemesaSepa.ReciboCobrado))
                    return Resultado<int>.Fallo(new Error("Devolucion.YaDevuelto", $"El recibo de la factura {r.Factura} ya está marcado como devuelto.", r.Factura, null, "Quítalo de la selección."));
                if (MotivosDevolucionSepa.Buscar(d.Motivo) is not { } m || m.Codigo.Length > 4)
                    return Resultado<int>.Fallo(new Error("Devolucion.Motivo", $"Falta el motivo de la devolución de la factura {r.Factura}.", r.Factura, null, "Elige el código de motivo que da el banco."));
                if (d.Fecha.Date > hoy)
                    return Resultado<int>.Fallo(new Error("Devolucion.Fecha", $"La fecha de devolución de la factura {r.Factura} es posterior a hoy.", r.Factura, null, "Escribe el día en que el banco devolvió el recibo."));
                n += await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = ?, FechaDevolucion = ?, MotivoDevolucion = ?, OrigenDevolucion = ?, Decision = NULL WHERE IdReciboSEPA = ? AND Estado = ?",
                    EstadosRemesaSepa.ReciboDevuelto, d.Fecha.Date, m.Codigo, origen, r.Id, r.Estado);
            }
            return Resultado<int>.Correcto(n);
        });
    }

    /// <summary>
    /// Deshace la devolución marcada a mano o con el fichero: el recibo vuelve a pendiente del cargo (o a cobrado si su remesa ya se
    /// cargó con él). No se deshace si llegó por N43, si ya está conciliada con su línea N43 o si la factura ya se ha vuelto a girar.
    /// </summary>
    public async Task<Resultado<int>> DeshacerDevolucionesAsync(string idSociedad, IReadOnlyCollection<int> idsRecibos)
    {
        ArgumentNullException.ThrowIfNull(idsRecibos);
        return await bd.EnTransaccionAsync(async s =>
        {
            var todos = await RecibosEmitidosAsync(s, idSociedad);
            var recibos = todos.ToDictionary(r => r.Id);
            var n = 0;
            foreach (var id in idsRecibos.Distinct())
            {
                if (!recibos.TryGetValue(id, out var r) || r.Estado != EstadosRemesaSepa.ReciboDevuelto)
                    return Resultado<int>.Fallo(new Error("Devolucion.NoDevuelto", "Uno de los recibos ya no está devuelto.", null, null, "Actualiza la lista (F5)."));
                if (r.LineaN43Devolucion is not null || r.Origen == OrigenesDevolucionSepa.N43)
                    return Resultado<int>.Fallo(new Error("Devolucion.ConciliadaN43", $"La devolución de la factura {r.Factura} ya está conciliada con su línea N43.", r.Factura,
                        "La devolución la confirma el banco en el extracto.", "Si fue un error, deshaz antes la conciliación de esa línea en Líneas N43 («Deshacer explosión»)."));
                if (Reintentado(r, todos) is { } otra)
                    return Resultado<int>.Fallo(new Error("Devolucion.Reintentada", $"La factura {r.Factura} ya se ha vuelto a girar en la remesa {otra}.", r.Factura, null,
                        $"Si no se tenía que reintentar, vuelve antes la remesa {otra} a borrador y quítala de ella."));
                string nuevo;
                if (r.EstadoRemesa != EstadosRemesaSepa.Cargada) nuevo = EstadosRemesaSepa.ReciboPendiente;
                else if (r.LineaN43 is not null) nuevo = EstadosRemesaSepa.ReciboCobrado;
                else
                    return Resultado<int>.Fallo(new Error("Devolucion.NoCobrado", $"El banco abonó la remesa {r.Remesa} sin el recibo de la factura {r.Factura}.", r.Factura,
                        "La remesa se casó con su línea N43 sin este recibo: el banco no lo cobró.", "Déjalo como devuelto; si el cliente pagó por otra vía, márcalo «Cobrar por otra vía»."));
                n += await s.EjecutarAsync("UPDATE RecibosSEPA SET Estado = ?, FechaDevolucion = NULL, MotivoDevolucion = NULL, OrigenDevolucion = NULL, Decision = NULL WHERE IdReciboSEPA = ? AND Estado = ?",
                    nuevo, r.Id, EstadosRemesaSepa.ReciboDevuelto);
            }
            return Resultado<int>.Correcto(n);
        });
    }

    /// <summary>Qué se hace con los recibos devueltos: reintentar en la próxima remesa, cobrar por otra vía o (null) dejarlo por decidir.</summary>
    public async Task<Resultado<int>> DecidirAsync(string idSociedad, IReadOnlyCollection<int> idsRecibos, string? decision)
    {
        ArgumentNullException.ThrowIfNull(idsRecibos);
        if (decision is not (null or DecisionesDevolucionSepa.Reintentar or DecisionesDevolucionSepa.OtraVia)) throw new ArgumentOutOfRangeException(nameof(decision));
        return await bd.EnTransaccionAsync(async s =>
        {
            var todos = await RecibosEmitidosAsync(s, idSociedad);
            var recibos = todos.ToDictionary(r => r.Id);
            var n = 0;
            foreach (var id in idsRecibos.Distinct())
            {
                if (!recibos.TryGetValue(id, out var r) || r.Estado != EstadosRemesaSepa.ReciboDevuelto)
                    return Resultado<int>.Fallo(new Error("Devolucion.NoDevuelto", "Uno de los recibos ya no está devuelto.", null, null, "Actualiza la lista (F5)."));
                if (Reintentado(r, todos) is { } otra)
                    return Resultado<int>.Fallo(new Error("Devolucion.Reintentada", $"La factura {r.Factura} ya se ha vuelto a girar en la remesa {otra}.", r.Factura, null,
                        "Lo que se decida ahora es para su recibo de esa remesa, si también se devuelve."));
                n += await s.EjecutarAsync("UPDATE RecibosSEPA SET Decision = ? WHERE IdReciboSEPA = ?", decision, r.Id);
            }
            return Resultado<int>.Correcto(n);
        });
    }

    /// <summary>
    /// Lee el fichero de devoluciones del banco y casa cada devolución con su recibo por el identificador (el que ProContaVF puso al
    /// generar la remesa), comprobando el importe. No cambia nada: lo que se marca lo decide el operador con <see cref="MarcarDevueltosAsync"/>.
    /// </summary>
    public async Task<AnalisisDevoluciones> AnalizarDevolucionesAsync(string idSociedad, byte[] contenido)
    {
        var leido = FicheroDevolucionesSepa.Leer(contenido);
        if (!leido.Leido) return new AnalisisDevoluciones(leido, []);
        var recibos = (await bd.EjecutarAsync(s => RecibosEmitidosAsync(s, idSociedad))).GroupBy(r => r.Identificador, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var r = new List<DevolucionFichero>();
        foreach (var d in leido.Devoluciones)
        {
            if (!vistos.Add(d.Identificador)) { r.Add(new DevolucionFichero(d, null, null, null, null, "Repetida en el fichero", false)); continue; }
            if (!recibos.TryGetValue(d.Identificador, out var x))
            {
                r.Add(new DevolucionFichero(d, null, null, null, null, "No casa con ningún recibo emitido desde ProContaVF: concíliala desde su línea N43, como hasta ahora", false));
                continue;
            }
            var (resultado, marca) = x.Estado switch
            {
                EstadosRemesaSepa.ReciboDevuelto => ("Ya estaba marcado como devuelto", false),
                _ when d.Importe is decimal i && i != x.Importe => ($"El importe del fichero ({Euros(i)}) no es el del recibo ({Euros(x.Importe)}): revísalo con el banco", false),
                _ when d.Motivo is null => ("Se marca como devuelto (el fichero no trae el motivo: se pone MS03)", true),
                _ => ("Se marca como devuelto", true),
            };
            r.Add(new DevolucionFichero(d, x.Id, x.Factura, x.Cliente, x.Remesa, resultado, marca));
        }
        return new AnalisisDevoluciones(leido, r);
    }
}
