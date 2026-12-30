using System.Globalization;
using System.Net.Http;
using ProConta.Automatizaciones;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;
using ProConta.Organizacion.Sociedades;

namespace ProConta.Informes.MayorWeb;

/// <summary>
/// Automatización «Publicar el Mayor (web)» (informes/mayor-interactivo/publicacion-automatica, propietario 2026-12-30 14:17): mantiene al día
/// la página del mayor interactivo de la gestoría. Cada hora mira si la contabilidad ha cambiado desde la última publicación, manual o
/// automática (comparando la huella de los datos, <see cref="GeneradorMayorWeb.Huella"/>), y solo entonces la publica, con la misma conexión y
/// la misma clave que Informes › «Publicar Mayor (web)», así que el enlace de la gestoría no cambia. Publica el año en curso y el anterior (opción
/// a): si el año en curso aún no tiene ejercicio, el último ejercicio anterior que haya y el suyo anterior. Nace apagada; es automática sin
/// «Preparar y avisar», porque cada publicación sustituye a la anterior y no se envía nada a nadie.
/// </summary>
public sealed class AccionPublicarMayorWeb(IBaseDatos bd, ServicioMayorWeb servicio) : IAccionAutomatizada
{
    public const string CodigoAccion = "MAYORWEB";

    // Lo leído en PendienteAsync, para no volver a leer la contabilidad al publicar en la misma ejecución.
    private (string Sociedad, int Ejercicio, string Empresa, ContabilidadWeb Datos)? _leido;

    /// <summary>La acción con lo que necesita, para el agente y la pantalla de Automatizaciones.</summary>
    public static AccionPublicarMayorWeb Crear(IBaseDatos bd, HttpClient http) => new(bd, new ServicioMayorWeb(bd, new PublicadorGitHubPages(http)));

    public string Codigo => CodigoAccion;
    public string Nombre => "Publicar el Mayor (web)";
    public string Descripcion =>
        "Vuelve a publicar la página del Mayor interactivo de la gestoría, con el año en curso y el anterior, cuando la contabilidad ha cambiado desde la última publicación. El enlace y la clave no cambian.";

    /// <summary>No envía nada a nadie y cada publicación sustituye a la anterior: sin «Preparar y avisar».</summary>
    public bool EmiteOEnvia(string? parametros) => false;

    /// <summary>Apagada, cada hora, correo solo si falla (propietario 2026-12-30 14:17).</summary>
    public ConfiguracionAccion PorDefecto { get; } = new(NivelAutomatizacion.Apagada, new Horario(TipoHorario.CadaHora), false);

    public async Task<Pendiente?> PendienteAsync(ContextoAccion c, CancellationToken cancelacion)
    {
        _leido = null;
        var conexion = await servicio.ConexionAsync(c.IdSociedad);
        // Sin conexión o sin token, la ejecución acaba en fallo con el motivo (EjecutarAsync): la acción está activada y no puede hacer su trabajo.
        if (!ServicioMayorWeb.Credenciales(conexion).EsCorrecto) return new Pendiente("Falta la conexión con GitHub", [], 0);
        if (await EjercicioAsync(c) is not int ejercicio) return null; // la sociedad aún no tiene ningún ejercicio: nada que publicar
        var empresa = (await new ServicioSociedadesAccess(bd).ListarSociedadesAsync()).FirstOrDefault(s => s.IdSociedad == c.IdSociedad)?.RazonSocial ?? c.IdSociedad;
        var datos = await servicio.LeerAsync(c.IdSociedad, ejercicio, empresa, cancelacion);
        if (string.Equals(GeneradorMayorWeb.Huella(datos), conexion!.HuellaPublicada, StringComparison.OrdinalIgnoreCase)) return null;
        _leido = (c.IdSociedad, ejercicio, empresa, datos);
        var anios = string.Join(" y ", datos.Ejercicios.Select(e => e.Anio.ToString(CultureInfo.InvariantCulture)));
        return new Pendiente(conexion.HuellaPublicada is null ? $"Publicar {anios} por primera vez" : $"La contabilidad de {anios} ha cambiado desde la última publicación", []);
    }

    /// <summary>Nunca se llama: la acción no emite ni envía nada.</summary>
    public Task<ResultadoAccion> PrepararAsync(ContextoAccion c, Pendiente pendiente, CancellationToken cancelacion) => EjecutarAsync(c, pendiente, null, cancelacion);

    public async Task<ResultadoAccion> EjecutarAsync(ContextoAccion c, Pendiente? pendiente, string? preparado, CancellationToken cancelacion)
    {
        if (_leido is not { } l || l.Sociedad != c.IdSociedad)
        {
            // Sin lectura previa (o la de otra sociedad): la falta de conexión, o se vuelve a mirar.
            var conexion = await servicio.ConexionAsync(c.IdSociedad);
            if (ServicioMayorWeb.Credenciales(conexion) is { EsCorrecto: false } cred) return Fallo(cred.Errores);
            if (await PendienteAsync(c, cancelacion) is null || _leido is not { } nuevo) return ResultadoAccion.Hecho("La página ya estaba al día");
            l = nuevo;
        }
        _leido = null;
        var r = await servicio.PublicarAsync(l.Sociedad, l.Ejercicio, l.Empresa, c.Actor, l.Datos, null, cancelacion);
        if (!r.EsCorrecto) return Fallo(r.Errores);
        // Sin el enlace con la clave: el historial y el correo de resumen no deben llevarla.
        return ResultadoAccion.Hecho($"Mayor publicado: {r.Valor.Texto}", $"Página: {r.Valor.Url}",
            r.Valor.Publicada ? "La página en línea ya enseña esta versión." : "La página aún se estaba publicando: en unos minutos enseñará esta versión.");
    }

    /// <summary>El año en curso si la sociedad lo tiene; si no, el último ejercicio anterior; null si no tiene ninguno.</summary>
    private async Task<int?> EjercicioAsync(ContextoAccion c) =>
        await bd.EjecutarAsync(s => s.EscalarAsync("SELECT MAX(Ejercicio) FROM SociedadesEjercicios WHERE IdSociedad = ? AND Ejercicio <= ?", c.IdSociedad, c.Ahora.Year))
            is { } v and not DBNull ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;

    private static ResultadoAccion Fallo(IReadOnlyList<Error> errores)
    {
        var e = errores.FirstOrDefault() ?? new Error("MayorWeb.Fallo", "No se ha podido publicar el mayor.");
        return ResultadoAccion.Fallido(new FalloAccion(e.Mensaje, e.Causa ?? "GitHub no ha aceptado la publicación.",
            e.AccionCorrectora ?? $"Revisa la conexión en {ServicioMayorWeb.RutaConexion} y pulsa «Probar la conexión»."));
    }
}
