using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Atajos;

namespace ProConta.UI.Base.Controles;

/// <summary>
/// Campo con lupa que no se escribe: enseña lo elegido y abre una ventana de búsqueda (terceros/pantallas 2026-12-15 22:33). La abren la lupa, el
/// clic en el campo, Intro, Espacio y F4; Supr y Retroceso lo vacían si tiene <see cref="VaciarCommand"/>. Es el mismo manejo que los campos con
/// lupa de Parámetros y tablas.
/// </summary>
public sealed class CampoBuscador : UserControl
{
    public static readonly DependencyProperty TextoProperty = DependencyProperty.Register(nameof(Texto), typeof(string), typeof(CampoBuscador), new PropertyMetadata(""));
    public static readonly DependencyProperty MarcaProperty = DependencyProperty.Register(nameof(Marca), typeof(string), typeof(CampoBuscador), new PropertyMetadata(""));
    public static readonly DependencyProperty BuscarCommandProperty = DependencyProperty.Register(nameof(BuscarCommand), typeof(ICommand), typeof(CampoBuscador),
        new PropertyMetadata(null, (d, e) => ((CampoBuscador)d).PonerTecla(OperativasPlataforma.AbrirBuscador, (ICommand?)e.NewValue)));
    public static readonly DependencyProperty VaciarCommandProperty = DependencyProperty.Register(nameof(VaciarCommand), typeof(ICommand), typeof(CampoBuscador),
        new PropertyMetadata(null, (d, e) => ((CampoBuscador)d).PonerTecla(OperativasPlataforma.Vaciar, (ICommand?)e.NewValue)));

    private readonly TextBox _caja = new() { IsReadOnly = true, Cursor = Cursors.Hand };
    private readonly Dictionary<string, Atajo> _teclas = [];

    public CampoBuscador()
    {
        Focusable = false;
        var lupa = new Button { Margin = new Thickness(4, 0, 0, 0), Focusable = false };
        lupa.SetResourceReference(StyleProperty, "Boton.Icono");
        lupa.SetResourceReference(Iconos.IconoProperty, "Icono.search");
        lupa.SetBinding(System.Windows.Controls.Primitives.ButtonBase.CommandProperty, De(nameof(BuscarCommand)));
        lupa.SetBinding(ToolTipProperty, De(nameof(ToolTip)));
        AutomationProperties.SetName(lupa, "Buscar");
        DockPanel.SetDock(lupa, Dock.Right);

        _caja.SetBinding(TextBox.TextProperty, De(nameof(Texto)));
        _caja.SetBinding(AutomationProperties.NameProperty, new Binding { Source = this, Path = new PropertyPath(AutomationProperties.NameProperty) });
        _caja.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = true; Ejecutar(BuscarCommand); };
        _caja.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space) { e.Handled = true; Ejecutar(BuscarCommand); }
            else if (e.Key is Key.Back) { e.Handled = true; Ejecutar(VaciarCommand); }
        };

        var marca = new TextBlock { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        marca.SetResourceReference(TextBlock.ForegroundProperty, "Pincel.Apagado");
        marca.SetBinding(TextBlock.TextProperty, De(nameof(Marca)));
        var estilo = new Style(typeof(TextBlock));
        estilo.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        foreach (var vacio in new[] { "", null })
        {
            var sinTexto = new DataTrigger { Binding = De(nameof(Texto)), Value = vacio };
            sinTexto.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible));
            estilo.Triggers.Add(sinTexto);
        }
        marca.Style = estilo;

        Content = new DockPanel { LastChildFill = true, Children = { lupa, new Grid { Children = { _caja, marca } } } };
    }

    /// <summary>Lo elegido, tal como se lee.</summary>
    public string? Texto { get => (string?)GetValue(TextoProperty); set => SetValue(TextoProperty, value); }

    /// <summary>Texto gris del campo vacío: qué vale si no se elige nada.</summary>
    public string? Marca { get => (string?)GetValue(MarcaProperty); set => SetValue(MarcaProperty, value); }

    public ICommand? BuscarCommand { get => (ICommand?)GetValue(BuscarCommandProperty); set => SetValue(BuscarCommandProperty, value); }
    public ICommand? VaciarCommand { get => (ICommand?)GetValue(VaciarCommandProperty); set => SetValue(VaciarCommandProperty, value); }

    /// <summary>Lleva el foco a la caja.</summary>
    public void Enfocar() => _caja.Focus();

    private Binding De(string propiedad) => new(propiedad) { Source = this };

    private static void Ejecutar(ICommand? c) { if (c?.CanExecute(null) == true) c.Execute(null); }

    private void PonerTecla(string operativa, ICommand? comando)
    {
        if (_teclas.Remove(operativa, out var anterior)) _caja.InputBindings.Remove(anterior);
        if (comando is null) return;
        _teclas[operativa] = new Atajo(operativa, comando);
        _caja.InputBindings.Add(_teclas[operativa]);
    }
}
