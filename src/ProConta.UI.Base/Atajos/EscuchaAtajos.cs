using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Controles;

namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Punto único de escucha de los atajos (plataforma/atajos-de-teclado 2026-10-29 16:34): la ventana recibe cada pulsación antes que nadie
/// (PreviewKeyDown) y decide en este orden:
/// <list type="number">
/// <item>El control con el foco conserva sus teclas de edición: en un campo de texto, escribir, borrar, moverse, copiar y pegar; en un
/// desplegable, F4 y Alt+↑ ↓; en el editor del correo, sus teclas de formato.</item>
/// <item>Si la tecla es de alguna operativa, se busca su <see cref="Atajo"/> del control con el foco hacia arriba (campo, tabla, pantalla),
/// después en la pestaña activa y por último en la ventana (las globales). El primero que se encuentra se ejecuta.</item>
/// <item>Si la operativa está pero ahora no se puede ejecutar, la barra de estado dice por qué en lugar de no hacer nada.</item>
/// </list>
/// </summary>
public static class EscuchaAtajos
{
    /// <summary>
    /// Marca un elemento que captura teclas (el recuadro de la tecla en la pantalla de atajos, «Pulsar tecla»): mientras tiene el foco, ninguna
    /// tecla ejecuta su operativa, ni siquiera F11, para que se pueda pulsar cualquier combinación.
    /// </summary>
    public static readonly DependencyProperty CapturaProperty =
        DependencyProperty.RegisterAttached("Captura", typeof(bool), typeof(EscuchaAtajos), new PropertyMetadata(false));

    public static bool GetCaptura(DependencyObject o) => (bool)o.GetValue(CapturaProperty);
    public static void SetCaptura(DependencyObject o, bool valor) => o.SetValue(CapturaProperty, valor);

    /// <summary>Si el foco está en un elemento que captura teclas.</summary>
    public static bool Capturando(DependencyObject? foco)
    {
        for (var o = foco; o is not null; o = Padre(o))
            if (GetCaptura(o)) return true;
        return false;
    }

    /// <summary>
    /// Escucha los atajos en <paramref name="ventana"/>. <paramref name="raizActiva"/> da el contenido de la pestaña activa (para cuando el foco
    /// está fuera de ella, en el menú o la tira de pestañas); <paramref name="avisar"/>, la barra de estado.
    /// </summary>
    public static void Instalar(Window ventana, Func<DependencyObject?>? raizActiva = null, Action<string>? avisar = null, CatalogoAtajos? catalogo = null)
    {
        ArgumentNullException.ThrowIfNull(ventana);
        EdicionCampos.Instalar();
        ventana.PreviewKeyDown += (_, e) =>
        {
            if (e.Handled) return;
            Procesar(ventana, e, Keyboard.FocusedElement as DependencyObject, raizActiva?.Invoke(), avisar, catalogo ?? CatalogoAtajos.Actual);
        };
    }

    /// <summary>Procesa una pulsación; true si la ha atendido una operativa (ejecutándola o explicando por qué no).</summary>
    internal static bool Procesar(Window ventana, KeyEventArgs e, DependencyObject? foco, DependencyObject? raizActiva, Action<string>? avisar, CatalogoAtajos catalogo)
    {
        if (TeclasAtajo.DeEvento(e) is not { } c || c.Texto is not { } tecla) return false;
        if (EsDelControl(foco, c)) return false;
        if (!catalogo.UsaTecla(tecla)) return false;
        if (Buscar(ventana, foco, raizActiva, catalogo, tecla) is not { } atajo) return false;
        e.Handled = true;
        // Guardar en un paso (usabilidad/guardar-en-un-paso): una tecla de guardar recoge antes el campo que se está escribiendo.
        if (EsDeGuardar(atajo.Id) && !EdicionCampos.Recoger(foco, out var motivo))
        {
            avisar?.Invoke(motivo ?? "No he guardado: termina el campo que estabas escribiendo.");
            return true;
        }
        Ejecutar(atajo, catalogo, tecla, avisar);
        return true;
    }

    /// <summary>
    /// Operativa que guarda (Guardar del contenedor, «Guardar y exportar»…): antes de ejecutarla se recoge el campo en edición
    /// (usabilidad/guardar-en-un-paso 2026-12-07).
    /// </summary>
    public static bool EsDeGuardar(string id) => id == OperativasPlataforma.Guardar || id.Contains(".Guardar", StringComparison.Ordinal);

    /// <summary>El <see cref="Atajo"/> que atiende la tecla: del foco hacia arriba, después la pestaña activa y por último la ventana.</summary>
    public static Atajo? Buscar(Window ventana, DependencyObject? foco, DependencyObject? raizActiva, CatalogoAtajos catalogo, string tecla)
    {
        foreach (var elemento in Cadena(ventana, foco, raizActiva))
            foreach (var a in elemento.InputBindings.OfType<Atajo>())
                if (a.Command is not null && catalogo.Tecla(a.Id) == tecla) return a;
        return null;
    }

