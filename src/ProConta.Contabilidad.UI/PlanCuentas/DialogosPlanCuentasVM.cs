using System.Windows.Input;
using ProConta.Contabilidad.Cuentas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.PlanCuentas;

/// <summary>Base de los diálogos: aceptar graba con el servicio y, si falla, enseña el error (por qué y qué hacer) sin cerrar.</summary>
public abstract class DialogoPlanVM : ModeloVista
{
    private bool _ocupado;
    private string _error = "";

    protected DialogoPlanVM(ContextoPlanCuentas ctx, PlanDeCuentas plan)
    {
        Ctx = ctx;
        Plan = plan;
        AceptarCommand = new ComandoDelegado(() => _ = AceptarAsync(), () => !_ocupado && PuedeAceptar);
    }

    protected ContextoPlanCuentas Ctx { get; }
    public PlanDeCuentas Plan { get; }
    public ICommand AceptarCommand { get; }

    /// <summary>Se ha grabado: el diálogo se cierra aceptando.</summary>
    public event EventHandler? Aceptado;

    public bool Ocupado { get => _ocupado; protected set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }
    public string Error { get => _error; protected set { if (Fijar(ref _error, value)) Avisar(nameof(HayError)); } }
    public bool HayError => _error.Length > 0;

    public abstract bool PuedeAceptar { get; }

    protected abstract Task<Resultado> GrabarAsync();

    public async Task<bool> AceptarAsync()
    {
        if (!PuedeAceptar || Ocupado) return false;
        Ocupado = true;
        try
        {
            var r = await GrabarAsync();
            if (!r.EsCorrecto) { Error = r.Error!.TextoOperador(); return false; }
            Error = "";
            Aceptado?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            Error = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido grabar.", FallosLectura.CausaBd, "Vuelve a pulsar Aceptar en un momento; si se repite, cierra el diálogo y pulsa Actualizar (F5).");
            return false;
        }
        finally { Ocupado = false; }
    }

    protected void Recalcular() => CommandManager.InvalidateRequerySuggested();
}

/// <summary>Una opción del desplegable de centro de coste: la que no tiene centro lleva Id null.</summary>
public sealed record OpcionCentroFicha(int? Id, string Texto)
{
    public static readonly OpcionCentroFicha Ninguno = new(null, "Sin centro de coste");

    public static IReadOnlyList<OpcionCentroFicha> Lista(PlanDeCuentas plan, CuentaDelPlan? actual = null)
    {
        var lista = new List<OpcionCentroFicha> { Ninguno };
        lista.AddRange(plan.Centros.Select(c => new OpcionCentroFicha(c.Id, c.Texto)));
        // El centro que ya tiene, aunque esté de baja o no sea imputable, se sigue viendo.
        if (actual?.IdCentroCoste is int id && lista.All(o => o.Id != id)) lista.Add(new OpcionCentroFicha(id, actual.CentroCoste ?? $"Centro {id}"));
        return lista;
    }

    public override string ToString() => Texto;
}

/// <summary>
/// «Nueva cuenta…» y «Nueva subcuenta aquí…» (maqueta v4): el tipo lo decide el código (de 3 a 6 cifras, agrupación; de 7 o más, subcuenta), nombre,
/// descripción y, en las subcuentas, centro de coste por defecto. Se da de alta en el ejercicio de trabajo.
/// </summary>
public sealed class NuevaCuentaVM : DialogoPlanVM
{
    private string _codigo;
    private string _nombre = "";
    private string _descripcion = "";
    private OpcionCentroFicha _centro = OpcionCentroFicha.Ninguno;

    public NuevaCuentaVM(ContextoPlanCuentas ctx, PlanDeCuentas plan, string codigo = "") : base(ctx, plan)
    {
        _codigo = codigo;
        Centros = OpcionCentroFicha.Lista(plan);
    }

