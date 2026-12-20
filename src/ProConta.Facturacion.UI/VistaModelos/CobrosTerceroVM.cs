using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Facturacion.CobrosCliente;
using ProConta.Facturacion.RemesasSepa;
using ProConta.Norma43.Conciliacion;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Lo que la pestaña Cobros necesita de fuera de facturación (lo pone la ventana principal): leer los cobros, ir a Líneas N43 y al asiento,
/// y desenlazar una línea (norma43/conciliacion). Sin esto, la pestaña no está disponible.
/// </summary>
public sealed record AccesosCobrosCliente(
    Func<string, int, Task<CobrosDeCliente>> Leer,
    Func<IReadOnlyList<int>, Task> VerLineasN43,
    Func<int, Task> VerAsiento,
    Func<string, int, string?, Task<Resultado<DesenlaceN43>>> Desenlazar);

/// <summary>Fila de la lista «Movimientos del banco».</summary>
public sealed class FilaMovimientoCobroVM(MovimientoCobro datos)
{
    public MovimientoCobro Datos { get; } = datos;
    public string Fecha => Formatos.Fecha(Datos.Fecha);
    public DateTime FechaOrden => Datos.Fecha;
    public string Banco => Datos.Banco;
    public string Texto => Datos.Texto;
    public string Tipo => Datos.TextoTipo;
    public string ClaveTipo => Datos.Tipo.ToString();
    public string Facturas => Datos.Facturas ?? "sin factura";
    public bool SinFactura => string.IsNullOrWhiteSpace(Datos.Facturas);
    public string Importe => Formatos.Importe(Datos.Importe);
    public decimal ImporteOrden => Datos.Importe;
    public bool Negativo => Datos.Importe < 0m;
    public string Asiento => Datos.IdAsiento?.ToString(Formatos.Cultura) ?? "sin asiento";
    public int AsientoOrden => Datos.IdAsiento ?? 0;
    public string Cuenta => Datos.Cuenta ?? "";
    public bool Contiene(string texto) => string.IsNullOrWhiteSpace(texto)
        || new[] { Texto, Tipo, Datos.Facturas, Importe, Banco, Cuenta }.Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>Fila de la lista «Recibos SEPA».</summary>
public sealed class FilaReciboClienteVM(ReciboCliente datos)
{
    public ReciboCliente Datos { get; } = datos;
    public string Cargo => Formatos.Fecha(Datos.Fecha);
    public DateTime CargoOrden => Datos.Fecha;
    public string Remesa => Datos.TextoRemesa;
    public string Factura => Datos.Factura;
    public string Descripcion => Datos.Descripcion;
    public string Intento => Datos.Intento.ToString(Formatos.Cultura);
    public int IntentoOrden => Datos.Intento;
    public string Importe => Formatos.Importe(Datos.Importe);
    public decimal ImporteOrden => Datos.Importe;
    public string Estado => ReglasCobrosCliente.Texto(Datos.Estado);
    public string ClaveEstado => Datos.Estado.ToString();
    public string Motivo => Datos.Motivo ?? "";

    /// <summary>«Conciliado 05/09/2026» o «Sin conciliar».</summary>
    public string Conciliacion => Datos.Conciliado ? $"Conciliado {Formatos.Fecha(Datos.FechaConciliado ?? Datos.Fecha)}" : "Sin conciliar";
    public bool Conciliado => Datos.Conciliado;

    public string AyudaConciliacion => Datos.Conciliado
        ? Datos.DeRemesaDelBanco ? "Recibo de una remesa del banco desglosada en Líneas N43: su línea cobra la factura" : "El recibo está enlazado con su línea de la remesa desglosada del banco"
        : "La remesa aún no se ha desglosado con su línea del banco (Líneas N43 › Explotar remesa…)";

