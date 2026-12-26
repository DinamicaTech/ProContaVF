using System.Windows;
using System.Windows.Controls;
using ProConta.Terceros.Busqueda;
using ProConta.Terceros.Perfiles;
using ProConta.Terceros.Roles;
using ProConta.Terceros.UI.VistaModelos;
using ProConta.UI.Base.Controles;

namespace ProConta.Terceros.UI.Vistas;

/// <summary>Diálogos de Terceros con los componentes de la biblioteca visual.</summary>
public sealed class DialogosTerceros(ServiciosTerceros servicios) : IDialogos
{
    /// <summary>El buscador de subcuentas común (contabilidad/cuenta-contable), con el filtro de la cuenta que toca.</summary>
    public ProConta.Contabilidad.Cuentas.CuentaContable? ElegirCuenta(string titulo, IReadOnlyList<string> grupos) =>
        ProConta.Contabilidad.UI.DialogoCuentas.Elegir(Propietario, new ProConta.Contabilidad.UI.BuscadorCuentasVM(servicios.Cuentas, servicios.Contexto, grupos, centrosCoste: servicios.CentrosCoste), titulo);

    private static Window? Propietario => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    public int Preguntar(string titulo, string mensaje, IReadOnlyList<string>? detalles, params OpcionMensaje[] opciones) =>
        ServicioMensajes.Preguntar(Propietario, titulo, mensaje, detalles, opciones);

    public int MostrarErrores(string titulo, IReadOnlyList<ProConta.Nucleo.Resultados.Error> errores, string? explicacion = null, params OpcionMensaje[] opciones) =>
        ServicioMensajes.MostrarErrores(Propietario, titulo, errores, explicacion, opciones);

    public TerceroEncontrado? ElegirTercero(PeticionTercero peticion) => new SelectorTerceros(servicios.Buscador, () => Propietario).Elegir(peticion);

    /// <summary>Al fusionar, la ficha que se queda: una opción por ficha con el resumen de sus usos y la recomendada marcada.</summary>
    public int? ElegirFichaBuena(string titulo, string mensaje, IReadOnlyList<(string Titulo, string Detalle)> fichas, int recomendada)
    {
        var dialogo = new DialogoProConta { Title = titulo, Owner = Propietario, Width = 760 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = mensaje, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        var opciones = new List<RadioButton>();
        for (var i = 0; i < fichas.Count; i++)
        {
            var contenido = new StackPanel();
            contenido.Children.Add(new TextBlock { Text = fichas[i].Titulo + (i == recomendada ? "  (propuesta)" : ""), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            contenido.Children.Add(new TextBlock { Text = fichas[i].Detalle, TextWrapping = TextWrapping.Wrap, Style = (Style)dialogo.FindResource("Texto.Apagado") });
            var r = new RadioButton { Content = contenido, GroupName = "FichaBuena", IsChecked = i == recomendada, Margin = new Thickness(0, 0, 0, 10),
                ToolTip = "Esta ficha se queda: conserva su nombre, NIF y domicilio, y recibe todo lo de las demás" };
            opciones.Add(r);
            panel.Children.Add(r);
        }
        dialogo.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 520 };
        var seguir = new Button { Content = "Seguir", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Muestra lo que pasará a la ficha elegida antes de fusionar" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No fusiona nada" };
        seguir.Click += (_, _) => dialogo.DialogResult = true;
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, seguir } };
        if (dialogo.ShowDialog() != true) return null;
        var elegida = opciones.FindIndex(o => o.IsChecked == true);
        return elegida < 0 ? null : elegida;
    }

