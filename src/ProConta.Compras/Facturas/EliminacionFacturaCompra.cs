using System.Globalization;
using ProConta.Datos.Persistencia;

namespace ProConta.Compras.Facturas;

/// <summary>Cómo se puede eliminar una factura de compra (compras/pantallas 2026-11-25).</summary>
public enum ClaseEliminacion
{
    /// <summary>No ha llegado a la contabilidad: se elimina sin más.</summary>
    Directa,
    /// <summary>Exportada por ProContaVF en el trimestre activo: se deshace la exportación (se borra el asiento y su libro de IVA) y se elimina.</summary>
    DeshacerAntes,
    /// <summary>No se puede eliminar; <see cref="ComprobacionEliminacion.Motivo"/> dice por qué y <see cref="ComprobacionEliminacion.QueHacer"/>, qué hacer.</summary>
    Imposible
}

/// <summary>Si una factura de compra se puede eliminar y, si no, por qué y qué hacer.</summary>
/// <param name="LineaN43">
/// Movimiento del banco con que está conciliada (FacturasCompra.LineaN43), o null. Si es lo único que impide eliminarla, la factura se puede
/// eliminar desenlazándolo antes (compras/pantallas 2026-12-20 19:34): el movimiento conserva su cuenta y su asiento.
/// </param>
/// <param name="Movimiento">Cómo se nombra ese movimiento al operador: «movimiento 6087 del banco (01/06/2026, −37,03 €)».</param>
/// <param name="Marcable">
/// No se puede borrar solo porque ya está anulada con un contra-asiento de un trimestre cerrado y no se ha vuelto a contabilizar, y aún no está
/// eliminada: «Eliminar» la marca como eliminada (compras/factura-compra 2026-12-23), que la quita de la vista y la desenlaza del banco.
/// </param>
public sealed record ComprobacionEliminacion(int IdRegistro, string Rotulo, ClaseEliminacion Clase, string? Motivo = null, string? QueHacer = null,
    int? LineaN43 = null, string? Movimiento = null, bool Marcable = false)
{
    /// <summary>Para eliminarla hay que desenlazar antes el movimiento del banco con que está conciliada.</summary>
    public bool Desenlazar => LineaN43 is not null && Clase != ClaseEliminacion.Imposible;

    /// <summary>La explicación para el operador: «Factura de compra X: motivo. Qué hacer».</summary>
    public string Texto => Motivo is null ? Rotulo : $"{Rotulo}: {Motivo}{(QueHacer is null ? "" : " " + QueHacer)}";
}

/// <summary>Lo que ha hecho eliminar una factura de compra.</summary>
/// <param name="RutaPdf">El PDF de la factura (vacío si no tenía).</param>
/// <param name="PdfEnPapelera">El PDF ha ido a la papelera de Windows.</param>
/// <param name="AvisoPdf">Por qué el PDF no ha ido a la papelera, si no ha ido.</param>
public sealed record FacturaCompraEliminada(int IdRegistro, string Rotulo, string RutaPdf, bool PdfEnPapelera, string? AvisoPdf);