    /// <summary>En los devueltos: «Conciliada 09/09/2026» o «Marcada 11/12/2026 · sin conciliar».</summary>
    public string Devolucion => Datos.Estado != EstadoReciboCliente.Devuelto ? ""
        : Datos.DevolucionConciliada ? $"Conciliada {Formatos.Fecha(Datos.FechaDevolucion ?? Datos.Fecha)}"
        : $"Marcada{(Datos.FechaDevolucion is { } f ? " " + Formatos.Fecha(f) : "")} · sin conciliar";
    public bool DevolucionPendiente => Datos.Estado == EstadoReciboCliente.Devuelto && !Datos.DevolucionConciliada;
    public string AyudaDevolucion => Datos.Estado != EstadoReciboCliente.Devuelto ? "El recibo no está devuelto"
        : Datos.DevolucionConciliada ? "La devolución está enlazada con su cargo del banco"
        : "La devolución se marcó a mano o con el fichero del banco; falta conciliarla con su cargo en Líneas N43";

    public bool Contiene(string texto) => string.IsNullOrWhiteSpace(texto)
        || new[] { Remesa, Factura, Descripcion, Estado, Motivo, Importe }.Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>
/// Pestaña Cobros de la ficha de un tercero cliente (facturacion/cobros-cliente 2026-12-13, maqueta v2): en la sociedad de trabajo, arriba los
/// movimientos del banco enlazados con el cliente que no son de remesa y abajo sus recibos SEPA con su conciliación, con cuatro cifras de
/// resumen. Solo consulta, salvo «Desenlazar la línea…» (norma43/conciliacion) y «Marcar como devuelto…» (facturacion/remesas-sepa).
/// </summary>
public sealed class CobrosTerceroVM : ModeloVista
{
    private readonly ModuloFacturacion _modulo;
    private readonly AccesosCobrosCliente _accesos;
    private readonly int _idCliente;
    private CobrosDeCliente _cobros = CobrosDeCliente.Vacio;
    private ResumenCobrosCliente? _resumen;
    private OpcionEjerciciosVM? _periodo;
    private string _texto = "";
    private bool _ocupado;
    private bool _leyendo;
    private IReadOnlyList<FilaMovimientoCobroVM> _movimientosElegidos = [];
    private IReadOnlyList<FilaReciboClienteVM> _recibosElegidos = [];

