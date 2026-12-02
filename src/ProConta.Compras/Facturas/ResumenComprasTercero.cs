namespace ProConta.Compras.Facturas;

/// <summary>
/// Cifras de la pestaña Compras de la ficha del tercero (terceros/pantallas 2026-12-01), sin BD: el gasto (base) y el IVA soportado
/// del ejercicio de trabajo frente al mismo periodo del anterior, la media mensual, las facturas sin contabilizar y la base por mes.
/// </summary>
public sealed record ResumenComprasTercero(
    int Ejercicio, decimal Gasto, decimal GastoAnterior, decimal Iva, DateTime? Corte, decimal MediaMensual, int Centros, int SinContabilizar,
    IReadOnlyList<decimal> PorMes, IReadOnlyList<decimal> PorMesAnterior)
{
    /// <summary>Variación porcentual frente al mismo periodo del ejercicio anterior; null si el anterior es cero.</summary>
    public decimal? Variacion => GastoAnterior == 0m ? null : Math.Round((Gasto - GastoAnterior) / Math.Abs(GastoAnterior) * 100m, 1);

    /// <summary>
    /// Calcula el resumen con las facturas por su fecha. Si el ejercicio de trabajo es el del día <paramref name="hoy"/>, se compara
    /// con el anterior hasta el mismo día y mes (<see cref="Corte"/>) y la media se hace sobre los meses transcurridos; si no, con el
    /// año entero y entre 12. Las facturas sin importes no suman; las rectificativas (en negativo) restan.
    /// </summary>
    public static ResumenComprasTercero Calcular(IReadOnlyList<FilaFacturaCompra> facturas, int ejercicio, DateTime hoy)
    {
        DateTime? corte = hoy.Year == ejercicio ? hoy.Date : null;
        bool EnPeriodo(DateTime fecha, int anio) => fecha.Year == anio && (corte is not { } c || (fecha.Month, fecha.Day).CompareTo((c.Month, c.Day)) <= 0);
        var fechadas = facturas.Where(f => f.Fecha is not null).ToList();
        var actual = fechadas.Where(f => EnPeriodo(f.Fecha!.Value, ejercicio)).ToList();
        var gasto = actual.Sum(f => f.BaseImponible ?? 0m);
        var anterior = fechadas.Where(f => EnPeriodo(f.Fecha!.Value, ejercicio - 1)).Sum(f => f.BaseImponible ?? 0m);
        var porMes = new decimal[12];
        var porMesAnterior = new decimal[12];
        foreach (var f in fechadas)
        {
            var d = f.Fecha!.Value;
            if (d.Year == ejercicio) porMes[d.Month - 1] += f.BaseImponible ?? 0m;
            else if (d.Year == ejercicio - 1) porMesAnterior[d.Month - 1] += f.BaseImponible ?? 0m;
        }
        var meses = corte?.Month ?? 12;
        return new ResumenComprasTercero(ejercicio, gasto, anterior, actual.Sum(f => f.CuotaIva ?? 0m), corte, Math.Round(gasto / meses, 2),
            actual.Where(f => f.IdCentroCoste is not null).Select(f => f.IdCentroCoste).Distinct().Count(), facturas.Count(f => !f.Contabilizada), porMes, porMesAnterior);
    }
}
