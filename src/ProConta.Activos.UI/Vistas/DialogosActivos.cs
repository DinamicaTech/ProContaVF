using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using ProConta.Activos.Gestion;
using ProConta.UI.Base.Controles;

namespace ProConta.Activos.UI.Vistas;

/// <summary>Diálogos de la pantalla de activos con <see cref="DialogoProConta"/> y <see cref="ServicioMensajes"/>.</summary>
public sealed class DialogosActivos(Func<Window?> propietario) : IDialogosActivos
{
    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public void Error(string titulo, string mensaje) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, null, new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true, Cancelar: true));

    public string? GuardarExcel(string nombrePropuesto)
    {
        var limpio = string.Concat(nombrePropuesto.Split(System.IO.Path.GetInvalidFileNameChars()));
        var d = new SaveFileDialog { Title = "Guardar en Excel", Filter = "Libro de Excel (*.xlsx)|*.xlsx", FileName = limpio, AddExtension = true, DefaultExt = ".xlsx" };
        return d.ShowDialog(propietario()) == true ? d.FileName : null;
    }

    public void AbrirFichero(string ruta)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MostrarErrores("Excel guardado", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Activos.AbrirExcel",
                $"Lo he guardado en {ruta}, pero Windows no lo ha podido abrir.", "No hay ningún programa asociado a los ficheros de Excel o no se ha podido arrancar.",
                "Ábrelo desde el Explorador de Windows, en esa carpeta.")]);
        }
    }

    public void AbrirEnNavegador(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MostrarErrores("No he podido abrir el navegador", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Activos.AbrirNavegador",
                "No he podido abrir la página en el navegador.", "Windows no tiene un navegador predeterminado o no se ha podido arrancar.",
                $"Copia esta dirección y pégala en el navegador: {url}")]);
        }
    }

    /// <summary>«Nueva compra…» o «Vender…» de un activo financiero: Cancelar y «Guardar la compra» (o la venta).</summary>
    public bool NuevaCompra(NuevaCompraVM compra)
    {
        var d = new DialogoProConta { Title = compra.Titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 720 };
        panel.Children.Add(new TextBlock { Text = compra.Cabecera, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(new TextBlock { Text = compra.Situacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        if (compra.SinSimbolo)
            panel.Children.Add(new TextBlock
            {
                Text = "Este activo no tiene símbolo de Yahoo ni de EODHD, así que el precio no se puede consultar: escríbelo a mano.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
            });
        panel.Children.Add(new VistaFormularioCompra { DataContext = compra.Compra });
        var errores = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent,
            Margin = new Thickness(0, 10, 0, 0), ToolTip = "Lo que falta o está mal escrito. Puedes seleccionarlo y copiarlo" };
        errores.SetBinding(TextBox.TextProperty, new System.Windows.Data.Binding(nameof(NuevaCompraVM.Errores)) { Source = compra, Mode = System.Windows.Data.BindingMode.OneWay });
        errores.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(NuevaCompraVM.HayErrores))
            { Source = compra, Converter = new ProConta.UI.Base.Formato.VisibleSiConverter() });
        errores.Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoSaldo");
        panel.Children.Add(errores);
        d.Content = panel;
        var guardar = new Button { Content = compra.TextoGuardar, Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            Command = compra.GuardarCommand, ToolTip = compra.EsVenta
                ? "Anota la venta en el activo: resta sus participaciones y su coste medio; si no le quedan, pasa a inactivo. No graba ningún asiento (sale del movimiento del banco)"
                : "Anota la compra en el activo: suma sus participaciones y su coste. No graba ningún asiento" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin anotar nada" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, guardar } };
        compra.Guardada += (_, _) => d.DialogResult = true;
        return d.ShowDialog() == true;
    }

    /// <summary>Un importe en euros con su explicación; Aceptar solo si se lee como importe mayor que cero.</summary>
    /// <summary>«Dar de baja o vender…»: el formulario con la propuesta; Cancelar y «Grabar la baja».</summary>
    public bool DarDeBaja(BajaActivoVM baja)
    {
        var d = new DialogoProConta { Title = baja.Titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        d.Content = new VistaBajaActivo { DataContext = baja };
        var grabar = new Button { Content = "Grabar la baja", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            Command = baja.GrabarCommand,
            ToolTip = baja.SoloFecha ? "Pone la fecha de baja al activo, que pasa a inactivo. No graba asientos"
                : "Graba los asientos que se ven (amortización hasta la fecha y baja) y pasa el activo a inactivo. Se puede deshacer con «Deshacer la baja…»" };
        d.BotonGuardar = grabar;
        ToolTipService.SetShowOnDisabled(grabar, true);
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin grabar nada" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, grabar } };
        baja.Grabada += (_, _) => d.DialogResult = true;
        return d.ShowDialog() == true;
    }

    /// <summary>«Rellenar desde el Catastro»: una fila por dato con su casilla, lo que hay y lo que dice el Catastro; Cancelar y «Rellenar lo marcado».</summary>
    public IReadOnlyList<string>? ElegirDatosCatastro(string titulo, string explicacion, IReadOnlyList<CambioCatastro> cambios)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 760 };
        panel.Children.Add(new TextBox { Text = explicacion, TextWrapping = TextWrapping.Wrap, IsReadOnly = true, BorderThickness = new Thickness(0),
            Background = System.Windows.Media.Brushes.Transparent, Margin = new Thickness(0, 0, 0, 10), ToolTip = "Puedes seleccionarlo y copiarlo" });
        var rejilla = new Grid();
        foreach (var ancho in new[] { 230d, 230d, 24d, 260d }) rejilla.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ancho) });
        void Celda(UIElement e, int fila, int col) { Grid.SetRow(e, fila); Grid.SetColumn(e, col); rejilla.Children.Add(e); }
        rejilla.RowDefinitions.Add(new RowDefinition());
        var apagado = (Style)d.FindResource("Texto.Apagado");
        Celda(new TextBlock { Text = "Dato", Style = apagado, Margin = new Thickness(0, 0, 8, 4) }, 0, 0);
        Celda(new TextBlock { Text = "Lo que tienes", Style = apagado, Margin = new Thickness(0, 0, 8, 4) }, 0, 1);
        Celda(new TextBlock { Text = "Lo que dice el Catastro", Style = apagado, Margin = new Thickness(0, 0, 0, 4) }, 0, 3);
        var casillas = new List<(CheckBox Casilla, string Campo)>();
        for (var i = 0; i < cambios.Count; i++)
        {
            var c = cambios[i];
            rejilla.RowDefinitions.Add(new RowDefinition());
            var casilla = new CheckBox { Content = c.Rotulo, IsChecked = c.Marcado, Margin = new Thickness(0, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = c.Marcado ? "Lo tienes vacío: se rellena con lo del Catastro" : "Ya tiene un dato: márcalo solo si quieres cambiarlo por el del Catastro" };
            casillas.Add((casilla, c.Campo));
            Celda(casilla, i + 1, 0);
            Celda(new TextBlock { Text = c.Actual.Length == 0 ? "(vacío)" : c.Actual, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center, Style = c.Actual.Length == 0 ? apagado : null }, i + 1, 1);
            Celda(new TextBlock { Text = "→", VerticalAlignment = VerticalAlignment.Center }, i + 1, 2);
            Celda(new TextBlock { Text = c.Catastro, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 3),
                VerticalAlignment = VerticalAlignment.Center }, i + 1, 3);
        }
        panel.Children.Add(rejilla);
        d.Content = panel;
        var aceptar = new Button { Content = "Rellenar lo marcado", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Pasa a la ficha los datos marcados. No se guarda nada hasta que pulses Guardar" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) => d.DialogResult = true;
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        return d.ShowDialog() == true ? [.. casillas.Where(x => x.Casilla.IsChecked == true).Select(x => x.Campo)] : null;
    }

    public string? PedirMotivo(string titulo, string explicacion, string textoAceptar)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 520 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Motivo", Margin = new Thickness(0, 0, 0, 3) });
        var caja = new TextBox { MaxLength = 200, ToolTip = "Por qué se hace (queda registrado con los asientos borrados), por ejemplo «Fecha de baja equivocada»" };
        panel.Children.Add(caja);
        var error = new TextBlock { Text = "Escribe el motivo.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed,
            Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoSaldo") };
        panel.Children.Add(error);
        d.Content = panel;
        string? motivo = null;
        var aceptar = new Button { Content = textoAceptar, Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = explicacion };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(caja.Text)) { motivo = caja.Text.Trim(); d.DialogResult = true; return; }
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => caja.Focus();
        return d.ShowDialog() == true ? motivo : null;
    }

    public decimal? PedirImporte(string titulo, string explicacion, decimal actual)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var caja = new TextBox { Text = ProConta.UI.Base.Formato.Formatos.Numero(actual), Width = 140, TextAlignment = TextAlignment.Right, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Importe total en euros, con dos decimales (por ejemplo 1.250,40)" };
        panel.Children.Add(caja);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed,
            Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoSaldo") };
        panel.Children.Add(error);
        d.Content = panel;
        decimal? valor = null;
        var aceptar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda este importe" };
        d.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (ProConta.UI.Base.Formato.Formatos.LeerImporte(caja.Text, out var v) && v > 0m) { valor = v; d.DialogResult = true; return; }
            error.Text = "Escribe un importe mayor que cero, por ejemplo 1.250,40.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { caja.Focus(); caja.SelectAll(); };
        return d.ShowDialog() == true ? valor : null;
    }

    public DateTime? PedirFecha(string titulo, string explicacion, DateTime actual)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var caja = new TextBox { Text = ProConta.UI.Base.Formato.Formatos.Fecha(actual), Width = 110, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Fecha de la compra como día/mes/año (por ejemplo 13/02/2023), tal como sale en el extracto del bróker" };
        panel.Children.Add(caja);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed,
            Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.RojoSaldo") };
        panel.Children.Add(error);
        d.Content = panel;
        DateTime? valor = null;
        var aceptar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda esta fecha" };
        d.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (ProConta.UI.Base.Formato.Formatos.LeerFecha(caja.Text, out var f))
            {
                if (f.Date <= DateTime.Today) { valor = f.Date; d.DialogResult = true; return; }
                error.Text = "La fecha no puede ser posterior a hoy.";
            }
            else error.Text = "Escribe la fecha como día/mes/año, por ejemplo 13/02/2023.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { caja.Focus(); caja.SelectAll(); };
        return d.ShowDialog() == true ? valor : null;
    }

    /// <summary>Lista de centros con buscador, sangrados por nivel; doble clic o Intro eligen.</summary>
    public CentroParaActivo? ElegirCentro(string titulo, string explicacion, IReadOnlyList<CentroParaActivo> centros, int? actual, bool soloImputables)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 560, Height = 560, Redimensionable = true };
        var panel = new DockPanel();
        var ayuda = new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(ayuda, Dock.Top);
        panel.Children.Add(ayuda);
        var buscar = new TextBox { Margin = new Thickness(0, 0, 0, 8), ToolTip = "Escribe parte del código, del nombre o de la descripción del centro (p. ej. el nombre del fondo en el bróker) para filtrar la lista" };
        DockPanel.SetDock(buscar, Dock.Top);
        panel.Children.Add(buscar);
        var minimo = centros.Count == 0 ? 1 : centros.Min(c => c.Nivel);
        var lista = new ListBox
        {
            DisplayMemberPath = nameof(FilaCentro.Texto), ToolTip = soloImputables ? "Centros activos e imputables de la sociedad. Doble clic o Intro: elegirlo" : "Centros activos de la sociedad. Doble clic o Intro: elegirlo",
        };
        var filas = centros.Select(c =>
        {
            var sangria = new string(' ', Math.Max(0, c.Nivel - minimo) * 4);
            return new FilaCentro(c, sangria + c.Texto + (c.Descripcion is { Length: > 0 } descripcion ? Environment.NewLine + sangria + "    " + descripcion : ""));
        }).ToList();
        void Filtrar()
        {
            var q = buscar.Text.Trim();
            lista.ItemsSource = q.Length == 0 ? filas : filas.Where(f => $"{f.Centro.Texto} {f.Centro.Descripcion}".Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        }
        Filtrar();
        lista.SelectedItem = filas.FirstOrDefault(f => f.Centro.IdCentroCoste == actual);
        if (lista.SelectedItem is not null) lista.ScrollIntoView(lista.SelectedItem);
        buscar.TextChanged += (_, _) => Filtrar();
        panel.Children.Add(lista);
        d.Content = panel;
        var aceptar = new Button { Content = "Elegir", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Elige el centro marcado" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) => { if (lista.SelectedItem is not null) d.DialogResult = true; };
        cancelar.Click += (_, _) => d.DialogResult = false;
        lista.MouseDoubleClick += (_, _) => { if (lista.SelectedItem is not null) d.DialogResult = true; };
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => buscar.Focus();
        return d.ShowDialog() == true && lista.SelectedItem is FilaCentro f ? f.Centro : null;
    }

    private sealed record FilaCentro(CentroParaActivo Centro, string Texto);

    /// <summary>
    /// El formulario de subcuentas de un activo: Cancelar y «Generar las subcuentas». Si se cancela tras el alta, el activo se queda sin ellas y se
    /// generan después desde su ficha.
    /// </summary>
    public bool ElegirSubcuentas(SubcuentasActivoVM subcuentas)
    {
        var d = new DialogoProConta { Title = subcuentas.Titulo, Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        d.Content = new VistaSubcuentasActivo { DataContext = subcuentas };
        var aceptar = new Button { Content = "Generar las subcuentas", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            Command = subcuentas.AceptarCommand, ToolTip = "Crea las nuevas, enlaza las que ya existían y apunta las que no se crean" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true,
            ToolTip = "Cierra sin tocar las subcuentas; puedes generarlas después desde la ficha del activo (Subcuentas › «Generar las que falten…»)" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        subcuentas.Aceptado += (_, _) => d.DialogResult = true;
        return d.ShowDialog() == true;
    }

    /// <summary>El alta paso a paso: Cancelar, Atrás y Siguiente (en el último paso, «Crear el activo»).</summary>
    public bool Alta(AltaActivoVM alta)
    {
        var d = new DialogoProConta { Title = "Nuevo activo", Owner = propietario(), SizeToContent = SizeToContent.WidthAndHeight };
        d.Content = new VistaAltaActivo { DataContext = alta };
        var siguiente = new Button { Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), MinWidth = 90, Command = alta.SiguienteCommand };
        siguiente.SetBinding(ContentControl.ContentProperty, new System.Windows.Data.Binding(nameof(AltaActivoVM.TextoSiguiente)) { Source = alta });
        siguiente.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding(nameof(AltaActivoVM.AyudaSiguiente)) { Source = alta });
        var atras = new Button { Content = "Atrás", Margin = new Thickness(8, 0, 0, 0), Command = alta.AtrasCommand, ToolTip = "Vuelve al paso anterior sin perder lo escrito" };
        atras.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(AltaActivoVM.PuedeAtras)) { Source = alta, Converter = new ProConta.UI.Base.Formato.VisibleSiConverter() });
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin crear nada" };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, atras, siguiente } };
        alta.Creado += (_, _) => d.DialogResult = true;
        return d.ShowDialog() == true;
    }
}
