using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ProConta.UI.Base.Espera;

/// <summary>
/// El aviso de espera (usabilidad/splash-screen, maquetas v1 y v2): una ventanita blanca centrada sobre ProConta con un
/// círculo que gira, el título, el detalle, el paso, una barra (en movimiento o llena según el progreso), «ProConta sigue trabajando; no lo cierres.» y los segundos
/// que lleva. Vive en su propio hilo de interfaz para moverse aunque la ventana principal esté ocupada (la lectura de Access la
/// bloquea), no coge el foco y no tiene botones. Los colores son los de los tokens de ui-base, copiados aquí porque los recursos
/// de la aplicación pertenecen al hilo de la ventana principal.
/// </summary>
public sealed class VentanaEspera : IAvisoEspera
{
    private static readonly Color Marino = Color.FromRgb(0x14, 0x21, 0x3A);
    private static readonly Color Tinta = Color.FromRgb(0x16, 0x21, 0x3A);
    private static readonly Color Texto2 = Color.FromRgb(0x3B, 0x42, 0x52);
    private static readonly Color Apagado = Color.FromRgb(0x64, 0x6A, 0x78);
    private static readonly Color Linea = Color.FromRgb(0xEC, 0xE8, 0xDE);
    private static readonly Color Linea3 = Color.FromRgb(0xE1, 0xDD, 0xD2);
    private static readonly Color Acento2 = Color.FromRgb(0xD9, 0x62, 0x2B);

    private readonly object _cerrojo = new();
    private Dispatcher? _hilo;
    private Window? _ventana;
    private TextBlock _titulo = null!, _detalle = null!, _paso = null!, _segundos = null!;
    private Border _tramo = null!, _lleno = null!;
    private const double AnchoBarra = 358; // 432 de ventana menos margen, borde y relleno de la tarjeta
    private DispatcherTimer? _reloj;
    private DateTime _inicio;
    private int _turno;

    /// <summary>La ventana de ProConta sobre la que centrar el aviso: la que está delante si es del programa; si no, ninguna (centro de la pantalla).</summary>
    public static IntPtr VentanaDelPrograma()
    {
        var delante = GetForegroundWindow();
        if (delante == IntPtr.Zero) return IntPtr.Zero;
        GetWindowThreadProcessId(delante, out var proceso);
        return proceso == (uint)Environment.ProcessId ? delante : IntPtr.Zero;
    }

    public void Mostrar(TextoEspera texto, DateTime inicio, IntPtr propietaria)
    {
        var turno = Interlocked.Increment(ref _turno);
        Hilo().BeginInvoke(() =>
        {
            if (turno != _turno) return;
            Crear(propietaria);
            _inicio = inicio;
            Pintar(texto);
            _ventana!.Show();
            Centrar(propietaria);
            _reloj!.Start();
        });
    }

    public void Actualizar(TextoEspera texto) => _hilo?.BeginInvoke(() => { if (_ventana is { IsVisible: true }) Pintar(texto); });

    public void Ocultar()
    {
        Interlocked.Increment(ref _turno);
        _hilo?.BeginInvoke(() =>
        {
            _reloj?.Stop();
            if (_ventana is null) return;
            // Se cierra (no se esconde): la ventana dueña puede ser otra la próxima vez.
            _ventana.Close();
            _ventana = null;
        });
    }

    private void Pintar(TextoEspera texto)
    {
        _titulo.Text = texto.Titulo;
        _detalle.Text = texto.Detalle;
        _paso.Text = texto.Paso ?? "";
        _paso.Visibility = string.IsNullOrWhiteSpace(texto.Paso) ? Visibility.Collapsed : Visibility.Visible;
        // Con progreso, la barra se llena en proporción; sin él, el tramo va y viene.
        _lleno.Visibility = texto.Progreso is null ? Visibility.Collapsed : Visibility.Visible;
        _tramo.Visibility = texto.Progreso is null ? Visibility.Visible : Visibility.Collapsed;
        _lleno.Width = AnchoBarra * Math.Clamp(texto.Progreso ?? 0, 0, 1);
        _segundos.Text = $"{(int)Math.Max(0, (DateTime.Now - _inicio).TotalSeconds)} s";
    }

    private Dispatcher Hilo()
    {
        lock (_cerrojo)
        {
            if (_hilo is not null) return _hilo;
            using var listo = new ManualResetEventSlim();
            var hilo = new Thread(() =>
            {
                _hilo = Dispatcher.CurrentDispatcher;
                listo.Set();
                Dispatcher.Run();
            }) { IsBackground = true, Name = "Aviso de espera" };
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            listo.Wait();
            return _hilo!;
        }
    }

    private void Crear(IntPtr propietaria)
    {
        _reloj ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Normal, (_, _) =>
        {
            if (_ventana is { IsVisible: true }) _segundos.Text = $"{(int)Math.Max(0, (DateTime.Now - _inicio).TotalSeconds)} s";
        }, Dispatcher.CurrentDispatcher);
        _reloj.Stop();
        _ventana?.Close();

