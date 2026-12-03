using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.PlanCuentas;

/// <summary>El árbol del plan: de qué cuenta cuelga cada una (la de código más largo que es prefijo del suyo) y lo que suman las de agrupación.</summary>
public sealed class ArbolPlan
{
    private readonly Dictionary<int, CuentaDelPlan?> _padre = [];
    private readonly Dictionary<int, List<CuentaDelPlan>> _hijas = [];
    private readonly Dictionary<int, (decimal Saldo, decimal Inicial, int Apuntes, DateTime? Ultimo)> _sumas = [];

    public ArbolPlan(PlanDeCuentas plan)
    {
        Plan = plan;
        var porCodigo = plan.Cuentas.ToDictionary(c => c.Codigo, StringComparer.Ordinal);
        foreach (var c in plan.Cuentas)
        {
            CuentaDelPlan? p = null;
            for (var n = c.Codigo.Length - 1; n >= 1 && p is null; n--) porCodigo.TryGetValue(c.Codigo[..n], out p);
            _padre[c.IdIdentidadContable] = p;
            if (p is not null) (_hijas.TryGetValue(p.IdIdentidadContable, out var l) ? l : _hijas[p.IdIdentidadContable] = []).Add(c);
        }
        Raices = plan.Cuentas.Where(c => _padre[c.IdIdentidadContable] is null).ToList();
        foreach (var r in Raices) Sumar(r);
    }

    public PlanDeCuentas Plan { get; }
    public IReadOnlyList<CuentaDelPlan> Raices { get; }
    public CuentaDelPlan? Padre(CuentaDelPlan c) => _padre.GetValueOrDefault(c.IdIdentidadContable);
    public IReadOnlyList<CuentaDelPlan> Hijas(CuentaDelPlan c) => _hijas.TryGetValue(c.IdIdentidadContable, out var l) ? l : [];
    public CuentaDelPlan? Cuenta(int identidad) => Plan.Cuentas.FirstOrDefault(c => c.IdIdentidadContable == identidad);

    /// <summary>Saldo, saldo inicial, apuntes del ejercicio y último apunte: los suyos en una subcuenta y los de las que cuelgan en una de agrupación.</summary>
    public (decimal Saldo, decimal Inicial, int Apuntes, DateTime? Ultimo) Suma(CuentaDelPlan c) => _sumas[c.IdIdentidadContable];

    private (decimal, decimal, int, DateTime?) Sumar(CuentaDelPlan c)
    {
        var s = c.EsSubcuenta ? (c.SaldoActual, c.SaldoInicial, c.Apuntes, c.UltimoApunte) : (0m, 0m, 0, (DateTime?)null);
        foreach (var h in Hijas(c))
        {
            var x = Sumar(h);
            s = (s.Item1 + x.Item1, s.Item2 + x.Item2, s.Item3 + x.Item3, Max(s.Item4, x.Item4));
        }
        _sumas[c.IdIdentidadContable] = s;
        return s;
    }

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;
}

/// <summary>Una fila del árbol (o de la lista plana de subcuentas): la cuenta con su sangría, su flecha de plegar y lo que enseñan las columnas.</summary>
public sealed class FilaCuentaVM : ModeloVista, IFilaMarcable
{
    private bool _marcado;
    private readonly Action _alMarcar;

    public FilaCuentaVM(CuentaDelPlan datos, ArbolPlan arbol, int nivel, bool tieneHijas, bool plegada, Action alMarcar)
    {
        Datos = datos;
        Nivel = nivel;
        TieneHijas = tieneHijas;
        Plegada = plegada;
        _alMarcar = alMarcar;
        (SaldoOrden, _, ApuntesOrden, UltimoOrden) = arbol.Suma(datos);
    }

    public CuentaDelPlan Datos { get; }
    public int Id => Datos.IdIdentidadContable;
    public int Nivel { get; }
    public bool TieneHijas { get; }
    public bool Plegada { get; }
    public string Codigo => Datos.Codigo;
    public string Nombre => Datos.Nombre;
    public string Descripcion => Datos.Descripcion ?? "";
    public string CentroCoste => Datos.CentroCoste ?? "";
    public decimal SaldoOrden { get; }
    public string Saldo => Formatos.ImporteOVacio(SaldoOrden).Replace("€", "", StringComparison.Ordinal).TrimEnd(' ', ' ', ' ');
    public int ApuntesOrden { get; }
    public string Apuntes => ApuntesOrden > 0 ? Formatos.Recuento(ApuntesOrden) : "";
    public DateTime? UltimoOrden { get; }
    /// <summary>Para ordenar: sin apuntes va primero (la más antigua).</summary>
    public DateTime UltimoClave => UltimoOrden ?? DateTime.MinValue;
    public string Ultimo => UltimoOrden is { } u ? Formatos.Fecha(u) : "";
    public bool Agrupacion => !Datos.EsSubcuenta;
    public bool Grupo => Datos.Codigo.Length <= 2;
    public bool DeBaja => Datos.EsSubcuenta && Datos.DeBaja;
    public string Estado => Agrupacion ? "Agrupación" : DeBaja ? "De baja" : "";
    public Thickness Sangria => new(Nivel * 16, 0, 0, 0);
    public string Flecha => !TieneHijas ? "" : Plegada ? "▶" : "▼";
    public string AyudaFlecha => Plegada ? $"Despliega lo que cuelga de la {Codigo}" : $"Pliega lo que cuelga de la {Codigo}";
    public string AyudaFila => $"{Datos.Texto}{(Datos.Descripcion is { } d ? $" — {d}" : "")}. " +
        (Agrupacion ? "Cuenta de agrupación: no recibe apuntes; su saldo es la suma de las que cuelgan. " : "") + "Clic derecho: acciones sobre lo seleccionado";

