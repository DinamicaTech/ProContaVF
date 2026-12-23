using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Importacion;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Tipo de fila de la lista de extractos de una cuenta.</summary>
public enum TipoFilaExtracto { Lote, Pendiente, Hueco }

/// <summary>
/// Fila de la lista de extractos de la cuenta elegida (norma43/bancos 2026-12-13 13:49): un lote importado (o revertido), un fichero de la
/// carpeta de bancos sin importar, o un hueco entre dos extractos cuyos saldos no casan.
/// </summary>
public sealed class FilaExtractoVM : ModeloVista
{
    private FilaExtractoVM(TipoFilaExtracto tipo, DateTime desde, DateTime hasta) { Tipo = tipo; Desde = desde; Hasta = hasta; }

    public static FilaExtractoVM DeLote(FilaLoteVM lote, decimal? saldoInicial, decimal? saldoFinal) =>
        new(TipoFilaExtracto.Lote, lote.Datos.Desde, lote.Datos.Hasta) { Lote = lote, SaldoInicialValor = saldoInicial, SaldoFinalValor = saldoFinal };

    public static FilaExtractoVM DePendiente(FicheroCarpetaN43 f, int idCuenta)
    {
        var e = f.Extractos.Where(x => x.IdCuentaBancaria == idCuenta).ToList();
        return new(TipoFilaExtracto.Pendiente, e.Min(x => x.Desde), e.Max(x => x.Hasta))
        {
            Fichero = f, SaldoInicialValor = e.OrderBy(x => x.Desde).First().SaldoInicial, SaldoFinalValor = e.OrderBy(x => x.Hasta).Last().SaldoFinal,
            MovimientosValor = e.Sum(x => x.Movimientos),
        };
    }

    public static FilaExtractoVM DeHueco(HuecoExtractosN43 h) => new(TipoFilaExtracto.Hueco, h.Desde, h.Hasta) { Hueco = h };

    public TipoFilaExtracto Tipo { get; }
    public DateTime Desde { get; }
    public DateTime Hasta { get; }
    public FilaLoteVM? Lote { get; private init; }
    public FicheroCarpetaN43? Fichero { get; private init; }
    public HuecoExtractosN43? Hueco { get; private init; }
    private decimal? SaldoInicialValor { get; init; }
    private decimal? SaldoFinalValor { get; init; }
    private int? MovimientosValor { get; init; }

    public bool EsHueco => Tipo == TipoFilaExtracto.Hueco;
    public bool EsPendiente => Tipo == TipoFilaExtracto.Pendiente;
    public bool Revertido => Lote?.Revertido == true;
    public string Periodo => $"{Formatos.Fecha(Desde)} – {Formatos.Fecha(Hasta)}";
    public DateTime PeriodoOrden => Hasta;
    public string Situacion => Tipo switch
    {
        TipoFilaExtracto.Hueco => "Hueco",
        TipoFilaExtracto.Pendiente => "Pendiente",
        _ => Lote!.Estado,
    };
    public string AyudaSituacion => Tipo switch
    {
        TipoFilaExtracto.Hueco => Hueco!.Texto,
        TipoFilaExtracto.Pendiente => $"Está en la carpeta de bancos y no se ha importado: {Fichero!.Detalle} Clic derecho › «Importar este fichero», o «Importar pendientes» en la cabecera",
        _ => Lote!.AyudaEstado,
    };
    public string NombreFichero => Tipo switch
    {
        TipoFilaExtracto.Hueco => Hueco!.Texto,
        TipoFilaExtracto.Pendiente => Fichero!.RutaRelativa,
        _ => Lote!.Fichero,
    };
    public string Origen => Tipo switch { TipoFilaExtracto.Lote => Lote!.Origen, TipoFilaExtracto.Pendiente => "Carpeta de bancos", _ => "" };
    public string Movimientos => Tipo switch
    {
        TipoFilaExtracto.Lote => Lote!.Movimientos,
        TipoFilaExtracto.Pendiente => Formatos.Recuento(MovimientosValor ?? 0),
        _ => "",
    };
    public int MovimientosOrden => Lote?.MovimientosOrden ?? MovimientosValor ?? 0;
    public string SaldoInicial => Tipo == TipoFilaExtracto.Hueco ? Formatos.Importe(Hueco!.SaldoInicialSiguiente) : SaldoInicialValor is decimal s ? Formatos.Importe(s) : "";
    public string SaldoFinal => Tipo == TipoFilaExtracto.Hueco ? Formatos.Importe(Hueco!.SaldoFinalAnterior) : SaldoFinalValor is decimal s ? Formatos.Importe(s) : "";
    public string Avisos => Lote?.Avisos ?? "";
    public string Importado => Tipo == TipoFilaExtracto.Lote ? Lote!.Importado : "";
    public DateTime ImportadoOrden => Lote?.ImportadoOrden ?? DateTime.MaxValue;
}

