using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;

namespace ProConta.App;

/// <summary>Pestaña del área de trabajo tal como la pinta la tira de pestañas.</summary>
public sealed class PestanaContenedor : INotifyPropertyChanged
{
    internal PestanaContenedor(IPestanaTrabajo pantalla, bool cerrable, AreaTrabajo area)
    {
        Pantalla = pantalla;
        Cerrable = cerrable;
        ActivarCommand = new ComandoDelegado(() => area.Activar(pantalla));
        CerrarCommand = new ComandoDelegado(() => area.PedirCierre(this));
        pantalla.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(IPestanaTrabajo.Titulo) or nameof(IPestanaTrabajo.Ayuda) or nameof(IPestanaTrabajo.TieneCambios) or nameof(IPestanaTrabajo.GuardadoFallido) or "")
            {
                Avisar(nameof(Titulo)); Avisar(nameof(Ayuda)); Avisar(nameof(ConCambios)); Avisar(nameof(ConFallo));
                area.EstadoCambiado();
            }
        };
    }

    public IPestanaTrabajo Pantalla { get; }
    public bool Cerrable { get; }
    public string Titulo => Pantalla.Titulo;
    public string Ayuda => Pantalla.Ayuda + (Cerrable ? ". Clic central" + (ProConta.UI.Base.Atajos.CatalogoAtajos.Actual.Tecla(ProConta.UI.Base.Atajos.OperativasPlataforma.CerrarPestana) is { Length: > 0 } t ? " o " + t : "") + " para cerrar" : "");
    public Geometry? Icono => Application.Current.TryFindResource("Icono." + Pantalla.Icono) as Geometry;
    public bool ConCambios => Pantalla.TieneCambios && !Pantalla.GuardadoFallido;
    public bool ConFallo => Pantalla.GuardadoFallido;

    private bool _activa;
    public bool Activa { get => _activa; set { if (_activa == value) return; _activa = value; Avisar(); } }

    public ICommand ActivarCommand { get; }
    public ICommand CerrarCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Avisar([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));

    /// <summary>Las teclas del catálogo han cambiado: la ayuda de la pestaña lleva la de cerrar.</summary>
    internal void Refrescar() => Avisar(nameof(Ayuda));
}

/// <summary>
/// Área de trabajo con pestañas del contenedor (plataforma/contenedor): cada pantalla conserva su vista mientras está
/// abierta; las pestañas con cambios muestran un punto y las que no se pudieron guardar, un triángulo; al cerrar una
/// con cambios se ofrece guardar, descartar o seguir editando.
/// </summary>
public sealed class AreaTrabajo : IAnfitrionPestanas, INotifyPropertyChanged
{
    private readonly Grid _vistas;
    private readonly Action<string> _avisar;

    public AreaTrabajo(Grid contenedorVistas, Action<string> avisar)
    {
        _vistas = contenedorVistas;
        _avisar = avisar;
    }

    public ObservableCollection<PestanaContenedor> Lista { get; } = [];

    public IReadOnlyList<IPestanaTrabajo> Pestanas => Lista.Select(p => p.Pantalla).ToList();
    public IPestanaTrabajo? Activa => Lista.FirstOrDefault(p => p.Activa)?.Pantalla;

    public string Resumen
    {
        get
        {
            var conCambios = Lista.Count(p => p.Pantalla.TieneCambios);
            var texto = Lista.Count == 1 ? "1 pantalla abierta" : $"{Lista.Count} pantallas abiertas";
            return conCambios == 0 ? texto : $"{texto} · {conCambios} con cambios sin guardar";
        }
    }

    public bool HayCambios => Lista.Any(p => p.Pantalla.TieneCambios);

    internal void AbrirFija(IPestanaTrabajo pantalla) => Anadir(pantalla, cerrable: false, posicion: null);

    public void Abrir(IPestanaTrabajo pestana, IPestanaTrabajo? sustituir = null)
    {
        int? posicion = null;
        if (sustituir is not null && Buscar(sustituir) is { } vieja)
        {
            posicion = Lista.IndexOf(vieja);
            Quitar(vieja);
        }
        Anadir(pestana, cerrable: true, posicion);
    }

