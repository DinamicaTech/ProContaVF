using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Norma43.PayPal;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Opción del filtro de la vista previa de PayPal: por tipo de movimiento o por clase de pago (solo los pagos de esa clase).</summary>
public sealed record OpcionGrupoPayPal(GrupoEventoPayPal? Grupo, string Texto, ClasePayPal? Clase = null)
{
    public override string ToString() => Texto;
}

/// <summary>
/// Lo que la vista previa puede pedir a Bancos (norma43/integracion-con-paypal, entrega 2): marcar pagos, crear el extracto, reasignar las
/// líneas del banco y volver a leer. Cada acción devuelve si ha cambiado algo (para volver a leer).
/// </summary>
public sealed class AccionesPayPalVM
{
    public required Func<IReadOnlyList<string>, string?, Task<bool>> Marcar { get; init; }
    public required Func<Task<bool>> CrearExtracto { get; init; }
    public required Func<Task<bool>> Reasignar { get; init; }
    public required Func<Task<(IReadOnlyList<MovimientoPayPal> Movimientos, IReadOnlyDictionary<string, FacturaPayPal> Facturas)>> Leer { get; init; }

    /// <summary>
    /// «Comprobar el cuadre con el banco…» (norma43/integracion-con-paypal 2026-12-06 09:05): enseña el resultado y devuelve las líneas N43 que
    /// el operador ha pedido ver (null si ninguna). Sin él no se ofrece el botón.
    /// </summary>
    public Func<Task<IReadOnlyList<int>?>>? ComprobarCuadre { get; init; }
}

/// <summary>
/// Vista previa de los movimientos de PayPal descargados (norma43/integracion-con-paypal): filtra por texto (contraparte, artículo, evento,
/// importe, referencia), por tipo de movimiento y por clase de pago (de empresa, particulares, pagados con saldo). Cada movimiento dice su
/// clasificación y por qué, y cada pago de empresa o con saldo la factura de compra que encaja. Con acciones (entrega 2): marcar a mano
/// (menú contextual, varios a la vez), «Crear el extracto de PayPal…» y «Reasignar líneas de PayPal del banco…» en la cabecera.
/// </summary>
public sealed class MovimientosPayPalVM : ModeloVista
{
    private string _texto = "";
    private OpcionGrupoPayPal _grupo;
    private readonly AccionesPayPalVM? _acciones;
    private bool _ocupado;

    public MovimientosPayPalVM(IReadOnlyList<MovimientoPayPal> movimientos, ResultadoDescargaPayPal? descarga,
        IReadOnlyDictionary<string, FacturaPayPal>? facturas = null, AccionesPayPalVM? acciones = null)
    {
        ArgumentNullException.ThrowIfNull(movimientos);
        Descarga = descarga;
        _acciones = acciones;
        Grupos =
        [
            new(null, "Todos los movimientos"), new(GrupoEventoPayPal.PagosYCobros, "Pagos y cobros"),
            new(null, "Pagos de empresa", ClasePayPal.Empresa), new(null, "Pagos particulares", ClasePayPal.Particular), new(null, "Pagados con saldo", ClasePayPal.Saldo),
            new(GrupoEventoPayPal.BancoYTarjetas, "Recargas y retiradas (banco y tarjetas)"), new(GrupoEventoPayPal.Conversiones, "Conversiones de moneda"),
            new(GrupoEventoPayPal.DevolucionesYRetenciones, "Devoluciones y retenciones"), new(GrupoEventoPayPal.Otros, "Otros"),
        ];
        _grupo = Grupos[0];
        CrearExtractoCommand = new ComandoDelegado(() => _ = EjecutarAsync(() => _acciones!.CrearExtracto()), () => _acciones is not null && !_ocupado);
        ReasignarCommand = new ComandoDelegado(() => _ = EjecutarAsync(() => _acciones!.Reasignar()), () => _acciones is not null && !_ocupado);
        ComprobarCuadreCommand = new ComandoDelegado(() => _ = ComprobarCuadreAsync(), () => _acciones?.ComprobarCuadre is not null && !_ocupado);
        Cargar(movimientos, facturas ?? new Dictionary<string, FacturaPayPal>());
    }

    public ResultadoDescargaPayPal? Descarga { get; }
    public IReadOnlyList<FilaMovimientoPayPalVM> Todas { get; private set; } = [];
    public ICommand CrearExtractoCommand { get; }
    public ICommand ReasignarCommand { get; }
    public ICommand ComprobarCuadreCommand { get; }
    /// <summary>Si se ofrece «Comprobar el cuadre con el banco…».</summary>
    public bool HayCuadre => _acciones?.ComprobarCuadre is not null;

    /// <summary>Líneas N43 que el operador ha pedido ver desde el cuadre: la vista previa se cierra y Bancos abre Líneas N43 con ellas.</summary>
    public IReadOnlyList<int>? LineasPedidas { get; private set; }