/// <summary>Fila de la vista «Carpeta de bancos»: un fichero de la carpeta con su situación.</summary>
public sealed class FilaFicheroVM(FicheroCarpetaN43 f, IReadOnlyDictionary<int, string> cuentas) : ModeloVista
{
    public FicheroCarpetaN43 Datos { get; } = f;
    public string Fichero => Datos.RutaRelativa;
    public string Situacion => Datos.Situacion switch
    {
        SituacionFicheroN43.Pendiente => "Pendiente",
        SituacionFicheroN43.CuentaNueva => "Cuenta nueva",
        SituacionFicheroN43.Importado => "Importado",
        SituacionFicheroN43.Repetido => "Repetido",
        SituacionFicheroN43.Solape => "Se solapa",
        SituacionFicheroN43.OtraSociedad => "Otra sociedad",
        SituacionFicheroN43.Ilegible => "No se puede leer",
        _ => "No es N43",
    };
    public bool Pendiente => Datos.Pendiente;
    public bool ConAviso => Datos.ConAviso;
    public bool Importado => Datos.Situacion == SituacionFicheroN43.Importado;
    public string Banco => string.Join(", ", Datos.Extractos.Select(e => e.IdCuentaBancaria is int id && cuentas.TryGetValue(id, out var n) ? n : e.Ccc).Distinct());
    public string Periodo => Datos.Desde is DateTime d && Datos.Hasta is DateTime h ? $"{Formatos.Fecha(d)} – {Formatos.Fecha(h)}" : "";
    public DateTime PeriodoOrden => Datos.Hasta ?? DateTime.MinValue;
    public string Movimientos => Datos.Extractos.Count == 0 ? "" : Formatos.Recuento(Datos.Movimientos);
    public int MovimientosOrden => Datos.Movimientos;
    public string Fecha => Datos.Modificado.ToString("dd/MM/yyyy HH:mm");
    public DateTime FechaOrden => Datos.Modificado;
    public string Detalle => Datos.Detalle;
}

/// <summary>Mes del ejercicio en la tira de cobertura de la cuenta elegida.</summary>
public sealed record MesCoberturaVM(string Nombre, CoberturaMesN43 Estado, string Ayuda);

/// <summary>Fichero pendiente en el diálogo «Importar pendientes»: marcado por defecto.</summary>
public sealed class PendienteImportarVM(FicheroCarpetaN43 f, string descripcion, string? nota) : ModeloVista
{
    private bool _marcado = true;
    public FicheroCarpetaN43 Fichero { get; } = f;
    public string Nombre => Fichero.RutaRelativa;
    public string Descripcion { get; } = descripcion;
    public string? Nota { get; } = nota;
    public string Movimientos => Formatos.Plural(Fichero.Movimientos, "movimiento", "movimientos");
    public bool Marcado { get => _marcado; set => Fijar(ref _marcado, value); }
}

/// <summary>Filtros de la vista «Carpeta de bancos».</summary>
public enum FiltroCarpetaBancos { Pendientes, Importados, ConAviso, Todos }

/// <summary>
/// Carpeta de bancos en la pantalla Bancos (norma43/bancos 2026-12-13 13:49): la franja con la carpeta del ejercicio, el aviso de ficheros sin
/// importar y de huecos entre extractos, «Importar pendientes», las columnas «Importado hasta», «Pendientes» y «Huecos» de las cuentas, la tira
/// de meses y la lista de extractos con pendientes y huecos de la cuenta elegida, y la vista de todos los ficheros de la carpeta.
/// </summary>
public sealed partial class BancosVM
{
    private static readonly string[] NombresMes = ["Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Sep", "Oct", "Nov", "Dic"];

