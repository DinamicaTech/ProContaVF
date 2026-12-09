using System.Text.RegularExpressions;
using ProConta.Nucleo.Identificacion;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Tipo de factura de compra (FacturasCompra.TipoFactura, compras/factura-compra/tipo-de-operacion 2026-12-09): lo que el operador
/// elige en la ficha. La operación, el producto y la inversión del sujeto pasivo de la factura salen de él (<see cref="TiposFacturaCompra.Campos"/>).
/// </summary>
public enum TipoFacturaCompra : byte
{
    Nacional = 1,
    Ticket = 2,
    NacionalIsp = 3,
    IntraBienes = 4,
    IntraServicios = 5,
    IvaOtroPais = 6,
    ServiciosFueraUe = 7,
    ImportacionBienes = 8,
    DespachoAduanas = 9,
}

/// <summary>Propuesta de tipo de factura con su motivo, para el operador.</summary>
/// <param name="IvaCobradoPorError">En una intracomunitaria, el proveedor ha cobrado IVA español: la cuota va a la cuenta de IVA cobrado por error.</param>
public sealed record PropuestaTipoFactura(TipoFacturaCompra Tipo, bool IvaCobradoPorError, string Motivo);

/// <summary>
/// Reglas del tipo de factura de compra en un solo sitio (compras/factura-compra/tipo-de-operacion): textos, tipos de cada zona fiscal,
/// la tabla tipo → operación, producto e ISP, la inversa para las facturas anteriores, qué tipos autoliquidan y cuáles no van al libro de IVA,
/// y la propuesta automática.
/// </summary>
public static class TiposFacturaCompra
{
    /// <summary>Los nueve tipos, en el orden de los botones.</summary>
    public static readonly IReadOnlyList<TipoFacturaCompra> Todos = [.. Enum.GetValues<TipoFacturaCompra>()];

    /// <summary>Tipos de IVA españoles: una intracomunitaria con una de estas cuotas lleva IVA cobrado por error.</summary>
    public static readonly IReadOnlySet<decimal> TiposEspanoles = new HashSet<decimal> { 21m, 10m, 4m };

    public static string Texto(TipoFacturaCompra tipo) => tipo switch
    {
        TipoFacturaCompra.Nacional => "Nacional",
        TipoFacturaCompra.Ticket => "Ticket",
        TipoFacturaCompra.NacionalIsp => "Nacional con ISP",
        TipoFacturaCompra.IntraBienes => "Intracomunitaria de bienes",
        TipoFacturaCompra.IntraServicios => "Intracomunitaria de servicios",
        TipoFacturaCompra.IvaOtroPais => "Con IVA de otro país",
        TipoFacturaCompra.ServiciosFueraUe => "Servicios de fuera de la UE",
        TipoFacturaCompra.ImportacionBienes => "Importación de bienes",
        _ => "Despacho de aduanas",
    };

    /// <summary>Texto corto del botón.</summary>
    public static string Boton(TipoFacturaCompra tipo) => tipo switch
    {
        TipoFacturaCompra.IntraBienes => "Intra bienes",
        TipoFacturaCompra.IntraServicios => "Intra servicios",
        TipoFacturaCompra.ServiciosFueraUe => "Servicios fuera UE",
        _ => Texto(tipo),
    };

    /// <summary>Ayuda del botón: cuándo se usa y qué asiento hace.</summary>
    public static string Ayuda(TipoFacturaCompra tipo) => tipo switch
    {
        TipoFacturaCompra.Nacional => "Factura de un proveedor español con IVA. El IVA soportado va a la 472 de su tipo y al libro de IVA.",
        TipoFacturaCompra.Ticket => "Ticket o factura simplificada. Si lleva nuestro NIF, el IVA se deduce como en una nacional; si no, todo va al gasto y no entra en el libro de IVA.",
        TipoFacturaCompra.NacionalIsp => "Proveedor español sin IVA porque lo declara la empresa (inversión del sujeto pasivo: obras, chatarra, móviles…). Se autoliquida: 472 al Debe y 477 al Haber.",
        TipoFacturaCompra.IntraBienes => "Compra de bienes a un proveedor de otro país de la UE con NIF-IVA válido. Se autoliquida el IVA y va al 349 con la clave A.",
        TipoFacturaCompra.IntraServicios => "Servicio de un proveedor de otro país de la UE con NIF-IVA válido. Se autoliquida el IVA y va al 349 con la clave I.",
        TipoFacturaCompra.IvaOtroPais => "Proveedor de la UE que cobra el IVA de su país (no se puede deducir aquí). Todo va al gasto; no entra en el libro de IVA, ni en el 303, el 349 o el 347.",
        TipoFacturaCompra.ServiciosFueraUe => "Servicio de un proveedor de fuera de la UE o de Canarias (software, publicidad…). Se autoliquida como inversión del sujeto pasivo interior.",
        TipoFacturaCompra.ImportacionBienes => "Factura del proveedor extranjero de los bienes. Sin IVA: el de importación llega en el DUA, con el despacho de aduanas.",
        _ => "Factura del agente de aduanas: el IVA de importación del DUA, los aranceles y sus honorarios con IVA.",
    };

