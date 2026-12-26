using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;

namespace ProConta.Inicio.CierreMensual;

/// <summary>
/// Lo guardado del cierre mensual en Access (contabilidad/procesos/cierre-mensual 2026-12-26): los meses revisados (CierresMensuales) y los
/// puntos dados por buenos (CierresMensualesPuntos). Es lo único que escribe el cierre mensual; de la contabilidad solo lee: las lecturas propias
/// de la lista que no tiene la Salud de Inicio (remesas, correos de facturas) y los asientos con fecha de un mes revisado cambiados después.
/// </summary>
public sealed class AlmacenCierreMensualAccess(IBaseDatos bd)
{
    public Task<IReadOnlyList<RevisionMes>> RevisionesAsync(string idSociedad, int ejercicio, CancellationToken c = default) =>
        bd.EjecutarAsync<IReadOnlyList<RevisionMes>>(async s => await s.ConsultarAsync(
            "SELECT Mes, FechaRevision, OperadorRevision FROM CierresMensuales WHERE IdSociedad = ? AND Ejercicio = ?",
            f => new RevisionMes(f.Entero("Mes"), f.Fecha("FechaRevision"), f.Texto("OperadorRevision")), idSociedad, ejercicio), c);

    public Task<IReadOnlyList<NotaPunto>> NotasAsync(string idSociedad, int ejercicio, CancellationToken c = default) =>
        bd.EjecutarAsync<IReadOnlyList<NotaPunto>>(async s => await s.ConsultarAsync(
            "SELECT Mes, Punto, Nota, Operador, FechaHora FROM CierresMensualesPuntos WHERE IdSociedad = ? AND Ejercicio = ?",
            f => new NotaPunto(f.Entero("Mes"), (f.Texto("Punto") ?? "").Trim(), f.Texto("Nota") ?? "", f.Texto("Operador"), f.Fecha("FechaHora")), idSociedad, ejercicio), c);

    /// <summary>Marca el mes como revisado (o vuelve a marcarlo: la fecha de la revisión pasa a ser <paramref name="ahora"/>).</summary>
    public Task MarcarAsync(string idSociedad, int ejercicio, int mes, string operador, DateTime ahora) => bd.EnTransaccionAsync(async s =>
    {
        await s.EjecutarAsync("DELETE FROM CierresMensuales WHERE IdSociedad = ? AND Ejercicio = ? AND Mes = ?", idSociedad, ejercicio, mes);
        await s.EjecutarAsync("INSERT INTO CierresMensuales (IdSociedad, Ejercicio, Mes, FechaRevision, OperadorRevision) VALUES (?, ?, ?, ?, ?)",
            idSociedad, ejercicio, mes, Segundos(ahora), Recortar(operador, 30));
        return 0;
    });

    public Task<int> QuitarMarcaAsync(string idSociedad, int ejercicio, int mes) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM CierresMensuales WHERE IdSociedad = ? AND Ejercicio = ? AND Mes = ?", idSociedad, ejercicio, mes));

    /// <summary>Da por bueno un punto en un mes con su nota (si ya lo estaba, la nota nueva sustituye a la anterior).</summary>
    public Task DarPorBuenoAsync(string idSociedad, int ejercicio, int mes, string punto, string nota, string operador, DateTime ahora) => bd.EnTransaccionAsync(async s =>
    {
        await s.EjecutarAsync("DELETE FROM CierresMensualesPuntos WHERE IdSociedad = ? AND Ejercicio = ? AND Mes = ? AND Punto = ?", idSociedad, ejercicio, mes, punto);
        await s.EjecutarAsync("INSERT INTO CierresMensualesPuntos (IdSociedad, Ejercicio, Mes, Punto, Nota, Operador, FechaHora) VALUES (?, ?, ?, ?, ?, ?, ?)",
            idSociedad, ejercicio, mes, punto, nota, Recortar(operador, 30), Segundos(ahora));
        return 0;
    });

