using System.Globalization;
using System.Text;
using ProConta.Correo;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Automatizaciones;

/// <summary>
/// Responder para ejecutar (plataforma/automatizaciones 2026-12-23 20:11): el correo que contesta a un aviso de lo preparado, con la marca
/// «[AUT &lt;ejecución&gt;-&lt;clave&gt;]» en el asunto, lo ejecuta si su primera línea dice «SÍ» y lo descarta si dice «NO», como los botones del
/// historial. La clave tiene que ser la de esa ejecución y lo preparado tiene que seguir esperando revisión; el permiso del remitente lo mira la
/// recepción de correo («Puede ejecutar automatizaciones»).
/// </summary>
public sealed class RespuestasCorreoAutomatizaciones(MotorAutomatizaciones motor) : IProcesadorRespuestasAutomatizacion
{
    public bool EsRespuesta(string? asunto) => ClaveRespuesta.Leer(asunto) is not null;

    /// <summary>Qué pide la primera línea: true ejecutar, false descartar, null no se entiende.</summary>
    public static bool? Orden(string? primeraLinea)
    {
        var limpia = new string((primeraLinea ?? "").Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Trim().ToUpperInvariant();
        var palabra = new string(limpia.TakeWhile(char.IsLetter).ToArray());
        return palabra switch
        {
            "SI" or "OK" or "YES" or "VALE" or "ENVIAR" or "EJECUTAR" or "ENVIALO" or "ADELANTE" => true,
            "NO" or "DESCARTAR" or "DESCARTALO" or "CANCELAR" => false,
            _ => null,
        };
    }

    public async Task<string> ProcesarAsync(string asunto, string? primeraLinea, string remitente, CancellationToken cancelacion = default)
    {
        if (ClaveRespuesta.Leer(asunto) is not { } marca) return "El asunto no lleva la marca de un aviso: no se ha hecho nada.";
        var linea = await motor.Repositorio.LineaAsync(marca.IdEjecucion, cancelacion);
        if (linea is null || !string.Equals(linea.ClaveRespuesta, marca.Clave, StringComparison.Ordinal))
            return "La marca del asunto no corresponde a ningún aviso pendiente: no se ha hecho nada. Revisa lo preparado en Configuración › Automatizaciones.";
        var accion = motor.Accion(linea.CodigoAccion)?.Nombre ?? linea.CodigoAccion;
        if (!linea.EsperaRevision)
            return $"«{accion}» del {linea.Inicio:dd/MM HH:mm} ya no espera tu revisión ({(linea.EstadoPreparado == EstadoPreparado.Descartado ? "se descartó" : "ya se ejecutó")}" +
                   $"{(linea.OperadorResuelto is { } o ? $" por {o}" : "")}): no se ha hecho nada.";
        var orden = Orden(primeraLinea);
        if (orden is null)
            return $"No he entendido la respuesta «{primeraLinea}»: escribe «SÍ» en la primera línea para ejecutar «{accion}», o «NO» para descartarlo. Sigue esperando tu revisión.";
        var actor = new Actor("Correo " + remitente);
        if (orden == false)
        {
            var d = await motor.DescartarPreparadoAsync(marca.IdEjecucion, actor, cancelacion);
            return d.EsCorrecto ? $"Descartado «{accion}» del {linea.Inicio:dd/MM HH:mm}: no se ha hecho nada. El agente lo volverá a preparar cuando toque."
                : $"No se ha descartado: {d.Errores.FirstOrDefault()?.Mensaje}";
        }
        var r = await motor.EjecutarPreparadoAsync(marca.IdEjecucion, actor, cancelacion);
        if (!r.EsCorrecto) return $"No se ha ejecutado: {r.Errores.FirstOrDefault()?.Mensaje} {r.Errores.FirstOrDefault()?.AccionCorrectora}".Trim();
        var hecho = await motor.Repositorio.UltimaLineaAsync(linea.IdSociedad, linea.CodigoAccion, cancelacion);
        var texto = new StringBuilder($"Ejecutado «{accion}»: {hecho?.Texto ?? r.Valor.ToString()}.");
        if (hecho?.Resultado == ResultadoAutomatizacion.Fallo && hecho.Fallo is { } f) texto.Append($" {f.PorQue} {f.QueHacer}");
        foreach (var d in hecho?.Detalle ?? []) texto.Append(" · ").Append(d);
        return texto.ToString();
    }
}
