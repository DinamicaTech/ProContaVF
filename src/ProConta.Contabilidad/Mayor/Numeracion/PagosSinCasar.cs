namespace ProConta.Contabilidad.Mayor.Numeracion;

/// <summary>Una factura de la subcuenta que queda sin pagar, con lo que falta por pagar.</summary>
public sealed record FacturaSinPagar(string Numero, DateTime Fecha, decimal Pendiente);

/// <summary>
/// Un pago del banco (línea N43) de una subcuenta 40 o 41 que no está casado con ninguna factura de la subcuenta: sin número aunque se repase la
/// numeración, o con un número que no es de ninguna de sus facturas.
/// </summary>
/// <param name="Importe">Importe pagado, en positivo.</param>
/// <param name="Numero">Número que lleva y que no es de ninguna factura; null si no lleva.</param>
/// <param name="Cubierto">Parte del pago que cubren las facturas de la subcuenta que siguen sin pagar (0 = ninguna).</param>
/// <param name="Facturas">Las facturas sin pagar que lo cubren, de la más antigua a la más reciente.</param>
public sealed record PagoSinCasar(string Subcuenta, string Nombre, int IdApunte, int IdLineaN43, DateTime Fecha, decimal Importe, string? Numero,
    decimal Cubierto, IReadOnlyList<FacturaSinPagar> Facturas)
{
    /// <summary>Las facturas sin pagar de la subcuenta cubren todo el pago (con la tolerancia de la numeración).</summary>
    public bool CubiertoDelTodo => Cubierto >= Importe - EmparejadorFacturas.Tolerancia;
}

/// <summary>
/// Pagos de proveedores y acreedores sin casar con una factura (compras/facturas-pendientes-desde-banco 2026-12-11), sin BD y sin grabar nada:
/// primero se numera la subcuenta en memoria con <see cref="EmparejadorFacturas"/>, como lo haría «Numerar facturas»; casado es el pago que lleva
/// (o recibiría) el número de una factura de la subcuenta. Para los demás se mira si la subcuenta tiene facturas sin pagar que los cubran: lo que
/// queda por pagar de cada número (facturas menos cobros, pagos y abonos con ese número) se reparte entre los pagos sin casar por orden de fecha,
/// de la factura más antigua a la más reciente, con facturas de hasta <see cref="DiasFacturaAntes"/> días antes del pago y
/// <see cref="DiasFacturaDespues"/> después (una proforma o una factura de hace años sin pagar no cubre un pago de hoy).
/// </summary>
public static class PagosSinCasar
{
    /// <summary>Días que una factura puede ser posterior al pago y cubrirlo (anticipos, facturas que llegan tarde).</summary>
    public const int DiasFacturaDespues = 60;

    /// <summary>Días que una factura puede ser anterior al pago y cubrirlo.</summary>
    public const int DiasFacturaAntes = 365;

    /// <summary>¿Es una subcuenta de proveedores o acreedores (40 o 41)?</summary>
    public static bool EsDeProveedores(string? cuenta) => cuenta is { Length: >= 3 } c && (c.StartsWith("40", StringComparison.Ordinal) || c.StartsWith("41", StringComparison.Ordinal));

    /// <summary>Los pagos con línea N43 sin casar de una subcuenta 40 o 41 (ninguno en las plataformas, que solo se casan por el enlace).</summary>
    public static IReadOnlyList<PagoSinCasar> Buscar(SubcuentaNumeracion sc)
    {
        ArgumentNullException.ThrowIfNull(sc);
        if (!EsDeProveedores(sc.Codigo) || sc.EsPlataforma) return [];
        var r = EmparejadorFacturas.Emparejar(sc.Movimientos, sc.EsPlataforma);
        var nuevos = r.Asignaciones.ToDictionary(a => a.IdApunte, a => a.Numero);
        var movs = sc.Movimientos.Select(m => nuevos.TryGetValue(m.IdApunte, out var n) ? m with { Numero = n } : m).ToList();

        var facturas = movs.Where(m => !m.EsBanco && m.Importe > 0 && !EmparejadorFacturas.SinNumero(m.Numero)).ToList();
        var claves = facturas.Select(f => EmparejadorFacturas.Clave(f.Numero)).ToHashSet(StringComparer.Ordinal);

        // Lo que queda por pagar de cada número: todo lo que lleva ese número (facturas, pagos, abonos y devoluciones).
        var pendientes = movs.Where(m => claves.Contains(EmparejadorFacturas.Clave(m.Numero)))
            .GroupBy(m => EmparejadorFacturas.Clave(m.Numero))
            .Select(g =>
            {
                var fs = g.Where(m => !m.EsBanco && m.Importe > 0).ToList();
                return new Pendiente(fs.OrderBy(f => f.FechaReal).First().Numero!.Trim(), fs.Min(f => f.FechaReal), g.Sum(m => m.Importe));
            })
            .Where(p => p.Queda > EmparejadorFacturas.Tolerancia)
            .OrderBy(p => p.Fecha).ThenBy(p => p.Numero, StringComparer.Ordinal).ToList();

        // Pagos del banco sin casar, por orden de fecha (también los que no son de línea N43, que consumen facturas aunque no se enseñen).
        var sinCasar = movs.Where(m => m.EsBanco && m.Importe < 0 && (EmparejadorFacturas.SinNumero(m.Numero) || !claves.Contains(EmparejadorFacturas.Clave(m.Numero))))
            .OrderBy(m => m.Fecha).ThenBy(m => m.IdApunte).ToList();
        var resultado = new List<PagoSinCasar>();
        foreach (var p in sinCasar)
        {
            var importe = -p.Importe;
            var falta = importe;
            var usadas = new List<FacturaSinPagar>();
            foreach (var f in pendientes.Where(f => f.Queda > EmparejadorFacturas.Tolerancia && f.Fecha <= p.Fecha.AddDays(DiasFacturaDespues) && f.Fecha >= p.Fecha.AddDays(-DiasFacturaAntes)))
            {
                if (falta <= EmparejadorFacturas.Tolerancia) break;
                var parte = Math.Min(falta, f.Queda);
                usadas.Add(new FacturaSinPagar(f.Numero, f.Fecha, f.Queda));
                f.Queda -= parte;
                falta -= parte;
            }
            if (p.IdLineaN43 is { } linea)
                resultado.Add(new PagoSinCasar(sc.Codigo, sc.Nombre, p.IdApunte, linea, p.Fecha, importe,
                    EmparejadorFacturas.SinNumero(p.Numero) ? null : p.Numero!.Trim(), importe - Math.Max(falta, 0m), usadas));
        }
        return resultado;
    }

    private sealed class Pendiente(string numero, DateTime fecha, decimal queda)
    {
        public string Numero { get; } = numero;
        public DateTime Fecha { get; } = fecha;
        public decimal Queda { get; set; } = queda;
    }
}
