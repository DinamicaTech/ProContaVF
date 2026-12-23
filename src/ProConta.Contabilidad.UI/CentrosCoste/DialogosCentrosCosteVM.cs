using System.Windows.Input;
using ProConta.Contabilidad.CentrosCoste;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>Base de los diálogos: aceptar graba con el servicio y, si falla, enseña el error (por qué y qué hacer) sin cerrar.</summary>
public abstract class DialogoCentrosVM : ModeloVista
{
    private bool _ocupado;
    private string _error = "";

    protected DialogoCentrosVM(ContextoCentrosCoste ctx, ArbolVista arbol)
    {
        Ctx = ctx;
        Arbol = arbol;
        AceptarCommand = new ComandoDelegado(() => _ = AceptarAsync(), () => !_ocupado && PuedeAceptar);
    }

    protected ContextoCentrosCoste Ctx { get; }
    public ArbolVista Arbol { get; }
    public ICommand AceptarCommand { get; }

    /// <summary>Se ha grabado: el diálogo se cierra aceptando.</summary>
    public event EventHandler? Aceptado;

    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }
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
            Error = Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido grabar: no se ha cambiado nada.", FallosLectura.CausaBd, "Vuelve a pulsar Aceptar en un momento; si se repite, cierra y pulsa Actualizar (F5).");
            return false;
        }
        finally { Ocupado = false; }
    }
}

/// <summary>
/// «Nuevo centro…» y «Nuevo centro hijo…» (maqueta v2): padre (o raíz), código propuesto (el siguiente libre con el prefijo del padre), nombre,
/// actividad de IVA (por defecto la hereda) e imputable. Avisa al momento si el código ya lo tiene otro centro.
/// </summary>
public sealed class NuevoCentroVM : DialogoCentrosVM
{
    private OpcionPadre _padre;
    private string _codigo = "";
    private string _nombre = "";
    private string _descripcion = "";
    private OpcionActividad? _actividad;
    private bool _imputable = true;
    private IReadOnlyList<OpcionActividad> _actividades = [];

    public NuevoCentroVM(ContextoCentrosCoste ctx, ArbolVista arbol, int? idPadre) : base(ctx, arbol)
    {
        Padres = arbol.OpcionesPadre(new HashSet<int>());
        _padre = Padres.FirstOrDefault(p => p.Id == idPadre && p.Habilitada) ?? Padres[0];
        CambiarPadre();
    }

    public IReadOnlyList<OpcionPadre> Padres { get; }
    public int? IdCreado { get; private set; }

    public OpcionPadre Padre
    {
        get => _padre;
        set
        {
            if (value is null || !value.Habilitada || !Fijar(ref _padre, value)) return;
            CambiarPadre();
        }
    }

    public string Codigo { get => _codigo; set { if (Fijar(ref _codigo, value ?? "")) Revisar(); } }
    public string Nombre { get => _nombre; set { if (Fijar(ref _nombre, value ?? "")) Revisar(); } }
    public string Descripcion { get => _descripcion; set => Fijar(ref _descripcion, value ?? ""); }
    public IReadOnlyList<OpcionActividad> OpcionesActividad { get => _actividades; private set { _actividades = value; Avisar(); } }
    public OpcionActividad? Actividad { get => _actividad; set => Fijar(ref _actividad, value); }
    public bool Imputable { get => _imputable; set => Fijar(ref _imputable, value); }

    private void CambiarPadre()
    {
        _codigo = ArbolCentrosCoste.SiguienteLibre(Arbol.Centros.Select(c => c.Codigo), Arbol.Centro(_padre.Id)?.Codigo);
        OpcionesActividad = Arbol.OpcionesActividad(_padre.Id, null);
        Actividad = OpcionesActividad[0];
        Avisar(nameof(Codigo));
        Revisar();
    }

