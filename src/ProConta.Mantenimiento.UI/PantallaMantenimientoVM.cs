using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Mantenimiento.UI;

/// <summary>Entrada de la navegación: el rótulo de una categoría o un mantenimiento.</summary>
public sealed class EntradaNavegacion(string texto, IProveedorMantenimiento? proveedor)
{
    public string Texto { get; } = texto;
    public IProveedorMantenimiento? Proveedor { get; } = proveedor;
    public bool EsCategoria => Proveedor is null;
    public string Ayuda => Proveedor?.Finalidad ?? Texto;
}

/// <summary>Fila de la lista de registros con los textos de las columnas ya formateados.</summary>
public sealed class FilaRegistro(RegistroMantenimiento registro, IProveedorMantenimiento proveedor)
{
    public RegistroMantenimiento Registro { get; } = registro;
    public IReadOnlyList<string> Celdas { get; } = proveedor.Columnas.Select(c => PantallaMantenimientoVM.Formatear(proveedor.Campos.FirstOrDefault(x => x.Clave == c.Clave), registro[c.Clave])).ToList();
    public string Titulo { get; } = proveedor.TituloRegistro(registro);
    public bool Coincide(string filtro) => string.IsNullOrWhiteSpace(filtro) || Celdas.Append(Titulo).Any(c => ServicioMantenimiento.Plano(c).Contains(ServicioMantenimiento.Plano(filtro)));
}

/// <summary>
/// Grupo de campos del editor: el formulario directo si es el único, una sección plegable si hay pocos y una pestaña si hay muchos
/// (plataforma/mantenimiento 2026-11-18). Sus cuentas se ven como tabla y el resto de campos encima, como «Parámetros».
/// </summary>
public sealed class GrupoEdicion(string titulo, IReadOnlyList<CampoEdicionVM> campos, string clave = "")
{
    public string Clave { get; } = clave;
    public string Titulo { get; } = titulo;
    public IReadOnlyList<CampoEdicionVM> Campos { get; } = campos;
    /// <summary>Las cuentas que se eligen en el buscador: van en la tabla de cuentas.</summary>
    public IReadOnlyList<CampoEdicionVM> Cuentas => Campos.Where(c => c.EsCuenta).ToList();
    public IReadOnlyList<CampoEdicionVM> Parametros => Campos.Where(c => !c.EsCuenta).ToList();
    public int CuentasSinAsignar => Cuentas.Count(c => c.SinAsignar);
}

/// <summary>
/// Campo del editor: guarda el texto que escribe el operador, lo convierte al tipo del campo y muestra su error en el
/// propio campo (borde rojo, icono y tooltip) a través de <see cref="INotifyDataErrorInfo"/>.
/// </summary>
public sealed class CampoEdicionVM : ModeloVista, INotifyDataErrorInfo
{
    private readonly PantallaMantenimientoVM _pantalla;
    private string _texto = "";
    private bool _marcado;
    private OpcionCampo? _opcion;
    private string? _errorFormato;

    internal CampoEdicionVM(PantallaMantenimientoVM pantalla, CampoMantenimiento definicion, RegistroMantenimiento registro)
    {
        _pantalla = pantalla;
        Definicion = definicion;
        var valor = registro[definicion.Clave];
        Bloqueo = registro.Bloqueos.TryGetValue(definicion.Clave, out var b) ? b
            : definicion.SoloAlta && !registro.EsNuevo ? "Se fija al crear el registro y ya no se cambia." : null;
        if (definicion.Tipo == TipoCampo.Logico) _marcado = valor is true;
        else if (definicion.Tipo == TipoCampo.Lista) _opcion = Opciones.FirstOrDefault(o => Equals(Normalizar(o.Valor), Normalizar(valor))) ?? Opciones.FirstOrDefault(o => o.Valor is null);
        else if (definicion.Tipo == TipoCampo.ListaAbierta)
            _texto = valor is null ? "" : Opciones.FirstOrDefault(o => Equals(Normalizar(o.Valor), Normalizar(valor)))?.Texto ?? Convert.ToString(valor, CultureInfo.CurrentCulture) ?? "";
        else _texto = PantallaMantenimientoVM.Formatear(definicion, valor);
        BuscarCuentaCommand = new ComandoDelegado(() => _ = BuscarCuentaAsync(), () => PuedeBuscarCuenta);
        ElegirReferenciaCommand = new ComandoDelegado(() => _ = ElegirReferenciaAsync(), () => PuedeElegirReferencia);
        if (definicion.Tipo == TipoCampo.Referencia)
        {
            _valorReferencia = valor;
            if (valor is not null && Opciones.Count == 0) _ = MostrarReferenciaAsync(valor);
        }
    }

    public CampoMantenimiento Definicion { get; }
    public string Clave => Definicion.Clave;
    public string Etiqueta => Definicion.Etiqueta + (Definicion.Obligatorio ? " *" : "");
    public TipoCampo Tipo => Definicion.Tipo;
    public IReadOnlyList<OpcionCampo> Opciones => Definicion.Opciones ?? [];
    public string? Bloqueo { get; }
    public bool SoloLectura => Definicion.SoloLectura || Bloqueo is not null || _pantalla.SoloLectura;
    public bool Pendiente => Definicion.Pendiente;

