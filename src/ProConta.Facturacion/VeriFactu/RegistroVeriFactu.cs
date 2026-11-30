using ProConta.Facturacion.Facturas;
using ProConta.Nucleo.Importes;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>
/// Registro de alta de VeriFactu con el modelo propio de ProContaVF (facturacion/verifactu): lo que se comunica a la AEAT de una
/// factura de venta, sin depender de la biblioteca. El adaptador lo traduce a la biblioteca de Irene Solutions.
/// </summary>
public sealed record RegistroAltaVeriFactu(
    string NifEmisor,
    string NombreEmisor,
    string NumeroFactura,
    DateTime FechaExpedicion,
    DateTime? FechaOperacion,
    string TipoFactura,
    string? TipoRectificativa,
    string DescripcionOperacion,
    DestinatarioVeriFactu? Destinatario,
    IReadOnlyList<DetalleDesgloseVeriFactu> Desglose,
    IReadOnlyList<FacturaRectificadaVeriFactu> Rectificadas,
    decimal CuotaTotal,
    decimal ImporteTotal);

/// <summary>Cliente de la factura tal como se congeló al validarla.</summary>
/// <param name="TipoIdentificacion">Clave L7 de la AEAT cuando no es un NIF español (02 NIF-IVA, 03 pasaporte…); null con NIF español.</param>
public sealed record DestinatarioVeriFactu(string Nombre, string Identificacion, string? Pais, string? TipoIdentificacion);

/// <summary>Una línea del desglose: las líneas de la factura agrupadas por impuesto, régimen, calificación, exención y tipos.</summary>
public sealed record DetalleDesgloseVeriFactu(
    string Impuesto,
    string ClaveRegimen,
    string CalificacionOperacion,
    string? CausaExencion,
    decimal TipoImpositivo,
    decimal BaseImponible,
    decimal Cuota,
    decimal TipoRecargo,
    decimal CuotaRecargo);

/// <summary>Factura que rectifica una rectificativa: número y fecha de la original.</summary>
public sealed record FacturaRectificadaVeriFactu(string NifEmisor, string NumeroFactura, DateTime FechaExpedicion);

/// <summary>
/// Traducción de una factura de venta validada a su registro de alta (facturacion/verifactu, «Traducción de la factura»). Sin red ni BD.
/// <list type="bullet">
/// <item>Las líneas no viajan: se agrupan por impuesto, clave de régimen, calificación, causa de exención y tipos de IVA y recargo, sumando
/// las bases y cuotas ya redondeadas por línea (los mismos céntimos que pantalla, PDF y asiento).</item>
/// <item>Los suplidos quedan fuera del desglose y del importe total: no son importes del registro de facturación (FAQ de la AEAT).</item>
/// <item>La retención no forma parte del registro (FAQ de la AEAT): el importe total es la suma de bases, cuotas y recargos, sin restarla
/// (corrige el criterio de la versión anterior, que la restaba).</item>
/// </list>
/// </summary>
public static class TraductorVeriFactu
{
    /// <summary>Longitud máxima de la descripción de la operación en el registro.</summary>
    public const int MaxDescripcion = 500;

    /// <param name="f">Factura numerada (pendiente de validar), con emisor y cliente congelados.</param>
    /// <param name="original">Factura que rectifica, si es una rectificativa (para su número y fecha).</param>
    public static RegistroAltaVeriFactu Traducir(FacturaVenta f, FacturaVenta? original = null)
    {
        if (f.NumeroFactura is null || f.FechaFactura is null)
            throw new InvalidOperationException("Solo se comunica a la AEAT una factura numerada y con fecha.");
        var desglose = Desglose(f.Lineas);
        var cuota = desglose.Sum(d => d.Cuota + d.CuotaRecargo);
        var total = desglose.Sum(d => d.BaseImponible + d.Cuota + d.CuotaRecargo);
        var rectificadas = f.EsRectificativa && original is { NumeroFactura: { } n, FechaFactura: { } fo }
            ? new[] { new FacturaRectificadaVeriFactu((original.NifEmisor ?? f.NifEmisor ?? "").Trim(), n.Trim(), fo.Date) }
            : [];
        return new RegistroAltaVeriFactu(
            (f.NifEmisor ?? "").Trim().ToUpperInvariant(),
            (f.NombreEmisor ?? "").Trim(),
            f.NumeroFactura.Trim(),
            f.FechaFactura.Value.Date,
            // La fecha de operación solo viaja si es anterior a la de expedición: la AEAT no admite fechas futuras (una factura anticipada la omite).
            f.FechaOperacion is { } fop && fop.Date < f.FechaFactura.Value.Date ? fop.Date : null,
            f.TipoFactura,
            f.EsRectificativa ? (string.IsNullOrWhiteSpace(f.TipoRectificativa) ? "I" : f.TipoRectificativa) : null,
            DescripcionOperacion(f),
            Destinatario(f),
            desglose,
            rectificadas,
            cuota,
            total);
    }