    private void Anadir(IPestanaTrabajo pantalla, bool cerrable, int? posicion)
    {
        var p = new PestanaContenedor(pantalla, cerrable, this);
        if (posicion is int i && i <= Lista.Count) Lista.Insert(i, p); else Lista.Add(p);
        var vista = (FrameworkElement)pantalla.Vista;
        vista.Visibility = Visibility.Collapsed;
        _vistas.Children.Add(vista);
        Activar(pantalla);
    }

    public void Activar(IPestanaTrabajo pestana)
    {
        foreach (var p in Lista)
        {
            p.Activa = ReferenceEquals(p.Pantalla, pestana);
            ((FrameworkElement)p.Pantalla.Vista).Visibility = p.Activa ? Visibility.Visible : Visibility.Collapsed;
        }
        ProConta.UI.Base.Espera.VigilanteEsperas.Pantalla = pestana.Titulo;
        EstadoCambiado();
    }

    public void Cerrar(IPestanaTrabajo pestana)
    {
        if (Buscar(pestana) is { } p) Quitar(p);
    }

    private void Quitar(PestanaContenedor p)
    {
        var indice = Lista.IndexOf(p);
        var eraActiva = p.Activa;
        Lista.Remove(p);
        _vistas.Children.Remove((UIElement)p.Pantalla.Vista);
        p.Pantalla.AlCerrar();
        if (eraActiva && Lista.Count > 0) Activar(Lista[Math.Clamp(indice - 1, 0, Lista.Count - 1)].Pantalla);
        EstadoCambiado();
    }

    public void Avisar(string texto) => _avisar(texto);

    private PestanaContenedor? Buscar(IPestanaTrabajo pantalla) => Lista.FirstOrDefault(p => ReferenceEquals(p.Pantalla, pantalla));

    /// <summary>Cierre pedido por el operador: si hay cambios, pregunta qué hacer con ellos.</summary>
    internal async void PedirCierre(PestanaContenedor p)
    {
        if (!p.Cerrable) return;
        RecogerCampoEnEdicion();
        if (!p.Pantalla.TieneCambios)
        {
            Quitar(p);
            return;
        }
        Activar(p.Pantalla);
        var opcion = ServicioMensajes.Preguntar(Application.Current.MainWindow, $"Cambios sin guardar en {p.Titulo}",
            "Si cierras la pestaña sin guardar, pierdes estos cambios:", p.Pantalla.DescribirCambios(),
            new OpcionMensaje("Seguir editando", "No cierra la pestaña", Cancelar: true),
            new OpcionMensaje("Descartar cambios y cerrar", "Cierra la pestaña sin guardar: los cambios se pierden", Peligro: true),
            new OpcionMensaje("Guardar y cerrar", "Guarda los cambios y cierra la pestaña", Principal: true));
        if (opcion == 1)
        {
            p.Pantalla.Descartar();
            Quitar(p);
        }
        else if (opcion == 2 && await p.Pantalla.GuardarAsync())
        {
            Quitar(p);
        }
    }

    /// <summary>
    /// Recoge el campo que se está escribiendo para que su cambio cuente en el aviso de cerrar o salir (usabilidad/guardar-en-un-paso).
    /// Si el campo no lo acepta, su valor sigue a medias y el aviso no lo incluye, como antes.
    /// </summary>
    private static bool RecogerCampoEnEdicion() => EdicionCampos.Recoger(Keyboard.FocusedElement as DependencyObject, out _);

    /// <summary>Hay alguna pestaña que se puede cerrar (todas menos Inicio).</summary>
    public bool HayCerrables => Lista.Any(p => p.Cerrable);

    /// <summary>
    /// Salida de la aplicación: con cambios pendientes ofrece guardarlos todos, salir sin guardar o seguir trabajando.
    /// Devuelve true si se puede salir.
    /// </summary>
    internal async Task<bool> PuedeSalirAsync()
    {
        RecogerCampoEnEdicion();
        return await ResolverCambiosAsync(Lista.Where(p => p.Pantalla.TieneCambios).ToList(), TextosCambios.Salir) != DecisionCambios.SeguirTrabajando;
    }

