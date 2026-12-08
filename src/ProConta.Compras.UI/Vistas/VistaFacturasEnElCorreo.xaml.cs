using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Compras.UI.VistaModelos;

namespace ProConta.Compras.UI.Vistas;

/// <summary>
/// Facturas en el correo: vistas a la izquierda, resumen del barrido arriba, tabla con selección normal de Windows y el detalle a la derecha.
/// Solo el doble clic (= Ver PDF) se resuelve aquí; lo demás va por enlaces y comandos del modelo de vista.
/// </summary>
public partial class VistaFacturasEnElCorreo : UserControl
{
    public VistaFacturasEnElCorreo() => InitializeComponent();

    private void Tabla_DobleClic(object sender, MouseButtonEventArgs e)
    {
        var o = e.OriginalSource as DependencyObject;
        while (o is not null and not DataGridRow) o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        if (o is not DataGridRow { Item: FilaPdfCorreoVM fila } || DataContext is not FacturasEnElCorreoVM vm) return;
        if (vm.VerPdfCommand.CanExecute(fila)) vm.VerPdfCommand.Execute(fila);
        e.Handled = true;
    }
}
