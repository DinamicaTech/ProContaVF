using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Facturacion.Programadas.Revision;

/// <summary>
/// Lectura y escritura de RevisionesRenta, RevisionesRentaLineas e IndicesRevisionRenta dentro de una sesión, y los pasos que
/// tocan los precios de la programada (aplicar y desaplicar). Es interno: el resto usa <see cref="ServicioRevisionesRenta"/> y la
/// generación de <see cref="ServicioProgramadas"/>.
/// </summary>
internal static class RepositorioRevisiones
{
    private const string Columnas =
        "r.IdRevisionRenta, r.IdFacturaProgramada, r.FechaRevision, r.FechaEfecto, r.Indice, r.MesIndice, r.Porcentaje, r.PorcentajeManual, r.Estado, r.FormaAviso, " +
        "r.FechaAviso, r.MedioAviso, r.IdMensajeCorreo, r.IdFacturaAplicada, r.FechaAplicacion, r.Historial, r.FechaAlta, r.Operador, r.Version";

    private const string DeSociedad =
        "(RevisionesRenta AS r INNER JOIN FacturasProgramadas AS p ON r.IdFacturaProgramada = p.IdFacturaProgramada) " +
        "INNER JOIN SociedadesEjercicios AS se ON p.IdSociedadEjercicio = se.IdSociedadEjercicio";

    private static RevisionRenta Mapear(IFilaDatos f) => new()
    {
        IdRevisionRenta = f.Entero("IdRevisionRenta"),
        IdFacturaProgramada = f.Entero("IdFacturaProgramada"),
        FechaRevision = f.Fecha("FechaRevision").Date,
        FechaEfecto = f.Fecha("FechaEfecto").Date,
        Indice = IndicesRevision.Normalizar(f.Texto("Indice")) ?? IndicesRevision.Ipc,
        MesIndice = f.FechaNula("MesIndice")?.Date,
        Porcentaje = f.DecimalNulo("Porcentaje"),
        PorcentajeManual = f.Logico("PorcentajeManual"),
        Estado = f.Texto("Estado") ?? EstadosRevision.PorAvisar,
        FormaAviso = f.Texto("FormaAviso") == FormasAviso.Mano ? FormasAviso.Mano : FormasAviso.Correo,
        FechaAviso = f.FechaNula("FechaAviso"),
        MedioAviso = f.Texto("MedioAviso"),
        IdMensajeCorreo = f.EnteroNulo("IdMensajeCorreo"),
        IdFacturaAplicada = f.EnteroNulo("IdFacturaAplicada"),
        FechaAplicacion = f.FechaNula("FechaAplicacion"),
        Historial = f.Texto("Historial"),
        FechaAlta = f.Fecha("FechaAlta"),
        Operador = f.Texto("Operador"),
        Version = f.Entero("Version"),
    };

    private static (int Id, LineaRevisionGuardada Linea) MapearLinea(IFilaDatos f) =>
        (f.Entero("IdRevisionRenta"), new LineaRevisionGuardada(f.Entero("NumeroLinea"), f.Texto("Concepto") ?? "", f.Logico("Revisa"), f.Decimal("PrecioAnterior"), f.Decimal("PrecioNuevo")));

    private static void Repartir(IReadOnlyList<RevisionRenta> revisiones, IEnumerable<(int Id, LineaRevisionGuardada Linea)> lineas)
    {
        var porId = revisiones.ToDictionary(r => r.IdRevisionRenta);
        foreach (var (id, l) in lineas)
            if (porId.TryGetValue(id, out var r)) r.Lineas.Add(l);
    }

    public static async Task<IReadOnlyList<RevisionRenta>> DeSociedadAsync(ISesionDatos s, string idSociedad)
    {
        var lista = await s.ConsultarAsync($"SELECT {Columnas} FROM {DeSociedad} WHERE se.IdSociedad = ? ORDER BY r.FechaEfecto, r.IdRevisionRenta", Mapear, idSociedad);
        Repartir(lista, await s.ConsultarAsync(
            "SELECT l.IdRevisionRenta, l.NumeroLinea, l.Concepto, l.Revisa, l.PrecioAnterior, l.PrecioNuevo FROM (RevisionesRentaLineas AS l INNER JOIN " +
            "RevisionesRenta AS r ON l.IdRevisionRenta = r.IdRevisionRenta) INNER JOIN (FacturasProgramadas AS p INNER JOIN SociedadesEjercicios AS se " +
            "ON p.IdSociedadEjercicio = se.IdSociedadEjercicio) ON r.IdFacturaProgramada = p.IdFacturaProgramada WHERE se.IdSociedad = ? ORDER BY l.IdRevisionRenta, l.NumeroLinea",
            MapearLinea, idSociedad));
        return lista;
    }

