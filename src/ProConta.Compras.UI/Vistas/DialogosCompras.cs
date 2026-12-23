using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ProConta.Compras.UI.VistaModelos;
using ProConta.Terceros.Busqueda;
using ProConta.UI.Base.Controles;

namespace ProConta.Compras.UI.Vistas;

/// <summary>Diálogos de compras con los mensajes comunes de ProConta.UI.Base.</summary>
public sealed class DialogosCompras(Func<Window?> ventana, ISelectorTerceros terceros) : IDialogosCompras
{
    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(ventana(), titulo, mensaje, detalles, opciones);

    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(ventana(), titulo, errores, explicacion, opciones);

    /// <summary>Dueño de un diálogo: la ventana activa si hay otra modal abierta (la lista «Textos clave de …»); si no, la de ProContaVF.</summary>
    private Window? Dueno() => System.Windows.Interop.ComponentDispatcher.IsThreadModal
        ? Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? ventana()
        : ventana();

    /// <summary>
    /// Muestra un diálogo sin bloquear ProContaVF (compras/pantallas 2026-12-23 08:15): flota sobre su dueño, se pone delante con lo que recibe del
    /// PDF y la tarea termina al cerrarlo. Si ya hay una ventana modal abierta, el visor del PDF no se puede usar: se abre modal, como antes.
    /// </summary>
    private static VentanaFlotante Mostrar(DialogoProConta dialogo, Action<string> recibir)
    {
        if (System.Windows.Interop.ComponentDispatcher.IsThreadModal) return VentanaFlotante.Terminada(dialogo.ShowDialog() == true);
        var cerrada = dialogo.MostrarFlotante();
        return new VentanaFlotante(cerrada, t =>
        {
            if (cerrada.IsCompleted) return;
            if (dialogo.WindowState == WindowState.Minimized) dialogo.WindowState = WindowState.Normal;
            dialogo.Activate();
            if (!string.IsNullOrWhiteSpace(t)) recibir(t);
        }, () => { if (!cerrada.IsCompleted) dialogo.Terminar(false); });
    }

