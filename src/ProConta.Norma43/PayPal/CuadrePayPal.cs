using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.Lineas;

namespace ProConta.Norma43.PayPal;

/// <summary>Por qué un movimiento de PayPal o una línea del banco no cuadra con su pareja (norma43/integracion-con-paypal 2026-12-06 09:05).</summary>
public enum MotivoCuadrePayPal
{
    /// <summary>Recarga desde el banco (T0300) sin su cargo en el banco.</summary>
    RecargaSinBanco,
    /// <summary>Retirada al banco (T0400/T0403) sin su abono en el banco.</summary>
    RetiradaSinBanco,
    /// <summary>Cargo de PayPal en el banco sin su recarga en PayPal.</summary>
    CargoSinRecarga,
    /// <summary>Abono de PayPal en el banco sin su retirada en PayPal.</summary>
    AbonoSinRetirada,
    /// <summary>La pareja existe, pero los importes no coinciden.</summary>
    ImporteDistinto,
    /// <summary>El movimiento de PayPal es de empresa y aún no está en el extracto de PayPal.</summary>
    SinExtracto,
    /// <summary>Un lado de la pareja tiene asiento y el otro no.</summary>
    UnLadoContabilizado,
    /// <summary>La línea del banco no es un traspaso a la cuenta puente (sigue con su cuenta antigua).</summary>
    BancoSinTraspaso,
    /// <summary>La línea del extracto de PayPal no va a la cuenta puente.</summary>
    PayPalSinTraspaso,
    /// <summary>Las dos líneas van a la cuenta puente, pero no se compensan.</summary>
    PuenteNoCompensa,
    /// <summary>Un pago de empresa con lo que cuelga de él no suma cero en la 572 de PayPal y falta su compensación con la cuenta de socios.</summary>
    SinCompensarSocios,
    /// <summary>Recarga o retirada posterior al último extracto importado del banco: su línea aún no puede estar. No es un descuadre.</summary>
    EsperaExtractoBanco,
}

/// <summary>Una línea del banco (no de PayPal) con texto de PayPal, con su estado contable.</summary>
/// <param name="Sentido">D cargo, H abono.</param>
/// <param name="Puente">Lo que lleva a la cuenta puente de traspasos (importe firmado de sus imputaciones vivas a la 5729999; cargo en positivo).</param>
/// <param name="Cuentas">Códigos de sus cuentas de destino, para el mensaje.</param>
public sealed record LineaBancoCuadre(int Id, DateTime Fecha, string Sentido, decimal Importe, string Concepto, string Banco, bool Contabilizada, decimal Puente, string Cuentas);

/// <summary>Una línea del extracto de PayPal con su estado contable (mismos campos que <see cref="LineaBancoCuadre"/>).</summary>
public sealed record LineaPayPalCuadre(int Id, string Sentido, decimal Importe, bool Contabilizada, decimal Puente, string Cuentas);

/// <summary>Lo que necesita la regla del cuadre, leído de la BD (o inventado en las pruebas).</summary>
/// <param name="Movimientos">Todos los movimientos de PayPal descargados de la sociedad.</param>
/// <param name="LineasBanco">Líneas del banco con texto de PayPal (o el mandato) desde <paramref name="Desde"/>, de las cuentas que no son PayPal.</param>
/// <param name="LineasPayPal">Líneas vivas del extracto de PayPal, por Id.</param>
/// <param name="Compensado">Lo ya compensado con la cuenta de socios por pago (abonos en positivo).</param>
/// <param name="HastaBanco">Fecha del último movimiento importado de los bancos (sin PayPal): lo posterior aún no puede tener su línea del banco.</param>
public sealed record EntradaCuadrePayPal(IReadOnlyList<MovimientoPayPal> Movimientos, IReadOnlyList<LineaBancoCuadre> LineasBanco,
    IReadOnlyDictionary<int, LineaPayPalCuadre> LineasPayPal, DateTime Desde, IReadOnlyDictionary<string, decimal>? Compensado = null, DateTime? HastaBanco = null);

/// <summary>Una pareja recarga o retirada de PayPal ↔ línea del banco que cuadra en todo.</summary>
public sealed record ParejaPayPal(MovimientoPayPal Movimiento, LineaBancoCuadre Banco, LineaPayPalCuadre? LineaPayPal, bool PorImporte);

/// <summary>Un movimiento de PayPal o una línea del banco descolgado o descuadrado: qué pasa, por qué y qué hacer, con acceso a las líneas.</summary>
public sealed record DescuadrePayPal(MotivoCuadrePayPal Motivo, DateTime Fecha, decimal Importe, string Que, string QueHacer,
    int? IdLineaBanco = null, int? IdLineaPayPal = null, string? IdTransaccion = null)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>«Sin pareja» si falta un lado (no hay con qué cruzarlo); si no, la pareja existe pero no cuadra.</summary>
    public bool SinPareja => Motivo is MotivoCuadrePayPal.RecargaSinBanco or MotivoCuadrePayPal.RetiradaSinBanco or MotivoCuadrePayPal.CargoSinRecarga or MotivoCuadrePayPal.AbonoSinRetirada;

    public string Titulo => Motivo switch
    {
        MotivoCuadrePayPal.RecargaSinBanco => "Recarga de PayPal sin cargo en el banco",
        MotivoCuadrePayPal.RetiradaSinBanco => "Retirada de PayPal sin abono en el banco",
        MotivoCuadrePayPal.CargoSinRecarga => "Cargo de PayPal en el banco sin recarga en PayPal",
        MotivoCuadrePayPal.AbonoSinRetirada => "Abono de PayPal en el banco sin retirada en PayPal",
        MotivoCuadrePayPal.ImporteDistinto => "Importes distintos en PayPal y en el banco",
        MotivoCuadrePayPal.SinExtracto => "Falta en el extracto de PayPal",
        MotivoCuadrePayPal.UnLadoContabilizado => "Un lado contabilizado y el otro no",
        MotivoCuadrePayPal.BancoSinTraspaso => "La línea del banco no es un traspaso",
        MotivoCuadrePayPal.PayPalSinTraspaso => "La línea de PayPal no es un traspaso",
        MotivoCuadrePayPal.PuenteNoCompensa => "La cuenta puente no se compensa",
        MotivoCuadrePayPal.EsperaExtractoBanco => "Espera al extracto del banco",
        _ => "Falta la compensación con la cuenta de socios",
    };

    /// <summary>Una línea para copiar o para la lista: fecha, importe, qué pasa y qué hacer.</summary>
    public string Texto => $"{Fecha:dd/MM/yyyy} · {Importe.ToString("N2", Es)} € · {Titulo}: {Que} {QueHacer}";
}

