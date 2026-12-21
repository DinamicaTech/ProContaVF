using System.Windows.Input;
using ProConta.Activos.Baja;
using ProConta.Contabilidad.Iva;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Activos.UI;

/// <summary>Una factura que se puede elegir en la baja (o «Sin factura»).</summary>
public sealed record OpcionFacturaBaja(FacturaVentaActivo? Factura)
{
    public string Texto => Factura?.Texto ?? "Sin factura de venta";
}

/// <summary>Una línea de la propuesta en el diálogo.</summary>
public sealed record FilaPropuestaBaja(string Asiento, string Cuenta, string Concepto, string Debe, string Haber);

/// <summary>
/// «Dar de baja o vender…» de un activo físico (activos 2026-12-02): fecha, factura de venta (si la hay), precio y su contrapartida y, si tiene
/// bienes de inversión en periodo, cómo afecta al IVA; la propuesta de los dos asientos se recalcula con cada cambio y solo se graba si cuadra
/// y no tiene errores.
/// </summary>
public sealed class BajaActivoVM : ModeloVista
{
    private readonly ContextoActivos _ctx;
    private readonly DatosBajaActivo _datos;
    private string _fecha;
    private string _precio = "0,00";
    private string _contrapartida = "";
    private OpcionFacturaBaja _factura;
    private TipoTransmisionBienInversion? _iva;
    private PropuestaBaja _propuesta;
    private string _errores = "";
    private bool _ocupado;

    public BajaActivoVM(ContextoActivos ctx, DatosBajaActivo datos)
    {
        _ctx = ctx;
        _datos = datos;
        Facturas = [new OpcionFacturaBaja(null), .. datos.Facturas.Select(f => new OpcionFacturaBaja(f))];
        _factura = Facturas[0];
        var hoy = DateTime.Today;
        _fecha = Formatos.Fecha(hoy.Year == datos.Ejercicio ? hoy : new DateTime(datos.Ejercicio, 12, 31));
        _propuesta = Calcular();
        GrabarCommand = new ComandoDelegado(() => _ = GrabarAsync(), () => !_ocupado && _propuesta.Valida && LeerFecha() is not null);
        BuscarContrapartidaCommand = new ComandoDelegado(BuscarContrapartida, () => _ctx.ElegirSubcuenta is not null && !SoloFecha);
        // Con una sola factura del activo en el ejercicio, se propone (activos 2026-12-02, P1 a).
        if (datos.Facturas.Count(f => f.Fecha?.Year == datos.Ejercicio) == 1) Factura = Facturas.First(o => o.Factura?.Fecha?.Year == datos.Ejercicio);
        else { ProponerIva(); Recalcular(); }
    }

    public ICommand GrabarCommand { get; }
    public ICommand BuscarContrapartidaCommand { get; }

    public int IdActivo => _datos.IdActivo;
    public string Codigo => _datos.Codigo;
    public string Titulo => $"Dar de baja o vender {_datos.Codigo}";
    public string Cabecera => $"{_datos.Nombre} ({_datos.Codigo})";
    public bool SoloFecha => _datos.SoloFecha;
    public bool ConAsiento => !_datos.SoloFecha;
    public string Explicacion => _datos.SoloFecha
        ? "Este activo no tiene valor contable propio (es ajeno o es una cuenta corriente): la baja solo le pone la fecha y pasa a inactivo, sin asiento."
        : "Al grabar se contabilizan, en la fecha de la baja, la amortización que falte hasta ese día y la baja: la amortización acumulada, el activo y el terreno " +
          "quedan a cero, el precio va contra su contrapartida y la diferencia a pérdidas (671) o a beneficios (771). El activo pasa a inactivo.";

    public IReadOnlyList<OpcionFacturaBaja> Facturas { get; }
    public bool HayFacturas => _datos.Facturas.Count > 0;

