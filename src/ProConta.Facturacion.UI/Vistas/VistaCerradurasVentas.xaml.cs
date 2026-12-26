using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Pestaña «Cerraduras» de Ventas por facturar (integraciones/nuki/gestion-cerraduras): tarjetas de las cerraduras, sus códigos y su registro.
/// El clic (izquierdo o derecho) selecciona la tarjeta o la fila antes de abrir su menú; «⋯» abre el mismo menú.
/// </summary>
public partial class VistaCerradurasVentas : UserControl
{
    public VistaCerradurasVentas()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CerradurasVentasVM viejo) viejo.IrA = null;
            if (e.NewValue is CerradurasVentasVM nuevo) nuevo.IrA = IrA;
        };
    }

    private CerradurasVentasVM? Vm => DataContext as CerradurasVentasVM;

    private void IrA(string seccion)
    {
        FrameworkElement destino = seccion == "registro" ? SeccionRegistro : SeccionCodigos;
        Dispatcher.BeginInvoke(() =>
        {
            var punto = destino.TransformToAncestor(Desplazamiento).Transform(new Point(0, 0));
            Desplazamiento.ScrollToVerticalOffset(Desplazamiento.VerticalOffset + punto.Y - 8);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Tarjeta_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TarjetaCerraduraVM t } && Vm is { } vm) vm.Tarjeta = t;
    }

    private void Mas_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: TarjetaCerraduraVM t } boton || Vm is not { } vm) return;
        vm.Tarjeta = t;
        if (Padre<Border>(boton, b => b.ContextMenu is not null) is not { ContextMenu: { } menu } tarjeta) return;
        menu.PlacementTarget = tarjeta;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void MasCodigo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: FilaCodigoNukiVM f } boton || Vm is not { } vm) return;
        vm.Seleccionado = f;
        if (Padre<DataGridRow>(boton, _ => true) is not { ContextMenu: { } menu } fila) return;
        menu.PlacementTarget = fila;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>El botón derecho selecciona la fila antes de abrir el menú, que actúa sobre una sola.</summary>
    private void Fila_RightDown(object sender, MouseButtonEventArgs e)
    {
        if (Padre<DataGridRow>(e.OriginalSource as DependencyObject, _ => true) is { DataContext: FilaCodigoNukiVM f } && Vm is { } vm) vm.Seleccionado = f;
    }

    /// <summary>Las tablas no se desplazan solas (enseñan todas sus filas): la rueda mueve la pestaña entera.</summary>
    private void Tabla_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        Desplazamiento.ScrollToVerticalOffset(Desplazamiento.VerticalOffset - e.Delta / 3.0);
    }

    private static T? Padre<T>(DependencyObject? desde, Func<T, bool> vale) where T : DependencyObject
    {
        for (var x = desde; x is not null; x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
        {
            if (x is T t && vale(t)) return t;
        }
        return null;
    }
}
