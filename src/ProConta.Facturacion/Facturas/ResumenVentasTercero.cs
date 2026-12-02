namespace ProConta.Facturacion.Facturas;

/// <summary>
/// Cifras de la pestaña Ventas de la ficha del tercero (terceros/pantallas 2026-12-01), sin BD: lo facturado en el ejercicio de
/// trabajo frente al mismo periodo del anterior, lo pendiente de cobro y la base por mes de los dos ejercicios.
/// </summary>
public sealed record ResumenVentasTercero(
    int Ejercicio, decimal Facturado, decimal FacturadoAnterior, DateTime? Corte, decimal PendienteCobro, int Pendientes, int Devueltas, int Borradores,
    IReadOnlyList<decimal> PorMes, IReadOnlyList<decimal> PorMesAnterior)
{
    /// <summary>Variación porcentual frente al mismo periodo del ejercicio anterior; null si el anterior es cero.</summary>
    public decimal? Variacion => FacturadoAnterior == 0m ? null : Math.Round((Facturado - FacturadoAnterior) / Math.Abs(FacturadoAnterior) * 100m, 1);

    /// <summary>
    /// Calcula el resumen. Cuentan las facturas numeradas (no los borradores) por su fecha. Si el ejercicio de trabajo es el del
    /// día <paramref name="hoy"/>, se compara con el anterior hasta el mismo día y mes (<see cref="Corte"/>); si no, con el año entero.
    /// Las rectificativas restan. Pendiente de cobro: las facturas pendientes o devueltas de cualquier ejercicio.
    /// </summary>
    public static ResumenVentasTercero Calcular(IReadOnlyList<FilaFactura> facturas, IReadOnlyDictionary<int, SituacionCobro> cobros, int ejercicio, DateTime hoy)
    {
        DateTime? corte = hoy.Year == ejercicio ? hoy.Date : null;
        var numeradas = facturas.Where(f => !f.EsBorrador && f.FechaFactura is not null).ToList();
        bool EnPeriodo(DateTime fecha, int anio) => fecha.Year == anio && (corte is not { } c || (fecha.Month, fecha.Day).CompareTo((c.Month, c.Day)) <= 0);
        var actual = numeradas.Where(f => EnPeriodo(f.FechaFactura!.Value, ejercicio)).Sum(f => f.BaseImponible);
        var anterior = numeradas.Where(f => EnPeriodo(f.FechaFactura!.Value, ejercicio - 1)).Sum(f => f.BaseImponible);
        var porMes = new decimal[12];
        var porMesAnterior = new decimal[12];
        foreach (var f in numeradas)
        {
            var d = f.FechaFactura!.Value;
            if (d.Year == ejercicio) porMes[d.Month - 1] += f.BaseImponible;
            else if (d.Year == ejercicio - 1) porMesAnterior[d.Month - 1] += f.BaseImponible;
        }
        var porCobrar = facturas.Where(f => cobros.GetValueOrDefault(f.IdFactura) is SituacionCobro.Pendiente or SituacionCobro.Devuelta).ToList();
        return new ResumenVentasTercero(ejercicio, actual, anterior, corte, porCobrar.Sum(f => f.ImporteTotal),
            porCobrar.Count(f => cobros[f.IdFactura] == SituacionCobro.Pendiente), porCobrar.Count(f => cobros[f.IdFactura] == SituacionCobro.Devuelta),
            facturas.Count(f => f.EsBorrador), porMes, porMesAnterior);
    }
}
