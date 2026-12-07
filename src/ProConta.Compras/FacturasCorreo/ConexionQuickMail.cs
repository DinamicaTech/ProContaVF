using System.Globalization;
using System.Text.Json;
using ProConta.Compras.Integraciones;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Seguridad;

namespace ProConta.Compras.FacturasCorreo;

/// <summary>
/// Conexión de una sociedad con el MCP de Eudora QuickMail (ConexionesQuickMail, integraciones/eudora-quickmail 2026-12-07): dirección, token
/// descifrado (null si no hay o no se puede leer), cuentas que se revisan, cuentas que dio QuickMail en la última prueba, tamaño máximo de los PDF
/// y remitentes excluidos.
/// </summary>
public sealed record ConexionQuickMail(string Direccion, string? Token, bool TokenIlegible, IReadOnlyList<string> CuentasRevisadas,
    IReadOnlyList<CuentaQuickMail> CuentasConocidas, int TamanoMaximoMiB, IReadOnlyList<string> RemitentesExcluidos)
{
    public const int TamanoPorDefectoMiB = 5;

    public static ConexionQuickMail Vacia { get; } = new(ClienteMcpQuickMail.DireccionPorDefecto, null, false, [], [], TamanoPorDefectoMiB, []);

    /// <summary>Texto de una cuenta revisada: el correo que dio QuickMail o, si ya no lo da, su identificador.</summary>
    public string TextoCuenta(string id) => CuentasConocidas.FirstOrDefault(c => c.Id == id)?.Texto ?? id;
}

/// <summary>Lectura y escritura de ConexionesQuickMail y RemitentesCorreoExcluidos (tablas de integraciones/eudora-quickmail).</summary>
public static class RepositorioConexionQuickMail
{
    internal const string Tabla = "ConexionesQuickMail";
    internal const string TablaRemitentes = "RemitentesCorreoExcluidos";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>La conexión guardada de la sociedad; sin fila, <see cref="ConexionQuickMail.Vacia"/> (con los remitentes, si los hay).</summary>
    public static async Task<(ConexionQuickMail Conexion, bool Existe)> LeerAsync(ISesionDatos s, string idSociedad)
    {
        var fila = await s.ConsultarPrimeroAsync(
            $"SELECT Direccion, TokenProtegido, CuentasRevisadas, CuentasConocidas, TamanoMaximoMiB FROM {Tabla} WHERE IdSociedad = ?",
            r => (Direccion: r.Texto("Direccion"), Token: r.Texto("TokenProtegido"), Revisadas: r.Texto("CuentasRevisadas"), Conocidas: r.Texto("CuentasConocidas"),
                Tamano: r.EsNulo("TamanoMaximoMiB") ? (int?)null : r.Entero("TamanoMaximoMiB")), idSociedad);
        var remitentes = await RemitentesAsync(s, idSociedad);
        if (fila.Direccion is null && fila.Token is null && fila.Revisadas is null && fila.Conocidas is null && fila.Tamano is null)
        {
            var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", idSociedad), CultureInfo.InvariantCulture) > 0;
            return (ConexionQuickMail.Vacia with { RemitentesExcluidos = remitentes }, existe);
        }
        var token = SecretoProtegido.Desproteger(fila.Token);
        return (new ConexionQuickMail(
            string.IsNullOrWhiteSpace(fila.Direccion) ? ClienteMcpQuickMail.DireccionPorDefecto : fila.Direccion.Trim(),
            token, !string.IsNullOrWhiteSpace(fila.Token) && token is null,
            Lista(fila.Revisadas), Cuentas(fila.Conocidas),
            fila.Tamano is int t and > 0 ? t : ConexionQuickMail.TamanoPorDefectoMiB, remitentes), true);
    }

    /// <summary>Remitentes excluidos de la sociedad, en minúsculas y por orden alfabético.</summary>
    public static async Task<IReadOnlyList<string>> RemitentesAsync(ISesionDatos s, string idSociedad) =>
        await s.ConsultarAsync($"SELECT Remitente FROM {TablaRemitentes} WHERE IdSociedad = ? ORDER BY Remitente", r => (r.Texto("Remitente") ?? "").Trim().ToLowerInvariant(), idSociedad);

    internal static IReadOnlyList<string> Lista(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<string>>(json, Json)?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList() ?? []; }
        catch (JsonException) { return []; }
    }

    internal static IReadOnlyList<CuentaQuickMail> Cuentas(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<CuentaQuickMail>>(json, Json)?.Where(c => !string.IsNullOrWhiteSpace(c.Id)).ToList() ?? []; }
        catch (JsonException) { return []; }
    }

    internal static string AJson(IEnumerable<string> lista) => JsonSerializer.Serialize(lista.ToList(), Json);
    internal static string AJson(IEnumerable<CuentaQuickMail> cuentas) => JsonSerializer.Serialize(cuentas.ToList(), Json);

    /// <summary>Guarda las cuentas que ha dado QuickMail (prueba de la conexión), creando la fila si no la hay.</summary>
    public static async Task GuardarCuentasConocidasAsync(ISesionDatos s, string idSociedad, IReadOnlyList<CuentaQuickMail> cuentas)
    {
        var existe = Convert.ToInt32(await s.EscalarAsync($"SELECT COUNT(*) FROM {Tabla} WHERE IdSociedad = ?", idSociedad), CultureInfo.InvariantCulture) > 0;
        if (!existe) await s.EjecutarAsync($"INSERT INTO {Tabla} (IdSociedad, Direccion) VALUES (?, ?)", idSociedad, ClienteMcpQuickMail.DireccionPorDefecto);
        await s.EjecutarAsync($"UPDATE {Tabla} SET CuentasConocidas = ? WHERE IdSociedad = ?", AJson(cuentas), idSociedad);
    }
}