    public void Abrir(string ruta)
    {
        try
        {
            Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.FileNotFoundException)
        {
            ServicioMensajes.MostrarErrores(ventana(), "No he podido abrirlo", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Compras.AbrirFichero",
                "Windows no ha podido abrir el fichero.", ex is System.IO.FileNotFoundException
                    ? "El fichero ya no está en esa ruta (lo han movido o borrado) o la carpeta compartida no está conectada."
                    : "No hay ningún programa asociado a este tipo de fichero, o el que hay no ha podido abrirlo.",
                "Comprueba que la carpeta está conectada y que el fichero sigue ahí; si es un PDF, instala o elige en Windows un visor de PDF y vuelve a intentarlo.", ruta)]);
        }
    }

    public void VerFactura(FacturaSoloLecturaVM factura) => new VentanaFacturaSoloLectura(factura) { Owner = ventana() }.Show();

    public ProConta.Contabilidad.Cuentas.CuentaContable? ElegirCuenta(ProConta.Contabilidad.UI.BuscadorCuentasVM buscador, string titulo) =>
        ProConta.Contabilidad.UI.DialogoCuentas.Elegir(ventana(), buscador, titulo);

    /// <summary>Buscador de proveedores de la ficha: la ventana común «Buscar tercero» con los proveedores de la empresa (terceros/pantallas 2026-12-15).</summary>
    public ProConta.Compras.Facturas.ProveedorFicha? ElegirProveedor(IReadOnlyList<ProConta.Compras.Facturas.ProveedorFicha> proveedores, string texto)
    {
        var deLaEmpresa = proveedores.Select(p => p.IdTercero).ToHashSet();
        var elegido = terceros.Elegir(PeticionTercero.DeRol("Buscar proveedor", RolBusqueda.Proveedor, texto) with
        {
            Admite = t => deLaEmpresa.Contains(t.IdTercero), Nombre = ("proveedor de la empresa", "proveedores de la empresa"),
            SiNoEsta = "Si es nuevo, escribe su NIF en la ficha y usa «Dar de alta…».",
        });
        if (elegido is null) return null;
        var suyos = proveedores.Where(p => p.IdTercero == elegido.IdTercero).ToList();
        return suyos.FirstOrDefault(p => p.IdProveedor == elegido.IdDelRol(RolBusqueda.Proveedor)) ?? suyos.FirstOrDefault();
    }

    public bool Copiar(string texto)
    {
        try
        {
            Clipboard.SetText(texto);
            return true;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    public (int Pagina, string Nombre)? PedirSeparacion(string fichero, string nombrePropuesto)
    {
        var dialogo = new DialogoProConta { Title = "Separar facturas", Owner = ventana(), Width = 560 };
        var pagina = new TextBox { Text = "2", Width = 80, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 4,
            ToolTip = "Primera página de la segunda factura; las anteriores se quedan en el fichero original" };
        var nombre = new TextBox { Text = nombrePropuesto, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 200,
            ToolTip = "Nombre del fichero de la segunda factura, en la misma carpeta" };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"{fichero} pasa a .BAK. La primera factura se queda con su nombre y en este mismo registro (se reconoce de nuevo y se conservan la cuenta de gasto, el centro de coste y las notas); la segunda se registra como factura nueva.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "La segunda factura empieza en la página *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(pagina);
        panel.Children.Add(new TextBlock { Text = "Nombre del fichero de la segunda factura *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 12, 0, 4) });
        panel.Children.Add(nombre);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var separar = new Button { Content = "Separar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Crea los dos ficheros y deja el original como .BAK" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        var n = 0;
        separar.Click += (_, _) =>
        {
            if (!int.TryParse(pagina.Text.Trim(), out n) || n < 2) { error.Text = "Escribe un número de página, de 2 en adelante."; error.Visibility = Visibility.Visible; pagina.Focus(); return; }
            if (string.IsNullOrWhiteSpace(nombre.Text)) { error.Text = "Escribe el nombre del fichero de la segunda factura."; error.Visibility = Visibility.Visible; nombre.Focus(); return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, separar } };
        dialogo.Loaded += (_, _) => { pagina.Focus(); pagina.SelectAll(); };
        return dialogo.ShowDialog() == true ? (n, nombre.Text.Trim()) : null;
    }

    public string? PedirCarpetaPdf(string actual, IReadOnlyList<string> existentes, int facturas, Func<string, string?> validar)
    {
        var dialogo = new DialogoProConta { Title = "Cambiar carpeta", Owner = ventana(), Width = 600 };
        var carpeta = new ComboBox { IsEditable = true, IsTextSearchEnabled = true, ItemsSource = existentes, Text = actual, Width = 460, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Carpeta relativa a la carpeta de compras del ejercicio, p. ej. «AMAZON» o «AMAZON\\Devoluciones». Elige una de la lista o escribe una nueva, que se crea" };
        AutomationProperties.SetName(carpeta, "Carpeta nueva del PDF");
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = (facturas == 1 ? "Muevo el PDF de la factura" : $"Muevo el PDF de las {facturas} facturas seleccionadas") +
                   " a esta carpeta, dentro de la carpeta de compras del ejercicio; si no existe, la creo. Si allí ya hay un PDF con el mismo nombre, añado « (2)». " +
                   "La ruta nueva se graba en todas las facturas que usan ese PDF.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Carpeta nueva *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(carpeta);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var mover = new Button { Content = "Mover", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Mueve el PDF a la carpeta y graba la ruta nueva" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        mover.Click += (_, _) =>
        {
            if (validar(carpeta.Text) is { } e) { error.Text = e; error.Visibility = Visibility.Visible; carpeta.Focus(); return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, mover } };
        dialogo.Loaded += (_, _) => { carpeta.Focus(); if (carpeta.Template.FindName("PART_EditableTextBox", carpeta) is TextBox t) t.SelectAll(); };
        return dialogo.ShowDialog() == true ? carpeta.Text.Trim() : null;
    }

    public string? PedirNombreCarpeta(string actual, string ruta, Func<string, string?> validar)
    {
        var dialogo = new DialogoProConta { Title = "Cambiar nombre de carpeta", Owner = ventana(), Width = 560 };
        var nombre = new TextBox { Text = actual, Width = 380, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 120,
            ToolTip = "Nombre nuevo de la carpeta, sin «\\»; las facturas con el PDF dentro pasan a la ruta nueva" };
        AutomationProperties.SetName(nombre, "Nombre nuevo de la carpeta");
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"Cambio el nombre de la carpeta {ruta}. Las rutas se actualizan en todas las facturas que tienen su PDF dentro, no solo en esta. " +
                   "Si ya hay una carpeta con el nombre nuevo, te pregunto si fusionarlas.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Nombre nuevo *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(nombre);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var renombrar = new Button { Content = "Cambiar nombre", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Renombra la carpeta y graba las rutas nuevas" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        renombrar.Click += (_, _) =>
        {
            if (validar(nombre.Text) is { } e) { error.Text = e; error.Visibility = Visibility.Visible; nombre.Focus(); return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, renombrar } };
        dialogo.Loaded += (_, _) => { nombre.Focus(); nombre.SelectAll(); };
        return dialogo.ShowDialog() == true ? nombre.Text.Trim() : null;
    }

    public VentanaFlotante PedirTextoClave(string proveedor, string? cuenta, string? centro, string? abreviado, Func<string, bool, bool, bool, Task<string?>> guardar,
        string? textoInicial = null, string? soloCampo = null)
    {
        var dialogo = new DialogoProConta { Title = "Añadir texto clave", Owner = Dueno(), Width = 560 };
        var texto = new TextBox { Text = (textoInicial ?? "").Trim(), Width = 420, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = ProConta.Compras.Facturas.ReglasTextosClave.LongitudMaxima,
            ToolTip = "Palabra o frase del PDF (o de su ruta) que identifica el gasto en las facturas de este proveedor; no distingue mayúsculas ni acentos. " +
                      "Con esta ventana abierta, lo que selecciones en el PDF o en su ruta se escribe aquí" };
        CheckBox Casilla(string contenido, string? valor, string campo, double arriba) => new()
        {
            Content = contenido, IsChecked = valor is not null && soloCampo is null || soloCampo == campo, IsEnabled = valor is not null, Margin = new Thickness(0, arriba, 0, 0),
            Visibility = valor is null ? Visibility.Collapsed : Visibility.Visible,
        };
        var conCuenta = Casilla($"Asignar la cuenta de gasto {cuenta}", cuenta, "cuenta", 12);
        conCuenta.ToolTip = "Las facturas del proveedor con este texto tomarán esta cuenta de gasto";
        var conCentro = Casilla($"Asignar el centro de coste {centro}", centro, "centro", 6);
        conCentro.ToolTip = "Las facturas del proveedor con este texto tomarán este centro de coste";
        var conAbreviado = Casilla($"Asignar el concepto abreviado «{abreviado}»", abreviado, "abreviado", 6);
        conAbreviado.ToolTip = "Las facturas del proveedor con este texto tomarán este concepto abreviado, el que va en los apuntes";
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"Al leer un PDF de {proveedor}, si este texto aparece en su contenido o en su ruta, la factura toma lo que marques, también al volver a reconocerla (Ctrl+R). " +
                   "Solo vale para este proveedor. Si coinciden varios textos, gana el más largo. No cambia esta factura.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Texto clave *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(texto);
        panel.Children.Add(conCuenta);
        panel.Children.Add(conCentro);
        panel.Children.Add(conAbreviado);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Guardar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Guarda el texto clave para este proveedor" };
        dialogo.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No guarda nada" };
        void Error(string mensaje) { error.Text = mensaje; error.Visibility = Visibility.Visible; }
        aceptar.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(texto.Text)) { Error("Escribe el texto clave."); texto.Focus(); return; }
            if (conCuenta.IsChecked != true && conCentro.IsChecked != true && conAbreviado.IsChecked != true)
            { Error("Marca qué asigna el texto clave: la cuenta de gasto, el centro de coste, el concepto abreviado o varios."); return; }
            aceptar.IsEnabled = false;
            try
            {
                var fallo = await guardar(texto.Text.Trim(), conCuenta.IsChecked == true, conCentro.IsChecked == true, conAbreviado.IsChecked == true);
                if (fallo is null) dialogo.Terminar(true);
                else Error(fallo);
            }
            finally
            {
                aceptar.IsEnabled = true;
            }
        };
        cancelar.Click += (_, _) => dialogo.Terminar(false);
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => texto.Focus();
        return Mostrar(dialogo, t =>
        {
            texto.Text = t.Trim();
            texto.Focus();
            texto.CaretIndex = texto.Text.Length;
        });
    }

    public void VerTextosClaveProveedor(string proveedor, Func<Task<List<(ProConta.Compras.Facturas.TextoClaveCompra Texto, bool Coincide)>>> cargar,
        Func<ProConta.Compras.Facturas.TextoClaveCompra, bool> cambiar, Func<ProConta.Compras.Facturas.TextoClaveCompra, Task<string?>> eliminar, Func<Task> nuevo)
    {
        var dialogo = new DialogoProConta { Title = $"Textos clave de {proveedor}", Owner = ventana(), Width = 760 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Si uno de estos textos aparece en el contenido o en la ruta de un PDF de este proveedor, la factura toma lo que asigna. " +
                   "En negrita, los que coinciden con el PDF de esta factura. Doble clic cambia uno; el menú contextual también lo elimina.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        var vacio = new TextBlock { Text = "Este proveedor no tiene textos clave. Añade uno con «Nuevo…».", Style = (Style)dialogo.FindResource("Texto.Apagado"), Visibility = Visibility.Collapsed };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var vista = new GridView();
        GridViewColumn Columna(string titulo, string propiedad, double ancho) => new() { Header = titulo, Width = ancho, DisplayMemberBinding = new System.Windows.Data.Binding(propiedad) };
        vista.Columns.Add(Columna("Texto clave", nameof(FilaTextoClave.Texto), 240));
        vista.Columns.Add(Columna("Cuenta", nameof(FilaTextoClave.Cuenta), 80));
        vista.Columns.Add(Columna("Centro de coste", nameof(FilaTextoClave.Centro), 180));
        vista.Columns.Add(Columna("Abreviado", nameof(FilaTextoClave.Abreviado), 200));
        var lista = new ListView { View = vista, MaxHeight = 360, SelectionMode = SelectionMode.Single, ToolTip = "Textos clave del proveedor; doble clic para cambiar uno" };
        var estiloFila = new Style(typeof(ListViewItem), (Style?)dialogo.TryFindResource(typeof(ListViewItem)));
        var coincide = new DataTrigger { Binding = new System.Windows.Data.Binding(nameof(FilaTextoClave.Coincide)), Value = true };
        coincide.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
        estiloFila.Triggers.Add(coincide);
        lista.ItemContainerStyle = estiloFila;
        void Error(string? mensaje) { error.Text = mensaje ?? ""; error.Visibility = mensaje is null ? Visibility.Collapsed : Visibility.Visible; }
        async Task RecargarAsync()
        {
            try
            {
                var filas = (await cargar()).Select(x => new FilaTextoClave(x.Texto, x.Coincide)).ToList();
                lista.ItemsSource = filas;
                lista.Visibility = filas.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
                vacio.Visibility = filas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Error("No he podido leer los textos clave del proveedor. Cierra esta ventana y vuelve a abrirla; también están en Parámetros y tablas › Catálogos › Textos clave de compras.");
            }
        }
        async Task CambiarAsync()
        {
            if (lista.SelectedItem is not FilaTextoClave fila) return;
            Error(null);
            if (cambiar(fila.Origen)) await RecargarAsync();
        }
        async Task EliminarAsync()
        {
            if (lista.SelectedItem is not FilaTextoClave fila) return;
            Error(null);
            if (Preguntar("Eliminar texto clave", $"¿Elimino el texto clave «{fila.Texto}» de {proveedor}? Las facturas ya leídas no cambian.", null,
                    new OpcionMensaje("Eliminar", "Borra el texto clave"), new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true)) != 0) return;
            if (await eliminar(fila.Origen) is { } fallo) Error(fallo);
            await RecargarAsync();
        }
        lista.MouseDoubleClick += async (_, _) => await CambiarAsync();
        var opcionCambiar = new MenuItem { Header = "Cambiar…", ToolTip = "Cambia el texto y lo que asigna" };
        opcionCambiar.Click += async (_, _) => await CambiarAsync();
        var opcionEliminar = new MenuItem { Header = "Eliminar", ToolTip = "Borra el texto clave del proveedor" };
        opcionEliminar.Click += async (_, _) => await EliminarAsync();
        lista.ContextMenu = new ContextMenu { Items = { opcionCambiar, opcionEliminar } };
        panel.Children.Add(lista);
        panel.Children.Add(vacio);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var botonNuevo = new Button { Content = "Nuevo…", ToolTip = "Añade un texto clave a este proveedor con la cuenta, el centro y el abreviado que tiene ahora la ficha" };
        botonNuevo.Click += async (_, _) => { Error(null); await nuevo(); await RecargarAsync(); };
        var cerrar = new Button { Content = "Cerrar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, IsCancel = true, ToolTip = "Cierra la lista" };
        cerrar.Click += (_, _) => dialogo.DialogResult = true;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { botonNuevo, cerrar } };
        dialogo.Loaded += async (_, _) => await RecargarAsync();
        dialogo.ShowDialog();
    }

    /// <summary>Fila de la ventana «Textos clave de …».</summary>
    private sealed record FilaTextoClave(ProConta.Compras.Facturas.TextoClaveCompra Origen, bool Coincide)
    {
        public string Texto => Origen.Texto;
        public string Cuenta => Origen.Cuenta ?? "";
        public string Centro => Origen.NombreCentro ?? "";
        public string Abreviado => Origen.ConceptoAbreviado ?? "";
    }

    public bool EditarTextoClave(string proveedor, ProConta.Compras.Facturas.TextoClaveCompra texto, IReadOnlyList<(int Id, string Texto)> centros,
        Func<string, string?, int?, string?, Task<string?>> guardar)
    {
        var dialogo = new DialogoProConta { Title = "Cambiar texto clave", Owner = ventana(), Width = 560 };
        var cajaTexto = new TextBox { Text = texto.Texto, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = ProConta.Compras.Facturas.ReglasTextosClave.LongitudMaxima,
            ToolTip = "Palabra o frase que se busca en el contenido y la ruta de los PDF de este proveedor; no distingue mayúsculas ni acentos" };
        var cajaCuenta = new TextBox { Text = texto.Cuenta ?? "", Width = 110, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 10, Style = (Style)dialogo.FindResource("Campo.Mono"),
            ToolTip = "Código de la subcuenta de gasto que asigna (por ejemplo 6230002); vacío, no asigna cuenta" };
        var opciones = new List<KeyValuePair<int?, string>> { new(null, "Sin centro de coste") };
        opciones.AddRange(centros.Select(c => new KeyValuePair<int?, string>(c.Id, c.Texto)));
        // Un centro que ya no está activo se sigue viendo, para no quitarlo sin querer.
        if (texto.IdCentroCoste is int actual && centros.All(c => c.Id != actual)) opciones.Add(new(actual, $"{texto.NombreCentro} (inactivo)"));
        var comboCentro = new ComboBox { ItemsSource = opciones, DisplayMemberPath = "Value", SelectedValuePath = "Key", SelectedValue = texto.IdCentroCoste, Width = 420,
            HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Centro de coste que asigna; «Sin centro de coste», no asigna centro" };
        if (texto.IdCentroCoste is null) comboCentro.SelectedIndex = 0;
        var cajaAbreviado = new TextBox { Text = texto.ConceptoAbreviado ?? "", Width = 420, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = ProConta.Compras.Facturas.ReglasTextosClave.LongitudAbreviado,
            ToolTip = "Concepto abreviado que asigna, el que va en los apuntes; vacío, no asigna abreviado" };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = $"Texto clave de {proveedor}: solo se busca en sus facturas. Las facturas ya leídas no cambian hasta volver a reconocerlas (Ctrl+R).",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        void Campo(string etiqueta, FrameworkElement control)
        {
            panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, panel.Children.Count > 1 ? 10 : 0, 0, 4) });
            panel.Children.Add(control);
        }
        Campo("Texto clave *", cajaTexto);
        Campo("Cuenta de gasto", cajaCuenta);
        Campo("Centro de coste", comboCentro);
        Campo("Concepto abreviado", cajaAbreviado);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Guardar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, ToolTip = "Guarda los cambios del texto clave" };
        dialogo.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        void Error(string mensaje) { error.Text = mensaje; error.Visibility = Visibility.Visible; }
        aceptar.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(cajaTexto.Text)) { Error("Escribe el texto clave."); cajaTexto.Focus(); return; }
            aceptar.IsEnabled = false;
            try
            {
                string? Vacio(string t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
                var fallo = await guardar(cajaTexto.Text.Trim(), Vacio(cajaCuenta.Text), comboCentro.SelectedValue as int?, Vacio(cajaAbreviado.Text));
                if (fallo is null) dialogo.DialogResult = true;
                else Error(fallo);
            }
            finally
            {
                aceptar.IsEnabled = true;
            }
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => { cajaTexto.Focus(); cajaTexto.SelectAll(); };
        return dialogo.ShowDialog() == true;
    }

    public bool PedirNombreComercial(string razonSocial, string? actual, Func<string, Task<string?>> guardar)
    {
        var dialogo = new DialogoProConta { Title = "Nombre comercial del proveedor", Owner = ventana(), Width = 520 };
        var texto = new TextBox { Text = actual ?? "", Width = 400, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 150,
            ToolTip = "El nombre por el que conoces al proveedor; vacío, se quita" };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = $"Razón social: {razonSocial}. El nombre comercial se guarda en su ficha de Terceros y sale en las listas y en los apuntes.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Nombre comercial", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(texto);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Guardar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Guarda el nombre comercial en la ficha del proveedor" };
        dialogo.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += async (_, _) =>
        {
            aceptar.IsEnabled = false;
            try
            {
                var fallo = await guardar(texto.Text.Trim());
                if (fallo is null) dialogo.DialogResult = true;
                else { error.Text = fallo; error.Visibility = Visibility.Visible; }
            }
            finally
            {
                aceptar.IsEnabled = true;
            }
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => { texto.Focus(); texto.SelectAll(); };
        return dialogo.ShowDialog() == true;
    }

    public bool PedirDatosProveedor(ProConta.Compras.Proveedores.DatosAltaProveedor propuesta, string? motivo, string? urlEInforma,
        Func<ProConta.Compras.Proveedores.DatosAltaProveedor, Task<string?>> guardar, string? textoCuenta = null)
    {
        var (dialogo, _) = DialogoDatosProveedor(propuesta, motivo, urlEInforma, guardar, textoCuenta, flotante: false);
        return dialogo.ShowDialog() == true;
    }

    public VentanaFlotante AbrirDatosProveedor(ProConta.Compras.Proveedores.DatosAltaProveedor propuesta, string? motivo, string? urlEInforma,
        Func<ProConta.Compras.Proveedores.DatosAltaProveedor, Task<string?>> guardar, string? textoCuenta = null)
    {
        var (dialogo, recibir) = DialogoDatosProveedor(propuesta, motivo, urlEInforma, guardar, textoCuenta, flotante: true);
        return Mostrar(dialogo, recibir);
    }

    /// <summary>
    /// Formulario del alta de proveedor y lo que hace con un texto seleccionado en el PDF o en su ruta (solo flotante): lo escribe en el último
    /// campo de texto que tuvo el cursor (de entrada, la razón social).
    /// </summary>
    private (DialogoProConta Dialogo, Action<string> Recibir) DialogoDatosProveedor(ProConta.Compras.Proveedores.DatosAltaProveedor propuesta, string? motivo,
        string? urlEInforma, Func<ProConta.Compras.Proveedores.DatosAltaProveedor, Task<string?>> guardar, string? textoCuenta, bool flotante)
    {
        var dialogo = new DialogoProConta { Title = "Dar de alta el proveedor", Owner = Dueno(), Width = 600 };
        TextBox Campo(string texto, int max, string ayuda) => new() { Text = texto, MaxLength = max, HorizontalAlignment = HorizontalAlignment.Stretch, ToolTip = ayuda };
        var nif = Campo(propuesta.Nif, 20, "NIF de la factura; un NIF extranjero lleva delante el código del país (FR…, DE…)");
        var razon = Campo(propuesta.RazonSocial, 150, "Tal como figura en la factura o en el registro mercantil");
        var comercial = Campo(propuesta.NombreComercial ?? "", 150, "Opcional");
        var direccion = Campo(propuesta.Direccion ?? "", 255, "Opcional");
        var codigoPostal = Campo(propuesta.CodigoPostal ?? "", 10, "Opcional; en España, con él se distingue Canarias, Ceuta y Melilla (35, 38, 51 y 52) de la Península");
        codigoPostal.HorizontalAlignment = HorizontalAlignment.Left;
        codigoPostal.Width = 110;
        // Zona fiscal obligatoria (terceros/tercero/zona-fiscal), propuesta por el NIF y el código postal mientras no se elija a mano.
        var zonas = ProConta.Nucleo.Identificacion.ZonasFiscales.Todas.ToDictionary(z => z, z => new RadioButton
        {
            Content = ProConta.Nucleo.Identificacion.ZonasFiscales.Texto(z), GroupName = "zonaFiscal", Margin = new Thickness(0, 2, 0, 2),
            ToolTip = z switch
            {
                ProConta.Nucleo.Identificacion.ZonaFiscal.Peninsula => "Proveedor español del territorio del IVA: sus facturas llevan IVA español",
                ProConta.Nucleo.Identificacion.ZonaFiscal.Canarias => "Proveedor de Canarias, Ceuta o Melilla: fuera del territorio del IVA, sus compras son importaciones",
                ProConta.Nucleo.Identificacion.ZonaFiscal.UnionEuropea => "Proveedor de otro país de la Unión Europea: operaciones intracomunitarias",
                _ => "Proveedor de fuera de la Unión Europea: importaciones y servicios del extranjero",
            },
        });
        var motivoZona = new TextBlock { FontSize = 12, Foreground = System.Windows.Media.Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        var zonaManual = propuesta.ZonaFiscal is not null;
        var proponiendo = false;
        void ProponerZona()
        {
            if (zonaManual) return;
            var p = ProConta.Compras.Proveedores.DatosAltaProveedor.Proponer(nif.Text, codigoPostal.Text);
            proponiendo = true;
            foreach (var (z, b) in zonas) b.IsChecked = p is not null && p.Zona == z;
            proponiendo = false;
            motivoZona.Text = p is null ? "No la puedo deducir del NIF: elígela." : $"Propuesta: {p.Motivo}.";
        }
        foreach (var (z, b) in zonas)
            b.Checked += (_, _) =>
            {
                if (proponiendo) return;
                zonaManual = true;
                motivoZona.Text = "Elegida a mano.";
            };
        if (propuesta.ZonaFiscal is { } elegida) { zonas[elegida].IsChecked = true; motivoZona.Text = "Elegida a mano."; }
        else ProponerZona();
        nif.TextChanged += (_, _) => ProponerZona();
        codigoPostal.TextChanged += (_, _) => ProponerZona();
        var telefono = Campo(propuesta.Telefono ?? "", 30, "Opcional");
        var email = Campo(propuesta.Email ?? "", 254, "Opcional");
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = (motivo is null ? "" : motivo + " ") + (textoCuenta ?? "Se crea como acreedor, con la siguiente subcuenta libre de la 410; la primera vez que exportes una factura suya podrás cambiarlo a proveedor (400)."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        void Fila(string etiqueta, UIElement campo)
        {
            panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 8, 0, 4) });
            panel.Children.Add(campo);
        }
        Fila("NIF *", nif);
        if (urlEInforma is not null)
        {
            var fila = new DockPanel();
            var buscar = new Button { Content = "Buscar en eInforma", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Abre en el navegador la búsqueda del NIF en eInforma para copiar la razón social" };
            buscar.Click += (_, _) => Abrir(urlEInforma);
            // Solo cuando falta la razón social: si la trae la factura o se escribe, sobra.
            void Mostrar() => buscar.Visibility = string.IsNullOrWhiteSpace(razon.Text) ? Visibility.Visible : Visibility.Collapsed;
            razon.TextChanged += (_, _) => Mostrar();
            Mostrar();
            DockPanel.SetDock(buscar, Dock.Right);
            fila.Children.Add(buscar);
            fila.Children.Add(razon);
            Fila("Razón social *", fila);
        }
        else Fila("Razón social *", razon);
        Fila("Nombre comercial", comercial);
        Fila("Dirección", direccion);
        Fila("Código postal", codigoPostal);
        var panelZona = new StackPanel();
        foreach (var b in zonas.Values) panelZona.Children.Add(b);
        panelZona.Children.Add(motivoZona);
        Fila("Zona fiscal *", panelZona);
        Fila("Teléfono", telefono);
        Fila("Email", email);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Dar de alta", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Crea el proveedor y su cuenta" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No crea nada" };
        void Error(string mensaje) { error.Text = mensaje; error.Visibility = Visibility.Visible; }
        aceptar.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nif.Text)) { Error("Escribe el NIF."); nif.Focus(); return; }
            if (string.IsNullOrWhiteSpace(razon.Text)) { Error("Escribe la razón social."); razon.Focus(); return; }
            var zona = zonas.Where(z => z.Value.IsChecked == true).Select(z => (ProConta.Nucleo.Identificacion.ZonaFiscal?)z.Key).FirstOrDefault();
            if (zona is null) { Error("Elige la zona fiscal del proveedor: decide qué tipos de factura se le ofrecen."); zonas.Values.First().Focus(); return; }
            aceptar.IsEnabled = false;
            try
            {
                var fallo = await guardar(new ProConta.Compras.Proveedores.DatosAltaProveedor(nif.Text.Trim(), razon.Text.Trim(), comercial.Text, direccion.Text, telefono.Text, email.Text,
                    codigoPostal.Text, zona));
                if (fallo is null) dialogo.Terminar(true);
                else Error(fallo);
            }
            finally
            {
                aceptar.IsEnabled = true;
            }
        };
        cancelar.Click += (_, _) => dialogo.Terminar(false);
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => (string.IsNullOrWhiteSpace(razon.Text) ? razon : (UIElement)aceptar).Focus();
        // Flotante: lo seleccionado en el PDF o en su ruta va al último campo de texto con el cursor (compras/pantallas 2026-12-23 08:15).
        var destino = razon;
        foreach (var campo in new[] { nif, razon, comercial, direccion, codigoPostal, telefono, email })
        {
            campo.GotKeyboardFocus += (_, _) => destino = campo;
            if (flotante) campo.ToolTip = $"{campo.ToolTip}. Con el cursor aquí, lo que selecciones en el PDF o en su ruta se escribe en este campo";
        }
        void Recibir(string t)
        {
            var valor = ReferenceEquals(destino, nif) ? new string(t.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant() : t.Trim();
            if (valor.Length > destino.MaxLength && destino.MaxLength > 0) valor = valor[..destino.MaxLength];
            destino.Text = valor;
            destino.Focus();
            destino.CaretIndex = destino.Text.Length;
        }
        return (dialogo, Recibir);
    }

    public string? PedirMotivoAjuste(string explicacion)
    {
        var dialogo = new DialogoProConta { Title = "El asiento no cuadra", Owner = ventana(), Width = 560 };
        var motivo = new TextBox { MaxLength = 200, HorizontalAlignment = HorizontalAlignment.Stretch, ToolTip = "Va en el concepto del apunte de ajuste y queda en el registro del asiento" };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(new TextBlock
        {
            Text = "Corrige las cuotas en la ficha o, si la factura es así, exporta con un ajuste manual a la cuenta de redondeo escribiendo el motivo.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Motivo del ajuste *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(motivo);
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Exportar con el ajuste", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No exporta; puedes corregir la ficha" };
        aceptar.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(motivo.Text)) { error.Text = "Escribe el motivo."; error.Visibility = Visibility.Visible; motivo.Focus(); return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => motivo.Focus();
        return dialogo.ShowDialog() == true ? motivo.Text.Trim() : null;
    }

    public (bool TodoElEmisor, string Motivo)? PedirNoNecesitaFactura(int lineas, string? emisor, IReadOnlyList<string> motivos, string motivoPropuesto)
    {
        var dialogo = new DialogoProConta { Title = "No necesita factura", Owner = ventana(), Width = 560 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Lo que marques deja de contar como pendiente de reclamar y pasa a «No necesita factura», con tu nombre y la hora. «Volver a esperar factura» lo deshace.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "¿Para qué vale?", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        var solo = new RadioButton { Content = lineas == 1 ? "Solo esta línea" : $"Solo estas {lineas} líneas", IsChecked = true, Margin = new Thickness(0, 2, 0, 2),
            ToolTip = "Marca solo las líneas seleccionadas; los movimientos futuros del mismo emisor se seguirán clasificando por sus pistas" };
        var todo = new RadioButton { Content = emisor is null ? "Todo lo de este emisor" : $"Todo lo de este emisor ({emisor})", IsEnabled = emisor is not null, Margin = new Thickness(0, 2, 0, 2),
            ToolTip = emisor is null
                ? "Solo se puede con una línea, o con varias del mismo emisor, que tenga NIF de acreedor o un nombre reconocible en el texto"
                : "Guarda una regla: este emisor no necesita factura, ahora y en los movimientos que lleguen. Se revisa o quita en «Reglas aprendidas…»" };
        ToolTipService.SetShowOnDisabled(todo, true);
        panel.Children.Add(solo);
        panel.Children.Add(todo);
        panel.Children.Add(new TextBlock { Text = "Motivo", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 12, 0, 4) });
        var motivo = new ComboBox { ItemsSource = motivos, SelectedItem = motivos.Contains(motivoPropuesto) ? motivoPropuesto : motivos[^1], Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Por qué no lleva factura: queda guardado con la marca o la regla" };
        AutomationProperties.SetName(motivo, "Motivo");
        panel.Children.Add(motivo);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Guardar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Guarda la marca o la regla" };
        dialogo.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) => dialogo.DialogResult = true;
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => motivo.Focus();
        return dialogo.ShowDialog() == true ? (todo.IsChecked == true, motivo.SelectedItem as string ?? motivos[^1]) : null;
    }

    public void MostrarReglasEmisores(IReadOnlyList<ProConta.Norma43.FacturasPendientes.ReglaEmisorSinFactura> reglas,
        Func<ProConta.Norma43.FacturasPendientes.ReglaEmisorSinFactura, Task<string?>> quitar)
    {
        var dialogo = new DialogoProConta { Title = "Reglas aprendidas", Owner = ventana(), Width = 760 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Emisores que guardaste con «No necesita factura… › Todo lo de este emisor». Sus cargos salen como «No necesita factura»; al quitar una regla vuelven a clasificarse por sus pistas.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var lista = new StackPanel();
        if (reglas.Count == 0)
            lista.Children.Add(new TextBlock { Text = "Todavía no hay reglas: se crean desde el menú contextual con «No necesita factura…».", Style = (Style)dialogo.FindResource("Texto.Apagado") });
        foreach (var regla in reglas)
        {
            var fila = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var boton = new Button { Content = "Quitar", Margin = new Thickness(12, 0, 0, 0), ToolTip = "Quita la regla: los cargos de este emisor vuelven a clasificarse por sus pistas" };
            DockPanel.SetDock(boton, Dock.Right);
            fila.Children.Add(boton);
            fila.Children.Add(new TextBlock
            {
                Text = $"{regla.Descripcion} → {regla.Motivo} · {regla.Operador} · {regla.FechaHora:dd/MM/yyyy HH:mm}",
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            });
            boton.Click += async (_, _) =>
            {
                boton.IsEnabled = false;
                var fallo = await quitar(regla);
                if (fallo is null) lista.Children.Remove(fila);
                else { error.Text = fallo; error.Visibility = Visibility.Visible; boton.IsEnabled = true; }
            };
            lista.Children.Add(fila);
        }
        panel.Children.Add(new ScrollViewer { Content = lista, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        panel.Children.Add(error);
        dialogo.Content = panel;
        var cerrar = new Button { Content = "Cerrar", Style = (Style)dialogo.FindResource("Boton.Primario"), IsDefault = true, IsCancel = true, ToolTip = "Cierra la lista" };
        cerrar.Click += (_, _) => dialogo.DialogResult = true;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cerrar } };
        dialogo.ShowDialog();
    }

    public (string Motivo, bool ExcluirRemitentes)? PedirDescarteCorreo(int pdf, string? remitente, IReadOnlyList<string> motivos)
    {
        var dialogo = new DialogoProConta { Title = pdf == 1 ? "Descartar el PDF" : $"Descartar {pdf} PDF", Owner = ventana(), Width = 560 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Los PDF descartados no se vuelven a proponer (se reconocen por su huella aunque lleguen en otro correo). Siguen en la vista «Descartadas», con el motivo, y «Volver a mostrar» lo deshace.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Motivo", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        var opciones = new List<RadioButton>();
        foreach (var m in motivos)
        {
            var r = new RadioButton { Content = m, GroupName = "motivo", Margin = new Thickness(0, 2, 0, 2), IsChecked = opciones.Count == 0 };
            opciones.Add(r);
            panel.Children.Add(r);
        }
        var otro = new TextBox { Margin = new Thickness(20, 4, 0, 0), IsEnabled = false, ToolTip = "Escribe por qué se descarta: queda guardado con el descarte" };
        AutomationProperties.SetName(otro, "Otro motivo");
        panel.Children.Add(otro);
        opciones[^1].Checked += (_, _) => { otro.IsEnabled = true; otro.Focus(); };
        opciones[^1].Unchecked += (_, _) => otro.IsEnabled = false;
        var excluir = new CheckBox
        {
            Content = remitente is null ? "No proponer más PDF de estos remitentes" : $"No proponer más PDF de {remitente}",
            Margin = new Thickness(0, 14, 0, 0),
            ToolTip = "Los correos de ese remitente no se miran en los próximos barridos. Se quita en Parámetros y tablas › Integraciones › Eudora QuickMail"
        };
        panel.Children.Add(excluir);
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        panel.Children.Add(error);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Descartar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Guarda el descarte con tu nombre y la hora" };
        dialogo.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) =>
        {
            if (opciones[^1].IsChecked == true && string.IsNullOrWhiteSpace(otro.Text))
            {
                error.Text = "Escribe el motivo: con «Otro motivo» es obligatorio.";
                error.Visibility = Visibility.Visible;
                otro.Focus();
                return;
            }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        if (dialogo.ShowDialog() != true) return null;
        var elegido = opciones.FindIndex(o => o.IsChecked == true);
        var motivo = elegido == opciones.Count - 1 ? otro.Text.Trim() : motivos[Math.Max(0, elegido)];
        return (motivo, excluir.IsChecked == true);
    }

    public void MostrarCorreo(ProConta.Compras.Integraciones.CorreoCompleto correo, string cuenta)
    {
        var dialogo = new DialogoProConta { Title = "Correo", Owner = ventana(), Width = 760 };
        var panel = new StackPanel();
        var cabecera = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        cabecera.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cabecera.ColumnDefinitions.Add(new ColumnDefinition());
        var filas = new List<(string, string?)> { ("De", correo.De), ("Para", correo.Para), ("Cc", correo.Cc), ("Asunto", correo.Asunto),
            ("Fecha", correo.Fecha?.LocalDateTime.ToString("dd/MM/yyyy HH:mm")), ("Cuenta", cuenta),
            ("Adjuntos", correo.Adjuntos.Count > 0 ? string.Join(" · ", correo.Adjuntos) : null) };
        foreach (var (etiqueta, valor) in filas.Where(f => !string.IsNullOrWhiteSpace(f.Item2)))
        {
            cabecera.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var e = new TextBlock { Text = etiqueta, Style = (Style)dialogo.FindResource("Texto.Apagado"), Margin = new Thickness(0, 1, 12, 1) };
            var v = new TextBox { Text = valor, IsReadOnly = true, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(e, cabecera.RowDefinitions.Count - 1);
            Grid.SetRow(v, cabecera.RowDefinitions.Count - 1);
            Grid.SetColumn(v, 1);
            cabecera.Children.Add(e);
            cabecera.Children.Add(v);
        }
        panel.Children.Add(cabecera);
        var cuerpo = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(correo.Cuerpo) ? "(El correo no tiene texto.)" : correo.Cuerpo,
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, Height = 380,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            ToolTip = "Texto del correo tal como lo da QuickMail (solo lectura)"
        };
        AutomationProperties.SetName(cuerpo, "Texto del correo");
        panel.Children.Add(cuerpo);
        if (correo.CuerpoTruncado)
            panel.Children.Add(new TextBlock { Text = "QuickMail ha recortado el texto: el correo completo está en QuickMail.", Style = (Style)dialogo.FindResource("Texto.Apagado"), Margin = new Thickness(0, 6, 0, 0) });
        dialogo.Content = panel;
        var cerrar = new Button { Content = "Cerrar", Style = (Style)dialogo.FindResource("Boton.Primario"), IsDefault = true, IsCancel = true, ToolTip = "Cierra el correo" };
        cerrar.Click += (_, _) => dialogo.DialogResult = true;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cerrar } };
        dialogo.ShowDialog();
    }

    // ---------- asistente de «¿Es activo?» (activos/alta-desde-compra 2026-12-09) ----------

    public bool AsistenteActivo(AsistenteActivoCompraVM a)
    {
        var dialogo = new DialogoProConta { Title = "Asistente del activo · " + a.RotuloFactura, Owner = ventana(), Width = 620, DataContext = a };
        var visible = new BooleanToVisibilityConverter();
        FrameworkElement Ver(FrameworkElement e, string propiedad)
        {
            e.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(propiedad) { Converter = visible });
            return e;
        }
        T Enlazar<T>(T e, DependencyProperty dp, string propiedad) where T : FrameworkElement
        {
            e.SetBinding(dp, new System.Windows.Data.Binding(propiedad) { Mode = System.Windows.Data.BindingMode.TwoWay, UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged });
            return e;
        }
        TextBlock Etiqueta(string texto) => new() { Text = texto, Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 10, 0, 4) };
        TextBlock Nota(string texto) => new() { Text = texto, TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.DimGray, Margin = new Thickness(22, 0, 0, 6) };

        var titulo = Enlazar(new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty, nameof(a.TituloPaso));

        // Paso 1: qué es.
        var paso1 = new StackPanel();
        paso1.Children.Add(new TextBlock { Text = "Un activo es un bien que la empresa usa más de un año en su actividad (un ordenador, una mesa, una máquina): no va al gasto de golpe, se amortiza.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        paso1.Children.Add(Enlazar(new RadioButton { Content = "Un activo nuevo", GroupName = "quees", ToolTip = "Se da de alta el activo con su plan de amortización y sus subcuentas" }, ToggleButton_IsChecked, nameof(a.EsNuevo)));
        paso1.Children.Add(Nota("Lo compras ahora y no lo tenías: se da de alta con su plan y sus subcuentas."));
        paso1.Children.Add(Enlazar(new RadioButton { Content = "Una mejora de un activo que ya tengo", GroupName = "quees", ToolTip = "La factura va a la subcuenta de valor de ese activo" }, ToggleButton_IsChecked, nameof(a.EsMejora)));
        paso1.Children.Add(Nota("Amplía o mejora uno que ya está dado de alta (más memoria para un servidor, una reforma): suma a su valor."));
        paso1.Children.Add(Enlazar(new RadioButton { Content = "No es un activo", GroupName = "quees", ToolTip = "Se desmarca «¿Es activo?» y la factura se queda en su cuenta de gasto" }, ToggleButton_IsChecked, nameof(a.EsNoActivo)));
        paso1.Children.Add(Nota("Se gasta en el año, es una reparación o vale poco: va al gasto."));
        Ver(paso1, nameof(a.EsPaso1));

        // Paso 2 (activo nuevo): los datos.
        var nuevo = new StackPanel();
        nuevo.Children.Add(Etiqueta("Tipo de activo"));
        var tipos = new ComboBox { ItemsSource = a.Tipos, DisplayMemberPath = "Nombre", ToolTip = "De él salen las subcuentas (por ejemplo 217 equipos informáticos, 216 mobiliario) y el % de amortización habitual" };
        nuevo.Children.Add(Enlazar(tipos, System.Windows.Controls.Primitives.Selector.SelectedItemProperty, nameof(a.Tipo)));
        var fila = new Grid();
        fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        fila.ColumnDefinitions.Add(new ColumnDefinition());
        var colCodigo = new StackPanel();
        colCodigo.Children.Add(Etiqueta("Código"));
        colCodigo.Children.Add(Enlazar(new TextBox { ToolTip = "Código corto y único en la empresa (por ejemplo «PortatilJuan»): sirve para buscarlo" }, TextBox.TextProperty, nameof(a.Codigo)));
        var colNombre = new StackPanel();
        colNombre.Children.Add(Etiqueta("Nombre"));
        colNombre.Children.Add(Enlazar(new TextBox { ToolTip = "Nombre del activo: va en el nombre de sus subcuentas y en la amortización" }, TextBox.TextProperty, nameof(a.Nombre)));
        Grid.SetColumn(colNombre, 2);
        fila.Children.Add(colCodigo);
        fila.Children.Add(colNombre);
        nuevo.Children.Add(fila);
        var fila2 = new Grid();
        for (var i = 0; i < 5; i++) fila2.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(12) : new GridLength(1, GridUnitType.Star) });
        void Columna(int col, string etiqueta, string propiedad, string ayuda)
        {
            var c = new StackPanel();
            c.Children.Add(Etiqueta(etiqueta));
            c.Children.Add(Enlazar(new TextBox { ToolTip = ayuda }, TextBox.TextProperty, propiedad));
            Grid.SetColumn(c, col);
            fila2.Children.Add(c);
        }
        Columna(0, "Fecha de compra", nameof(a.FechaCompra), "La de la factura (día/mes/año): desde ella se amortiza");
        Columna(2, "Coste", nameof(a.Coste), "La base de la factura: el precio sin el IVA deducible");
        Columna(4, "% anual", nameof(a.PorcentajeAnual), "Amortización lineal al año: 25 % equipos informáticos, 10 % mobiliario (tabla simplificada)");
        nuevo.Children.Add(fila2);
        nuevo.Children.Add(Enlazar(new TextBlock { Foreground = System.Windows.Media.Brushes.DimGray, Margin = new Thickness(0, 4, 0, 0) }, TextBlock.TextProperty, nameof(a.Vida)));
        nuevo.Children.Add(Etiqueta("Centro de coste"));
        nuevo.Children.Add(Enlazar(new ComboBox { ItemsSource = a.Centros, DisplayMemberPath = "Texto", ToolTip = "En él se apuntan la amortización y los gastos del activo" },
            System.Windows.Controls.Primitives.Selector.SelectedItemProperty, nameof(a.Centro)));
        nuevo.Children.Add(Etiqueta("Subcuentas"));
        nuevo.Children.Add(Enlazar(new RadioButton { Content = "Comunes del tipo (2170000, 2817000, 6817000…)", GroupName = "subcuentas",
            ToolTip = "Lo habitual en lo pequeño: todos los activos del tipo comparten subcuentas de valor, amortización acumulada y gasto" }, ToggleButton_IsChecked, nameof(a.SubcuentasComunes)));
        nuevo.Children.Add(Enlazar(new RadioButton { Content = "Propias del activo (2170001, 2817001, 6817001…)", GroupName = "subcuentas", Margin = new Thickness(0, 4, 0, 0),
            ToolTip = "Cada activo con sus subcuentas: su saldo se ve aparte en el Mayor" }, ToggleButton_IsChecked, nameof(a.SubcuentasPropias)));
        Ver(nuevo, nameof(a.EsPaso2Nuevo));

        // Paso 2 (mejora): el activo.
        var mejora = new StackPanel();
        mejora.Children.Add(Etiqueta("Activo que mejora"));
        mejora.Children.Add(Enlazar(new ComboBox { ItemsSource = a.Activos, DisplayMemberPath = "Texto", ToolTip = "La factura irá a la subcuenta de valor de este activo" },
            System.Windows.Controls.Primitives.Selector.SelectedItemProperty, nameof(a.ActivoMejora)));
        Ver(mejora, nameof(a.EsPaso2Mejora));

        // Paso 3: revisión.
        var paso3 = new StackPanel();
        paso3.Children.Add(Enlazar(new TextBlock { TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty, nameof(a.Resumen)));
        Ver(paso3, nameof(a.EsPaso3));

        var error = Ver(Enlazar(new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) },
            TextBlock.TextProperty, nameof(a.Error)), nameof(a.HayError));

        var panel = new StackPanel { MinHeight = 300 };
        foreach (var e in new UIElement[] { titulo, paso1, nuevo, mejora, paso3, error }) panel.Children.Add(e);
        dialogo.Content = panel;

        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra el asistente sin crear nada: la casilla sigue marcada y la factura no se puede exportar hasta terminarlo" };
        var anterior = new Button { Content = "Anterior", Margin = new Thickness(8, 0, 0, 0), Command = a.AnteriorCommand, ToolTip = "Vuelve al paso anterior" };
        var siguiente = new Button { Content = "Siguiente", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), Command = a.SiguienteCommand, IsDefault = true,
            ToolTip = "Comprueba los datos de este paso y pasa al siguiente" };
        Ver(siguiente, nameof(a.EsPaso1));
        var siguiente2 = new Button { Content = "Siguiente", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), Command = a.SiguienteCommand,
            ToolTip = "Comprueba los datos de este paso y pasa a la revisión" };
        Ver(siguiente2, nameof(a.EsPaso2));
        var final = new Button { Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Hace lo que dice la revisión y cierra el asistente" };
        Enlazar(final, ContentControl.ContentProperty, nameof(a.TextoBotonFinal));
        Ver(final, nameof(a.EsPaso3));
        final.Click += async (_, _) =>
        {
            final.IsEnabled = false;
            try { if (await a.TerminarAsync()) dialogo.DialogResult = true; }
            finally { final.IsEnabled = true; }
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, anterior, siguiente, siguiente2, final } };
        return dialogo.ShowDialog() == true;
    }

    private static readonly DependencyProperty ToggleButton_IsChecked = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty;
}
