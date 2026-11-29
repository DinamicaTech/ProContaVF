using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.Facturas;

/// <summary>
/// La factura de compra sigue a su asiento (compras/factura-compra 2026-11-29 09:30): al cambiar a mano la subcuenta del apunte de
/// gasto del asiento vigente de la factura (FacturasCompra.IdAsientoContable, también en las migradas del ERP), cambia la cuenta de
/// gasto de la factura, y con ella la que se propone para la siguiente factura del proveedor. No se admite pasar el gasto entre el
/// grupo 2 y otro grupo: cambiaría si es bien de inversión, que consta en el libro de IVA y en el 303; se cambia en la factura. La
/// cuenta del proveedor, el IVA y las retenciones no se llevan: el asiento queda como modificado a mano.
/// </summary>
public sealed class OrigenAsientoCompras : IOrigenAsiento
{
    public async Task<Resultado<EstadoOrigen>> AplicarCambiosCuentaAsync(ISesionDatos s, Asiento asiento, IReadOnlyList<CambioCuentaOrigen> cambios, string actor, string motivo, DateTime ahora)
    {
        var factura = await s.ConsultarPrimeroAsync("SELECT IdRegistro, IdProveedor, ConceptoGasto, NumeroFactura FROM FacturasCompra WHERE IdAsientoContable = ?",
            f => (Id: f.Entero("IdRegistro"), Proveedor: f.EnteroNulo("IdProveedor"), Gasto: (f.Texto("ConceptoGasto") ?? "").Trim(), Numero: (f.Texto("NumeroFactura") ?? "").Trim()),
            asiento.IdAsiento);
        if (factura.Id == 0) return Resultado<EstadoOrigen>.Correcto(EstadoOrigen.NoEsMio);
        if (factura.Gasto.Length == 0) return Resultado<EstadoOrigen>.Correcto(EstadoOrigen.Parcial);
        // Con varios tipos de IVA el gasto va en varios apuntes de la misma cuenta: se comparan todos con el gasto original de la factura.
        var deGasto = cambios.Where(c => c.CuentaAnterior.Trim() == factura.Gasto).ToList();
        var nuevas = deGasto.Select(c => c.CuentaNueva.Trim()).Distinct().ToList();
        // La factura solo sigue al asiento si todos los apuntes de gasto pasan a una misma cuenta.
        var apuntesGasto = asiento.Apuntes.Where(a => a.CodigoCuenta.Trim() == factura.Gasto).Select(a => a.Orden).ToHashSet();
        var completo = deGasto.Count == cambios.Count && nuevas.Count == 1 && apuntesGasto.SetEquals(deGasto.Select(c => c.Orden));
        foreach (var nueva in nuevas)
            if (FacturaCompra.EsBienInversion(factura.Gasto) != FacturaCompra.EsBienInversion(nueva))
                return Resultado<EstadoOrigen>.Fallo(new Error("Compras.CambioBienInversion",
                    $"El gasto de la factura {factura.Numero} no puede pasar de {factura.Gasto} a {nueva} desde el asiento.", $"Asiento {asiento.IdAsiento}",
                    "Entre el grupo 2 y otro grupo cambia si la compra es un bien de inversión, que consta en el libro de IVA y va en otras casillas del 303.",
                    "Cambia la cuenta de gasto en la propia factura de compra (Compras › Facturas recibidas): rehace el asiento y el libro de IVA."));
        if (nuevas.Count == 1 && apuntesGasto.SetEquals(deGasto.Select(c => c.Orden)))
        {
            var nueva = nuevas[0];
            await s.EjecutarAsync("UPDATE FacturasCompra SET ConceptoGasto = ?, Version = IIF(Version IS NULL, 1, Version + 1) WHERE IdRegistro = ?", nueva, factura.Id);
            // La cuenta de gasto por defecto del proveedor (la de su última factura), si era la antigua, pasa a la nueva.
            if (factura.Proveedor is int proveedor
                && await Identidad(s, asiento.Contexto.IdSociedadEjercicio, factura.Gasto) is int antigua
                && await Identidad(s, asiento.Contexto.IdSociedadEjercicio, nueva) is int identidad)
                await s.EjecutarAsync("UPDATE CuentasProveedoresSociedad SET IdIdentidadGastoDefecto = ? WHERE IdProveedor = ? AND IdSociedad = ? AND IdIdentidadGastoDefecto = ?",
                    identidad, proveedor, asiento.Contexto.IdSociedad, antigua);
        }
        return Resultado<EstadoOrigen>.Correcto(completo ? EstadoOrigen.Completo : EstadoOrigen.Parcial);
    }

    private static async Task<int?> Identidad(ISesionDatos s, int idSociedadEjercicio, string codigo) =>
        await s.EscalarAsync("SELECT IdIdentidadContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", idSociedadEjercicio, codigo) is { } v and not DBNull
            ? Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture) : null;
}