        var fuente = new FontFamily(new Uri("pack://application:,,,/ProConta.UI.Base;component/Fonts/"), "./#IBM Plex Sans");
        Brush Pincel(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        // Círculo que gira.
        var giro = new Grid { Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 14, 0), RenderTransformOrigin = new Point(0.5, 0.5) };
        giro.Children.Add(new Ellipse { Stroke = Pincel(Linea3), StrokeThickness = 3 });
        giro.Children.Add(new Path
        {
            Stroke = Pincel(Acento2), StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M 16,1.5 A 14.5,14.5 0 0 1 30.5,16")
        });
        var rotacion = new RotateTransform();
        giro.RenderTransform = rotacion;
        rotacion.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });

        _titulo = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Pincel(Tinta), TextWrapping = TextWrapping.Wrap };
        _detalle = new TextBlock { FontSize = 12.5, Foreground = Pincel(Texto2), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        var textos = new StackPanel();
        textos.Children.Add(_titulo);
        textos.Children.Add(_detalle);
        _paso = new TextBlock { FontSize = 12.5, Foreground = Pincel(Apagado), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
        textos.Children.Add(_paso);
        var arriba = new DockPanel();
        DockPanel.SetDock(giro, Dock.Left);
        arriba.Children.Add(giro);
        arriba.Children.Add(textos);

        // Barra: en movimiento si no se sabe cuánto falta; llena en proporción si el proceso da su progreso.
        var tramo = _tramo = new Border { Width = 108, CornerRadius = new CornerRadius(3), Background = Pincel(Acento2), HorizontalAlignment = HorizontalAlignment.Left };
        var desplaza = new TranslateTransform();
        tramo.RenderTransform = desplaza;
        desplaza.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-108, 360, TimeSpan.FromSeconds(1.4))
        { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        _lleno = new Border { Width = 0, CornerRadius = new CornerRadius(3), Background = Pincel(Acento2), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        var dentro = new Grid();
        dentro.Children.Add(tramo);
        dentro.Children.Add(_lleno);
        var barra = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Pincel(Linea), Margin = new Thickness(0, 12, 0, 0), ClipToBounds = true, Child = dentro };

        var nota = new TextBlock { Text = "ProConta sigue trabajando; no lo cierres.", FontSize = 11.5, Foreground = Pincel(Apagado) };
        _segundos = new TextBlock { FontSize = 11.5, Foreground = Pincel(Apagado), HorizontalAlignment = HorizontalAlignment.Right };
        var pie = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(_segundos, Dock.Right);
        pie.Children.Add(_segundos);
        pie.Children.Add(nota);
        var piePanel = new Border { BorderBrush = Pincel(Linea), BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 10, 0, 0), Child = pie };
        pie.Margin = new Thickness(0, 8, 0, 0);

        var cuerpo = new StackPanel();
        cuerpo.Children.Add(arriba);
        cuerpo.Children.Add(barra);
        cuerpo.Children.Add(piePanel);

        var tarjeta = new Border
        {
            Background = Brushes.White, BorderBrush = Pincel(Linea3), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(20, 18, 20, 12), Margin = new Thickness(16), Child = cuerpo,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Marino, Opacity = 0.25, BlurRadius = 28, ShadowDepth = 6, Direction = 270 }
        };

        _ventana = new Window
        {
            Width = 432, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Focusable = false, Topmost = propietaria == IntPtr.Zero,
            Title = "ProConta está trabajando", FontFamily = fuente, Content = tarjeta, Left = -10000, Top = -10000,
            WindowStartupLocation = WindowStartupLocation.Manual
        };
        TextOptions.SetTextFormattingMode(_ventana, TextFormattingMode.Display);
        var interop = new WindowInteropHelper(_ventana);
        if (propietaria != IntPtr.Zero) interop.Owner = propietaria;
        interop.EnsureHandle();
        var estilo = GetWindowLongPtr(interop.Handle, GWL_EXSTYLE);
        SetWindowLongPtr(interop.Handle, GWL_EXSTYLE, (IntPtr)((long)estilo | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
    }

    /// <summary>Centra el aviso sobre la ventana dueña (o en la pantalla), en píxeles reales para no depender de la escala de cada monitor.</summary>
    private void Centrar(IntPtr propietaria)
    {
        var propia = new WindowInteropHelper(_ventana!).Handle;
        if (!GetWindowRect(propia, out var r)) return;
        RECT zona;
        if (propietaria == IntPtr.Zero || !GetWindowRect(propietaria, out zona) || IsIconic(propietaria))
        {
            var monitor = MonitorFromWindow(propietaria == IntPtr.Zero ? propia : propietaria, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref info)) return;
            zona = info.rcWork;
        }
        var ancho = r.Right - r.Left;
        var alto = r.Bottom - r.Top;
        var x = zona.Left + (zona.Right - zona.Left - ancho) / 2;
        var y = zona.Top + (zona.Bottom - zona.Top - alto) / 2;
        SetWindowPos(propia, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // ---------- Win32 ----------
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080;
    private const uint SWP_NOSIZE = 0x0001, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
}
