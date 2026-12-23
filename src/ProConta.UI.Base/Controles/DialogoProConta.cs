using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;

namespace ProConta.UI.Base.Controles;

/// <summary>
/// Diálogo (modal o, con <see cref="MostrarFlotante"/>, flotante) con el aspecto de las maquetas: título, contenido y botones al pie. Esc o el aspa cierran sin cambios.
/// Los cuadros de mensaje se reservan para errores que bloquean y piden una decisión (docs/plataforma/ui-base.md).
/// </summary>
public class DialogoProConta : Window
{
    static DialogoProConta()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(DialogoProConta), new FrameworkPropertyMetadata(typeof(DialogoProConta)));
        EdicionCampos.Instalar();
    }

    public static readonly DependencyProperty BotonesProperty = DependencyProperty.Register(nameof(Botones), typeof(object), typeof(DialogoProConta), new PropertyMetadata(null));

    /// <summary>Botones del pie (normalmente un StackPanel horizontal con Cancelar y el botón principal).</summary>
    public object? Botones { get => GetValue(BotonesProperty); set => SetValue(BotonesProperty, value); }

    /// <summary>
    /// Diálogo que se puede maximizar (botón o doble clic en el título) y cambiar de tamaño con el asa de la esquina. Lo
    /// fija quien crea el diálogo, antes de mostrarlo. Respeta su SizeToContent hasta que el operador cambia el tamaño.
    /// </summary>
    public bool Redimensionable { get; init; }

    /// <summary>Maximiza o restaura un diálogo redimensionable.</summary>
    public ICommand MaximizarCommand { get; }

    /// <summary>Cierra el diálogo sin aceptar.</summary>
    public ICommand CerrarCommand { get; }

    /// <summary>Cierra el diálogo aceptando.</summary>
    public ICommand AceptarCommand { get; }

    public DialogoProConta()
    {
        // WindowStartupLocation no es propiedad de dependencia: no puede ir en el estilo.
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CerrarCommand = new ComandoDelegado(() => Terminar(false));
        AceptarCommand = new ComandoDelegado(() => Terminar(true));
        Closed += (_, _) => { _cerrado = true; _flotante?.TrySetResult(_aceptado); };
        MaximizarCommand = new ComandoDelegado(Maximizar, () => Redimensionable);
    }


    private TaskCompletionSource<bool>? _flotante;
    private bool _aceptado, _cerrado;

    /// <summary>
    /// Muestra el diálogo sin bloquear el resto de ProContaVF (compras/pantallas 2026-12-23 08:15): flota sobre su ventana dueña (no «siempre
    /// encima» de Windows) y la tarea termina al cerrarlo, con true si se aceptó. Quien lo abre decide qué queda bloqueado mientras tanto.
    /// </summary>
    public Task<bool> MostrarFlotante()
    {
        _flotante = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Show();
        return _flotante.Task;
    }

    /// <summary>Cierra aceptando o no: en un diálogo modal fija DialogResult; en uno flotante (<see cref="MostrarFlotante"/>), lo cierra.</summary>
    public void Terminar(bool aceptado)
    {
        if (_cerrado) return;
        if (_flotante is null) { DialogResult = aceptado; return; }
        _aceptado = aceptado;
        Close();
    }

    private SizeToContent _ajusteAntes = SizeToContent.Manual;

    private void Maximizar()
    {
        if (!Redimensionable) return;
        // Al restaurar vuelve el ajuste al contenido que tenía (salvo que el operador lo cambiara con el asa).
        if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; SizeToContent = _ajusteAntes; return; }
        _ajusteAntes = SizeToContent;
        SizeToContent = SizeToContent.Manual;
        // Sin borde de Windows, maximizar taparía la barra de tareas: se limita al área de trabajo.
        var area = SystemParameters.WorkArea;
        MaxWidth = area.Width;
        MaxHeight = area.Height;
        WindowState = WindowState.Maximized;
    }

    private Button? _botonGuardar;

    /// <summary>
    /// Botón principal del diálogo cuando es de guardar (Guardar, Guardar y aplicar…). Ctrl+G (la tecla Guardar del catálogo de atajos)
    /// lo pulsa después de recoger el campo que se está escribiendo, y su ayuda muestra la tecla (usabilidad/guardar-en-un-paso 2026-12-07).
    /// </summary>
    public Button? BotonGuardar
    {
        get => _botonGuardar;
        set
        {
            _botonGuardar = value;
            if (value is not null) TeclaEnBoton.SetOperativa(value, OperativasPlataforma.Guardar);
            if (value?.ToolTip is string ayuda && !ayuda.Contains(" · ", StringComparison.Ordinal))
                value.ToolTip = CatalogoAtajos.Actual.ConTecla(OperativasPlataforma.Guardar, ayuda);
            else if (value is { ToolTip: null })
                value.ToolTip = CatalogoAtajos.Actual.ConTecla(OperativasPlataforma.Guardar, "Guarda lo que has escrito y cierra");
        }
    }

    /// <summary>
    /// Guardar en un paso: Ctrl+G pulsa <see cref="BotonGuardar"/> y Enter, antes de aceptar con el botón principal, recoge el campo que
    /// se está escribiendo. Si el campo no acepta su valor, no se acepta y el campo enseña su error.
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        var foco = Keyboard.FocusedElement as DependencyObject;
        if (_botonGuardar is not null && CatalogoAtajos.Actual.Coincide(OperativasPlataforma.Guardar, e))
        {
            e.Handled = true;
            if (!EdicionCampos.Recoger(foco, out _)) return;
            if (_botonGuardar is { IsEnabled: true, IsVisible: true } && new ButtonAutomationPeer(_botonGuardar).GetPattern(PatternInterface.Invoke) is IInvokeProvider pulsar)
                pulsar.Invoke();
            return;
        }
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && foco is TextBox { AcceptsReturn: false } && !EdicionCampos.Recoger(foco, out _))
            e.Handled = true;
    }

    /// <summary>
    /// Esc cierra sin aceptar aunque ningún botón tenga IsCancel o el foco esté en un campo que no lo deja pasar; un
    /// control que usa Esc (un desplegable abierto) lo marca como atendido y el diálogo no se cierra.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
        e.Handled = true;
        Terminar(false);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_Cabecera") is UIElement cab)
        {
            // DragMove se queda con el ratón: llamarlo al pulsar impedía que llegara el doble clic. Se arrastra al mover.
            Point? pulsado = null;
            cab.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount == 2 && Redimensionable) { pulsado = null; Maximizar(); e.Handled = true; return; }
                pulsado = WindowState == WindowState.Normal ? e.GetPosition(this) : null;
            };
            cab.MouseLeftButtonUp += (_, _) => pulsado = null;
            cab.MouseMove += (_, e) =>
            {
                if (pulsado is not { } p || e.LeftButton != MouseButtonState.Pressed) return;
                var v = e.GetPosition(this) - p;
                if (Math.Abs(v.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(v.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                pulsado = null;
                DragMove();
            };
        }
        if (!Redimensionable) return;
        if (GetTemplateChild("PART_Maximizar") is UIElement max) max.Visibility = Visibility.Visible;
        if (GetTemplateChild("PART_Asa") is System.Windows.Controls.Primitives.Thumb asa)
        {
            asa.Visibility = Visibility.Visible;
            asa.DragDelta += (_, e) =>
            {
                if (WindowState != WindowState.Normal) return;
                SizeToContent = SizeToContent.Manual;
                Width = Math.Max(MinWidth > 0 ? MinWidth : 360, ActualWidth + e.HorizontalChange);
                Height = Math.Max(MinHeight > 0 ? MinHeight : 260, ActualHeight + e.VerticalChange);
            };
        }
    }
}
