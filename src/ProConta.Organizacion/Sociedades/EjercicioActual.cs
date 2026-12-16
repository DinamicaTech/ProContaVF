namespace ProConta.Organizacion.Sociedades;

/// <summary>Qué aviso necesita el ejercicio de trabajo frente al ejercicio actual de su sociedad (usabilidad 2026-11-29, criterio 2026-12-16).</summary>
public enum TipoAvisoEjercicio
{
    /// <summary>Es el ejercicio actual (o la sociedad no tiene ninguno abierto y el de trabajo no está cerrado): sin aviso.</summary>
    Ninguno,
    /// <summary>Ejercicio abierto distinto del actual: lo que se grabe va a él (franja amarilla).</summary>
    OtroAbierto,
    /// <summary>Ejercicio cerrado: solo consulta (franja gris).</summary>
    Cerrado,
}

/// <summary>
/// Aviso para la cabecera: el tipo y el ejercicio actual al que se puede volver (null si la sociedad no tiene ninguno abierto).
/// <paramref name="EsDelAnioEnCurso"/> dice si el actual es el ejercicio abierto del año de hoy (si no, es el último abierto).
/// </summary>
public sealed record AvisoEjercicio(TipoAvisoEjercicio Tipo, SociedadEjercicio? Actual, bool EsDelAnioEnCurso = false);

/// <summary>
/// Regla del «ejercicio actual» (usabilidad 2026-12-16, opción a del propietario, que sustituye a la del 2026-11-29): es el ejercicio
/// abierto del año de hoy; si la sociedad no tiene ese ejercicio o está cerrado, el último abierto (el de año más alto que no está
/// cerrado). Así, con el ejercicio siguiente ya abierto en diciembre, el del año en curso no avisa. Trabajar en otro abierto o en
/// uno cerrado se avisa en la cabecera.
/// </summary>
public static class EjercicioActual
{
    /// <summary>El ejercicio abierto del año <paramref name="anioEnCurso"/>; si no lo hay, el último abierto; null si todos están cerrados o no hay ninguno.</summary>
    public static SociedadEjercicio? Determinar(IEnumerable<SociedadEjercicio> ejercicios, int anioEnCurso)
    {
        var abiertos = ejercicios.Where(e => !e.Cerrado).OrderByDescending(e => e.Ejercicio).ThenByDescending(e => e.IdSociedadEjercicio).ToList();
        return abiertos.FirstOrDefault(e => e.Ejercicio == anioEnCurso) ?? abiertos.FirstOrDefault();
    }

    /// <summary>El aviso que corresponde al ejercicio de trabajo, dados todos los ejercicios de su sociedad y el año de hoy.</summary>
    public static AvisoEjercicio Evaluar(int idSociedadEjercicioTrabajo, IEnumerable<SociedadEjercicio> ejerciciosSociedad, int anioEnCurso)
    {
        var lista = ejerciciosSociedad.ToList();
        var actual = Determinar(lista, anioEnCurso);
        var delAnio = actual?.Ejercicio == anioEnCurso;
        var trabajo = lista.FirstOrDefault(e => e.IdSociedadEjercicio == idSociedadEjercicioTrabajo);
        if (trabajo is null) return new AvisoEjercicio(TipoAvisoEjercicio.Ninguno, actual, delAnio);
        if (trabajo.Cerrado) return new AvisoEjercicio(TipoAvisoEjercicio.Cerrado, actual, delAnio);
        return actual is null || actual.IdSociedadEjercicio == trabajo.IdSociedadEjercicio
            ? new AvisoEjercicio(TipoAvisoEjercicio.Ninguno, actual, delAnio)
            : new AvisoEjercicio(TipoAvisoEjercicio.OtroAbierto, actual, delAnio);
    }
}
