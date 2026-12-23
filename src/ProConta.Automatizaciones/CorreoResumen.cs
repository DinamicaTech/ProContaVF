using System.Net;
using System.Text;
using ProConta.Correo;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;

namespace ProConta.Automatizaciones;

/// <summary>
/// Asuntos fijos de los correos de resumen (propietario 2026-12-23 09:36 y 10:05): uno por acción y resultado, para poder filtrar el
/// correo con reglas. «[ProContaVF] FALLO» recoge todos los fallos; el nombre de la acción, todo lo suyo.
/// </summary>
public static class AsuntosAutomatizaciones
{
    public static string Hecho(string accion) => $"[ProContaVF] {accion}: hecho";
    public static string Preparado(string accion) => $"[ProContaVF] {accion}: preparado, falta tu revisión";
    public static string Fallo(string accion) => $"[ProContaVF] FALLO · {accion}";

    public static string De(ResultadoAutomatizacion r, string accion) => r switch
    {
        ResultadoAutomatizacion.Fallo => Fallo(accion),
        ResultadoAutomatizacion.Preparado => Preparado(accion),
        _ => Hecho(accion),
    };

    /// <summary>Los asuntos que puede tener una acción: «preparado» solo si emite o envía algo.</summary>
    public static IReadOnlyList<string> Todos(string accion, bool emiteOEnvia) =>
        emiteOEnvia ? [Hecho(accion), Preparado(accion), Fallo(accion)] : [Hecho(accion), Fallo(accion)];
}

/// <summary>Un correo de resumen de una ejecución.</summary>
public sealed record AvisoAutomatizacion(string IdSociedad, string Accion, LineaHistorial Linea);

/// <summary>Envía los correos de resumen. Devuelve lo que se anota en el historial: a quién se ha enviado o por qué no.</summary>
public interface IEmisorAvisos
{
    Task<string> EnviarAsync(AvisoAutomatizacion aviso, CancellationToken cancelacion);
}

/// <summary>
/// Correo de resumen con el motor de correo/envio (propietario 2026-12-23 09:56): a los operadores administradores, desde la cuenta de
/// correo del ejercicio de la sociedad. El agente no tiene ventana, así que lo encola y lo envía en el momento; queda en el registro de
/// correo como cualquier otro. En la copia de pruebas, el desvío del motor de correo lo manda a la dirección de desvío.
/// </summary>
public sealed class EmisorAvisosCorreo(IBaseDatos bd, ITransporteSmtp transporte, IReloj? reloj = null) : IEmisorAvisos
{
    private readonly IReloj _reloj = reloj ?? RelojSistema.Instancia;

    public async Task<string> EnviarAsync(AvisoAutomatizacion aviso, CancellationToken cancelacion)
    {
        var repo = new RepositorioAutomatizaciones(bd);
        var destinatarios = await repo.CorreosAdministradoresAsync(cancelacion);
        if (destinatarios.Count == 0)
            return "Correo no enviado: ningún operador administrador tiene correo. Ponlo en la ficha de su tercero (Datos maestros › Terceros).";
        var ejercicio = await repo.EjercicioCorreoAsync(aviso.IdSociedad, _reloj.Ahora.Year, cancelacion);
        if (ejercicio is null)
            return "Correo no enviado: la sociedad no tiene ningún ejercicio, y es su cuenta de correo la que envía.";
        var (texto, html) = CuerpoResumen.Componer(aviso, ejercicio.Value.NombreSociedad);
        var servicio = new ServicioCorreo(bd, transporte, _reloj);
        var encolado = await servicio.EncolarAsync(new MensajeNuevo
        {
            IdSociedadEjercicio = ejercicio.Value.IdSociedadEjercicio,
            TipoOrigen = "Automatizacion",
            IdOrigen = aviso.Linea.IdEjecucion,
            ReferenciaOrigen = aviso.Accion,
            Destinatarios = destinatarios.Select(d => new Destinatario(TipoDestinatario.Para, d)).ToList(),
            Asunto = AsuntosAutomatizaciones.De(aviso.Linea.Resultado, aviso.Accion),
            CuerpoTexto = texto,
            CuerpoHtml = html,
        }, new Actor(MotorAutomatizaciones.OperadorAgente, EsProceso: true));
        if (!encolado.EsCorrecto)
            return $"Correo no enviado: {encolado.Error!.Mensaje} {encolado.Error.AccionCorrectora}".Trim();
        var r = await servicio.EnviarAhoraAsync(encolado.Valor, cancelacion);
        return r.Estado switch
        {
            EstadoMensaje.Aceptado => $"Correo enviado a {string.Join(", ", destinatarios)}",
            EstadoMensaje.AceptadoEnParte => $"Correo enviado solo a parte de los destinatarios: {r.Explicacion}",
            EstadoMensaje.Pendiente => $"Correo en la cola, se reintentará: {r.Explicacion}",
            _ => $"Correo no enviado ({r.Estado}): {r.Explicacion}",
        };
    }
}