    /// <summary>Lo que hay mal en el código o el nombre; vacío si se puede crear.</summary>
    public string Problema
    {
        get
        {
            var cod = _codigo.Trim();
            if (cod.Length == 0) return "Escribe un código.";
            if (cod.Contains('/') || cod.StartsWith('~') || cod.Length > 30) return "El código tiene de 1 a 30 caracteres, sin «/» ni «~» delante.";
            if (Arbol.Centros.FirstOrDefault(c => string.Equals(c.Codigo, cod, StringComparison.OrdinalIgnoreCase)) is { } otro)
                return $"El código {cod} ya es de {otro.Nombre}. El siguiente libre bajo este padre es {ArbolCentrosCoste.SiguienteLibre(Arbol.Centros.Select(c => c.Codigo), Arbol.Centro(_padre.Id)?.Codigo)}.";
            if (_nombre.Trim().Length == 0) return "Escribe el nombre que se verá en el Mayor, Activos y los selectores.";
            return "";
        }
    }

    public bool HayProblema => Problema.Length > 0;

    public string Resumen
    {
        get
        {
            var padre = Arbol.Centro(_padre.Id);
            return $"Se creará {(padre is null ? "" : padre.RutaJerarquica + "/")}{_codigo.Trim()}{(_nombre.Trim().Length > 0 ? " · " + _nombre.Trim() : "")}{(padre is null ? ", un centro raíz" : "")}.";
        }
    }

    private void Revisar()
    {
        Error = "";
        Avisar(nameof(Problema), nameof(HayProblema), nameof(Resumen));
        CommandManager.InvalidateRequerySuggested();
    }

    public override bool PuedeAceptar => !HayProblema;

    protected override async Task<Resultado> GrabarAsync()
    {
        var r = await Ctx.Servicio.CrearAsync(Ctx.IdSociedad, new AltaCentro(_codigo.Trim(), _nombre.Trim(), _padre.Id, _imputable, _actividad?.Id, _descripcion.Trim()));
        if (r.EsCorrecto) IdCreado = r.Valor.IdCentroCoste;
        return r;
    }
}

/// <summary>Fila de la vista previa de «Mover»: centro, ruta de ahora y de después, y su actividad de IVA (marcada si cambia).</summary>
public sealed record FilaMovimiento(string Codigo, string Nombre, string RutaAntes, string RutaDespues, string Actividad, bool CambiaActividad, bool CambiaCodigo);

/// <summary>
/// «Mover a otro padre…» (y «Cambiar…» de la ficha): el padre nuevo, «Recodificar con el prefijo del nuevo padre» (marcado) y la vista previa de toda la
/// rama con la ruta y la actividad de IVA de antes y de después, antes de grabar nada.
/// </summary>
public sealed class MoverCentrosVM : DialogoCentrosVM
{
    private readonly IReadOnlyList<int> _ids;
    private OpcionPadre? _padre;
    private bool _recodificar = true;
    private PlanMovimiento? _plan;
    private IReadOnlyList<FilaMovimiento> _filas = [];
    private string _aviso = "";

    public MoverCentrosVM(ContextoCentrosCoste ctx, ArbolVista arbol, IReadOnlyList<int> ids) : base(ctx, arbol)
    {
        _ids = ids;
        var rama = ids.SelectMany(id => arbol.Descendientes(id).Select(d => d.IdCentroCoste).Prepend(id)).ToHashSet();
        Padres = arbol.OpcionesPadre(rama);
        var primero = arbol.Centro(ids.FirstOrDefault());
        Titulo = ids.Count == 1 && primero is not null ? $"Mover {ArbolVista.Texto(primero)}" : $"Mover los {ids.Count} centros";
        Explicacion = "Elige el nuevo padre." + (ids.Any(arbol.TieneHijos) ? " Sus hijos se mueven con él." : "") +
            " Apuntes, activos y facturas guardan el centro por su número interno: nada se rompe.";
    }

    public string Titulo { get; }
    public string Explicacion { get; }
    public IReadOnlyList<OpcionPadre> Padres { get; }

    public OpcionPadre? Padre
    {
        get => _padre;
        set { if (value is { Habilitada: true } && Fijar(ref _padre, value)) Planificar(); }
    }

    public bool Recodificar { get => _recodificar; set { if (Fijar(ref _recodificar, value)) Planificar(); } }
    public IReadOnlyList<FilaMovimiento> Filas { get => _filas; private set { _filas = value; Avisar(); Avisar(nameof(HayFilas)); } }
    public bool HayFilas => _filas.Count > 0;
    public string Aviso { get => _aviso; private set { if (Fijar(ref _aviso, value)) Avisar(nameof(HayAviso)); } }
    public bool HayAviso => _aviso.Length > 0;
    public PlanMovimiento? Plan => _plan;

