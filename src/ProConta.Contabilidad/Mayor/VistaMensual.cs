using System.Globalization;
using System.Text;
using ProConta.Contabilidad.Mayor.Numeracion;

namespace ProConta.Contabilidad.Mayor;

/// <summary>Estado de un mes de la vista mensual (contabilidad/mayor/vista-mensual 2026-12-10).</summary>
public enum EstadoMes
{
    /// <summary>Pendiente entre −0,05 € y 0,05 €: «Cobrado» en clientes, «Pagado» en proveedores.</summary>
    AlDia,
    /// <summary>Nada cobrado o pagado. Cuenta desde que se emite la factura.</summary>
    Pendiente,
    /// <summary>Cobrado o pagado en parte.</summary>
    Parcial,
    /// <summary>Cobrado o pagado más de lo facturado.</summary>
    DeMas,
    /// <summary>Un mes sin factura entre la primera y la última, en una subcuenta regular.</summary>
    SinFactura
}

/// <summary>Qué es un movimiento dentro de la vista mensual.</summary>
public enum TipoMovimientoMes
{
    Factura,
    /// <summary>Cobro (clientes) o pago (proveedores) del banco.</summary>
    Cobro,
    /// <summary>Movimiento del banco de signo contrario al cobro: un recibo devuelto.</summary>
    Devolucion,
    Apertura,
    /// <summary>Ni factura ni banco: regularizaciones, paso a incobrable, cuadres de céntimos.</summary>
    Ajuste
}

/// <summary>Lo que la vista mensual necesita saber de un apunte además de lo que lee el Mayor.</summary>
/// <param name="EsBanco">Movimiento del banco (asiento de una línea N43 o cobro, pago o devolución importado de ContaSol).</param>
/// <param name="FechaFactura">Fecha de la factura de su asiento; null si no la tiene.</param>
public sealed record InfoApunteMensual(bool EsBanco, DateTime? FechaFactura);

/// <summary>Un apunte dentro de la vista mensual.</summary>
/// <param name="Importe">Con el signo de la factura: positivo lo que aumenta la deuda (factura, devolución), negativo el cobro o pago.</param>
/// <param name="Motivo">Por qué no tiene mes (solo en los movimientos sin mes).</param>
/// <param name="MesPropuesto">Mes al que se propone asignarlo, con el número de factura que recibiría.</param>
public sealed record MovimientoMensual(ApunteMayor Apunte, TipoMovimientoMes Tipo, decimal Importe, string? Motivo = null,
    DateTime? MesPropuesto = null, string? NumeroPropuesto = null);

/// <summary>Un mes de la vista mensual: las facturas emitidas en él y los movimientos que llevan su número.</summary>
/// <param name="Mes">Primer día del mes.</param>
/// <param name="Facturas">Números de las facturas del mes, en orden de fecha.</param>
/// <param name="Cobrado">Cobrado o pagado, ya descontadas las devoluciones.</param>
/// <param name="Devoluciones">Recibos devueltos del mes.</param>
/// <param name="UltimoCobro">Fecha del último cobro o pago, si hay algo cobrado.</param>
/// <param name="DiasUltimoCobro">Días entre la primera factura del mes y el último cobro.</param>
public sealed record MesMayor(DateTime Mes, IReadOnlyList<string> Facturas, decimal Facturado, decimal Cobrado, int Devoluciones, decimal Devuelto,
    EstadoMes Estado, DateTime? UltimoCobro, int? DiasUltimoCobro, IReadOnlyList<MovimientoMensual> Movimientos)
{
    public decimal Pendiente => Facturado - Cobrado;

    /// <summary>Cuenta para reclamar o pagar: pendiente o parcial.</summary>
    public bool PorReclamar => Estado is EstadoMes.Pendiente or EstadoMes.Parcial;

    /// <summary>Tiene algo que revisar: todo menos los meses al día.</summary>
    public bool EsIncidencia => Estado != EstadoMes.AlDia;
}

/// <summary>Resultado de la vista mensual de una subcuenta.</summary>
/// <param name="Aplicable">La vista tiene sentido para lo que se ve; si no, <paramref name="PorQueNo"/> lo explica y dice qué hacer.</param>
/// <param name="EsCliente">Subcuenta 43 (se cobra); si no, 40 o 41 (se paga).</param>
/// <param name="SinMes">Movimientos que no se sabe de qué mes son, en orden de fecha.</param>
public sealed record ResultadoMensual(bool Aplicable, string? PorQueNo, bool EsCliente, IReadOnlyList<MesMayor> Meses, IReadOnlyList<MovimientoMensual> SinMes)
{
    public static ResultadoMensual NoAplicable(string porQue) => new(false, porQue, true, [], []);

