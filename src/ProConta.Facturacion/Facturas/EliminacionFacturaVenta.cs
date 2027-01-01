using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.RemesasSepa;

namespace ProConta.Facturacion.Facturas;

/// <summary>Lo que hará «Eliminar factura…» o «Deshacer última facturación…» con una factura (facturacion/factura-venta 2027-01-01 10:42).</summary>
public enum DestinoFactura
{
    /// <summary>Es un borrador sin número: se borra.</summary>
    EliminarBorrador,
    /// <summary>Validada, la última de su serie, sin VeriFactu y sin asiento en un trimestre cerrado: se borra con su asiento y su número queda libre.</summary>
    Eliminar,
    /// <summary>Validada que no se puede borrar: se anula con una rectificativa validada en el momento.</summary>
    Rectificar,
    /// <summary>Ya está rectificada y su programada aún la cuenta: solo retrocede la programada.</summary>
    SoloProgramada,
    /// <summary>No se hace nada con ella; la explicación dice por qué.</summary>
    Nada
}

/// <summary>Qué pasará con una factura al eliminarla o deshacer su facturación, antes de hacerlo.</summary>
/// <param name="Explicacion">Por qué tiene ese destino, para el operador.</param>
/// <param name="Enlaces">Con qué está enlazada (cobros, remesas, envíos): se avisa y, si aun así se elimina, se desenlaza antes (propietario 2027-01-01 10:47, Q2).</param>
public sealed record ExamenFactura(FacturaVenta Factura, DestinoFactura Destino, string Explicacion, IReadOnlyList<string> Enlaces)
{
    /// <summary>«20270003 · Cliente · 1.210,00 €: es la última de su serie…».</summary>
    public string Texto => $"{Rotulo}: {Explicacion}";

    public string Rotulo => string.Create(CultureInfo.GetCultureInfo("es-ES"),
        $"{Factura.Rotulo}{(Factura.Cliente.NombreVisible is { Length: > 0 } c ? " · " + c : "")} · {Factura.Totales.ImporteTotal.Valor:N2} €");
}

/// <summary>Factura validada que se ha eliminado: lo que ha pasado con su programada y los avisos que queden.</summary>
public sealed record FacturaEliminada(string Numero, Programadas.GeneracionDeshecha? Programada, IReadOnlyList<string> Avisos);

/// <summary>Factura anulada con una rectificativa ya validada. <see cref="Aviso"/>: lo que ha quedado pendiente (la AEAT o el asiento).</summary>
public sealed record FacturaAnulada(string Numero, FacturaVenta Rectificativa, Programadas.GeneracionDeshecha? Programada, string? Aviso);

/// <summary>Las facturas de una serie por su correlativo, para saber cuál es la última y qué hueco dejaría quitar una.</summary>
internal sealed class NumerosDeSerie(Serie serie, IReadOnlyList<(int IdFactura, string Numero)> facturas)
{
    private readonly Dictionary<int, (string Numero, int Correlativo)> _vivas = facturas
        .Select(f => (f.IdFactura, f.Numero, Correlativo: ReglasFactura.Correlativo(serie, f.Numero)))
        .Where(f => f.Correlativo is not null).ToDictionary(f => f.IdFactura, f => (f.Numero, f.Correlativo!.Value));

    public Serie Serie => serie;

    public int? Correlativo(int idFactura) => _vivas.TryGetValue(idFactura, out var v) ? v.Correlativo : null;

    /// <summary>La última numerada después de esta; null si es la última.</summary>
    public string? Posterior(int idFactura) => _vivas.TryGetValue(idFactura, out var v)
        ? _vivas.Values.Where(x => x.Correlativo > v.Correlativo).OrderByDescending(x => x.Correlativo).Select(x => x.Numero).FirstOrDefault() : null;

    public void Quitar(int idFactura) => _vivas.Remove(idFactura);

    public static async Task<NumerosDeSerie?> LeerAsync(ISesionDatos s, int idSerie) =>
        await RepositorioFacturas.SerieAsync(s, idSerie) is not { } serie ? null
            : new NumerosDeSerie(serie, await s.ConsultarAsync("SELECT IdFactura, NumeroFactura FROM Facturas WHERE IdSerie = ? AND NumeroFactura IS NOT NULL",
                f => (f.Entero("IdFactura"), f.Texto("NumeroFactura") ?? ""), idSerie));
}

/// <summary>
/// Con qué está enlazada una factura de venta fuera de sus propias tablas y cómo se desenlaza al eliminarla (propietario 2027-01-01 10:47, Q2).
/// Como en compras, el enlace se va con la factura: los movimientos del banco conservan su cuenta y su asiento. Todo dentro de la transacción
/// de quien llama.
/// </summary>
internal static class EnlacesFacturaVenta
{
    private const string Origen = "Factura";

