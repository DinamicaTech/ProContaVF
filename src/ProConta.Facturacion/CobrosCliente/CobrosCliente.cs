using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.CobrosCliente;

/// <summary>Qué es un movimiento del banco para el cliente, en la pestaña Cobros de su ficha (facturacion/cobros-cliente).</summary>
public enum TipoMovimientoCobro
{
    /// <summary>Cobra una o varias facturas del cliente.</summary>
    Cobro,
    /// <summary>Cobra una parte de una o varias facturas (cobros de reservas de plataformas, CobrosParcialesN43).</summary>
    CobroParcial,
    /// <summary>Devuelve el recibo de una factura del cliente.</summary>
    Devolucion,
    /// <summary>Entra dinero en la 430 del cliente sin cobrar ninguna factura.</summary>
    ACuenta,
    /// <summary>Sale dinero contra la 430 del cliente sin devolver ningún recibo (un reembolso, por ejemplo).</summary>
    Cargo,
}

/// <summary>
/// Movimiento del banco enlazado con el cliente que no es de una remesa: llevado a su 430 o que cobra o devuelve sus facturas.
/// </summary>
/// <param name="Importe">Con signo desde el banco: positivo si entra dinero, negativo si sale.</param>
/// <param name="Facturas">Números de las facturas enlazadas, separados por comas; null si ninguna.</param>
/// <param name="IdAsiento">Asiento de la línea; null si no está contabilizada.</param>
public sealed record MovimientoCobro(int IdLinea, DateTime Fecha, int Ejercicio, string Banco, string Texto, TipoMovimientoCobro Tipo,
    string? Facturas, IReadOnlyList<int> IdsFacturas, decimal Importe, int? IdAsiento, string? Cuenta)
{
    public string TextoTipo => ReglasCobrosCliente.Texto(Tipo);
}

/// <summary>Estado de un recibo SEPA del cliente.</summary>
public enum EstadoReciboCliente
{
    /// <summary>Girado en una remesa que aún no se ha cargado.</summary>
    Pendiente,
    Cobrado,
    Devuelto,
}

/// <summary>
/// Recibo SEPA del cliente: de una remesa emitida desde ProContaVF (RecibosSEPA) o, antes, de una remesa del banco desglosada en
/// Líneas N43 (la línea del recibo en el extracto ficticio de la remesa, enlazada con la factura).
/// </summary>
/// <param name="IdRecibo">RecibosSEPA.IdReciboSEPA; null en los de una remesa del banco.</param>
/// <param name="Remesa">Número de la remesa de ProContaVF, o null si es una remesa del banco.</param>
/// <param name="LineaN43">Línea del recibo en la remesa desglosada; null si aún no se ha conciliado.</param>
/// <param name="FechaConciliado">Fecha de esa línea.</param>
/// <param name="LineaDevolucion">Línea N43 de la devolución; null si no se ha conciliado (o no está devuelto).</param>
/// <param name="FechaDevolucion">Fecha de la devolución: la de su línea si está conciliada; si no, la marcada.</param>
/// <param name="EstadoRemesa">Estado de la remesa de ProContaVF (para saber si se puede marcar como devuelto); null en las del banco.</param>
public sealed record ReciboCliente(int? IdRecibo, DateTime Fecha, int Ejercicio, string? Remesa, int? IdRemesa, int IdFactura, string Factura, string Descripcion,
    int Intento, decimal Importe, EstadoReciboCliente Estado, string? Motivo, int? LineaN43, DateTime? FechaConciliado,
    int? LineaDevolucion, DateTime? FechaDevolucion, string? EstadoRemesa)
{
    public bool DeRemesaDelBanco => IdRecibo is null;
    public bool Conciliado => LineaN43 is not null;
    public bool DevolucionConciliada => LineaDevolucion is not null;
    public string TextoRemesa => Remesa ?? "Remesa del banco";
}

/// <summary>Cobros del cliente en la sociedad: los movimientos del banco que no son de remesa y los recibos SEPA.</summary>
public sealed record CobrosDeCliente(IReadOnlyList<MovimientoCobro> Movimientos, IReadOnlyList<ReciboCliente> Recibos)
{
    public static CobrosDeCliente Vacio { get; } = new([], []);
}

/// <summary>Las cuatro cifras de la cabecera de la pestaña.</summary>
/// <param name="Cobrado">Movimientos del ejercicio (sin las devoluciones) más los recibos cobrados con cargo en el ejercicio.</param>
/// <param name="PendienteCobro">Lo mismo que «Pendiente de cobro» de la pestaña Ventas.</param>
/// <param name="SinConciliar">Recibos de remesas de ProContaVF sin su línea N43.</param>
/// <param name="Devoluciones">Recibos devueltos (y devoluciones sueltas) con fecha de devolución en el ejercicio.</param>
public sealed record ResumenCobrosCliente(int Ejercicio, decimal Cobrado, decimal PendienteCobro, int FacturasPendientes, int SinConciliar, decimal ImporteSinConciliar,
    int Devoluciones, decimal ImporteDevoluciones);