    private CarpetaBancosN43? _carpeta;
    private BarridoCarpetaN43? _barrido;
    private bool _barriendo;
    private CancellationTokenSource? _cancelarBarrido;
    private bool _verCarpeta;
    private FiltroCarpetaBancos _filtro = FiltroCarpetaBancos.Pendientes;
    private FilaExtractoVM? _fila;
    private FilaFicheroVM? _ficheroCarpeta;
    private IReadOnlyList<MesCoberturaVM> _meses = [];

    private void IniciarCarpeta(CarpetaBancosN43? carpeta)
    {
        _carpeta = carpeta;
        ImportarPendientesCommand = new ComandoDelegado(() => _ = ImportarPendientesAsync(), () => !_ocupado && !_barriendo && PendientesTotal > 0);
        ComprobarCarpetaCommand = new ComandoDelegado(() => _ = BarrerAsync(), () => _carpeta is not null && !_barriendo && !_ocupado);
        AbrirCarpetaCommand = new ComandoDelegado(() => { if (_barrido?.Carpeta is { } c) _dialogos.AbrirCarpeta(c); }, () => _barrido?.Carpeta is { } c && Directory.Exists(c));
        CambiarCarpetaCommand = new ComandoDelegado(() => _contexto.EditarCarpeta?.Invoke(), () => _contexto.EditarCarpeta is not null);
        VerPendientesCommand = new ComandoDelegado(() => { Filtro = FiltroCarpetaBancos.Pendientes; VerCarpeta = true; });
        VerCuentaCommand = new ComandoDelegado(() => VerCarpeta = false);
        VerCarpetaCommand = new ComandoDelegado(() => VerCarpeta = true);
        ImportarSeleccionadoCommand = new ComandoDelegado(() => _ = ImportarSeleccionadoAsync(), () => !_ocupado && !_barriendo && FicheroSeleccionado is { Pendiente: true });
        AbrirFicheroCarpetaCommand = new ComandoDelegado(() => { if (FicheroSeleccionado is { } f) _dialogos.AbrirArchivo(f.Ruta); }, () => FicheroSeleccionado is { } f && File.Exists(f.Ruta));
        AbrirSuCarpetaCommand = new ComandoDelegado(() => { if (FicheroSeleccionado is { } f) _dialogos.AbrirCarpeta(Path.GetDirectoryName(f.Ruta)!); },
            () => FicheroSeleccionado is { } f && File.Exists(f.Ruta));
        FiltrarCommand = new ComandoDelegado(p => { if (p is FiltroCarpetaBancos f) Filtro = f; else if (p is string t && Enum.TryParse<FiltroCarpetaBancos>(t, out var x)) Filtro = x; });
    }

    // ---------- comandos ----------

    /// <summary>«Importar pendientes (n)»: elige en una lista con casillas los ficheros de la carpeta sin importar y los importa por cuenta y fecha.</summary>
    public ICommand ImportarPendientesCommand { get; private set; } = null!;
    /// <summary>«Comprobar carpeta»: vuelve a revisar la carpeta de bancos (también se hace al abrir la pantalla y al actualizar).</summary>
    public ICommand ComprobarCarpetaCommand { get; private set; } = null!;
    public ICommand AbrirCarpetaCommand { get; private set; } = null!;
    /// <summary>«Cambiar…»: abre el ejercicio en Parámetros y tablas, donde está «Carpeta de bancos».</summary>
    public ICommand CambiarCarpetaCommand { get; private set; } = null!;
    public ICommand VerPendientesCommand { get; private set; } = null!;
    public ICommand VerCuentaCommand { get; private set; } = null!;
    public ICommand VerCarpetaCommand { get; private set; } = null!;
    /// <summary>«Importar este fichero» del menú contextual (fila pendiente de la cuenta o de la carpeta).</summary>
    public ICommand ImportarSeleccionadoCommand { get; private set; } = null!;
    /// <summary>«Abrir el fichero» de un fichero de la carpeta (en la lista de la cuenta, el de un lote es «Abrir el fichero original»).</summary>
    public ICommand AbrirFicheroCarpetaCommand { get; private set; } = null!;
    public ICommand AbrirSuCarpetaCommand { get; private set; } = null!;
    public ICommand FiltrarCommand { get; private set; } = null!;

    // ---------- franja de la carpeta y aviso ----------

