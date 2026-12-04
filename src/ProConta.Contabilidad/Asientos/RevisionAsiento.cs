namespace ProConta.Contabilidad.Asientos;

/// <summary>Marca de revisión que se pone a mano a unos asientos (contabilidad/pantalla-de-asientos 2026-12-04 10:57).</summary>
public enum MarcaRevision
{
    /// <summary>Quitar la marca: el asiento vuelve a su estado de entrada.</summary>
    Ninguna = 0,
    /// <summary>Revisado: quita «para revisar».</summary>
    Revisado = 1,
    /// <summary>Marcado para revisar, con una nota opcional: quita el revisado.</summary>
    ParaRevisar = 2,
}

/// <summary>En qué punto de la revisión está un asiento.</summary>
public enum EstadoRevision
{
    /// <summary>Manual, o automático modificado o corregido a mano, sin marca.</summary>
    SinRevisar = 0,
    /// <summary>Marcado como revisado por un operador.</summary>
    Revisado = 1,
    /// <summary>Automático que nadie ha tocado: cuenta como revisado sin marca (regla derivada, no se guarda).</summary>
    RevisadoDeEntrada = 2,
    /// <summary>Marcado para revisar.</summary>
    ParaRevisar = 3,
}

/// <summary>Regla de la revisión de un asiento.</summary>
public static class RevisionAsiento
{
    /// <summary>
    /// El estado de revisión: la marca puesta a mano manda; sin marca, un automático que no se ha modificado ni corregido a mano cuenta
    /// como revisado (contabilidad/pantalla-de-asientos 2026-12-04 10:57, «los automáticos sin tocar cuentan como revisados de entrada»).
    /// </summary>
    public static EstadoRevision Estado(bool esAutomatico, bool modificadoAMano, bool corregidoAMano, string? revisadoPor, string? paraRevisarPor) =>
        !string.IsNullOrWhiteSpace(paraRevisarPor) ? EstadoRevision.ParaRevisar
        : !string.IsNullOrWhiteSpace(revisadoPor) ? EstadoRevision.Revisado
        : esAutomatico && !modificadoAMano && !corregidoAMano ? EstadoRevision.RevisadoDeEntrada
        : EstadoRevision.SinRevisar;

    /// <summary>Si cuenta como revisado (con marca o de entrada).</summary>
    public static bool CuentaComoRevisado(EstadoRevision estado) => estado is EstadoRevision.Revisado or EstadoRevision.RevisadoDeEntrada;
}