    /// <summary>Tipos que se ofrecen a un proveedor de la zona (los demás, con «Ver todos los tipos»). Sin zona, todos.</summary>
    public static IReadOnlyList<TipoFacturaCompra> DeZona(ZonaFiscal? zona) => zona switch
    {
        ZonaFiscal.Peninsula => [TipoFacturaCompra.Nacional, TipoFacturaCompra.Ticket, TipoFacturaCompra.NacionalIsp, TipoFacturaCompra.DespachoAduanas],
        ZonaFiscal.UnionEuropea => [TipoFacturaCompra.IntraBienes, TipoFacturaCompra.IntraServicios, TipoFacturaCompra.IvaOtroPais],
        ZonaFiscal.FueraUe or ZonaFiscal.Canarias => [TipoFacturaCompra.ImportacionBienes, TipoFacturaCompra.ServiciosFueraUe],
        _ => Todos,
    };

    /// <summary>El tipo es de los de la zona del proveedor (sin zona, cualquiera).</summary>
    public static bool EsDeZona(TipoFacturaCompra tipo, ZonaFiscal? zona) => DeZona(zona).Contains(tipo);

    /// <summary>
    /// Operación, producto e inversión del sujeto pasivo de un tipo (la tabla del nodo). Nacional, Nacional con ISP y Con IVA de otro país
    /// llevan el producto del proveedor (<paramref name="productoProveedor"/>; sin él, bienes).
    /// </summary>
    public static (OperacionCompra Operacion, ProductoCompra Producto, bool Isp) Campos(TipoFacturaCompra tipo, ProductoCompra? productoProveedor) => tipo switch
    {
        TipoFacturaCompra.Nacional => (OperacionCompra.Nacional, productoProveedor ?? ProductoCompra.Bienes, false),
        TipoFacturaCompra.Ticket => (OperacionCompra.Nacional, ProductoCompra.Bienes, false),
        TipoFacturaCompra.NacionalIsp => (OperacionCompra.Nacional, productoProveedor ?? ProductoCompra.Bienes, true),
        TipoFacturaCompra.DespachoAduanas => (OperacionCompra.Nacional, ProductoCompra.Servicios, false),
        TipoFacturaCompra.IntraBienes => (OperacionCompra.Intracomunitaria, ProductoCompra.Bienes, false),
        TipoFacturaCompra.IntraServicios => (OperacionCompra.Intracomunitaria, ProductoCompra.Servicios, false),
        TipoFacturaCompra.IvaOtroPais => (OperacionCompra.Intracomunitaria, productoProveedor ?? ProductoCompra.Bienes, false),
        TipoFacturaCompra.ServiciosFueraUe => (OperacionCompra.Importacion, ProductoCompra.Servicios, true),
        _ => (OperacionCompra.Importacion, ProductoCompra.Bienes, true),
    };

    /// <summary>
    /// Tipo de una factura anterior al tipo, por su operación, producto e ISP (la migración del esquema 113 usa la misma tabla):
    /// nacional con ISP → 3, nacional → 1; intracomunitaria de servicios → 5, si no → 4; importación de servicios → 7, si no → 8.
    /// </summary>
    public static TipoFacturaCompra DesdeCampos(OperacionCompra operacion, ProductoCompra? producto, bool isp) => operacion switch
    {
        OperacionCompra.Intracomunitaria => producto == ProductoCompra.Servicios ? TipoFacturaCompra.IntraServicios : TipoFacturaCompra.IntraBienes,
        OperacionCompra.Importacion => producto == ProductoCompra.Servicios ? TipoFacturaCompra.ServiciosFueraUe : TipoFacturaCompra.ImportacionBienes,
        _ => isp ? TipoFacturaCompra.NacionalIsp : TipoFacturaCompra.Nacional,
    };