    public static async Task<IReadOnlyList<RevisionRenta>> DeProgramadaAsync(ISesionDatos s, int idProgramada)
    {
        var lista = await s.ConsultarAsync($"SELECT {Columnas} FROM RevisionesRenta AS r WHERE r.IdFacturaProgramada = ? ORDER BY r.FechaRevision", Mapear, idProgramada);
        Repartir(lista, await s.ConsultarAsync(
            "SELECT l.IdRevisionRenta, l.NumeroLinea, l.Concepto, l.Revisa, l.PrecioAnterior, l.PrecioNuevo FROM RevisionesRentaLineas AS l INNER JOIN RevisionesRenta AS r " +
            "ON l.IdRevisionRenta = r.IdRevisionRenta WHERE r.IdFacturaProgramada = ? ORDER BY l.IdRevisionRenta, l.NumeroLinea", MapearLinea, idProgramada));
        return lista;
    }

    public static async Task<RevisionRenta?> CargarAsync(ISesionDatos s, int id)
    {
        var r = await s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM RevisionesRenta AS r WHERE r.IdRevisionRenta = ?", Mapear, id);
        if (r is null) return null;
        foreach (var (_, l) in await s.ConsultarAsync(
                     "SELECT IdRevisionRenta, NumeroLinea, Concepto, Revisa, PrecioAnterior, PrecioNuevo FROM RevisionesRentaLineas WHERE IdRevisionRenta = ? ORDER BY NumeroLinea", MapearLinea, id))
            r.Lineas.Add(l);
        return r;
    }

    /// <summary>Marcas «Revisa» propias de la revisión, por número de línea.</summary>
    public static IReadOnlyDictionary<int, bool> Marcas(RevisionRenta r) => r.Lineas.ToDictionary(l => l.NumeroLinea, l => l.Revisa);

    /// <summary>Inserta la revisión con sus líneas y le pone el identificador.</summary>
    public static async Task<int> InsertarAsync(ISesionDatos s, RevisionRenta r)
    {
        await s.EjecutarAsync(
            "INSERT INTO RevisionesRenta (IdFacturaProgramada, FechaRevision, FechaEfecto, Indice, MesIndice, Porcentaje, PorcentajeManual, Estado, FormaAviso, FechaAviso, MedioAviso, " +
            "IdMensajeCorreo, IdFacturaAplicada, FechaAplicacion, Historial, FechaAlta, Operador, Version) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, 0)",
            r.IdFacturaProgramada, r.FechaRevision.Date, r.FechaEfecto.Date, r.Indice, r.MesIndice, r.Porcentaje, r.PorcentajeManual, r.Estado, r.FormaAviso, r.FechaAviso,
            Corto(r.MedioAviso, 60), r.IdMensajeCorreo, r.IdFacturaAplicada, r.FechaAplicacion, r.Historial, r.FechaAlta, Corto(r.Operador, 30));
        var id = await s.UltimoIdAsync();
        await GuardarLineasAsync(s, id, r.Lineas);
        return id;
    }

    /// <summary>Guarda la cabecera con concurrencia optimista (la versión leída) y sus líneas.</summary>
    public static async Task ActualizarAsync(ISesionDatos s, RevisionRenta r, string rotulo)
    {
        await s.ActualizarConVersionAsync(
            "UPDATE RevisionesRenta SET FechaEfecto = ?, Indice = ?, MesIndice = ?, Porcentaje = ?, PorcentajeManual = ?, Estado = ?, FormaAviso = ?, FechaAviso = ?, MedioAviso = ?, " +
            "IdMensajeCorreo = ?, IdFacturaAplicada = ?, FechaAplicacion = ?, Historial = ?, Operador = ?, Version = Version + 1 WHERE IdRevisionRenta = ? AND Version = ?",
            rotulo, r.FechaEfecto.Date, r.Indice, r.MesIndice, r.Porcentaje, r.PorcentajeManual, r.Estado, r.FormaAviso, r.FechaAviso, Corto(r.MedioAviso, 60), r.IdMensajeCorreo,
            r.IdFacturaAplicada, r.FechaAplicacion, r.Historial, Corto(r.Operador, 30), r.IdRevisionRenta, r.Version);
        r.Version++;
        await GuardarLineasAsync(s, r.IdRevisionRenta, r.Lineas);
    }

