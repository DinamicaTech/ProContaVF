using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Norma43.Conciliacion;

/// <summary>
/// La línea Norma 43 sigue a su asiento (norma43/conciliacion 2026-11-29 09:30): al cambiar a mano la subcuenta de un apunte del
/// asiento de una línea (ContabilizacionesLineaExtracto no anulada, también los del ERP), la imputación vigente de la línea con esa
/// subcuenta pasa a la nueva, para que volver a contabilizar la línea no deshaga el cambio. El banco no se toca (el motor ya no deja
/// cambiar la 572 de un automático); un apunte sin imputación con su cuenta deja el asiento como modificado a mano.
/// </summary>
public sealed class OrigenAsientoN43 : IOrigenAsiento
{
    public async Task<Resultado<EstadoOrigen>> AplicarCambiosCuentaAsync(ISesionDatos s, Asiento asiento, IReadOnlyList<CambioCuentaOrigen> cambios, string actor, string motivo, DateTime ahora)
    {
        var lineas = await s.ConsultarAsync("SELECT IdLineaExtractoBancario FROM ContabilizacionesLineaExtracto WHERE IdAsiento = ? AND Estado <> 'ANULADA'",
            f => f.Entero("IdLineaExtractoBancario"), asiento.IdAsiento);
        if (lineas.Count == 0) return Resultado<EstadoOrigen>.Correcto(EstadoOrigen.NoEsMio);
        var completo = true;
        foreach (var c in cambios)
        {
            var antigua = await Identidad(s, asiento.Contexto.IdSociedadEjercicio, c.CuentaAnterior.Trim());
            var nueva = await Identidad(s, asiento.Contexto.IdSociedadEjercicio, c.CuentaNueva.Trim());
            if (antigua is null || nueva is null) { completo = false; continue; }
            var cambiadas = 0;
            foreach (var linea in lineas.Distinct())
            {
                // Sacarla de la 555 de pendientes desde el Mayor es ponerle su cuenta a mano (norma43/conciliacion 2026-11-29 09:40): deja de estar
                // aparcada y «Reasignar por palabras clave» ya no la toca.
                await s.EjecutarAsync(
                    "UPDATE ImputacionesLineaExtractoBancario SET Origen = ? WHERE IdLineaExtractoBancario = ? AND IdIdentidadContable = ? AND Estado <> 'DESCARTADA' AND Origen = ?",
                    "MANUAL", linea, antigua.Value, CuentaPendientesN43.Origen);
                cambiadas += await s.EjecutarAsync(
                    "UPDATE ImputacionesLineaExtractoBancario SET IdIdentidadContable = ? WHERE IdLineaExtractoBancario = ? AND IdIdentidadContable = ? AND Estado <> 'DESCARTADA'",
                    nueva.Value, linea, antigua.Value);
            }
            if (cambiadas == 0) completo = false;
        }
        return Resultado<EstadoOrigen>.Correcto(completo ? EstadoOrigen.Completo : EstadoOrigen.Parcial);
    }

    private static async Task<int?> Identidad(ISesionDatos s, int idSociedadEjercicio, string codigo) =>
        await s.EscalarAsync("SELECT IdIdentidadContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", idSociedadEjercicio, codigo) is { } v and not DBNull
            ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
}
