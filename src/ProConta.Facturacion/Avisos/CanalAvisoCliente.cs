using ProConta.Datos.Persistencia;
using ProConta.Terceros;

namespace ProConta.Facturacion.Avisos;

/// <summary>
/// Por dónde se avisa a un cliente (integraciones/whatsapp E4b, propietario 2026-12-27 17:31): el canal «Avisos por» de su ficha de tercero,
/// correo o WhatsApp. Lo usan la subida IPC/IRAV, el recibo devuelto y el mandato SEPA. Si es WhatsApp pero el tercero no tiene móvil con la
/// casilla, o la sociedad no tiene WhatsApp, el aviso va por correo y se dice.
/// </summary>
public sealed record CanalAvisoCliente(int IdTercero, string Nombre, bool PorWhatsApp);

public static class CanalesAvisoClientes
{
    /// <summary>El canal del tercero de cada cliente dado (sin ficha de tercero no sale).</summary>
    public static async Task<IReadOnlyDictionary<int, CanalAvisoCliente>> DeClientesAsync(ISesionDatos s, IEnumerable<int> idsClientes)
    {
        var r = new Dictionary<int, CanalAvisoCliente>();
        foreach (var id in idsClientes.Distinct())
        {
            var c = await s.ConsultarPrimeroAsync(
                "SELECT t.IdTercero, t.Nombre, t.AvisosPor FROM Clientes AS c INNER JOIN Terceros AS t ON c.IdTercero = t.IdTercero WHERE c.IdCliente = ?",
                f => new CanalAvisoCliente(f.Entero("IdTercero"), f.Texto("Nombre") ?? "", CanalesAviso.Guardar(f.Texto("AvisosPor")) is not null), id);
            if (c is { IdTercero: > 0 }) r[id] = c;
        }
        return r;
    }

    /// <summary>El canal de un tercero.</summary>
    public static async Task<CanalAvisoCliente?> DeTerceroAsync(ISesionDatos s, int idTercero)
    {
        var c = await s.ConsultarPrimeroAsync("SELECT IdTercero, Nombre, AvisosPor FROM Terceros WHERE IdTercero = ?",
            f => new CanalAvisoCliente(f.Entero("IdTercero"), f.Texto("Nombre") ?? "", CanalesAviso.Guardar(f.Texto("AvisosPor")) is not null), idTercero);
        return c is { IdTercero: > 0 } ? c : null;
    }

    /// <summary>Importe en euros como en los avisos: 1.234,56 €.</summary>
    public static string Euros(decimal importe) => importe.ToString("#,##0.00", System.Globalization.CultureInfo.GetCultureInfo("es-ES")) + " €";
}