    /// <summary>La vista previa debe cerrarse (para ir a Líneas N43).</summary>
    public event EventHandler? CerrarPedido;

    /// <summary>Comprueba el cuadre con el banco; si se pide ver una línea, cierra la vista previa para ir a ella.</summary>
    public async Task ComprobarCuadreAsync()
    {
        if (_ocupado || _acciones?.ComprobarCuadre is null) return;
        Ocupado = true;
        IReadOnlyList<int>? ids;
        try { ids = await _acciones.ComprobarCuadre(); }
        finally { Ocupado = false; }
        if (ids is not { Count: > 0 }) return;
        LineasPedidas = ids;
        CerrarPedido?.Invoke(this, EventArgs.Empty);
    }
    /// <summary>Si se ofrecen las acciones contables (la aplicación da los servicios).</summary>
    public bool HayAcciones => _acciones is not null;
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    /// <summary>Marca a mano los pagos de las filas (o el pago del que cuelgan); null quita la marca. Vuelve a leer si cambia algo.</summary>
    public Task MarcarAsync(IReadOnlyList<FilaMovimientoPayPalVM> filas, string? marca) =>
        filas.Count == 0 || _acciones is null ? Task.CompletedTask : EjecutarAsync(() => _acciones.Marcar(filas.Select(f => f.Referencia).ToList(), marca));

    private async Task EjecutarAsync(Func<Task<bool>> accion)
    {
        if (_ocupado || _acciones is null) return;
        Ocupado = true;
        try
        {
            if (!await accion()) return;
            var (movimientos, facturas) = await _acciones.Leer();
            Cargar(movimientos, facturas);
        }
        finally { Ocupado = false; }
    }

    private void Cargar(IReadOnlyList<MovimientoPayPal> movimientos, IReadOnlyDictionary<string, FacturaPayPal> facturas)
    {
        // Recarga (T0300 banco, T0700 tarjeta) que cubre cada pago, por el pago al que apunta.
        var recargas = movimientos.Where(m => EventosPayPal.EsRecarga(m.Evento) && m.IdReferencia is not null)
            .GroupBy(m => m.IdReferencia!).ToDictionary(g => g.Key, g => g.First());
        var clases = ClasificadorPayPal.Clasificar(movimientos);
        Todas = movimientos.Select(m => new FilaMovimientoPayPalVM(m, recargas.GetValueOrDefault(m.IdTransaccion), clases.GetValueOrDefault(m.IdTransaccion),
            facturas.GetValueOrDefault(m.IdTransaccion))).ToList();
        var pagos = movimientos.Where(ClasificadorPayPal.EsPagoSaliente).Select(m => clases.GetValueOrDefault(m.IdTransaccion)).Where(c => c is not null).ToList();
        Recuento = pagos.Count == 0 ? "" :
            $"Pagos: {pagos.Count(c => c!.Clase == ClasePayPal.Empresa)} de empresa, {pagos.Count(c => c!.Clase == ClasePayPal.Particular)} particulares, " +
            $"{pagos.Count(c => c!.Clase == ClasePayPal.Saldo)} pagados con saldo · {Todas.Count(f => f.EnExtracto.Length > 0)} movimientos en el extracto de PayPal";
        Avisar(nameof(Todas), nameof(SinMovimientos), nameof(Recuento));
        Filtrar();
    }

    /// <summary>Cuántos pagos hay de cada clase y cuántos movimientos están ya en el extracto de PayPal.</summary>
    public string Recuento { get; private set; } = "";
    public ObservableCollection<FilaMovimientoPayPalVM> Filas { get; } = [];
    public IReadOnlyList<OpcionGrupoPayPal> Grupos { get; }

    public string Titulo => "Movimientos de PayPal descargados";

    public string Explicacion =>
        (Descarga is { } d ? $"Descarga {d.Texto}. " : "") +
        "Lo que llega de PayPal y qué es para la contabilidad: los pagos que PayPal cubrió desde la cuenta bancaria son de empresa y van al extracto " +
        "de PayPal; los cubiertos con tarjeta son particulares; los pagados con saldo no se contabilizan, pero se dice la factura que encaja. " +
        "Para cambiar la clasificación de un pago, clic derecho › «Marcar como de empresa» o «Marcar como particular».";

