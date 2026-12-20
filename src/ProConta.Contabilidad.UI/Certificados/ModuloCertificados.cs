using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Contabilidad.Certificados;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.Contabilidad.UI.Certificados;

/// <summary>Vista de la pantalla Certificados: el menú contextual de la tabla, el botón «⋯», el doble clic y las columnas que dependen del tipo.</summary>
public partial class PantallaCertificados : UserControl
{
    public PantallaCertificados()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CertificadosVM viejo) viejo.PropertyChanged -= AlCambiar;
            if (e.NewValue is CertificadosVM nuevo) { nuevo.PropertyChanged += AlCambiar; Columnas(nuevo); }
        };
    }

    private CertificadosVM? Vm => DataContext as CertificadosVM;

    private void AlCambiar(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (Vm is { } vm && e.PropertyName is nameof(CertificadosVM.EsTodos) or nameof(CertificadosVM.CabeceraImporte) or nameof(CertificadosVM.ConRetencion)) Columnas(vm);
    }

    /// <summary>La columna Tipo solo en «Todos»; las cabeceras de importe y retención, las del tipo (el 347 no tiene retención).</summary>
    private void Columnas(CertificadosVM vm)
    {
        ColumnaTipo.Visibility = vm.EsTodos ? Visibility.Visible : Visibility.Collapsed;
        ColumnaImporte.Header = vm.CabeceraImporte;
        ColumnaRetencion.Header = vm.CabeceraRetencion;
        ColumnaRetencion.Visibility = vm.ConRetencion ? Visibility.Visible : Visibility.Collapsed;
    }

    private static FilaCertificadoVM? FilaDe(DependencyObject? o)
    {
        while (o is not null and not DataGridRow) o = o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        return (o as DataGridRow)?.Item as FilaCertificadoVM;
    }

    private void Tabla_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (Vm is not { } vm || sender is not DataGrid tabla) return;
        var fila = FilaDe(e.OriginalSource as DependencyObject);
        if (fila is null && !vm.HayMarcados) { e.Handled = true; return; }
        vm.PrepararMenu(fila);
        tabla.ContextMenu = Menu(vm);
    }

    private void BotonMenu_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || sender is not Button b) return;
        vm.PrepararMenu(FilaDe(b));
        var menu = Menu(vm);
        menu.PlacementTarget = b;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Tabla_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm is { } vm && FilaDe(e.OriginalSource as DependencyObject) is { } fila) _ = vm.VerAsync(fila);
    }

    private ContextMenu Menu(CertificadosVM vm)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = vm.CabeceraMenu, IsEnabled = false, FontWeight = FontWeights.SemiBold });
        foreach (var o in vm.OpcionesMenu())
        {
            if (o.Separador) { menu.Items.Add(new Separator()); continue; }
            var cabecera = new StackPanel();
            cabecera.Children.Add(new TextBlock { Text = o.Texto });
            if (!string.IsNullOrWhiteSpace(o.Detalle))
                cabecera.Children.Add(new TextBlock { Text = o.Detalle, FontSize = 11, Foreground = (Brush)FindResource("Pincel.Apagado"), TextWrapping = TextWrapping.Wrap, MaxWidth = 380 });
            menu.Items.Add(new MenuItem { Header = cabecera, IsEnabled = o.Habilitada, Command = o.Comando, ToolTip = o.Detalle });
        }
        return menu;
    }
}

/// <summary>Diálogos de la pantalla con los mensajes comunes y <see cref="DialogoProConta"/>.</summary>
public sealed class DialogosCertificados(Func<Window?> propietario) : IDialogosCertificados
{
    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public void MostrarErrores(string titulo, IReadOnlyList<Error> errores) => ServicioMensajes.MostrarErrores(propietario(), titulo, errores);

