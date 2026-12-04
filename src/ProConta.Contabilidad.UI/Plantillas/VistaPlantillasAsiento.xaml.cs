using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ProConta.Contabilidad.Plantillas;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Preferencias;

namespace ProConta.Contabilidad.UI.Plantillas;

/// <summary>
/// Vista de «Plantillas de asiento»: la lista con la selección normal de Windows y la pregunta al dejar una plantilla con cambios, los menús
/// contextuales de la lista y de las tablas de la ficha (regla «Menú contextual»), y la ayuda de fórmulas que inserta en la fórmula donde
/// estaba el cursor.
/// </summary>
public partial class VistaPlantillasAsiento : UserControl
{
    private readonly EditorPlantillasVM _vm;
    private bool _reseleccionando;
    private TextBox? _ultimaFormula;
    private FichaPlantillaVM? _ficha;

    public VistaPlantillasAsiento(EditorPlantillasVM vm)
    {
        _vm = vm;
        InitializeComponent();
        DataContext = vm;
        vm.SeleccionPedida += (_, filas) => Reseleccionar(filas);
        vm.PropertyChanged += Editor_PropertyChanged;
        InputBindings.Add(new Atajo("ParametrosYTablas.Borrar", vm.EliminarCommand));
        PreviewGotKeyboardFocus += (_, e) => { if (e.NewFocus is TextBox { Uid: "formula" } t) _ultimaFormula = t; };
        Ficha_Cambiada();
        // El ancho de la lista se recuerda por operador (contabilidad/plantillas-asiento/mantenimiento 2026-12-04).
        if (LeerAncho() is double ancho) ColumnaLista.Width = new GridLength(ancho);
    }

    private const string ClaveAnchoLista = "plantillas-asiento.ancho-lista";

