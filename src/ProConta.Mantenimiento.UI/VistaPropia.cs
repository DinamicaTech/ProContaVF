using System.ComponentModel;
using ProConta.UI.Base.Controles;

namespace ProConta.Mantenimiento.UI;

/// <summary>
/// Un proveedor de mantenimiento que no es una tabla 1:N corriente y trae su propia vista (plataforma/mantenimiento 2026-11-29 10:30,
/// «Atajos de teclado»). Se abre dentro de Parámetros y tablas como los demás: navegación, cabecera con el ámbito, banda de solo consulta,
/// Ctrl+G y el aviso de cambios sin guardar al cambiar de mantenimiento o cerrar la pestaña.
/// </summary>
public interface IProveedorConVistaPropia
{
    /// <summary>Crea el editor (una vez por pantalla de mantenimiento).</summary>
    IEditorMantenimiento CrearEditor(ContextoMantenimiento contexto, Action<string> avisar, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar);
}

/// <summary>Editor de un proveedor con vista propia: su vista y lo que la pantalla genérica necesita para guardar y descartar.</summary>
public interface IEditorMantenimiento : INotifyPropertyChanged
{
    /// <summary>Elemento WPF que ocupa el sitio de la lista y el formulario.</summary>
    object Vista { get; }

    bool TieneCambios { get; }

    /// <summary>«Sin cambios», «3 cambios sin guardar»…</summary>
    string TextoCambios { get; }

    /// <summary>Los cambios pendientes en frases cortas, para el aviso de cambios sin guardar.</summary>
    IReadOnlyList<string> DescribirCambios();

    /// <summary>Lee los datos. Con <paramref name="soloLectura"/>, el operador puede verlos pero no cambiarlos.</summary>
    Task CargarAsync(bool soloLectura);

    /// <summary>Guarda; false si no se ha podido (el editor ya ha explicado por qué).</summary>
    Task<bool> GuardarAsync();

    void Descartar();
}
