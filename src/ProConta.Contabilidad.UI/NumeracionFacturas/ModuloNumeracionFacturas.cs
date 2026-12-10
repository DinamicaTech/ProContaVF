using ProConta.Contabilidad.UI.Liquidacion;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Contabilidad.UI.NumeracionFacturas;

/// <summary>
/// Numerar facturas dentro del contenedor (contabilidad/procesos/numerar-facturas): una sola pestaña por sesión. Desde el menú, todas las
/// subcuentas 40, 41 y 43; desde el Mayor, las de su vista.
/// </summary>
public sealed class ModuloNumeracionFacturas(ContextoNumeracionFacturas contexto, IAnfitrionPestanas anfitrion, IDialogosLiquidacionIva dialogos)
{
    private NumeracionFacturasVM? _vm;

    /// <summary>Abre (o activa) la pantalla para unas subcuentas (null: todas) y recalcula la propuesta.</summary>
    public void Abrir(IReadOnlyList<string>? cuentas = null)
    {
        if (_vm is null)
        {
            _vm = new NumeracionFacturasVM(contexto, dialogos, () => _vm = null);
            anfitrion.Abrir(_vm);
        }
        else anfitrion.Activar(_vm);
        _vm.Cuentas = cuentas;
        _ = _vm.CargarAsync();
    }
}
