using System.Globalization;
using ProConta.Norma43.Lineas;
using ProConta.UI.Base.Formato;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Una línea N43 en la lista previa de «Aplicar…» o en «Ver las líneas» de una palabra clave.</summary>
/// <param name="QuePasara">Qué le pasará al aplicar (o por qué no cambia); vacío en las listas de solo consulta.</param>
public sealed record FilaRevisionN43(int Id, string Fecha, string Banco, string Concepto, string Importe, string CuentaActual, string CuentaNueva,
    string Estado, string QuePasara, bool NoCambia)
{
    /// <summary>Fila a partir de la línea leída, con la cuenta que tendría y qué le pasará.</summary>
    public static FilaRevisionN43 De(LineaN43 l, string? cuentaNueva = null, string? quePasara = null, bool noCambia = false) =>
        new(l.Id, l.FechaOperacion.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("es-ES")), l.NombreBanco, l.TextoBusqueda,
            Formatos.Importe(l.ImporteFirmado), l.CuentaDestino ?? "—", cuentaNueva ?? "", FiltroLineasN43.TextoEstado(l), quePasara ?? "", noCambia);
}

/// <summary>
/// Lista de líneas N43 que se verían afectadas por una acción de palabras clave (norma43/asignacion-cuentas/guardar-y-aplicar), con «Aplicar»
/// y «Cancelar»; sin texto de aplicar es una lista de solo consulta («Ver las líneas» del recuento).
/// </summary>
public sealed class RevisionLineasN43VM(string titulo, string explicacion, IReadOnlyList<FilaRevisionN43> filas, string? textoAplicar)
{
    public string Titulo { get; } = titulo;
    public string Explicacion { get; } = explicacion;
    public IReadOnlyList<FilaRevisionN43> Filas { get; } = filas;
    /// <summary>Texto del botón que aplica; null en una lista de solo consulta.</summary>
    public string? TextoAplicar { get; } = textoAplicar;
    public bool SoloConsulta => TextoAplicar is null;
    /// <summary>Hay columna de cuenta nueva (en «Aplicar a todas» y «A todas las pendientes»).</summary>
    public bool ConCuentaNueva => Filas.Any(f => f.CuentaNueva.Length > 0);
    public bool ConQuePasara => Filas.Any(f => f.QuePasara.Length > 0);
    public int Cambian => Filas.Count(f => !f.NoCambia);
}