    public Task<int> QuitarDadoPorBuenoAsync(string idSociedad, int ejercicio, int mes, string punto) =>
        bd.EjecutarAsync(s => s.EjecutarAsync("DELETE FROM CierresMensualesPuntos WHERE IdSociedad = ? AND Ejercicio = ? AND Mes = ? AND Punto = ?", idSociedad, ejercicio, mes, punto));

    /// <summary>
    /// Asientos del ejercicio con fecha de un mes revisado que se han grabado, modificado o borrado después de su revisión (Asientos.FechaHoraCreacion y
    /// FechaHoraModificacion, y la copia de AsientosBorrados). Solo lee.
    /// </summary>
    public Task<IReadOnlyList<AsientoCambiado>> CambiosAsync(int idSociedadEjercicio, int ejercicio, IReadOnlyList<RevisionMes> revisiones, CancellationToken c = default) =>
        bd.EjecutarAsync<IReadOnlyList<AsientoCambiado>>(async s =>
        {
            var r = new List<AsientoCambiado>();
            var borrados = s.LeerEsquema().ExisteTabla("AsientosBorrados");
            foreach (var rev in revisiones)
            {
                var desde = new DateTime(ejercicio, rev.Mes, 1);
                var hasta = desde.AddMonths(1);
                var cuando = rev.FechaRevision;
                r.AddRange(await s.ConsultarAsync(
                    "SELECT IdAsiento, FechaContable, Descripcion, FechaHoraCreacion, OperadorCreacion, FechaHoraModificacion, OperadorModificacion FROM Asientos " +
                    "WHERE IdSociedadEjercicio = ? AND FechaContable >= ? AND FechaContable < ? AND (FechaHoraCreacion > ? OR FechaHoraModificacion > ?)",
                    f =>
                    {
                        var creado = f.FechaNula("FechaHoraCreacion");
                        var nuevo = creado is DateTime cr && cr > cuando;
                        return new AsientoCambiado(f.Entero("IdAsiento"), f.Fecha("FechaContable"), f.Texto("Descripcion"), nuevo ? CambioAsiento.Grabado : CambioAsiento.Modificado,
                            nuevo ? creado!.Value : f.FechaNula("FechaHoraModificacion") ?? cuando, nuevo ? f.Texto("OperadorCreacion") : f.Texto("OperadorModificacion"));
                    },
                    idSociedadEjercicio, desde, hasta, cuando, cuando));
                if (borrados)
                    r.AddRange(await s.ConsultarAsync(
                        "SELECT IdAsiento, FechaContable, Descripcion, FechaHoraBorrado, OperadorBorrado FROM AsientosBorrados " +
                        "WHERE IdSociedadEjercicio = ? AND FechaContable >= ? AND FechaContable < ? AND FechaHoraBorrado > ?",
                        f => new AsientoCambiado(f.Entero("IdAsiento"), f.Fecha("FechaContable"), f.Texto("Descripcion"), CambioAsiento.Borrado, f.Fecha("FechaHoraBorrado"), f.Texto("OperadorBorrado")),
                        idSociedadEjercicio, desde, hasta, cuando));
            }
            return r;
        }, c);

    /// <summary>
    /// Remesas SEPA de la sociedad con fecha de cargo en el ejercicio: las que no están casadas con el cargo del banco (Estado distinto de CARGADA)
    /// son lo pendiente; todas dicen en qué meses toca el punto. Sin la tabla (BD antigua), ninguna.
    /// </summary>
    public Task<IReadOnlyList<(DateTime Fecha, string Numero, string Estado, decimal Importe)>> RemesasSepaAsync(string idSociedad, int ejercicio, CancellationToken c = default) =>
        bd.EjecutarAsync<IReadOnlyList<(DateTime, string, string, decimal)>>(async s =>
        {
            if (!s.LeerEsquema().ExisteTabla("RemesasSEPA")) return [];
            return await s.ConsultarAsync(
                "SELECT Numero, Estado, FechaCargo, Importe FROM RemesasSEPA WHERE IdSociedad = ? AND FechaCargo >= ? AND FechaCargo < ?",
                f => (f.Fecha("FechaCargo"), Convert.ToString(f.Valor("Numero"), CultureInfo.InvariantCulture) ?? "", (f.Texto("Estado") ?? "").Trim(), f.DecimalNulo("Importe") ?? 0m),
                idSociedad, new DateTime(ejercicio, 1, 1), new DateTime(ejercicio + 1, 1, 1));
        }, c);

