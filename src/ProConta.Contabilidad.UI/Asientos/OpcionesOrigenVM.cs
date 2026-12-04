using ProConta.Contabilidad.UI.Diario;

namespace ProConta.Contabilidad.UI.Asientos;

/// <summary>
/// Las opciones de origen de un menú enlazado (Diario y pantalla Asientos): un hueco por tipo de opción que se enseña solo si el
/// asiento elegido la tiene (contabilidad/pantalla-de-asientos 2026-12-04 10:57). Con varios asientos o uno manual no se enseña ninguna.
/// </summary>
public sealed class OpcionesOrigenVM
{
    private readonly Dictionary<TipoOpcionOrigen, OpcionOrigen> _actuales = [];

    public OpcionesOrigenVM()
    {
        VerFactura = Hueco(TipoOpcionOrigen.VerFactura, "Ver la factura", "Abre el PDF de la factura que generó este asiento");
        IrFactura = Hueco(TipoOpcionOrigen.IrFactura, "Ir a la factura", "Abre la pantalla de la factura con ella elegida");
        IrLineaN43 = Hueco(TipoOpcionOrigen.IrLineaN43, "Ir a la línea N43", "Abre Líneas N43 con el movimiento bancario que contabiliza este asiento");
        IrNominas = Hueco(TipoOpcionOrigen.IrNominas, "Ir a la importación de nóminas", "Abre Nóminas con la importación que generó este asiento");
        IrProceso = Hueco(TipoOpcionOrigen.IrProceso, "Ir al proceso", "Abre la pantalla del proceso que grabó este asiento");
        Poner(null, null);
    }

    public AccionDiarioVM VerFactura { get; }
    public AccionDiarioVM IrFactura { get; }
    public AccionDiarioVM IrLineaN43 { get; }
    public AccionDiarioVM IrNominas { get; }
    public AccionDiarioVM IrProceso { get; }

    /// <summary>Todos los huecos, en el orden del menú.</summary>
    public IEnumerable<AccionDiarioVM> Todas => [VerFactura, IrFactura, IrLineaN43, IrNominas, IrProceso];

    /// <summary>Si hay alguna opción a la vista (para el separador del menú).</summary>
    public bool HayAlguna => Todas.Any(a => a.Visible);

    /// <summary>Pone las opciones del asiento (null: ninguno, o varios elegidos).</summary>
    public void Poner(EnlacesOrigenAsiento? enlaces, int? idAsiento)
    {
        _actuales.Clear();
        if (enlaces is not null && idAsiento is int id)
            foreach (var o in enlaces.Opciones(id))
                _actuales.TryAdd(o.Tipo, o);
        foreach (var (tipo, accion) in new[] { (TipoOpcionOrigen.VerFactura, VerFactura), (TipoOpcionOrigen.IrFactura, IrFactura),
                     (TipoOpcionOrigen.IrLineaN43, IrLineaN43), (TipoOpcionOrigen.IrNominas, IrNominas), (TipoOpcionOrigen.IrProceso, IrProceso) })
        {
            if (_actuales.TryGetValue(tipo, out var o))
            {
                accion.Poner(o.Texto, o.PorQueNo);
                accion.Visible = true;
            }
            else
            {
                accion.Poner(accion.Texto, "El asiento no tiene este origen");
                accion.Visible = false;
            }
        }
    }

    private AccionDiarioVM Hueco(TipoOpcionOrigen tipo, string texto, string ayuda) =>
        new(texto, ayuda, () => { if (_actuales.TryGetValue(tipo, out var o) && o.Habilitada) _ = o.Hacer(); });
}
