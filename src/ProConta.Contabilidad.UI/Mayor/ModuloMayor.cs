using System.ComponentModel;
using System.Windows;
using ProConta.UI.Base.Contenedor;

namespace ProConta.Contabilidad.UI.Mayor;

/// <summary>Pestaña Contabilidad › Mayor del contenedor. Solo consulta: nunca tiene cambios pendientes.</summary>
public sealed class PestanaMayor : IPestanaTrabajo
{
    private readonly PantallaMayor _vista;

    internal PestanaMayor(MayorVM vm, Action cerrada)
    {
        Modelo = vm;
        _cerrada = cerrada;
        _vista = new PantallaMayor { DataContext = vm };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MayorVM.Titulo) or nameof(MayorVM.TextoCuenta))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Titulo)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Ayuda)));
            }
        };
    }

    private readonly Action _cerrada;
    public MayorVM Modelo { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Titulo => Modelo.Titulo;
    public string Ayuda => Modelo.Titulo == "Mayor" ? "Mayor de contabilidad: elige una cuenta" : $"{Modelo.Titulo}: {Modelo.TextoCuenta.Replace("  ", " ")} · {Modelo.TextoEjercicios}";
    public string Icono => "book";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista;
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _cerrada();
}

/// <summary>
/// El Mayor dentro del contenedor: abre (o activa) la pestaña Contabilidad › Mayor con unas cuentas, y crea el Mayor embebido
/// para otras pantallas (ficha de terceros), que no tiene recientes y abre en la pestaña del Mayor lo que sale de sus cuentas.
/// </summary>
public sealed class ModuloMayor(ContextoMayor contexto, IAnfitrionPestanas anfitrion, IDialogosMayor dialogos)
{
    private PestanaMayor? _pestana;
    private Asientos.ModuloAsientos? _asientos;

    /// <summary>
    /// Pantalla de asiento manual para «Nuevo asiento manual…», «Asistente de corrección…» y «Modificar el asiento…» del menú del Mayor;
    /// después de guardar, el Mayor abierto se refresca.
    /// </summary>
    public Asientos.ModuloAsientos? Asientos
    {
        get => _asientos;
        set
        {
            _asientos = value;
            if (value is not null) value.Guardado += ids => { if (_pestana is not null) _ = _pestana.Modelo.RefrescarAsync(); };
        }
    }

    /// <summary>«Ver la factura» y «Ver la línea N43» del menú y de la ventana del asiento (contabilidad/asientos 2026-11-30); los conecta la aplicación.</summary>
    public Asientos.EnlacesOrigenAsiento? Enlaces { get; set; }

    /// <summary>Abre Numerar facturas con unas subcuentas (contabilidad/mayor 2026-12-10); lo conecta la aplicación.</summary>
    public Action<IReadOnlyList<string>>? NumerarFacturas { get; set; }

    private void Conectar(MayorVM vm)
    {
        vm.Enlaces = Enlaces;
        vm.NumerarFacturas = NumerarFacturas;
        if (_asientos is not { } a) return;
        vm.NuevoAsiento = (cuenta, importe) => _ = a.AbrirNuevoAsync(cuenta, importe);
        vm.AsistenteCorreccion = (id, cuenta) => _ = a.AbrirCorreccionAsync(id, cuenta);
        vm.ModificarAsiento = id => _ = a.AbrirModificarAsync(id, corregirAutomatico: true);
    }

    /// <summary>Si la pestaña del Mayor está abierta, vuelve a leer sus saldos y cuadres (tras reiniciar el cuadre, por ejemplo).</summary>
    public void RefrescarSiAbierto()
    {
        if (_pestana is not null) _ = _pestana.Modelo.RefrescarAsync();
    }

    /// <summary>Abre la pestaña del Mayor (vacía o con unas cuentas).</summary>
    public void Abrir(IReadOnlyList<string>? cuentas = null)
    {
        if (_pestana is null)
        {
            var vm = new MayorVM(contexto, dialogos, anfitrion.Avisar);
            Conectar(vm);
            _pestana = new PestanaMayor(vm, () => _pestana = null);
            anfitrion.Abrir(_pestana);
        }
        else anfitrion.Activar(_pestana);
        if (cuentas is { Count: > 0 }) _ = _pestana.Modelo.VerCuentasAsync(cuentas);
    }

    /// <summary>
    /// Abre la pestaña del Mayor con sus recientes sustituidas por unas subcuentas para repasarlas una a una («Mayor de todas las subcuentas»
    /// de un aviso de Inicio, pantalla-de-inicio 2026-12-16). <paramref name="origen"/> dice de dónde vienen, para el mensaje.
    /// </summary>
    public void RepasarCuentas(IReadOnlyList<string> cuentas, string origen)
    {
        Abrir();
        _ = _pestana!.Modelo.SustituirRecientesAsync(cuentas, origen);
    }

    /// <summary>Abre la pestaña del Mayor con unas cuentas en los ejercicios indicados (desde las líneas N43).</summary>
    public void Abrir(IReadOnlyList<string> cuentas, IReadOnlyList<int> ejercicios)
    {
        Abrir();
        _ = _pestana!.Modelo.VerCuentasAsync(cuentas, ejercicios);
    }

    /// <summary>
    /// Muestra un asiento en el diálogo del asiento del Mayor sin abrir la pestaña; sus cuentas abren el Mayor. Lo usan otras pantallas
    /// (líneas N43) para ver el asiento de una línea.
    /// </summary>
    public Task VerAsientoAsync(int idAsiento)
    {
        var vm = new MayorVM(contexto, dialogos, anfitrion.Avisar, []) { AbrirEnMayor = c => Abrir(c), Enlaces = Enlaces };
        return vm.VerAsientoAsync(idAsiento);
    }

    /// <summary>Abre la pestaña del Mayor buscando unas facturas en todas las cuentas.</summary>
    public void BuscarFacturas(IReadOnlyList<string> documentos)
    {
        Abrir();
        _ = BuscarAsync(_pestana!.Modelo, documentos);
    }

    private static async Task BuscarAsync(MayorVM vm, IReadOnlyList<string> documentos)
    {
        await vm.IniciarAsync();
        await vm.BuscarFacturasAsync(documentos);
    }

    /// <summary>
    /// Mayor embebido de las subcuentas de un tercero, cada una con su papel (Cliente, Acreedor…): el mismo control y la misma sesión que
    /// el completo, con el panel de esas subcuentas en lugar de las recientes.
    /// </summary>
    public FrameworkElement CrearEmbebido(IReadOnlyList<(string Codigo, string Papel)> cuentas)
    {
        var papeles = cuentas.GroupBy(c => c.Codigo).ToDictionary(g => g.Key, g => string.Join(" y ", g.Select(c => c.Papel).Distinct()));
        var vm = new MayorVM(contexto, dialogos, anfitrion.Avisar, cuentas.Select(c => c.Codigo).Distinct().ToList(), papeles: papeles)
        {
            AbrirEnMayor = c => Abrir(c),
            BuscarEnMayor = BuscarFacturas,
        };
        Conectar(vm);
        return new PantallaMayor { DataContext = vm };
    }
}
