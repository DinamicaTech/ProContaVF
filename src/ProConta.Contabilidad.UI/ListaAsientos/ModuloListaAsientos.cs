using System.ComponentModel;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.UI.Diario;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Contabilidad.UI.ListaAsientos;

/// <summary>Pestaña Contabilidad › Asientos del contenedor. No tiene cambios pendientes: las marcas se graban al ponerlas.</summary>
public sealed class PestanaListaAsientos : IPestanaTrabajo
{
    private readonly PantallaListaAsientos _vista;
    private readonly Action _cerrada;

    internal PestanaListaAsientos(ListaAsientosVM vm, Action cerrada)
    {
        Modelo = vm;
        _cerrada = cerrada;
        _vista = new PantallaListaAsientos { DataContext = vm };
    }

    public ListaAsientosVM Modelo { get; }
#pragma warning disable CS0067 // la interfaz lo pide; esta pestaña no cambia de título ni de estado
    public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
    public string Titulo => "Asientos";
    public string Ayuda => "Asientos: lo grabado por fecha de grabación, para revisar lo que se ha hecho";
    public string Icono => "list";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista;
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _cerrada();
}

/// <summary>
/// La pantalla Asientos dentro del contenedor (contabilidad/pantalla-de-asientos): una sola pestaña por sesión. La conecta con la pantalla
/// de asiento (nuevo, ver, modificar y usar como base), con el Diario («Ver en el Diario») y con el origen de cada asiento, y la vuelve a
/// leer cuando se guarda un asiento.
/// </summary>
public sealed class ModuloListaAsientos(ContextoDiario contexto, IAnfitrionPestanas anfitrion, IDialogosDiario dialogos)
{
    private PestanaListaAsientos? _pestana;
    private Asientos.ModuloAsientos? _asientos;

    /// <summary>Pantalla de asiento; después de guardar en ella, la lista abierta se vuelve a leer.</summary>
    public Asientos.ModuloAsientos? Asientos
    {
        get => _asientos;
        set
        {
            _asientos = value;
            if (value is not null) value.Guardado += _ => Refrescar();
        }
    }

    public ModuloDiario? Diario { get; set; }
    public Func<string, byte[]>? HtmlAPdf { get; set; }
    public Action<string>? AbrirFichero { get; set; }
    public Asientos.EnlacesOrigenAsiento? Enlaces { get; set; }
    public Func<int, DateTime, string, Task<Resultado<int>>>? Anular { get; set; }

    /// <summary>Vuelve a leer la lista si está abierta (otra pantalla ha cambiado asientos).</summary>
    public void Refrescar()
    {
        if (_pestana is not null) _ = _pestana.Modelo.CargarAsync();
    }

    /// <summary>Abre la pantalla (o la activa) con solo estos asientos y la etiqueta <paramref name="texto"/>.</summary>
    public void AbrirConAsientos(IReadOnlyCollection<int> ids, string texto)
    {
        Abrir();
        _pestana?.Modelo.FiltrarPorAsientos(ids, texto);
    }

    public void Abrir()
    {
        if (_pestana is not null)
        {
            anfitrion.Activar(_pestana);
            _ = _pestana.Modelo.CargarAsync();
            return;
        }
        var vm = new ListaAsientosVM(contexto, dialogos)
        {
            HtmlAPdf = HtmlAPdf,
            AbrirFichero = AbrirFichero,
            Enlaces = Enlaces,
            Anular = Anular,
        };
        if (Diario is { } diario) vm.VerEnDiario = a => _ = diario.AbrirEnAsientoAsync(a.IdAsiento, a.Ejercicio.Ejercicio);
        if (_asientos is { } asientos)
        {
            ContextoSociedadEjercicio Ejercicio(AsientoDiario a) => new(contexto.Trabajo.IdSociedad, a.Ejercicio.IdSociedadEjercicio, a.Ejercicio.Ejercicio);
            vm.NuevoAsiento = () => _ = asientos.AbrirNuevoAsync();
            vm.AbrirAsiento = (a, modificar) => _ = asientos.AbrirModificarAsync(a.IdAsiento, corregirAutomatico: modificar && a.EsAutomatico, Ejercicio(a));
            vm.UsarComoBase = a => _ = asientos.AbrirNuevoDesdeAsync(a.IdAsiento);
        }
        _pestana = new PestanaListaAsientos(vm, () => _pestana = null);
        anfitrion.Abrir(_pestana);
        _ = vm.IniciarAsync();
    }
}