    public bool Marcado { get => _marcado; set { if (Fijar(ref _marcado, value)) _alMarcar(); } }
}

/// <summary>Una línea de «Uso» de la ficha.</summary>
public sealed record FilaDato(string Que, string Valor, string Ayuda);

/// <summary>
/// Parámetros y tablas › Contabilidad e IVA › Plan de cuentas (contabilidad/cuenta-contable/mantenimiento, maqueta v4): el plan del ejercicio de trabajo en árbol
/// (código, nombre, descripción, centro de coste, saldo, apuntes del ejercicio, último apunte y estado), con búsqueda, filtros Activas / De baja / Todas, «Solo
/// subcuentas» (lista plana que se ordena por cualquier columna), «Solo con saldo» y «Se pueden eliminar»; selección normal de Windows; «Nueva cuenta…» en
/// la cabecera y el resto en el menú contextual, solo sobre lo seleccionado; ficha de la cuenta elegida a la derecha con Guardar y Cancelar al pie.
/// </summary>
public sealed class PlanCuentasVM : ModeloVista, IPestanaTrabajo
{
    public static readonly IReadOnlyList<string> Estados = ["Activas", "De baja", "Todas"];

    private readonly ContextoPlanCuentas _ctx;
    private readonly IDialogosPlanCuentas _dialogos;
    private object? _vista;
    private ArbolPlan? _arbol;
    private IReadOnlyList<FilaCuentaVM> _filas = [];
    private readonly HashSet<int> _plegadas = [];
    private bool _plegadoInicial = true;
    private readonly HashSet<int> _marcadas = [];
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private string _busqueda = "";
    private string _filtroEstado = "Activas";
    private bool _soloSubcuentas;
    private bool _soloConSaldo;
    private bool _sePuedenEliminar;
    private bool _ocupado;
    private bool _reconstruyendo;
    private bool _preguntando;
    private bool _soloLectura;

    // ficha
    private CuentaDelPlan? _ficha;
    private string _nombre = "";
    private string _descripcion = "";
    private OpcionCentroFicha _centro = OpcionCentroFicha.Ninguno;
    private IReadOnlyList<OpcionCentroFicha> _opcionesCentro = [];
    private bool _guardadoFallido;

