using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Norma43.UI.VistaModelos;

namespace ProConta.Norma43.UI.Vistas;

/// <summary>Mantenimiento de las palabras clave bancarias (norma43/asignacion-cuentas/mantenimiento).</summary>
public partial class VistaPalabrasClaveBancarias : UserControl
{
    public VistaPalabrasClaveBancarias()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is PalabrasClaveBancariasVM viejo) viejo.Releida -= Reseleccionar;
            if (e.NewValue is PalabrasClaveBancariasVM nuevo) nuevo.Releida += Reseleccionar;
        };
    }

    /// <summary>Tras volver a leer, la tabla recupera la selección de las mismas palabras (las filas son objetos nuevos).</summary>
    private void Reseleccionar(IReadOnlySet<int> ids)
    {
        Tabla.SelectedItems.Clear();
        foreach (var f in Tabla.Items.OfType<FilaPalabraClaveN43VM>().Where(f => ids.Contains(f.Id))) Tabla.SelectedItems.Add(f);
        if (Tabla.SelectedItem is { } primera) Tabla.ScrollIntoView(primera);
    }

    private PalabrasClaveBancariasVM? VM => DataContext as PalabrasClaveBancariasVM;

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => VM?.CambiarSeleccion(Tabla.SelectedItems.OfType<FilaPalabraClaveN43VM>().ToList());

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!EnFila(e.OriginalSource as DependencyObject)) return;
        if (VM?.VerAsignadasCommand.CanExecute(null) == true) VM.VerAsignadasCommand.Execute(null);
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete || VM?.BorrarCommand.CanExecute(null) != true) return;
        VM.BorrarCommand.Execute(null);
        e.Handled = true;
    }

    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = VisualTreeHelper.GetParent(x))
        {
            if (x is not DataGridRow fila) continue;
            if (!fila.IsSelected)
            {
                Tabla.SelectedItems.Clear();
                fila.IsSelected = true;
            }
            return;
        }
    }

    private static bool EnFila(DependencyObject? origen)
    {
        for (var x = origen; x is not null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is DataGridRow) return true;
        return false;
    }

    private void Exportar_Click(object sender, RoutedEventArgs e)
    {
        if (Tabla.ExportarExcelCommand.CanExecute(null)) Tabla.ExportarExcelCommand.Execute(null);
    }
}
