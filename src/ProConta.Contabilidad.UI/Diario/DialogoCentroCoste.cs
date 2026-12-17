using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.Diario;

/// <summary>
/// Un apunte que se puede marcar en el diálogo de centro de coste de la pantalla Asientos (contabilidad/mayor 2026-12-16 20:41, Q3):
/// la casilla dice si recibe el centro.
/// </summary>
public sealed class ApunteCentroVM(int idApunte, string texto, string ayuda, bool marcado) : ModeloVista
{
    private bool _marcado = marcado;
    public int IdApunte { get; } = idApunte;
    public string Texto { get; } = texto;
    public string Ayuda { get; } = ayuda;
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
}

/// <summary>
/// Diálogo común «Asignar centro de coste» del Diario, el Mayor y la pantalla Asientos: el centro (activos e imputables, o «Sin centro»), el
/// motivo y, si se pasan, los apuntes con su casilla para elegir a cuáles se aplica.
/// </summary>
public static class DialogoCentroCoste
{
    public static (CentroDiario Centro, string Motivo)? Elegir(Window? propietario, IReadOnlyList<CentroDiario> lista, string explicacion,
        IReadOnlyList<ApunteCentroVM>? apuntes = null)
    {
        var d = new DialogoProConta { Title = "Asignar centro de coste", Owner = propietario, Width = apuntes is null ? 620 : 900, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        TextBlock? avisoApuntes = null;
        if (apuntes is not null)
        {
            panel.Children.Add(new TextBlock { Text = "Apuntes que reciben el centro", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            var casillas = new StackPanel();
            foreach (var a in apuntes)
            {
                var casilla = new CheckBox { Content = new TextBlock { Text = a.Texto, TextWrapping = TextWrapping.Wrap }, ToolTip = a.Ayuda, Margin = new Thickness(0, 2, 0, 2), DataContext = a };
                casilla.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, nameof(ApunteCentroVM.Marcado));
                casillas.Children.Add(casilla);
            }
            panel.Children.Add(new ScrollViewer { Content = casillas, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 12) });
            avisoApuntes = new TextBlock { Foreground = (Brush)d.FindResource("Pincel.RojoError"), Text = "Marca al menos un apunte.", Margin = new Thickness(0, -6, 0, 10), Visibility = Visibility.Collapsed };
            panel.Children.Add(avisoApuntes);
        }
        panel.Children.Add(new TextBlock { Text = "Centro de coste", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        var combo = new ComboBox { ItemsSource = lista, DisplayMemberPath = nameof(CentroDiario.Texto), SelectedIndex = 0, ToolTip = "Centros de coste activos e imputables; «Sin centro» lo quita" };
        panel.Children.Add(combo);
        panel.Children.Add(new TextBlock { Text = "Motivo", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        var motivo = new TextBox { MaxLength = 255, ToolTip = "Por qué haces el cambio: queda en el historial del asiento con tu nombre y la fecha" };
        panel.Children.Add(motivo);
        var aviso = new TextBlock { Foreground = (Brush)d.FindResource("Pincel.RojoError"), Text = "Escribe el motivo: queda en el historial del asiento.", Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        panel.Children.Add(aviso);
        d.Content = panel;
        var aceptar = new Button { Content = "Asignar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = apuntes is null ? "Asigna el centro elegido a los apuntes seleccionados" : "Asigna el centro elegido a los apuntes marcados" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            var sinApuntes = apuntes is not null && !apuntes.Any(a => a.Marcado);
            if (avisoApuntes is not null) avisoApuntes.Visibility = sinApuntes ? Visibility.Visible : Visibility.Collapsed;
            var sinMotivo = string.IsNullOrWhiteSpace(motivo.Text);
            aviso.Visibility = sinMotivo ? Visibility.Visible : Visibility.Collapsed;
            if (sinMotivo) motivo.Focus();
            if (!sinApuntes && !sinMotivo) d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => combo.Focus();
        return d.ShowDialog() == true && combo.SelectedItem is CentroDiario c ? (c, motivo.Text.Trim()) : null;
    }
}
