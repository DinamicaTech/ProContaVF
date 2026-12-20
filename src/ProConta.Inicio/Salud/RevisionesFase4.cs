using static ProConta.Inicio.Salud.CalendarioFiscal;

namespace ProConta.Inicio.Salud;

/// <summary>Cada cuánto amortiza la sociedad, deducido de sus asientos de amortización.</summary>
public enum PeriodicidadAmortizacion { Mensual, Trimestral, Anual }

/// <summary>
/// Amortizaciones (activos; pantalla-de-inicio 2026-11-15 16:37): fila «Amortizaciones» de «Estado de los periodos» y aviso de
/// atención cuando un periodo ya cerrado del ejercicio no tiene asiento de amortización (apuntes en una 68 contra una 28,
/// contabilizado, sin apertura, regularización ni cierre). Solo si la sociedad tiene activos amortizables (marcados como amortizables,
/// propios y sin dar de baja) o amortizó en el ejercicio o en el anterior. La periodicidad por defecto es anual (propietario
/// 2026-11-15 17:31); solo es otra cuando los asientos la muestran claramente (ver <see cref="Deducir"/>): primero los del ejercicio y,
/// si no la muestran, los del anterior. Un periodo está cerrado cuando ha terminado su último mes.
/// </summary>
public sealed class RevisionAmortizaciones : IRevisionSalud
{
    public string Clave => "amortizaciones";
    public string Nombre => "Amortizaciones contabilizadas";
    public string Nodo => "activos";