    /// <summary>La empresa autoliquida el IVA (472 al Debe y 477 al Haber): ISP nacional, intracomunitarias y servicios de fuera de la UE.</summary>
    public static bool Autoliquida(TipoFacturaCompra tipo) =>
        tipo is TipoFacturaCompra.NacionalIsp or TipoFacturaCompra.IntraBienes or TipoFacturaCompra.IntraServicios or TipoFacturaCompra.ServiciosFueraUe;

    /// <summary>Intracomunitaria con NIF-IVA (va al 349).</summary>
    public static bool EsIntracomunitaria(TipoFacturaCompra tipo) => tipo is TipoFacturaCompra.IntraBienes or TipoFacturaCompra.IntraServicios;

    /// <summary>La factura no lleva cuota propia: la que se escriba sobra (salvo el IVA cobrado por error de una intracomunitaria).</summary>
    public static bool SinCuota(TipoFacturaCompra tipo, bool ivaCobradoPorError) =>
        tipo is TipoFacturaCompra.NacionalIsp or TipoFacturaCompra.ServiciosFueraUe or TipoFacturaCompra.ImportacionBienes
        || EsIntracomunitaria(tipo) && !ivaCobradoPorError;

    /// <summary>No va al libro de IVA (ni al 303, 349 o 347): Con IVA de otro país y el ticket sin nuestro NIF. Todo va al gasto.</summary>
    public static bool SinLibro(TipoFacturaCompra tipo, bool llevaNuestroNif) =>
        tipo == TipoFacturaCompra.IvaOtroPais || tipo == TipoFacturaCompra.Ticket && !llevaNuestroNif;

    /// <summary>«BIENES» o «SERVICIOS» en el libro (IVASoportado.TipoBienServicio).</summary>
    public static string BienServicio(TipoFacturaCompra tipo, ProductoCompra? producto) =>
        Campos(tipo, producto).Producto == ProductoCompra.Servicios ? "SERVICIOS" : "BIENES";

    /// <summary>La cuenta es de compras de bienes (grupo 60) o de inmovilizado (grupo 2): la compra es de bienes.</summary>
    public static bool CuentaDeBienes(string? cuenta) => cuenta is { Length: > 0 } c && (c.StartsWith("60", StringComparison.Ordinal) || c.StartsWith('2'));

