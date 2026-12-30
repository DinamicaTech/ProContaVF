using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;

namespace ProConta.Contabilidad.Mayor;

/// <summary>
/// Periodo del mayor de todas las subcuentas (informes/informe-gestoria/mayor-en-excel): apuntes contabilizados del ejercicio de trabajo con fecha
/// contable entre <paramref name="Desde"/> y <paramref name="Hasta"/>, ambos incluidos, sin el asiento de cierre. Lo anterior a «Desde» y la apertura
/// forman el saldo anterior de cada subcuenta.
/// </summary>
public sealed record ParametrosMayorCompleto(DateTime Desde, DateTime Hasta)
{
    /// <summary>
    /// Por defecto, del 1 de enero al último día del último trimestre terminado (propietario 2026-12-30). En un ejercicio pasado, hasta el 31/12;
    /// en el año en curso sin ningún trimestre terminado, hasta hoy.
    /// </summary>
    public static ParametrosMayorCompleto PorDefecto(int ejercicio, DateTime hoy)
    {
        var inicio = new DateTime(ejercicio, 1, 1);
        if (hoy.Year > ejercicio) return new(inicio, new DateTime(ejercicio, 12, 31));
        if (hoy.Year < ejercicio) return new(inicio, inicio);
        var trimestre = (hoy.Month - 1) / 3; // trimestres terminados antes del de hoy
        var finTrimestreActual = new DateTime(ejercicio, trimestre * 3 + 3, 1).AddMonths(1).AddDays(-1);
        if (hoy.Date == finTrimestreActual) trimestre++;
        return trimestre == 0 ? new(inicio, hoy.Date) : new(inicio, new DateTime(ejercicio, trimestre * 3, 1).AddMonths(1).AddDays(-1));
    }

    /// <summary>Qué falla en el periodo para el ejercicio dado, con cómo arreglarlo; null si es válido.</summary>
    public string? Error(int ejercicio)
    {
        if (Desde.Date > Hasta.Date) return $"La fecha «Desde» ({Desde:dd/MM/yyyy}) es posterior a «Hasta» ({Hasta:dd/MM/yyyy}): cámbialas de orden.";
        if (Desde.Year != ejercicio || Hasta.Year != ejercicio)
            return $"Las dos fechas tienen que ser del ejercicio de trabajo ({ejercicio}): del 01/01/{ejercicio} al 31/12/{ejercicio}. Para otro año, cambia antes el ejercicio de trabajo.";
        return null;
    }
}

/// <summary>Un apunte contabilizado tal como se lee de la BD para el mayor completo.</summary>
public sealed record ApunteMayorCompleto(
    int IdAsiento, int Orden, int IdApunte, DateTime Fecha, byte TipoAsiento, string Cuenta, decimal Debe, decimal Haber, string Concepto, string? Documento, string? CentroCoste);

/// <summary>Una línea del mayor de una subcuenta: el apunte con su contrapartida (la regla de la pantalla Mayor) y el saldo acumulado.</summary>
public sealed record MovimientoMayorCompleto(
    DateTime Fecha, int Asiento, string Concepto, string? Documento, string Contrapartida, string NombreContrapartida, string CentroCoste,
    decimal Debe, decimal Haber, decimal Saldo, byte TipoAsiento = 0)
{
    /// <summary>Apunte de la regularización (grupos 6 y 7 contra la 129): no lleva centro de coste.</summary>
    public bool EsRegularizacion => TipoAsiento == 2;
}

/// <summary>
/// El mayor de una subcuenta: saldo anterior (la apertura y lo anterior a «Desde»), sumas del periodo, saldo final y movimientos en orden de fecha y asiento.
/// </summary>
public sealed record SubcuentaMayorCompleto(string Codigo, string Nombre, decimal SaldoAnterior, decimal Debe, decimal Haber, IReadOnlyList<MovimientoMayorCompleto> Movimientos)
{
    public decimal SaldoFinal => SaldoAnterior + Debe - Haber;
    public decimal SaldoDeudor => SaldoFinal > 0 ? SaldoFinal : 0m;
    public decimal SaldoAcreedor => SaldoFinal < 0 ? -SaldoFinal : 0m;
}