    /// <summary>Si la aplicación da la carpeta de bancos (sin ella, la pantalla es la de antes).</summary>
    public bool HayCarpeta => _carpeta is not null;
    public BarridoCarpetaN43? Barrido => _barrido;
    public string RutaCarpeta => _barrido?.Carpeta ?? (_barriendo ? "Revisando…" : "");
    public string ProblemaCarpeta => _barrido?.Problema ?? "";
    public bool HayProblemaCarpeta => !string.IsNullOrEmpty(_barrido?.Problema);
    public bool Barriendo { get => _barriendo; private set { if (Fijar(ref _barriendo, value)) { Avisar(nameof(UltimaComprobacion), nameof(RutaCarpeta)); CommandManager.InvalidateRequerySuggested(); } } }
    public string UltimaComprobacion => _barriendo ? "Revisando la carpeta…" : _barrido is { } b ? $"Última comprobación: {b.Hecho:HH:mm}" : "";
    public int PendientesTotal => _barrido?.Pendientes.Count ?? 0;
    public bool HayPendientes => PendientesTotal > 0;
    public int HuecosTotal => _barrido?.Huecos.Count ?? 0;
    public string TextoImportarPendientes => PendientesTotal > 0 ? $"Importar pendientes ({PendientesTotal})" : "Importar pendientes";
    public bool HayAviso => _barrido is not null && _barrido.Problema is null;
    public bool TodoAlDia => HayAviso && PendientesTotal == 0 && HuecosTotal == 0;
    public string TextoAviso
    {
        get
        {
            if (_barrido is not { Problema: null } b) return "";
            if (TodoAlDia) return "Todo al día: no hay ficheros sin importar en la carpeta de bancos ni huecos entre extractos este ejercicio.";
            var partes = new List<string>
            {
                PendientesTotal > 0 ? $"{Formatos.Plural(PendientesTotal, "fichero", "ficheros")} de la carpeta sin importar" : "Ningún fichero pendiente en la carpeta",
            };
            if (HuecosTotal > 0) partes.Add(Formatos.Plural(HuecosTotal, "hueco", "huecos") + " entre extractos");
            var faltan = b.Huecos.Where(h => h.Cubren.Count == 0).Select(h => $"{NombreCuenta(h.IdCuentaBancaria)} del {Formatos.Fecha(h.Desde)} al {Formatos.Fecha(h.Hasta)}").ToList();
            if (faltan.Count > 0) partes.Add("falta descargar del banco: " + string.Join("; ", faltan));
            var conAviso = b.Ficheros.Count(f => f.ConAviso && !f.Pendiente);
            if (conAviso > 0) partes.Add($"{Formatos.Plural(conAviso, "fichero", "ficheros")} con aviso");
            return string.Join(" · ", partes);
        }
    }

    private string NombreCuenta(int id) => Cuentas.FirstOrDefault(c => c.Id == id) is { } c ? (c.Nombre.Length > 0 ? c.Nombre : c.Ccc) : $"cuenta {id}";

    // ---------- extractos de la cuenta y carpeta ----------

    /// <summary>Lista de la cuenta elegida: lotes, pendientes de la carpeta y huecos, del más reciente al más antiguo.</summary>
    public ObservableCollection<FilaExtractoVM> Filas { get; } = [];
    public ObservableCollection<FilaFicheroVM> FicherosCarpeta { get; } = [];