    private static readonly Regex _aduana = new(@"\bDUA\b|\baduana|\bdespacho\s+de\s+importaci|\bdeclaraci[oó]n\s+aduanera|\bDAU\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex _ticket = new(@"\bfactura\s+simplificada\b|\bticket\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>El texto del PDF habla de aduanas o de un DUA: es el despacho de aduanas.</summary>
    public static bool PareceAduana(string? texto) => !string.IsNullOrWhiteSpace(texto) && _aduana.IsMatch(texto);

    /// <summary>El texto del PDF es de un ticket o factura simplificada.</summary>
    public static bool PareceTicket(string? texto) => !string.IsNullOrWhiteSpace(texto) && _ticket.IsMatch(texto);

    /// <summary>
    /// Propuesta automática del tipo (compras/factura-compra/tipo-de-operacion 2026-12-09), solo si el operador no lo ha cambiado a mano:
    /// - un PDF que habla de DUA o aduanas de un proveedor español → Despacho de aduanas;
    /// - el tipo de la última factura del proveedor, si es de su zona (en las parejas bienes/servicios manda la cuenta, si la hay);
    /// - en la UE: sin NIF-IVA válido en el VIES → Con IVA de otro país; con cuota a un tipo español → intracomunitaria con IVA cobrado
    ///   por error; con cuota a otro tipo → Con IVA de otro país; sin cuota → intracomunitaria de bienes (cuenta del grupo 60 o 2) o de servicios;
    /// - fuera de la UE o en Canarias → importación de bienes (cuenta del grupo 60 o 2) o servicios de fuera de la UE;
    /// - en España: ticket si el PDF lo dice; sin cuota → Nacional con ISP; con cuota → Nacional.
    /// </summary>
    /// <param name="cuotas">Tipos y cuotas del desglose leído.</param>
    public static PropuestaTipoFactura Proponer(ZonaFiscal? zona, string? estadoVies, TipoFacturaCompra? tipoUltima, string? cuenta,
        IReadOnlyList<(decimal Tipo, decimal Cuota)> cuotas, string? textoPdf)
    {
        var conCuota = cuotas.Where(c => c.Cuota != 0m).ToList();
        bool? bienes = string.IsNullOrWhiteSpace(cuenta) ? null : CuentaDeBienes(cuenta);
        var zonaTexto = zona is { } z ? ZonasFiscales.Texto(z) : null;

        if (zona is null or ZonaFiscal.Peninsula && PareceAduana(textoPdf))
            return new(TipoFacturaCompra.DespachoAduanas, false, "El PDF habla de aduanas o de un DUA: es la factura del agente de aduanas.");

        if (zona is ZonaFiscal.UnionEuropea)
        {
            if (conCuota.Count > 0)
            {
                if (conCuota.All(c => TiposEspanoles.Contains(c.Tipo)))
                {
                    var t = Pareja(bienes, tipoUltima, TipoFacturaCompra.IntraBienes, TipoFacturaCompra.IntraServicios);
                    return new(t, true, $"Proveedor de la UE con una cuota al {string.Join(", ", conCuota.Select(c => $"{c.Tipo:0.##} %").Distinct())}, un tipo español: " +
                        "lo ha cobrado por error, la cuota va a su cuenta y se autoliquida el IVA.");
                }
                return new(TipoFacturaCompra.IvaOtroPais, false, "Proveedor de la UE con una cuota a un tipo que no es español: es el IVA de su país.");
            }
            if (string.Equals(estadoVies?.Trim(), "NO VIES", StringComparison.OrdinalIgnoreCase))
                return new(TipoFacturaCompra.IvaOtroPais, false, "El NIF-IVA del proveedor no está dado de alta en el VIES: no puede facturar sin IVA.");
            if (tipoUltima is TipoFacturaCompra.IvaOtroPais && bienes is null)
                return new(TipoFacturaCompra.IvaOtroPais, false, "Su última factura era con IVA de su país.");
            var intra = Pareja(bienes, tipoUltima, TipoFacturaCompra.IntraBienes, TipoFacturaCompra.IntraServicios);
            return new(intra, false, Motivo(intra, bienes, tipoUltima, "Proveedor de la UE sin IVA"));
        }

        if (zona is ZonaFiscal.FueraUe or ZonaFiscal.Canarias)
        {
            var fuera = Pareja(bienes, tipoUltima, TipoFacturaCompra.ImportacionBienes, TipoFacturaCompra.ServiciosFueraUe);
            return new(fuera, false, Motivo(fuera, bienes, tipoUltima, $"Proveedor de {zonaTexto}"));
        }

        // España (o sin zona): manda la última factura del proveedor, que ya sabe si es ticket o ISP.
        // Una ISP con cuota: la factura de hoy dice otra cosa.
        if (tipoUltima is { } u && EsDeZona(u, ZonaFiscal.Peninsula) && u != TipoFacturaCompra.DespachoAduanas
            && !(u == TipoFacturaCompra.NacionalIsp && conCuota.Count > 0))
            return new(u, false, $"Su última factura era «{Texto(u)}».");
        if (PareceTicket(textoPdf))
            return new(TipoFacturaCompra.Ticket, false, "El PDF es un ticket o una factura simplificada.");
        if (conCuota.Count == 0 && cuotas.Count > 0 && zona is not null)
            return new(TipoFacturaCompra.NacionalIsp, false, "Proveedor español sin cuota de IVA: inversión del sujeto pasivo (si está exenta, cámbialo a «Nacional»).");
        return new(TipoFacturaCompra.Nacional, false, zona is null ? "El proveedor no tiene zona fiscal: se propone «Nacional»." : "Proveedor español con IVA.");
    }

    /// <summary>De una pareja bienes/servicios: la cuenta, si la hay; si no, la de la última factura; si no, servicios.</summary>
    private static TipoFacturaCompra Pareja(bool? bienes, TipoFacturaCompra? ultima, TipoFacturaCompra deBienes, TipoFacturaCompra deServicios) =>
        bienes is { } b ? (b ? deBienes : deServicios) : ultima == deBienes || ultima == deServicios ? ultima.Value : deServicios;

    private static string Motivo(TipoFacturaCompra t, bool? bienes, TipoFacturaCompra? ultima, string inicio) =>
        bienes is { } b ? $"{inicio} y cuenta {(b ? "de compras o inmovilizado" : "de servicios")}: «{Texto(t)}»."
        : ultima == t ? $"{inicio}; su última factura era «{Texto(t)}»."
        : $"{inicio}: «{Texto(t)}» (si es una compra de bienes, elige una cuenta del grupo 60).";
}
