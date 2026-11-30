using ProConta.Contabilidad.CentrosCoste;

namespace ProConta.Contabilidad.UI.CentrosCoste;

/// <summary>Un padre posible en las listas de «Nuevo centro» y «Mover»: con sangría por nivel, deshabilitado si no se puede elegir.</summary>
public sealed record OpcionPadre(int? Id, string Codigo, string Nombre, int Nivel, bool Habilitada, string Ayuda)
{
    public string Texto => Id is null ? "Ninguno: centro raíz" : $"{Codigo} · {Nombre}";
    public double Sangria => Id is null ? 0 : 6 + (Nivel + 1) * 16;
    public System.Windows.Thickness Margen => new(Sangria, 0, 0, 0);
    public bool EsRaiz => Id is null;
}

/// <summary>Una opción del desplegable de actividad de IVA: «Heredar…» (Id null) o una actividad de la sociedad.</summary>
public sealed record OpcionActividad(int? Id, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>
/// El árbol de centros tal como lo leen la pantalla y sus diálogos: hijos en orden de código, descendientes, ruta y actividad de IVA con su herencia
/// (la propia o la del centro más cercano por encima que la tenga; una actividad inactiva no cuenta, como en <see cref="LectorActividadesIva"/>).
/// </summary>
public sealed class ArbolVista
{
    private readonly Dictionary<int, CentroCosteFicha> _porId;
    private readonly ILookup<int?, CentroCosteFicha> _hijos;
    private readonly Dictionary<int, ActividadCentro> _actividades;

    public ArbolVista(IReadOnlyList<CentroCosteFicha> centros, IReadOnlyList<ActividadCentro> actividades)
    {
        Centros = centros;
        Actividades = actividades;
        _porId = centros.ToDictionary(c => c.IdCentroCoste);
        _hijos = centros.OrderBy(c => c.Codigo, ArbolCentrosCoste.OrdenCodigos).ToLookup(c => c.IdCentroCostePadre is int p && _porId.ContainsKey(p) ? p : (int?)null);
        _actividades = actividades.ToDictionary(a => a.IdActividad);
    }

    public IReadOnlyList<CentroCosteFicha> Centros { get; }
    public IReadOnlyList<ActividadCentro> Actividades { get; }

    public CentroCosteFicha? Centro(int? id) => id is int i ? Centro(i) : null;
    public CentroCosteFicha? Centro(int id) => _porId.GetValueOrDefault(id);
    public IEnumerable<CentroCosteFicha> Raices => _hijos[null];
    public IEnumerable<CentroCosteFicha> Hijos(int id) => _hijos[id];
    public bool TieneHijos(int id) => _hijos[id].Any();

    public IEnumerable<CentroCosteFicha> Descendientes(int id) => Hijos(id).SelectMany(h => Descendientes(h.IdCentroCoste).Prepend(h));

    /// <summary>Todos en orden de árbol, con su nivel (0 para las raíces).</summary>
    public IEnumerable<(CentroCosteFicha Centro, int Nivel)> EnOrden()
    {
        IEnumerable<(CentroCosteFicha, int)> Rama(IEnumerable<CentroCosteFicha> lista, int nivel) =>
            lista.SelectMany(c => Rama(Hijos(c.IdCentroCoste), nivel + 1).Prepend((c, nivel)));
        return Rama(Raices, 0);
    }

    public int Nivel(int id)
    {
        var n = 0;
        for (var c = Centro(id); c?.IdCentroCostePadre is int p && _porId.ContainsKey(p) && n < 20; c = _porId[p]) n++;
        return n;
    }

    public ActividadCentro? Actividad(int? id) => id is int i ? _actividades.GetValueOrDefault(i) : null;

    /// <summary>
    /// Actividad que aplica empezando por <paramref name="propia"/> y subiendo desde <paramref name="idPadre"/>, y el centro del que viene (null si es la
    /// propia o no hay ninguna).
    /// </summary>
    public (ActividadCentro? Actividad, CentroCosteFicha? De) Efectiva(int? propia, int? idPadre)
    {
        if (Actividad(propia) is { Activa: true } a) return (a, null);
        var vistos = 0;
        for (var c = Centro(idPadre); c is not null && vistos++ < 20; c = Centro(c.IdCentroCostePadre))
            if (Actividad(c.IdActividad) is { Activa: true } h) return (h, c);
        return (null, null);
    }

    public (ActividadCentro? Actividad, CentroCosteFicha? De) Efectiva(CentroCosteFicha c) => Efectiva(c.IdActividad, c.IdCentroCostePadre);

    public static string TextoActividad(ActividadCentro? a) => a?.Texto ?? "ninguna (cuentas generales)";

    /// <summary>Opciones del desplegable: «Heredar: …» del padre y las actividades activas (más la propia si está inactiva).</summary>
    public IReadOnlyList<OpcionActividad> OpcionesActividad(int? idPadre, int? propia)
    {
        var (h, de) = Efectiva(null, idPadre);
        var r = new List<OpcionActividad> { new(null, h is null ? "Heredar: ninguna (cuentas generales)" : $"Heredar: {h.Texto} (de {de!.Codigo})") };
        r.AddRange(Actividades.Where(a => a.Activa || a.IdActividad == propia).Select(a => new OpcionActividad(a.IdActividad, a.Activa ? a.Texto : $"{a.Texto} (inactiva)")));
        return r;
    }

    /// <summary>Padres posibles: «Ninguno» y todos en orden de árbol; los de <paramref name="excluir"/> y los de baja, deshabilitados.</summary>
    public IReadOnlyList<OpcionPadre> OpcionesPadre(ISet<int> excluir) =>
        EnOrden().Select(x => new OpcionPadre(x.Centro.IdCentroCoste, x.Centro.Codigo, x.Centro.Nombre, x.Nivel,
                !excluir.Contains(x.Centro.IdCentroCoste) && x.Centro.EstaActivo,
                excluir.Contains(x.Centro.IdCentroCoste) ? "No puede colgar de sí mismo ni de uno de sus hijos"
                : !x.Centro.EstaActivo ? "Está de baja: reactívalo antes para colgar centros de él"
                : $"Colgar de {x.Centro.Codigo} · {x.Centro.Nombre}"))
            .Prepend(new OpcionPadre(null, "", "", 0, true, "Lo deja como centro raíz, sin padre"))
            .ToList();

    public static string Texto(CentroCosteFicha c) => $"{c.Codigo} · {c.Nombre}";
}
