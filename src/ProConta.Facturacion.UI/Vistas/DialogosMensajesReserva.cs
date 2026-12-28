using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Facturacion.UI.Vistas;

public sealed partial class DialogosFacturacion
{
    /// <summary>
    /// «Mensajes de la reserva…» (integraciones/whatsapp E5): burbujas por fecha, las del huésped a la izquierda y las nuestras a la derecha, con su
    /// canal; las de WhatsApp en verde. Devuelve true si se pulsa «Enviar WhatsApp…».
    /// </summary>
    public bool MostrarMensajesReserva(MensajesReservaVM vm)
    {
        var d = new DialogoProConta { Title = vm.Titulo, Owner = Propietario, Width = 1000, Height = 760, SizeToContent = SizeToContent.Manual, Redimensionable = true };
        var burbujas = new List<Border>();
        var raiz = new DockPanel();
        var cabecera = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        cabecera.Children.Add(new TextBlock { Text = vm.Resumen, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
        foreach (var aviso in vm.Avisos)
            cabecera.Children.Add(new TextBlock { Text = aviso, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Foreground = (Brush)d.FindResource("Pincel.Aviso") });
        DockPanel.SetDock(cabecera, Dock.Top);
        raiz.Children.Add(cabecera);
        var lista = new StackPanel();
        if (vm.SinMensajes)
            lista.Children.Add(new TextBlock { Text = "No hay mensajes de esta reserva ni en Avaibook ni por WhatsApp.", Style = (Style)d.FindResource("Texto.Apagado"), Margin = new Thickness(0, 12, 0, 0) });
        foreach (var l in vm.Lineas)
        {
            var burbuja = new Border
            {
                HorizontalAlignment = l.DelHuesped ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(8),
                Background = (Brush)d.FindResource(l.EsWhatsApp ? "Pincel.HaberSuave" : l.DelHuesped ? "Pincel.Fondo" : "Pincel.AzulSuave"),
                BorderBrush = (Brush)d.FindResource("Pincel.Linea"), BorderThickness = new Thickness(1),
            };
            var contenido = new StackPanel();
            contenido.Children.Add(new TextBlock { Text = l.Cabecera, Style = (Style)d.FindResource("Texto.Apagado"), FontSize = 11, Margin = new Thickness(0, 0, 0, 2) });
            // El estilo común de los campos tiene una altura fija: aquí crece con el texto, con ajuste de línea.
            contenido.Children.Add(new TextBox { Text = l.Texto, TextWrapping = TextWrapping.Wrap, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Padding = new Thickness(0), Height = double.NaN, MinHeight = 0, VerticalContentAlignment = VerticalAlignment.Top, AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            burbuja.Child = contenido;
            burbujas.Add(burbuja);
            lista.Children.Add(burbuja);
        }
        var desplazar = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // Ancho máximo de cada burbuja: el 75 % de la ventana de mensajes, también al redimensionarla o maximizarla (propietario 2026-12-27 20:41).
        desplazar.SizeChanged += (_, _) => { var maximo = Math.Max(120, lista.ActualWidth * 0.75); foreach (var b in burbujas) b.MaxWidth = maximo; };
        raiz.Children.Add(desplazar);
        d.Content = raiz;
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, ToolTip = "Cierra el historial" };
        cerrar.Click += (_, _) => d.DialogResult = false;
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        botones.Children.Add(cerrar);
        if (vm.PuedeEnviarWhatsApp)
        {
            var enviar = new Button { Content = "Enviar WhatsApp…", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Escribe al huésped por WhatsApp: texto libre si ha escrito en las últimas 24 horas; si no, el saludo contacto_reserva" };
            enviar.Click += (_, _) => d.DialogResult = true;
            botones.Children.Add(enviar);
        }
        d.Botones = botones;
        d.Loaded += (_, _) => desplazar.ScrollToEnd();
        return d.ShowDialog() == true;
    }
}
