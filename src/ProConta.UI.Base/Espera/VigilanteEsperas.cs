using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ProConta.UI.Base.Espera;

/// <summary>
/// Lo que se enseña en el aviso de espera: título, detalle, el paso de ahora (opcional) y el progreso de 0 a 1 (null: barra en
/// movimiento, no se sabe cuánto falta).
/// </summary>
public sealed record TextoEspera(string Titulo, string Detalle, string? Paso = null, double? Progreso = null);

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

    /// <summary>Lo que tarda en salir el aviso de un proceso que se declara él mismo (fase 2): 0,5 s, para no parpadear en lo rápido.</summary>
    public static readonly TimeSpan RetrasoProcesoPorDefecto = TimeSpan.FromMilliseconds(500);

    private static VigilanteEsperas? _actual;

    private readonly Dispatcher _ui;
    private readonly TimeSpan _umbral;
    private readonly TimeSpan _intervalo;
    private readonly TimeSpan _retrasoProceso;
    private readonly object _cerrojoProcesos = new();
    private readonly List<ProcesoEspera> _procesos = [];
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
        Func<IntPtr>? propietaria = null, TimeSpan? retrasoProceso = null)
    {
        _retrasoProceso = retrasoProceso ?? RetrasoProcesoPorDefecto;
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
        // Un diálogo modal abierto encima de un proceso (el resumen, el compositor de correo) esconde su aviso hasta que se cierra.
        System.Windows.Interop.ComponentDispatcher.EnterThreadModal += (_, _) => _actual?.EntrarModal();
        System.Windows.Interop.ComponentDispatcher.LeaveThreadModal += (_, _) => _actual?.SalirModal();
        _actual.Arrancar();
        ui.ShutdownStarted += (_, _) => _actual?.Detener();
    }

    /// <summary>Pantalla activa (el título de su pestaña); la pone el contenedor al cambiar de pestaña.</summary>
    public static string? Pantalla { get => _actual?._pantalla; set { if (_actual is { } v) v.PonerPantalla(value); } }

    /// <summary>Texto de la barra de estado: si se pone durante una espera («Generando el balance…»), es lo que dice el aviso.</summary>
    public static void Estado(string? texto) => _actual?.PonerEstado(texto);

    /// <summary>Última opción pulsada, para decir qué se estaba haciendo.</summary>
    public static void Accion(string? texto) => _actual?.PonerAccion(texto);

    /// <summary>
    /// Declara un proceso largo (fase 2): saca el aviso a los 0,5 s aunque la ventana siga respondiendo (la respuesta de la AEAT,
    /// los PDF o los correos van en segundo plano), con el título, el contador y el paso que le vaya pasando el proceso. Se cierra
    /// al desechar el objeto (<c>using</c>). Si dentro empieza otro (el envío por correo tras validar), el mismo aviso pasa a
    /// contar el de dentro y vuelve al de fuera al acabar. Si pasa de 2 s, se anota en el registro de esperas.
    /// <para><paramref name="unidad"/> es lo que se cuenta («Factura», «Línea», «Correo») y <paramref name="total"/> cuántos hay;
    /// sin total, la barra va y viene. <paramref name="anotacion"/> es lo que se escribe en «Qué hacía» del registro (por defecto,
    /// el título); el número de elementos se añade entre paréntesis.</para>
    /// <para>Sin vigilante (pruebas, consola) devuelve un proceso que no hace nada.</para>
    /// </summary>
    public static ProcesoEspera Proceso(string titulo, int? total = null, string? unidad = null, string? anotacion = null) =>
        _actual is { } v ? v.Empezar(titulo, total, unidad, anotacion) : new ProcesoEspera(null, titulo, total, unidad, anotacion);

    private int _modales;
    // El tiempo con un diálogo abierto encima no cuenta como espera del proceso (es el operador leyendo o escribiendo).
    internal void EntrarModal()
    {
        lock (_cerrojoProcesos)
        {
            var antes = _modales++;
            foreach (var p in _procesos) if (p.Modales == antes) p.EmpiezaModal();
        }
    }

    internal void SalirModal()
    {
        lock (_cerrojoProcesos)
        {
            if (_modales == 0) return;
            var ahora = --_modales;
            foreach (var p in _procesos) if (p.Modales == ahora) p.AcabaModal();
        }
    }

    internal ProcesoEspera Empezar(string titulo, int? total = null, string? unidad = null, string? anotacion = null)
    {
        lock (_cerrojoProcesos)
        {
            var p = new ProcesoEspera(this, titulo, total, unidad, anotacion) { Modales = _modales };
            _procesos.Add(p);
            return p;
        }
    }

    internal void Terminar(ProcesoEspera p)
    {
        TimeSpan duracion;
        lock (_cerrojoProcesos)
        {
            if (!_procesos.Remove(p)) return;
            duracion = Stopwatch.GetElapsedTime(p.Marca) - p.TiempoEnModal;
        }
        if (duracion < _umbral) return;
        var que = p.Total is > 0 ? $"{p.Anotacion} ({p.Total})" : p.Anotacion;
        _registro?.Anotar(new EsperaDetectada(p.Inicio, _pantalla, que, duracion));
    }

    /// <summary>
    /// El proceso que enseña el aviso: el último empezado, si el primero lleva al menos el retraso (los de dentro siguen en el mismo
    /// aviso sin esperar otra vez) y no hay encima un diálogo abierto después de empezarlo; o null.
    /// </summary>
    internal ProcesoEspera? ProcesoVisible()
    {
        lock (_cerrojoProcesos)
        {
            if (_procesos.Count == 0) return null;
            var ultimo = _procesos[^1];
            if (_modales > ultimo.Modales) return null;
            return Stopwatch.GetElapsedTime(_procesos[0].Marca) >= _retrasoProceso ? ultimo : null;
        }
    }

    internal bool HayProcesos { get { lock (_cerrojoProcesos) return _procesos.Count > 0; } }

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

    // Lo que enseña ahora el aviso (solo lo toca el hilo del vigilante).
    private TextoEspera? _visible;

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

            var conProceso = false;
            while (!_parar && latido.Status is DispatcherOperationStatus.Pending or DispatcherOperationStatus.Executing)
            {
                latido.Task.Wait(100);
                if (_parar) break;
                var pendiente = latido.Status is DispatcherOperationStatus.Pending or DispatcherOperationStatus.Executing;
                conProceso |= HayProcesos;
                Pintar(pendiente && Stopwatch.GetElapsedTime(enviado) >= _umbral ? (Texto(anterior), inicio) : null);
            }
            var duracion = Stopwatch.GetElapsedTime(enviado);
            conProceso |= HayProcesos;
            // Una congelación dentro de un proceso declarado ya la anota el proceso.
            if (duracion >= _umbral && latido.Status == DispatcherOperationStatus.Completed && !conProceso)
                _registro?.Anotar(new EsperaDetectada(inicio, _pantalla, QueHacia(anterior), duracion));
            for (var espera = TimeSpan.Zero; !_parar; espera += TimeSpan.FromMilliseconds(100))
            {
                Pintar(null);
                if (espera >= _intervalo) break;
                Thread.Sleep(TimeSpan.FromMilliseconds(Math.Min(100, Math.Max(1, (_intervalo - espera).TotalMilliseconds))));
            }
            if (_parar) { Pintar(null, forzarOcultar: true); return; }
        }
    }

    /// <summary>
    /// Pone el aviso que toca: el del proceso declarado si lo hay (aunque la ventana responda); si no, el genérico de la
    /// congelación (<paramref name="generico"/>); si ninguno, lo oculta.
    /// </summary>
    internal void Pintar((TextoEspera Texto, DateTime Inicio)? generico, bool forzarOcultar = false)
    {
        TextoEspera? texto = null;
        var inicio = DateTime.Now;
        if (!forzarOcultar && ProcesoVisible() is { } p) { texto = p.Texto(); inicio = p.Inicio; }
        else if (!forzarOcultar && generico is { } g) { texto = g.Texto; inicio = g.Inicio; }

        if (texto is null)
        {
            if (_visible is not null) _aviso.Ocultar();
            _visible = null;
            return;
        }
        // El mismo aviso sigue al pasar de un proceso a otro o de la congelación al proceso: solo cambia el texto.
        if (_visible is null) _aviso.Mostrar(texto, inicio, _propietaria());
        else if (texto != _visible) _aviso.Actualizar(texto);
        _visible = texto;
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