/// <summary>El mayor de todas las subcuentas del periodo, en orden de código, con los totales del periodo y el último asiento leído.</summary>
public sealed record ResultadoMayorCompleto(
    string RazonSocial, string? Nif, int Ejercicio, ParametrosMayorCompleto Parametros, IReadOnlyList<SubcuentaMayorCompleto> Subcuentas,
    IReadOnlyDictionary<string, string> NombresCuentas, int? UltimoAsiento, DateTime? FechaUltimoAsiento, DateTime Generado)
{
    public decimal TotalSaldoAnterior => Subcuentas.Sum(s => s.SaldoAnterior);
    public decimal TotalDebe => Subcuentas.Sum(s => s.Debe);
    public decimal TotalHaber => Subcuentas.Sum(s => s.Haber);
    public decimal TotalSaldoDeudor => Subcuentas.Sum(s => s.SaldoDeudor);
    public decimal TotalSaldoAcreedor => Subcuentas.Sum(s => s.SaldoAcreedor);
    public int NumeroApuntes => Subcuentas.Sum(s => s.Movimientos.Count);

    /// <summary>Apuntes de gastos e ingresos (grupos 6 y 7) sin centro de coste, sin contar la regularización.</summary>
    public int ApuntesSinCentro => Subcuentas.Where(s => s.Codigo[0] is '6' or '7')
        .Sum(s => s.Movimientos.Count(m => m.CentroCoste.Length == 0 && !m.EsRegularizacion));

    /// <summary>Línea de cabecera del libro.</summary>
    public string Descripcion => $"Ejercicio {Ejercicio} · del {Parametros.Desde:dd/MM/yyyy} al {Parametros.Hasta:dd/MM/yyyy} · sin el asiento de cierre";

    /// <summary>Nombre de una cuenta de agrupación (grupo, cuenta de 3 cifras): el del plan o el del PGC; vacío si no hay.</summary>
    public string NombreAgrupacion(string codigo) =>
        NombresCuentas.TryGetValue(codigo, out var n) && n.Length > 0 ? n
        : Balances.CalculadoraSumasYSaldos.NombresPgc.TryGetValue(codigo, out var p) ? p : "";
}

/// <summary>Cálculo del mayor completo a partir de los apuntes (sin BD; lo prueban las pruebas unitarias).</summary>
public static class CalculadoraMayorCompleto
{
    /// <summary>
    /// Reparte los apuntes por subcuenta. Entran los del ejercicio hasta «Hasta» sin el cierre (el llamador ya los filtra, pero aquí se vuelve a
    /// comprobar); la apertura y lo anterior a «Desde» van al saldo anterior. La contrapartida es la de la pantalla Mayor (<see cref="Contrapartidas"/>),
    /// con todas las líneas del asiento. Salen las subcuentas con saldo anterior o con movimientos.
    /// </summary>
    public static ResultadoMayorCompleto Calcular(string razonSocial, string? nif, int ejercicio, ParametrosMayorCompleto parametros,
        IReadOnlyList<ApunteMayorCompleto> apuntes, IReadOnlyDictionary<string, string> nombresPlan, DateTime generado)
    {
        var desde = parametros.Desde.Date;
        var hasta = parametros.Hasta.Date;
        var validos = apuntes.Where(a => a.Cuenta.Length > 0 && a.TipoAsiento != TiposAsientoMayor.Cierre && a.Fecha.Date <= hasta).ToList();
        var lineas = validos.GroupBy(a => a.IdAsiento)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<LineaContrapartida>)g.Select(a => new LineaContrapartida(a.IdAsiento, a.Orden, a.Cuenta, a.Debe, a.Haber, a.IdApunte)).ToList());

        string Nombre(string codigo) => nombresPlan.TryGetValue(codigo, out var n) && n.Length > 0 ? n : Balances.CalculadoraSumasYSaldos.FueraDelPlan;

        var subcuentas = new List<SubcuentaMayorCompleto>();
        foreach (var g in validos.GroupBy(a => a.Cuenta, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            static bool EsAnterior(ApunteMayorCompleto a, DateTime desde) => a.TipoAsiento == TiposAsientoMayor.Apertura || a.Fecha.Date < desde;
            var anterior = g.Where(a => EsAnterior(a, desde)).Sum(a => a.Debe - a.Haber);
            var saldo = anterior;
            var movimientos = new List<MovimientoMayorCompleto>();
            foreach (var a in g.Where(a => !EsAnterior(a, desde)).OrderBy(a => a.Fecha).ThenBy(a => a.IdAsiento).ThenBy(a => a.Orden))
            {
                saldo += a.Debe - a.Haber;
                var candidatas = Contrapartidas.Candidatas(a.Cuenta, a.Orden, a.Debe, lineas[a.IdAsiento]);
                var contrapartida = Contrapartidas.Texto(candidatas);
                movimientos.Add(new MovimientoMayorCompleto(a.Fecha.Date, a.IdAsiento, a.Concepto, a.Documento, contrapartida,
                    candidatas.Count == 1 ? Nombre(candidatas[0]) : "", a.CentroCoste ?? "", a.Debe, a.Haber, saldo, a.TipoAsiento));
            }
            if (anterior == 0m && movimientos.Count == 0) continue;
            subcuentas.Add(new SubcuentaMayorCompleto(g.Key, Nombre(g.Key), anterior, movimientos.Sum(m => m.Debe), movimientos.Sum(m => m.Haber), movimientos));
        }

        var ultimo = validos.Where(a => a.Fecha.Date >= desde || a.TipoAsiento == TiposAsientoMayor.Apertura)
            .OrderBy(a => a.Fecha).ThenBy(a => a.IdAsiento).LastOrDefault();
        return new ResultadoMayorCompleto(razonSocial, nif, ejercicio, parametros, subcuentas, nombresPlan, ultimo?.IdAsiento, ultimo?.Fecha.Date, generado);
    }

    /// <summary>Nombre del fichero, con el periodo y la hora de generación: «Mayor 2026 01-01 a 30-09 (20261230-1240).xlsx».</summary>
    public static string NombreFichero(ResultadoMayorCompleto r) =>
        string.Create(CultureInfo.InvariantCulture, $"Mayor {r.Ejercicio} {r.Parametros.Desde:dd-MM} a {r.Parametros.Hasta:dd-MM} ({r.Generado:yyyyMMdd-HHmm}).xlsx");
}

