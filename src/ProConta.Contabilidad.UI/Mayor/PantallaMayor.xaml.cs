using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Atajos;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Contabilidad.Mayor;
using ProConta.UI.Base.Formato;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>
/// Pantalla del Mayor (contabilidad/mayor), fiel al prototipo validado: recientes plegables, cabecera con la cuenta y los
/// ejercicios, vistas, filtros como etiquetas, tabla con el criterio global de columnas y separadores de ejercicio, totales
/// y selección en el pie, y todas las acciones en el menú contextual (regla del proyecto).
/// </summary>
public partial class PantallaMayor : UserControl
{
    private MayorVM? _vm;

    public PantallaMayor()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Conectar(e.NewValue as MayorVM);
        Loaded += (_, _) => { if (_vm is not null) _ = _vm.IniciarAsync(); };
        Tabla.Aviso += (_, t) => _vm?.Aviso(t);
        Tabla.OrdenFilasCambiado += (_, _) => AjustarAgrupacion();
        Tabla.PreviewMouseRightButtonDown += Tabla_ClicDerecho;
        // Teclas del catálogo de atajos (plataforma/atajos-de-teclado): imprimir en la pantalla; abrir, puntear, número de factura y quitar en la tabla.
        InputBindings.Add(new Atajo(OperativasPlataforma.Imprimir, new RelayCommand(Imprimir)));
        Tabla.InputBindings.Add(new Atajo(OperativasPlataforma.AbrirSeleccion,
            new ComandoDelegado(() => { if (Tabla.SelectedItem is FilaMayorVM f) _ = _vm!.VerAsientoAsync(f); }, () => _vm is not null && Tabla.SelectedItem is FilaMayorVM)) { Motivo = "selecciona una fila" });
        Tabla.InputBindings.Add(new Atajo("Mayor.Puntear",
            new ComandoDelegado(() => { var p = Seleccionadas(); _ = _vm!.PuntearAsync(p, !p.All(x => x.Punteado)); }, () => _vm is { PuedeEscribir: true } && Seleccionadas().Count > 0))
            { Motivo = "selecciona al menos una fila (y que tu perfil pueda escribir en el Mayor)" });
        Tabla.InputBindings.Add(new Atajo("Mayor.AsignarDocumento",
            new ComandoDelegado(() => _ = _vm!.AsignarNumeroAsync(Seleccionadas()), () => _vm is { PuedeEscribir: true } && Seleccionadas().Count > 0))
            { Motivo = "selecciona al menos una fila (y que tu perfil pueda escribir en el Mayor)" });
        // Operativas del menú contextual sin tecla por defecto: el operador les puede dar una en Parámetros y tablas › Atajos de teclado.
        Tabla.InputBindings.Add(new Atajo("Mayor.VerHistorial",
            new ComandoDelegado(() => _ = _vm!.VerHistorialAsync(Seleccionadas()[0]), () => _vm is not null && Seleccionadas() is [{ Fila.NumeroApuntes: 1 }]))
            { Motivo = "elige una sola fila de la vista Normal: el historial es de un apunte" });
        Tabla.InputBindings.Add(new Atajo("Mayor.BuscarFactura",
            new ComandoDelegado(() => _ = _vm!.BuscarFacturasAsync(Facturas()), () => _vm is not null && Facturas().Count > 0)) { Motivo = "las filas seleccionadas no tienen número de factura" });
        Tabla.InputBindings.Add(new Atajo("Mayor.FiltrarFactura",
            new ComandoDelegado(() => _vm!.FiltrarFacturas(Facturas()), () => _vm is not null && Facturas().Count > 0)) { Motivo = "las filas seleccionadas no tienen número de factura" });
        Tabla.InputBindings.Add(new Atajo("Mayor.CambiarConcepto",
            new ComandoDelegado(() => _ = _vm!.CambiarConceptoAsync(Seleccionadas()), () => PuedeCambiarApuntes()))
            { Motivo = "selecciona filas de un ejercicio abierto (y que tu perfil pueda escribir en el Mayor)" });
        Tabla.InputBindings.Add(new Atajo("Mayor.CambiarSubcuenta",
            new ComandoDelegado(() => _ = _vm!.CambiarCuentaAsync(Seleccionadas()), () => PuedeCambiarApuntes()))
            { Motivo = "selecciona filas de un ejercicio abierto (y que tu perfil pueda escribir en el Mayor)" });
        Tabla.InputBindings.Add(new Atajo("Mayor.ModificarAsiento",
            new ComandoDelegado(() => _vm!.ModificarAsiento!(Seleccionadas()[0].Asiento),
                () => _vm is { PuedeEscribir: true, ModificarAsiento: not null } && Seleccionadas() is [{ Fila.EjercicioCerrado: false } f] && f.Fila.Ejercicio == _vm.EjercicioTrabajo))
            { Motivo = "elige una sola fila de un asiento del ejercicio de trabajo, no cerrado" });
        Tabla.InputBindings.Add(new Atajo("Mayor.QuitarCuenta",
            new ComandoDelegado(() => _vm!.Quitar(Seleccionadas()), () => _vm is not null && Seleccionadas().Count > 0)));
    }

    private void Conectar(MayorVM? vm)
    {
        if (_vm is not null) _vm.PropertyChanged -= CambioVM;
        _vm = vm;
        if (vm is null) return;
        vm.PropertyChanged += CambioVM;
        Tabla.TituloExportacion = vm.Titulo;
        PonerFilas();
    }

    private void CambioVM(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MayorVM.Filas)) PonerFilas();
        else if (e.PropertyName == nameof(MayorVM.Titulo) && _vm is not null) Tabla.TituloExportacion = _vm.Titulo;
        else if (e.PropertyName == nameof(MayorVM.CuentasVista)) MarcarCuentasTercero();
    }

    /// <summary>
    /// Pone las filas conservando el orden elegido por el operador. En orden de fecha (el de fábrica) se agrupan por ejercicio
    /// con su separador; al ordenar por otra columna los separadores desaparecen y cada fila conserva su saldo por fecha.
    /// </summary>
    private void PonerFilas()
    {
        if (_vm is null) return;
        var anterior = Tabla.ItemsSource is ICollectionView v ? v.SortDescriptions.ToList() : [];
        // Tras puntear o numerar se vuelve a leer la vista: la selección se conserva por la clave de la fila.
        var seleccion = Seleccionadas().Select(f => f.Fila.Clave).ToHashSet(StringComparer.Ordinal);
        var actual = (Tabla.CurrentItem as FilaMayorVM)?.Fila.Clave;
        var columnaActual = Tabla.CurrentColumn;
        var teniaFoco = Tabla.IsKeyboardFocusWithin;
        var vista = new ListCollectionView(_vm.Filas.ToList());
        foreach (var s in anterior) vista.SortDescriptions.Add(s);
        if (anterior.Count == 0) vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaMayorVM.CabeceraEjercicio)));
        Tabla.ItemsSource = vista;
        foreach (var c in Tabla.Columns)
        {
            var s = anterior.FirstOrDefault(x => x.PropertyName == c.SortMemberPath);
            c.SortDirection = s.PropertyName is null ? null : s.Direction;
        }
        if (seleccion.Count == 0) return;
        var volver = _vm.Filas.Where(f => seleccion.Contains(f.Fila.Clave)).ToList();
        foreach (var f in volver) Tabla.SelectedItems.Add(f);
        if (volver.Count == 0) return;
        var foco = volver.FirstOrDefault(f => f.Fila.Clave == actual) ?? volver[0];
        Tabla.ScrollIntoView(foco);
        if (!teniaFoco) return;
        // El foco vuelve a la celda en que estaba, para poder encadenar F4.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            var columna = columnaActual ?? Tabla.Columns.FirstOrDefault(c => c.Visibility == Visibility.Visible);
            if (columna is null) return;
            Tabla.CurrentCell = new DataGridCellInfo(foco, columna);
            Tabla.UpdateLayout();
            if (Tabla.ItemContainerGenerator.ContainerFromItem(foco) is DataGridRow fila &&
                columna.GetCellContent(fila)?.Parent is DataGridCell celda) celda.Focus();
            else Tabla.Focus();
        }));
    }

    private void AjustarAgrupacion()
    {
        if (Tabla.ItemsSource is not ListCollectionView v) return;
        using (v.DeferRefresh())
        {
            v.GroupDescriptions.Clear();
            if (v.SortDescriptions.Count == 0) v.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaMayorVM.CabeceraEjercicio)));
        }
    }

    private List<FilaMayorVM> Seleccionadas() => Tabla.SelectedItems.OfType<FilaMayorVM>().ToList();

    /// <summary>Números de factura (normalizados, sin repetir) de las filas seleccionadas.</summary>
    private List<string> Facturas() => Seleccionadas().Select(f => f.Fila.FacturaNormalizada).Where(x => x.Length > 0).Distinct().ToList();

    /// <summary>Si se puede cambiar el concepto o la subcuenta de la selección: perfil que escribe y ningún ejercicio cerrado.</summary>
    private bool PuedeCambiarApuntes() => _vm is { PuedeEscribir: true } && Seleccionadas() is { Count: > 0 } sel && !sel.Any(f => f.Fila.EjercicioCerrado);

    private void Tabla_SelectionChanged(object sender, SelectionChangedEventArgs e) => _vm?.Seleccion(Seleccionadas());

    private void Tabla_ClicDerecho(object sender, MouseButtonEventArgs e)
    {
        if (Ascendiente<DataGridRow>(e.OriginalSource as DependencyObject) is { } fila && !fila.IsSelected)
        {
            Tabla.SelectedItems.Clear();
            fila.IsSelected = true;
        }
    }

    private void Tabla_DobleClic(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null) return;
        var celda = Ascendiente<DataGridCell>(e.OriginalSource as DependencyObject);
        if (celda?.DataContext is not FilaMayorVM fila) return;
        var clave = celda.Column is null ? null : ProConta.UI.Base.Tablas.TablaProConta.ClaveDe(celda.Column);
        if (clave is "cp" or "cpd")
        {
            if (fila.Fila.CuentasContrapartida.Count == 1) { _ = _vm.IrACuentaAsync(fila.Fila.CuentasContrapartida[0]); e.Handled = true; return; }
            if (fila.Fila.CuentasContrapartida.Count > 1)
            {
                _vm.Aviso("Esta fila tiene varias contrapartidas: elige a cuál ir con el clic derecho, «Ir a la contrapartida».");
                return;
            }
        }
        _ = _vm.VerAsientoAsync(fila);
        e.Handled = true;
    }

    // ---------- menú contextual de las filas ----------

    private void Tabla_MenuContextual(object sender, ContextMenuEventArgs e)
    {
        if (_vm is null || Tabla.ContextMenu is not { } menu) return;
        var sel = Seleccionadas();
        if (sel.Count == 0) { e.Handled = true; return; }
        menu.Items.Clear();
        var una = sel.Count == 1 ? sel[0] : null;
        var cabecera = una is not null
            ? $"Asiento {una.Asiento} · {Formatos.Importe(una.Debe - una.Haber)}"
            : $"{sel.Count} filas · {Formatos.Importe(sel.Sum(f => f.Debe - f.Haber))}";
        menu.Items.Add(new MenuItem { Header = cabecera, IsEnabled = false, FontWeight = FontWeights.SemiBold });

        menu.Items.Add(Opcion("Ver asiento", "Icono.eye", () => _ = _vm.VerAsientoAsync(sel[0]), CatalogoAtajos.Actual.Tecla(OperativasPlataforma.AbrirSeleccion),
            una is not null ? "Abre el asiento completo en solo lectura" : "Abre el asiento de la primera fila seleccionada en solo lectura"));
        // Opciones de origen del asiento, las de su tipo (contabilidad/pantalla-de-asientos 2026-12-04 10:57): con filas de un solo asiento.
        var idsAsiento = sel.Select(f => f.Fila.IdAsiento).Distinct().ToList();
        if (_vm.Enlaces is { } enlaces)
        {
            if (idsAsiento.Count == 1)
                foreach (var o in enlaces.Opciones(idsAsiento[0]))
                    menu.Items.Add(Opcion(o.Texto, IconoOrigen(o.Tipo), () => _ = o.Hacer(), CatalogoAtajos.Actual.Tecla(AtajoOrigen(o.Tipo)), o.Ayuda, o.Habilitada, o.PorQueNo));
            else
                menu.Items.Add(Opcion("Ir al origen del asiento", "Icono.doc", () => { }, null, "Ver la factura, ir a la línea N43 o al proceso del asiento de la fila",
                    false, "Elige filas de un solo asiento"));
        }
        menu.Items.Add(Opcion("Ver historial del apunte", "Icono.hist", () => _ = _vm.VerHistorialAsync(sel[0]), CatalogoAtajos.Actual.Tecla("Mayor.VerHistorial"),
            "Cambios guardados del apunte: fecha, operador, motivo, campo, antes y después", una is not null && una.Fila.NumeroApuntes == 1,
            "Elige una sola fila de la vista Normal: el historial es de un apunte"));
        menu.Items.Add(IrAContrapartida(una));
        menu.Items.Add(new Separator());

        var facturas = sel.Select(f => f.Fila.FacturaNormalizada).Where(x => x.Length > 0).Distinct().ToList();
        var sinFactura = "Las filas seleccionadas no tienen número de factura";
        menu.Items.Add(Opcion(facturas.Count == 1 ? $"Buscar la factura {facturas[0]} en todas las cuentas" : "Buscar estas facturas en todas las cuentas", "Icono.search",
            () => _ = _vm.BuscarFacturasAsync(facturas), CatalogoAtajos.Actual.Tecla("Mayor.BuscarFactura"),
            "Muestra los apuntes de la factura en todas las cuentas de los ejercicios elegidos (F2024001 y 2024001 son la misma); se vuelve quitando la etiqueta",
            facturas.Count > 0, sinFactura));
        menu.Items.Add(Opcion(facturas.Count == 1 ? $"Filtrar por la factura {facturas[0]}" : "Filtrar por estas facturas", "Icono.funnel",
            () => _vm.FiltrarFacturas(facturas), CatalogoAtajos.Actual.Tecla("Mayor.FiltrarFactura"), "Deja solo las filas de la factura en las cuentas de la vista; el saldo pasa a ser parcial", facturas.Count > 0, sinFactura));
        menu.Items.Add(Proxima($"Buscar {Formatos.Importe(Math.Abs(sel.Sum(f => f.Debe - f.Haber)))} en Norma 43", "Icono.bank",
            "Llega con las pantallas de Norma 43: buscará el importe de la selección en las líneas del extracto de la cuenta"));
        menu.Items.Add(new Separator());

        var escribe = _vm.PuedeEscribir;
        var soloConsulta = _vm.PorQueSoloConsulta;
        var todosPunteados = sel.All(f => f.Punteado);
        menu.Items.Add(Opcion(todosPunteados ? "Quitar el punteo" : "Puntear", "Icono.check", () => _ = _vm.PuntearAsync(sel, !todosPunteados), CatalogoAtajos.Actual.Tecla("Mayor.Puntear"),
            todosPunteados ? "Quita el punteo de los apuntes de la selección" : "Puntea los apuntes de la selección (también en asientos automáticos y en ejercicios cerrados); queda en su historial",
            escribe, soloConsulta));
        menu.Items.Add(Opcion("Asignar número de factura…", "Icono.doc", () => _ = _vm.AsignarNumeroAsync(sel), CatalogoAtajos.Actual.Tecla("Mayor.AsignarDocumento"),
            "Pone el número de factura a los apuntes de la selección, para que se agrupen con su factura; también en automáticos y cerrados", escribe, soloConsulta));
        var automaticos = sel.Any(f => f.Fila.EsAutomatico);
        var cerrados = sel.Any(f => f.Fila.EjercicioCerrado);
        var porQueNoCambiar = !escribe ? soloConsulta : cerrados ? "Hay filas de un ejercicio cerrado: sus apuntes son de solo consulta" : null;
        menu.Items.Add(Opcion("Cambiar el concepto…", "Icono.edit", () => _ = _vm.CambiarConceptoAsync(sel), CatalogoAtajos.Actual.Tecla("Mayor.CambiarConcepto"),
            "Cambia el concepto de los apuntes de la selección, también de asientos automáticos (si se regenera su origen, vuelve el original), con su motivo en el historial",
            porQueNoCambiar is null, porQueNoCambiar));
        // Un solo «Cambiar la subcuenta…» con un paso previo que elige el lado (la cuenta del Mayor o la contrapartida); el banco de
        // los automáticos y las líneas de IVA de las facturas siguen sin cambiarse (contabilidad/mayor 2026-11-28 20:30).
        menu.Items.Add(Opcion("Cambiar la subcuenta…", "Icono.swap", () => _ = _vm.CambiarCuentaAsync(sel), CatalogoAtajos.Actual.Tecla("Mayor.CambiarSubcuenta"),
            "Pasa a otra subcuenta los apuntes de la selección: primero eliges si cambias la cuenta del Mayor o la contrapartida; pide el motivo y queda en el historial" +
            (automaticos ? ". En los asientos automáticos, la factura o la línea del banco de origen se actualiza con la cuenta nueva" : ""),
            porQueNoCambiar is null, porQueNoCambiar));
        var porQueNoCentro = porQueNoCambiar ?? (_vm.PuedeAsignarCentro ? null : "Este Mayor no tiene los centros de coste a mano");
        menu.Items.Add(Opcion("Asignar centro de coste…", "Icono.layers", () => _ = _vm.AsignarCentroAsync(sel), null,
            "Pone o quita el centro de coste de los apuntes de la selección (en las vistas agrupadas, de todos los de la fila), también en automáticos y en trimestres cerrados; " +
            "en una factura, solo de la misma actividad de IVA. Pide el motivo y queda en el historial",
            porQueNoCentro is null, porQueNoCentro));
        menu.Items.Add(new Separator());
        var cuentasSel = sel.Select(f => f.Cuenta).Distinct().ToList();
        var importeSel = sel.Sum(f => f.Debe - f.Haber);
        menu.Items.Add(Opcion("Nuevo asiento manual…", "Icono.plus", () => _vm.NuevoAsiento!(cuentasSel.Count == 1 ? cuentasSel[0] : null, importeSel), null,
            cuentasSel.Count == 1
                ? $"Abre un asiento nuevo con la cuenta {cuentasSel[0]} y {Formatos.Importe(Math.Abs(importeSel))} al lado contrario, para dejar a cero la selección; añade la contrapartida"
                : "Abre un asiento nuevo con el importe de la selección; elige tú las cuentas",
            escribe && _vm.NuevoAsiento is not null, !escribe ? soloConsulta : "Esta pantalla no puede crear asientos"));
        var unApunte = una is not null && una.Fila.NumeroApuntes == 1;
        var unaCuenta = cuentasSel.Count == 1;
        menu.Items.Add(Opcion("Asistente de corrección…", "Icono.wand",
            () => _vm.AsistenteCorreccion!(unApunte ? una!.Fila.IdsApunte[0] : null, unaCuenta ? cuentasSel[0] : null), null,
            unApunte
                ? "Propone el asiento que corrige este apunte, su asiento o el saldo de su subcuenta con una plantilla (anular, rehacer con otra cuenta, pagar por tesorería o por un socio, pasar el saldo, ajustar contra la 113), con su vista previa"
                : "Propone el asiento que corrige el saldo de esta subcuenta con una plantilla (pasar el saldo a otra cuenta, ajustar el saldo inicial contra la 113), con su vista previa",
            escribe && (unApunte || unaCuenta) && _vm.AsistenteCorreccion is not null,
            !escribe ? soloConsulta : !unaCuenta ? "Elige un apunte, o filas de una sola cuenta" : "Esta pantalla no puede crear asientos"));
        var modificable = una is not null && !una.Fila.EjercicioCerrado && una.Fila.Ejercicio == _vm.EjercicioTrabajo;
        menu.Items.Add(Opcion("Modificar el asiento…", "Icono.edit", () => _vm.ModificarAsiento!(una!.Asiento), CatalogoAtajos.Actual.Tecla("Mayor.ModificarAsiento"),
            una is { Fila.EsAutomatico: true }
                ? "Abre el asiento automático de esta fila para corregir sus cuentas e importes, salvo los apuntes de la 572 y, en las facturas, el IVA y los importes; pide el motivo"
                : "Abre el asiento de esta fila en la pantalla de asiento manual para cambiarlo, con su motivo en el historial",
            escribe && modificable && _vm.ModificarAsiento is not null,
            !escribe ? soloConsulta : una is null ? "Elige una sola fila"
            : una.Fila.EjercicioCerrado ? "El asiento es de un ejercicio cerrado: solo se consulta"
            : una.Fila.Ejercicio != _vm.EjercicioTrabajo ? $"El asiento es del ejercicio {una.Fila.Ejercicio}: cámbialo con ese ejercicio de trabajo, o corrígelo aquí con «Asistente de corrección…»"
            : "Esta pantalla no puede modificar asientos"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Opcion("Quitar de la vista", "Icono.hide", () => _vm.Quitar(sel), CatalogoAtajos.Actual.Tecla("Mayor.QuitarCuenta"),
            "Quita las filas solo de la vista (no se borra nada) y recalcula el saldo; se recuperan quitando la etiqueta"));
        menu.Items.Add(Opcion("Copiar las filas", "Icono.copy", () => ApplicationCommands.Copy.Execute(null, Tabla), "Ctrl+C", "Copia las filas seleccionadas para pegarlas en Excel"));
    }

    // Imprimir y exportar no actúan sobre las filas seleccionadas: son botones de la cabecera (contabilidad/mayor 2026-11-14 21:50).
    private void Imprimir_Click(object sender, RoutedEventArgs e) => Imprimir();

    /// <summary>La vista Mensual todavía no se imprime ni se exporta: lo dice y propone qué hacer.</summary>
    private bool AvisarSiMensual()
    {
        if (_vm is not { EsMensual: true }) return false;
        _vm.Aviso("La vista Mensual todavía no se imprime ni se exporta. Usa «Copiar meses pendientes» o cambia a la vista Normal o Compacto para imprimir o exportar.");
        return true;
    }

    private void Exportar_Click(object sender, RoutedEventArgs e)
    {
        if (AvisarSiMensual()) return;
        if (Tabla.Items.Count == 0) { _vm?.Aviso("No hay filas que exportar: elige una cuenta o quita los filtros."); return; }
        Tabla.ExportarAExcel();
    }

    private MenuItem IrAContrapartida(FilaMayorVM? una)
    {
        var cuentas = una?.Fila.CuentasContrapartida ?? [];
        if (cuentas.Count <= 1)
            return Opcion(cuentas.Count == 1 ? $"Ir a la contrapartida {cuentas[0]}" : "Ir a la contrapartida", "Icono.go",
                () => _ = _vm!.IrACuentaAsync(cuentas[0]), null, "Abre el mayor de la subcuenta de destino (también con doble clic en la contrapartida)",
                cuentas.Count == 1, una is null ? "Elige una sola fila" : "Esta fila no tiene contrapartida (es una apertura o solo tiene IVA)");
        var it = new MenuItem { Header = "Ir a la contrapartida", ToolTip = "Esta fila tiene varias contrapartidas: elige cuál" };
        PonerIcono(it, "Icono.go");
        foreach (var c in cuentas)
        {
            var cuenta = c;
            var nombre = _vm!.Sesion.Nombre(cuenta);
            it.Items.Add(Opcion(nombre.Length > 0 ? $"{cuenta} {nombre}" : cuenta, "Icono.go", () => _ = _vm.IrACuentaAsync(cuenta), null, "Abre el mayor de " + cuenta));
        }
        return it;
    }

    private static string IconoOrigen(Asientos.TipoOpcionOrigen tipo) => tipo switch
    {
        Asientos.TipoOpcionOrigen.IrLineaN43 => "Icono.bank",
        Asientos.TipoOpcionOrigen.VerFactura => "Icono.doc",
        _ => "Icono.eye",
    };

    private static string AtajoOrigen(Asientos.TipoOpcionOrigen tipo) => tipo switch
    {
        Asientos.TipoOpcionOrigen.VerFactura => "Mayor.VerFactura",
        Asientos.TipoOpcionOrigen.IrFactura => "Mayor.IrFactura",
        Asientos.TipoOpcionOrigen.IrLineaN43 => "Mayor.VerLineaN43",
        Asientos.TipoOpcionOrigen.IrNominas => "Mayor.IrNominas",
        _ => "Mayor.IrProceso",
    };

    private MenuItem Opcion(string texto, string icono, Action accion, string? atajo, string ayuda, bool activa = true, string? porQueNo = null)
    {
        var it = new MenuItem { Header = texto, InputGestureText = atajo ?? "", ToolTip = activa ? ayuda : porQueNo ?? ayuda, IsEnabled = activa };
        ToolTipService.SetShowOnDisabled(it, true);
        PonerIcono(it, icono);
        it.Click += (_, _) => accion();
        return it;
    }

    /// <summary>Acción que llega con un nodo aún no construido: se ve desactivada y su ayuda dice cuándo llega.</summary>
    private MenuItem Proxima(string texto, string icono, string cuando, string? atajo = null)
    {
        var it = new MenuItem { Header = texto, InputGestureText = atajo ?? "", ToolTip = cuando, IsEnabled = false };
        ToolTipService.SetShowOnDisabled(it, true);
        PonerIcono(it, icono);
        return it;
    }

    private void PonerIcono(MenuItem it, string icono)
    {
        if (TryFindResource(icono) is Geometry g)
            it.Icon = new System.Windows.Shapes.Path { Data = g, Style = TryFindResource("Icono.Trazo14") as Style };
    }

    private void Imprimir()
    {
        if (AvisarSiMensual()) return;
        if (_vm is null) return;
        if (Tabla.Items.Count == 0) { _vm.Aviso("No hay filas que imprimir: elige una cuenta o quita los filtros."); return; }
        ImpresionMayor.Imprimir(Tabla, _vm.Titulo, _vm.DescripcionVista(),
            $"{_vm.TextoRecuento} · Debe {_vm.TotalDebe} · Haber {_vm.TotalHaber} · Saldo {_vm.TotalSaldo}" + (_vm.AvisoParcial is { } p ? " · " + p : ""), _vm.Aviso);
    }

    // ---------- recientes ----------

    private void Recientes_Clic(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null || Ascendiente<ButtonBase>(e.OriginalSource as DependencyObject) is not null) return;
        _ = _vm.VerRecientesAsync(ListaRecientes.SelectedItems.OfType<CuentaReciente>().ToList());
    }

    private void Recientes_Tecla(object sender, KeyEventArgs e)
    {
        if (_vm is null) return;
        if (e.Key == Key.Delete)
        {
            foreach (var r in ListaRecientes.SelectedItems.OfType<CuentaReciente>().ToList()) _vm.QuitarReciente(r);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            _ = _vm.VerRecientesAsync(ListaRecientes.SelectedItems.OfType<CuentaReciente>().ToList());
            e.Handled = true;
        }
    }

    // ---------- subcuentas del tercero (embebido) ----------

    private void CuentasTercero_Clic(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null) return;
        _ = _vm.VerCuentasTerceroAsync(ListaCuentasTercero.SelectedItems.OfType<CuentaTercero>().ToList());
    }

    private void CuentasTercero_Tecla(object sender, KeyEventArgs e)
    {
        if (_vm is null || e.Key != Key.Enter) return;
        _ = _vm.VerCuentasTerceroAsync(ListaCuentasTercero.SelectedItems.OfType<CuentaTercero>().ToList());
        e.Handled = true;
    }

    /// <summary>El panel marca las subcuentas que forman la vista: todas al abrir, ninguna al navegar a una contrapartida que no es del tercero.</summary>
    private void MarcarCuentasTercero()
    {
        if (_vm is null || !_vm.Embebido) return;
        var vista = _vm.CuentasVista;
        if (ListaCuentasTercero.SelectedItems.OfType<CuentaTercero>().Select(c => c.Codigo).SequenceEqual(vista)) return;
        ListaCuentasTercero.SelectedItems.Clear();
        foreach (var c in _vm.CuentasFijas.Where(c => vista.Contains(c.Codigo))) ListaCuentasTercero.SelectedItems.Add(c);
    }

    // ---------- ejercicios ----------

    private void BotonEjercicios_Click(object sender, RoutedEventArgs e) => PopupEjercicios.IsOpen = true;

    private void Cuadre_Click(object sender, RoutedEventArgs e) => _ = _vm?.EditarCuadreAsync();

    private void PopupEjercicios_Closed(object? sender, EventArgs e) => _vm?.AplicarEjerciciosCommand.Execute(null);

    private static T? Ascendiente<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null && o is not T)
            o = o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        return o as T;
    }

    private sealed class RelayCommand(Action accion) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => accion();
    }
}
