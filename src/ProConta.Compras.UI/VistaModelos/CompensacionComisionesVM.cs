using System.Globalization;
using System.IO;
using System.Windows.Input;
using ClosedXML.Excel;
using ProConta.Compras.Facturas;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Lo que necesita Ventas › «Compensar comisiones» además de los servicios de compras: el servicio de la compensación y cómo abrir lo de otras
/// pantallas (el asiento, el Mayor de una subcuenta, la factura de venta y las líneas N43 del cobro). Lo monta la ventana principal.
/// </summary>
public sealed record AccesosCompensacionComisiones(
    CompensacionComision Servicio,
    Func<int, Task>? VerAsiento = null,
    Action<string>? AbrirMayor = null,
    Action<int>? VerFacturaVenta = null,
    Func<IReadOnlyList<int>, Task>? VerLineas = null);

/// <summary>Una plataforma del carril izquierdo: facturas de comisión por compensar y su importe.</summary>
public sealed class PlataformaCompensacionVM(DatosCompensacionPlataforma datos) : ModeloVista
{
    private DatosCompensacionPlataforma _datos = datos;
    private string _recuento = "";
    private string _importe = "";
    private bool _hayPendientes;

    public DatosCompensacionPlataforma Datos { get => _datos; internal set => _datos = value; }
    public int IdProveedor => _datos.Plataforma.IdProveedor;
    public string Nombre => _datos.Plataforma.Nombre;
    public string Recuento { get => _recuento; internal set => Fijar(ref _recuento, value); }
    public string Importe { get => _importe; internal set => Fijar(ref _importe, value); }
    public bool HayPendientes { get => _hayPendientes; internal set => Fijar(ref _hayPendientes, value); }
    public string Ayuda => $"Facturas de comisión de {Nombre} por compensar y lo que suman";
}

/// <summary>Una cifra de la fila de tarjetas.</summary>
public sealed record CifraCompensacionVM(string Titulo, string Valor, string Nota, bool Aviso, bool Bien, string Ayuda);

/// <summary>Un apunte del asiento que se grabará (o una línea de «Cómo se salda»).</summary>
public sealed record ApunteCompensacionVM(string Cuenta, string Documento, string Debe, string Haber);

/// <summary>Una línea de «Cómo se salda» de la factura de venta.</summary>
public sealed record SaldoVentaVM(string Concepto, string Detalle, string Importe);

/// <summary>
/// Borrador del cruce de una factura de comisión por compensar: lo propuesto o lo que el operador ha cambiado. No se guarda: se calcula al abrir
/// (facturacion/reservas/compensacion-comision/pantalla, punto 2).
/// </summary>
internal sealed class BorradorCruce(ConfianzaCruce confianza, string motivo, IEnumerable<LineaBorrador> lineas)
{
    public ConfianzaCruce Confianza { get; set; } = confianza;
    public string Motivo { get; set; } = motivo;
    public List<LineaBorrador> Lineas { get; } = [.. lineas];
    public bool AMano { get; set; }
    public decimal Repartido => Lineas.Sum(l => l.Importe);
    public bool Segura => !AMano && Confianza == ConfianzaCruce.Segura && Lineas.Count > 0;
}

internal sealed class LineaBorrador(int idFactura, decimal importe, string? motivo)
{
    public int IdFactura { get; } = idFactura;
    public decimal Importe { get; set; } = importe;
    public string? Motivo { get; set; } = motivo;
}

/// <summary>Fila de la lista de facturas de comisión.</summary>
public sealed class FilaComisionVM : ModeloVista, IFilaMarcable
{
    private bool _marcado;
    private bool _pareja;

    internal FilaComisionVM(ComisionPlataforma datos, BorradorCruce? borrador)
    {
        Datos = datos;
        Borrador = borrador;
    }

    public ComisionPlataforma Datos { get; }
    internal BorradorCruce? Borrador { get; }
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
    /// <summary>Está en el cruce de la factura de venta elegida en la otra lista.</summary>
    public bool Pareja { get => _pareja; internal set => Fijar(ref _pareja, value); }

    public DateTime FechaOrden => Datos.Fecha ?? DateTime.MinValue;
    public string Fecha => Datos.Fecha is { } f ? Formatos.Fecha(f) : "";
    public string Numero => Datos.Numero ?? $"(registro {Datos.IdRegistro})";
    public decimal ImporteOrden => Datos.Importe;
    public string Importe => Formatos.Importe(Datos.Importe);
    public decimal SinCompensarOrden => Datos.Antigua ? 0m : Datos.SinCompensar;
    public string SinCompensar => SinCompensarOrden == 0m ? "–" : Formatos.Importe(SinCompensarOrden);

    /// <summary>Clave del estado, para el color: ok, parcial, antigua, problema, propuesta, dudosa, amano, sincruce.</summary>
    public string EstadoClave => Datos.Problema is not null ? "problema"
        : Datos.Antigua ? "antigua"
        : Datos.Estado == EstadoComision.Compensada ? "ok"
        : Datos.Estado == EstadoComision.Parcial ? "parcial"
        : Borrador is not { Lineas.Count: > 0 } b ? "sincruce"
        : b.AMano ? "amano"
        : b.Confianza == ConfianzaCruce.Segura ? "propuesta"
        : "dudosa";

    public string EstadoTexto => EstadoClave switch
    {
        "problema" => "No se puede compensar",
        "antigua" => "Sin factura de venta",
        "ok" => "Compensada",
        "parcial" => "Parcial",
        "sincruce" => "Sin cruce",
        "amano" => "Cruce a mano",
        "propuesta" => "Propuesta",
        _ => "Dudosa",
    };

    public string AyudaFila => EstadoClave switch
    {
        "problema" => Datos.Problema!,
        "antigua" => $"Compensada en el asiento {Datos.IdAsientoCompensacion} antes de esta pantalla: su apunte de la 430 lleva la factura de compra y ninguna factura de venta la tiene descontada. Al compensarla se sustituye en un solo paso",
        "ok" => $"Compensada en el asiento {Datos.IdAsientoCompensacion}",
        "parcial" => $"Compensada en parte en el asiento {Datos.IdAsientoCompensacion}: {Formatos.Importe(Datos.SinCompensar)} siguen en la 410",
        "sincruce" => "Sin cruce: elige sus facturas de venta en la lista de la derecha y «Añadir al cruce» en su menú contextual",
        "amano" => "Cruce cambiado a mano: revísalo y pulsa «Compensar»; no entra en «Compensar las propuestas»",
        "propuesta" => Borrador!.Motivo,
        _ => Borrador!.Motivo + ". Dudosa: no entra en «Compensar las propuestas»",
    };

    internal void Refrescar() => Avisar(nameof(EstadoClave), nameof(EstadoTexto), nameof(AyudaFila));

    private (decimal Valor, bool NoCuadra)? _diferencia;
    /// <summary>
    /// Suma de las diferencias de su cruce (comisión prevista de cada factura de venta menos lo compensado, con lo de este cruce aunque sea solo una
    /// propuesta): la misma cifra que el total de la columna Diferencia del detalle. Null sin cruce.
    /// </summary>
    internal (decimal Valor, bool NoCuadra)? DiferenciaCruce { get => _diferencia; set { _diferencia = value; Avisar(nameof(Diferencia), nameof(DiferenciaOrden), nameof(DiferenciaNoCuadra)); } }
    public decimal DiferenciaOrden => _diferencia?.Valor ?? 0m;
    public string Diferencia => _diferencia is not { } d ? "–" : d.Valor == 0m ? "cuadra" : !d.NoCuadra ? $"cuadra ({Formatos.Importe(Math.Abs(d.Valor))})" : Formatos.Importe(d.Valor);
    public bool DiferenciaNoCuadra => _diferencia is { NoCuadra: true };
}

/// <summary>Fila de la lista de facturas de venta.</summary>
public sealed class FilaVentaVM(VentaPlataforma datos) : ModeloVista, IFilaMarcable
{
    private bool _marcado;
    private bool _pareja;

    public VentaPlataforma Datos { get; } = datos;
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
    /// <summary>Está en el cruce de la factura de comisión elegida en la otra lista.</summary>
    public bool Pareja { get => _pareja; internal set => Fijar(ref _pareja, value); }