    /// <summary>La comisión de la plataforma que se compensó contra la factura tiene su propio asiento: no se desenlaza sola.</summary>
    public static async Task<bool> ComisionCompensadaAsync(ISesionDatos s, int idFactura) =>
        await ContarAsync(s, "SELECT COUNT(*) FROM RepartosComision WHERE IdFactura = ?", idFactura) > 0;

    /// <summary>Los enlaces de los que se avisa antes de eliminar, cada uno con lo que pasará con él.</summary>
    public static async Task<IReadOnlyList<string>> LeerAsync(ISesionDatos s, int idFactura)
    {
        var r = new List<string>();
        var lineas = new SortedSet<int>(await s.ConsultarAsync("SELECT LineaN43 FROM Facturas WHERE IdFactura = ? AND LineaN43 > 0", f => f.Entero("LineaN43"), idFactura));
        lineas.UnionWith(await s.ConsultarAsync("SELECT LineaN43 FROM ReintentosSEPA WHERE IdFactura = ?", f => f.Entero("LineaN43"), idFactura));
        lineas.UnionWith(await s.ConsultarAsync("SELECT LineaN43 FROM CobrosParcialesN43 WHERE IdFactura = ?", f => f.Entero("LineaN43"), idFactura));
        if (lineas.Count > 0)
            r.Add($"está conciliada con {(lineas.Count == 1 ? "el movimiento" : "los movimientos")} {string.Join(", ", lineas)} del banco, que se {(lineas.Count == 1 ? "queda" : "quedan")} sin su factura: " +
                  "el cobro sigue contabilizado en la cuenta del cliente");
        if (await ContarAsync(s, "SELECT COUNT(*) FROM FacturasMarcadasCobradas WHERE IdFactura = ?", idFactura) > 0) r.Add("está marcada a mano como cobrada: se quita la marca");
        foreach (var (numero, estado) in await RemesasAsync(s, idFactura))
            r.Add(estado switch
            {
                EstadosRemesaSepa.Borrador => $"está en la remesa {numero}, en borrador: se quita de ella",
                EstadosRemesaSepa.Generada => $"está en la remesa {numero}, generada y sin enviar: se quita de ella y la remesa vuelve a borrador, para que generes otra vez el fichero. No envíes el fichero anterior",
                EstadosRemesaSepa.Enviada => $"está en la remesa {numero}, ya enviada al banco: el banco la cobrará igualmente, y ese cobro llegará sin factura con la que casarlo",
                _ => $"se cobró en la remesa {numero}: su recibo se queda en la remesa, sin factura",
            });
        if (await EnviosAsync(s, idFactura) is { } envio) r.Add($"{envio}: el cliente ya la tiene, y su número lo llevará otra factura");
        return r;
    }

    /// <summary>«se envió al cliente por correo el 01/01/2027»; null si no consta ningún envío.</summary>
    public static async Task<string?> EnviosAsync(ISesionDatos s, int idFactura)
    {
        var correos = (await s.ConsultarAsync("SELECT Estado, FechaCreacion FROM MensajesCorreo WHERE TipoOrigen = ? AND IdOrigen = ?", Envio, Origen, idFactura)).ToList();
        correos.AddRange(await s.ConsultarAsync("SELECT m.Estado, m.FechaCreacion FROM MensajesCorreo AS m INNER JOIN OrigenesMensajeCorreo AS o ON o.IdMensajeCorreo = m.IdMensajeCorreo " +
            "WHERE o.TipoOrigen = ? AND o.IdOrigen = ?", Envio, Origen, idFactura));
        var vivos = correos.Where(c => c.Estado is not (nameof(Correo.EstadoMensaje.Fallido) or nameof(Correo.EstadoMensaje.Cancelado))).ToList();
        if (vivos.Count > 0)
        {
            var ultimo = vivos.MaxBy(c => c.Fecha);
            return ultimo.Estado is nameof(Correo.EstadoMensaje.Pendiente) or nameof(Correo.EstadoMensaje.EnProceso)
                ? "tiene un correo en la cola de envío, que saldrá igualmente" : $"se envió por correo el {ultimo.Fecha:dd/MM/yyyy}";
        }
        var whatsapp = await s.ConsultarAsync("SELECT FechaMensaje FROM MensajesWhatsApp WHERE TipoOrigen = ? AND IdOrigen = ? AND Estado <> 'Fallido'", f => f.Fecha("FechaMensaje"), Origen, idFactura);
        return whatsapp.Count > 0 ? $"se envió por WhatsApp el {whatsapp.Max():dd/MM/yyyy}" : null;

        static (string Estado, DateTime Fecha) Envio(IFilaDatos f) => (f.Texto("Estado")?.Trim() ?? "", f.Fecha("FechaCreacion"));
    }

