using System.Collections.ObjectModel;
using ProConta.Mantenimiento.UI;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.WhatsApp.UI.Plantillas;

/// <summary>Una celda de la matriz: una plantilla en un idioma.</summary>
public sealed class CeldaPlantillaVM(FilaPlantillaVM fila, string idioma) : ModeloVista
{
    public FilaPlantillaVM Fila { get; } = fila;
    public string Idioma { get; } = idioma;
    public EstadoPlantillaIdioma Estado => Fila.Editor.EstadoDe(Fila.Datos, Idioma);
    public bool HaceFalta => Estado != EstadoPlantillaIdioma.NoHaceFalta;

    private bool _seleccionada;
    public bool Seleccionada { get => _seleccionada; set => Fijar(ref _seleccionada, value); }

    public string Ayuda => $"{Fila.Nombre} · {CatalogoPlantillasWhatsApp.NombreIdioma(Idioma)}: {EditorPlantillasWhatsAppVM.TextoEstado(Estado)}";

    internal void Refrescar() => Avisar(nameof(Estado), nameof(HaceFalta), nameof(Ayuda));
}

/// <summary>Una fila de la matriz: una plantilla con una celda por idioma.</summary>
public sealed class FilaPlantillaVM : ModeloVista
{
    internal FilaPlantillaVM(EditorPlantillasWhatsAppVM editor, FilaPlantillaWhatsApp datos)
    {
        Editor = editor;
        Datos = datos;
        Celdas = CatalogoPlantillasWhatsApp.Idiomas.Select(i => new CeldaPlantillaVM(this, i.Codigo)).ToList();
    }

    internal EditorPlantillasWhatsAppVM Editor { get; }
    public FilaPlantillaWhatsApp Datos { get; }
    public string Nombre => Datos.Nombre;
    public string Uso => Datos.Uso;
    public string Grupo => Datos.Grupo;
    public IReadOnlyList<CeldaPlantillaVM> Celdas { get; }
}

/// <summary>Un hueco del detalle: qué pone el programa y su ejemplo, que se puede cambiar.</summary>
public sealed class HuecoPlantillaVM(EditorPlantillasWhatsAppVM editor, int numero, string descripcion, string ejemplo) : ModeloVista
{
    public int Numero { get; } = numero;
    public string Marca => $"{{{{{Numero}}}}}";
    public string Descripcion { get; } = descripcion;

    private string _ejemplo = ejemplo;
    public string Ejemplo
    {
        get => _ejemplo;
        set { if (Fijar(ref _ejemplo, value ?? "")) editor.EjemploCambiado(); }
    }
}

/// <summary>
/// Parámetros y tablas › Integraciones › «WhatsApp · Plantillas» (integraciones/whatsapp E7a, maqueta v3 en sources/maquetas/PlantillasWhatsApp):
/// matriz de plantillas por idioma con su estado en Meta, el texto editable de cada una con sus ejemplos y la vista previa con los huecos rellenos,
/// «Restaurar el texto del programa» y las plantillas propias. Los textos se guardan con Ctrl+G; las propias se dan de alta y se borran al momento.
/// Crearlas en Meta llega en la entrega 7b: mientras, se copian al Administrador de WhatsApp.
/// </summary>
public sealed class EditorPlantillasWhatsAppVM : ModeloVista, IEditorMantenimiento
{
    public const string FiltroTodas = "Todas", FiltroPorHacer = "Por hacer", FiltroRechazadas = "Rechazadas";
    public const string UrlAdministrador = "https://business.facebook.com/wa/manage/message-templates/";

    private readonly PlantillasEditables _plantillas;
    private readonly string _idSociedad;
    private readonly string _operador;
    private readonly Action<string> _avisar;
    private readonly Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> _preguntar;
    private readonly Func<EditorPlantillasWhatsAppVM, object> _crearVista;
    private object? _vista;
    private IReadOnlyList<FilaPlantillaWhatsApp> _datos = [];
    private readonly Dictionary<(string Nombre, string Idioma), (string Cuerpo, IReadOnlyList<string> Ejemplos)> _borrador = [];
    private bool _cargandoDetalle;

    /// <summary>Copia un texto al portapapeles (lo pone la vista; en las pruebas, una lista).</summary>
    public Action<string> Copiar { get; set; } = _ => { };

    /// <summary>Pide los datos de una plantilla propia (nueva si recibe null); null si se cancela.</summary>
    public Func<PlantillaPropia?, PlantillaPropia?> PedirPlantillaPropia { get; set; } = _ => null;

