using ProConta.Norma43.Importacion;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Bancos dentro del contenedor (norma43/bancos): una sola pestaña por sesión.</summary>
public sealed class ModuloBancos(ServicioImportacionN43 servicio, ConsultaBancos consulta, ContextoBancos contexto, IAnfitrionPestanas anfitrion, IDialogosBancos dialogos,
    ProConta.Norma43.PayPal.ServicioPayPal? paypal = null, ProConta.Norma43.PayPal.ServiciosContablesPayPal? paypalContable = null, CarpetaBancosN43? carpeta = null)
{
    private BancosVM? _bancos;

    public void Abrir()
    {
        if (_bancos is not null)
        {
            anfitrion.Activar(_bancos);
            _ = _bancos.CargarAsync();
            return;
        }
        _bancos = new BancosVM(servicio, consulta, dialogos, contexto, () => _bancos = null, paypal, paypalContable, carpeta);
        anfitrion.Abrir(_bancos);
        _ = _bancos.CargarAsync();
    }

    /// <summary>Vuelve a leer la pantalla si está abierta (después de guardar o borrar una cuenta en Parámetros y tablas).</summary>
    public void Refrescar()
    {
        if (_bancos is not null) _ = _bancos.CargarAsync();
    }
}
