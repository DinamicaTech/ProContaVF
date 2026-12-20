using System.Globalization;
using ProConta.Norma43.Asignacion;

namespace ProConta.Norma43.Lineas;

/// <summary>Filtro de estado de la pantalla de líneas N43.</summary>
public enum FiltroEstadoN43
{
    Todas,
    /// <summary>Sin contabilizar (sin cuenta o con cuenta pendiente) o aparcadas en la 555 de pendientes de su banco.</summary>
    Pendientes,
    SinCuenta,
    ConCuenta,
    /// <summary>Contabilizadas, por ProContaVF o en el ERP, salvo las aparcadas en la 555.</summary>
    Contabilizadas,
    /// <summary>Aparcadas en la 555 de pendientes de su banco y contabilizadas: falta su cuenta buena (norma43/conciliacion 2026-11-29 09:40).</summary>
    EnPendientes,
}

/// <summary>
/// Filtros de la pantalla de líneas N43 (norma43/pantallas), combinados en Y: estado, cuenta bancaria, texto, importe y fechas.
/// Los ejercicios no van aquí: deciden qué líneas se leen. Cada filtro activo es una ficha que se quita por separado.
/// </summary>
public sealed record FiltroLineasN43(
    FiltroEstadoN43 Estado = FiltroEstadoN43.Todas,
    int? IdCuentaBancaria = null,
    string? Texto = null,
    decimal? Importe = null,
    DateTime? Desde = null,
    DateTime? Hasta = null,
    bool ImporteConDecimales = false,
    bool VerTraspasosPayPal = false)
{
    public static readonly FiltroLineasN43 Ninguno = new();

    /// <summary>Margen de la búsqueda por importe cuando se escriben decimales (norma43/pantallas 2026-11-13 13:20).</summary>
    public const decimal MargenImporte = 0.50m;

    /// <summary>
    /// Búsqueda por importe, sin signo (cargo o abono): si se escribe sin decimales, encajan los importes con esa parte entera
    /// (100 encuentra de 100,00 a 100,99); si se escriben decimales, los que están a ±0,50 € (100,30 encuentra de 99,80 a 100,80).
    /// </summary>
    public static bool CumpleImporte(decimal buscado, bool conDecimales, decimal importe)
    {
        var b = Math.Abs(buscado);
        var i = Math.Abs(importe);
        return conDecimales ? Math.Abs(i - b) <= MargenImporte : Math.Truncate(i) == Math.Truncate(b);
    }

    /// <summary>True si el texto escrito en el filtro de importe lleva parte decimal (coma, o punto seguido de una o dos cifras al final).</summary>
    public static bool TieneDecimales(string? texto)
    {
        var t = (texto ?? "").Replace("€", "").Trim();
        return t.Contains(',') || System.Text.RegularExpressions.Regex.IsMatch(t, @"\.\d{1,2}$");
    }

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>True si la línea pasa todos los filtros activos.</summary>
    public bool Cumple(LineaN43 l)
    {
        ArgumentNullException.ThrowIfNull(l);
        var estado = Estado switch
        {
            FiltroEstadoN43.Pendientes => l.Estado is EstadoLineaN43.SinCuenta or EstadoLineaN43.ConCuenta || l.AparcadaContabilizada,
            FiltroEstadoN43.SinCuenta => l.Estado == EstadoLineaN43.SinCuenta,
            FiltroEstadoN43.ConCuenta => l.Estado == EstadoLineaN43.ConCuenta,
            FiltroEstadoN43.Contabilizadas => l.Estado is EstadoLineaN43.Contabilizada or EstadoLineaN43.ContabilizadaErp && !l.AparcadaContabilizada,
            FiltroEstadoN43.EnPendientes => l.AparcadaContabilizada,
            _ => true,
        };
        if (!estado) return false;
        // Las recargas y retiradas del extracto de PayPal se ocultan salvo que se pidan (norma43/integracion-con-paypal 2026-12-06 09:05).
        if (l.EsTraspasoPayPal && !VerTraspasosPayPal) return false;
        if (IdCuentaBancaria is int c && l.IdCuentaBancaria != c) return false;
        // El importe se compara sin signo (cargo o abono), al céntimo.
        if (Importe is decimal i && !CumpleImporte(i, ImporteConDecimales, l.Importe)) return false;
        if (Desde is DateTime d && l.FechaOperacion < d.Date) return false;
        if (Hasta is DateTime h && l.FechaOperacion > h.Date) return false;
        if (!string.IsNullOrWhiteSpace(Texto) && !CumpleTexto(l, Texto)) return false;
        return true;
    }

    /// <summary>
    /// El texto se busca, sin distinguir mayúsculas, acentos ni signos, en el concepto, las referencias, el documento, el tipo, el banco,
    /// las cuentas de origen y destino (código y nombre) y las notas (norma43/pantallas 2026-12-20 19:34); no en el importe, que tiene su filtro; varias palabras separadas por espacios deben aparecer todas. Una palabra «#Id»
    /// (p. ej. «#12345») busca la línea con ese Id exacto; con varias, encaja cualquiera de ellas (norma43/pantallas 2026-12-11 10:40).
    /// </summary>
    private static bool CumpleTexto(LineaN43 l, string texto)
    {
        var palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ids = palabras.Select(IdDePalabra).Where(i => i is not null).ToList();
        if (ids.Count > 0 && !ids.Contains(l.Id)) return false;
        var donde = ReglasPalabrasClave.Normalizar(string.Join(" ", l.TextoBusqueda, l.Tipo, l.NombreBanco, l.CuentaOrigen, l.NombreCuentaOrigen,
            string.Join(" ", l.Destinos.Select(d => $"{d.Cuenta} {d.Nombre}")), l.Notas));
        return palabras.Where(p => IdDePalabra(p) is null).Select(ReglasPalabrasClave.Normalizar).Where(p => p.Length > 0).All(p => donde.Contains(p, StringComparison.Ordinal));
    }

    /// <summary>El Id de una palabra «#12345» del filtro de texto, o null si no lo es.</summary>
    public static int? IdDePalabra(string palabra) =>
        palabra.Length > 1 && palabra[0] == '#' && int.TryParse(palabra.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>El texto del filtro que enseña solo esas líneas: «#12345 #12346».</summary>
    public static string TextoIds(IEnumerable<int> ids) => string.Join(" ", ids.Distinct().Select(i => "#" + i.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Fichas de los filtros activos, en orden, con el texto que se ve y la clave para quitarlas.</summary>
    public IReadOnlyList<(string Clave, string Texto)> Fichas(Func<int, string>? nombreBanco = null)
    {
        var r = new List<(string, string)>();
        if (Estado != FiltroEstadoN43.Todas) r.Add(("estado", "Estado: " + TextoEstado(Estado)));
        if (IdCuentaBancaria is int c) r.Add(("banco", "Banco: " + (nombreBanco?.Invoke(c) ?? c.ToString(CultureInfo.InvariantCulture))));
        if (!string.IsNullOrWhiteSpace(Texto)) r.Add(("texto", $"Texto: «{Texto.Trim()}»"));
        if (Importe is decimal i)
            r.Add(("importe", ImporteConDecimales
                ? $"Importe: {Math.Abs(i).ToString("N2", Es)} € ± {MargenImporte.ToString("N2", Es)} €"
                : $"Importe: {Math.Truncate(Math.Abs(i)).ToString("N0", Es)},xx €"));
        if (Desde is DateTime d) r.Add(("desde", "Desde " + d.ToString("dd/MM/yyyy", Es)));
        if (Hasta is DateTime h) r.Add(("hasta", "Hasta " + h.ToString("dd/MM/yyyy", Es)));
        if (VerTraspasosPayPal) r.Add(("paypal", "Con recargas y retiradas de PayPal"));
        return r;
    }

    /// <summary>El mismo filtro sin la ficha indicada.</summary>
    public FiltroLineasN43 Sin(string clave) => clave switch
    {
        "estado" => this with { Estado = FiltroEstadoN43.Todas },
        "banco" => this with { IdCuentaBancaria = null },
        "texto" => this with { Texto = null },
        "importe" => this with { Importe = null, ImporteConDecimales = false },
        "desde" => this with { Desde = null },
        "hasta" => this with { Hasta = null },
        "paypal" => this with { VerTraspasosPayPal = false },
        _ => this,
    };

    public static string TextoEstado(FiltroEstadoN43 e) => e switch
    {
        FiltroEstadoN43.Pendientes => "pendientes de contabilizar",
        FiltroEstadoN43.SinCuenta => "sin cuenta",
        FiltroEstadoN43.ConCuenta => "con cuenta, sin contabilizar",
        FiltroEstadoN43.Contabilizadas => "contabilizadas",
        FiltroEstadoN43.EnPendientes => "en la 555 de pendientes",
        _ => "todas",
    };

    /// <summary>Estado de la línea para la rejilla: el de <see cref="LineaN43.Estado"/> o, si está aparcada y contabilizada, «En la 555».</summary>
    public static string TextoEstado(LineaN43 l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return l.AparcadaContabilizada ? "En la 555" : TextoEstado(l.Estado);
    }

    public static string TextoEstado(EstadoLineaN43 e) => e switch
    {
        EstadoLineaN43.SinCuenta => "Sin cuenta",
        EstadoLineaN43.ConCuenta => "Por contabilizar",
        EstadoLineaN43.Contabilizada => "Contabilizada",
        _ => "Contabilizada en el ERP",
    };
}

/// <summary>
/// Qué acciones del menú contextual admite una selección de líneas (norma43/pantallas) y, si no la admiten, por qué (el texto va en el
/// tooltip de la opción desactivada). Una sola regla para el menú, los atajos y las pruebas.
/// </summary>
public sealed record AccionesLineasN43(
    string? AsignarCuenta,
    string TextoContabilizar, string? Contabilizar, IReadOnlyList<int> AContabilizar,
    string? Deshacer, IReadOnlyList<int> ADeshacer,
    string? ActualizarTextos,
    string TextoReasignar, string? Reasignar,
    string? PalabrasClave,
    string? Traspaso,
    string? VerAsiento,
    string? BuscarPorImporte,
    string? ExplotarRemesa = "Selecciona una línea.",
    string? ConciliarDevueltas = "Selecciona una línea.",
    string? DeshacerExplosion = "Selecciona una línea.",
    string? PagoDividendos = "Selecciona una línea.",
    string? DividirLinea = "Selecciona una línea.",
    string? DeshacerDivision = "Selecciona una línea.")
{
    /// <summary>Líneas cuyo asiento es de ProContaVF: las únicas cuyos textos se actualizan (las del ERP conservan los suyos).</summary>
    public IReadOnlyList<int> AActualizar { get; init; } = [];

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Evalúa las acciones para la selección (las filas seleccionadas que se ven).</summary>
    public static AccionesLineasN43 Evaluar(IReadOnlyList<LineaN43> sel)
    {
        ArgumentNullException.ThrowIfNull(sel);
        var n = sel.Count;
        var ninguna = n == 0 ? "Selecciona una o varias líneas (Ctrl o Mayús para elegir varias)." : null;
        var cerrada = sel.FirstOrDefault(l => l.EjercicioCerrado);
        var soloLectura = cerrada is null ? null : $"El ejercicio {cerrada.Ejercicio} está cerrado: sus líneas solo se consultan. Quítalas de la selección o reabre el ejercicio.";
        var erp = sel.FirstOrDefault(l => l.Estado == EstadoLineaN43.ContabilizadaErp);
        // Las del ERP con un asiento «de banco limpio» propio sí admiten cuenta: al ponérsela se sustituye su asiento (norma43/conciliacion
        // 2026-11-29 09:40, ampliado de las aparcadas en la 555 a cualquier contrapartida en norma43/asignacion-cuentas 2026-12-08 10:23).
        var erpFija = sel.FirstOrDefault(l => l.Estado == EstadoLineaN43.ContabilizadaErp && !ErpSustituible(l));
        var porErp = erpFija is null ? null
            : erpFija.BloqueoDeshacerErp is null
                ? $"El {Minuscula(erpFija.Rotulo)} se contabilizó en el ERP (asiento {erpFija.IdAsiento}): deshaz antes su asiento con «Deshacer el asiento…» y vuelve a intentarlo."
                : $"El {Minuscula(erpFija.Rotulo)} se contabilizó en el ERP (asiento {erpFija.IdAsiento}): no se toca desde aquí. Corrígelo desde el Mayor con doble clic en su cuenta.";

        var asignar = ninguna ?? soloLectura ?? porErp;

        var aContabilizar = sel.Where(l => l.Estado is EstadoLineaN43.ConCuenta or EstadoLineaN43.Contabilizada).Select(l => l.Id).ToList();
        var todasYa = aContabilizar.Count > 0 && sel.Where(l => aContabilizar.Contains(l.Id)).All(l => l.Estado == EstadoLineaN43.Contabilizada);
        var textoContabilizar = (todasYa ? "Recontabilizar" : "Contabilizar") + (n > 1 && aContabilizar.Count > 0 ? $" ({aContabilizar.Count})" : "");
        var contabilizar = ninguna ?? soloLectura ?? (aContabilizar.Count == 0
            ? sel.All(l => l.Estado == EstadoLineaN43.SinCuenta)
                ? (n == 1 ? "La línea no tiene cuenta" : "Ninguna línea tiene cuenta") + ": asígnasela con «Asignar cuenta…» (F2) o «Reasignar por palabras clave»."
                : "Ninguna línea se puede contabilizar: las contabilizadas en el ERP se corrigen desde el Mayor y las que no tienen cuenta necesitan una (F2)."
            : null);

        var propias = sel.Where(l => l.Estado == EstadoLineaN43.Contabilizada).Select(l => l.Id).ToList();
        string? SinContabilizadas(string erpTexto) => erp is not null ? erpTexto
            : n == 1 ? "La línea no está contabilizada." : "Ninguna línea seleccionada está contabilizada.";
        var sinPropias = propias.Count == 0
            ? SinContabilizadas("Solo hay líneas contabilizadas en el ERP: sus textos son los del ERP y no se actualizan; se corrigen desde el Mayor.")
            : null;
        // Deshacer (norma43/conciliacion 2026-11-25 15:30): las de ProContaVF y las del ERP cuyo asiento es «de banco limpio».
        var aDeshacer = sel.Where(l => l.Estado == EstadoLineaN43.Contabilizada || l is { Estado: EstadoLineaN43.ContabilizadaErp, BloqueoDeshacerErp: null })
            .Select(l => l.Id).ToList();
        var erpBloqueada = sel.FirstOrDefault(l => l.Estado == EstadoLineaN43.ContabilizadaErp && l.BloqueoDeshacerErp is not null);
        var deshacer = ninguna ?? soloLectura ?? (aDeshacer.Count > 0 ? null
            : SinContabilizadas(erpBloqueada is null ? "" : $"El {Minuscula(erpBloqueada.Rotulo)} se contabilizó en el ERP. {erpBloqueada.BloqueoDeshacerErp}"));
        var actualizar = ninguna ?? soloLectura ?? sinPropias;

        // Sin selección, la reasignación actúa sobre todas las pendientes sin cuenta; con selección, sobre las seleccionadas sin asiento.
        var textoReasignar = n == 0 ? "Reasignar por palabras clave (todas las pendientes)" : "Reasignar por palabras clave" + (n > 1 ? $" ({n})" : "");
        // Las aparcadas en la 555 de pendientes (de ProContaVF) sí se reasignan: si reciben cuenta, se regenera su asiento.
        var reasignar = soloLectura ?? (n > 0 && sel.All(l => l.IdAsiento is not null && !(l.AparcadaContabilizada && l.AsientoPropio))
            ? "Las líneas contabilizadas no se reasignan, salvo las aparcadas en la 555 de pendientes: deshaz antes su asiento si quieres cambiarles la cuenta."
            : null);

        var palabras = n != 1 ? (n == 0 ? "Selecciona una línea." : "Las palabras clave se crean desde una sola línea: deja seleccionada solo una.") : null;

        string? traspaso;
        if (n != 2) traspaso = "Selecciona exactamente dos líneas: el cargo en un banco y el abono en el otro.";
        else
        {
            var (a, b) = (sel[0], sel[1]);
            traspaso = soloLectura
                ?? (a.Sentido == b.Sentido ? $"Las dos líneas son {(a.EsCargo ? "cargos" : "abonos")}: un traspaso es un cargo en un banco y un abono en el otro." : null)
                ?? (a.Importe != b.Importe ? $"Los importes no coinciden ({a.Importe.ToString("N2", Es)} € y {b.Importe.ToString("N2", Es)} €): un traspaso mueve el mismo importe." : null)
                ?? (a.IdCuentaBancaria is not null && a.IdCuentaBancaria == b.IdCuentaBancaria ? "Las dos líneas son de la misma cuenta bancaria: un traspaso va de un banco a otro." : null)
                ?? (!a.PendienteDeAplicar || !b.PendienteDeAplicar ? "Alguna de las dos ya está contabilizada con su cuenta: deshaz antes su asiento con «Deshacer el asiento…» (las aparcadas en la 555 de pendientes sí valen)." : null);
        }

        // Buscar por importe (norma43/busqueda-por-importe): enlazar facturas no cambia asientos, así que vale también para las contabilizadas.
        var buscar = ninguna ?? soloLectura;

        var verAsiento = n != 1 ? (n == 0 ? "Selecciona una línea." : "Se abre el asiento de una sola línea.") : null;

        // Remesas y devoluciones de recibos (norma43/remesas): sobre una sola línea del banco.
        var una = n != 1 ? (n == 0 ? "Selecciona una línea." : "Se hace sobre una sola línea: deja seleccionada solo una.") : null;
        var l1 = n == 1 ? sel[0] : null;
        var conciliadaDevolucion = l1 is not null && l1.Destinos.Any(d => d.Origen == "DEVOLUCION");
        var explotar = una ?? soloLectura ?? (l1!.EsRecibo ? "Esta línea ya es un recibo de una remesa explotada: elige la remesa del banco."
            : l1.Explotada ? "Esta remesa ya está explotada: para repetirla, usa antes «Deshacer explosión»."
            : l1.EsCargo ? "Una remesa es un abono del banco; para un recibo devuelto usa «Conciliar facturas devueltas…»." : null);
        var devueltas = una ?? soloLectura ?? (l1!.EsRecibo ? "Esta línea ya es un recibo de una devolución explotada: elige la devolución del banco."
            : l1.Explotada || conciliadaDevolucion ? "Esta devolución ya está conciliada: para repetirla, usa antes «Deshacer explosión»."
            : !l1.EsCargo ? "Un recibo devuelto es un cargo del banco; para una remesa usa «Explotar remesa…»." : null);
        // Dividir línea (norma43/dividir-linea): sobre una sola línea del banco; la dividida se deshace con «Deshacer división».
        var dividida = l1 is not null && l1.Explotada && l1.Destinos.Any(d => d.Origen == Remesas.ServicioRemesasN43.OrigenDivision);
        var deshacerExplosion = dividida ? "Este movimiento está dividido a mano: usa «Deshacer división»." : una ?? soloLectura ?? (l1!.Explotada || conciliadaDevolucion ? null
            : l1.EsRecibo ? "Esta línea es un recibo: deshaz la explosión desde la remesa o la devolución del banco."
            : "Esta línea no está explotada ni conciliada con recibos devueltos.");

        // Pago de dividendos (contabilidad/procesos/aplicacion-resultado): un solo cargo, sin contabilizar ni explotar; aparcado en la 555 de
        // pendientes también vale (norma43/pantallas 2026-12-13 14:19): su asiento provisional se sustituye.
        var dividendos = una ?? soloLectura ?? (l1!.EsRecibo ? "Esta línea ya es parte de un desglose: elige la línea del banco."
            : l1.Explotada ? "Este movimiento ya está desglosado: para repetirlo, usa antes «Deshacer explosión»."
            : !l1.EsCargo ? "Un pago de dividendos es un cargo del banco y esta línea es un abono."
            : !l1.PendienteDeAplicar ? "La línea ya está contabilizada con su cuenta: deshaz antes su asiento con «Deshacer el asiento…»." : null);

        var dividir = una ?? soloLectura ?? (l1 is null ? null : Remesas.ServicioRemesasN43.BloqueoDivision(l1) is { } bd ? $"{bd.Mensaje} {bd.AccionCorrectora}".Trim() : null);
        var deshacerDivision = una ?? soloLectura ?? (dividida ? null
            : l1!.EsRecibo ? "Esta línea es una parte de un desglose: deshazlo desde el movimiento del banco."
            : "Este movimiento no está dividido.");

        return new AccionesLineasN43(asignar, textoContabilizar, contabilizar, aContabilizar, deshacer, aDeshacer, actualizar, textoReasignar, reasignar, palabras, traspaso, verAsiento, buscar,
            explotar, devueltas, deshacerExplosion, dividendos, dividir, deshacerDivision) { AActualizar = propias };
    }

    private static string Minuscula(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    /// <summary>Línea del ERP aparcada en la 555 de pendientes cuyo asiento, «de banco limpio» y solo suyo, se sustituye al ponerle cuenta.</summary>
    public static bool ErpSustituible(LineaN43 l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return l is { Estado: EstadoLineaN43.ContabilizadaErp, BloqueoDeshacerErp: null } && l.LineasMismoAsiento.Count == 0;
    }

    /// <summary>
    /// Líneas que trata «Contabilizar pendientes» (norma43/conciliacion 2026-11-29 09:40) entre las que se ven con los filtros: las pendientes
    /// sin asiento de ejercicios abiertos, salvo las remesas o devoluciones aún sin explotar o conciliar (palabra clave Especial 5 o 6).
    /// Las sin cuenta se aparcan antes en la 555 de su banco.
    /// </summary>
    public static IReadOnlyList<LineaN43> ParaContabilizarPendientes(IEnumerable<LineaN43> visibles)
    {
        ArgumentNullException.ThrowIfNull(visibles);
        return visibles.Where(l => !l.EjercicioCerrado && l.IdAsiento is null && l.Estado is EstadoLineaN43.SinCuenta or EstadoLineaN43.ConCuenta
            && !(l.Especial is not null && ReglasPalabrasClave.AdmiteSinCuenta(l.Especial) && !l.Explotada)).ToList();
    }

    /// <summary>
    /// Las líneas a contabilizar más las recargas o retiradas del extracto de PayPal que las acompañan (norma43/integracion-con-paypal
    /// 2026-12-06 09:05): la de un cargo o abono de PayPal del banco y la recarga del pago en PayPal, aunque estén ocultas. Solo las que tienen
    /// cuenta, no tienen asiento y son de un ejercicio abierto; las demás no se tocan.
    /// </summary>
    public static IReadOnlyList<int> ConCompanerasPayPal(IReadOnlyList<int> ids, IReadOnlyDictionary<int, LineaN43> lineas)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(lineas);
        var r = ids.ToList();
        foreach (var id in ids)
            if (lineas.TryGetValue(id, out var l))
                foreach (var c in l.CompanerasPayPal)
                    if (!r.Contains(c) && lineas.TryGetValue(c, out var cl) && cl.Estado == EstadoLineaN43.ConCuenta && !cl.EjercicioCerrado) r.Add(c);
        return r;
    }
}