    public PlanCuentasVM(ContextoPlanCuentas ctx, IDialogosPlanCuentas dialogos)
    {
        _ctx = ctx;
        _dialogos = dialogos;
        RefrescarCommand = new ComandoDelegado(() => _ = RefrescarAsync(), () => !_ocupado);
        NuevaCommand = new ComandoDelegado(() => _ = NuevaAsync(""), () => PuedeEscribir);
        NuevaSubcuentaCommand = new ComandoDelegado(() => _ = NuevaAsync(NuevaCuentaVM.SiguienteSubcuenta(_arbol!.Plan, Unica!.Codigo)), () => PuedeEscribir && Unica is { EsSubcuenta: false, Codigo.Length: >= 3 });
        MayorCommand = new ComandoDelegado(AbrirMayor, () => _ctx.AbrirMayor is not null && Seleccion.Any(c => c.EsSubcuenta));
        CambiarCodigoCommand = new ComandoDelegado(() => _ = CambiarCodigoAsync(), () => PuedeEscribir && Unica is { EsSubcuenta: true });
        FusionarCommand = new ComandoDelegado(() => _ = FusionarAsync(), () => PuedeEscribir && VerFusionar);
        BajaCommand = new ComandoDelegado(() => _ = BajaAsync(Seleccion.Where(c => c.EsSubcuenta && !c.DeBaja).Select(c => c.IdIdentidadContable).ToList()),
            () => PuedeEscribir && Seleccion.Any(c => c.EsSubcuenta && !c.DeBaja));
        ReactivarCommand = new ComandoDelegado(() => _ = ReactivarAsync(), () => PuedeEscribir && Seleccion.Any(c => c.EsSubcuenta && c.DeBaja));
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => PuedeEscribir && _marcadas.Count > 0);
        GuardarCommand = new ComandoDelegado(() => _ = GuardarAsync(), () => !_ocupado && !_soloLectura && TieneCambios && !HayErrorFicha);
        CancelarCommand = new ComandoDelegado(Descartar, () => TieneCambios);
        DesplegarCommand = new ComandoDelegado(() => { _plegadas.Clear(); Reconstruir(); }, () => !_soloSubcuentas);
        PlegarCommand = new ComandoDelegado(Plegar, () => !_soloSubcuentas);
        AlternarCommand = new ComandoDelegado(p =>
        {
            if (p is FilaCuentaVM f && f.TieneHijas) { if (!_plegadas.Remove(f.Id)) _plegadas.Add(f.Id); Reconstruir(); }
        });
    }

    private bool PuedeEscribir => !_ocupado && !_soloLectura && Estado == EstadoVista.Contenido;

    // ---------- pestaña ----------
    /// <summary>Dentro de Parámetros y tablas, que ya pone el título y la empresa en su cabecera: la vista no los repite.</summary>
    public bool EnParametros { get; init; }
    public string Titulo => "Plan de cuentas";
    public string Ayuda => TieneCambios ? $"Plan de cuentas de {_ctx.RazonSocial}: la ficha de la {_ficha?.Codigo} tiene cambios sin guardar" : $"Plan de cuentas de {_ctx.RazonSocial} {_ctx.Trabajo.Ejercicio}";
    public string Icono => "list";
    public bool TieneCambios => _ficha is not null && (_nombre.Trim() != _ficha.Nombre || Normal(_descripcion) != _ficha.Descripcion || _centro.Id != _ficha.IdCentroCoste);
    public bool GuardadoFallido { get => _guardadoFallido; private set => Fijar(ref _guardadoFallido, value); }
    public object Vista => _vista ??= new PantallaPlanCuentas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => TieneCambios ? [$"Ficha de la cuenta {_ficha!.Texto}"] : [];
    public void AlCerrar() { }

    private static string? Normal(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand NuevaCommand { get; }
    public ICommand NuevaSubcuentaCommand { get; }
    public ICommand MayorCommand { get; }
    public ICommand CambiarCodigoCommand { get; }
    /// <summary>«Fusionar…» con exactamente dos subcuentas seleccionadas (2026-12-03 07:38).</summary>
    public ICommand FusionarCommand { get; }
    public ICommand BajaCommand { get; }
    public ICommand ReactivarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand CancelarCommand { get; }
    public ICommand DesplegarCommand { get; }
    public ICommand PlegarCommand { get; }
    public ICommand AlternarCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => $"{_ctx.RazonSocial} · ejercicio {_ctx.Trabajo.Ejercicio}";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }
    public bool SoloLectura { get => _soloLectura; private set { if (Fijar(ref _soloLectura, value)) Avisar(nameof(Editable), nameof(AvisoSoloLectura)); } }
    public bool Editable => !_soloLectura;
    public string AvisoSoloLectura => _soloLectura ? "Solo consulta: no tienes permiso para editar Parámetros y tablas." : "";
    public PlanDeCuentas? Plan => _arbol?.Plan;

    // ---------- filtros ----------
    public string Busqueda { get => _busqueda; set { if (Fijar(ref _busqueda, value ?? "")) Reconstruir(); } }
    public string FiltroEstado { get => _filtroEstado; set { if (Fijar(ref _filtroEstado, value ?? "Activas")) Reconstruir(); } }
    public bool SoloSubcuentas { get => _soloSubcuentas; set { if (Fijar(ref _soloSubcuentas, value)) { Avisar(nameof(EnArbol)); Reconstruir(); } } }
    public bool EnArbol => !_soloSubcuentas;
    public bool SoloConSaldo { get => _soloConSaldo; set { if (Fijar(ref _soloConSaldo, value)) Reconstruir(); } }
    public bool SePuedenEliminar
    {
        get => _sePuedenEliminar;
        set
        {
            if (!Fijar(ref _sePuedenEliminar, value)) return;
            // Las que se pueden eliminar pueden estar de baja: con «Activas» se pasa a «Todas».
            if (value && _filtroEstado == "Activas") { _filtroEstado = "Todas"; Avisar(nameof(FiltroEstado)); }
            Reconstruir();
        }
    }

    // ---------- filas ----------
    public IReadOnlyList<FilaCuentaVM> Filas { get => _filas; private set { _filas = value; Avisar(nameof(Filas), nameof(SinResultados), nameof(TextoSinResultados)); } }
    public bool SinResultados => _arbol is { Plan.Cuentas.Count: > 0 } && _filas.Count == 0;
    public string TextoSinResultados => _sePuedenEliminar
        ? "No hay subcuentas que se puedan eliminar con estos filtros: quita «Se pueden eliminar» o cambia el estado."
        : "Ninguna cuenta cumple los filtros. Quita alguno o cambia la búsqueda.";
    public IReadOnlyList<CuentaDelPlan> Seleccion => _arbol is null ? [] : _marcadas.Select(_arbol.Cuenta).OfType<CuentaDelPlan>().ToList();
    public CuentaDelPlan? Unica => _marcadas.Count == 1 ? _arbol?.Cuenta(_marcadas.First()) : null;
    public string Recuento
    {
        get
        {
            if (_arbol is null) return "";
            var c = _arbol.Plan.Cuentas;
            var subs = c.Where(x => x.EsSubcuenta).ToList();
            return $"{Formatos.Plural(c.Count, "cuenta", "cuentas")} · {Formatos.Plural(subs.Count, "subcuenta", "subcuentas")} · {Formatos.Recuento(subs.Count(s => s.DeBaja))} de baja"
                   + (_marcadas.Count > 1 ? $" · {Formatos.Plural(_marcadas.Count, "elegida", "elegidas")}" : "");
        }
    }
    public string TituloApuntes => $"Apuntes {_ctx.Trabajo.Ejercicio}";

    // Textos del menú contextual según lo seleccionado.
    public bool VerNuevaSubcuenta => Unica is { EsSubcuenta: false };
    public bool VerDeUnaSubcuenta => Unica is { EsSubcuenta: true };
    /// <summary>Exactamente dos seleccionadas y las dos subcuentas: no se fusionan más de dos a la vez.</summary>
    public bool VerFusionar => _marcadas.Count == 2 && Seleccion is [{ EsSubcuenta: true }, { EsSubcuenta: true }];
    public string TextoMayor => Seleccion.Count(c => c.EsSubcuenta) > 1 ? $"Abrir el Mayor ({Seleccion.Count(c => c.EsSubcuenta)})" : "Abrir el Mayor";
    public bool VerBaja => Seleccion.Any(c => c.EsSubcuenta && !c.DeBaja);
    public bool VerReactivar => Seleccion.Any(c => c.EsSubcuenta && c.DeBaja);
    public string TextoBaja => Seleccion.Count(c => c.EsSubcuenta && !c.DeBaja) is var n and > 1 ? $"Dar de baja ({n})…" : "Dar de baja…";
    public string TextoReactivar => Seleccion.Count(c => c.EsSubcuenta && c.DeBaja) is var n and > 1 ? $"Reactivar ({n})" : "Reactivar";
    public string TextoEliminar => _marcadas.Count > 1 ? $"Eliminar ({_marcadas.Count})…" : "Eliminar…";
    public string AyudaCambiarCodigo => _ficha?.UltimoApunte is null
        ? "Pasa la subcuenta a otro código en todos los ejercicios (nunca ha tenido apuntes). Si el código ya existe, propone fusionarlas"
        : $"Pasa la subcuenta a otro código con sus apuntes, facturas y lo que la usa desde {_ctx.Trabajo.Ejercicio}. Si el código ya existe, propone fusionarlas";

    // ---------- carga ----------
    public async Task CargarAsync(bool soloLectura)
    {
        SoloLectura = soloLectura;
        await CargarAsync();
    }

    public async Task CargarAsync()
    {
        if (Ocupado) return;
        try
        {
            if (_arbol is null) Estado = EstadoVista.Cargando;
            Ocupado = true;
            var plan = await _ctx.Servicio.LeerAsync(_ctx.Trabajo);
            _arbol = new ArbolPlan(plan);
            if (_plegadoInicial)
            {
                // Al abrir, las cuentas de 1 cifra (los grupos) se ven plegadas salvo la primera que tenga algo.
                _plegadoInicial = false;
                foreach (var r in _arbol.Raices.Where(r => r.Codigo.Length == 1 && _arbol.Hijas(r).Count > 0)) _plegadas.Add(r.IdIdentidadContable);
            }
            _marcadas.IntersectWith(plan.Cuentas.Select(c => c.IdIdentidadContable));
            Estado = plan.Cuentas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
            MensajeEstado = plan.Cuentas.Count == 0 ? $"El ejercicio {_ctx.Trabajo.Ejercicio} aún no tiene plan de cuentas. Pulsa «Nueva cuenta…» o crea el ejercicio desde el anterior." : "";
            Avisar(nameof(Plan), nameof(Recuento), nameof(TituloApuntes));
            Reconstruir();
            CargarFicha(force: true);
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = FallosLectura.Leer(ex, "leer el plan de cuentas");
        }
        finally { Ocupado = false; }
    }

    private async Task RefrescarAsync()
    {
        if (TieneCambios && !PreguntarCambios("Actualizar")) return;
        await CargarAsync();
    }

    private void Plegar()
    {
        if (_arbol is null) return;
        foreach (var c in _arbol.Plan.Cuentas.Where(c => !c.EsSubcuenta && _arbol.Hijas(c).Count > 0 && _arbol.Padre(c) is null)) _plegadas.Add(c.IdIdentidadContable);
        Reconstruir();
    }

    private static string SinAcentos(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var ch in d) if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) b.Append(ch);
        return b.ToString().ToLowerInvariant();
    }

    /// <summary>Si la cuenta cumple la búsqueda: el código empieza por lo escrito, el nombre o la descripción lo contienen (sin acentos), o «628.1» es la 6280001.</summary>
    public static bool CumpleBusqueda(CuentaDelPlan c, string busqueda)
    {
        var q = busqueda.Trim();
        if (q.Length == 0) return true;
        if (c.Codigo.StartsWith(q, StringComparison.Ordinal)) return true;
        if (SinAcentos($"{c.Nombre} {c.Descripcion}").Contains(SinAcentos(q), StringComparison.Ordinal)) return true;
        var punto = q.IndexOf('.');
        if (punto > 0 && c.EsSubcuenta)
        {
            var (p, r) = (q[..punto], q[(punto + 1)..]);
            return c.Codigo.StartsWith(p, StringComparison.Ordinal) && c.Codigo.EndsWith(r, StringComparison.Ordinal) && c.Codigo.Length >= p.Length + r.Length
                   && c.Codigo[p.Length..^r.Length].All(ch => ch == '0');
        }
        return false;
    }

    private bool Pasa(CuentaDelPlan c)
    {
        if (!CumpleBusqueda(c, _busqueda)) return false;
        if (!c.EsSubcuenta) return !_soloSubcuentas && _busqueda.Trim().Length == 0 && !_soloConSaldo && !_sePuedenEliminar && _filtroEstado != "De baja";
        if (_filtroEstado == "Activas" && c.DeBaja) return false;
        if (_filtroEstado == "De baja" && !c.DeBaja) return false;
        if (_soloConSaldo && c.SaldoActual == 0m) return false;
        if (_sePuedenEliminar && !MantenimientoPlanCuentasAccess.EvaluarEliminacion(_arbol!.Plan, c, new HashSet<string>()).SePuede) return false;
        return true;
    }

    /// <summary>Rehace las filas visibles con la búsqueda, los filtros y lo plegado; conserva lo seleccionado que sigue a la vista.</summary>
    private void Reconstruir()
    {
        if (_arbol is null) return;
        var filas = new List<FilaCuentaVM>();
        if (_soloSubcuentas)
            filas.AddRange(_arbol.Plan.Cuentas.Where(c => c.EsSubcuenta && Pasa(c)).Select(c => new FilaCuentaVM(c, _arbol, 0, false, false, AlMarcar)));
        else
        {
            var buscando = _busqueda.Trim().Length > 0 || _soloConSaldo || _sePuedenEliminar || _filtroEstado == "De baja";
            var conPasa = new Dictionary<int, bool>();
            bool ConPasa(CuentaDelPlan c)
            {
                if (conPasa.TryGetValue(c.IdIdentidadContable, out var v)) return v;
                var hijas = false;
                foreach (var h in _arbol.Hijas(c)) hijas |= ConPasa(h);
                return conPasa[c.IdIdentidadContable] = Pasa(c) || hijas;
            }
            void Rama(IEnumerable<CuentaDelPlan> lista, int nivel)
            {
                foreach (var c in lista)
                {
                    if (!ConPasa(c)) continue;
                    var tiene = _arbol.Hijas(c).Any(ConPasa);
                    var plegada = !buscando && _plegadas.Contains(c.IdIdentidadContable);
                    filas.Add(new FilaCuentaVM(c, _arbol, nivel, tiene, plegada, AlMarcar));
                    if (!plegada) Rama(_arbol.Hijas(c), nivel + 1);
                }
            }
            Rama(_arbol.Raices, 0);
        }
        _reconstruyendo = true;
        try
        {
            foreach (var f in filas) f.Marcado = _marcadas.Contains(f.Id);
            // Lo que deja de verse deja de estar seleccionado (salvo la ficha con cambios, que no se pierde).
            var visibles = filas.Select(f => f.Id).ToHashSet();
            _marcadas.RemoveWhere(id => !visibles.Contains(id) && !(TieneCambios && id == _ficha?.IdIdentidadContable));
            Filas = filas;
        }
        finally { _reconstruyendo = false; }
        AvisarSeleccion();
        if (!_preguntando && _ficha is not null && !TieneCambios && Unica?.IdIdentidadContable != _ficha.IdIdentidadContable) CargarFicha();
    }

    private void AvisarSeleccion()
    {
        Avisar(nameof(Recuento), nameof(Unica), nameof(VerNuevaSubcuenta), nameof(VerDeUnaSubcuenta), nameof(VerFusionar), nameof(TextoMayor), nameof(VerBaja), nameof(VerReactivar), nameof(TextoBaja),
            nameof(TextoReactivar), nameof(TextoEliminar));
        CommandManager.InvalidateRequerySuggested();
    }

    private void AlMarcar()
    {
        if (_reconstruyendo) return;
        var nuevas = _filas.Where(f => f.Marcado).Select(f => f.Id).ToHashSet();
        if (nuevas.SetEquals(_marcadas)) return;
        var unicaNueva = nuevas.Count == 1 ? nuevas.First() : (int?)null;
        if (TieneCambios && unicaNueva != _ficha?.IdIdentidadContable && !_preguntando)
        {
            // Se pregunta fuera del cambio de selección de la tabla, que no admite volver a cambiarla dentro.
            var anteriores = _marcadas.ToHashSet();
            _preguntando = true;
            Despachar(() =>
            {
                try { Seleccionar(PreguntarCambios("Elegir otra cuenta") ? nuevas : anteriores); }
                finally { _preguntando = false; }
            });
            return;
        }
        if (_preguntando) return;
        _marcadas.Clear();
        _marcadas.UnionWith(nuevas);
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
        _marcadas.Clear();
        _marcadas.UnionWith(set.Where(id => _filas.Any(f => f.Id == id)));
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
        var r = _dialogos.Preguntar("Cambios sin guardar", $"La ficha de la {_ficha!.Texto} tiene cambios sin guardar. ¿Qué hago con ellos?", null,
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
    public bool FichaSubcuenta => _ficha is { EsSubcuenta: true };
    public string TituloFicha => _ficha is null ? (_marcadas.Count > 1 ? $"{_marcadas.Count} cuentas elegidas" : "Ninguna cuenta elegida") : _ficha.Texto;
    public string TextoSinFicha => _marcadas.Count > 1
        ? $"Clic derecho para darlas de baja o eliminarlas a la vez. Saldo conjunto de las subcuentas: {Formatos.Importe(Seleccion.Where(c => c.EsSubcuenta).Sum(c => c.SaldoActual))}."
        : "Elige una cuenta para ver y cambiar su ficha.";
    public string TipoFicha => _ficha is null ? "" : (_ficha.EsSubcuenta ? "Subcuenta" : "Agrupación · no recibe apuntes") + (_ficha.EsSubcuenta && _ficha.DeBaja ? " · De baja" : "");
    public string CodigoFicha => _ficha?.Codigo ?? "";
    public string PadreFicha => _ficha is null || _arbol is null ? "" : _arbol.Padre(_ficha) is { } p ? p.Texto : "—";

    public string Nombre { get => _nombre; set { if (Fijar(ref _nombre, value ?? "")) FichaCambiada(); } }
    public string Descripcion { get => _descripcion; set { if (Fijar(ref _descripcion, value ?? "")) FichaCambiada(); } }
    public IReadOnlyList<OpcionCentroFicha> OpcionesCentro { get => _opcionesCentro; private set { _opcionesCentro = value; Avisar(); } }
    public OpcionCentroFicha CentroFicha { get => _centro; set { if (value is not null && Fijar(ref _centro, value)) FichaCambiada(); } }

    public IReadOnlyList<AvisoFichaPlan> AvisosFicha { get; private set; } = [];
    public bool HayErrorFicha => AvisosFicha.Any(a => a.Tipo == TipoNota.Error);
    public IReadOnlyList<FilaDato> Uso { get; private set; } = [];
    public IReadOnlyList<string> LaUsan => _ficha?.Usos ?? [];
    public bool HayUsos => LaUsan.Count > 0;
    public string TextoEliminacion { get; private set; } = "";
    public TipoNota TipoEliminacion { get; private set; } = TipoNota.Info;
    public string PieFicha => TieneCambios ? "Cambios sin guardar." : "Sin cambios.";

    private void CargarFicha(bool force = false)
    {
        var nueva = Unica;
        if (!force && TieneCambios && nueva?.IdIdentidadContable == _ficha?.IdIdentidadContable) return;
        _ficha = nueva;
        if (_ficha is { } c && _arbol is not null)
        {
            _nombre = c.Nombre;
            _descripcion = c.Descripcion ?? "";
            OpcionesCentro = OpcionCentroFicha.Lista(_arbol.Plan, c);
            _centro = OpcionesCentro.FirstOrDefault(o => o.Id == c.IdCentroCoste) ?? OpcionCentroFicha.Ninguno;
            var (saldo, inicial, apuntes, ultimo) = _arbol.Suma(c);
            var lista = new List<FilaDato>
            {
                new("Saldo inicial", Formatos.Numero(inicial), c.EsSubcuenta ? "Saldo con que empieza el ejercicio (apertura)" : "Suma de los saldos iniciales de las que cuelgan"),
                new("Saldo actual", Formatos.Numero(saldo), c.EsSubcuenta ? "Saldo inicial más los apuntes del ejercicio" : "Suma de los saldos de las que cuelgan"),
                new("Apuntes", Formatos.Recuento(apuntes), $"Apuntes del ejercicio {_ctx.Trabajo.Ejercicio}"),
                new("Último apunte", ultimo is { } u ? Formatos.Fecha(u) : "nunca", "Fecha del último apunte en cualquier ejercicio"),
            };
            if (!c.EsSubcuenta) lista.Add(new("Cuentas que cuelgan", Formatos.Recuento(_arbol.Hijas(c).Count), "Cuentas que cuelgan directamente de esta"));
            Uso = lista;
            var e = MantenimientoPlanCuentasAccess.EvaluarEliminacion(_arbol.Plan, c, new HashSet<string>());
            TextoEliminacion = (e.SePuede ? "Se puede eliminar. " : "No se puede eliminar. ") + e.TextoCompleto;
            TipoEliminacion = e.SePuede ? TipoNota.Info : TipoNota.Aviso;
        }
        else { Uso = []; TextoEliminacion = ""; }
        GuardadoFallido = false;
        Avisar(nameof(HayFicha), nameof(SinFicha), nameof(FichaSubcuenta), nameof(TituloFicha), nameof(TextoSinFicha), nameof(TipoFicha), nameof(CodigoFicha), nameof(PadreFicha),
            nameof(Nombre), nameof(Descripcion), nameof(CentroFicha), nameof(Uso), nameof(LaUsan), nameof(HayUsos), nameof(TextoEliminacion), nameof(TipoEliminacion), nameof(AyudaCambiarCodigo));
        FichaCambiada();
    }

    private void FichaCambiada()
    {
        AvisosFicha = CalcularAvisos();
        Avisar(nameof(AvisosFicha), nameof(HayErrorFicha), nameof(TieneCambios), nameof(PieFicha), nameof(Ayuda));
        CommandManager.InvalidateRequerySuggested();
    }

    private IReadOnlyList<AvisoFichaPlan> CalcularAvisos()
    {
        if (_ficha is null) return [];
        var r = new List<AvisoFichaPlan>();
        if (_nombre.Trim().Length == 0) r.Add(new(TipoNota.Error, "El nombre no puede quedar vacío: es lo que se ve en el Mayor, el Diario y los buscadores."));
        else if (_nombre.Trim().Length > ReglasCuenta.LongitudMaximaNombre) r.Add(new(TipoNota.Error, $"El nombre tiene como mucho {ReglasCuenta.LongitudMaximaNombre} caracteres."));
        if (TieneCambios && _arbol is not null)
            r.Add(new(TipoNota.Info, $"Al guardar, el cambio se aplica a {_arbol.Plan.AlcanceTexto}. Los anteriores conservan lo que tenían."));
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
            var r = await _ctx.Servicio.ModificarAsync(_ctx.Trabajo, c.IdIdentidadContable, new DatosCuentaPlan(_nombre.Trim(), _descripcion, c.EsSubcuenta ? _centro.Id : null));
            if (!r.EsCorrecto)
            {
                GuardadoFallido = true;
                _dialogos.MostrarErrores("No he podido guardar la cuenta", [r.Error!]);
                return false;
            }
            _ctx.Avisar($"Guardada la {c.Codigo} en {_arbol?.Plan.AlcanceTexto ?? _ctx.Trabajo.Ejercicio.ToString(CultureInfo.InvariantCulture)}.");
        }
        catch (Exception ex)
        {
            GuardadoFallido = true;
            _dialogos.MostrarErrores("No he podido guardar la cuenta", [FallosLectura.Grabar(ex, "PlanCuentas.Guardar", "No he podido guardar la cuenta: no se ha cambiado nada.", "Vuelve a guardarla en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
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
    private async Task NuevaAsync(string codigo)
    {
        if (_arbol is null) return;
        if (TieneCambios && !PreguntarCambios("Nueva cuenta")) return;
        var vm = new NuevaCuentaVM(_ctx, _arbol.Plan, codigo);
        if (!_dialogos.Nueva(vm) || vm.Creada is not { } creada) return;
        _ctx.Avisar($"Dada de alta la {creada.Codigo} en {_ctx.Trabajo.Ejercicio}.");
        await RecargarYSeleccionar([creada.IdIdentidadContable]);
    }

    private void AbrirMayor()
    {
        var subs = Seleccion.Where(c => c.EsSubcuenta).Select(c => c.Codigo).ToList();
        if (subs.Count > 0) _ctx.AbrirMayor?.Invoke(subs);
    }

    private async Task CambiarCodigoAsync()
    {
        if (_arbol is null || Unica is not { EsSubcuenta: true } c) return;
        if (TieneCambios && !PreguntarCambios("Cambiar código")) return;
        await CambiarCodigoAsync(new CambioCodigoVM(_ctx, _arbol.Plan, c));
    }

    /// <summary>
    /// «Fusionar…» con dos subcuentas (2026-12-03 07:48, 1a): el diálogo de la fusión con las dos; por defecto se queda la que tiene más apuntes en el
    /// ejercicio de trabajo (a igualdad, la de código más bajo) y se puede cambiar cuál se queda.
    /// </summary>
    private async Task FusionarAsync()
    {
        if (_arbol is null || !VerFusionar) return;
        if (TieneCambios && !PreguntarCambios("Fusionar")) return;
        var (seVa, seQueda) = QueSeQueda(Seleccion[0], Seleccion[1]);
        var vm = new CambioCodigoVM(_ctx, _arbol.Plan, seVa, seQueda);
        await vm.ProponerAsync();
        await CambiarCodigoAsync(vm);
    }

    /// <summary>Se queda la de más apuntes en el ejercicio de trabajo; a igualdad, la de código más bajo.</summary>
    public static (CuentaDelPlan SeVa, CuentaDelPlan SeQueda) QueSeQueda(CuentaDelPlan a, CuentaDelPlan b) =>
        a.Apuntes > b.Apuntes || (a.Apuntes == b.Apuntes && string.CompareOrdinal(a.Codigo, b.Codigo) < 0) ? (b, a) : (a, b);

    private async Task CambiarCodigoAsync(CambioCodigoVM vm)
    {
        if (!_dialogos.CambiarCodigo(vm) || vm.Resultado is not { } r) return;
        var nuevo = vm.Propuesta?.CodigoNuevo;
        if (r.Completo) _ctx.Avisar(r.Textos.Count > 0 ? r.Textos[0] : "Hecho.");
        else _dialogos.Error("El cambio de código no se ha completado", "Se ha hecho una parte. Esto es lo que ha pasado:", r.Textos);
        if (r.Completo && r.Textos.Count > 1)
            _dialogos.Preguntar(vm.EsFusion ? "Fusión hecha" : "Código cambiado", r.Textos[0], r.Textos.Skip(1).ToList(),
                new OpcionMensaje("Entendido", "Cierra este aviso", Principal: true, Cancelar: true));
        _ficha = null;
        await CargarAsync();
        if (nuevo is not null && _arbol?.Plan.PorCodigo(nuevo) is { } despues) await RecargarYSeleccionar([despues.IdIdentidadContable], recargar: false);
    }

    private async Task BajaAsync(IReadOnlyList<int> ids)
    {
        if (_arbol is null || ids.Count == 0) return;
        if (TieneCambios && !PreguntarCambios("Dar de baja")) return;
        var evaluacion = _ctx.Servicio.EvaluarBaja(_arbol.Plan, ids);
        var vm = new EvaluacionCuentasVM(_ctx, _arbol.Plan, eliminar: false, evaluacion, async posibles =>
        {
            var r = await _ctx.Servicio.DarDeBajaAsync(_ctx.Trabajo, posibles);
            return r.EsCorrecto ? Resultado.Correcto() : Resultado.Fallo(r.Errores);
        });
        if (!_dialogos.Evaluacion(vm)) return;
        var n = evaluacion.Count(e => e.SePuede);
        _ctx.Avisar($"{Formatos.Plural(n, "subcuenta dada", "subcuentas dadas")} de baja en {_arbol.Plan.AlcanceTexto}." + (_filtroEstado == "Activas" ? " Las ves con el filtro «De baja» o «Todas»." : ""));
        _ficha = null;
        await CargarAsync();
    }

    private async Task ReactivarAsync()
    {
        if (TieneCambios && !PreguntarCambios("Reactivar")) return;
        var ids = Seleccion.Where(c => c.EsSubcuenta && c.DeBaja).Select(c => c.IdIdentidadContable).ToList();
        try
        {
            var r = await _ctx.Servicio.ReactivarAsync(_ctx.Trabajo, ids);
            if (!r.EsCorrecto) { _dialogos.MostrarErrores("No he podido reactivar", [r.Error!]); return; }
            _ctx.Avisar($"{Formatos.Plural(r.Valor, "subcuenta reactivada", "subcuentas reactivadas")} en {_arbol?.Plan.AlcanceTexto}.");
        }
        catch (Exception ex) { _dialogos.MostrarErrores("No he podido reactivar", [FallosLectura.Grabar(ex, "PlanCuentas.Reactivar", "No he podido reactivar la cuenta.", "Vuelve a intentarlo en un momento. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]); return; }
        await RecargarYSeleccionar(ids);
    }

    private async Task EliminarAsync()
    {
        if (_arbol is null || _marcadas.Count == 0) return;
        if (TieneCambios && !PreguntarCambios("Eliminar")) return;
        var ids = _marcadas.ToList();
        var evaluacion = _ctx.Servicio.EvaluarEliminacion(_arbol.Plan, ids);
        IReadOnlyList<EvaluacionCuenta> hecho = [];
        var vm = new EvaluacionCuentasVM(_ctx, _arbol.Plan, eliminar: true, evaluacion, async _ =>
        {
            hecho = await _ctx.Servicio.EliminarAsync(_ctx.Trabajo, ids);
            return Resultado.Correcto();
        });
        var aceptado = _dialogos.Evaluacion(vm);
        if (vm.BajaPedida) { await BajaAsync(vm.Sugeridas); return; }
        if (!aceptado) return;
        var borradas = hecho.Where(e => e.SePuede).ToList();
        var fallidas = hecho.Where(e => !e.SePuede && evaluacion.Any(x => x.SePuede && x.IdIdentidadContable == e.IdIdentidadContable)).ToList();
        _ctx.Avisar((borradas.Count == 1 ? $"Eliminada la {borradas[0].Codigo}" : $"Eliminadas {borradas.Count} cuentas")
                    + (hecho.Count > borradas.Count ? $"; {Formatos.Plural(hecho.Count - borradas.Count, "se conserva", "se conservan")}." : "."));
        if (fallidas.Count > 0)
            _dialogos.Error("Algunas cuentas no se han eliminado", "Al borrarlas, la base de datos ha encontrado algo que las usa:",
                fallidas.Select(f => $"{f.Codigo} · {f.Nombre}: {f.TextoCompleto}").ToList());
        _ficha = null;
        _marcadas.Clear();
        await CargarAsync();
    }

    private async Task RecargarYSeleccionar(IReadOnlyList<int> ids, bool recargar = true)
    {
        _ficha = null;
        _marcadas.Clear();
        _marcadas.UnionWith(ids);
        if (recargar) await CargarAsync();
        if (_arbol is null) return;
        // Se despliega el camino hasta ellas; si un filtro las esconde, se quitan los filtros.
        foreach (var id in ids)
            for (var p = _arbol.Cuenta(id) is { } c ? _arbol.Padre(c) : null; p is not null; p = _arbol.Padre(p)) _plegadas.Remove(p.IdIdentidadContable);
        Reconstruir();
        if (ids.Any(id => _filas.All(f => f.Id != id)))
        {
            _busqueda = ""; _soloConSaldo = false; _sePuedenEliminar = false; _filtroEstado = "Todas";
            Avisar(nameof(Busqueda), nameof(SoloConSaldo), nameof(SePuedenEliminar), nameof(FiltroEstado));
            Reconstruir();
        }
        Seleccionar(ids);
    }
}

/// <summary>Un aviso de la ficha antes de guardar: error (no deja guardar), aviso o información.</summary>
public sealed record AvisoFichaPlan(TipoNota Tipo, string Texto);