    public string Ayuda => string.Join(Environment.NewLine, new[]
    {
        Error, Bloqueo, Definicion.Ayuda, Definicion.Pendiente ? "Significado pendiente de confirmar." : null,
        Definicion.Longitud is int l && !SoloLectura && !EsCuenta && Tipo != TipoCampo.Referencia && Tipo is not (TipoCampo.Logico or TipoCampo.Lista or TipoCampo.ListaAbierta) ? $"Hasta {l} caracteres." : null,
        Tipo == TipoCampo.ListaAbierta ? "Elige una opción o escribe una nueva." : null,
        PuedeBuscarCuenta ? "Clic, Intro, F4 o la lupa: elegir la cuenta o crear una subcuenta. Supr la quita." : null,
        PuedeElegirReferencia ? $"Clic, Intro, F4 o la lupa: elegir en «{ProveedorReferencia!.Titulo}» o dar de alta uno nuevo. Supr lo quita." : null
    }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>Ayuda de la etiqueta: el nombre completo (por si no cabe en dos líneas) y la ayuda del campo.</summary>
    public string AyudaEtiqueta => string.IsNullOrEmpty(Ayuda) ? Definicion.Etiqueta : Definicion.Etiqueta + Environment.NewLine + Ayuda;

    public string Texto
    {
        get => _texto;
        set
        {
            if (!Fijar(ref _texto, value ?? "")) return;
            _errorFormato = null;
            var t = _texto.Trim();
            object? v = t.Length == 0 ? null : t;
            if (t.Length > 0 && Tipo is TipoCampo.Entero or TipoCampo.Decimal or TipoCampo.Porcentaje or TipoCampo.Importe)
            {
                if (LeerNumero(t, out var n)) v = Tipo == TipoCampo.Entero && n == Math.Truncate(n) ? (int)n : n;
                else { _errorFormato = $"{Definicion.Etiqueta}: escribe un número (por ejemplo 1.234,56)."; v = t; }
            }
            else if (t.Length > 0 && Tipo == TipoCampo.Fecha)
            {
                if (DateTime.TryParseExact(t, "dd/MM/yyyy", Formatos.Cultura, DateTimeStyles.None, out var f)) v = f;
                else { _errorFormato = $"{Definicion.Etiqueta}: escribe la fecha como dd/mm/aaaa."; v = t; }
            }
            else if (Tipo is TipoCampo.TextoLargo) v = string.IsNullOrWhiteSpace(_texto) ? null : _texto;
            else if (t.Length > 0 && Tipo is TipoCampo.ListaAbierta)
                v = Opciones.FirstOrDefault(o => string.Equals(o.Texto.Trim(), t, StringComparison.CurrentCultureIgnoreCase)) is { } elegida ? elegida.Valor : t;
            _pantalla.Cambiar(Clave, v);
            if (Tipo == TipoCampo.Cuenta) { RefrescarCuenta(); _pantalla.AvisarCuentas(); }
        }
    }

    // ---------- campos de cuenta (plataforma/mantenimiento 2026-11-12) ----------
    /// <summary>Con buscador de cuentas, el campo no se escribe: se elige siempre en el buscador (propietario 2026-11-12 12:16).</summary>
    public bool EsCuenta => Tipo == TipoCampo.Cuenta && _pantalla.Cuentas is not null;
    public bool PuedeBuscarCuenta => EsCuenta && !SoloLectura;
    public ICommand BuscarCuentaCommand { get; }

    public string AyudaBuscarCuenta =>
        $"Busca la cuenta en el plan del ejercicio {_pantalla.Contexto.Trabajo.Ejercicio}" +
        (Definicion.GruposCuenta.Count == 0 ? "" : $" (empieza en {string.Join(", ", Definicion.GruposCuenta)}; se puede quitar el filtro)") +
        (Definicion.SoloSubcuentas ? " o crea una subcuenta nueva." : ".");

    /// <summary>Abre el buscador de cuentas y pone en el campo la cuenta elegida o creada; cancelar no cambia nada.</summary>
    public async Task BuscarCuentaAsync()
    {
        if (!PuedeBuscarCuenta) return;
        if (_pantalla.ContextoCuentas is not { } contexto) { _pantalla.AvisarOperador("Guarda primero el registro: sus cuentas se eligen en el plan de su ejercicio."); return; }
        var codigo = await _pantalla.Cuentas!.ElegirAsync(Definicion, _texto.Trim(), contexto);
        if (codigo is not null) await _pantalla.RecargarPlanAsync();
        if (codigo is not null) Texto = codigo;
    }

    /// <summary>Supr en un campo de cuenta: lo deja vacío.</summary>
    public void VaciarCuenta() { if (PuedeBuscarCuenta) Texto = ""; }

    /// <summary>Nombre de la subcuenta en el plan del ejercicio, junto al código (propietario 2026-11-18 04:59).</summary>
    public string NombreCuenta => _texto.Trim() is { Length: > 0 } codigo
        ? _pantalla.NombreEnPlan(codigo) ?? (_pantalla.PlanCargado ? "No existe en el plan del ejercicio" : "")
        : Definicion.TieneAsignacionAutomatica ? "Sin asignar: elígela o pulsa «Auto»" : "Sin asignar";

    public bool SinAsignar => EsCuenta && _texto.Trim().Length == 0;
    public bool NoEnPlan => EsCuenta && _texto.Trim().Length > 0 && _pantalla.PlanCargado && _pantalla.NombreEnPlan(_texto.Trim()) is null;

    /// <summary>Estado de la cuenta en la tabla: Asignada, Sin asignar o No existe.</summary>
    public string EstadoCuenta => SinAsignar ? "Sin asignar" : NoEnPlan ? "No existe" : "Asignada";
    public string AyudaEstadoCuenta => SinAsignar ? "El proceso que usa esta cuenta se detendrá hasta que la asignes. «Auto» propone la habitual."
        : NoEnPlan ? "El código no está en el plan de cuentas del ejercicio: «Auto» la da de alta (o la trae del ejercicio en que ya existe), o elige otra con la lupa."
        : "La cuenta está asignada y existe en el plan del ejercicio.";
    public bool EstadoCorrecto => !SinAsignar && !NoEnPlan;

    internal void RefrescarCuenta() => Avisar(nameof(NombreCuenta), nameof(SinAsignar), nameof(NoEnPlan), nameof(EstadoCuenta), nameof(AyudaEstadoCuenta), nameof(EstadoCorrecto));

    /// <summary>La etiqueta abre al hacer clic una explicación más extensa y ordenada (propietario 2026-11-18 05:13).</summary>
    public bool TieneExplicacion => Definicion.Explicacion.Count > 0;
    public IReadOnlyList<ApartadoExplicacion> Explicacion => Definicion.Explicacion;

    // ---------- referencias a otros mantenimientos 1:N (plataforma/mantenimiento 2026-11-12) ----------
    private object? _valorReferencia;
    /// <summary>El mantenimiento al que apunta el campo; sin él (o sin selector), el campo se muestra pero no se elige.</summary>
    public IProveedorMantenimiento? ProveedorReferencia => Tipo == TipoCampo.Referencia ? _pantalla.ProveedorDe(Definicion) : null;
    public bool EsReferencia => ProveedorReferencia is not null;
    public bool PuedeElegirReferencia => EsReferencia && !SoloLectura && _pantalla.ElegirRegistro is not null;
    public ICommand ElegirReferenciaCommand { get; }
    public string AyudaElegirReferencia => ProveedorReferencia is { } p ? $"Abre «{p.Titulo}» para elegir uno o dar de alta uno nuevo" : "";

    /// <summary>Abre la tabla a la que apunta el campo para elegir un registro (o crearlo); cancelar no cambia nada.</summary>
    public async Task ElegirReferenciaAsync()
    {
        if (!PuedeElegirReferencia) return;
        var proveedor = ProveedorReferencia!;
        var elegido = await _pantalla.ElegirRegistro!(proveedor, _valorReferencia);
        if (elegido is null) return;
        FijarReferencia(elegido.Clave, proveedor.TituloRegistro(elegido));
    }

    /// <summary>Supr en un campo de referencia: lo deja vacío.</summary>
    public void VaciarReferencia() { if (PuedeElegirReferencia) FijarReferencia(null, ""); }

    private void FijarReferencia(object? clave, string texto)
    {
        _valorReferencia = clave;
        Fijar(ref _texto, texto, nameof(Texto));
        _pantalla.Cambiar(Clave, clave);
    }

    private async Task MostrarReferenciaAsync(object valor)
    {
        var titulo = await _pantalla.TituloReferenciaAsync(Definicion, valor);
        if (titulo is not null && Equals(_valorReferencia, valor)) Fijar(ref _texto, titulo, nameof(Texto));
    }

    public bool Marcado
    {
        get => _marcado;
        set { if (Fijar(ref _marcado, value)) _pantalla.Cambiar(Clave, value); }
    }

    public OpcionCampo? Opcion
    {
        get => _opcion;
        set { if (Fijar(ref _opcion, value)) _pantalla.Cambiar(Clave, value?.Valor); }
    }

    public string? Error => _errorFormato ?? _pantalla.ErrorDe(Clave);
    public bool TieneError => Error is not null;

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    public bool HasErrors => TieneError;
    public IEnumerable GetErrors(string? propertyName) => Error is { } e ? new[] { e } : Array.Empty<string>();

    internal bool ErrorDeFormato => _errorFormato is not null;

    internal void RefrescarError()
    {
        foreach (var p in new[] { nameof(Texto), nameof(Marcado), nameof(Opcion) }) ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(p));
        Avisar(nameof(Error), nameof(TieneError), nameof(Ayuda), nameof(AyudaEtiqueta));
    }

