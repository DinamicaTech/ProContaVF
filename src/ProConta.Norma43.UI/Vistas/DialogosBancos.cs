using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ProConta.Norma43.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Norma43.UI.Vistas;

/// <summary>Diálogos de la pantalla Bancos sobre la ventana activa de la aplicación.</summary>
public sealed class DialogosBancos(Func<Window?> ventana) : IDialogosBancos
{
    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(Activa(), titulo, errores, explicacion, opciones);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(Activa(), titulo, mensaje, detalles, opciones);

    public string? ElegirFichero()
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar un extracto Norma 43",
            Filter = "Extractos Norma 43 (*.n43;*.q43;*.aeb;*.csb;*.csb43;*.txt;*.dat)|*.n43;*.q43;*.aeb;*.csb;*.csb43;*.txt;*.dat|Todos los ficheros (*.*)|*.*",
            CheckFileExists = true,
        };
        return dialogo.ShowDialog(Activa()) == true ? dialogo.FileName : null;
    }

    public void AbrirArchivo(string ruta)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{ruta}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MostrarErrores("No he podido abrir el fichero", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "N43.NoSeAbre",
                $"Windows no ha podido abrir {System.IO.Path.GetFileName(ruta)} con el Bloc de notas.",
                "El fichero ya no está en su carpeta, la carpeta no está disponible o el Bloc de notas no se puede usar en este equipo.",
                "Ábrelo desde el Explorador de Windows con el Bloc de notas.", ruta)],
                null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        }
    }

    public string? PedirTexto(string titulo, string explicacion, string etiqueta, string textoBoton)
    {
        var dialogo = new DialogoProConta { Title = titulo, Owner = Activa(), Width = 560 };
        var caja = new TextBox { MaxLength = 500, Style = (Style)dialogo.FindResource("Campo"), ToolTip = "Queda anotado en el lote con tu nombre y la hora" };
        var error = new TextBlock { Foreground = (System.Windows.Media.Brush)dialogo.FindResource("Pincel.RojoError"), Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(caja);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = textoBoton, Style = (Style)dialogo.FindResource("Boton.Peligro"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, ToolTip = titulo };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(caja.Text)) { error.Text = "Escribe el motivo."; error.Visibility = Visibility.Visible; caja.Focus(); return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => caja.Focus();
        return dialogo.ShowDialog() == true ? caja.Text.Trim() : null;
    }

    /// <summary>
    /// Alta de las cuentas bancarias desconocidas del fichero: la cuenta (fija, la del fichero), el nombre, el IBAN propuesto y,
    /// opcionalmente, su 572 del ejercicio. Aceptar da de alta las cuentas e importa el fichero en la misma operación.
    /// </summary>
    public bool DarDeAlta(IReadOnlyList<AltaCuentaVM> altas)
    {
        var dialogo = new DialogoProConta { Title = altas.Count == 1 ? "Cuenta bancaria nueva" : "Cuentas bancarias nuevas", Owner = Activa(), Width = 640 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = (altas.Count == 1 ? "El fichero trae una cuenta que no está dada de alta en la sociedad." : $"El fichero trae {altas.Count} cuentas que no están dadas de alta en la sociedad.") +
                " Revisa sus datos y pulsa «Dar de alta e importar» para continuar; si cancelas, no se importa nada.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        });
        var error = new TextBlock { Foreground = (System.Windows.Media.Brush)dialogo.FindResource("Pincel.RojoError"), Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap };
        TextBox? primero = null;
        foreach (var a in altas)
        {
            var tarjeta = new Border { Style = (Style)dialogo.FindResource("Tarjeta"), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 10), DataContext = a };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            void Fila(string etiqueta, UIElement control, string ayuda)
            {
                var fila = g.RowDefinitions.Count;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var e = new TextBlock { Text = etiqueta, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4), ToolTip = ayuda };
                Grid.SetRow(e, fila);
                Grid.SetRow(control, fila);
                Grid.SetColumn(control, 1);
                if (control is FrameworkElement fe) { fe.Margin = new Thickness(0, 4, 0, 4); fe.ToolTip = ayuda; }
                g.Children.Add(e);
                g.Children.Add(control);
            }
            Fila("Cuenta", new TextBlock { Text = $"{a.Ccc} · {a.Divisa}", Style = (Style)dialogo.FindResource("Texto.Mono"), VerticalAlignment = VerticalAlignment.Center },
                "Entidad, oficina y cuenta tal como vienen en el fichero; no se pueden cambiar");
            var nombre = new TextBox { MaxLength = 150, Style = (Style)dialogo.FindResource("Campo") };
            nombre.SetBinding(TextBox.TextProperty, new Binding(nameof(AltaCuentaVM.Nombre)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            Fila("Nombre", nombre, "Cómo verás esta cuenta en Bancos (por ejemplo, el banco y el uso de la cuenta)");
            primero ??= nombre;
            var iban = new TextBox { MaxLength = 34, Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)dialogo.FindResource("Campo.Mono") };
            iban.SetBinding(TextBox.TextProperty, new Binding(nameof(AltaCuentaVM.Iban)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            Fila("IBAN", iban, "Calculado desde la cuenta del fichero; compruébalo con el banco si quieres");
            var combo = new ComboBox { DisplayMemberPath = nameof(Importacion.CuentaContableBanco.Texto), ItemsSource = a.Opciones, Width = 360, HorizontalAlignment = HorizontalAlignment.Left };
            combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(AltaCuentaVM.Contable)));
            Fila("Cuenta 572", a.Opciones.Count == 0
                    ? new TextBlock { Text = "El ejercicio no tiene cuentas 572: podrás asociarla más adelante.", Style = (Style)dialogo.FindResource("Texto.Apagado"), TextWrapping = TextWrapping.Wrap }
                    : combo,
                "Cuenta contable del banco en este ejercicio (opcional): la usará la contabilización de las líneas y el saldo contable de Bancos");
            tarjeta.Child = g;
            panel.Children.Add(tarjeta);
        }
        panel.Children.Add(error);
        dialogo.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 560 };
        var aceptar = new Button { Content = "Dar de alta e importar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Da de alta las cuentas con estos datos e importa el fichero en la misma operación" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No da de alta nada ni importa el fichero" };
        aceptar.Click += (_, _) =>
        {
            if (altas.FirstOrDefault(a => string.IsNullOrWhiteSpace(a.Nombre)) is { } sin)
            {
                error.Text = $"Escribe el nombre de la cuenta {sin.Ccc}.";
                error.Visibility = Visibility.Visible;
                return;
            }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => primero?.Focus();
        return dialogo.ShowDialog() == true;
    }

    /// <summary>
    /// «Importar pendientes» (norma43/bancos 2026-12-13 13:49): los ficheros de la carpeta de bancos sin importar, con casilla y marcados, en el
    /// orden en que se importarán (por cuenta y fecha). Un clic en la fila marca o desmarca.
    /// </summary>
    public bool ElegirPendientes(IReadOnlyList<PendienteImportarVM> pendientes)
    {
        var dialogo = new DialogoProConta { Title = "Importar los ficheros pendientes", Owner = Activa(), Width = 640 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Se importan por cuenta y por orden de fechas. Desmarca los que no quieras importar ahora. Los ya importados, los repetidos y los que no son Norma 43 no se tocan.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });
        var lista = new StackPanel();
        foreach (var p in pendientes)
        {
            var casilla = new CheckBox { DataContext = p, Margin = new Thickness(0, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, ToolTip = "Marca o desmarca este fichero" };
            casilla.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(PendienteImportarVM.Marcado)));
            var textos = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            var cabecera = new DockPanel();
            var movs = new TextBlock { Text = p.Movimientos, Style = (Style)dialogo.FindResource("Texto.Apagado"), Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(movs, Dock.Right);
            cabecera.Children.Add(movs);
            cabecera.Children.Add(new TextBlock { Text = p.Nombre, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            textos.Children.Add(cabecera);
            textos.Children.Add(new TextBlock { Text = p.Descripcion + (p.Nota is null ? "" : " · " + p.Nota), Style = (Style)dialogo.FindResource("Texto.Apagado"), TextWrapping = TextWrapping.Wrap });
            var fila = new DockPanel();
            DockPanel.SetDock(casilla, Dock.Left);
            fila.Children.Add(casilla);
            fila.Children.Add(textos);
            var tarjeta = new Border { Style = (Style)dialogo.FindResource("Tarjeta"), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 6), Child = fila, Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "Clic para marcar o desmarcar" };
            tarjeta.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not CheckBox) p.Marcado = !p.Marcado; };
            lista.Children.Add(tarjeta);
        }
        panel.Children.Add(new ScrollViewer { Content = lista, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 480 });
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Importar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Importa los ficheros marcados; si alguno trae una cuenta nueva, antes te pide darla de alta" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No importa nada" };
        aceptar.Click += (_, _) => dialogo.DialogResult = true;
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        return dialogo.ShowDialog() == true;
    }

    public void AbrirCarpeta(string ruta)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{ruta}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MostrarErrores("No he podido abrir la carpeta", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "N43.CarpetaNoSeAbre",
                $"Windows no ha podido abrir la carpeta {ruta} en el Explorador.",
                "La carpeta ya no existe o la unidad no está disponible.",
                "Comprueba que la unidad está conectada y pulsa «Comprobar carpeta».", ruta)],
                null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        }
    }

    public void VerMovimientosPayPal(MovimientosPayPalVM vm) => CrearMovimientosPayPal(vm, Activa()).ShowDialog();

    public void VerCuadrePayPal(CuadrePayPalVM vm) => CrearCuadrePayPal(vm, Activa()).ShowDialog();

    /// <summary>
    /// Resultado de «Comprobar el cuadre con el banco…» (norma43/integracion-con-paypal 2026-12-06 09:05): el resumen con los saldos y la lista de
    /// parejas descolgadas o descuadradas, con el motivo y qué hacer. Doble clic o clic derecho › «Ver en Líneas N43» cierra y lleva a sus líneas;
    /// «Copiar» copia todo el texto. Se construye sin abrir para las capturas fuera de pantalla.
    /// </summary>
    public static DialogoProConta CrearCuadrePayPal(CuadrePayPalVM vm, Window? propietario)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var d = new DialogoProConta
        {
            Title = vm.Titulo, Owner = propietario, Width = 1280, Height = 640, MinWidth = 760, MinHeight = 320, SizeToContent = SizeToContent.Manual,
            Redimensionable = true, DataContext = vm,
        };
        var cuerpo = new DockPanel();
        var resumen = new TextBox
        {
            Text = vm.Resumen, TextWrapping = TextWrapping.Wrap, IsReadOnly = true, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent,
            Margin = new Thickness(0, 0, 0, 10), ToolTip = "Resumen del cuadre: se puede seleccionar y copiar",
            // El estilo de las cajas fija una línea de alto: el resumen ocupa las que necesite, hasta 8.
            Height = double.NaN, MinHeight = 0, MaxHeight = 160, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        DockPanel.SetDock(resumen, Dock.Top);
        cuerpo.Children.Add(resumen);
        if (vm.Filas.Count == 0)
            cuerpo.Children.Add(new VistaEstado
            {
                Estado = EstadoVista.Vacio, Titulo = "Todo cuadra",
                Mensaje = "Cada recarga y retirada de PayPal tiene su línea en el banco con el mismo importe, las dos contabilizadas o ninguna, y la cuenta puente se compensa.",
            });
        else
        {
            DataGridTextColumn Col(string titulo, string ruta, double ancho, string estilo, string clave, string ayuda, string? orden = null, bool derecha = false)
            {
                var e = new Style(typeof(TextBlock), (Style)d.FindResource(estilo));
                e.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(FilaCuadrePayPalVM.Ayuda))));
                var c = new DataGridTextColumn
                {
                    Header = titulo, Binding = new Binding(ruta), SortMemberPath = orden ?? ruta, ElementStyle = e,
                    Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star),
                };
                if (derecha) c.HeaderStyle = (Style)d.FindResource("Tabla.Cabecera.Derecha");
                if (ancho == 0) c.MinWidth = 240;
                ProConta.UI.Base.Tablas.TablaProConta.SetClave(c, clave);
                ProConta.UI.Base.Tablas.TablaProConta.SetAyuda(c, ayuda);
                return c;
            }
            var tabla = new ProConta.UI.Base.Tablas.TablaProConta
            {
                ClavePreferencias = "bancos.paypal.cuadre", TituloExportacion = "Cuadre de PayPal con el banco", IsReadOnly = true, AutoGenerateColumns = false,
                SelectionMode = DataGridSelectionMode.Extended, ItemsSource = vm.Filas,
            };
            tabla.Columns.Add(Col("Fecha", nameof(FilaCuadrePayPalVM.FechaTexto), 96, "Texto.Celda.Mono", "fecha", "Fecha del movimiento o de la línea del banco", nameof(FilaCuadrePayPalVM.Fecha)));
            tabla.Columns.Add(Col("Importe", nameof(FilaCuadrePayPalVM.ImporteTexto), 100, "Texto.Celda.Importe", "importe", "Importe en euros", nameof(FilaCuadrePayPalVM.Importe), derecha: true));
            tabla.Columns.Add(Col("Qué pasa", nameof(FilaCuadrePayPalVM.Titulo), 260, "Texto.Celda", "motivo", "Por qué no cuadra: falta la pareja, importes distintos, un lado contabilizado…"));
            tabla.Columns.Add(Col("Detalle", nameof(FilaCuadrePayPalVM.Que), 0, "Texto.Celda", "detalle", "Qué movimiento y qué línea; pasa el ratón para ver también qué hacer"));
            tabla.Columns.Add(Col("Qué hacer", nameof(FilaCuadrePayPalVM.QueHacer), 360, "Texto.Celda", "hacer", "Cómo se resuelve"));
            tabla.Columns.Add(Col("Transacción", nameof(FilaCuadrePayPalVM.Transaccion), 150, "Texto.Celda.Mono", "transaccion", "Identificador de PayPal, para buscarlo en la vista previa"));
            void Ver()
            {
                if (vm.Ver(tabla.SelectedItems.OfType<FilaCuadrePayPalVM>())) d.DialogResult = false;
            }
            if (vm.PuedeVerLineas)
            {
                var ver = new MenuItem { Header = "Ver en Líneas N43", ToolTip = "Cierra el cuadre y la vista previa y abre Líneas N43 con la línea del banco y la de PayPal seleccionadas" };
                ver.Click += (_, _) => Ver();
                tabla.ContextMenu = new ContextMenu { Items = { ver } };
                tabla.ContextMenuOpening += (_, _) => ver.IsEnabled = tabla.SelectedItems.OfType<FilaCuadrePayPalVM>().Any(f => f.TieneLinea);
                tabla.MouseDoubleClick += (_, _) => Ver();
            }
            cuerpo.Children.Add(tabla);
        }
        d.Content = cuerpo;
        var copiar = new Button
        {
            Content = "Copiar", Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Copia al portapapeles el resumen y la lista, para pegarlos en un correo o pasárselos a quien te da soporte",
        };
        copiar.Click += (_, _) => Clipboard.SetText(vm.TextoCompleto);
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra el cuadre (no cambia nada)" };
        cerrar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { copiar, cerrar } };
        return d;
    }

    /// <summary>
    /// Vista previa de los movimientos de PayPal descargados (norma43/integracion-con-paypal, entrega 1): filtro por texto y por tipo, y la tabla
    /// común (ordenable, exportable). Solo consulta. Se construye sin abrir para las capturas fuera de pantalla.
    /// </summary>
    public static DialogoProConta CrearMovimientosPayPal(MovimientosPayPalVM vm, Window? propietario)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var d = new DialogoProConta
        {
            Title = vm.Titulo, Owner = propietario, Width = 1560, Height = 720, MinWidth = 820, MinHeight = 380, SizeToContent = SizeToContent.Manual,
            Redimensionable = true, DataContext = vm,
        };
        var cuerpo = new DockPanel();
        var cab = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        cab.Children.Add(new TextBlock { Text = vm.Explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var filtros = new StackPanel { Orientation = Orientation.Horizontal };
        filtros.Children.Add(new TextBlock { Text = "Buscar", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var buscar = new TextBox
        {
            Width = 280, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Filtra por contraparte, correo, artículo, evento, importe, fecha (día/mes/año) o referencia; varias palabras deben estar todas",
        };
        buscar.SetBinding(TextBox.TextProperty, new Binding(nameof(MovimientosPayPalVM.TextoFiltro)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        filtros.Children.Add(buscar);
        filtros.Children.Add(new TextBlock { Text = "Tipo", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 8, 0) });
        var grupo = new ComboBox { ItemsSource = vm.Grupos, Width = 270, ToolTip = "Muestra solo un tipo de movimiento de PayPal" };
        grupo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(MovimientosPayPalVM.Grupo)));
        filtros.Children.Add(grupo);
        var acciones = new DockPanel { LastChildFill = true };
        if (vm.HayAcciones)
        {
            // Acciones generales en la cabecera (criterios de UI): no dependen de la selección.
            var reasignar = new Button
            {
                Content = "Reasignar líneas de PayPal del banco…", Command = vm.ReasignarCommand, Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Pasa a traspaso a PayPal los cargos de PayPal del banco y lleva su cuenta y sus facturas al pago en PayPal. Antes enseña lo que hará",
            };
            var crear = new Button
            {
                Content = "Crear el extracto de PayPal…", Command = vm.CrearExtractoCommand, Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "Crea las líneas del extracto de la cuenta PayPal con los movimientos de empresa nuevos. Antes enseña lo que hará; repetirlo no duplica nada",
            };
            DockPanel.SetDock(reasignar, Dock.Right);
            DockPanel.SetDock(crear, Dock.Right);
            if (vm.HayCuadre)
            {
                var cuadre = new Button
                {
                    Content = "Comprobar el cuadre con el banco…", Command = vm.ComprobarCuadreCommand, Margin = new Thickness(8, 0, 0, 0),
                    ToolTip = "Comprueba que cada recarga y retirada de PayPal tiene su línea en el banco (y al revés) con el mismo importe, que las dos están contabilizadas o ninguna y que la cuenta puente, la 572 de PayPal y la cuenta de socios cuadran. Solo lee",
                };
                DockPanel.SetDock(cuadre, Dock.Right);
                acciones.Children.Add(cuadre);
            }
            acciones.Children.Add(reasignar);
            acciones.Children.Add(crear);
        }
        acciones.Children.Add(filtros);
        cab.Children.Add(acciones);
        var recuento = new TextBlock { Margin = new Thickness(0, 8, 0, 0), Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.Apagado") };
        recuento.SetBinding(TextBlock.TextProperty, new Binding(nameof(MovimientosPayPalVM.Recuento)));
        cab.Children.Add(recuento);
        DockPanel.SetDock(cab, Dock.Top);
        cuerpo.Children.Add(cab);

        if (vm.SinMovimientos)
            cuerpo.Children.Add(new VistaEstado
            {
                Estado = EstadoVista.Vacio, Titulo = "PayPal no ha devuelto movimientos",
                Mensaje = "No hay movimientos desde la fecha de «Descargar desde» de Parámetros y tablas › Integraciones › «PayPal · Conexión». PayPal tarda hasta 3 horas en mostrar los más recientes.",
            });
        else
        {
            DataGridTextColumn Col(string titulo, string ruta, double ancho, string estilo, string clave, string ayuda, string? orden = null, string? rutaAyuda = null, bool derecha = false)
            {
                var c = new DataGridTextColumn
                {
                    Header = titulo, Binding = new Binding(ruta), SortMemberPath = orden ?? ruta,
                    Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star), ElementStyle = (Style)d.FindResource(estilo),
                };
                if (rutaAyuda is not null)
                {
                    var e = new Style(typeof(TextBlock), (Style)d.FindResource(estilo));
                    e.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(rutaAyuda)));
                    c.ElementStyle = e;
                }
                if (derecha) c.HeaderStyle = (Style)d.FindResource("Tabla.Cabecera.Derecha");
                if (ancho == 0) c.MinWidth = 200;
                ProConta.UI.Base.Tablas.TablaProConta.SetClave(c, clave);
                ProConta.UI.Base.Tablas.TablaProConta.SetAyuda(c, ayuda);
                return c;
            }
            var tabla = new ProConta.UI.Base.Tablas.TablaProConta
            {
                ClavePreferencias = "bancos.paypal", TituloExportacion = "Movimientos de PayPal", IsReadOnly = true, AutoGenerateColumns = false,
                SelectionMode = DataGridSelectionMode.Extended, ItemsSource = vm.Filas,
            };
            tabla.Columns.Add(Col("Fecha", nameof(FilaMovimientoPayPalVM.FechaTexto), 124, "Texto.Celda.Mono", "fecha", "Fecha y hora de la transacción, en hora de Madrid", nameof(FilaMovimientoPayPalVM.Fecha)));
            tabla.Columns.Add(Col("Evento", nameof(FilaMovimientoPayPalVM.Evento), 250, "Texto.Celda", "evento", "Tipo de movimiento según PayPal, con su código"));
            tabla.Columns.Add(Col("Contraparte", nameof(FilaMovimientoPayPalVM.Contraparte), 0, "Texto.Celda", "contraparte", "Comercio o persona; pasa el ratón para ver el correo, el artículo y la factura",
                rutaAyuda: nameof(FilaMovimientoPayPalVM.AyudaContraparte)));
            tabla.Columns.Add(Col("Importe", nameof(FilaMovimientoPayPalVM.ImporteTexto), 96, "Texto.Celda.Importe", "importe", "Importe en su moneda: negativo, sale de PayPal; positivo, entra",
                nameof(FilaMovimientoPayPalVM.Importe), derecha: true));
            tabla.Columns.Add(Col("Moneda", nameof(FilaMovimientoPayPalVM.Moneda), 62, "Texto.Celda.Mono", "moneda", "Moneda del importe"));
            tabla.Columns.Add(Col("Importe €", nameof(FilaMovimientoPayPalVM.ImporteEur), 104, "Texto.Celda.Importe", "eur", "Importe en euros; en otra moneda, el de la conversión de PayPal",
                nameof(FilaMovimientoPayPalVM.ImporteEurOrden), nameof(FilaMovimientoPayPalVM.AyudaImporteEur), derecha: true));
            tabla.Columns.Add(Col("Clasificación", nameof(FilaMovimientoPayPalVM.Clasificacion), 130, "Texto.Celda", "clase",
                "De empresa (va al extracto de PayPal), particular, pagado con saldo o cobro; pasa el ratón para ver por qué", rutaAyuda: nameof(FilaMovimientoPayPalVM.AyudaClasificacion)));
            tabla.Columns.Add(Col("Factura que encaja", nameof(FilaMovimientoPayPalVM.Factura), 200, "Texto.Celda", "factura",
                "Factura de compra del mismo importe y fecha cercana (pagos de empresa y pagados con saldo)", rutaAyuda: nameof(FilaMovimientoPayPalVM.AyudaFactura)));
            tabla.Columns.Add(Col("En extracto", nameof(FilaMovimientoPayPalVM.EnExtracto), 92, "Texto.Celda", "extracto", "«Sí» si ya es una línea del extracto de PayPal"));
            tabla.Columns.Add(Col("Financiado con", nameof(FilaMovimientoPayPalVM.FinanciadoCon), 190, "Texto.Celda", "financiado", "Cómo cubrió PayPal el pago: cuenta bancaria (con la referencia del cargo en el banco), tarjeta o saldo",
                rutaAyuda: nameof(FilaMovimientoPayPalVM.AyudaFinanciadoCon)));
            tabla.Columns.Add(Col("Forma de pago", nameof(FilaMovimientoPayPalVM.Instrumento), 150, "Texto.Celda", "instrumento", "Forma de pago que da PayPal (instrument_type y subtipo)"));
            tabla.Columns.Add(Col("Estado", nameof(FilaMovimientoPayPalVM.Estado), 92, "Texto.Celda", "estado", "Estado de la transacción en PayPal"));
            tabla.Columns.Add(Col("Transacción", nameof(FilaMovimientoPayPalVM.Referencia), 150, "Texto.Celda.Mono", "transaccion", "Identificador de la transacción en PayPal"));
            if (vm.HayAcciones)
            {
                IReadOnlyList<FilaMovimientoPayPalVM> Elegidas() => tabla.SelectedItems.OfType<FilaMovimientoPayPalVM>().ToList();
                MenuItem Opcion(string texto, string ayuda, string? marca)
                {
                    var o = new MenuItem { Header = texto, ToolTip = ayuda };
                    o.Click += (_, _) => _ = vm.MarcarAsync(Elegidas(), marca);
                    return o;
                }
                tabla.ContextMenu = new ContextMenu
                {
                    Items =
                    {
                        Opcion("Marcar como de empresa", "El pago va al extracto de PayPal aunque PayPal lo cubriera con tarjeta o saldo", ProConta.Norma43.PayPal.ClasificadorPayPal.MarcaEmpresa),
                        Opcion("Marcar como particular", "El pago no se contabiliza aunque PayPal lo cubriera desde la cuenta bancaria", ProConta.Norma43.PayPal.ClasificadorPayPal.MarcaParticular),
                        Opcion("Quitar la marca", "Vuelve a la regla: banco, de empresa; tarjeta, particular; sin recarga, pagado con saldo", null),
                    },
                };
            }
            cuerpo.Children.Add(tabla);
        }
        d.Content = cuerpo;
        var resumen = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Foreground = (System.Windows.Media.Brush)d.FindResource("Pincel.Apagado") };
        resumen.SetBinding(TextBlock.TextProperty, new Binding(nameof(MovimientosPayPalVM.Resumen)));
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra la vista previa (aquí no se cambia nada)" };
        cerrar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { resumen, cerrar } };
        d.Loaded += (_, _) => buscar.Focus();
        // Desde el cuadre se pide ver una línea: se cierra la vista previa y Bancos abre Líneas N43.
        vm.CerrarPedido += (_, _) => d.DialogResult = false;
        return d;
    }

    private Window? Activa() => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? ventana();
}
