using System.Windows.Input;
using ProConta.Contabilidad.Mayor.Numeracion;
using ProConta.Contabilidad.UI.Liquidacion;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Contabilidad.UI.NumeracionFacturas;

/// <summary>Contexto de la pantalla Numerar facturas y lo que abre fuera de ella.</summary>
public sealed record ContextoNumeracionFacturas(ServicioNumeracionFacturas Servicio, string IdSociedad, int EjercicioTrabajo, string RazonSocial, Actor Actor, Action<string> Avisar)
{
    /// <summary>Abre el Mayor de unas subcuentas.</summary>
    public Action<IReadOnlyList<string>>? AbrirMayor { get; init; }
    /// <summary>Lo llama la pantalla después de grabar (para refrescar el Mayor abierto).</summary>
    public Action? Cambiada { get; init; }
}

/// <summary>Un número que se va a poner.</summary>
public sealed class FilaNumeroVM(FilaNumeracion datos)
{
    public FilaNumeracion Datos { get; } = datos;
    public string Cuenta => Datos.Subcuenta;
    public string Nombre => Datos.Nombre;
    public string Fecha => Formatos.Fecha(Datos.Fecha);
    public string Importe => Formatos.Importe(Datos.Importe);
    public string Numero => Datos.Numero;
    public string Como => Datos.Como;
    public string FechaFactura => Datos.FechaFactura is { } f ? Formatos.Fecha(f) : "";
    public string Concepto => Datos.ConceptoBanco ?? "";
}

/// <summary>Un número ya puesto que no cuadra.</summary>
public sealed class FilaIncoherenciaVM(FilaIncoherencia datos)
{
    public FilaIncoherencia Datos { get; } = datos;
    public string Cuenta => Datos.Subcuenta;
    public string Nombre => Datos.Nombre;
    public string Fecha => Formatos.Fecha(Datos.Fecha);
    public string Importe => Formatos.Importe(Datos.Importe);
    public string Numero => Datos.Numero;
    public string Motivo => Datos.Motivo;
}

/// <summary>
/// Pantalla Contabilidad › Numerar facturas (contabilidad/procesos/numerar-facturas): pone el número de la factura a los cobros y pagos sin
/// número de las subcuentas 40, 41 y 43 (todas, o las del Mayor desde el que se abre) cuando no hay duda, y enseña los números ya puestos que
/// no cuadran para revisarlos a mano. Enseña antes lo que pone y graba exactamente eso con el botón del pie. No hace asientos.
/// </summary>
public sealed class NumeracionFacturasVM : ModeloVista, IPestanaTrabajo
{
    private readonly ContextoNumeracionFacturas _ctx;
    private readonly IDialogosLiquidacionIva _dialogos;
    private readonly Action? _alCerrar;
    private object? _vista;
    private bool _ocupado;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private PropuestaNumeracion? _propuesta;
    private IReadOnlyList<string>? _cuentas;

