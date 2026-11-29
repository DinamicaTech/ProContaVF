namespace ProConta.Mantenimiento.Atajos;

/// <summary>Dónde se guardan las teclas personalizadas de los atajos (la tabla AtajosTeclado; en las pruebas, memoria).</summary>
public interface IAlmacenAtajos
{
    /// <summary>Las teclas guardadas: id de operativa → tecla (vacía = sin tecla).</summary>
    Task<IReadOnlyDictionary<string, string>> LeerAsync(CancellationToken cancelacion = default);

    /// <summary>Sustituye las teclas guardadas por estas (solo las que difieren de la de por defecto).</summary>
    Task GuardarAsync(IReadOnlyDictionary<string, string> diferencias, CancellationToken cancelacion = default);
}
