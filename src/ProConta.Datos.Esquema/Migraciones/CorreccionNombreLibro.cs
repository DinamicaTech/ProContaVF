using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>Un registro del libro de IVA repercutido que pasa al cliente de su factura.</summary>
public sealed record CambioNombreLibro(int IdIVARepercutido, string NumeroFactura, int? ClienteAntes, int ClienteDespues, string? NombreAntes, string NombreDespues);

/// <summary>
/// Corrección de una sola vez del cliente del libro de IVA repercutido de 2026 (facturacion/factura-venta, propietario 2026-12-16 18:44, «Sí, corrige»):
/// al corregir el destinatario de las facturas de huéspedes que llegaron con el email ficticio de la plataforma, la factura pasó al huésped, pero su
/// registro del libro siguió con el cliente y el nombre de antes. Si el registro (enlazado a su factura) tiene otro cliente que la factura, toma el
/// cliente y el nombre de la factura (su razón social o, sin ella, su nombre). No toca los registros sin factura ni las facturas sin cliente.
/// Es idempotente: <see cref="CalcularAsync"/> no devuelve nada en una BD ya corregida.
/// </summary>
public static class CorreccionNombreLibro
{
    public const int Ejercicio = 2026;

    public static async Task<IReadOnlyList<CambioNombreLibro>> CalcularAsync(ISesionDatos s) =>
        [.. await s.ConsultarAsync(
            "SELECT r.IdIVARepercutido, f.NumeroFactura, r.IdCliente AS ClienteLibro, r.NombreCliente, f.IdCliente, f.RazonSocial, f.Nombre " +
            "FROM (IVARepercutido AS r INNER JOIN SociedadesEjercicios AS e ON r.IdSociedadEjercicio = e.IdSociedadEjercicio) " +
            "INNER JOIN Facturas AS f ON r.IdFactura = f.IdFactura " +
            "WHERE e.Ejercicio = ? AND f.IdCliente IS NOT NULL AND (r.IdCliente IS NULL OR r.IdCliente <> f.IdCliente) ORDER BY f.NumeroFactura",
            f => new CambioNombreLibro(f.Entero("IdIVARepercutido"), (f.Texto("NumeroFactura") ?? "").Trim(), f.EnteroNulo("ClienteLibro"), f.Entero("IdCliente"),
                f.Texto("NombreCliente"), Recortar((f.Texto("RazonSocial") is { Length: > 0 } rs && rs.Trim().Length > 0 ? rs : f.Texto("Nombre")) ?? "")),
            Ejercicio)];

    public static async Task AplicarAsync(ISesionDatos s)
    {
        foreach (var c in await CalcularAsync(s))
            await s.EjecutarAsync("UPDATE IVARepercutido SET IdCliente = ?, NombreCliente = ? WHERE IdIVARepercutido = ?",
                c.ClienteDespues, c.NombreDespues.Length == 0 ? null : c.NombreDespues, c.IdIVARepercutido);
    }

    public static async Task<bool> HechaAsync(ISesionDatos s) => (await CalcularAsync(s)).Count == 0;

    private static string Recortar(string t) => t.Trim() is var x && x.Length > 150 ? x[..150] : t.Trim();
}
