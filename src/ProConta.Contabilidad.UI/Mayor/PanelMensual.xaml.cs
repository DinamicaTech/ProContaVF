using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Contabilidad.Mayor;
using ProConta.UI.Base.Formato;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>
/// Vista «Mensual» del Mayor (contabilidad/mayor/vista-mensual): resumen para reclamar, calendario, meses con sus movimientos y
/// movimientos sin mes. Las acciones generales van en botones de la cabecera; el menú contextual es solo de la fila seleccionada.
/// </summary>
public partial class PanelMensual : UserControl
{
    private MayorVM? _vm;

    public PanelMensual()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Conectar(e.NewValue as MayorVM);
    }

    private void Conectar(MayorVM? vm)
    {
        if (_vm is not null) _vm.Mensual.PropertyChanged -= CambioMensual;
        _vm = vm;
        if (vm is null) return;
        vm.Mensual.PropertyChanged += CambioMensual;
        PonerFilas();
        PonerCabeceras();
        AjustarSinMes();
    }

    private double _altoSinMes = 230;

    /// <summary>
    /// El panel de movimientos sin mes tiene el alto que le da el operador con el separador; sin movimientos sin mes no ocupa sitio,
    /// y al volver a haberlos recupera el alto que tenía.
    /// </summary>
    private void AjustarSinMes()
    {
        if (_vm is null) return;
        if (_vm.Mensual.HaySinMes)
        {
            if (FilaSinMes.Height.Value > 0) return;
            FilaSinMes.MinHeight = 90;
            FilaSinMes.Height = new GridLength(_altoSinMes);
        }
        else if (FilaSinMes.Height.Value > 0 || FilaSinMes.Height.IsStar)
        {
            if (FilaSinMes.ActualHeight > 0) _altoSinMes = FilaSinMes.ActualHeight;
            FilaSinMes.MinHeight = 0;
            FilaSinMes.Height = new GridLength(0);
        }
    }

    private void CambioMensual(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MensualVM.Filas)) PonerFilas();
        else if (e.PropertyName == nameof(MensualVM.EsCliente)) PonerCabeceras();
        else if (e.PropertyName == nameof(MensualVM.HaySinMes)) AjustarSinMes();
    }

    private void PonerCabeceras()
    {
        if (_vm is null) return;
        ColumnaCobrado.Header = _vm.Mensual.TituloCobrado;
        ColumnaUltimo.Header = _vm.Mensual.TituloUltimoCobro;
    }

    /// <summary>Pone las filas con el separador de año y conserva el mes seleccionado.</summary>
    private void PonerFilas()
    {
        if (_vm is null) return;
        var seleccion = (TablaMeses.SelectedItem as FilaMensualVM) is { } f ? (f.Mes.Mes, f.Movimiento?.Apunte.IdApunte) : ((DateTime, int?)?)null;
        var vista = new ListCollectionView(_vm.Mensual.Filas.ToList());
        vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaMensualVM.CabeceraAnio)));
        TablaMeses.ItemsSource = vista;
        if (seleccion is not { } sel) return;
        var volver = _vm.Mensual.Filas.FirstOrDefault(x => x.Mes.Mes == sel.Item1 && x.Movimiento?.Apunte.IdApunte == sel.Item2)
                     ?? _vm.Mensual.Filas.FirstOrDefault(x => x.EsMes && x.Mes.Mes == sel.Item1);
        if (volver is null) return;
        TablaMeses.SelectedItem = volver;
        TablaMeses.ScrollIntoView(volver);
    }

    private List<FilaMensualVM> Meses() => TablaMeses.SelectedItems.OfType<FilaMensualVM>().ToList();
    private List<FilaSinMesVM> SinMes() => TablaSinMes.SelectedItems.OfType<FilaSinMesVM>().ToList();

    private void Todos_Click(object sender, RoutedEventArgs e) { if (_vm is not null) _vm.Mensual.SoloIncidencias = false; }
    private void Incidencias_Click(object sender, RoutedEventArgs e) { if (_vm is not null) _vm.Mensual.SoloIncidencias = true; }

    private void IrAlMes(DateTime mes)
    {
        if (_vm?.Mensual.Mostrar(mes) is not { } fila) return;
        TablaMeses.SelectedItem = fila;
        TablaMeses.ScrollIntoView(fila);
        TablaMeses.Focus();
    }

    private void Celda_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CeldaMesVM c && c.Clave.Length > 0) IrAlMes(c.Mes);
    }

    private void Pendiente_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is PendienteMesVM p) IrAlMes(p.Mes);
    }

    private void Copiar_Click(object sender, RoutedEventArgs e) => Copiar(null);

    /// <summary>Copia al portapapeles los meses pendientes (o uno solo) y lo dice en la barra de avisos.</summary>
    private void Copiar(DateTime? mes)
    {
        if (_vm is null) return;
        var texto = _vm.Mensual.TextoReclamar(mes);
        if (texto.Length == 0) { _vm.Aviso("No hay nada pendiente que copiar."); return; }
        try
        {
            Clipboard.SetText(texto);
            _vm.Aviso(mes is { } m
                ? $"Copiado el pendiente de {CalculadoraMensual.NombreMes(m)}: pégalo donde lo necesites (Ctrl+V)."
                : $"Copiados {Formatos.Plural(_vm.Mensual.Resultado.PorReclamar.Count, "mes pendiente", "meses pendientes")}: pégalos donde los necesites (Ctrl+V).");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            _vm.Aviso("No he podido copiar: otro programa tiene ocupado el portapapeles. Vuelve a pulsar el botón.");
        }
    }

    private void Pinza_Clic(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FilaMensualVM { TieneMovimientos: true } f) AlternarDespues(f.Mes.Mes);
    }

    /// <summary>
    /// Despliega o pliega el mes cuando la tabla ha terminado de atender el clic: cambiar sus filas en mitad del clic la deja
    /// seleccionando una fila que ya no existe (ArgumentNullException «item»).
    /// </summary>
    private void AlternarDespues(DateTime mes) =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => _vm?.Mensual.Alternar(mes)));

    private static bool EnFila(object origen)
    {
        for (var d = origen as DependencyObject; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is DataGridRow) return true;
        return false;
    }

    private void TablaMeses_DobleClic(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null || !EnFila(e.OriginalSource) || TablaMeses.SelectedItem is not FilaMensualVM f) return;
        if (f.Movimiento is { } m) _ = _vm.VerAsientoAsync(m.Apunte.IdAsiento);
        else if (f.TieneMovimientos) AlternarDespues(f.Mes.Mes);
    }

    private void TablaMeses_Tecla(object sender, KeyEventArgs e)
    {
        if (_vm is null || e.Key is not (Key.Enter or Key.Space) || TablaMeses.SelectedItem is not FilaMensualVM f) return;
        if (f.Movimiento is { } m) _ = _vm.VerAsientoAsync(m.Apunte.IdAsiento);
        else if (f.TieneMovimientos) AlternarDespues(f.Mes.Mes);
        e.Handled = true;
    }

    private void TablaSinMes_DobleClic(object sender, MouseButtonEventArgs e)
    {
        if (_vm is not null && EnFila(e.OriginalSource) && TablaSinMes.SelectedItem is FilaSinMesVM f) _ = _vm.VerAsientoAsync(f.Apunte.IdAsiento);
    }

    private void AsignarPropuesto_Click(object sender, RoutedEventArgs e)
    {
        if (_vm is null || (sender as FrameworkElement)?.DataContext is not FilaSinMesVM { Movimiento: { MesPropuesto: { } mes, NumeroPropuesto: { } numero } } f) return;
        if (!_vm.PuedeEscribir) { _vm.Aviso(_vm.PorQueSoloConsulta); return; }
        _ = _vm.AsignarAMesAsync([f.Apunte], mes, numero);
    }

    // ---------- menús contextuales (solo la selección) ----------

    private void TablaMeses_Menu(object sender, ContextMenuEventArgs e)
    {
        if (_vm is null || TablaMeses.ContextMenu is not { } menu) return;
        var sel = Meses();
        if (sel.Count == 0) { e.Handled = true; return; }
        menu.Items.Clear();
        var movimientos = sel.Where(f => f.EsMovimiento).ToList();
        if (movimientos.Count == sel.Count) { MenuMovimientos(menu, movimientos); return; }
        if (movimientos.Count > 0 || sel.Count > 1)
        {
            menu.Items.Add(new MenuItem { Header = "Elige un solo mes, o solo movimientos", IsEnabled = false });
            return;
        }
        var f = sel[0];
        var mes = f.Mes;
        var nombre = CalculadoraMensual.NombreMes(mes.Mes, mayuscula: true);
        menu.Items.Add(new MenuItem
        {
            Header = mes.Estado == EstadoMes.SinFactura ? $"{nombre} · sin factura" : $"{nombre} · pendiente {Formatos.Importe(mes.Pendiente)}", IsEnabled = false, FontWeight = FontWeights.SemiBold
        });
        menu.Items.Add(Opcion(f.Desplegado ? "Plegar los movimientos" : "Ver los movimientos", "Icono.eye", () => _vm.Mensual.Alternar(mes.Mes), "Intro",
            "Muestra u oculta, debajo del mes, las facturas, los cobros y las devoluciones que lo forman", f.TieneMovimientos, "Este mes no tiene movimientos"));
        menu.Items.Add(Opcion("Copiar el mes pendiente", "Icono.doc", () => Copiar(mes.Mes), null,
            "Copia al portapapeles el pendiente de este mes, con su importe y su factura", mes.Pendiente > CalculadoraMayor.ToleranciaPendiente, "Este mes no tiene nada pendiente"));
        menu.Items.Add(Opcion("Ver en la vista Normal", "Icono.funnel", () => _vm.VerEnNormal(mes.Facturas), null,
            "Cambia a la vista Normal con solo los apuntes de las facturas de este mes; se vuelve a todo quitando la etiqueta", mes.Facturas.Count > 0, "Este mes no tiene facturas"));
        var factura = mes.Movimientos.FirstOrDefault(m => m.Tipo == TipoMovimientoMes.Factura);
        if (factura is not null && _vm.Enlaces is { } enlaces)
            foreach (var o in enlaces.Opciones(factura.Apunte.IdAsiento))
                menu.Items.Add(Opcion(o.Texto, "Icono.doc", () => _ = o.Hacer(), null, o.Ayuda, o.Habilitada, o.PorQueNo));
    }

    private void MenuMovimientos(ContextMenu menu, List<FilaMensualVM> sel)
    {
        var apuntes = sel.Select(f => f.Movimiento!.Apunte).ToList();
        var mes = sel[0].Mes.Mes;
        Cabecera(menu, apuntes, sel.Sum(f => f.Movimiento!.Importe));
        OpcionesAsiento(menu, apuntes);
        menu.Items.Add(new Separator());
        var hayFactura = sel.Any(f => f.Movimiento!.Tipo == TipoMovimientoMes.Factura);
        var variosMeses = sel.Select(f => f.Mes.Mes).Distinct().Count() > 1;
        var porQueNo = !_vm!.PuedeEscribir ? _vm.PorQueSoloConsulta
            : hayFactura ? "El mes de una factura es el de su fecha: no se cambia aquí"
            : variosMeses ? "Elige movimientos de un solo mes"
            : null;
        menu.Items.Add(SubmenuMeses("Cambiar de mes", apuntes, mes, porQueNo,
            "Pone a los movimientos el número de la factura de otro mes; quedan marcados como puestos a mano y en el historial del apunte"));
        menu.Items.Add(Opcion("Quitar del mes", "Icono.x", () => _ = _vm.QuitarDelMesAsync(apuntes, mes), null,
            "Deja los movimientos sin número de factura: pasan a «Movimientos sin mes»", porQueNo is null, porQueNo));
    }

    private void TablaSinMes_Menu(object sender, ContextMenuEventArgs e)
    {
        if (_vm is null || TablaSinMes.ContextMenu is not { } menu) return;
        var sel = SinMes();
        if (sel.Count == 0) { e.Handled = true; return; }
        menu.Items.Clear();
        var apuntes = sel.Select(f => f.Apunte).ToList();
        Cabecera(menu, apuntes, sel.Sum(f => f.Movimiento.Importe));
        OpcionesAsiento(menu, apuntes);
        menu.Items.Add(new Separator());
        var porQueNo = !_vm.PuedeEscribir ? _vm.PorQueSoloConsulta
            : sel.Any(f => f.Movimiento.Tipo == TipoMovimientoMes.Apertura) ? "El saldo de apertura no se asigna a un mes: añade el ejercicio anterior a los ejercicios de la vista"
            : null;
        if (sel is [{ Movimiento: { MesPropuesto: { } mes, NumeroPropuesto: { } numero } } una])
            menu.Items.Add(Opcion(una.TextoAsignar, "Icono.check", () => _ = _vm.AsignarAMesAsync(apuntes, mes, numero), null, una.AyudaAsignar, porQueNo is null, porQueNo));
        menu.Items.Add(SubmenuMeses("Asignar a un mes", apuntes, null, porQueNo,
            "Pone a los movimientos el número de la factura del mes elegido, como «Asignar número de factura…»; quedan marcados como puestos a mano"));
    }

    private void Cabecera(ContextMenu menu, List<ApunteMayor> apuntes, decimal importe) =>
        menu.Items.Add(new MenuItem
        {
            Header = apuntes.Count == 1 ? $"Asiento {apuntes[0].IdAsiento} · {Formatos.Importe(importe)}" : $"{apuntes.Count} movimientos · {Formatos.Importe(importe)}",
            IsEnabled = false, FontWeight = FontWeights.SemiBold
        });

    private void OpcionesAsiento(ContextMenu menu, List<ApunteMayor> apuntes)
    {
        var asientos = apuntes.Select(a => a.IdAsiento).Distinct().ToList();
        menu.Items.Add(Opcion("Ver asiento", "Icono.eye", () => _ = _vm!.VerAsientoAsync(asientos[0]), null, "Abre el asiento completo en solo lectura", asientos.Count == 1,
            "Elige movimientos de un solo asiento"));
        if (asientos.Count == 1 && _vm!.Enlaces is { } enlaces)
            foreach (var o in enlaces.Opciones(asientos[0]))
                menu.Items.Add(Opcion(o.Texto, o.Tipo == Asientos.TipoOpcionOrigen.IrLineaN43 ? "Icono.bank" : "Icono.doc", () => _ = o.Hacer(), null, o.Ayuda, o.Habilitada, o.PorQueNo));
    }

    /// <summary>Submenú con los meses que tienen factura (del más reciente al más antiguo), menos el actual.</summary>
    private MenuItem SubmenuMeses(string texto, List<ApunteMayor> apuntes, DateTime? actual, string? porQueNo, string ayuda)
    {
        var meses = _vm!.Mensual.Resultado.Meses.Where(m => m.Facturas.Count > 0 && m.Mes != actual).OrderByDescending(m => m.Mes).ToList();
        if (porQueNo is null && meses.Count == 0) porQueNo = "No hay otros meses con factura en los ejercicios de la vista";
        var it = new MenuItem { Header = texto, ToolTip = porQueNo ?? ayuda, IsEnabled = porQueNo is null };
        ToolTipService.SetShowOnDisabled(it, true);
        PonerIcono(it, "Icono.cal");
        if (porQueNo is not null) return it;
        foreach (var m in meses)
        {
            var mes = m;
            var hijo = new MenuItem
            {
                Header = $"{CalculadoraMensual.NombreMes(mes.Mes, mayuscula: true)} · factura {mes.Facturas[0]} · pendiente {Formatos.Importe(mes.Pendiente)}",
                FontWeight = mes.PorReclamar ? FontWeights.SemiBold : FontWeights.Normal
            };
            hijo.Click += (_, _) => _ = _vm.AsignarAMesAsync(apuntes, mes.Mes, mes.Facturas[0]);
            it.Items.Add(hijo);
        }
        return it;
    }

    private MenuItem Opcion(string texto, string icono, Action accion, string? atajo, string ayuda, bool activa = true, string? porQueNo = null)
    {
        var it = new MenuItem { Header = texto, InputGestureText = atajo ?? "", ToolTip = activa ? ayuda : porQueNo ?? ayuda, IsEnabled = activa };
        ToolTipService.SetShowOnDisabled(it, true);
        PonerIcono(it, icono);
        it.Click += (_, _) => accion();
        return it;
    }

    private void PonerIcono(MenuItem it, string icono)
    {
        if (TryFindResource(icono) is Geometry g)
            it.Icon = new System.Windows.Shapes.Path { Data = g, Style = TryFindResource("Icono.Trazo14") as Style };
    }
}
