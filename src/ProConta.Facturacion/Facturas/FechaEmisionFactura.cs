namespace ProConta.Facturacion.Facturas;

/// <summary>
/// Fecha con que se emite (numera) una factura de venta, al validar un borrador o al generar una programada
/// (facturacion/factura-venta 2026-12-03 13:51). Manda el ejercicio de trabajo E, no el día de hoy H:
/// <list type="bullet">
/// <item>Con VeriFactu, siempre H (la AEAT no admite fecha de expedición futura), y solo se valida con E = año de H.</item>
/// <item>Sin VeriFactu y E = año de H: la del borrador si es de E y no es futura; si no, H.</item>
/// <item>Sin VeriFactu y E posterior al año de H: la primera posible de E, el 01/01 o la de la última factura de su serie.</item>
/// <item>Sin VeriFactu y E anterior al año de H: el 31/12 de E (hay margen hasta presentar el IVA), o la del borrador si es de E.</item>
/// </list>
/// Nunca queda una fecha futura en la serie de E = año de H, que bloquearía las facturas de fechas anteriores.
/// </summary>
public static class FechaEmisionFactura
{
    /// <param name="hoy">Día de la validación o de la generación.</param>
    /// <param name="ejercicio">Ejercicio en que se numera la factura (el de trabajo).</param>
    /// <param name="propia">Fecha que trae el borrador (null en una programada).</param>
    /// <param name="ultimaSerie">Fecha de la última factura numerada de su serie, si hay.</param>
    /// <param name="conVeriFactu">VeriFactu está activado.</param>
    public static DateTime Calcular(DateTime hoy, int ejercicio, DateTime? propia, DateTime? ultimaSerie, bool conVeriFactu)
    {
        hoy = hoy.Date;
        if (conVeriFactu) return hoy;
        if (propia is { } d && d.Year == ejercicio && d.Date <= hoy) return d.Date;
        if (ejercicio == hoy.Year) return hoy;
        if (ejercicio > hoy.Year)
        {
            var primera = new DateTime(ejercicio, 1, 1);
            return ultimaSerie is { } u && u.Year == ejercicio && u.Date > primera ? u.Date : primera;
        }
        return new DateTime(ejercicio, 12, 31);
    }

    /// <summary>
    /// Con VeriFactu solo se valida en el ejercicio del año en curso: si no es el de trabajo, el error que lo explica y dice qué hacer.
    /// </summary>
    public static string? ProblemaVeriFactu(DateTime hoy, int ejercicio) =>
        ejercicio == hoy.Year ? null
            : $"Con VeriFactu activado la factura se emite con la fecha de hoy ({hoy:dd/MM/yyyy}), que es del ejercicio {hoy.Year}, y estás trabajando en el ejercicio {ejercicio}. " +
              $"Cambia al ejercicio {hoy.Year} (selector de ejercicio de la ventana principal) y valídala allí.";
}
