using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.Conceptos;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.Programadas;
using ProConta.Facturacion.UI.VistaModelos;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Roles;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>Diálogos de facturación con <see cref="DialogoProConta"/>: elegir cliente, elegir concepto y asignar cuenta.</summary>
public sealed partial class DialogosFacturacion(ApoyoEditorFacturas apoyo, ProConta.Contabilidad.Cuentas.ICatalogoCuentas cuentas,
    ProConta.Contabilidad.CentrosCoste.ICatalogoCentrosCoste centros, Func<Window?> propietario, ISelectorTerceros terceros) : IDialogosFacturacion
{
    private Window? Propietario => propietario() ?? Application.Current?.MainWindow;

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(Propietario, titulo, mensaje, detalles, opciones);

    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(Propietario, titulo, errores, explicacion, opciones);

    public void AbrirArchivo(string ruta)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException)
        {
            MostrarErrores("No he podido abrir el PDF", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Facturas.PdfNoAbierto",
                $"El PDF está guardado en {ruta}, pero Windows no lo ha podido abrir.",
                "No hay ningún programa para abrir PDF en este equipo, o el fichero se ha movido o está bloqueado.",
                "Ábrelo desde esa carpeta; si Windows no sabe con qué abrirlo, instala un visor de PDF.", ruta)]);
        }
    }

    public TerceroEncontrado? ElegirTercero(PeticionTercero peticion) => terceros.Elegir(peticion);

    public async Task<ClienteElegible?> ElegirClienteAsync()
    {
        var elegido = terceros.Elegir(PeticionTercero.DeRol("Buscar cliente", RolBusqueda.Cliente) with
        {
            Nombre = ("cliente", "clientes"), SiNoEsta = "Si es nuevo, dalo de alta en Datos maestros › Terceros con el rol Cliente.",
        });
        return elegido?.IdDelRol(RolBusqueda.Cliente) is int id ? await apoyo.ClienteAsync(id) : null;
    }

    public EleccionConcepto? ElegirConcepto(IReadOnlyList<Concepto> conceptos)
    {
        if (conceptos.Count == 0)
        {
            Preguntar("Sin conceptos", "La sociedad no tiene conceptos activos, así que añado una línea vacía para que escribas su nombre, precio y cuenta. Puedes crear conceptos en Parámetros y tablas › Conceptos.",
                null, new OpcionMensaje("Entendido", "Añade la línea vacía", Principal: true, Cancelar: true));
            return new EleccionConcepto(null);
        }
        var dialogo = new DialogoProConta { Title = "Añadir línea", Owner = Propietario, Width = 1000, Height = 680, SizeToContent = SizeToContent.Manual };
        var filtro = new TextBox { ToolTip = "Filtra por nombre, descripción o cuenta" };
        var lista = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch, ItemsSource = conceptos };
        lista.ItemTemplate = PlantillaCodigo.Crear(o =>
        {
            var c = (Concepto)o!;
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            var n = new StackPanel();
            n.Children.Add(new TextBlock { Text = c.Nombre, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrWhiteSpace(c.Descripcion)) n.Children.Add(new TextBlock { Text = c.Descripcion, Foreground = (Brush)dialogo.FindResource("Pincel.Apagado"), TextTrimming = TextTrimming.CharacterEllipsis });
            var cuenta = new TextBlock { Text = c.CuentaVenta ?? "Sin cuenta", FontFamily = (FontFamily)dialogo.FindResource("Fuente.Mono"), ToolTip = c.NombreCuentaVenta };
            var precio = new TextBlock { Text = $"{Formatos.Importe(c.PrecioUnitario)} · IVA {(c.TipoIva is decimal t ? t.ToString("0.##", Formatos.Cultura) + " %" : "—")}", HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(cuenta, 1);
            Grid.SetColumn(precio, 2);
            g.Children.Add(n);
            g.Children.Add(cuenta);
            g.Children.Add(precio);
            return g;
        });
        filtro.TextChanged += (_, _) =>
        {
            var t = filtro.Text.Trim();
            lista.ItemsSource = t.Length == 0 ? conceptos : conceptos.Where(c => new[] { c.Nombre, c.Descripcion, c.CuentaVenta }
                .Any(x => x?.Contains(t, StringComparison.CurrentCultureIgnoreCase) == true)).ToList();
            if (lista.Items.Count > 0) lista.SelectedIndex = 0;
        };
        var cuerpo = new DockPanel();
        var explicacion = new TextBlock
        {
            Text = "Conceptos activos de la sociedad. Elegir uno copia su nombre, descripción, precio, IVA y cuenta en la línea; cambiar después el concepto no toca esta línea.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        };
        DockPanel.SetDock(explicacion, Dock.Top);
        DockPanel.SetDock(filtro, Dock.Top);
        cuerpo.Children.Add(explicacion);
        cuerpo.Children.Add(filtro);
        lista.Margin = new Thickness(0, 8, 0, 0);
        cuerpo.Children.Add(lista);
        dialogo.Content = cuerpo;

        EleccionConcepto? elegido = null;
        var libre = new Button { Content = "Línea sin concepto", Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Añade una línea vacía para escribir a mano su nombre, precio, IVA y cuenta, sin partir de un concepto del catálogo" };
        libre.Click += (_, _) => { elegido = new EleccionConcepto(null); dialogo.DialogResult = true; };
        var elegir = new Button { Content = "Añadir", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Añade una línea con el concepto seleccionado" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No añade ninguna línea" };
        void Aceptar() { if (lista.SelectedItem is Concepto c) { elegido = new EleccionConcepto(c); dialogo.DialogResult = true; } }
        elegir.Click += (_, _) => Aceptar();
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        lista.MouseDoubleClick += (_, _) => Aceptar();
        lista.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Aceptar(); e.Handled = true; } };
        filtro.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Aceptar(); e.Handled = true; } else if (e.Key == Key.Down) { lista.Focus(); e.Handled = true; } };
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, libre, elegir } };
        dialogo.Loaded += (_, _) => { lista.SelectedIndex = 0; filtro.Focus(); };
        return dialogo.ShowDialog() == true ? elegido : null;
    }

    /// <summary>
    /// El buscador común de subcuentas para la cuenta de una línea (facturacion/pantallas 2026-11-15 14:05): limitado al
    /// grupo 7, con la casilla para quitar el filtro; en un suplido, sin filtro.
    /// </summary>
    public (string Codigo, string Nombre)? ElegirCuentaLinea(ProConta.Nucleo.Contexto.ContextoSociedadEjercicio trabajo, string? texto, bool suplido)
    {
        var vm = new ProConta.Contabilidad.UI.BuscadorCuentasVM(cuentas, trabajo, suplido ? [] : ["7"], texto, centros);
        return ProConta.Contabilidad.UI.DialogoCuentas.Elegir(Propietario, vm, suplido ? "Cuenta de suplidos de la línea" : "Cuenta de ingreso de la línea") is { } c
            ? (c.Codigo, c.Nombre) : null;
    }

    public string? PedirCuenta(ClaseCuentaRol clase, string nombreCliente, string propuesta, string razonSocial)
    {
        var retencion = clase == ClaseCuentaRol.Retencion;
        var dialogo = new DialogoProConta { Title = $"{(retencion ? "Cuenta de retención" : "Cuenta del cliente")} de {nombreCliente}", Owner = Propietario, Width = 620 };
        var codigo = new TextBox { Text = propuesta, Width = 180, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)dialogo.FindResource("Campo.Mono"),
            ToolTip = "Escribe una cuenta existente o una nueva; si no existe en el ejercicio, se crea" };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"Se guarda en el rol Cliente para {razonSocial} y vale en todos sus ejercicios. Si la cuenta no existe en este ejercicio, la creo con el nombre «{(retencion ? "Retención IRPF " : "")}{nombreCliente}».",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(new TextBlock { Text = "Cuenta", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(codigo);
        dialogo.Content = panel;
        var aceptar = new Button { Content = "Asignar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Asigna la cuenta (y la crea si hace falta)" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) => { if (codigo.Text.Trim().Length == 0) { codigo.Focus(); return; } dialogo.DialogResult = true; };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => { codigo.Focus(); codigo.SelectAll(); };
        return dialogo.ShowDialog() == true ? codigo.Text.Trim() : null;
    }

    public (string Motivo, string Tipo)? PedirMotivoRectificacion(string numero, string explicacion, IReadOnlyList<(string Codigo, string Texto)> tipos, bool validar = false)
    {
        var dialogo = new DialogoProConta { Title = $"Rectificar {numero}", Owner = Propietario, Width = 620 };
        var motivo = new TextBox { Style = (Style)dialogo.FindResource("Campo.Multilinea"), MinHeight = 64, MaxLength = ReglasFactura.LongitudMotivo,
            ToolTip = "Por qué se anula la factura original. Queda en la rectificativa y en el historial de las dos facturas." };
        var aviso = new TextBlock { Text = "Escribe el motivo para crear la rectificativa.", Foreground = (Brush)dialogo.FindResource("Pincel.RojoError"),
            Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        var tipo = new ComboBox { Width = 460, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = tipos.Select(t => t.Texto).ToList(), SelectedIndex = 0,
            IsEnabled = tipos.Count > 1, Margin = new Thickness(0, 0, 0, 12),
            ToolTip = "Tipo de rectificativa que se comunica a la AEAT: R1 a R3 según el artículo 80 de la Ley del IVA; R4 para el resto de causas. La de una factura simplificada es siempre R5." };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Tipo de rectificativa", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(tipo);
        panel.Children.Add(new TextBlock { Text = "Motivo de la rectificación", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(motivo);
        panel.Children.Add(aviso);
        dialogo.Content = panel;
        var aceptar = new Button { Content = validar ? "Rectificar" : "Crear rectificativa", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0),
            ToolTip = validar ? "Crea la rectificativa y la valida ahora, con su número y su asiento" : "Crea el borrador rectificativo y lo abre" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = validar ? "No cambia nada, tampoco en las demás facturas" : "No crea la rectificativa" };
        aceptar.Click += (_, _) =>
        {
            if (motivo.Text.Trim().Length == 0) { aviso.Visibility = Visibility.Visible; motivo.Focus(); return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        dialogo.Loaded += (_, _) => motivo.Focus();
        return dialogo.ShowDialog() == true ? (motivo.Text.Trim(), tipos[Math.Max(0, tipo.SelectedIndex)].Codigo) : null;
    }

    public bool ConfirmarFacturacionVentas(string titulo, IReadOnlyList<ProConta.Facturacion.Ventas.GrupoVentas> grupos)
    {
        var dialogo = new DialogoProConta { Title = titulo, Owner = Propietario, Width = 1040, Height = 660, SizeToContent = SizeToContent.Manual };
        var apagado = (Brush)dialogo.FindResource("Pincel.Apagado");
        var rojo = (Brush)dialogo.FindResource("Pincel.RojoError");
        var buenos = grupos.Where(g => g.Facturable).ToList();
        var malos = grupos.Count - buenos.Count;
        var validadas = buenos.Count(g => g.Validar);
        var estado = new TextBlock
        {
            Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap,
            Text = $"Se {(buenos.Count == 1 ? "creará" : "crearán")} {Formatos.Plural(buenos.Count, "factura", "facturas")} con {Formatos.Plural(buenos.Sum(g => g.Ventas.Count), "venta", "ventas")} ({Formatos.Importe(buenos.Sum(g => g.Total))}), con fecha de hoy, según las reglas de venta: " +
                   (validadas == buenos.Count ? "numeradas, validadas y contabilizadas." : validadas == 0 ? "como borradores, para validarlas desde Facturas." : $"{validadas} validadas y contabilizadas y {buenos.Count - validadas} como borrador.") +
                   (malos > 0 ? $" {Formatos.Plural(malos, "venta no se puede facturar todavía y se queda pendiente", "ventas no se pueden facturar todavía y se quedan pendientes")} (en rojo, el motivo)." : "")
        };
        var lista = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch, ItemsSource = grupos };
        lista.ItemTemplate = PlantillaCodigo.Crear(o =>
        {
            var g = (ProConta.Facturacion.Ventas.GrupoVentas)o!;
            var fila = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            foreach (var ancho in new[] { double.NaN, 110d, 140d })
                fila.ColumnDefinitions.Add(new ColumnDefinition { Width = double.IsNaN(ancho) ? new GridLength(1, GridUnitType.Star) : new GridLength(ancho) });
            var texto = new StackPanel();
            texto.Children.Add(new TextBlock { Text = $"{g.Descripcion} · {g.Cliente}", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            texto.Children.Add(new TextBlock
            {
                Text = g.Facturable
                    ? Formatos.Plural(g.Ventas.Count, "venta", "ventas") + ": " + string.Join(" · ", g.Ventas.Take(12).Select(v => $"{Formatos.Fecha(v.FechaReferencia)} {Formatos.Importe(v.Importe)}")) + (g.Ventas.Count > 12 ? " …" : "")
                    : $"{g.Ventas[0].Rotulo} del {Formatos.Fecha(g.Ventas[0].FechaReferencia)}: {g.Problema}",
                Foreground = g.Facturable ? apagado : rojo, TextWrapping = TextWrapping.Wrap
            });
            var como = new TextBlock { Text = !g.Facturable ? "" : g.Validar ? "Validada" : "Borrador", Foreground = apagado,
                ToolTip = g.Validar ? "Su regla de venta pide «Facturar y exportar»: se numera, se valida y se contabiliza" : "Su regla de venta pide «Borrador»: queda sin número para revisarla y validarla desde Facturas" };
            var total = new TextBlock { Text = g.Facturable ? Formatos.Importe(g.Total) : "No se factura", HorizontalAlignment = HorizontalAlignment.Right };
            if (!g.Facturable) total.Foreground = apagado;
            Grid.SetColumn(como, 1);
            Grid.SetColumn(total, 2);
            fila.Children.Add(texto);
            fila.Children.Add(como);
            fila.Children.Add(total);
            return fila;
        });
        var cuerpo = new DockPanel();
        DockPanel.SetDock(estado, Dock.Top);
        cuerpo.Children.Add(estado);
        cuerpo.Children.Add(lista);
        dialogo.Content = cuerpo;

        var facturar = new Button { Content = buenos.Count == 0 ? "Facturar" : $"Crear {Formatos.Plural(buenos.Count, "factura", "facturas")}", Style = (Style)dialogo.FindResource("Boton.Primario"),
            Margin = new Thickness(8, 0, 0, 0), IsEnabled = buenos.Count > 0, ToolTip = "Crea las facturas de la lista; lo que está en rojo se queda pendiente" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No crea ninguna factura" };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        facturar.Click += (_, _) => dialogo.DialogResult = true;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, facturar } };
        return dialogo.ShowDialog() == true;
    }

    public (DateTime Desde, DateTime Hasta)? ElegirFechasImportacion(DateTime desde, DateTime hasta)
    {
        var dialogo = new DialogoProConta { Title = "Importar reservas de Avaibook", Owner = Propietario, Width = 620 };
        var cajaDesde = new TextBox { Text = Texto.Fecha(desde), Width = 110, Style = (Style)dialogo.FindResource("Campo"), ToolTip = "Primera fecha de entrada que se importa (día/mes/año)" };
        var cajaHasta = new TextBox { Text = Texto.Fecha(hasta), Width = 110, Style = (Style)dialogo.FindResource("Campo"), ToolTip = "Última fecha de entrada que se importa (día/mes/año)" };
        var aviso = new TextBlock { Foreground = (Brush)dialogo.FindResource("Pincel.RojoError"), Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "Se leen de Avaibook las reservas confirmadas y canceladas con entrada entre las dos fechas. Las nuevas entran como pendientes de facturar; las ya importadas se actualizan si siguen pendientes, " +
                   "y las canceladas se anulan. Una venta ya facturada no se toca: si cambia en Avaibook, queda una incidencia. Repetir la importación no duplica nada.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        fila.Children.Add(new TextBlock { Text = "Entradas del", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        fila.Children.Add(cajaDesde);
        fila.Children.Add(new TextBlock { Text = "al", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
        fila.Children.Add(cajaHasta);
        panel.Children.Add(fila);
        panel.Children.Add(aviso);
        dialogo.Content = panel;
        DateTime? d1 = null, d2 = null;
        var importar = new Button { Content = "Importar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Lee las reservas de Avaibook y las guarda como ventas por facturar" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No importa nada" };
        importar.Click += (_, _) =>
        {
            if (!Texto.LeerFecha(cajaDesde.Text, out d1) || d1 is null || !Texto.LeerFecha(cajaHasta.Text, out d2) || d2 is null)
            {
                aviso.Text = "Escribe las dos fechas como día/mes/año (por ejemplo 1/3/2027).";
                aviso.Visibility = Visibility.Visible;
                return;
            }
            if (d2 < d1)
            {
                aviso.Text = "La segunda fecha es anterior a la primera.";
                aviso.Visibility = Visibility.Visible;
                return;
            }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, importar } };
        dialogo.Loaded += (_, _) => cajaDesde.Focus();
        return dialogo.ShowDialog() == true ? (d1!.Value, d2!.Value) : null;
    }

    public void AbrirWeb(string direccion)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(direccion) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MostrarErrores("No he podido abrir la página", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Web.NoAbierta",
                $"Windows no ha podido abrir {direccion} en el navegador.", "No hay navegador predeterminado o la dirección no es válida.",
                "Copia la dirección con «Copiar» y pégala en el navegador.", direccion)]);
        }
    }

    public DateTime? PedirFechaPresentacion(string titulo, string explicacion, DateTime propuesta, DateTime minimo, DateTime maximo)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Fecha de presentación", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var fecha = new TextBox { Text = Texto.Fecha(propuesta), Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Día en que presentaste el modelo 950 en la web de la Agència Tributària de Catalunya (día/mes/año)" };
        panel.Children.Add(fecha);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        DateTime? leida = null;
        var aceptar = new Button { Content = "Marcar como presentado", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Guarda la fecha y apaga el aviso de Inicio de este semestre" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (Texto.LeerFecha(fecha.Text, out leida) && leida is DateTime x && x.Date >= minimo.Date && x.Date <= maximo.Date) { d.DialogResult = true; return; }
            error.Text = $"Escribe la fecha como día/mes/año (por ejemplo 1/3/2027), entre el {Texto.Fecha(minimo)} y hoy.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { fecha.Focus(); fecha.SelectAll(); };
        return d.ShowDialog() == true ? leida : null;
    }

    /// <summary>
    /// Carpetas donde el navegador deja las descargas: la de Descargas de Windows (aunque se haya movido a otro disco) y la que tenga elegida
    /// Firefox en sus perfiles (browser.download.dir), que puede ser otra. La primera que existe es la que se abre al elegir a mano.
    /// </summary>
    internal static IReadOnlyList<string> CarpetasDescargas()
    {
        var r = new List<string>();
        try
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var ruta) == 0 && Directory.Exists(ruta)) r.Add(ruta);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or System.Runtime.InteropServices.COMException) { }
        var porDefecto = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(porDefecto)) r.Add(porDefecto);
        var perfiles = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox", "Profiles");
        foreach (var carpeta in ProConta.Facturacion.Ventas.FicheroAvaibook.CarpetasFirefox(perfiles)) r.Insert(0, carpeta);
        return r.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out string ruta);

    public ProConta.Facturacion.Ventas.AnalisisFicherosAvaibook? ImportarFicherosAvaibook(string webReservas,
        Func<IReadOnlyList<ProConta.Facturacion.Ventas.FicheroAvaibook>, Task<ProConta.Nucleo.Resultados.Resultado<ProConta.Facturacion.Ventas.AnalisisFicherosAvaibook>>> analizar,
        Func<IReadOnlyList<ProConta.Facturacion.Ventas.FicheroAvaibook>, Task<ProConta.Nucleo.Resultados.Resultado<ProConta.Facturacion.Ventas.AnalisisFicherosAvaibook>>> aplicar) =>
        new DialogoFicherosAvaibook(Propietario, webReservas, CarpetasDescargas, analizar, aplicar, AbrirWeb).Mostrar();

    public decimal? PedirPorcentaje(string titulo, string explicacion, decimal? actual)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        var caja = new TextBox { Text = actual is decimal a ? a.ToString("0.0#", Formatos.Cultura) : "", Width = 90, Style = (Style)d.FindResource("Campo.Numero"),
            ToolTip = "Variación en tanto por cien, con hasta dos decimales: 2,36 sube la renta un 2,36 %; -0,5 la baja" };
        fila.Children.Add(caja);
        fila.Children.Add(new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
        panel.Children.Add(fila);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        decimal? valor = null;
        var aceptar = new Button { Content = "Aplicar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Recalcula la renta nueva con este porcentaje" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (VistaModelos.Texto.LeerNumero(caja.Text, out var v) && v is > -100m and < 100m && Math.Round(v, 2) == v) { valor = v; d.DialogResult = true; return; }
            error.Text = "Escribe un porcentaje entre -99,99 y 99,99 con hasta dos decimales, por ejemplo 2,36.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { caja.Focus(); caja.SelectAll(); };
        return d.ShowDialog() == true ? valor : null;
    }

    public DateTime? PedirProximaEmision(string titulo, string explicacion, DateTime propuesta, Func<DateTime, IReadOnlyList<string>> vistaPrevia)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 640 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Próxima emisión", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var fecha = new TextBox { Text = VistaModelos.Texto.Fecha(propuesta), Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Día en que se emitirá la próxima factura de cada seleccionada (día/mes/año); las siguientes, el mismo día de su mes" };
        panel.Children.Add(fecha);
        panel.Children.Add(new TextBlock { Text = "Cómo quedarán", Style = (Style)d.FindResource("Etiqueta.Campo"), Margin = new Thickness(0, 12, 0, 0) });
        var lista = new ItemsControl { Focusable = false };
        panel.Children.Add(new ScrollViewer { Content = lista, MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        DateTime? leida = null;
        void Previa()
        {
            lista.ItemsSource = VistaModelos.Texto.LeerFecha(fecha.Text, out var f) && f is DateTime x
                ? vistaPrevia(x).Select(t => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) }).ToList()
                : [new TextBlock { Text = "Escribe la fecha como día/mes/año, por ejemplo 1/1/2027." }];
        }
        fecha.TextChanged += (_, _) => { error.Visibility = Visibility.Collapsed; Previa(); };
        Previa();
        var aceptar = new Button { Content = "Cambiar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Guarda la nueva próxima emisión en las que se pueden cambiar; las marcadas con ⚠ se quedan como están" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (VistaModelos.Texto.LeerFecha(fecha.Text, out leida) && leida is not null) { d.DialogResult = true; return; }
            error.Text = "Escribe la fecha como día/mes/año, por ejemplo 1/1/2027.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { fecha.Focus(); fecha.SelectAll(); };
        return d.ShowDialog() == true ? leida?.Date : null;
    }

    public (DateTime Fecha, string? Medio)? PedirAvisoAMano(string titulo, string explicacion, DateTime hoy)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Fecha del aviso", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var fecha = new TextBox { Text = VistaModelos.Texto.Fecha(hoy), Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Día en que avisaste al inquilino (día/mes/año)" };
        panel.Children.Add(fecha);
        panel.Children.Add(new TextBlock { Text = "Cómo (opcional)", Style = (Style)d.FindResource("Etiqueta.Campo"), Margin = new Thickness(0, 10, 0, 0) });
        var medio = new TextBox { Text = "WhatsApp", MaxLength = 60, Width = 300, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Por dónde avisaste: WhatsApp, SMS, carta, en mano… Solo queda en el historial" };
        panel.Children.Add(medio);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        DateTime? leida = null;
        var aceptar = new Button { Content = "Marcar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Deja constancia del aviso en la revisión" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (VistaModelos.Texto.LeerFecha(fecha.Text, out leida) && leida is DateTime x && x.Date <= hoy.Date) { d.DialogResult = true; return; }
            error.Text = "Escribe la fecha del aviso como día/mes/año (por ejemplo 1/3/2027); no puede ser posterior a hoy.";
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { fecha.Focus(); fecha.SelectAll(); };
        return d.ShowDialog() == true ? (leida!.Value, string.IsNullOrWhiteSpace(medio.Text) ? null : medio.Text.Trim()) : null;
    }

    public (decimal Importe, DateTime Fecha)? PedirCobroMetalico(string titulo, string explicacion, decimal? propuesta, DateTime hoy)
    {
        var d = new DialogoProConta { Title = titulo, Owner = Propietario, SizeToContent = SizeToContent.WidthAndHeight };
        var panel = new StackPanel { Width = 480 };
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Importe cobrado, IVA incluido", Style = (Style)d.FindResource("Etiqueta.Campo") });
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        var importe = new TextBox { Text = propuesta is decimal p ? VistaModelos.Texto.Precio(p) : "", Width = 100, Style = (Style)d.FindResource("Campo.Importe"),
            ToolTip = "Lo que te ha pagado el huésped en metálico por la tasa turística, con su IVA; viene escrito lo que calcula el programa" };
        fila.Children.Add(importe);
        fila.Children.Add(new TextBlock { Text = "€", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
        panel.Children.Add(fila);
        panel.Children.Add(new TextBlock { Text = "Día del cobro", Style = (Style)d.FindResource("Etiqueta.Campo"), Margin = new Thickness(0, 10, 0, 0) });
        var fecha = new TextBox { Text = VistaModelos.Texto.Fecha(hoy), Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)d.FindResource("Campo"),
            ToolTip = "Día en que te pagó (día/mes/año); no puede ser posterior a hoy" };
        panel.Children.Add(fecha);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)d.FindResource("Pincel.RojoError") };
        panel.Children.Add(error);
        d.Content = panel;
        decimal leido = 0m;
        DateTime? dia = null;
        var aceptar = new Button { Content = "Marcar como cobrada", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Apunta la tasa como cobrada en metálico, sin factura ni asiento" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin apuntar nada" };
        aceptar.Click += (_, _) =>
        {
            if (!VistaModelos.Texto.LeerNumero(importe.Text, out leido) || leido <= 0m || Math.Round(leido, 2) != leido)
                error.Text = "Escribe lo cobrado como un importe mayor que cero, por ejemplo 46,20.";
            else if (!VistaModelos.Texto.LeerFecha(fecha.Text, out dia) || dia is not DateTime x || x.Date > hoy.Date)
                error.Text = "Escribe el día del cobro como día/mes/año (por ejemplo 26/12/2026); no puede ser posterior a hoy.";
            else { d.DialogResult = true; return; }
            error.Visibility = Visibility.Visible;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { importe.Focus(); importe.SelectAll(); };
        return d.ShowDialog() == true ? (leido, dia!.Value.Date) : null;
    }

    public string? PedirRutaGuardar(string titulo, string carpeta, string nombre, string filtro)
    {
        try { Directory.CreateDirectory(carpeta); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        var d = new Microsoft.Win32.SaveFileDialog { Title = titulo, FileName = nombre, Filter = filtro, InitialDirectory = Directory.Exists(carpeta) ? carpeta : "", OverwritePrompt = true, AddExtension = true };
        return d.ShowDialog(Propietario) == true ? d.FileName : null;
    }

    public void MostrarEnCarpeta(string ruta)
    {
        try
        {
            if (File.Exists(ruta)) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{ruta}\"");
            else if (Path.GetDirectoryName(ruta) is { } c && Directory.Exists(c)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(c) { UseShellExecute = true });
            else Preguntar("No encuentro el fichero", $"El fichero {ruta} ya no está en esa carpeta. Guárdalo otra vez con «Guardar otra vez el fichero XML…».", null, AvisoErrores.Entendido);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Preguntar("No he podido abrir la carpeta", $"No he podido abrir el Explorador en {ruta}. Comprueba que la carpeta existe y está accesible, y vuelve a intentarlo.", null, AvisoErrores.Entendido);
        }
    }

    public bool CopiarTexto(string texto)
    {
        try
        {
            Clipboard.SetText(texto);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    }
}
