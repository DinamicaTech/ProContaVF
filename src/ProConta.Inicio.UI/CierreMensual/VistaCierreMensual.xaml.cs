using System.Windows.Controls;
using System.Windows.Input;

namespace ProConta.Inicio.UI.CierreMensual;

/// <summary>Pantalla Cierre mensual: doble clic o Intro sobre un punto abre la pantalla donde se resuelve.</summary>
public partial class VistaCierreMensual : UserControl
{
    public VistaCierreMensual() => InitializeComponent();

    private PantallaCierreMensualVM? Modelo => DataContext as PantallaCierreMensualVM;

    private void AlHacerDobleClic(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.DependencyObject o && ItemsControl.ContainerFromElement(ListaPuntos, o) is ListBoxItem { DataContext: PuntoCierreVM p })
            Abrir(p);
    }

    private void AlPulsarTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || ListaPuntos.SelectedItem is not PuntoCierreVM p) return;
        e.Handled = true;
        Abrir(p);
    }

    private void Abrir(PuntoCierreVM p)
    {
        if (Modelo?.AbrirCommand is { } c && c.CanExecute(p)) c.Execute(p);
    }
}
