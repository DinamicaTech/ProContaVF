using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Enseña en gris, dentro del botón y después de su texto, la tecla actual de una operativa del catálogo (por ejemplo «Guardar  Ctrl+G»);
/// si el operador la cambia en Atajos de teclado, el botón la sigue. Todos los botones Guardar la llevan (usabilidad/guardar-en-un-paso,
/// propietario 2026-12-07 11:16, opción «b»): <c>pc:TeclaEnBoton.Operativa="Contenedor.Guardar"</c>. Vale con texto fijo o enlazado.
/// </summary>
public static class TeclaEnBoton
{
    public static readonly DependencyProperty OperativaProperty =
        DependencyProperty.RegisterAttached("Operativa", typeof(string), typeof(TeclaEnBoton), new PropertyMetadata(null, AlCambiar));

    public static string? GetOperativa(DependencyObject o) => (string?)o.GetValue(OperativaProperty);
    public static void SetOperativa(DependencyObject o, string? valor) => o.SetValue(OperativaProperty, valor);

    private static void AlCambiar(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ContentControl boton) return;
        boton.ContentTemplate = e.NewValue is string { Length: > 0 } id ? Plantilla(id) : null;
    }

    /// <summary>El texto del botón seguido de la tecla, con el mismo aspecto que ya tenían Plantillas, Reglas de venta y Atajos.</summary>
    private static DataTemplate Plantilla(string id)
    {
        var panel = new FrameworkElementFactory(typeof(StackPanel));
        panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

        var texto = new FrameworkElementFactory(typeof(ContentPresenter));
        texto.SetBinding(ContentPresenter.ContentProperty, new Binding());
        texto.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        panel.AppendChild(texto);

        var tecla = new FrameworkElementFactory(typeof(TextBlock));
        tecla.SetBinding(TextBlock.TextProperty, TeclaExtension.Enlace(id));
        tecla.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0));
        tecla.SetValue(UIElement.OpacityProperty, 0.75);
        tecla.SetResourceReference(TextBlock.FontFamilyProperty, "Fuente.Mono");
        tecla.SetResourceReference(TextBlock.FontSizeProperty, "Letra.Pequena");
        tecla.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        panel.AppendChild(tecla);

        var plantilla = new DataTemplate { VisualTree = panel };
        plantilla.Seal();
        return plantilla;
    }
}
