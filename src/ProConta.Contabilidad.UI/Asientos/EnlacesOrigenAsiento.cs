using ProConta.Contabilidad.Asientos;

namespace ProConta.Contabilidad.UI.Asientos;

/// <summary>
/// «Ver la factura» y «Ver la línea N43» de un asiento (contabilidad/asientos 2026-11-30), comunes al Diario, al Mayor (también el de
/// la ficha del tercero) y a la ventana «Ver asiento». Guarda qué asientos tienen factura o línea para activar las opciones del menú
/// sin consultar fila a fila (se vuelve a leer con cada carga de la pantalla) y, al pulsar, vuelve a leer los documentos del asiento.
/// Abrir el PDF de la factura y la pantalla Líneas N43 lo conecta la aplicación.
/// </summary>
public sealed class EnlacesOrigenAsiento(IDocumentosOrigenAsiento documentos, Action<string> avisar)
{
    private IReadOnlyDictionary<int, DocumentosAsiento> _mapa = new Dictionary<int, DocumentosAsiento>();

    /// <summary>Abre el PDF de una factura de venta (IdFactura).</summary>
    public Func<int, Task>? VerFacturaVenta { get; set; }
    /// <summary>Abre el PDF de una factura de compra (IdRegistro).</summary>
    public Func<int, Task>? VerFacturaCompra { get; set; }
    /// <summary>Abre Líneas N43 con estas líneas a la vista (IdLineaExtractoBancario).</summary>
    public Action<IReadOnlyList<int>>? VerLineasN43 { get; set; }

    /// <summary>Vuelve a leer qué asientos tienen factura o línea N43. Un fallo deja el mapa anterior: las opciones siguen funcionando al pulsar.</summary>
    public async Task ActualizarAsync()
    {
        try { _mapa = await documentos.TodosAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException) { avisar(FallosLectura.Leer(ex, "leer qué asientos tienen factura o línea N43 (las opciones «Ver la factura» y «Ver la línea N43» pueden salir desactivadas sin motivo)")); }
    }

    public DocumentosAsiento De(int idAsiento) => _mapa.TryGetValue(idAsiento, out var d) ? d : DocumentosAsiento.Ninguno;

    /// <summary>Por qué no se puede ver la factura del asiento (null: se puede).</summary>
    public string? PorQueNoFactura(int idAsiento) =>
        VerFacturaVenta is null && VerFacturaCompra is null ? "No disponible aquí"
        : De(idAsiento).TieneFactura ? null
        : "El asiento no viene de una factura de venta ni de compra (si la acabas de contabilizar, actualiza la vista con F5)";

    /// <summary>Por qué no se puede ver la línea N43 del asiento (null: se puede).</summary>
    public string? PorQueNoLineaN43(int idAsiento) =>
        VerLineasN43 is null ? "No disponible aquí"
        : De(idAsiento).TieneLineaN43 ? null
        : "El asiento no contabiliza ningún movimiento bancario (si lo acabas de contabilizar, actualiza la vista con F5)";

    /// <summary>Texto de la opción: «Ver la factura» o «Ver las 2 facturas».</summary>
    public string TextoFactura(int idAsiento)
    {
        var d = De(idAsiento);
        var n = d.FacturasVenta.Count + d.FacturasCompra.Count;
        return n > 1 ? $"Ver las {n} facturas" : "Ver la factura";
    }

    /// <summary>Texto de la opción: «Ver la línea N43» o «Ver las 2 líneas N43».</summary>
    public string TextoLineaN43(int idAsiento)
    {
        var n = De(idAsiento).LineasN43.Count;
        return n > 1 ? $"Ver las {n} líneas N43" : "Ver la línea N43";
    }

    /// <summary>Abre el PDF de la factura (o facturas) del asiento, leída en el momento.</summary>
    public async Task VerFacturaAsync(int idAsiento)
    {
        var d = await LeerAsync(idAsiento);
        if (d is null) return;
        if (!d.TieneFactura)
        {
            avisar($"El asiento {idAsiento} ya no está enlazado con ninguna factura: puede que se haya regenerado. Actualiza la vista con F5.");
            return;
        }
        foreach (var id in d.FacturasVenta) if (VerFacturaVenta is { } v) await v(id);
        foreach (var id in d.FacturasCompra) if (VerFacturaCompra is { } c) await c(id);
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

    /// <summary>
    /// Botones «Ver la factura» y «Ver la línea N43» de la ventana del asiento, con los documentos leídos en el momento (la ventana se
    /// abre desde pantallas que no cargan el mapa). Sin un tipo de documento, su botón sale desactivado con el motivo.
    /// </summary>
    public async Task<IReadOnlyList<Mayor.BotonVisorAsiento>> BotonesAsync(int idAsiento)
    {
        var d = await LeerAsync(idAsiento) ?? De(idAsiento);
        var facturas = d.FacturasVenta.Count + d.FacturasCompra.Count;
        var botones = new List<Mayor.BotonVisorAsiento>();
        if (VerFacturaVenta is not null || VerFacturaCompra is not null)
            botones.Add(new(facturas > 1 ? $"Ver las {facturas} facturas" : "Ver la factura",
                "Abre el PDF de la factura de venta o de compra que generó este asiento",
                d.TieneFactura ? null : "El asiento no viene de una factura de venta ni de compra",
                () => _ = VerFacturaAsync(idAsiento)));
        if (VerLineasN43 is not null)
            botones.Add(new(d.LineasN43.Count > 1 ? $"Ver las {d.LineasN43.Count} líneas N43" : "Ver la línea N43",
                "Abre Líneas N43 con el movimiento bancario que contabiliza este asiento",
                d.TieneLineaN43 ? null : "El asiento no contabiliza ningún movimiento bancario",
                () => _ = VerLineaN43Async(idAsiento)));
        return botones;
    }

    private async Task<DocumentosAsiento?> LeerAsync(int idAsiento)
    {
        try { return await documentos.DeAsync(idAsiento); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            avisar(FallosLectura.Leer(ex, $"leer la factura o la línea N43 del asiento {idAsiento}", "otra vez la opción en un momento"));
            return null;
        }
    }
}
