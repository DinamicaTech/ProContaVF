namespace ProConta.Contabilidad.Iva;

/// <summary>
/// Cómo sale un bien de inversión del libro al dar de baja su activo (activos 2026-12-02; contabilidad/procesos/regularizacion-bienes-inversion/
/// venta-bien-inversion): venta sujeta y no exenta (la regularización única se hace con un 100 %), venta exenta (con un 0 %) o baja sin venta
/// (desguace, robo…), que solo saca el bien del libro, sin regularizar.
/// </summary>
public enum TipoTransmisionBienInversion
{
    /// <summary>Venta sujeta y no exenta de IVA.</summary>
    VentaSujeta,
    /// <summary>Venta exenta de IVA (p. ej. segunda entrega de un inmueble).</summary>
    VentaExenta,
    /// <summary>Baja sin venta: el bien sale del libro sin regularizar.</summary>
    SinVenta,
}

/// <summary>
/// El punto de llamada de la baja de activos hacia la regularización única del IVA de sus bienes de inversión (art. 110 LIVA): el activo, la
/// fecha de la baja, cómo sale y, si la hay, la factura de venta con la línea del activo. La baja ya ha puesto la fecha de transmisión a los
/// bienes que salen sin venta; los vendidos se quedan sin ella para que «Registrar la venta…» los regularice.
/// </summary>
public sealed record TransmisionBienInversion(int IdActivo, DateTime Fecha, TipoTransmisionBienInversion Tipo, int? IdFactura);
