namespace ProConta.Activos.Gestion;

/// <summary>
/// Indicadores de una cuenta corriente en el ejercicio de trabajo (activos/cuentas-corrientes 2026-11-28 21:50): el último saldo disponible de su
/// subcuenta del banco (rol «Valor del bien», la 572), su saldo medio y la rentabilidad, resultado entre saldo medio.
/// </summary>
/// <param name="Cuenta">Código de la subcuenta del banco en el ejercicio (si tiene varias, la primera).</param>
/// <param name="Saldo">Saldo deudor con todos los apuntes en firme del ejercicio, la apertura incluida (sin regularización ni cierre).</param>
/// <param name="FechaSaldo">Fecha del último apunte; null sin apuntes.</param>
/// <param name="SaldoMedio">Media del saldo de cada día entre <paramref name="Desde"/> y <paramref name="Hasta"/>, los dos incluidos; null sin días.</param>
/// <param name="Desde">El 1 de enero, o la fecha de apertura si es posterior.</param>
/// <param name="Hasta">Hoy, o el 31 de diciembre si el ejercicio ya ha terminado.</param>
public sealed record SaldoCuentaCorriente(string Cuenta, decimal Saldo, DateTime? FechaSaldo, decimal? SaldoMedio, DateTime Desde, DateTime Hasta)
{
    /// <summary>Días del periodo del saldo medio, los dos extremos incluidos (0 si no hay periodo).</summary>
    public int Dias => Hasta.Date >= Desde.Date ? (Hasta.Date - Desde.Date).Days + 1 : 0;

    /// <summary>Si el periodo cubre el ejercicio entero: la proyectada es la real.</summary>
    public bool EjercicioCompleto => Desde.Month == 1 && Desde.Day == 1 && Hasta.Month == 12 && Hasta.Day == 31 && Desde.Year == Hasta.Year;

    /// <summary>Resultado del ejercicio (ingresos − gastos) entre el saldo medio; null con saldo medio nulo, cero o negativo.</summary>
    public decimal? Rentabilidad(decimal resultado) => SaldoMedio is decimal m && m > 0m ? resultado / m : null;

    /// <summary>La rentabilidad llevada al año: × 365 / días del periodo; el ejercicio completo, la real.</summary>
    public decimal? Proyectada(decimal resultado) => Rentabilidad(resultado) is not decimal r ? null : EjercicioCompleto ? r : Dias > 0 ? r * 365m / Dias : null;

    /// <summary>
    /// Calcula el saldo, la fecha del último apunte y el saldo medio a partir de los movimientos (debe − haber) de la subcuenta en el ejercicio.
    /// </summary>
    /// <param name="ejercicio">Año del ejercicio de trabajo.</param>
    /// <param name="apertura">Fecha de apertura de la cuenta (la «compra» del activo); null = desde el 1 de enero.</param>
    /// <param name="hoy">Fecha de hoy (se pasa para poder probarlo).</param>
    public static SaldoCuentaCorriente Calcular(string cuenta, int ejercicio, IEnumerable<(DateTime Fecha, decimal Importe)> movimientos, DateTime? apertura, DateTime hoy)
    {
        var lista = movimientos.OrderBy(m => m.Fecha).ToList();
        var inicio = new DateTime(ejercicio, 1, 1);
        var fin = new DateTime(ejercicio, 12, 31);
        var desde = apertura is DateTime a && a.Date > inicio ? a.Date : inicio;
        var hasta = hoy.Date < fin ? hoy.Date : fin;
        var saldo = lista.Sum(m => m.Importe);
        DateTime? fecha = lista.Count > 0 ? lista[^1].Fecha.Date : null;
        decimal? medio = null;
        if (hasta >= desde)
        {
            // Saldo de cada día: lo anterior al periodo entra en el saldo del primer día; cada movimiento cuenta desde su fecha.
            var dias = (hasta - desde).Days + 1;
            var acumulado = lista.Where(m => m.Fecha.Date < desde).Sum(m => m.Importe);
            var suma = 0m;
            var i = lista.FindIndex(m => m.Fecha.Date >= desde);
            if (i < 0) i = lista.Count;
            for (var d = desde; d <= hasta; d = d.AddDays(1))
            {
                while (i < lista.Count && lista[i].Fecha.Date == d) acumulado += lista[i++].Importe;
                suma += acumulado;
            }
            medio = suma / dias;
        }
        return new SaldoCuentaCorriente(cuenta, saldo, fecha, medio, desde, hasta);
    }
}
