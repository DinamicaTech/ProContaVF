using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Automatizaciones;
using ProConta.Correo;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Tablas;

namespace ProConta.App;

/// <summary>Fila de la tabla de acciones de «Automatizaciones».</summary>
internal sealed class FilaAccionAutomatizada(IAccionAutomatizada accion, EntradaAgenda entrada, string pendiente, string proxima, DateTime? proximaOrden)
{
    public IAccionAutomatizada Accion { get; } = accion;
    public EntradaAgenda Entrada { get; } = entrada;
    public ConfiguracionAccion Configuracion => Entrada.Configuracion;
    public bool Emite => Accion.EmiteOEnvia(Configuracion.Parametros);
    public string Nombre => Accion.Nombre;
    public string Nivel => PestanaAutomatizaciones.TextoNivel(Configuracion.Nivel);
    public string Horario => Configuracion.Horario.Texto;
    public string Ultima => Entrada.UltimaEjecucion?.ToString("dd/MM/yyyy HH:mm") ?? "Nunca";
    public DateTime UltimaOrden => Entrada.UltimaEjecucion ?? DateTime.MinValue;
    public string Resultado => Entrada.UltimoTexto is { Length: > 0 } t ? $"{Entrada.UltimoResultado}: {t}" : Entrada.UltimoResultado ?? "";
    public string Pendiente { get; } = pendiente;
    public string Proxima { get; } = proxima;
    public DateTime ProximaOrden { get; } = proximaOrden ?? DateTime.MaxValue;
    public string Ayuda => Accion.Descripcion;
}

/// <summary>Fila del historial de «Automatizaciones».</summary>
internal sealed class FilaHistorialAutomatizacion(LineaHistorial linea, string accion)
{
    public LineaHistorial Linea { get; } = linea;
    public string Fecha => Linea.Inicio.ToString("dd/MM/yyyy HH:mm");
    public DateTime FechaOrden => Linea.Inicio;
    public string Accion { get; } = accion;
    public string Resultado => Linea.Resultado switch
    {
        ResultadoAutomatizacion.Hecho => "Hecho",
        ResultadoAutomatizacion.Preparado => Linea.EstadoPreparado switch
        {
            EstadoPreparado.Ejecutado => "Preparado · ejecutado",
            EstadoPreparado.Descartado => "Preparado · descartado",
            _ => "Preparado · falta tu revisión",
        },
        _ => "Fallo",
    };
    public string Texto => Linea.Texto;
    public string Intentos => Linea.Intentos > 1 ? $"{Linea.Intentos} intentos" : "";
    public string Operador => Linea.Operador;
    public string Correo => Linea.Correo ?? "";
}

/// <summary>
/// Configuración › «Automatizaciones» (plataforma/automatizaciones): estado del agente y de la tarea de Windows que lo despierta, pausa
/// general, la lista de acciones de la sociedad con su nivel y horario, «Ejecutar ahora» y el historial con el detalle de cada línea (lo
/// preparado se ejecuta o descarta desde ahí; un fallo dice qué ha pasado, por qué y qué hacer). Solo quien tiene PLATAFORMA.AUTOMATIZACIONES.
/// </summary>
internal sealed class PestanaAutomatizaciones : IPestanaTrabajo
{
    private readonly MotorAutomatizaciones _motor;
    private readonly RepositorioAutomatizaciones _repo;
    private readonly string _idSociedad, _rutaBd, _rutaAgente;
    private readonly bool _esPruebas;
    private readonly Actor _actor;
    private readonly Action<string> _avisar;
    private readonly Func<Window> _ventana;
    private readonly Action _abrirRegistroErrores;