/// <summary>Saldos contables de las cuentas que intervienen, para el informe (null si no se han leído).</summary>
/// <param name="Puente">Saldo de la cuenta puente (5729999) en el ejercicio, con todos sus movimientos (también los de otros bancos).</param>
/// <param name="PuentePayPal">Parte de la cuenta puente que viene de las líneas de PayPal (banco y extracto de PayPal): con todo cuadrado, cero.</param>
/// <param name="Cuenta572">Saldo de la 572 de PayPal en el ejercicio; con todo contabilizado y compensado, cero.</param>
/// <param name="Socios">Parte de la cuenta de socios que viene de las compensaciones del extracto de PayPal (haber en negativo).</param>
public sealed record SaldosCuadrePayPal(int Ejercicio, string CodigoPuente, decimal Puente, decimal PuentePayPal, string? Codigo572, decimal Cuenta572,
    string CodigoSocios, decimal Socios, decimal SociosEsperado, int LineasPayPalSinAsiento);

/// <summary>Resultado de «Comprobar el cuadre con el banco…».</summary>
public sealed record ResultadoCuadrePayPal(IReadOnlyList<ParejaPayPal> Completas, IReadOnlyList<DescuadrePayPal> Descuadres)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Recargas y retiradas posteriores al último extracto importado del banco: esperan a que se importe; no son descuadres.</summary>
    public IReadOnlyList<DescuadrePayPal> Esperan { get; init; } = [];

    /// <summary>Fecha del último movimiento importado de los bancos, si se conoce.</summary>
    public DateTime? HastaBanco { get; init; }

    /// <summary>Lo que dejan en la cuenta puente las recargas y retiradas que esperan al banco (su lado de PayPal ya contabilizado, el del banco aún no).</summary>
    public decimal PuenteEnEspera { get; init; }

    public SaldosCuadrePayPal? Saldos { get; init; }

    /// <summary>Hay movimientos de PayPal descargados (si no, no hay nada que comprobar).</summary>
    public bool HayPayPal { get; init; } = true;

    public bool Cuadra => Descuadres.Count == 0;

    public string Texto
    {
        get
        {
            var partes = new List<string>
            {
                Descuadres.Count == 0
                    ? $"PayPal cuadra con el banco: {Completas.Count} {(Completas.Count == 1 ? "pareja completa" : "parejas completas")} (recarga o retirada con su línea del banco, mismo importe, las dos contabilizadas o ninguna, y la cuenta puente compensada)."
                    : $"{Completas.Count} {(Completas.Count == 1 ? "pareja completa" : "parejas completas")} y {Descuadres.Count} {(Descuadres.Count == 1 ? "movimiento descolgado o descuadrado" : "movimientos descolgados o descuadrados")}: " +
                      string.Join(", ", Descuadres.GroupBy(d => d.Titulo).Select(g => $"{g.Count()} · {g.Key.ToLower(Es)}")) + ".",
            };
            if (Esperan.Count > 0)
                partes.Add($"{Esperan.Count} {(Esperan.Count == 1 ? "recarga o retirada espera" : "recargas o retiradas esperan")} al extracto del banco " +
                    $"({Esperan.Sum(d => d.Importe).ToString("N2", Es)} €): son posteriores al último movimiento importado{(HastaBanco is DateTime h ? $" ({h:dd/MM/yyyy})" : "")}; no son descuadres.");
            if (Saldos is { } s)
            {
                partes.Add($"Saldos del {s.Ejercicio}: cuenta puente {s.CodigoPuente} {s.Puente.ToString("N2", Es)} € (de PayPal, {s.PuentePayPal.ToString("N2", Es)} €)" +
                    (s.Codigo572 is null ? "" : $"; 572 de PayPal {s.Codigo572} {s.Cuenta572.ToString("N2", Es)} €") +
                    (Esperan.Count == 0 ? "" : s.PuentePayPal == PuenteEnEspera
                        ? $"; lo de PayPal en la cuenta puente es justo lo que dejan las que esperan al banco"
                        : $"; las que esperan al banco explican {PuenteEnEspera.ToString("N2", Es)} € de lo de PayPal en la cuenta puente") +
                    $"; compensaciones con socios en la {s.CodigoSocios} {s.Socios.ToString("N2", Es)} € (se esperan {s.SociosEsperado.ToString("N2", Es)} €).");
                if (s.LineasPayPalSinAsiento > 0)
                    partes.Add($"{s.LineasPayPalSinAsiento} {(s.LineasPayPalSinAsiento == 1 ? "línea" : "líneas")} del extracto de PayPal sin asiento: la 572 de PayPal solo queda a cero con todo contabilizado.");
                else if (s.Cuenta572 != 0m)
                    partes.Add($"Con todo contabilizado, la 572 de PayPal debería quedar a cero y tiene {s.Cuenta572.ToString("N2", Es)} €: revisa en el Mayor sus apuntes que no vienen del extracto de PayPal.");
            }
            return string.Join(" ", partes);
        }
    }
}