/// <summary>
/// Lee de la BD los apuntes contabilizados del ejercicio de trabajo hasta «Hasta» (sin el cierre, como el Mayor y sumas y saldos), con el centro de coste
/// de cada apunte y los nombres del plan, y calcula el mayor completo. Un número fijo de consultas, sea cual sea el número de apuntes.
/// </summary>
public sealed class GeneradorMayorCompleto(IBaseDatos bd)
{
    public async Task<ResultadoMayorCompleto> GenerarAsync(ContextoSociedadEjercicio contexto, string razonSocial, ParametrosMayorCompleto parametros,
        CancellationToken cancelacion = default)
    {
        if (parametros.Error(contexto.Ejercicio) is { } error) throw new InvalidOperationException(error);
        var (apuntes, nombres, nif) = await bd.EjecutarAsync(async s =>
        {
            var centros = new Dictionary<int, string>();
            foreach (var (id, texto) in await s.ConsultarAsync(
                         "SELECT IdCentroCoste, Codigo, Nombre FROM CentrosCoste WHERE IdSociedad = ?",
                         f => (f.Entero("IdCentroCoste"), CentrosCosteMayor.Texto(f.Texto("Codigo"), f.Texto("Nombre"))), contexto.IdSociedad))
                centros[id] = texto ?? $"Centro {id}";

            var a = await s.ConsultarAsync(
                "SELECT p.IdApunte, p.IdAsiento, p.Orden, p.CuentaContable, p.ImporteDebe, p.ImporteHaber, p.Descripcion, p.NumeroDocumento, p.IdCentroCoste, " +
                "a.FechaContable, a.TipoAsiento, a.Descripcion AS DescripcionAsiento " +
                "FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento " +
                $"WHERE a.IdSociedadEjercicio = ? AND a.EstadoAsiento = 1 AND a.TipoAsiento <> {TiposAsientoMayor.Cierre} AND a.FechaContable < ?",
                f =>
                {
                    var concepto = f.Texto("Descripcion") is { } d && d.Trim().Length > 0 ? d : f.Texto("DescripcionAsiento") ?? "";
                    return new ApunteMayorCompleto(f.Entero("IdAsiento"), f.EsNulo("Orden") ? 0 : Convert.ToInt32(f.Valor("Orden"), CultureInfo.InvariantCulture),
                        f.Entero("IdApunte"), f.Fecha("FechaContable").Date, Convert.ToByte(f.Valor("TipoAsiento") ?? 0, CultureInfo.InvariantCulture),
                        (f.Texto("CuentaContable") ?? "").Trim(), f.DecimalNulo("ImporteDebe") ?? 0m, f.DecimalNulo("ImporteHaber") ?? 0m, concepto.Trim(),
                        f.Texto("NumeroDocumento")?.Trim() is { Length: > 0 } doc ? doc : null,
                        f.EnteroNulo("IdCentroCoste") is int c ? centros.GetValueOrDefault(c, $"Centro {c}") : null);
                },
                contexto.IdSociedadEjercicio, parametros.Hasta.Date.AddDays(1));

            // Nombres como sumas y saldos: los del plan del ejercicio y, para las cuentas de hasta 4 cifras que falten, los del ejercicio más reciente que las tenga.
            var n = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (codigo, nombre) in await s.ConsultarAsync("SELECT Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ?",
                         f => ((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), contexto.IdSociedadEjercicio))
                if (codigo.Length > 0) n.TryAdd(codigo, nombre);
            foreach (var (codigo, nombre) in await s.ConsultarAsync(
                         "SELECT cc.Codigo, cc.Nombre FROM CuentasContables AS cc INNER JOIN SociedadesEjercicios AS se ON cc.IdSociedadEjercicio = se.IdSociedadEjercicio " +
                         "WHERE se.IdSociedad = ? AND Len(cc.Codigo) <= 4 ORDER BY se.Ejercicio DESC",
                         f => ((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), contexto.IdSociedad))
                if (codigo.Length > 0 && nombre.Length > 0 && !(n.TryGetValue(codigo, out var actual) && actual.Length > 0)) n[codigo] = nombre;

            var cif = (await s.ConsultarAsync("SELECT CIF FROM Sociedades WHERE IdSociedad = ?", f => f.Texto("CIF"), contexto.IdSociedad)).FirstOrDefault()?.Trim();
            return (a, (IReadOnlyDictionary<string, string>)n, cif is { Length: > 0 } ? cif : null);
        }, cancelacion);
        return CalculadoraMayorCompleto.Calcular(razonSocial, nif, contexto.Ejercicio, parametros, apuntes, nombres, DateTime.Now);
    }
}
