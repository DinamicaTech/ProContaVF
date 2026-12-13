using ProConta.Correo;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;

namespace ProConta.Norma43.Importacion;

/// <summary>
/// Extractos Norma 43 recibidos por correo (correo/recepcion, derivado de norma43 2026-11-12): los importa con el mismo motor
/// que la pantalla Bancos. Sin diálogo posible, una cuenta bancaria desconocida deja el adjunto con incidencia: se da de alta
/// importando el fichero desde Bancos, o se da de alta y se vuelve a procesar el mensaje.
/// Antes de importarlo guarda una copia en la carpeta de bancos del ejercicio (norma43/bancos 2026-12-13 13:49), si la hay, para que esa
/// carpeta tenga todos los extractos; un fallo al copiar no impide la importación y se dice en la explicación.
/// </summary>
public sealed class ProcesadorExtractosCorreo(ServicioImportacionN43 servicio, CarpetaBancosN43? carpeta = null) : IProcesadorExtractoBancarioRecibido
{
    public async Task<ResultadoExtractoRecibido> ProcesarAsync(ContextoSociedadEjercicio contexto, string ruta, string nombre, Actor actor, CancellationToken cancelacion = default)
    {
        var contenido = await File.ReadAllBytesAsync(ruta, cancelacion);
        var copia = await CopiarAsync(contexto, contenido, nombre, cancelacion);
        var r = await servicio.ImportarAsync(contexto, contenido, nombre, ruta, actor, null, cancelacion);
        return r.Veredicto switch
        {
            VeredictoImportacion.Importable or VeredictoImportacion.Reactivable or VeredictoImportacion.YaImportado =>
                new ResultadoExtractoRecibido(EstadoAdjuntoRecibido.Procesado, r.Explicacion + copia),
            VeredictoImportacion.CuentasDesconocidas => new ResultadoExtractoRecibido(EstadoAdjuntoRecibido.Error,
                r.Explicacion + " Desde el correo no puedo darlas de alta: importa este fichero en Bancos (está en la carpeta de bancos si se ha podido copiar), donde se ofrece el alta, " +
                "o da de alta la cuenta y vuelve a procesar el mensaje." + copia),
            _ => new ResultadoExtractoRecibido(EstadoAdjuntoRecibido.Error, r.Explicacion + copia),
        };
    }

    private async Task<string> CopiarAsync(ContextoSociedadEjercicio contexto, byte[] contenido, string nombre, CancellationToken cancelacion)
    {
        if (carpeta is null) return "";
        try
        {
            return await carpeta.GuardarCopiaAsync(contexto, contenido, nombre, null, cancelacion) is string copia ? $" Copia en la carpeta de bancos: {copia}." : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return " No he podido guardar la copia en la carpeta de bancos " +
                (ex is UnauthorizedAccessException ? "(no tengo permiso para escribir en ella)" : "(no está disponible o el fichero está abierto en otro programa)") +
                ": guarda el adjunto a mano en esa carpeta desde el correo recibido.";
        }
    }
}
