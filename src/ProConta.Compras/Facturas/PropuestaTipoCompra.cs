using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Identificacion;

namespace ProConta.Compras.Facturas;

/// <summary>Lo que la propuesta del tipo y de «¿Es activo?» necesita de la BD sobre el proveedor y la empresa.</summary>
/// <param name="ImporteMinimoActivar">Sociedades.ImporteMinimoActivar (300 € por defecto): con base mayor y cuenta del grupo 2, la compra sale como activo.</param>
public sealed record DatosPropuestaCompra(ZonaFiscal? Zona, string? EstadoVies, TipoFacturaCompra? UltimoTipo, ProductoCompra? ProductoProveedor,
    string? NifSociedad, decimal ImporteMinimoActivar);

/// <summary>
/// Propuesta del tipo de factura y de «¿Es activo?» al leer una factura (compras/factura-compra/tipo-de-operacion y activos/alta-desde-compra
/// 2026-12-09). Las reglas están en <see cref="TiposFacturaCompra.Proponer"/>; aquí se reúnen los datos y se aplican a la factura.
/// </summary>
public static class PropuestaTipoCompra
{
    /// <summary>Importe mínimo para activar si la empresa no lo tiene configurado.</summary>
    public const decimal ImporteMinimoActivarPorDefecto = 300m;

    public static async Task<DatosPropuestaCompra> DatosAsync(ISesionDatos s, string idSociedad, int? idProveedor, int excluir = 0)
    {
        ZonaFiscal? zona = null;
        string? vies = null;
        TipoFacturaCompra? ultimo = null;
        ProductoCompra? producto = null;
        if (idProveedor is int prov)
        {
            var p = await s.ConsultarPrimeroAsync(
                "SELECT t.ZonaFiscal, p.EstadoVies FROM Proveedores AS p INNER JOIN Terceros AS t ON p.IdTercero = t.IdTercero WHERE p.IdProveedor = ?",
                f => (Zona: f.Texto("ZonaFiscal"), Vies: f.Texto("EstadoVies")), prov);
            zona = ZonasFiscales.Desde(p.Zona);
            vies = p.Vies?.Trim();
            ultimo = await RepositorioFacturasCompra.UltimoTipoAsync(s, prov, excluir);
            var v = await s.EscalarAsync("SELECT TOP 1 TipoProductoDefecto FROM CuentasProveedoresSociedad WHERE IdProveedor = ? AND IdSociedad = ? AND TipoProductoDefecto Is Not Null",
                prov, idSociedad);
            if (v is not null and not DBNull && Enum.IsDefined((ProductoCompra)Convert.ToInt32(v, CultureInfo.InvariantCulture)))
                producto = (ProductoCompra)Convert.ToInt32(v, CultureInfo.InvariantCulture);
        }
        var soc = await s.ConsultarPrimeroAsync("SELECT CIF, ImporteMinimoActivar FROM Sociedades WHERE IdSociedad = ?",
            f => (Nif: f.Texto("CIF"), Minimo: f.DecimalNulo("ImporteMinimoActivar")), idSociedad);
        return new DatosPropuestaCompra(zona, vies, ultimo, producto, soc.Nif?.Trim(), soc.Minimo ?? ImporteMinimoActivarPorDefecto);
    }

    /// <summary>El texto del PDF contiene el NIF (sin el prefijo ES, sin guiones ni espacios).</summary>
    public static bool ContieneNif(string? texto, string? nif)
    {
        if (string.IsNullOrWhiteSpace(texto) || string.IsNullOrWhiteSpace(nif)) return false;
        static string Compacto(string t) => new(t.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        var n = Compacto(nif);
        if (n.StartsWith("ES", StringComparison.Ordinal) && n.Length > 9) n = n[2..];
        return n.Length >= 8 && Compacto(texto).Contains(n, StringComparison.Ordinal);
    }

    /// <summary>La compra sale marcada como activo: cuenta del grupo 2 y base mayor que el importe mínimo de la empresa.</summary>
    public static bool ProponerActivo(string? cuenta, decimal? baseImponible, decimal minimo) =>
        cuenta is { Length: > 0 } c && c.StartsWith('2') && Math.Abs(baseImponible ?? 0m) > minimo;

    /// <summary>Cuotas del desglose (o la cuota de la factura sin desglose), para la propuesta.</summary>
    public static IReadOnlyList<(decimal Tipo, decimal Cuota)> Cuotas(FacturaCompra f) =>
        [.. AsientoCompra.Bases(f).Select(b => (b.Tipo, b.Cuota))];

    /// <summary>Aplica la propuesta a una factura recién leída: tipo, IVA por error, nuestro NIF en un ticket y «¿Es activo?».</summary>
    public static PropuestaTipoFactura Aplicar(FacturaCompra f, DatosPropuestaCompra datos, string? textoPdf)
    {
        var p = TiposFacturaCompra.Proponer(datos.Zona, datos.EstadoVies, datos.UltimoTipo, f.CuentaGasto, Cuotas(f), textoPdf);
        f.TipoFactura = p.Tipo;
        f.IvaCobradoPorError = p.IvaCobradoPorError;
        f.AplicarTipo(datos.ProductoProveedor ?? f.Producto);
        f.LlevaNuestroNif = p.Tipo != TipoFacturaCompra.Ticket || ContieneNif(textoPdf, datos.NifSociedad);
        if (p.Tipo == TipoFacturaCompra.DespachoAduanas) f.CuentaAranceles ??= FacturaCompra.CuentaArancelesPorDefecto;
        // La parte sin IVA de un despacho es el IVA de importación que el transitario adelanta: va al bloque DUA (tipo-de-operacion 2026-12-09 19:59).
        ReglasDua.PasarTramosSinIva(f, textoPdf);
        if (!f.EsActivo && ProponerActivo(f.CuentaGasto, f.BaseImponible, datos.ImporteMinimoActivar)) f.EsActivo = true;
        return p;
    }
}