    private CobrosTerceroVM(ModuloFacturacion modulo, AccesosCobrosCliente accesos, int idCliente)
    {
        _modulo = modulo;
        _accesos = accesos;
        _idCliente = idCliente;
        var t = modulo.Servicios.Trabajo.Ejercicio;
        Ejercicios.Add(new OpcionEjerciciosVM($"{t - 1} y {t}", $"Cobros con fecha en {t - 1} y {t}", t - 1, t, Elegir));
        Ejercicios.Add(new OpcionEjerciciosVM($"{t}", $"Cobros con fecha en {t}", t, t, Elegir));
        Ejercicios.Add(new OpcionEjerciciosVM($"{t - 1}", $"Cobros con fecha en {t - 1}", t - 1, t - 1, Elegir));
        Ejercicios.Add(new OpcionEjerciciosVM("Todos", "Todos los cobros del cliente en la sociedad, de todos los ejercicios", null, null, Elegir));

        RefrescarCommand = new ComandoDelegado(() => _ = RecargarAsync(), () => !_ocupado);
        VerEnLineasCommand = new ComandoDelegado(() => _ = _accesos.VerLineasN43(TodasLasLineas()), () => TodasLasLineas().Count > 0);
        VerEnRemesasCommand = new ComandoDelegado(() => _modulo.AbrirRemesasSepa(), () => _modulo.RemesasSepa is not null);

        AbrirFacturaMovimientoCommand = new ComandoDelegado(() => _modulo.AbrirFactura(_movimientosElegidos[0].Datos.IdsFacturas[0]),
            () => _movimientosElegidos.Count == 1 && _movimientosElegidos[0].Datos.IdsFacturas.Count == 1);
        VerLineaMovimientoCommand = new ComandoDelegado(() => _ = _accesos.VerLineasN43([_movimientosElegidos[0].Datos.IdLinea]), () => _movimientosElegidos.Count == 1);
        VerAsientoMovimientoCommand = new ComandoDelegado(() => _ = _accesos.VerAsiento(_movimientosElegidos[0].Datos.IdAsiento!.Value),
            () => _movimientosElegidos.Count == 1 && _movimientosElegidos[0].Datos.IdAsiento is not null);
        DesenlazarCommand = new ComandoDelegado(() => _ = DesenlazarAsync(), () => !_ocupado && _movimientosElegidos.Count == 1);

        AbrirFacturaReciboCommand = new ComandoDelegado(() => _modulo.AbrirFactura(_recibosElegidos[0].Datos.IdFactura), () => _recibosElegidos.Count == 1);
        VerRemesaCommand = new ComandoDelegado(() => _modulo.AbrirRemesasSepa(),
            () => _recibosElegidos.Count == 1 && !_recibosElegidos[0].Datos.DeRemesaDelBanco && _modulo.RemesasSepa is not null);
        VerLineaReciboCommand = new ComandoDelegado(() => _ = _accesos.VerLineasN43([_recibosElegidos[0].Datos.LineaN43!.Value]),
            () => _recibosElegidos.Count == 1 && _recibosElegidos[0].Datos.LineaN43 is not null);
        VerDevolucionCommand = new ComandoDelegado(() => _ = _accesos.VerLineasN43([_recibosElegidos[0].Datos.LineaDevolucion!.Value]),
            () => _recibosElegidos.Count == 1 && _recibosElegidos[0].Datos.LineaDevolucion is not null);
        MarcarDevueltoCommand = new ComandoDelegado(() => _ = MarcarDevueltoAsync(),
            () => !_ocupado && _modulo.RemesasSepa is not null && _recibosElegidos.Count == 1 && ReglasCobrosCliente.SePuedeMarcarDevuelto(_recibosElegidos[0].Datos));

        Ejercicios[0].Marcada = true;
    }

    /// <summary>Crea la pestaña y la lee; null si el tercero no es cliente (la ficha lo explica con su aviso y el acceso a Roles).</summary>
    internal static async Task<CobrosTerceroVM?> CrearAsync(ModuloFacturacion modulo, AccesosCobrosCliente accesos, int idTercero)
    {
        if (await modulo.Servicios.Consulta.ClienteDeTerceroAsync(idTercero) is not int idCliente) return null;
        var vm = new CobrosTerceroVM(modulo, accesos, idCliente);
        await vm.RecargarAsync();
        return vm;
    }

    public ObservableCollection<OpcionEjerciciosVM> Ejercicios { get; } = [];
    public ObservableCollection<FilaMovimientoCobroVM> Movimientos { get; } = [];
    public ObservableCollection<FilaReciboClienteVM> Recibos { get; } = [];

    public string Texto
    {
        get => _texto;
        set { if (Fijar(ref _texto, value ?? "")) Filtrar(); }
    }

    public ICommand RefrescarCommand { get; }
    public ICommand VerEnLineasCommand { get; }
    public ICommand VerEnRemesasCommand { get; }
    public ICommand AbrirFacturaMovimientoCommand { get; }
    public ICommand VerLineaMovimientoCommand { get; }
    public ICommand VerAsientoMovimientoCommand { get; }
    public ICommand DesenlazarCommand { get; }
    public ICommand AbrirFacturaReciboCommand { get; }
    public ICommand VerRemesaCommand { get; }
    public ICommand VerLineaReciboCommand { get; }
    public ICommand VerDevolucionCommand { get; }
    public ICommand MarcarDevueltoCommand { get; }

    public void CambiarSeleccionMovimientos(IReadOnlyList<FilaMovimientoCobroVM> filas)
    {
        _movimientosElegidos = filas;
        CommandManager.InvalidateRequerySuggested();
    }