    /// <summary>Abre una dirección en el navegador.</summary>
    public Action<string> AbrirEnlace { get; set; } = _ => { };

    public EditorPlantillasWhatsAppVM(PlantillasEditables plantillas, string idSociedad, string operador, Action<string> avisar,
        Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar, Func<EditorPlantillasWhatsAppVM, object>? crearVista = null)
    {
        _plantillas = plantillas;
        _idSociedad = idSociedad;
        _operador = operador;
        _avisar = avisar;
        _preguntar = preguntar;
        _crearVista = crearVista ?? (vm => new VistaPlantillasWhatsApp(vm));
        SeleccionarCommand = new ComandoDelegado(p => { if (p is CeldaPlantillaVM c && c.HaceFalta) Seleccionar(c); });
        RestaurarCommand = new ComandoDelegado(Restaurar, () => PuedeEditar && PuedeRestaurar);
        CopiarNombreCommand = new ComandoDelegado(() => { if (FilaActual is { } f) CopiarYAvisar(f.Nombre, "el nombre"); }, () => FilaActual is not null);
        CopiarTextoCommand = new ComandoDelegado(() => CopiarYAvisar(Cuerpo, "el texto"), () => FilaActual is not null);
        CopiarEjemplosCommand = new ComandoDelegado(() => CopiarYAvisar(string.Join(Environment.NewLine, Huecos.Select(h => $"{h.Marca} {h.Ejemplo}")), "los ejemplos"),
            () => Huecos.Count > 0);
        NuevaPlantillaCommand = new ComandoDelegado(() => _ = NuevaPlantillaAsync(), () => PuedeEditar);
        EditarPropiaCommand = new ComandoDelegado(() => _ = EditarPropiaAsync(), () => PuedeEditar && FilaActual is { Datos.Propia: true });
        BorrarPropiaCommand = new ComandoDelegado(() => _ = BorrarPropiaAsync(), () => PuedeEditar && FilaActual is { Datos.Propia: true });
        AbrirAdministradorCommand = new ComandoDelegado(() => AbrirEnlace(UrlAdministrador));
    }

    // ---------- IEditorMantenimiento ----------
    public object Vista => _vista ??= _crearVista(this);

    private IEnumerable<(string Nombre, string Idioma)> Cambiados =>
        _borrador.Where(p => Guardado(p.Key.Nombre, p.Key.Idioma) is var g && (g.Cuerpo != p.Value.Cuerpo || !g.Ejemplos.SequenceEqual(p.Value.Ejemplos))).Select(p => p.Key);

    public bool TieneCambios => Cambiados.Any();

    public string TextoCambios => Cambiados.Count() is var n && n == 0 ? "Sin cambios" : Formatos.Plural(n, "texto sin guardar", "textos sin guardar");

    public IReadOnlyList<string> DescribirCambios() =>
        Cambiados.Select(c => $"Texto de «{c.Nombre}» en {CatalogoPlantillasWhatsApp.NombreIdioma(c.Idioma).ToLowerInvariant()}").ToList();

    public async Task CargarAsync(bool soloLectura)
    {
        SoloLectura = soloLectura;
        await RecargarAsync();
    }

    public async Task<bool> GuardarAsync()
    {
        if (SoloLectura) { _avisar("Tu perfil es de consulta: no puedes cambiar las plantillas."); return false; }
        var cambios = Cambiados.ToList();
        if (cambios.Count == 0) return true;
        foreach (var c in cambios)
        {
            var (cuerpo, ejemplos) = _borrador[c];
            if (PlantillasEditables.ValidarTexto(c.Nombre, c.Idioma, cuerpo, ejemplos) is { } error)
            {
                _avisar($"No he guardado las plantillas. {error.Mensaje} ({error.RegistroAfectado}). {error.AccionCorrectora}");
                return false;
            }
        }
        foreach (var c in cambios)
        {
            var (cuerpo, ejemplos) = _borrador[c];
            var r = await _plantillas.GuardarTextoAsync(_idSociedad, c.Nombre, c.Idioma, cuerpo, ejemplos, _operador);
            if (!r.EsCorrecto) { _avisar(r.Errores[0].Mensaje + " " + r.Errores[0].AccionCorrectora); return false; }
        }
        _borrador.Clear();
        await RecargarAsync();
        _avisar($"Guardado: {Formatos.Plural(cambios.Count, "texto", "textos")}. Nada se ha enviado a Meta: cópialo al Administrador de WhatsApp para pedir la aprobación.");
        return true;
    }

