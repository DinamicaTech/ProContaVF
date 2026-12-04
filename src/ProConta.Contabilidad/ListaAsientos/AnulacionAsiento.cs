using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Plantillas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.ListaAsientos;

/// <summary>
/// «Anular…» de un asiento manual (contabilidad/pantalla-de-asientos 2026-12-04 10:57): graba el asiento inverso con la plantilla
/// «Anular asiento» (mismos apuntes con el Debe y el Haber cambiados), en la fecha y con el motivo que da el operador, enlazado con
/// el asiento anulado. Las reglas son las de la plantilla: ni asientos de facturas ni automáticos.
/// </summary>
public sealed class AnulacionAsiento(ServicioPlantillasAsiento plantillas, IMotorAsientos motor)
{
    /// <summary>Clave de serie de la plantilla «Anular asiento».</summary>
    public const string ClavePlantilla = "anular-asiento";

    /// <summary>Graba el asiento que anula <paramref name="idAsiento"/> y devuelve su número.</summary>
    public async Task<Resultado<int>> AnularAsync(int idAsiento, DateTime fecha, string motivo, Actor actor)
    {
        var asiento = await motor.ObtenerAsync(idAsiento);
        if (asiento is null || asiento.Apuntes.Count == 0)
            return Resultado<int>.Fallo(new Error("Asientos.NoExiste", $"El asiento {idAsiento} ya no existe.", $"Asiento {idAsiento}",
                "Otra persona lo ha borrado o regenerado.", "Actualiza la lista con F5."));
        var plantilla = (await plantillas.ListarAsync(asiento.Contexto.IdSociedad))
            .FirstOrDefault(p => string.Equals(p.ClaveSerie, ClavePlantilla, StringComparison.OrdinalIgnoreCase));
        if (plantilla is null)
            return Resultado<int>.Fallo(new Error("Asientos.SinPlantillaAnular", "No encuentro la plantilla «Anular asiento».", asiento.ToString(),
                "Está desactivada o se ha borrado en el mantenimiento de plantillas.", "Actívala o vuelve a ponerla de serie en Contabilidad › Plantillas de asiento."));
        var origen = await plantillas.OrigenApunteAsync(asiento.Apuntes.OrderBy(a => a.Orden).First().IdApunte);
        if (!origen.EsCorrecto) return Resultado<int>.Fallo(origen.Errores);
        if (MotorPlantillas.ComprobarOrigen(plantilla, origen.Valor) is { } error) return Resultado<int>.Fallo(error);
        var propuesta = await plantillas.ProponerAsync(asiento.Contexto, plantilla, origen.Valor, null, fecha.Date);
        if (!propuesta.EsCorrecto) return Resultado<int>.Fallo(propuesta.Errores);
        var grabado = await plantillas.EjecutarAsync(propuesta.Valor, motivo, actor);
        return grabado.EsCorrecto ? Resultado<int>.Correcto(grabado.Valor[0]) : Resultado<int>.Fallo(grabado.Errores);
    }
}
