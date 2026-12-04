using System.Globalization;

namespace ProConta.Contabilidad.Dividendos;

/// <summary>
/// Configuración de los dividendos del ejercicio (organizacion/sociedades-ejercicios, esquema 62): % de retención y cuenta de reservas de la que
/// salen; vacías, 19 % y 1130000.
/// </summary>
public sealed record ConfiguracionDividendos(decimal PorcentajeRetencion, string CuentaReservas, string? CuentaAnticipos = null)
{
    public const decimal RetencionDefecto = 19m;
    public const string ReservasDefecto = "1130000";

    public static ConfiguracionDividendos Defecto { get; } = new(RetencionDefecto, ReservasDefecto);

    /// <param name="anticipos">Cuenta de anticipos de dividendos del ejercicio (opcional, esquema 98; vacía: no se ofrece imputar anticipos).</param>
    public static ConfiguracionDividendos Con(decimal? porcentaje, string? cuenta, string? anticipos = null) => new(
        porcentaje is decimal p ? p : RetencionDefecto,
        string.IsNullOrWhiteSpace(cuenta) ? ReservasDefecto : cuenta.Trim(),
        string.IsNullOrWhiteSpace(anticipos) ? null : anticipos.Trim());
}

/// <summary>
/// Un socio en el cálculo del reparto: su nombre, su %, sus dos subcuentas, lo que percibe (neto) y lo que ya tiene pagado a cuenta sin imputar
/// (los pagos de su 526 y, si es el socio del anticipo, el anticipo que se imputa).
/// </summary>
public sealed record SocioCalculoDividendos(int IdSocio, string Nombre, decimal Participacion, string CuentaDividendos, string CuentaRetencion, decimal Neto, decimal Pagado = 0m);

/// <summary>
/// Resultado de un socio: neto, bruto y retención; <see cref="PagadoACuenta"/> es lo pagado a cuenta que este reparto imputa (como mucho, el neto) y
/// <see cref="Pendiente"/> lo que queda por pagarle (en el Haber de su 526). <see cref="AnticipoImputado"/>: su parte del anticipo de la cuenta de
/// anticipos (ya incluida en lo pagado a cuenta).
/// </summary>
public sealed record ResultadoSocioDividendos(int IdSocio, string Nombre, decimal Participacion, string CuentaDividendos, string CuentaRetencion,
    decimal Neto, decimal Bruto, decimal Retencion, decimal PagadoACuenta = 0m, decimal AnticipoImputado = 0m)
{
    public decimal Pendiente => Neto - PagadoACuenta;
}

/// <summary>
/// Anticipo de dividendos de otra cuenta (la 551 del ejercicio, contabilidad/procesos/aplicacion-resultado 2026-12-04 14:25) que el reparto imputa:
/// con <see cref="IdSocio"/>, todo a ese socio; sin él («Todos, por participación»), repartido por el % de los socios del reparto con el resto mayor al
/// céntimo (<see cref="CalculoDividendos.PartesAnticipo"/>). Cada socio lleva su parte al Debe de su 526 y cuenta como pagado suyo; la cuenta de anticipos
/// va al Haber por <see cref="Importe"/>.
/// </summary>
public sealed record AnticipoDividendos(string Cuenta, int? IdSocio, decimal Importe)
{
    /// <summary>Si se reparte entre todos los socios del reparto por su participación.</summary>
    public bool PorParticipacion => IdSocio is null;
}

/// <summary>Una línea del asiento propuesto.</summary>
public sealed record LineaDividendos(string Cuenta, decimal Debe, decimal Haber, string Concepto);

/// <summary>
/// El asiento de un socio en el reparto (contabilidad/procesos/aplicacion-resultado 2026-12-04 18:10): «Reparto de dividendos &lt;fecha&gt; &lt;socio&gt;», con
/// sus líneas; cuadra solo.
/// </summary>
public sealed record AsientoDividendos(int IdSocio, string Socio, string Descripcion, IReadOnlyList<LineaDividendos> Lineas)
{
    public decimal TotalDebe => Lineas.Sum(l => l.Debe);
    public decimal TotalHaber => Lineas.Sum(l => l.Haber);
}

