using ProConta.Contabilidad.Dividendos;
using ProConta.Contabilidad.UI.Liquidacion;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Contabilidad.UI.Dividendos;

/// <summary>Aplicación del resultado dentro del contenedor (contabilidad/procesos/aplicacion-resultado): una sola pestaña por sesión.</summary>
public sealed class ModuloAplicacionResultado(ContextoAplicacionResultado contexto, IAnfitrionPestanas anfitrion, IDialogosLiquidacionIva dialogos)
{
    /// <summary>El diálogo del acta de la junta ordinaria, para el contexto de la pantalla.</summary>
    public static PeticionActaJunta? PedirDatosActa(System.Windows.Window? propietario, PropuestaActaJunta p) => DialogoActaJunta.Pedir(propietario, p);

    private AplicacionResultadoVM? _vm;

    /// <summary>Abre (o activa) la pantalla.</summary>
    public void Abrir()
    {
        if (_vm is not null)
        {
            anfitrion.Activar(_vm);
            _ = _vm.CargarAsync();
            return;
        }
        _vm = new AplicacionResultadoVM(contexto, dialogos, () => _vm = null);
        anfitrion.Abrir(_vm);
        _ = _vm.CargarAsync();
    }

    /// <summary>
    /// Fin de ejercicio › Acta de la junta ordinaria (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria): abre la pantalla y, una vez
    /// leída, lanza «Generar el acta…»; sin la aplicación grabada, lo explica y la pantalla queda abierta para confirmarla.
    /// </summary>
    public async Task AbrirYGenerarActaAsync()
    {
        var vm = _vm;
        if (vm is not null) anfitrion.Activar(vm);
        else
        {
            vm = _vm = new AplicacionResultadoVM(contexto, dialogos, () => _vm = null);
            anfitrion.Abrir(vm);
        }
        await vm.CargarAsync();
        await vm.GenerarActaAsync();
    }
}
