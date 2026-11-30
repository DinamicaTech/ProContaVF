using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;

namespace ProConta.Facturacion.UI.ReglasVenta;

/// <summary>
/// Vista de «Reglas de venta»: la lista con la selección normal de Windows (clic, Ctrl+clic, Mayús+clic, Ctrl+A), el clic derecho con las
/// acciones sobre lo seleccionado (regla «Menú contextual») y la frase de la ficha con sus partes importantes en negrita.
/// </summary>
public partial class VistaReglasVenta : UserControl
{
    private readonly EditorReglasVentaVM _vm;
    private bool _reseleccionando;
    private FilaReglaVM? _filaFrase;

    public VistaReglasVenta(EditorReglasVentaVM vm)
    {
        _vm = vm;
        InitializeComponent();
        DataContext = vm;
        vm.SeleccionPedida += (_, filas) => Reseleccionar(filas);
        vm.PropertyChanged += Editor_PropertyChanged;
        InputBindings.Add(new Atajo("ParametrosYTablas.Acciones", new ComandoDelegado(() => AbrirMenu(BotonAcciones), () => _vm.HayUna)));
        InputBindings.Add(new Atajo("ParametrosYTablas.Borrar", _vm.BorrarCommand));
    }

    // ---------- selección ----------
    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_reseleccionando) return;
        _vm.Seleccion = Tabla.SelectedItems.OfType<FilaReglaVM>().ToList();
    }

    private void Reseleccionar(IReadOnlyList<FilaReglaVM> filas)
    {
        _reseleccionando = true;
        try
        {
            Tabla.SelectedItems.Clear();
            foreach (var f in filas) Tabla.SelectedItems.Add(f);
            if (filas.Count > 0) Tabla.ScrollIntoView(filas[0]);
        }
        finally { _reseleccionando = false; }
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && _vm.BorrarCommand.CanExecute(null))
        {
            _vm.BorrarCommand.Execute(null);
            e.Handled = true;
        }
    }

    // ---------- clic derecho y «Acciones ▾» ----------
    private void Tabla_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        // Solo sobre una regla: el clic derecho en el hueco de la tabla no ofrece nada.
        if (e.OriginalSource is not DependencyObject d || ItemsControl.ContainerFromElement(Tabla, d) is not DataGridRow fila) { e.Handled = true; return; }
        if (fila.Item is FilaReglaVM regla && !Tabla.SelectedItems.Contains(regla))
        {
            Tabla.SelectedItems.Clear();
            Tabla.SelectedItem = regla;
        }
        Tabla.ContextMenu = CrearMenu();
    }

    private void Acciones_Click(object sender, RoutedEventArgs e) => AbrirMenu(BotonAcciones);

    private void AbrirMenu(UIElement junto)
    {
        var menu = CrearMenu();
        menu.PlacementTarget = junto;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Con una regla: «Duplicar para otro activo» (con los activos del origen que aún no tienen regla) y «Borrar…»; con varias, «Borrar las N reglas…».</summary>
    private ContextMenu CrearMenu()
    {
        var menu = new ContextMenu { DataContext = _vm };
        if (_vm.HayUna)
        {
            var duplicar = new MenuItem { Header = "Duplicar para otro activo", ToolTip = _vm.AyudaDuplicar, IsEnabled = _vm.PuedeCrear && _vm.HayActivosParaDuplicar };
            ToolTipService.SetShowOnDisabled(duplicar, true);
            foreach (var activo in _vm.ActivosParaDuplicar)
                duplicar.Items.Add(new MenuItem { Header = activo.Texto, Command = _vm.DuplicarCommand, CommandParameter = activo,
                    ToolTip = $"Crea una regla igual para «{activo.Texto}»; se guarda con «Guardar»" });
            menu.Items.Add(duplicar);
            menu.Items.Add(new Separator());
        }
        var borrar = new MenuItem
        {
            Header = _vm.TextoBorrar, Command = _vm.BorrarCommand, InputGestureText = "Supr",
            ToolTip = "Borra lo seleccionado después de confirmarlo. Lo que ya está facturado no cambia",
        };
        ToolTipService.SetShowOnDisabled(borrar, true);
        menu.Items.Add(borrar);
        return menu;
    }

    // ---------- frase de la ficha ----------
    private void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(EditorReglasVentaVM.Actual)) return;
        if (_filaFrase is not null) _filaFrase.PropertyChanged -= Fila_PropertyChanged;
        _filaFrase = _vm.Actual;
        if (_filaFrase is not null) _filaFrase.PropertyChanged += Fila_PropertyChanged;
        PintarFrase();
    }

    private void Fila_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilaReglaVM.Frase)) PintarFrase();
    }

    private void PintarFrase()
    {
        Frase.Inlines.Clear();
        if (_filaFrase is null) return;
        foreach (var t in _filaFrase.Frase)
            Frase.Inlines.Add(t.Negrita ? new Bold(new Run(t.Texto)) : new Run(t.Texto));
    }
}
