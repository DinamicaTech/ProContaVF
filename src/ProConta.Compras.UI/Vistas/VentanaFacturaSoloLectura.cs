using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ProConta.Compras.UI.VistaModelos;

namespace ProConta.Compras.UI.Vistas;

/// <summary>
/// Una factura de compra de otro ejercicio en solo lectura, con sus datos a la izquierda y su PDF a la derecha (compras/factura-compra 2026-12-16).
/// No es modal: se puede dejar abierta junto a Facturas recibidas para comparar.
/// </summary>
public sealed class VentanaFacturaSoloLectura : Window
{
    public VentanaFacturaSoloLectura(FacturaSoloLecturaVM factura)
    {
        DataContext = factura;
        Title = factura.Titulo + " · ProContaVF";
        Width = 1200;
        Height = 860;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = true;

        var datos = new StackPanel { Margin = new Thickness(16) };
        datos.Children.Add(new TextBlock { Text = factura.Titulo, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var rejilla = new Grid();
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < factura.Datos.Count; i++)
        {
            rejilla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var etiqueta = new TextBlock { Text = factura.Datos[i].Etiqueta, Margin = new Thickness(0, 3, 12, 3), Opacity = 0.7 };
            var valor = new TextBox { Text = factura.Datos[i].Valor, IsReadOnly = true, BorderThickness = new Thickness(0), Background = null, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
            Grid.SetRow(etiqueta, i);
            Grid.SetRow(valor, i);
            Grid.SetColumn(valor, 1);
            rejilla.Children.Add(etiqueta);
            rejilla.Children.Add(valor);
        }
        datos.Children.Add(rejilla);
        datos.Children.Add(new TextBlock { Text = factura.Nota, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 0), Opacity = 0.7 });
        var izquierda = new ScrollViewer { Content = datos, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        var visor = new VisorPdf();
        visor.SetBinding(VisorPdf.RutaProperty, new Binding(nameof(FacturaSoloLecturaVM.RutaPdf)));

        var raiz = new Grid();
        raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(visor, 1);
        raiz.Children.Add(izquierda);
        raiz.Children.Add(visor);
        Content = raiz;
        if (TryFindResource("Ventana.ProConta") is Style estilo) Style = estilo;
    }
}