    private static object? Normalizar(object? v) => v switch { null => null, IConvertible c and not string => Convert.ToDecimal(c, CultureInfo.InvariantCulture), _ => v };

    internal static bool LeerNumero(string texto, out decimal n)
    {
        var t = texto.Replace("%", "").Replace("€", "").Replace(" ", "").Replace("\u00A0", "").Replace(Formatos.Menos, "-").Trim();
        // Un único punto con una o dos cifras detrás es el decimal del teclado numérico (7.5 → 7,5); si no, separa miles.
        if (!t.Contains(',') && t.Count(ch => ch == '.') == 1 && t.Length - t.IndexOf('.') - 1 is 1 or 2) t = t.Replace('.', ',');
        return decimal.TryParse(t, NumberStyles.Number, Formatos.Cultura, out n);
    }
}

/// <summary>
/// Pantalla genérica de mantenimiento (plataforma/mantenimiento, prototipo validado el 31/10): navegación por
/// categorías, búsqueda (Ctrl+F), lista y editor con divisor, editores por tipo, Guardar y Descartar, solo lectura por
/// permiso o por proveedor, y el ámbito (empresa o ejercicio) que fija el contenedor.
/// </summary>
public sealed class PantallaMantenimientoVM : ModeloVista, IPestanaTrabajo
{
    private readonly ServicioMantenimiento _servicio;
    private readonly ContextoMantenimiento _contexto;
    private readonly Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> _preguntar;
    private readonly Action<string> _avisar;
    private readonly Func<PantallaMantenimientoVM, object> _crearVista;
    private object? _vista;
    private IProveedorMantenimiento? _proveedor;
    private List<FilaRegistro> _todas = [];
    private RegistroMantenimiento? _original;
    private RegistroMantenimiento? _edicion;
    private Dictionary<string, string> _errores = new(StringComparer.OrdinalIgnoreCase);
    private string? _errorGeneral;
    private bool _puedeEditar;

    /// <summary>Buscador de cuentas para los campos de cuenta; sin él, se escriben a mano.</summary>
    public ISelectorCuentas? Cuentas { get; init; }

    /// <summary>
    /// Selector de un registro de otro mantenimiento 1:N para los campos <see cref="TipoCampo.Referencia"/>: recibe el
    /// mantenimiento y la clave actual y devuelve el registro elegido (o el creado), o null si se cancela. Lo pone la vista.
    /// </summary>
    public Func<IProveedorMantenimiento, object?, Task<RegistroMantenimiento?>>? ElegirRegistro { get; set; }

    /// <summary>La pantalla hace de selector de un mantenimiento: sin navegación, con «Elegir» (lo usa el selector de referencias).</summary>
    public bool ModoSeleccion { get; init; }

    internal ServicioMantenimiento Servicio => _servicio;
    internal Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> Preguntar => _preguntar;
    internal Action<string> AvisarOperador => _avisar;
    internal IProveedorMantenimiento? ProveedorDe(CampoMantenimiento c) => c.Referencia is string k ? _servicio.Proveedor(k) : null;

    private readonly Dictionary<string, IReadOnlyList<RegistroMantenimiento>> _referencias = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Título del registro al que apunta un campo de referencia (lo que se ve en el campo), o null si no se encuentra.</summary>
    internal async Task<string?> TituloReferenciaAsync(CampoMantenimiento c, object valor)
    {
        if (ProveedorDe(c) is not { } p) return null;
        try
        {
            if (!_referencias.TryGetValue(p.Clave, out var registros)) _referencias[p.Clave] = registros = await p.ListarAsync(_contexto);
            var r = registros.FirstOrDefault(x => string.Equals(Convert.ToString(x.Clave, CultureInfo.InvariantCulture), Convert.ToString(valor, CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase));
            return r is null ? $"{valor} (no existe)" : p.TituloRegistro(r);
        }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException) { return null; }
    }

    /// <summary>Tras elegir en un selector (donde se pudo crear o renombrar), los títulos se vuelven a leer.</summary>
    internal void OlvidarReferencias() => _referencias.Clear();

    /// <summary>Abre el selector en el registro <paramref name="clave"/> (o en el primero).</summary>
    public async Task IniciarSeleccionAsync(object? clave)
    {
        _puedeEditar = await _servicio.PuedeEditarAsync();
        if (_servicio.Proveedores.FirstOrDefault() is { } p) await CargarAsync(p, clave);
    }

    /// <summary>El registro que se elige al pulsar «Elegir»: el seleccionado, una vez resueltos los cambios sin guardar.</summary>
    public async Task<RegistroMantenimiento?> RegistroElegidoAsync()
    {
        if (!await ResolverCambiosAsync("Elegir")) return null;
        return _seleccionada?.Registro is { EsNuevo: false } r ? r : null;
    }
    internal ContextoMantenimiento Contexto => _contexto;

