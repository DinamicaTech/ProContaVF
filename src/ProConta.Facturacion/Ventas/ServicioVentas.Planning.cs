using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// Lo que se escribe y se marca en la pestaña «Planning» (facturacion/reservas/planilla-de-reservas/planning): código de acceso y su envío, hora de llegada,
/// notas y la tasa turística cobrada en metálico. Nada de esto cambia lo que se factura, así que vale en cualquier estado de la venta (las anuladas solo
/// admiten notas) y no sube la versión salvo las notas, que también están en la ficha. Permiso: FACTURAS.EDITAR, como el resto de las ventas.
/// </summary>
public sealed partial class ServicioVentas
{
    /// <summary>Guarda el código de acceso de la estancia (solo cifras, hasta 10; vacío lo quita). Si cambia, la marca de «enviado» se borra.</summary>
    public async Task<Resultado<VentaPorFacturar>> GuardarCodigoAccesoAsync(int id, string? texto)
    {
        if (!PlanningReservas.LeerCodigo(texto, out var codigo))
            return Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.CodigoNoValido", $"«{texto?.Trim()}» no es un código de acceso.", VentaPorFacturar.RotuloDe(id),
                $"El código de la cerradura lleva solo cifras, hasta {PlanningReservas.LongitudMaximaCodigo}.", "Escríbelo solo con números, por ejemplo 418822, o déjalo vacío."));
        return await CambiarPlanningAsync(id, "cambiar el código de acceso", false, async (s, v) =>
        {
            if (v.CodigoAcceso == codigo) return;
            await RepositorioVentas.GuardarCodigoAccesoAsync(s, id, codigo);
            v.CodigoAcceso = codigo;
            v.CodigoAccesoEnviado = null;
        });
    }

    /// <summary>Marca a mano que el código de acceso se ha enviado al huésped (hoy, a esta hora) o quita la marca. Sin código no se puede marcar.</summary>
    public Task<Resultado<VentaPorFacturar>> MarcarCodigoEnviadoAsync(int id, bool enviado) =>
        CambiarPlanningAsync(id, "marcar el envío del código de acceso", false, async (s, v) =>
        {
            if (enviado && string.IsNullOrWhiteSpace(v.CodigoAcceso))
                throw new ReglaPlanning(new Error("Ventas.SinCodigo", $"{v.Rotulo} aún no tiene código de acceso.", v.Rotulo, "Solo se marca como enviado un código apuntado.",
                    "Escribe antes el código en la columna «Código» del planning."));
            if (enviado == v.CodigoAccesoEnviado is not null) return;
            var cuando = enviado ? AlSegundo(_reloj.Ahora) : (DateTime?)null;
            await RepositorioVentas.GuardarEnvioCodigoAccesoAsync(s, id, cuando);
            v.CodigoAccesoEnviado = cuando;
        });

    /// <summary>Guarda la hora de llegada que ha dado el huésped («18», «18:30», «1830»…; queda como HH:mm; vacío la quita).</summary>
    public async Task<Resultado<VentaPorFacturar>> GuardarHoraLlegadaAsync(int id, string? texto)
    {
        if (!PlanningReservas.LeerHora(texto, out var hora))
            return Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.HoraNoValida", $"«{texto?.Trim()}» no es una hora.", VentaPorFacturar.RotuloDe(id), null,
                "Escribe la hora de llegada como 18:30 (también vale 18, 1830 o 18h30), o déjala vacía."));
        return await CambiarPlanningAsync(id, "cambiar la hora de llegada", false, async (s, v) =>
        {
            if (v.HoraLlegada == hora) return;
            await RepositorioVentas.GuardarHoraLlegadaAsync(s, id, hora);
            v.HoraLlegada = hora;
        });
    }

    /// <summary>Guarda las notas internas de la venta en cualquier estado (no salen en la factura).</summary>
    public Task<Resultado<VentaPorFacturar>> GuardarNotasAsync(int id, string? notas) =>
        CambiarPlanningAsync(id, "cambiar las notas de las ventas", true, async (s, v) =>
        {
            var limpias = string.IsNullOrWhiteSpace(notas) ? null : notas.Trim();
            if ((v.Notas?.Trim() ?? null) == limpias) return;
            v.Version = await RepositorioVentas.GuardarNotasAsync(s, id, limpias);
            v.Notas = limpias;
        });

    /// <summary>
    /// Apunta la tasa turística como cobrada en metálico (planning 2026-12-26 13:40: a mano, sin factura ni asiento): el importe, IVA incluido, y el día del
    /// cobro. No se puede si ya se pagó en la web, si la estancia es exenta o si la venta está anulada.
    /// </summary>
    public async Task<Resultado<VentaPorFacturar>> MarcarTasaEnMetalicoAsync(int id, decimal importe, DateTime fecha)
    {
        if (importe <= 0m || importe > 9999m || decimal.Round(importe, 2) != importe)
            return Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.ImporteTasaNoValido", "El importe cobrado debe ser mayor que cero, con dos decimales como mucho.", VentaPorFacturar.RotuloDe(id), null,
                "Escribe lo que pagó el huésped en metálico, IVA incluido, por ejemplo 46,20."));
        if (fecha.Date > _reloj.Ahora.Date)
            return Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.FechaTasaFutura", "La fecha del cobro no puede ser posterior a hoy.", VentaPorFacturar.RotuloDe(id), null,
                "Escribe el día en que te pagó el huésped."));
        return await CambiarPlanningAsync(id, "apuntar el cobro de la tasa turística", false, async (s, v) =>
        {
            if (v.EstanciaExenta)
                throw new ReglaPlanning(new Error("Ventas.TasaExenta", $"{v.Rotulo} es una estancia exenta del impuesto turístico: no hay tasa que cobrar.", v.Rotulo, null,
                    "Si no es exenta, quita la marca en su ficha antes."));
            if (v.TasaPagadaEnWeb)
                throw new ReglaPlanning(new Error("Ventas.TasaYaEnWeb", $"{v.Rotulo} ya pagó la tasa en la web ({ServicioImpuestoTuristico.Euros(v.TasaCobrada ?? 0m)} €).", v.Rotulo,
                    "Un cobro de la web no se puede cambiar por uno en metálico.", "Si además te pagó en metálico, devuélvele uno de los dos cobros."));
            await RepositorioVentas.GuardarCobroTasaAsync(s, id, importe, fecha.Date, null, enMetalico: true);
            v.TasaCobrada = importe;
            v.TasaFechaCobro = fecha.Date;
            v.TasaTransaccion = null;
            v.TasaEnMetalico = true;
        });
    }

    /// <summary>Quita el cobro en metálico de la tasa (por ejemplo, marcado por error). Un cobro de la web no se quita aquí.</summary>
    public Task<Resultado<VentaPorFacturar>> QuitarTasaEnMetalicoAsync(int id) =>
        CambiarPlanningAsync(id, "quitar el cobro de la tasa turística", true, async (s, v) =>
        {
            if (!v.TasaEnMetalico) return;
            await RepositorioVentas.GuardarCobroTasaAsync(s, id, null, null, null);
            v.TasaCobrada = null;
            v.TasaFechaCobro = null;
            v.TasaEnMetalico = false;
        });

    /// <summary>Error de una regla del planning lanzado dentro de la transacción, para devolverlo como fallo sin guardar nada.</summary>
    private sealed class ReglaPlanning(Error error) : Exception(error.Mensaje)
    {
        public Error Error { get; } = error;
    }

    private async Task<Resultado<VentaPorFacturar>> CambiarPlanningAsync(int id, string que, bool tambienAnuladas, Func<ISesionDatos, VentaPorFacturar, Task> cambio)
    {
        if (!await _autorizador.PuedeAsync(Acciones.FacturasEditar)) return SinPermiso<VentaPorFacturar>(que, VentaPorFacturar.RotuloDe(id));
        try
        {
            var v = await _bd.EnTransaccionAsync(async s =>
            {
                var v = await RepositorioVentas.CargarAsync(s, id);
                if (v is null) return null;
                if (v.Anulada && !tambienAnuladas)
                    throw new ReglaPlanning(new Error("Ventas.Anulada", $"{v.Rotulo} está anulada.", v.Rotulo, "En una reserva anulada solo se pueden cambiar las notas.",
                        "Si la reserva sigue en pie, reactívala antes."));
                await cambio(s, v);
                return v;
            });
            return v is null
                ? Resultado<VentaPorFacturar>.Fallo(new Error("Ventas.NoExiste", $"{VentaPorFacturar.RotuloDe(id)} ya no existe.", VentaPorFacturar.RotuloDe(id), "Otro operador la ha borrado.", "Actualiza la lista."))
                : Resultado<VentaPorFacturar>.Correcto(v);
        }
        catch (ReglaPlanning r)
        {
            return Resultado<VentaPorFacturar>.Fallo(r.Error);
        }
    }

    private static DateTime AlSegundo(DateTime d) => d.AddTicks(-(d.Ticks % TimeSpan.TicksPerSecond));
}