    public void CambiarSeleccionRecibos(IReadOnlyList<FilaReciboClienteVM> filas)
    {
        _recibosElegidos = filas;
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- lectura y filtro ----------

    public async Task RecargarAsync()
    {
        _leyendo = true;
        Avisar(nameof(EstadoMovimientos), nameof(EstadoRecibos), nameof(TituloMovimientos), nameof(TituloRecibos));
        try
        {
            var s = _modulo.Servicios;
            var cobros = await _accesos.Leer(s.Trabajo.IdSociedad, _idCliente);
            var facturas = await s.Consulta.ListarDeClienteAsync(s.Trabajo.IdSociedad, _idCliente);
            var situacion = await s.Consulta.CobrosDeClienteAsync(_idCliente);
            _cobros = cobros;
            _resumen = ReglasCobrosCliente.Resumir(cobros, facturas, situacion, s.Trabajo.Ejercicio);
        }
        catch (Exception ex)
        {
            _modulo.Avisar(FallosFacturacion.Leer(ex, "leer los cobros del cliente"));
        }
        finally
        {
            _leyendo = false;
        }
        Filtrar();
        Avisar(nameof(TituloCobrado), nameof(Cobrado), nameof(DetalleCobrado), nameof(PendienteCobro), nameof(DetallePendiente), nameof(SinConciliar), nameof(DetalleSinConciliar),
            nameof(TituloDevoluciones), nameof(Devoluciones), nameof(DetalleDevoluciones));
        CommandManager.InvalidateRequerySuggested();
    }

    private void Elegir(OpcionEjerciciosVM opcion)
    {
        foreach (var o in Ejercicios.Where(o => !ReferenceEquals(o, opcion))) o.Marcada = false;
        _periodo = opcion;
        Filtrar();
    }

    private bool EnPeriodo(int ejercicio) => _periodo?.Desde is not int desde || (ejercicio >= desde && ejercicio <= _periodo.Hasta);

    private void Filtrar()
    {
        Movimientos.Clear();
        foreach (var m in _cobros.Movimientos.Where(m => EnPeriodo(m.Ejercicio)).Select(m => new FilaMovimientoCobroVM(m)).Where(f => f.Contiene(_texto)))
            Movimientos.Add(m);
        Recibos.Clear();
        foreach (var r in _cobros.Recibos.Where(r => EnPeriodo(r.Ejercicio)).Select(r => new FilaReciboClienteVM(r)).Where(f => f.Contiene(_texto)))
            Recibos.Add(r);
        _movimientosElegidos = [];
        _recibosElegidos = [];
        Avisar(nameof(EstadoMovimientos), nameof(EstadoRecibos), nameof(TituloMovimientos), nameof(TituloRecibos), nameof(PieMovimientos), nameof(PieRecibos),
            nameof(AvisoACuenta), nameof(HayAvisoACuenta));
    }

    private IReadOnlyList<int> TodasLasLineas() =>
        _cobros.Movimientos.Select(m => m.IdLinea).Concat(_cobros.Recibos.Where(r => r.LineaN43 is not null).Select(r => r.LineaN43!.Value)).Distinct().ToList();

    // ---------- resumen ----------

    private int Ejercicio => _modulo.Servicios.Trabajo.Ejercicio;
    public string TituloCobrado => $"Cobrado {Ejercicio}";
    public string Cobrado => _resumen is null ? "" : Formatos.Importe(_resumen.Cobrado);
    public string DetalleCobrado => "Banco y recibos cobrados, sin las devoluciones";
    public string PendienteCobro => _resumen is null ? "" : Formatos.Importe(_resumen.PendienteCobro);
    public string DetallePendiente => _resumen is not { } r ? "" : r.FacturasPendientes == 0 ? "Todo cobrado o sin conciliar aún" : Formatos.Plural(r.FacturasPendientes, "factura", "facturas");
    public string SinConciliar => (_resumen?.SinConciliar ?? 0).ToString(Formatos.Cultura);
    public string DetalleSinConciliar => _resumen is not { } r ? ""
        : r.SinConciliar > 0 ? $"{Formatos.Importe(r.ImporteSinConciliar)} en remesas sin desglosar"
        : _cobros.Recibos.Count > 0 ? "Todos conciliados" : "No tiene recibos SEPA";
    public string TituloDevoluciones => $"Devoluciones {Ejercicio}";
    public string Devoluciones => (_resumen?.Devoluciones ?? 0).ToString(Formatos.Cultura);
    public string DetalleDevoluciones => _resumen is not { } r ? "" : r.Devoluciones == 0 ? "Ninguna" : Formatos.Importe(r.ImporteDevoluciones);

    public bool HayAvisoACuenta => Movimientos.Any(m => m.Datos.Tipo == TipoMovimientoCobro.ACuenta);
    public string AvisoACuenta
    {
        get
        {
            var a = Movimientos.Where(m => m.Datos.Tipo == TipoMovimientoCobro.ACuenta).ToList();
            return a.Count == 0 ? ""
                : $"{(a.Count == 1 ? "Hay 1 movimiento a cuenta" : $"Hay {a.Count} movimientos a cuenta")} ({Formatos.Importe(a.Sum(m => m.Datos.Importe))}): están en la 430 del cliente pero no cobran ninguna factura. " +
                  "Si cobran una, enlázala desde Líneas N43 con «Buscar por importe…».";
        }
    }

    // ---------- estados y pies de las listas ----------

    public EstadoVista EstadoMovimientos => _leyendo ? EstadoVista.Cargando : Movimientos.Count > 0 ? EstadoVista.Contenido : EstadoVista.Vacio;
    public string TituloMovimientos => _leyendo ? "Leyendo los movimientos…"
        : _cobros.Movimientos.Count == 0 ? "No hay movimientos del banco de este cliente"
        : _texto.Length > 0 ? "Ningún movimiento coincide con la búsqueda" : "No hay movimientos del banco de este cliente en el periodo";
    public EstadoVista EstadoRecibos => _leyendo ? EstadoVista.Cargando : Recibos.Count > 0 ? EstadoVista.Contenido : EstadoVista.Vacio;
    public string TituloRecibos => _leyendo ? "Leyendo los recibos…"
        : _cobros.Recibos.Count == 0 ? "Este cliente no tiene recibos SEPA"
        : _texto.Length > 0 ? "Ningún recibo coincide con la búsqueda" : "No hay recibos SEPA en el periodo";

    public string PieMovimientos
    {
        get
        {
            var cobros = Movimientos.Where(m => m.Datos.Importe > 0m).Sum(m => m.Datos.Importe);
            var salidas = Movimientos.Where(m => m.Datos.Importe < 0m).Sum(m => m.Datos.Importe);
            return $"{Formatos.Plural(Movimientos.Count, "movimiento", "movimientos")} · Cobros {Formatos.Importe(cobros)} · Devoluciones y cargos {Formatos.Importe(salidas)}";
        }
    }

    public string PieRecibos
    {
        get
        {
            decimal Suma(EstadoReciboCliente e) => Recibos.Where(r => r.Datos.Estado == e).Sum(r => r.Datos.Importe);
            return $"{Formatos.Plural(Recibos.Count, "recibo", "recibos")} · Cobrados {Formatos.Importe(Suma(EstadoReciboCliente.Cobrado))} · " +
                $"Pendientes {Formatos.Importe(Suma(EstadoReciboCliente.Pendiente))} · Devueltos {Formatos.Importe(Suma(EstadoReciboCliente.Devuelto))}";
        }
    }

    // ---------- acciones ----------

    private bool Ocupado
    {
        set { _ocupado = value; CommandManager.InvalidateRequerySuggested(); }
    }

    /// <summary>
    /// «Desenlazar la línea…»: pide el motivo si la línea tiene asiento (queda registrado al borrarlo) o una confirmación si no; borra el asiento,
    /// quita las facturas que cobra y su cuenta, y la línea vuelve a Líneas N43 como pendiente.
    /// </summary>
    private async Task DesenlazarAsync()
    {
        if (_movimientosElegidos.Count != 1) return;
        var m = _movimientosElegidos[0].Datos;
        var que = $"Movimiento del {Formatos.Fecha(m.Fecha)} de {Formatos.Importe(m.Importe)} ({m.TextoTipo.ToLowerInvariant()}{(m.Facturas is { Length: > 0 } f ? ", " + f : "")}).";
        var efectos = (m.IdAsiento is int a ? $"Se borra su asiento {a}, " : "") +
            (m.IdsFacturas.Count > 0 ? $"{(m.IdsFacturas.Count == 1 ? "la factura vuelve" : "las facturas vuelven")} a quedar pendiente{(m.IdsFacturas.Count == 1 ? "" : "s")} de cobro, " : "") +
            "se le quita la cuenta del cliente y queda en Líneas N43 como pendiente de asignar. Si una palabra clave le pone sola la misma 430, corrígela en Líneas N43.";
        string? motivo = null;
        if (m.IdAsiento is not null)
        {
            motivo = _modulo.Dialogos.PedirTexto("Desenlazar la línea", que + " " + efectos + " Borrar el asiento queda registrado con su motivo.", "Motivo", "", "Desenlazar", 200);
            if (motivo is null) return;
        }
        else if (_modulo.Dialogos.Preguntar("Desenlazar la línea", que, [efectos],
                     new OpcionMensaje("Desenlazar", "Quita las facturas y la cuenta de la línea", Principal: true),
                     new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true)) != 0)
            return;
        Ocupado = true;
        try
        {
            var r = await _accesos.Desenlazar(_modulo.Servicios.Trabajo.IdSociedad, m.IdLinea, motivo);
            if (!r.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores("No he podido desenlazar la línea", r.Errores);
                await RecargarAsync();
                return;
            }
            var d = r.Valor;
            _modulo.Avisar("Línea desenlazada" + (d.AsientoBorrado is int b ? $": asiento {b} borrado" : "") +
                (d.FacturasLiberadas.Count > 0 ? $"; {Formatos.Plural(d.FacturasLiberadas.Count, "factura pendiente", "facturas pendientes")} de cobro" : "") + ".");
            _modulo.FacturasCobrosCambiados();
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>«Marcar como devuelto…»: el mismo diálogo y las mismas reglas que en Remesas SEPA; no hace asiento.</summary>
    private async Task MarcarDevueltoAsync()
    {
        if (_modulo.RemesasSepa is not { } servicio || _recibosElegidos.Count != 1) return;
        var r = _recibosElegidos[0].Datos;
        if (r.IdRecibo is not int id) return;
        var linea = $"{r.Factura} · {Formatos.Importe(r.Importe)} (remesa {r.Remesa}, cargo {Formatos.Fecha(r.Fecha)})";
        if (_modulo.Dialogos.PedirDevolucion("Marcar como devuelto",
                "El banco ha devuelto este recibo. Se puede marcar aunque aún no haya llegado el extracto N43; el asiento lo hará la línea de la devolución al conciliarla.",
                [linea], DateTime.Today) is not { } d) return;
        Ocupado = true;
        try
        {
            var res = await servicio.MarcarDevueltosAsync(_modulo.Servicios.Trabajo.IdSociedad, [new DevolucionRecibo(id, d.Fecha, d.Motivo)], OrigenesDevolucionSepa.Manual);
            if (!res.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores("No he podido marcar la devolución", res.Errores);
                return;
            }
            _modulo.Avisar("Recibo marcado como devuelto. Decide en Remesas SEPA › Recibos devueltos si se reintenta o se cobra por otra vía.");
            _modulo.FacturasCobrosCambiados();
        }
        finally
        {
            Ocupado = false;
        }
    }
}
