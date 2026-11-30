namespace ProConta.App;

/// <summary>Configuración › «Grupos y permisos» (seguridad/pantallas/grupos-y-permisos).</summary>
public partial class VentanaPrincipal
{
    private Func<PestanaGruposPermisos> _crearGruposPermisos = null!;
    private Func<Task<bool>> _puedeGestionarSeguridad = null!;
    private PestanaGruposPermisos? _gruposPermisos;

    /// <summary>Abre la pestaña o, si ya está abierta, la activa. Solo quien tiene SEGURIDAD.OPERADORES (sin grupos asignados, los administradores).</summary>
    private async Task AbrirGruposPermisosAsync()
    {
        if (!await _puedeGestionarSeguridad())
        {
            Avisar("No tienes permiso para Grupos y permisos: es de quien puede gestionar operadores (SEGURIDAD.OPERADORES). Pídeselo a un administrador.");
            return;
        }
        if (_gruposPermisos is not null && _area.Pestanas.Contains(_gruposPermisos))
        {
            _area.Activar(_gruposPermisos);
            return;
        }
        _gruposPermisos = _crearGruposPermisos();
        _area.Abrir(_gruposPermisos);
    }
}