    /// <summary>Suma del pendiente de todos los meses.</summary>
    public decimal Pendiente => Meses.Sum(m => m.Pendiente);

    /// <summary>Neto de los movimientos sin mes, con el signo de la factura.</summary>
    public decimal SinMesNeto => SinMes.Sum(m => m.Importe);

    /// <summary>Invariante: pendiente por meses + sin mes = saldo de la subcuenta en la vista (deudor en clientes, acreedor en proveedores).</summary>
    public decimal Saldo => Pendiente + SinMesNeto;

    public IReadOnlyList<MesMayor> PorReclamar => Meses.Where(m => m.PorReclamar).ToList();

    /// <summary>
    /// Texto de los meses pendientes, listo para un correo: una línea por mes con su importe y su factura, y el total. Con
    /// <paramref name="soloMes"/>, solo ese mes. Vacío si no hay nada pendiente.
    /// </summary>
    public string TextoReclamar(string nombre, DateTime hoy, DateTime? soloMes = null)
    {
        var meses = soloMes is { } s ? Meses.Where(m => m.Mes == s && m.Pendiente > CalculadoraMayor.ToleranciaPendiente).ToList() : PorReclamar;
        if (meses.Count == 0) return "";
        var sb = new StringBuilder();
        sb.Append(EsCliente ? "Recibos pendientes de " : "Facturas pendientes de pago a ").Append(nombre).Append(" a ").Append(hoy.ToString("dd/MM/yyyy", CalculadoraMensual.Cultura)).Append(':');
        foreach (var m in meses)
        {
            sb.AppendLine().Append("- ").Append(CalculadoraMensual.NombreMes(m.Mes, mayuscula: true)).Append(": ").Append(CalculadoraMensual.Euros(m.Pendiente));
            if (m.Estado == EstadoMes.Parcial) sb.Append(" (de ").Append(CalculadoraMensual.Euros(m.Facturado)).Append(')');
            if (m.Facturas.Count > 0) sb.Append(" · factura ").Append(string.Join(", ", m.Facturas));
        }
        if (meses.Count > 1) sb.AppendLine().Append("Total: ").Append(CalculadoraMensual.Euros(meses.Sum(m => m.Pendiente)));
        return sb.ToString();
    }
}

/// <summary>
/// Vista «Mensual» del Mayor (contabilidad/mayor/vista-mensual): resume una subcuenta de cliente, proveedor o acreedor con una fila por
/// mes de factura. El mes de un movimiento es el de la fecha de la factura cuyo número lleva, no el del cobro; los movimientos sin
/// número, con un número que no es de ninguna factura de la subcuenta o que no son ni factura ni banco quedan aparte, sin mes.
/// No graba nada y no inventa asignaciones: como mucho propone un mes.
/// </summary>
public static class CalculadoraMensual
{
    /// <summary>Meses con factura, de los últimos doce, que hacen regular a una subcuenta (solo entonces se señalan los meses «Sin factura»).</summary>
    public const int MesesParaSerRegular = 10;

    public static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-ES");

    public const string PorQueUnaSubcuenta =
        "La vista mensual trabaja con una sola subcuenta de cliente, proveedor o acreedor (40, 41 o 43). Elige una sola subcuenta o cambia a otra vista.";
    public const string PorQuePlataforma =
        "Las subcuentas de plataformas de venta (Airbnb, Booking…) no tienen vista mensual: su comisión se compensa con los cobros y todos los meses saldrían pendientes. Usa la vista Compacto o Solo pendientes.";

    public static string NombreMes(DateTime mes, bool mayuscula = false)
    {
        var t = mes.ToString("MMMM yyyy", Cultura);
        return mayuscula ? char.ToUpper(t[0], Cultura) + t[1..] : t;
    }

    public static string Euros(decimal importe) => importe.ToString("#,##0.00", Formato.Cultura) + " €";

    private static DateTime Mes(DateTime fecha) => new(fecha.Year, fecha.Month, 1);
    private static int Indice(DateTime mes) => mes.Year * 12 + mes.Month;

