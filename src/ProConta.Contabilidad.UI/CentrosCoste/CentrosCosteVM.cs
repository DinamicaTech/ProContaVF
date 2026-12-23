using System.Windows;
using System.Windows.Input;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>Una fila del árbol: el centro con su sangría, su flecha de plegar y lo que enseñan las columnas.</summary>
public sealed class FilaCentroVM : ModeloVista, IFilaMarcable
{
    private bool _marcado;
    private readonly Action _alMarcar;

    public FilaCentroVM(CentroCosteFicha datos, int nivel, bool tieneHijos, bool plegado, ArbolVista arbol, Action alMarcar)
    {
        Datos = datos;
        Nivel = nivel;
        TieneHijos = tieneHijos;
        Plegado = plegado;
        _alMarcar = alMarcar;
        var (act, de) = arbol.Efectiva(datos);
        Actividad = act is null ? "sin actividad" : (de is null ? act.Texto : "↳ " + act.Texto);
        ActividadHeredada = act is not null && de is not null;
        SinActividad = act is null;
        AyudaActividad = act is null ? "Ni este centro ni los de arriba tienen actividad de IVA: usa las cuentas generales del ejercicio"
            : de is null ? "Actividad de IVA propia de este centro" : $"Heredada de {ArbolVista.Texto(de)}: este centro no tiene actividad propia";
    }

    public CentroCosteFicha Datos { get; }
    public int Id => Datos.IdCentroCoste;
    public int Nivel { get; }
    public bool TieneHijos { get; }
    public bool Plegado { get; }
    public string Codigo => Datos.Codigo;
    public string Nombre => Datos.Nombre;
    /// <summary>Descripción del centro (p. ej. el nombre del fondo tal como sale en el bróker); vacía si no tiene.</summary>
    public string Descripcion => Datos.Descripcion ?? "";
    public Thickness Sangria => new(Nivel * 18, 0, 0, 0);
    public string Flecha => !TieneHijos ? "" : Plegado ? "▶" : "▼";
    public string AyudaFlecha => Plegado ? $"Despliega los hijos de {Codigo}" : $"Pliega los hijos de {Codigo}";
    public string Actividad { get; }
    public bool ActividadHeredada { get; }
    public bool SinActividad { get; }
    public string AyudaActividad { get; }
    public bool Agrupa => !Datos.EsImputable;
    public string Imputable => Datos.EsImputable ? "Sí" : "Agrupa";
    public string Apuntes => Datos.Uso.Apuntes > 0 ? Formatos.Recuento(Datos.Uso.Apuntes) : "";
    public int ApuntesOrden => Datos.Uso.Apuntes;
    public string Activos => Datos.Uso.Activos > 0 ? Formatos.Recuento(Datos.Uso.Activos) : "";
    public bool DeBaja => !Datos.EstaActivo;
    public string Estado => Datos.EstaActivo ? "" : "De baja";
    public string AyudaFila => $"{Datos.Codigo} · {Datos.Nombre}. Ruta {Datos.RutaJerarquica}. Clic derecho: acciones sobre lo seleccionado";

    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) _alMarcar(); } }
}

/// <summary>Una línea de «Dónde se usa» de la ficha.</summary>
public sealed record FilaUso(string Que, string Cuantos, string Ayuda);