    private static readonly DestinoSalud Destino = new(PantallaSalud.Amortizacion, "Contabilidad › Procesos contables › Fin de ejercicio › Amortización de activos");

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c)
    {
        var ejercicios = ctx.Ejercicios.Where(e => e.Ejercicio == ctx.Ejercicio.Ejercicio || e.Ejercicio == ctx.Ejercicio.Ejercicio - 1).ToList();
        var asientos = await fuente.AmortizacionesAsync(ejercicios, c);
        var activos = await fuente.ActivosAmortizablesAsync(ctx.IdSociedad, c);
        var configurada = Leer(await fuente.PeriodicidadAmortizacionAsync(ctx.Ejercicio, c));
        return Evaluar(ctx.Ejercicio.Ejercicio, asientos, activos, ctx.Hoy, configurada);
    }

    /// <summary>
    /// Periodicidad que muestran claramente los meses en que se amortiza, o null si no muestran ninguna: anual si todos son de
    /// diciembre; mensual si hay asientos en dos meses seguidos; trimestral si hay asientos en dos o más fines de trimestre y en
    /// ningún otro mes. Un asiento suelto en otro mes (una baja, una corrección) no cambia la periodicidad.
    /// </summary>
    public static PeriodicidadAmortizacion? Deducir(IEnumerable<int> meses)
    {
        var m = meses.Distinct().Order().ToList();
        if (m.Count == 0) return null;
        if (m.All(x => x == 12)) return PeriodicidadAmortizacion.Anual;
        if (m.Zip(m.Skip(1)).Any(p => p.Second - p.First == 1)) return PeriodicidadAmortizacion.Mensual;
        if (m.Count >= 2 && m.All(x => x % 3 == 0)) return PeriodicidadAmortizacion.Trimestral;
        return null;
    }

    /// <summary>Periodicidad de unos meses: la que muestran claramente o, si no, anual (la periodicidad por defecto).</summary>
    public static PeriodicidadAmortizacion Periodicidad(IEnumerable<int> meses) => Deducir(meses) ?? PeriodicidadAmortizacion.Anual;

    /// <summary>Periodicidad del parámetro del ejercicio (ANUAL, TRIMESTRAL o MENSUAL); null si no está configurada.</summary>
    public static PeriodicidadAmortizacion? Leer(string? texto) => (texto ?? "").Trim().ToUpperInvariant() switch
    {
        "ANUAL" => PeriodicidadAmortizacion.Anual,
        "TRIMESTRAL" => PeriodicidadAmortizacion.Trimestral,
        "MENSUAL" => PeriodicidadAmortizacion.Mensual,
        _ => null,
    };

    public static string Texto(PeriodicidadAmortizacion p) => p switch
    {
        PeriodicidadAmortizacion.Mensual => "mensual",
        PeriodicidadAmortizacion.Trimestral => "trimestral",
        _ => "anual",
    };

    private sealed record Periodo(int Desde, int Hasta, string Nombre);

    /// <summary>
    /// <paramref name="configurada"/>: la periodicidad del parámetro del ejercicio (contabilidad/procesos/amortizacion-de-activos); si la
    /// hay, manda sobre la que muestran los asientos.
    /// </summary>
    public static HallazgosSalud Evaluar(int ejercicio, IReadOnlyList<AsientoAmortizacion> asientos, int activosAmortizables, DateTime hoy,
        PeriodicidadAmortizacion? configurada = null)
    {
        hoy = hoy.Date;
        if (activosAmortizables == 0 && asientos.Count == 0) return HallazgosSalud.Nada;
        var delEjercicio = asientos.Where(a => a.Fecha.Year == ejercicio).ToList();
        var anteriores = asientos.Where(a => a.Fecha.Year == ejercicio - 1).ToList();
        var deEste = configurada is null ? Deducir(delEjercicio.Select(a => a.Fecha.Month)) : null;
        var deAnterior = configurada is null && deEste is null ? Deducir(anteriores.Select(a => a.Fecha.Month)) : null;
        var periodicidad = configurada ?? deEste ?? deAnterior ?? PeriodicidadAmortizacion.Anual;
        var meses = delEjercicio.GroupBy(a => a.Fecha.Month).ToDictionary(g => g.Key, g => (Fecha: g.Max(a => a.Fecha), Importe: g.Sum(a => a.Importe)));
        var origen = configurada is not null ? "según Parámetros y tablas › Ejercicios"
            : deEste is not null ? $"según los asientos de amortización de {ejercicio}"
            : deAnterior is not null ? $"según los asientos de amortización de {ejercicio - 1}"
            : delEjercicio.Count > 0 || anteriores.Count > 0 ? "la periodicidad por defecto, porque los asientos no muestran otra"
            : "la periodicidad por defecto, porque aún no hay asientos de amortización";

        var periodos = periodicidad switch
        {
            PeriodicidadAmortizacion.Mensual => Enumerable.Range(1, 12).Select(m => new Periodo(m, m, RevisionPlazosIva.Mes(m))).ToList(),
            PeriodicidadAmortizacion.Trimestral => Enumerable.Range(1, 4).Select(q => new Periodo(q * 3 - 2, q * 3, $"{q}T")).ToList(),
            _ => [new Periodo(1, 12, $"{ejercicio}")],
        };
        bool Hecho(Periodo p) => meses.Keys.Any(m => m >= p.Desde && m <= p.Hasta);
        bool Cerrado(Periodo p) => new DateTime(ejercicio, p.Hasta, 1).AddMonths(1) <= hoy;
        var faltan = periodos.Where(p => Cerrado(p) && !Hecho(p)).ToList();

        var fila = Fila(ejercicio, periodicidad, periodos, meses, hoy, origen);
        if (faltan.Count == 0)
        {
            if (!periodos.Any(Hecho)) return new HallazgosSalud([], [], [], [fila]);
            var texto = periodicidad == PeriodicidadAmortizacion.Anual
                ? $"Amortización anual de {ejercicio} contabilizada"
                : $"Amortización {Texto(periodicidad)} contabilizada en todos los periodos cerrados de {ejercicio}";
            return new HallazgosSalud([], [], [new ComprobacionCorrecta(texto, "activos")], [fila]);
        }
        var lista = string.Join(", ", faltan.Select(p => p.Nombre));
        var elemento = new ElementoSalud("amortizaciones", TipoSalud.Aviso, GravedadSalud.Atencion,
            periodicidad == PeriodicidadAmortizacion.Anual ? $"Falta la amortización de {ejercicio}" : $"Amortización sin contabilizar: {lista}",
            $"La amortización es {Texto(periodicidad)} ({origen}) y {(faltan.Count == 1 ? "falta la de" : "faltan las de")} {lista}" +
            (activosAmortizables > 0 ? $"; hay {N(activosAmortizables, "activo amortizable", "activos amortizables")}." : "."),
            null, Destino, "activos",
            $"Algún periodo ya terminado de {ejercicio} no tiene asiento de amortización (un asiento contabilizado que carga una 68 y abona una 28). " +
            "Se mira solo si la sociedad tiene activos amortizables o amortizó en el ejercicio o en el anterior; la periodicidad es anual salvo que los asientos muestren claramente que se amortiza cada mes o cada trimestre.",
            "Contabilízala en Contabilidad › Procesos contables › Fin de ejercicio › Amortización de activos, que calcula la cuota de cada activo según su plan y graba el asiento del periodo. " +
            "El aviso desaparece en cuanto existe el asiento.") { Cantidad = faltan.Count };
        return new HallazgosSalud([elemento], [], [], [fila]);
    }

    private static FilaPeriodos Fila(int ejercicio, PeriodicidadAmortizacion periodicidad, IReadOnlyList<Periodo> periodos,
        IReadOnlyDictionary<int, (DateTime Fecha, decimal Importe)> meses, DateTime hoy, string origen)
    {
        CeldaPeriodo Celda(int desde, int hasta, string nombre)
        {
            var hecho = meses.Where(m => m.Key >= desde && m.Key <= hasta).ToList();
            if (hecho.Count > 0)
                return new CeldaPeriodo(EstadoPeriodo.Hecho, $"Amortización · {nombre}: asiento del {Fecha(hecho.Max(h => h.Value.Fecha))} por {Imp(hecho.Sum(h => h.Value.Importe))}");
            if (new DateTime(ejercicio, desde, 1) > hoy) return new CeldaPeriodo(EstadoPeriodo.NoToca, $"Amortización · {nombre}: todavía no toca");
            if (new DateTime(ejercicio, hasta, 1).AddMonths(1) > hoy) return new CeldaPeriodo(EstadoPeriodo.EnCurso, $"Amortización · {nombre}: periodo en curso");
            return new CeldaPeriodo(EstadoPeriodo.Incompleto, $"Amortización · {nombre}: sin asiento de amortización");
        }
        List<CeldaPeriodo> celdas;
        if (periodicidad != PeriodicidadAmortizacion.Anual) celdas = periodos.Select(p => Celda(p.Desde, p.Hasta, p.Nombre)).ToList();
        else
        {
            // Anual: 12 celdas; la de diciembre dice si el año está amortizado, las demás «no toca» salvo que tengan un asiento.
            var anioHecho = meses.Count > 0;
            celdas = Enumerable.Range(1, 12).Select(m =>
            {
                var nombre = RevisionPlazosIva.Mes(m);
                if (meses.ContainsKey(m)) return Celda(m, m, nombre);
                if (m < 12) return new CeldaPeriodo(EstadoPeriodo.NoToca, $"Amortización · {nombre}: no toca (amortización anual, {origen})");
                if (anioHecho) return new CeldaPeriodo(EstadoPeriodo.Hecho, $"Amortización de {ejercicio}: contabilizada en otro mes del año");
                return Celda(1, 12, $"{ejercicio} (anual, en diciembre)");
            }).ToList();
        }
        return new FilaPeriodos("Amortizaciones", celdas, Destino, "activos", 4);
    }
}

