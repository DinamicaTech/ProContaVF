using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.UI.Base.Atajos;
using ProConta.Seguridad.Permisos;

namespace ProConta.App;

/// <summary>Para qué se pide la contraseña: la cambia un administrador a otro, el operador la suya o se le pide al entrar.</summary>
internal enum UsoContrasena { DeOtro, Mia, AlEntrar }

/// <summary>
/// Pide una contraseña nueva dos veces con las reglas de la política de contraseñas a la vista, cada una con ✓ o ✗ según se escribe
/// (seguridad/permisos/politica-contrasenas 2026-11-30). La usan la ficha del tercero, «Cambiar mi contraseña» y el cambio obligado al
/// entrar. «Guardar» solo se activa cuando cumple todas y las dos coinciden; el servicio vuelve a comprobarlo.
/// </summary>
internal sealed class VentanaContrasena : Window
{
    private readonly PoliticaContrasena _politica;
    private readonly PasswordBox _actual = new() { Width = 280, ToolTip = "La contraseña con la que entras ahora: hace falta para cambiarla" };
    private readonly PasswordBox _clave = new() { Width = 280 };
    private readonly PasswordBox _repetida = new() { Width = 280, ToolTip = "Escribe otra vez la misma contraseña nueva, para no equivocarte" };
    private readonly StackPanel _reglas = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _error = new() { Foreground = (Brush)Application.Current.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
    private readonly Button _guardar;
    private readonly Func<string?, string, Task<string?>>? _guardarAsync;

    private VentanaContrasena(string nombre, UsoContrasena uso, PoliticaContrasena politica, bool pedirActual, string? motivo, Func<string?, string, Task<string?>>? guardarAsync)
    {
        _politica = politica;
        _guardarAsync = guardarAsync;
        Title = uso == UsoContrasena.DeOtro ? $"ProContaVF · Contraseña de {nombre}" : "ProContaVF · Tu contraseña";
        Style = (Style)Application.Current.FindResource("Ventana.ProConta");
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock
        {
            Text = uso switch { UsoContrasena.DeOtro => $"Contraseña de {nombre}", UsoContrasena.Mia => "Cambiar mi contraseña", _ => "Pon una contraseña nueva" },
            Style = (Style)FindResource("Texto.Titulo"),
        });
        var explicacion = uso switch
        {
            UsoContrasena.DeOtro => politica.Obligatoria
                ? "Es provisional: la cambiará por una suya en su próxima entrada."
                : "Es provisional: la cambiará por una suya en su próxima entrada. Vacía, le quitas la contraseña y entra sin ella.",
            UsoContrasena.Mia => politica.Obligatoria ? "Vale desde ahora." : "Vale desde ahora. Vacía, te quitas la contraseña y entras sin ella.",
            _ => (motivo ?? "Tienes que poner una contraseña nueva.") + " Si cancelas, no entras.",
        };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, MaxWidth = 320, Margin = new Thickness(0, 8, 0, 14),
            Foreground = (Brush)FindResource("Pincel.Apagado") });
        if (pedirActual) Campo(panel, "Contraseña actual", _actual);
        _clave.ToolTip = politica.ExigeAlgo ? "Contraseña nueva: tiene que cumplir las reglas de debajo" : "Contraseña nueva. Cualquiera vale";
        Campo(panel, "Contraseña nueva", _clave);
        Campo(panel, "Repite la contraseña", _repetida);
        panel.Children.Add(_reglas);
        panel.Children.Add(_error);

        var botones = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancelar = new Button { Content = "Cancelar", MinWidth = 90, IsCancel = true,
            ToolTip = uso == UsoContrasena.AlEntrar ? "Vuelve a la pantalla de entrada sin entrar" : "Cierra sin cambiar la contraseña" };
        _guardar = new Button { Content = "Guardar", MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsDefault = true, Style = (Style)FindResource("Boton.Primario"),
            ToolTip = "Guarda la contraseña nueva. Se activa cuando cumple todas las reglas y las dos coinciden" };
        TeclaEnBoton.SetOperativa(_guardar, OperativasPlataforma.Guardar);
        _guardar.ToolTip = CatalogoAtajos.Actual.ConTecla(OperativasPlataforma.Guardar, (string)_guardar.ToolTip);
        _guardar.Click += async (_, _) => await GuardarAsync();
        // Ctrl+G también guarda aquí, como en los demás diálogos con Guardar (usabilidad/guardar-en-un-paso).
        PreviewKeyDown += async (_, e) =>
        {
            if (!CatalogoAtajos.Actual.Coincide(OperativasPlataforma.Guardar, e)) return;
            e.Handled = true;
            if (_guardar.IsEnabled) await GuardarAsync();
        };
        botones.Children.Add(cancelar);
        botones.Children.Add(_guardar);
        panel.Children.Add(botones);
        Content = panel;

        _clave.PasswordChanged += (_, _) => Actualizar();
        _repetida.PasswordChanged += (_, _) => Actualizar();
        Loaded += (_, _) => { Actualizar(); (pedirActual ? _actual : _clave).Focus(); };
    }

    /// <summary>Contraseña nueva guardada ("" si se quitó), o null si se canceló.</summary>
    public string? Nueva { get; private set; }

    /// <summary>Contraseña actual escrita (solo si se pidió).</summary>
    public string? Actual { get; private set; }

    private void Actualizar()
    {
        _reglas.Children.Clear();
        foreach (var r in _politica.Evaluar(_clave.Password))
            _reglas.Children.Add(Regla(r.Texto, r.Cumple));
        var coinciden = _clave.Password == _repetida.Password;
        if (_repetida.Password.Length > 0 || _clave.Password.Length > 0)
            _reglas.Children.Add(Regla("Las dos contraseñas coinciden", coinciden));
        _guardar.IsEnabled = coinciden && _politica.Cumple(_clave.Password);
        _error.Text = "";
    }

    private TextBlock Regla(string texto, bool cumple) => new()
    {
        Text = (cumple ? "✓ " : "✗ ") + texto,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 320,
        Margin = new Thickness(0, 2, 0, 0),
        Foreground = (Brush)FindResource(cumple ? "Pincel.Verde" : "Pincel.RojoError"),
    };

    private async Task GuardarAsync()
    {
        if (!_guardar.IsEnabled) return;
        if (_guardarAsync is not null)
        {
            _guardar.IsEnabled = false;
            var error = await _guardarAsync(_actual.Password, _clave.Password);
            _guardar.IsEnabled = true;
            if (error is not null) { _error.Text = error; return; }
        }
        Actual = _actual.Password;
        Nueva = _clave.Password;
        DialogResult = true;
    }

    private void Campo(Panel panel, string etiqueta, Control control)
    {
        panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)FindResource("Etiqueta.Campo") });
        control.HorizontalAlignment = HorizontalAlignment.Left;
        control.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(control);
    }

    /// <summary>
    /// Abre la ventana. <paramref name="guardarAsync"/> recibe la actual y la nueva y devuelve el error explicado (la ventana sigue abierta para
    /// corregir) o null si se guardó. Devuelve la contraseña nueva, o null si se cancela.
    /// </summary>
    public static string? Pedir(Window? propietario, string nombre, UsoContrasena uso, PoliticaContrasena politica, bool pedirActual = false, string? motivo = null,
        Func<string?, string, Task<string?>>? guardarAsync = null)
    {
        var v = new VentanaContrasena(nombre, uso, politica, pedirActual, motivo, guardarAsync);
        if (propietario is not null && propietario.IsVisible) v.Owner = propietario;
        else v.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return v.ShowDialog() == true ? v.Nueva : null;
    }
}