    private readonly ObservableCollection<FilaAccionAutomatizada> _acciones = [];
    private readonly ObservableCollection<FilaHistorialAutomatizacion> _historial = [];
    private readonly TablaProConta _tablaAcciones, _tablaHistorial;
    private readonly Border _banda = new() { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _bandaTitulo = new() { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _bandaTexto = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
    private readonly Button _bandaBoton = new() { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _correo = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBlock _estado = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
    private readonly Button _pausar, _ejecutarTodo, _actualizar;
    private readonly CheckBox _soloSeleccionadas;
    private readonly Grid _vista;
    private readonly DispatcherTimer _refresco;
    private EstadoAutomatizaciones _estadoBd = EstadoAutomatizaciones.Vacio;
    private EstadoTarea? _tarea;
    private Action? _accionBanda;
    private bool _ocupado, _cargando;

    public PestanaAutomatizaciones(MotorAutomatizaciones motor, string idSociedad, string rutaBd, bool esPruebas, string rutaAgente, Actor actor,
        Action<string> avisar, Func<Window> ventana, Action abrirRegistroErrores)
    {
        (_motor, _repo, _idSociedad, _rutaBd, _esPruebas, _rutaAgente, _actor, _avisar, _ventana, _abrirRegistroErrores) =
            (motor, motor.Repositorio, idSociedad, rutaBd, esPruebas, rutaAgente, actor, avisar, ventana, abrirRegistroErrores);

        _vista = new Grid { Margin = new Thickness(20) };
        foreach (var alto in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(2, GridUnitType.Star), GridLength.Auto, new GridLength(3, GridUnitType.Star) })
            _vista.RowDefinitions.Add(new RowDefinition { Height = alto, MinHeight = alto.IsStar ? 110 : 0 });

        // Cabecera: título, explicación y acciones generales.
        var cabecera = new DockPanel { LastChildFill = true };
        var botones = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(botones, Dock.Right);
        _pausar = new Button { Content = "Pausar todo", Style = Estilo("Boton") };
        _pausar.Click += async (_, _) => await PausarAsync();
        _ejecutarTodo = new Button { Content = "Ejecutar ahora lo pendiente", Style = Estilo("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Mira ya todas las acciones activas de esta sociedad y hace lo que tengan pendiente, como haría el agente, sin esperar a su horario" };
        _ejecutarTodo.Click += async (_, _) => await EjecutarAsync(_acciones.Where(f => f.Configuracion.Nivel != NivelAutomatizacion.Apagada).ToList(), todas: true);
        _actualizar = new Button { Content = "Actualizar", Style = Estilo("Boton"), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Vuelve a leer el estado del agente, de la tarea de Windows, de las acciones y el historial (se actualiza solo cada minuto)" };
        _actualizar.Click += async (_, _) => await CargarAsync();
        botones.Children.Add(_pausar);
        botones.Children.Add(_ejecutarTodo);
        botones.Children.Add(_actualizar);
        cabecera.Children.Add(botones);
        var textos = new StackPanel();
        textos.Children.Add(new TextBlock { Text = "Automatizaciones", Style = Estilo("Texto.TituloPantalla") });
        textos.Children.Add(new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10), Style = Estilo("Texto.Apagado"),
            Text = "Tareas que el agente de ProContaVF hace solo, cada una con su nivel y su horario, aunque el programa esté cerrado. " +
                   "Windows despierta al agente cada 15 minutos y al iniciar sesión; si algo falla o queda preparado, te avisa por correo y en Inicio.",
        });
        cabecera.Children.Add(textos);
        _vista.Children.Add(cabecera);

        // Banda del agente y de la tarea de Windows.
        var banda = new DockPanel();
        DockPanel.SetDock(_bandaBoton, Dock.Right);
        _bandaBoton.Click += (_, _) => _accionBanda?.Invoke();
        banda.Children.Add(_bandaBoton);
        banda.Children.Add(new StackPanel { Children = { _bandaTitulo, _bandaTexto } });
        _banda.Child = banda;
        var arriba = new StackPanel { Children = { _banda, _correo, _estado } };
        Grid.SetRow(arriba, 1);
        _vista.Children.Add(arriba);

        var titAcciones = new TextBlock { Text = "Acciones de esta sociedad", Style = Estilo("Texto.Seccion"), Margin = new Thickness(0, 4, 0, 6) };
        Grid.SetRow(titAcciones, 2);
        _vista.Children.Add(titAcciones);
        _tablaAcciones = new TablaProConta
        {
            ClavePreferencias = "plataforma.automatizaciones.acciones", TituloExportacion = "Automatizaciones", IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Extended, ItemsSource = _acciones,
            ToolTip = "Doble clic o Intro: configurar la acción. Clic derecho: ejecutar ahora, cambiar el nivel, configurar o ver su historial",
        };
        foreach (var (titulo, campo, ancho, orden) in new[]
        {
            ("Acción", nameof(FilaAccionAutomatizada.Nombre), 220.0, nameof(FilaAccionAutomatizada.Nombre)),
            ("Nivel", nameof(FilaAccionAutomatizada.Nivel), 140.0, nameof(FilaAccionAutomatizada.Nivel)),
            ("Horario", nameof(FilaAccionAutomatizada.Horario), 170.0, nameof(FilaAccionAutomatizada.Horario)),
            ("Última ejecución", nameof(FilaAccionAutomatizada.Ultima), 130.0, nameof(FilaAccionAutomatizada.UltimaOrden)),
            ("Resultado", nameof(FilaAccionAutomatizada.Resultado), 300.0, nameof(FilaAccionAutomatizada.Resultado)),
            ("Pendiente ahora", nameof(FilaAccionAutomatizada.Pendiente), 240.0, nameof(FilaAccionAutomatizada.Pendiente)),
            ("Próxima", nameof(FilaAccionAutomatizada.Proxima), 170.0, nameof(FilaAccionAutomatizada.ProximaOrden)),
        })
            _tablaAcciones.Columns.Add(new DataGridTextColumn { Header = titulo, Binding = new Binding(campo), Width = ancho, SortMemberPath = orden });
        _tablaAcciones.RowStyle = EstiloFilaConAyuda(nameof(FilaAccionAutomatizada.Ayuda));
        _tablaAcciones.ContextMenu = new ContextMenu();
        _tablaAcciones.ContextMenu.Opened += (_, _) => MenuAcciones(_tablaAcciones.ContextMenu);
        _tablaAcciones.MouseDoubleClick += async (_, e) =>
        {
            if (e.OriginalSource is DependencyObject o && Ascendiente<DataGridRow>(o) is { Item: FilaAccionAutomatizada f }) await ConfigurarAsync(f);
        };
        _tablaAcciones.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && Seleccionadas().Count == 1) { e.Handled = true; await ConfigurarAsync(Seleccionadas()[0]); }
        };
        _tablaAcciones.SelectionChanged += (_, _) => { if (_soloSeleccionadas!.IsChecked == true) _ = CargarHistorialAsync(); };
        Grid.SetRow(_tablaAcciones, 3);
        _vista.Children.Add(_tablaAcciones);

        var titHistorial = new DockPanel { Margin = new Thickness(0, 14, 0, 6) };
        _soloSeleccionadas = new CheckBox { Content = "Solo las acciones seleccionadas", VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Muestra solo el historial de las acciones seleccionadas arriba; sin marcar, el de todas" };
        _soloSeleccionadas.Click += async (_, _) => await CargarHistorialAsync();
        DockPanel.SetDock(_soloSeleccionadas, Dock.Right);
        titHistorial.Children.Add(_soloSeleccionadas);
        titHistorial.Children.Add(new TextBlock { Text = "Historial", Style = Estilo("Texto.Seccion"),
            ToolTip = "Solo hay línea cuando una acción ha hecho, preparado o fallado algo; las comprobaciones sin nada pendiente no dejan rastro" });
        Grid.SetRow(titHistorial, 4);
        _vista.Children.Add(titHistorial);
        _tablaHistorial = new TablaProConta
        {
            ClavePreferencias = "plataforma.automatizaciones.historial", TituloExportacion = "Historial de automatizaciones", IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Extended, ItemsSource = _historial,
            ToolTip = "Doble clic o Intro: ver el detalle (lo preparado se ejecuta o descarta desde ahí; un fallo dice qué hacer)",
        };
        foreach (var (titulo, campo, ancho, orden) in new[]
        {
            ("Fecha", nameof(FilaHistorialAutomatizacion.Fecha), 130.0, nameof(FilaHistorialAutomatizacion.FechaOrden)),
            ("Acción", nameof(FilaHistorialAutomatizacion.Accion), 200.0, nameof(FilaHistorialAutomatizacion.Accion)),
            ("Resultado", nameof(FilaHistorialAutomatizacion.Resultado), 190.0, nameof(FilaHistorialAutomatizacion.Resultado)),
            ("Qué ha hecho", nameof(FilaHistorialAutomatizacion.Texto), 420.0, nameof(FilaHistorialAutomatizacion.Texto)),
            ("Intentos", nameof(FilaHistorialAutomatizacion.Intentos), 90.0, nameof(FilaHistorialAutomatizacion.Intentos)),
            ("Quién", nameof(FilaHistorialAutomatizacion.Operador), 110.0, nameof(FilaHistorialAutomatizacion.Operador)),
            ("Correo", nameof(FilaHistorialAutomatizacion.Correo), 260.0, nameof(FilaHistorialAutomatizacion.Correo)),
        })
            _tablaHistorial.Columns.Add(new DataGridTextColumn { Header = titulo, Binding = new Binding(campo), Width = ancho, SortMemberPath = orden });
        var verDetalle = new MenuItem { Header = "Ver el detalle…", ToolTip = "Qué hizo, qué preparó o por qué falló, con lo que se puede hacer ahora" };
        verDetalle.Click += async (_, _) => { if (_tablaHistorial.SelectedItem is FilaHistorialAutomatizacion h) await DetalleAsync(h); };
        _tablaHistorial.ContextMenu = new ContextMenu { Items = { verDetalle } };
        _tablaHistorial.ContextMenu.Opened += (_, _) => verDetalle.IsEnabled = _tablaHistorial.SelectedItems.Count == 1;
        _tablaHistorial.MouseDoubleClick += async (_, e) =>
        {
            if (e.OriginalSource is DependencyObject o && Ascendiente<DataGridRow>(o) is { Item: FilaHistorialAutomatizacion h }) await DetalleAsync(h);
        };
        _tablaHistorial.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _tablaHistorial.SelectedItem is FilaHistorialAutomatizacion h) { e.Handled = true; await DetalleAsync(h); }
        };
        Grid.SetRow(_tablaHistorial, 5);
        _vista.Children.Add(_tablaHistorial);

