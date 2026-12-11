using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ProConta.UI.Base.Espera;

/// <summary>Lo que se enseña en el aviso de espera: título, detalle y desde cuándo se espera.</summary>
public sealed record TextoEspera(string Titulo, string Detalle);

/// <summary>Quien pinta el aviso de espera (la ventana propia en su hilo; en las pruebas, un doble).</summary>
public interface IAvisoEspera
{
    /// <summary>Muestra el aviso centrado sobre la ventana <paramref name="propietaria"/> (o la pantalla si es cero), contando desde <paramref name="inicio"/>.</summary>
    void Mostrar(TextoEspera texto, DateTime inicio, IntPtr propietaria);
    /// <summary>Cambia el texto del aviso ya visible.</summary>
    void Actualizar(TextoEspera texto);
    void Ocultar();
}

/// <summary>
/// Vigilante de esperas (usabilidad/splash-screen, fase 1): un hilo aparte comprueba varias veces por segundo que la ventana
/// responde, con una tarea vacía de la misma prioridad que el teclado y el ratón. Si pasa más del umbral (2 s) sin responder,
/// saca el aviso de espera con la pantalla activa y lo que se estaba haciendo, lo cierra al volver y anota la espera en el
/// registro. Así se ve y se registra cualquier punto lento, aunque nadie lo haya marcado.
/// <para>Lo que se estaba haciendo sale, por este orden, del último texto de la barra de estado puesto durante la espera
/// (<see cref="Estado"/>) o de la última opción pulsada (botón, opción de menú o tecla de función), que se recogen solas.</para>
/// </summary>
public sealed class VigilanteEsperas
{
    /// <summary>Umbral a partir del cual se avisa y se anota.</summary>
    public static readonly TimeSpan UmbralPorDefecto = TimeSpan.FromSeconds(2);

    private static VigilanteEsperas? _actual;

    private readonly Dispatcher _ui;
    private readonly TimeSpan _umbral;
    private readonly TimeSpan _intervalo;
    private readonly IAvisoEspera _aviso;
    private readonly RegistroEsperas? _registro;
    private readonly Func<IntPtr> _propietaria;
    private volatile bool _parar;
    private Thread? _hilo;

    // Lo escribe el hilo de la ventana; lo lee el vigilante. Marcas en ticks de Stopwatch.
    private long _ultimoLatido;
    private volatile Anotacion? _accion;
    private volatile Anotacion? _estado;
    private volatile string? _pantalla;

    private sealed record Anotacion(string Texto, long Marca);

    public VigilanteEsperas(Dispatcher ui, IAvisoEspera aviso, RegistroEsperas? registro, TimeSpan? umbral = null, TimeSpan? intervalo = null,
        Func<IntPtr>? propietaria = null)
    {
        _ui = ui;
        _aviso = aviso;
        _registro = registro;
        _umbral = umbral ?? UmbralPorDefecto;
        _intervalo = intervalo ?? TimeSpan.FromMilliseconds(200);
        _propietaria = propietaria ?? (() => IntPtr.Zero);
        _ultimoLatido = Stopwatch.GetTimestamp();
    }

    /// <summary>
    /// Arranca el vigilante del programa sobre el hilo de la ventana actual, con el aviso en su propia ventana y el registro en
    /// Documentos. Recoge solo las opciones pulsadas (botones, menús y teclas de función).
    /// </summary>
    public static void Iniciar()
    {
        if (_actual is not null) return;
        var ui = Dispatcher.CurrentDispatcher;
        _actual = new VigilanteEsperas(ui, new VentanaEspera(), new RegistroEsperas(), propietaria: VentanaEspera.VentanaDelPrograma);
        RecogerOpciones();
        _actual.Arrancar();
        ui.ShutdownStarted += (_, _) => _actual?.Detener();
    }

    /// <summary>Pantalla activa (el título de su pestaña); la pone el contenedor al cambiar de pestaña.</summary>
    public static string? Pantalla { get => _actual?._pantalla; set { if (_actual is { } v) v.PonerPantalla(value); } }

    /// <summary>Texto de la barra de estado: si se pone durante una espera («Generando el balance…»), es lo que dice el aviso.</summary>
    public static void Estado(string? texto) => _actual?.PonerEstado(texto);

    /// <summary>Última opción pulsada, para decir qué se estaba haciendo.</summary>
    public static void Accion(string? texto) => _actual?.PonerAccion(texto);

    internal void PonerPantalla(string? pantalla) => _pantalla = string.IsNullOrWhiteSpace(pantalla) ? null : pantalla.Trim();
    internal void PonerEstado(string? texto) => _estado = string.IsNullOrWhiteSpace(texto) ? null : new Anotacion(texto.Trim(), Stopwatch.GetTimestamp());
    internal void PonerAccion(string? texto) => _accion = string.IsNullOrWhiteSpace(texto) ? null : new Anotacion(Limpiar(texto), Stopwatch.GetTimestamp());

