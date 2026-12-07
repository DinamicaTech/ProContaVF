using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ProConta.Contabilidad.Iva;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.BienesInversion;

/// <summary>Una compra en el diálogo «Revisar compras del grupo 2»: lo que decide el operador.</summary>
public sealed class CompraRevisarVM(CandidataBienInversion c) : ModeloVista
{
    private bool _pasar = true;
    private bool _esBien = true;
    private bool _inmueble = c.EsInmueble;
    private string _porcentaje = c.PorcentajeInicial is decimal p ? p.ToString("0.##", Formatos.Cultura) : "";
    private string _motivo = "";
    private string _descripcion = c.Descripcion;

    public CandidataBienInversion Datos { get; } = c;
    public string Fecha => Formatos.Fecha(c.FechaCompra);
    public string Compra => $"{c.Proveedor} · {c.NumeroFactura}";
    public string Cuenta => c.Cuenta ?? "";
    public string Base => Formatos.Importe(c.Base);
    public string Iva => Formatos.Importe(c.Cuota);
    public string Centro => c.Centro ?? "";
    public bool Pasar { get => _pasar; set => Fijar(ref _pasar, value); }
    public bool EsBien { get => _esBien; set => Fijar(ref _esBien, value); }
    public bool Inmueble { get => _inmueble; set => Fijar(ref _inmueble, value); }
    public string Porcentaje { get => _porcentaje; set => Fijar(ref _porcentaje, value); }
    public string Motivo { get => _motivo; set => Fijar(ref _motivo, value); }
    public string Descripcion { get => _descripcion; set => Fijar(ref _descripcion, value); }

    public decimal? PorcentajeLeido => Formatos.LeerImporte((_porcentaje ?? "").Replace("%", "").Trim(), out var v) && v is >= 0m and <= 100m ? v : null;

    public CandidataBienInversion Resultado() => Datos with
    {
        EsBien = _esBien, Motivo = _esBien ? null : _motivo.Trim(), EsInmueble = _inmueble, PorcentajeInicial = _esBien ? PorcentajeLeido : Datos.PorcentajeInicial ?? 0m,
        Descripcion = string.IsNullOrWhiteSpace(_descripcion) ? Datos.Descripcion : _descripcion.Trim(),
    };
}