    public string TextoFiltro { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public OpcionGrupoPayPal Grupo { get => _grupo; set { if (Fijar(ref _grupo, value ?? Grupos[0])) Filtrar(); } }

    public bool SinMovimientos => Todas.Count == 0;
    public string Resumen => Todas.Count == 0 ? "Sin movimientos descargados"
        : Filas.Count == Todas.Count ? Formatos.Plural(Todas.Count, "movimiento", "movimientos")
        : $"{Formatos.Plural(Filas.Count, "movimiento", "movimientos")} de {Formatos.Recuento(Todas.Count)}";

    private void Filtrar()
    {
        var palabras = _texto.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Filas.Clear();
        foreach (var f in Todas)
            if ((_grupo.Grupo is null || f.Grupo == _grupo.Grupo) && (_grupo.Clase is null || f.EsPago && f.Clase == _grupo.Clase) && palabras.All(p => f.Busqueda.Contains(p, StringComparison.CurrentCultureIgnoreCase)))
                Filas.Add(f);
        Avisar(nameof(Resumen));
    }
}

/// <summary>Una fila de la vista previa de PayPal.</summary>
public sealed class FilaMovimientoPayPalVM(MovimientoPayPal m, MovimientoPayPal? recarga, ClasificacionPayPal? clasificacion = null, FacturaPayPal? factura = null) : ModeloVista
{
    public MovimientoPayPal Datos { get; } = m;
    public ClasePayPal? Clase => clasificacion?.Clase;
    public bool EsPago => ClasificadorPayPal.EsPagoSaliente(Datos);
    /// <summary>Empresa, particular, pagado con saldo o cobro; «(a mano)» si viene de la marca.</summary>
    public string Clasificacion => clasificacion?.Texto ?? "";
    public string AyudaClasificacion => clasificacion is null ? "" : clasificacion.Motivo +
        (clasificacion.EnParteConSaldo ? ". PayPal usó también saldo: la recarga del banco no cubre el pago entero" : "") +
        (clasificacion.VaAlExtracto ? ". Va al extracto de PayPal" : "");
    /// <summary>Factura de compra que encaja con el pago (mismo importe, fecha cercana).</summary>
    public string Factura => factura?.Texto ?? "";
    public string AyudaFactura => factura is null ? "" : $"Factura de compra {factura.Numero} del {factura.Fecha:dd/MM/yyyy} por {Formatos.Importe(factura.Importe)}" +
        (factura.Proveedor is { } p ? $" de {p}" : "") + (factura.MismoNombre ? " (el proveedor coincide con el comercio)" : " (solo coincide el importe y la fecha: compruébalo)");
    /// <summary>«Sí» si el movimiento ya es una línea del extracto de PayPal.</summary>
    public string EnExtracto => Datos.IdLineaExtracto is not null ? "Sí" : "";
    public DateTime Fecha => Datos.Fecha;
    public string Evento => EventosPayPal.Nombre(Datos.Evento);
    public GrupoEventoPayPal Grupo => EventosPayPal.Grupo(Datos.Evento);
    public string Contraparte => Datos.NombreContraparte ?? Datos.CorreoContraparte ?? "";
    public string AyudaContraparte => string.Join("\n", new[] { Datos.NombreContraparte, Datos.CorreoContraparte, Datos.Articulo, Datos.NumeroFactura is { } n ? $"Factura o pedido: {n}" : null }
        .Where(t => !string.IsNullOrWhiteSpace(t)));
    public string FechaTexto => Datos.Fecha.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
    public decimal Importe => Datos.Importe;
    /// <summary>Importe en su moneda, sin símbolo (la moneda va en su columna).</summary>
    public string ImporteTexto => Datos.Importe.ToString("#,##0.00", Es);
    public string Moneda => Datos.Moneda;
    public decimal ImporteEurOrden => Datos.ImporteEur ?? decimal.MinValue;
    public string ImporteEur => Datos.ImporteEur is decimal e ? Formatos.Importe(e) : "";
    public string AyudaImporteEur => Datos.ImporteEur is not null ? Datos.Moneda == "EUR" ? "El mismo importe: ya es en euros" : "Importe de la conversión de moneda de PayPal"
        : "PayPal no hizo conversión de moneda (por ejemplo, lo cargó la tarjeta en su moneda): el importe en euros saldrá del extracto del banco o de la tarjeta";
    private static readonly System.Globalization.CultureInfo Es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
    public bool EsSalida => Datos.Importe < 0;
    public string Instrumento => string.Join(" · ", new[] { Datos.TipoInstrumento, Datos.SubtipoInstrumento }.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct());
    public string Estado => Datos.Estado switch
    {
        "S" => "Completada", "P" => "Pendiente", "V" => "Anulada", "D" => "Denegada", "F" => "Reembolsada", null or "" => "", _ => Datos.Estado,
    };
    public string Articulo => Datos.Articulo ?? "";

    /// <summary>Cómo cubrió PayPal un pago: la recarga que apunta a él o, en un pago saliente sin ella, el saldo.</summary>
    public string FinanciadoCon => recarga?.Evento switch
    {
        "T0300" => recarga.ReferenciaBanco is { } r ? $"Cuenta bancaria · ref. {r}" : "Cuenta bancaria",
        "T0700" => "Tarjeta",
        _ => EsSalida && Grupo == GrupoEventoPayPal.PagosYCobros ? "Saldo de PayPal" : "",
    };

