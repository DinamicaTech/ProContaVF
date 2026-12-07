using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ProConta.UI.Base.Controles;

/// <summary>
/// Pantalla (modelo de vista) que quiere enterarse de que el operador está escribiendo en un campo cuyo valor todavía no le ha llegado
/// (los campos de texto pasan su valor al salir de ellos). Con eso activa Guardar desde la primera tecla (usabilidad/guardar-en-un-paso).
/// </summary>
public interface IEdicionEnCurso
{
    /// <summary>
    /// Ruta del enlace del campo que se está escribiendo (por ejemplo «Ficha.Base»), o null si no hay ninguno a medias. La fija
    /// <see cref="EdicionCampos"/>: la pantalla la suma a sus cambios pendientes y avisa de ellos cuando cambia.
    /// </summary>
    string? CampoEnEdicion { get; set; }
}

/// <summary>
/// Guardar en un paso (usabilidad/guardar-en-un-paso 2026-12-07): detecta el campo de texto que se está escribiendo y aún no ha pasado su
/// valor (enlace «sucio») para que la pantalla active Guardar, y lo recoge antes de guardar (Ctrl+G, «Guardar y…», Enter en un diálogo, cerrar
/// la pestaña), como si se saliera del campo. Se instala una vez para toda la aplicación.
/// </summary>
public static class EdicionCampos
{
    private static bool _instalado;

    /// <summary>Escucha todos los campos de texto de la aplicación. Se puede llamar varias veces.</summary>
    public static void Instalar()
    {
        if (_instalado) return;
        _instalado = true;
        EventManager.RegisterClassHandler(typeof(TextBox), TextBoxBase.TextChangedEvent, new TextChangedEventHandler(AlCambiarTexto), true);
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(AlSalir), true);
    }

    private static void AlCambiarTexto(object sender, TextChangedEventArgs e)
    {
        var t = (TextBox)sender;
        if (!t.IsKeyboardFocused || t.IsReadOnly) return;
        if (Pendiente(t) is not { } enlace) return;
        if (Destino(t) is not { } destino) return;
        var ruta = Ruta(enlace);
        if (destino.CampoEnEdicion == ruta) return;
        destino.CampoEnEdicion = ruta;
        CommandManager.InvalidateRequerySuggested();
    }

    private static void AlSalir(object sender, KeyboardFocusChangedEventArgs e)
    {
        var t = (TextBox)sender;
        // El enlace pasa el valor en LostFocus, que llega después: se mira cuando ya ha pasado. Si el valor sigue a medias (la ventana ha
        // perdido el foco, p. ej. al cambiar de programa), el campo sigue en edición.
        t.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Limpiar(t));
    }

    private static void Limpiar(TextBox t)
    {
        if (Pendiente(t) is not null) return;
        if (Destino(t) is not { } destino || destino.CampoEnEdicion is null) return;
        var ruta = t.GetBindingExpression(TextBox.TextProperty) is { } b ? Ruta(b) : null;
        if (ruta is not null && destino.CampoEnEdicion != ruta) return;
        destino.CampoEnEdicion = null;
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Recoge el valor del campo con el foco (y la fila de una tabla en edición) como si se saliera de él. Devuelve false, con el motivo,
    /// si el campo lo rechaza o pide algo (un error de formato, un buscador): entonces no hay que guardar y el foco sigue en el campo.
    /// </summary>
    public static bool Recoger(DependencyObject? foco, out string? motivo)
    {
        motivo = null;
        if (foco is null) return true;

        // Una celda o fila de tabla en edición se confirma como al pulsar Enter.
        if (Ancestro<DataGrid>(foco) is { } tabla && !tabla.CommitEdit(DataGridEditingUnit.Row, true))
        {
            motivo = "La fila que estás editando tiene un dato que no vale: corrígelo (sale en rojo) y vuelve a guardar.";
            return false;
        }

        if (foco is not TextBox t || Pendiente(t) is not { } enlace) return true;
        enlace.UpdateSource();
        var destino = Destino(t);
        if (Validation.GetHasError(enlace.Target))
        {
            var error = Validation.GetErrors(enlace.Target).Select(v => v.ErrorContent?.ToString()).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            motivo = $"No he guardado: {error ?? "el campo que estabas escribiendo no tiene un valor válido"}. Corrígelo y vuelve a guardar.";
            return false;
        }
        if (destino is not null && destino.CampoEnEdicion is not null)
        {
            destino.CampoEnEdicion = null;
            CommandManager.InvalidateRequerySuggested();
        }
        // El campo ha abierto algo (un buscador, una pregunta) y el foco ya no está en él: lo termina el operador antes de guardar.
        if (!t.IsKeyboardFocused && Keyboard.FocusedElement is not null && !EsDe(Keyboard.FocusedElement as DependencyObject, Window.GetWindow(t)))
        {
            motivo = "No he guardado: el campo que estabas escribiendo te pide algo. Termínalo y vuelve a guardar.";
            return false;
        }
        return true;
    }

    /// <summary>
    /// El enlace del texto del campo si tiene un valor escrito que aún no ha pasado: el del propio campo o, en un desplegable editable,
    /// el de su texto.
    /// </summary>
    internal static BindingExpressionBase? Pendiente(TextBox t)
    {
        if (BindingOperations.GetBindingExpressionBase(t, TextBox.TextProperty) is { IsDirty: true } propio) return propio;
        if (t.TemplatedParent is ComboBox c && BindingOperations.GetBindingExpressionBase(c, ComboBox.TextProperty) is { IsDirty: true } combo) return combo;
        return null;
    }

    private static string Ruta(BindingExpressionBase enlace) => enlace switch
    {
        BindingExpression b => b.ParentBinding?.Path?.Path ?? "",
        MultiBindingExpression m => string.Join("+", m.ParentMultiBinding.Bindings.OfType<Binding>().Select(b => b.Path?.Path)),
        _ => ""
    };

    /// <summary>El primer modelo de vista, del campo hacia arriba, que quiere saber que hay un campo en edición.</summary>
    internal static IEdicionEnCurso? Destino(DependencyObject? o)
    {
        for (; o is not null; o = Padre(o))
            if (o is FrameworkElement { DataContext: IEdicionEnCurso d }) return d;
        return null;
    }

    private static T? Ancestro<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null && o is not T) o = Padre(o);
        return o as T;
    }

    private static bool EsDe(DependencyObject? o, Window? ventana) => o is not null && ventana is not null && Window.GetWindow(o) == ventana;

    private static DependencyObject? Padre(DependencyObject o) =>
        o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) ?? LogicalTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
}
