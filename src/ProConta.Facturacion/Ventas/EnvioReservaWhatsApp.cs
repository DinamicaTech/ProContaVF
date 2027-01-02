using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Mensajeria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Ventas;

/// <summary>
/// El enlace de la tasa y el código de acceso van por Avaibook y, si la reserva tiene móvil de WhatsApp, también por WhatsApp a la vez
/// (integraciones/whatsapp E5; propietario 2026-12-27 09:04: el chat de Avaibook deja constancia si hay una incidencia).
/// </summary>
public static class EnvioReservaWhatsApp
{
    public const string PlantillaEnlaceTasa = "enlace_tasa_turistica";
    /// <summary>
    /// El código de acceso va en dos mensajes seguidos (propietario 2027-01-02 11:15 «Dos mensajes seguidos» y 11:57): estancia_lista (Utilidad) explica
    /// cómo entrar sin el número, y codigo_puerta (Autenticación, texto fijo de Meta) lleva solo los dígitos: Meta rechaza cualquier código de acceso como Utilidad.
    /// </summary>
    public const string PlantillaCodigoAcceso = "estancia_lista";
    public const string PlantillaCodigoPuerta = "codigo_puerta";
    public const string PlantillaContacto = "contacto_reserva_llegada";
    public const string OrigenEnlaceTasa = "EnlaceTasa";
    public const string OrigenCodigoAcceso = "CodigoAcceso";
    public const string OrigenContacto = "Reserva";

    /// <summary>Resultado de un envío por los dos canales: si salió por cada uno y el texto para el operador.</summary>
    public sealed record Canales(bool PorAvaibook, bool PorWhatsApp, string Texto)
    {
        public bool Alguno => PorAvaibook || PorWhatsApp;
    }

    /// <summary>
    /// Manda por WhatsApp si hay con qué (servicio y móvil); null si no toca. El nombre del huésped va en el primer hueco: sin nombre, «huésped».
    /// </summary>
    internal static async Task<Resultado<string>?> EnviarAsync(IEnvioWhatsAppReservas? whatsApp, string idSociedad, int idVenta, string? movil,
        string plantilla, IReadOnlyList<string> valores, string origen, string operador, CancellationToken cancelacion)
    {
        if (whatsApp is null || string.IsNullOrWhiteSpace(movil) || !await whatsApp.DisponibleAsync(idSociedad)) return null;
        return await whatsApp.EnviarPlantillaAsync(idSociedad, idVenta, movil, plantilla, valores, origen, operador, cancelacion);
    }

    /// <summary>
    /// Une los dos WhatsApp del código (estancia_lista y codigo_puerta): cuenta como enviado si han salido los dígitos; si solo falta la explicación, se dice.
    /// Si los dígitos no han salido, es un fallo aunque haya salido el aviso de la estancia.
    /// </summary>
    internal static Resultado<string>? JuntarCodigo(Resultado<string>? explicacion, Resultado<string>? codigo)
    {
        if (codigo is null) return explicacion is { EsCorrecto: false } ? explicacion : null;
        if (codigo.EsCorrecto)
            return explicacion is { EsCorrecto: false } e
                ? Resultado<string>.Correcto($"{codigo.Valor} (solo los dígitos; el aviso de la estancia no ha salido: {e.Errores[0].Mensaje})")
                : codigo;
        var f = codigo.Errores[0];
        var antes = explicacion is { EsCorrecto: true } ? "Ha salido el aviso de la estancia, pero no los dígitos. " : "";
        return Resultado<string>.Fallo(new Error(f.Codigo, antes + f.Mensaje, f.RegistroAfectado, f.Causa, f.AccionCorrectora));
    }

    /// <summary>El texto del resultado: por dónde ha salido y, si un canal ha fallado, por qué.</summary>
    internal static Canales Juntar(Error? errorAvaibook, Resultado<string>? whatsApp)
    {
        var porAvaibook = errorAvaibook is null;
        var porWhatsApp = whatsApp is { EsCorrecto: true };
        var partes = new List<string>();
        if (porAvaibook && porWhatsApp) partes.Add($"Enviado por Avaibook y por {whatsApp!.Valor}.");
        else if (porAvaibook) partes.Add("Enviado por Avaibook.");
        else if (porWhatsApp) partes.Add($"Enviado por {whatsApp!.Valor}; por Avaibook no: {errorAvaibook!.Mensaje}");
        if (whatsApp is { EsCorrecto: false } f) partes.Add($"Por WhatsApp no ha salido: {f.Errores[0].Mensaje} {f.Errores[0].AccionCorrectora}".TrimEnd());
        return new Canales(porAvaibook, porWhatsApp, string.Join(" ", partes));
    }

    /// <summary>Nombre de la sociedad, para firmar los mensajes.</summary>
    internal static async Task<string> EmpresaAsync(ISesionDatos s, string idSociedad) =>
        (await s.EscalarAsync("SELECT Nombre FROM Sociedades WHERE IdSociedad = ?", idSociedad) as string ?? "").Trim();

    internal static string Huesped(string? titular) => string.IsNullOrWhiteSpace(titular) ? "huésped" : titular.Trim();
}
