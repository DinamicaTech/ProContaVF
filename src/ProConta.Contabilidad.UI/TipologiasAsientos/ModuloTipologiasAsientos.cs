using System.ComponentModel;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.TipologiasAsientos;
using ProConta.Contabilidad.UI.Diario;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Contabilidad.UI.TipologiasAsientos;

/// <summary>Pestaña Contabilidad › Tipologías de asientos. No tiene cambios pendientes: las marcas se graban al ponerlas.</summary>
public sealed class PestanaTipologiasAsientos : IPestanaTrabajo
{
    private readonly PantallaTipologiasAsientos _vista;
    private readonly Action _cerrada;

    internal PestanaTipologiasAsientos(TipologiasAsientosVM vm, Action cerrada)
    {
        Modelo = vm;
        _cerrada = cerrada;
        _vista = new PantallaTipologiasAsientos { DataContext = vm };
    }

    public TipologiasAsientosVM Modelo { get; }
#pragma warning disable CS0067 // la interfaz lo pide; esta pestaña no cambia de título ni de estado
    public event PropertyChangedEventHandler? PropertyChanged;
#pragma warning restore CS0067
    public string Titulo => "Tipologías de asientos";
    public string Ayuda => "Tipologías de asientos: un asiento de muestra por cada forma distinta, para revisar pocos y dar por buenos los de su forma";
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
/// La pantalla Tipologías de asientos dentro del contenedor (contabilidad/asientos/analisis-por-tipologia-de-asientos): una sola pestaña por
/// sesión. La conecta con la pantalla Asientos («Ver los asientos en la pantalla Asientos»), con la pantalla de asiento (asiento de muestra)
/// y con el origen de cada asiento.
/// </summary>
public sealed class ModuloTipologiasAsientos(ContextoDiario contexto, IFuenteTipologias fuente, IAnfitrionPestanas anfitrion, IDialogosDiario dialogos)
{
    private PestanaTipologiasAsientos? _pestana;

    public ListaAsientos.ModuloListaAsientos? ListaAsientos { get; set; }
    public Asientos.ModuloAsientos? Asientos { get; set; }
    public Asientos.EnlacesOrigenAsiento? Enlaces { get; set; }
    public Action<string>? AbrirFichero { get; set; }

    public void Abrir()
    {
        if (_pestana is not null)
        {
            anfitrion.Activar(_pestana);
            return;
        }
        var vm = new TipologiasAsientosVM(contexto, fuente, dialogos) { Enlaces = Enlaces, AbrirFichero = AbrirFichero };
        if (ListaAsientos is { } lista) vm.VerAsientosEnPantalla = (ids, texto) => lista.AbrirConAsientos(ids, texto);
        if (Asientos is { } asientos)
            vm.AbrirAsiento = a => _ = asientos.AbrirModificarAsync(a.IdAsiento, corregirAutomatico: false,
                new ProConta.Nucleo.Contexto.ContextoSociedadEjercicio(contexto.Trabajo.IdSociedad, a.Ejercicio.IdSociedadEjercicio, a.Ejercicio.Ejercicio));
        _pestana = new PestanaTipologiasAsientos(vm, () => _pestana = null);
        anfitrion.Abrir(_pestana);
        _ = vm.IniciarAsync();
    }
}