    /// <param name="datos">Los apuntes que ha leído el Mayor para la vista.</param>
    /// <param name="ejercicios">Ejercicios de la vista (deciden qué aperturas continúan y no cuentan).</param>
    /// <param name="info">Por apunte, si es del banco y la fecha de su factura; el que falta se deduce del concepto y de la fecha del libro de IVA.</param>
    /// <param name="esPlataforma">La subcuenta es de una plataforma de venta.</param>
    public static ResultadoMensual Calcular(DatosMayor datos, IReadOnlyList<EjercicioMayor> ejercicios, IReadOnlyDictionary<int, InfoApunteMensual>? info = null,
        bool esPlataforma = false)
    {
        var cuentas = datos.Apuntes.Select(a => a.Cuenta).Distinct(StringComparer.Ordinal).ToList();
        if (cuentas.Count != 1 || !FuenteNumeracionAccess.EsDeLosGrupos(cuentas[0])) return ResultadoMensual.NoAplicable(PorQueUnaSubcuenta);
        if (esPlataforma) return ResultadoMensual.NoAplicable(PorQuePlataforma);
        var esCliente = cuentas[0].StartsWith("43", StringComparison.Ordinal);
        var anios = ejercicios.Select(e => e.Ejercicio).ToHashSet();
        decimal Signo(ApunteMayor a) => esCliente ? a.Debe - a.Haber : a.Haber - a.Debe;
        InfoApunteMensual Info(ApunteMayor a) => info is not null && info.TryGetValue(a.IdApunte, out var i)
            ? i
            : new InfoApunteMensual(FuenteNumeracionAccess.EsConceptoDeBanco(a.Concepto), a.FechaDocumento);

        // Las aperturas que continúan un ejercicio de la vista no cuentan, como en el Mayor.
        var apuntes = datos.Apuntes.Where(a => !(a.EsApertura && anios.Contains(a.Ejercicio - 1))).OrderBy(a => a.Fecha).ThenBy(a => a.IdAsiento).ThenBy(a => a.Orden).ToList();

        // Facturas: llevan número y, o bien su asiento tiene fecha de factura y aumentan la deuda (también si el asiento está enlazado
        // con una línea del banco, como la factura que nace de un cobro), o bien no son del banco y aumentan la deuda o son una
        // rectificativa con su fecha de factura.
        bool EsFactura(ApunteMayor a)
        {
            if (a.EsApertura || EmparejadorFacturas.SinNumero(a.Documento)) return false;
            var i = Info(a);
            if (i.FechaFactura is not null && Signo(a) > 0) return true;
            return !i.EsBanco && (Signo(a) > 0 || i.FechaFactura is not null);
        }
        DateTime FechaReal(ApunteMayor a) => Info(a).FechaFactura ?? a.Fecha;

        var mesDe = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        // Primero las facturas; después las rectificativas, que tienen su propio número y su mes.
        foreach (var a in apuntes.Where(EsFactura).OrderBy(a => Signo(a) > 0 ? 0 : 1).ThenBy(FechaReal))
            mesDe.TryAdd(EmparejadorFacturas.Clave(a.Documento), Mes(FechaReal(a)));

        var porMes = new SortedDictionary<DateTime, List<MovimientoMensual>>();
        var sinMes = new List<MovimientoMensual>();
        foreach (var a in apuntes)
        {
            var importe = Signo(a);
            var i = Info(a);
            if (a.EsApertura)
            {
                if (importe != 0)
                    sinMes.Add(new MovimientoMensual(a, TipoMovimientoMes.Apertura, importe,
                        $"Saldo que venía de {a.Ejercicio - 1}. Añade {a.Ejercicio - 1} a los ejercicios de la vista para repartirlo por meses."));
                continue;
            }
            var factura = EsFactura(a);
            var tipo = factura ? TipoMovimientoMes.Factura : !i.EsBanco ? TipoMovimientoMes.Ajuste : importe > 0 ? TipoMovimientoMes.Devolucion : TipoMovimientoMes.Cobro;
            var clave = EmparejadorFacturas.Clave(a.Documento);
            if (clave.Length > 0 && mesDe.TryGetValue(clave, out var mes))
            {
                if (!porMes.TryGetValue(mes, out var lista)) porMes[mes] = lista = [];
                lista.Add(new MovimientoMensual(a, tipo, importe));
                continue;
            }
            var motivo = clave.Length > 0
                ? $"El número {a.Documento!.Trim()} no es de ninguna factura de esta subcuenta en los ejercicios de la vista."
                : i.EsBanco ? "Sin número de factura." : "No es una factura ni un movimiento del banco, y no lleva número de factura.";
            sinMes.Add(new MovimientoMensual(a, tipo, importe, motivo));
        }

        var meses = porMes.Select(p => CrearMes(p.Key, p.Value, FechaReal)).ToList();
        meses = ConHuecos(meses);
        sinMes = sinMes.Select(m => Proponer(m, meses)).ToList();
        return new ResultadoMensual(true, null, esCliente, meses, sinMes);
    }

