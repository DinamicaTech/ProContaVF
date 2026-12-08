using ProConta.Compras.Integraciones;
using ProConta.Nucleo.Resultados;

namespace ProConta.Compras.FacturasCorreo;

/// <summary>
/// Los fallos al hablar con QuickMail en palabras del operador (regla «Mensajes de error»): qué ha pasado, por qué y qué hacer. Nunca el texto técnico
/// de la excepción.
/// </summary>
public static class ErroresQuickMail
{
    public const string RutaConexion = "Parámetros y tablas › Integraciones › «Eudora QuickMail»";

    public static Error Explicar(Exception ex, string? contexto = null) => Base(ex, contexto) with { DetalleTecnico = ex.GetType().Name + ": " + ex.Message };

    private static Error Base(Exception ex, string? contexto) => ex switch
    {
        ExcepcionQuickMail { Fallo: FalloQuickMail.SinConexion } => new Error("QuickMail.SinConexion",
            "No puedo hablar con Eudora QuickMail.", contexto,
            "No está abierto o tiene desactivado el acceso web privado, así que no sé qué PDF han llegado por correo.",
            $"Abre QuickMail y activa Herramientas › Acceso web privado; después pulsa «Buscar de nuevo». Si sigue, revisa la dirección en {RutaConexion}."),
        ExcepcionQuickMail { Fallo: FalloQuickMail.TokenNoValido } => new Error("QuickMail.TokenNoValido",
            "QuickMail no acepta el token guardado.", contexto,
            "El token de lectura ha cambiado (se ha rotado en QuickMail) o se copió mal.",
            $"En QuickMail, Herramientas › Acceso web privado › «Copiar token de lectura MCP»; pégalo en {RutaConexion} › «Token de lectura», guarda y vuelve a intentarlo."),
        ExcepcionQuickMail { Fallo: FalloQuickMail.ErrorHerramienta } => new Error("QuickMail.Error",
            "QuickMail no ha podido hacer lo que le he pedido.", contexto,
            "QuickMail ha respondido con un error (por ejemplo, el correo o el adjunto ya no están en esa carpeta).",
            "Pulsa «Buscar de nuevo» para leer otra vez los correos; si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte."),
        ExcepcionQuickMail => new Error("QuickMail.RespuestaNoValida",
            "Lo que responde en la dirección de QuickMail no es su servidor MCP.", contexto,
            "La dirección guardada no es la del MCP de QuickMail o la versión de QuickMail no es compatible.",
            $"Copia de nuevo la dirección en QuickMail (Herramientas › Acceso web privado › «Copiar dirección MCP local (solo lectura)») y pégala en {RutaConexion}."),
        ArgumentException => new Error("QuickMail.DireccionNoValida",
            "La dirección del MCP de QuickMail guardada no es válida.", contexto, null,
            $"Escríbela en {RutaConexion}: normalmente es {ClienteMcpQuickMail.DireccionPorDefecto}."),
        _ => new Error("QuickMail.Inesperado", "Ha fallado algo inesperado al hablar con QuickMail.", contexto, null,
            "Vuelve a intentarlo; si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte."),
    };
}