    public string Explicacion => $"Se da de alta en el ejercicio {Plan.Trabajo.Ejercicio}; los ejercicios que se creen después la heredan. El tipo lo decide el código: " +
                                 "de 3 a 6 cifras es de agrupación; de 7 o más, subcuenta.";
    public string Codigo { get => _codigo; set { if (Fijar(ref _codigo, new string((value ?? "").Where(char.IsAsciiDigit).ToArray()))) Cambio(); } }
    public string Nombre { get => _nombre; set { if (Fijar(ref _nombre, value ?? "")) Cambio(); } }
    public string Descripcion { get => _descripcion; set => Fijar(ref _descripcion, value ?? ""); }
    public IReadOnlyList<OpcionCentroFicha> Centros { get; }
    public OpcionCentroFicha Centro { get => _centro; set => Fijar(ref _centro, value ?? OpcionCentroFicha.Ninguno); }
    public bool EsSubcuenta => BuscadorCuentas.EsSubcuenta(_codigo);
    public CuentaDelPlan? Creada { get; private set; }

    /// <summary>Lo que dice el código: tipo y de qué cuenta cuelga, o por qué no vale (en <see cref="ErrorCodigo"/>).</summary>
    public string InfoCodigo => ErrorCodigo.Length > 0 ? "" : _codigo.Length == 0 ? "Escribe el código."
        : $"{(EsSubcuenta ? "Subcuenta" : "Agrupación (no recibe apuntes)")} · cuelga de {(Plan.Padre(_codigo) is { } p ? p.Texto : "ninguna")}";

    public string ErrorCodigo
    {
        get
        {
            var c = _codigo;
            if (c.Length == 0) return "";
            if (c.Length < 3) return "Los códigos de 1 y 2 cifras son los grupos y subgrupos del plan general. Escribe al menos 3 cifras.";
            if (Plan.PorCodigo(c) is { } ya) return $"Ya existe: {ya.Texto}. Búscala en el árbol o elige otro código.";
            if (EsSubcuenta && Plan.Padre(c) is not { Codigo.Length: >= 3 }) return $"No hay ninguna cuenta de 3 a 6 cifras de la que cuelgue. Da de alta antes la {c[..3]}.";
            return "";
        }
    }

    public bool HayErrorCodigo => ErrorCodigo.Length > 0;
    public override bool PuedeAceptar => _codigo.Length > 0 && !HayErrorCodigo && _nombre.Trim().Length > 0;
    public string AyudaAceptar => _codigo.Length == 0 ? "Falta el código" : HayErrorCodigo ? "Corrige el código" : _nombre.Trim().Length == 0 ? "Falta el nombre"
        : $"Da de alta la {_codigo} en {Plan.Trabajo.Ejercicio}";

    private void Cambio()
    {
        Avisar(nameof(EsSubcuenta), nameof(InfoCodigo), nameof(ErrorCodigo), nameof(HayErrorCodigo), nameof(AyudaAceptar));
        Recalcular();
    }

    protected override async Task<Resultado> GrabarAsync()
    {
        var r = await Ctx.Servicio.AltaAsync(Ctx.Trabajo, _codigo, new DatosCuentaPlan(_nombre.Trim(), _descripcion, EsSubcuenta ? _centro.Id : null));
        if (!r.EsCorrecto) return Resultado.Fallo(r.Errores);
        Creada = r.Valor;
        return Resultado.Correcto();
    }