    private static async Task GuardarLineasAsync(ISesionDatos s, int id, IEnumerable<LineaRevisionGuardada> lineas)
    {
        await s.EjecutarAsync("DELETE FROM RevisionesRentaLineas WHERE IdRevisionRenta = ?", id);
        foreach (var l in lineas)
            await s.EjecutarAsync("INSERT INTO RevisionesRentaLineas (IdRevisionRenta, NumeroLinea, Concepto, Revisa, PrecioAnterior, PrecioNuevo) VALUES (?, ?, ?, ?, ?, ?)",
                id, (short)l.NumeroLinea, Corto(l.Concepto, 255), l.Revisa, l.PrecioAnterior, l.PrecioNuevo);
    }

    /// <summary>
    /// Recalcula las líneas guardadas de una revisión pendiente con los precios actuales de la programada y su porcentaje, conservando
    /// las marcas «Revisa» que ya tenía (las líneas nuevas toman la de la programada).
    /// </summary>
    public static void RecalcularLineas(RevisionRenta r, FacturaProgramada p)
    {
        var calculo = CalculoRevision.Lineas(p.Plantilla.Lineas, r.Porcentaje, Marcas(r));
        r.Lineas.Clear();
        r.Lineas.AddRange(calculo.Select(l => new LineaRevisionGuardada(l.NumeroLinea, l.Concepto, l.Revisa, l.PrecioAnterior, l.PrecioNuevo)));
    }

    // ---------- índices ----------

    public static async Task<DatoIndice?> UltimoIndiceAsync(ISesionDatos s, string indice) =>
        await s.ConsultarPrimeroAsync("SELECT TOP 1 Indice, Mes, Porcentaje, Serie FROM IndicesRevisionRenta WHERE Indice = ? ORDER BY Mes DESC",
            f => new DatoIndice(f.Texto("Indice") ?? indice, f.Fecha("Mes").Date, f.Decimal("Porcentaje"), f.Texto("Serie") ?? ""), indice);

    public static async Task<DateTime?> UltimaConsultaAsync(ISesionDatos s) =>
        await s.EscalarAsync("SELECT MAX(FechaConsulta) FROM IndicesRevisionRenta") is DateTime d ? d : null;

    public static async Task GuardarIndiceAsync(ISesionDatos s, DatoIndice d, DateTime ahora)
    {
        var mes = CalculoRevision.DiaUno(d.Mes);
        if (await s.EjecutarAsync("UPDATE IndicesRevisionRenta SET Porcentaje = ?, Serie = ?, FechaConsulta = ? WHERE Indice = ? AND Mes = ?", d.Porcentaje, Corto(d.Serie, 20), ahora, d.Indice, mes) == 0)
            await s.EjecutarAsync("INSERT INTO IndicesRevisionRenta (Indice, Mes, Porcentaje, Serie, FechaConsulta) VALUES (?, ?, ?, ?, ?)", d.Indice, mes, d.Porcentaje, Corto(d.Serie, 20), ahora);
    }

    // ---------- revisión vigente, aplicar y desaplicar ----------

