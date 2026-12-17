using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;

namespace ProConta.Facturacion.UI.Vistas;

/// <summary>
/// Diálogo «Importar ficheros de Avaibook» (facturacion/reservas/impuesto-turistico, maqueta v4 vista 5): dónde se descargan los dos informes, los
/// ficheros elegidos (se proponen los más recientes de Descargas; se añaden con «Añadir fichero…» o arrastrándolos), lo que pasaría con cada
/// grupo de reservas y «Aplicar». Nada se guarda hasta «Aplicar».
/// </summary>
internal sealed class DialogoFicherosAvaibook
{
    private readonly DialogoProConta _d;
    private readonly string _web;
    private readonly Func<IReadOnlyList<string>> _buscarDescargas;
    private IReadOnlyList<string> _descargas = [];
    private bool _buscando = true;
    private bool _cerrado;
    // Orden de cada lectura de ficheros (la búsqueda inicial es la primera): por tipo se queda el de la lectura más reciente, aunque una
    // lectura anterior y más lenta termine después.
    private int _lecturas;
    private readonly Dictionary<TipoFicheroAvaibook, int> _ordenTipo = [];
    private readonly Func<IReadOnlyList<FicheroAvaibook>, Task<Resultado<AnalisisFicherosAvaibook>>> _analizar;
    private readonly Func<IReadOnlyList<FicheroAvaibook>, Task<Resultado<AnalisisFicherosAvaibook>>> _aplicar;
    private readonly List<FicheroAvaibook> _ficheros = [];
    private readonly StackPanel _lista = new();
    private readonly Grid _resultado = new();
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBlock _estado = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
    private readonly Button _aplicarBoton;
    private AnalisisFicherosAvaibook? _analisis;
    private AnalisisFicherosAvaibook? _aplicado;
    private int _version;

    public DialogoFicherosAvaibook(Window? propietario, string web, Func<IReadOnlyList<string>> descargas,
        Func<IReadOnlyList<FicheroAvaibook>, Task<Resultado<AnalisisFicherosAvaibook>>> analizar,
        Func<IReadOnlyList<FicheroAvaibook>, Task<Resultado<AnalisisFicherosAvaibook>>> aplicar, Action<string> abrirWeb)
    {
        _web = web;
        _buscarDescargas = descargas;
        _analizar = analizar;
        _aplicar = aplicar;
        _d = new DialogoProConta { Title = "Importar ficheros de Avaibook", Owner = propietario, Width = 820, Height = 800, SizeToContent = SizeToContent.Manual, AllowDrop = true };
        _error.Foreground = (Brush)_d.FindResource("Pincel.RojoError");
        var apagado = (Style)_d.FindResource("Texto.Apagado");
        _estado.Style = apagado;

        var panel = new StackPanel();
        // Dónde se descargan
        var donde = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        donde.Inlines.Add(new System.Windows.Documents.Run("Dónde se descargan. ") { FontWeight = FontWeights.SemiBold });
        donde.Inlines.Add(new System.Windows.Documents.Run($"Entra en {_web} y pulsa los botones "));
        donde.Inlines.Add(new System.Windows.Documents.Run("«Exportar reservas»") { FontWeight = FontWeights.SemiBold });
        donde.Inlines.Add(new System.Windows.Documents.Run(" y "));
        donde.Inlines.Add(new System.Windows.Documents.Run("«Exportar viajeros»") { FontWeight = FontWeights.SemiBold });
        donde.Inlines.Add(new System.Windows.Documents.Run(". Se guardan en tu carpeta de Descargas."));
        panel.Children.Add(donde);
        var abrir = new Button { Content = "Abrir la web de Avaibook", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14),
            ToolTip = $"Abre {_web} en el navegador (la dirección se cambia en Parámetros y tablas › Integraciones › Avaibook · Conexión, campo «Web de reservas»)" };
        abrir.Click += (_, _) => abrirWeb(_web);
        panel.Children.Add(abrir);

