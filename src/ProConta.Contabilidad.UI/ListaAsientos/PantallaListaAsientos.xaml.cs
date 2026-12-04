using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Contabilidad.UI.Diario;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.ListaAsientos;

/// <summary>
/// Vista de la pantalla Asientos. La selección vive en el modelo por clave de fila: cuando el modelo rehace las filas (al filtrar,
/// marcar o refrescar), la vista vuelve a seleccionar los asientos que siguen.
/// </summary>
public partial class PantallaListaAsientos : UserControl
{
    public PantallaListaAsientos()
    {
        EnfocarBusquedaCommand = new ComandoDelegado(() => { CajaBusqueda.Focus(); CajaBusqueda.SelectAll(); });
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ListaAsientosVM viejo) viejo.PropertyChanged -= AlCambiarModelo;
            if (e.NewValue is ListaAsientosVM nuevo)
            {
                nuevo.PropertyChanged += AlCambiarModelo;
                nuevo.ColumnasVisibles = () => Tabla.Columns.Where(c => c.Visibility == Visibility.Visible).OrderBy(c => c.DisplayIndex).Select(TablaProConta.ClaveDe).ToList();
            }
        };
        Tabla.Aviso += (_, texto) => Vm?.AvisarDesdeLaVista(texto);
    }

    public ICommand EnfocarBusquedaCommand { get; }

    private ListaAsientosVM? Vm => DataContext as ListaAsientosVM;

    private void AlCambiarModelo(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ListaAsientosVM.Filas))
            Dispatcher.BeginInvoke(DispatcherPriority.Background, RestaurarSeleccion);
        if (e.PropertyName == nameof(ListaAsientosVM.Agrupado))
        {
            Tabla.Items.SortDescriptions.Clear();
            foreach (var c in Tabla.Columns) c.SortDirection = null;
        }
    }

    private void RestaurarSeleccion()
    {
        if (Vm is not { } vm) return;
        vm.Restaurando = true;
        try
        {
            Tabla.SelectedItems.Clear();
            if (vm.ClavesSeleccion.Count > 0)
                foreach (var f in vm.Filas.Where(f => vm.ClavesSeleccion.Contains(f.Clave))) Tabla.SelectedItems.Add(f);
        }
        finally { vm.Restaurando = false; }
    }

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm?.CambiarSeleccion(Tabla.SelectedItems.OfType<FilaAsientoVM>().ToList());

    /// <summary>Doble clic en una fila (no en la cabecera de la tabla): abre su asiento.</summary>
    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { } vm) return;
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
        {
            if (x is System.Windows.Controls.Primitives.DataGridColumnHeader or Button) return;
            if (x is DataGridRow { Item: FilaAsientoVM fila })
            {
                vm.AbrirFila(fila);
                e.Handled = true;
                return;
            }
        }
    }

    /// <summary>El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una seleccionada conserva la selección.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var x = e.OriginalSource as DependencyObject; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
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

    /// <summary>Ctrl+C copia los asientos seleccionados con las columnas visibles.</summary>
    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && Vm is { } vm && vm.AccionCopiar.Comando.CanExecute(null))
        {
            vm.AccionCopiar.Comando.Execute(null);
            e.Handled = true;
        }
    }

    private void Columnas_Click(object sender, RoutedEventArgs e) => DialogosDiario.Columnas(Window.GetWindow(this), Tabla, []);
}
