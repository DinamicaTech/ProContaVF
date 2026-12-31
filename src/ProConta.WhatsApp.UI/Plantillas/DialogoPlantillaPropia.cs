using System.Windows;
using System.Windows.Controls;
using ProConta.UI.Base.Controles;

namespace ProConta.WhatsApp.UI.Plantillas;

/// <summary>
/// «Nueva plantilla…» y «Cambiar…» de una plantilla propia (integraciones/whatsapp E7a): nombre en Meta, para qué, si lleva un documento, idiomas y
/// qué va en cada hueco. Siempre de categoría Utilidad (propietario 2026-12-31 10:14: «no se usarán como marketing»).
/// </summary>
public static class DialogoPlantillaPropia
{
    public static PlantillaPropia? Pedir(Window? propietario, PlantillaPropia? actual)
    {
        var panel = new StackPanel { Width = 480, Margin = new Thickness(4) };
        TextBox Campo(string etiqueta, string? valor, string ayuda)
        {
            panel.Children.Add(new TextBlock { Text = etiqueta, Margin = new Thickness(0, 6, 0, 2) });
            var t = new TextBox { Text = valor ?? "", ToolTip = ayuda };
            panel.Children.Add(t);
            return t;
        }
        var nombre = Campo("Nombre en Meta", actual?.Nombre, "Minúsculas sin acentos, números y guion bajo, empezando por una letra: «recordatorio_pago»");
        var uso = Campo("Para qué sirve", actual?.Uso, "En tus palabras; solo lo ves tú");
        var documento = new CheckBox { Content = "Lleva un documento (PDF) en la cabecera", IsChecked = actual?.CabeceraDocumento == true, Margin = new Thickness(0, 10, 0, 0),
            ToolTip = "Para mandar una factura, un contrato o un certificado con el mensaje" };
        panel.Children.Add(documento);
        panel.Children.Add(new TextBlock { Text = "Idiomas", Margin = new Thickness(0, 10, 0, 2) });
        var idiomas = new WrapPanel();
        var marcas = CatalogoPlantillasWhatsApp.Idiomas.Select(i => new CheckBox
        {
            Content = i.Nombre, Tag = i.Codigo, Margin = new Thickness(0, 0, 14, 0),
            IsChecked = actual is null ? i.Codigo == "es" : actual.Idiomas.Contains(i.Codigo),
        }).ToList();
        foreach (var m in marcas) idiomas.Children.Add(m);
        panel.Children.Add(idiomas);
        panel.Children.Add(new TextBlock { Text = "Qué va en cada hueco, uno por línea ({{1}}, {{2}}…)", Margin = new Thickness(0, 10, 0, 2) });
        var huecos = new TextBox { AcceptsReturn = true, Height = 90, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Text = actual is null ? "Nombre del cliente\nEmpresa" : string.Join("\n", actual.Huecos), ToolTip = "La primera línea es {{1}}, la segunda {{2}}…" };
        panel.Children.Add(huecos);
        panel.Children.Add(new TextBlock { Text = "Categoría: Utilidad (avisos de servicio). El texto de cada idioma se escribe después en la pantalla.",
            Foreground = System.Windows.Media.Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });

        var d = new DialogoProConta { Title = actual is null ? "Nueva plantilla de WhatsApp" : "Cambiar la plantilla", Owner = propietario, SizeToContent = SizeToContent.WidthAndHeight, Content = panel };
        var aceptar = new Button { Content = actual is null ? "Crear" : "Guardar", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        aceptar.Click += (_, _) => d.DialogResult = true;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => nombre.Focus();
        if (d.ShowDialog() != true) return null;
        return new PlantillaPropia(nombre.Text.Trim(), string.IsNullOrWhiteSpace(uso.Text) ? null : uso.Text.Trim(), documento.IsChecked == true,
            marcas.Where(m => m.IsChecked == true).Select(m => (string)m.Tag).ToList(),
            huecos.Text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList());
    }
}
