using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Contabilidad.UI;

/// <summary>
/// Modo «apunte» de la ventana de cuentas (<see cref="VentanaCuentas"/>; contabilidad/cuenta-contable 2026-11-06 y
/// contabilidad/cuenta-contable/unificar-buscadores): búsqueda, casillas del filtro de grupos y «Solo con saldo», tabla con código,
/// nombre, descripción, centro de coste por defecto, saldo inicial y saldo actual del ejercicio de trabajo, y «Crear subcuenta…» en
/// dos pasos (cuenta de 3 a 6 cifras y, después, código, nombre, descripción y centro de coste).
/// </summary>
public static class DialogoCuentas
{
    /// <summary>
    /// Abre la ventana de cuentas en modo «apunte» y devuelve la cuenta elegida (o la creada), o null si se cancela: las subcuentas
    /// del plan del ejercicio de trabajo con sus saldos guardados, las casillas del filtro de grupos de la pantalla y «Solo con saldo»,
    /// y «Crear subcuenta…».
    /// </summary>
    public static CuentaContable? Elegir(Window? propietario, BuscadorCuentasVM vm, string titulo = "Buscar cuenta")
    {
        var v = new VentanaCuentas(propietario, titulo, vm, "cuentas.buscador",
            "Código (628.11 = 6280011) o parte del nombre o de la descripción; separa criterios con «;» para que se cumplan todos (6;agua: grupo 6 con «agua» en el nombre o la descripción); ↓ para ir a la lista, Intro para elegir",
            nameof(BuscadorCuentasVM.Texto), 0, nameof(BuscadorCuentasVM.Estado), nameof(BuscadorCuentasVM.Filas));
        v.Casilla(vm.TextoGrupos, nameof(BuscadorCuentasVM.SoloGrupos), vm.AyudaGrupos, visible: vm.HayGrupos);
        v.Casilla("Solo con saldo", nameof(BuscadorCuentasVM.SoloConSaldo), "Deja solo las subcuentas con saldo actual distinto de cero en el ejercicio de trabajo");
        v.Tabla.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            new System.Windows.Data.Binding(nameof(BuscadorCuentasVM.FilaSeleccionada)) { Mode = System.Windows.Data.BindingMode.TwoWay });
        v.ColumnasComunes("Centro de coste por defecto de la subcuenta: el que se propone en sus apuntes");
        v.Importe("Saldo inicial", nameof(FilaBuscadorCuenta.SaldoInicial), 120, "sini", "Saldo de apertura de la subcuenta en el ejercicio de trabajo", ceroVacio: true);
        v.Importe("Saldo actual", nameof(FilaBuscadorCuenta.SaldoActual), 120, "sact", "Saldo de la subcuenta hoy en el ejercicio de trabajo, con la apertura y todos sus apuntes", ceroVacio: true);