/// <summary>Texto y HTML del correo de resumen, como en la maqueta v1.</summary>
public static class CuerpoResumen
{
    public static (string Texto, string Html) Componer(AvisoAutomatizacion aviso, string sociedad)
    {
        var l = aviso.Linea;
        var cuando = $"{l.Inicio:dd/MM/yyyy HH:mm}";
        var quien = l.Operador == MotorAutomatizaciones.OperadorAgente ? "el agente" : l.Operador;
        var t = new StringBuilder();
        var h = new StringBuilder("<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#16213A\">");
        string E(string s) => WebUtility.HtmlEncode(s);
        t.AppendLine($"{aviso.Accion} · {cuando} · {sociedad} · por {quien}").AppendLine();
        h.Append($"<p><b>{E(aviso.Accion)}</b> · {E(cuando)} · {E(sociedad)} · por {E(quien)}</p>");
        if (l.Resultado == ResultadoAutomatizacion.Fallo && l.Fallo is { } f)
        {
            var intentos = l.Intentos > 1 ? $" Lleva {l.Intentos} intentos." : "";
            t.AppendLine($"Qué ha pasado: {f.QueHaPasado}{intentos}").AppendLine($"Por qué: {f.PorQue}").AppendLine($"Qué hacer: {f.QueHacer}");
            h.Append($"<p><b>Qué ha pasado:</b> {E(f.QueHaPasado + intentos)}<br><b>Por qué:</b> {E(f.PorQue)}<br><b>Qué hacer:</b> {E(f.QueHacer)}</p>");
            if (l.RutaRegistroErrores is { Length: > 0 } ruta)
            {
                t.AppendLine($"Detalle técnico en el registro de errores: {ruta}");
                h.Append($"<p style=\"color:#646A78\">Detalle técnico en el registro de errores: {E(ruta)}</p>");
            }
            t.AppendLine("Si el agente lo vuelve a intentar y sigue fallando por lo mismo, no te llegará otro correo.");
            h.Append("<p style=\"color:#646A78\">Si el agente lo vuelve a intentar y sigue fallando por lo mismo, no te llegará otro correo.</p>");
        }
        else
        {
            var extra = l.Resultado == ResultadoAutomatizacion.Preparado
                ? " No se ha enviado ni emitido nada: abre Configuración › Automatizaciones para revisarlo y ejecutarlo." : "";
            t.AppendLine($"{l.Texto}.{extra}");
            h.Append($"<p>{E(l.Texto)}.{E(extra)}</p>");
            if (l.Detalle.Count > 0)
            {
                foreach (var d in l.Detalle) t.AppendLine($" · {d}");
                h.Append("<ul>").Append(string.Concat(l.Detalle.Select(d => $"<li>{E(d)}</li>"))).Append("</ul>");
            }
        }
        t.AppendLine().Append("Correo automático de ProContaVF. Se configura en Configuración › Automatizaciones.");
        h.Append("<p style=\"color:#646A78;font-size:12px\">Correo automático de ProContaVF. Se configura en Configuración › Automatizaciones.</p></div>");
        return (t.ToString(), h.ToString());
    }
}
