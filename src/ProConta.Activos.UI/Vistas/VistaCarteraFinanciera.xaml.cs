using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Graficos;

namespace ProConta.Activos.UI.Vistas;

/// <summary>
/// Cartera de los activos financieros: selección normal de Windows (clic, Ctrl+clic, Mayús+clic, Ctrl+A); los gráficos muestran lo seleccionado y,
/// sin selección (Esc), todos. Doble clic abre su ficha (con su análisis), el título de una columna ordena y la leyenda de la comparativa resalta la
/// línea del activo al pasar el ratón.
/// </summary>
public partial class VistaCarteraFinanciera : UserControl
{
    public VistaCarteraFinanciera()
    {
        InitializeComponent();
        // La tabla, como mucho algo más de la mitad del alto: con pocos activos se queda en sus filas y los gráficos ganan sitio.
        Rejilla.SizeChanged += (_, _) => FilaTabla.MaxHeight = Math.Max(FilaTabla.MinHeight, Rejilla.ActualHeight * 0.55);
        // Tercer clic en un título: la tabla quita el orden; aquí vuelve el de siempre.
        Tabla.OrdenFilasCambiado += (_, _) => { if (Tabla.Columns.All(c => c.SortDirection is null)) Vm?.Ordenar(null, false); };
        // Opciones del menú contextual en el catálogo de atajos, sin tecla por defecto (plataforma/atajos-de-teclado): trabajan sobre la fila
        // seleccionada, como el menú.
        InputBindings.Add(new Atajo("CarteraFinanciera.NuevaCompra", ComandoDeLaFila(vm => vm.NuevaCompraCommand)) { Motivo = "selecciona un activo que no esté de baja" });
        InputBindings.Add(new Atajo("CarteraFinanciera.Vender", ComandoDeLaFila(vm => vm.VenderCommand)) { Motivo = "selecciona un activo con participaciones, que no esté vendido ni de baja" });
    }

    /// <summary>El comando del menú contextual con la fila seleccionada de parámetro.</summary>
    private ComandoDelegado ComandoDeLaFila(Func<CarteraFinancieraVM, ICommand> comando) =>
        new(() => { if (Vm is { } vm) comando(vm).Execute(Tabla.SelectedItem); }, () => Vm is { } vm && comando(vm).CanExecute(Tabla.SelectedItem));

    private void Tabla_Sorting(object sender, DataGridSortingEventArgs e)
    {
        if (Vm is null) return;
        e.Handled = true;
        var descendente = e.Column.SortDirection == System.ComponentModel.ListSortDirection.Ascending;
        foreach (var c in Tabla.Columns) c.SortDirection = null;
        e.Column.SortDirection = descendente ? System.ComponentModel.ListSortDirection.Descending : System.ComponentModel.ListSortDirection.Ascending;
        Vm.Ordenar(ProConta.UI.Base.Tablas.TablaProConta.GetClave(e.Column), descendente);
    }

    private CarteraFinancieraVM? Vm => DataContext as CarteraFinancieraVM;

    private FilaCarteraVM? FilaDe(object origen) =>
        origen is DependencyObject o && ItemsControl.ContainerFromElement(Tabla, o) is DataGridRow fila ? fila.Item as FilaCarteraVM : null;

    private static bool DentroDe<T>(object origen) where T : DependencyObject
    {
        for (var o = origen as DependencyObject; o is not null; o = o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o))
            if (o is T) return true;
        return false;
    }

    private void Tabla_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // El triángulo de los lotes se atiende aquí: la tabla se queda el primer clic de la celda para seleccionar la fila.
        if (e.ClickCount == 1 && DentroDe<ButtonBase>(e.OriginalSource) && FilaDe(e.OriginalSource) is { Desplegable: true } desplegable)
        {
            desplegable.Abierto = !desplegable.Abierto;
            e.Handled = true;
            return;
        }
    }

    /// <summary>Clic derecho sobre una fila no seleccionada: queda seleccionada ella sola antes de abrir el menú.</summary>
    private void Tabla_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject o && ItemsControl.ContainerFromElement(Tabla, o) is DataGridRow { IsSelected: false } fila) Tabla.SelectedItem = fila.Item;
    }

    private bool _restaurando;

    /// <summary>
    /// Los gráficos siguen a la selección. Al cambiar las filas (filtro, orden, desplegar lotes) la tabla pierde la selección: se ignora ese
    /// vaciado y se vuelve a seleccionar lo que había.
    /// </summary>
    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is not { } vm || _restaurando || !ReferenceEquals(e.OriginalSource, Tabla)) return;
        var seleccion = Tabla.SelectedItems.OfType<FilaCarteraVM>().ToList();
        if (seleccion.Count == 0 && e.RemovedItems.Count > 0 && !e.RemovedItems.OfType<object>().Any(Tabla.Items.Contains))
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, Restaurar);
            return;
        }
        vm.Seleccionar(seleccion);
    }

    private void Restaurar()
    {
        if (Vm is not { } vm) return;
        _restaurando = true;
        try
        {
            foreach (var f in Tabla.Items.OfType<FilaCarteraVM>().Where(vm.EstaSeleccionado))
                if (!Tabla.SelectedItems.Contains(f)) Tabla.SelectedItems.Add(f);
        }
        finally { _restaurando = false; }
        vm.Seleccionar(Tabla.SelectedItems.OfType<FilaCarteraVM>());
    }

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DentroDe<CheckBox>(e.OriginalSource) || DentroDe<ButtonBase>(e.OriginalSource) || FilaDe(e.OriginalSource) is not { } fila || Vm is null) return;
        Vm.AbrirFichaCommand.Execute(fila);
        e.Handled = true;
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Tabla.SelectedItems.Count > 0) { Tabla.UnselectAll(); e.Handled = true; return; }
        if (Tabla.SelectedItem is not FilaCarteraVM fila || Vm is null) return;
        if (CatalogoAtajos.Actual.Coincide(OperativasPlataforma.AbrirSeleccion, e)) { Vm.AbrirFichaCommand.Execute(fila); e.Handled = true; }
        else if (e.Key is Key.Right or Key.Left && fila.Desplegable) { fila.Abierto = e.Key == Key.Right; e.Handled = true; }
    }

    private void Desplegar_Click(object sender, RoutedEventArgs e)
    {
        // Con el ratón lo atiende Tabla_PreviewMouseLeftButtonDown; aquí llega con el teclado (Espacio sobre el botón).
        if (e.OriginalSource is ButtonBase { IsKeyboardFocused: true } && (sender as FrameworkElement)?.DataContext is FilaCarteraVM f) f.Abierto = !f.Abierto;
    }

    private void Leyenda_MouseEnter(object sender, MouseEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is LeyendaComparativa l && Vm is not null) Vm.SerieResaltada = l.Serie;
    }

    private void Leyenda_MouseLeave(object sender, MouseEventArgs e)
    {
        if (Vm is not null) Vm.SerieResaltada = -1;
    }
}

/// <summary>Color en texto (#rrggbb) a pincel.</summary>
public sealed class PincelDeColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string c && c.Length > 0 ? GraficoBase.Pincel(c) : Brushes.Transparent;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
