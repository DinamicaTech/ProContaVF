using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Contabilidad.Mayor;
using ProConta.Contabilidad.UI.Asientos;
using ProConta.Contabilidad.UI.Diario;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>
/// Diálogos del Mayor con <see cref="DialogoProConta"/>: selector de cuentas (con saldos y filtros), asiento en solo lectura
/// e historial del apunte (RegistroCambiosApuntes).
/// </summary>
public sealed class DialogosMayor(Func<Window?> propietario) : IDialogosMayor
{
    public void MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores) =>
        ServicioMensajes.MostrarErrores(propietario(), titulo, errores);

    public string? ElegirCuenta(SelectorCuentasVM vm, string titulo) => Selector(vm, titulo, rellenar: false);

    /// <summary>
    /// «Rellenar con…» de las recientes (contabilidad/mayor 2026-12-11): el mismo selector, con el botón «Rellenar la lista con N subcuentas»
    /// en lugar de «Ver su mayor»; devuelve las subcuentas de la lista filtrada.
    /// </summary>
    public IReadOnlyList<string>? ElegirCuentasParaRellenar(SelectorCuentasVM vm, string titulo) =>
        Selector(vm, titulo, rellenar: true) is not null ? vm.SubcuentasRelleno : null;

    /// <summary>El selector de cuentas; con <paramref name="rellenar"/>, acepta la lista filtrada entera (devuelve "" si se acepta) en lugar de una cuenta.</summary>
    private string? Selector(SelectorCuentasVM vm, string titulo, bool rellenar)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 1200, Height = 680, MinWidth = 640, MinHeight = 360, SizeToContent = SizeToContent.Manual, Redimensionable = true };
        var busqueda = new TextBox
        {
            ToolTip = rellenar
                ? "Código (empieza por) o parte del nombre o de la descripción; separa criterios con «;» para que se cumplan todos (6;agua): las subcuentas que salgan en la lista rellenan las recientes. Intro: rellenar"
                : "Código (empieza por) o parte del nombre o de la descripción; separa criterios con «;» para que se cumplan todos (6;agua: grupo 6 con «agua» en el nombre o la descripción). Un código corto, como 572, se puede elegir tal cual para ver todas sus subcuentas. ↓: ir a la lista · Intro: elegir",
        };
        busqueda.SetBinding(TextBox.TextProperty, new Binding(nameof(SelectorCuentasVM.Texto)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, Delay = 150 });
        CheckBox Casilla(string texto, string propiedad, string ayuda)
        {
            var c = new CheckBox { Content = texto, Margin = new Thickness(0, 0, 16, 0), ToolTip = ayuda, VerticalAlignment = VerticalAlignment.Center };
            c.SetBinding(ToggleButtonIsChecked, new Binding(propiedad));
            return c;
        }
        var filtros = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        filtros.Children.Add(Casilla("Solo subcuentas", nameof(SelectorCuentasVM.SoloSubcuentas), "Solo las cuentas que admiten apuntes; sin marcar, también las cuentas de grupo (que muestran todas sus subcuentas)"));
        filtros.Children.Add(Casilla("Con movimientos", nameof(SelectorCuentasVM.ConMovimientos), "Solo las cuentas con algún apunte en los ejercicios elegidos"));
        filtros.Children.Add(Casilla("Con saldo", nameof(SelectorCuentasVM.ConSaldo), "Saldo distinto de cero en los ejercicios elegidos, con la apertura"));
        filtros.Children.Add(Casilla("Con saldo sin la apertura", nameof(SelectorCuentasVM.ConSaldoSinApertura), "Los movimientos del periodo no netean a cero, sin contar la apertura"));
        filtros.Children.Add(Casilla("No cuadradas", nameof(SelectorCuentasVM.NoCuadradas),
            "Solo las cuentas sin cuadrar o en curso en el ejercicio de trabajo (sin la casilla «Cuadrada», o con un saldo que ha cambiado desde que se marcó)"));
        var estado = new TextBlock { Margin = new Thickness(0, 8, 0, 8), Foreground = (Brush)d.FindResource("Pincel.Apagado"), TextWrapping = TextWrapping.Wrap };
        estado.SetBinding(TextBlock.TextProperty, new Binding(nameof(SelectorCuentasVM.Estado)));

        var tabla = new TablaProConta { ClavePreferencias = "mayor.selector", TituloExportacion = "Cuentas", IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single };
        tabla.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(SelectorCuentasVM.Resultados)));
        var importe = new ImporteConverter();
        DataGridTextColumn Col(string titulo, string ruta, double ancho, string clave, string estilo, IValueConverter? conv = null, bool derecha = false)
        {
            var c = new DataGridTextColumn
            {
                Header = titulo, Binding = new Binding(ruta) { Converter = conv }, SortMemberPath = ruta, Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star),
                ElementStyle = (Style)d.FindResource(estilo),
            };
            if (derecha) c.HeaderStyle = (Style)d.FindResource("Tabla.Cabecera.Derecha");
            TablaProConta.SetClave(c, clave);
            TablaProConta.SetRutaExportar(c, ruta);
            return c;
        }
        tabla.Columns.Add(Col("Cuenta", nameof(CuentaSelectorVM.Codigo), 100, "cta", "Texto.Celda.Mono"));
        var nombre = Col("Nombre", nameof(CuentaSelectorVM.Nombre), 0, "nom", "Texto.Celda");
        nombre.MinWidth = 220;
        TablaProConta.SetSiempreVisible(nombre, true);
        tabla.Columns.Add(nombre);
        // La descripción de la subcuenta (para qué se usa), en su columna y apagada, con el texto entero en la ayuda.
        var desc = Col("Descripción", nameof(CuentaSelectorVM.Descripcion), 0, "desc", "Texto.Celda");
        desc.MinWidth = 160;
        var estiloDesc = new Style(typeof(TextBlock), (Style)d.FindResource("Texto.Celda"));
        estiloDesc.Setters.Add(new Setter(TextBlock.ForegroundProperty, d.FindResource("Pincel.Apagado")));
        estiloDesc.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        estiloDesc.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(CuentaSelectorVM.Descripcion))));
        desc.ElementStyle = estiloDesc;
        tabla.Columns.Add(desc);
        // El centro de coste por defecto de la subcuenta (el que proponen las pantallas al usarla), con el texto entero en la ayuda.
        var centro = Col("Centro de coste", nameof(CuentaSelectorVM.CentroCoste), 170, "cc", "Texto.Celda");
        var estiloCentro = new Style(typeof(TextBlock), (Style)d.FindResource("Texto.Celda"));
        estiloCentro.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        estiloCentro.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(CuentaSelectorVM.CentroCoste))));
        centro.ElementStyle = estiloCentro;
        TablaProConta.SetAyuda(centro, "Centro de coste por defecto de la subcuenta (el de su ficha, en el ejercicio más reciente elegido); vacío si no tiene o es una cuenta de grupo");
        tabla.Columns.Add(centro);
        tabla.Columns.Add(Col("Saldo sin apertura", nameof(CuentaSelectorVM.SaldoSinApertura), 140, "ssa", "Texto.Celda.Importe", importe, true));
        tabla.Columns.Add(Col("Saldo", nameof(CuentaSelectorVM.Saldo), 130, "sal", "Texto.Celda.Importe", importe, true));
        tabla.Columns.Add(Col("Apuntes", nameof(CuentaSelectorVM.Apuntes), 80, "apu", "Texto.Celda.Importe", null, true));
        tabla.Columns.Add(Col("Tipo", nameof(CuentaSelectorVM.Tipo), 70, "tipo", "Texto.Celda"));
        var cuadre = Col("Cuadre", nameof(CuentaSelectorVM.Cuadre), 100, "cua", "Texto.Celda");
        var estiloCuadre = new Style(typeof(TextBlock), (Style)d.FindResource("Texto.Celda"));
        estiloCuadre.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(nameof(CuentaSelectorVM.AyudaCuadre))));
        cuadre.ElementStyle = estiloCuadre;
        tabla.Columns.Add(cuadre);

        var corto = new Button { Style = (Style)d.FindResource("Boton.Enlace"), Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Muestra juntas todas las subcuentas que empiezan por ese código (mayor de grupo)" };
        corto.SetBinding(ContentControl.ContentProperty, new Binding(nameof(SelectorCuentasVM.TextoCodigoCorto)));
        corto.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(SelectorCuentasVM.CodigoCorto)) { Converter = new VisibleSiConverter() });

        var cuerpo = new DockPanel { DataContext = vm };
        // Al rellenar no se elige un código corto: la lista filtrada ya trae todas las subcuentas que empiezan por él.
        foreach (var e in rellenar ? new UIElement[] { busqueda, filtros, estado } : [busqueda, filtros, estado, corto]) { DockPanel.SetDock(e, Dock.Top); cuerpo.Children.Add(e); }
        cuerpo.Children.Add(tabla);
        d.Content = cuerpo;

        string? elegida = null;
        void Aceptar()
        {
            if (rellenar)
            {
                if (vm.PuedeRellenar) { elegida = ""; d.DialogResult = true; }
                return;
            }
            if (tabla.SelectedItem is CuentaSelectorVM c) { elegida = c.Codigo; d.DialogResult = true; }
            else if (vm.CodigoCorto is { } cc) { elegida = cc; d.DialogResult = true; }
            else if (vm.Resultados.Count == 1) { elegida = vm.Resultados[0].Codigo; d.DialogResult = true; }
        }
        corto.Click += (_, _) => { elegida = vm.CodigoCorto; d.DialogResult = elegida is not null; };
        tabla.MouseDoubleClick += (_, e) => { if (!rellenar && tabla.SelectedItem is not null) { Aceptar(); e.Handled = true; } };
        tabla.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Aceptar(); e.Handled = true; } };
        busqueda.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && tabla.Items.Count > 0)
            {
                tabla.SelectedIndex = 0;
                tabla.UpdateLayout();
                (tabla.ItemContainerGenerator.ContainerFromIndex(0) as DataGridRow)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
                e.Handled = true;
            }
            else if (e.Key == Key.Enter) { Aceptar(); e.Handled = true; }
        };
        var elegir = new Button { Content = "Ver su mayor", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Abre el mayor de la cuenta seleccionada (también doble clic o Intro)" };
        if (rellenar)
        {
            elegir.DataContext = vm;
            elegir.SetBinding(ContentControl.ContentProperty, new Binding(nameof(SelectorCuentasVM.TextoRellenar)));
            elegir.SetBinding(UIElement.IsEnabledProperty, new Binding(nameof(SelectorCuentasVM.PuedeRellenar)));
            elegir.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(SelectorCuentasVM.AyudaRellenar)));
            ToolTipService.SetShowOnDisabled(elegir, true);
        }
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = rellenar ? "Cierra sin rellenar la lista de recientes" : "Cierra sin cambiar la vista" };
        elegir.Click += (_, _) => Aceptar();
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, elegir } };
        d.Loaded += (_, _) => busqueda.Focus();
        return d.ShowDialog() == true ? elegida : null;
    }

    private static readonly DependencyProperty ToggleButtonIsChecked = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty;

    public void VerAsiento(AsientoMayor a, Action<string> abrirMayor) => VerAsiento(a, abrirMayor, []);

    public void VerAsiento(AsientoMayor a, Action<string> abrirMayor, IReadOnlyList<BotonVisorAsiento> botones) => VerAsiento(a, abrirMayor, botones, []);

    /// <summary>
    /// La ventana «Ver asiento»: la vista común del asiento, «Debe y Haber enfrentados» (contabilidad/pantalla-de-asientos 2026-12-05 09:34),
    /// y debajo, plegada, la tabla de apuntes de antes (orden, documento, exportar y copiar), que no se ha quitado hasta que el propietario decida.
    /// Doble clic en un apunte, en la vista o en la tabla: abre el mayor de su subcuenta.
    /// </summary>
    public void VerAsiento(AsientoMayor a, Action<string> abrirMayor, IReadOnlyList<BotonVisorAsiento> botones, IReadOnlyList<CambioFichaDiario> cambios)
    {
        var d = new DialogoProConta
        {
            Title = $"Asiento {a.IdAsiento} · {Formatos.Fecha(a.Fecha)}", Owner = propietario(), Width = 1040, Height = 640, MinWidth = 640, MinHeight = 320,
            SizeToContent = SizeToContent.Manual, Redimensionable = true,
        };
        var vista = new VistaAsiento
        {
            DataContext = VistaAsientoVM.De(a, cambios, new ProConta.UI.Base.Comandos.ComandoDelegado(c => { if (c is string cuenta) { d.DialogResult = true; abrirMayor(cuenta); } })),
        };

        var tabla = new TablaProConta
        {
            ClavePreferencias = "mayor.asiento", TituloExportacion = $"Asiento {a.IdAsiento}", IsReadOnly = true, ItemsSource = a.Lineas, SelectionMode = DataGridSelectionMode.Single,
            Height = 240, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed,
        };
        var importe = new ImporteConverter();
        DataGridTextColumn Col(string titulo, string ruta, double ancho, string estilo, bool importeVacio = false)
        {
            var c = new DataGridTextColumn
            {
                Header = titulo, Binding = new Binding(ruta) { Converter = importeVacio ? importe : null, ConverterParameter = importeVacio ? "vacio" : null },
                Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star), ElementStyle = (Style)d.FindResource(estilo), SortMemberPath = ruta,
            };
            if (importeVacio) c.HeaderStyle = (Style)d.FindResource("Tabla.Cabecera.Derecha");
            TablaProConta.SetClave(c, ruta);
            return c;
        }
        tabla.Columns.Add(Col("Orden", nameof(LineaAsientoMayor.Orden), 60, "Texto.Celda"));
        tabla.Columns.Add(Col("Cuenta", nameof(LineaAsientoMayor.Cuenta), 100, "Texto.Celda.Mono"));
        tabla.Columns.Add(Col("Descripción de la cuenta", nameof(LineaAsientoMayor.NombreCuenta), 220, "Texto.Celda"));
        var concepto = Col("Concepto", nameof(LineaAsientoMayor.Concepto), 0, "Texto.Celda");
        concepto.MinWidth = 200;
        TablaProConta.SetSiempreVisible(concepto, true);
        tabla.Columns.Add(concepto);
        tabla.Columns.Add(Col("Documento", nameof(LineaAsientoMayor.Documento), 130, "Texto.Celda.Mono"));
        tabla.Columns.Add(Col("Debe", nameof(LineaAsientoMayor.Debe), 120, "Texto.Celda.Importe", true));
        tabla.Columns.Add(Col("Haber", nameof(LineaAsientoMayor.Haber), 120, "Texto.Celda.Importe", true));
        tabla.ToolTip = "Doble clic en una línea: abre el mayor de su cuenta";
        tabla.MouseDoubleClick += (_, _) =>
        {
            if (tabla.SelectedItem is LineaAsientoMayor l) { d.DialogResult = true; abrirMayor(l.Cuenta); }
        };
        var verTabla = new Button
        {
            Content = "Ver los apuntes en tabla", Style = (Style)d.FindResource("Boton.Enlace"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 10, 0, 0),
            ToolTip = "Enseña los apuntes en una tabla con su orden y su documento, para exportarlos o copiarlos",
        };
        verTabla.Click += (_, _) =>
        {
            var ver = tabla.Visibility != Visibility.Visible;
            tabla.Visibility = ver ? Visibility.Visible : Visibility.Collapsed;
            verTabla.Content = ver ? "Ocultar la tabla de apuntes" : "Ver los apuntes en tabla";
        };
        d.Content = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = new StackPanel { Children = { vista, verTabla, tabla } },
        };
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra el asiento (solo lectura: aquí no se cambia nada)" };
        cerrar.Click += (_, _) => d.DialogResult = false;
        if (botones.Count == 0) d.Botones = cerrar;
        else
        {
            // «Ver la factura» y «Ver la línea N43» (contabilidad/asientos 2026-11-30): cierran la ventana y abren el documento.
            var fila = new StackPanel { Orientation = Orientation.Horizontal };
            Action? despues = null;
            foreach (var b in botones)
            {
                var boton = new Button { Content = b.Texto, ToolTip = b.PorQueNo ?? b.Ayuda, IsEnabled = b.PorQueNo is null, Margin = new Thickness(0, 0, 8, 0) };
                ToolTipService.SetShowOnDisabled(boton, true);
                boton.Click += (_, _) => { despues = b.Hacer; d.DialogResult = true; };
                fila.Children.Add(boton);
            }
            fila.Children.Add(cerrar);
            d.Botones = fila;
            d.ShowDialog();
            despues?.Invoke();
            return;
        }
        d.ShowDialog();
    }

    public void VerHistorial(FilaMayor fila, IReadOnlyList<CambioApunteMayor> cambios)
    {
        var d = new DialogoProConta
        {
            Title = $"Historial del apunte · asiento {fila.IdAsiento}, línea {fila.Orden}", Owner = propietario(), Width = 1100, Height = 520, MinWidth = 600, MinHeight = 280,
            SizeToContent = SizeToContent.Manual, Redimensionable = true,
        };
        var cab = new TextBlock
        {
            Text = $"{fila.Cuenta} · {fila.Concepto} · {Formatos.Importe(fila.Debe - fila.Haber)}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), FontWeight = FontWeights.SemiBold,
        };
        UIElement contenido;
        if (cambios.Count == 0)
            contenido = new VistaEstado
            {
                Estado = EstadoVista.Vacio, Titulo = "Sin cambios guardados",
                Mensaje = "El apunte está como se grabó" + (fila.GrabadoEl is { } g ? $" el {Formatos.Fecha(g)}" : "") + ": ningún operador ni proceso lo ha cambiado desde entonces.",
            };
        else
        {
            var tabla = new TablaProConta { ClavePreferencias = "mayor.historial", TituloExportacion = "Historial del apunte", IsReadOnly = true, ItemsSource = cambios };
            DataGridTextColumn Col(string titulo, string ruta, double ancho, IValueConverter? conv = null)
            {
                var c = new DataGridTextColumn
                {
                    Header = titulo, Binding = new Binding(ruta) { Converter = conv }, SortMemberPath = ruta,
                    Width = ancho > 0 ? new DataGridLength(ancho) : new DataGridLength(1, DataGridLengthUnitType.Star), ElementStyle = (Style)d.FindResource("Texto.Celda"),
                };
                TablaProConta.SetClave(c, ruta);
                return c;
            }
            tabla.Columns.Add(Col("Fecha", nameof(CambioApunteMayor.FechaHora), 140, new FechaHoraConverter()));
            tabla.Columns.Add(Col("Operador", nameof(CambioApunteMayor.Operador), 130));
            tabla.Columns.Add(Col("Operación", nameof(CambioApunteMayor.Operacion), 100));
            tabla.Columns.Add(Col("Campo", nameof(CambioApunteMayor.Campo), 120));
            tabla.Columns.Add(Col("Antes", nameof(CambioApunteMayor.Antes), 150));
            tabla.Columns.Add(Col("Después", nameof(CambioApunteMayor.Despues), 150));
            var motivo = Col("Motivo", nameof(CambioApunteMayor.Motivo), 0);
            motivo.MinWidth = 200;
            tabla.Columns.Add(motivo);
            tabla.Columns.Add(Col("Lote", nameof(CambioApunteMayor.Lote), 120));
            TablaProConta.SetOcultaDeFabrica(tabla.Columns[^1], true);
            contenido = tabla;
        }
        var cuerpo = new DockPanel();
        DockPanel.SetDock(cab, Dock.Top);
        cuerpo.Children.Add(cab);
        cuerpo.Children.Add(contenido);
        d.Content = cuerpo;
        var cerrar = new Button { Content = "Cerrar", IsCancel = true, IsDefault = true, ToolTip = "Cierra el historial" };
        cerrar.Click += (_, _) => d.DialogResult = false;
        d.Botones = cerrar;
        d.ShowDialog();
    }

    public (string Valor, string Motivo)? PedirTexto(string titulo, string explicacion, string etiqueta, string? inicial, int longitud, bool pideMotivo, bool valorObligatorio)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 620, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = etiqueta, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        var valor = new TextBox { Text = inicial ?? "", MaxLength = longitud, ToolTip = $"{etiqueta}: hasta {longitud} caracteres" + (valorObligatorio ? "" : "; vacío para quitarlo") };
        panel.Children.Add(valor);
        TextBox? motivo = null;
        if (pideMotivo)
        {
            panel.Children.Add(new TextBlock { Text = "Motivo", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
            motivo = new TextBox { MaxLength = 255, ToolTip = "Por qué haces el cambio: queda en el historial del apunte con tu nombre y la fecha" };
            panel.Children.Add(motivo);
        }
        var aviso = new TextBlock { Foreground = (Brush)d.FindResource("Pincel.RojoError"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        panel.Children.Add(aviso);
        d.Content = panel;
        var aceptar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda el cambio" };
        d.BotonGuardar = aceptar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) =>
        {
            if (valorObligatorio && string.IsNullOrWhiteSpace(valor.Text)) { aviso.Text = $"Escribe {etiqueta.ToLowerInvariant()}."; aviso.Visibility = Visibility.Visible; valor.Focus(); return; }
            if (motivo is not null && string.IsNullOrWhiteSpace(motivo.Text)) { aviso.Text = "Escribe el motivo: queda en el historial del apunte."; aviso.Visibility = Visibility.Visible; motivo.Focus(); return; }
            d.DialogResult = true;
        };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => { valor.Focus(); valor.SelectAll(); };
        return d.ShowDialog() == true ? (valor.Text.Trim(), motivo?.Text.Trim() ?? "") : null;
    }

    public string? PedirMotivo(string titulo, string explicacion)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 620, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Motivo", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        var motivo = new TextBox { MaxLength = 255, ToolTip = "Por qué haces el cambio: queda en el historial del apunte con tu nombre y la fecha" };
        panel.Children.Add(motivo);
        var aviso = new TextBlock { Foreground = (Brush)d.FindResource("Pincel.RojoError"), Text = "Escribe el motivo: queda en el historial del apunte.", Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        panel.Children.Add(aviso);
        d.Content = panel;
        var aceptar = new Button { Content = "Cambiar", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda el cambio con este motivo" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        aceptar.Click += (_, _) => { if (string.IsNullOrWhiteSpace(motivo.Text)) { aviso.Visibility = Visibility.Visible; motivo.Focus(); } else d.DialogResult = true; };
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, aceptar } };
        d.Loaded += (_, _) => motivo.Focus();
        return d.ShowDialog() == true ? motivo.Text.Trim() : null;
    }

    public LadoCambioSubcuenta? ElegirLadoSubcuenta(string titulo, IReadOnlyList<OpcionLadoSubcuenta> lados)
    {
        var d = new DialogoProConta { Title = titulo, Owner = propietario(), Width = 620, SizeToContent = SizeToContent.Height };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "¿Qué subcuenta quieres cambiar? Después eliges la subcuenta nueva y escribes el motivo.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var botones = new List<(RadioButton Boton, LadoCambioSubcuenta Lado)>();
        var marcada = false;
        foreach (var lado in lados)
        {
            var texto = new StackPanel();
            texto.Children.Add(new TextBlock { Text = lado.Texto, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            texto.Children.Add(new TextBlock { Text = lado.Detalle, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)d.FindResource("Pincel.Apagado") });
            var r = new RadioButton { Content = texto, IsEnabled = lado.Activa, IsChecked = lado.Activa && !marcada, GroupName = "lado", Margin = new Thickness(0, 0, 0, 10), ToolTip = lado.Detalle };
            ToolTipService.SetShowOnDisabled(r, true);
            marcada |= lado.Activa;
            panel.Children.Add(r);
            botones.Add((r, lado.Lado));
        }
        d.Content = panel;
        var seguir = new Button { Content = "Siguiente", Style = (Style)d.FindResource("Boton.Primario"), IsDefault = true, IsEnabled = marcada, Margin = new Thickness(8, 0, 0, 0),
            ToolTip = "Abre el selector para elegir la subcuenta nueva del lado marcado" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar nada" };
        seguir.Click += (_, _) => d.DialogResult = true;
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, seguir } };
        if (d.ShowDialog() != true) return null;
        return botones.FirstOrDefault(b => b.Boton.IsChecked == true) is { Boton: not null } elegido ? elegido.Lado : null;
    }

    public (bool Cuadrada, string Notas)? EditarCuadre(string cuenta, bool cuadrada, string? notas, string informacion)
    {
        var d = new DialogoProConta { Title = "Cuadre de la cuenta", Owner = propietario(), Width = 820, Height = 600, MinWidth = 520, MinHeight = 380,
            SizeToContent = SizeToContent.Manual, Redimensionable = true };
        var cab = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        cab.Children.Add(new TextBlock { Text = cuenta, FontWeight = FontWeights.SemiBold, FontSize = (double)d.FindResource("Letra.Destacada"), TextWrapping = TextWrapping.Wrap });
        var casilla = new CheckBox { Content = "Cuenta cuadrada", IsChecked = cuadrada, Margin = new Thickness(0, 12, 0, 0),
            ToolTip = "Marcada, el cuadre sale en verde y guarda el saldo de ahora: si después cambia, vuelve a ámbar. Sin marcar, con notas sale en ámbar y sin notas en rojo" };
        cab.Children.Add(casilla);
        cab.Children.Add(new TextBlock { Text = "Notas", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) });
        var pie = new TextBlock { Text = informacion, Foreground = (Brush)d.FindResource("Pincel.Apagado"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        var texto = new TextBox
        {
            Text = notas ?? "", AcceptsReturn = true, AcceptsTab = false, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top, VerticalAlignment = VerticalAlignment.Stretch, Height = double.NaN, MinHeight = 160, Padding = new Thickness(8, 6, 8, 6),
            ToolTip = "Lo que explica el saldo de la cuenta. Se conserva de un ejercicio a otro: puedes ir añadiendo la historia de cada año (Intro: nueva línea)",
        };
        var cuerpo = new DockPanel();
        DockPanel.SetDock(cab, Dock.Top);
        DockPanel.SetDock(pie, Dock.Bottom);
        cuerpo.Children.Add(cab);
        cuerpo.Children.Add(pie);
        cuerpo.Children.Add(texto);
        d.Content = cuerpo;
        var guardar = new Button { Content = "Guardar", Style = (Style)d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda la casilla y las notas del cuadre" };
        d.BotonGuardar = guardar;
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin cambiar el cuadre" };
        guardar.Click += (_, _) => d.DialogResult = true;
        cancelar.Click += (_, _) => d.DialogResult = false;
        d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, guardar } };
        d.Loaded += (_, _) => { texto.Focus(); texto.CaretIndex = texto.Text.Length; };
        return d.ShowDialog() == true ? (casilla.IsChecked == true, texto.Text) : null;
    }

    public void Error(string titulo, string mensaje) =>
        ServicioMensajes.Preguntar(propietario(), titulo, mensaje, null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));

    private sealed class FechaHoraConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            value is DateTime f ? f.ToString("dd/MM/yyyy HH:mm", Formatos.Cultura) : "";
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
    }
}