    /// <summary>
    /// Cierra todas las pestañas menos Inicio (plataforma/contenedor 2026-11-28): «Cerrar todas las pestañas menos Inicio»
    /// (Ctrl+Mayús+F4) y el cambio de sociedad o ejercicio. Con cambios pendientes ofrece guardarlos todos, cerrar sin guardar
    /// o seguir trabajando. Devuelve true si se han cerrado.
    /// </summary>
    internal async Task<bool> CerrarTodasAsync(TextosCambios textos)
    {
        var cerrables = Lista.Where(p => p.Cerrable).ToList();
        RecogerCampoEnEdicion();
        var decision = await ResolverCambiosAsync(cerrables.Where(p => p.Pantalla.TieneCambios).ToList(), textos);
        if (decision == DecisionCambios.SeguirTrabajando) return false;
        foreach (var p in cerrables)
        {
            if (p.Pantalla.TieneCambios) p.Pantalla.Descartar();
            Quitar(p);
        }
        return true;
    }

    /// <summary>Pregunta qué hacer con los cambios pendientes de varias pantallas y, si se eligen guardar, los guarda.</summary>
    private async Task<DecisionCambios> ResolverCambiosAsync(IReadOnlyList<PestanaContenedor> conCambios, TextosCambios t)
    {
        if (conCambios.Count == 0) return DecisionCambios.SinCambios;
        var opcion = ServicioMensajes.Preguntar(Application.Current.MainWindow,
            conCambios.Count == 1 ? "Una pantalla con cambios sin guardar" : $"{conCambios.Count} pantallas con cambios sin guardar",
            t.Explicacion,
            conCambios.SelectMany(p => p.Pantalla.DescribirCambios().Select(c => $"{p.Titulo} · {c}")).ToList(),
            new OpcionMensaje("Seguir trabajando", t.AyudaSeguir, Cancelar: true),
            new OpcionMensaje(t.SinGuardar, t.AyudaSinGuardar, Peligro: true),
            new OpcionMensaje(t.GuardarTodo, t.AyudaGuardarTodo, Principal: true));
        if (opcion == 1) return DecisionCambios.Descartar;
        if (opcion != 2) return DecisionCambios.SeguirTrabajando;
        foreach (var p in conCambios)
        {
            Activar(p.Pantalla);
            if (!await p.Pantalla.GuardarAsync())
            {
                _avisar(t.NoGuardado(p.Titulo));
                return DecisionCambios.SeguirTrabajando;
            }
        }
        return DecisionCambios.Guardado;
    }

    private enum DecisionCambios { SinCambios, Guardado, Descartar, SeguirTrabajando }

    internal void EstadoCambiado()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Resumen)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HayCambios)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HayCerrables)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Textos de la pregunta por los cambios pendientes según lo que se va a hacer (salir, cerrar todas, cambiar de ejercicio).</summary>
public sealed record TextosCambios(string Explicacion, string AyudaSeguir, string SinGuardar, string AyudaSinGuardar, string GuardarTodo, string AyudaGuardarTodo,
    Func<string, string> NoGuardado)
{
    public static readonly TextosCambios Salir = new("Si sales sin guardar, pierdes estos cambios:", "No sale de ProContaVF",
        "Salir sin guardar", "Sale y pierde los cambios pendientes",
        "Guardar todo y salir", "Guarda los cambios de cada pantalla y sale si todo se ha guardado",
        titulo => $"No salgo: los cambios de {titulo} no se han podido guardar. Corrígelos o descártalos y vuelve a salir.");

    public static readonly TextosCambios CerrarTodas = new("Si cierras las pestañas sin guardar, pierdes estos cambios:", "No cierra ninguna pestaña",
        "Cerrar sin guardar", "Cierra todas las pestañas menos Inicio y pierde los cambios pendientes",
        "Guardar todo y cerrar", "Guarda los cambios de cada pantalla y cierra las pestañas si todo se ha guardado",
        titulo => $"No cierro las pestañas: los cambios de {titulo} no se han podido guardar. Corrígelos o descártalos y vuelve a intentarlo.");

    public static readonly TextosCambios CambiarEjercicio = new("Para cambiar de ejercicio se cierran todas las pestañas. Si cambias sin guardar, pierdes estos cambios:",
        "No cambia de ejercicio",
        "Cambiar sin guardar", "Cierra las pestañas, pierde los cambios pendientes y cambia de ejercicio",
        "Guardar todo y cambiar", "Guarda los cambios de cada pantalla y cambia de ejercicio si todo se ha guardado",
        titulo => $"No cambio de ejercicio: los cambios de {titulo} no se han podido guardar. Corrígelos o descártalos y vuelve a intentarlo.");
}