    private void Planificar()
    {
        Error = "";
        _plan = null;
        if (_padre is null) { Filas = []; Aviso = ""; CommandManager.InvalidateRequerySuggested(); return; }
        var r = ArbolCentrosCoste.PlanificarMovimiento(Arbol.Centros, _ids, _padre.Id, _recodificar);
        if (!r.EsCorrecto)
        {
            Filas = [];
            Aviso = "";
            Error = r.Error!.TextoOperador();
            CommandManager.InvalidateRequerySuggested();
            return;
        }
        _plan = r.Valor;
        // Actividad de después: la del centro o, si no tiene, la del primero por encima en el árbol ya movido.
        var padreDespues = Arbol.Centros.ToDictionary(c => c.IdCentroCoste, c => _plan.Movidos.Contains(c.IdCentroCoste) ? _padre.Id : c.IdCentroCostePadre);
        ActividadCentro? Despues(int id)
        {
            for (int? a = id; a is int x && Arbol.Centro(x) is { } c; a = padreDespues[x])
                if (Arbol.Actividad(c.IdActividad) is { Activa: true } act) return act;
            return null;
        }
        var filas = new List<FilaMovimiento>();
        var cambian = 0;
        foreach (var m in _plan.Centros)
        {
            var c = Arbol.Centro(m.Id)!;
            var antes = Arbol.Efectiva(c).Actividad;
            var despues = Despues(m.Id);
            var cambia = antes?.IdActividad != despues?.IdActividad;
            if (cambia) cambian++;
            filas.Add(new FilaMovimiento(m.CodigoDespues, m.Nombre, m.RutaAntes, m.RutaDespues,
                cambia ? $"{ArbolVista.TextoActividad(antes)} → {ArbolVista.TextoActividad(despues)}" : ArbolVista.TextoActividad(despues), cambia, m.CambiaCodigo));
        }
        Filas = filas;
        var activos = _plan.Movidos.Sum(id => Arbol.Centro(id)!.Uso.Activos);
        var primero = _plan.Centros.FirstOrDefault(c => c.Id == _plan.Movidos[0]);
        Aviso = (cambian > 0 ? $"Cambia la actividad de IVA de {Formatos.Plural(cambian, "centro", "centros")}: solo afecta a lo que se grabe desde ahora; lo contabilizado no se recalcula. " : "")
            + (activos > 0 && primero is not null ? $"En Activos y en el Mayor se verá {primero.CodigoDespues} · {primero.Nombre}." : "");
        CommandManager.InvalidateRequerySuggested();
    }

    public override bool PuedeAceptar => _plan is not null;

    protected override async Task<Resultado> GrabarAsync() => await Ctx.Servicio.MoverAsync(Ctx.IdSociedad, _ids, _padre?.Id, _recodificar);
}

/// <summary>
/// «Dar de baja…»: los centros con todos sus hijos. No se deja si un activo en uso lleva alguno (ofrece ver sus activos); si alguno es el centro por defecto
/// de subcuentas, conceptos, proveedores o textos clave de compras, se elige por cuál se sustituye o «Dejarlo vacío».
/// </summary>
public sealed class BajaCentrosVM : DialogoCentrosVM
{
    private readonly IReadOnlyList<int> _ids;
    private OpcionSustituto? _sustituto;