    /// <summary>Quita todos los enlaces de la factura, que se va a borrar en esta misma transacción.</summary>
    public static async Task QuitarAsync(ISesionDatos s, int idFactura, string operador, DateTime ahora)
    {
        await s.EjecutarAsync("DELETE FROM ReintentosSEPA WHERE IdFactura = ?", idFactura);
        await s.EjecutarAsync("DELETE FROM CobrosParcialesN43 WHERE IdFactura = ?", idFactura);
        await s.EjecutarAsync("DELETE FROM FacturasMarcadasCobradas WHERE IdFactura = ?", idFactura);
        await QuitarDeRemesasAsync(s, idFactura, operador, ahora);
        // Los mensajes enviados se quedan como constancia (con el número en su referencia), sin apuntar a una factura que ya no existe.
        await s.EjecutarAsync("UPDATE MensajesCorreo SET IdOrigen = NULL WHERE TipoOrigen = ? AND IdOrigen = ?", Origen, idFactura);
        await s.EjecutarAsync("DELETE FROM OrigenesMensajeCorreo WHERE TipoOrigen = ? AND IdOrigen = ?", Origen, idFactura);
        await s.EjecutarAsync("UPDATE EnviosCorreo SET IdFactura = NULL WHERE IdFactura = ?", idFactura);
        await s.EjecutarAsync("UPDATE MensajesWhatsApp SET IdOrigen = NULL WHERE TipoOrigen = ? AND IdOrigen = ?", Origen, idFactura);
        await s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE TipoEntidad = ? AND IdEntidad = ?", ProConta.Documentos.TiposEntidad.FacturaVenta, idFactura);
    }

    /// <summary>
    /// De una remesa sin enviar se quita el recibo (la generada vuelve a borrador, porque su fichero ya no vale). De una enviada o cargada no se puede
    /// quitar, porque el banco ya lo tiene: el recibo se queda con IdFactura en negativo, que no es de ninguna factura.
    /// </summary>
    private static async Task QuitarDeRemesasAsync(ISesionDatos s, int idFactura, string operador, DateTime ahora)
    {
        var remesas = await s.ConsultarAsync("SELECT DISTINCT m.IdRemesaSEPA, m.Estado FROM RecibosSEPA AS r INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA WHERE r.IdFactura = ?",
            f => (Id: f.Entero("IdRemesaSEPA"), Estado: f.Texto("Estado")?.Trim()), idFactura);
        foreach (var m in remesas.Where(m => m.Estado is EstadosRemesaSepa.Borrador or EstadosRemesaSepa.Generada))
        {
            await s.EjecutarAsync("DELETE FROM RecibosSEPA WHERE IdRemesaSEPA = ? AND IdFactura = ?", m.Id, idFactura);
            var importes = await s.ConsultarAsync("SELECT Importe FROM RecibosSEPA WHERE IdRemesaSEPA = ?", f => f.Decimal("Importe"), m.Id);
            await s.EjecutarAsync("UPDATE RemesasSEPA SET Estado = ?, NumeroRecibos = ?, Importe = ?, FechaModificacion = ?, OperadorModificacion = ? WHERE IdRemesaSEPA = ?",
                EstadosRemesaSepa.Borrador, importes.Count, importes.Sum(), ahora, operador, m.Id);
        }
        await s.EjecutarAsync("UPDATE RecibosSEPA SET IdFactura = ? WHERE IdFactura = ?", -idFactura, idFactura);
    }

    private static Task<IReadOnlyList<(string Numero, string Estado)>> RemesasAsync(ISesionDatos s, int idFactura) =>
        s.ConsultarAsync("SELECT DISTINCT m.Numero, m.Estado FROM RecibosSEPA AS r INNER JOIN RemesasSEPA AS m ON r.IdRemesaSEPA = m.IdRemesaSEPA WHERE r.IdFactura = ? ORDER BY m.Numero",
            f => (f.Texto("Numero")?.Trim() ?? "", f.Texto("Estado")?.Trim() ?? ""), idFactura);

    private static async Task<int> ContarAsync(ISesionDatos s, string sql, int idFactura) => Convert.ToInt32(await s.EscalarAsync(sql, idFactura), CultureInfo.InvariantCulture);
}
