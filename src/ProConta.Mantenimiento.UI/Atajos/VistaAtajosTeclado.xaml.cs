using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;

namespace ProConta.Mantenimiento.UI.Atajos;

/// <summary>Vista de la pantalla «Atajos de teclado»: la tabla con la selección normal de Windows y la captura de la tecla.</summary>
public partial class VistaAtajosTeclado : UserControl
{
    private readonly EditorAtajosVM _vm;
    private bool _reseleccionando;

    public VistaAtajosTeclado(EditorAtajosVM vm)
    {
        _vm = vm;
        CambiarTeclaCommand = new ComandoDelegado(EnfocarCaptura, () => _vm.PuedeEditarActual);
        InitializeComponent();
        DataContext = vm;
        vm.FilasRefrescadas += (_, _) => Reseleccionar();
        // Ir a la búsqueda (Ctrl+F) dentro de la pantalla de atajos pone el cursor en su búsqueda, no en la de Parámetros y tablas.
        InputBindings.Add(new Atajo(OperativasPlataforma.Buscar, new ComandoDelegado(() => { Busqueda.Focus(); Busqueda.SelectAll(); })));
        BotonGuardar.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(EditorAtajosVM.AyudaGuardar)));
    }

    /// <summary>«Cambiar la tecla…»: pone el foco en el recuadro de la tecla de la ficha (Intro en la tabla).</summary>
    public ICommand CambiarTeclaCommand { get; }

    private void EnfocarCaptura()
    {
        if (!_vm.PuedeEditarActual) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Captura.Focus());
    }

    // ---------- selección ----------
    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_reseleccionando || _vm.Refrescando) return;
        _vm.Seleccion = Tabla.SelectedItems.OfType<FilaAtajoVM>().ToList();
    }

    private void Reseleccionar()
    {
        _reseleccionando = true;
        try
        {
            Tabla.SelectedItems.Clear();
            foreach (var f in _vm.Seleccion) Tabla.SelectedItems.Add(f);
            if (_vm.Seleccion.Count > 0) Tabla.ScrollIntoView(_vm.Seleccion[0]);
        }
        finally { _reseleccionando = false; }
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && _vm.QuitarCommand.CanExecute(null))
        {
            _vm.QuitarCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: FilaAtajoVM }) EnfocarCaptura();
    }

    private void CambiarTecla_Click(object sender, RoutedEventArgs e) => EnfocarCaptura();

    // ---------- captura de la tecla ----------
    private void Captura_MouseDown(object sender, MouseButtonEventArgs e)
    {
        Captura.Focus();
        e.Handled = true;
    }

    private void Captura_GotFocus(object sender, KeyboardFocusChangedEventArgs e) => PistaCaptura.Text = "Esperando la combinación… (Esc cancela)";

    private void Captura_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => PistaCaptura.Text = "Haz clic y pulsa la combinación";

    private void Captura_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (TeclasAtajo.DeEvento(e) is not { } c)
        {
            // Solo un modificador: se enseña lo que va pulsado.
            var m = Keyboard.Modifiers;
            PistaCaptura.Text = string.Join("+", new[] { m.HasFlag(ModifierKeys.Control) ? "Ctrl" : null, m.HasFlag(ModifierKeys.Alt) ? "Alt" : null, m.HasFlag(ModifierKeys.Shift) ? "Mayús" : null }.OfType<string>()) + "+…";
            return;
        }
        if (c.Tecla == Key.Escape && c.Modificadores == ModifierKeys.None) { Tabla.Focus(); return; }
        if (c.Texto is not { } texto) { PistaCaptura.Text = "Esa tecla no se puede usar: prueba otra"; return; }
        _vm.Capturar(texto);
        PistaCaptura.Text = "Pulsa otra combinación para cambiarla, o Esc";
    }

    private void Escrita_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (_vm.UsarEscritaCommand.CanExecute(null)) _vm.UsarEscritaCommand.Execute(null);
    }

    // ---------- «Pulsar tecla» en la búsqueda ----------
    private void PulsarTecla_Checked(object sender, RoutedEventArgs e)
    {
        EscuchaAtajos.SetCaptura(PulsarTecla, true);
        PulsarTecla.Content = "Pulsa la combinación…";
        PulsarTecla.Focus();
    }

    private void PulsarTecla_Unchecked(object sender, RoutedEventArgs e)
    {
        EscuchaAtajos.SetCaptura(PulsarTecla, false);
        PulsarTecla.Content = "Pulsar tecla";
    }

    private void PulsarTecla_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => PulsarTecla.IsChecked = false;

    private void PulsarTecla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PulsarTecla.IsChecked != true) return;
        e.Handled = true;
        if (TeclasAtajo.DeEvento(e) is not { } c) return;
        if (c.Tecla == Key.Escape && c.Modificadores == ModifierKeys.None) { PulsarTecla.IsChecked = false; return; }
        PulsarTecla.IsChecked = false;
        if (c.Texto is { } t) _vm.FiltrarPorTecla(t);
        Tabla.Focus();
    }

    // ---------- por tecla ----------
    private void PorTecla_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: FilaTeclaVM t }) _vm.FiltrarTeclaCommand.Execute(t);
    }
}