    public void Descartar()
    {
        _borrador.Clear();
        CargarDetalle();
        RefrescarCeldas();
        _avisar("Cambios de las plantillas descartados.");
    }

    // ---------- estado ----------
    private bool _soloLectura;
    public bool SoloLectura { get => _soloLectura; private set { if (Fijar(ref _soloLectura, value)) Avisar(nameof(PuedeEditar)); } }
    public bool PuedeEditar => !SoloLectura;

    public ObservableCollection<FilaPlantillaVM> Filas { get; } = [];
    public IReadOnlyList<string> Filtros { get; } = [FiltroTodas, FiltroPorHacer, FiltroRechazadas];
    public IReadOnlyList<string> Idiomas { get; } = CatalogoPlantillasWhatsApp.Idiomas.Select(i => i.Codigo).ToList();

    private string _filtro = FiltroTodas;
    public string Filtro { get => _filtro; set { if (Fijar(ref _filtro, value ?? FiltroTodas)) ConstruirFilas(); } }

    private async Task RecargarAsync()
    {
        var nombre = FilaActual?.Nombre;
        var idioma = IdiomaActual;
        _datos = await _plantillas.CargarAsync(_idSociedad);
        ConstruirFilas();
        var celda = Filas.FirstOrDefault(f => f.Nombre == nombre)?.Celdas.FirstOrDefault(c => c.Idioma == idioma && c.HaceFalta)
            ?? Filas.SelectMany(f => f.Celdas).FirstOrDefault(c => c.HaceFalta);
        if (celda is not null) Seleccionar(celda); else { FilaActual = null; CargarDetalle(); }
    }

    private void ConstruirFilas()
    {
        Filas.Clear();
        foreach (var d in _datos)
        {
            var fila = new FilaPlantillaVM(this, d);
            if (Pasa(fila)) Filas.Add(fila);
        }
        MarcarSeleccion();
        Avisar(nameof(Resumen), nameof(Recuento));
    }

    private bool Pasa(FilaPlantillaVM f) => Filtro switch
    {
        FiltroPorHacer => f.Celdas.Any(c => c.Estado is EstadoPlantillaIdioma.Falta or EstadoPlantillaIdioma.Rechazada or EstadoPlantillaIdioma.Cambiada),
        FiltroRechazadas => f.Celdas.Any(c => c.Estado == EstadoPlantillaIdioma.Rechazada),
        _ => true,
    };

    /// <summary>Recuento de la cabecera por estados.</summary>
    public string Resumen
    {
        get
        {
            var estados = _datos.SelectMany(d => d.Idiomas.Select(i => EstadoDe(d, i))).ToList();
            int N(EstadoPlantillaIdioma e) => estados.Count(x => x == e);
            var partes = new List<string> { Formatos.Plural(N(EstadoPlantillaIdioma.Aprobada), "aprobada", "aprobadas") };
            if (N(EstadoPlantillaIdioma.EnRevision) > 0) partes.Add($"{N(EstadoPlantillaIdioma.EnRevision)} en revisión");
            if (N(EstadoPlantillaIdioma.Rechazada) > 0) partes.Add(Formatos.Plural(N(EstadoPlantillaIdioma.Rechazada), "rechazada", "rechazadas"));
            if (N(EstadoPlantillaIdioma.Cambiada) > 0) partes.Add(Formatos.Plural(N(EstadoPlantillaIdioma.Cambiada), "cambiada sin enviar", "cambiadas sin enviar"));
            partes.Add($"{N(EstadoPlantillaIdioma.Falta)} por crear");
            return $"{Formatos.Plural(estados.Count, "plantilla e idioma", "plantillas e idiomas")}: {string.Join(" · ", partes)}";
        }
    }

    public string Recuento => Filas.Count == _datos.Count ? "" : $"{Filas.Count} de {_datos.Count}";

    /// <summary>Estado en ese idioma con el texto de la pantalla: si difiere del de Meta, «cambiada».</summary>
    internal EstadoPlantillaIdioma EstadoDe(FilaPlantillaWhatsApp d, string idioma)
    {
        if (!d.Idiomas.Contains(idioma)) return EstadoPlantillaIdioma.NoHaceFalta;
        if (!d.Textos.TryGetValue(idioma, out var t)) return EstadoPlantillaIdioma.Falta;
        if (_borrador.TryGetValue((d.Nombre, idioma), out var b)) t = t with { Cuerpo = b.Cuerpo };
        return t.Estado;
    }