    public FilaExtractoVM? Fila
    {
        get => _fila;
        set
        {
            if (!Fijar(ref _fila, value)) return;
            Lote = value?.Lote;
            Avisar(nameof(HayFila), nameof(TituloDetalle), nameof(DetalleFila), nameof(FilaEsLote), nameof(FicheroSeleccionado));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public FilaFicheroVM? FicheroCarpeta
    {
        get => _ficheroCarpeta;
        set
        {
            if (!Fijar(ref _ficheroCarpeta, value)) return;
            Avisar(nameof(FicheroSeleccionado), nameof(HayFila), nameof(TituloDetalle), nameof(DetalleFila));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>El fichero de la carpeta elegido en la vista que se ve (pendiente de la cuenta o cualquiera de la carpeta).</summary>
    public FicheroCarpetaN43? FicheroSeleccionado => _verCarpeta ? _ficheroCarpeta?.Datos : _fila?.Fichero;

    public bool HayFila => _verCarpeta ? _ficheroCarpeta is not null : _fila is not null;
    /// <summary>El detalle es el de un lote importado (con sus incidencias de lectura).</summary>
    public bool FilaEsLote => !_verCarpeta && _fila?.Tipo == TipoFilaExtracto.Lote;
    public string TituloDetalle => _verCarpeta ? _ficheroCarpeta?.Datos.Nombre ?? "" : _fila?.Tipo switch
    {
        TipoFilaExtracto.Lote => _fila.Lote!.Fichero,
        TipoFilaExtracto.Pendiente => _fila.Fichero!.Nombre,
        TipoFilaExtracto.Hueco => "Hueco entre extractos",
        _ => "",
    };
    public string DetalleFila => _verCarpeta ? DetalleFichero(_ficheroCarpeta) : _fila?.Tipo switch
    {
        TipoFilaExtracto.Lote => DetalleLote,
        TipoFilaExtracto.Pendiente => string.Join("\n", new[]
        {
            "Pendiente de importar",
            $"Periodo de esta cuenta: {_fila.Periodo}",
            $"{_fila.Movimientos} movimientos · saldo inicial {_fila.SaldoInicial} · saldo final {_fila.SaldoFinal}",
            $"Fichero: {_fila.Fichero!.Ruta}",
            _fila.Fichero.Detalle,
        }),
        TipoFilaExtracto.Hueco => _fila.Hueco!.Texto + $"\nExtracto anterior: {_fila.Hueco.FicheroAnterior}\nExtracto siguiente: {_fila.Hueco.FicheroSiguiente}",
        _ => "",
    };

    private static string DetalleFichero(FilaFicheroVM? f) => f is null ? "" : string.Join("\n", new[]
    {
        $"{f.Situacion} · {f.Datos.Detalle}",
        f.Banco.Length > 0 ? $"Cuenta: {f.Banco}" : "",
        f.Periodo.Length > 0 ? $"Periodo: {f.Periodo} · {f.Movimientos} movimientos" : "",
        $"Fichero: {f.Datos.Ruta}",
        $"Modificado el {f.Fecha}",
    }.Where(t => t.Length > 0));

    /// <summary>Si abajo se ven todos los ficheros de la carpeta en vez de los extractos de la cuenta elegida.</summary>
    public bool VerCarpeta
    {
        get => _verCarpeta;
        set
        {
            if (!Fijar(ref _verCarpeta, value)) return;
            Avisar(nameof(VerCuenta), nameof(FicheroSeleccionado), nameof(TituloAbajo), nameof(HayFila), nameof(FilaEsLote), nameof(TituloDetalle), nameof(DetalleFila), nameof(SinFicherosFiltrados));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool VerCuenta { get => !_verCarpeta; set => VerCarpeta = !value; }
    public string TituloAbajo => _verCarpeta ? "Ficheros de la carpeta de bancos" : TituloLotes;

    public FiltroCarpetaBancos Filtro
    {
        get => _filtro;
        set { if (Fijar(ref _filtro, value)) { RellenarCarpeta(); Avisar(nameof(FiltroPendientes), nameof(FiltroImportados), nameof(FiltroConAviso), nameof(FiltroTodos)); } }
    }
    public bool FiltroPendientes { get => _filtro == FiltroCarpetaBancos.Pendientes; set { if (value) Filtro = FiltroCarpetaBancos.Pendientes; } }
    public bool FiltroImportados { get => _filtro == FiltroCarpetaBancos.Importados; set { if (value) Filtro = FiltroCarpetaBancos.Importados; } }
    public bool FiltroConAviso { get => _filtro == FiltroCarpetaBancos.ConAviso; set { if (value) Filtro = FiltroCarpetaBancos.ConAviso; } }
    public bool FiltroTodos { get => _filtro == FiltroCarpetaBancos.Todos; set { if (value) Filtro = FiltroCarpetaBancos.Todos; } }
    public string TextoFiltroPendientes => $"Pendientes {Contar(FiltroCarpetaBancos.Pendientes)}";
    public string TextoFiltroImportados => $"Importados {Contar(FiltroCarpetaBancos.Importados)}";
    public string TextoFiltroConAviso => $"Con aviso {Contar(FiltroCarpetaBancos.ConAviso)}";
    public string TextoFiltroTodos => $"Todos {Contar(FiltroCarpetaBancos.Todos)}";
    public string ResumenCarpeta => _barrido is null ? "" :
        $"{Formatos.Plural(_barrido.Ficheros.Count, "fichero", "ficheros")} en la carpeta · {PendientesTotal} sin importar · se revisan también las subcarpetas";
    public bool SinFicherosFiltrados => _verCarpeta && _barrido is not null && FicherosCarpeta.Count == 0;

    /// <summary>Tira de los doce meses del ejercicio para la cuenta elegida.</summary>
    public IReadOnlyList<MesCoberturaVM> Meses { get => _meses; private set => Fijar(ref _meses, value); }

    private static bool Cumple(FicheroCarpetaN43 f, FiltroCarpetaBancos filtro) => filtro switch
    {
        FiltroCarpetaBancos.Pendientes => f.Pendiente,
        FiltroCarpetaBancos.Importados => f.Situacion is SituacionFicheroN43.Importado or SituacionFicheroN43.Repetido,
        FiltroCarpetaBancos.ConAviso => f.ConAviso,
        _ => true,
    };

    private int Contar(FiltroCarpetaBancos filtro) => _barrido?.Ficheros.Count(f => Cumple(f, filtro)) ?? 0;

    // ---------- barrido ----------

    /// <summary>Revisa la carpeta de bancos fuera del hilo de la pantalla y reparte el resultado (cuentas, lista de la cuenta, carpeta y aviso).</summary>
    public async Task BarrerAsync()
    {
        if (_carpeta is not { } carpeta) return;
        _cancelarBarrido?.Cancel();
        var cancelar = _cancelarBarrido = new CancellationTokenSource();
        Barriendo = true;
        try
        {
            var trabajo = _contexto.Trabajo;
            var b = await Task.Run(() => carpeta.BarrerAsync(trabajo, cancelar.Token), cancelar.Token);
            if (cancelar.IsCancellationRequested) return;
            _barrido = b;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            _barrido = new BarridoCarpetaN43(_barrido?.Carpeta, ErrorDeExcepcion.Texto(ex, "No he podido revisar la carpeta de bancos.",
                "Ha fallado la lectura de la carpeta o de la base de datos (unidad no disponible, conexión perdida o base de datos ocupada).",
                "Pulsa «Comprobar carpeta» para volver a intentarlo."), [], [], [], DateTime.Now);
            _contexto.RegistrarError?.Invoke(ex, "Bancos: revisar la carpeta de bancos");
        }
        finally
        {
            if (_cancelarBarrido == cancelar) Barriendo = false;
        }
        AplicarBarrido();
    }

    private void AplicarBarrido()
    {
        foreach (var c in Cuentas) c.Carpeta = _barrido is null ? null : new SituacionCarpetaCuenta(
            CarpetaBancosN43.ImportadoHasta(_barrido.Tramos, _barrido.Huecos, c.Id), _barrido.PendientesDe(c.Id).Count, _barrido.HuecosDe(c.Id));
        RellenarFilas();
        RellenarCarpeta();
        Avisar(nameof(Barrido), nameof(RutaCarpeta), nameof(ProblemaCarpeta), nameof(HayProblemaCarpeta), nameof(UltimaComprobacion), nameof(PendientesTotal),
            nameof(HuecosTotal), nameof(HayPendientes), nameof(TextoImportarPendientes), nameof(HayAviso), nameof(TodoAlDia), nameof(TextoAviso), nameof(ResumenCarpeta),
            nameof(TextoFiltroPendientes), nameof(TextoFiltroImportados), nameof(TextoFiltroConAviso), nameof(TextoFiltroTodos));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Lista de la cuenta elegida: sus lotes más los ficheros pendientes y los huecos del barrido, y la tira de meses.</summary>
    private void RellenarFilas()
    {
        var seleccion = _fila;
        Filas.Clear();
        if (_cuenta is not { } cuenta) { Fila = null; Meses = []; return; }
        var tramos = _barrido?.Tramos.Where(t => t.IdCuentaBancaria == cuenta.Id && t.Importado).ToList() ?? [];
        var filas = new List<FilaExtractoVM>();
        foreach (var l in Lotes)
        {
            var deLote = tramos.Where(t => t.IdLote == l.Id).ToList();
            filas.Add(FilaExtractoVM.DeLote(l, deLote.Count == 0 ? null : deLote.OrderBy(t => t.Desde).First().SaldoInicial,
                deLote.Count == 0 ? null : deLote.OrderBy(t => t.Hasta).Last().SaldoFinal));
        }
        if (_barrido is { } b)
        {
            filas.AddRange(b.PendientesDe(cuenta.Id).Select(f => FilaExtractoVM.DePendiente(f, cuenta.Id)));
            filas.AddRange(b.HuecosDe(cuenta.Id).Select(FilaExtractoVM.DeHueco));
        }
        // Del más reciente al más antiguo; un hueco va justo encima del extracto que lo precede.
        foreach (var f in filas.OrderByDescending(f => f.Hasta).ThenBy(f => f.EsHueco ? 0 : 1).ThenByDescending(f => f.Lote?.Id ?? 0)) Filas.Add(f);
        Fila = Filas.FirstOrDefault(f => seleccion is not null && f.Tipo == seleccion.Tipo && f.Lote?.Id == seleccion.Lote?.Id && f.Fichero?.Ruta == seleccion.Fichero?.Ruta &&
                f.Desde == seleccion.Desde) ?? Filas.FirstOrDefault(f => f.Lote is not null && f.Lote.Id == _lote?.Id) ?? Filas.FirstOrDefault();
        // Una cuenta virtual (norma43/bancos 2026-12-23 19:12) no tiene un extracto por mes: sin tira de meses.
        Meses = _barrido is null || cuenta.Datos.EsVirtual ? [] : CarpetaBancosN43.Cobertura(_barrido.Tramos, cuenta.Id, _contexto.Trabajo.Ejercicio, DateTime.Today)
            .Select((e, i) => new MesCoberturaVM(NombresMes[i], e, $"{NombresMes[i]} {_contexto.Trabajo.Ejercicio}: " + e switch
            {
                CoberturaMesN43.Importado => "todo el mes importado",
                CoberturaMesN43.Pendiente => "hay ficheros en la carpeta sin importar que lo cubren",
                CoberturaMesN43.Falta => "faltan extractos de este mes: ni importados ni en la carpeta",
                CoberturaMesN43.EnCurso => "mes en curso",
                _ => "sin extractos (antes del primero de la cuenta o aún no ha llegado)",
            })).ToList();
        Avisar(nameof(SinLotes));
    }

    private void RellenarCarpeta()
    {
        var ruta = _ficheroCarpeta?.Datos.Ruta;
        FicherosCarpeta.Clear();
        if (_barrido is { } b)
        {
            var nombres = Cuentas.ToDictionary(c => c.Id, c => c.Nombre.Length > 0 ? c.Nombre : c.Ccc);
            foreach (var f in b.Ficheros.Where(f => Cumple(f, _filtro)).OrderByDescending(f => f.Hasta ?? DateTime.MinValue).ThenBy(f => f.RutaRelativa))
                FicherosCarpeta.Add(new FilaFicheroVM(f, nombres));
        }
        FicheroCarpeta = FicherosCarpeta.FirstOrDefault(f => f.Datos.Ruta == ruta) ?? FicherosCarpeta.FirstOrDefault();
        Avisar(nameof(SinFicherosFiltrados));
    }

    // ---------- importar desde la carpeta ----------

    private async Task ImportarSeleccionadoAsync()
    {
        if (FicheroSeleccionado is { Pendiente: true } f) await ImportarFicherosAsync([f]);
    }

    /// <summary>
    /// «Importar pendientes»: enseña los ficheros pendientes con casilla (marcados) y los importa por cuenta y fecha. Con
    /// <paramref name="elegidos"/> (pruebas) no pregunta.
    /// </summary>
    public async Task ImportarPendientesAsync(IReadOnlyList<FicheroCarpetaN43>? elegidos = null)
    {
        if (_barrido is null) return;
        if (elegidos is null)
        {
            var nombres = Cuentas.ToDictionary(c => c.Id, c => c.Nombre.Length > 0 ? c.Nombre : c.Ccc);
            var huecos = _barrido.Huecos;
            var propuestas = Ordenar(_barrido.Pendientes).Select(f => new PendienteImportarVM(f,
                string.Join(" · ", f.Extractos.Select(e => (e.IdCuentaBancaria is int id && nombres.TryGetValue(id, out var n) ? n : $"Cuenta nueva {e.Ccc}") +
                    $" · {Formatos.Fecha(e.Desde)} – {Formatos.Fecha(e.Hasta)}").Distinct()),
                f.Situacion == SituacionFicheroN43.CuentaNueva ? "Antes de importarlo se pedirá dar de alta la cuenta"
                    : huecos.Any(h => h.Cubren.Contains(f.Nombre)) ? "Cierra un hueco entre extractos" : null)).ToList();
            if (propuestas.Count == 0) return;
            if (!_dialogos.ElegirPendientes(propuestas)) return;
            elegidos = propuestas.Where(p => p.Marcado).Select(p => p.Fichero).ToList();
        }
        if (elegidos.Count > 0) await ImportarFicherosAsync(Ordenar(elegidos));
    }

    private static IReadOnlyList<FicheroCarpetaN43> Ordenar(IEnumerable<FicheroCarpetaN43> ficheros) =>
        ficheros.OrderBy(f => f.Extractos.Select(e => e.IdCuentaBancaria ?? int.MaxValue).DefaultIfEmpty(int.MaxValue).Min())
            .ThenBy(f => f.Desde ?? DateTime.MaxValue).ThenBy(f => f.RutaRelativa).ToList();

    private async Task ImportarFicherosAsync(IReadOnlyList<FicheroCarpetaN43> ficheros)
    {
        if (_carpeta is null) return;
        _ocupado = true;
        CommandManager.InvalidateRequerySuggested();
        var huecosAntes = HuecosTotal;
        var importados = 0;
        var movimientos = 0;
        var problemas = new List<string>();
        int? cuenta = null;
        try
        {
            foreach (var f in ficheros)
            {
                try
                {
                    var bytes = await File.ReadAllBytesAsync(f.Ruta);
                    var r = await ImportarContenidoAsync(bytes, f.Nombre, f.Ruta);
                    if (r is null) { problemas.Add($"{f.RutaRelativa}: no se ha importado porque no se ha dado de alta su cuenta."); continue; }
                    if (r.Veredicto is VeredictoImportacion.Importable or VeredictoImportacion.Reactivable)
                    {
                        importados++;
                        movimientos += r.Analisis.Fichero.NumeroMovimientos;
                        cuenta ??= await IdCuentaDeAsync(r);
                    }
                    else if (r.Veredicto != VeredictoImportacion.YaImportado) problemas.Add($"{f.RutaRelativa}: {r.Explicacion}");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    problemas.Add($"{f.RutaRelativa}: no he podido leerlo ({(ex is UnauthorizedAccessException ? "sin permiso" : "ya no está o lo tiene abierto otro programa")}); ciérralo y vuelve a importarlo.");
                }
            }
        }
        catch (Exception ex)
        {
            problemas.Add(ErrorDeExcepcion.Texto(ex, "La base de datos no ha aceptado la importación: el fichero en curso no se ha guardado.",
                "Conexión perdida o base de datos ocupada.", "Pulsa «Comprobar carpeta» y vuelve a importar los pendientes; lo ya importado no se duplica."));
        }
        finally
        {
            _ocupado = false;
            CommandManager.InvalidateRequerySuggested();
        }
        await CargarAsync(cuenta ?? _cuenta?.Id);
        var cerrados = huecosAntes - HuecosTotal;
        var texto = importados == 0 ? "No se ha importado ningún fichero."
            : $"{Formatos.Plural(importados, "fichero importado", "ficheros importados")} con {Formatos.Plural(movimientos, "movimiento", "movimientos")}" +
              (cerrados > 0 ? $" · {Formatos.Plural(cerrados, "hueco cerrado", "huecos cerrados")}" : "") + ".";
        if (problemas.Count == 0) _contexto.Avisar(texto);
        else
            _dialogos.Preguntar(importados == 0 ? "No se ha importado nada" : "Importación con avisos", texto + " Estos ficheros no se han importado:", problemas,
                new OpcionMensaje("Entendido", "Lo importado se queda; corrige lo que dice cada fichero y vuelve a importarlo", Principal: true, Cancelar: true));
    }
}

/// <summary>Lo que dice el barrido de la carpeta de bancos de una cuenta.</summary>
public sealed record SituacionCarpetaCuenta(DateTime? ImportadoHasta, int Pendientes, IReadOnlyList<HuecoExtractosN43> Huecos);
