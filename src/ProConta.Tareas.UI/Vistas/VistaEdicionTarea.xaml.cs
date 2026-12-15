using System.Windows.Controls;

namespace ProConta.Tareas.UI.Vistas;

/// <summary>Campos de la ventana de alta y edición de una tarea.</summary>
public partial class VistaEdicionTarea : UserControl
{
    public VistaEdicionTarea()
    {
        InitializeComponent();
        Loaded += (_, _) => { CampoTitulo.Focus(); CampoTitulo.CaretIndex = CampoTitulo.Text.Length; };
    }
}
