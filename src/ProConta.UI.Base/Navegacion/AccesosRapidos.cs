using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Atajos;
using ProConta.UI.Base.Modelos;

namespace ProConta.UI.Base.Navegacion;

/// <summary>
/// Una opción del menú lateral que se puede tener como acceso rápido (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45).
/// </summary>
/// <param name="Id">Identidad de la opción: su título. Una opción que sale en dos sitios del menú es una sola.</param>
/// <param name="Titulo">Texto del botón de la cabecera, el mismo del menú.</param>
/// <param name="Ruta">Dónde está en el menú («Contabilidad › Diario»).</param>
/// <param name="Ayuda">Qué hace (la ayuda de la opción del menú).</param>
/// <param name="Icono">Icono de su área del menú.</param>
/// <param name="Abrir">Lo que hace la opción del menú.</param>
public sealed record OpcionAcceso(string Id, string Titulo, string Ruta, string Ayuda, Geometry? Icono, ICommand Abrir);

/// <summary>Un acceso rápido de la cabecera: su opción y su posición (de 1 en adelante).</summary>
public sealed class AccesoRapido(OpcionAcceso opcion) : ModeloVista
{
    private int _posicion;

    public OpcionAcceso Opcion { get; } = opcion;
    public string Id => Opcion.Id;
    public string Titulo => Opcion.Titulo;
    public Geometry? Icono => Opcion.Icono;

    /// <summary>Posición en la cabecera, de izquierda a derecha, desde 1.</summary>
    public int Posicion
    {
        get => _posicion;
        internal set { if (Fijar(ref _posicion, value)) Avisar(nameof(Tecla), nameof(TextoAyuda)); }
    }

    /// <summary>La tecla que lo abre (Alt+1 … Alt+9 por defecto, la del catálogo de atajos); vacía a partir del décimo o si se le quitó.</summary>
    public string Tecla => Posicion is >= 1 and <= OperativasPlataforma.AccesosRapidosConTecla
        ? CatalogoAtajos.Actual.Tecla(OperativasPlataforma.AccesoRapido(Posicion)) : "";

    /// <summary>Tooltip: dónde está en el menú, qué hace, su tecla y cómo se cambia.</summary>
    public string TextoAyuda => $"{Opcion.Ruta}{(Tecla.Length > 0 ? " · " + Tecla : "")}{Environment.NewLine}{Opcion.Ayuda}{Environment.NewLine}" +
        "Clic derecho para moverlo o quitarlo; también puedes arrastrarlo";

    /// <summary>Vuelve a leer la tecla (después de cambiar los atajos).</summary>
    public void Refrescar() => Avisar(nameof(Tecla), nameof(TextoAyuda));
}

/// <summary>
/// Accesos rápidos del operador en la cabecera (usabilidad/accesos-rapidos-personalizables 2026-12-04 14:45): la lista ordenada de opciones
/// del menú que ha marcado. Solo admite opciones que existen ahora en el menú: las guardadas que ya no existen (o que el operador no ve) no
/// salen, y se olvidan la próxima vez que se guarde. Cada cambio avisa con <see cref="Cambiado"/> para que se guarde.
/// </summary>
public sealed class ListaAccesosRapidos
{
    private readonly Dictionary<string, OpcionAcceso> _disponibles;

    public ListaAccesosRapidos(IEnumerable<OpcionAcceso> disponibles)
    {
        _disponibles = new Dictionary<string, OpcionAcceso>(StringComparer.Ordinal);
        foreach (var o in disponibles) _disponibles.TryAdd(o.Id, o);
    }

    /// <summary>Los accesos, en el orden de la cabecera.</summary>
    public ObservableCollection<AccesoRapido> Accesos { get; } = [];

    /// <summary>Los ids, en orden, tal como se guardan.</summary>
    public IReadOnlyList<string> Ids => Accesos.Select(a => a.Id).ToList();

    /// <summary>Se ha añadido, quitado o movido un acceso (no salta al cargar).</summary>
    public event EventHandler? Cambiado;

    /// <summary>Si la opción se puede tener como acceso rápido.</summary>
    public bool EsDisponible(string id) => _disponibles.ContainsKey(id);

    /// <summary>Si la opción ya es un acceso rápido.</summary>
    public bool Contiene(string id) => Accesos.Any(a => a.Id == id);

    /// <summary>Pone los accesos guardados, en su orden, sin avisar: los repetidos y los que no existen se ignoran.</summary>
    public void Cargar(IEnumerable<string> ids)
    {
        Accesos.Clear();
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
            if (_disponibles.TryGetValue(id, out var o)) Accesos.Add(new AccesoRapido(o));
        Renumerar();
    }

    /// <summary>Añade la opción al final; false si no existe o ya estaba.</summary>
    public bool Anadir(string id)
    {
        if (Contiene(id) || !_disponibles.TryGetValue(id, out var o)) return false;
        Accesos.Add(new AccesoRapido(o));
        return Hecho();
    }

    /// <summary>Quita la opción; false si no estaba.</summary>
    public bool Quitar(string id)
    {
        if (Accesos.FirstOrDefault(a => a.Id == id) is not { } a) return false;
        Accesos.Remove(a);
        return Hecho();
    }

    /// <summary>Mueve el acceso <paramref name="sentido"/> puestos (−1 izquierda, +1 derecha); false si ya está en el extremo.</summary>
    public bool Mover(string id, int sentido)
    {
        var i = IndiceDe(id);
        if (i < 0) return false;
        return MoverA(id, i + sentido);
    }

    /// <summary>Lleva el acceso a la posición <paramref name="indice"/> (desde 0), desplazando a los demás; false si no cambia nada.</summary>
    public bool MoverA(string id, int indice)
    {
        var i = IndiceDe(id);
        if (i < 0 || indice < 0 || indice >= Accesos.Count || indice == i) return false;
        Accesos.Move(i, indice);
        return Hecho();
    }

    /// <summary>El acceso de la posición <paramref name="posicion"/> (desde 1), o null si no hay tantos.</summary>
    public AccesoRapido? EnPosicion(int posicion) => posicion >= 1 && posicion <= Accesos.Count ? Accesos[posicion - 1] : null;

    /// <summary>Vuelve a leer las teclas (después de cambiar los atajos).</summary>
    public void RefrescarTeclas()
    {
        foreach (var a in Accesos) a.Refrescar();
    }

    private int IndiceDe(string id)
    {
        for (var i = 0; i < Accesos.Count; i++)
            if (Accesos[i].Id == id) return i;
        return -1;
    }

    private bool Hecho()
    {
        Renumerar();
        Cambiado?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void Renumerar()
    {
        for (var i = 0; i < Accesos.Count; i++) Accesos[i].Posicion = i + 1;
    }
}
