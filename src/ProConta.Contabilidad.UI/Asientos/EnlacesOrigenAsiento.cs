using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.ListaAsientos;

namespace ProConta.Contabilidad.UI.Asientos;

/// <summary>Las opciones de origen de un asiento, en el orden del menú.</summary>
public enum TipoOpcionOrigen
{
    /// <summary>«Ver la factura de venta/compra»: abre su PDF.</summary>
    VerFactura,
    /// <summary>«Ir a la factura de venta/compra»: abre su pantalla con la factura elegida.</summary>
    IrFactura,
    /// <summary>«Ir a la línea N43»: abre Líneas N43 con el movimiento.</summary>
    IrLineaN43,
    /// <summary>«Ir a la importación de nóminas».</summary>
    IrNominas,
    /// <summary>«Ir al proceso: …»: abre la pantalla del proceso que grabó el asiento.</summary>
    IrProceso,
}

/// <summary>Una opción de origen: su texto, qué hace y, si no se puede, por qué.</summary>
public sealed record OpcionOrigen(TipoOpcionOrigen Tipo, string Texto, string Ayuda, string? PorQueNo, Func<Task> Hacer)
{
    public bool Habilitada => PorQueNo is null;
}

/// <summary>
/// Opciones de origen de un asiento (contabilidad/pantalla-de-asientos 2026-12-04 10:57), comunes a la pantalla Asientos, el Diario,
/// el Mayor (también el de la ficha del tercero) y la ventana «Ver asiento». Solo se ofrecen las del tipo del asiento: ventas,
/// «Ver la factura de venta» e «Ir a la factura de venta»; compras, las de la factura de compra; bancos, «Ir a la línea N43»;
/// nóminas, «Ir a la importación de nóminas»; procesos, «Ir al proceso»; lo de ContaSol, lo que tenga enlazado; un manual, ninguna.
/// Guarda qué asientos tienen factura, línea o lote para montar el menú sin consultar fila a fila (se vuelve a leer con cada carga de
/// la pantalla) y, al pulsar, vuelve a leer los documentos del asiento. Lo que abre cada opción lo conecta la aplicación.
/// </summary>
public sealed class EnlacesOrigenAsiento(IDocumentosOrigenAsiento documentos, Action<string> avisar)
{
    private IReadOnlyDictionary<int, DocumentosAsiento> _mapa = new Dictionary<int, DocumentosAsiento>();

    /// <summary>Abre el PDF de una factura de venta (IdFactura).</summary>
    public Func<int, Task>? VerFacturaVenta { get; set; }
    /// <summary>Abre el PDF de una factura de compra (IdRegistro).</summary>
    public Func<int, Task>? VerFacturaCompra { get; set; }
    /// <summary>Abre Facturación con la factura de venta elegida (IdFactura).</summary>
    public Action<int>? IrFacturaVenta { get; set; }
    /// <summary>Abre Compras › Facturas recibidas con la factura elegida (IdRegistro).</summary>
    public Action<int>? IrFacturaCompra { get; set; }
    /// <summary>Abre Líneas N43 con estas líneas a la vista (IdLineaExtractoBancario).</summary>
    public Action<IReadOnlyList<int>>? VerLineasN43 { get; set; }
    /// <summary>Abre la importación de nóminas del lote del asiento.</summary>
    public Action<IdentidadLote>? IrNominas { get; set; }
    /// <summary>Abre la pantalla del proceso que grabó el asiento.</summary>
    public Action<IdentidadLote>? IrProceso { get; set; }
    /// <summary>Por qué no se abre el proceso de un lote (null: se puede).</summary>
    public Func<IdentidadLote, string?>? PorQueNoProceso { get; set; }

