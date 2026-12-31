using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.Facturacion.Ventas;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Pestaña «Mensajes a huéspedes» de la ficha de Avaibook en Parámetros y tablas (facturacion/reservas/mensajes-a-huespedes). Aquí solo está lo que necesita la caja de texto: los botones
/// que rodean la selección con marcas o insertan un parámetro de Avaibook o un dato del piso donde está el cursor.
/// </summary>
public partial class VistaMensajesHuespedes : UserControl
{
    public VistaMensajesHuespedes()
    {
        InitializeComponent();
        // Al dejar de verse (otra pestaña de la ficha, otro mantenimiento o cierre de la pantalla) se guarda el texto que se estuviera escribiendo.
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) (DataContext as MensajesHuespedesVM)?.AlOcultar(); };
        Unloaded += (_, _) => (DataContext as MensajesHuespedesVM)?.AlOcultar();
    }

    private void Negrita_Click(object sender, RoutedEventArgs e)
    {
        var (inicio, largo) = (CajaCuerpo.SelectionStart, CajaCuerpo.SelectionLength);
        var elegido = CajaCuerpo.SelectedText;
        CajaCuerpo.SelectedText = "**" + elegido + "**";
        CajaCuerpo.Select(inicio + 2, largo);
        CajaCuerpo.Focus();
    }

    private void Lista_Click(object sender, RoutedEventArgs e)
    {
        var texto = CajaCuerpo.Text;
        var desde = CajaCuerpo.SelectionStart;
        var hasta = desde + CajaCuerpo.SelectionLength;
        // Se amplía a líneas enteras y cada una (no vacía) pasa a empezar por «- ».
        while (desde > 0 && texto[desde - 1] != '\n') desde--;
        while (hasta < texto.Length && texto[hasta] != '\r' && texto[hasta] != '\n') hasta++;
        var lineas = texto[desde..hasta].Split('\n').Select(l => l.TrimEnd('\r'))
            .Select(l => l.Trim().Length == 0 || l.TrimStart().StartsWith("- ", StringComparison.Ordinal) ? l : "- " + l.TrimStart());
        CajaCuerpo.Select(desde, hasta - desde);
        CajaCuerpo.SelectedText = string.Join(Environment.NewLine, lineas);
        CajaCuerpo.Focus();
    }

    private void Parametro_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MensajesHuespedesVM vm) return;
        AbrirMenu((Button)sender, vm.Parametros.Select(p => (p.Nombre, "#" + p.Parametro + "#", "Avaibook lo rellena con el dato de la reserva: #" + p.Parametro + "#")));
    }

    private void DatoPiso_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MensajesHuespedesVM vm) return;
        AbrirMenu((Button)sender, vm.DatosDisponibles.Select(d => (d.Nombre, "{" + d.Nombre + "}", d.Ayuda)));
    }

    private void AbrirMenu(Button boton, IEnumerable<(string Nombre, string Texto, string Ayuda)> opciones)
    {
        var menu = new ContextMenu { PlacementTarget = boton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (nombre, texto, ayuda) in opciones)
        {
            var opcion = new MenuItem { Header = nombre, ToolTip = ayuda };
            opcion.Click += (_, _) =>
            {
                var inicio = CajaCuerpo.SelectionStart;
                CajaCuerpo.SelectedText = texto;
                CajaCuerpo.Select(inicio + texto.Length, 0);
                CajaCuerpo.Focus();
            };
            menu.Items.Add(opcion);
        }
        menu.IsOpen = true;
    }
}

/// <summary>
/// Vista previa de un mensaje: sus párrafos y listas con el formato que llevará, los parámetros de Avaibook en azul y los datos del piso en verde
/// (en rojo, los que faltan por rellenar).
/// </summary>
public sealed class PanelVistaPreviaMensaje : StackPanel
{
    public static readonly DependencyProperty MensajeProperty = DependencyProperty.Register(nameof(Mensaje), typeof(VistaPreviaMensaje), typeof(PanelVistaPreviaMensaje),
        new PropertyMetadata(null, (d, _) => ((PanelVistaPreviaMensaje)d).Pintar()));

    private static readonly Brush Azul = Pincel("#1D5C8C"), Verde = Pincel("#1E6B45"), Rojo = Pincel("#B3261E");

    public VistaPreviaMensaje? Mensaje { get => (VistaPreviaMensaje?)GetValue(MensajeProperty); set => SetValue(MensajeProperty, value); }

    private static Brush Pincel(string color)
    {
        var p = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        p.Freeze();
        return p;
    }

    private void Pintar()
    {
        Children.Clear();
        if (Mensaje is not { } m) return;
        foreach (var bloque in FormatoMensajeHuesped.Bloques(m.Cuerpo, m.Datos))
        {
            if (bloque.Lista)
            {
                foreach (var linea in bloque.Lineas)
                {
                    var fila = new DockPanel { Margin = new Thickness(8, 0, 0, 2) };
                    var punto = new TextBlock { Text = "•", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top };
                    DockPanel.SetDock(punto, Dock.Left);
                    fila.Children.Add(punto);
                    fila.Children.Add(Linea([linea]));
                    Children.Add(fila);
                }
                if (Children.Count > 0 && Children[^1] is FrameworkElement ultima) ultima.Margin = new Thickness(8, 0, 0, 8);
            }
            else
            {
                var parrafo = Linea(bloque.Lineas);
                parrafo.Margin = new Thickness(0, 0, 0, 8);
                Children.Add(parrafo);
            }
        }
    }

    private static TextBlock Linea(IReadOnlyList<IReadOnlyList<TrozoMensaje>> lineas)
    {
        var bloque = new TextBlock { TextWrapping = TextWrapping.Wrap };
        for (var i = 0; i < lineas.Count; i++)
        {
            if (i > 0) bloque.Inlines.Add(new LineBreak());
            foreach (var t in lineas[i])
            {
                var run = new Run(t.Texto);
                if (t.Negrita) run.FontWeight = FontWeights.SemiBold;
                if (t.Parametro) run.Foreground = Azul;
                else if (t.DatoPiso) run.Foreground = t.Texto.StartsWith('{') ? Rojo : Verde;
                bloque.Inlines.Add(run);
            }
        }
        return bloque;
    }
}
