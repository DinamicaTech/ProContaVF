using ProConta.Datos.Persistencia;

namespace ProConta.Norma43.Conciliacion;

/// <summary>
/// Cuenta de partidas pendientes de aplicación (555) de cada cuenta bancaria (norma43/conciliacion 2026-11-29 09:40): donde «Contabilizar
/// pendientes» aparca los movimientos sin cuenta para que el banco quede cuadrado. Es la «cuenta puente» de la configuración contable de la
/// cuenta bancaria (ConfiguracionesContablesCuentaBancaria.IdIdentidadCuentaPuente), que la migración del ERP rellena con su
/// Cuenta555Temporal (p. ej. la 5550015 de La Caixa). Los traspasos entre bancos ya no la usan: van a la 5729999.
/// </summary>
public static class CuentaPendientesN43
{
    /// <summary>Origen de la imputación que aparca una línea en la 555 de su banco.</summary>
    public const string Origen = "PENDIENTE";

    /// <summary>Identidad contable de la 555 de pendientes de la cuenta bancaria en la fecha (o la vigente); null si no tiene.</summary>
    public static async Task<int?> IdentidadAsync(ISesionDatos s, int idCuentaBancaria, DateTime fecha)
    {
        ArgumentNullException.ThrowIfNull(s);
        var cfg = await s.ConsultarAsync(
            "SELECT IdIdentidadCuentaPuente, FechaDesde, FechaHasta FROM ConfiguracionesContablesCuentaBancaria WHERE IdCuentaBancaria = ? ORDER BY FechaDesde DESC",
            f => (Id: f.EnteroNulo("IdIdentidadCuentaPuente"), Desde: f.FechaNula("FechaDesde"), Hasta: f.FechaNula("FechaHasta")), idCuentaBancaria);
        var enFecha = cfg.FirstOrDefault(x => (x.Desde is null || x.Desde.Value.Date <= fecha.Date) && (x.Hasta is null || x.Hasta.Value.Date >= fecha.Date));
        return enFecha.Id ?? cfg.FirstOrDefault(x => x.Hasta is null).Id;
    }
}
