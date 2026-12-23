using System.Windows.Input;
using ProConta.Activos.Financieros;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;

namespace ProConta.Activos.UI;

/// <summary>Una compra o venta del apartado Operaciones; el doble clic cambia su importe (si no está conciliada con el banco).</summary>
/// <param name="Coste">Importe: coste del lote en una compra, importe cobrado en una venta.</param>
/// <param name="Resultado">Venta: importe menos el coste medio de lo vendido; vacío en las compras.</param>
/// <param name="Banco">«Conciliada» o «Sin conciliar» con su movimiento bancario.</param>
public sealed record FilaOperacionVM(OperacionDeInversion Operacion, string Fecha, string Tipo, string Participaciones, string Precio, string Cambio, string PrecioEur,
    string Coste, string Notas, ICommand? AbrirCommand, string Resultado = "", string Banco = "") : IFilaAbrible
{
    public string Ayuda => Operacion.Conciliada
        ? $"Conciliada con el banco: su importe es el del movimiento. Para cambiarlo, deshaz el asiento de la línea en Líneas N43." + (Operacion.EsCompra ? " La fecha sí se corrige con el menú contextual." : "")
        : "Doble clic o menú contextual: cambiar el importe total con el que confirma el bróker" + (Operacion.EsCompra ? "; en el menú contextual, también la fecha" : "") +
          (Operacion.EsVenta && Operacion.CosteVendido is decimal c ? $". Coste medio de lo vendido: {Formatos.Importe(c)}" : "");
}

/// <summary>
/// Apartado «Operaciones» de la ficha de un activo financiero (activos/activos-financieros 2026-11-23 20:32): el instrumento (ISIN, símbolos, bolsa y
/// moneda) y sus compras con el precio que dio el proveedor y el coste del lote, que se cambia con el importe que confirma el bróker. «Nueva compra…»
/// en la cabecera del apartado.
/// </summary>
public sealed partial class FichaActivoVM
{
    private InversionDeActivo? _inversion;
    private bool _operacionesLeidas;
    private FilaOperacionVM? _operacionElegida;
    private ICommand? _cambiarCosteCommand, _cambiarFechaCommand, _nuevaCompraCommand, _venderCommand;

    /// <summary>Si el activo es de tipo «Inversión financiera»: tiene el apartado Operaciones y no se amortiza.</summary>
    public bool EsFinanciero => TiposActivoPgc.EsInversion(_ficha?.Datos.CodigoTipo ?? "");

    public IReadOnlyList<FilaOperacionVM> FilasOperaciones { get; private set; } = [];

    /// <summary>Todo en euros: sin las columnas Cambio y Precio real, que repetirían el precio.</summary>
    public bool OperacionesEnEuros => _inversion is null || (_inversion.Instrumento.Moneda.Equals("EUR", StringComparison.OrdinalIgnoreCase)
        && _inversion.Operaciones.All(o => o.Moneda.Equals("EUR", StringComparison.OrdinalIgnoreCase)));
    public string TextoInstrumento { get; private set; } = "";
    public string TotalOperaciones { get; private set; } = "";

    public FilaOperacionVM? OperacionElegida { get => _operacionElegida; set { _operacionElegida = value; Avisar(nameof(OperacionElegida)); CommandManager.InvalidateRequerySuggested(); } }

    public ICommand CambiarCosteCommand => _cambiarCosteCommand ??= new ComandoDelegado(() => { if (_operacionElegida is { } f) _ = CambiarCosteAsync(f.Operacion); },
        () => !_ocupado && _operacionElegida is { Operacion.Conciliada: false });

    public ICommand CambiarFechaCommand => _cambiarFechaCommand ??= new ComandoDelegado(() => { if (_operacionElegida is { } f) _ = CambiarFechaAsync(f.Operacion); },
        () => !_ocupado && _operacionElegida is { Operacion.EsCompra: true });

    public ICommand NuevaCompraCommand => _nuevaCompraCommand ??= new ComandoDelegado(() => _ = _modulo.NuevaCompraAsync(IdActivo, Codigo),
        () => !_ocupado && EsFinanciero && _ficha is { DeBaja: false });

    public ICommand VenderCommand => _venderCommand ??= new ComandoDelegado(() => _ = _modulo.VenderAsync(IdActivo, Codigo),
        () => !_ocupado && EsFinanciero && _ficha is { DeBaja: false } && _inversion is not { Participaciones: <= 0m });