    public (string Nombre, string? Descripcion)? PedirPerfilNuevo(string? nombrePropuesto)
    {
        var dialogo = new DialogoProConta { Title = "Nuevo perfil", Owner = Propietario, Width = 560 };
        var nombre = new TextBox { Text = nombrePropuesto ?? "", Width = 340, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = CatalogoPerfilesAccess.LongitudMaximaNombre,
            ToolTip = "Nombre del perfil, único en el catálogo (por ejemplo «Proveedor homologado»)" };
        var descripcion = new TextBox { Width = 480, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Para qué sirve el perfil (opcional)" };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "El perfil se crea al momento en el catálogo, para todos los terceros, y se asigna a esta ficha.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        panel.Children.Add(new TextBlock { Text = "Nombre *", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(nombre);
        panel.Children.Add(new TextBlock { Text = "Descripción", Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 12, 0, 4) });
        panel.Children.Add(descripcion);
        dialogo.Content = panel;
        var crear = new Button { Content = "Crear y asignar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Crea el perfil en el catálogo y lo asigna a esta ficha" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No crea ningún perfil" };
        crear.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nombre.Text)) { nombre.Focus(); nombre.ToolTip = "Escribe el nombre del perfil"; return; }
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, crear } };
        dialogo.Loaded += (_, _) => nombre.Focus();
        return dialogo.ShowDialog() == true ? (nombre.Text.Trim(), string.IsNullOrWhiteSpace(descripcion.Text) ? null : descripcion.Text.Trim()) : null;
    }

    /// <summary>
    /// «Nuevo titular…» (terceros/roles 2026-12-26): nombre, apellidos y DNI o NIE del titular de la cuenta, con las casillas de copiar el
    /// domicilio y los emails y teléfonos del cliente marcadas. El DNI o NIE se normaliza y recibe su letra como el NIF de la ficha.
    /// </summary>
    public DatosTitularNuevo? PedirTitularNuevo(string cliente)
    {
        var dialogo = new DialogoProConta { Title = "Nuevo titular de la cuenta", Owner = Propietario, Width = 640 };
        TextBox Caja(int ancho, int max, string ayuda) => new() { Width = ancho, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = max, ToolTip = ayuda };
        var nombre = Caja(300, 150, "Nombre de pila del titular de la cuenta (obligatorio)");
        var apellido1 = Caja(260, 100, "Primer apellido del titular (opcional)");
        var apellido2 = Caja(260, 100, "Segundo apellido del titular (opcional)");
        var nif = Caja(170, 30, "DNI o NIE del titular, como sale en su documento. Si falta la letra de control, la pongo al salir del campo; un DNI o NIE mal escrito no deja crear la ficha");
        nif.FontFamily = (System.Windows.Media.FontFamily)dialogo.FindResource("Fuente.Mono");
        var copiarDomicilio = new CheckBox { Content = "Copiar el domicilio", IsChecked = true, Margin = new Thickness(0, 12, 0, 0),
            ToolTip = $"El titular recibe el domicilio principal y los adicionales de {cliente}; desmárcalo si vive en otro sitio" };
        var copiarContacto = new CheckBox { Content = "Copiar emails y teléfonos", IsChecked = true, Margin = new Thickness(0, 6, 0, 0),
            ToolTip = $"El titular recibe los emails y teléfonos generales de {cliente} (no los de sus personas de contacto)" };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Firebrick, Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = $"Creo al momento la ficha del titular como particular, la pongo como titular de la cuenta de {cliente} y la vinculo con la relación " +
            "«Titular de la cuenta», que se guarda con la ficha del cliente.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        void Campo(string etiqueta, FrameworkElement control)
        {
            panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 8, 0, 4) });
            panel.Children.Add(control);
        }
        Campo("Nombre *", nombre);
        Campo("Primer apellido", apellido1);
        Campo("Segundo apellido", apellido2);
        Campo("DNI / NIE", nif);
        panel.Children.Add(copiarDomicilio);
        panel.Children.Add(copiarContacto);
        panel.Children.Add(error);
        dialogo.Content = panel;
        void CompletarLetra()
        {
            if (ProConta.Nucleo.Identificacion.Nif.CompletarLetra(nif.Text) is { } completo) nif.Text = completo;
        }
        nif.LostFocus += (_, _) => CompletarLetra();
        DatosTitularNuevo? resultado = null;
        void Fallo(string texto, Control campo)
        {
            error.Text = texto;
            error.Visibility = Visibility.Visible;
            campo.Focus();
        }
        var crear = new Button { Content = "Crear y asignar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
            ToolTip = "Crea la ficha del titular al momento y la pone como titular de la cuenta del cliente" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No crea ninguna ficha" };
        crear.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nombre.Text)) { Fallo("Escribe el nombre del titular: es lo único obligatorio.", nombre); return; }
            CompletarLetra();
            var documento = nif.Text.Trim();
            if (documento.Length > 0)
            {
                var validado = ProConta.Nucleo.Identificacion.Nif.Validar(documento);
                if (!validado.EsCorrecto)
                {
                    Fallo($"{validado.Error!.Mensaje} {validado.Error.AccionCorrectora} Si no lo tienes a mano, déjalo vacío y complétalo después en su ficha.", nif);
                    return;
                }
                documento = ProConta.Nucleo.Identificacion.Nif.Normalizar(documento);
            }
            resultado = new DatosTitularNuevo(nombre.Text.Trim(), apellido1.Text, apellido2.Text, documento.Length == 0 ? null : documento,
                copiarDomicilio.IsChecked == true, copiarContacto.IsChecked == true);
            dialogo.DialogResult = true;
        };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, crear } };
        dialogo.Loaded += (_, _) => nombre.Focus();
        return dialogo.ShowDialog() == true ? resultado : null;
    }

    /// <summary>Mandato SEPA del cliente: referencia, fecha de firma y tipo, con «Guardar» y «Guardar e imprimir para firmar».</summary>
    public EdicionMandatoSepa? EditarMandatoSepa(string titulo, string explicacion, EdicionMandatoSepa actual)
    {
        var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");
        var dialogo = new DialogoProConta { Title = titulo, Owner = Propietario, Width = 620 };
        var referencia = new TextBox { Text = actual.Referencia, Width = 300, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = ReglasMandatosSepa.LongitudReferencia,
            ToolTip = "Hasta 35 caracteres, única en la empresa. Por defecto la subcuenta del cliente, como las que ya tiene el banco. Si la cambias, se guarda como un mandato nuevo y el cliente tiene que firmarlo" };
        var fecha = new TextBox { Text = actual.FechaFirma?.ToString("dd/MM/yyyy", es) ?? "", Width = 110, HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = "Fecha en que el cliente firmó el mandato (día/mes/año). Vacía mientras no lo haya firmado: hasta entonces sus facturas no entran en las remesas" };
        var tipo = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = new[] { "Periódico (cuotas y facturas mensuales)", "Único (un solo cargo)" },
            SelectedIndex = actual.Tipo == ProConta.Terceros.Roles.ValoresMandatoSepa.Unico ? 1 : 0, ToolTip = "Periódico para cargos repetidos; único para un solo cargo" };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Firebrick, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = explicacion, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        void Campo(string etiqueta, FrameworkElement control)
        {
            panel.Children.Add(new TextBlock { Text = etiqueta, Style = (Style)dialogo.FindResource("Texto.Seccion"), Margin = new Thickness(0, 8, 0, 4) });
            panel.Children.Add(control);
        }
        Campo("Referencia del mandato *", referencia);
        Campo("Fecha de firma", fecha);
        panel.Children.Add(new TextBlock { Text = "Escribir esta fecha es lo que da el mandato por firmado: desde entonces sus facturas entran en las remesas. «Imprimir» solo prepara el PDF para firmar.",
            TextWrapping = TextWrapping.Wrap, Style = (Style)dialogo.FindResource("Texto.Apagado"), Margin = new Thickness(0, 4, 0, 0) });
        Campo("Tipo", tipo);
        panel.Children.Add(error);
        dialogo.Content = panel;
        EdicionMandatoSepa? resultado = null;
        bool Leer(bool imprimir)
        {
            var r = referencia.Text.Trim();
            if (ReglasMandatosSepa.ErrorReferencia(r) is { } e) { error.Text = e.Mensaje + " " + e.AccionCorrectora; error.Visibility = Visibility.Visible; referencia.Focus(); return false; }
            DateTime? f = null;
            if (fecha.Text.Trim().Length > 0)
            {
                if (!ProConta.UI.Base.Formato.Formatos.LeerFecha(fecha.Text, out var d))
                { error.Text = "La fecha de firma no es válida: escríbela como día/mes/año (por ejemplo 1/3/2027)."; error.Visibility = Visibility.Visible; fecha.Focus(); return false; }
                if (d.Date > DateTime.Today) { error.Text = "La fecha de firma no puede ser posterior a hoy."; error.Visibility = Visibility.Visible; fecha.Focus(); return false; }
                f = d.Date;
            }
            resultado = new EdicionMandatoSepa(r, f, tipo.SelectedIndex == 1 ? ProConta.Terceros.Roles.ValoresMandatoSepa.Unico : ProConta.Terceros.Roles.ValoresMandatoSepa.Periodico, imprimir);
            return true;
        }
        var guardar = new Button { Content = "Guardar", Style = (Style)dialogo.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsDefault = true, ToolTip = "Guarda el mandato del cliente en esta empresa" };
        var imprimir = new Button { Content = "Guardar e imprimir para firmar", Margin = new Thickness(8, 0, 0, 0), ToolTip = "Guarda el mandato y abre el PDF de la orden de domiciliación con esta referencia para que la firme el cliente" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "No cambia nada" };
        guardar.Click += (_, _) => { if (Leer(false)) dialogo.DialogResult = true; };
        imprimir.Click += (_, _) => { if (Leer(true)) dialogo.DialogResult = true; };
        cancelar.Click += (_, _) => dialogo.DialogResult = false;
        dialogo.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, imprimir, guardar } };
        dialogo.Loaded += (_, _) => (actual.FechaFirma is null ? fecha : referencia).Focus();
        return dialogo.ShowDialog() == true ? resultado : null;
    }
}