    /// <summary>
    /// Crea la revisión de la anualidad <see cref="FacturaProgramada.FechaProximaRevision"/> si la programada tiene índice y aún no la
    /// tiene (idempotente: la clave es programada y fecha de revisión). Devuelve la de esa anualidad, nueva o ya existente.
    /// </summary>
    public static async Task<RevisionRenta?> AsegurarAsync(ISesionDatos s, FacturaProgramada p, string operador, DateTime ahora)
    {
        if (IndicesRevision.Normalizar(p.IndiceRevision) is not { } indice || p.FechaProximaRevision is not DateTime fecha) return null;
        fecha = fecha.Date;
        var id = await s.EscalarAsync("SELECT IdRevisionRenta FROM RevisionesRenta WHERE IdFacturaProgramada = ? AND FechaRevision = ?", p.IdFacturaProgramada, fecha);
        if (id is not null and not DBNull) return await CargarAsync(s, Convert.ToInt32(id));
        var dato = await UltimoIndiceAsync(s, indice);
        var r = new RevisionRenta
        {
            IdFacturaProgramada = p.IdFacturaProgramada,
            FechaRevision = fecha,
            FechaEfecto = fecha,
            Indice = indice,
            MesIndice = dato?.Mes,
            Porcentaje = dato?.Porcentaje,
            Estado = EstadosRevision.PorAvisar,
            FormaAviso = p.AvisoRevision == FormasAviso.Mano ? FormasAviso.Mano : FormasAviso.Correo,
            FechaAlta = ahora,
            Operador = operador,
        };
        r.Anotar(ahora, operador, dato is null
            ? $"Preparada con el {indice} sin publicar: escribe el porcentaje con «Modificar incremento…»."
            : $"Preparada con el {LectorIne.Texto(dato)}.");
        RecalcularLineas(r, p);
        var nuevo = await InsertarAsync(s, r);
        return await CargarAsync(s, nuevo);
    }

    /// <summary>
    /// Antes de crear la factura de un periodo que empieza en <paramref name="desde"/>: aplica a las líneas de la programada (en memoria
    /// y en la BD) las revisiones pendientes con fecha de efecto hasta esa fecha, aunque no se haya avisado, y adelanta un año la
    /// próxima revisión. Devuelve las revisiones aplicadas, que se marcan con la factura en <see cref="MarcarAplicadasAsync"/>.
    /// Una revisión sin porcentaje no se aplica y queda como incidencia.
    /// </summary>
    public static async Task<IReadOnlyList<RevisionRenta>> AplicarAntesDeGenerarAsync(ISesionDatos s, FacturaProgramada p, DateTime desde, Actor actor, DateTime ahora, List<string> incidencias)
    {
        if (p.FechaProximaRevision is DateTime proxima && proxima.Date <= desde.Date) await AsegurarAsync(s, p, actor.Nombre, ahora);
        var pendientes = (await DeProgramadaAsync(s, p.IdFacturaProgramada)).Where(r => r.Pendiente && r.FechaEfecto <= desde.Date).OrderBy(r => r.FechaEfecto).ToList();
        var aplicadas = new List<RevisionRenta>();
        foreach (var r in pendientes)
        {
            if (r.Porcentaje is null)
            {
                incidencias.Add($"{p.Rotulo}: la revisión {r.Indice} del {r.FechaEfecto:dd/MM/yyyy} no tiene porcentaje y la factura sale con la renta anterior. " +
                                "Escribe el porcentaje en Facturación › Revisiones IPC/IRAV con «Modificar incremento…».");
                continue;
            }
            RecalcularLineas(r, p);
            var (antes, despues) = CalculoRevision.Rentas(CalculoRevision.Lineas(p.Plantilla.Lineas, r.Porcentaje, Marcas(r)));
            foreach (var l in r.Lineas.Where(l => l.Revisa))
                await CambiarPrecioAsync(s, p, l.NumeroLinea, l.PrecioNuevo);
            var siguiente = r.FechaRevision.AddYears(1);
            if (p.FechaProximaRevision is null || p.FechaProximaRevision.Value.Date <= r.FechaRevision) p.FechaProximaRevision = siguiente;
            await s.EjecutarAsync("UPDATE FacturasProgramadas SET FechaProximaRevision = ? WHERE IdFacturaProgramada = ?", p.FechaProximaRevision!.Value.Date, p.IdFacturaProgramada);
            p.Anotar(ahora, actor.Nombre, $"Aplica la revisión {r.Indice} {CalculoRevision.TextoPorcentaje(r.Porcentaje.Value)} desde el {r.FechaEfecto:dd/MM/yyyy}: renta de {antes:N2} € a {despues:N2} € sin IVA");
            aplicadas.Add(r);
        }
        return aplicadas;
    }