/// <summary>
/// Reglas para eliminar una factura de compra registrada por error (compras/pantallas 2026-11-25, Q1 a): solo si no ha dejado rastro en la
/// contabilidad ni la usa otra cosa. Exportada por ProContaVF en el trimestre activo, se deshace antes la exportación; con el asiento en un
/// trimestre cerrado (ya declarado), en el ERP o con un contra-asiento, se queda. Conciliada con un movimiento del banco, se ofrece
/// desenlazarlo y eliminarla (compras/pantallas 2026-12-20 19:34) si no hay otro motivo para que se quede.
/// </summary>
internal static class EliminacionFacturaCompra
{
    internal static async Task<ComprobacionEliminacion?> ComprobarAsync(ISesionDatos s, int idRegistro, DateTime hoy)
    {
        var f = await RepositorioFacturasCompra.CargarAsync(s, idRegistro);
        if (f is null) return null;
        var rotulo = f.Rotulo;
        var c = await ComprobarSinConciliacionAsync(s, f, idRegistro, rotulo, hoy);
        var valor = await s.EscalarAsync("SELECT LineaN43 FROM FacturasCompra WHERE IdRegistro = ?", idRegistro);
        var linea = valor is null or DBNull ? 0 : Convert.ToInt32(valor, CultureInfo.InvariantCulture);
        // Con otro motivo para que se quede, se dice ese: desenlazar el banco no la dejaría eliminar. Una eliminada ya anulada que sigue conciliada
        // dice además cómo pasar el movimiento a la buena (compras/factura-compra 2026-12-23); la que se puede marcar como eliminada se desenlaza al marcarla.
        if (linea > 0 && c.Clase == ClaseEliminacion.Imposible && f.Duplicada && f.Contabilizada is false)
            return c with
            {
                QueHacer = $"{c.QueHacer} Pero sigue conciliada con el {await MovimientoAsync(s, linea)}: en Líneas N43, en ese movimiento, «Buscar por importe», desmárcala y marca la factura buena."
            };
        if (linea <= 0 || c.Clase == ClaseEliminacion.Imposible) return c;
        return c with { LineaN43 = linea, Movimiento = await MovimientoAsync(s, linea) };
    }

