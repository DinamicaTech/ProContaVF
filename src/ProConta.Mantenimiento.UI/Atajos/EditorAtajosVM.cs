using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Input;
using ProConta.Mantenimiento.Atajos;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Mantenimiento.UI.Atajos;

/// <summary>Una operativa en la tabla de la pantalla de atajos.</summary>
public sealed class FilaAtajoVM : ModeloVista
{
    private readonly EditorAtajosVM _editor;

    internal FilaAtajoVM(EditorAtajosVM editor, Operativa operativa)
    {
        _editor = editor;
        Operativa = operativa;
    }

    public Operativa Operativa { get; }
    public string Id => Operativa.Id;
    public string Texto => Operativa.Texto;
    public string Descripcion => Operativa.Descripcion;
    public string Condicion => Operativa.Condicion;
    public string PorDefecto => Operativa.TeclaPorDefecto;
    public bool EsFija => Operativa.EsFija;
    public string Grupo => Operativa.NombreAmbito;
    public string GrupoAyuda => Operativa.DescripcionAmbito;
    /// <summary>Orden del grupo en la tabla: el de publicación, con las fijas al final.</summary>
    public int OrdenGrupo { get; internal set; }
    public int Orden { get; internal set; }

    public string Asignada => _editor.TeclaDe(Id);
    /// <summary>La tecla guardada, si la de la pantalla es distinta (se enseña tachada).</summary>
    public string? Anterior => _editor.GuardadaDe(Id) is var g && g != Asignada && g.Length > 0 ? g : null;
    public bool HayAnterior => Anterior is not null;
    public bool SinTecla => Asignada.Length == 0;
    public EstadoAtajo Estado => _editor.EstadoDe(Operativa);

    public string TextoEstado => Estado switch
    {
        EstadoAtajo.Fija => "Fija",
        EstadoAtajo.Choque => "Choque",
        EstadoAtajo.Cambiada => "Cambiada",
        EstadoAtajo.SinTecla => "Sin tecla",
        _ => "Por defecto"
    };

    public string AyudaEstado => Estado switch
    {
        EstadoAtajo.Fija => "La usa Windows o el control con el foco: no se cambia",
        EstadoAtajo.Choque => "Choca con otra operativa o no se puede usar: resuélvelo antes de guardar",
        EstadoAtajo.Cambiada => "Distinta de la tecla por defecto",
        EstadoAtajo.SinTecla => "Se ejecuta desde su menú o botón",
        _ => "La tecla por defecto del catálogo"
    };

    public string AyudaFila => $"{Descripcion}. Id: {Id}";

    internal void Refrescar() => Avisar(nameof(Asignada), nameof(Anterior), nameof(HayAnterior), nameof(SinTecla), nameof(Estado), nameof(TextoEstado), nameof(AyudaEstado));
}

/// <summary>Una tecla en la pestaña «Por tecla»: quién la usa en los ámbitos generales y en las pantallas.</summary>
public sealed record FilaTeclaVM(string Tecla, string Generales, string Pantallas, bool Choque, string AyudaUsos)
{
    public string TextoEstado => Choque ? "Choque" : "Correcta";
}

/// <summary>Una acción del aviso de la ficha: usar una tecla libre, intercambiar o quitársela a la otra operativa.</summary>
public sealed record AccionAviso(string Texto, string Ayuda, ICommand Comando, bool Propuesta);

/// <summary>
/// Pantalla «Atajos de teclado» (plataforma/atajos-de-teclado 2026-11-29 10:30, maqueta v2): todas las operativas del catálogo agrupadas por
/// ámbito, con la tecla por defecto y la asignada; búsqueda por texto, id o tecla («Pulsar tecla»); filtros por ámbito y por estado; ficha con la
/// captura de la tecla, el aviso con sus propuestas, Quitar, Restaurar y la vista previa; pestaña «Por tecla»; «Restaurar todo por defecto…».
/// Los cambios se guardan en AtajosTeclado y se aplican al catálogo al guardar, sin salir del programa. No deja guardar con choques.
/// </summary>
public sealed class EditorAtajosVM : ModeloVista, IEditorMantenimiento
{
    private readonly CatalogoAtajos _catalogo;
    private readonly IAlmacenAtajos _almacen;
    private readonly Action<string> _avisar;
    private readonly Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> _preguntar;
    private readonly Func<EditorAtajosVM, object> _crearVista;
    private object? _vista;
    private Dictionary<string, string> _guardada = new(StringComparer.Ordinal);
    private Dictionary<string, string> _borrador = new(StringComparer.Ordinal);
    private readonly List<FilaAtajoVM> _todas = [];
    private IReadOnlyList<FilaAtajoVM> _seleccion = [];

