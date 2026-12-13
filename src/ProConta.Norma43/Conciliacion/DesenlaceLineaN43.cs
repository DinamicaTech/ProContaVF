using ProConta.Datos.Persistencia;
using ProConta.Norma43.Lineas;
using ProConta.Norma43.Remesas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Conciliacion;

/// <summary>
/// Lo que ha hecho «Desenlazar la línea…»: el asiento borrado (si tenía) y las facturas que ha dejado pendientes de cobro.
/// </summary>
public sealed record DesenlaceN43(int IdLinea, int? AsientoBorrado, IReadOnlyList<int> FacturasLiberadas);

/// <summary>
/// «Desenlazar la línea…» de la pestaña Cobros de la ficha del cliente (facturacion/cobros-cliente 2026-12-13, norma43/conciliacion):
/// deja un movimiento del banco como recién importado en un solo paso. Primero borra su asiento con <see cref="ServicioConciliacionN43.DeshacerAsync"/>
/// (las mismas reglas y el mismo registro con motivo que «Deshacer el asiento…» de Líneas N43); después, en una transacción, quita las
/// facturas que cobra (vuelven a estar pendientes de cobro) y descarta su cuenta de destino (las imputaciones quedan DESCARTADA, sin
/// borrarse). No desenlaza remesas, recibos de una remesa explotada, devoluciones ni cobros de reservas de plataformas: tienen su propia
/// forma de deshacerse en Líneas N43 y el error lo dice.
/// </summary>
public sealed class DesenlaceLineaN43(IBaseDatos bd, ServicioConciliacionN43 conciliacion, ConsultaLineasN43 consulta)
{
    public DesenlaceLineaN43(IBaseDatos bd) : this(bd, new ServicioConciliacionN43(bd), new ConsultaLineasN43(bd)) { }

    /// <summary>Por qué no se puede desenlazar la línea, o null si se puede. Sin BD: con la línea leída y sus enlaces.</summary>
    /// <param name="devuelve">La línea es la devolución de algún recibo (Facturas.LineaN43Devolucion, ReintentosSEPA o RecibosSEPA).</param>
    /// <param name="cobrosReserva">La línea cobra reservas de plataformas (CobrosParcialesN43).</param>
    public static Error? Bloqueo(LineaN43 l, bool devuelve, bool cobrosReserva)
    {
        ArgumentNullException.ThrowIfNull(l);
        if (l.EjercicioCerrado)
            return new Error("Desenlace.EjercicioCerrado", $"El ejercicio {l.Ejercicio} está cerrado.", l.Rotulo,
                "Los movimientos de un ejercicio cerrado solo se consultan.", "Si hay que corregirlo, reabre el ejercicio con el proceso contable autorizado.");
        if (l.EsRecibo)
            return new Error("Desenlace.Recibo", "Este movimiento es un recibo de una remesa desglosada.", l.Rotulo,
                "Los recibos se crean al explotar la remesa y se quitan todos juntos con ella.",
                "En Líneas N43, elige la línea de la remesa y usa «Deshacer explosión».");
        if (l.Explotada || l.Especial == Asignacion.ReglasPalabrasClave.EspecialRemesa)
            return new Error("Desenlace.Remesa", "Este movimiento es una remesa de recibos.", l.Rotulo,
                "Una remesa no se enlaza con un cliente: se desglosa en sus recibos.", "En Líneas N43, usa «Deshacer explosión» sobre ella.");
        if (devuelve || l.Especial == Asignacion.ReglasPalabrasClave.EspecialDevolucion)
            return new Error("Desenlace.Devolucion", "Este movimiento es la devolución de un recibo.", l.Rotulo,
                "Al quitar una devolución hay que volver a dejar cobrado el recibo, y eso lo hace su propia acción.",
                "En Líneas N43, elige la línea y usa «Deshacer explosión» (también deshace las devoluciones de un solo recibo).");
        if (cobrosReserva)
            return new Error("Desenlace.CobroReserva", "Este movimiento cobra reservas de una plataforma.", l.Rotulo,
                "Un cobro de plataforma se cruza con otras reservas y otros cobros, y se deshace todo el cruce junto.",
                "En Líneas N43, elige la línea y usa «Quitar el cobro de la reserva»; después podrás desenlazarla aquí.");
        if (l.IdAsiento is not null && !l.AsientoPropio && l.LineasMismoAsiento.Count > 0)
            return new Error("Desenlace.AsientoCompartido", $"El asiento {l.IdAsiento} del ERP lleva también otros movimientos.", l.Rotulo,
                "Al borrarlo se deshacen también esos otros movimientos, y eso conviene verlo en la lista completa.",
                "Hazlo desde Líneas N43 con «Deshacer el asiento…», que enseña los movimientos afectados.");
        if (l.IdAsiento is not null && !l.AsientoPropio && l.BloqueoDeshacerErp is { } motivo)
            return new Error("Desenlace.AsientoErp", $"Este movimiento se contabilizó en el ERP (asiento {l.IdAsiento}) y su asiento no se puede borrar desde aquí.", l.Rotulo,
                motivo, "Corrígelo desde el Mayor con una plantilla de corrección o un asiento manual.");
        return null;
    }