    /// <summary>
    /// «Enviar por correo» (maqueta, diálogo de envío): un correo por tercero con solo sus documentos; avisos de los que van como borrador y de los
    /// terceros sin email (con el enlace a su ficha); la tabla de lo que se envía; el asunto y el texto, que se pueden cambiar.
    /// </summary>
    public (string Asunto, string Texto)? ConfirmarEnvio(DatosEnvioCertificados datos, Action<int> abrirFicha)
    {
        var d = new DialogoProConta { Title = "Enviar por correo", Owner = propietario(), Width = 820, Height = 640, MinWidth = 600, MinHeight = 460, SizeToContent = SizeToContent.Manual, Redimensionable = true };
        var apagado = (Brush)d.FindResource("Pincel.Apagado");
        var raiz = new DockPanel();
        var arriba = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        arriba.Children.Add(new TextBlock
        {
            Text = "Un correo por tercero, solo con sus documentos. Si un tercero tiene varios seleccionados, van juntos en el mismo correo.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        if (datos.Borradores > 0)
            arriba.Children.Add(new Nota
            {
                Tipo = TipoNota.Aviso, Margin = new Thickness(0, 0, 0, 6),
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = $"{datos.Borradores} de los documentos {(datos.Borradores == 1 ? "va" : "van")} como BORRADOR; a esos correos se les añade al texto: «{ServicioCertificados.FraseBorrador}»",
                },
            });
        if (datos.SinEmail > 0)
            arriba.Children.Add(new Nota
            {
                Tipo = TipoNota.Aviso, Margin = new Thickness(0, 0, 0, 6),
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = datos.SinEmail == 1
                        ? "1 tercero no tiene email en su ficha (o tiene varios sin marcar) y no se le envía. Añádelo en su ficha y repite el envío para él."
                        : $"{datos.SinEmail} terceros no tienen email en su ficha (o tienen varios sin marcar) y no se les envía. Añádelo en su ficha y repite el envío para ellos.",
                },
            });
        DockPanel.SetDock(arriba, Dock.Top);
        raiz.Children.Add(arriba);

        var abajo = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        abajo.Children.Add(new TextBlock { Text = "Asunto", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) });
        var asunto = new TextBox { Text = datos.Asunto, MaxLength = 255, ToolTip = "Asunto de todos los correos de este envío", Margin = new Thickness(0, 0, 0, 8) };
        AutomationPropertiesNombre(asunto, "Asunto");
        abajo.Children.Add(asunto);
        abajo.Children.Add(new TextBlock { Text = "Texto", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 3) });
        var texto = new TextBox
        {
            Text = datos.Texto, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "Texto de todos los correos; a los que llevan algún borrador se les añade la frase que lo dice",
        };
        AutomationPropertiesNombre(texto, "Texto");
        abajo.Children.Add(texto);
        abajo.Children.Add(new TextBlock
        {
            Text = (datos.SinGenerar > 0 ? $"Antes se {(datos.SinGenerar == 1 ? "genera" : "generan")} {datos.SinGenerar} sin generar o desactualizado{(datos.SinGenerar == 1 ? "" : "s")} · " : "") +
                   "Queda en Correo › Seguimiento de lotes",
            Foreground = apagado, FontSize = 11, Margin = new Thickness(0, 6, 0, 0),
        });
        DockPanel.SetDock(abajo, Dock.Bottom);
        raiz.Children.Add(abajo);

        var tabla = new Grid();
        tabla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        tabla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        tabla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Celda(UIElement e, int fila, int col) { Grid.SetRow(e, fila); Grid.SetColumn(e, col); tabla.Children.Add(e); }
        tabla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cabeceras = new[] { "Tercero y documento", "Para", "Documento" };
        for (var c = 0; c < 3; c++) Celda(new TextBlock { Text = cabeceras[c], FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 2, 8, 6) }, 0, c);
        for (var i = 0; i < datos.Filas.Count; i++)
        {
            var f = datos.Filas[i];
            tabla.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var ter = new StackPanel { Margin = new Thickness(4, 3, 8, 3) };
            ter.Children.Add(new TextBlock { Text = f.Tercero, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Tercero });
            ter.Children.Add(new TextBlock { Text = f.Documento, FontSize = 11, Foreground = apagado });
            Celda(ter, i + 1, 0);
            if (f.SinEmail)
            {
                var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center };
                p.Children.Add(new TextBlock { Text = "Sin email", Foreground = (Brush)d.FindResource("Pincel.Rojo"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                if (f.IdTercero is int idT)
                {
                    var enlace = new Button { Content = "Abrir la ficha", Style = (Style)d.FindResource("Boton.Enlace"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Abre la ficha del tercero en la pestaña Contacto para añadir su email" };
                    enlace.Click += (_, _) => abrirFicha(idT);
                    p.Children.Add(enlace);
                }
                Celda(p, i + 1, 1);
            }
            else Celda(new TextBlock { Text = f.Para, FontFamily = (FontFamily)d.FindResource("Fuente.Mono"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Para, Margin = new Thickness(4, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center }, i + 1, 1);
            Celda(new TextBlock { Text = f.Como, Foreground = f.SinEmail ? apagado : (Brush)d.FindResource("Pincel.Tinta"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center }, i + 1, 2);
        }
        raiz.Children.Add(new Border
        {
            BorderBrush = (Brush)d.FindResource("Pincel.Linea"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(6),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = tabla },
        });
        d.Content = raiz;

        var enviar = new Button
        {
            Content = datos.Correos == 0 ? "Nada que enviar" : $"Enviar {datos.Correos} {(datos.Correos == 1 ? "correo" : "correos")}", Style = (Style)d.FindResource("Boton.Primario"),
            IsDefault = true, IsEnabled = datos.Correos > 0, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = datos.Correos == 0 ? "Ninguno de los elegidos tiene email en su ficha" : "Genera lo que falta, prepara un correo por tercero y lo envía con el lote de correo del programa",
        };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin enviar nada" };
        enviar.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(asunto.Text)) { asunto.Focus(); return; }
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, enviar } };
        return d.ShowDialog() == true ? (asunto.Text.Trim(), texto.Text) : null;
    }

    private static void AutomationPropertiesNombre(DependencyObject o, string nombre) => System.Windows.Automation.AutomationProperties.SetName(o, nombre);
}

/// <summary>
/// Certificados dentro del contenedor (contabilidad/modelos-tributarios/certificados): una sola pestaña por sesión, y el botón
/// «Certificados de &lt;año&gt; ▾» de la pestaña Documentos de la ficha del tercero.
/// </summary>
public sealed class ModuloCertificados(ContextoCertificados contexto, IAnfitrionPestanas anfitrion, IDialogosCertificados dialogos)
{
    private CertificadosVM? _vm;

    /// <summary>Abre (o activa) la pantalla; con <paramref name="idTercero"/>, con los documentos de ese tercero seleccionados.</summary>
    public void Abrir(int? idTercero = null)
    {
        if (_vm is not null)
        {
            anfitrion.Activar(_vm);
            if (idTercero is int t) _vm.MostrarTercero(t);
            else _ = _vm.CargarAsync();
            return;
        }
        _vm = new CertificadosVM(contexto, dialogos, () => _vm = null);
        if (idTercero is int id) _vm.MostrarTercero(id);
        anfitrion.Abrir(_vm);
        _ = _vm.CargarAsync();
    }

    /// <summary>
    /// La pestaña Documentos de la ficha del tercero con el botón «Certificados de &lt;año&gt; ▾» encima (maqueta, vista «Desde la ficha del tercero»):
    /// los documentos del ejercicio que le corresponden, para verlos o generarlos sin pasar por la pantalla, y «Abrir en la pantalla Certificados».
    /// </summary>
    public FrameworkElement ConBotonDeTercero(FrameworkElement panelDocumentos, int idTercero, Func<Task<bool>> puede)
    {
        var raiz = new DockPanel();
        var boton = new Button
        {
            Content = $"Certificados de {contexto.Trabajo.Ejercicio} ▾", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 6),
            ToolTip = "Genera o abre los certificados anuales de este tercero, sin pasar por la pantalla Certificados",
        };
        boton.SetResourceReference(FrameworkElement.StyleProperty, "Boton");
        boton.Click += async (_, _) =>
        {
            if (!await puede())
            {
                contexto.Avisar("No tienes permiso para los certificados (MODELOS.CERTIFICADOS): pídeselo a quien administra la seguridad.");
                return;
            }
            var menu = new ContextMenu { PlacementTarget = boton, Placement = PlacementMode.Bottom };
            menu.Items.Add(new MenuItem { Header = "Calculando los modelos del ejercicio…", IsEnabled = false });
            menu.IsOpen = true;
            await RellenarMenuAsync(menu, idTercero);
        };
        DockPanel.SetDock(boton, Dock.Top);
        raiz.Children.Add(boton);
        raiz.Children.Add(panelDocumentos);
        return raiz;
    }

    private async Task RellenarMenuAsync(ContextMenu menu, int idTercero)
    {
        ListaCertificados lista;
        try { lista = await contexto.Servicio.ListarAsync(contexto.Trabajo); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            menu.Items.Clear();
            menu.Items.Add(new MenuItem { Header = FallosLectura.Leer(ex, "calcular los certificados", "Actualizar en la pantalla Certificados"), IsEnabled = false });
            return;
        }
        menu.Items.Clear();
        var suyos = lista.Filas.Where(f => f.Calculado.IdTercero == idTercero && !f.YaNoSale).ToList();
        if (suyos.Count == 0)
            menu.Items.Add(new MenuItem { Header = $"No le corresponde ningún certificado de {contexto.Trabajo.Ejercicio}", IsEnabled = false });
        foreach (var f in suyos)
        {
            var estado = f.Estado switch
            {
                EstadoCertificado.SinGenerar => "sin generar", EstadoCertificado.Borrador => "borrador", EstadoCertificado.Definitivo => "definitivo", _ => "desactualizado",
            };
            var nombre = f.Calculado.Definicion.Documento + (f.Calculado.Clave.Length > 0 ? $" ({f.Calculado.Detalle})" : "");
            var item = new MenuItem { Header = $"{nombre} · {estado}" };
            var ver = new MenuItem { Header = f.Generado ? "Ver el documento" : "Vista previa", ToolTip = f.Generado ? "Abre el PDF guardado" : "Cómo saldría ahora; no se guarda" };
            ver.Click += async (_, _) => await VerAsync(lista, f);
            var generar = new MenuItem
            {
                Header = f.Generado ? "Volver a generar" : "Generar", IsEnabled = contexto.HtmlAPdf is not null,
                ToolTip = $"Saldrá como {(lista.Tipos[f.Tipo].SaleDefinitivo ? "definitivo" : "borrador")}; se guarda en Documentos",
            };
            generar.Click += async (_, _) =>
            {
                var r = await contexto.Servicio.GenerarAsync(contexto.Trabajo, lista, f, contexto.HtmlAPdf!, contexto.Actor);
                if (!r.EsCorrecto) { dialogos.MostrarErrores("Generar el documento", r.Errores); return; }
                contexto.Avisar($"{f.Calculado.Definicion.Documento} generado como {(r.Valor.Definitivo ? "definitivo" : "BORRADOR")} y guardado en Documentos.");
                contexto.AbrirFichero?.Invoke(r.Valor.RutaCompleta);
            };
            item.Items.Add(ver);
            item.Items.Add(generar);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var pantalla = new MenuItem { Header = "Abrir en la pantalla Certificados", ToolTip = "Abre Contabilidad › Certificados con los documentos de este tercero seleccionados" };
        pantalla.Click += (_, _) => Abrir(idTercero);
        menu.Items.Add(pantalla);
    }

    private async Task VerAsync(ListaCertificados lista, FilaCertificado f)
    {
        var vm = new FilaCertificadoVM(f, null, lista.Tipos[f.Tipo].SaleDefinitivo, () => { });
        var temporal = new CertificadosVM(contexto, dialogos);
        await temporal.VerConListaAsync(lista, vm);
    }
}