    /// <summary>Desglose agrupado de las líneas no suplidas, de mayor a menor tipo.</summary>
    public static IReadOnlyList<DetalleDesgloseVeriFactu> Desglose(IEnumerable<LineaFacturaVenta> lineas) =>
        lineas.Where(l => !l.EsSuplido)
            .GroupBy(l => (Impuesto: Codigo(l.Impuesto, "01"), Regimen: Codigo(l.ClaveRegimen, "01"), Calificacion: Calificacion(l),
                Exencion: string.IsNullOrWhiteSpace(l.CausaExencion) ? null : l.CausaExencion.Trim(), l.TipoIva, l.TipoRecargo))
            .Select(g =>
            {
                var exenta = g.Key.Exencion is not null;
                var noSujeta = g.Key.Calificacion is { } k && k.StartsWith('N');
                return new DetalleDesgloseVeriFactu(g.Key.Impuesto, g.Key.Regimen, g.Key.Calificacion ?? "", g.Key.Exencion,
                    exenta || noSujeta ? 0m : g.Key.TipoIva,
                    Importe.Sumar(g.Select(l => l.BaseImponible)).Valor,
                    exenta || noSujeta ? 0m : Importe.Sumar(g.Select(l => l.CuotaIva)).Valor,
                    exenta || noSujeta ? 0m : g.Key.TipoRecargo,
                    exenta || noSujeta ? 0m : Importe.Sumar(g.Select(l => l.CuotaRecargo)).Valor);
            })
            .OrderByDescending(d => d.TipoImpositivo).ThenByDescending(d => d.TipoRecargo).ThenBy(d => d.CalificacionOperacion)
            .ToList();

    /// <summary>Calificación de la línea; null en una exenta (la AEAT no admite calificación y causa de exención a la vez).</summary>
    private static string? Calificacion(LineaFacturaVenta l) =>
        !string.IsNullOrWhiteSpace(l.CausaExencion) ? null : Codigo(l.CalificacionOperacion, "S1");

    private static string Codigo(string? valor, string porDefecto) => string.IsNullOrWhiteSpace(valor) ? porDefecto : valor.Trim().ToUpperInvariant();

    private static string DescripcionOperacion(FacturaVenta f)
    {
        var texto = !string.IsNullOrWhiteSpace(f.Descripcion) ? f.Descripcion
            : f.Lineas.Select(l => l.Nombre).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? $"Factura {f.NumeroFactura}";
        texto = string.Join(' ', texto.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Trim();
        return texto.Length <= MaxDescripcion ? texto : texto[..MaxDescripcion];
    }

    /// <summary>
    /// Lo que impide comunicar el cliente a la AEAT, antes de numerar (null si nada): con país España o sin país, y salvo pasaporte o no
    /// censado, la identificación tiene que ser un NIF español válido (DNI, NIE o NIF de entidad, con su letra o dígito de control).
    /// </summary>
    public static string? ProblemaDestinatario(InstantaneaCliente c)
    {
        if (string.IsNullOrWhiteSpace(c.Nif)) return null;
        var pais = string.IsNullOrWhiteSpace(c.Pais) ? null : c.Pais.Trim().ToUpperInvariant();
        if (pais is not (null or "ES") || c.TipoIdentificacion is 3 or 7) return null;
        return ProConta.Nucleo.Identificacion.Nif.EsValido(c.Nif)
            ? null
            : $"El NIF del cliente {c.NombreVisible} («{c.Nif.Trim()}») no es un NIF español válido, y la AEAT no admite la factura con él (falta la letra o no cuadra el control).";
    }

    /// <summary>Destinatario: null en una simplificada (F2, R5) sin identificación.</summary>
    private static DestinatarioVeriFactu? Destinatario(FacturaVenta f)
    {
        var c = f.Cliente;
        if (string.IsNullOrWhiteSpace(c.Nif)) return null;
        var pais = string.IsNullOrWhiteSpace(c.Pais) ? null : c.Pais.Trim().ToUpperInvariant();
        // Con país España la AEAT solo admite IDOtro para pasaporte (03) o no censado (07); cualquier otro tipo va como NIF español.
        var espanol = pais is null or "ES" && c.TipoIdentificacion is not (3 or 7);
        var tipo = espanol ? null : (c.TipoIdentificacion is { } t and > 1 ? t.ToString("00", System.Globalization.CultureInfo.InvariantCulture) : "02");
        var nombre = c.NombreVisible;
        return new DestinatarioVeriFactu(string.IsNullOrWhiteSpace(nombre) ? c.Nif.Trim() : nombre, c.Nif.Trim().ToUpperInvariant(), espanol ? null : pais ?? "ES", tipo);
    }
}
