using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Forma = System.Windows.Shapes.Path;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento.AccesosRapidos;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Navegacion;

namespace ProConta.App;

/// <summary>
/// Accesos rápidos de la cabecera (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45, plataforma/contenedor): clic derecho en una
/// opción del menú lateral la añade o la quita; los accesos salen en la cabecera, entre el trimestre y el operador, con «Más» para los que no
/// caben; clic derecho en un acceso lo abre, lo mueve o lo quita, y se ordenan arrastrándolos; Alt+1 … Alt+9 abren los nueve primeros.
/// Se guardan por operador en la tabla AccesosRapidos.
/// </summary>
public partial class VentanaPrincipal
{
    private const string FormatoArrastre = "ProConta.AccesoRapido";
    private ListaAccesosRapidos? _accesos;
    private IReadOnlyList<OpcionNavegacion> _opcionesMenu = [];
    private IAlmacenAccesosRapidos? _almacenAccesos;
    private int _idOperadorAccesos;
    private readonly SemaphoreSlim _guardandoAccesos = new(1, 1);
    private Button? _botonMas;
    private Point _inicioArrastre;
    private AccesoRapido? _arrastrando;

    /// <summary>Prepara los accesos rápidos con las opciones del menú y lee los del operador (sin esperar).</summary>
    private void IniciarAccesosRapidos(IReadOnlyList<OpcionNavegacion> opciones, IBaseDatos bd, int idOperador)
    {
        _opcionesMenu = opciones;
        _idOperadorAccesos = idOperador;
        _almacenAccesos = new RepositorioAccesosRapidos(bd);
        _accesos = new ListaAccesosRapidos(OpcionesParaAccesos(opciones));
        _accesos.Accesos.CollectionChanged += (_, _) => PintarAccesos();
        _accesos.Cambiado += (_, _) => _ = GuardarAccesosAsync();
        _botonMas = CrearBotonMas();
        TiraAccesos.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(FormatoArrastre) ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
        for (var n = 1; n <= OperativasPlataforma.AccesosRapidosConTecla; n++)
        {
            var posicion = n;
            InputBindings.Add(new Atajo(OperativasPlataforma.AccesoRapido(posicion), new ComandoDelegado(() => AbrirAcceso(posicion), () => _accesos?.EnPosicion(posicion) is not null))
            {
                Motivo = $"no tienes ningún acceso rápido en la posición {posicion}: añádelo con clic derecho en una opción del menú lateral",
            });
        }
        PintarAccesos();
        _ = CargarAccesosAsync();
    }

    /// <summary>
    /// Las opciones del menú que pueden ser acceso rápido: las que abren una pantalla o un proceso (sin hijas), menos Inicio. Una opción que sale
    /// en dos sitios es una sola, con la ruta y el icono de su sitio menos profundo (Líneas N43 en Bancos, no en Fin de trimestre).
    /// </summary>
    internal static IReadOnlyList<OpcionAcceso> OpcionesParaAccesos(IReadOnlyList<OpcionNavegacion> opciones)
    {
        var elegidas = new Dictionary<string, (OpcionAcceso Opcion, int Nivel)>(StringComparer.Ordinal);
        var orden = new List<string>();
        string area = "", submenu = "";
        Geometry? icono = null;
        for (var i = 0; i < opciones.Count; i++)
        {
            var o = opciones[i];
            if (o.Nivel == 0) { area = o.Titulo; icono = o.Icono; submenu = ""; }
            var tieneHijas = i + 1 < opciones.Count && opciones[i + 1].Nivel > o.Nivel;
            if (tieneHijas)
            {
                if (o.Nivel == 1) submenu = o.Titulo;
                o.PuedeSerAcceso = false;
                continue;
            }
            if (o.Nivel == 1) submenu = "";
            o.PuedeSerAcceso = o.ComandoOpcion is not null && o.Titulo != "Inicio";
            if (!o.PuedeSerAcceso) continue;
            var ruta = o.Nivel switch { 0 => o.Titulo, 1 => $"{area} › {o.Titulo}", _ => $"{area} › {submenu} › {o.Titulo}" };
            var opcion = new OpcionAcceso(o.Id, o.Titulo, ruta, o.Ayuda, o.Icono ?? icono, o.ComandoOpcion!);
            if (!elegidas.TryGetValue(o.Id, out var previa)) { elegidas[o.Id] = (opcion, o.Nivel); orden.Add(o.Id); }
            else if (o.Nivel < previa.Nivel) elegidas[o.Id] = (opcion, o.Nivel);
        }
        return orden.Select(id => elegidas[id].Opcion).ToList();
    }

