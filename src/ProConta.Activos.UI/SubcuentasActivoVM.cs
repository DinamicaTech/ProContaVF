using System.Windows.Input;
using ProConta.Activos.Subcuentas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Modelos;

namespace ProConta.Activos.UI;

/// <summary>
/// Formulario de subcuentas de un activo (activos 2026-11-28 20:07): al terminar el alta y en «Generar las que falten…» de la ficha, una fila por cada
/// línea de la plantilla sin subcuenta, con «Crear nueva» (por defecto), «Usar una que ya existe» (con el buscador de subcuentas filtrado por la cuenta
/// del prefijo de la línea) o «No crear». Los demás cambios de la propuesta (dar de alta en el ejercicio, renombrar) se listan aparte y se hacen siempre.
/// </summary>
public sealed class SubcuentasActivoVM : ModeloVista
{
    private readonly ContextoActivos _ctx;
    private string _errores = "";

    public SubcuentasActivoVM(ContextoActivos ctx, int idActivo, string titulo, IReadOnlyList<OperacionSubcuenta> propuesta)
    {
        _ctx = ctx;
        IdActivo = idActivo;
        Titulo = titulo;
        Filas = propuesta.Where(o => o.Accion == AccionSubcuenta.Crear).Select(o => new FilaEleccionSubcuentaVM(this, o)).ToList();
        Otros = propuesta.Where(o => o.Accion != AccionSubcuenta.Crear).Select(o => o.Texto).ToList();
        AceptarCommand = new ComandoDelegado(Aceptar);
    }

    public int IdActivo { get; }
    public string Titulo { get; }
    public IReadOnlyList<FilaEleccionSubcuentaVM> Filas { get; }
    public IReadOnlyList<string> Otros { get; }
    public bool HayFilas => Filas.Count > 0;
    public bool HayOtros => Otros.Count > 0;
    public ICommand AceptarCommand { get; }

    /// <summary>Si se puede buscar una subcuenta existente (el contenedor ha conectado el buscador de cuentas).</summary>
    public bool PuedeBuscar => _ctx.ElegirSubcuenta is not null;

    public string Explicacion =>
        $"Cada línea de la plantilla de su tipo necesita una subcuenta en el ejercicio {_ctx.Trabajo.Ejercicio}. Por defecto se crea una nueva con el siguiente " +
        "código libre; si ya tienes una (por ejemplo, la 572 del banco), pulsa «Buscar…» y elígela: se enlaza al activo y conserva su nombre. " +
        "«No crear» deja la línea sin subcuenta y no vuelve a contarla como que falta.";

    public string Errores { get => _errores; private set { if (Fijar(ref _errores, value)) Avisar(nameof(HayErrores)); } }
    public bool HayErrores => _errores.Length > 0;

    /// <summary>Lo lanza el VM al aceptar sin errores: la ventana se cierra aceptando.</summary>
    public event EventHandler? Aceptado;

    /// <summary>Lo elegido en cada fila, como lo recibe el servicio.</summary>
    public IReadOnlyList<DecisionSubcuenta> Decisiones() =>
        Filas.Select(f => new DecisionSubcuenta(IdActivo, f.Operacion.Linea.IdPlantilla, f.Eleccion, f.Eleccion == EleccionSubcuenta.Usar ? f.Elegida?.IdIdentidadContable : null)).ToList();

    /// <summary>Errores antes de aceptar: una fila con «Usar una que ya existe» sin subcuenta elegida.</summary>
    public IReadOnlyList<string> ErroresDecisiones() =>
        Filas.Where(f => f.Eleccion == EleccionSubcuenta.Usar && f.Elegida is null)
            .Select(f => $"«{f.Nombre}»: pulsa «Buscar…» y elige la subcuenta que ya existe, o cambia a «Crear nueva» o «No crear».").ToList();

    private void Aceptar()
    {
        var errores = ErroresDecisiones();
        Errores = string.Join(Environment.NewLine, errores.Select(e => "· " + e));
        if (errores.Count == 0) Aceptado?.Invoke(this, EventArgs.Empty);
    }

