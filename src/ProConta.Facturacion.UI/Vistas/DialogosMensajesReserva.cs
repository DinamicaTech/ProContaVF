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
    /// canal; las de WhatsApp en verde. Al pie, la caja para responder por Avaibook o por WhatsApp (propietario 2026-12-28 12:04): Intro envía y
    /// Mayús+Intro salta de línea; sin confirmación (2A). Mientras está abierta se vuelve a leer cada minuto (3A). Devuelve true si se pulsa
    /// «Enviar WhatsApp…».
    /// </summary>
    public bool MostrarMensajesReserva(MensajesReservaVM vm)
    {
        var d = new DialogoProConta { Title = vm.Titulo, Owner = Propietario, Width = 1000, Height = 760, SizeToContent = SizeToContent.Manual, Redimensionable = true };
        var burbujas = new List<Border>();
        var raiz = new DockPanel();
        var cabecera = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var avisos = new StackPanel();
        cabecera.Children.Add(new TextBlock { Text = vm.Resumen, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
        cabecera.Children.Add(avisos);
        DockPanel.SetDock(cabecera, Dock.Top);
        raiz.Children.Add(cabecera);
        var lista = new StackPanel();
        var desplazar = new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // Ancho máximo de cada burbuja: el 75 % de la ventana de mensajes, también al redimensionarla o maximizarla (propietario 2026-12-27 20:41).
        double Maximo() => Math.Max(120, lista.ActualWidth * 0.75);
        desplazar.SizeChanged += (_, _) => { var maximo = Maximo(); foreach (var b in burbujas) b.MaxWidth = maximo; };

        void Pintar()
        {
            avisos.Children.Clear();
            foreach (var aviso in vm.Avisos)
                avisos.Children.Add(new TextBlock { Text = aviso, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Foreground = (Brush)d.FindResource("Pincel.Aviso") });
            lista.Children.Clear();
            burbujas.Clear();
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
                if (lista.ActualWidth > 0) burbuja.MaxWidth = Maximo();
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
        }
        Pintar();

        if (vm.PuedeResponder)
        {
            var pie = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var fila = new DockPanel();
            var canal = new ComboBox { ItemsSource = vm.Canales, SelectedItem = vm.CanalPorDefecto, Width = 120, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Bottom,
                ToolTip = "Por dónde se envía la respuesta; de entrada, el canal del último mensaje del huésped" };
            DockPanel.SetDock(canal, Dock.Left);
            fila.Children.Add(canal);
            var enviarTexto = new Button { Content = "Enviar", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom,
                ToolTip = "Envía la respuesta (Intro); Mayús+Intro salta de línea" };
            DockPanel.SetDock(enviarTexto, Dock.Right);
            fila.Children.Add(enviarTexto);
            var caja = new TextBox { TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, Height = double.NaN, MinHeight = 48, MaxHeight = 160,
                VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                ToolTip = "Escribe la respuesta al huésped; Intro envía y Mayús+Intro salta de línea" };
            fila.Children.Add(caja);
            var estado = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Style = (Style)d.FindResource("Texto.Apagado") };
            DockPanel.SetDock(estado, Dock.Bottom);
            pie.Children.Add(estado);
            pie.Children.Add(fila);
            DockPanel.SetDock(pie, Dock.Bottom);
            raiz.Children.Insert(0, pie);
            var enviando = false;
            string? motivoWhatsApp = null;

            void Ajustar()
            {
                var esWhatsApp = canal.SelectedItem as string == LineaMensajeReserva.WhatsApp;
                var bloqueado = esWhatsApp && motivoWhatsApp is not null;
                enviarTexto.IsEnabled = !enviando && !bloqueado && caja.Text.Trim().Length > 0;
                caja.IsEnabled = !enviando && !bloqueado;
                if (!enviando)
                    estado.Text = bloqueado ? motivoWhatsApp!
                        : esWhatsApp ? "Por WhatsApp al móvil de la reserva."
                        : "Por el chat de Avaibook de la reserva (llega a Airbnb o Booking si la reserva viene de allí). Lo enviado no se puede borrar.";
            }
            async Task MirarWhatsAppAsync()
            {
                if (vm.MotivoSinWhatsApp is { } f) { try { motivoWhatsApp = await f(); } catch (Exception ex) { motivoWhatsApp = ex.Message; } }
                Ajustar();
            }
            async Task EnviarAsync()
            {
                if (enviando || canal.SelectedItem is not string c || caja.Text.Trim().Length == 0) return;
                enviando = true;
                estado.Text = "Enviando…";
                Ajustar();
                try
                {
                    var r = await vm.ResponderAsync(c, caja.Text);
                    enviando = false;
                    if (r.EsCorrecto)
                    {
                        caja.Text = "";
                        Pintar();
                        desplazar.ScrollToEnd();
                        estado.Text = r.Valor;
                    }
                    else
                    {
                        Ajustar();
                        ServicioMensajes.MostrarErrores(d, "No se ha enviado la respuesta", r.Errores);
                    }
                }
                catch (Exception ex)
                {
                    enviando = false;
                    Ajustar();
                    ServicioMensajes.MostrarErrores(d, "No se ha enviado la respuesta", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Ventas.ErrorRespuesta",
                        "No he podido enviar la respuesta.", "Ha fallado el envío o la lectura de la conversación.", "Vuelve a pulsar «Enviar»; si sigue, copia este mensaje para consultarlo.")]);
                }
                finally { enviando = false; if (estado.Text == "Enviando…") Ajustar(); }
            }
            canal.SelectionChanged += (_, _) => Ajustar();
            caja.TextChanged += (_, _) => { if (!enviando) Ajustar(); };
            caja.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                e.Handled = true;
                if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0)
                {
                    var i = caja.CaretIndex;
                    caja.Text = caja.Text.Insert(i, Environment.NewLine);
                    caja.CaretIndex = i + Environment.NewLine.Length;
                }
                else _ = EnviarAsync();
            };
            enviarTexto.Click += (_, _) => _ = EnviarAsync();
            d.Loaded += async (_, _) => { caja.Focus(); await MirarWhatsAppAsync(); };
            vm.TrasRecargar = MirarWhatsAppAsync;
            Ajustar();
        }

        raiz.Children.Add(desplazar);
        d.Content = raiz;
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, ToolTip = "Cierra el historial" };
        cerrar.Click += (_, _) => d.DialogResult = false;
        var botones = new StackPanel { Orientation = Orientation.Horizontal };
        botones.Children.Add(cerrar);
        if (vm.PuedeEnviarWhatsApp)
        {
            var enviar = new Button { Content = "Enviar WhatsApp…", Margin = new Thickness(8, 0, 0, 0), Style = vm.PuedeResponder ? null : (Style)d.FindResource("Boton.Primario"),
                ToolTip = "Escribe al huésped por WhatsApp: texto libre si ha escrito en las últimas 24 horas; si no, el saludo contacto_reserva_llegada" };
            enviar.Click += (_, _) => d.DialogResult = true;
            botones.Children.Add(enviar);
        }
        d.Botones = botones;
        d.Loaded += (_, _) => desplazar.ScrollToEnd();

        // Cada minuto, mientras está abierta, se vuelve a leer la conversación (3A); si ha cambiado se repinta y, si se estaba al final, se sigue al final.
        System.Windows.Threading.DispatcherTimer? reloj = null;
        if (vm.Recargar is not null)
        {
            var leyendo = false;
            reloj = new System.Windows.Threading.DispatcherTimer(MensajesReservaVM.Intervalo, System.Windows.Threading.DispatcherPriority.Background, async (_, _) =>
            {
                if (leyendo) return;
                leyendo = true;
                try
                {
                    var alFinal = desplazar.VerticalOffset >= desplazar.ScrollableHeight - 4;
                    if (await vm.RecargarAsync()) { Pintar(); if (alFinal) desplazar.ScrollToEnd(); }
                    if (vm.TrasRecargar is { } f) await f();
                }
                catch (Exception) { /* Se reintenta al minuto siguiente; lo ya enseñado sigue valiendo. */ }
                finally { leyendo = false; }
            }, d.Dispatcher);
            reloj.Start();
            d.Closed += (_, _) => reloj.Stop();
        }
        return d.ShowDialog() == true;
    }
}