    public BajaCentrosVM(ContextoCentrosCoste ctx, ArbolVista arbol, IReadOnlyList<int> ids) : base(ctx, arbol)
    {
        _ids = ids;
        var elegidos = ids.Select(arbol.Centro).OfType<CentroCosteFicha>().ToList();
        Todos = elegidos.SelectMany(c => arbol.Descendientes(c.IdCentroCoste).Prepend(c)).DistinctBy(c => c.IdCentroCoste).Where(c => c.EstaActivo).ToList();
        var uso = Todos.Aggregate(UsoCentroCoste.Ninguno, (s, c) => s.Sumar(c.Uso));
        Titulo = elegidos.Count == 1 ? $"Dar de baja {ArbolVista.Texto(elegidos[0])}" : $"Dar de baja {elegidos.Count} centros";
        Explicacion = $"Dejará de ofrecerse en apuntes, facturas, activos y selectores. {(uso.Apuntes > 0 ? $"Los {Formatos.Plural(uso.Apuntes, "apunte", "apuntes")} y las facturas ya grabadas lo conservan" : "Lo ya grabado lo conserva")}, y se puede reactivar cuando quieras.";
        var hijos = Todos.Where(c => !ids.Contains(c.IdCentroCoste)).ToList();
        TextoHijos = hijos.Count == 0 ? "" : $"También se dan de baja {Formatos.Plural(hijos.Count, "centro hijo", "centros hijos")}: {string.Join(", ", hijos.Select(c => c.Codigo))}.";
        Bloqueados = Todos.Where(c => c.Uso.ActivosEnUso > 0).ToList();
        TextoBloqueo = Bloqueados.Count == 0 ? ""
            : $"No se puede: {string.Join(", ", Bloqueados.Select(ArbolVista.Texto))} lo lleva{(Bloqueados.Count > 1 ? "n" : "")} un activo en uso. Cambia antes el centro del activo en su ficha o dalo de baja.";
        PorDefecto = uso.PorDefecto;
        var conjunto = Todos.Select(c => c.IdCentroCoste).ToHashSet();
        Sustitutos = arbol.EnOrden().Select(x => x.Centro).Where(c => c.EstaActivo && c.EsImputable && !conjunto.Contains(c.IdCentroCoste))
            .Select(c => new OpcionSustituto(c.IdCentroCoste, ArbolVista.Texto(c))).Prepend(new OpcionSustituto(null, "Dejarlo vacío")).ToList();
        _sustituto = Sustitutos[0];
        var partes = new[] { (uso.Subcuentas, "subcuenta", "subcuentas"), (uso.Conceptos, "concepto de factura", "conceptos de factura"), (uso.Proveedores, "proveedor", "proveedores"),
                (uso.TextosClave, "texto clave de compras", "textos clave de compras") }
            .Where(p => p.Item1 > 0).Select(p => Formatos.Plural(p.Item1, p.Item2, p.Item3)).ToList();
        TextoSustitucion = PorDefecto == 0 ? ""
            : $"Es el centro por defecto de {(partes.Count == 1 ? partes[0] : string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1])}, que lo proponen al escribir. Sustituirlo por:";
        VerActivosCommand = new ComandoDelegado(VerActivos, () => Bloqueados.Count > 0 && Ctx.AbrirActivos is not null);
    }

    public string Titulo { get; }
    public string Explicacion { get; }
    public IReadOnlyList<CentroCosteFicha> Todos { get; }
    public string TextoHijos { get; }
    public bool HayHijos => TextoHijos.Length > 0;
    public IReadOnlyList<CentroCosteFicha> Bloqueados { get; }
    public string TextoBloqueo { get; }
    public bool HayBloqueo => Bloqueados.Count > 0;
    public int PorDefecto { get; }
    public bool HaySustitucion => PorDefecto > 0 && !HayBloqueo;
    public string TextoSustitucion { get; }
    public IReadOnlyList<OpcionSustituto> Sustitutos { get; }
    public OpcionSustituto? Sustituto { get => _sustituto; set => Fijar(ref _sustituto, value); }
    public ICommand VerActivosCommand { get; }
    public BajaCentros? Hecho { get; private set; }

    /// <summary>Lo pide la vista: se ha pulsado «Ver sus activos» (el diálogo se cierra sin dar de baja).</summary>
    public event EventHandler? Cerrar;

    private void VerActivos()
    {
        var c = Bloqueados[0];
        Cerrar?.Invoke(this, EventArgs.Empty);
        Ctx.AbrirActivos?.Invoke(c.IdCentroCoste, ArbolVista.Texto(c));
    }

    public override bool PuedeAceptar => !HayBloqueo && Todos.Count > 0;

    protected override async Task<Resultado> GrabarAsync()
    {
        var r = await Ctx.Servicio.DarDeBajaAsync(Ctx.IdSociedad, _ids, _sustituto?.Id);
        if (r.EsCorrecto) Hecho = r.Valor;
        return r;
    }
}

/// <summary>Centro que sustituye al que se da de baja como centro por defecto (null: dejarlo vacío).</summary>
public sealed record OpcionSustituto(int? Id, string Texto)
{
    public override string ToString() => Texto;
}