    public NumeracionFacturasVM(ContextoNumeracionFacturas ctx, IDialogosLiquidacionIva dialogos, Action? alCerrar = null)
    {
        _ctx = ctx;
        _dialogos = dialogos;
        _alCerrar = alCerrar;
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !_ocupado);
        GrabarCommand = new ComandoDelegado(() => _ = GrabarAsync(), () => !_ocupado && PorQueNoGrabar is null);
        TodasCommand = new ComandoDelegado(() => { Cuentas = null; _ = CargarAsync(); }, () => !_ocupado && _cuentas is not null);
        MayorCommand = new ComandoDelegado(p => { if (CuentaDe(p) is { } c) _ctx.AbrirMayor?.Invoke([c]); }, p => _ctx.AbrirMayor is not null && CuentaDe(p) is not null);
    }

    private static string? CuentaDe(object? p) => p switch { FilaNumeroVM f => f.Cuenta, FilaIncoherenciaVM i => i.Cuenta, _ => null };

    // ---------- pestaña ----------
    public string Titulo => "Conciliar N43 con facturas";
    public string Ayuda => $"Conciliar N43 con facturas de {_ctx.RazonSocial} · {_ctx.EjercicioTrabajo}";
    public string Icono => "book";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new PantallaNumeracionFacturas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    void IPestanaTrabajo.Descartar() { }
    public void AlCerrar() => _alCerrar?.Invoke();

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand GrabarCommand { get; }
    public ICommand TodasCommand { get; }
    public ICommand MayorCommand { get; }

    // ---------- estado ----------
    /// <summary>Subcuentas o códigos cortos a numerar; null, todas las 40, 41 y 43.</summary>
    public IReadOnlyList<string>? Cuentas
    {
        get => _cuentas;
        set { _cuentas = value is { Count: > 0 } ? value : null; Avisar(nameof(Cuentas), nameof(TextoAlcance), nameof(VerTodas)); CommandManager.InvalidateRequerySuggested(); }
    }

    public string Subtitulo => $"{_ctx.RazonSocial} · cobros y pagos de {_ctx.EjercicioTrabajo - 1} y {_ctx.EjercicioTrabajo}";
    public string TextoAlcance => _cuentas is null ? "Todas las subcuentas 40, 41 y 43" : "Subcuentas del Mayor: " + string.Join(", ", _cuentas);
    public bool VerTodas => _cuentas is not null;
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    public PropuestaNumeracion? Propuesta
    {
        get => _propuesta;
        private set
        {
            _propuesta = value;
            Numeros = value?.Numeros.Select(n => new FilaNumeroVM(n)).ToList() ?? [];
            Incoherencias = value?.Incoherencias.Select(n => new FilaIncoherenciaVM(n)).ToList() ?? [];
            Avisar(nameof(Propuesta), nameof(Numeros), nameof(Incoherencias), nameof(Resumen), nameof(HayNumeros), nameof(SinNumeros), nameof(HayIncoherencias),
                nameof(TituloIncoherencias), nameof(PorQueNoGrabar), nameof(AltoNumeros), nameof(AltoIncoherencias));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public IReadOnlyList<FilaNumeroVM> Numeros { get; private set; } = [];
    public IReadOnlyList<FilaIncoherenciaVM> Incoherencias { get; private set; } = [];
    public bool HayNumeros => Numeros.Count > 0;
    public bool SinNumeros => _propuesta is not null && Numeros.Count == 0;
    public bool HayIncoherencias => Incoherencias.Count > 0;

    /// <summary>
    /// Alto de cada tabla: la que no tiene filas no ocupa sitio y, si las dos tienen, se reparten el alto según sus filas
    /// (cada una, al menos una cuarta parte), para no dejar zonas vacías (propietario 2026-12-10 13:06).
    /// </summary>
    public System.Windows.GridLength AltoNumeros => Alto(Numeros.Count, Incoherencias.Count);
    public System.Windows.GridLength AltoIncoherencias => Alto(Incoherencias.Count, Numeros.Count);

    private static System.Windows.GridLength Alto(int filas, int otras)
    {
        if (filas == 0) return System.Windows.GridLength.Auto;
        if (otras == 0) return new(1, System.Windows.GridUnitType.Star);
        var parte = Math.Clamp((double)filas / (filas + otras), 0.25, 0.75);
        return new(parte, System.Windows.GridUnitType.Star);
    }
    public string TituloIncoherencias => $"Números ya puestos que no cuadran ({Formatos.Recuento(Incoherencias.Count)}): no se cambian, revísalos en el Mayor";

    public string Resumen => _propuesta is not { } p ? ""
        : $"Se ponen {Formatos.Plural(p.Numeros.Count, "número", "números")} · {Formatos.Recuento(p.EnBlanco)} en blanco por dudosos · {Formatos.Plural(p.Subcuentas, "subcuenta", "subcuentas")}";

    public string? PorQueNoGrabar =>
        _propuesta is null ? "Espera a que se calcule la propuesta."
        : Numeros.Count == 0 ? "No hay ningún número que poner sin dudas."
        : null;

    // ---------- carga ----------
    public async Task CargarAsync()
    {
        try
        {
            if (_propuesta is null) Estado = EstadoVista.Cargando;
            Ocupado = true;
            Propuesta = await _ctx.Servicio.ProponerAsync(_ctx.IdSociedad, _ctx.EjercicioTrabajo, _cuentas);
            Estado = EstadoVista.Contenido;
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = FallosLectura.Leer(ex, "leer los apuntes de las subcuentas 40, 41 y 43 y sus facturas");
        }
        finally { Ocupado = false; }
    }

    private async Task GrabarAsync()
    {
        if (_propuesta is not { } p || PorQueNoGrabar is not null) return;
        var detalles = new List<string>
        {
            $"Se pone el número de la factura a {Formatos.Plural(p.Numeros.Count, "cobro o pago", "cobros y pagos")} que no lo tienen, con la marca de numeración automática.",
            "Un número que ya está puesto, o que alguien puso o borró a mano, no se toca nunca.",
            "No se hace ningún asiento. Cada número queda en el historial del apunte.",
        };
        if (_dialogos.Preguntar("Conciliar N43 con facturas", "Se graban exactamente los números de la tabla.", detalles,
                new OpcionMensaje("Poner los números", "Graba los números de la tabla", Principal: true), new OpcionMensaje("Cancelar", "No graba nada", Cancelar: true)) != 0)
            return;
        Ocupado = true;
        try
        {
            var r = await _ctx.Servicio.GrabarAsync(p, _ctx.Actor);
            if (!r.EsCorrecto) _dialogos.MostrarErrores("No se han puesto los números", r.Errores);
            else
            {
                _ctx.Avisar($"Numeración de facturas: {Formatos.Plural(r.Valor, "número puesto", "números puestos")}.");
                _ctx.Cambiada?.Invoke();
            }
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se han puesto los números", [FallosLectura.Grabar(ex, "NumeracionFacturas.Grabar", "No he podido poner los números de factura: no se ha grabado nada.", "Pulsa Actualizar (F5) y vuelve a intentarlo. Si se repite, pulsa «Copiar» en este aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }
}
