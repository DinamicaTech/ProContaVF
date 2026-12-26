using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Pestaña «Calendario» de Ventas por facturar: un clic elige la reserva, el doble clic abre su ficha y el clic derecho la elige antes de abrir su menú.</summary>
public partial class VistaCalendarioVentas : UserControl
{
    public VistaCalendarioVentas() => InitializeComponent();

    private CalendarioVentasVM? Vm => DataContext as CalendarioVentasVM;

    /// <summary>La reserva bajo el ratón, si la hay.</summary>
    private static ReservaCalendarioVM? ReservaEn(object origen)
    {
        for (var x = origen as DependencyObject; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x is FrameworkElement { DataContext: ReservaCalendarioVM r }) return r;
        return null;
    }

    private void Calendario_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { } vm) return;
        var r = ReservaEn(e.OriginalSource);
        if (r is null) return;
        if (e.ClickCount >= 2) vm.AbrirCommand.Execute(r);
        else vm.SeleccionarCommand.Execute(r);
    }

    /// <summary>El clic derecho elige la reserva y deja que se abra su menú contextual, que actúa sobre ella.</summary>
    private void Calendario_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Vm is { } vm && ReservaEn(e.OriginalSource) is { } r) vm.SeleccionarCommand.Execute(r);
    }
}
