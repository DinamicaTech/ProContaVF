using ProConta.UI.Base.Atajos;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ProConta.Terceros.UI.VistaModelos;
using ProConta.UI.Base.Comandos;

namespace ProConta.Terceros.UI.Vistas;

/// <summary>Vista del buscador de terceros (pestaña Terceros o ventana de selección).</summary>
public partial class VistaBuscador : UserControl
{
    public VistaBuscador()
    {
        EnfocarBusquedaCommand = new ComandoDelegado(() => { CajaBusqueda.Focus(); CajaBusqueda.SelectAll(); });
        InitializeComponent();
        // «Abrir lo seleccionado» (Intro por defecto) en la tabla, con la tecla del catálogo de atajos; también sale en la ayuda F1.
        Tabla.InputBindings.Add(new Atajo(OperativasPlataforma.AbrirSeleccion,
            new ComandoDelegado(() => Vm?.AbrirCommand.Execute(null), () => Vm?.AbrirCommand.CanExecute(null) == true)) { Motivo = "selecciona una fila" });
        Loaded += (_, _) =>
        {
            if (DataContext is BuscadorTercerosVM { ModoSeleccion: true })
            {
                // Al elegir un tercero en una ventana se elige uno solo y sin menú de acciones.
                Tabla.SelectionMode = DataGridSelectionMode.Single;
                Tabla.ContextMenu = null;
                BotonNuevo.Visibility = Visibility.Collapsed;
                BotonAbrir.Visibility = Visibility.Collapsed;
                TituloPantalla.Visibility = Visibility.Collapsed;
                AyudaPie.Text = "Doble clic o Intro elige el tercero";
            }
            Dispatcher.BeginInvoke(() => CajaBusqueda.Focus(), System.Windows.Threading.DispatcherPriority.Input);
        };
    }

    public ICommand EnfocarBusquedaCommand { get; }

    private BuscadorTercerosVM? Vm => DataContext as BuscadorTercerosVM;

    private void Nuevo_Click(object sender, RoutedEventArgs e)
    {
        if (BotonNuevo.ContextMenu is { } menu)
        {
            menu.PlacementTarget = BotonNuevo;
            menu.Placement = PlacementMode.Bottom;
            menu.DataContext = DataContext;
            menu.IsOpen = true;
        }
    }

    /// <summary>La selección de la tabla (normal de Windows) va al VM para el menú contextual.</summary>
    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is { } vm && ReferenceEquals(e.OriginalSource, Tabla)) vm.Seleccion = Tabla.SelectedItems.OfType<FilaBuscador>().ToList();
    }

    private void Menu_Opened(object sender, RoutedEventArgs e) => Vm?.PrepararMenu();

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Solo el doble clic en una fila (no en la cabecera ni en el separador de columnas).
        if (e.OriginalSource is DependencyObject o && ItemsControl.ContainerFromElement(Tabla, o) is DataGridRow && Vm?.AbrirCommand.CanExecute(null) == true)
        {
            Vm.AbrirCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (CatalogoAtajos.Actual.Coincide(OperativasPlataforma.AbrirSeleccion, e) && Vm?.AbrirCommand.CanExecute(null) == true)
        {
            Vm.AbrirCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void CajaBusqueda_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && Tabla.Items.Count > 0)
        {
            Tabla.SelectedIndex = Math.Max(0, Tabla.SelectedIndex);
            Tabla.UpdateLayout();
            if (Tabla.ItemContainerGenerator.ContainerFromIndex(Tabla.SelectedIndex) is DataGridRow fila) fila.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Vm?.AbrirCommand.CanExecute(null) == true)
        {
            Vm.AbrirCommand.Execute(null);
            e.Handled = true;
        }
    }
}