/// <summary>Un aviso de la ficha antes de guardar: error (no deja guardar) o aviso.</summary>
public sealed record AvisoFicha(TipoNota Tipo, string Texto);

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › Centros de coste (contabilidad/centros-coste/mantenimiento, maqueta v2): árbol con código, nombre, actividad de IVA (propia o heredada,
/// en cursiva), imputable o «Agrupa», apuntes, activos y estado; búsqueda, filtro Activos / De baja / Todos, desplegar y plegar; selección normal de
/// Windows; «Nuevo centro…» en la cabecera y el resto en el menú contextual, solo sobre lo seleccionado; ficha del centro elegido a la derecha con
/// Guardar y Cancelar al pie.
/// </summary>
public sealed class CentrosCosteVM : ModeloVista, IPestanaTrabajo
{
    public static readonly IReadOnlyList<string> Estados = ["Activos", "De baja", "Todos"];

    private readonly ContextoCentrosCoste _ctx;
    private readonly IDialogosCentrosCoste _dialogos;
    private readonly Action? _alCerrar;
    private object? _vista;
    private ArbolVista _arbol = new([], []);
    private IReadOnlyList<FilaCentroVM> _filas = [];
    private readonly HashSet<int> _plegados = [];
    private readonly HashSet<int> _marcados = [];
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private string _busqueda = "";
    private string _filtroEstado = "Activos";
    private bool _ocupado;
    private bool _reconstruyendo;
    private bool _preguntando;

    // ficha
    private CentroCosteFicha? _ficha;
    private string _codigo = "";
    private string _nombre = "";
    private string _descripcion = "";
    private OpcionActividad? _actividad;
    private bool _imputable;
    private IReadOnlyList<OpcionActividad> _opcionesActividad = [];
    private bool _guardadoFallido;

    public CentrosCosteVM(ContextoCentrosCoste ctx, IDialogosCentrosCoste dialogos, Action? alCerrar = null)
    {
        _ctx = ctx;
        _dialogos = dialogos;
        _alCerrar = alCerrar;
        RefrescarCommand = new ComandoDelegado(() => _ = RefrescarAsync(), () => !_ocupado);
        NuevoCommand = new ComandoDelegado(() => _ = NuevoAsync(Unico is { EstaActivo: true } u ? u.IdCentroCoste : null), () => !_ocupado && Estado != EstadoVista.SinPermiso);
        NuevoHijoCommand = new ComandoDelegado(() => _ = NuevoAsync(Unico!.IdCentroCoste), () => !_ocupado && Unico is { EstaActivo: true });
        MoverCommand = new ComandoDelegado(() => _ = MoverAsync(Seleccion.Select(c => c.IdCentroCoste).ToList()), () => !_ocupado && Seleccion.Count > 0);
        CambiarPadreCommand = new ComandoDelegado(() => _ = MoverAsync([_ficha!.IdCentroCoste]), () => !_ocupado && _ficha is not null && !TieneCambios);
        VerActivosCommand = new ComandoDelegado(VerActivos, () => _ctx.AbrirActivos is not null && Unico is { Uso.Activos: > 0 });
        BajaCommand = new ComandoDelegado(() => _ = BajaAsync(), () => !_ocupado && Seleccion.Any(c => c.EstaActivo));
        ReactivarCommand = new ComandoDelegado(() => _ = ReactivarAsync(), () => !_ocupado && Seleccion.Count > 0 && Seleccion.All(c => !c.EstaActivo));
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => !_ocupado && Unico is { } u && !u.Uso.Usado && !_arbol.TieneHijos(u.IdCentroCoste));
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => !_ocupado && TieneCambios && !HayErrorFicha);
        CancelarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
        DesplegarCommand = new ComandoDelegado(() => { _plegados.Clear(); Reconstruir(); });
        PlegarCommand = new ComandoDelegado(() => { foreach (var r in _arbol.Raices.Where(r => _arbol.TieneHijos(r.IdCentroCoste))) _plegados.Add(r.IdCentroCoste); Reconstruir(); });
        AlternarCommand = new ComandoDelegado(p => { if (p is FilaCentroVM f && f.TieneHijos) { if (!_plegados.Remove(f.Id)) _plegados.Add(f.Id); Reconstruir(); } });
    }

    // ---------- pestaña ----------
    /// <summary>Dentro de Parámetros y tablas, que ya pone el título y la empresa en su cabecera: la vista no los repite.</summary>
    public bool EnParametros { get; init; }
    public string Titulo => "Centros de coste";
    public string Ayuda => TieneCambios ? $"Centros de coste de {_ctx.RazonSocial}: la ficha de {_ficha?.Codigo} tiene cambios sin guardar" : $"Centros de coste de {_ctx.RazonSocial}";
    public string Icono => "layers";
    public bool TieneCambios => _ficha is not null && (
        _codigo.Trim() != _ficha.Codigo || _nombre.Trim() != _ficha.Nombre || _descripcion.Trim() != (_ficha.Descripcion ?? "") || _actividad?.Id != _ficha.IdActividad || _imputable != _ficha.EsImputable);
    public bool GuardadoFallido { get => _guardadoFallido; private set => Fijar(ref _guardadoFallido, value); }
    public object Vista => _vista ??= new PantallaCentrosCoste { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => TieneCambios ? [$"Ficha del centro {_ficha!.Codigo} · {_ficha.Nombre}"] : [];
    public void AlCerrar() => _alCerrar?.Invoke();

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand NuevoCommand { get; }
    public ICommand NuevoHijoCommand { get; }
    public ICommand MoverCommand { get; }
    public ICommand CambiarPadreCommand { get; }
    public ICommand VerActivosCommand { get; }
    public ICommand BajaCommand { get; }
    public ICommand ReactivarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand CancelarCommand { get; }
    public ICommand DesplegarCommand { get; }
    public ICommand PlegarCommand { get; }
    public ICommand AlternarCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => _ctx.RazonSocial;
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }
    public ArbolVista Arbol => _arbol;

    // ---------- filtros ----------
    public string Busqueda { get => _busqueda; set { if (Fijar(ref _busqueda, value ?? "")) Reconstruir(); } }
    public string FiltroEstado { get => _filtroEstado; set { if (Fijar(ref _filtroEstado, value ?? "Activos")) Reconstruir(); } }

    // ---------- filas ----------
    public IReadOnlyList<FilaCentroVM> Filas { get => _filas; private set { _filas = value; Avisar(nameof(Filas), nameof(SinResultados)); } }
    public bool SinResultados => _arbol.Centros.Count > 0 && _filas.Count == 0;
    public IReadOnlyList<CentroCosteFicha> Seleccion => _marcados.Select(_arbol.Centro).OfType<CentroCosteFicha>().ToList();
    public CentroCosteFicha? Unico => _marcados.Count == 1 ? _arbol.Centro(_marcados.First()) : null;
    public string Recuento => Formatos.Plural(_arbol.Centros.Count(c => c.EstaActivo), "centro activo", "centros activos")
        + (_arbol.Centros.Any(c => !c.EstaActivo) ? $" · {Formatos.Plural(_arbol.Centros.Count(c => !c.EstaActivo), "de baja", "de baja")}" : "")
        + (_marcados.Count > 1 ? $" · {Formatos.Plural(_marcados.Count, "seleccionado", "seleccionados")}" : "");

    // Textos del menú contextual según lo seleccionado.
    public bool VariosSeleccionados => _marcados.Count > 1;
    public bool UnoSeleccionado => _marcados.Count == 1;
    public string TextoMover => _marcados.Count > 1 ? $"Mover los {_marcados.Count} a otro padre…" : "Mover a otro padre…";
    public string TextoVerActivos => Unico is { Uso.Activos: > 0 } u ? $"Ver sus activos ({u.Uso.Activos})" : "Ver sus activos (no tiene)";
    public bool VerBaja => Seleccion.Any(c => c.EstaActivo) || _marcados.Count == 0;
    public bool VerReactivar => !VerBaja;
    public string TextoBaja => _marcados.Count > 1 ? $"Dar de baja los {Seleccion.Count(c => c.EstaActivo)}…" : "Dar de baja…";
    public string TextoReactivar => _marcados.Count > 1 ? $"Reactivar los {_marcados.Count}" : "Reactivar";
    public string TextoEliminar => Unico is { } u && (u.Uso.Usado || _arbol.TieneHijos(u.IdCentroCoste)) ? "Eliminar (solo si nunca se ha usado)" : "Eliminar…";
    public string AyudaEliminar => Unico is not { } u ? "Borra del todo el centro seleccionado (solo con uno seleccionado)"
        : _arbol.TieneHijos(u.IdCentroCoste) ? "No se puede: tiene centros hijos. Muévelos o elimínalos antes, o da de baja el centro con ellos"
        : u.Uso.Usado ? $"No se puede: ya se ha usado ({MantenimientoCentrosCosteAccess.DescribirUso(u.Uso)}). Dalo de baja: deja de ofrecerse y lo grabado lo conserva"
        : "Borra el centro para siempre: no tiene hijos y nunca se ha usado";

    // ---------- carga ----------
    public async Task CargarAsync()
    {
        if (Ocupado) return;
        try
        {
            if (_arbol.Centros.Count == 0) Estado = EstadoVista.Cargando;
            Ocupado = true;
            if (!await _ctx.Servicio.PuedeAsync())
            {
                Estado = EstadoVista.SinPermiso;
                MensajeEstado = "No tienes permiso para ver ni modificar los centros de coste. Pídeselo a quien administra los permisos (acción «Ver y modificar los centros de coste»).";
                return;
            }
            var centros = await _ctx.Servicio.ListarFichasAsync(_ctx.IdSociedad);
            var actividades = await _ctx.Servicio.ActividadesAsync(_ctx.IdSociedad);
            _arbol = new ArbolVista(centros, actividades);
            _marcados.IntersectWith(centros.Select(c => c.IdCentroCoste));
            Estado = centros.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
            MensajeEstado = centros.Count == 0 ? "Esta sociedad aún no tiene centros de coste. Pulsa «Nuevo centro…» para crear el primero." : "";
            Reconstruir();
            CargarFicha(force: true);
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = FallosLectura.Leer(ex, "leer los centros de coste");
        }
        finally { Ocupado = false; }
    }

    private async Task RefrescarAsync()
    {
        if (TieneCambios && !PreguntarCambios("Actualizar")) return;
        await CargarAsync();
    }

    /// <summary>Rehace las filas visibles con la búsqueda, el filtro y lo plegado; conserva lo seleccionado que sigue a la vista.</summary>
    private void Reconstruir()
    {
        var q = _busqueda.Trim();
        bool Pasa(CentroCosteFicha c) =>
            (_filtroEstado == "Todos" || (_filtroEstado == "Activos") == c.EstaActivo)
            && (q.Length == 0 || $"{c.Codigo} {c.Nombre} {c.Descripcion}".Contains(q, StringComparison.CurrentCultureIgnoreCase));
        var conPasa = new Dictionary<int, bool>();
        bool ConPasa(CentroCosteFicha c)
        {
            if (conPasa.TryGetValue(c.IdCentroCoste, out var v)) return v;
            return conPasa[c.IdCentroCoste] = Pasa(c) || _arbol.Hijos(c.IdCentroCoste).Any(ConPasa);
        }
        var filas = new List<FilaCentroVM>();
        void Rama(IEnumerable<CentroCosteFicha> lista, int nivel)
        {
            foreach (var c in lista)
            {
                if (!ConPasa(c)) continue;
                var tiene = _arbol.Hijos(c.IdCentroCoste).Any(ConPasa);
                var plegado = q.Length == 0 && _plegados.Contains(c.IdCentroCoste);
                filas.Add(new FilaCentroVM(c, nivel, tiene, plegado, _arbol, AlMarcar) { Marcado = _marcados.Contains(c.IdCentroCoste) });
                if (!plegado) Rama(_arbol.Hijos(c.IdCentroCoste), nivel + 1);
            }
        }
        _reconstruyendo = true;
        try
        {
            Rama(_arbol.Raices, 0);
            // Lo que deja de verse deja de estar seleccionado (salvo la ficha con cambios, que no se pierde).
            var visibles = filas.Select(f => f.Id).ToHashSet();
            _marcados.RemoveWhere(id => !visibles.Contains(id) && !(TieneCambios && id == _ficha?.IdCentroCoste));
            Filas = filas;
        }
        finally { _reconstruyendo = false; }
        AvisarSeleccion();
        // La ficha sigue a la selección: si el filtro esconde el centro de la ficha (sin cambios), la ficha se vacía.
        if (!_preguntando && _ficha is not null && !TieneCambios && Unico?.IdCentroCoste != _ficha.IdCentroCoste) CargarFicha();
    }

    private void AvisarSeleccion()
    {
        Avisar(nameof(Recuento), nameof(VariosSeleccionados), nameof(UnoSeleccionado), nameof(TextoMover), nameof(TextoVerActivos), nameof(VerBaja), nameof(VerReactivar),
            nameof(TextoBaja), nameof(TextoReactivar), nameof(TextoEliminar), nameof(AyudaEliminar));
        CommandManager.InvalidateRequerySuggested();
    }

    private void AlMarcar()
    {
        if (_reconstruyendo) return;
        var nuevos = _filas.Where(f => f.Marcado).Select(f => f.Id).ToHashSet();
        if (nuevos.SetEquals(_marcados)) return;
        var unicoNuevo = nuevos.Count == 1 ? nuevos.First() : (int?)null;
        if (TieneCambios && unicoNuevo != _ficha?.IdCentroCoste && !_preguntando)
        {
            // Se pregunta fuera del cambio de selección de la tabla, que no admite volver a cambiarla dentro.
            var anteriores = _marcados.ToHashSet();
            _preguntando = true;
            Despachar(() =>
            {
                try
                {
                    if (PreguntarCambios("Elegir otro centro")) Seleccionar(nuevos);
                    else Seleccionar(anteriores);
                }
                finally { _preguntando = false; }
            });
            return;
        }
        if (_preguntando) return;
        _marcados.Clear();
        _marcados.UnionWith(nuevos);
        AvisarSeleccion();
        CargarFicha();
    }

    /// <summary>Marca exactamente estas filas (lo ve la tabla como selección) y carga la ficha.</summary>
    public void Seleccionar(IEnumerable<int> ids)
    {
        var set = ids.ToHashSet();
        _reconstruyendo = true;
        try { foreach (var f in _filas) f.Marcado = set.Contains(f.Id); }
        finally { _reconstruyendo = false; }
        _marcados.Clear();
        _marcados.UnionWith(set.Where(id => _filas.Any(f => f.Id == id)));
        AvisarSeleccion();
        CargarFicha();
    }

    private static void Despachar(Action accion)
    {
        if (Application.Current?.Dispatcher is { } d) d.BeginInvoke(accion);
        else accion();
    }

    /// <summary>Hay cambios en la ficha: guardar, descartar o seguir editando. true si se puede seguir con lo que se iba a hacer.</summary>
    private bool PreguntarCambios(string accion)
    {
        var r = _dialogos.Preguntar("Cambios sin guardar", $"La ficha de {_ficha!.Codigo} · {_ficha.Nombre} tiene cambios sin guardar. ¿Qué hago con ellos?", null,
            new OpcionMensaje("Guardar", "Guarda los cambios de la ficha y sigue", Principal: true),
            new OpcionMensaje("Descartar", "Deja la ficha como estaba y sigue", Peligro: true),
            new OpcionMensaje("Seguir editando", $"No hace «{accion}» y vuelve a la ficha", Cancelar: true));
        if (r == 0) { _ = GuardarAsync(); return !HayErrorFicha; }
        if (r == 1) { Descartar(); return true; }
        return false;
    }

    // ---------- ficha ----------
    public bool HayFicha => _ficha is not null;
    public bool SinFicha => _ficha is null;
    public string TituloFicha => _ficha is null ? (_marcados.Count > 1 ? $"{_marcados.Count} centros seleccionados" : "Ningún centro seleccionado") : ArbolVista.Texto(_ficha);
    public string TextoSinFicha => _marcados.Count > 1
        ? "Con varios seleccionados, usa el clic derecho para moverlos o darlos de baja juntos. Elige uno solo para editarlo."
        : "Elige un centro del árbol para ver y editar su ficha.";
    public string RutaFicha => _ficha is null ? "" : $"Ruta {_ficha.RutaJerarquica}{(_ficha.EstaActivo ? "" : " · de baja")}";
    public string PadreFicha => _ficha is null ? "" : _arbol.Centro(_ficha.IdCentroCostePadre) is { } p ? ArbolVista.Texto(p) : "Ninguno: es un centro raíz";

    public string Codigo { get => _codigo; set { if (Fijar(ref _codigo, value ?? "")) FichaCambiada(); } }
    public string Nombre { get => _nombre; set { if (Fijar(ref _nombre, value ?? "")) FichaCambiada(); } }
    public string Descripcion { get => _descripcion; set { if (Fijar(ref _descripcion, value ?? "")) FichaCambiada(); } }
    public IReadOnlyList<OpcionActividad> OpcionesActividad { get => _opcionesActividad; private set { _opcionesActividad = value; Avisar(); } }
    public OpcionActividad? ActividadFicha { get => _actividad; set { if (value is not null && Fijar(ref _actividad, value)) FichaCambiada(); } }
    public bool Imputable { get => _imputable; set { if (Fijar(ref _imputable, value)) FichaCambiada(); } }

    public IReadOnlyList<AvisoFicha> AvisosFicha { get; private set; } = [];
    public bool HayErrorFicha => AvisosFicha.Any(a => a.Tipo == TipoNota.Error);
    public IReadOnlyList<FilaUso> Usos { get; private set; } = [];
    public string PieFicha => TieneCambios ? "Hay cambios sin guardar." : "Sin cambios.";

    private void CargarFicha(bool force = false)
    {
        var nueva = Unico;
        if (!force && TieneCambios && nueva?.IdCentroCoste == _ficha?.IdCentroCoste) return;
        _ficha = nueva;
        if (_ficha is not null)
        {
            _codigo = _ficha.Codigo;
            _nombre = _ficha.Nombre;
            _descripcion = _ficha.Descripcion ?? "";
            _imputable = _ficha.EsImputable;
            OpcionesActividad = _arbol.OpcionesActividad(_ficha.IdCentroCostePadre, _ficha.IdActividad);
            _actividad = OpcionesActividad.FirstOrDefault(o => o.Id == _ficha.IdActividad) ?? OpcionesActividad[0];
            var u = _ficha.Uso;
            var hijos = _arbol.Hijos(_ficha.IdCentroCoste).Count();
            Usos =
            [
                new("Apuntes (todos los ejercicios)", Formatos.Recuento(u.Apuntes), "Apuntes de cualquier ejercicio con este centro"),
                new("Activos", Formatos.Recuento(u.Activos), u.ActivosEnUso == u.Activos ? "Activos que llevan este centro" : $"Activos que llevan este centro ({u.ActivosEnUso} en uso)"),
                new("Conceptos de factura", Formatos.Recuento(u.Conceptos), "Conceptos de venta que lo llevan"),
                new("Subcuentas con este centro por defecto", Formatos.Recuento(u.Subcuentas), "Subcuentas de cualquier ejercicio que lo proponen en sus apuntes"),
                new("Proveedores con este centro por defecto", Formatos.Recuento(u.Proveedores), "Proveedores que lo proponen en sus facturas de compra"),
                new("Facturas de compra y venta", Formatos.Recuento(u.FacturasCompra + u.FacturasVenta), $"{u.FacturasCompra} de compra y {u.FacturasVenta} de venta"),
                new("Facturas programadas", Formatos.Recuento(u.Programadas), "Facturas programadas con alguna línea de este centro"),
                new("Centros hijos", Formatos.Recuento(hijos), "Centros que cuelgan directamente de este"),
            ];
        }
        else Usos = [];
        GuardadoFallido = false;
        Avisar(nameof(HayFicha), nameof(SinFicha), nameof(TituloFicha), nameof(TextoSinFicha), nameof(RutaFicha), nameof(PadreFicha), nameof(Codigo), nameof(Nombre),
            nameof(Descripcion), nameof(ActividadFicha), nameof(Imputable), nameof(Usos));
        FichaCambiada();
    }

    private void FichaCambiada()
    {
        AvisosFicha = CalcularAvisos();
        Avisar(nameof(AvisosFicha), nameof(HayErrorFicha), nameof(TieneCambios), nameof(PieFicha), nameof(Ayuda));
        CommandManager.InvalidateRequerySuggested();
    }

    private IReadOnlyList<AvisoFicha> CalcularAvisos()
    {
        if (_ficha is not { } c) return [];
        var r = new List<AvisoFicha>();
        var cod = _codigo.Trim();
        if (cod.Length == 0) r.Add(new(TipoNota.Error, "El código no puede quedar vacío."));
        else if (cod.Contains('/') || cod.StartsWith('~') || cod.Length > 30) r.Add(new(TipoNota.Error, "El código tiene de 1 a 30 caracteres, sin «/» ni «~» delante."));
        else if (_arbol.Centros.FirstOrDefault(x => x.IdCentroCoste != c.IdCentroCoste && string.Equals(x.Codigo, cod, StringComparison.OrdinalIgnoreCase)) is { } otro)
            r.Add(new(TipoNota.Error, $"El código {cod} ya lo tiene {otro.Nombre}. Elige otro; el siguiente libre bajo su padre es " +
                $"{ArbolCentrosCoste.SiguienteLibre(_arbol.Centros.Select(x => x.Codigo), _arbol.Centro(c.IdCentroCostePadre)?.Codigo)}."));
        if (_nombre.Trim().Length == 0) r.Add(new(TipoNota.Error, "El nombre no puede quedar vacío: es lo que se ve en el Mayor, el Diario, Activos y los selectores."));
        var antes = _arbol.Efectiva(c).Actividad;
        var despues = _arbol.Efectiva(_actividad?.Id, c.IdCentroCostePadre).Actividad;
        if (antes?.IdActividad != despues?.IdActividad)
        {
            var n = 1 + _arbol.Descendientes(c.IdCentroCoste).Count(d => _arbol.Actividad(d.IdActividad) is not { Activa: true });
            r.Add(new(TipoNota.Aviso, $"La actividad de IVA pasa de «{ArbolVista.TextoActividad(antes)}» a «{ArbolVista.TextoActividad(despues)}» en {Formatos.Plural(n, "centro", "centros")}. " +
                "Solo afecta a lo que se grabe desde ahora: las facturas ya contabilizadas no se recalculan."));
        }
        if (c.EsImputable && !_imputable && c.Uso.Apuntes > 0)
            r.Add(new(TipoNota.Aviso, $"Tiene {Formatos.Plural(c.Uso.Apuntes, "apunte grabado", "apuntes grabados")}: se quedan como están, pero ya no se podrá elegir en apuntes nuevos."));
        if (cod.Length > 0 && cod != c.Codigo && r.All(a => a.Tipo != TipoNota.Error))
            r.Add(new(TipoNota.Info, "Cambiar el código no rompe nada: lo grabado guarda el centro por su número interno. En el Mayor, el Diario y Activos se verá el código nuevo."));
        return r;
    }

    public async Task<bool> GuardarAsync()
    {
        if (_ficha is not { } c || !TieneCambios) return true;
        if (HayErrorFicha)
        {
            _dialogos.Error("No puedo guardar la ficha", string.Join(" ", AvisosFicha.Where(a => a.Tipo == TipoNota.Error).Select(a => a.Texto)));
            GuardadoFallido = true;
            return false;
        }
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.ModificarAsync(_ctx.IdSociedad, c.IdCentroCoste, new CambiosCentro(_codigo.Trim(), _nombre.Trim(), _actividad?.Id, _imputable, _descripcion.Trim()));
            if (!r.EsCorrecto)
            {
                GuardadoFallido = true;
                _dialogos.MostrarErrores("No he podido guardar el centro", [r.Error!]);
                return false;
            }
            _ctx.Avisar($"Centro {_codigo.Trim()} guardado.");
        }
        catch (Exception ex)
        {
            GuardadoFallido = true;
            _dialogos.MostrarErrores("No he podido guardar el centro", [FallosLectura.Grabar(ex, "CentrosCoste.Guardar", "No he podido guardar el centro de coste: no se ha cambiado nada.", "Vuelve a guardarlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
            return false;
        }
        finally { Ocupado = false; }
        _ficha = null; // lo guardado ya no es un cambio pendiente
        await CargarAsync();
        return true;
    }

    public void Descartar()
    {
        if (_ficha is null) return;
        CargarFicha(force: true);
        _ctx.Avisar("Cambios descartados.");
    }

    // ---------- acciones ----------
    private async Task NuevoAsync(int? idPadre)
    {
        if (TieneCambios && !PreguntarCambios("Nuevo centro")) return;
        var vm = new NuevoCentroVM(_ctx, _arbol, idPadre);
        if (!_dialogos.Nuevo(vm) || vm.IdCreado is not int id) return;
        _ctx.Avisar($"Centro {vm.Codigo.Trim()} · {vm.Nombre.Trim()} creado.");
        await RecargarYSeleccionar([id], vm.Padre.Id);
    }

    private async Task MoverAsync(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return;
        if (TieneCambios && !PreguntarCambios("Mover")) return;
        var vm = new MoverCentrosVM(_ctx, _arbol, ids);
        if (!_dialogos.Mover(vm) || vm.Plan is not { } plan) return;
        var primero = plan.Centros.FirstOrDefault(c => c.Id == plan.Movidos[0]);
        _ctx.Avisar(plan.Movidos.Count > 1 ? $"{plan.Movidos.Count} centros movidos." : $"Movido. En Activos y en el Mayor sale ahora como {primero?.CodigoDespues} · {primero?.Nombre}.");
        await RecargarYSeleccionar(plan.Movidos, plan.IdNuevoPadre);
    }

    private async Task RecargarYSeleccionar(IReadOnlyList<int> ids, int? desplegar)
    {
        for (var p = desplegar; p is int x && _arbol.Centro(x) is { } padre; p = padre.IdCentroCostePadre) _plegados.Remove(x);
        _ficha = null;
        _marcados.Clear();
        _marcados.UnionWith(ids);
        await CargarAsync();
        // Si el filtro lo esconde (un centro de baja con «Activos»), se ve con «Todos».
        if (ids.Any(id => _filas.All(f => f.Id != id))) { _busqueda = ""; Avisar(nameof(Busqueda)); FiltroEstado = "Todos"; }
        Seleccionar(ids);
    }

    private void VerActivos()
    {
        if (Unico is { } u) _ctx.AbrirActivos?.Invoke(u.IdCentroCoste, ArbolVista.Texto(u));
    }

    private async Task BajaAsync()
    {
        if (TieneCambios && !PreguntarCambios("Dar de baja")) return;
        var ids = Seleccion.Where(c => c.EstaActivo).Select(c => c.IdCentroCoste).ToList();
        var vm = new BajaCentrosVM(_ctx, _arbol, ids);
        if (!_dialogos.Baja(vm) || vm.Hecho is not { } hecho) return;
        _ctx.Avisar($"{Formatos.Plural(hecho.Centros, "centro dado", "centros dados")} de baja" +
            (hecho.Sustituciones > 0 ? $"; {Formatos.Plural(hecho.Sustituciones, "subcuenta, concepto, proveedor o texto clave cambia", "subcuentas, conceptos, proveedores o textos clave cambian")} de centro por defecto" : "") +
            (_filtroEstado == "Activos" ? ". Elige «De baja» o «Todos» para verlos." : "."));
        _ficha = null;
        await CargarAsync();
    }

    private async Task ReactivarAsync()
    {
        if (TieneCambios && !PreguntarCambios("Reactivar")) return;
        var ids = Seleccion.Select(c => c.IdCentroCoste).ToList();
        try
        {
            var r = await _ctx.Servicio.ReactivarAsync(_ctx.IdSociedad, ids);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No he podido reactivar", [r.Error!]); return; }
            _ctx.Avisar(r.Valor > ids.Count ? $"{Formatos.Plural(r.Valor, "centro reactivado", "centros reactivados")}: también sus padres, que estaban de baja." : $"{Formatos.Plural(r.Valor, "centro reactivado", "centros reactivados")}.");
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No he podido reactivar", [FallosLectura.Grabar(ex, "CentrosCoste.Reactivar", "No he podido reactivar el centro de coste.", "Vuelve a intentarlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]); return; }
        await RecargarYSeleccionar(ids, null);
    }

    private async Task EliminarAsync()
    {
        if (Unico is not { } c) return;
        if (TieneCambios && !PreguntarCambios("Eliminar")) return;
        var r = _dialogos.Preguntar($"Eliminar {ArbolVista.Texto(c)}",
            "No tiene apuntes, activos, facturas, conceptos, subcuentas, proveedores ni hijos: se puede borrar del todo. No se puede deshacer.", null,
            new OpcionMensaje("Cancelar", "Cierra sin borrar nada", Cancelar: true),
            new OpcionMensaje("Eliminar", "Borra el centro para siempre", Peligro: true));
        if (r != 1) return;
        try
        {
            var e = await _ctx.Servicio.EliminarAsync(_ctx.IdSociedad, c.IdCentroCoste);
            if (!e.EsCorrecto) { _dialogos.MostrarErrores("No he podido eliminar el centro", [e.Error!]); return; }
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No he podido eliminar el centro", [FallosLectura.Grabar(ex, "CentrosCoste.Eliminar", "No he podido eliminar el centro de coste: no se ha borrado nada.", "Vuelve a intentarlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]); return; }
        _ctx.Avisar($"Centro {c.Codigo} eliminado.");
        _ficha = null;
        _marcados.Clear();
        await CargarAsync();
    }
}