    /// <summary>
    /// Opciones del menú que han cambiado de nombre (plataforma/contenedor 2026-12-11): el acceso rápido se guarda por el título de la opción,
    /// así que el guardado con el nombre antiguo se lee con el nuevo. Las dos pantallas de facturas pendientes de Compras son ya una.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> OpcionesRenombradas = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Facturas"] = "Facturas de venta",
        ["Facturas recibidas"] = "Facturas de compra",
        ["Facturas recurrentes pendientes"] = "Facturas pendientes",
        ["Facturas pendientes desde el banco"] = "Facturas pendientes",
        ["Tipologías de asientos"] = "Auditoría de asientos",
        ["Numerar facturas"] = "Conciliar N43 con facturas",
        ["Facturas pendientes de recibir"] = "Provisión facturas",
        ["Cuentas bancarias"] = "Importar movimientos",
    };

    private async Task CargarAccesosAsync()
    {
        try
        {
            var leidos = await _almacenAccesos!.LeerAsync(_idOperadorAccesos);
            var ids = leidos.Select(id => OpcionesRenombradas.GetValueOrDefault(id, id)).Distinct(StringComparer.Ordinal).ToList();
            _accesos!.Cargar(ids);
            // Los accesos guardados con el nombre antiguo de su opción se guardan ya con el nuevo.
            if (!leidos.SequenceEqual(ids, StringComparer.Ordinal)) _ = GuardarAccesosAsync();
        }
        catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido leer tus accesos rápidos: de momento la cabecera sale sin ellos.",
                "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Cambia de ejercicio o vuelve a entrar para leerlos otra vez; no añadas accesos ahora, o sustituirías los que tienes guardados."));
        }
    }

    private async Task GuardarAccesosAsync()
    {
        if (_accesos is null || _almacenAccesos is null) return;
        await _guardandoAccesos.WaitAsync();
        try
        {
            await _almacenAccesos.GuardarAsync(_idOperadorAccesos, _accesos.Ids);
        }
        catch (Exception ex) when (ex is ExcepcionDatos or InvalidOperationException or ArgumentException)
        {
            Avisar(ErrorDeExcepcion.Texto(ex, "No he podido guardar tus accesos rápidos: los tienes en la cabecera hasta que salgas, pero al volver a entrar saldrían los de antes.",
                "La base de datos no ha respondido: puede que otro programa la tenga ocupada o que su carpeta no esté disponible ahora.",
                "Vuelve a añadir, mover o quitar un acceso en un momento para intentarlo otra vez."));
        }
        finally
        {
            _guardandoAccesos.Release();
        }
    }

    private void AbrirAcceso(int posicion)
    {
        if (_accesos?.EnPosicion(posicion) is { } a && a.Opcion.Abrir.CanExecute(null)) a.Opcion.Abrir.Execute(null);
    }

    // ---------- menú lateral ----------

    /// <summary>Clic derecho en una opción del menú: Abrir y Añadir o Quitar de accesos rápidos. En los títulos de grupo y en Inicio no sale.</summary>
    private void AlAbrirMenuOpcion(object sender, ContextMenuEventArgs e)
    {
        if (sender is not Button { DataContext: OpcionNavegacion o } boton || !o.PuedeSerAcceso || _accesos is null || !_accesos.EsDisponible(o.Id))
        {
            e.Handled = true;
            return;
        }
        var menu = boton.ContextMenu ?? new ContextMenu();
        menu.Items.Clear();
        menu.Items.Add(new MenuItem { Header = "Abrir", FontWeight = FontWeights.SemiBold, Command = o.ComandoOpcion, ToolTip = o.Ayuda });
        menu.Items.Add(new Separator());
        if (_accesos.Contiene(o.Id))
            menu.Items.Add(new MenuItem
            {
                Header = "Quitar de accesos rápidos", Icon = Estrella(), Command = new ComandoDelegado(() => QuitarAcceso(o.Id)),
                ToolTip = "Quita su botón de la cabecera; la opción sigue en el menú",
            });
        else
            menu.Items.Add(new MenuItem
            {
                Header = "Añadir a accesos rápidos", Icon = Estrella(), Command = new ComandoDelegado(() => AnadirAcceso(o.Id)),
                ToolTip = "Pone un botón con esta opción en la cabecera, a la derecha de los que ya tienes. Son tuyos: te siguen en cualquier equipo",
            });
        boton.ContextMenu = menu;
    }

    private void AnadirAcceso(string id)
    {
        if (_accesos is null || !_accesos.Anadir(id)) return;
        var a = _accesos.Accesos[^1];
        Avisar($"«{a.Titulo}» está en tus accesos rápidos de la cabecera{(a.Tecla.Length > 0 ? $" ({a.Tecla})" : "")}.");
    }

    private void QuitarAcceso(string id)
    {
        if (_accesos?.Accesos.FirstOrDefault(a => a.Id == id) is not { } a || !_accesos.Quitar(id)) return;
        Avisar($"«{a.Titulo}» ya no está en tus accesos rápidos. Para volver a ponerlo, clic derecho en la opción del menú lateral.");
    }

    private Forma Estrella() => new()
    {
        Style = (Style)FindResource("Icono.Trazo12"), Data = (Geometry)FindResource("Icono.star"),
        Stroke = (Brush)FindResource("Pincel.Acento2"), Fill = (Brush)FindResource("Pincel.Acento2"),
    };

    // ---------- cabecera ----------

    /// <summary>Vuelve a poner los botones de la cabecera y las estrellas del menú.</summary>
    private void PintarAccesos()
    {
        if (_accesos is null || _botonMas is null) return;
        TiraAccesos.Children.Clear();
        foreach (var a in _accesos.Accesos) TiraAccesos.Children.Add(CrearBotonAcceso(a));
        TiraAccesos.Children.Add(_botonMas);
        var hay = _accesos.Accesos.Count > 0;
        TiraAccesos.Visibility = hay ? Visibility.Visible : Visibility.Collapsed;
        PistaAccesos.Visibility = hay ? Visibility.Collapsed : Visibility.Visible;
        foreach (var o in _opcionesMenu) o.EnAccesos = o.PuedeSerAcceso && _accesos.Contiene(o.Id);
    }

    private Button CrearBotonAcceso(AccesoRapido a)
    {
        var b = new Button
        {
            Style = (Style)FindResource("Boton.AccesoRapido"),
            Content = a,
            ContentTemplate = (DataTemplate)FindResource("Plantilla.AccesoRapido"),
            Command = a.Opcion.Abrir,
            AllowDrop = true,
            ContextMenu = new ContextMenu(),
        };
        AutomationProperties.SetName(b, "Acceso rápido " + a.Titulo);
        b.SetBinding(ToolTipProperty, new Binding(nameof(AccesoRapido.TextoAyuda)) { Source = a });
        b.ContextMenuOpening += (_, _) => RellenarMenuAcceso(b.ContextMenu, a);
        // Arrastrar para ordenar.
        b.PreviewMouseLeftButtonDown += (_, e) => { _inicioArrastre = e.GetPosition(TiraAccesos); _arrastrando = a; };
        b.PreviewMouseMove += (_, e) =>
        {
            if (_arrastrando != a || e.LeftButton != MouseButtonState.Pressed) return;
            var d = e.GetPosition(TiraAccesos) - _inicioArrastre;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _arrastrando = null;
            b.ReleaseMouseCapture();
            DragDrop.DoDragDrop(b, new DataObject(FormatoArrastre, a.Id), DragDropEffects.Move);
        };
        b.PreviewMouseLeftButtonUp += (_, _) => _arrastrando = null;
        b.DragOver += (_, e) =>
        {
            var vale = e.Data.GetData(FormatoArrastre) is string id && id != a.Id;
            e.Effects = vale ? DragDropEffects.Move : DragDropEffects.None;
            b.Tag = vale ? "Destino" : null;
            e.Handled = true;
        };
        b.DragLeave += (_, _) => b.Tag = null;
        b.Drop += (_, e) =>
        {
            b.Tag = null;
            e.Handled = true;
            if (e.Data.GetData(FormatoArrastre) is not string id || id == a.Id || _accesos is null) return;
            var destino = _accesos.Accesos.IndexOf(a);
            if (_accesos.MoverA(id, destino)) Avisar($"«{_accesos.Accesos[destino].Titulo}» movido a la posición {destino + 1} de tus accesos rápidos.");
        };
        return b;
    }

    /// <summary>Clic derecho en un acceso de la cabecera: Abrir, Mover a la izquierda, Mover a la derecha y Quitar.</summary>
    private void RellenarMenuAcceso(ContextMenu menu, AccesoRapido a)
    {
        menu.Items.Clear();
        var i = _accesos?.Accesos.IndexOf(a) ?? -1;
        var total = _accesos?.Accesos.Count ?? 0;
        menu.Items.Add(new MenuItem { Header = a.Opcion.Ruta, IsEnabled = false });
        menu.Items.Add(new MenuItem { Header = "Abrir", FontWeight = FontWeights.SemiBold, Command = a.Opcion.Abrir, InputGestureText = a.Tecla, ToolTip = a.Opcion.Ayuda });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            Header = "Mover a la izquierda", IsEnabled = i > 0, ToolTip = i > 0 ? "Lo pasa un puesto a la izquierda (también puedes arrastrarlo)" : "Ya es el primero",
            Command = new ComandoDelegado(() => _accesos?.Mover(a.Id, -1)),
        });
        menu.Items.Add(new MenuItem
        {
            Header = "Mover a la derecha", IsEnabled = i >= 0 && i < total - 1, ToolTip = i < total - 1 ? "Lo pasa un puesto a la derecha (también puedes arrastrarlo)" : "Ya es el último",
            Command = new ComandoDelegado(() => _accesos?.Mover(a.Id, 1)),
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            Header = "Quitar de accesos rápidos", Icon = Estrella(), Command = new ComandoDelegado(() => QuitarAcceso(a.Id)),
            ToolTip = "Quita su botón de la cabecera; la opción sigue en el menú",
        });
    }

    /// <summary>«Más»: los accesos que no caben en la cabecera, en un menú.</summary>
    private Button CrearBotonMas()
    {
        var contenido = new StackPanel { Orientation = Orientation.Horizontal };
        contenido.Children.Add(new TextBlock { Text = "Más", VerticalAlignment = VerticalAlignment.Center });
        contenido.Children.Add(new Forma
        {
            Style = (Style)FindResource("Icono.Trazo12"), Data = (Geometry)FindResource("Icono.chev"), Stroke = new SolidColorBrush(Color.FromRgb(0xC9, 0xD1, 0xE0)),
            Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        var mas = new Button
        {
            Style = (Style)FindResource("Boton.AccesoRapido"), Content = contenido,
            ToolTip = "Accesos rápidos que no caben en la cabecera. Quita o mueve alguno, o estrecha el menú lateral, para que quepan más",
        };
        AutomationProperties.SetName(mas, "Más accesos rápidos");
        mas.Click += (_, _) =>
        {
            if (_accesos is null) return;
            var menu = new ContextMenu { PlacementTarget = mas, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (var a in _accesos.Accesos.Skip(TiraAccesos.Visibles))
                menu.Items.Add(new MenuItem { Header = a.Titulo, Command = a.Opcion.Abrir, InputGestureText = a.Tecla, ToolTip = a.TextoAyuda });
            menu.IsOpen = true;
        };
        return mas;
    }
}