    /// <summary>Marca como aplicadas, con la factura que las estrena, las revisiones de <see cref="AplicarAntesDeGenerarAsync"/>.</summary>
    public static async Task MarcarAplicadasAsync(ISesionDatos s, IEnumerable<RevisionRenta> aplicadas, int idFactura, string rotuloFactura, Actor actor, DateTime ahora)
    {
        foreach (var r in aplicadas)
        {
            r.Estado = EstadosRevision.Aplicada;
            r.IdFacturaAplicada = idFactura;
            r.FechaAplicacion = ahora;
            r.Anotar(ahora, actor.Nombre, $"Aplicada en {rotuloFactura}{(r.FechaAviso is null ? " (sin avisar)" : "")}.");
            await ActualizarAsync(s, r, Rotulo(r));
        }
    }

    /// <summary>
    /// Deshace en la programada los precios de una revisión aplicada: vuelve al precio anterior cada línea revisada que aún tiene el
    /// precio nuevo (si alguien la ha cambiado a mano después, se respeta). Devuelve las facturas ya emitidas con el precio nuevo.
    /// </summary>
    public static async Task<IReadOnlyList<string>> DesaplicarAsync(ISesionDatos s, RevisionRenta r, FacturaProgramada p, Actor actor, DateTime ahora)
    {
        foreach (var l in r.Lineas.Where(l => l.Revisa))
            if (p.Plantilla.Lineas.FirstOrDefault(x => x.NumeroLinea == l.NumeroLinea) is { } actual && actual.PrecioUnitario == l.PrecioNuevo)
                await CambiarPrecioAsync(s, p, l.NumeroLinea, l.PrecioAnterior);
        var emitidas = await FacturasDesdeAsync(s, p.IdFacturaProgramada, r.IdFacturaAplicada);
        p.Anotar(ahora, actor.Nombre, $"Deshace la revisión {r.Indice} del {r.FechaEfecto:dd/MM/yyyy}: vuelven los precios anteriores");
        r.IdFacturaAplicada = null;
        r.FechaAplicacion = null;
        return emitidas;
    }

    /// <summary>Facturas de la programada desde la que estrenó la revisión (incluida): las emitidas con el precio nuevo.</summary>
    public static async Task<IReadOnlyList<string>> FacturasDesdeAsync(ISesionDatos s, int idProgramada, int? idFactura)
    {
        if (idFactura is not int desde) return [];
        return await s.ConsultarAsync("SELECT IdFactura, NumeroFactura FROM Facturas WHERE IdFacturaProgramada = ? AND IdFactura >= ? ORDER BY IdFactura",
            f => f.Texto("NumeroFactura") ?? FacturaVenta.RotuloBorrador(f.Entero("IdFactura")), idProgramada, desde);
    }

    /// <summary>Cambia el precio de una línea de la programada en memoria y en la BD (sin tocar la versión: lo hace quien guarda la cabecera).</summary>
    public static async Task CambiarPrecioAsync(ISesionDatos s, FacturaProgramada p, int numeroLinea, decimal precio)
    {
        if (p.Plantilla.Lineas.FirstOrDefault(x => x.NumeroLinea == numeroLinea) is not { } l) return;
        l.PrecioUnitario = precio;
        l.Recalcular();
        await s.EjecutarAsync("UPDATE LineasFacturasProgramadas SET PrecioUnitario = ? WHERE IdFacturaProgramada = ? AND NumeroLinea = ? AND Activa = True",
            precio, p.IdFacturaProgramada, (short)numeroLinea);
    }

    /// <summary>Guarda la próxima revisión y el historial de la programada con su versión, después de cambiar sus precios.</summary>
    public static async Task GuardarProgramadaAsync(ISesionDatos s, FacturaProgramada p)
    {
        await s.ActualizarConVersionAsync("UPDATE FacturasProgramadas SET FechaProximaRevision = ?, Historial = ?, Version = Version + 1 WHERE IdFacturaProgramada = ? AND Version = ?",
            p.Rotulo, p.FechaProximaRevision?.Date, p.Historial, p.IdFacturaProgramada, p.Version);
        p.Version++;
    }

    public static string Rotulo(RevisionRenta r) => $"Revisión {r.Indice} de {FacturaProgramada.RotuloDe(r.IdFacturaProgramada)} ({r.FechaRevision:MM/yyyy})";

    private static string? Corto(string? texto, int maximo) => texto is null ? null : texto.Length <= maximo ? texto : texto[..maximo];
}