    /// <summary>«movimiento 6087 del banco (01/06/2026, −37,03 €)»; sin fecha ni importe si ya no se encuentra.</summary>
    private static async Task<string> MovimientoAsync(ISesionDatos s, int linea)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        var datos = await s.ConsultarAsync("SELECT FechaOperacion, Importe, Sentido FROM LineasExtractoBancario WHERE IdLineaExtractoBancario = ?",
            x => (Fecha: x.Fecha("FechaOperacion"), Importe: x.Decimal("Importe"), Cargo: (x.Texto("Sentido") ?? "").Trim().Equals("D", StringComparison.OrdinalIgnoreCase)), linea);
        return datos is [var d]
            ? $"movimiento {linea} del banco ({d.Fecha:dd/MM/yyyy}, {(d.Cargo ? -d.Importe : d.Importe).ToString("#,##0.00 €;−#,##0.00 €", es)})"
            : $"movimiento {linea} del banco";
    }

    private static async Task<ComprobacionEliminacion> ComprobarSinConciliacionAsync(ISesionDatos s, FacturaCompra f, int idRegistro, string rotulo, DateTime hoy)
    {
        ComprobacionEliminacion No(string motivo, string queHacer) => new(idRegistro, rotulo, ClaseEliminacion.Imposible, motivo, queHacer);
        var activos = await s.ConsultarAsync("SELECT Codigo, Nombre FROM Activos WHERE IdFacturaCompra = ?",
            x => $"{x.Texto("Codigo")?.Trim()} {x.Texto("Nombre")?.Trim()}".Trim(), idRegistro);
        if (activos.Count > 0)
            return No($"es la factura de compra del activo {string.Join(", ", activos)}.",
                "Si de verdad sobra, quítala antes de la ficha del activo (Activos › ficha › Facturas).");

        var rectificativas = await s.ConsultarAsync("SELECT NumeroFactura FROM FacturasCompra WHERE IdRegistroFacturaRectificada = ?",
            x => x.Texto("NumeroFactura")?.Trim() ?? "(sin número)", idRegistro);
        if (rectificativas.Count > 0)
            return No($"es la factura que rectifica {string.Join(", ", rectificativas)}.",
                "Elimina antes la rectificativa, o quítale en su ficha la factura rectificada.");

        var estado = await ContabilizadorCompras.EstadoAsync(s, idRegistro);
        if (estado.DelErp)
            return No($"se contabilizó en el ERP{(estado.IdAsiento is int erp ? $" (asiento {erp})" : "")}, así que ya está en la contabilidad y en el libro de IVA.",
                "Si sobra, usa «Deshacer exportación», que hace un contra-asiento; la factura se queda como constancia.");
        // Anulada después de cerrar su trimestre: se queda como constancia, porque el libro de recibidas la enseña anulada (compras/factura-compra 2026-12-23).
        if (estado.IdAsientoAnulado is int anulado)
            return f.Duplicada
                ? No($"ya está eliminada: su asiento {anulado}, de un trimestre cerrado, tiene su contra-asiento en el trimestre activo, así que la contabilidad y el IVA ya cuadran.",
                    "No hace falta hacer nada más: se queda como constancia, porque el libro de facturas recibidas la enseña anulada.")
                : estado.IdAsiento is null
                ? No($"ya está anulada: su asiento {anulado}, de un trimestre cerrado, tiene su contra-asiento en el trimestre activo, así que la contabilidad y el IVA ya cuadran.",
                    "No se puede borrar, porque el libro de facturas recibidas la enseña anulada, pero sí marcarla como eliminada: deja de verse y se queda como constancia.") with { Marcable = true }
                : No($"su asiento {anulado}, de un trimestre cerrado, tiene un contra-asiento y la factura se ha vuelto a contabilizar (asiento {estado.IdAsiento}).",
                    "Si sobra, usa «Deshacer exportación» (o «Es una factura duplicada, anular asiento» si es una duplicada): la anula en el trimestre activo y se queda como constancia.");
        if (estado.IdAsiento is int asiento)
        {
            var config = await ContabilizadorCompras.ConfiguracionAsync(s, f.Ejercicio.IdSociedadEjercicio);
            if (config is null || ContabilizadorCompras.LoteCerrado(estado, config, f.Ejercicio.Ejercicio, hoy))
                return No($"su asiento {asiento} es de un trimestre cerrado, que ya se ha declarado.",
                    "Usa «Deshacer exportación», que hace un contra-asiento en el trimestre activo; la factura se queda como constancia.");
            return new ComprobacionEliminacion(idRegistro, rotulo, ClaseEliminacion.DeshacerAntes);
        }
        var otros = await AsientosDeLaFacturaAsync(s, idRegistro);
        if (otros.Count > 0)
            return No($"quedan asientos suyos en la contabilidad ({string.Join(", ", otros)}), por ejemplo la compensación de una comisión.",
                "Revísalos en el Diario; mientras existan, la factura se queda.");
        return new ComprobacionEliminacion(idRegistro, rotulo, ClaseEliminacion.Directa);
    }

    /// <summary>Asientos de cualquier lote de la factura (su exportación, sus contra-asientos y la compensación de la comisión).</summary>
    internal static async Task<IReadOnlyList<int>> AsientosDeLaFacturaAsync(ISesionDatos s, int idRegistro)
    {
        var clave = idRegistro.ToString(CultureInfo.InvariantCulture);
        return await s.ConsultarAsync(
            "SELECT IdAsiento FROM Asientos WHERE EsAutomatico = True AND MotorPropietario = ? AND (ClaveEjecucion = ? OR ClaveEjecucion LIKE ?) ORDER BY IdAsiento",
            x => x.Entero("IdAsiento"), AsientoCompra.MotorPropietario, clave, clave + ".%");
    }

    /// <summary>
    /// Borra la factura, su desglose y sus vínculos del gestor documental; el correo del que vino deja de apuntarle. Si estaba conciliada con un
    /// movimiento del banco, el enlace se va con ella: el movimiento conserva su cuenta y su asiento.
    /// </summary>
    internal static async Task BorrarAsync(ISesionDatos s, int idRegistro)
    {
        await s.EjecutarAsync("UPDATE AdjuntosRecibidosCorreo SET IdFacturaCompra = NULL WHERE IdFacturaCompra = ?", idRegistro);
        await s.EjecutarAsync("DELETE FROM DocumentosVinculos WHERE TipoEntidad = ? AND IdEntidad = ?", ProConta.Documentos.TiposEntidad.FacturaCompra, idRegistro);
        await s.EjecutarAsync("DELETE FROM DesglosesFacturaCompra WHERE IdRegistro = ?", idRegistro);
        await s.EjecutarAsync("DELETE FROM FacturasCompra WHERE IdRegistro = ?", idRegistro);
    }
}