    private static MesMayor CrearMes(DateTime mes, List<MovimientoMensual> movimientos, Func<ApunteMayor, DateTime> fechaReal)
    {
        var facturas = movimientos.Where(m => m.Tipo == TipoMovimientoMes.Factura).ToList();
        var facturado = facturas.Sum(m => m.Importe);
        var devoluciones = movimientos.Where(m => m.Tipo == TipoMovimientoMes.Devolucion).ToList();
        var cobrado = -movimientos.Where(m => m.Tipo != TipoMovimientoMes.Factura).Sum(m => m.Importe);
        var pendiente = facturado - cobrado;
        var estado = Math.Abs(pendiente) <= CalculadoraMayor.ToleranciaPendiente ? EstadoMes.AlDia
            : pendiente < 0 ? EstadoMes.DeMas
            : cobrado > CalculadoraMayor.ToleranciaPendiente ? EstadoMes.Parcial
            : EstadoMes.Pendiente;
        var cobros = movimientos.Where(m => m.Tipo == TipoMovimientoMes.Cobro).ToList();
        DateTime? ultimo = cobrado > CalculadoraMayor.ToleranciaPendiente && cobros.Count > 0 ? cobros.Max(m => m.Apunte.Fecha) : null;
        var primera = facturas.Count > 0 ? facturas.Min(m => fechaReal(m.Apunte)) : mes;
        return new MesMayor(mes, facturas.Select(m => m.Apunte.Documento!.Trim()).Distinct(StringComparer.Ordinal).ToList(), facturado, cobrado, devoluciones.Count,
            devoluciones.Sum(m => m.Importe), estado, ultimo, ultimo is { } u ? (int)(u.Date - primera.Date).TotalDays : null, movimientos);
    }

    /// <summary>
    /// Añade los meses «Sin factura» entre la primera y la última factura, solo si la subcuenta es regular: factura en
    /// <see cref="MesesParaSerRegular"/> o más de los últimos doce meses (hasta el de su última factura).
    /// </summary>
    private static List<MesMayor> ConHuecos(List<MesMayor> meses)
    {
        if (meses.Count < 2) return meses;
        var ultimo = meses[^1].Mes;
        var desde = Indice(ultimo) - 11;
        if (meses.Count(m => Indice(m.Mes) >= desde) < MesesParaSerRegular) return meses;
        var hay = meses.ToDictionary(m => m.Mes);
        var todos = new List<MesMayor>();
        for (var m = meses[0].Mes; m <= ultimo; m = m.AddMonths(1))
            todos.Add(hay.TryGetValue(m, out var x) ? x : new MesMayor(m, [], 0m, 0m, 0, 0m, EstadoMes.SinFactura, null, null, []));
        return todos;
    }

    /// <summary>
    /// Propone un mes para un cobro o pago del banco sin mes: el que tiene pendiente justo ese importe (±0,05 €) y está cerca (del mes
    /// anterior a dos meses después de la fecha del movimiento); si hay varios, el más cercano. Nunca se asigna solo.
    /// </summary>
    private static MovimientoMensual Proponer(MovimientoMensual m, IReadOnlyList<MesMayor> meses)
    {
        if (m.Tipo != TipoMovimientoMes.Cobro) return m;
        var mes = Indice(Mes(m.Apunte.Fecha));
        var candidato = meses
            .Where(x => x.Facturas.Count > 0 && Math.Abs(x.Pendiente + m.Importe) <= CalculadoraMayor.ToleranciaPendiente && mes - Indice(x.Mes) is >= -1 and <= 2)
            .OrderBy(x => Math.Abs(mes - Indice(x.Mes))).ThenBy(x => x.Mes)
            .FirstOrDefault();
        return candidato is null
            ? m
            : m with
            {
                Motivo = $"{m.Motivo} Mismo importe que el pendiente de {NombreMes(candidato.Mes)}.",
                MesPropuesto = candidato.Mes,
                NumeroPropuesto = candidato.Facturas[0]
            };
    }

    /// <summary>Lo que necesita la vista de lo que lee la numeración automática de facturas: por apunte, si es del banco y la fecha de su factura.</summary>
    public static (IReadOnlyDictionary<int, InfoApunteMensual> Info, bool EsPlataforma) InfoDe(IEnumerable<SubcuentaNumeracion> subcuentas, string cuenta)
    {
        var s = subcuentas.FirstOrDefault(x => string.Equals(x.Codigo, cuenta, StringComparison.Ordinal));
        if (s is null) return (new Dictionary<int, InfoApunteMensual>(), false);
        return (s.Movimientos.ToDictionary(m => m.IdApunte, m => new InfoApunteMensual(m.EsBanco, m.FechaFactura)), s.EsPlataforma);
    }
}