    public EditorAtajosVM(CatalogoAtajos catalogo, IAlmacenAtajos almacen, Action<string> avisar,
        Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar, Func<EditorAtajosVM, object>? crearVista = null)
    {
        _catalogo = catalogo;
        _almacen = almacen;
        _avisar = avisar;
        _preguntar = preguntar;
        _crearVista = crearVista ?? (vm => new VistaAtajosTeclado(vm));
        Filas = new ListCollectionView(_todas) { Filter = o => Visible((FilaAtajoVM)o) };
        Filas.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FilaAtajoVM.Grupo)));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaAtajoVM.OrdenGrupo), ListSortDirection.Ascending));
        Filas.SortDescriptions.Add(new SortDescription(nameof(FilaAtajoVM.Orden), ListSortDirection.Ascending));

        QuitarCommand = new ComandoDelegado(() => Poner(SeleccionEditable, _ => ""), () => PuedeEditar && SeleccionEditable.Any(f => f.Asignada.Length > 0));
        RestaurarCommand = new ComandoDelegado(() => Poner(SeleccionEditable, f => f.PorDefecto), () => PuedeEditar && SeleccionEditable.Any(f => f.Asignada != f.PorDefecto));
        VerQuienCommand = new ComandoDelegado(() => { if (Actual is { Asignada.Length: > 0 } f) FiltrarPorTecla(f.Asignada); }, () => Actual is { Asignada.Length: > 0 });
        FiltrarTeclaCommand = new ComandoDelegado(p => { if (p is FilaTeclaVM t) { FiltrarPorTecla(t.Tecla); PestanaPorTecla = false; } });
        RestaurarTodoCommand = new ComandoDelegado(RestaurarTodo, () => PuedeEditar);
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => PuedeEditar && TieneCambios && !HayChoques);
        CancelarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
        UsarEscritaCommand = new ComandoDelegado(() =>
        {
            if (string.IsNullOrWhiteSpace(TeclaEscrita)) return;
            var t = TeclasAtajo.Normalizar(TeclaEscrita);
            if (t is null) { Rechazar(TeclaEscrita.Trim(), $"«{TeclaEscrita.Trim()}» no es una tecla que ProContaVF sepa leer. Escríbela como Ctrl+Mayús+B, Alt+↑ o F7."); return; }
            Capturar(t);
        }, () => PuedeEditarActual);
    }

    // ---------- IEditorMantenimiento ----------
    public object Vista => _vista ??= _crearVista(this);

    public bool TieneCambios => _todas.Any(f => !f.EsFija && TeclaDe(f.Id) != GuardadaDe(f.Id));

    public int NumeroCambios => _todas.Count(f => !f.EsFija && TeclaDe(f.Id) != GuardadaDe(f.Id));

    public string TextoCambios => NumeroCambios == 0 ? "Sin cambios" : Formatos.Plural(NumeroCambios, "cambio sin guardar", "cambios sin guardar");

    public IReadOnlyList<string> DescribirCambios() =>
        _todas.Where(f => !f.EsFija && TeclaDe(f.Id) != GuardadaDe(f.Id))
              .Select(f => $"«{f.Texto}» ({f.Grupo}): {Nombre(GuardadaDe(f.Id))} → {Nombre(TeclaDe(f.Id))}").ToList();

    public async Task CargarAsync(bool soloLectura)
    {
        SoloLectura = soloLectura;
        var guardadas = await _almacen.LeerAsync();
        _catalogo.Aplicar(guardadas);
        _guardada = _catalogo.Asignacion().ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        _borrador = new Dictionary<string, string>(_guardada, StringComparer.Ordinal);
        ConstruirFilas();
        Refrescar();
    }

    public async Task<bool> GuardarAsync()
    {
        if (SoloLectura) { _avisar("Tu perfil es de consulta: no puedes cambiar los atajos."); return false; }
        if (ChoquesActuales() is { Count: > 0 } choques)
        {
            _avisar($"No he guardado los atajos: {TextoChoques(choques)}. Usa la propuesta de la ficha de cada uno.");
            return false;
        }
        if (!TieneCambios) return true;
        var n = NumeroCambios;
        var diferencias = _catalogo.Diferencias(_borrador);
        try
        {
            await _almacen.GuardarAsync(diferencias);
        }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException or ArgumentException)
        {
            _avisar(Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido guardar los atajos.",
                "Es posible que el fichero o la base de datos donde se guardan no esté disponible en este momento.",
                "Vuelve a pulsar Guardar; si sigue fallando, cierra y abre la pantalla."));
            return false;
        }
        _catalogo.Aplicar(diferencias);
        _guardada = new Dictionary<string, string>(_borrador, StringComparer.Ordinal);
        Refrescar();
        _avisar($"Guardado: {Formatos.Plural(n, "atajo", "atajos")}. Los menús, los botones y sus tooltips ya enseñan las teclas nuevas.");
        return true;
    }

    public void Descartar()
    {
        _borrador = new Dictionary<string, string>(_guardada, StringComparer.Ordinal);
        Refrescar();
        _avisar("Cambios de los atajos descartados.");
    }

    // ---------- estado ----------
    private bool _soloLectura;
    public bool SoloLectura { get => _soloLectura; private set { if (Fijar(ref _soloLectura, value)) Avisar(nameof(PuedeEditar), nameof(PuedeEditarActual)); } }
    public bool PuedeEditar => !SoloLectura;

    internal string TeclaDe(string id) => _borrador.TryGetValue(id, out var t) ? t : _catalogo.Tecla(id);
    internal string GuardadaDe(string id) => _guardada.TryGetValue(id, out var t) ? t : _catalogo.Tecla(id);
    internal EstadoAtajo EstadoDe(Operativa o) => ReglaAtajos.Estado(_catalogo.Operativas, o, _borrador);
    private IReadOnlyList<Operativa> ChoquesActuales() => ReglaAtajos.Choques(_catalogo.Operativas, _borrador);
    public bool HayChoques => ChoquesActuales().Count > 0;
    public int NumeroChoques => ChoquesActuales().Count;

    /// <summary>La asignación de la pantalla (para las pruebas).</summary>
    public IReadOnlyDictionary<string, string> Borrador => _borrador;

    private static string Nombre(string tecla) => tecla.Length == 0 ? "sin tecla" : tecla;
    private static string TextoChoques(IReadOnlyList<Operativa> c) =>
        (c.Count == 1 ? "hay un choque" : $"hay {c.Count} choques") + " (" + string.Join(", ", c.Select(o => "«" + o.Texto + "»")) + ")";

    // ---------- tabla ----------
    public ListCollectionView Filas { get; }

    /// <summary>Ámbitos del filtro: «Todos los ámbitos» y cada ámbito no fijo, con su clave.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Ambitos { get; private set; } = [];

    private void ConstruirFilas()
    {
        _todas.Clear();
        var grupos = new List<string>();
        var i = 0;
        foreach (var o in _catalogo.Operativas)
        {
            var f = new FilaAtajoVM(this, o);
            if (!grupos.Contains(f.Grupo) && !o.EsFija) grupos.Add(f.Grupo);
            f.Orden = i++;
            _todas.Add(f);
        }
        foreach (var f in _todas) f.OrdenGrupo = f.EsFija ? int.MaxValue : grupos.IndexOf(f.Grupo);
        Ambitos = [new("*", "Todos los ámbitos"), .. _catalogo.Operativas.Where(o => !o.EsFija).DistinctBy(o => o.ClaveAmbito).Select(o => new KeyValuePair<string, string>(o.ClaveAmbito, o.NombreAmbito))];
        Avisar(nameof(Ambitos));
        Filas.Refresh();
    }

    private string _busqueda = "";
    /// <summary>Texto que se busca en el texto, el id, la descripción y la tecla de cada operativa.</summary>
    public string Busqueda
    {
        get => _busqueda;
        set { if (Fijar(ref _busqueda, value ?? "")) { _filtroTecla = null; Avisar(nameof(FiltroTecla)); Filtrar(); } }
    }

    private string? _filtroTecla;
    /// <summary>Tecla buscada con «Pulsar tecla» o «Ver quién más usa esta tecla»: la lista enseña quién la usa (asignada o por defecto).</summary>
    public string? FiltroTecla => _filtroTecla;

    private string _ambito = "*";
    public string Ambito { get => _ambito; set { if (Fijar(ref _ambito, value ?? "*")) Filtrar(); } }

    private string _estado = "todas";
    /// <summary>Filtro de estado: «todas», «cambiadas», «choques» o «sintecla».</summary>
    public string FiltroEstado
    {
        get => _estado;
        set { if (Fijar(ref _estado, value ?? "todas")) { Avisar(nameof(FiltroTodas), nameof(FiltroCambiadas), nameof(FiltroChoques), nameof(FiltroSinTecla)); Filtrar(); } }
    }
    public bool FiltroTodas { get => _estado == "todas"; set { if (value) FiltroEstado = "todas"; } }
    public bool FiltroCambiadas { get => _estado == "cambiadas"; set { if (value) FiltroEstado = "cambiadas"; } }
    public bool FiltroChoques { get => _estado == "choques"; set { if (value) FiltroEstado = "choques"; } }
    public bool FiltroSinTecla { get => _estado == "sintecla"; set { if (value) FiltroEstado = "sintecla"; } }

    private bool _verFijas;
    public bool VerFijas { get => _verFijas; set { if (Fijar(ref _verFijas, value)) Filtrar(); } }

    public int Visibles => _todas.Count(Visible);
    public string TextoVacio => _filtroTecla is { } t ? $"Nadie usa {t}: está libre en todos los ámbitos." : "Ninguna operativa coincide con la búsqueda o el filtro.";
    public bool SinFilas => Visibles == 0;

    private bool Visible(FilaAtajoVM f)
    {
        if (f.EsFija && !_verFijas) return false;
        if (_ambito != "*" && f.Operativa.ClaveAmbito != _ambito) return false;
        var e = f.Estado;
        if (_estado == "cambiadas" && e != EstadoAtajo.Cambiada) return false;
        if (_estado == "choques" && e != EstadoAtajo.Choque) return false;
        if (_estado == "sintecla" && f.Asignada.Length > 0) return false;
        if (_filtroTecla is { } t) return f.Asignada == t || f.PorDefecto == t;
        if (_busqueda.Trim().Length > 0)
        {
            var q = Plano(_busqueda.Trim());
            var texto = Plano($"{f.Texto} {f.Id} {f.Asignada} {f.Descripcion}");
            if (!texto.Contains(q, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    private static string Plano(string s)
    {
        var d = s.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    /// <summary>La lista enseña quién usa esa tecla en cualquier ámbito (y vuelve a la pestaña «Por operativa»).</summary>
    public void FiltrarPorTecla(string tecla)
    {
        _busqueda = tecla;
        _filtroTecla = tecla;
        _ambito = "*";
        _estado = "todas";
        Avisar(nameof(Busqueda), nameof(FiltroTecla), nameof(Ambito), nameof(FiltroEstado), nameof(FiltroTodas), nameof(FiltroCambiadas), nameof(FiltroChoques), nameof(FiltroSinTecla));
        PestanaPorTecla = false;
        Filtrar();
        _avisar($"Quién usa {tecla}: {Formatos.Plural(Visibles, "operativa", "operativas")}.");
    }

    /// <summary>La tabla se está volviendo a filtrar: la vista no debe tomar como selección del operador la que se pierde al refrescar.</summary>
    public bool Refrescando { get; private set; }

    /// <summary>La tabla se ha vuelto a filtrar: la vista vuelve a seleccionar <see cref="Seleccion"/>.</summary>
    public event EventHandler? FilasRefrescadas;

    private void Filtrar()
    {
        Refrescando = true;
        try { Filas.Refresh(); }
        finally { Refrescando = false; }
        var visibles = _seleccion.Where(Visible).ToList();
        if (visibles.Count != _seleccion.Count) Seleccion = visibles;
        FilasRefrescadas?.Invoke(this, EventArgs.Empty);
        Avisar(nameof(Visibles), nameof(SinFilas), nameof(TextoVacio));
    }

    // ---------- selección y ficha ----------
    /// <summary>Las filas seleccionadas (selección normal de Windows en la tabla).</summary>
    public IReadOnlyList<FilaAtajoVM> Seleccion
    {
        get => _seleccion;
        set
        {
            _seleccion = value ?? [];
            _rechazo = null;
            TeclaEscrita = "";
            Avisar(nameof(Seleccion), nameof(Actual), nameof(HayUna), nameof(HayVarias), nameof(SinSeleccion), nameof(TextoVarias), nameof(PuedeEditarActual));
            AvisarFicha();
        }
    }

    private IEnumerable<FilaAtajoVM> SeleccionEditable => _seleccion.Where(f => !f.EsFija);
    public FilaAtajoVM? Actual => _seleccion.Count == 1 ? _seleccion[0] : null;
    public bool HayUna => _seleccion.Count == 1;
    public bool HayVarias => _seleccion.Count > 1;
    public bool SinSeleccion => _seleccion.Count == 0;
    public bool PuedeEditarActual => PuedeEditar && Actual is { EsFija: false };

    public string TextoVarias
    {
        get
        {
            var fijas = _seleccion.Count(f => f.EsFija);
            return (fijas > 0 ? $"{Formatos.Plural(fijas, "es fija y no cambia", "son fijas y no cambian")}. " : "") + "Puedes quitarles la tecla o volver a la de por defecto a la vez.";
        }
    }

    public string AmbitoActual => Actual is { } f ? $"{f.Operativa.NombreAmbito} · {f.Operativa.DescripcionAmbito}" : "";
    public string CondicionActual => Actual?.Operativa.CondicionTexto ?? "";
    public string DondeActual => Actual?.Operativa.Donde ?? "";
    public string? AntesActual => Actual?.Operativa.Antes;
    public bool HayAntesActual => AntesActual is not null;
    public string TextoFija => Actual is { } f && f.Id.StartsWith("Correo.", StringComparison.Ordinal)
        ? "Esta tecla la usa el editor de texto del correo cuando tiene el foco. Sale en la lista para que sepas que existe; no se puede cambiar."
        : "Esta tecla la usa Windows o el control que tiene el foco. Sale en la lista para que sepas que existe; no se puede cambiar.";

    private (string Tecla, string Mensaje)? _rechazo;

    /// <summary>Nivel del aviso de la ficha: «ok», «aviso» (choque) o «error» (no válida).</summary>
    public string NivelAviso => _rechazo is not null ? "error" : Validacion?.Nivel switch
    {
        NivelValidacion.Choque => "aviso",
        NivelValidacion.NoValida => "error",
        _ => "ok"
    };

    private ValidacionTecla? Validacion => Actual is { EsFija: false } f ? ReglaAtajos.Validar(_catalogo.Operativas, f.Id, f.Asignada, _borrador) : null;

    public string MensajeAviso => _rechazo?.Mensaje ?? Validacion?.Mensaje ?? "";

    /// <summary>Acciones del aviso: teclas libres propuestas, intercambiar, quitársela a la otra o dejar la que tenía.</summary>
    public IReadOnlyList<AccionAviso> AccionesAviso
    {
        get
        {
            if (Actual is not { EsFija: false } f || !PuedeEditar) return [];
            var lista = new List<AccionAviso>();
            if (_rechazo is { } r)
            {
                foreach (var p in ReglaAtajos.Propuestas(_catalogo.Operativas, f.Id, r.Tecla, _borrador))
                    lista.Add(new($"Usar {p}", $"Asigna {p}, que está libre en este ámbito", new ComandoDelegado(() => Capturar(p)), true));
                var anterior = f.Asignada;
                lista.Add(new($"Dejar {Nombre(anterior)}", "Vuelve a la tecla que tenía", new ComandoDelegado(() => { _rechazo = null; AvisarFicha(); }), false));
                return lista;
            }
            var v = Validacion!;
            if (v.EsCorrecta || f.Asignada.Length == 0) return [];
            foreach (var p in ReglaAtajos.Propuestas(_catalogo.Operativas, f.Id, f.Asignada, _borrador))
                lista.Add(new($"Usar {p}", $"Asigna {p}, que está libre en este ámbito", new ComandoDelegado(() => Capturar(p)), true));
            if (v.Nivel == NivelValidacion.Choque && v.Conflictos.Count == 1)
            {
                var c = v.Conflictos[0];
                var tecla = f.Asignada;
                var previa = GuardadaDe(f.Id) != tecla ? GuardadaDe(f.Id) : f.PorDefecto != tecla ? f.PorDefecto : "";
                if (previa.Length > 0 && ReglaAtajos.MotivoNoValida(previa) is null)
                {
                    var prueba = new Dictionary<string, string>(_borrador, StringComparer.Ordinal) { [c.Id] = previa, [f.Id] = tecla };
                    if (ReglaAtajos.Conflictos(_catalogo.Operativas, c.Id, previa, prueba).Count == 0)
                        lista.Add(new($"Intercambiar: «{c.Texto}» pasa a {previa}", $"«{c.Texto}» pasa a {previa}",
                            new ComandoDelegado(() => { Asignar(c.Id, previa); _avisar($"«{c.Texto}» pasa a {previa}."); }), false));
                }
                lista.Add(new($"Quitársela a «{c.Texto}»", $"«{c.Texto}» se queda sin tecla",
                    new ComandoDelegado(() => { Asignar(c.Id, ""); _avisar($"«{c.Texto}» se queda sin tecla."); }), false));
            }
            return lista;
        }
    }

    public string TextoRestaurar => Actual is { } f ? $"Vuelve a {Nombre(f.PorDefecto)}, la tecla del catálogo" : "Vuelve a la tecla del catálogo en las seleccionadas";

    /// <summary>Vista previa del menú: el texto y la tecla.</summary>
    public string PreviaMenuTecla => Actual?.Asignada ?? "";
    /// <summary>Vista previa del tooltip: «descripción · tecla».</summary>
    public string PreviaTooltip => Actual is { } f ? (f.Asignada.Length > 0 ? f.Descripcion + " · " + f.Asignada : f.Descripcion) : "";

    private string _teclaEscrita = "";
    /// <summary>Tecla escrita a mano («Ctrl+Mayús+B»), para las combinaciones que no se pueden pulsar.</summary>
    public string TeclaEscrita { get => _teclaEscrita; set => Fijar(ref _teclaEscrita, value ?? ""); }

    /// <summary>
    /// Tecla pulsada (o elegida en una propuesta) para la operativa de la ficha. Si no se puede asignar (reservada, de edición o una letra sola),
    /// no se asigna: la ficha enseña por qué y qué usar en su lugar.
    /// </summary>
    public void Capturar(string tecla)
    {
        if (Actual is not { EsFija: false } f || !PuedeEditar) return;
        if (ReglaAtajos.MotivoNoValida(tecla) is { } motivo) { Rechazar(tecla, motivo); return; }
        _rechazo = null;
        TeclaEscrita = "";
        Asignar(f.Id, tecla);
        _avisar($"«{f.Texto}»: {Nombre(tecla)}.");
    }

    private void Rechazar(string tecla, string motivo)
    {
        _rechazo = (tecla, motivo);
        AvisarFicha();
        _avisar($"{tecla}: no se puede asignar.");
    }

    private void Asignar(string id, string tecla)
    {
        _borrador[id] = tecla;
        Refrescar();
    }

    private void Poner(IEnumerable<FilaAtajoVM> filas, Func<FilaAtajoVM, string> tecla)
    {
        foreach (var f in filas.ToList()) _borrador[f.Id] = tecla(f);
        _rechazo = null;
        Refrescar();
    }

    private void RestaurarTodo()
    {
        var cambian = _todas.Where(f => !f.EsFija && f.Asignada != f.PorDefecto).ToList();
        if (cambian.Count == 0)
        {
            _preguntar("Restaurar todo por defecto", "Todas las operativas ya tienen su tecla por defecto: no hay nada que restaurar.", null,
                [new OpcionMensaje("Cerrar", "Cierra el aviso", Principal: true, Cancelar: true)]);
            return;
        }
        var detalle = cambian.Select(f => $"{f.Texto} ({f.Grupo}): {Nombre(f.Asignada)} → {Nombre(f.PorDefecto)}").ToList();
        var r = _preguntar("Restaurar todo por defecto",
            $"Volverán a su tecla del catálogo {Formatos.Plural(cambian.Count, "operativa", "operativas")}. No se guarda hasta que pulses Guardar.", detalle,
            [new OpcionMensaje("Restaurar", "Pone la tecla por defecto en todas", Principal: true), new OpcionMensaje("Cancelar", "Vuelve sin cambiar nada", Cancelar: true)]);
        if (r != 0) return;
        Poner(cambian, f => f.PorDefecto);
    }

    // ---------- por tecla ----------
    private bool _pestanaPorTecla;
    public bool PestanaPorTecla { get => _pestanaPorTecla; set { if (Fijar(ref _pestanaPorTecla, value)) Avisar(nameof(PestanaPorOperativa)); } }
    public bool PestanaPorOperativa { get => !_pestanaPorTecla; set => PestanaPorTecla = !value; }

    public IReadOnlyList<FilaTeclaVM> Teclas
    {
        get
        {
            var porTecla = _todas.Where(f => !f.EsFija && f.Asignada.Length > 0).GroupBy(f => f.Asignada);
            return porTecla
                .OrderBy(g => System.Text.RegularExpressions.Regex.IsMatch(g.Key.Split('+')[^1], "^F\\d") ? 0 : 1)
                .ThenBy(g => g.Key, StringComparer.Create(Formatos.Cultura, CompareOptions.None))
                .Select(g =>
                {
                    var gen = g.Where(f => f.Operativa.Ambito is AmbitoAtajo.Global or AmbitoAtajo.Comun or AmbitoAtajo.Tabla or AmbitoAtajo.Campo).ToList();
                    var pan = g.Except(gen).ToList();
                    static string Uso(FilaAtajoVM f) => $"{f.Grupo} · {f.Texto}";
                    return new FilaTeclaVM(g.Key, gen.Count == 0 ? "—" : string.Join("\n", gen.Select(Uso)), pan.Count == 0 ? "—" : string.Join("\n", pan.Select(Uso)),
                        g.Any(f => f.Estado == EstadoAtajo.Choque), string.Join("\n", g.Select(f => $"{Uso(f)} ({f.Id})")) + "\nClic: ver estas operativas en la lista");
                }).ToList();
        }
    }

    // ---------- pie ----------
    public string MensajePie
    {
        get
        {
            var choques = ChoquesActuales();
            if (choques.Count > 0) return $"{(choques.Count == 1 ? "Hay un choque" : $"Hay {choques.Count} choques")}: {string.Join(", ", choques.Select(c => "«" + c.Texto + "»"))}. Resuélvelo para poder guardar.";
            if (SoloLectura) return "Solo consulta: tu perfil no puede cambiar los atajos.";
            return NumeroCambios > 0 ? $"{Formatos.Plural(NumeroCambios, "cambio", "cambios")} sin guardar. Se aplicarán a todos los operadores." : "Sin cambios pendientes.";
        }
    }

    public string AyudaGuardar => HayChoques ? "No se puede guardar con choques: usa la propuesta de la ficha de cada uno" : "Guarda los atajos para todos los operadores";

    public ICommand QuitarCommand { get; }
    public ICommand RestaurarCommand { get; }
    public ICommand VerQuienCommand { get; }
    public ICommand FiltrarTeclaCommand { get; }
    public ICommand RestaurarTodoCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand CancelarCommand { get; }
    public ICommand UsarEscritaCommand { get; }

    private void AvisarFicha() =>
        Avisar(nameof(NivelAviso), nameof(MensajeAviso), nameof(AccionesAviso), nameof(TextoRestaurar), nameof(PreviaMenuTecla), nameof(PreviaTooltip),
            nameof(AmbitoActual), nameof(CondicionActual), nameof(DondeActual), nameof(AntesActual), nameof(HayAntesActual), nameof(TextoFija));

    private void Refrescar()
    {
        foreach (var f in _todas) f.Refrescar();
        // Solo se vuelve a filtrar si el filtro depende de las teclas; así la tabla no pierde la fila elegida en cada cambio.
        if (_estado != "todas" || _filtroTecla is not null || _busqueda.Trim().Length > 0) Filtrar();
        AvisarFicha();
        Avisar(nameof(TieneCambios), nameof(NumeroCambios), nameof(TextoCambios), nameof(HayChoques), nameof(NumeroChoques), nameof(MensajePie), nameof(AyudaGuardar), nameof(Teclas));
        CommandManager.InvalidateRequerySuggested();
    }
}