    public static string TextoEstado(EstadoPlantillaIdioma e) => e switch
    {
        EstadoPlantillaIdioma.Aprobada => "aprobada",
        EstadoPlantillaIdioma.EnRevision => "en revisión en Meta",
        EstadoPlantillaIdioma.Rechazada => "rechazada por Meta",
        EstadoPlantillaIdioma.Cambiada => "cambiada aquí, sin enviar a Meta",
        EstadoPlantillaIdioma.Falta => "falta crearla en Meta",
        _ => "no hace falta en este idioma",
    };

    // ---------- detalle ----------
    public ComandoDelegado SeleccionarCommand { get; }
    public ComandoDelegado RestaurarCommand { get; }
    public ComandoDelegado CopiarNombreCommand { get; }
    public ComandoDelegado CopiarTextoCommand { get; }
    public ComandoDelegado CopiarEjemplosCommand { get; }
    public ComandoDelegado NuevaPlantillaCommand { get; }
    public ComandoDelegado EditarPropiaCommand { get; }
    public ComandoDelegado BorrarPropiaCommand { get; }
    public ComandoDelegado AbrirAdministradorCommand { get; }

    private FilaPlantillaVM? _filaActual;
    public FilaPlantillaVM? FilaActual { get => _filaActual; private set { if (Fijar(ref _filaActual, value)) Avisar(nameof(HayActual)); } }
    public bool HayActual => FilaActual is not null;

    private string _idiomaActual = "es";
    public string IdiomaActual { get => _idiomaActual; private set => Fijar(ref _idiomaActual, value); }

    /// <summary>Idiomas que necesita la plantilla elegida, para las pestañas del detalle.</summary>
    public IReadOnlyList<CeldaPlantillaVM> CeldasActuales => FilaActual?.Celdas.Where(c => c.HaceFalta).ToList() ?? [];

    public void Seleccionar(CeldaPlantillaVM celda)
    {
        // La celda puede ser de una fila anterior a un refresco: se busca la de ahora.
        var fila = Filas.FirstOrDefault(f => f.Nombre == celda.Fila.Nombre) ?? celda.Fila;
        FilaActual = fila;
        IdiomaActual = celda.Idioma;
        MarcarSeleccion();
        CargarDetalle();
    }

    private void MarcarSeleccion()
    {
        foreach (var f in Filas)
            foreach (var c in f.Celdas)
                c.Seleccionada = f.Nombre == FilaActual?.Nombre && c.Idioma == IdiomaActual;
    }

    public string Titulo => FilaActual?.Nombre ?? "";
    public string TituloEstado => FilaActual is null ? "" : $"{CatalogoPlantillasWhatsApp.NombreIdioma(IdiomaActual)}: {TextoEstado(EstadoActual)}";
    public EstadoPlantillaIdioma EstadoActual => FilaActual is null ? EstadoPlantillaIdioma.NoHaceFalta : EstadoDe(FilaActual.Datos, IdiomaActual);
    public string Categoria => "Utilidad (aviso de servicio, no marketing)";
    public string Cabecera => FilaActual?.Datos.CabeceraDocumento == true ? "Documento (PDF)" : "Sin cabecera";
    public string Desde => FilaActual?.Datos.Desde ?? "";
    public string Uso => FilaActual?.Datos.Uso ?? "";
    public bool EsPropia => FilaActual?.Datos.Propia == true;
    public bool EsPropuesta => FilaActual?.Datos.Propuesta == true;

    private string _cuerpo = "";
    public string Cuerpo
    {
        get => _cuerpo;
        set
        {
            if (!Fijar(ref _cuerpo, value ?? "") || _cargandoDetalle || FilaActual is null) return;
            GuardarBorrador();
        }
    }

    public ObservableCollection<HuecoPlantillaVM> Huecos { get; } = [];

    internal void EjemploCambiado()
    {
        if (_cargandoDetalle || FilaActual is null) return;
        GuardarBorrador();
    }

