using System.Windows.Controls;
using System.Windows.Input;

namespace ProConta.WhatsApp.UI.Vistas;

/// <summary>Caja de texto libre: Intro envía y Mayús+Intro salta de línea, como en WhatsApp.</summary>
public partial class VistaRedactorWhatsApp : UserControl
{
    public VistaRedactorWhatsApp() => InitializeComponent();

    private void AlPulsarTecla(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not RedactorWhatsAppVM vm) return;
        e.Handled = true;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            var i = Caja.CaretIndex;
            Caja.Text = Caja.Text.Insert(i, "\n");
            Caja.CaretIndex = i + 1;
            return;
        }
        if (vm.EnviarCommand.CanExecute(null)) vm.EnviarCommand.Execute(null);
    }
}