    private static string Limpiar(string texto)
    {
        var t = texto.Replace("_", "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return t.Length > 80 ? t[..80] + "…" : t;
    }

    internal void Arrancar()
    {
        _hilo = new Thread(Vigilar) { IsBackground = true, Name = "Vigilante de esperas", Priority = ThreadPriority.AboveNormal };
        _hilo.Start();
    }

    internal void Detener()
    {
        _parar = true;
        _hilo?.Join(TimeSpan.FromSeconds(1));
    }

    private void Vigilar()
    {
        while (!_parar && !_ui.HasShutdownStarted)
        {
            var enviado = Stopwatch.GetTimestamp();
            var inicio = DateTime.Now;
            DispatcherOperation latido;
            try { latido = _ui.BeginInvoke(DispatcherPriority.Input, () => Interlocked.Exchange(ref _ultimoLatido, Stopwatch.GetTimestamp())); }
            catch (InvalidOperationException) { return; }
            var anterior = Interlocked.Read(ref _ultimoLatido);

            TextoEspera? visible = null;
            while (!_parar && latido.Status is DispatcherOperationStatus.Pending or DispatcherOperationStatus.Executing)
            {
                latido.Task.Wait(100);
                if (_parar || latido.Status is not (DispatcherOperationStatus.Pending or DispatcherOperationStatus.Executing)) break;
                if (Stopwatch.GetElapsedTime(enviado) < _umbral) continue;
                var texto = Texto(anterior);
                if (visible is null) _aviso.Mostrar(texto, inicio, _propietaria());
                else if (texto != visible) _aviso.Actualizar(texto);
                visible = texto;
            }
            var duracion = Stopwatch.GetElapsedTime(enviado);
            if (visible is not null) _aviso.Ocultar();
            if (duracion >= _umbral && latido.Status == DispatcherOperationStatus.Completed)
                _registro?.Anotar(new EsperaDetectada(inicio, _pantalla, QueHacia(anterior), duracion));
            if (_parar) return;
            Thread.Sleep(_intervalo);
        }
    }

    /// <summary>Lo que se estaba haciendo: el texto de estado puesto durante la espera o la opción pulsada justo antes.</summary>
    private string? QueHacia(long ultimoLatido)
    {
        if (_estado is { } e && e.Marca >= ultimoLatido) return e.Texto;
        if (_accion is { } a && (a.Marca >= ultimoLatido || Stopwatch.GetElapsedTime(a.Marca) < TimeSpan.FromSeconds(5) + _umbral))
            return string.Equals(a.Texto, _pantalla, StringComparison.CurrentCultureIgnoreCase) ? "Abrir la pantalla" : $"Opción «{a.Texto}»";
        return null;
    }

    /// <summary>«Trabajando en Modelos tributarios…» y, debajo, lo que se estaba haciendo («Abriendo la pantalla», «Opción «Contabilizar»»).</summary>
    internal TextoEspera Texto(long ultimoLatido)
    {
        var titulo = _pantalla is { } p ? $"Trabajando en {p}…" : "Trabajando…";
        var que = QueHacia(ultimoLatido);
        return new TextoEspera(titulo, que switch
        {
            null => "Un momento, por favor",
            "Abrir la pantalla" => "Abriendo la pantalla",
            _ => que
        });
    }

    // ---------- Recogida de las opciones pulsadas ----------

    private static bool _recogiendo;

    /// <summary>Escucha, en todas las ventanas, los clics en botones y opciones de menú y las teclas de función, Intro y Ctrl+tecla.</summary>
    private static void RecogerOpciones()
    {
        if (_recogiendo) return;
        _recogiendo = true;
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler((s, _) => Accion(Etiqueta(s as DependencyObject))), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(MenuItem), MenuItem.ClickEvent, new RoutedEventHandler((s, _) => Accion(Etiqueta(s as DependencyObject))), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (NombreTecla(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers) is { } t) Accion(t);
        }), handledEventsToo: true);
    }

    /// <summary>«Tecla F5», «Tecla Ctrl+G», «Tecla Intro»; null para las teclas de escribir y moverse.</summary>
    internal static string? NombreTecla(Key tecla, ModifierKeys mod)
    {
        if (tecla is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return null;
        var funcion = tecla is >= Key.F1 and <= Key.F24;
        var conCtrl = mod.HasFlag(ModifierKeys.Control) || mod.HasFlag(ModifierKeys.Alt);
        if (!funcion && !conCtrl && tecla != Key.Enter) return null;
        var prefijo = (mod.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mod.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (mod.HasFlag(ModifierKeys.Shift) ? "Mayús+" : "");
        var nombre = tecla switch { Key.Enter => "Intro", >= Key.D0 and <= Key.D9 => ((int)(tecla - Key.D0)).ToString(), _ => tecla.ToString() };
        return "Tecla " + prefijo + nombre;
    }

    /// <summary>El texto de un botón u opción de menú: su contenido, su cabecera, su nombre de automatización, su primer texto o su ayuda.</summary>
    internal static string? Etiqueta(DependencyObject? control)
    {
        if (control is null) return null;
        if (control is HeaderedItemsControl { Header: string h } && !string.IsNullOrWhiteSpace(h)) return h;
        if (control is ContentControl { Content: string c } && !string.IsNullOrWhiteSpace(c)) return c;
        var auto = System.Windows.Automation.AutomationProperties.GetName(control);
        if (!string.IsNullOrWhiteSpace(auto)) return auto;
        if (PrimerTexto(control) is { } t) return t;
        return control is FrameworkElement { ToolTip: string ayuda } && !string.IsNullOrWhiteSpace(ayuda) ? ayuda : null;
    }

    private static string? PrimerTexto(DependencyObject d)
    {
        var n = d is Visual ? VisualTreeHelper.GetChildrenCount(d) : 0;
        for (var i = 0; i < n; i++)
        {
            var hijo = VisualTreeHelper.GetChild(d, i);
            if (hijo is TextBlock { Text: { } t } && !string.IsNullOrWhiteSpace(t)) return t;
            if (PrimerTexto(hijo) is { } r) return r;
        }
        return null;
    }
}