        // Ficheros
        panel.Children.Add(new TextBlock { Text = "Ficheros descargados (uno o los dos; se reconocen por sus columnas)", Style = (Style)_d.FindResource("Etiqueta.Campo") });
        panel.Children.Add(new Border { BorderBrush = (Brush)_d.FindResource("Pincel.Linea"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4), Child = _lista });
        var anadir = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var boton = new Button { Content = "Añadir fichero…", ToolTip = "Elige uno o los dos Excel descargados de Avaibook («Reservas a fecha…» y «Viajeros por reserva a fecha…»)" };
        boton.Click += (_, _) => Elegir();
        anadir.Children.Add(boton);
        anadir.Children.Add(new TextBlock { Text = "También puedes arrastrarlos aquí. Se proponen los más recientes de la carpeta Descargas.", Style = apagado, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
        panel.Children.Add(anadir);
        panel.Children.Add(new TextBlock
        {
            Text = "De «Reservas» se leen el código, el estado, las fechas, adultos, niños y bebés. De «Viajeros», la fecha de nacimiento de cada viajero y el documento del titular " +
                   "(para su ficha de cliente). No se guardan los nombres ni las edades del resto de viajeros: solo el número de menores de cada reserva.",
            TextWrapping = TextWrapping.Wrap, Style = apagado, Margin = new Thickness(0, 10, 0, 12)
        });
        panel.Children.Add(_error);

        // Resultado
        panel.Children.Add(new TextBlock { Text = "Qué pasará al aplicar", Style = (Style)_d.FindResource("Etiqueta.Campo"), Margin = new Thickness(0, 8, 0, 4) });
        panel.Children.Add(_estado);
        foreach (var ancho in new[] { 190d, 80d, double.NaN })
            _resultado.ColumnDefinitions.Add(new ColumnDefinition { Width = double.IsNaN(ancho) ? new GridLength(1, GridUnitType.Star) : new GridLength(ancho) });
        panel.Children.Add(_resultado);
        panel.Children.Add(new TextBlock
        {
            Text = "Los bebés no cuentan: Avaibook ya los deja fuera del número de personas y están exentos. «Niño» lo define cada plataforma (en Airbnb, de 2 a 12 años), así que un huésped " +
                   "de 13 a 16 años llega como adulto. El fichero de viajeros lo corrige en las reservas con todos los viajeros registrados; en las demás, corrígelo a mano si lo sabes. " +
                   "Lo apuntado a mano en la ficha de la venta nunca se pisa.",
            TextWrapping = TextWrapping.Wrap, Style = apagado, Margin = new Thickness(0, 12, 0, 0)
        });
        _d.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        _aplicarBoton = new Button { Content = "Aplicar", Style = (Style)_d.FindResource("Boton.Primario"), Margin = new Thickness(8, 0, 0, 0), IsEnabled = false,
            ToolTip = "Guarda en las ventas las personas, los menores y el código de reserva, y completa las fichas de los huéspedes con su documento" };
        var cancelar = new Button { Content = "Cancelar", IsCancel = true, ToolTip = "Cierra sin guardar nada" };
        cancelar.Click += (_, _) => _d.DialogResult = false;
        _aplicarBoton.Click += async (_, _) => await AplicarAsync();
        _d.Botones = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, _aplicarBoton } };