    /// <summary>Vuelve a leer qué asientos tienen factura, línea N43 o lote. Un fallo deja el mapa anterior: las opciones siguen funcionando al pulsar.</summary>
    public async Task ActualizarAsync()
    {
        try { _mapa = await documentos.TodosAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { avisar(FallosLectura.Leer(ex, "leer el origen de los asientos (las opciones «Ver la factura», «Ir a la línea N43» o «Ir al proceso» pueden salir desactivadas sin motivo)")); }
    }

    public DocumentosAsiento De(int idAsiento) => _mapa.TryGetValue(idAsiento, out var d) ? d : DocumentosAsiento.Ninguno;

    /// <summary>Opciones de origen del asiento con lo leído en la última carga.</summary>
    public IReadOnlyList<OpcionOrigen> Opciones(int idAsiento) => Opciones(idAsiento, De(idAsiento));

    /// <summary>Opciones de origen con los documentos leídos en el momento (la ventana «Ver asiento» se abre desde pantallas que no cargan el mapa).</summary>
    public async Task<IReadOnlyList<OpcionOrigen>> OpcionesAsync(int idAsiento) => Opciones(idAsiento, await LeerAsync(idAsiento) ?? De(idAsiento));

    /// <summary>Botones de la ventana «Ver asiento»: las opciones de origen del asiento.</summary>
    public async Task<IReadOnlyList<Mayor.BotonVisorAsiento>> BotonesAsync(int idAsiento) =>
        (await OpcionesAsync(idAsiento)).Select(o => new Mayor.BotonVisorAsiento(o.Texto, o.Ayuda, o.PorQueNo, () => _ = o.Hacer())).ToList();

    /// <summary>Tipo del asiento por su lote: el origen del Diario.</summary>
    public static string Origen(DocumentosAsiento d) => OrigenesDiario.De(d.Lote is not null, d.Lote?.MotorPropietario);

    private IReadOnlyList<OpcionOrigen> Opciones(int idAsiento, DocumentosAsiento d)
    {
        var origen = Origen(d);
        var opciones = new List<OpcionOrigen>();
        const string Actualiza = " (si lo acabas de contabilizar, actualiza la vista con F5)";

        // Facturas: las de su tipo y, en lo de ContaSol o un cobro, las que tenga enlazadas.
        var venta = origen == OrigenesDiario.Ventas || d.FacturasVenta.Count > 0;
        var compra = origen == OrigenesDiario.Compras || d.FacturasCompra.Count > 0;
        if (venta)
        {
            var n = d.FacturasVenta.Count;
            var sin = n == 0 ? "El asiento no está enlazado con ninguna factura de venta" + Actualiza : null;
            opciones.Add(new(TipoOpcionOrigen.VerFactura, n > 1 ? $"Ver las {n} facturas de venta" : "Ver la factura de venta",
                "Abre el PDF de la factura de venta que generó este asiento",
                VerFacturaVenta is null ? "No disponible aquí" : sin, () => VerFacturaAsync(idAsiento, venta: true)));
            opciones.Add(new(TipoOpcionOrigen.IrFactura, "Ir a la factura de venta",
                "Abre Facturación con la factura de este asiento elegida",
                IrFacturaVenta is null ? "No disponible aquí" : sin, () => IrFacturaAsync(idAsiento, venta: true)));
        }
        if (compra)
        {
            var n = d.FacturasCompra.Count;
            var sin = n == 0 ? "El asiento no está enlazado con ninguna factura de compra" + Actualiza : null;
            opciones.Add(new(TipoOpcionOrigen.VerFactura, n > 1 ? $"Ver las {n} facturas de compra" : "Ver la factura de compra",
                "Abre el PDF de la factura de compra que generó este asiento",
                VerFacturaCompra is null ? "No disponible aquí" : sin, () => VerFacturaAsync(idAsiento, venta: false)));
            opciones.Add(new(TipoOpcionOrigen.IrFactura, "Ir a la factura de compra",
                "Abre Compras › Facturas de compra con la factura de este asiento elegida",
                IrFacturaCompra is null ? "No disponible aquí" : sin, () => IrFacturaAsync(idAsiento, venta: false)));
        }
        if (origen == OrigenesDiario.Bancos || d.TieneLineaN43)
        {
            var n = d.LineasN43.Count;
            opciones.Add(new(TipoOpcionOrigen.IrLineaN43, n > 1 ? $"Ir a las {n} líneas N43" : "Ir a la línea N43",
                "Abre Líneas N43 con el movimiento bancario que contabiliza este asiento",
                VerLineasN43 is null ? "No disponible aquí" : n == 0 ? "El asiento no contabiliza ningún movimiento bancario" + Actualiza : null,
                () => VerLineaN43Async(idAsiento)));
        }
        if (origen == OrigenesDiario.Nominas && d.Lote is { } nominas)
            opciones.Add(new(TipoOpcionOrigen.IrNominas, "Ir a la importación de nóminas", "Abre Nóminas con la importación que generó este asiento",
                IrNominas is null ? "No disponible aquí" : null, () => { IrNominas?.Invoke(nominas); return Task.CompletedTask; }));
        if (origen == OrigenesDiario.Procesos && d.Lote is { } lote)
            opciones.Add(new(TipoOpcionOrigen.IrProceso, $"Ir al proceso: {CalculadoraAsientos.NombreProceso(lote.MotorPropietario, lote.CodigoProceso)}",
                "Abre la pantalla del proceso que grabó este asiento",
                IrProceso is null ? "No disponible aquí" : PorQueNoProceso?.Invoke(lote), () => { IrProceso?.Invoke(lote); return Task.CompletedTask; }));
        return opciones;
    }

    /// <summary>Abre el PDF de las facturas del asiento, leídas en el momento.</summary>
    public async Task VerFacturaAsync(int idAsiento, bool venta)
    {
        var ids = await FacturasAsync(idAsiento, venta);
        foreach (var id in ids)
            if ((venta ? VerFacturaVenta : VerFacturaCompra) is { } ver) await ver(id);
    }

    /// <summary>Abre la pantalla de la (primera) factura del asiento, leída en el momento.</summary>
    public async Task IrFacturaAsync(int idAsiento, bool venta)
    {
        var ids = await FacturasAsync(idAsiento, venta);
        if (ids.Count > 0) (venta ? IrFacturaVenta : IrFacturaCompra)?.Invoke(ids[0]);
    }

    private async Task<IReadOnlyList<int>> FacturasAsync(int idAsiento, bool venta)
    {
        var d = await LeerAsync(idAsiento);
        if (d is null) return [];
        var ids = venta ? d.FacturasVenta : d.FacturasCompra;
        if (ids.Count == 0)
            avisar($"El asiento {idAsiento} ya no está enlazado con ninguna factura de {(venta ? "venta" : "compra")}: puede que se haya regenerado. Actualiza la vista con F5.");
        return ids;
    }

    /// <summary>Abre Líneas N43 con la línea (o líneas) del asiento, leída en el momento.</summary>
    public async Task VerLineaN43Async(int idAsiento)
    {
        var d = await LeerAsync(idAsiento);
        if (d is null) return;
        if (!d.TieneLineaN43)
        {
            avisar($"El asiento {idAsiento} ya no contabiliza ningún movimiento bancario: puede que se haya deshecho. Actualiza la vista con F5.");
            return;
        }
        VerLineasN43?.Invoke(d.LineasN43);
    }

    private async Task<DocumentosAsiento?> LeerAsync(int idAsiento)
    {
        try { return await documentos.DeAsync(idAsiento); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisar(FallosLectura.Leer(ex, $"leer el origen del asiento {idAsiento}", "otra vez la opción en un momento"));
            return null;
        }
    }
}
