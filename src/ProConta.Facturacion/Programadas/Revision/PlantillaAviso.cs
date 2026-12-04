using System.Globalization;
using ProConta.Datos.Persistencia;

namespace ProConta.Facturacion.Programadas.Revision;

/// <summary>
/// Plantilla del aviso de revisión de renta de una empresa (PlantillasAvisoRevision; Parámetros y tablas › Facturación › «Aviso de
/// revisión de renta»): asunto y cuerpo del correo y texto corto para avisar a mano. Los marcadores van entre %.
/// </summary>
public sealed record PlantillaAviso(string Asunto, string Cuerpo, string TextoCorto)
{
    public const string Marcadores = "%CLIENTE%, %INMUEBLE%, %INDICE%, %MESINDICE%, %PORCENTAJE%, %RENTAACTUAL%, %RENTANUEVA%, %FECHAEFECTO% y %EMPRESA%";

    /// <summary>La del programa (la de la maqueta v2), para la empresa que no tiene la suya.</summary>
    public static PlantillaAviso Predeterminada { get; } = new(
        "Actualización de la renta de %INMUEBLE%",
        "Estimado/a %CLIENTE%:\n\n" +
        "Le informamos de que, según lo previsto en su contrato de arrendamiento de %INMUEBLE%, la renta se actualiza anualmente con el %INDICE% publicado por el INE.\n\n" +
        "Último índice publicado (%MESINDICE%): %PORCENTAJE%\n" +
        "Renta actual: %RENTAACTUAL% (sin IVA)\n" +
        "Renta a partir del %FECHAEFECTO%: %RENTANUEVA% (sin IVA)\n\n" +
        "La nueva renta se aplicará a partir del recibo de %FECHAEFECTO%.\n\n" +
        "Atentamente,\n%EMPRESA%",
        "Hola, %CLIENTE%. Te informamos de que, según tu contrato, la renta de %INMUEBLE% se actualiza con el %INDICE% (%MESINDICE%: %PORCENTAJE%). " +
        "A partir del %FECHAEFECTO% pasa de %RENTAACTUAL% a %RENTANUEVA%. Gracias.");

    /// <summary>Sustituye los marcadores conocidos; los demás quedan tal cual.</summary>
    public static string Rellenar(string texto, IReadOnlyDictionary<string, string> valores)
    {
        foreach (var (clave, valor) in valores) texto = texto.Replace($"%{clave}%", valor, StringComparison.OrdinalIgnoreCase);
        return texto;
    }

    /// <summary>La de la empresa o, si no tiene, la del programa.</summary>
    public static Task<PlantillaAviso> LeerAsync(IBaseDatos bd, string idSociedad) =>
        bd.EjecutarAsync(async s => await s.ConsultarPrimeroAsync("SELECT Asunto, Cuerpo, TextoCorto FROM PlantillasAvisoRevision WHERE IdSociedad = ?",
            f => new PlantillaAviso(f.Texto("Asunto") ?? Predeterminada.Asunto, f.Texto("Cuerpo") ?? Predeterminada.Cuerpo, f.Texto("TextoCorto") ?? Predeterminada.TextoCorto),
            idSociedad) ?? Predeterminada);

    /// <summary>Valores de los marcadores de una revisión.</summary>
    public static IReadOnlyDictionary<string, string> Valores(string cliente, string inmueble, string indice, DateTime? mesIndice, decimal? porcentaje,
        decimal rentaActual, decimal rentaNueva, DateTime efecto, string empresa)
    {
        var es = CultureInfo.GetCultureInfo("es-ES");
        return new Dictionary<string, string>
        {
            ["CLIENTE"] = cliente,
            ["INMUEBLE"] = inmueble,
            ["INDICE"] = IndicesRevision.Nombre(indice),
            ["MESINDICE"] = mesIndice is DateTime m ? CalculoRevision.TextoMes(m) : "escrito a mano",
            ["PORCENTAJE"] = porcentaje is decimal p ? p.ToString("0.0#", es) + " %" : "—",
            ["RENTAACTUAL"] = rentaActual.ToString("#,##0.00", es) + " €",
            ["RENTANUEVA"] = rentaNueva.ToString("#,##0.00", es) + " €",
            ["FECHAEFECTO"] = efecto.ToString("dd/MM/yyyy", es),
            ["EMPRESA"] = empresa,
        };
    }
}