    private static double? LeerAncho()
    {
        try { return PreferenciasOperador.Actual.Leer<double?>(ClaveAnchoLista) is double a && a >= 260 && a <= 1400 ? a : null; }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException or System.Text.Json.JsonException) { return null; }
    }

    private void SeparadorLista_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
        try { PreferenciasOperador.Actual.Guardar(ClaveAnchoLista, ColumnaLista.ActualWidth); }
        catch (Exception ex) when (ex is InvalidOperationException or System.IO.IOException) { /* sin preferencias, la lista vuelve a su ancho de fábrica */ }
    }

    // ---------- selección de la lista ----------
    private async void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_reseleccionando) return;
        await _vm.CambiarSeleccionAsync(Tabla.SelectedItems.OfType<FilaPlantillaVM>().ToList());
    }

    private void Reseleccionar(IReadOnlyList<FilaPlantillaVM> filas)
    {
        _reseleccionando = true;
        try
        {
            Tabla.SelectedItems.Clear();
            foreach (var f in filas) Tabla.SelectedItems.Add(f);
            if (filas.Count > 0) Tabla.ScrollIntoView(filas[0]);
        }
        finally { _reseleccionando = false; }
    }

    private void Tabla_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None && _vm.EliminarCommand.CanExecute(null))
        {
            _vm.EliminarCommand.Execute(null);
            e.Handled = true;
        }
    }

    // ---------- menú contextual de la lista ----------
    private void Tabla_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject d || ItemsControl.ContainerFromElement(Tabla, d) is not DataGridRow fila) { e.Handled = true; return; }
        if (fila.Item is FilaPlantillaVM p && !Tabla.SelectedItems.Contains(p))
        {
            Tabla.SelectedItems.Clear();
            Tabla.SelectedItem = p;
        }
        Tabla.ContextMenu = CrearMenuLista();
    }

    private ContextMenu CrearMenuLista()
    {
        var menu = new ContextMenu { DataContext = _vm };
        if (_vm.Actual is not null)
        {
            menu.Items.Add(Opcion("Duplicar…", _vm.DuplicarCommand, "Crea una copia con otro nombre (y, si quieres, otra clase u origen); se guarda con «Guardar»"));
            menu.Items.Add(Opcion("Probar en el asiento manual…", _vm.ProbarCommand, _vm.AyudaProbar));
            menu.Items.Add(Opcion("Ver los asientos hechos con ella", _vm.VerAsientosCommand, _vm.AyudaVerAsientos));
            menu.Items.Add(Opcion("Volver a la versión de serie…", _vm.VolverASerieCommand, _vm.AyudaVolverASerie));
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(Opcion(_vm.TextoDesactivar, _vm.DesactivarCommand, "Deja de ofrecerse; los asientos hechos con ella no cambian"));
        menu.Items.Add(Opcion(_vm.TextoActivar, _vm.ActivarCommand, "Vuelve a ofrecerse donde le toca según su clase"));
        menu.Items.Add(new Separator());
        var eliminar = Opcion(_vm.TextoEliminar, _vm.EliminarCommand, _vm.AyudaEliminar);
        eliminar.InputGestureText = "Supr";
        menu.Items.Add(eliminar);
        return menu;
    }

    private static MenuItem Opcion(string texto, ICommand comando, string ayuda, object? parametro = null)
    {
        var m = new MenuItem { Header = texto, Command = comando, CommandParameter = parametro, ToolTip = string.IsNullOrEmpty(ayuda) ? null : ayuda };
        ToolTipService.SetShowOnDisabled(m, true);
        return m;
    }

    // ---------- ficha ----------
    private void Editor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditorPlantillasVM.Ficha)) Ficha_Cambiada();
    }

    private void Ficha_Cambiada()
    {
        if (_ficha is not null) _ficha.PropertyChanged -= Ficha_PropertyChanged;
        _ficha = _vm.Ficha;
        _ultimaFormula = null;
        if (_ficha is not null) _ficha.PropertyChanged += Ficha_PropertyChanged;
        PonerColumnaPorCada();
    }

    private void Ficha_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FichaPlantillaVM.PermitePorCadaApunte)) PonerColumnaPorCada();
    }

    private void PonerColumnaPorCada() => ColumnaPorCada.Visibility = _ficha?.PermitePorCadaApunte == true ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Al entrar en una celda de una tabla de la ficha, su fila pasa a ser la elegida (para el menú contextual y los botones).</summary>
    private void TablaFicha_PreviewGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is DataGrid tabla && e.NewFocus is DependencyObject d && ItemsControl.ContainerFromElement(tabla, d) is DataGridRow fila && !Equals(tabla.SelectedItem, fila.Item))
            tabla.SelectedItem = fila.Item;
    }

    private static bool ElegirFila(DataGrid tabla, ContextMenuEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject d || ItemsControl.ContainerFromElement(tabla, d) is not DataGridRow fila) { e.Handled = true; return false; }
        tabla.SelectedItem = fila.Item;
        return true;
    }

    private void TablaDatos_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_ficha is not { Editable: true } f || !ElegirFila(TablaDatos, e)) { e.Handled = true; return; }
        var menu = new ContextMenu();
        menu.Items.Add(Opcion("Subir", f.SubirDatoCommand, "Lo pide antes"));
        menu.Items.Add(Opcion("Bajar", f.BajarDatoCommand, "Lo pide después"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Opcion("Quitar", f.QuitarDatoCommand, "Quita el dato; las fórmulas que lo usen quedarán marcadas"));
        TablaDatos.ContextMenu = menu;
    }

    private void TablaLineas_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_ficha is not { Editable: true } f || !ElegirFila(TablaLineas, e)) { e.Handled = true; return; }
        var menu = new ContextMenu();
        menu.Items.Add(Opcion("Insertar una línea encima", f.InsertarEncimaCommand, "Añade una línea vacía encima de esta, en el mismo asiento"));
        menu.Items.Add(Opcion("Duplicar", f.DuplicarLineaCommand, "Añade una copia de esta línea debajo"));
        menu.Items.Add(Opcion("Subir", f.SubirLineaCommand, "La mueve una posición arriba dentro de su asiento"));
        menu.Items.Add(Opcion("Bajar", f.BajarLineaCommand, "La mueve una posición abajo dentro de su asiento"));
        var pasar = new MenuItem { Header = "Pasar a otro asiento", ToolTip = "La mueve al final de otro asiento de la propuesta, o a uno nuevo" };
        foreach (var a in f.OtrosAsientos) pasar.Items.Add(Opcion(a.Texto, a.Comando, $"La mueve al final del asiento {a.Numero}"));
        if (pasar.Items.Count > 0) pasar.Items.Add(new Separator());
        pasar.Items.Add(Opcion("A un asiento nuevo", f.PasarANuevoAsientoCommand, "Crea un asiento más con esta línea"));
        menu.Items.Add(pasar);
        menu.Items.Add(new Separator());
        menu.Items.Add(Opcion("Quitar", f.QuitarLineaCommand, "Quita la línea"));
        TablaLineas.ContextMenu = menu;
    }

    private void TablaApuntes_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_ficha is not { Editable: true } f || !ElegirFila(TablaApuntes, e)) { e.Handled = true; return; }
        var menu = new ContextMenu();
        menu.Items.Add(Opcion("Añadir apunte", f.AnadirApunteEjemploCommand, "Añade un apunte al asiento de ejemplo"));
        menu.Items.Add(Opcion("Quitar apunte", f.QuitarApunteEjemploCommand, "Quita este apunte del ejemplo"));
        TablaApuntes.ContextMenu = menu;
    }

    // ---------- ayuda de fórmulas ----------

    // ---------- lupas de Cuenta y Centro (mantenimiento 2026-12-04 20:17) ----------

    private void CampoCuenta_Loaded(object sender, RoutedEventArgs e) => AnadirBuscador((TextBox)sender, BuscarCuentaAsync);
    private void CampoCentro_Loaded(object sender, RoutedEventArgs e) => AnadirBuscador((TextBox)sender, BuscarCentroAsync);
    private void BuscarCuenta_Click(object sender, RoutedEventArgs e) { if (CampoDe(sender) is { } t) _ = BuscarCuentaAsync(t); }
    private void BuscarCentro_Click(object sender, RoutedEventArgs e) { if (CampoDe(sender) is { } t) _ = BuscarCentroAsync(t); }

    /// <summary>La tecla del buscador del catálogo de atajos (F4 por defecto) abre la lupa del campo, como en los demás campos con lupa.</summary>
    private static void AnadirBuscador(TextBox t, Func<TextBox, Task> abrir)
    {
        if (t.InputBindings.OfType<Atajo>().Any()) return;
        t.InputBindings.Add(new Atajo(OperativasPlataforma.AbrirBuscador, new ComandoDelegado(() => _ = abrir(t))));
    }

    private static TextBox? CampoDe(object boton) => (boton as FrameworkElement)?.Parent is Panel p ? p.Children.OfType<TextBox>().FirstOrDefault() : null;

    private async Task BuscarCuentaAsync(TextBox t)
    {
        if (t.IsReadOnly) return;
        if (await _vm.ElegirCuentaAsync(Literal(t.Text)) is { } codigo) InsertarLiteral(t, codigo);
    }

    private async Task BuscarCentroAsync(TextBox t)
    {
        if (t.IsReadOnly) return;
        if (await _vm.ElegirCentroAsync(Literal(t.Text)) is { } codigo) InsertarLiteral(t, codigo);
    }

    /// <summary>El texto de una fórmula que es solo un texto entre comillas ("A01" → A01); null si es otra cosa.</summary>
    public static string? Literal(string? formula)
    {
        var f = (formula ?? "").Trim();
        return f.Length >= 2 && f[0] == '"' && f[^1] == '"' && f.IndexOf('"', 1) == f.Length - 1 ? f[1..^1] : null;
    }

    /// <summary>
    /// Pone el código elegido entre comillas: sustituye la fórmula si estaba vacía o era solo otro código; si no, lo inserta donde está el cursor
    /// (sustituye lo seleccionado), como la ayuda de fórmulas.
    /// </summary>
    private static void InsertarLiteral(TextBox t, string codigo)
    {
        var texto = $"\"{codigo}\"";
        if (t.Text.Trim().Length == 0 || Literal(t.Text) is not null)
        {
            t.Text = texto;
            t.CaretIndex = texto.Length;
        }
        else
        {
            var inicio = t.SelectionStart;
            t.SelectedText = texto;
            t.SelectionLength = 0;
            t.CaretIndex = inicio + texto.Length;
        }
        t.Focus();
        t.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    /// <summary>Inserta el elemento en la última fórmula en la que estaba el cursor (sustituye lo seleccionado) y deja el cursor donde toca.</summary>
    private void Chip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ElementoAyuda elemento }) return;
        if (_ultimaFormula is not { IsReadOnly: false } t || !t.IsVisible)
        {
            if (_ficha is not null) _ficha.Aviso = "Pon antes el cursor en una fórmula (cuenta, importe, concepto, centro, condición o valor propuesto).";
            return;
        }
        var inicio = t.SelectionStart;
        t.SelectedText = elemento.Insertar;
        t.SelectionLength = 0;
        t.CaretIndex = inicio + elemento.Cursor;
        t.Focus();
        t.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
