namespace ProConta.Contabilidad.Impuestos;

/// <summary>
/// Estimación del Impuesto sobre Sociedades para el informe de la gestoría (informes/informe-gestoria): el cálculo del proceso
/// (<see cref="CalculoImpuestoSociedades"/>) con lo contabilizado hasta el corte y con todo lo del ejercicio.
/// </summary>
/// <param name="Corte">Último día de la primera columna (fin del trimestre del informe).</param>
/// <param name="CuentasPagosFraccionados">Subcuentas 473 de los pagos fraccionados (modelo 202); las demás son retenciones.</param>
/// <param name="UltimoAsiento">Fecha del último asiento anterior al 31/12.</param>
/// <param name="Contabilizado">Cuándo se contabilizó el impuesto; null si aún no.</param>
public sealed record EstimacionImpuestoSociedades(DateTime Corte, DatosImpuestoSociedades DatosCorte, PropuestaImpuestoSociedades AlCorte,
    DatosImpuestoSociedades DatosAnio, PropuestaImpuestoSociedades Anio, IReadOnlyList<string> CuentasPagosFraccionados, DateTime? UltimoAsiento,
    DateTime? Contabilizado, bool EjercicioTerminado)
{
    /// <summary>
    /// Parte del saldo de una 473 que viene del asiento de apertura y no se ha traspasado ni aplicado: el saldo de apertura menos los apuntes sin
    /// pagador de signo contrario, sin pasar de cero.
    /// </summary>
    public static decimal SaldoAnterior(DatosImpuestoSociedades datos, string cuenta)
    {
        var apuntes = (datos.ApuntesRetencion ?? []).Where(a => a.Cuenta == cuenta && a.Pagador is null).ToList();
        var apertura = apuntes.Where(a => a.Texto == ServicioImpuestoSociedades.TextoSaldoAnterior).Sum(a => a.Importe);
        if (apertura == 0m) return 0m;
        var contrario = apuntes.Where(a => a.Texto != ServicioImpuestoSociedades.TextoSaldoAnterior && Math.Sign(a.Importe) == -Math.Sign(apertura)).Sum(a => a.Importe);
        return Math.Abs(contrario) >= Math.Abs(apertura) ? 0m : apertura + contrario;
    }
}