/// <summary>
/// Céntimos residuales (contabilidad/procesos/centimos-residuales; pantalla-de-inicio 2026-11-15 16:37): subcuentas de clientes y
/// proveedores (40, 41 y 43) cuyo saldo a la fecha de corte, redondeado a céntimos, no es cero y es menor que el umbral del ejercicio
/// (Parámetros › Ejercicios › «Umbral de los céntimos residuales»; vacío, 1,00 €) en valor absoluto. Aviso informativo: no deforman las
/// cuentas, pero ensucian el Mayor y los listados de pendientes. Abre el proceso de céntimos residuales, que los salda a 31/12
/// (contabilidad/procesos/centimos-residuales 2026-11-17 19:05). En el ejercicio en curso cuenta también los asientos de ese proceso con fecha
/// posterior al corte, para que el aviso desaparezca en cuanto se lanza (contabilidad/procesos/centimos-residuales/aviso-tras-el-proceso).
/// </summary>
public sealed class RevisionCentimosResiduales : IRevisionSalud
{
    /// <summary>Umbral cuando el ejercicio no tiene otro.</summary>
    public const decimal Umbral = 1m;
    public string Clave => "centimos-residuales";
    public string Nombre => "Sin céntimos residuales en clientes y proveedores";
    public string Nodo => "contabilidad/procesos/centimos-residuales";

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c) =>
        Evaluar(ConPosteriores(await fuente.SaldosAsync(ctx.Ejercicio, "40", "43", ctx.Corte, c), await fuente.CentimosPosterioresAsync(ctx.Ejercicio, ctx.Corte, c)),
            ctx.Corte, await fuente.UmbralCentimosResidualesAsync(ctx.Ejercicio, c));

    /// <summary>Los saldos al corte más los asientos del proceso de céntimos residuales posteriores al corte (los del 31/12).</summary>
    public static IReadOnlyDictionary<string, decimal> ConPosteriores(IReadOnlyDictionary<string, decimal> saldos, IReadOnlyDictionary<string, decimal> posteriores)
    {
        if (posteriores.Count == 0) return saldos;
        var r = new Dictionary<string, decimal>(saldos, StringComparer.Ordinal);
        foreach (var (cuenta, saldo) in posteriores) r[cuenta] = r.GetValueOrDefault(cuenta) + saldo;
        return r;
    }

    public static HallazgosSalud Evaluar(IReadOnlyDictionary<string, decimal> saldos, DateTime corte, decimal? umbral = null)
    {
        var limite = umbral is decimal u and > 0m ? u : Umbral;
        var residuales = saldos
            .Where(s => s.Key.StartsWith("40", StringComparison.Ordinal) || s.Key.StartsWith("41", StringComparison.Ordinal) || s.Key.StartsWith("43", StringComparison.Ordinal))
            .Select(s => (Cuenta: s.Key, Saldo: Math.Round(s.Value, 2, MidpointRounding.AwayFromZero)))
            .Where(s => s.Saldo != 0 && Math.Abs(s.Saldo) < limite).OrderBy(s => s.Cuenta, StringComparer.Ordinal).ToList();
        var menor = $"menor de {Imp(limite)}";
        if (residuales.Count == 0)
            return HallazgosSalud.Correcta($"Ningún cliente ni proveedor tiene céntimos residuales (saldo {menor}) al {Fecha(corte)}", "contabilidad/procesos/centimos-residuales");
        var total = residuales.Sum(s => Math.Abs(s.Saldo));
        var clientes = residuales.Count(s => s.Cuenta.StartsWith("43", StringComparison.Ordinal));
        var detalle = string.Join(", ", residuales.Take(4).Select(s => $"{s.Cuenta} {Imp(s.Saldo)}")) + (residuales.Count > 4 ? "…" : "");
        return HallazgosSalud.De(new ElementoSalud("centimos-residuales", TipoSalud.Aviso, GravedadSalud.Aviso,
            $"{N(residuales.Count, "subcuenta", "subcuentas")} de clientes o proveedores con céntimos residuales",
            $"{clientes} de clientes y {residuales.Count - clientes} de proveedores o acreedores con un saldo {menor} (en total {Imp(total)} en valor absoluto): {detalle}.",
            null, new DestinoSalud(PantallaSalud.CentimosResiduales, "Contabilidad › Procesos contables › Fin de ejercicio › Céntimos residuales", residuales.Select(s => s.Cuenta).ToList()),
            "contabilidad/procesos/centimos-residuales",
            $"Alguna subcuenta 40, 41 o 43 tiene al {Fecha(corte)} un saldo distinto de cero y {menor} en valor absoluto (diferencias de redondeo o de cobro y pago). " +
            "El umbral es el del ejercicio (Parámetros y tablas › Ejercicios › «Umbral de los céntimos residuales»).",
            "Sáldalos con Contabilidad › Procesos contables › Fin de ejercicio › Céntimos residuales, que los lleva a 31/12 a las cuentas de redondeo (un asiento por subcuenta), " +
            "o revisa antes en el Mayor si alguno es un cobro o un pago pendiente de verdad. El aviso desaparece cuando quedan a cero.") { Cantidad = residuales.Count, Importe = total });
    }
}