    /// <summary>
    /// Facturas emitidas del ejercicio que tienen algún correo y ninguno aceptado por el servidor (pendiente, enviándose, fallido o incierto; los
    /// cancelados no cuentan), con su fecha y número. Sin las tablas del correo, ninguna.
    /// </summary>
    public Task<IReadOnlyList<(DateTime Fecha, string Numero)>> FacturasSinEnviarAsync(int idSociedadEjercicio, CancellationToken c = default) =>
        bd.EjecutarAsync<IReadOnlyList<(DateTime, string)>>(async s =>
        {
            var esquema = s.LeerEsquema();
            if (!esquema.ExisteTabla("MensajesCorreo")) return [];
            const string campos = "SELECT f.IdFactura, f.FechaFactura, f.NumeroFactura, m.Estado ";
            var filas = (await s.ConsultarAsync(
                campos + "FROM MensajesCorreo AS m INNER JOIN Facturas AS f ON m.IdOrigen = f.IdFactura WHERE m.TipoOrigen = 'Factura' AND f.IdSociedadEjercicio = ?",
                Fila, idSociedadEjercicio)).ToList();
            if (esquema.ExisteTabla("OrigenesMensajeCorreo"))
                filas.AddRange(await s.ConsultarAsync(
                    campos + "FROM (OrigenesMensajeCorreo AS o INNER JOIN MensajesCorreo AS m ON o.IdMensajeCorreo = m.IdMensajeCorreo) INNER JOIN Facturas AS f ON o.IdOrigen = f.IdFactura " +
                    "WHERE o.TipoOrigen = 'Factura' AND f.IdSociedadEjercicio = ?",
                    Fila, idSociedadEjercicio));
            return filas.GroupBy(x => x.Id)
                .Where(g => !g.Any(x => x.Estado is "Aceptado" or "AceptadoEnParte") && g.Any(x => x.Estado != "Cancelado") && g.First().Fecha is not null)
                .Select(g => (g.First().Fecha!.Value, g.First().Numero)).ToList();

            static (int Id, DateTime? Fecha, string Numero, string Estado) Fila(IFilaDatos f) =>
                (f.Entero("IdFactura"), f.FechaNula("FechaFactura"), (f.Texto("NumeroFactura") ?? "").Trim(), (f.Texto("Estado") ?? "").Trim());
        }, c);

    /// <summary>Cuentas bancarias de la sociedad con su cuenta contable (como las enseña Bancos).</summary>
    public async Task<IReadOnlyList<BancoCierre>> BancosAsync(ContextoSociedadEjercicio contexto) =>
        (await new ProConta.Norma43.Importacion.ConsultaBancos(bd).CuentasAsync(contexto))
        .Select(b => new BancoCierre(b.IdCuentaBancaria, string.IsNullOrWhiteSpace(b.Nombre) ? b.NombreContable ?? b.Ccc : b.Nombre!.Trim(), b.CodigoContable?.Trim(), b.Activa, b.EsVirtual))
        .ToList();

    /// <summary>Access guarda los segundos: sin milisegundos, la comparación con FechaHoraCreacion no se adelanta ni se retrasa.</summary>
    private static DateTime Segundos(DateTime d) => new(d.Year, d.Month, d.Day, d.Hour, d.Minute, d.Second);

    private static string? Recortar(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];
}