        _d.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        _d.Drop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] rutas) await AnadirAsync(rutas);
        };
        // La ventana se pinta al momento: buscar las carpetas de descargas, los informes más recientes y leer los Excel va en segundo plano.
        _d.Closed += (_, _) => _cerrado = true;
        _estado.Text = "Buscando los informes en Descargas…";
        PintarLista();
        _d.Loaded += async (_, _) => await BuscarRecientesAsync();
    }

    private async Task BuscarRecientesAsync()
    {
        var orden = ++_lecturas;
        var (carpetas, recientes) = await Task.Run(() =>
        {
            var c = _buscarDescargas();
            return (c, FicheroAvaibook.Recientes(c));
        });
        if (_cerrado) return;
        _descargas = carpetas;
        await AnadirAsync(recientes, orden, alTerminarBusqueda: true);
    }

    public AnalisisFicherosAvaibook? Mostrar() => _d.ShowDialog() == true ? _aplicado : null;

    private async void Elegir()
    {
        var dialogo = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Elegir los ficheros de Avaibook", Filter = "Libro de Excel (*.xlsx)|*.xlsx", Multiselect = true,
            InitialDirectory = _ficheros.Select(f => Path.GetDirectoryName(f.Ruta)).FirstOrDefault(Directory.Exists) ?? _descargas.FirstOrDefault(Directory.Exists) ?? ""
        };
        if (dialogo.ShowDialog(_d) == true) await AnadirAsync(dialogo.FileNames);
    }

    private Task AnadirAsync(IEnumerable<string> rutas) => AnadirAsync(rutas.ToList(), ++_lecturas, alTerminarBusqueda: false);

    private async Task AnadirAsync(IReadOnlyList<string> rutas, int orden, bool alTerminarBusqueda)
    {
        // Los Excel se leen fuera del hilo de la ventana (ClosedXML tarda); el resultado se aplica aquí, en el hilo de la ventana.
        var leidos = await Task.Run(() => rutas.Select(ruta =>
        {
            try { return (Ruta: ruta, Fichero: (FicheroAvaibook?)FicheroAvaibook.Leer(ruta), Error: (string?)null); }
            catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return (Ruta: ruta, Fichero: null, Error: (string?)(ex is IOException ? "no se puede abrir; si lo tienes abierto en Excel, ciérralo y vuelve a añadirlo." : ex is FormatException ? ex.Message : "no tiene el formato de Avaibook que espero; comprueba que es la exportación de reservas y vuelve a añadirlo.")); // texto técnico: los FormatException de FicherosAvaibook ya son frases para el operador
            }
        }).ToList());
        if (_cerrado) return;
        if (alTerminarBusqueda) _buscando = false;
        var errores = new List<string>();
        foreach (var (ruta, f, error) in leidos)
        {
            if (f is null)
            {
                errores.Add($"{Path.GetFileName(ruta)}: {error}");
                continue;
            }
            // Uno de cada tipo: el nuevo sustituye al que hubiera, salvo que se haya añadido (o quitado) otro después de empezar esta lectura.
            if (_ordenTipo.TryGetValue(f.Tipo, out var actual) && actual > orden) continue;
            _ordenTipo[f.Tipo] = orden;
            _ficheros.RemoveAll(x => x.Tipo == f.Tipo);
            _ficheros.Add(f);
        }
        _error.Text = errores.Count == 0 ? "" : "No he podido usar " + (errores.Count == 1 ? "este fichero" : "estos ficheros") + ": " + string.Join(" ", errores);
        _error.Visibility = errores.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        PintarLista();
        await AnalizarAsync();
    }

    private void PintarLista()
    {
        _lista.Children.Clear();
        if (_ficheros.Count == 0)
        {
            _lista.Children.Add(new TextBlock { Text = _buscando ? "Buscando los informes en Descargas…" : "Ninguno todavía: descárgalos de Avaibook y pulsa «Añadir fichero…».", Style = (Style)_d.FindResource("Texto.Apagado"), Margin = new Thickness(0, 4, 0, 4) });
            return;
        }
        foreach (var f in _ficheros.OrderBy(x => x.Tipo))
        {
            var fila = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var quitar = new Button { Content = "Quitar", Style = (Style)_d.FindResource("Boton.Enlace"), ToolTip = "Lo deja fuera de la importación" };
            quitar.Click += async (_, _) => { _ficheros.Remove(f); _ordenTipo[f.Tipo] = ++_lecturas; PintarLista(); await AnalizarAsync(); };
            DockPanel.SetDock(quitar, Dock.Right);
            fila.Children.Add(quitar);
            var cuantas = f.Tipo == TipoFicheroAvaibook.Reservas ? Formatos.Plural(f.Reservas.Count, "reserva", "reservas") : Formatos.Plural(f.Viajeros.Count, "reserva", "reservas") + " con viajeros";
            var tipo = new TextBlock { Text = $"{f.TextoTipo} · {cuantas}", Style = (Style)_d.FindResource("Texto.Apagado"), Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(tipo, Dock.Right);
            fila.Children.Add(tipo);
            fila.Children.Add(new TextBlock { Text = f.Nombre, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = f.Ruta });
            _lista.Children.Add(fila);
        }
    }

    private async Task AnalizarAsync()
    {
        var version = ++_version;
        _analisis = null;
        _aplicarBoton.IsEnabled = false;
        _resultado.Children.Clear();
        _resultado.RowDefinitions.Clear();
        if (_ficheros.Count == 0) { _estado.Text = _buscando ? "Buscando los informes en Descargas…" : "Añade al menos uno de los dos ficheros."; return; }
        _estado.Text = "Cruzando los ficheros con las ventas…";
        try
        {
            // Fuera del hilo de la ventana: Access consulta de forma síncrona y el cruce tarda unos segundos.
            var ficheros = _ficheros.ToList();
            var r = await Task.Run(() => _analizar(ficheros));
            if (version != _version || _cerrado) return;
            if (!r.EsCorrecto)
            {
                _estado.Text = string.Join(" ", r.Errores.Select(e => e.TextoOperador()));
                return;
            }
            _analisis = r.Valor;
            PintarResultado(r.Valor);
            _aplicarBoton.IsEnabled = r.Valor.HayCambios;
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            if (version != _version) return;
            _estado.Text = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador() : FallosFacturacion.Leer(ex, "cruzar los ficheros con las ventas", "«Cancelar», vuelve a abrir el diálogo");
        }
    }

    private void PintarResultado(AnalisisFicherosAvaibook a)
    {
        _estado.Text = a.HayCambios
            ? $"{Formatos.Plural(a.Cruzadas, "reserva encontrada", "reservas encontradas")} en Ventas por facturar; {Formatos.Plural(a.Cambios.Count, "venta cambia", "ventas cambian")}. Nada se guarda hasta «Aplicar»."
            : $"{Formatos.Plural(a.Cruzadas, "reserva encontrada", "reservas encontradas")} en Ventas por facturar: ya tienen todo lo que dicen los ficheros, no hay nada que aplicar.";
        var filas = new List<(string Que, int N, string Detalle)>
        {
            ("Menores por edad", a.MenoresPorEdad, "Todos los viajeros están registrados: menores = los que tienen menos de 17 años el día de entrada (dato exacto)"),
            ("Menores por «Niños»", a.MenoresPorNinos, "Sin registro de viajeros, o incompleto: se toman los niños de la reserva, o los menores registrados si son más"),
            ("Sin menores", a.SinMenores, "Solo adultos: quedan revisadas con 0 menores"),
            ("Respetadas", a.Respetadas, "Ya tenías los menores apuntados a mano y no coinciden con Avaibook: se deja lo tuyo"),
            ("Personas completadas", a.PersonasCompletadas, "No tenían número de personas: se pone adultos + niños del Excel"),
            ("Personas distintas", a.PersonasDistintas, "Adultos + niños del Excel no suman las personas de la reserva: se pone lo del Excel (lo apuntado a mano no se toca)"),
            ("Documento del titular", a.DocumentoTitular, "Fichas de huésped que se completan con su documento y país"),
            ("No encontradas", a.NoEncontradas.Count, "Filas del Excel sin reserva en ProConta (anuladas, sin importar o de antes de las ventas)"),
        };
        if (a.Anuladas > 0) filas.Add(("Anuladas en Avaibook", a.Anuladas, "Filas del Excel de reservas anuladas: no se usan"));
        var cab = new[] { "Qué pasará", "Reservas", "Detalle" };
        Agregar(0, cab, negrita: true, null);
        var n = 1;
        foreach (var (que, cuantas, detalle) in filas)
        {
            string? ayuda = que == "No encontradas" && a.NoEncontradas.Count > 0 ? string.Join(Environment.NewLine, a.NoEncontradas.Take(30)) + (a.NoEncontradas.Count > 30 ? Environment.NewLine + "…" : "") : null;
            Agregar(n++, [que, cuantas.ToString(Formatos.Cultura), detalle], negrita: false, ayuda);
        }
    }

    private void Agregar(int fila, string[] textos, bool negrita, string? ayuda)
    {
        _resultado.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var c = 0; c < textos.Length; c++)
        {
            var t = new TextBlock
            {
                Text = textos[c], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 10, 3), FontWeight = negrita || c == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = c == 1 ? HorizontalAlignment.Right : HorizontalAlignment.Left, ToolTip = ayuda
            };
            if (c == 2 && !negrita) t.Style = (Style)_d.FindResource("Texto.Apagado");
            Grid.SetRow(t, fila);
            Grid.SetColumn(t, c);
            _resultado.Children.Add(t);
        }
    }

    private async Task AplicarAsync()
    {
        if (_analisis is null || _ficheros.Count == 0) return;
        _aplicarBoton.IsEnabled = false;
        _estado.Text = "Aplicando…";
        try
        {
            var r = await _aplicar(_ficheros.ToList());
            if (!r.EsCorrecto)
            {
                _estado.Text = string.Join(" ", r.Errores.Select(e => e.TextoOperador()));
                _aplicarBoton.IsEnabled = true;
                return;
            }
            _aplicado = r.Valor;
            _d.DialogResult = true;
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            _estado.Text = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : "Ha fallado algo inesperado al aplicar. Lo que ya se hubiera guardado se queda; vuelve a «Aplicar» o pulsa «Cancelar».";
            _aplicarBoton.IsEnabled = true;
        }
    }
}
