using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;

namespace ProConta.WhatsApp;

/// <summary>El WhatsApp con la gente de la casa (integraciones/avaibook), sobre el servicio de WhatsApp, en el programa y en el agente.</summary>
public sealed class WhatsAppCasa(ServicioWhatsApp servicio) : IWhatsAppCasa
{
    public async Task<bool> DisponibleAsync(string idSociedad) => (await servicio.ConexionAsync(idSociedad))?.PuedeEnviar == true;

    public async Task<Resultado<string>> EnviarAvisoAsync(string idSociedad, int idTercero, string plantilla, IReadOnlyList<string> valores, string tipoOrigen,
        string operador, CancellationToken cancelacion = default)
    {
        var r = await servicio.EnviarAvisoAsync(idSociedad, idTercero, plantilla, valores, tipoOrigen, null, operador, ct: cancelacion);
        return r.EsCorrecto ? Resultado<string>.Correcto($"WhatsApp a {ConversacionWhatsApp.MovilVisible(r.Valor.Movil)}") : Resultado<string>.Fallo(r.Errores);
    }

    public async Task<Resultado<string>> ResponderAsync(string idSociedad, string movil, string texto, string operador, CancellationToken cancelacion = default)
    {
        var r = await servicio.EnviarTextoAsync(idSociedad, movil, texto, operador, cancelacion);
        return r.EsCorrecto ? Resultado<string>.Correcto($"WhatsApp a {ConversacionWhatsApp.MovilVisible(movil)}") : Resultado<string>.Fallo(r.Errores);
    }

    public async Task<IReadOnlyList<string>> MovilesAsync(int idTercero) => (await servicio.MovilesAsync(idTercero)).Select(m => m.Movil).ToList();

    public async Task<Resultado> RecogerAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var r = await servicio.RecogerAsync(idSociedad, cancelacion);
        return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
    }

    /// <summary>
    /// Las claves de Integraciones › «AWS» de la sociedad (tabla ConexionesAws), para el agente, que no carga Compras; null si no hay o no se pueden
    /// descifrar (entonces no se recoge nada).
    /// </summary>
    public static Func<string, Task<CredencialesAwsWhatsApp?>> CredencialesAws(IBaseDatos bd) => async idSociedad =>
    {
        var fila = await bd.EjecutarAsync(s => s.LeerEsquema().ExisteTabla("ConexionesAws")
            ? s.ConsultarPrimeroAsync("SELECT Region, ClaveAcceso, SecretoProtegido FROM ConexionesAws WHERE IdSociedad = ?",
                f => (Region: f.Texto("Region"), Clave: f.Texto("ClaveAcceso"), Secreto: f.Texto("SecretoProtegido")), idSociedad)
            : Task.FromResult<(string? Region, string? Clave, string? Secreto)>(default));
        if (string.IsNullOrWhiteSpace(fila.Clave) || string.IsNullOrWhiteSpace(fila.Region)) return null;
        return SecretoProtegido.Desproteger(fila.Secreto) is { Length: > 0 } secreto ? new CredencialesAwsWhatsApp(fila.Region.Trim(), fila.Clave.Trim(), secreto) : null;
    };
}