/// <summary>
/// Regla del cuadre PayPal ↔ banco (norma43/integracion-con-paypal 2026-12-06 09:05), sin BD. Cada recarga desde el banco (T0300) y cada retirada
/// al banco (T0400/T0403) desde la fecha de la conexión es una pareja con su línea del banco: se cruzan como en la reasignación (la referencia
/// bancaria del texto o, en los cargos sin referencia, importe y fecha) y, si la reasignación ya la enlazó, por ese enlace; las retiradas sin
/// referencia en el texto, por importe y fecha. Una pareja cuadra si: (a) las dos caras existen, (b) con el mismo importe, (c) el movimiento de
/// empresa está en el extracto de PayPal, (d) las dos están contabilizadas o ninguna, y (e) las dos van a la cuenta puente y se compensan.
/// Además, cada línea del banco de PayPal tiene su movimiento, y cada pago de empresa con lo que cuelga de él suma cero en la 572 de PayPal
/// con su compensación con la cuenta de socios.
/// </summary>
public static class ReglaCuadrePayPal
{
    public static ResultadoCuadrePayPal Comprobar(EntradaCuadrePayPal e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var clases = ClasificadorPayPal.Clasificar(e.Movimientos);
        var cruce = ServicioReasignacionPayPal.Cruzar(e.LineasBanco.Select(l => (l.Id, l.Fecha, l.Sentido, l.Importe, l.Concepto)).ToList(), e.Movimientos);
        var banco = e.LineasBanco.ToDictionary(l => l.Id);
        // Mov → línea del banco: el enlace de la reasignación manda; si no, el cruce.
        var parejas = new Dictionary<string, (LineaBancoCuadre Linea, bool PorImporte)>(StringComparer.Ordinal);
        foreach (var m in e.Movimientos.Where(m => m.IdLineaBanco is int id && banco.ContainsKey(id)))
            parejas[m.IdTransaccion] = (banco[m.IdLineaBanco!.Value], false);
        var tomadas = parejas.Values.Select(p => p.Linea.Id).ToHashSet();
        foreach (var (idLinea, (mov, porImporte)) in cruce.OrderBy(x => x.Key))
            if (!tomadas.Contains(idLinea) && !parejas.ContainsKey(mov.IdTransaccion))
            {
                parejas[mov.IdTransaccion] = (banco[idLinea], porImporte);
                tomadas.Add(idLinea);
            }
        // Retiradas sin referencia en el texto: un abono del mismo importe de 0 a 10 días después que nadie ha tomado.
        foreach (var m in e.Movimientos.Where(m => m.Evento is "T0400" or "T0403" && m.Estado == "S" && !parejas.ContainsKey(m.IdTransaccion)).OrderBy(m => m.Fecha))
        {
            var l = e.LineasBanco.Where(x => x.Sentido == ServicioConciliacionN43.Abono && !tomadas.Contains(x.Id) && x.Importe == ServicioExtractoPayPal.ImporteLinea(m)
                    && (x.Fecha - m.Fecha.Date).Days is >= 0 and <= ServicioReasignacionPayPal.DiasCargo)
                .OrderBy(x => (x.Fecha - m.Fecha.Date).Days).ThenBy(x => x.Id).FirstOrDefault();
            if (l is null) continue;
            parejas[m.IdTransaccion] = (l, true);
            tomadas.Add(l.Id);
        }

        var completas = new List<ParejaPayPal>();
        var descuadres = new List<DescuadrePayPal>();
        var esperan = new List<DescuadrePayPal>();
        var puenteEnEspera = 0m;
        foreach (var m in e.Movimientos.Where(m => ServicioExtractoPayPal.EsTraspasoBanco(m) && m.Estado == "S").OrderBy(m => m.Fecha).ThenBy(m => m.IdTransaccion, StringComparer.Ordinal))
        {
            var recarga = m.Evento == "T0300";
            var importe = ServicioExtractoPayPal.ImporteLinea(m);
            var rotulo = $"{(recarga ? "La recarga" : "La retirada")} de PayPal {m.IdTransaccion}{Comercio(e.Movimientos, m)}";
            var lp = m.IdLineaExtracto is int idp ? e.LineasPayPal.GetValueOrDefault(idp) : null;
            var clase = clases.GetValueOrDefault(m.IdTransaccion);
            var empresa = clase is { Clase: ClasePayPal.Empresa };
            if (!parejas.TryGetValue(m.IdTransaccion, out var p))
            {
                // Antes de la fecha de la conexión no se comprueba (el cargo del banco puede ser de enero: se cruza igual).
                if (m.Fecha.Date < e.Desde.Date) continue;
                // Posterior al último extracto importado (con el margen de días hasta el cargo): su línea aún no puede estar.
                if (e.HastaBanco is DateTime hasta && m.Fecha.Date.AddDays(ServicioReasignacionPayPal.DiasCargo) > hasta.Date)
                {
                    puenteEnEspera += lp?.Contabilizada == true ? lp.Puente : 0m;
                    esperan.Add(new(MotivoCuadrePayPal.EsperaExtractoBanco, m.Fecha.Date, importe,
                        $"{rotulo} es del {m.Fecha:dd/MM/yyyy} y el último movimiento importado de los bancos es del {hasta:dd/MM/yyyy}: su {(recarga ? "cargo" : "abono")} llegará con el próximo extracto.",
                        "Importa el Norma 43 del banco en Bancos y vuelve a comprobar el cuadre.", null, m.IdLineaExtracto, m.IdTransaccion));
                    continue;
                }
                descuadres.Add(recarga
                    ? new(MotivoCuadrePayPal.RecargaSinBanco, m.Fecha.Date, importe,
                        $"{rotulo} (ref. banco {m.ReferenciaBanco ?? "sin referencia"}) no tiene su cargo en el banco: ninguna línea del banco trae esa referencia ni hay un cargo del mismo importe en los {ServicioReasignacionPayPal.DiasCargo} días siguientes.",
                        "Importa el Norma 43 del banco que cubre esa fecha en Bancos; si ya está, busca el cargo por importe en Líneas N43: puede llegar con otro importe (mira «Importes distintos»).",
                        null, m.IdLineaExtracto, m.IdTransaccion)
                    : new(MotivoCuadrePayPal.RetiradaSinBanco, m.Fecha.Date, importe,
                        $"{rotulo} (ref. {m.ReferenciaBanco ?? "sin referencia"}) no tiene su abono en el banco (Santander, La Caixa…): ninguna línea trae esa referencia ni hay un abono del mismo importe en los {ServicioReasignacionPayPal.DiasCargo} días siguientes.",
                        "Importa el Norma 43 del banco al que se retiró en Bancos; si ya está, búscalo por importe en Líneas N43.",
                        null, m.IdLineaExtracto, m.IdTransaccion));
                continue;
            }
            var b = p.Linea;
            var propios = new List<DescuadrePayPal>();
            void Mal(MotivoCuadrePayPal motivo, string que, string hacer) => propios.Add(new(motivo, b.Fecha, b.Importe, que, hacer, b.Id, m.IdLineaExtracto, m.IdTransaccion));
            if (b.Importe != importe || b.Sentido != (recarga ? ServicioConciliacionN43.Cargo : ServicioConciliacionN43.Abono))
                Mal(MotivoCuadrePayPal.ImporteDistinto,
                    $"{rotulo} es de {importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € y su línea del {b.Banco} del {b.Fecha:dd/MM/yyyy} ({(b.Sentido == ServicioConciliacionN43.Cargo ? "cargo" : "abono")}) es de {b.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €.",
                    p.PorImporte ? "Se cruzaron por importe y fecha: comprueba en la vista previa de PayPal que es su pareja." : "Mira en la vista previa de PayPal la recarga y su pago: si PayPal cobró comisión o cambió moneda, la diferencia va a mano en Líneas N43.");
            if (empresa && clase!.VaAlExtracto && m.IdLineaExtracto is null)
                Mal(MotivoCuadrePayPal.SinExtracto, $"{rotulo} es de empresa y aún no está en el extracto de PayPal: su cargo en el banco no tiene contrapartida en la 572 de PayPal.",
                    "Pulsa «Crear el extracto de PayPal…» en esta vista previa y después «Reasignar líneas de PayPal del banco…».");
            if (lp is not null)
            {
                if (b.Contabilizada != lp.Contabilizada)
                    Mal(MotivoCuadrePayPal.UnLadoContabilizado,
                        b.Contabilizada ? $"La línea del {b.Banco} está contabilizada y su {(recarga ? "recarga" : "retirada")} en el extracto de PayPal no: la cuenta puente queda descompensada."
                            : $"La {(recarga ? "recarga" : "retirada")} del extracto de PayPal está contabilizada y su línea del {b.Banco} no: la cuenta puente queda descompensada.",
                        "Selecciona la línea en Líneas N43 y pulsa «Contabilizar»: contabiliza también su pareja de PayPal, aunque esté oculta.");
                if (b.Puente == 0m)
                    // Fecha, importe, banco y las dos cuentas, para saber qué cambiar sin abrir nada (norma43/integracion-con-paypal/mensajes-del-cuadre).
                    Mal(MotivoCuadrePayPal.BancoSinTraspaso,
                        $"El {(b.Sentido == ServicioConciliacionN43.Cargo ? "cargo" : "abono")} del {b.Banco} del {b.Fecha:dd/MM/yyyy} de {b.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € " +
                        $"({(recarga ? "recarga" : "retirada")} de PayPal) va a {(b.Cuentas.Length == 0 ? "ninguna cuenta" : $"la {b.Cuentas}")}; debe ir a la cuenta puente " +
                        $"{ServicioLineasN43.CuentaPuentePredeterminada} como traspaso, porque su {(recarga ? "recarga" : "retirada")} en PayPal ya va a ella (si no, el importe contaría dos veces).",
                        $"Pulsa «Reasignar líneas de PayPal del banco…» en la vista previa de PayPal, o busca esa línea en Líneas N43 y cámbiale la cuenta a la {ServicioLineasN43.CuentaPuentePredeterminada} como traspaso.");
                else if (lp.Puente == 0m)
                    Mal(MotivoCuadrePayPal.PayPalSinTraspaso,
                        $"La {(recarga ? "recarga" : "retirada")} del extracto de PayPal va a {(lp.Cuentas.Length == 0 ? "ninguna cuenta" : $"la {lp.Cuentas}")}, no a la cuenta puente de traspasos.",
                        $"Ábrela en Líneas N43 (filtro «Ver recargas de PayPal») y asígnale la cuenta puente {ServicioLineasN43.CuentaPuentePredeterminada} como traspaso.");
                else if (b.Puente + lp.Puente != 0m)
                    Mal(MotivoCuadrePayPal.PuenteNoCompensa,
                        $"La línea del {b.Banco} lleva {b.Puente.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € a la cuenta puente y su pareja de PayPal {lp.Puente.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} €: no se compensan.",
                        "Revisa las cuentas de las dos líneas en Líneas N43: cada una debe llevar su importe entero a la cuenta puente, una al debe y otra al haber.");
            }
            else if (b.Puente != 0m && !(empresa && clase!.VaAlExtracto))
                Mal(MotivoCuadrePayPal.PuenteNoCompensa,
                    $"La línea del {b.Banco} va a la cuenta puente, pero {Minuscula(rotulo)} no es de empresa ({clase?.Motivo.ToLowerInvariant() ?? "sin clasificar"}) y no está en el extracto de PayPal: nada la compensa.",
                    "Si el pago es de empresa, márcalo así en esta vista previa (clic derecho) y crea el extracto; si no, ponle a la línea del banco la cuenta que le toca (p. ej. la de socios) en Líneas N43.");
            if (propios.Count == 0) completas.Add(new ParejaPayPal(m, b, lp, p.PorImporte));
            else descuadres.AddRange(propios);
        }
        // Líneas del banco de PayPal que no tienen movimiento de PayPal. Un cargo en tarjeta a través de PayPal (T0700: PayPal cobró el pago a la
        // tarjeta, que lo carga en el banco como compra) tiene por pareja ese cargo en tarjeta, del mismo importe y de 0 a 10 días antes; su línea
        // del banco lleva la cuenta del gasto y no pasa por la cuenta puente.
        var conPareja = parejas.Values.Select(p => p.Linea.Id).ToHashSet();
        var tarjetasTomadas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in e.LineasBanco.Where(l => !conPareja.Contains(l.Id) && l.Fecha >= e.Desde.Date))
        {
            var tarjeta = l.Sentido != ServicioConciliacionN43.Cargo ? null : e.Movimientos.Where(m => m.Evento == "T0700" && m.Estado == "S" && !tarjetasTomadas.Contains(m.IdTransaccion)
                    && ServicioExtractoPayPal.ImporteLinea(m) == l.Importe && (l.Fecha - m.Fecha.Date).Days is >= 0 and <= ServicioReasignacionPayPal.DiasCargo)
                .OrderBy(m => (l.Fecha - m.Fecha.Date).Days).ThenBy(m => m.IdTransaccion, StringComparer.Ordinal).FirstOrDefault();
            if (tarjeta is not null)
            {
                tarjetasTomadas.Add(tarjeta.IdTransaccion);
                if (l.Puente == 0m) completas.Add(new ParejaPayPal(tarjeta, l, null, true));
                else descuadres.Add(new(MotivoCuadrePayPal.PuenteNoCompensa, l.Fecha, l.Importe,
                    $"El cargo del {l.Banco} es una compra con tarjeta a través de PayPal ({Minuscula(EventosPayPal.Nombre(tarjeta.Evento))} {tarjeta.IdTransaccion}{Comercio(e.Movimientos, tarjeta)}), no una recarga, y va a la cuenta puente: nada la compensa.",
                    "Ponle en Líneas N43 la cuenta del gasto (o la de socios, si es particular).", l.Id, null, tarjeta.IdTransaccion));
                continue;
            }
            var cargo = l.Sentido == ServicioConciliacionN43.Cargo;
            descuadres.Add(new(cargo ? MotivoCuadrePayPal.CargoSinRecarga : MotivoCuadrePayPal.AbonoSinRetirada, l.Fecha, l.Importe,
                $"El {(cargo ? "cargo" : "abono")} de PayPal del {l.Banco} («{Recortar(l.Concepto, 70)}») no tiene su {(cargo ? "recarga desde el banco" : "retirada al banco")} entre los movimientos descargados de PayPal.",
                "Pulsa «Descargar PayPal…» en Bancos para traer lo más reciente (PayPal tarda hasta 3 horas en enseñarlo); si sigue sin pareja, búscalo en la web de PayPal: puede ser de otra cuenta PayPal o un cargo que no pasó por PayPal.",
                l.Id));
        }
        // Pagos de empresa cuyo grupo no suma cero en la 572 de PayPal sin la compensación con la cuenta de socios.
        foreach (var c in ServicioExtractoPayPal.Compensaciones(e.Movimientos, [], e.Compensado ?? new Dictionary<string, decimal>()))
            descuadres.Add(new(MotivoCuadrePayPal.SinCompensarSocios, c.Fecha, Math.Abs(c.Importe),
                $"El pago de empresa {c.IdPago}{(c.Comercio is null ? "" : $" a {c.Comercio}")}, con lo que cuelga de él, deja {c.Importe.ToString("N2", CultureInfo.GetCultureInfo("es-ES"))} € en la 572 de PayPal: falta su compensación con la cuenta de socios.",
                "Pulsa «Crear el extracto de PayPal…» en esta vista previa: añade la línea de compensación con la cuenta de socios.", null, null, c.IdPago));
        return new ResultadoCuadrePayPal(completas, descuadres.OrderBy(d => d.Fecha).ThenBy(d => d.Motivo).ToList())
        {
            HayPayPal = e.Movimientos.Count > 0, Esperan = esperan, HastaBanco = e.HastaBanco, PuenteEnEspera = puenteEnEspera,
        };
    }

    private static string Comercio(IReadOnlyList<MovimientoPayPal> todos, MovimientoPayPal m)
    {
        var pago = m.IdReferencia is { } r ? todos.FirstOrDefault(x => x.IdTransaccion == r) : null;
        var nombre = pago?.NombreContraparte ?? pago?.CorreoContraparte;
        return string.IsNullOrWhiteSpace(nombre) ? "" : $" (pago a {nombre.Trim()})";
    }

    private static string Minuscula(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
    private static string Recortar(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

/// <summary>
/// «Comprobar el cuadre con el banco…» (norma43/integracion-con-paypal 2026-12-06 09:05): lee de la BD lo que necesita <see cref="ReglaCuadrePayPal"/>
/// y los saldos de la cuenta puente, la 572 de PayPal y la parte PayPal de la cuenta de socios. Solo lee.
/// </summary>
public sealed class ServicioCuadrePayPal(IBaseDatos bd)
{
    /// <summary>Comprueba el cuadre de la sociedad; los saldos, del ejercicio <paramref name="ejercicio"/> (el de trabajo).</summary>
    public Task<ResultadoCuadrePayPal> ComprobarAsync(string idSociedad, int ejercicio) => bd.EjecutarAsync(async s =>
    {
        var movimientos = await ServicioPayPal.LeerAsync(s, idSociedad);
        if (movimientos.Count == 0) return new ResultadoCuadrePayPal([], []) { HayPayPal = false };
        var desde = await s.EscalarAsync($"SELECT DescargarDesde FROM {ServicioPayPal.TablaConexiones} WHERE IdSociedad = ?", idSociedad) is DateTime d ? d.Date : ServicioPayPal.DesdePorDefecto;
        var cuentaPayPal = await s.EscalarAsync($"SELECT IdCuentaBancaria FROM {ServicioPayPal.TablaConexiones} WHERE IdSociedad = ?", idSociedad) is int cp ? cp : -1;

        // Líneas del banco con «PAYPAL» en el texto y, después, las que solo traen el mandato de PayPal (cargos de enero con el texto cortado).
        const string Desde = "(LineasExtractoBancario AS l INNER JOIN ExtractosBancarios AS e ON l.IdExtractoBancario = e.IdExtractoBancario) " +
            "INNER JOIN LotesImportacionBancaria AS lo ON e.IdLoteImportacionBancaria = lo.IdLoteImportacionBancaria";
        async Task<List<(int Id, DateTime Fecha, string Sentido, decimal Importe, string Concepto, int? Cuenta)>> LineasAsync(string como) => (await s.ConsultarAsync(
            $"SELECT l.IdLineaExtractoBancario, l.FechaOperacion, l.Sentido, l.Importe, l.ConceptoCompleto, e.IdCuentaBancaria FROM {Desde} " +
            "WHERE lo.IdSociedad = ? AND lo.Estado <> ? AND lo.Formato <> ? AND l.FechaOperacion >= ? AND l.ConceptoCompleto LIKE ?",
            f => (Id: f.Entero("IdLineaExtractoBancario"), Fecha: f.Fecha("FechaOperacion").Date, Sentido: (f.Texto("Sentido") ?? "").Trim().ToUpperInvariant(), Importe: f.Decimal("Importe"),
                Concepto: f.Texto("ConceptoCompleto") ?? "", Cuenta: f.EnteroNulo("IdCuentaBancaria")),
            idSociedad, ServicioImportacionN43.EstadoRevertido, ServicioExtractoPayPal.Formato, desde, como)).Where(l => l.Cuenta != cuentaPayPal).ToList();
        var lineas = await LineasAsync("%PAYPAL%");
        var cruce = ServicioReasignacionPayPal.Cruzar(lineas.Select(l => (l.Id, l.Fecha, l.Sentido, l.Importe, l.Concepto)).ToList(), movimientos);
        var mandatos = lineas.Where(l => cruce.TryGetValue(l.Id, out var c) && !c.PorImporte && c.Mov.ReferenciaBanco is not null)
            .Select(l => ServicioReasignacionPayPal.Mandato(l.Concepto, cruce[l.Id].Mov.ReferenciaBanco!)).Where(x => x is not null).Distinct().ToList();
        foreach (var mandato in mandatos)
            foreach (var l in await LineasAsync($"%{mandato}%"))
                if (lineas.All(x => x.Id != l.Id)) lineas.Add(l);

        // Último movimiento importado de los bancos que traen PayPal (o de todos, si ninguno lo trae).
        var cuentasConPayPal = lineas.Select(l => l.Cuenta).Where(c => c is not null).Distinct().ToList();
        var ultimas = await s.ConsultarAsync(
            $"SELECT e.IdCuentaBancaria, MAX(l.FechaOperacion) AS Ultima FROM {Desde} WHERE lo.IdSociedad = ? AND lo.Estado <> ? AND lo.Formato <> ? GROUP BY e.IdCuentaBancaria",
            f => (Cuenta: f.EnteroNulo("IdCuentaBancaria"), Ultima: f.FechaNula("Ultima")), idSociedad, ServicioImportacionN43.EstadoRevertido, ServicioExtractoPayPal.Formato);
        var hastaBanco = ultimas.Where(u => u.Cuenta != cuentaPayPal && (cuentasConPayPal.Count == 0 || cuentasConPayPal.Contains(u.Cuenta))).Select(u => u.Ultima).Max()?.Date;
        var bancos = (await s.ConsultarAsync("SELECT IdCuentaBancaria, Nombre FROM CuentasBancarias WHERE IdSociedad = ?",
            f => (Id: f.Entero("IdCuentaBancaria"), Nombre: (f.Texto("Nombre") ?? "").Trim()), idSociedad)).ToDictionary(x => x.Id, x => x.Nombre);
        var idsPayPal = movimientos.Where(m => m.IdLineaExtracto is not null).Select(m => m.IdLineaExtracto!.Value).ToList();
        var socios = await s.ConsultarAsync(
            $"SELECT l.IdLineaExtractoBancario, l.Sentido, l.Importe, l.ConceptoCompleto FROM {Desde} WHERE lo.IdSociedad = ? AND lo.Formato = ? AND lo.Estado <> ? AND l.ConceptoCompleto LIKE ?",
            f => (Id: f.Entero("IdLineaExtractoBancario"), Sentido: (f.Texto("Sentido") ?? "").Trim(), Importe: f.Decimal("Importe"), Concepto: f.Texto("ConceptoCompleto") ?? ""),
            idSociedad, ServicioExtractoPayPal.Formato, ServicioImportacionN43.EstadoRevertido, ServicioExtractoPayPal.ConceptoSocios + "%");
        var todasPayPal = await s.ConsultarAsync(
            $"SELECT l.IdLineaExtractoBancario, l.Sentido, l.Importe FROM {Desde} WHERE lo.IdSociedad = ? AND lo.Formato = ? AND lo.Estado <> ?",
            f => (Id: f.Entero("IdLineaExtractoBancario"), Sentido: (f.Texto("Sentido") ?? "").Trim().ToUpperInvariant(), Importe: f.Decimal("Importe")),
            idSociedad, ServicioExtractoPayPal.Formato, ServicioImportacionN43.EstadoRevertido);
        var ids = lineas.Select(l => l.Id).Concat(todasPayPal.Select(l => l.Id)).Distinct().ToList();
        var (imputaciones, contabilizadas) = await EstadoAsync(s, ids);
        var puente = ServicioLineasN43.CuentaPuentePredeterminada;
        decimal Puente(int id) => imputaciones.GetValueOrDefault(id)?.Where(i => i.Codigo == puente).Sum(i => i.Importe) ?? 0m;
        string Cuentas(int id) => string.Join(", ", imputaciones.GetValueOrDefault(id)?.Select(i => i.Codigo).Distinct() ?? []);

        var entrada = new EntradaCuadrePayPal(movimientos,
            lineas.Select(l => new LineaBancoCuadre(l.Id, l.Fecha, l.Sentido, l.Importe, l.Concepto, l.Cuenta is int c && bancos.TryGetValue(c, out var n) && n.Length > 0 ? n : "banco",
                contabilizadas.Contains(l.Id), Puente(l.Id), Cuentas(l.Id))).OrderBy(l => l.Fecha).ThenBy(l => l.Id).ToList(),
            todasPayPal.ToDictionary(l => l.Id, l => new LineaPayPalCuadre(l.Id, l.Sentido, l.Importe, contabilizadas.Contains(l.Id), Puente(l.Id), Cuentas(l.Id))),
            desde, ServicioExtractoPayPal.CompensadoDe(socios.Select(x => (x.Sentido, x.Importe, x.Concepto))), hastaBanco);
        var resultado = ReglaCuadrePayPal.Comprobar(entrada);

        // Saldos del ejercicio de trabajo.
        var idEjercicio = await s.EscalarAsync("SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio = ?", idSociedad, ejercicio.ToString(CultureInfo.InvariantCulture));
        if (idEjercicio is null or DBNull) return resultado;
        var idEj = Convert.ToInt32(idEjercicio, CultureInfo.InvariantCulture);
        var codigo572 = cuentaPayPal < 0 ? null : await s.EscalarAsync(
            "SELECT TOP 1 c.Codigo FROM ConfiguracionesContablesCuentaBancaria AS cc INNER JOIN CuentasContables AS c ON c.IdIdentidadContable = cc.IdIdentidadContableBanco " +
            "WHERE cc.IdCuentaBancaria = ? AND c.IdSociedadEjercicio = ? ORDER BY cc.FechaDesde DESC", cuentaPayPal, idEj) as string;
        var codigoSocios = await ServicioExtractoPayPal.CuentaSociosAsync(s, idSociedad);
        var sociosEsperado = -socios.Sum(x => x.Sentido == "H" ? x.Importe : -x.Importe);
        var sinAsiento = todasPayPal.Count(l => !contabilizadas.Contains(l.Id));
        return resultado with
        {
            Saldos = new SaldosCuadrePayPal(ejercicio, puente, await SaldoAsync(s, idEj, puente), await SaldoLineasAsync(s, idEj, puente, ids),
                codigo572?.Trim(), codigo572 is null ? 0m : await SaldoAsync(s, idEj, codigo572.Trim()),
                codigoSocios, await SaldoLineasAsync(s, idEj, codigoSocios, socios.Select(x => x.Id).ToList()), sociosEsperado, sinAsiento),
        };
    });

    /// <summary>Saldo (debe − haber) de la cuenta en el ejercicio, con los asientos contabilizados.</summary>
    private static async Task<decimal> SaldoAsync(ISesionDatos s, int idEjercicio, string codigo) =>
        await s.EscalarAsync(
            "SELECT SUM(IIF(p.ImporteDebe IS NULL, 0, p.ImporteDebe)) - SUM(IIF(p.ImporteHaber IS NULL, 0, p.ImporteHaber)) FROM Asientos AS a INNER JOIN Apuntes AS p ON a.IdAsiento = p.IdAsiento " +
            "WHERE a.IdSociedadEjercicio = ? AND a.EstadoAsiento = 1 AND p.CuentaContable = ?", idEjercicio, codigo) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : 0m;

    /// <summary>Saldo de la cuenta en el ejercicio, solo con los asientos de las líneas indicadas.</summary>
    private static async Task<decimal> SaldoLineasAsync(ISesionDatos s, int idEjercicio, string codigo, IReadOnlyCollection<int> lineas)
    {
        var total = 0m;
        foreach (var bloque in lineas.Distinct().Chunk(200))
            if (await s.EscalarAsync(
                    "SELECT SUM(IIF(p.ImporteDebe IS NULL, 0, p.ImporteDebe)) - SUM(IIF(p.ImporteHaber IS NULL, 0, p.ImporteHaber)) FROM Apuntes AS p INNER JOIN Asientos AS a ON a.IdAsiento = p.IdAsiento " +
                    "WHERE a.IdSociedadEjercicio = ? AND a.EstadoAsiento = 1 AND p.CuentaContable = ? AND a.IdAsiento IN " +
                    $"(SELECT c.IdAsiento FROM ContabilizacionesLineaExtracto AS c WHERE c.Estado <> 'ANULADA' AND c.IdLineaExtractoBancario IN ({ConsultaLineasN43.Lista(bloque)}))",
                    idEjercicio, codigo) is { } v and not DBNull)
                total += Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        return total;
    }

    private sealed record Imputacion(string Codigo, decimal Importe);

    /// <summary>Imputaciones vivas (código e importe firmado) y líneas con asiento vivo.</summary>
    private static async Task<(Dictionary<int, List<Imputacion>> Imputaciones, HashSet<int> Contabilizadas)> EstadoAsync(ISesionDatos s, IReadOnlyCollection<int> ids)
    {
        var imputaciones = new Dictionary<int, List<Imputacion>>();
        var contabilizadas = new HashSet<int>();
        var codigos = new Dictionary<int, string>();
        foreach (var bloque in ids.Distinct().Chunk(200))
        {
            var lista = ConsultaLineasN43.Lista(bloque);
            var filas = await s.ConsultarAsync(
                $"SELECT IdLineaExtractoBancario, IdIdentidadContable, ImporteFirmado FROM ImputacionesLineaExtractoBancario WHERE Estado <> 'DESCARTADA' AND IdLineaExtractoBancario IN ({lista})",
                f => (Linea: f.Entero("IdLineaExtractoBancario"), Identidad: f.Entero("IdIdentidadContable"), Importe: f.Decimal("ImporteFirmado")));
            foreach (var f in filas)
            {
                if (!codigos.TryGetValue(f.Identidad, out var codigo))
                    codigos[f.Identidad] = codigo = await s.EscalarAsync("SELECT TOP 1 Codigo FROM CuentasContables WHERE IdIdentidadContable = ? ORDER BY IdSociedadEjercicio DESC", f.Identidad) is string c ? c.Trim() : "";
                if (!imputaciones.TryGetValue(f.Linea, out var l)) imputaciones[f.Linea] = l = [];
                l.Add(new Imputacion(codigo, f.Importe));
            }
            foreach (var id in await s.ConsultarAsync(
                         "SELECT c.IdLineaExtractoBancario FROM ContabilizacionesLineaExtracto AS c INNER JOIN Asientos AS a ON c.IdAsiento = a.IdAsiento " +
                         $"WHERE c.Estado <> 'ANULADA' AND c.IdLineaExtractoBancario IN ({lista})", f => f.Entero("IdLineaExtractoBancario")))
                contabilizadas.Add(id);
        }
        return (imputaciones, contabilizadas);
    }
}

/// <summary>
/// Un movimiento de PayPal con línea en el extracto de PayPal, para Líneas N43 (norma43/integracion-con-paypal 2026-12-06 09:05): las recargas y
/// retiradas se ocultan por defecto y se contabilizan con su pareja (la línea del banco que cubrieron o el pago que cubrió la recarga).
/// </summary>
public sealed record EnlacePayPalN43(string IdTransaccion, string? IdReferencia, string Evento, int IdLinea, int? IdLineaBanco)
{
    /// <summary>Líneas que son recargas o retiradas de PayPal y, por línea, las recargas o retiradas que se contabilizan con ella.</summary>
    public static (HashSet<int> Traspasos, Dictionary<int, IReadOnlyList<int>> Companeras) Calcular(IReadOnlyList<EnlacePayPalN43> movimientos)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        var lineaDe = movimientos.GroupBy(m => m.IdTransaccion, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().IdLinea, StringComparer.Ordinal);
        var traspasos = new HashSet<int>();
        var companeras = new Dictionary<int, List<int>>();
        void Anadir(int de, int linea)
        {
            if (de == linea) return;
            if (!companeras.TryGetValue(de, out var l)) companeras[de] = l = [];
            if (!l.Contains(linea)) l.Add(linea);
        }
        foreach (var m in movimientos.Where(m => m.Evento is "T0300" or "T0400" or "T0403"))
        {
            traspasos.Add(m.IdLinea);
            if (m.IdLineaBanco is int banco) Anadir(banco, m.IdLinea);
            // El pago se contabiliza con la recarga que lo cubrió; la retirada, solo con su abono en el banco.
            if (m.Evento == "T0300" && m.IdReferencia is { } r && lineaDe.TryGetValue(r, out var pago)) Anadir(pago, m.IdLinea);
        }
        return (traspasos, companeras.ToDictionary(x => x.Key, x => (IReadOnlyList<int>)x.Value));
    }
}