    public DateTime FechaOrden => Datos.Fecha;
    public string Fecha => Formatos.Fecha(Datos.Fecha);
    /// <summary>Periodo del servicio (no la fecha de emisión, que en las facturas de las plataformas puede ser la misma para todo el año).</summary>
    public DateTime PeriodoOrden => Datos.PeriodoDesde ?? Datos.PeriodoHasta ?? Datos.Fecha;
    public string Periodo => TextoPeriodo(Datos);
    public string Numero => Datos.Numero;
    public string Huesped => Datos.Nombre;
    public string Reserva => Datos.Reservas + Estancia(Datos);
    public decimal TotalOrden => Datos.Total;
    public string Total => Formatos.Importe(Datos.Total);
    public decimal CobradoOrden => Datos.Cobrado;
    public string Cobrado => Datos.Cobrado == 0m ? "–" : Formatos.Importe(Datos.Cobrado);
    public decimal PrevistaOrden => Datos.Prevista;
    public string Prevista => Formatos.Importe(Datos.Prevista);
    public decimal CompensadaOrden => Datos.Compensado;
    public string Compensada => Datos.Compensado == 0m ? "–" : Formatos.Importe(Datos.Compensado);
    public decimal PendienteOrden => Datos.Pendiente;
    public string Pendiente => Datos.Pendiente == 0m ? "–" : Formatos.Importe(Datos.Pendiente);
    public bool PendienteNegativo => Datos.Pendiente < 0m;
    public EstadoVenta Estado => Datos.Estado;
    public string EstadoTexto => Texto(Datos.Estado);
    public string AyudaFila => $"{Datos.Nombre} · {Reserva}";

    internal static string Estancia(VentaPlataforma v) => v.Entrada is { } e && v.Salida is { } s ? $" · {e:dd/MM}–{s:dd/MM/yyyy}" : "";

    /// <summary>«01/2026» si el periodo es un mes natural; si no, «dd/MM/yyyy–dd/MM/yyyy»; sin periodo, la fecha de emisión.</summary>
    internal static string TextoPeriodo(VentaPlataforma v)
    {
        if (v.PeriodoDesde is not { } d) return v.PeriodoHasta is { } h0 ? h0.ToString("MM/yyyy", CultureInfo.InvariantCulture) : Formatos.Fecha(v.Fecha);
        var h = v.PeriodoHasta ?? d;
        return d.Day == 1 && h.Year == d.Year && h.Month == d.Month && h.Day == DateTime.DaysInMonth(h.Year, h.Month)
            ? d.ToString("MM/yyyy", CultureInfo.InvariantCulture) : $"{Formatos.Fecha(d)}–{Formatos.Fecha(h)}";
    }

    internal static string Texto(EstadoVenta e) => e switch
    {
        EstadoVenta.Cuadrada => "Cuadrada",
        EstadoVenta.CompensadaDeMas => "Compensada de más",
        EstadoVenta.SinCobroNiComision => "Sin cobro ni comisión",
        EstadoVenta.FaltaCobro => "Falta el cobro",
        EstadoVenta.FaltaComision => "Falta la comisión",
        _ => "Comisión a medias",
    };
}

/// <summary>Una factura de venta del reparto de la comisión elegida: editable si la comisión está por compensar.</summary>
public sealed class LineaRepartoVM : ModeloVista
{
    private readonly CompensacionComisionesVM _pantalla;
    private readonly LineaBorrador? _linea;
    private string _importeTexto;
    private string? _error;

    internal LineaRepartoVM(CompensacionComisionesVM pantalla, VentaPlataforma? venta, int idFactura, decimal importe, LineaBorrador? linea)
    {
        _pantalla = pantalla;
        _linea = linea;
        Venta = venta;
        IdFactura = idFactura;
        _importeTexto = Formatos.Numero(importe);
        QuitarCommand = new ComandoDelegado(() => _pantalla.QuitarLinea(this), () => Editable);
    }

    public VentaPlataforma? Venta { get; }
    public int IdFactura { get; }
    public bool Editable => _linea is not null;
    public string Numero => Venta?.Numero ?? $"(factura {IdFactura})";
    public string Huesped => Venta is { } v ? v.Nombre + " · " + v.Reservas : "";
    public string Motivo => _linea?.Motivo ?? "";
    /// <summary>Comisión que la plataforma debería cobrar por esa factura de venta (Avaibook, más el cargo por cobro en Booking).</summary>
    public decimal PrevistaValor => Venta?.Prevista ?? 0m;
    public string Prevista => Venta is null ? "" : Formatos.Importe(PrevistaValor);
    /// <summary>Lo compensado contra esa factura por otras facturas de comisión (lo ya grabado de esta, en una línea fija, no cuenta).</summary>
    private decimal Otros => Venta is null ? 0m : Editable ? Venta.Compensado : Venta.Compensado - Importe;
    public decimal DiferenciaValor => Venta is null ? 0m : PrevistaValor - Otros - Importe;
    public decimal Importe => _linea?.Importe ?? Leer(_importeTexto) ?? 0m;
    public string ImporteFijo => Formatos.Importe(Importe);

    public string ImporteTexto
    {
        get => _importeTexto;
        set
        {
            if (!Fijar(ref _importeTexto, value ?? "") || _linea is null) return;
            var n = Leer(_importeTexto);
            Error = n is null ? "Escribe un importe, p. ej. 45,20" : n == 0m ? "Escribe un importe distinto de cero, o quita la factura con ✕" : null;
            if (n is { } d && d != 0m && d != _linea.Importe)
            {
                _linea.Importe = Math.Round(d, 2);
                _pantalla.LineaCambiada();
            }
        }
    }

    public string? Error { get => _error; private set => Fijar(ref _error, value); }

    /// <summary>Comisión prevista menos lo que se compensa (y lo que ya compensaron otras facturas de comisión): «cuadra» si es cero.</summary>
    public string Diferencia => Venta is null ? "" : DiferenciaValor == 0m ? "cuadra"
        : Redondeo ? $"cuadra ({Formatos.Importe(Math.Abs(DiferenciaValor))} de redondeo)" : Formatos.Importe(DiferenciaValor);
    /// <summary>Unos céntimos de diferencia entre la plataforma y Avaibook (hasta <see cref="ReglasPropuestaComision.ToleranciaCodigo"/>): cuadra.</summary>
    internal bool Redondeo => Venta is not null && DiferenciaValor != 0m && Math.Abs(DiferenciaValor) <= ReglasPropuestaComision.ToleranciaCodigo;
    public bool DiferenciaNoCuadra => Venta is not null && DiferenciaValor != 0m && !Redondeo;
    /// <summary>La factura de venta ya tiene comisión compensada por otras facturas de comisión: cuánto y cuáles.</summary>
    public string NotaOtros => Venta is null || Otros == 0m ? "" : $"Ya compensada {Formatos.Importe(Otros)} por la factura de comisión {_pantalla.OtrasComisiones(IdFactura)}";
    public string AyudaDiferencia => Venta is null ? "" : Otros == 0m
        ? "Comisión prevista menos lo que se compensa"
        : $"Comisión prevista menos lo que se compensa y los {Formatos.Importe(Otros)} ya compensados por otras facturas de comisión";

    public ICommand QuitarCommand { get; }

    internal void AvisarImporte() => Avisar(nameof(Diferencia), nameof(DiferenciaNoCuadra), nameof(DiferenciaValor), nameof(AyudaDiferencia), nameof(ImporteFijo), nameof(NotaOtros));

    internal static decimal? Leer(string texto)
    {
        var t = (texto ?? "").Replace("€", "", StringComparison.Ordinal).Trim();
        return decimal.TryParse(t, System.Globalization.NumberStyles.Number, Formatos.Cultura, out var d) ? d : null;
    }
}

/// <summary>
/// Ventas › «Compensar comisiones» (facturacion/reservas/compensacion-comision/pantalla, maqueta v2): por plataforma, las facturas de comisión (410)
/// frente a las facturas de venta de sus reservas (430). Propone el cruce de cada comisión por compensar, deja cambiar el reparto, graba el asiento
/// de compensación (uno por factura de comisión: la 410 con la factura de compra y la 430 con cada factura de venta) y lo deshace.
/// </summary>
public sealed class CompensacionComisionesVM : ModeloVista, IPestanaTrabajo
{
    public const string ComisionesPorCompensar = "Por compensar";
    public const string ComisionesTodas = "Todas";
    public const string ComisionesCompensadas = "Compensadas";
    public const string ComisionesAntiguas = "Compensadas sin factura de venta";
    public const string VentasSinCuadrar = "Sin cuadrar";
    public const string VentasSinCompensar = "Sin compensar";
    public const string VentasTodas = "Todas";
    public const string VentasCuadradas = "Cuadradas";

