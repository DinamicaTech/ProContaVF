using System.Windows;
using System.Windows.Controls;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.Vistas;

/// <summary>Diálogos de Terceros con los componentes de la biblioteca visual.</summary>
public sealed class DialogosTerceros(ServiciosTerceros servicios) : IDialogos
{
    /// <summary>El buscador de subcuentas común (contabilidad/cuenta-contable), con el filtro de la cuenta que toca.</summary>
    public ProConta.Contabilidad.Cuentas.CuentaContable? ElegirCuenta(string titulo, IReadOnlyList<string> grupos) =>
        ProConta.Contabilidad.UI.DialogoCuentas.Elegir(Propietario, new ProConta.Contabilidad.UI.BuscadorCuentasVM(servicios.Cuentas, servicios.Contexto, grupos, centrosCoste: servicios.CentrosCoste), titulo);

    private static Window? Propietario => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(Propietario, titulo, mensaje, detalles, opciones);

    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(Propietario, titulo, errores, explicacion, opciones);

    /// <summary>Buscador de terceros en una ventana: reutiliza el de la pestaña Terceros en modo selección.</summary>
    public TerceroEncontrado? ElegirTercero(string titulo, string explicacion, FiltroTerceros filtro)
    {
        TerceroEncontrado? elegido = null;
        var vm = new BuscadorTercerosVM(servicios, null, this, modoSeleccion: true, filtro);
        var dialogo = new DialogoProConta { Title = titulo, Owner = Propietario, Width = 1500, SizeToContent = SizeToContent.Manual, Height = 860 };
        var cuerpo = new DockPanel();
        var texto = new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(texto, Dock.Top);
        cuerpo.Children.Add(texto);
        cuerpo.Children.Add(new Border
        {
            Child = (UIElement)vm.Vista, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            BorderBrush = (System.Windows.Media.Brush)dialogo.FindResource("Pincel.Linea")
        });
        dialogo.Content = cuerpo;
        var elegir = new Button { Content = "Elegir", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = false,
            ToolTip = "Elige el tercero seleccionado (también con doble clic o Intro)" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin elegir ningún tercero" };
        elegir.Click += (_, _) => { if (vm.Seleccionada is { } s) { elegido = s.Datos; dialogo.DialogResult = true; } };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, elegir } };
        vm.Elegido += (_, t) => { elegido = t; dialogo.DialogResult = true; };
        _ = vm.BuscarAsync();
        return dialogo.ShowDialog() == true ? elegido : null;
    }

    /// <summary>Al fusionar, la ficha que se queda: una opción por ficha con el resumen de sus usos y la recomendada marcada.</summary>
    public int? ElegirFichaBuena(string titulo, string mensaje, IReadOnlyList<(string Titulo, string Detalle)> fichas, int recomendada)
    {
        var dialogo = new DialogoProConta { Title = titulo, Owner = Propietario, Width = 760 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = mensaje, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var opciones = new List<RadioButton>();
        for (var i = 0; i < fichas.Count; i++)
        {
            var contenido = new StackPanel();
            contenido.Children.Add(new TextBlock { Text = fichas[i].Titulo + (i == recomendada ? "  (propuesta)" : ""), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            contenido.Children.Add(new TextBlock { Text = fichas[i].Detalle, TextWrapping = TextWrapping.Wrap, Style = (Style)dialogo.FindResource("Texto.Apagado") });
            var r = new RadioButton { Content = contenido, GroupName = "FichaBuena", IsChecked = i == recomendada, Margin = new Thickness(0, 0, 0, 10),
                ToolTip = "Esta ficha se queda: conserva su nombre, NIF y domicilio, y recibe todo lo de las demás" };
            opciones.Add(r);
            panel.Children.Add(r);
        }
        dialogo.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 520 };
        var seguir = new Button { Content = "Seguir", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Muestra lo que pasará a la ficha elegida antes de fusionar" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No fusiona nada" };
        seguir.Click += (_, _) => dialogo.DialogResult = true;
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, seguir } };
        if (dialogo.ShowDialog() != true) return null;
        var elegida = opciones.FindIndex(o => o.IsChecked == true);
        return elegida < 0 ? null : elegida;
    }

    public (string Nombre, string? Descripcion)? PedirPerfilNuevo(string? nombrePropuesto)
    {
        var dialogo = new DialogoProConta { Title = "Nuevo perfil", Owner = Propietario, Width = 560 };
        var nombre = new TextBox { Text = nombrePropuesto ?? "", Width = 340, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = CatalogoPerfilesAccess.LongitudMaximaNombre,
            ToolTip = "Nombre del perfil, único en el catálogo (por ejemplo «Proveedor homologado»)" };
        var descripcion = new TextBox { Width = 480, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Para qué sirve el perfil (opcional)" };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "El perfil se crea al momento en el catálogo, para todos los terceros, y se asigna a esta ficha.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Nombre *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(nombre);
        panel.Children.Add(new TextBlock { Text = "Descripción", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 12, 0, 4) });
        panel.Children.Add(descripcion);
        dialogo.Content = panel;
        var crear = new Button { Content = "Crear y asignar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Crea el perfil en el catálogo y lo asigna a esta ficha" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No crea ningún perfil" };
        crear.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nombre.Text)) { nombre.Focus(); nombre.ToolTip = "Escribe el nombre del perfil"; return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, crear } };
        dialogo.Loaded += (_, _) => nombre.Focus();
        return dialogo.ShowDialog() == true ? (nombre.Text.Trim(), string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim()) : null;
    }
}
