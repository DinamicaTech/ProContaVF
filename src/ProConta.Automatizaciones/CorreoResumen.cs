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
    /// <summary>
    /// Asunto de un aviso: el fijo de su resultado y, en lo preparado con clave, la marca para contestar (<see cref="ClaveRespuesta.Marca"/>) al
    /// final, para que los filtros por asunto sigan valiendo.
    /// </summary>
    public static string De(LineaHistorial l, string accion) =>
        l.Resultado == ResultadoAutomatizacion.Preparado && l.ClaveRespuesta is { Length: > 0 } k && l.IdEjecucion > 0
            ? $"{Preparado(accion)} {ClaveRespuesta.Marca(l.IdEjecucion, k)}" : De(l.Resultado, accion);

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
/// <param name="Destinatarios">Los de la acción («Avisos a» en su configuración); vacío o null, los operadores administradores.</param>
public sealed record AvisoAutomatizacion(string IdSociedad, string Accion, LineaHistorial Linea, IReadOnlyList<string>? Destinatarios = null);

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
        var destinatarios = aviso.Destinatarios is { Count: > 0 } propios ? propios : await repo.CorreosAdministradoresAsync(cancelacion);
        if (destinatarios.Count == 0)
            return "Correo no enviado: ningún operador administrador tiene correo. Ponlo en la ficha de su tercero (Datos maestros › Terceros), o pon a quién avisar en «Configurar…» de la acción.";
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
            Asunto = AsuntosAutomatizaciones.De(aviso.Linea, aviso.Accion),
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
            var preparado = l.Resultado == ResultadoAutomatizacion.Preparado;
            var conClave = preparado && l.ClaveRespuesta is { Length: > 0 };
            var extra = !preparado ? ""
                : conClave ? " No se ha enviado ni emitido nada todavía."
                : " No se ha enviado ni emitido nada: abre Configuración › Automatizaciones para revisarlo y ejecutarlo.";
            t.AppendLine($"{l.Texto}.{extra}");
            h.Append($"<p>{E(l.Texto)}.{E(extra)}</p>");
            if (conClave)
            {
                const string como = "Contesta a este correo con «SÍ» en la primera línea para ejecutarlo, o con «NO» para descartarlo. También puedes hacerlo en Configuración › Automatizaciones.";
                t.AppendLine(como);
                h.Append($"<p style=\"background:#FFF4E5;padding:8px 10px;border-radius:4px\"><b>{E(como)}</b></p>");
            }
            if (l.Detalle.Count > 0)
            {
                // Una línea del detalle puede traer varias (por ejemplo, el mensaje que se enviará): se respetan los saltos.
                foreach (var d in l.Detalle) t.AppendLine($" · {d.Replace("\n", Environment.NewLine + "   ")}");
                h.Append("<ul>").Append(string.Concat(l.Detalle.Select(d => $"<li>{E(d).Replace("\n", "<br>")}</li>"))).Append("</ul>");
            }
        }
        t.AppendLine().Append("Correo automático de ProContaVF. Se configura en Configuración › Automatizaciones.");
        h.Append("<p style=\"color:#646A78;font-size:12px\">Correo automático de ProContaVF. Se configura en Configuración › Automatizaciones.</p></div>");
        return (t.ToString(), h.ToString());
    }
}

/// <summary>
/// Clave para ejecutar lo preparado contestando al aviso (plataforma/automatizaciones 2026-12-23 20:11): el asunto del aviso lleva
/// «[AUT &lt;ejecución&gt;-&lt;clave&gt;]», con una clave aleatoria de 10 caracteres guardada en el historial. Sin la clave no se puede ejecutar nada,
/// y solo vale mientras lo preparado espera revisión.
/// </summary>
public static class ClaveRespuesta
{
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly System.Text.RegularExpressions.Regex Patron =
        new(@"\[AUT\s+(\d{1,9})-([A-Z0-9]{6,16})\]", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static string Nueva() => System.Security.Cryptography.RandomNumberGenerator.GetString(Alfabeto, 10);

    public static string Marca(int idEjecucion, string clave) => $"[AUT {idEjecucion}-{clave}]";

    /// <summary>La ejecución y la clave del asunto de una respuesta («Re: … [AUT 123-K7Q2M9XD4P]»); null si no lleva marca.</summary>
    public static (int IdEjecucion, string Clave)? Leer(string? asunto)
    {
        var m = Patron.Match(asunto ?? "");
        return m.Success && int.TryParse(m.Groups[1].Value, out var id) ? (id, m.Groups[2].Value.ToUpperInvariant()) : null;
    }
}
