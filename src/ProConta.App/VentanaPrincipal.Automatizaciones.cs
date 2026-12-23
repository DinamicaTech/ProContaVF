namespace ProConta.App;

/// <summary>Configuración › «Automatizaciones» (plataforma/automatizaciones).</summary>
public partial class VentanaPrincipal
{
    private Func<PestanaAutomatizaciones> _crearAutomatizaciones = null!;
    private Func<Task<bool>> _puedeAutomatizaciones = null!;
    private PestanaAutomatizaciones? _automatizaciones;

    /// <summary>Abre la pestaña o, si ya está abierta, la activa y la vuelve a leer. Solo quien tiene PLATAFORMA.AUTOMATIZACIONES (por defecto, los administradores).</summary>
    private async Task AbrirAutomatizacionesAsync()
    {
        if (!await _puedeAutomatizaciones())
        {
            Avisar("No tienes permiso para Automatizaciones: es de los administradores (PLATAFORMA.AUTOMATIZACIONES). Pídeselo a un administrador.");
            return;
        }
        if (_automatizaciones is not null && _area.Pestanas.Contains(_automatizaciones))
        {
            _area.Activar(_automatizaciones);
            await _automatizaciones.CargarAsync();
            return;
        }
        _automatizaciones = _crearAutomatizaciones();
        _area.Abrir(_automatizaciones);
    }
}
