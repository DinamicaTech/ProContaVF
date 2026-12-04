using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Mantenimiento;

/// <summary>
/// Datos de otro módulo que se ven y se editan dentro de la ficha de un mantenimiento ajeno (plataforma/mantenimiento
/// 2026-11-29): por ejemplo, el certificado de cada empresa, que se guarda en VeriFactuConfiguracion pero se elige en la ficha
/// de Empresas. Sus campos van delante de los del mantenimiento (o del campo <see cref="Antes"/>), en el grupo que declaren; el complemento los lee y los guarda
/// en su propia tabla.
/// </summary>
public interface IComplementoMantenimiento
{
    IReadOnlyList<CampoMantenimiento> Campos { get; }
    IReadOnlyList<AccionMantenimiento> Acciones { get; }
    IReadOnlyList<string> Sinonimos { get; }
    /// <summary>Clave del campo del mantenimiento delante del que van sus campos; null o si no existe, al principio.</summary>
    string? Antes => null;
    /// <summary>Sus campos van al final, detrás de los del mantenimiento (prevalece sobre <see cref="Antes"/>).</summary>
    bool AlFinal => false;

    /// <summary>Añade a cada registro los valores de sus campos (y prepara, si hace falta, las opciones de sus listas).</summary>
    Task CompletarAsync(IReadOnlyList<RegistroMantenimiento> registros, ContextoMantenimiento contexto);

    /// <summary>Guarda sus campos para el registro <paramref name="clave"/>, ya guardado en su tabla.</summary>
    Task<Resultado> GuardarAsync(object clave, RegistroMantenimiento registro, ContextoMantenimiento contexto);

    Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto);

    /// <summary>
    /// Propuesta de una acción <see cref="AccionMantenimiento.ConPropuesta"/> del complemento: lo que se va a hacer, para que el operador lo
    /// confirme. Por defecto, la pregunta genérica «¿Ejecuto…?».
    /// </summary>
    Task<Resultado<ResultadoAccion>> ProponerAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        Task.FromResult(Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"¿Ejecuto «{Acciones.First(a => a.Clave == accion).Texto}»?")));
}

/// <summary>
/// Un mantenimiento con un complemento: todo lo delega en el mantenimiento original y le suma los campos, las acciones y el
/// guardado del complemento. El registro se guarda primero en su tabla y después el complemento; si este falla, el registro
/// queda guardado y el error dice qué parte faltó.
/// </summary>
public sealed class ProveedorConComplemento(IProveedorMantenimiento original, IComplementoMantenimiento complemento) : IProveedorMantenimiento
{
    public IProveedorMantenimiento Original => original;

    public string Clave => original.Clave;
    public string Titulo => original.Titulo;
    public string Categoria => original.Categoria;
    public string Finalidad => original.Finalidad;
    public AmbitoMantenimiento Ambito => original.Ambito;
    public Cardinalidad Cardinalidad => original.Cardinalidad;
    public bool PermiteAlta => original.PermiteAlta;
    public bool PermiteBaja => original.PermiteBaja;
    public string? MotivoSoloConsulta => original.MotivoSoloConsulta;
    public string NombreRegistro => original.NombreRegistro;
    public IReadOnlyList<string> Sinonimos => [.. original.Sinonimos, .. complemento.Sinonimos];
    public IReadOnlyList<GrupoCampos> Grupos => original.Grupos;
    public IReadOnlyList<CampoMantenimiento> Campos
    {
        get
        {
            var campos = original.Campos.ToList();
            if (complemento.AlFinal) return [.. campos, .. complemento.Campos];
            var i = complemento.Antes is { } antes ? campos.FindIndex(c => string.Equals(c.Clave, antes, StringComparison.OrdinalIgnoreCase)) : -1;
            campos.InsertRange(Math.Max(i, 0), complemento.Campos);
            return campos;
        }
    }
    public IReadOnlyList<ColumnaLista> Columnas => original.Columnas;
    public IReadOnlyList<AccionMantenimiento> Acciones => [.. complemento.Acciones, .. original.Acciones];

    private bool EsDelComplemento(string accion) => complemento.Acciones.Any(a => a.Clave == accion);

    public async Task<IReadOnlyList<RegistroMantenimiento>> ListarAsync(ContextoMantenimiento contexto)
    {
        var registros = await original.ListarAsync(contexto);
        await complemento.CompletarAsync(registros, contexto);
        return registros;
    }

    public async Task<RegistroMantenimiento> NuevoAsync(ContextoMantenimiento contexto)
    {
        var r = await original.NuevoAsync(contexto);
        await complemento.CompletarAsync([r], contexto);
        return r;
    }

    public IReadOnlyList<ErrorCampo> Validar(RegistroMantenimiento registro) => original.Validar(registro);

    public async Task<Resultado<RegistroMantenimiento>> GuardarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto)
    {
        var guardado = await original.GuardarAsync(registro, contexto);
        if (!guardado.EsCorrecto) return guardado;
        var clave = guardado.Valor.Clave ?? registro.Clave;
        if (clave is not null)
        {
            var extra = await complemento.GuardarAsync(clave, registro, contexto);
            if (!extra.EsCorrecto) return Resultado<RegistroMantenimiento>.Fallo(extra.Errores);
        }
        await complemento.CompletarAsync([guardado.Valor], contexto);
        return guardado;
    }

    public Task<Resultado> EliminarAsync(RegistroMantenimiento registro, ContextoMantenimiento contexto) => original.EliminarAsync(registro, contexto);

    public Task<Resultado<ResultadoAccion>> EjecutarAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        EsDelComplemento(accion) ? complemento.EjecutarAsync(accion, registro, contexto) : original.EjecutarAsync(accion, registro, contexto);

    public Task<Resultado<ResultadoAccion>> ProponerAsync(string accion, RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        EsDelComplemento(accion) ? complemento.ProponerAsync(accion, registro, contexto) : original.ProponerAsync(accion, registro, contexto);

    public string TituloRegistro(RegistroMantenimiento registro) => original.TituloRegistro(registro);
    public string? SubtituloRegistro(RegistroMantenimiento registro) => original.SubtituloRegistro(registro);

    public ContextoSociedadEjercicio? EjercicioDeCuentas(RegistroMantenimiento registro, ContextoMantenimiento contexto) =>
        original.EjercicioDeCuentas(registro, contexto);

    public bool SoloApartados => original.SoloApartados;

    public string? TextoPie(RegistroMantenimiento registro) => original.TextoPie(registro);
}
