using System.Windows.Controls;

namespace ProConta.Contabilidad.UI.Asientos;

/// <summary>La vista común de un asiento (Debe y Haber enfrentados); el DataContext es un <see cref="VistaAsientoVM"/>.</summary>
public partial class VistaAsiento : UserControl
{
    public VistaAsiento() => InitializeComponent();
}