    public string Fecha { get => _fecha; set { if (Fijar(ref _fecha, value)) Recalcular(); } }
    public string Precio { get => _precio; set { if (Fijar(ref _precio, value)) { if (_factura.Factura is null) ProponerIva(); Recalcular(); } } }
    public string Contrapartida { get => _contrapartida; set { if (Fijar(ref _contrapartida, value)) Recalcular(); } }

    public OpcionFacturaBaja Factura
    {
        get => _factura;
        set
        {
            if (!Fijar(ref _factura, value ?? Facturas[0])) return;
            if (_factura.Factura is { } f)
            {
                _precio = Formatos.Numero(f.Base);
                if (f.Cuenta is not null) _contrapartida = f.Cuenta;
                if (f.Fecha is DateTime fecha && fecha.Year == _datos.Ejercicio) _fecha = Formatos.Fecha(fecha);
                Avisar(nameof(Precio), nameof(Contrapartida), nameof(Fecha));
            }
            Avisar(nameof(AyudaContrapartida));
            ProponerIva();
            Recalcular();
        }
    }

    public string AyudaContrapartida => _factura.Factura is { } f
        ? $"La cuenta de la línea de la factura {f.Numero}: el asiento de baja la carga por el precio y así se queda a cero. Puedes cambiarla."
        : "Cuenta contra la que va el precio de venta sin IVA: el banco (572), el deudor por la venta (543) o la que uses. Con precio 0 no hace falta.";

    // ---------- IVA de los bienes de inversión ----------
    public bool HayBienes => _propuesta.BienesEnPeriodo.Count > 0;
    public string TextoBienes => !HayBienes ? ""
        : $"El activo tiene {(_propuesta.BienesEnPeriodo.Count == 1 ? "un bien" : $"{_propuesta.BienesEnPeriodo.Count} bienes")} en el libro de bienes de inversión dentro de su periodo de regularización " +
          $"({string.Join("; ", _propuesta.BienesEnPeriodo.Select(b => $"{b.Descripcion}, compra {Formatos.Fecha(b.FechaCompra)}, hasta {b.UltimoAno}"))}). Indica cómo afecta la baja a su IVA:";
    public bool VentaSujeta { get => _iva == TipoTransmisionBienInversion.VentaSujeta; set { if (value) FijarIva(TipoTransmisionBienInversion.VentaSujeta); } }
    public bool VentaExenta { get => _iva == TipoTransmisionBienInversion.VentaExenta; set { if (value) FijarIva(TipoTransmisionBienInversion.VentaExenta); } }
    public bool SinVenta { get => _iva == TipoTransmisionBienInversion.SinVenta; set { if (value) FijarIva(TipoTransmisionBienInversion.SinVenta); } }
    public TipoTransmisionBienInversion? Iva => _iva;

    private void FijarIva(TipoTransmisionBienInversion? tipo)
    {
        if (_iva == tipo) return;
        _iva = tipo;
        Avisar(nameof(VentaSujeta), nameof(VentaExenta), nameof(SinVenta));
        Recalcular();
    }

    private void ProponerIva()
    {
        var precio = Formatos.LeerImporte(_precio, out var p) ? p : 0m;
        _iva = CalculoBajaActivo.IvaPropuesto(_factura.Factura, precio);
        Avisar(nameof(VentaSujeta), nameof(VentaExenta), nameof(SinVenta));
    }