    /// <summary>Los elementos donde se buscan atajos, en orden de prioridad.</summary>
    internal static IEnumerable<UIElement> Cadena(Window ventana, DependencyObject? foco, DependencyObject? raizActiva)
    {
        var vistos = new HashSet<UIElement>();
        for (var o = foco; o is not null; o = Padre(o))
            if (o is UIElement u && vistos.Add(u)) yield return u;
        if (raizActiva is UIElement r && vistos.Add(r)) yield return r;
        if (vistos.Add(ventana)) yield return ventana;
    }

    /// <summary>Las operativas enlazadas con un <see cref="Atajo"/> en <paramref name="raiz"/> y sus descendientes (para la ayuda de teclado).</summary>
    public static IReadOnlyList<Atajo> Enlazados(DependencyObject? raiz)
    {
        var lista = new List<Atajo>();
        if (raiz is null) return lista;
        var pila = new Stack<DependencyObject>();
        pila.Push(raiz);
        var vistos = new HashSet<DependencyObject>();
        while (pila.Count > 0)
        {
            var o = pila.Pop();
            if (!vistos.Add(o)) continue;
            if (o is UIElement u) lista.AddRange(u.InputBindings.OfType<Atajo>());
            if (o is Visual or System.Windows.Media.Media3D.Visual3D)
                for (var i = VisualTreeHelper.GetChildrenCount(o) - 1; i >= 0; i--) pila.Push(VisualTreeHelper.GetChild(o, i));
            foreach (var h in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) pila.Push(h);
        }
        return lista;
    }

    private static void Ejecutar(Atajo atajo, CatalogoAtajos catalogo, string tecla, Action<string>? avisar)
    {
        var comando = atajo.Command;
        var parametro = atajo.CommandParameter;
        var objetivo = atajo.CommandTarget;
        bool puede;
        if (comando is RoutedCommand rc) puede = rc.CanExecute(parametro, objetivo);
        else puede = comando.CanExecute(parametro);
        if (puede)
        {
            if (comando is RoutedCommand rc2) rc2.Execute(parametro, objetivo);
            else comando.Execute(parametro);
            return;
        }
        var op = catalogo.Buscar(atajo.Id);
        avisar?.Invoke($"«{(op?.Texto ?? atajo.Id).TrimEnd('…')}» ({tecla}) no se puede usar ahora: {atajo.Motivo ?? Motivo(op)}.");
    }

    /// <summary>Qué le falta al operador, a partir de la condición de la operativa.</summary>
    internal static string Motivo(Operativa? op) => op?.Condicion switch
    {
        "Una fila" => "selecciona una sola fila",
        "Una o varias filas" => "selecciona al menos una fila",
        "Dos filas" => "selecciona las dos filas",
        "Con cambios" => "no hay cambios sin guardar",
        "Borrador" => "solo se puede en una factura en borrador",
        "Con destinatario" => "escribe al menos un destinatario",
        "Tabla con filas" => "la tabla no tiene filas",
        "Campo con lupa" => "pon el cursor en un campo con lupa que se pueda cambiar",
        "Celda con foco" => "haz clic en una celda de la columna",
        _ => "ahora no está disponible en esta pantalla (puede que esté ocupada o que tu perfil sea de consulta)"
    };

    /// <summary>
    /// Si la tecla es del control que tiene el foco: en los campos de texto, escribir, borrar, moverse y copiar o pegar; en los desplegables
    /// y calendarios, F4 y Alt+↑ ↓; en el editor de texto enriquecido, sus teclas de formato.
    /// </summary>
    internal static bool EsDelControl(DependencyObject? foco, Combinacion c)
    {
        if (foco is null) return false;
        if (Capturando(foco)) return true;
        var k = c.Tecla;
        var m = c.Modificadores & ~ModifierKeys.Windows;
        if (DentroDe<ComboBox>(foco) is not null || DentroDe<DatePicker>(foco) is not null)
            if (k == Key.F4 && m == ModifierKeys.None || (k is Key.Up or Key.Down && m == ModifierKeys.Alt)) return true;
        if (foco is MenuItem || DentroDe<ContextMenu>(foco) is not null || DentroDe<Popup>(foco) is not null && foco is not TextBoxBase) return true;
        if (foco is not (TextBoxBase or PasswordBox)) return false;
        if (foco is TextBoxBase { IsReadOnly: true } && m == ModifierKeys.None && k is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)) return false;
        if (m is ModifierKeys.None or ModifierKeys.Shift)
            return !(k is >= Key.F1 and <= Key.F24) && k != Key.Escape;
        if (m == ModifierKeys.Control || m == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (k is Key.C or Key.V or Key.X or Key.Z or Key.Y or Key.A or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.Back or Key.Delete or Key.Insert or Key.Space)
                return true;
            if (foco is RichTextBox && m == ModifierKeys.Control && k is Key.B or Key.I or Key.U or Key.K or Key.E or Key.L or Key.R or Key.J) return true;
        }
        return false;
    }

    private static T? DentroDe<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null && o is not T) o = Padre(o);
        return o as T;
    }

    private static DependencyObject? Padre(DependencyObject o) =>
        o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) ?? LogicalTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
}