        _refresco = new DispatcherTimer(TimeSpan.FromSeconds(60), DispatcherPriority.Background, async (_, _) => { if (!_ocupado) await CargarAsync(); }, Dispatcher.CurrentDispatcher);
        _refresco.Start();
        _ = CargarAsync();
    }

    public string Titulo => "Automatizaciones";
    public string Ayuda => "Tareas que el agente hace solo, con su nivel, su horario y su historial";
    public string Icono => "gear";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista;
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _refresco.Stop();
#pragma warning disable CS0067 // la pestaña no tiene cambios pendientes: cada cambio se guarda al hacerlo
    public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067

    internal static string TextoNivel(NivelAutomatizacion n) => n switch
    {
        NivelAutomatizacion.Automatica => "Automática",
        NivelAutomatizacion.PrepararYAvisar => "Preparar y avisar",
        _ => "Apagada",
    };

    private static Style Estilo(string clave) => (Style)Application.Current.FindResource(clave);
    private static Brush Pincel(string clave) => (Brush)Application.Current.FindResource(clave);

    private string NombreAccion(string codigo) => _motor.Accion(codigo)?.Nombre ?? codigo;

    private List<FilaAccionAutomatizada> Seleccionadas() => _tablaAcciones.SelectedItems.OfType<FilaAccionAutomatizada>().ToList();

    // ───────────── Carga ─────────────

    /// <summary>Lee el estado, la tarea de Windows, las acciones con lo que tienen pendiente y el historial.</summary>
    internal async Task CargarAsync()
    {
        if (_cargando) return;
        _cargando = true;
        try
        {
            var ahora = DateTime.Now;
            _estadoBd = await _repo.EstadoAsync();
            var nombreTarea = TareaWindows.Nombre(_rutaBd, _esPruebas);
            _tarea = await Task.Run(() => TareaWindows.Consultar(nombreTarea, _rutaAgente, _rutaBd));
            PintarBanda(ahora);
            _pausar.Content = _estadoBd.Pausada ? "Reanudar" : "Pausar todo";
            _pausar.ToolTip = _estadoBd.Pausada
                ? "Vuelve a dejar trabajar al agente: en su siguiente latido hará lo que haya quedado pendiente durante la pausa"
                : "Para todas las acciones de esta base de datos (todas las sociedades) hasta que pulses «Reanudar». Lo que quede pendiente no se pierde: se hace al reanudar";
            await CargarCorreoAsync();

            var seleccion = Seleccionadas().Select(f => f.Accion.Codigo).ToHashSet();
            var agenda = await _repo.AgendaAsync(_idSociedad, _motor.Acciones);
            var filas = new List<FilaAccionAutomatizada>();
            foreach (var e in agenda)
            {
                if (_motor.Accion(e.CodigoAccion) is not { } a) continue;
                var (pendiente, proxima, orden) = await PendienteYProximaAsync(a, e, ahora);
                filas.Add(new FilaAccionAutomatizada(a, e, pendiente, proxima, orden));
            }
            _acciones.Clear();
            foreach (var f in filas) _acciones.Add(f);
            foreach (var f in _acciones.Where(f => seleccion.Contains(f.Accion.Codigo))) _tablaAcciones.SelectedItems.Add(f);
            await CargarHistorialAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ErroresInesperados.Registro.Registrar(ex, "Automatizaciones: cargar la pantalla");
            _estado.Text = "No he podido leer las automatizaciones de la base de datos. Pulsa «Actualizar» en un momento; si sigue, mira el registro de errores (Configuración › Registro de errores).";
            _estado.Foreground = Pincel("Pincel.Rojo");
        }
        finally { _cargando = false; }
    }

    private async Task<(string Pendiente, string Proxima, DateTime? Orden)> PendienteYProximaAsync(IAccionAutomatizada a, EntradaAgenda e, DateTime ahora)
    {
        var cfg = e.Configuracion;
        string pendiente;
        try
        {
            if (await _repo.PreparadoPendienteAsync(_idSociedad, a.Codigo) is not null) pendiente = "Preparado, falta tu revisión";
            else
            {
                var p = await a.PendienteAsync(new ContextoAccion(_repo.Bd, _idSociedad, _actor, ahora, cfg, e.UltimoPeriodo, cfg.Horario.InicioPeriodo(ahora)), CancellationToken.None);
                pendiente = p?.Resumen ?? "Nada";
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ErroresInesperados.Registro.Registrar(ex, $"Automatizaciones: mirar lo pendiente de {a.Nombre}");
            pendiente = "No lo he podido mirar (ver el registro de errores)";
        }
        var siguienteLatido = _tarea?.ProximaEjecucion;
        string Latido() => siguienteLatido is DateTime s ? $"Siguiente latido, {s:HH:mm}" : "En el siguiente latido";
        if (cfg.Nivel == NivelAutomatizacion.Apagada) return (pendiente, "— (apagada)", null);
        if (_estadoBd.Pausada) return (pendiente, "En pausa", null);
        if (e.UltimoResultado == "Fallo") return (pendiente, "Reintento: " + Latido().ToLowerInvariant(), siguienteLatido ?? ahora);
        if (cfg.Horario.Toca(e.UltimoPeriodo, ahora)) return (pendiente, Latido(), siguienteLatido ?? ahora);
        var proxima = cfg.Horario.InicioSiguiente(ahora);
        return (pendiente, proxima.ToString(proxima.Date == ahora.Date ? "'Hoy,' HH:mm" : "dd/MM/yyyy HH:mm"), proxima);
    }

    private async Task CargarHistorialAsync()
    {
        var codigos = _soloSeleccionadas.IsChecked == true ? Seleccionadas().Select(f => f.Accion.Codigo).ToHashSet() : null;
        var lineas = await _repo.HistorialAsync(_idSociedad);
        _historial.Clear();
        foreach (var l in lineas.Where(l => codigos is null || codigos.Contains(l.CodigoAccion)))
            _historial.Add(new FilaHistorialAutomatizacion(l, NombreAccion(l.CodigoAccion)));
        var atencion = lineas.Count(l => l.EsperaRevision);
        _estado.Foreground = Pincel("Pincel.Texto2");
        _estado.Text = (lineas.Count == 0 ? "Aún no hay nada en el historial de esta sociedad." : $"{lineas.Count} {(lineas.Count == 1 ? "línea" : "líneas")} en el historial.")
            + (atencion == 0 ? "" : $" {atencion} {(atencion == 1 ? "espera" : "esperan")} tu revisión: doble clic en la línea para ejecutarla o descartarla.");
    }

    private async Task CargarCorreoAsync()
    {
        var admins = await _repo.CorreosAdministradoresAsync();
        var ejercicio = await _repo.EjercicioCorreoAsync(_idSociedad, DateTime.Now.Year);
        var cuenta = ejercicio is { } ej ? await new RepositorioCuentasCorreo(_repo.Bd).ObtenerPorEjercicioAsync(ej.IdSociedadEjercicio) : null;
        var a = admins.Count == 0 ? "ningún administrador tiene correo en su ficha de tercero" : string.Join(", ", admins);
        var d = cuenta is { Activa: true } ? $"desde {cuenta.Direccion} (cuenta del ejercicio {ejercicio!.Value.Ejercicio})" : "sin cuenta de correo activa en el ejercicio";
        _correo.Text = $"Avisos por correo: a {a}, {d}." + (admins.Count == 0 || cuenta is not { Activa: true }
            ? " Sin eso no llegan los correos (los avisos siguen saliendo en Inicio). Pon el correo del administrador en su ficha y la cuenta en Configuración › Parámetros › Correo."
            : "");
        _correo.Foreground = Pincel(admins.Count == 0 || cuenta is not { Activa: true } ? "Pincel.Aviso" : "Pincel.Texto2");
    }

    /// <summary>La banda dice en una línea si el agente funciona y, si no, qué hacer, con el botón que lo arregla.</summary>
    private void PintarBanda(DateTime ahora)
    {
        var t = _tarea!;
        var latido = _estadoBd.UltimoLatido is DateTime u
            ? $"Último latido: {u:dd/MM/yyyy HH:mm}{(_estadoBd.EquipoLatido is { Length: > 0 } eq ? $" en {eq}" : "")}."
            : "El agente no ha despertado nunca con esta base de datos.";
        var proximo = t.ProximaEjecucion is DateTime p ? $" Próximo: {p:HH:mm}." : "";
        var otroEquipo = _estadoBd.EquipoAgente is { Length: > 0 } ea && !string.Equals(ea, Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? ea : null;
        _accionBanda = null;
        _bandaBoton.Visibility = Visibility.Collapsed;
        void Pintar(string tipo, string titulo, string texto)
        {
            (_banda.Background, _banda.BorderBrush, _bandaTitulo.Foreground) = tipo switch
            {
                "ok" => (Pincel("Pincel.VerdeSuave"), Pincel("Pincel.VerdeBorde"), Pincel("Pincel.Verde")),
                "error" => (Pincel("Pincel.RojoSuave"), Pincel("Pincel.RojoBorde"), Pincel("Pincel.Rojo")),
                _ => (Pincel("Pincel.AvisoSuave"), Pincel("Pincel.AvisoBorde"), Pincel("Pincel.Aviso")),
            };
            _bandaTitulo.Text = titulo;
            _bandaTexto.Text = texto;
        }
        void Boton(string texto, string ayuda, Action accion)
        {
            _bandaBoton.Content = texto;
            _bandaBoton.ToolTip = ayuda;
            _bandaBoton.Style = Estilo("Boton.Primario");
            _bandaBoton.Visibility = Visibility.Visible;
            _accionBanda = accion;
        }
        if (t.Situacion == SituacionTarea.NoExiste && otroEquipo is not null)
        {
            Pintar(_estadoBd.Atrasado(ahora) ? "aviso" : "ok", $"El agente trabaja desde el equipo {otroEquipo}",
                $"{latido} La tarea de Windows que lo despierta está en ese equipo; si ya no se usa, créala aquí.");
            Boton("Crear la tarea aquí", "Crea en este equipo la tarea de Windows que despierta al agente cada 15 minutos y al iniciar sesión", () => _ = CrearTareaAsync());
            return;
        }
        switch (t.Situacion)
        {
            case SituacionTarea.NoExiste:
                Pintar("error", "El agente no está programado en este equipo",
                    "Falta la tarea de Windows que lo despierta: mientras no exista, ninguna acción se hace sola (sí con «Ejecutar ahora»).");
                Boton("Crear la tarea de Windows", "Crea la tarea con tu usuario de Windows, sin guardar contraseña: cada 15 minutos y al iniciar sesión, mientras tengas la sesión abierta", () => _ = CrearTareaAsync());
                return;
            case SituacionTarea.Desactivada:
            case SituacionTarea.Distinta:
                Pintar("error", t.Situacion == SituacionTarea.Desactivada ? "La tarea de Windows del agente está desactivada" : "La tarea de Windows del agente no es la que toca",
                    (t.Detalle ?? "") + " " + latido);
                Boton("Reparar la tarea", "La vuelve a crear como debe ser: este programa, esta base de datos, cada 15 minutos y al iniciar sesión", () => _ = CrearTareaAsync());
                return;
            case SituacionTarea.Ilegible:
                Pintar("aviso", "No he podido leer la tarea de Windows del agente", (t.Detalle ?? "") + " " + latido);
                Boton("Volver a crearla", "Crea otra vez la tarea de Windows del agente, con tu usuario y sin contraseña", () => _ = CrearTareaAsync());
                return;
        }
        if (_estadoBd.Pausada)
            Pintar("aviso", "Automatizaciones en pausa",
                $"En pausa desde {_estadoBd.PausadaDesde:dd/MM/yyyy HH:mm}{(_estadoBd.PausadaPor is { Length: > 0 } por ? $" por {por}" : "")}: el agente despierta pero no hace nada. Pulsa «Reanudar» para seguir. {latido}");
        else if (_estadoBd.Atrasado(ahora))
            Pintar("aviso", "El agente va atrasado",
                $"{latido} Debería despertar cada 15 minutos: si el equipo estaba apagado o sin tu sesión abierta es normal, y lo pendiente se hará en cuanto despierte.{proximo}");
        else
            Pintar("ok", "El agente funciona", $"{latido}{proximo} Tarea de Windows correcta: cada 15 minutos y al iniciar sesión.");
    }

    // ───────────── Acciones generales ─────────────

    private async Task CrearTareaAsync()
    {
        if (!System.IO.File.Exists(_rutaAgente))
        {
            ServicioMensajes.Preguntar(_ventana(), "Falta el agente", $"No encuentro el agente en {_rutaAgente}.",
                ["Se instala junto a ProContaVF.exe, en su carpeta Agente.", "Vuelve a instalar ProContaVF y prueba otra vez."], new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
            return;
        }
        var nombre = TareaWindows.Nombre(_rutaBd, _esPruebas);
        var descripcion = $"Despierta al agente de ProContaVF ({(_esPruebas ? "pruebas" : "producción")}) con la base de datos {_rutaBd}. La crea y repara Configuración › Automatizaciones.";
        var error = await Task.Run(() => TareaWindows.Crear(nombre, _rutaAgente, _rutaBd, descripcion, DateTime.Now));
        if (error is not null)
        {
            ServicioMensajes.Preguntar(_ventana(), "No he podido crear la tarea de Windows", error,
                ["Qué hacer: comprueba que el Programador de tareas de Windows está en marcha y vuelve a intentarlo; si sigue, mira el registro de errores."],
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true));
            return;
        }
        await _repo.AnotarEquipoAgenteAsync(Environment.MachineName);
        _avisar($"Tarea de Windows «{nombre}» creada: el agente despertará cada 15 minutos y al iniciar sesión.");
        await CargarAsync();
    }

    private async Task PausarAsync()
    {
        var pausar = !_estadoBd.Pausada;
        await _repo.PausarAsync(pausar, _actor, DateTime.Now);
        _avisar(pausar ? "Automatizaciones en pausa: el agente no hará nada hasta que pulses «Reanudar»." : "Automatizaciones reanudadas: lo pendiente se hará en el siguiente latido.");
        await CargarAsync();
    }

    private async Task EjecutarAsync(IReadOnlyList<FilaAccionAutomatizada> filas, bool todas = false)
    {
        if (filas.Count == 0)
        {
            _avisar(todas ? "No hay ninguna acción activa en esta sociedad: las apagadas no se ejecutan; cámbiales el nivel con clic derecho › Nivel." : "Selecciona alguna acción.");
            return;
        }
        if (_ocupado) return;
        _ocupado = true;
        Mouse.OverrideCursor = Cursors.Wait;
        _ejecutarTodo.IsEnabled = false;
        try
        {
            var r = await _motor.EjecutarAhoraAsync(_idSociedad, filas.Select(f => f.Accion.Codigo), _actor);
            if (!r.EsCorrecto) ServicioMensajes.MostrarErrores(_ventana(), "No se ha ejecutado", r.Errores);
            else _avisar(r.Valor.Texto("Ejecutado ahora"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ErroresInesperados.Registro.Registrar(ex, "Automatizaciones: ejecutar ahora");
            _avisar("No se ha podido ejecutar: el error se ha guardado en Configuración › Registro de errores.");
        }
        finally
        {
            Mouse.OverrideCursor = null;
            _ejecutarTodo.IsEnabled = true;
            _ocupado = false;
        }
        await CargarAsync();
    }

    // ───────────── Menú contextual de las acciones ─────────────

    private void MenuAcciones(ContextMenu menu)
    {
        menu.Items.Clear();
        var sel = Seleccionadas();
        if (sel.Count == 0) { menu.Items.Add(new MenuItem { Header = "Selecciona una o varias acciones", IsEnabled = false }); return; }
        var uno = sel.Count == 1 ? sel[0] : null;
        MenuItem Opcion(string texto, string ayuda, Func<Task> accion, bool activa = true, string? tecla = null)
        {
            var m = new MenuItem { Header = texto, ToolTip = ayuda, IsEnabled = activa, InputGestureText = tecla ?? "" };
            m.Click += async (_, _) => await accion();
            ToolTipService.SetShowOnDisabled(m, true);
            return m;
        }
        menu.Items.Add(Opcion(sel.Count == 1 ? "Ejecutar ahora" : $"Ejecutar ahora ({sel.Count})",
            sel.All(f => f.Configuracion.Nivel == NivelAutomatizacion.Apagada) ? "Una acción apagada no se ejecuta: para poder ejecutarla, cámbiale antes el nivel (clic derecho › Nivel)" : "Comprueba ya lo pendiente y lo hace según su nivel, sin esperar a su horario (las apagadas de la selección no se ejecutan)",
            () => EjecutarAsync(sel), sel.Any(f => f.Configuracion.Nivel != NivelAutomatizacion.Apagada)));
        if (uno is not null)
        {
            var preparada = _historial.FirstOrDefault(h => h.Linea.CodigoAccion == uno.Accion.Codigo && h.Linea.EsperaRevision);
            var fallo = uno.Entrada.UltimoResultado == "Fallo" ? _historial.FirstOrDefault(h => h.Linea.CodigoAccion == uno.Accion.Codigo && h.Linea.Resultado == ResultadoAutomatizacion.Fallo) : null;
            if (preparada is not null) menu.Items.Add(Opcion("Revisar lo preparado…", "Lo que dejó preparado: ejecutarlo tal cual o descartarlo", () => DetalleAsync(preparada)));
            if (fallo is not null) menu.Items.Add(Opcion("Ver el fallo…", "Qué ha pasado, por qué y qué hacer", () => DetalleAsync(fallo)));
        }
        menu.Items.Add(new Separator());
        var nivel = new MenuItem { Header = "Nivel" };
        var todasEmiten = sel.All(f => f.Emite);
        foreach (var n in new[] { NivelAutomatizacion.Automatica, NivelAutomatizacion.PrepararYAvisar, NivelAutomatizacion.Apagada })
        {
            var (ayuda, activa) = n switch
            {
                NivelAutomatizacion.PrepararYAvisar when !todasEmiten => ("Solo las acciones que emiten o envían algo pueden dejarlo preparado para tu revisión", false),
                NivelAutomatizacion.PrepararYAvisar => ("Lo deja preparado, sin emitir ni enviar nada, y te avisa para que lo revises", true),
                NivelAutomatizacion.Automatica when sel.Count > 1 && sel.Any(f => f.Emite) =>
                    ("Pasar a «Automática» una acción que emite o envía se hace desde «Configurar…», una a una, porque pide confirmación", false),
                NivelAutomatizacion.Automatica => ("La hace sola cuando toca y te avisa si falla", true),
                _ => ("No se hace: ni sola ni con «Ejecutar ahora»", true),
            };
            var m = Opcion(TextoNivel(n), ayuda, () => CambiarNivelAsync(sel, n), activa);
            m.IsCheckable = false;
            m.IsChecked = sel.All(f => f.Configuracion.Nivel == n);
            nivel.Items.Add(m);
        }
        menu.Items.Add(nivel);
        menu.Items.Add(Opcion("Configurar…", "Nivel, horario y correos de la acción", () => ConfigurarAsync(uno!), uno is not null, "Intro"));
        menu.Items.Add(Opcion("Ver su historial", "Deja en el historial solo las líneas de las acciones seleccionadas", async () =>
        {
            _soloSeleccionadas.IsChecked = true;
            await CargarHistorialAsync();
        }));
    }

    private async Task CambiarNivelAsync(IReadOnlyList<FilaAccionAutomatizada> filas, NivelAutomatizacion nivel)
    {
        if (nivel == NivelAutomatizacion.Automatica && filas.Count == 1 && filas[0].Emite && filas[0].Configuracion.Nivel != nivel && !ConfirmarAutomatica(filas[0].Accion))
            return;
        var errores = new List<Error>();
        foreach (var f in filas)
        {
            if (f.Configuracion.Nivel == nivel) continue;
            var r = await _repo.GuardarConfiguracionAsync(_idSociedad, f.Accion.Codigo, f.Configuracion with { Nivel = nivel }, f.Entrada.Version, _actor, DateTime.Now, f.Accion.Nombre);
            errores.AddRange(r.Errores);
        }
        if (errores.Count > 0) ServicioMensajes.MostrarErrores(_ventana(), "No se ha cambiado el nivel", errores);
        else _avisar($"Nivel «{TextoNivel(nivel)}» guardado.");
        await CargarAsync();
    }

    private bool ConfirmarAutomatica(IAccionAutomatizada accion) =>
        ServicioMensajes.Preguntar(_ventana(), $"¿«{accion.Nombre}» en automática?",
            "Esta acción emite o envía algo que no tiene vuelta atrás. En «Automática» lo hará sola cuando toque, sin que lo revises antes.",
            ["Si falla, te llegará un correo y un aviso en Inicio.", "Puedes volver a «Preparar y avisar» o apagarla cuando quieras."],
            new OpcionMensaje("Pasar a automática", "La acción se hará sola, sin revisión previa", Principal: true),
            new OpcionMensaje("Cancelar", "Deja el nivel como estaba", Cancelar: true)) == 0;

    // ───────────── Ventana de configuración ─────────────

    private async Task ConfigurarAsync(FilaAccionAutomatizada fila)
    {
        var accion = fila.Accion;
        var cfg = fila.Configuracion;
        var cuerpo = new StackPanel { Width = 520 };
        cuerpo.Children.Add(new TextBlock { Text = accion.Descripcion, TextWrapping = TextWrapping.Wrap, Style = Estilo("Texto.Apagado"), Margin = new Thickness(0, 0, 0, 12) });

        ComboBox? modo = null;
        if (accion is AccionPrueba)
        {
            cuerpo.Children.Add(Seccion("Comportamiento de prueba"));
            modo = new ComboBox { Margin = new Thickness(0, 0, 0, 12), ToolTip = "Para probar el motor: anotar una línea, fallar a propósito (correo y aviso de fallo) o simular un envío (deja algo preparado)" };
            foreach (var m in Enum.GetValues<ModoPrueba>()) modo.Items.Add(new ComboBoxItem { Content = AccionPrueba.TextoModo(m), Tag = m });
            modo.SelectedIndex = (int)AccionPrueba.Modo(cfg.Parametros);
            cuerpo.Children.Add(modo);
        }
        string? Parametros() => modo?.SelectedItem is ComboBoxItem { Tag: ModoPrueba m } ? (m == ModoPrueba.Anotar ? null : m.ToString()) : cfg.Parametros;
        bool Emite() => accion.EmiteOEnvia(Parametros());

        cuerpo.Children.Add(Seccion("Nivel"));
        var auto = new RadioButton { Content = "Automática: la hace sola cuando toca", GroupName = "nivel", Margin = new Thickness(0, 2, 0, 2) };
        var prep = new RadioButton { Content = "Preparar y avisar: la deja preparada y te avisa para revisarla", GroupName = "nivel", Margin = new Thickness(0, 2, 0, 2) };
        var apag = new RadioButton { Content = "Apagada: no se hace, ni sola ni con «Ejecutar ahora»", GroupName = "nivel", Margin = new Thickness(0, 2, 0, 12) };
        ToolTipService.SetShowOnDisabled(prep, true);
        (cfg.Nivel switch { NivelAutomatizacion.Automatica => auto, NivelAutomatizacion.PrepararYAvisar => prep, _ => apag }).IsChecked = true;
        cuerpo.Children.Add(auto);
        cuerpo.Children.Add(prep);
        cuerpo.Children.Add(apag);

        cuerpo.Children.Add(Seccion("Horario"));
        var tipo = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (t, texto) in new[] { (TipoHorario.CadaLatido, "Cada latido (15 min)"), (TipoHorario.CadaHora, "Cada hora"), (TipoHorario.CadaDia, "Cada día"), (TipoHorario.CadaSemana, "Cada semana"), (TipoHorario.CadaMes, "Cada mes") })
            tipo.Items.Add(new ComboBoxItem { Content = texto, Tag = t });
        tipo.SelectedIndex = (int)cfg.Horario.Tipo;
        var dia = new ComboBox { Width = 130, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Día de la semana" };
        for (var d = 1; d <= 7; d++) dia.Items.Add(new ComboBoxItem { Content = Horario.NombreDia(d), Tag = d });
        dia.SelectedIndex = (cfg.Horario.DiaSemana ?? 1) - 1;
        var diaMes = new TextBox { Width = 50, Margin = new Thickness(8, 0, 0, 0), Text = (cfg.Horario.DiaMes ?? 1).ToString(), Style = Estilo("Campo.Numero"),
            ToolTip = "Día del mes, del 1 al 28 (así existe en todos los meses)" };
        var hora = new TextBox { Width = 64, Margin = new Thickness(8, 0, 0, 0), Text = Horario.HoraTexto(cfg.Horario.Hora ?? new TimeSpan(8, 0, 0)), Style = Estilo("Campo.Mono"),
            ToolTip = "Hora a partir de la cual se hace, en formato HH:MM (por ejemplo 08:00). Si el equipo está apagado a esa hora, se hace en cuanto despierte el agente" };
        var lineaHorario = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { tipo, dia, diaMes, hora } };
        cuerpo.Children.Add(lineaHorario);
        var errorHorario = new TextBlock { Foreground = Pincel("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 2, 0, 0) };
        cuerpo.Children.Add(errorHorario);
        cuerpo.Children.Add(new TextBlock { Text = "Si el equipo está apagado cuando toca, se hace en cuanto el agente despierte; nunca dos veces el mismo periodo.", Style = Estilo("Texto.Apagado"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) });

        cuerpo.Children.Add(Seccion("Correos de aviso"));
        cuerpo.Children.Add(new TextBlock { Text = "Avisos a (vacío: a los administradores)", Style = Estilo("Texto.Apagado"), Margin = new Thickness(0, 0, 0, 2) });
        var avisosA = new TextBox { Text = cfg.CorreoAvisos ?? "", Width = 360, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 2),
            ToolTip = "Direcciones que reciben los avisos de esta acción, separadas por «;». Para contestar «SÍ» o «NO» a lo preparado, la dirección tiene que estar en Remitentes autorizados con «Puede ejecutar automatizaciones»." };
        var errorAvisos = new TextBlock { Foreground = Pincel("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 4) };
        cuerpo.Children.Add(avisosA);
        cuerpo.Children.Add(errorAvisos);
        var correoHecho = new CheckBox { Content = "Cuando la haga (resumen de lo hecho)", IsChecked = cfg.CorreoHecho, Margin = new Thickness(0, 2, 0, 2) };
        var correoPrep = new CheckBox { Content = "Cuando la deje preparada (siempre)", IsChecked = true, IsEnabled = false, Margin = new Thickness(0, 2, 0, 2), ToolTip = "Lo preparado espera tu revisión: el aviso no se puede quitar" };
        var correoFallo = new CheckBox { Content = "Cuando falle (siempre; un fallo repetido no manda más correos)", IsChecked = true, IsEnabled = false, Margin = new Thickness(0, 2, 0, 6), ToolTip = "Un fallo siempre avisa: no se puede quitar" };
        ToolTipService.SetShowOnDisabled(correoPrep, true);
        ToolTipService.SetShowOnDisabled(correoFallo, true);
        cuerpo.Children.Add(correoHecho);
        cuerpo.Children.Add(correoPrep);
        cuerpo.Children.Add(correoFallo);
        var asuntos = new TextBlock { Style = Estilo("Texto.Mono"), TextWrapping = TextWrapping.Wrap, Foreground = Pincel("Pincel.Texto2"), Margin = new Thickness(0, 4, 0, 0),
            ToolTip = "Asuntos fijos, para que puedas filtrarlos en tu correo" };
        cuerpo.Children.Add(new TextBlock { Text = "Asuntos (no cambian):", Style = Estilo("Texto.Apagado"), Margin = new Thickness(0, 4, 0, 0) });
        cuerpo.Children.Add(asuntos);

        void Refrescar()
        {
            var emite = Emite();
            prep.IsEnabled = emite;
            prep.ToolTip = emite ? "Lo deja preparado sin emitir ni enviar nada y te avisa; lo ejecutas o descartas desde el historial"
                                 : "Solo las acciones que emiten o envían algo pueden dejarlo preparado: esta no tiene nada que revisar";
            if (!emite && prep.IsChecked == true) auto.IsChecked = true;
            correoPrep.Visibility = emite ? Visibility.Visible : Visibility.Collapsed;
            var t = tipo.SelectedItem is ComboBoxItem { Tag: TipoHorario x } ? x : TipoHorario.CadaLatido;
            dia.Visibility = t == TipoHorario.CadaSemana ? Visibility.Visible : Visibility.Collapsed;
            diaMes.Visibility = t == TipoHorario.CadaMes ? Visibility.Visible : Visibility.Collapsed;
            hora.Visibility = t is TipoHorario.CadaDia or TipoHorario.CadaSemana or TipoHorario.CadaMes ? Visibility.Visible : Visibility.Collapsed;
            asuntos.Text = string.Join(Environment.NewLine, AsuntosAutomatizaciones.Todos(accion.Nombre, emite));
        }
        tipo.SelectionChanged += (_, _) => Refrescar();
        if (modo is not null) modo.SelectionChanged += (_, _) => Refrescar();
        Refrescar();

        var dialogo = new DialogoProConta { Title = $"Configurar «{accion.Nombre}»", Owner = _ventana(), SizeToContent = SizeToContent.WidthAndHeight };
        var cancelar = new Button { Content = "Cancelar", Style = Estilo("Boton"), IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        var guardar = new Button { Content = "Guardar", Style = Estilo("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, ToolTip = "Guarda el nivel, el horario y los correos de la acción" };
        cancelar.Click += (_, _) => dialogo.Terminar(false);
        ConfiguracionAccion? nueva = null;
        guardar.Click += (_, _) =>
        {
            var t = tipo.SelectedItem is ComboBoxItem { Tag: TipoHorario x } ? x : TipoHorario.CadaLatido;
            TimeSpan? h = null;
            int? ds = null, dm = null;
            string? error = null;
            if (t is TipoHorario.CadaDia or TipoHorario.CadaSemana or TipoHorario.CadaMes)
            {
                h = Horario.LeerHora(hora.Text);
                if (h is null) error = $"La hora «{hora.Text}» no vale: escríbela como HH:MM, por ejemplo 08:00.";
            }
            if (t == TipoHorario.CadaSemana) ds = dia.SelectedItem is ComboBoxItem { Tag: int d } ? d : 1;
            if (t == TipoHorario.CadaMes)
            {
                if (int.TryParse(diaMes.Text.Trim(), out var d) && d is >= 1 and <= 28) dm = d;
                else error = $"El día del mes «{diaMes.Text}» no vale: pon un número del 1 al 28 (así existe en todos los meses; para fin de mes usa el 28 o el día 1 siguiente).";
            }
            if (error is not null)
            {
                errorHorario.Text = error;
                errorHorario.Visibility = Visibility.Visible;
                return;
            }
            var avisos = avisosA.Text.Trim();
            var malas = (cfg with { CorreoAvisos = avisos }).DestinatariosAvisos
                .Where(d => !System.Net.Mail.MailAddress.TryCreate(d, out var m) || m.Address != d).ToList();
            if (malas.Count > 0 || avisos.Length > 255)
            {
                errorAvisos.Text = malas.Count > 0 ? $"«{string.Join("», «", malas)}» no es una dirección de correo." : "Demasiadas direcciones (caben 255 caracteres).";
                errorAvisos.Visibility = Visibility.Visible;
                return;
            }
            var n = auto.IsChecked == true ? NivelAutomatizacion.Automatica : prep.IsChecked == true ? NivelAutomatizacion.PrepararYAvisar : NivelAutomatizacion.Apagada;
            if (n == NivelAutomatizacion.Automatica && Emite() && (cfg.Nivel != NivelAutomatizacion.Automatica || !accion.EmiteOEnvia(cfg.Parametros)) && !ConfirmarAutomatica(accion))
                return;
            nueva = new ConfiguracionAccion(n, new Horario(t, h, ds, dm), correoHecho.IsChecked == true, Parametros(), avisos.Length == 0 ? null : avisos);
            dialogo.Terminar(true);
        };
        dialogo.Content = cuerpo;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancelar, guardar } };
        dialogo.BotonGuardar = guardar;
        if (dialogo.ShowDialog() != true || nueva is null) return;
        var r = await _repo.GuardarConfiguracionAsync(_idSociedad, accion.Codigo, nueva, fila.Entrada.Version, _actor, DateTime.Now, accion.Nombre);
        if (!r.EsCorrecto) ServicioMensajes.MostrarErrores(_ventana(), "No se ha guardado la configuración", r.Errores);
        else _avisar($"«{accion.Nombre}»: {TextoNivel(nueva.Nivel).ToLowerInvariant()}, {nueva.Horario.Texto.ToLowerInvariant()}.");
        await CargarAsync();
    }

    private TextBlock Seccion(string texto) => new() { Text = texto, Style = Estilo("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) };

    // ───────────── Detalle de una línea del historial ─────────────

    private async Task DetalleAsync(FilaHistorialAutomatizacion fila)
    {
        var l = await _repo.LineaAsync(fila.Linea.IdEjecucion) ?? fila.Linea;
        var cuerpo = new StackPanel { Width = 600 };
        void Linea(string titulo, string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return;
            cuerpo.Children.Add(new TextBlock { Text = titulo, Style = Estilo("Texto.Seccion"), Margin = new Thickness(0, 10, 0, 2) });
            cuerpo.Children.Add(new TextBox { Text = texto, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) });
        }
        var cuando = $"{l.Inicio:dd/MM/yyyy HH:mm:ss}, {Math.Max(0, (int)l.Duracion.TotalSeconds)} s, por {l.Operador}" +
            (l.Intentos > 1 ? $". {l.Intentos} intentos, el último el {l.UltimoIntento:dd/MM/yyyy HH:mm}" : "");
        cuerpo.Children.Add(new Nota
        {
            Tipo = l.Resultado switch { ResultadoAutomatizacion.Fallo => TipoNota.Error, ResultadoAutomatizacion.Preparado when l.EsperaRevision => TipoNota.Aviso, _ => TipoNota.Ok },
            Content = new TextBlock { Text = $"{fila.Resultado}: {l.Texto}", TextWrapping = TextWrapping.Wrap },
        });
        cuerpo.Children.Add(new TextBlock { Text = cuando, Style = Estilo("Texto.Apagado"), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });
        if (l.Fallo is { } f)
        {
            Linea("Qué ha pasado", f.QueHaPasado);
            Linea("Por qué", f.PorQue);
            Linea("Qué hacer", f.QueHacer);
        }
        if (l.Detalle.Count > 0) Linea("Detalle", string.Join(Environment.NewLine, l.Detalle));
        if (l.Resultado == ResultadoAutomatizacion.Preparado) Linea("Lo preparado", l.Preparado);
        if (l.EstadoPreparado is EstadoPreparado.Ejecutado or EstadoPreparado.Descartado)
            Linea("Revisión", $"{(l.EstadoPreparado == EstadoPreparado.Ejecutado ? "Ejecutado" : "Descartado")} por {l.OperadorResuelto} el {l.FechaResuelto:dd/MM/yyyy HH:mm}.");
        Linea("Correo", l.Correo);

        var dialogo = new DialogoProConta { Title = $"{NombreAccion(l.CodigoAccion)} · {l.Inicio:dd/MM/yyyy HH:mm}", Owner = _ventana(), SizeToContent = SizeToContent.WidthAndHeight };
        var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Func<Task>? despues = null;
        Button Boton(string texto, string ayuda, string estilo, Func<Task>? accion, bool cerrar = true)
        {
            var b = new Button { Content = texto, ToolTip = ayuda, Style = Estilo(estilo), Margin = new Thickness(8, 0, 0, 0) };
            b.Click += (_, _) => { despues = accion; dialogo.Terminar(accion is not null); };
            botones.Children.Add(b);
            return b;
        }
        if (l.Fallo is not null && !string.IsNullOrEmpty(l.RutaRegistroErrores))
            Boton("Ver en el registro de errores", "Abre Configuración › Registro de errores, donde está el detalle técnico para soporte", "Boton", () => { _abrirRegistroErrores(); return Task.CompletedTask; });
        if (l.EsperaRevision)
        {
            Boton("Cerrar", "Lo deja como está, esperando tu revisión", "Boton", null).IsCancel = true;
            Boton("Descartar", "No se hace esta vez; el agente lo volverá a preparar en el siguiente periodo de su horario", "Boton.Peligro", async () =>
            {
                var r = await _motor.DescartarPreparadoAsync(l.IdEjecucion, _actor);
                if (!r.EsCorrecto) ServicioMensajes.MostrarErrores(_ventana(), "No se ha descartado", r.Errores);
                else _avisar("Descartado: no se hará esta vez.");
            });
            Boton("Ejecutar", "Ejecuta tal cual lo preparado (emite o envía lo que se ve aquí)", "Boton.Primario", async () =>
            {
                var r = await _motor.EjecutarPreparadoAsync(l.IdEjecucion, _actor);
                if (!r.EsCorrecto) ServicioMensajes.MostrarErrores(_ventana(), "No se ha ejecutado", r.Errores);
                else _avisar(r.Valor == Desenlace.Hecho ? "Ejecutado lo preparado." : "No se ha podido ejecutar: mira el historial, tiene el fallo y qué hacer.");
            });
        }
        else
        {
            if (l.Resultado == ResultadoAutomatizacion.Fallo && _motor.Accion(l.CodigoAccion) is { } a)
                Boton("Reintentar ahora", "Vuelve a ejecutar la acción ya, sin esperar al siguiente latido", "Boton", () => EjecutarAsync(_acciones.Where(x => x.Accion.Codigo == a.Codigo).ToList()));
            Boton("Cerrar", "Cierra el detalle", "Boton.Primario", null).IsCancel = true;
        }
        dialogo.Content = new ScrollViewer { Content = cuerpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = SystemParameters.WorkArea.Height * 0.7 };
        dialogo.Botones = botones;
        dialogo.ShowDialog();
        if (despues is null) return;
        await despues();
        await CargarAsync();
    }

    // ───────────── Utilidades ─────────────

    private static Style EstiloFilaConAyuda(string campo)
    {
        var estilo = new Style(typeof(DataGridRow), (Style?)Application.Current.TryFindResource(typeof(DataGridRow)));
        estilo.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(campo)));
        return estilo;
    }

    private static T? Ascendiente<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null and not T) o = o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        return o as T;
    }
}