    private void GuardarBorrador()
    {
        // Los huecos siguen al texto: si se añade {{4}}, aparece su fila para el ejemplo.
        SincronizarHuecos();
        _borrador[(FilaActual!.Nombre, IdiomaActual)] = (Cuerpo, Huecos.Select(h => h.Ejemplo).ToList());
        AvisarDetalle();
        FilaActual.Celdas.First(c => c.Idioma == IdiomaActual).Refrescar();
        Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Resumen));
    }

    private void SincronizarHuecos()
    {
        var n = PlantillasEditables.Huecos(Cuerpo).DefaultIfEmpty(0).Max();
        if (n == Huecos.Count) return;
        _cargandoDetalle = true;
        var descripciones = FilaActual!.Datos.Huecos;
        while (Huecos.Count > n) Huecos.RemoveAt(Huecos.Count - 1);
        while (Huecos.Count < n)
        {
            var i = Huecos.Count;
            Huecos.Add(new HuecoPlantillaVM(this, i + 1, i < descripciones.Count ? descripciones[i].Descripcion : "", ""));
        }
        _cargandoDetalle = false;
    }

    private (string Cuerpo, IReadOnlyList<string> Ejemplos) Guardado(string nombre, string idioma)
    {
        var d = _datos.FirstOrDefault(x => x.Nombre == nombre);
        return d is not null && d.Textos.TryGetValue(idioma, out var t) ? (t.Cuerpo, t.Ejemplos) : ("", []);
    }

    private void CargarDetalle()
    {
        _cargandoDetalle = true;
        Huecos.Clear();
        if (FilaActual is { } f)
        {
            var (cuerpo, ejemplos) = _borrador.TryGetValue((f.Nombre, IdiomaActual), out var b) ? b : Guardado(f.Nombre, IdiomaActual);
            _cuerpo = cuerpo;
            var n = Math.Max(PlantillasEditables.Huecos(cuerpo).DefaultIfEmpty(0).Max(), f.Datos.Propia ? f.Datos.Huecos.Count : 0);
            for (var i = 0; i < n; i++)
                Huecos.Add(new HuecoPlantillaVM(this, i + 1, i < f.Datos.Huecos.Count ? f.Datos.Huecos[i].Descripcion : "", i < ejemplos.Count ? ejemplos[i] : ""));
        }
        else _cuerpo = "";
        _cargandoDetalle = false;
        Avisar(nameof(Cuerpo), nameof(Titulo), nameof(Categoria), nameof(Cabecera), nameof(Desde), nameof(Uso), nameof(EsPropia), nameof(EsPropuesta), nameof(CeldasActuales));
        AvisarDetalle();
    }

    private void AvisarDetalle() =>
        Avisar(nameof(VistaPrevia), nameof(TituloEstado), nameof(EstadoActual), nameof(AvisoTexto), nameof(ErrorTexto), nameof(HayError), nameof(Caracteres), nameof(PuedeRestaurar));

    /// <summary>El mensaje como lo verá el cliente, con cada hueco sustituido por su ejemplo.</summary>
    public string VistaPrevia => PlantillasEditables.Rellenar(Cuerpo, Huecos.Select(h => h.Ejemplo).ToList());

    public string Caracteres => $"{Cuerpo.Length} / {PlantillasEditables.LongitudMaxima}";

    /// <summary>Lo que Meta rechazaría del texto, o vacío.</summary>
    public string ErrorTexto => FilaActual is null ? "" :
        PlantillasEditables.ValidarTexto(FilaActual.Nombre, IdiomaActual, Cuerpo, Huecos.Select(h => h.Ejemplo).ToList()) is { } e ? $"{e.Mensaje} {e.AccionCorrectora}" : "";

    public bool HayError => ErrorTexto.Length > 0;

    /// <summary>Aviso del detalle: cambiar una aprobada la devuelve a revisión, o el texto es una propuesta por revisar.</summary>
    public string AvisoTexto => FilaActual is null ? "" : EstadoActual switch
    {
        EstadoPlantillaIdioma.Cambiada =>
            "Has cambiado el texto de una plantilla que ya está en Meta. Al enviarla volverá a revisión (Meta deja cambiar una aprobada una vez al día y 10 al mes); mientras, se sigue mandando la aprobada.",
        EstadoPlantillaIdioma.Rechazada => "Meta la ha rechazado: revisa el texto y vuelve a pedir la aprobación.",
        _ when EsPropuesta || (IdiomaActual is "de" or "fr" or "it" && !EsPropia) => "Texto propuesto por el programa: revísalo antes de crearla en Meta.",
        _ => "",
    };

    public bool PuedeRestaurar => FilaActual is { Datos.Propia: false } f && f.Datos.TextoBase(IdiomaActual) is { } t && t != Cuerpo;

    private void Restaurar()
    {
        if (FilaActual is not { } f || f.Datos.TextoBase(IdiomaActual) is not { } texto) return;
        var ejemplos = CatalogoPlantillasWhatsApp.Buscar(f.Nombre)!.Huecos.Select(h => h.Ejemplo).ToList();
        _borrador[(f.Nombre, IdiomaActual)] = (texto, ejemplos);
        CargarDetalle();
        f.Celdas.First(c => c.Idioma == IdiomaActual).Refrescar();
        Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Resumen));
        _avisar("Texto del programa puesto. Guarda con Ctrl+G para quedártelo.");
    }

    private void CopiarYAvisar(string texto, string que)
    {
        Copiar(texto);
        _avisar($"Copiado {que} de «{FilaActual?.Nombre}». Pégalo en el Administrador de WhatsApp.");
    }

    // ---------- plantillas propias ----------
    private async Task NuevaPlantillaAsync()
    {
        if (PedirPlantillaPropia(null) is not { } p) return;
        var r = await _plantillas.GuardarPropiaAsync(_idSociedad, p, _operador);
        if (!r.EsCorrecto) { _avisar(r.Errores[0].Mensaje + " " + r.Errores[0].AccionCorrectora); return; }
        await RecargarYElegirAsync(p.Nombre, p.Idiomas[0]);
        _avisar($"Plantilla «{p.Nombre}» creada. Escribe su texto en cada idioma y guarda con Ctrl+G.");
    }

    private async Task EditarPropiaAsync()
    {
        if (FilaActual is not { Datos.Propia: true } f) return;
        var actual = new PlantillaPropia(f.Nombre, f.Datos.Uso, f.Datos.CabeceraDocumento, f.Datos.Idiomas, f.Datos.Huecos.Select(h => h.Descripcion).ToList());
        if (PedirPlantillaPropia(actual) is not { } p) return;
        var r = await _plantillas.GuardarPropiaAsync(_idSociedad, p, _operador, f.Nombre);
        if (!r.EsCorrecto) { _avisar(r.Errores[0].Mensaje + " " + r.Errores[0].AccionCorrectora); return; }
        foreach (var k in _borrador.Keys.Where(k => k.Nombre == f.Nombre).ToList()) _borrador.Remove(k);
        await RecargarYElegirAsync(p.Nombre, p.Idiomas.Contains(IdiomaActual) ? IdiomaActual : p.Idiomas[0]);
        _avisar($"Plantilla «{p.Nombre}» cambiada.");
    }

    private async Task BorrarPropiaAsync()
    {
        if (FilaActual is not { Datos.Propia: true } f) return;
        var enMeta = f.Datos.Textos.Values.Any(t => t.EstadoMeta is not null);
        var opcion = _preguntar("Borrar la plantilla", $"¿Borro la plantilla propia «{f.Nombre}» con sus textos en todos los idiomas?",
            enMeta ? ["Ya está en Meta: bórrala también en el Administrador de WhatsApp. Meta no deja volver a usar el nombre durante 30 días."] : null,
            [new OpcionMensaje("Borrar", "Borra la plantilla y sus textos de ProContaVF.", Peligro: true), new OpcionMensaje("Cancelar", "No borra nada.", Cancelar: true)]);
        if (opcion != 0) return;
        await _plantillas.BorrarPropiaAsync(_idSociedad, f.Nombre);
        foreach (var k in _borrador.Keys.Where(k => k.Nombre == f.Nombre).ToList()) _borrador.Remove(k);
        FilaActual = null;
        await RecargarAsync();
        _avisar($"Plantilla «{f.Nombre}» borrada.");
    }

    private async Task RecargarYElegirAsync(string nombre, string idioma)
    {
        _datos = await _plantillas.CargarAsync(_idSociedad);
        if (Filtro != FiltroTodas) _filtro = FiltroTodas;
        Avisar(nameof(Filtro));
        ConstruirFilas();
        if (Filas.FirstOrDefault(f => f.Nombre == nombre)?.Celdas.FirstOrDefault(c => c.Idioma == idioma) is { } c) Seleccionar(c);
    }

    private void RefrescarCeldas()
    {
        foreach (var c in Filas.SelectMany(f => f.Celdas)) c.Refrescar();
        Avisar(nameof(Resumen), nameof(TieneCambios), nameof(TextoCambios));
    }
}