/// <summary>Diálogos de la pantalla Bienes de inversión.</summary>
public sealed class DialogosBienesInversion(Func<Window?> propietario) : IDialogosBienesInversion
{
    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores, explicacion, opciones);

    private readonly Mayor.DialogosMayor _comunes = new(propietario);

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, detalles, opciones);

    public string? PedirMotivo(string titulo, string explicacion) => _comunes.PedirMotivo(titulo, explicacion);

    public void Error(string titulo, string mensaje) => _comunes.Error(titulo, mensaje);

    public IReadOnlyList<CandidataBienInversion>? RevisarCompras(IReadOnlyList<CandidataBienInversion> candidatas, int ejercicio)
    {
        var filas = candidatas.Select(c => new CompraRevisarVM(c)).ToList();
        var d = new DialogoProConta { Title = "Revisar compras del grupo 2", Owner = propietario(), Width = 1180, Height = 560, Redimensionable = true };
        var panel = new DockPanel();
        var texto = new TextBlock
        {
            Text = $"Compras con IVA de una actividad en prorrata cargadas a las cuentas 20 a 23, de 3.005,06 € o más, de {ejercicio - 9} a {ejercicio}, que aún no están en el libro. " +
                   "Desmarca «Pasar» en las que no quieras tocar ahora. Si una no es un bien de inversión (un servicio, como la comisión de una inmobiliaria), quita «Es bien» y escribe el motivo: " +
                   "se queda en el libro con él y no se regulariza. El % inicial es la prorrata con la que se dedujo su IVA el año de compra (casilla 118 del 390 de ese año, la de su sector si había prorrata especial).",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(texto, Dock.Top);
        panel.Children.Add(texto);
        var aviso = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(aviso, Dock.Bottom);
        panel.Children.Add(aviso);

        var tabla = new DataGrid
        {
            ItemsSource = filas, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, HeadersVisibility = DataGridHeadersVisibility.Column,
            SelectionUnit = DataGridSelectionUnit.Cell,
        };
        if (d.TryFindResource("Tabla") is Style estilo && estilo.TargetType.IsAssignableFrom(typeof(DataGrid))) tabla.Style = estilo;
        DataGridCheckBoxColumn Casilla(string titulo, string ruta, string ayuda) => new()
        {
            Header = new TextBlock { Text = titulo, ToolTip = ayuda },
            Binding = new Binding(ruta) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(64),
        };
        DataGridTextColumn Texto(string titulo, string ruta, double ancho, bool editable = false, bool derecha = false, string? ayuda = null)
        {
            var col = new DataGridTextColumn
            {
                Header = new TextBlock { Text = titulo, ToolTip = ayuda }, IsReadOnly = !editable, Width = new DataGridLength(ancho),
                Binding = new Binding(ruta) { Mode = editable ? BindingMode.TwoWay : BindingMode.OneWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            };
            if (derecha) col.ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right) } };
            return col;
        }
        tabla.Columns.Add(Casilla("Pasar", nameof(CompraRevisarVM.Pasar), "La compra pasa al libro (como bien o como «no es bien»). Desmarcada, se queda para otra vez"));
        tabla.Columns.Add(Texto("Fecha", nameof(CompraRevisarVM.Fecha), 82));
        tabla.Columns.Add(Texto("Compra", nameof(CompraRevisarVM.Compra), 200));
        tabla.Columns.Add(Texto("Cuenta", nameof(CompraRevisarVM.Cuenta), 70));
        tabla.Columns.Add(Texto("Base", nameof(CompraRevisarVM.Base), 96, derecha: true));
        tabla.Columns.Add(Texto("IVA", nameof(CompraRevisarVM.Iva), 86, derecha: true));
        tabla.Columns.Add(Casilla("Es bien", nameof(CompraRevisarVM.EsBien), "Es un bien de inversión y se regulariza. Quítalo si es un servicio u otra cosa, y escribe el motivo"));
        tabla.Columns.Add(Casilla("Inmueble", nameof(CompraRevisarVM.Inmueble), "Inmueble: se regulariza 10 años en vez de 5 (propuesto por la cuenta: 210, 211 y 22)"));
        tabla.Columns.Add(Texto("% inicial", nameof(CompraRevisarVM.Porcentaje), 70, editable: true, derecha: true,
            ayuda: "Prorrata definitiva del año de compra en porcentaje (14 = 14 %). Propuesta: la del ejercicio, o la «prorrata del año anterior» del siguiente"));
        tabla.Columns.Add(Texto("Motivo si no es bien", nameof(CompraRevisarVM.Motivo), 200, editable: true, ayuda: "Por qué no es un bien de inversión (solo si quitas «Es bien»)"));
        tabla.Columns.Add(new DataGridTextColumn
        {
            Header = new TextBlock { Text = "Descripción", ToolTip = "Qué es el bien, como saldrá en el libro" },
            Binding = new Binding(nameof(CompraRevisarVM.Descripcion)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 160,
        });
        panel.Children.Add(tabla);
        d.Content = panel;

        var aceptar = new Button { Content = "Pasar al libro", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Da de alta en el libro las compras marcadas con «Pasar»" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin pasar nada al libro" };
        aceptar.Click += (_, _) =>
        {
            tabla.CommitEdit(DataGridEditingUnit.Row, true);
            var elegidas = filas.Where(f => f.Pasar).ToList();
            if (elegidas.Count == 0) { aviso.Text = "No hay ninguna compra marcada con «Pasar»."; return; }
            if (elegidas.FirstOrDefault(f => f.EsBien && f.PorcentajeLeido is null) is { } sinPct)
            {
                aviso.Text = $"Falta el % inicial de {sinPct.Compra} ({sinPct.Fecha}), o no es un número de 0 a 100. Escríbelo (casilla 118 del 390 de ese año) o quita «Es bien».";
                return;
            }
            if (elegidas.FirstOrDefault(f => !f.EsBien && string.IsNullOrWhiteSpace(f.Motivo)) is { } sinMotivo)
            {
                aviso.Text = $"Falta el motivo de {sinMotivo.Compra}: escribe por qué no es un bien de inversión.";
                return;
            }
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        return d.ShowDialog() == true ? filas.Where(f => f.Pasar).Select(f => f.Resultado()).ToList() : null;
    }

    public decimal? PedirPorcentaje(string titulo, string explicacion, decimal actual)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 520, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        fila.Children.Add(new TextBlock { Text = "Prorrata del año de compra (%)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var caja = new TextBox { Width = 70, TextAlignment = TextAlignment.Right, Text = actual == 0m ? "" : actual.ToString("0.##", Formatos.Cultura),
            ToolTip = "En porcentaje, de 0 a 100 (14 = 14 %)" };
        if (d.TryFindResource("Campo") is Style campo) caja.Style = campo;
        fila.Children.Add(caja);
        panel.Children.Add(fila);
        var aviso = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(aviso);
        d.Content = panel;
        decimal? valor = null;
        var aceptar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda el % y recalcula la regularización" };
        d.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) =>
        {
            if (Formatos.LeerImporte(caja.Text.Replace("%", "").Trim(), out var v) && v is >= 0m and <= 100m) { valor = Math.Round(v, 4); d.DialogResult = true; }
            else aviso.Text = "Escribe un porcentaje de 0 a 100, por ejemplo 14.";
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { caja.Focus(); caja.SelectAll(); };
        return d.ShowDialog() == true ? valor : null;
    }

    public int? ElegirActivo(IReadOnlyList<ActivoBienInversion> activos, int? actual)
    {
        var d = new DialogoProConta { Title = "Asociar a un activo", Owner = propietario(), Width = 520, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "Activo de la pantalla Activos al que pertenece este bien. Sirve para encontrarlo y abrir su ficha desde el libro; no cambia la regularización.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var lista = new ComboBox { IsEditable = false, ToolTip = "Elige el activo, o «Sin activo» para quitar el que tiene" };
        lista.Items.Add(new ComboBoxItem { Content = "Sin activo", Tag = 0 });
        foreach (var a in activos) lista.Items.Add(new ComboBoxItem { Content = $"{a.Codigo} · {a.Nombre}", Tag = a.Id });
        lista.SelectedIndex = actual is int id ? Math.Max(0, activos.ToList().FindIndex(a => a.Id == id) + 1) : 0;
        panel.Children.Add(lista);
        d.Content = panel;
        var aceptar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda el activo del bien" };
        d.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) => d.DialogResult = true;
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        return d.ShowDialog() == true && lista.SelectedItem is ComboBoxItem { Tag: int elegido } ? elegido : null;
    }
    public int? PedirAno(string titulo, string explicacion, int actual, int minimo, int maximo)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 540, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var fila = new StackPanel { Orientation = Orientation.Horizontal };
        fila.Children.Add(new TextBlock { Text = "Año de inicio de uso", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var caja = new TextBox { Width = 60, TextAlignment = TextAlignment.Right, Text = actual.ToString(CultureInfo.InvariantCulture), MaxLength = 4,
            ToolTip = $"Un año de {minimo} a {maximo}" };
        if (d.TryFindResource("Campo") is Style campo) caja.Style = campo;
        fila.Children.Add(caja);
        panel.Children.Add(fila);
        var aviso = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(aviso);
        d.Content = panel;
        int? valor = null;
        var aceptar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda el año y recalcula el periodo del bien" };
        d.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        aceptar.Click += (_, _) =>
        {
            if (int.TryParse(caja.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= minimo && v <= maximo) { valor = v; d.DialogResult = true; }
            else aviso.Text = $"Escribe un año de {minimo} a {maximo}.";
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { caja.Focus(); caja.SelectAll(); };
        return d.ShowDialog() == true ? valor : null;
    }

    public (DateTime Fecha, TipoTransmisionBienInversion Tipo)? RegistrarVenta(PropuestaVentaBien propuesta, Func<DateTime, TipoTransmisionBienInversion, RegularizacionVenta> calcular)
    {
        var b = propuesta.Bien;
        var d = new DialogoProConta { Title = $"Registrar la venta: {b.Descripcion}", Owner = propietario(), Width = 620, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"{(b.EsInmueble ? "Inmueble" : "Bien")} comprado el {Formatos.Fecha(b.FechaCompra)} con {Formatos.Importe(b.Cuota)} de IVA, deducido al " +
                   $"{b.PorcentajeInicial.ToString("0.##", Formatos.Cultura)} % ({Formatos.Importe(b.Deducido)}). Periodo de regularización de {b.AnoInicioUso} a {b.UltimoAno}. " +
                   "Si se vende dentro del periodo, su IVA se regulariza de una vez por los años que quedan, contando el de la venta (art. 110 LIVA), en el 303 del trimestre de la venta.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10),
        });
        if (!string.IsNullOrWhiteSpace(propuesta.Origen))
            panel.Children.Add(new TextBlock { Text = propuesta.Origen, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 10) });
        var filaFecha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        filaFecha.Children.Add(new TextBlock { Text = "Fecha de la venta o baja", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        var fecha = new DatePicker { SelectedDate = propuesta.Fecha, Width = 130, ToolTip = "La de la factura de venta (o la de la baja). Decide el ejercicio y el trimestre del 303 en que se declara" };
        filaFecha.Children.Add(fecha);
        panel.Children.Add(filaFecha);
        RadioButton Opcion(string texto, string ayuda) => new() { Content = texto, GroupName = "tipoVenta", Margin = new Thickness(0, 2, 0, 2), ToolTip = ayuda };
        var sujeta = Opcion("Venta sujeta y no exenta de IVA", "La factura de venta lleva IVA: se regulariza como si el bien se usara al 100 % en operaciones con derecho a deducir los años que quedan");
        var exenta = Opcion("Venta exenta de IVA", "La factura de venta no lleva IVA (por ejemplo, la segunda entrega de un inmueble): se regulariza al 0 % los años que quedan");
        var sinVenta = Opcion("Baja sin venta (desguace, robo…)", "No hay entrega: el bien sale del libro sin regularizar (el art. 110 solo regulariza las ventas)");
        sujeta.IsChecked = propuesta.Tipo == TipoTransmisionBienInversion.VentaSujeta;
        exenta.IsChecked = propuesta.Tipo == TipoTransmisionBienInversion.VentaExenta;
        sinVenta.IsChecked = propuesta.Tipo == TipoTransmisionBienInversion.SinVenta;
        panel.Children.Add(sujeta);
        panel.Children.Add(exenta);
        panel.Children.Add(sinVenta);
        var resultado = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), FontWeight = FontWeights.SemiBold };
        panel.Children.Add(resultado);
        var aviso = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(aviso);
        d.Content = panel;

        TipoTransmisionBienInversion? Tipo() => sujeta.IsChecked == true ? TipoTransmisionBienInversion.VentaSujeta
            : exenta.IsChecked == true ? TipoTransmisionBienInversion.VentaExenta
            : sinVenta.IsChecked == true ? TipoTransmisionBienInversion.SinVenta : null;
        void Recalcular()
        {
            aviso.Text = "";
            if (fecha.SelectedDate is not DateTime f || Tipo() is not { } t) { resultado.Text = "Elige la fecha y si la venta está sujeta, exenta o no hay venta."; return; }
            if (t == TipoTransmisionBienInversion.SinVenta) { resultado.Text = "El bien sale del libro sin regularizar: no hay asiento."; return; }
            var r = calcular(f, t);
            resultado.Text = r.AnosQueQuedan == 0
                ? $"La venta es posterior al último año del periodo ({b.UltimoAno}): no hay regularización, el bien solo sale del libro."
                : $"({Formatos.Importe(b.Cuota)} × {r.Porcentaje.ToString("0", Formatos.Cultura)} % − {Formatos.Importe(b.Deducido)}) × {r.AnosQueQuedan} / {b.Anos} = " +
                  $"{Formatos.Importe(r.Importe)} {(r.Importe > 0m ? "a favor" : r.Importe < 0m ? "en contra" : "")}. Va al 303 del {r.Trimestre}T de {f.Year}, casilla 43, " +
                  "en un asiento en la fecha de la venta contra la 472 de la compra.";
        }
        fecha.SelectedDateChanged += (_, _) => Recalcular();
        foreach (var o in new[] { sujeta, exenta, sinVenta }) o.Checked += (_, _) => Recalcular();
        Recalcular();

        (DateTime, TipoTransmisionBienInversion)? valor = null;
        var aceptar = new Button { Content = "Registrar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Graba la regularización de la venta (o la baja sin venta) y saca el bien del libro" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No registra nada: el bien sigue en el libro" };
        aceptar.Click += (_, _) =>
        {
            if (fecha.SelectedDate is not DateTime f) { aviso.Text = "Escribe la fecha de la venta o de la baja."; return; }
            if (Tipo() is not { } t) { aviso.Text = "Elige si la venta está sujeta y no exenta, si está exenta o si es una baja sin venta."; return; }
            if (f.Date < b.FechaCompra.Date) { aviso.Text = $"La fecha es anterior a la compra ({Formatos.Fecha(b.FechaCompra)})."; return; }
            valor = (f.Date, t);
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        return d.ShowDialog() == true ? valor : null;
    }
}

/// <summary>Bienes de inversión dentro del contenedor (contabilidad/procesos/regularizacion-bienes-inversion): una sola pestaña por sesión.</summary>
public sealed class ModuloBienesInversion(ContextoBienesInversion contexto, IAnfitrionPestanas anfitrion, IDialogosBienesInversion dialogos)
{
    private BienesInversionVM? _vm;

    /// <summary>Abre (o activa) la pantalla.</summary>
    public void Abrir()
    {
        if (_vm is not null)
        {
            anfitrion.Activar(_vm);
            _ = _vm.CargarAsync();
            return;
        }
        _vm = new BienesInversionVM(contexto, dialogos, () => _vm = null);
        anfitrion.Abrir(_vm);
        _ = _vm.CargarAsync();
    }

    /// <summary>
    /// Enganche con la baja de activos (venta-bien-inversion): abre la pantalla y lanza «Registrar la venta…» de cada bien del activo que la baja
    /// dejó pendiente, con la fecha y el tipo de la baja.
    /// </summary>
    public void RegistrarVentaDeActivo(TransmisionBienInversion t)
    {
        Abrir();
        _ = _vm!.RegistrarVentasDeActivoAsync(t);
    }

    /// <summary>Si la pantalla está abierta, la vuelve a cargar (después de cambiar la prorrata definitiva).</summary>
    public void Refrescar()
    {
        if (_vm is not null) _ = _vm.CargarAsync();
    }
}
