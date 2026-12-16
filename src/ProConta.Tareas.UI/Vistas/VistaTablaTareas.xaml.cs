using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Atajos;

namespace ProConta.Tareas.UI.Vistas;

/// <summary>
/// Tabla de tareas con su menú contextual, que se arma según lo seleccionado. Espacio marca como hecha y Supr elimina; doble clic o Intro editan.
/// </summary>
public partial class VistaTablaTareas : UserControl
{
    private ListaTareasVM? _vm;

    public VistaTablaTareas()
    {
        InitializeComponent();
        Tabla.InputBindings.Add(new Atajo(OperativasPlataforma.AbrirSeleccion,
            new ProConta.UI.Base.Comandos.ComandoDelegado(() => Ejecutar(_vm?.EditarCommand), () => _vm?.EditarCommand.CanExecute(null) == true)) { Motivo = "selecciona una sola tarea" });
        DataContextChanged += (_, _) => Conectar(DataContext as ListaTareasVM);
    }

    private void Conectar(ListaTareasVM? vm)
    {
        if (_vm is not null) _vm.PropertyChanged -= AlCambiar;
        _vm = vm;
        if (vm is null) return;
        vm.PropertyChanged += AlCambiar;
        // En una ficha todas son de ella: sobra la columna del vínculo, y sus columnas se recuerdan aparte de las de la pantalla.
        Tabla.ClavePreferencias = vm.Ficha is null ? "tareas.lista" : "tareas.ficha";
        if (vm.Ficha is not null) Tabla.Columns.Remove(ColumnaVinculo);
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ListaTareasVM.Filas) || _vm is not { } vm) return;
        // El enlace de ItemsSource puede atender el aviso después que este: se selecciona cuando la tabla ya tiene las filas nuevas.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.DataBind, () =>
        {
            var elegidas = vm.Filas.Where(f => vm.ASeleccionar.Contains(f.Id)).ToList();
            Tabla.SelectedItems.Clear();
            foreach (var f in elegidas) Tabla.SelectedItems.Add(f);
            if (elegidas.Count > 0) Tabla.ScrollIntoView(elegidas[0]);
            vm.CambiarSeleccion(elegidas);
        });
    }

    private static void Ejecutar(ICommand? c) { if (c?.CanExecute(null) == true) c.Execute(null); }

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e) => _vm?.CambiarSeleccion(Tabla.SelectedItems.OfType<FilaTareaVM>().ToList());

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Fila(e.OriginalSource) is not null) Ejecutar(_vm?.EditarCommand);
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Space or Key.Delete)) return;
        Ejecutar(e.Key == Key.Space ? _vm?.HechaCommand : _vm?.EliminarCommand);
        e.Handled = true;
    }

    /// <summary>El clic derecho sobre una fila no seleccionada la selecciona a ella sola; sobre una seleccionada conserva la selección.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Fila(e.OriginalSource) is { IsSelected: false } fila) Tabla.SelectedItem = fila.Item;
    }

    private void Tabla_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        // Las cabeceras tienen su propio menú (columnas visibles).
        if (Hacia<DataGridColumnHeader>(e.OriginalSource) is not null) return;
        e.Handled = true;
        if (_vm?.CrearMenu() is not { } menu) return;
        menu.PlacementTarget = Tabla;
        menu.Placement = e.CursorLeft < 0 ? PlacementMode.Center : PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private static DataGridRow? Fila(object origen) => Hacia<DataGridRow>(origen);

    private static T? Hacia<T>(object origen) where T : DependencyObject
    {
        for (var x = origen as DependencyObject; x is not null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is T t) return t;
        return null;
    }
}