/// <summary>
/// Propuesta de reparto: los socios con sus importes, un asiento por socio (<see cref="Asientos"/>, cada uno cuadrado) y los avisos.
/// <see cref="Lineas"/> son las líneas de todos los asientos seguidas, en el orden de los asientos.
/// </summary>
public sealed record PropuestaDividendos(DateTime Fecha, decimal PorcentajeRetencion, string CuentaReservas, IReadOnlyList<ResultadoSocioDividendos> Socios,
    IReadOnlyList<AsientoDividendos> Asientos, IReadOnlyList<string> Avisos, AnticipoDividendos? Anticipo = null)
{
    public IReadOnlyList<LineaDividendos> Lineas => Asientos.SelectMany(a => a.Lineas).ToList();

    public decimal Neto => Socios.Sum(s => s.Neto);
    public decimal PagadoACuenta => Socios.Sum(s => s.PagadoACuenta);
    public decimal Pendiente => Socios.Sum(s => s.Pendiente);
    public decimal Bruto => Socios.Sum(s => s.Bruto);
    public decimal Retencion => Socios.Sum(s => s.Retencion);
    public decimal TotalDebe => Lineas.Sum(l => l.Debe);
    public decimal TotalHaber => Lineas.Sum(l => l.Haber);
}

/// <summary>
/// Cálculo del reparto de dividendos, sin BD (contabilidad/procesos/aplicacion-resultado 2026-11-16 17:55). Por socio:
/// bruto = neto / (1 − retención) redondeado a dos decimales (al alza en el medio céntimo, AwayFromZero) y retención = bruto − neto; el
/// total es la suma de los socios, así que cuadra al céntimo. Un asiento por socio con la fecha del reparto (2026-12-04 18:10): la cuenta de
/// origen al Debe por su bruto, su 526 al Haber por el bruto, su 526 al Debe y su 4751 al Haber por la retención y, si tiene parte del anticipo,
/// su 526 al Debe y la cuenta de anticipos al Haber por esa parte.
/// </summary>
public static class CalculoDividendos
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Bruto de un neto con la retención en porcentaje (19 = 19 %), al céntimo.</summary>
    public static decimal Bruto(decimal neto, decimal porcentajeRetencion)
    {
        if (porcentajeRetencion is < 0m or >= 100m) throw new ArgumentOutOfRangeException(nameof(porcentajeRetencion), "La retención va de 0 a menos de 100 %.");
        return Math.Round(neto / (1m - porcentajeRetencion / 100m), 2, MidpointRounding.AwayFromZero);
    }

    public static string Descripcion(DateTime fecha) => $"Reparto de dividendos {fecha.ToString("dd/MM/yyyy", Es)}";

    public static string ConceptoBruto(DateTime fecha, string socio) => $"{Descripcion(fecha)} {socio}".Trim();

    public static string ConceptoRetencion(DateTime fecha, string socio) => $"Retención dividendos {fecha.ToString("dd/MM/yyyy", Es)} {socio}".Trim();

    /// <summary>Concepto de la imputación del anticipo: «Imputación del anticipo de la 5510001 Socia Uno» (sin socio, la línea de la cuenta de anticipos).</summary>
    public static string ConceptoAnticipo(string cuenta, string? socio = null) => $"Imputación del anticipo de la {cuenta} {socio}".Trim();

    /// <summary>
    /// Parte del anticipo de cada socio (solo los que tienen parte): con socio elegido, todo para él si está entre <paramref name="socios"/>; «Todos, por
    /// participación», el importe repartido por el % de <paramref name="socios"/> con <see cref="Repartir"/> (49.113,81 al 50 % = 24.556,91 + 24.556,90).
    /// <paramref name="socios"/> son los que entran en el reparto, en el orden de la ficha (el orden decide a quién va el céntimo del resto si empatan).
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> PartesAnticipo(AnticipoDividendos? anticipo, IReadOnlyList<(int IdSocio, decimal Participacion)> socios)
    {
        ArgumentNullException.ThrowIfNull(socios);
        var r = new Dictionary<int, decimal>();
        if (anticipo is not { Importe: > 0m } a || socios.Count == 0) return r;
        if (a.IdSocio is int id)
        {
            if (socios.Any(s => s.IdSocio == id)) r[id] = a.Importe;
            return r;
        }
        var partes = Repartir(a.Importe, socios.Select(s => s.Participacion).ToList());
        for (var i = 0; i < socios.Count; i++)
            if (partes[i] != 0m) r[socios[i].IdSocio] = r.GetValueOrDefault(socios[i].IdSocio) + partes[i];
        return r;
    }

    /// <summary>
    /// Calcula los importes y el asiento. Los socios con neto cero no salen. <paramref name="saldoReservas"/>: saldo acreedor de la cuenta de
    /// reservas a la fecha (null: no se comprueba); <paramref name="sumaParticipaciones"/>: suma de los % de los socios activos (null: no se comprueba).
    /// <paramref name="anticipo"/>: anticipo de la cuenta de anticipos que se imputa a un socio o a todos por participación (<see cref="PartesAnticipo"/>
    /// entre los socios con neto): en el asiento de cada socio, su 526 al Debe y la cuenta de anticipos al Haber por su parte; la parte de cada socio tiene
    /// que venir ya sumada en su <see cref="SocioCalculoDividendos.Pagado"/>.
    /// </summary>
    public static PropuestaDividendos Calcular(DateTime fecha, ConfiguracionDividendos config, IReadOnlyList<SocioCalculoDividendos> socios,
        decimal? saldoReservas = null, decimal? sumaParticipaciones = null, AnticipoDividendos? anticipo = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(socios);
        var r = config.PorcentajeRetencion;
        var entran = socios.Where(s => s.Neto != 0m).ToList();
        var partes = PartesAnticipo(anticipo, entran.Select(s => (s.IdSocio, s.Participacion)).ToList());
        var conAnticipo = partes.Count > 0 ? anticipo : null;
        var resultados = entran.Select(s =>
        {
            var neto = Math.Round(s.Neto, 2, MidpointRounding.AwayFromZero);
            var bruto = Bruto(neto, r);
            var imputado = Math.Max(0m, Math.Min(s.Pagado, neto));
            return new ResultadoSocioDividendos(s.IdSocio, s.Nombre, s.Participacion, s.CuentaDividendos, s.CuentaRetencion, neto, bruto, bruto - neto, imputado,
                partes.GetValueOrDefault(s.IdSocio));
        }).ToList();
        var asientos = new List<AsientoDividendos>();
        var avisos = new List<string>();
        foreach (var s in resultados)
        {
            // Un asiento por socio (2026-12-04 18:10): no se mezclan en un asiento los dividendos de dos socios.
            var lineas = new List<LineaDividendos>
            {
                new(config.CuentaReservas, s.Bruto, 0m, ConceptoBruto(fecha, s.Nombre)),
                new(s.CuentaDividendos, 0m, s.Bruto, ConceptoBruto(fecha, s.Nombre)),
            };
            if (s.Retencion != 0m)
            {
                lineas.Add(new(s.CuentaDividendos, s.Retencion, 0m, ConceptoRetencion(fecha, s.Nombre)));
                lineas.Add(new(s.CuentaRetencion, 0m, s.Retencion, ConceptoRetencion(fecha, s.Nombre)));
            }
            if (conAnticipo is { } ant && s.AnticipoImputado != 0m)
            {
                lineas.Add(new(s.CuentaDividendos, s.AnticipoImputado, 0m, ConceptoAnticipo(ant.Cuenta, s.Nombre)));
                lineas.Add(new(ant.Cuenta, 0m, s.AnticipoImputado, ConceptoAnticipo(ant.Cuenta, s.Nombre)));
            }
            asientos.Add(new AsientoDividendos(s.IdSocio, s.Nombre, ConceptoBruto(fecha, s.Nombre), lineas));
        }
        if (resultados.Any(x => x.Neto < 0m))
            avisos.Add("Algún socio tiene un neto negativo: el reparto le cargaría dividendos en lugar de abonárselos. Revisa sus importes.");
        var bruto = resultados.Sum(x => x.Bruto);
        if (saldoReservas is decimal saldo && bruto > saldo)
            avisos.Add($"La cuenta de reservas {config.CuentaReservas} tiene {Euros(saldo)} a la fecha y el reparto saca {Euros(bruto)}: quedaría con saldo deudor. " +
                "Revisa el importe o la cuenta de reservas del ejercicio (Parámetros y tablas › Ejercicios).");
        if (sumaParticipaciones is decimal suma && suma != 100m)
            avisos.Add($"Las participaciones de los socios activos suman {suma.ToString("0.####", Es)} % y no 100 %. Revísalas en la ficha de cada socio (Roles › Socio).");
        // Solo con pagos a cuenta: sin ellos, todo el neto queda por pagar como siempre y el aviso sobra.
        foreach (var s in resultados.Where(x => x.Pendiente > 0m && resultados.Any(r => r.PagadoACuenta > 0m)))
            avisos.Add($"A {s.Nombre} le quedan {Euros(s.Pendiente)} netos por pagar: quedan en el Haber de su {s.CuentaDividendos} y se pagan desde Líneas N43 con " +
                "clic derecho sobre el cargo del banco › «Pago de dividendos…».");
        foreach (var s in socios.Where(x => x.Neto > 0m && x.Pagado > Math.Round(x.Neto, 2, MidpointRounding.AwayFromZero)))
            avisos.Add($"{s.Nombre} tiene pagados {Euros(s.Pagado)} a cuenta y su neto es {Euros(s.Neto)}: el exceso de {Euros(s.Pagado - s.Neto)} sigue en su " +
                $"{s.CuentaDividendos} para el siguiente reparto. Si debe imputarse ahora, sube su neto.");
        return new PropuestaDividendos(fecha.Date, r, config.CuentaReservas, resultados, asientos, avisos, conAnticipo);
    }

    /// <summary>
    /// Neto propuesto «Ajustar a la participación» (contabilidad/procesos/aplicacion-resultado 2026-12-04 10:05 Q1): el total es el mayor de
    /// (pagado del socio / su peso), con el peso = su % entre la suma de los % de los socios dados, y se reparte por participación con el resto mayor
    /// al céntimo (<see cref="Repartir"/>). Si el reparto al céntimo deja a algún socio por debajo de lo que tiene pagado, sube el total céntimo a
    /// céntimo. Así ningún socio recibe menos de lo que ya cobró y el reparto respeta la participación; lo que falta a los demás queda pendiente de pago.
    /// Si lo pagado ya guarda la participación con un céntimo de margen por socio (<see cref="GuardaLaParticipacion"/>, 2026-12-04 14:25), propone
    /// neto = pagado: 24.556,91 + 24.556,90 al 50 % no deja 0,01 pendiente.
    /// </summary>
    public static IReadOnlyList<decimal> AjustarAParticipacion(IReadOnlyList<decimal> pagados, IReadOnlyList<decimal> participaciones)
    {
        ArgumentNullException.ThrowIfNull(pagados);
        ArgumentNullException.ThrowIfNull(participaciones);
        if (pagados.Count != participaciones.Count) throw new ArgumentException("Un pagado por participación.", nameof(pagados));
        if (pagados.Count == 0) return [];
        if (pagados.All(p => p >= 0m) && pagados.Sum() > 0m && GuardaLaParticipacion(pagados, participaciones)) return pagados.ToList();
        var pesos = participaciones.Sum() is > 0m && participaciones.All(p => p >= 0m) ? participaciones : participaciones.Select(_ => 1m).ToList();
        var suma = pesos.Sum();
        var total = 0m;
        for (var i = 0; i < pagados.Count; i++)
            if (pesos[i] > 0m && pagados[i] > 0m) total = Math.Max(total, pagados[i] * suma / pesos[i]);
        total = Math.Ceiling(total * 100m) / 100m;
        var partes = Repartir(total, pesos);
        for (var k = 0; k < 1000 && partes.Select((p, i) => p < pagados[i]).Any(x => x); k++)
            partes = Repartir(total += 0.01m, pesos);
        return partes;
    }

    /// <summary>
    /// Si unos netos guardan la participación: son el reparto por % de su suma, con un céntimo de margen por socio (el resto mayor). Sin socios o
    /// con un solo socio, sí.
    /// </summary>
    public static bool GuardaLaParticipacion(IReadOnlyList<decimal> netos, IReadOnlyList<decimal> participaciones)
    {
        ArgumentNullException.ThrowIfNull(netos);
        ArgumentNullException.ThrowIfNull(participaciones);
        if (netos.Count <= 1) return true;
        var esperado = Repartir(netos.Sum(), participaciones);
        return netos.Zip(esperado).All(x => Math.Abs(x.First - x.Second) <= 0.01m);
    }

    /// <summary>
    /// Reparte un importe en céntimos en proporción a unos pesos (los % de participación), por el método del resto mayor: la suma de las partes es
    /// exactamente el total. Devuelve una parte por peso, en el mismo orden (cero si no le toca nada). Sin pesos o con suma cero, todo a partes iguales.
    /// </summary>
    public static IReadOnlyList<decimal> Repartir(decimal total, IReadOnlyList<decimal> pesos)
    {
        ArgumentNullException.ThrowIfNull(pesos);
        if (pesos.Count == 0) return [];
        var usados = pesos.Sum() is var suma && suma > 0m && pesos.All(p => p >= 0m) ? pesos : pesos.Select(_ => 1m).ToList();
        var sumaUsada = usados.Sum();
        var centimos = (long)Math.Round(total * 100m, 0, MidpointRounding.AwayFromZero);
        var partes = usados.Select((p, i) => { var exacto = centimos * p / sumaUsada; var b = Math.Truncate(exacto); return (Base: (long)b, Resto: exacto - b, i); }).ToList();
        var falta = centimos - partes.Sum(p => p.Base);
        var orden = (falta >= 0 ? partes.OrderByDescending(p => p.Resto) : partes.OrderBy(p => p.Resto)).ThenBy(p => p.i).Select(p => p.i).ToList();
        var extra = new long[partes.Count];
        for (var k = 0; k < Math.Abs(falta); k++) extra[orden[k % orden.Count]] += Math.Sign(falta);
        return partes.Select(p => (p.Base + extra[p.i]) / 100m).ToList();
    }

    private static string Euros(decimal v) => v.ToString("#,##0.00", Es) + " €";
}
