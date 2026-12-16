using System.Windows.Controls;
using System.Windows.Input;
using ProConta.UI.Base.Comandos;

namespace ProConta.Tareas.UI.Vistas;

/// <summary>Pantalla Tareas: cabecera con los filtros y la tabla común.</summary>
public partial class VistaTareas : UserControl
{
    public VistaTareas()
    {
        EnfocarBusquedaCommand = new ComandoDelegado(() => { CajaBusqueda.Focus(); CajaBusqueda.SelectAll(); });
        InitializeComponent();
    }

    public ICommand EnfocarBusquedaCommand { get; }
}
