using ProConta.Contabilidad.Asientos;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;

namespace ProConta.Contabilidad.Mayor.Numeracion;

/// <summary>
/// Repaso automático de la numeración de facturas (contabilidad/asientos 2026-12-10): al guardar asientos que tocan subcuentas 40, 41 o 43,
/// numera esas subcuentas en segundo plano, una sola vez por operación (un lote entero cuenta como una). Los repasos van de uno en uno.
/// Un fallo no afecta a lo guardado: se anota en el registro de errores.
/// </summary>
public sealed class RepasoAutomaticoNumeracion : IDisposable
{
    /// <summary>Quién figura en el historial de los números que pone el repaso.</summary>
    public static Actor Actor { get; } = new("Numeración automática de facturas", EsProceso: true);

    private readonly Action<Exception> _alFallar;
    private readonly Action<int>? _alNumerar;
    private readonly SemaphoreSlim _uno = new(1, 1);
    private readonly Action<IBaseDatos, ContextoSociedadEjercicio, IReadOnlyCollection<string>> _manejador;

    /// <param name="alFallar">Qué hacer con un fallo (el registro de errores).</param>
    /// <param name="alNumerar">Opcional: cuántos números ha puesto, cuando pone alguno.</param>
    /// <param name="soloEn">Opcional: solo repasa los guardados en esa BD (las pruebas, que corren en paralelo).</param>
    public RepasoAutomaticoNumeracion(Action<Exception> alFallar, Action<int>? alNumerar = null, IBaseDatos? soloEn = null)
    {
        _alFallar = alFallar;
        _alNumerar = alNumerar;
        _manejador = (bd, contexto, cuentas) =>
        {
            if ((soloEn is not null && !ReferenceEquals(bd, soloEn)) || !cuentas.Any(FuenteNumeracionAccess.EsDeLosGrupos)) return;
            var copia = cuentas.ToList();
            _ = Task.Run(() => RepasarAsync(bd, contexto, copia));
        };
        CuentasTocadas.AlGuardar += _manejador;
    }

    /// <summary>Termina cuando acaba el repaso en curso (para las pruebas).</summary>
    public async Task EsperarAsync() { await _uno.WaitAsync(); _uno.Release(); }

    private async Task RepasarAsync(IBaseDatos bd, ContextoSociedadEjercicio contexto, IReadOnlyCollection<string> cuentas)
    {
        await _uno.WaitAsync();
        try
        {
            var servicio = new ServicioNumeracionFacturas(new FuenteNumeracionAccess(bd), new MotorAsientosAccess(bd));
            var r = await servicio.RepasarAsync(contexto.IdSociedad, contexto.Ejercicio, cuentas, Actor);
            if (!r.EsCorrecto) _alFallar(new InvalidOperationException("Numeración automática de facturas: " + string.Join(" | ", r.Errores.Select(e => e.Mensaje))));
            else if (r.Valor > 0) _alNumerar?.Invoke(r.Valor);
        }
        catch (Exception ex) { _alFallar(ex); }
        finally { _uno.Release(); }
    }

    public void Dispose() => CuentasTocadas.AlGuardar -= _manejador;
}
