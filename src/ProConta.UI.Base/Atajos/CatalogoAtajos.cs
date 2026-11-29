using System.ComponentModel;
using System.Windows.Input;

namespace ProConta.UI.Base.Atajos;

/// <summary>
/// Catálogo único de operativas y sus teclas (plataforma/atajos-de-teclado). Cada módulo publica sus operativas al arrancar
/// (<see cref="Registrar"/>); el programa aplica después las teclas personalizadas guardadas en la tabla AtajosTeclado (<see cref="Aplicar"/>).
/// De aquí leen la tecla la escucha única de la ventana (<see cref="EscuchaAtajos"/>), los menús, botones y tooltips (<see cref="TeclaExtension"/>)
/// y la ayuda de teclado. Cuando cambian las teclas avisa con <see cref="Cambiado"/> y lo que se ve se actualiza sin reiniciar.
/// </summary>
public sealed class CatalogoAtajos
{
    /// <summary>El catálogo del programa.</summary>
    public static CatalogoAtajos Actual { get; } = new();

    private readonly List<Operativa> _operativas = [];
    private readonly Dictionary<string, Operativa> _porId = new(StringComparer.Ordinal);
    private Dictionary<string, string> _personalizadas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TeclaObservable> _observables = new(StringComparer.Ordinal);

    /// <summary>Las teclas han cambiado (se han registrado operativas o se han aplicado teclas personalizadas).</summary>
    public event EventHandler? Cambiado;

    /// <summary>Todas las operativas en el orden en que se publicaron.</summary>
    public IReadOnlyList<Operativa> Operativas => _operativas;

    /// <summary>Teclas que difieren de la de por defecto (vacía = sin tecla), tal como se guardan en la BD.</summary>
    public IReadOnlyDictionary<string, string> Personalizadas => _personalizadas;

    /// <summary>
    /// Publica operativas. Volver a publicar un id sustituye su definición (al volver a abrir la ventana, por ejemplo); el orden se conserva.
    /// </summary>
    public void Registrar(IEnumerable<Operativa> operativas)
    {
        foreach (var o in operativas)
        {
            if (_porId.TryGetValue(o.Id, out var anterior)) _operativas[_operativas.IndexOf(anterior)] = o;
            else _operativas.Add(o);
            _porId[o.Id] = o;
        }
        Notificar();
    }

    /// <summary>La operativa con ese id, o null si nadie la ha publicado.</summary>
    public Operativa? Buscar(string id) => _porId.GetValueOrDefault(id);

    /// <summary>Tecla actual de la operativa (personalizada o por defecto); vacía si no tiene o no existe.</summary>
    public string Tecla(string id) =>
        _personalizadas.TryGetValue(id, out var t) ? t : _porId.TryGetValue(id, out var o) ? o.TeclaPorDefecto : "";

    /// <summary>Tecla de cada operativa (todas, también las que no tienen: vacía).</summary>
    public IReadOnlyDictionary<string, string> Asignacion() => _operativas.ToDictionary(o => o.Id, o => Tecla(o.Id), StringComparer.Ordinal);

    /// <summary>
    /// Aplica las teclas personalizadas (las leídas de la tabla AtajosTeclado o las que acaba de guardar la pantalla de atajos). Se guardan solo las
    /// que difieren de la de por defecto; las de una operativa que ya no existe se conservan pero no se usan.
    /// </summary>
    public void Aplicar(IReadOnlyDictionary<string, string> personalizadas)
    {
        _personalizadas = personalizadas
            .Where(p => !_porId.TryGetValue(p.Key, out var o) || (!o.EsFija && o.TeclaPorDefecto != p.Value))
            .ToDictionary(p => p.Key, p => TeclasAtajo.Normalizar(p.Value) ?? p.Value, StringComparer.Ordinal);
        Notificar();
    }

    /// <summary>Lo que hay que guardar para una asignación: las operativas cuya tecla difiere de la de por defecto (vacía = sin tecla).</summary>
    public IReadOnlyDictionary<string, string> Diferencias(IReadOnlyDictionary<string, string> asignacion) =>
        _operativas.Where(o => !o.EsFija && asignacion.TryGetValue(o.Id, out var t) && t != o.TeclaPorDefecto)
                   .ToDictionary(o => o.Id, o => asignacion[o.Id], StringComparer.Ordinal);

    /// <summary>Si alguna operativa (no fija) tiene ahora esa tecla.</summary>
    public bool UsaTecla(string tecla) => _operativas.Any(o => !o.EsFija && Tecla(o.Id) == tecla);

    /// <summary>Si la pulsación corresponde a la tecla actual de la operativa (para quien escucha por su cuenta, como F11 o Alt+← → en las tablas).</summary>
    public bool Coincide(string id, KeyEventArgs e)
    {
        var t = Tecla(id);
        return t.Length > 0 && TeclasAtajo.DeEvento(e)?.Texto == t;
    }

    /// <summary>Texto para un tooltip: «texto · tecla», o solo el texto si no tiene tecla.</summary>
    public string ConTecla(string id, string texto) => Tecla(id) is { Length: > 0 } t ? texto + " · " + t : texto;

    /// <summary>Objeto con la tecla actual de la operativa, que avisa cuando cambia (para enlazar menús, botones y tooltips).</summary>
    public TeclaObservable Observable(string id)
    {
        if (!_observables.TryGetValue(id, out var o)) _observables[id] = o = new TeclaObservable(this, id);
        return o;
    }

    private void Notificar()
    {
        foreach (var o in _observables.Values) o.Refrescar();
        Cambiado?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>La tecla actual de una operativa, con aviso de cambio (ver <see cref="CatalogoAtajos.Observable"/>).</summary>
public sealed class TeclaObservable : INotifyPropertyChanged
{
    private readonly CatalogoAtajos _catalogo;
    private string _tecla;

    internal TeclaObservable(CatalogoAtajos catalogo, string id)
    {
        _catalogo = catalogo;
        Id = id;
        _tecla = catalogo.Tecla(id);
    }

    public string Id { get; }

    /// <summary>Tecla actual («» si no tiene).</summary>
    public string Tecla => _tecla;

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void Refrescar()
    {
        var t = _catalogo.Tecla(Id);
        if (t == _tecla) return;
        _tecla = t;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Tecla)));
    }
}