    public string AyudaFinanciadoCon => recarga?.Evento switch
    {
        "T0300" => "PayPal cargó este pago en la cuenta bancaria; la referencia es la del cargo en el extracto del banco",
        "T0700" => "PayPal cargó este pago en una tarjeta (el API no dice cuál)",
        _ => EsSalida && Grupo == GrupoEventoPayPal.PagosYCobros ? "No hay recarga desde el banco ni la tarjeta: se pagó con saldo de PayPal" : "",
    };

    public string Referencia => Datos.IdTransaccion;

    /// <summary>Texto en que busca el filtro; un pago también se encuentra por la referencia del banco de su recarga (la del cargo en el extracto).</summary>
    internal string Busqueda { get; } = string.Join(" ", factura?.Numero, factura?.Proveedor, clasificacion?.Texto, m.IdTransaccion, m.IdReferencia, m.ReferenciaBanco, recarga?.ReferenciaBanco, m.NombreContraparte, m.CorreoContraparte, m.Articulo, m.NumeroFactura,
        m.Evento, EventosPayPal.Nombre(m.Evento), m.Moneda, m.TipoInstrumento, m.SubtipoInstrumento, Formatos.Importe(m.Importe),
        m.Importe.ToString(System.Globalization.CultureInfo.InvariantCulture), m.Fecha.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
}

/// <summary>
/// Resultado de «Comprobar el cuadre con el banco…» (norma43/integracion-con-paypal 2026-12-06 09:05): el resumen (parejas completas, descolgadas
/// y saldos) y la lista de lo que no cuadra, con el motivo y qué hacer; «Ver en Líneas N43» lleva a sus líneas.
/// </summary>
public sealed class CuadrePayPalVM(ResultadoCuadrePayPal resultado) : ModeloVista
{
    public ResultadoCuadrePayPal Resultado { get; } = resultado;
    public string Titulo => "Cuadre de PayPal con el banco";
    public string Resumen => Resultado.Texto;
    public bool Cuadra => Resultado.Cuadra;
    /// <summary>Lo descolgado o descuadrado y, al final, lo que espera al extracto del banco.</summary>
    public IReadOnlyList<FilaCuadrePayPalVM> Filas { get; } = resultado.Descuadres.Concat(resultado.Esperan).Select(d => new FilaCuadrePayPalVM(d)).ToList();

    /// <summary>Se puede ir a Líneas N43 (la aplicación lo da).</summary>
    public bool PuedeVerLineas { get; init; }

    /// <summary>Líneas que se han pedido ver (null si ninguna).</summary>
    public IReadOnlyList<int>? Pedidas { get; private set; }

    /// <summary>Pide ver en Líneas N43 las líneas de las filas (la del banco y la de PayPal); false si ninguna tiene línea.</summary>
    public bool Ver(IEnumerable<FilaCuadrePayPalVM> filas)
    {
        var ids = filas.SelectMany(f => f.Lineas).Distinct().ToList();
        if (ids.Count == 0 || !PuedeVerLineas) return false;
        Pedidas = ids;
        return true;
    }

    /// <summary>Todo el resultado como texto, para copiarlo (mensajes copiables).</summary>
    public string TextoCompleto => string.Join(Environment.NewLine, new[] { Resumen }.Concat(Resultado.Descuadres.Concat(Resultado.Esperan).Select(d => d.Texto)));
}

/// <summary>Una fila de la lista del cuadre de PayPal.</summary>
public sealed class FilaCuadrePayPalVM(DescuadrePayPal d) : ModeloVista
{
    public DescuadrePayPal Datos { get; } = d;
    public DateTime Fecha => Datos.Fecha;
    public string FechaTexto => Formatos.Fecha(Datos.Fecha);
    public decimal Importe => Datos.Importe;
    public string ImporteTexto => Formatos.Importe(Datos.Importe);
    public string Titulo => Datos.Titulo;
    public string Que => Datos.Que;
    public string QueHacer => Datos.QueHacer;
    public string Ayuda => $"{Datos.Que}{Environment.NewLine}{Environment.NewLine}Qué hacer: {Datos.QueHacer}";
    public string Transaccion => Datos.IdTransaccion ?? "";
    /// <summary>Líneas N43 de la fila: la del banco y la del extracto de PayPal, si las tiene.</summary>
    public IReadOnlyList<int> Lineas => new[] { Datos.IdLineaBanco, Datos.IdLineaPayPal }.Where(i => i is not null).Select(i => i!.Value).ToList();
    public bool TieneLinea => Lineas.Count > 0;
}