    private readonly ModuloCompras _modulo;
    private readonly AccesosCompensacionComisiones _accesos;
    private readonly Dictionary<int, BorradorCruce> _borradores = [];
    private object? _vista;
    private IReadOnlyList<PlataformaCompensacionVM> _plataformas = [];
    private PlataformaCompensacionVM? _plataforma;
    private IReadOnlyList<FilaComisionVM> _todasComisiones = [];
    private IReadOnlyList<FilaVentaVM> _todasVentas = [];
    private IReadOnlyList<FilaComisionVM> _comisiones = [];
    private IReadOnlyList<FilaVentaVM> _ventas = [];
    private FilaComisionVM? _comision;
    private FilaVentaVM? _venta;
    private bool _detalleVenta;
    private bool _filtrando;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private bool _ocupado;
    private string _filtroComisiones = ComisionesPorCompensar;
    private string _filtroVentas = VentasSinCompensar;
    private string _texto = "";
    private IReadOnlyList<CifraCompensacionVM> _cifras = [];
    private IReadOnlyList<LineaRepartoVM> _lineas = [];

    internal CompensacionComisionesVM(ModuloCompras modulo, AccesosCompensacionComisiones accesos)
    {
        _modulo = modulo;
        _accesos = accesos;
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !_ocupado);
        ProponerCommand = new ComandoDelegado(Proponer, () => !_ocupado && _plataformas.Count > 0);
        CompensarPropuestasCommand = new ComandoDelegado(() => _ = CompensarPropuestasAsync(), () => !_ocupado && Seguras().Count > 0);
        ExportarCommand = new ComandoDelegado(() => _ = ExportarAsync(), () => !_ocupado && _plataformas.Count > 0);
        CompensarCommand = new ComandoDelegado(() => _ = CompensarAsync(), () => !_ocupado && PuedeCompensar(_comision));
        DeshacerCommand = new ComandoDelegado(() => _ = DeshacerAsync(), () => !_ocupado && _comision?.Datos.IdAsientoCompensacion is not null);
        VerFacturaComisionCommand = new ComandoDelegado(() => { if (_comision is { } c) _modulo.AbrirFactura(c.Datos.IdRegistro); }, () => _comision is not null);
        VerAsientoCommand = new ComandoDelegado(() => Ver(_accesos.VerAsiento, _comision?.Datos.IdAsientoCompensacion),
            () => _accesos.VerAsiento is not null && _comision?.Datos.IdAsientoCompensacion is not null);
        Mayor410Command = new ComandoDelegado(() => { if (_comision?.Datos.Cuenta410 is { } c) _accesos.AbrirMayor?.Invoke(c); },
            () => _accesos.AbrirMayor is not null && _comision?.Datos.Cuenta410 is not null);
        AnadirAlCruceCommand = new ComandoDelegado(AnadirAlCruce, () => !_ocupado && PuedeAnadir(out _));
        VerFacturaVentaCommand = new ComandoDelegado(() => { if (_venta is { } v) _accesos.VerFacturaVenta?.Invoke(v.Datos.IdFactura); },
            () => _accesos.VerFacturaVenta is not null && _venta is not null);
        Mayor430Command = new ComandoDelegado(() => { if (_plataforma?.Datos.Plataforma.Cuenta430 is { } c) _accesos.AbrirMayor?.Invoke(c); },
            () => _accesos.AbrirMayor is not null && _plataforma?.Datos.Plataforma.Cuenta430 is not null);
        VerLineaN43Command = new ComandoDelegado(() => _ = VerLineasAsync(), () => _accesos.VerLineas is not null && _venta?.Datos.LineasN43.Count > 0);
    }

    // ---------- pestaña ----------
    public string Titulo => "Compensar comisiones";
    public string Ayuda => $"Comisiones de las plataformas de {_modulo.Servicios.RazonSocial} cruzadas con las facturas de venta de sus reservas";
    public string Icono => "scan";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaCompensacionComisiones { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.Cerrada(this);

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand ProponerCommand { get; }
    public ICommand CompensarPropuestasCommand { get; }
    public ICommand ExportarCommand { get; }
    public ICommand CompensarCommand { get; }
    public ICommand DeshacerCommand { get; }
    public ICommand VerFacturaComisionCommand { get; }
    public ICommand VerAsientoCommand { get; }
    public ICommand Mayor410Command { get; }
    public ICommand AnadirAlCruceCommand { get; }
    public ICommand VerFacturaVentaCommand { get; }
    public ICommand Mayor430Command { get; }
    public ICommand VerLineaN43Command { get; }

    // ---------- estado ----------
    public string Subtitulo => $"{_modulo.Servicios.RazonSocial} · {_modulo.Servicios.Trabajo.Ejercicio} · cruza cada comisión (410) con las facturas de venta de sus reservas (430)";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    // ---------- plataformas y cifras ----------
    public IReadOnlyList<PlataformaCompensacionVM> Plataformas { get => _plataformas; private set { _plataformas = value; Avisar(nameof(Plataformas)); } }

    public PlataformaCompensacionVM? Plataforma
    {
        get => _plataforma;
        set
        {
            if (value is null || !Fijar(ref _plataforma, value)) return;
            _comision = null;
            _venta = null;
            _detalleVenta = false;
            MontarFilas();
        }
    }

    public IReadOnlyList<CifraCompensacionVM> Cifras { get => _cifras; private set { _cifras = value; Avisar(nameof(Cifras)); } }
    public string Cuenta410 => _plataforma?.Datos.Comisiones.Select(c => c.Cuenta410).FirstOrDefault(c => c is not null) ?? "";
    public string Cuenta430 => _plataforma?.Datos.Plataforma.Cuenta430 ?? "sin 430";
    public string TextoCompensarPropuestas => $"Compensar las propuestas ({Seguras().Count})";

    // ---------- listas ----------
    public IReadOnlyList<string> FiltrosComisiones { get; } = [ComisionesPorCompensar, ComisionesTodas, ComisionesCompensadas, ComisionesAntiguas];
    public IReadOnlyList<string> FiltrosVentas { get; } = [VentasSinCompensar, VentasSinCuadrar, VentasTodas, VentasCuadradas];
    public string FiltroComisiones { get => _filtroComisiones; set { if (Fijar(ref _filtroComisiones, value ?? ComisionesPorCompensar)) FiltrarComisiones(); } }
    public string FiltroVentas { get => _filtroVentas; set { if (Fijar(ref _filtroVentas, value ?? VentasSinCuadrar)) FiltrarVentas(); } }
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) FiltrarVentas(); } }

    public IReadOnlyList<FilaComisionVM> Comisiones { get => _comisiones; private set { _comisiones = value; Avisar(nameof(Comisiones), nameof(PieComisiones), nameof(SinComisiones)); } }
    public IReadOnlyList<FilaVentaVM> Ventas { get => _ventas; private set { _ventas = value; Avisar(nameof(Ventas), nameof(PieVentas), nameof(SinVentas)); } }
    public bool SinComisiones => _comisiones.Count == 0;
    public bool SinVentas => _ventas.Count == 0;
    public string PieComisiones => $"{Formatos.Plural(_comisiones.Count, "factura", "facturas")} · {Formatos.Importe(_comisiones.Sum(c => c.ImporteOrden))} · sin compensar {Formatos.Importe(_comisiones.Sum(c => c.SinCompensarOrden))}";
    public string PieVentas => $"{Formatos.Plural(_ventas.Count, "factura", "facturas")} · {Formatos.Importe(_ventas.Sum(v => v.TotalOrden))} · pendiente {Formatos.Importe(_ventas.Sum(v => v.PendienteOrden))}";

    public FilaComisionVM? Comision
    {
        get => _comision;
        set
        {
            if (_filtrando || ReferenceEquals(value, _comision) && !_detalleVenta) return;
            if (value is null) { if (!_detalleVenta) return; }
            else { _comision = value; _detalleVenta = false; }
            Avisar(nameof(Comision));
            Parejas();
            FiltrarVentas();
            AvisarDetalle();
        }
    }

    public FilaVentaVM? Venta
    {
        get => _venta;
        set
        {
            if (_filtrando || value is null || ReferenceEquals(value, _venta) && _detalleVenta) return;
            _venta = value;
            _detalleVenta = true;
            Avisar(nameof(Venta));
            Parejas();
            FiltrarComisiones();
            AvisarDetalle();
        }
    }

    // ---------- detalle ----------
    public bool HayDetalle => _detalleVenta ? _venta is not null : _comision is not null;
    public bool DetalleComision => !_detalleVenta && _comision is not null;
    public bool DetalleVenta => _detalleVenta && _venta is not null;
    public string DetalleTitulo => _detalleVenta ? _venta is { } v ? "Factura de venta " + v.Numero : "" : _comision is { } c ? "Factura de comisión " + c.Numero : "";
    public string DetalleEstado => _detalleVenta ? _venta?.EstadoTexto ?? "" : _comision?.EstadoTexto ?? "";
    public string DetalleEstadoClave => _detalleVenta ? _venta?.Estado.ToString() ?? "" : _comision?.EstadoClave ?? "";
    public string DetalleSubtitulo => _detalleVenta
        ? _venta is { } v ? $"Periodo {v.Periodo} · emitida el {v.Fecha} · {v.Huesped} · {v.Reserva} · {v.Datos.Cuenta430 ?? Cuenta430}" : ""
        : _comision is { } c ? $"{c.Fecha} · {c.Importe} · {c.Datos.Cuenta410} · {_plataforma?.Nombre}" : "";
    public string AyudaSinDetalle => _plataformas.Count == 0 ? "" :
        "Elige una factura de comisión para ver o preparar su cruce con las facturas de venta, o una factura de venta para ver cómo se ha saldado: lo cobrado por el banco y las comisiones compensadas.";

    // comisión
    public IReadOnlyList<LineaRepartoVM> Lineas { get => _lineas; private set { _lineas = value; Avisar(nameof(Lineas), nameof(HayLineas)); AvisarCuadre(); } }
    public bool HayLineas => _lineas.Count > 0;

    // Totales del reparto y cuadre con la factura de comisión (la del proveedor).
    public string TotalPrevista => Formatos.Importe(_lineas.Sum(l => l.PrevistaValor));
    public string TotalSeCompensa => Formatos.Importe(_lineas.Sum(l => l.Importe));
    private decimal TotalDiferenciaValor => _lineas.Sum(l => l.DiferenciaValor);
    public string TotalDiferencia => TotalDiferenciaValor == 0m ? "cuadra"
        : TotalNoCuadra ? Formatos.Importe(TotalDiferenciaValor) : $"cuadra ({Formatos.Importe(Math.Abs(TotalDiferenciaValor))} de redondeo)";
    public bool TotalNoCuadra => _lineas.Any(l => l.DiferenciaNoCuadra);
    private decimal SinRepartir => _comision is { } c ? c.Datos.Importe - _lineas.Sum(l => l.Importe) : 0m;
    public bool Cuadra => _comision is not null && _lineas.Count > 0 && SinRepartir == 0m;

    /// <summary>Reservas del PDF de la factura de comisión sin factura de venta (anulaciones fuera de plazo, abonos sin su cargo).</summary>
    private IReadOnlyList<(string Codigo, decimal Neto)> SinVenta => _comision is { } c && _plataforma is { } p
        ? ReglasPropuestaComision.SinFacturaDeVenta(c.Datos, p.Datos.Ventas) : [];

    /// <summary>Lo sin repartir es justo lo de las reservas sin factura de venta: está explicado y se queda en la 410.</summary>
    public bool SinRepartirExplicado => !Cuadra && _comision is not null && _lineas.Count > 0
        && SinVenta.Where(x => x.Neto > 0m).ToList() is { Count: > 0 } cargos
        && Math.Abs(cargos.Sum(x => x.Neto) - SinRepartir) <= ReglasPropuestaComision.ToleranciaCodigo;

    public string TextoCuadre => _comision is not { } c || _lineas.Count == 0 ? ""
        : $"Factura de comisión {Formatos.Importe(c.Datos.Importe)} · Se compensa {Formatos.Importe(_lineas.Sum(l => l.Importe))} · Sin repartir {Formatos.Importe(SinRepartir)}"
          + (SinRepartir == 0m ? " · ✓ Cuadra"
              : SinRepartirExplicado ? $" ({string.Join(", ", SinVenta.Where(x => x.Neto > 0m).Select(x => x.Codigo))}, sin factura de venta) · se queda en la 410"
              : " · No cuadra");

    /// <summary>Las reservas del PDF sin factura de venta, una por línea, para el aviso.</summary>
    public string NotaSinVenta => !DetalleComision || SinVenta.Count == 0 ? ""
        : "Reservas de esta factura de comisión sin factura de venta, que no se reparten:" + Environment.NewLine + string.Join(Environment.NewLine, SinVenta.Select(x =>
            x.Neto > 0m
                ? $"· {x.Codigo} {Formatos.Importe(x.Neto)}: sin factura de venta (¿anulada fuera de plazo?), se queda en la 410 hasta que la saldes con su ingreso."
                : $"· {x.Codigo} {Formatos.Importe(x.Neto)}: abono de una reserva anulada; se compensa con su cargo original, en otra factura de comisión."));

    /// <summary>Números de las otras facturas de comisión compensadas contra la factura de venta (no la elegida).</summary>
    internal string OtrasComisiones(int idFactura) => _plataforma is not { } p ? "" : string.Join(", ", p.Datos.Repartos
        .Where(r => r.IdFactura == idFactura && r.IdRegistro != _comision?.Datos.IdRegistro)
        .Select(r => p.Datos.Comisiones.FirstOrDefault(c => c.IdRegistro == r.IdRegistro)?.Numero ?? $"(registro {r.IdRegistro})").Distinct());

    /// <summary>Diferencia del cruce de una factura de comisión, para su columna en la lista: la del borrador si se edita, la del reparto grabado si no.</summary>
    private (decimal Valor, bool NoCuadra)? DiferenciaDe(FilaComisionVM c)
    {
        if (_plataforma is not { } p) return null;
        var t = ReglasPropuestaComision.ToleranciaCodigo;
        var difs = Editable(c)
            ? (c.Borrador?.Lineas ?? []).Select(l => VentaDe(l.IdFactura) is { } v ? v.Prevista - v.Compensado - l.Importe : (decimal?)null)
            : p.Datos.Repartos.Where(r => r.IdRegistro == c.Datos.IdRegistro).Select(r => VentaDe(r.IdFactura) is { } v ? v.Prevista - v.Compensado : (decimal?)null);
        var lista = difs.Where(d => d is not null).Select(d => d!.Value).ToList();
        return lista.Count == 0 ? null : (lista.Sum(), lista.Any(d => Math.Abs(d) > t));
    }

    private void AvisarCuadre()
    {
        if (_comision is { } c) c.DiferenciaCruce = DiferenciaDe(c);
        AvisarCuadreTextos();
    }

    private void AvisarCuadreTextos() => Avisar(nameof(TotalPrevista), nameof(TotalSeCompensa), nameof(TotalDiferencia), nameof(TotalNoCuadra), nameof(Cuadra), nameof(SinRepartirExplicado),
        nameof(TextoCuadre), nameof(NotaSinVenta));
    public string NotaProblema => DetalleComision ? _comision!.Datos.Problema ?? "" : "";
    public string NotaAntigua => DetalleComision && _comision!.Datos.Antigua
        ? $"Compensada en el asiento {_comision.Datos.IdAsientoCompensacion}, grabado antes de esta pantalla: su apunte de la 430 lleva la factura de compra, así que ninguna factura de venta la tiene descontada. " +
          "Al pulsar «Compensar» con el reparto de abajo, ese asiento se sustituye por el nuevo en un solo paso (si es de un trimestre cerrado, queda como estaba y se anula con un contra-asiento en el trimestre activo)."
        : "";
    public string NotaSinCruce => DetalleComision && _lineas.Count == 0 && _comision!.Datos.Problema is null && Editable(_comision)
        ? "Sin cruce. Elige en la lista de la derecha las facturas de venta de esta comisión y «Añadir al cruce» en su menú contextual." : "";
    public string NotaDudosa => DetalleComision && _comision!.EstadoClave == "dudosa"
        ? "Propuesta dudosa: revisa los motivos de arriba antes de compensar; no entra en «Compensar las propuestas»." : "";
    public string MotivoPropuesta => DetalleComision && Editable(_comision) && _comision!.Borrador is { Lineas.Count: > 0 } b ? b.Motivo : "";

    private decimal Resto => _comision is { } c && Editable(c) ? c.Datos.Importe - (c.Borrador?.Repartido ?? 0m) : 0m;
    public string NotaResto => !DetalleComision || !Editable(_comision) || _lineas.Count == 0 || Resto == 0m ? ""
        : Math.Sign(Resto) == Math.Sign(_comision!.Datos.Importe)
            ? $"Quedan {Formatos.Importe(Resto)} de esta comisión sin repartir: se quedan en la 410 como «sin compensar»."
            : $"El reparto supera el importe de la factura en {Formatos.Importe(-Resto)}. Corrige los importes.";
    public bool RestoExcede => NotaResto.StartsWith("El reparto supera", StringComparison.Ordinal);

    public IReadOnlyList<ApunteCompensacionVM> AsientoPrevisto => DetalleComision && Editable(_comision) && _comision!.Borrador is { Lineas.Count: > 0 } b
        ? [new(_comision.Datos.Cuenta410 ?? "410", _comision.Numero, Formatos.Importe(b.Repartido), ""),
           .. b.Lineas.Select(l => new ApunteCompensacionVM(VentaDe(l.IdFactura)?.Cuenta430 ?? Cuenta430, VentaDe(l.IdFactura)?.Numero ?? "", "", Formatos.Importe(l.Importe)))]
        : [];
    public bool HayAsientoPrevisto => AsientoPrevisto.Count > 0;
    public string AsientoConcepto => _comision is { } c ? $"Compensación comisión {_plataforma?.Nombre} fra. {c.Numero} · {c.Fecha}" : "";
    public string AsientoTotal => _comision?.Borrador is { } b ? Formatos.Importe(b.Repartido) : "";
    public string NotaCompensada => DetalleComision && _comision!.Datos.IdAsientoCompensacion is { } a && !_comision.Datos.Antigua
        ? $"Compensada en el asiento {a}." + (_comision.Datos.Estado == EstadoComision.Parcial ? $" Quedan {Formatos.Importe(_comision.Datos.SinCompensar)} en la 410: para repartirlos, deshaz la compensación y vuelve a compensarla con todo." : "")
        : "";

    // venta
    public IReadOnlyList<SaldoVentaVM> Saldo => DetalleVenta ? SaldoDe(_venta!.Datos) : [];
    public string SaldoPendiente => _venta is { } v ? Formatos.Importe(v.Datos.Pendiente) : "";
    public string VentaPrevista => _venta is { } v ? Formatos.Importe(v.Datos.Prevista) + (_plataforma?.Datos.Plataforma.CargoCobro is > 0m and var c ? $" (con el {c.ToString("0.##", Formatos.Cultura)} % del cobro)" : "") : "";
    public string VentaCompensada => _venta is { } v ? Formatos.Importe(v.Datos.Compensado) : "";
    public string VentaPropuesta => _venta is { } v
        ? string.Join(Environment.NewLine, _todasComisiones.Where(c => Editable(c) && c.Borrador is not null).SelectMany(c => c.Borrador!.Lineas.Where(l => l.IdFactura == v.Datos.IdFactura)
            .Select(l => $"{c.Numero} · {Formatos.Importe(l.Importe)}"))) is { Length: > 0 } t ? t : "ninguna"
        : "";
    public string NotaVenta => !DetalleVenta ? ""
        : _venta!.Datos.Cobrado == 0m ? $"{_plataforma?.Nombre} aún no ha pagado esta reserva, o su cobro está sin conciliar en Líneas N43 › «Conciliar plataformas…»."
        : _venta.Estado == EstadoVenta.FaltaComision && VentaPropuesta == "ninguna" ? $"Cobrada y sin factura de comisión que la compense. Si {_plataforma?.Nombre} aún no la ha enviado, aparecerá en Compras › Facturas pendientes."
        : "";

    private void AvisarDetalle()
    {
        MontarLineas();
        Avisar(nameof(HayDetalle), nameof(DetalleComision), nameof(DetalleVenta), nameof(DetalleTitulo), nameof(DetalleEstado), nameof(DetalleEstadoClave), nameof(DetalleSubtitulo),
            nameof(AyudaSinDetalle), nameof(NotaProblema), nameof(NotaAntigua), nameof(NotaSinCruce), nameof(NotaDudosa), nameof(MotivoPropuesta), nameof(NotaResto), nameof(RestoExcede),
            nameof(AsientoPrevisto), nameof(HayAsientoPrevisto), nameof(AsientoConcepto), nameof(AsientoTotal), nameof(NotaCompensada),
            nameof(Saldo), nameof(SaldoPendiente), nameof(VentaPrevista), nameof(VentaCompensada), nameof(VentaPropuesta), nameof(NotaVenta), nameof(TextoCompensarPropuestas));
        CommandManager.InvalidateRequerySuggested();
    }

    private IReadOnlyList<SaldoVentaVM> SaldoDe(VentaPlataforma v)
    {
        var r = new List<SaldoVentaVM>
        {
            new("Total de la factura", "", Formatos.Importe(v.Total)),
            new("Cobrado por el banco", v.Cobrado != 0m ? $"transferencia de {_plataforma?.Nombre} conciliada en Líneas N43" : "todavía sin cobro conciliado", v.Cobrado != 0m ? "− " + Formatos.Importe(v.Cobrado) : "–"),
        };
        foreach (var rep in _plataforma?.Datos.Repartos.Where(x => x.IdFactura == v.IdFactura) ?? [])
        {
            var c = _plataforma!.Datos.Comisiones.FirstOrDefault(x => x.IdRegistro == rep.IdRegistro);
            r.Add(new("Comisión compensada", $"{c?.Numero} · asiento {c?.IdAsientoCompensacion}", "− " + Formatos.Importe(rep.Importe)));
        }
        return r;
    }

    // ---------- carga ----------
    public async Task CargarAsync()
    {
        if (Ocupado) return;
        try
        {
            if (_plataformas.Count == 0) Estado = EstadoVista.Cargando;
            Ocupado = true;
            var ctx = _modulo.Servicios.Trabajo;
            var lista = new List<DatosCompensacionPlataforma>();
            foreach (var p in await _accesos.Servicio.PlataformasAsync(ctx))
                if (await _accesos.Servicio.LeerAsync(ctx, p.IdProveedor) is { } d) lista.Add(d);
            var anterior = _plataforma?.IdProveedor;
            var vms = lista.Select(d => new PlataformaCompensacionVM(d)).ToList();
            foreach (var d in lista) CompletarBorradores(d, rehacer: false);
            Plataformas = vms;
            foreach (var p in vms) RecontarPlataforma(p);
            _plataforma = vms.FirstOrDefault(p => p.IdProveedor == anterior) ?? vms.FirstOrDefault(p => p.HayPendientes) ?? vms.FirstOrDefault();
            Avisar(nameof(Plataforma), nameof(Subtitulo));
            if (vms.Count == 0)
            {
                Estado = EstadoVista.Vacio;
                MensajeEstado = "No hay plataformas: una plataforma es el acreedor de una regla de venta activa (Ventas › Reglas de venta) cuyo cliente tiene una 430 en la sociedad.";
                return;
            }
            MontarFilas();
            Estado = EstadoVista.Contenido;
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer las facturas de comisión ni las facturas de venta de las plataformas.",
                "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) para volver a intentarlo; si se repite, avisa a quien te da soporte.");
        }
        finally { Ocupado = false; }
    }

    /// <summary>
    /// Propuestas de la plataforma para las comisiones por compensar que no tienen borrador (o para todas, con <paramref name="rehacer"/>); quita los
    /// borradores de las que ya no están por compensar.
    /// </summary>
    private void CompletarBorradores(DatosCompensacionPlataforma d, bool rehacer)
    {
        var porCompensar = d.Comisiones.Where(Editable).Select(c => c.IdRegistro).ToHashSet();
        foreach (var c in d.Comisiones.Where(c => !porCompensar.Contains(c.IdRegistro))) _borradores.Remove(c.IdRegistro);
        foreach (var p in ReglasPropuestaComision.Proponer(d))
        {
            if (!porCompensar.Contains(p.IdRegistro) || !rehacer && _borradores.ContainsKey(p.IdRegistro)) continue;
            // El motivo es de la propuesta entera y sale una vez, encima del cuadro; cada línea enseña su propia diferencia.
            _borradores[p.IdRegistro] = new BorradorCruce(p.Confianza, p.Motivo, p.Lineas.Select(l => new LineaBorrador(l.IdFactura, l.Importe, null)));
        }
    }

    private static bool Editable(ComisionPlataforma c) => c.Problema is null && c.Importe != 0m && c.Estado is EstadoComision.SinCompensar or EstadoComision.SinFacturaVenta;
    private static bool Editable(FilaComisionVM? c) => c is not null && Editable(c.Datos);

    private void RecontarPlataforma(PlataformaCompensacionVM p)
    {
        var pendientes = p.Datos.Comisiones.Where(c => c.Problema is not null || c.Estado != EstadoComision.Compensada).ToList();
        p.HayPendientes = pendientes.Count > 0;
        p.Recuento = Formatos.Recuento(pendientes.Count);
        var importe = p.Datos.Comisiones.Sum(c => c.SinCompensar);
        p.Importe = pendientes.Count == 0 ? "todo compensado" : Formatos.Importe(importe) + " sin compensar";
    }

    private void MontarFilas()
    {
        if (_plataforma is not { } p) { Comisiones = []; Ventas = []; Cifras = []; AvisarDetalle(); return; }
        var idComision = _comision?.Datos.IdRegistro;
        var idVenta = _venta?.Datos.IdFactura;
        _todasComisiones = p.Datos.Comisiones.Select(c => new FilaComisionVM(c, _borradores.GetValueOrDefault(c.IdRegistro))).OrderBy(c => c.FechaOrden).ThenBy(c => c.Numero).ToList();
        _todasVentas = p.Datos.Ventas.Select(v => new FilaVentaVM(v)).OrderBy(v => v.PeriodoOrden).ThenBy(v => v.Datos.Referencia ?? v.FechaOrden).ThenBy(v => v.Numero).ToList();
        _comision = _todasComisiones.FirstOrDefault(c => c.Datos.IdRegistro == idComision);
        _venta = _todasVentas.FirstOrDefault(v => v.Datos.IdFactura == idVenta);
        if (_detalleVenta && _venta is null) _detalleVenta = false;
        if (_comision is not null) _comision.Marcado = true;
        if (_venta is not null) _venta.Marcado = true;
        foreach (var c in _todasComisiones) c.DiferenciaCruce = DiferenciaDe(c);
        Parejas();
        FiltrarComisiones();
        FiltrarVentas();
        Cifras = CalcularCifras(p.Datos);
        Avisar(nameof(Cuenta410), nameof(Cuenta430), nameof(Comision), nameof(Venta));
        AvisarDetalle();
    }

    private IReadOnlyList<CifraCompensacionVM> CalcularCifras(DatosCompensacionPlataforma d)
    {
        var facturado = d.Ventas.Sum(v => v.Total);
        var cobrado = d.Ventas.Sum(v => v.Cobrado);
        var compensada = d.Comisiones.Sum(c => c.Antigua ? c.Importe : c.Compensado);
        var antiguas = d.Comisiones.Count(c => c.Antigua);
        var sinCompensar = d.Comisiones.Where(c => !c.Antigua).Sum(c => c.SinCompensar);
        var pendiente430 = facturado - cobrado - compensada;
        var faltaComision = d.Ventas.Count(v => v.Estado is EstadoVenta.FaltaComision or EstadoVenta.ComisionAMedias);
        return
        [
            new("Facturado a huéspedes", Formatos.Importe(facturado), Formatos.Plural(d.Ventas.Count, "factura de venta", "facturas de venta"), false, false,
                "Total de las facturas de venta validadas del ejercicio cuyo cliente comparte la 430 de la plataforma"),
            new("Cobrado por el banco", Formatos.Importe(cobrado), "conciliado en Líneas N43", false, false,
                "Lo ingresado por la plataforma y conciliado con estas facturas en Líneas N43 › «Conciliar plataformas…»"),
            new("Comisión compensada", Formatos.Importe(compensada), antiguas > 0 ? Formatos.Plural(antiguas, "sin su factura de venta", "sin su factura de venta") : "410 contra 430",
                antiguas > 0, antiguas == 0, "Comisión ya compensada contra la 430; las compensaciones antiguas, de antes de esta pantalla, no dicen contra qué facturas de venta"),
            new("Comisión sin compensar", Formatos.Importe(sinCompensar), "saldo de la " + (d.Comisiones.Select(c => c.Cuenta410).FirstOrDefault(c => c is not null) ?? "410"), sinCompensar != 0m, sinCompensar == 0m,
                "Parte de las facturas de comisión que sigue viva en la 410"),
            new("Pendiente en la 430", Formatos.Importe(pendiente430), Formatos.Plural(faltaComision, "con el cobro hecho y sin su comisión", "con el cobro hecho y sin su comisión"), pendiente430 != 0m, pendiente430 == 0m,
                "Facturado menos lo cobrado y la comisión compensada: lo que queda vivo en la 430 de la plataforma"),
        ];
    }

    // ---------- filtros y parejas ----------
    private HashSet<int> VentasDe(FilaComisionVM c)
    {
        var r = _plataforma?.Datos.Repartos.Where(x => x.IdRegistro == c.Datos.IdRegistro).Select(x => x.IdFactura).ToHashSet() ?? [];
        if (Editable(c) && c.Borrador is { } b) r.UnionWith(b.Lineas.Select(l => l.IdFactura));
        return r;
    }

    private HashSet<int> ComisionesDe(FilaVentaVM v)
    {
        var r = _plataforma?.Datos.Repartos.Where(x => x.IdFactura == v.Datos.IdFactura).Select(x => x.IdRegistro).ToHashSet() ?? [];
        r.UnionWith(_todasComisiones.Where(c => Editable(c) && c.Borrador?.Lineas.Any(l => l.IdFactura == v.Datos.IdFactura) == true).Select(c => c.Datos.IdRegistro));
        return r;
    }

    private void Parejas()
    {
        var ventas = !_detalleVenta && _comision is { } c ? VentasDe(c) : [];
        var comisiones = _detalleVenta && _venta is { } v ? ComisionesDe(v) : [];
        foreach (var f in _todasVentas) f.Pareja = ventas.Contains(f.Datos.IdFactura);
        foreach (var f in _todasComisiones) f.Pareja = comisiones.Contains(f.Datos.IdRegistro);
    }

    private void FiltrarComisiones()
    {
        _filtrando = true;
        try
        {
            Comisiones = _todasComisiones.Where(c => c.Pareja || ReferenceEquals(c, _comision) || _filtroComisiones switch
            {
                ComisionesPorCompensar => c.Datos.Problema is not null || c.Datos.Estado != EstadoComision.Compensada,
                ComisionesCompensadas => c.Datos.Estado == EstadoComision.Compensada,
                ComisionesAntiguas => c.Datos.Antigua,
                _ => true,
            }).ToList();
        }
        finally { _filtrando = false; }
    }

    private void FiltrarVentas()
    {
        _filtrando = true;
        try
        {
            var t = _texto.Trim();
            Ventas = _todasVentas.Where(v => v.Pareja || ReferenceEquals(v, _venta) || PasaFiltro(v) && (t.Length == 0 || Contiene(v, t))).ToList();
        }
        finally { _filtrando = false; }
    }

    private bool PasaFiltro(FilaVentaVM v) => _filtroVentas switch
    {
        VentasSinCuadrar => v.Estado != EstadoVenta.Cuadrada,
        // Le falta comisión por compensar, tenga cobro o no (2026-12-24).
        VentasSinCompensar => v.Datos.Prevista - v.Datos.Compensado > ReglasPropuestaComision.ToleranciaCodigo,
        VentasCuadradas => v.Estado == EstadoVenta.Cuadrada,
        _ => true,
    };

    private static bool Contiene(FilaVentaVM v, string t) =>
        new[] { v.Numero, v.Huesped, v.Reserva, v.Total, v.Prevista, v.Pendiente, v.TotalOrden.ToString(Formatos.Cultura), v.PrevistaOrden.ToString(Formatos.Cultura) }
            .Any(x => x is not null && Formatos.Cultura.CompareInfo.IndexOf(x, t, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0);

    // ---------- reparto ----------
    private VentaPlataforma? VentaDe(int idFactura) => _plataforma?.Datos.Ventas.FirstOrDefault(v => v.IdFactura == idFactura);

    private void MontarLineas()
    {
        if (!DetalleComision) { Lineas = []; return; }
        var c = _comision!;
        if (Editable(c))
            Lineas = c.Borrador?.Lineas.Select(l => new LineaRepartoVM(this, VentaDe(l.IdFactura), l.IdFactura, l.Importe, l)).ToList() ?? [];
        else
            Lineas = _plataforma!.Datos.Repartos.Where(r => r.IdRegistro == c.Datos.IdRegistro)
                .Select(r => new LineaRepartoVM(this, VentaDe(r.IdFactura), r.IdFactura, r.Importe, null)).ToList();
    }

    private BorradorCruce BorradorDe(FilaComisionVM c)
    {
        if (c.Borrador is { } b) return b;
        b = _borradores[c.Datos.IdRegistro] = new BorradorCruce(ConfianzaCruce.SinCruce, "Cruce a mano", []);
        return b;
    }

    /// <summary>El operador cambió un importe del reparto: el cruce pasa a ser «a mano» (sale de «Compensar las propuestas»).</summary>
    internal void LineaCambiada()
    {
        if (_comision?.Borrador is { } b) { b.AMano = true; b.Motivo = "Cruce cambiado a mano"; }
        _comision?.Refrescar();
        Avisar(nameof(NotaResto), nameof(RestoExcede), nameof(AsientoPrevisto), nameof(HayAsientoPrevisto), nameof(AsientoTotal), nameof(NotaDudosa), nameof(MotivoPropuesta),
            nameof(DetalleEstado), nameof(DetalleEstadoClave), nameof(TextoCompensarPropuestas));
        foreach (var l in _lineas) l.AvisarImporte();
        AvisarCuadre();
        CommandManager.InvalidateRequerySuggested();
    }

    internal void QuitarLinea(LineaRepartoVM linea)
    {
        if (_comision is not { Borrador: { } b } c) return;
        b.Lineas.RemoveAll(l => l.IdFactura == linea.IdFactura);
        b.AMano = true;
        b.Motivo = "Cruce cambiado a mano";
        c.Refrescar();
        Parejas();
        FiltrarVentas();
        AvisarDetalle();
    }

    private bool PuedeAnadir(out string motivo)
    {
        motivo = _comision is null ? "Elige antes una factura de comisión en la lista de la izquierda"
            : !Editable(_comision) ? "La factura de comisión elegida ya está compensada o no se puede compensar"
            : _venta is null ? "Elige la factura de venta"
            : _comision.Borrador?.Lineas.Any(l => l.IdFactura == _venta.Datos.IdFactura) == true ? "Esa factura de venta ya está en el cruce"
            : "";
        return motivo.Length == 0;
    }

    public string TextoAnadirAlCruce => _comision is { } c ? $"Añadir al cruce de {c.Numero}" : "Añadir al cruce de la factura de comisión elegida";

    private void AnadirAlCruce()
    {
        if (!PuedeAnadir(out var motivo)) { _modulo.Avisar(motivo); return; }
        var c = _comision!;
        var v = _venta!.Datos;
        var b = BorradorDe(c);
        var resto = c.Datos.Importe - b.Repartido;
        var disponible = v.Prevista - v.Compensado;
        var importe = Math.Max(0.01m, Math.Min(resto > 0m ? resto : disponible, v.Pendiente > 0m ? v.Pendiente : disponible));
        b.Lineas.Add(new LineaBorrador(v.IdFactura, Math.Round(importe, 2), "Añadida a mano"));
        b.AMano = true;
        b.Motivo = "Cruce cambiado a mano";
        // El detalle vuelve a la comisión, para ver el reparto con la factura añadida.
        _detalleVenta = false;
        var fila = _todasComisiones.First(x => x.Datos.IdRegistro == c.Datos.IdRegistro);
        _comision = fila;
        fila.Refrescar();
        Parejas();
        FiltrarVentas();
        FiltrarComisiones();
        Avisar(nameof(Comision));
        AvisarDetalle();
    }

    private static bool PuedeCompensar(FilaComisionVM? c) =>
        Editable(c) && c!.Borrador is { Lineas.Count: > 0 } b && b.Lineas.All(l => l.Importe != 0m)
        && Math.Abs(b.Repartido) <= Math.Abs(c.Datos.Importe) && Math.Sign(b.Repartido) == Math.Sign(c.Datos.Importe);

    private IReadOnlyList<FilaComisionVM> Seguras() => _todasComisiones.Where(c => Editable(c) && c.Borrador is { Segura: true }).ToList();

    // ---------- grabar ----------
    private Actor Operador => _modulo.Servicios.Operador ?? new Actor(Environment.UserName);

    private async Task CompensarAsync()
    {
        if (_comision is not { Borrador: { } b } c || !PuedeCompensar(c)) return;
        await GrabarAsync(async () =>
        {
            var r = await _accesos.Servicio.CompensarAsync(c.Datos.IdRegistro, b.Lineas.Select(l => new LineaCruce(l.IdFactura, l.Importe)).ToList(), Operador);
            if (r.EsCorrecto) { _borradores.Remove(c.Datos.IdRegistro); _modulo.Avisar(r.Valor); }
            else _modulo.Dialogos.MostrarErrores($"No he podido compensar la factura {c.Numero}", r.Errores);
        }, "No he podido compensar la factura " + c.Numero);
    }

    private async Task DeshacerAsync()
    {
        if (_comision is not { Datos.IdAsientoCompensacion: { } asiento } c) return;
        var opcion = _modulo.Dialogos.Preguntar("Deshacer la compensación",
            $"Se borra el asiento de compensación {asiento} de la factura {c.Numero}" + (c.Datos.Antigua ? "" : " y su reparto entre las facturas de venta") +
            ". Si el asiento es de un trimestre cerrado, no se borra: se anula con un contra-asiento en el trimestre activo. La comisión vuelve a quedar por compensar, con su propuesta.",
            null, new OpcionMensaje("Deshacer la compensación", "Borra (o anula) el asiento de compensación", Principal: true), new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (opcion != 0) return;
        await GrabarAsync(async () =>
        {
            var r = await _accesos.Servicio.DeshacerAsync(c.Datos.IdRegistro, Operador);
            if (r.EsCorrecto) _modulo.Avisar(r.Valor);
            else _modulo.Dialogos.MostrarErrores($"No he podido deshacer la compensación de {c.Numero}", r.Errores);
        }, "No he podido deshacer la compensación de " + c.Numero);
    }

    private async Task CompensarPropuestasAsync()
    {
        var seguras = Seguras();
        if (seguras.Count == 0) return;
        var total = seguras.Sum(c => c.Borrador!.Repartido);
        var antiguas = seguras.Count(c => c.Datos.Antigua);
        var opcion = _modulo.Dialogos.Preguntar("Compensar las propuestas",
            $"Se graba el asiento de compensación de {Formatos.Plural(seguras.Count, "factura de comisión", "facturas de comisión")} de {_plataforma?.Nombre} por {Formatos.Importe(total)}, " +
            "una por asiento, con el reparto propuesto. Las dudosas, las cambiadas a mano y las que no tienen cruce se quedan para revisarlas." +
            (antiguas > 0 ? $" {Formatos.Plural(antiguas, "es una compensación antigua: su asiento se sustituye", "son compensaciones antiguas: sus asientos se sustituyen")} por el nuevo." : ""),
            null, new OpcionMensaje($"Compensar {Formatos.Recuento(seguras.Count)}", "Graba los asientos de compensación", Principal: true), new OpcionMensaje("Cancelar", "No graba nada", Cancelar: true));
        if (opcion != 0) return;
        await GrabarAsync(async () =>
        {
            var r = await _accesos.Servicio.CompensarVariasAsync(seguras.Select(c => new PropuestaCruce(c.Datos.IdRegistro, ConfianzaCruce.Segura, c.Borrador!.Motivo,
                c.Borrador.Lineas.Select(l => new LineaCruce(l.IdFactura, l.Importe)).ToList())).ToList(), Operador);
            foreach (var c in seguras) _borradores.Remove(c.Datos.IdRegistro);
            if (r.Problemas.Count == 0) _modulo.Avisar(r.Texto + " Las dudosas siguen pendientes.");
            else _modulo.Dialogos.MostrarErrores("Compensar las propuestas", r.Problemas.Select(p => new Nucleo.Resultados.Error("Comisiones.CompensarVarias", p)).ToList(), r.Texto);
        }, "No he podido compensar las propuestas");
    }

    /// <summary>Hace el cambio y vuelve a leer la plataforma, conservando los borradores de las demás comisiones.</summary>
    private async Task GrabarAsync(Func<Task> trabajo, string titulo)
    {
        Ocupado = true;
        try { await trabajo(); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores(titulo, [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Comisiones.GrabarFallo", titulo + ": no se ha cambiado nada.",
                "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await RecargarPlataformaAsync();
    }

    private async Task RecargarPlataformaAsync()
    {
        if (_plataforma is not { } p) return;
        try
        {
            Ocupado = true;
            if (await _accesos.Servicio.LeerAsync(_modulo.Servicios.Trabajo, p.IdProveedor) is { } d)
            {
                p.Datos = d;
                CompletarBorradores(d, rehacer: false);
                RecontarPlataforma(p);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { }
        finally { Ocupado = false; }
        MontarFilas();
    }

    /// <summary>«Proponer cruces»: vuelve a calcular la propuesta de todas las comisiones por compensar (se pierden los cambios a mano).</summary>
    private void Proponer()
    {
        var aMano = _borradores.Values.Count(b => b.AMano);
        if (aMano > 0 && _modulo.Dialogos.Preguntar("Proponer cruces",
                $"Hay {Formatos.Plural(aMano, "cruce cambiado", "cruces cambiados")} a mano sin compensar: se sustituyen por la propuesta.", null,
                new OpcionMensaje("Proponer de nuevo", "Vuelve a calcular todas las propuestas", Principal: true), new OpcionMensaje("Cancelar", "Deja los cruces como están", Cancelar: true)) != 0)
            return;
        foreach (var p in _plataformas) CompletarBorradores(p.Datos, rehacer: true);
        var n = _plataformas.Sum(p => p.Datos.Comisiones.Count(c => Editable(c) && _borradores.TryGetValue(c.IdRegistro, out var b) && b.Lineas.Count > 0));
        MontarFilas();
        _modulo.Avisar($"He vuelto a buscar cruces: {Formatos.Plural(n, "comisión con propuesta", "comisiones con propuesta")} ({Formatos.Plural(_plataformas.Sum(p => p.Datos.Comisiones.Count(c => Editable(c) && _borradores.GetValueOrDefault(c.IdRegistro) is { Segura: true })), "segura", "seguras")}). No he grabado nada.");
    }

    private void Ver(Func<int, Task>? ver, int? id)
    {
        if (ver is not null && id is { } i) _ = ver(i);
    }

    private async Task VerLineasAsync()
    {
        if (_venta is not { } v || _accesos.VerLineas is not { } ver) return;
        try { await ver(v.Datos.LineasN43); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido abrir Líneas N43", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Comisiones.AbrirLineasFallo",
                "No he podido abrir Líneas N43 con el cobro de la factura.", "Ha fallado algo inesperado.", "Ábrelo desde Bancos › Líneas N43.")]);
        }
    }

    // ---------- Excel ----------
    private async Task ExportarAsync()
    {
        var ruta = ExportacionTablas.RutaNueva("Compensar comisiones", DateTime.Now);
        var plataformas = _plataformas.Select(p => p.Datos).ToList();
        var borradores = _borradores.ToDictionary(k => k.Key, v => (v.Value.Segura, v.Value.AMano, v.Value.Confianza, v.Value.Motivo, Lineas: v.Value.Lineas.Select(l => (l.IdFactura, l.Importe)).ToList()));
        try
        {
            Ocupado = true;
            await Task.Run(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
                using var libro = new XLWorkbook();
                var titulo = $"Compensar comisiones · {_modulo.Servicios.RazonSocial} · {_modulo.Servicios.Trabajo.Ejercicio} · {DateTime.Now:dd/MM/yyyy HH:mm}";
                Hoja(libro, "Comisiones", titulo, ["Plataforma", "Fecha", "Nº factura", "Cuenta", "Importe", "Compensado", "Sin compensar", "Estado", "Asiento"],
                    plataformas.SelectMany(p => p.Comisiones.Select(c => new object?[]
                    {
                        p.Plataforma.Nombre, c.Fecha, c.Numero, c.Cuenta410, c.Importe, c.Antigua ? c.Importe : c.Compensado, c.Antigua ? 0m : c.SinCompensar,
                        new FilaComisionVM(c, null).EstadoTexto is var e && e == "Sin cruce" && borradores.TryGetValue(c.IdRegistro, out var b) && b.Lineas.Count > 0
                            ? b.AMano ? "Cruce a mano" : b.Confianza == ConfianzaCruce.Segura ? "Propuesta" : "Dudosa" : e,
                        c.IdAsientoCompensacion,
                    })));
                Hoja(libro, "Facturas de venta", titulo, ["Plataforma", "Periodo", "Fecha de emisión", "Nº factura", "Huésped", "Reservas", "Entrada", "Salida", "Total", "Cobrado", "Comisión prevista", "Comisión compensada", "Pendiente", "Estado"],
                    plataformas.SelectMany(p => p.Ventas.Select(v => new object?[]
                    {
                        p.Plataforma.Nombre, FilaVentaVM.TextoPeriodo(v), v.Fecha, v.Numero, v.Nombre, v.Reservas, v.Entrada, v.Salida, v.Total, v.Cobrado, v.Prevista, v.Compensado, v.Pendiente, FilaVentaVM.Texto(v.Estado),
                    })));
                Hoja(libro, "Cruces", titulo, ["Plataforma", "Factura de comisión", "Fecha", "Factura de venta", "Importe", "Situación", "Motivo"],
                    plataformas.SelectMany(p =>
                    {
                        string Num(int id) => p.Ventas.FirstOrDefault(v => v.IdFactura == id)?.Numero ?? id.ToString(Formatos.Cultura);
                        var hechos = p.Repartos.Select(r => (Comision: p.Comisiones.FirstOrDefault(c => c.IdRegistro == r.IdRegistro), r.IdFactura, r.Importe, Situacion: "Compensado", Motivo: ""));
                        var propuestos = p.Comisiones.Where(Editable).Where(c => borradores.ContainsKey(c.IdRegistro)).SelectMany(c =>
                        {
                            var b = borradores[c.IdRegistro];
                            var s = b.AMano ? "Cruce a mano" : b.Confianza == ConfianzaCruce.Segura ? "Propuesta segura" : "Propuesta dudosa";
                            return b.Lineas.Select(l => (Comision: (ComisionPlataforma?)c, l.IdFactura, l.Importe, Situacion: s, b.Motivo));
                        });
                        return hechos.Concat(propuestos).Select(x => new object?[] { p.Plataforma.Nombre, x.Comision?.Numero, x.Comision?.Fecha, Num(x.IdFactura), x.Importe, x.Situacion, x.Motivo });
                    }));
                libro.SaveAs(ruta);
            });
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido generar el fichero", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Comisiones.Exportar",
                "No he podido exportar la compensación de comisiones a Excel.", "No se ha podido escribir el fichero " + ruta + ".",
                "Cierra el libro si está abierto en Excel, comprueba que la carpeta existe y se puede escribir en ella, y vuelve a exportar.")]);
            return;
        }
        finally { Ocupado = false; }
        _modulo.Avisar($"Exportado a {Path.GetFileName(ruta)}: comisiones, facturas de venta y cruces de todas las plataformas.");
        _modulo.Dialogos.Abrir(ruta);
    }

    private static void Hoja(XLWorkbook libro, string nombre, string titulo, IReadOnlyList<string> columnas, IEnumerable<object?[]> filas)
    {
        var ws = libro.Worksheets.Add(nombre);
        ws.Cell(1, 1).Value = titulo;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 13;
        const int cab = 3;
        for (var c = 0; c < columnas.Count; c++)
        {
            var celda = ws.Cell(cab, c + 1);
            celda.Value = columnas[c];
            celda.Style.Font.Bold = true;
            celda.Style.Fill.BackgroundColor = XLColor.FromHtml("#FBFAF7");
            celda.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }
        var f = cab;
        foreach (var fila in filas)
        {
            f++;
            for (var c = 0; c < fila.Length; c++)
            {
                var celda = ws.Cell(f, c + 1);
                switch (fila[c])
                {
                    case null: break;
                    case decimal d: celda.Value = d; celda.Style.NumberFormat.Format = ExportadorExcel.FormatoImporte; break;
                    case DateTime t: celda.Value = t; celda.Style.NumberFormat.Format = ExportadorExcel.FormatoFecha; break;
                    case int i: celda.Value = i; break;
                    default: celda.Value = fila[c]!.ToString(); break;
                }
            }
        }
        if (f > cab) ws.Range(cab, 1, f, columnas.Count).SetAutoFilter();
        ws.SheetView.FreezeRows(cab);
        ws.Columns(1, columnas.Count).AdjustToContents(cab, Math.Min(f, cab + 500), 8, 60);
    }
}
