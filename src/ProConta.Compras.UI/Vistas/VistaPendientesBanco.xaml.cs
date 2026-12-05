using System.Windows.Controls;

namespace ProConta.Compras.UI.Vistas;

/// <summary>
/// Facturas pendientes desde el banco: vistas a la izquierda, tabla con selección normal de Windows (<see cref="ProConta.UI.Base.Tablas.SeleccionMarcada"/>)
/// y el detalle de la fila actual a la derecha. Todo lo demás va por enlaces y comandos del modelo de vista.
/// </summary>
public partial class VistaPendientesBanco : UserControl
{
    public VistaPendientesBanco() => InitializeComponent();
}
