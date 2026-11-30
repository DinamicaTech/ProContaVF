using ProConta.Contabilidad.CentrosCoste;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>Contexto de la pantalla de centros de coste y lo que abre fuera de ella (lo conecta el contenedor).</summary>
public sealed record ContextoCentrosCoste(IMantenimientoCentrosCoste Servicio, string IdSociedad, string RazonSocial, Action<string> Avisar)
{
    /// <summary>Abre Datos maestros › Activos filtrado por un centro (su Id y su texto «código · nombre»).</summary>
    public Action<int, string>? AbrirActivos { get; init; }
}

/// <summary>Diálogos de la pantalla (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosCentrosCoste
{
    /// <summary>«Nuevo centro…»: true si se ha creado (el VM guarda su Id).</summary>
    bool Nuevo(NuevoCentroVM nuevo);

    /// <summary>«Mover a otro padre…»: true si se ha movido.</summary>
    bool Mover(MoverCentrosVM mover);

    /// <summary>«Dar de baja…»: true si se han dado de baja.</summary>
    bool Baja(BajaCentrosVM baja);

    /// <summary>Devuelve el índice de la opción elegida.</summary>
    int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones);

    void Error(string titulo, string mensaje);
}

/// <summary>Datos maestros › Centros de coste dentro del contenedor (contabilidad/centros-coste/mantenimiento): una sola pestaña.</summary>
public sealed class ModuloCentrosCoste(ContextoCentrosCoste contexto, IAnfitrionPestanas anfitrion, IDialogosCentrosCoste dialogos)
{
    private CentrosCosteVM? _vm;

    /// <summary>Abre (o activa) la pantalla y vuelve a leer el árbol.</summary>
    public void Abrir()
    {
        if (_vm is null)
        {
            _vm = new CentrosCosteVM(contexto, dialogos, () => _vm = null);
            anfitrion.Abrir(_vm);
        }
        else anfitrion.Activar(_vm);
        _ = _vm.CargarAsync();
    }
}
