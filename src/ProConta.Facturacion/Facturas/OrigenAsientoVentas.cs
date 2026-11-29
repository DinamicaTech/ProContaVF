using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Facturas;

/// <summary>
/// La factura de venta sigue a su asiento (facturacion/factura-venta 2026-11-29 09:30): al cambiar a mano la subcuenta de un apunte
/// del asiento vigente de la factura (Facturas.IdAsientoContable, también en las migradas del ERP), cambian las líneas con esa
/// cuenta y ese centro de coste, porque el asiento junta en un apunte las líneas que los comparten. La cuenta del cliente, el IVA
/// y las retenciones no se llevan: el asiento queda como modificado a mano.
/// </summary>
public sealed class OrigenAsientoVentas : IOrigenAsiento
{
    public async Task<Resultado<EstadoOrigen>> AplicarCambiosCuentaAsync(ISesionDatos s, Asiento asiento, IReadOnlyList<CambioCuentaOrigen> cambios, string actor, string motivo, DateTime ahora)
    {
        var factura = await s.ConsultarPrimeroAsync("SELECT IdFactura, Historial FROM Facturas WHERE IdAsientoContable = ?",
            f => (Id: f.Entero("IdFactura"), Historial: f.Texto("Historial")), asiento.IdAsiento);
        if (factura.Id == 0) return Resultado<EstadoOrigen>.Correcto(EstadoOrigen.NoEsMio);
        var lineas = await s.ConsultarAsync("SELECT IdLineaFactura, NumeroLinea, CuentaContable, IdCentroCoste FROM LineasFactura WHERE IdFactura = ?",
            f => (Id: f.Entero("IdLineaFactura"), Numero: f.Entero("NumeroLinea"), Cuenta: (f.Texto("CuentaContable") ?? "").Trim(), Centro: f.EnteroNulo("IdCentroCoste")), factura.Id);
        var completo = true;
        var notas = new List<string>();
        foreach (var c in cambios)
        {
            var afectadas = lineas.Where(l => l.Cuenta == c.CuentaAnterior.Trim() && l.Centro == c.IdCentroCoste).ToList();
            if (afectadas.Count == 0) { completo = false; continue; }
            foreach (var l in afectadas)
                await s.EjecutarAsync("UPDATE LineasFactura SET CuentaContable = ? WHERE IdLineaFactura = ?", c.CuentaNueva.Trim(), l.Id);
            notas.Add($"{(afectadas.Count == 1 ? "línea" : "líneas")} {string.Join(", ", afectadas.Select(l => l.Numero).Order())} de {c.CuentaAnterior.Trim()} a {c.CuentaNueva.Trim()}");
        }
        if (notas.Count > 0)
        {
            var linea = $"{ahora:dd/MM/yyyy HH:mm} · {actor} · Cuenta cambiada desde el asiento {asiento.IdAsiento}: {string.Join("; ", notas)}. Motivo: {motivo}";
            var historial = string.IsNullOrEmpty(factura.Historial) ? linea : factura.Historial + Environment.NewLine + linea;
            await s.EjecutarAsync("UPDATE Facturas SET Historial = ?, Version = IIF(Version IS NULL, 1, Version + 1) WHERE IdFactura = ?", historial, factura.Id);
        }
        return Resultado<EstadoOrigen>.Correcto(completo ? EstadoOrigen.Completo : EstadoOrigen.Parcial);
    }
}