    internal async Task BuscarAsync(FilaEleccionSubcuentaVM fila)
    {
        if (_ctx.ElegirSubcuenta is not { } elegir) return;
        var linea = fila.Operacion.Linea;
        // Se filtra por la cuenta de tres cifras del prefijo (572 de 5720): así salen todas las del banco; la casilla del buscador quita el filtro.
        var cuenta = linea.Prefijo.Length > 3 ? linea.Prefijo[..3] : linea.Prefijo;
        var elegida = elegir(_ctx.Trabajo, cuenta, $"Subcuenta para «{fila.Nombre}»");
        if (elegida is null) return;
        IReadOnlyList<string> otros;
        try { otros = await _ctx.Servicio.OtrosActivosConSubcuentaAsync(_ctx.Trabajo, elegida.IdIdentidadContable, IdActivo); }
        catch (Exception) { otros = []; } // sin el aviso, la elección sigue valiendo
        fila.Elegir(elegida, otros);
    }
}

/// <summary>Una línea de la plantilla sin subcuenta en el formulario de subcuentas: qué hacer con ella.</summary>
public sealed class FilaEleccionSubcuentaVM : ModeloVista
{
    public static readonly IReadOnlyList<string> Opciones = ["Crear nueva", "Usar una que ya existe", "No crear"];

    private readonly SubcuentasActivoVM _padre;
    private EleccionSubcuenta _eleccion;

    public FilaEleccionSubcuentaVM(SubcuentasActivoVM padre, OperacionSubcuenta operacion)
    {
        _padre = padre;
        Operacion = operacion;
        _eleccion = operacion.Omitida ? EleccionSubcuenta.NoCrear : EleccionSubcuenta.Crear;
        BuscarCommand = new ComandoDelegado(() => _ = _padre.BuscarAsync(this), () => _padre.PuedeBuscar);
    }

    public OperacionSubcuenta Operacion { get; }
    public SubcuentaElegida? Elegida { get; private set; }
    public string Nombre => Operacion.NombreNuevo;
    public string Prefijo => Operacion.Linea.Prefijo;
    public string Ayuda => (Operacion.Linea.Descripcion is { Length: > 0 } d ? d + ". " : "") +
                           $"Una subcuenta nueva tomaría el siguiente código libre tras el {Prefijo}.";
    public ICommand BuscarCommand { get; }

    public IReadOnlyList<string> OpcionesEleccion => Opciones;

    /// <summary>Índice de la opción elegida en <see cref="Opciones"/> (lo que enlaza el desplegable).</summary>
    public int IndiceEleccion
    {
        get => (int)_eleccion;
        set => Eleccion = (EleccionSubcuenta)Math.Clamp(value, 0, 2);
    }

    public EleccionSubcuenta Eleccion
    {
        get => _eleccion;
        set
        {
            if (!Fijar(ref _eleccion, value)) return;
            Avisar(nameof(IndiceEleccion), nameof(Resultado), nameof(Aviso), nameof(HayAviso));
        }
    }

    /// <summary>Qué quedará: el código de la nueva, la elegida o nada.</summary>
    public string Resultado => _eleccion switch
    {
        EleccionSubcuenta.Usar => Elegida is { } e ? $"{e.Codigo} {e.Nombre}" : "Pulsa «Buscar…» para elegirla",
        EleccionSubcuenta.NoCrear => "Sin subcuenta",
        _ => $"Nueva {Prefijo}… «{Nombre}»",
    };

    private IReadOnlyList<string> _otros = [];

    /// <summary>Aviso si la elegida ya es de otro activo: sus gastos e ingresos contarían en los dos.</summary>
    public string Aviso => _eleccion == EleccionSubcuenta.Usar && _otros.Count > 0
        ? $"Ya es de {string.Join(", ", _otros)}: sus gastos e ingresos contarán también en este activo."
        : "";
    public bool HayAviso => Aviso.Length > 0;

    internal void Elegir(SubcuentaElegida elegida, IReadOnlyList<string> otros)
    {
        Elegida = elegida;
        _otros = otros;
        Avisar(nameof(Elegida));
        if (_eleccion != EleccionSubcuenta.Usar) Eleccion = EleccionSubcuenta.Usar;
        else Avisar(nameof(Resultado), nameof(Aviso), nameof(HayAviso));
    }
}