    /// <summary>
    /// Desenlaza la línea: borra su asiento (con <paramref name="motivo"/>, obligatorio si lo tiene), quita las facturas que cobra y su cuenta de destino.
    /// Si el asiento no se puede borrar, no se toca nada más.
    /// </summary>
    public async Task<Resultado<DesenlaceN43>> DesenlazarAsync(string idSociedad, int idLinea, Actor actor, string? motivo)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var linea = (await consulta.LineasAsync(idSociedad, null, [idLinea])).FirstOrDefault(l => l.Id == idLinea);
        if (linea is null)
            return Resultado<DesenlaceN43>.Fallo(new Error("Desenlace.NoExiste", $"No encuentro el movimiento {idLinea}.", $"Movimiento {idLinea}",
                "Se ha revertido su extracto o es de otra sociedad.", "Actualiza la pestaña (F5)."));
        var (devuelve, reservas) = await bd.EjecutarAsync(async s =>
            ((await CobrosFacturasN43.DevueltasPorAsync(s, idLinea)).Count > 0
                || await s.EscalarAsync("SELECT COUNT(*) FROM RecibosSEPA WHERE LineaN43Devolucion = ?", idLinea) is { } n && Convert.ToInt32(n, System.Globalization.CultureInfo.InvariantCulture) > 0,
             await s.EscalarAsync("SELECT COUNT(*) FROM CobrosParcialesN43 WHERE LineaN43 = ?", idLinea) is { } p && Convert.ToInt32(p, System.Globalization.CultureInfo.InvariantCulture) > 0));
        if (Bloqueo(linea, devuelve, reservas) is { } bloqueo) return Resultado<DesenlaceN43>.Fallo(bloqueo);

        int? borrado = null;
        if (linea.IdAsiento is int asiento)
        {
            if (string.IsNullOrWhiteSpace(motivo))
                return Resultado<DesenlaceN43>.Fallo(new Error("Desenlace.SinMotivo", "Falta el motivo para borrar el asiento del movimiento.", linea.Rotulo,
                    "Borrar un asiento queda registrado con su motivo.", "Escribe por qué desenlazas el movimiento."));
            var r = await conciliacion.DeshacerAsync(idSociedad, [idLinea], actor, motivo.Trim());
            if (r.Rechazadas.TryGetValue(idLinea, out var errores) && errores.Count > 0) return Resultado<DesenlaceN43>.Fallo(errores);
            borrado = asiento;
        }

        try
        {
            return await bd.EnTransaccionAsync(async s =>
        {
            var liberadas = new List<int>();
            foreach (var idFactura in await CobrosFacturasN43.CobradasPorAsync(s, idLinea))
            {
                if (!await CobrosFacturasN43.QuitarCobroAsync(s, idFactura, idLinea))
                {
                    var numero = await s.EscalarAsync("SELECT NumeroFactura FROM Facturas WHERE IdFactura = ?", idFactura) as string ?? $"{idFactura}";
                    throw new OperacionRechazada(new Error("Desenlace.FacturaDevuelta", $"El cobro de la factura {numero.Trim()} se devolvió o se volvió a cobrar después.", linea.Rotulo,
                        "Solo se puede quitar el último cobro de una factura, y sin devolver.",
                        borrado is null ? "Deshaz antes en Líneas N43 la devolución o el cobro posterior y vuelve a intentarlo."
                            : $"El asiento {borrado} ya se ha borrado y la línea queda pendiente de contabilizar con su cuenta. Deshaz en Líneas N43 la devolución o el cobro posterior y vuelve a desenlazarla."));
                }
                liberadas.Add(idFactura);
            }
            await s.EjecutarAsync("UPDATE FacturasCompra SET LineaN43 = NULL WHERE LineaN43 = ?", idLinea);
            await s.EjecutarAsync("UPDATE ImputacionesLineaExtractoBancario SET Estado = 'DESCARTADA' WHERE IdLineaExtractoBancario = ? AND Estado <> 'DESCARTADA'", idLinea);
            return Resultado<DesenlaceN43>.Correcto(new DesenlaceN43(idLinea, borrado, liberadas));
        });
        }
        catch (OperacionRechazada o)
        {
            return Resultado<DesenlaceN43>.Fallo(o.Error);
        }
    }

    /// <summary>Corta la transacción del desenlace (se deshace entera) con un error para el operador.</summary>
    private sealed class OperacionRechazada(Error error) : Exception(error.Mensaje)
    {
        public Error Error { get; } = error;
    }
}