        CuentaContable? elegida = null;
        var dialogo = v.Dialogo;
        var elegir = new Button { Content = "Elegir", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Elige la cuenta seleccionada (también doble clic o Intro)" };
        var crear = new Button { Content = "Crear subcuenta…", Style = (Style)dialogo.FindResource("Boton.Fantasma"), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Da de alta una subcuenta nueva en el ejercicio de trabajo" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin elegir" };
        void Aceptar() { if (vm.Seleccionada is { } c) { elegida = c; dialogo.DialogResult = true; } }
        v.Aceptar = Aceptar;
        elegir.Click += (_, _) => Aceptar();
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        crear.Click += (_, _) =>
        {
            if (CrearSubcuenta(dialogo, vm) is { } nueva) { elegida = nueva; dialogo.DialogResult = true; }
        };
        v.Botones(cancelar, crear, elegir);

        // La fila elegida por el modelo (al filtrar, la que coincide con el código escrito) se ve en la tabla.
        void AlCambiar(object? _, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(BuscadorCuentasVM.FilaSeleccionada) && vm.FilaSeleccionada is { } f) v.Tabla.ScrollIntoView(f);
        }
        vm.PropertyChanged += AlCambiar;
        dialogo.Loaded += async (_, _) =>
        {
            try { await vm.CargarAsync(); }
            catch (Exception ex) { v.Estado.Text = FallosLectura.Leer(ex, "leer el plan de cuentas", "Cancelar y vuelve a abrir el buscador"); }
        };
        try
        {
            return v.Mostrar() ? elegida : null;
        }
        finally
        {
            vm.PropertyChanged -= AlCambiar;
        }
    }

    /// <summary>Elemento de los desplegables del asistente: el texto (también para filtrar) y lo que se muestra.</summary>
    private sealed record Opcion<T>(T? Valor, string Texto, string? Detalle = null)
    {
        public override string ToString() => Detalle is { Length: > 0 } d ? $"{Texto} · {d}" : Texto;
    }

    private static DataTemplate PlantillaOpcion<T>(Brush apagado) => PlantillaCodigo.Crear(o =>
    {
        var op = (Opcion<T>)o!;
        var p = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        p.Children.Add(new TextBlock { Text = op.Texto, TextTrimming = TextTrimming.CharacterEllipsis });
        if (op.Detalle is { Length: > 0 } d) p.Children.Add(new TextBlock { Text = d, Foreground = apagado, TextTrimming = TextTrimming.CharacterEllipsis });
        return p;
    });

    /// <summary>
    /// «Crear subcuenta» en dos pasos: primero la cuenta (de 3 a 6 cifras) en un desplegable con código, nombre y descripción
    /// (propuesta: la de la seleccionada) y después el código (el siguiente libre, editable), el nombre, la descripción y el
    /// centro de coste por defecto. Si la cuenta no está en el plan, «Nueva cuenta…» la da de alta antes (código, nombre y
    /// descripción; contabilidad/cuenta-contable 2026-11-30) y sigue con el paso 2. Devuelve la subcuenta creada o null.
    /// </summary>
    private static CuentaContable? CrearSubcuenta(Window propietario, BuscadorCuentasVM vm)
    {
        var dialogo = new DialogoProConta { Title = "Crear subcuenta", Owner = propietario, Width = 760, MinWidth = 480, SizeToContent = SizeToContent.Height, Redimensionable = true };
        var apagado = (Brush)dialogo.FindResource("Pincel.Apagado");
        var rojo = (Brush)dialogo.FindResource("Pincel.RojoError");
        var estiloMono = (Style)dialogo.FindResource("Campo.Mono");
        TextBlock Etiqueta(string texto) => new() { Text = texto, Foreground = apagado, Margin = new Thickness(0, 8, 0, 2) };

        // Paso 1: la cuenta.
        var explicacionCuenta = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = $"¿En qué cuenta (XXX, XXXX…) va la subcuenta? Se dará de alta en el ejercicio {vm.Ejercicio}." };
        var padres = vm.CuentasPadre.Select(c => new Opcion<CuentaContable>(c, $"{c.Codigo} · {c.Nombre}", c.Descripcion)).ToList();
        var cuenta = new ComboBox
        {
            ItemsSource = padres, ItemTemplate = PlantillaOpcion<CuentaContable>(apagado), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = "Cuenta del ejercicio (de 3 a 6 cifras); escribe parte del código, del nombre o de la descripción para filtrar la lista",
        };
        // El estilo común fija la altura de los elementos (una línea); aquí llevan nombre y descripción.
        cuenta.ItemContainerStyle = new Style(typeof(ComboBoxItem), dialogo.TryFindResource(typeof(ComboBoxItem)) as Style)
        {
            Setters = { new Setter(FrameworkElement.HeightProperty, double.NaN), new Setter(FrameworkElement.MinHeightProperty, 28d), new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)) },
        };
        ComboFiltro.SetActivo(cuenta, true);
        cuenta.SelectedItem = padres.FirstOrDefault(p => p.Valor!.Codigo == vm.CuentaPropuesta);
        var sinCuentas = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = apagado, Margin = new Thickness(0, 6, 0, 0),
            Text = vm.HayGrupos && vm.SoloGrupos ? $"No hay cuentas (XXX, XXXX…) del {vm.TextoGrupos.ToLowerInvariant().Replace("solo ", "")} en el ejercicio. Quita «{vm.TextoGrupos}» en el buscador o pulsa «Nueva cuenta…»."
                : "No hay cuentas (XXX, XXXX…) en el ejercicio. Pulsa «Nueva cuenta…» para darla de alta.",
            Visibility = padres.Count == 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        var noEsta = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Foreground = apagado, Margin = new Thickness(0, 6, 0, 0),
            Text = "¿No está la cuenta en la lista (por ejemplo, la 4759)? Pulsa «Nueva cuenta…» para darla de alta en el plan.",
        };
        var paso1 = new StackPanel { Children = { explicacionCuenta, Etiqueta("Cuenta"), cuenta, sinCuentas, noEsta } };

        // Paso «Nueva cuenta»: alta de la cuenta de agrupación que falta en el plan (contabilidad/cuenta-contable 2026-11-30).
        var explicacionNueva = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = $"Nueva cuenta (de 3 a 6 cifras) en el plan del ejercicio {vm.Ejercicio}. Agrupa subcuentas y no admite apuntes; después creas su subcuenta.",
        };
        var codigoNueva = new TextBox { Style = estiloMono, Width = 120, MaxLength = 6, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Código de la cuenta, de 3 a 6 cifras, por ejemplo 4759" };
        var nombreNueva = new TextBox { MaxLength = ReglasCuenta.LongitudMaximaNombre, ToolTip = "Nombre de la cuenta, por ejemplo «H.P. acreedora por tasas turísticas»" };
        var descripcionNueva = new TextBox
        {
            MaxLength = ReglasCuenta.LongitudMaximaDescripcion, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MinHeight = 48,
            ToolTip = "Para qué se usa la cuenta (opcional)",
        };
        var pasoNueva = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            Children = { explicacionNueva, Etiqueta("Código"), codigoNueva, Etiqueta("Nombre"), nombreNueva, Etiqueta("Descripción"), descripcionNueva },
        };

        // Paso 2: código, nombre, descripción y centro de coste.
        var explicacionAlta = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var codigo = new TextBox { Style = estiloMono, Width = 160, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Propongo el siguiente código libre; puedes cambiarlo" };
        var nombre = new TextBox { MaxLength = ReglasCuenta.LongitudMaximaNombre, ToolTip = "Nombre de la subcuenta, por ejemplo «Suministros: agua»" };
        var descripcion = new TextBox
        {
            MaxLength = ReglasCuenta.LongitudMaximaDescripcion, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MinHeight = 48,
            ToolTip = "Para qué se usa la subcuenta (opcional); el buscador también busca en ella",
        };
        var centros = new List<Opcion<CentroCoste>> { new(null, "Sin centro de coste") };
        centros.AddRange(vm.CentrosCoste.Select(c => new Opcion<CentroCoste>(c, $"{c.Codigo} · {c.Nombre}")));
        var centro = new ComboBox
        {
            ItemsSource = centros, SelectedIndex = 0, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            ToolTip = "Centro de coste (departamento o subdepartamento) que se propone en los apuntes de esta subcuenta (opcional)",
        };
        ComboFiltro.SetActivo(centro, true);
        var paso2 = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            Children = { explicacionAlta, Etiqueta("Código"), codigo, Etiqueta("Nombre"), nombre, Etiqueta("Descripción"), descripcion, Etiqueta("Centro de coste por defecto"), centro },
        };
        var error = new TextBlock { Foreground = rojo, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        dialogo.Content = new StackPanel { Children = { paso1, pasoNueva, paso2, error } };

        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Vuelve al buscador sin crear nada" };
        var atras = new Button { Content = "Atrás", Style = (Style)dialogo.FindResource("Boton.Fantasma"), Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Collapsed, ToolTip = "Vuelve a elegir la cuenta" };
        var nueva = new Button { Content = "Nueva cuenta…", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Da de alta en el plan una cuenta (XXX, XXXX…) que no está en la lista, para crear después su subcuenta" };
        var siguiente = new Button { Content = "Siguiente", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, nueva, atras, siguiente } };

        void Mostrar(Error? e)
        {
            error.Text = e is null ? "" : e.AccionCorrectora is { Length: > 0 } a ? $"{e.Mensaje} {a}" : e.Mensaje;
            error.Visibility = e is null ? Visibility.Collapsed : Visibility.Visible;
        }
        void IrAPaso(int paso)
        {
            paso1.Visibility = paso == 1 ? Visibility.Visible : Visibility.Collapsed;
            pasoNueva.Visibility = paso == 3 ? Visibility.Visible : Visibility.Collapsed;
            paso2.Visibility = paso == 2 ? Visibility.Visible : Visibility.Collapsed;
            atras.Visibility = paso != 1 ? Visibility.Visible : Visibility.Collapsed;
            nueva.Visibility = paso == 1 ? Visibility.Visible : Visibility.Collapsed;
            siguiente.Content = paso switch { 1 => "Siguiente", 3 => "Crear cuenta", _ => "Crear" };
            siguiente.ToolTip = paso switch
            {
                1 => "Propone el siguiente código libre de la cuenta",
                3 => "Da de alta la cuenta en el plan y pasa a crear su subcuenta",
                _ => "Da de alta la subcuenta y la elige",
            };
            Mostrar(null);
            (paso switch { 1 => (Control)cuenta, 3 => codigoNueva.Text.Length == 0 ? codigoNueva : nombreNueva, _ => nombre }).Focus();
        }
        string CodigoCuenta() => (cuenta.SelectedItem as Opcion<CuentaContable>)?.Valor?.Codigo ?? "";

        // Lo que el operador escribe en el desplegable: al salir del campo el filtro lo cambia por el texto de la cuenta elegida,
        // así que se guarda antes. Si es un código de 3 a 6 cifras que no está en el plan, «Siguiente» pasa a «Nueva cuenta»
        // con ese código (prueba del propietario 2026-12-02: escribía 4759, pulsaba Siguiente y el texto se borraba).
        var escrito = "";
        cuenta.PreviewLostKeyboardFocus += (_, e) =>
        {
            var dentro = e.NewFocus is Visual v && v.IsDescendantOf(cuenta)
                || e.NewFocus is ComboBoxItem it && ItemsControl.ItemsControlFromItemContainer(it) == cuenta;
            if (!dentro) escrito = cuenta.Text ?? "";
        };
        cuenta.SelectionChanged += (_, _) => { if (cuenta.IsKeyboardFocusWithin) escrito = ""; };

        CuentaContable? creada = null;
        var paso = 1;
        var ocupado = false;
        siguiente.Click += async (_, _) =>
        {
            if (ocupado) return;
            ocupado = true;
            siguiente.IsEnabled = false;
            try
            {
                if (paso == 3)
                {
                    var r = await vm.CrearCuentaAsync(codigoNueva.Text, nombreNueva.Text, descripcionNueva.Text);
                    if (!r.EsCorrecto) { Mostrar(r.Errores[0]); return; }
                    var op = new Opcion<CuentaContable>(r.Valor, $"{r.Valor.Codigo} · {r.Valor.Nombre}", r.Valor.Descripcion);
                    padres.Add(op);
                    padres.Sort((a, b) => string.CompareOrdinal(a.Valor!.Codigo, b.Valor!.Codigo));
                    cuenta.ItemsSource = null;
                    cuenta.ItemsSource = padres;
                    cuenta.SelectedItem = op;
                    sinCuentas.Visibility = Visibility.Collapsed;
                    paso = 1;
                    IrAPaso(1);
                }
                if (paso == 1)
                {
                    var tecleado = (cuenta.IsKeyboardFocusWithin ? cuenta.Text ?? "" : escrito).Trim();
                    if (tecleado.Length >= 3 && tecleado.Length < BuscadorCuentas.LongitudSubcuenta && tecleado.All(char.IsAsciiDigit) && tecleado != CodigoCuenta())
                    {
                        if (padres.FirstOrDefault(p => p.Valor!.Codigo.Trim() == tecleado) is { } existente)
                            cuenta.SelectedItem = existente;
                        else
                        {
                            codigoNueva.Text = tecleado;
                            escrito = "";
                            paso = 3;
                            IrAPaso(3);
                            return;
                        }
                    }
                    var r = await vm.SiguienteCodigoAsync(CodigoCuenta());
                    if (!r.EsCorrecto) { Mostrar(r.Errores[0]); return; }
                    codigo.Text = r.Valor;
                    var padre = (Opcion<CuentaContable>)cuenta.SelectedItem!;
                    explicacionAlta.Text = $"Subcuenta de la {padre.Texto} en el ejercicio {vm.Ejercicio}. El código es el siguiente libre; puedes cambiarlo.";
                    if (padre.Valor!.IdCentroCostePredeterminado is int cc && centros.FirstOrDefault(o => o.Valor?.IdCentroCoste == cc) is { } propuesto)
                        centro.SelectedItem = propuesto;
                    paso = 2;
                    IrAPaso(2);
                }
                else
                {
                    var r = await vm.CrearAsync(CodigoCuenta(), codigo.Text, nombre.Text, descripcion.Text, (centro.SelectedItem as Opcion<CentroCoste>)?.Valor?.IdCentroCoste);
                    if (!r.EsCorrecto) { Mostrar(r.Errores[0]); return; }
                    creada = r.Valor;
                    dialogo.DialogResult = true;
                }
            }
            catch (Exception ex)
            {
                Mostrar(FallosLectura.Grabar(ex, "Cuentas.Fallo", "No he podido crear la subcuenta: no se ha dado de alta nada.", "Vuelve a pulsar «Crear» en un momento. Si se repite, cierra el buscador y créala en Parámetros y tablas › Contabilidad e IVA › Plan de cuentas."));
            }
            finally
            {
                ocupado = false;
                siguiente.IsEnabled = true;
            }
        };
        atras.Click += (_, _) => { paso = 1; IrAPaso(1); };
        nueva.Click += (_, _) =>
        {
            // Propone lo escrito en el desplegable si es un código de 3 a 6 cifras; si no, lo escrito en el buscador.
            var tecleado = escrito.Trim();
            if (tecleado.Length >= 3 && tecleado.Length < BuscadorCuentas.LongitudSubcuenta && tecleado.All(char.IsAsciiDigit)
                && !padres.Any(p => p.Valor!.Codigo.Trim() == tecleado))
                codigoNueva.Text = tecleado;
            else if (codigoNueva.Text.Length == 0) codigoNueva.Text = vm.CuentaNuevaPropuesta;
            paso = 3;
            IrAPaso(3);
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Loaded += (_, _) => cuenta.Focus();
        return dialogo.ShowDialog() == true ? creada : null;
    }
}
