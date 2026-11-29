namespace ProConta.Organizacion.Sociedades;

/// <summary>Qué aviso necesita el ejercicio de trabajo frente al ejercicio actual de su sociedad (usabilidad 2026-11-29).</summary>
public enum TipoAvisoEjercicio
{
    /// <summary>Es el ejercicio actual (o la sociedad no tiene ninguno abierto y el de trabajo no está cerrado): sin aviso.</summary>
    Ninguno,
    /// <summary>Ejercicio abierto distinto del actual: lo que se grabe va a él (franja amarilla).</summary>
    OtroAbierto,
    /// <summary>Ejercicio cerrado: solo consulta (franja gris).</summary>
    Cerrado,
}

/// <summary>Aviso para la cabecera: el tipo y el ejercicio actual al que se puede volver (null si la sociedad no tiene ninguno abierto).</summary>
public sealed record AvisoEjercicio(TipoAvisoEjercicio Tipo, SociedadEjercicio? Actual);

/// <summary>
/// Regla del «ejercicio actual» (usabilidad 2026-11-29, respuesta del propietario): es el último ejercicio abierto de la sociedad,
/// el de año más alto que no está cerrado. Trabajar en otro abierto o en uno cerrado se avisa en la cabecera.
/// </summary>
public static class EjercicioActual
{
    /// <summary>El último ejercicio abierto de la sociedad, o null si todos están cerrados o no hay ninguno.</summary>
    public static SociedadEjercicio? Determinar(IEnumerable<SociedadEjercicio> ejercicios) =>
        ejercicios.Where(e => !e.Cerrado).OrderByDescending(e => e.Ejercicio).ThenByDescending(e => e.IdSociedadEjercicio).FirstOrDefault();

    /// <summary>El aviso que corresponde al ejercicio de trabajo, dados todos los ejercicios de su sociedad.</summary>
    public static AvisoEjercicio Evaluar(int idSociedadEjercicioTrabajo, IEnumerable<SociedadEjercicio> ejerciciosSociedad)
    {
        var lista = ejerciciosSociedad.ToList();
        var actual = Determinar(lista);
        var trabajo = lista.FirstOrDefault(e => e.IdSociedadEjercicio == idSociedadEjercicioTrabajo);
        if (trabajo is null) return new AvisoEjercicio(TipoAvisoEjercicio.Ninguno, actual);
        if (trabajo.Cerrado) return new AvisoEjercicio(TipoAvisoEjercicio.Cerrado, actual);
        return actual is null || actual.IdSociedadEjercicio == trabajo.IdSociedadEjercicio
            ? new AvisoEjercicio(TipoAvisoEjercicio.Ninguno, actual)
            : new AvisoEjercicio(TipoAvisoEjercicio.OtroAbierto, actual);
    }
}