/// <summary>Reglas sin BD de la pestaña Cobros (facturacion/cobros-cliente 2026-12-13).</summary>
public static class ReglasCobrosCliente
{
    public static string Texto(TipoMovimientoCobro t) => t switch
    {
        TipoMovimientoCobro.Cobro => "Cobro",
        TipoMovimientoCobro.CobroParcial => "Cobro parcial",
        TipoMovimientoCobro.Devolucion => "Devolución",
        TipoMovimientoCobro.ACuenta => "A cuenta",
        _ => "Cargo",
    };

    public static string Texto(EstadoReciboCliente e) => e switch
    {
        EstadoReciboCliente.Pendiente => "Pendiente",
        EstadoReciboCliente.Cobrado => "Cobrado",
        _ => "Devuelto",
    };

    /// <summary>
    /// Tipo de un movimiento: devolución si devuelve algún recibo; cobro parcial si cobra parte de alguna factura; cobro si cobra alguna;
    /// si no, a cuenta (entra dinero) o cargo (sale).
    /// </summary>
    public static TipoMovimientoCobro Tipo(bool devuelve, bool cobroParcial, bool cobra, decimal importe) =>
        devuelve ? TipoMovimientoCobro.Devolucion
        : cobroParcial ? TipoMovimientoCobro.CobroParcial
        : cobra ? TipoMovimientoCobro.Cobro
        : importe >= 0m ? TipoMovimientoCobro.ACuenta : TipoMovimientoCobro.Cargo;

    /// <summary>
    /// Subcuentas que cuentan como del cliente: las suyas en la sociedad que no comparte con otro cliente. Una 430 compartida (la de
    /// Airbnb o Booking que usan los huéspedes) haría salir en cada ficha los cobros de todos.
    /// </summary>
    public static IReadOnlySet<int> CuentasPropias(IEnumerable<(int IdCliente, int IdIdentidad)> cuentasSociedad, int idCliente) =>
        cuentasSociedad.GroupBy(c => c.IdIdentidad).Where(g => g.All(c => c.IdCliente == idCliente)).Select(g => g.Key).ToHashSet();

    /// <summary>El recibo se puede marcar como devuelto desde la ficha: es de una remesa de ProContaVF generada, enviada o cargada y no está devuelto.</summary>
    public static bool SePuedeMarcarDevuelto(ReciboCliente r) =>
        r.IdRecibo is not null && r.Estado != EstadoReciboCliente.Devuelto
        && r.EstadoRemesa is RemesasSepa.EstadosRemesaSepa.Generada or RemesasSepa.EstadosRemesaSepa.Enviada or RemesasSepa.EstadosRemesaSepa.Cargada;

    /// <summary>Cifras de la cabecera para el ejercicio de trabajo.</summary>
    public static ResumenCobrosCliente Resumir(CobrosDeCliente cobros, IReadOnlyList<FilaFactura> facturas, IReadOnlyDictionary<int, SituacionCobro> situacion, int ejercicio)
    {
        ArgumentNullException.ThrowIfNull(cobros);
        var cobrado = cobros.Movimientos.Where(m => m.Ejercicio == ejercicio && m.Tipo != TipoMovimientoCobro.Devolucion).Sum(m => m.Importe)
            + cobros.Recibos.Where(r => r.Ejercicio == ejercicio && r.Estado == EstadoReciboCliente.Cobrado).Sum(r => r.Importe);
        var ventas = ResumenVentasTercero.Calcular(facturas, situacion, ejercicio, DateTime.Today);
        var sinConciliar = cobros.Recibos.Where(r => !r.DeRemesaDelBanco && !r.Conciliado).ToList();
        // Las devoluciones de los recibos; y las de movimientos que no son la devolución de ningún recibo de la lista.
        var lineasDevolucion = cobros.Recibos.Where(r => r.LineaDevolucion is not null).Select(r => r.LineaDevolucion!.Value).ToHashSet();
        var devueltos = cobros.Recibos.Where(r => r.Estado == EstadoReciboCliente.Devuelto && r.FechaDevolucion?.Year == ejercicio).Select(r => r.Importe)
            .Concat(cobros.Movimientos.Where(m => m.Tipo == TipoMovimientoCobro.Devolucion && m.Ejercicio == ejercicio && !lineasDevolucion.Contains(m.IdLinea))
                .Select(m => Math.Abs(m.Importe)))
            .ToList();
        return new ResumenCobrosCliente(ejercicio, cobrado, ventas.PendienteCobro, ventas.Pendientes + ventas.Devueltas, sinConciliar.Count,
            sinConciliar.Sum(r => r.Importe), devueltos.Count, devueltos.Sum());
    }
}