    public PantallaMantenimientoVM(ServicioMantenimiento servicio, ContextoMantenimiento contexto, Func<string, string, IReadOnlyList<string>?, OpcionMensaje[], int> preguntar,
        Action<string> avisar, Func<PantallaMantenimientoVM, object> crearVista)
    {
        _servicio = servicio;
        _contexto = contexto;
        _preguntar = preguntar;
        _avisar = avisar;
        _crearVista = crearVista;
        foreach (var categoria in ServicioMantenimiento.Categorias)
        {
            var deCategoria = servicio.Proveedores.Where(p => p.Categoria == categoria).ToList();
            if (deCategoria.Count == 0) continue;
            Navegacion.Add(new EntradaNavegacion(categoria, null));
            foreach (var p in deCategoria) Navegacion.Add(new EntradaNavegacion(p.Titulo, p));
        }
        NuevoCommand = new ComandoDelegado(() => _ = NuevoAsync(), () => PuedeCrear);
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => PuedeBorrar);
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => TieneCambios && !SoloLectura);
        DescartarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
        AccionCommand = new ComandoDelegado(p => _ = AccionAsync(p as string), _ => _edicion is { EsNuevo: false });
        AbrirResultadoCommand = new ComandoDelegado(p => { if (p is ResultadoBusqueda r) _ = AbrirAsync(r.Proveedor, r.Campo?.Clave); });
        AutoCommand = new ComandoDelegado(() => _ = AutoAsync(), () => PuedeAuto);
        ReintentarCommand = new ComandoDelegado(() => { if (_proveedor is not null) _ = CargarAsync(_proveedor, null); });
    }

    public async Task IniciarAsync(string? clave = null)
    {
        _puedeEditar = await _servicio.PuedeEditarAsync();
        var p = clave is null ? _servicio.Proveedores.FirstOrDefault() : _servicio.Proveedor(clave);
        if (p is not null) await AbrirAsync(p, null);
    }

    /// <summary>Con la pantalla ya abierta, cambia a la tabla de esa clave (si hay cambios sin guardar, pregunta antes).</summary>
    public async Task IrAAsync(string clave)
    {
        if (_servicio.Proveedor(clave) is { } p) await AbrirAsync(p, null);
    }

    // ---------- IPestanaTrabajo ----------
    public string Titulo => "Parámetros y tablas";
    public string Ayuda => TieneCambios ? $"Parámetros y tablas auxiliares · cambios sin guardar en {_proveedor?.Titulo}" : "Parámetros y tablas auxiliares: configuración, empresas, ejercicios, series, conceptos y catálogos";
    public string Icono => "gear";
    private bool _guardadoFallido;
    public bool GuardadoFallido { get => _guardadoFallido; private set => Fijar(ref _guardadoFallido, value); }
    public object Vista => _vista ??= _crearVista(this);
    public void AlCerrar() { }

    public IReadOnlyList<string> DescribirCambios() =>
        _editorPropio is { TieneCambios: true } ep && _proveedor is not null ? ep.DescribirCambios().Select(c => $"{_proveedor.Titulo}: {c}").ToList()
        : TieneCambios && _proveedor is not null && _edicion is not null ? [$"{_proveedor.Titulo}: {_proveedor.TituloRegistro(_edicion)} ({CamposCambiados().Count} cambios)"] : [];

    // ---------- vista propia ----------
    private IEditorMantenimiento? _editorPropio;
    private readonly Dictionary<IProveedorMantenimiento, IEditorMantenimiento> _editores = [];

    /// <summary>Editor del proveedor con vista propia abierto (Atajos de teclado), o null si el proveedor usa la lista y el formulario genéricos.</summary>
    public IEditorMantenimiento? EditorPropio => _editorPropio;
    /// <summary>Vista del proveedor con vista propia, que ocupa el sitio de la lista y el editor.</summary>
    public object? VistaPropia => _editorPropio?.Vista;
    public bool HayVistaPropia => _editorPropio is not null;

    private async Task<bool> CargarVistaPropiaAsync(IProveedorMantenimiento proveedor)
    {
        if (proveedor is not IProveedorConVistaPropia conVista)
        {
            if (_editorPropio is null) return false;
            _editorPropio = null;
            Avisar(nameof(EditorPropio), nameof(VistaPropia), nameof(HayVistaPropia), nameof(TieneCambios), nameof(TextoCambios));
            return false;
        }
        if (!_editores.TryGetValue(proveedor, out var editor))
        {
            _editores[proveedor] = editor = conVista.CrearEditor(_contexto, _avisar, _preguntar);
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IEditorMantenimiento.TieneCambios)) { Avisar(nameof(TieneCambios), nameof(TextoCambios), nameof(Ayuda)); CommandManager.InvalidateRequerySuggested(); }
            };
        }
        _editorPropio = editor;
        _todas = [];
        Registros.Clear();
        _seleccionada = null;
        Editar(null);
        Avisar(nameof(EditorPropio), nameof(VistaPropia), nameof(HayVistaPropia), nameof(Seleccionada), nameof(Recuento));
        try
        {
            await editor.CargarAsync(SoloLectura);
            Estado = EstadoVista.Contenido;
        }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ex is Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador() : ex.Message;
            _avisar($"No he podido leer «{proveedor.Titulo}»: {MensajeEstado}");
        }
        Avisar(nameof(TieneCambios), nameof(TextoCambios));
        return true;
    }

    // ---------- navegación y búsqueda ----------
    public ObservableCollection<EntradaNavegacion> Navegacion { get; } = [];
    public ObservableCollection<ResultadoBusqueda> ResultadosBusqueda { get; } = [];
    private string _busqueda = "";
    public string Busqueda
    {
        get => _busqueda;
        set
        {
            if (!Fijar(ref _busqueda, value)) return;
            ResultadosBusqueda.Clear();
            foreach (var r in _servicio.Buscar(value)) ResultadosBusqueda.Add(r);
            Avisar(nameof(HayBusqueda));
        }
    }
    public bool HayBusqueda => !string.IsNullOrWhiteSpace(_busqueda);

    private EntradaNavegacion? _entrada;
    public EntradaNavegacion? EntradaElegida
    {
        get => _entrada;
        set
        {
            if (value is null || value.EsCategoria || value.Proveedor == _proveedor) { Avisar(); return; }
            _ = AbrirAsync(value.Proveedor!, null);
        }
    }

    public IProveedorMantenimiento? Proveedor => _proveedor;
    public string TituloProveedor => _proveedor?.Titulo ?? "";
    public string FinalidadProveedor => _proveedor?.Finalidad ?? "";
    public bool EsLista => _proveedor?.Cardinalidad == Cardinalidad.Lista;

    public string TextoAmbito => _proveedor?.Ambito switch
    {
        AmbitoMantenimiento.Sociedad => $"Por empresa · {_contexto.RazonSocial}",
        AmbitoMantenimiento.Ejercicio => $"Por ejercicio · {_contexto.RazonSocial} · {_contexto.Trabajo.Ejercicio}",
        AmbitoMantenimiento.Equipo => "Este equipo",
        _ => "Compartido: afecta a todas las empresas"
    };

    public string AyudaAmbito => _proveedor?.Ambito switch
    {
        AmbitoMantenimiento.Sociedad => "Cada registro pertenece a una empresa: se ven y se crean los de la empresa de trabajo. Cámbiala en la cabecera del programa.",
        AmbitoMantenimiento.Ejercicio => "Cada registro pertenece a un ejercicio: se ven y se crean los del ejercicio de trabajo. Cámbialo en la cabecera del programa.",
        AmbitoMantenimiento.Equipo => "Se guarda en la configuración local de este puesto.",
        _ => "Se guarda en la base de datos y lo ven todas las empresas y todos los puestos."
    };

    /// <summary>Motivo de solo lectura de la pantalla, del proveedor o del registro activo (null si se puede editar).</summary>
    public string? MotivoSoloLectura =>
        _proveedor?.MotivoSoloConsulta ?? (!_puedeEditar ? "Tu perfil es de consulta: puedes ver los datos pero no cambiarlos." : _edicion?.MotivoSoloLectura);
    public bool SoloLectura => MotivoSoloLectura is not null;

    public async Task AbrirAsync(IProveedorMantenimiento proveedor, string? campo)
    {
        if (proveedor != _proveedor && !await ResolverCambiosAsync($"Cambiar a {proveedor.Titulo}")) { Avisar(nameof(EntradaElegida)); return; }
        Busqueda = "";
        await CargarAsync(proveedor, null);
        if (campo is not null) CampoEnfocado = campo;
    }

    private string? _campoEnfocado;
    /// <summary>Campo que la vista debe enfocar (resultado de la búsqueda o primer error).</summary>
    public string? CampoEnfocado
    {
        get => _campoEnfocado;
        set
        {
            _campoEnfocado = value;
            // Con pestañas, el campo que hay que enfocar (búsqueda Ctrl+F o primer error) abre antes la suya.
            if (value is not null && UsaPestanas && Grupos.Select((g, i) => (g, i)).FirstOrDefault(x => x.g.Campos.Any(c => string.Equals(c.Clave, value, StringComparison.OrdinalIgnoreCase))) is { g: not null } p)
                Pestana = p.i;
            Avisar();
        }
    }

    // ---------- lista ----------
    public ObservableCollection<FilaRegistro> Registros { get; } = [];
    private string _filtro = "";
    public string Filtro { get => _filtro; set { if (Fijar(ref _filtro, value)) Filtrar(); } }
    public string Recuento => _todas.Count == Registros.Count ? Formatos.Plural(_todas.Count, "registro", "registros") : $"{Registros.Count} de {_todas.Count}";

    private EstadoVista _estado = EstadoVista.Cargando;
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    private string _mensajeEstado = "";
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }

    private FilaRegistro? _seleccionada;
    public FilaRegistro? Seleccionada
    {
        get => _seleccionada;
        set
        {
            if (value == _seleccionada) return;
            if (value is not null && TieneCambios)
            {
                // La lista vuelve a la fila en edición mientras el operador decide qué hacer con sus cambios.
                Avisar();
                _ = SeleccionarConCambiosAsync(value);
                return;
            }
            _seleccionada = value;
            Avisar();
            Editar(value?.Registro);
        }
    }

    private async Task SeleccionarConCambiosAsync(FilaRegistro fila)
    {
        var clave = fila.Registro.Clave;
        if (!await ResolverCambiosAsync($"Abrir {fila.Titulo}")) return;
        var nueva = Registros.FirstOrDefault(f => Equals(f.Registro.Clave, clave)) ?? fila;
        _seleccionada = nueva;
        Avisar(nameof(Seleccionada));
        Editar(nueva.Registro);
    }

    private async Task CargarAsync(IProveedorMantenimiento proveedor, object? claveActiva)
    {
        if (proveedor != _proveedor) _pestana = 0;
        _proveedor = proveedor;
        _entrada = Navegacion.FirstOrDefault(e => e.Proveedor == proveedor);
        Estado = EstadoVista.Cargando;
        Avisar(nameof(Proveedor), nameof(TituloProveedor), nameof(FinalidadProveedor), nameof(EsLista), nameof(TextoAmbito), nameof(AyudaAmbito), nameof(EntradaElegida),
            nameof(Columnas), nameof(Acciones), nameof(PuedeCrear), nameof(PuedeBorrar));
        if (await CargarVistaPropiaAsync(proveedor)) return;
        try
        {
            var registros = await proveedor.ListarAsync(_contexto);
            if (proveedor != _proveedor) return;
            _todas = registros.Select(r => new FilaRegistro(r, proveedor)).ToList();
            Avisar(nameof(Columnas));
            Filtrar();
            Estado = EstadoVista.Contenido;
            var activa = _todas.FirstOrDefault(f => claveActiva is not null && Equals(Convert.ToString(f.Registro.Clave, CultureInfo.InvariantCulture), Convert.ToString(claveActiva, CultureInfo.InvariantCulture)))
                ?? (proveedor.Cardinalidad == Cardinalidad.Unico ? _todas.FirstOrDefault() : Registros.FirstOrDefault());
            _seleccionada = activa;
            Avisar(nameof(Seleccionada));
            Editar(activa?.Registro);
        }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ex is Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador() : ex.Message;
        }
    }

    private void Filtrar()
    {
        Registros.Clear();
        foreach (var f in _todas.Where(f => f.Coincide(_filtro))) Registros.Add(f);
        Avisar(nameof(Recuento));
    }

    public IReadOnlyList<ColumnaLista> Columnas => _proveedor?.Columnas ?? [];
    public IReadOnlyList<AccionMantenimiento> Acciones => _proveedor?.Acciones ?? [];
    public bool PuedeCrear => _proveedor is { PermiteAlta: true } && _puedeEditar && _proveedor.MotivoSoloConsulta is null;
    public bool PuedeBorrar => _proveedor is { PermiteBaja: true } && _puedeEditar && _edicion is { EsNuevo: false } && _edicion.MotivoSoloLectura is null;

    // ---------- editor ----------
    public ObservableCollection<GrupoEdicion> Grupos { get; } = [];
    public bool HayRegistro => _edicion is not null;
    public string TituloRegistro => _edicion is null || _proveedor is null ? "" : _proveedor.TituloRegistro(_edicion);
    public string? SubtituloRegistro => _edicion is null || _proveedor is null ? null : _proveedor.SubtituloRegistro(_edicion);
    public IReadOnlyList<string> ResumenErrores => [.. (_errorGeneral is null ? [] : new[] { _errorGeneral }), .. _errores.Values];
    public bool HayErrores => ResumenErrores.Count > 0;

    private void Editar(RegistroMantenimiento? registro)
    {
        _original = registro;
        _edicion = registro?.Copia();
        _errores = new(StringComparer.OrdinalIgnoreCase);
        _errorGeneral = null;
        _plan = null;
        ConstruirCampos();
        _ = RecargarPlanAsync();
        Avisar(nameof(HayRegistro), nameof(TituloRegistro), nameof(SubtituloRegistro), nameof(TieneCambios), nameof(ResumenErrores), nameof(HayErrores),
            nameof(MotivoSoloLectura), nameof(SoloLectura), nameof(PuedeBorrar), nameof(Ayuda), nameof(TextoCambios), nameof(HayAuto), nameof(UsaPestanas));
        AvisarCuentas();
    }

    private void ConstruirCampos()
    {
        Grupos.Clear();
        if (_edicion is null || _proveedor is null) return;
        var campos = _proveedor.Campos.Select(c => new CampoEdicionVM(this, c, _edicion)).ToList();
        if (_proveedor.Grupos.Count == 0)
        {
            Grupos.Add(new GrupoEdicion("", campos));
            return;
        }
        foreach (var g in _proveedor.Grupos)
        {
            var deGrupo = campos.Where(c => c.Definicion.Grupo == g.Clave).ToList();
            if (deGrupo.Count > 0) Grupos.Add(new GrupoEdicion(g.Titulo, deGrupo, g.Clave));
        }
        var sueltos = campos.Where(c => _proveedor.Grupos.All(g => g.Clave != c.Definicion.Grupo)).ToList();
        if (sueltos.Count > 0) Grupos.Add(new GrupoEdicion("Otros datos", sueltos));
    }

    // ---------- cuentas: nombre en el plan, pestañas y «Auto» (plataforma/mantenimiento 2026-11-18) ----------
    private Dictionary<string, string>? _plan;

    /// <summary>Contexto en el que se eligen y se crean las cuentas del registro activo: el de su ejercicio (null si aún no tiene plan).</summary>
    internal ContextoMantenimiento? ContextoCuentas =>
        _edicion is null || _proveedor is null ? null : _proveedor.EjercicioDeCuentas(_edicion, _contexto) is { } ej ? _contexto with { Trabajo = ej } : null;

    internal bool PlanCargado => _plan is not null;
    internal string? NombreEnPlan(string codigo) => _plan is not null && _plan.TryGetValue(codigo, out var n) ? n : null;
    private bool HayCuentas => Grupos.Any(g => g.Cuentas.Count > 0);

    /// <summary>Lee el plan del ejercicio del registro para mostrar el nombre de cada cuenta junto a su código.</summary>
    public async Task RecargarPlanAsync()
    {
        if (Cuentas is null || !HayCuentas || ContextoCuentas is not { } ctx) { _plan = null; AvisarCuentas(); return; }
        var editando = _edicion;
        try
        {
            var plan = await Cuentas.SubcuentasAsync(ctx);
            if (editando != _edicion) return;
            _plan = plan.GroupBy(c => c.Codigo, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Nombre, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException) { _plan = null; }
        foreach (var c in Grupos.SelectMany(g => g.Campos)) c.RefrescarCuenta();
        AvisarCuentas();
    }

    internal void AvisarCuentas() => Avisar(nameof(PuedeAuto), nameof(AyudaAuto), nameof(CuentasSinAsignar));

    /// <summary>Cuántas cuentas del registro están sin asignar (en el rótulo de cada pestaña y en el pie).</summary>
    public int CuentasSinAsignar => Grupos.Sum(g => g.CuentasSinAsignar);

    /// <summary>«Auto» se ofrece si el mantenimiento tiene cuentas que sabe proponer y el registro tiene plan (propietario 2026-11-18 05:10: uno en el pie).</summary>
    public bool HayAuto => Cuentas is not null && Grupos.SelectMany(g => g.Campos).Any(c => c.EsCuenta && c.Definicion.TieneAsignacionAutomatica);
    public bool PuedeAuto => HayAuto && !SoloLectura && ContextoCuentas is not null;
    public string AyudaAuto => ContextoCuentas is null ? "Guarda primero el registro: sus cuentas se asignan en el plan de su ejercicio."
        : "Asigna las cuentas vacías de todas las pestañas: la habitual de cada proceso (la crea si no existe) o la única subcuenta que encaja; y da de alta las puestas que no existen en el plan. " +
          "Las dudosas se quedan vacías. Antes de hacer nada enseña la propuesta.";

    private int _pestana;
    /// <summary>Pestaña visible cuando el editor va en pestañas.</summary>
    public int Pestana { get => _pestana; set => Fijar(ref _pestana, value); }

    /// <summary>Con cuatro grupos o más, el editor va en pestañas en vez de secciones plegables (plataforma/mantenimiento 2026-11-18).</summary>
    public bool UsaPestanas => Grupos.Count >= 4;

    /// <summary>
    /// «Auto» (propietario 2026-11-18 04:59): propone una subcuenta para cada cuenta vacía, la enseña y, si el operador la confirma, crea las
    /// que faltan en el plan y rellena los campos. Lo grabado en el registro sigue pendiente de «Guardar».
    /// </summary>
    public async Task AutoAsync()
    {
        if (!PuedeAuto || _edicion is null || ContextoCuentas is not { } ctx) return;
        var campos = Grupos.SelectMany(g => g.Campos).ToList();
        IReadOnlyList<CuentaPlan> plan;
        try { plan = await Cuentas!.SubcuentasAsync(ctx); }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            _preguntar("Auto", $"No he podido leer el plan de cuentas del ejercicio {ctx.Trabajo.Ejercicio}: {ex.Message}", null, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
            return;
        }
        var propuesta = AsignacionAutomatica.Proponer(campos.Where(c => c.EsCuenta && !c.SoloLectura).Select(c => c.Definicion), _edicion, plan);
        if (propuesta.NadaQueHacer)
        {
            _preguntar("Auto", "Todas las cuentas están asignadas y existen en el plan del ejercicio: «Auto» no tiene nada que hacer.", null, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
            return;
        }
        string Ruta(CampoMantenimiento c) => $"{GrupoDe(c)} · {c.Etiqueta}";
        var detalle = new List<string>();
        // Primero lo que da de alta en el plan y lo que se queda vacío, que es lo que hay que mirar; el aviso solo enseña las primeras líneas.
        detalle.AddRange(propuesta.Asignadas.Where(a => a.YaPuesta).Select(a => $"{Ruta(a.Campo)}: {a.Codigo} ya estaba puesta pero no existe en el plan; se da de alta"));
        detalle.AddRange(propuesta.Asignadas.Where(a => a.Crear && !a.YaPuesta).Select(a => $"{Ruta(a.Campo)} → {a.Codigo} {a.Nombre} (se da de alta en el plan)"));
        detalle.AddRange(propuesta.SinCandidato.Select(d => $"{Ruta(d.Campo)}: se queda vacía, {d.Motivo}"));
        detalle.AddRange(propuesta.Asignadas.Where(a => !a.Crear).Select(a => $"{Ruta(a.Campo)} → {a.Codigo} {a.Nombre}"));
        var crear = propuesta.Asignadas.Count(a => a.Crear);
        var asignar = propuesta.Asignadas.Count(a => !a.YaPuesta);
        var mensaje = propuesta.Asignadas.Count == 0
            ? $"Ninguna cuenta vacía tiene un único candidato claro: {Formatos.Plural(propuesta.SinCandidato.Count, "se queda", "se quedan")} vacía{(propuesta.SinCandidato.Count == 1 ? "" : "s")}. Elígelas con la lupa."
            : (asignar > 0 ? $"Asigno {Formatos.Plural(asignar, "cuenta", "cuentas")}" + (crear > 0 ? " y " : "") : "") +
              (crear > 0 ? $"{(asignar > 0 ? "doy" : "Doy")} de alta {Formatos.Plural(crear, "subcuenta", "subcuentas")} en el plan del ejercicio {ctx.Trabajo.Ejercicio} (si el código ya se usó en otro ejercicio, se trae esa misma cuenta)" : "") +
              (propuesta.SinCandidato.Count > 0 ? $"; {Formatos.Plural(propuesta.SinCandidato.Count, "cuenta se queda", "cuentas se quedan")} vacía{(propuesta.SinCandidato.Count == 1 ? "" : "s")} para elegirla a mano" : "") +
              (asignar > 0 ? ". Los campos quedan pendientes de «Guardar»." : ".");
        if (propuesta.Asignadas.Count == 0)
        {
            _preguntar("Auto", mensaje, detalle, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
            return;
        }
        if (_preguntar("Auto", mensaje, detalle,
                [new OpcionMensaje("Asignar", "Rellena las cuentas propuestas y crea las subcuentas que faltan", Principal: true), new OpcionMensaje("Cancelar", "Vuelve sin cambiar nada", Cancelar: true)]) != 0)
            return;
        var fallos = new List<string>();
        var hechas = 0;
        foreach (var a in propuesta.Asignadas)
        {
            if (a.Crear && plan.All(p => p.Codigo != a.Codigo))
            {
                var r = await Cuentas!.CrearSubcuentaAsync(ctx, a.Codigo, a.Nombre);
                if (!r.EsCorrecto) { fallos.Add($"{Ruta(a.Campo)}: no he podido dar de alta la {a.Codigo}. {r.Error!.TextoOperador()}"); continue; }
                plan = [.. plan, new CuentaPlan(a.Codigo, a.Nombre)];
            }
            if (!a.YaPuesta && campos.FirstOrDefault(c => c.Definicion == a.Campo) is { } campo) { campo.Texto = a.Codigo; hechas++; }
        }
        await RecargarPlanAsync();
        if (fallos.Count > 0)
            _preguntar("Auto", $"He asignado {Formatos.Plural(hechas, "cuenta", "cuentas")}, pero {(fallos.Count == 1 ? "una no se ha podido dar de alta" : $"{fallos.Count} no se han podido dar de alta")}. Elígelas con la lupa.", fallos,
                [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
        else _avisar($"Hecho: he asignado {Formatos.Plural(hechas, "cuenta", "cuentas")}{(crear > 0 ? $" y dado de alta {Formatos.Plural(crear, "subcuenta", "subcuentas")}" : "")}.{(hechas > 0 ? " Guarda para conservarlas." : "")}");
    }

    private string GrupoDe(CampoMantenimiento c) => _proveedor?.Grupos.FirstOrDefault(g => g.Clave == c.Grupo)?.Titulo ?? "";

    internal void Cambiar(string clave, object? valor)
    {
        if (_edicion is null) return;
        _edicion[clave] = valor;
        if (_errores.Remove(clave)) RefrescarErrores();
        GuardadoFallido = false;
        Avisar(nameof(TieneCambios), nameof(Ayuda), nameof(TextoCambios));
    }

    internal string? ErrorDe(string clave) => _errores.TryGetValue(clave, out var e) ? e : null;

    private List<string> CamposCambiados() =>
        _edicion is null || _original is null || _proveedor is null ? []
            : _proveedor.Campos.Where(c => !Igual(_original[c.Clave], _edicion[c.Clave])).Select(c => c.Etiqueta).ToList();

    private static bool Igual(object? a, object? b)
    {
        if (a is null || (a is string sa && sa.Length == 0)) return b is null || (b is string sb && sb.Trim().Length == 0);
        if (b is null) return false;
        if (a is IConvertible && b is IConvertible && a is not string && b is not string && a is not bool && b is not bool && a is not DateTime)
            return Convert.ToDecimal(a, CultureInfo.InvariantCulture) == Convert.ToDecimal(b, CultureInfo.InvariantCulture);
        return string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture)?.Trim(), Convert.ToString(b, CultureInfo.InvariantCulture)?.Trim(), StringComparison.Ordinal);
    }

    public bool TieneCambios => _editorPropio?.TieneCambios ?? (_edicion is not null && (_edicion.EsNuevo || CamposCambiados().Count > 0));
    public string TextoCambios => _editorPropio is { } ep ? ep.TextoCambios : !TieneCambios ? "Sin cambios" : _edicion!.EsNuevo ? "Registro nuevo sin guardar" : Formatos.Plural(CamposCambiados().Count, "cambio sin guardar", "cambios sin guardar");

    public ICommand NuevoCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand DescartarCommand { get; }
    public ICommand AccionCommand { get; }
    public ICommand AbrirResultadoCommand { get; }
    public ICommand ReintentarCommand { get; }
    public ICommand AutoCommand { get; }

    private async Task NuevoAsync()
    {
        if (_proveedor is null || !await ResolverCambiosAsync($"Crear {_proveedor.NombreRegistro}")) return;
        var nuevo = await _proveedor.NuevoAsync(_contexto);
        _seleccionada = null;
        Avisar(nameof(Seleccionada));
        _original = nuevo.Copia();
        _edicion = nuevo;
        _errores = new(StringComparer.OrdinalIgnoreCase);
        _errorGeneral = null;
        ConstruirCampos();
        Avisar(nameof(HayRegistro), nameof(TituloRegistro), nameof(SubtituloRegistro), nameof(TieneCambios), nameof(ResumenErrores), nameof(HayErrores),
            nameof(MotivoSoloLectura), nameof(SoloLectura), nameof(PuedeBorrar), nameof(TextoCambios));
        CampoEnfocado = _proveedor.Campos.FirstOrDefault(c => !c.SoloLectura)?.Clave;
    }

    public async Task<bool> GuardarAsync()
    {
        if (_editorPropio is { } ep)
        {
            if (SoloLectura) return false;
            var ok = await ep.GuardarAsync();
            GuardadoFallido = !ok;
            return ok;
        }
        if (_proveedor is null || _edicion is null) return true;
        var formato = Grupos.SelectMany(g => g.Campos).Where(c => c.ErrorDeFormato).ToList();
        if (formato.Count > 0)
        {
            MostrarErrores([], $"Corrige {Formatos.Plural(formato.Count, "campo", "campos")} con un valor que no se entiende.");
            CampoEnfocado = formato[0].Clave;
            GuardadoFallido = true;
            return false;
        }
        var r = await _servicio.GuardarAsync(_proveedor, _edicion, _contexto);
        if (!r.EsCorrecto)
        {
            MostrarErrores(r.Errores, null);
            GuardadoFallido = true;
            return false;
        }
        GuardadoFallido = false;
        var aviso = r.Valor["_Aviso"] as string;
        _avisar($"Hecho: he guardado {_proveedor.TituloRegistro(r.Valor)}.{(aviso is null ? "" : " " + aviso)}");
        await CargarAsync(_proveedor, r.Valor.Clave);
        return true;
    }

    private void MostrarErrores(IReadOnlyList<Error> errores, string? general)
    {
        var campos = _proveedor!.Campos.Select(c => c.Clave).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _errores = new(StringComparer.OrdinalIgnoreCase);
        var sueltos = new List<string>();
        foreach (var e in errores)
        {
            if (e.RegistroAfectado is string c && campos.Contains(c)) _errores.TryAdd(c, e.Mensaje);
            else sueltos.Add(e.TextoOperador());
        }
        _errorGeneral = general ?? (sueltos.Count > 0 ? string.Join(" ", sueltos) : null);
        RefrescarErrores();
        if (_errores.Count > 0) CampoEnfocado = _proveedor.Campos.First(c => _errores.ContainsKey(c.Clave)).Clave;
    }

    private void RefrescarErrores()
    {
        foreach (var c in Grupos.SelectMany(g => g.Campos)) c.RefrescarError();
        Avisar(nameof(ResumenErrores), nameof(HayErrores));
    }

    public void Descartar()
    {
        if (_editorPropio is { } ep) { ep.Descartar(); GuardadoFallido = false; return; }
        if (_edicion is { EsNuevo: true })
        {
            var primera = Registros.FirstOrDefault();
            _seleccionada = primera;
            Avisar(nameof(Seleccionada));
            Editar(primera?.Registro);
            return;
        }
        Editar(_original);
        GuardadoFallido = false;
    }

    private async Task EliminarAsync()
    {
        if (_proveedor is null || _edicion is null || _edicion.EsNuevo) return;
        var titulo = _proveedor.TituloRegistro(_edicion);
        var opcion = _preguntar($"Borrar {_proveedor.NombreRegistro}", $"Borro «{titulo}» de {_proveedor.Titulo}. No se puede deshacer.", null,
            [new OpcionMensaje("Borrar", $"Borra «{titulo}»", Peligro: true), new OpcionMensaje("No borrar", "Vuelve sin cambiar nada", Principal: true, Cancelar: true)]);
        if (opcion != 0) return;
        var r = await _servicio.EliminarAsync(_proveedor, _edicion, _contexto);
        if (!r.EsCorrecto)
        {
            _preguntar("No se ha borrado", r.Error!.TextoOperador(), r.Errores.Skip(1).Select(e => e.TextoOperador()).ToList(), [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
            return;
        }
        _avisar($"Hecho: he borrado «{titulo}».");
        _edicion = null;
        await CargarAsync(_proveedor, null);
    }

    private async Task AccionAsync(string? clave)
    {
        if (_proveedor is null || _edicion is null || clave is null) return;
        var accion = _proveedor.Acciones.FirstOrDefault(a => a.Clave == clave);
        if (accion is null) return;
        if (accion.Modifica && TieneCambios && !await ResolverCambiosAsync(accion.Texto)) return;
        if (_edicion is null) return;
        if (accion.ConPropuesta)
        {
            // Primero la propuesta: qué hará, sin cambiar nada; solo se ejecuta si el operador la confirma.
            var p = await _servicio.ProponerAsync(_proveedor, clave, _edicion, _contexto);
            if (!p.EsCorrecto)
            {
                _preguntar(accion.Texto, p.Error!.TextoOperador(), null, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
                return;
            }
            if (p.Valor.NadaQueHacer)
            {
                _preguntar(accion.Texto, p.Valor.Mensaje, p.Valor.Detalle, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
                return;
            }
            if (_preguntar(accion.Texto, p.Valor.Mensaje, p.Valor.Detalle,
                    [new OpcionMensaje("Confirmar", "Hace lo que dice la propuesta", Principal: true), new OpcionMensaje("Cancelar", "Vuelve sin cambiar nada", Cancelar: true)]) != 0)
                return;
        }
        var r = await _servicio.EjecutarAsync(_proveedor, clave, _edicion, _contexto);
        if (!r.EsCorrecto)
        {
            _preguntar(accion.Texto, r.Error!.TextoOperador(), null, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
            return;
        }
        if (r.Valor.ClaveAbrir is not null)
        {
            _avisar(r.Valor.Mensaje);
            await CargarAsync(_proveedor, r.Valor.ClaveAbrir);
        }
        else
        {
            _preguntar(accion.Texto, r.Valor.Mensaje, r.Valor.Detalle, [new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true)]);
            // Una acción que modifica puede cambiar lo que muestra la lista (recuentos, estados): se vuelve a leer.
            if (accion.Modifica) await CargarAsync(_proveedor, _original?.Clave);
        }
    }

    /// <summary>Antes de salir del registro con cambios: guardar, descartar o seguir editando. true si se puede seguir.</summary>
    private async Task<bool> ResolverCambiosAsync(string queHara)
    {
        if (!TieneCambios || _proveedor is null) return true;
        var titulo = _editorPropio is not null ? _proveedor.Titulo : TituloRegistro;
        var detalle = _editorPropio is { } ep ? ep.DescribirCambios().ToList() : CamposCambiados();
        var opcion = _preguntar("Cambios sin guardar", $"«{titulo}» tiene {TextoCambios.ToLowerInvariant()}. ¿Qué hago antes de: {queHara.ToLowerInvariant()}?", detalle,
            [new OpcionMensaje("Guardar", "Guarda los cambios y sigue", Principal: true), new OpcionMensaje("Descartar", "Pierde los cambios y sigue", Peligro: true),
             new OpcionMensaje("Seguir editando", "Vuelve al registro sin hacer nada", Cancelar: true)]);
        switch (opcion)
        {
            case 0:
                return await GuardarAsync();
            case 1:
                if (_editorPropio is { } epd) epd.Descartar();
                else Editar(_original is { EsNuevo: true } ? null : _original);
                return true;
            default:
                return false;
        }
    }

    // ---------- formato ----------
    internal static string Formatear(CampoMantenimiento? c, object? v)
    {
        if (v is null || c?.Tipo == TipoCampo.Secreto) return "";
        if (c?.Tipo is TipoCampo.Lista or TipoCampo.ListaAbierta or TipoCampo.Referencia) return c.Opciones?.FirstOrDefault(o => Equals(Convert.ToString(o.Valor, CultureInfo.InvariantCulture), Convert.ToString(v, CultureInfo.InvariantCulture)))?.Texto ?? Convert.ToString(v, Formatos.Cultura) ?? "";
        return v switch
        {
            bool b => b ? "Sí" : "",
            DateTime f => f.TimeOfDay == TimeSpan.Zero ? Formatos.Fecha(f) : f.ToString("dd/MM/yyyy HH:mm", Formatos.Cultura),
            _ when c?.Tipo == TipoCampo.Importe => Formatos.Numero(Convert.ToDecimal(v, CultureInfo.InvariantCulture)),
            decimal or double or float when c?.Tipo != TipoCampo.Entero => Convert.ToDecimal(v, CultureInfo.InvariantCulture).ToString("#,##0.####", Formatos.Cultura),
            IConvertible n and not string when c?.Tipo is TipoCampo.Entero => Convert.ToDecimal(n, CultureInfo.InvariantCulture).ToString("0", CultureInfo.InvariantCulture),
            _ => Convert.ToString(v, Formatos.Cultura) ?? ""
        };
    }
}