    // ---------- propuesta ----------
    public PropuestaBaja Propuesta => _propuesta;
    public IReadOnlyList<FilaPropuestaBaja> Lineas =>
        [.. _propuesta.Amortizacion.Select(l => Fila("Amortización", l)), .. _propuesta.Baja.Select(l => Fila("Baja", l))];
    public bool HayLineas => _propuesta.Amortizacion.Count + _propuesta.Baja.Count > 0;
    public string Resumen => SoloFecha ? "" :
        $"Valor en libros a la fecha: activo {Formatos.Importe(_propuesta.ValorActivo)}" + (_propuesta.ValorTerreno != 0m ? $" + terreno {Formatos.Importe(_propuesta.ValorTerreno)}" : "") +
        $" − amortización acumulada {Formatos.Importe(_propuesta.Acumulada)} = {Formatos.Importe(_propuesta.ValorNeto)}. " +
        (_propuesta.Resultado > 0m ? $"Beneficio: {Formatos.Importe(_propuesta.Resultado)}."
            : _propuesta.Resultado < 0m ? $"Pérdida: {Formatos.Importe(-_propuesta.Resultado)}." : "Sin beneficio ni pérdida.");
    public bool ResultadoNegativo => _propuesta.Resultado < 0m;
    public string Avisos => string.Join(Environment.NewLine, _propuesta.Avisos.Select(a => "· " + a));
    public bool HayAvisos => _propuesta.Avisos.Count > 0;
    public string Errores { get => _errores; private set { if (Fijar(ref _errores, value)) Avisar(nameof(HayErrores)); } }
    public bool HayErrores => _errores.Length > 0;
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    /// <summary>Lo lanza el VM cuando la baja se ha grabado: la ventana se cierra aceptando.</summary>
    public event EventHandler? Grabada;

    /// <summary>La entrada con que se grabó (para el enganche de los bienes de inversión).</summary>
    public EntradaBaja? Grabado { get; private set; }

    private static FilaPropuestaBaja Fila(string asiento, LineaBaja l) =>
        new(asiento, l.Cuenta, l.Concepto, l.Debe == 0m ? "" : Formatos.Numero(l.Debe), l.Haber == 0m ? "" : Formatos.Numero(l.Haber));

    private DateTime? LeerFecha() => FichaActivoVM.Fecha(_fecha);

    private EntradaBaja Entrada()
    {
        var precio = Formatos.LeerImporte(_precio, out var p) ? p : 0m;
        return new EntradaBaja(LeerFecha() ?? DateTime.MinValue, precio, _contrapartida, _factura.Factura?.IdFactura, _iva);
    }

    private PropuestaBaja Calcular() => CalculoBajaActivo.Proponer(_datos, Entrada());

    private void Recalcular()
    {
        var errores = new List<string>();
        if (LeerFecha() is null) errores.Add($"Escribe la fecha de baja como día/mes/año (por ejemplo 15/06/{_datos.Ejercicio}).");
        if (!SoloFecha && !Formatos.LeerImporte(_precio, out _)) errores.Add("Escribe el precio de venta sin IVA como un importe (por ejemplo 125.000,00), o 0 si no hay venta.");
        _propuesta = Calcular();
        if (errores.Count == 0) errores.AddRange(_propuesta.Errores);
        Errores = string.Join(Environment.NewLine, errores.Select(e => "· " + e));
        Avisar(nameof(Lineas), nameof(HayLineas), nameof(Resumen), nameof(ResultadoNegativo), nameof(Avisos), nameof(HayAvisos), nameof(HayBienes), nameof(TextoBienes));
        CommandManager.InvalidateRequerySuggested();
    }

    private void BuscarContrapartida()
    {
        if (_ctx.ElegirSubcuenta?.Invoke(_ctx.Trabajo, "5", "Cuenta contra la que va el precio de venta") is { } c) Contrapartida = c.Codigo;
    }

    public async Task GrabarAsync()
    {
        Recalcular();
        if (HayErrores) return;
        Ocupado = true;
        try
        {
            var entrada = Entrada();
            var r = await _ctx.Servicio.DarDeBajaAsync(_ctx.Trabajo, _datos.IdActivo, entrada, _propuesta, _ctx.Operador);
            if (!r.EsCorrecto) { Errores = string.Join(Environment.NewLine, r.Errores.Select(e => "· " + e.TextoOperador())); return; }
            Grabado = entrada;
            Grabada?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) { Errores = "· " + FalloActivos.Texto(ex, "No se ha grabado la baja; no se ha cambiado nada.", "Vuelve a pulsar «Grabar la baja»."); }
        finally { Ocupado = false; }
    }
}