    private async Task CargarOperacionesAsync()
    {
        Ocupado = true;
        try { _inversion = await _modulo.Contexto.Servicio.InversionAsync(IdActivo); }
        finally { Ocupado = false; }
        _operacionesLeidas = true;
        if (_inversion is not { } inv)
        {
            FilasOperaciones = [];
            TextoInstrumento = "Este activo es de tipo «Inversión financiera» pero no tiene instrumento: se dio de alta antes del alta por ISIN.";
            TotalOperaciones = "";
        }
        else
        {
            var i = inv.Instrumento;
            TextoInstrumento = $"{i.Nombre} · ISIN {i.Isin} · " + (i.TickerYahoo is { } t ? $"Yahoo: {t}" : "sin símbolo de Yahoo") +
                               (i.TickerEodhd is { } e ? $" · EODHD: {e}" : "") + (i.Bolsa is { } b ? $" · {b}" : "") + $" · cotiza en {i.Moneda}" +
                               (i.Origen == FuenteCotizacion.Manual ? " · datos escritos a mano" : "");
            FilasOperaciones = inv.Operaciones.Select(o => new FilaOperacionVM(o, Formatos.Fecha(o.Fecha), o.EsCompra ? "Compra" : "Venta",
                o.Participaciones.ToString("#,##0.######", Es), o.PrecioUnitario.ToString("#,##0.00####", Es) + (o.Moneda.Equals("EUR", StringComparison.OrdinalIgnoreCase) ? " €" : " " + o.Moneda),
                o.Moneda == "EUR" ? "" : o.UnidadesPorEuro.ToString("0.######", Es), o.PrecioEurEfectivo.ToString("#,##0.00####", Es) + " €", Formatos.Importe(o.ImporteTotalEur),
                o.Notas ?? "", o.Conciliada ? null : new ComandoDelegado(() => _ = CambiarCosteAsync(o)),
                o.Resultado is decimal r ? Formatos.Importe(r) : "", o.Conciliada ? "Conciliada" : "Sin conciliar")).ToList();
            var resultado = inv.Operaciones.Where(o => o.Resultado is not null).Sum(o => o.Resultado!.Value);
            TotalOperaciones = $"{Formatos.Plural(inv.Operaciones.Count, "operación", "operaciones")} · {inv.Participaciones.ToString("#,##0.######", Es)} participaciones · " +
                               $"coste {Formatos.Importe(inv.Coste)}" + (inv.Operaciones.Any(o => o.EsVenta) ? $" · resultado de las ventas {Formatos.Importe(resultado)}" : "");
        }
        Avisar(nameof(FilasOperaciones), nameof(TextoInstrumento), nameof(TotalOperaciones), nameof(OperacionesEnEuros));
    }

    /// <summary>Pide el importe total (el que confirma el bróker) de la compra o la venta y lo guarda; el coste del activo se recalcula.</summary>
    private async Task CambiarCosteAsync(OperacionDeInversion o)
    {
        var importe = _modulo.Dialogos.PedirImporte(o.EsCompra ? $"Coste del lote del {Formatos.Fecha(o.Fecha)}" : $"Importe de la venta del {Formatos.Fecha(o.Fecha)}",
            $"Escribe el importe total en euros que te ha confirmado el bróker por las {o.Participaciones.ToString("#,##0.######", Es)} participaciones " +
            $"{(o.EsCompra ? "compradas" : "vendidas")} el {Formatos.Fecha(o.Fecha)} (con sus comisiones). Ahora es {Formatos.Importe(o.ImporteTotalEur)}.", o.ImporteTotalEur);
        if (importe is not decimal v || v == o.ImporteTotalEur) return;
        try
        {
            var r = await _modulo.Contexto.Servicio.CambiarCosteLoteAsync(_modulo.Contexto.Trabajo, o.IdOperacion, v);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No se ha cambiado el coste", r.Errores); return; }
            _modulo.Contexto.Avisar($"{(o.EsCompra ? "Coste del lote" : "Importe de la venta")} del {Formatos.Fecha(o.Fecha)}: {Formatos.Importe(v)}.");
            _modulo.Cambiado();
            await RecargarTrasCompraAsync();
        }
        catch (Exception ex) { _modulo.Dialogos.MostrarErrores("No se ha cambiado el coste", [FalloActivos.Explicar(ex, "Activos.CambiarCoste", "No he podido cambiar el importe de la operación; no se ha grabado nada.", "Vuelve a cambiarlo.")]); }
    }

    /// <summary>
    /// Corrige la fecha de una compra (activos/activos-financieros/fecha-compra-y-nombre-del-fondo): cambia la de la operación y la fecha de compra del
    /// activo, sin tocar asientos.
    /// </summary>
    private async Task CambiarFechaAsync(OperacionDeInversion o)
    {
        var fecha = _modulo.Dialogos.PedirFecha($"Fecha de la compra del {Formatos.Fecha(o.Fecha)}",
            $"Escribe la fecha en que se compraron las {o.Participaciones.ToString("#,##0.######", Es)} participaciones, tal como sale en el extracto del bróker. " +
            "La fecha de compra del activo es la de su primera compra y cambia con ella. No se toca ningún asiento ni el precio guardado" +
            (o.Conciliada ? "; el asiento del banco conserva la fecha de su movimiento." : "."), o.Fecha);
        if (fecha is not DateTime f || f.Date == o.Fecha.Date) return;
        try
        {
            var r = await _modulo.Contexto.Servicio.CambiarFechaCompraAsync(_modulo.Contexto.Trabajo, o.IdOperacion, f);
            if (!r.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No se ha cambiado la fecha", r.Errores); return; }
            _modulo.Contexto.Avisar($"Compra del {Formatos.Fecha(o.Fecha)} pasada al {Formatos.Fecha(f)}." + (r.Valor ? " El asiento del banco conserva su fecha." : ""));
            _modulo.Cambiado();
            await RecargarTrasCompraAsync();
        }
        catch (Exception ex) { _modulo.Dialogos.MostrarErrores("No se ha cambiado la fecha", [FalloActivos.Explicar(ex, "Activos.CambiarFecha", "No he podido cambiar la fecha de la compra; no se ha grabado nada.", "Vuelve a cambiarla.")]); }
    }

    /// <summary>Tras una compra o un cambio de coste: vuelve a leer la ficha (coste y fecha de compra) y las operaciones, sin tocar lo que se esté editando.</summary>
    internal async Task RecargarTrasCompraAsync()
    {
        if (TieneCambios) { _operacionesLeidas = false; if (_apartado == ApartadoFicha.Operaciones) await CargarOperacionesAsync(); return; }
        _cuenta = null; _operacionesLeidas = false;
        await CargarAsync();
    }
}