    /// <summary>Siguiente subcuenta libre de una cuenta de agrupación (la más alta de las que cuelgan + 1, o la primera de 7 cifras).</summary>
    public static string SiguienteSubcuenta(PlanDeCuentas plan, string agrupacion)
    {
        var hijas = plan.Cuentas.Where(c => c.EsSubcuenta && c.Codigo.StartsWith(agrupacion, StringComparison.Ordinal) && plan.Padre(c.Codigo)?.Codigo == agrupacion)
            .Select(c => long.TryParse(c.Codigo, out var n) ? n : 0).Where(n => n > 0).ToList();
        var siguiente = hijas.Count > 0 ? hijas.Max() + 1 : long.Parse(agrupacion.PadRight(BuscadorCuentas.LongitudSubcuenta - 1, '0') + "1", System.Globalization.CultureInfo.InvariantCulture);
        while (plan.PorCodigo(siguiente.ToString(System.Globalization.CultureInfo.InvariantCulture)) is not null) siguiente++;
        return siguiente.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>Una fila de la comparación de la fusión: dato, la que se va y la que se queda.</summary>
public sealed record FilaComparacion(string Dato, string SeVa, string SeQueda, bool Total = false);

/// <summary>
/// «Cambiar código…» (maqueta v4, 2026-12-02 19:56 y 19:58): el código nuevo; si ya existe, las dos subcuentas lado a lado para fusionarlas y qué descripción
/// se conserva. La propuesta (qué cambia, bloqueos de trimestre cerrado) la calcula el servicio con los datos de la BD.
/// </summary>
public sealed class CambioCodigoVM : DialogoPlanVM
{
    private string _codigo;
    private PropuestaCambioCodigo? _propuesta;
    private string _aviso = "";
    private bool _deLaQueSeVa;
    private int _version;

    public CambioCodigoVM(ContextoPlanCuentas ctx, PlanDeCuentas plan, CuentaDelPlan origen) : base(ctx, plan)
    {
        _origen = origen;
        _codigo = origen.Codigo;
        IntercambiarCommand = new ComandoDelegado(() => _ = IntercambiarAsync(), () => ModoFusion && !Ocupado && _propuesta?.Destino is not null);
    }

    /// <summary>«Fusionar…» con dos subcuentas seleccionadas (2026-12-03 07:38): sin escribir el código; se elige cuál se queda.</summary>
    public CambioCodigoVM(ContextoPlanCuentas ctx, PlanDeCuentas plan, CuentaDelPlan seVa, CuentaDelPlan seQueda) : this(ctx, plan, seVa)
    {
        ModoFusion = true;
        _codigo = seQueda.Codigo;
    }

    private CuentaDelPlan _origen;
    public CuentaDelPlan Origen { get => _origen; private set { _origen = value; Avisar(nameof(Origen), nameof(Titulo), nameof(Explicacion), nameof(TextoDatosVa)); } }
    /// <summary>Abierto con «Fusionar…»: no se escribe el código, se elige cuál de las dos se queda.</summary>
    public bool ModoFusion { get; }
    public bool ConCodigo => !ModoFusion;
    public ICommand IntercambiarCommand { get; }
    public string TextoIntercambiar => _propuesta?.Destino is { } q ? $"Que se quede la {Origen.Codigo} (se va la {q.Codigo})" : "";
    public string Titulo => ModoFusion && _propuesta?.Destino is { } q ? $"Fusionar la {Origen.Codigo} y la {q.Codigo}"
        : ModoFusion ? "Fusionar dos subcuentas" : $"Cambiar el código o fusionar la {Origen.Texto}";
    public string Explicacion => ModoFusion
        ? $"Todo lo de la que se va pasa a la que se queda, en {Plan.AlcanceTexto} que estén abiertos, y la que se va se borra de ellos. Los ejercicios cerrados y " +
          "los anteriores no se tocan. Por defecto se queda la que tiene más apuntes; puedes cambiarlo."
        : Origen.UltimoApunte is null
        ? "No ha tenido nunca apuntes: el código cambia en todos los ejercicios y el antiguo queda libre."
        : $"El código cambia en {Plan.AlcanceTexto} que estén abiertos, con todo lo que la lleva. Los ejercicios cerrados y los anteriores conservan el código antiguo, " +
          "que queda reservado para esta misma cuenta.";
    public string Codigo { get => _codigo; set { if (Fijar(ref _codigo, new string((value ?? "").Where(char.IsAsciiDigit).ToArray()))) _ = ProponerAsync(); } }
    public PropuestaCambioCodigo? Propuesta { get => _propuesta; private set { _propuesta = value; Avisar(nameof(Propuesta), nameof(EsFusion), nameof(HayResumen), nameof(Resumen),
        nameof(Comparacion), nameof(TextoBloqueo), nameof(HayBloqueo), nameof(TextoAceptar), nameof(TextoDatosVa), nameof(TextoDatosQueda), nameof(TextoQueda),
        nameof(Titulo), nameof(TextoIntercambiar)); Recalcular(); } }
    /// <summary>Por qué aún no se puede (código no válido, agrupación…): lo dice el servicio con su «qué hacer».</summary>
    public string Aviso { get => _aviso; private set { if (Fijar(ref _aviso, value)) Avisar(nameof(HayAviso)); } }
    public bool HayAviso => _aviso.Length > 0;
    public bool EsFusion => _propuesta?.Tipo == TipoCambioCodigo.Fusion;
    public bool HayBloqueo => _propuesta?.Bloqueo is not null;
    public string TextoBloqueo => _propuesta?.Bloqueo ?? "";
    public string TextoAceptar => EsFusion ? "Fusionar" : "Cambiar código";
    /// <summary>«Datos que se conservan» (2026-12-03 07:38 y 07:48): nombre, descripción y centro de coste de la elegida, juntos.</summary>
    public bool DatosDeLaQueSeVa { get => _deLaQueSeVa; set { if (Fijar(ref _deLaQueSeVa, value)) Avisar(nameof(DatosDeLaQueSeQueda), nameof(TextoQueda)); } }
    public bool DatosDeLaQueSeQueda { get => !_deLaQueSeVa; set => DatosDeLaQueSeVa = !value; }
    public string TextoDatosVa => Datos(Origen);
    public string TextoDatosQueda => _propuesta?.Destino is { } q ? Datos(q) : "";
    private static string Datos(CuentaDelPlan c) =>
        $"Los de la {c.Codigo}: «{c.Nombre}»{(c.Descripcion is { } d ? $", «{d}»" : ", sin descripción")}{(c.CentroCoste is { } cc ? $", {cc}" : "")}";
    public string TextoQueda => _propuesta?.Destino is not { } q ? "" :
        $"La {q.Codigo} se queda con el nombre, la descripción y el centro de coste elegidos; si la elegida no tiene centro de coste, toma el de la otra" +
        (MantenimientoPlanCuentasAccess.DatosQueSeConservan(Origen, q, _deLaQueSeVa).IdCentroCoste is null ? " (ninguna tiene)" : "") +
        $". Los terceros, activos, parámetros, plantillas y movimientos N43 que usaban la {Origen.Codigo} pasan a usar la {q.Codigo}.";
    public ResultadoCambioCodigo? Resultado { get; private set; }

    public bool HayResumen => _propuesta is not null && !HayBloqueo;
    public IReadOnlyList<FilaComparacion> Resumen => _propuesta is not { } p ? [] :
    [
        new("Tipo", p.Tipo switch
        {
            TipoCambioCodigo.SinApuntes => "Sin apuntes: cambia en todos los ejercicios y el código antiguo queda libre",
            TipoCambioCodigo.ConApuntes => $"Con apuntes: cambia en {Ejercicios(p)}",
            _ => $"Fusión en la {p.CodigoNuevo}: en {Ejercicios(p)}",
        }, ""),
        new("Apuntes", Formatos.Recuento(p.Apuntes), ""),
        new("Líneas de facturas de venta", Formatos.Recuento(p.LineasFactura), ""),
        new("Facturas de compra", Formatos.Recuento(p.FacturasCompra), ""),
        new(p.Tipo == TipoCambioCodigo.Fusion ? "Movimientos N43 imputados" : "Movimientos N43 y palabras clave",
            p.Tipo == TipoCambioCodigo.Fusion ? Formatos.Recuento(p.ImputacionesN43) : "la siguen solos", ""),
        new("Terceros, activos y parámetros que la usan", Formatos.Recuento(p.Origen.Usos.Count), ""),
        .. p.Padre is { } padre ? [new FilaComparacion("Cuelga de", padre, "")] : Array.Empty<FilaComparacion>(),
        .. p.EjerciciosCerrados.Count > 0 ? [new FilaComparacion("Ejercicios cerrados (no cambian)", string.Join(", ", p.EjerciciosCerrados), "")] : Array.Empty<FilaComparacion>(),
    ];

    public IReadOnlyList<FilaComparacion> Comparacion => _propuesta is not { Destino: { } q } ? [] :
    [
        new("Nombre", Origen.Nombre, q.Nombre),
        new("Descripción", Origen.Descripcion ?? "", q.Descripcion ?? ""),
        new("Centro de coste", Origen.CentroCoste ?? "", q.CentroCoste ?? ""),
        new("Saldo actual", Formatos.Numero(Origen.SaldoActual), Formatos.Numero(q.SaldoActual)),
        new($"Apuntes {Plan.Trabajo.Ejercicio}", Formatos.Recuento(Origen.Apuntes), Formatos.Recuento(q.Apuntes)),
        new("Último apunte", Fecha(Origen.UltimoApunte), Fecha(q.UltimoApunte)),
        new("La usan", Origen.Usos.Count == 0 ? "—" : string.Join("; ", Origen.Usos), q.Usos.Count == 0 ? "—" : string.Join("; ", q.Usos)),
        new("Después", "", $"saldo {Formatos.Numero(Origen.SaldoActual + q.SaldoActual)} · {Formatos.Recuento(Origen.Apuntes + q.Apuntes)} apuntes", Total: true),
    ];

    private static string Fecha(DateTime? f) => f is { } d ? Formatos.Fecha(d) : "nunca";
    private static string Ejercicios(PropuestaCambioCodigo p) => p.Ejercicios.Count == 0 ? "ningún ejercicio abierto" : string.Join(", ", p.Ejercicios);

    public override bool PuedeAceptar => _propuesta is { SePuede: true } p && p.CodigoNuevo == _codigo;

    /// <summary>«Fusionar…»: cambia cuál se queda y vuelve a pedir la propuesta.</summary>
    public async Task IntercambiarAsync()
    {
        if (_propuesta?.Destino is not { } q) return;
        var va = Origen;
        Origen = q;
        _codigo = va.Codigo;
        Avisar(nameof(Codigo));
        await ProponerAsync();
    }

    /// <summary>Pide al servicio la propuesta para el código escrito (la última que se escribe es la que vale).</summary>
    public async Task ProponerAsync()
    {
        var version = ++_version;
        Error = "";
        if (_codigo == Origen.Codigo || _codigo.Length == 0) { Propuesta = null; Aviso = ""; return; }
        if (!BuscadorCuentas.EsSubcuenta(_codigo)) { Propuesta = null; Aviso = $"Una subcuenta tiene {BuscadorCuentas.LongitudSubcuenta} cifras o más."; return; }
        try
        {
            var r = await Ctx.Servicio.ProponerCambioCodigoAsync(Ctx.Trabajo, Origen.IdIdentidadContable, _codigo);
            if (version != _version) return;
            if (!r.EsCorrecto) { Propuesta = null; Aviso = r.Error!.TextoOperador(); return; }
            Aviso = "";
            Propuesta = r.Valor;
        }
        catch (Exception ex)
        {
            if (version != _version) return;
            Propuesta = null;
            Aviso = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido calcular qué cambia.", FallosLectura.CausaBd, "Vuelve a escribir el código, o cierra y pulsa Actualizar (F5).");
        }
    }

    protected override async Task<Resultado> GrabarAsync()
    {
        var r = await Ctx.Servicio.CambiarCodigoAsync(Ctx.Trabajo, _propuesta!, _deLaQueSeVa, Ctx.Actor);
        Resultado = r;
        // Si no se ha hecho nada, el diálogo sigue abierto con el motivo; si se ha hecho en parte, se cierra y la pantalla lo cuenta.
        return !r.AlgoHecho
            ? ProConta.Nucleo.Resultados.Resultado.Fallo(new Error("Cuentas.CambioNoHecho", string.Join(" ", r.Textos), null, null, "Corrige lo que se indica y vuelve a pulsar Aceptar, o cierra el diálogo: no se ha cambiado nada."))
            : ProConta.Nucleo.Resultados.Resultado.Correcto();
    }
}

/// <summary>Una fila del resultado de evaluar la baja o la eliminación.</summary>
public sealed record FilaEvaluacion(string Codigo, string Nombre, bool SePuede, string Texto)
{
    public string Resultado => SePuede ? "Sí" : "No";
}

/// <summary>
/// «Dar de baja…» y «Eliminar…» (maqueta v4): cada cuenta elegida con si se puede y por qué (con su arreglo); se hacen las que se pueden. En «Eliminar», las que
/// tienen apuntes recientes y saldo cero se pueden dar de baja desde el mismo diálogo.
/// </summary>
public sealed class EvaluacionCuentasVM : DialogoPlanVM
{
    private readonly Func<IReadOnlyList<int>, Task<Resultado>> _hacer;

    public EvaluacionCuentasVM(ContextoPlanCuentas ctx, PlanDeCuentas plan, bool eliminar, IReadOnlyList<EvaluacionCuenta> evaluacion,
        Func<IReadOnlyList<int>, Task<Resultado>> hacer) : base(ctx, plan)
    {
        Eliminar = eliminar;
        Evaluacion = evaluacion;
        _hacer = hacer;
        Filas = evaluacion.Select(e => new FilaEvaluacion(e.Codigo, e.Nombre, e.SePuede, e.SePuede ? (eliminar ? "Se borra · " : "Se da de baja · ") + e.Texto : e.TextoCompleto)).ToList();
        DarDeBajaCommand = new ComandoDelegado(() => { BajaPedida = true; Cerrar?.Invoke(this, EventArgs.Empty); }, () => !Ocupado && Sugeridas.Count > 0);
    }

    public bool Eliminar { get; }
    public IReadOnlyList<EvaluacionCuenta> Evaluacion { get; }
    public IReadOnlyList<FilaEvaluacion> Filas { get; }
    public ICommand DarDeBajaCommand { get; }

    /// <summary>Pide cerrar el diálogo sin aceptar (para «Dar de baja esas»).</summary>
    public event EventHandler? Cerrar;

    public bool BajaPedida { get; private set; }
    public IReadOnlyList<int> Sugeridas => Evaluacion.Where(e => e.SugerirBaja).Select(e => e.IdIdentidadContable).ToList();
    public bool HaySugeridas => Sugeridas.Count > 0;
    public string TextoSugeridas => Sugeridas.Count == 1 ? "Una de ellas tiene apuntes recientes y saldo cero: puedes darla de baja." : $"{Sugeridas.Count} tienen apuntes recientes y saldo cero: puedes darlas de baja.";
    public string TextoBotonBaja => Sugeridas.Count == 1 ? "Dar de baja esa" : $"Dar de baja esas {Sugeridas.Count}";

    private int Posibles => Evaluacion.Count(e => e.SePuede);
    public string Titulo => (Eliminar ? "Eliminar " : "Dar de baja ") + (Evaluacion.Count == 1 ? $"la {Evaluacion[0].Codigo}" : $"{Evaluacion.Count} cuentas");
    public string Explicacion => Eliminar
        ? $"Solo se elimina una subcuenta sin apuntes ni saldo inicial desde el {Formatos.Fecha(Plan.LimiteEliminar)} ({MantenimientoPlanCuentasAccess.AniosSinMovimientos} años) y que no usa " +
          $"ningún tercero, activo ni parámetro. Se borra de {Plan.AlcanceTexto}; los anteriores no se tocan."
        : $"Una subcuenta de baja deja de salir en los buscadores y no admite apuntes nuevos en {Plan.AlcanceTexto}. Conserva sus apuntes y se puede reactivar.";
    public bool HayPosibles => Posibles > 0;
    public string Irreversible => Eliminar && Posibles > 0 ? "No se puede deshacer." : "";
    public string TextoAceptar => Posibles == Evaluacion.Count ? (Eliminar ? "Eliminar" : "Dar de baja")
        : Posibles == 1 ? (Eliminar ? "Eliminar la que se puede" : "Dar de baja la que se puede")
        : $"{(Eliminar ? "Eliminar" : "Dar de baja")} las {Posibles} que se pueden";
    public override bool PuedeAceptar => Posibles > 0;

    protected override Task<Resultado> GrabarAsync() => _hacer(Evaluacion.Where(e => e.SePuede).Select(e => e.IdIdentidadContable).ToList());
}
