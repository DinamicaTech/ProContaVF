using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Importacion;
using ProConta.Norma43.PayPal;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Contexto de trabajo de la pantalla Bancos.</summary>
public sealed record ContextoBancos(ContextoSociedadEjercicio Trabajo, string RazonSocial, Actor Actor, Action<string> Avisar)
{
    /// <summary>Guarda en el registro de errores un fallo que no se enseña en un aviso (lo da la aplicación); devuelve la ruta o null.</summary>
    public Func<Exception, string, string?>? RegistrarError { get; init; }

    /// <summary>
    /// Abre la ficha de la cuenta en Parámetros y tablas › Cobros y pagos › Cuentas bancarias (norma43/bancos 2026-12-05 19:19); sin ella no
    /// se ofrece «Editar cuenta…».
    /// </summary>
    public Action<int>? EditarCuenta { get; init; }

    /// <summary>Abre Líneas N43 con estas líneas seleccionadas (desde el cuadre de PayPal); sin él, el cuadre no ofrece ir a la línea.</summary>
    public Action<IReadOnlyList<int>>? VerLineasN43 { get; init; }

    /// <summary>
    /// «Cambiar…» de la carpeta de bancos: abre el ejercicio de trabajo en Parámetros y tablas › Ejercicios, donde está «Carpeta de bancos»
    /// (norma43/bancos 2026-12-13 13:49); sin él no se ofrece.
    /// </summary>
    public Action? EditarCarpeta { get; init; }

    /// <summary>
    /// Tras guardar una descarga de PayPal: reconoce los cobros de la tasa turística hechos en la web de huéspedes y los apunta en sus reservas
    /// (facturacion/reservas/impuesto-turistico/enlace-para-el-huesped); devuelve el texto para la barra de estado o null si no hay nada. Sin él,
    /// no se reconocen.
    /// </summary>
    public Func<string, Task<string?>>? RecogerCobrosWeb { get; init; }
}

/// <summary>Alta propuesta de una cuenta bancaria desconocida, editable en el diálogo de la importación.</summary>
public sealed class AltaCuentaVM(CuentaDesconocida cuenta, IReadOnlyList<CuentaContableBanco> opciones) : ModeloVista
{
    private string _nombre = cuenta.NombreEnFichero ?? "";
    private string _iban = cuenta.IbanPropuesto ?? "";
    private CuentaContableBanco? _contable;

    public CuentaDesconocida Cuenta { get; } = cuenta;
    public string Ccc => Cuenta.Ccc;
    public string Divisa => Cuenta.Divisa;
    public string Nombre { get => _nombre; set => Fijar(ref _nombre, value ?? ""); }
    public string Iban { get => _iban; set => Fijar(ref _iban, value ?? ""); }
    public IReadOnlyList<CuentaContableBanco> Opciones { get; } = opciones;
    public CuentaContableBanco? Contable { get => _contable; set => Fijar(ref _contable, value); }
    public AltaCuentaBancaria Alta => new(Cuenta.Entidad, Cuenta.Oficina, Cuenta.Cuenta, Cuenta.Divisa, Nombre.Trim(), string.IsNullOrWhiteSpace(Iban) ? null : Iban.Trim(),
        Contable?.IdIdentidadContable);
}

/// <summary>Diálogos de la pantalla Bancos (en pruebas se sustituyen por respuestas fijas).</summary>
public interface IDialogosBancos : IDialogosBase
{
    /// <summary>Elige un fichero Norma 43; null si se cancela.</summary>
    string? ElegirFichero();
    /// <summary>Pide un texto obligatorio; null si se cancela.</summary>
    string? PedirTexto(string titulo, string explicacion, string etiqueta, string textoBoton);
    /// <summary>Muestra las cuentas desconocidas para darlas de alta; true si se aceptan (con los datos editados).</summary>
    bool DarDeAlta(IReadOnlyList<AltaCuentaVM> altas);
    void AbrirArchivo(string ruta);
    /// <summary>Vista previa de los movimientos de PayPal descargados (norma43/integracion-con-paypal), solo consulta.</summary>
    void VerMovimientosPayPal(MovimientosPayPalVM vm);
    /// <summary>Resultado de «Comprobar el cuadre con el banco…» (norma43/integracion-con-paypal 2026-12-06 09:05).</summary>
    void VerCuadrePayPal(CuadrePayPalVM vm) => Preguntar(vm.Titulo, vm.Resumen, vm.Filas.Select(f => f.Datos.Texto).ToList(), new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
    /// <summary>«Importar pendientes»: lista con casilla de los ficheros de la carpeta sin importar (marcados); true si se acepta.</summary>
    bool ElegirPendientes(IReadOnlyList<PendienteImportarVM> pendientes) => true;
    /// <summary>Abre una carpeta en el Explorador de Windows.</summary>
    void AbrirCarpeta(string ruta) { }
}

/// <summary>Fila de la tabla de cuentas bancarias.</summary>
public sealed class FilaCuentaVM(CuentaBancariaN43 c) : ModeloVista
{
    public CuentaBancariaN43 Datos { get; } = c;
    public int Id => Datos.IdCuentaBancaria;
    public string Nombre => Datos.Nombre ?? "";
    public string Ccc => Datos.Ccc;
    public string Iban => Datos.Iban ?? "";
    public string Contable => Datos.CodigoContable is null ? "" : $"{Datos.CodigoContable} · {Datos.NombreContable}";
    public string SaldoBanco => Datos.SaldoBanco is decimal s ? Formatos.Importe(s) : "";
    public decimal SaldoBancoOrden => Datos.SaldoBanco ?? decimal.MinValue;
    public string FechaSaldo => Datos.FechaSaldoBanco is DateTime f ? Formatos.Fecha(f) : "";
    public string SaldoContable => Datos.SaldoContable is decimal s ? Formatos.Importe(s) : "";
    public decimal SaldoContableOrden => Datos.SaldoContable ?? decimal.MinValue;
    public string Diferencia => Datos.Diferencia is decimal d ? Formatos.ImporteOVacio(d) : "";
    public bool Descuadrada => Datos.Diferencia is decimal d && Math.Round(d, 2) != 0;
    public string AyudaDiferencia => Datos.Diferencia is decimal d
        ? (Descuadrada ? $"El banco dice {SaldoBanco} el {FechaSaldo} y la {Datos.CodigoContable} tiene {SaldoContable} en el ejercicio: faltan movimientos por contabilizar o hay apuntes posteriores" : "Saldo del banco y saldo contable coinciden")
        : Datos.CodigoContable is null ? "La cuenta bancaria no tiene asociada una 572 en este ejercicio" : "Aún no hay extractos importados";
    public string Movimientos => Datos.Movimientos == 0 ? "" : Formatos.Recuento(Datos.Movimientos);
    public int MovimientosOrden => Datos.Movimientos;
    public string Ultimo => Datos.UltimoMovimiento is DateTime f ? Formatos.Fecha(f) : "";
    public DateTime UltimoOrden => Datos.UltimoMovimiento ?? DateTime.MinValue;
    public string Lotes => Datos.Lotes == 0 ? "" : Formatos.Recuento(Datos.Lotes);

    private SituacionCarpetaCuenta? _carpeta;

    /// <summary>Lo que dice de esta cuenta la revisión de la carpeta de bancos (null si no se ha hecho).</summary>
    public SituacionCarpetaCuenta? Carpeta
    {
        get => _carpeta;
        set { if (Fijar(ref _carpeta, value)) Avisar(nameof(ImportadoHasta), nameof(ImportadoHastaOrden), nameof(Pendientes), nameof(PendientesOrden), nameof(Huecos), nameof(HayHuecos), nameof(AyudaHuecos)); }
    }
    public string ImportadoHasta => _carpeta?.ImportadoHasta is DateTime d ? Formatos.Fecha(d) : "";
    public DateTime ImportadoHastaOrden => _carpeta?.ImportadoHasta ?? DateTime.MinValue;
    public string Pendientes => _carpeta is { Pendientes: > 0 } c ? Formatos.Recuento(c.Pendientes) : "";
    public int PendientesOrden => _carpeta?.Pendientes ?? 0;
    public bool HayHuecos => _carpeta is { Huecos.Count: > 0 };
    public string Huecos => _carpeta is null ? "" : Datos.EsVirtual ? "Virtual" : _carpeta.Huecos.Count == 0 ? "Ninguno"
        : string.Join(", ", _carpeta.Huecos.Select(h => $"{h.Desde:dd/MM}–{h.Hasta:dd/MM}"));
    public string AyudaHuecos => _carpeta is null ? "La carpeta de bancos aún no se ha revisado"
        : Datos.EsVirtual ? "Cuenta virtual (remesas, recibos devueltos o divisiones): no es una cuenta real del banco, así que no se buscan huecos ni avisa de extractos que faltan. Se cambia en la ficha de la cuenta (Editar cuenta…)"
        : _carpeta.Huecos.Count == 0 ? "Los saldos de los extractos de este ejercicio casan unos con otros: no falta ningún tramo"
        : string.Join("\n", _carpeta.Huecos.Select(h => h.Texto));
}

/// <summary>Fila de la tabla de lotes de la cuenta elegida.</summary>
public sealed class FilaLoteVM(LoteN43 l) : ModeloVista
{
    public LoteN43 Datos { get; } = l;
    public int Id => Datos.IdLote;
    public string Fichero => Datos.NombreFichero;
    public string Origen => Datos.Origen;
    public string Estado => Datos.Revertido ? "Revertido" : "Importado";
    public bool Revertido => Datos.Revertido;
    public string Periodo => $"{Formatos.Fecha(Datos.Desde)} – {Formatos.Fecha(Datos.Hasta)}";
    public DateTime PeriodoOrden => Datos.Hasta;
    public string Importado => Datos.FechaImportacion.ToString("dd/MM/yyyy HH:mm");
    public DateTime ImportadoOrden => Datos.FechaImportacion;
    public string Movimientos => Formatos.Recuento(Datos.Movimientos);
    public int MovimientosOrden => Datos.Movimientos;
    public string Avisos => Datos.Advertencias == 0 ? "" : Formatos.Recuento(Datos.Advertencias);
    public string AyudaEstado => Datos.Revertido
        ? $"Revertido el {Datos.FechaReversion:dd/MM/yyyy HH:mm} por {Datos.OperadorReversion}: {Datos.MotivoReversion}. Sus movimientos no cuentan; para recuperarlo, vuelve a importar el mismo fichero"
        : "Sus movimientos están en las líneas bancarias de la cuenta";
}

/// <summary>
/// Pantalla Bancos (norma43/bancos): una fila por cuenta bancaria de la sociedad con su saldo según el último extracto y según
/// su 572 del ejercicio, el número de movimientos, la fecha del último y sus lotes. «Importar N43…» en la cabecera; las
/// acciones sobre los lotes (revertir, abrir el fichero) en el menú contextual. Si el fichero trae una cuenta desconocida se
/// ofrece darla de alta en ese momento para seguir con la importación.
/// </summary>
public sealed partial class BancosVM : ModeloVista, IPestanaTrabajo
{
    private readonly ServicioImportacionN43 _servicio;
    private readonly ConsultaBancos _consulta;
    private readonly IDialogosBancos _dialogos;
    private readonly ContextoBancos _contexto;
    private readonly Action? _alCerrar;
    private readonly ServicioPayPal? _paypal;
    private readonly ServiciosContablesPayPal? _paypalContable;
    private FilaCuentaVM? _cuenta;
    private FilaLoteVM? _lote;
    private IReadOnlyList<IncidenciaLoteN43> _incidencias = [];
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private bool _ocupado;
    private object? _vista;

    public BancosVM(ServicioImportacionN43 servicio, ConsultaBancos consulta, IDialogosBancos dialogos, ContextoBancos contexto, Action? alCerrar = null,
        ServicioPayPal? paypal = null, ServiciosContablesPayPal? paypalContable = null, CarpetaBancosN43? carpeta = null)
    {
        _paypalContable = paypalContable;
        IniciarCarpeta(carpeta);
        _servicio = servicio;
        _consulta = consulta;
        _dialogos = dialogos;
        _contexto = contexto;
        _alCerrar = alCerrar;
        _paypal = paypal;
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(_cuenta?.Id));
        ImportarCommand = new ComandoDelegado(() => _ = ImportarAsync(), () => !_ocupado);
        RevertirCommand = new ComandoDelegado(() => _ = RevertirAsync(), () => !_ocupado && _lote is { Revertido: false });
        AbrirFicheroCommand = new ComandoDelegado(AbrirFichero, () => _lote?.Datos.RutaOrigen is { } r && File.Exists(r));
        DescargarPayPalCommand = new ComandoDelegado(() => _ = DescargarPayPalAsync(), () => !_ocupado && _paypal is not null);
        EditarCuentaCommand = new ComandoDelegado(() => { if (_cuenta is { } c) _contexto.EditarCuenta?.Invoke(c.Id); }, () => _cuenta is not null && _contexto.EditarCuenta is not null);
    }

    // ---------- pestaña ----------

    public string Titulo => "Bancos";
    public string Ayuda => $"Cuentas bancarias de {_contexto.RazonSocial}: saldos, movimientos y extractos Norma 43 importados";
    public string Icono => "bank";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaBancos { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _alCerrar?.Invoke();

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string TituloEstado => Estado == EstadoVista.Vacio ? "Aún no hay cuentas bancarias" : "";
    public ObservableCollection<FilaCuentaVM> Cuentas { get; } = [];
    public ObservableCollection<FilaLoteVM> Lotes { get; } = [];
    public string Resumen => Cuentas.Count == 0 ? "Sin cuentas bancarias" :
        $"{Formatos.Plural(Cuentas.Count, "cuenta", "cuentas")} · saldo según los bancos {Formatos.Importe(Cuentas.Sum(c => c.Datos.SaldoBanco ?? 0m))} · " +
        $"{Formatos.Plural(Cuentas.Sum(c => c.Datos.Movimientos), "movimiento", "movimientos")}";
    public string TituloLotes => _cuenta is null ? "Extractos importados" : $"Extractos importados de {(_cuenta.Nombre.Length > 0 ? _cuenta.Nombre : _cuenta.Ccc)}";
    public bool SinLotes => _cuenta is not null && Lotes.Count == 0;

    public FilaCuentaVM? Cuenta
    {
        get => _cuenta;
        set
        {
            if (!Fijar(ref _cuenta, value)) return;
            Avisar(nameof(TituloLotes), nameof(TituloAbajo));
            _ = CargarLotesAsync();
        }
    }

    public FilaLoteVM? Lote
    {
        get => _lote;
        set
        {
            if (!Fijar(ref _lote, value)) return;
            Avisar(nameof(HayLote), nameof(DetalleLote));
            _ = CargarIncidenciasAsync(value);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool HayLote => _lote is not null;
    public string DetalleLote => _lote is not { } l ? "" : string.Join("\n", new[]
    {
        $"{l.Origen} · {l.Estado}",
        $"Periodo de esta cuenta: {l.Periodo}",
        $"Importado el {l.Importado}",
        $"{Formatos.Plural(l.Datos.Movimientos, "movimiento", "movimientos")} de esta cuenta" + (l.Datos.MovimientosLote != l.Datos.Movimientos ? $" ({l.Datos.MovimientosLote} en todo el fichero)" : ""),
        l.Datos.RutaOrigen is { } r ? $"Fichero: {r}" : "",
        l.Revertido ? $"Revertido el {l.Datos.FechaReversion:dd/MM/yyyy HH:mm} por {l.Datos.OperadorReversion}. Motivo: {l.Datos.MotivoReversion}" : "",
    }.Where(t => t.Length > 0));
    public IReadOnlyList<IncidenciaLoteN43> Incidencias { get => _incidencias; private set { if (Fijar(ref _incidencias, value)) Avisar(nameof(SinIncidencias)); } }
    public bool SinIncidencias => _incidencias.Count == 0;

    public ICommand RefrescarCommand { get; }
    public ICommand ImportarCommand { get; }
    public ICommand RevertirCommand { get; }
    public ICommand AbrirFicheroCommand { get; }
    public ICommand DescargarPayPalCommand { get; }
    /// <summary>«Editar cuenta…»: abre la ficha de la cuenta elegida (nombre, IBAN, 572 y 555) en Parámetros y tablas.</summary>
    public ICommand EditarCuentaCommand { get; }
    public bool PuedeEditarCuenta => _contexto.EditarCuenta is not null;
    /// <summary>Si se ofrece «Descargar PayPal…» (la aplicación da el servicio).</summary>
    public bool HayPayPal => _paypal is not null;

    public async Task CargarAsync(int? idCuenta = null)
    {
        try
        {
            if (Cuentas.Count == 0) Estado = EstadoVista.Cargando;
            var cuentas = await _consulta.CuentasAsync(_contexto.Trabajo);
            var id = idCuenta ?? _cuenta?.Id;
            Cuentas.Clear();
            foreach (var c in cuentas) Cuentas.Add(new FilaCuentaVM(c));
            Estado = Cuentas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
            MensajeEstado = Cuentas.Count == 0 ? "Importa un extracto Norma 43 (botón «Importar N43…»): sus cuentas se dan de alta en ese momento." : "";
            _cuenta = null;
            Cuenta = Cuentas.FirstOrDefault(c => c.Id == id) ?? Cuentas.FirstOrDefault();
            if (Cuenta is null) { Lotes.Clear(); Lote = null; }
            Avisar(nameof(Resumen), nameof(TituloEstado), nameof(SinLotes));
            AplicarBarrido();
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ErrorDeExcepcion.Texto(ex, "No he podido leer las cuentas bancarias.", "Ha fallado la lectura de la base de datos (conexión perdida o base de datos ocupada).", "Pulsa Actualizar (F5) para volver a intentarlo.");
            return;
        }
        // La carpeta de bancos se revisa después, fuera del hilo de la pantalla: las cuentas ya se ven mientras tanto.
        await BarrerAsync();
    }

    private async Task CargarLotesAsync()
    {
        var cuenta = _cuenta;
        var id = _lote?.Id;
        Lotes.Clear();
        Lote = null;
        if (cuenta is null) { RellenarFilas(); Avisar(nameof(SinLotes)); return; }
        try
        {
            var lotes = await _consulta.LotesAsync(_contexto.Trabajo, cuenta.Id);
            if (_cuenta != cuenta) return;
            foreach (var l in lotes) Lotes.Add(new FilaLoteVM(l));
            Lote = Lotes.FirstOrDefault(l => l.Id == id) ?? Lotes.FirstOrDefault();
            RellenarFilas();
        }
        catch (Exception ex)
        {
            MensajeEstado = ErrorDeExcepcion.Texto(ex, "No he podido leer los extractos de la cuenta.", "Ha fallado la lectura de la base de datos (conexión perdida o base de datos ocupada).", "Pulsa Actualizar (F5) para volver a intentarlo.");
        }
        Avisar(nameof(SinLotes));
    }

    private async Task CargarIncidenciasAsync(FilaLoteVM? lote)
    {
        if (lote is null) { Incidencias = []; return; }
        try
        {
            var i = await _consulta.IncidenciasAsync(lote.Id);
            if (_lote == lote) Incidencias = i;
        }
        catch (Exception ex)
        {
            MensajeEstado = ErrorDeExcepcion.Texto(ex, "No he podido leer las incidencias del lote.", "Ha fallado la lectura de la base de datos (conexión perdida o base de datos ocupada).", "Pulsa Actualizar (F5) para volver a intentarlo.");
        }
    }

    // ---------- importar ----------

    /// <summary>
    /// Importa un fichero elegido por el operador (o <paramref name="ruta"/>, en pruebas). Si está fuera de la carpeta de bancos, guarda antes una
    /// copia en ella (norma43/bancos 2026-12-13 13:49), para que la carpeta tenga todos los extractos.
    /// </summary>
    public async Task ImportarAsync(string? ruta = null)
    {
        ruta ??= _dialogos.ElegirFichero();
        if (ruta is null) return;
        _ocupado = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            var bytes = await File.ReadAllBytesAsync(ruta);
            var nombre = Path.GetFileName(ruta);
            var copia = await CopiarALaCarpetaAsync(bytes, nombre, ruta);
            var r = await ImportarContenidoAsync(bytes, nombre, ruta);
            if (r is null) return;
            switch (r.Veredicto)
            {
                case VeredictoImportacion.Importable or VeredictoImportacion.Reactivable:
                {
                    var cuenta = await IdCuentaDeAsync(r);
                    _ocupado = false;
                    await CargarAsync(cuenta);
                    _contexto.Avisar(r.Explicacion + copia);
                    break;
                }
                case VeredictoImportacion.YaImportado:
                    _dialogos.Preguntar("Ya estaba importado", r.Explicacion + copia, null, new OpcionMensaje("Entendido", "No se ha cambiado nada", Principal: true, Cancelar: true));
                    break;
                default:
                    _dialogos.Preguntar($"No se ha importado «{nombre}»", r.Explicacion + copia, Detalles(r.Analisis),
                        new OpcionMensaje("Entendido", "No se ha importado nada; corrige lo que dice el aviso y vuelve a importar", Principal: true, Cancelar: true));
                    break;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _dialogos.MostrarErrores("No he podido leer el fichero", [ErrorDeExcepcion.Explicar(ex, "N43.FicheroIlegible", $"No he podido leer «{Path.GetFileName(ruta)}».",
                ex is UnauthorizedAccessException ? "No tengo permiso para leer ese fichero o su carpeta." : "El fichero no existe, la carpeta no está disponible o lo tiene abierto otro programa.",
                "Comprueba que el fichero existe y ciérralo en el otro programa, y vuelve a importarlo con «Importar un fichero…».")]);
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha podido importar", [ErrorDeExcepcion.Explicar(ex, "N43.ImportacionFallida", $"No he podido importar «{Path.GetFileName(ruta)}»: no se ha guardado nada.",
                "La base de datos no ha aceptado la importación (conexión perdida o base de datos ocupada).", "Pulsa Actualizar (F5) y vuelve a importarlo; si sigue, copia el aviso y pásalo a quien te da soporte.")]);
        }
        finally
        {
            _ocupado = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Analiza e importa un contenido; si trae cuentas desconocidas, pide darlas de alta. Null si el operador no las da de alta (no se importa nada).
    /// </summary>
    private async Task<ResultadoImportacionN43?> ImportarContenidoAsync(byte[] bytes, string nombre, string ruta)
    {
        var analisis = await _servicio.AnalizarAsync(_contexto.Trabajo, bytes);
        IReadOnlyList<AltaCuentaBancaria>? altas = null;
        if (analisis.Veredicto == VeredictoImportacion.CuentasDesconocidas)
        {
            var opciones = await _consulta.CuentasContablesBancoAsync(_contexto.Trabajo);
            var propuestas = analisis.Desconocidas.Select(d => new AltaCuentaVM(d, opciones)).ToList();
            if (!_dialogos.DarDeAlta(propuestas))
            {
                _contexto.Avisar($"No se ha importado «{nombre}»: sus cuentas bancarias no están dadas de alta.");
                return null;
            }
            altas = propuestas.Select(p => p.Alta).ToList();
        }
        return await _servicio.ImportarAsync(_contexto.Trabajo, bytes, nombre, ruta, _contexto.Actor, altas);
    }

    /// <summary>Copia en la carpeta de bancos un fichero que se importa desde otra carpeta; devuelve lo que hay que decir al operador.</summary>
    private async Task<string> CopiarALaCarpetaAsync(byte[] bytes, string nombre, string ruta)
    {
        if (_carpeta is null) return "";
        try
        {
            var copia = await _carpeta.GuardarCopiaAsync(_contexto.Trabajo, bytes, nombre, ruta);
            return copia is null || string.Equals(copia, ruta, StringComparison.OrdinalIgnoreCase) ? "" : $" Copia guardada en la carpeta de bancos: {copia}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return " No he podido guardar la copia en la carpeta de bancos " +
                (ex is UnauthorizedAccessException ? "(no tengo permiso para escribir en ella)" : "(no está disponible)") + ": cópialo allí a mano.";
        }
    }

    private async Task<int?> IdCuentaDeAsync(ResultadoImportacionN43 r)
    {
        var primero = r.Analisis.Fichero.Extractos.FirstOrDefault();
        if (primero is null) return null;
        var cuentas = await _consulta.CuentasAsync(_contexto.Trabajo);
        return cuentas.FirstOrDefault(c => c.Entidad == primero.Entidad && c.Oficina == primero.Oficina && c.Cuenta == primero.Cuenta)?.IdCuentaBancaria;
    }

    private static IReadOnlyList<string>? Detalles(AnalisisN43 a) => a.Veredicto switch
    {
        VeredictoImportacion.Invalido => a.Fichero.Errores.Select(e => e.Texto).ToList(),
        VeredictoImportacion.Solape => a.Solapes.Select(s => s.Texto).ToList(),
        _ => null,
    };

    // ---------- revertir ----------

    private async Task RevertirAsync()
    {
        if (_lote is not { } lote) return;
        var motivo = _dialogos.PedirTexto("Revertir el lote",
            $"Revertir «{lote.Fichero}» deja sus {lote.Movimientos} movimientos fuera de las líneas bancarias y de los saldos, sin borrar nada: queda anotado con tu nombre, la hora y el motivo. " +
            "Si sus líneas ya tienen cuenta asignada o asiento, no se puede revertir.", "Motivo", "Revertir");
        if (motivo is null) return;
        _ocupado = true;
        try
        {
            var r = await _servicio.RevertirAsync(_contexto.Trabajo, lote.Id, _contexto.Actor, motivo);
            if (r.EsCorrecto)
            {
                await CargarAsync(_cuenta?.Id);
                _contexto.Avisar($"Lote «{lote.Fichero}» revertido. Para recuperarlo, vuelve a importar el mismo fichero.");
            }
            else
                _dialogos.MostrarErrores("No se puede revertir", [r.Error!], null, new OpcionMensaje("Entendido", "No se ha cambiado nada", Principal: true, Cancelar: true));
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha podido revertir", [ErrorDeExcepcion.Explicar(ex, "N43.ReversionFallida", $"No he podido revertir «{lote.Fichero}»: no se ha cambiado nada.",
                "La base de datos no ha aceptado el cambio (conexión perdida o base de datos ocupada).", "Pulsa Actualizar (F5) y vuelve a intentarlo; si sigue, copia el aviso y pásalo a quien te da soporte.")]);
        }
        finally
        {
            _ocupado = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    // ---------- PayPal ----------

    /// <summary>
    /// «Descargar PayPal…» (norma43/integracion-con-paypal, entrega 1): descarga desde el último movimiento guardado (o desde la fecha de la
    /// conexión) y enseña lo descargado en una vista previa. No toca extractos, imputaciones ni asientos.
    /// </summary>
    public async Task DescargarPayPalAsync()
    {
        if (_paypal is null) return;
        _ocupado = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            _contexto.Avisar("Descargando los movimientos de PayPal…");
            var r = await _paypal.DescargarAsync(_contexto.Trabajo.IdSociedad, _contexto.Actor);
            if (!r.EsCorrecto)
            {
                _dialogos.MostrarErrores("No se ha podido descargar de PayPal", r.Errores, null,
                    new OpcionMensaje("Entendido", "No se ha guardado nada de esta descarga; lo descargado antes se conserva", Principal: true, Cancelar: true));
                return;
            }
            _contexto.Avisar($"PayPal: descarga {r.Valor.Texto}.");
            // Cobros de la tasa turística en la web de huéspedes: lo descargado ya está guardado; un fallo aquí no lo deshace.
            if (_contexto.RecogerCobrosWeb is { } recoger)
            {
                try
                {
                    if (await recoger(_contexto.Trabajo.IdSociedad) is { } textoCobros) _contexto.Avisar($"PayPal: descarga {r.Valor.Texto}. {textoCobros}");
                }
                catch (Exception ex)
                {
                    var ruta = _contexto.RegistrarError?.Invoke(ex, "Bancos.RecogerCobrosWeb");
                    _contexto.Avisar($"PayPal: descarga {r.Valor.Texto}. No he podido apuntar los cobros de la web de huéspedes en sus reservas" +
                        (ruta is null ? "" : $" (detalle en {ruta})") + ": vuelve a pulsar «Descargar PayPal…» para reintentarlo.");
                }
            }
            // Lo descargado ya está guardado: un fallo al enseñarlo no debe decir que no se ha guardado nada.
            try
            {
                var (movimientos, facturas) = await LeerPayPalAsync();
                var vista = new MovimientosPayPalVM(movimientos, r.Valor, facturas, AccionesPayPal());
                _dialogos.VerMovimientosPayPal(vista);
                // Desde el cuadre se ha pedido ver alguna línea: la vista previa se ha cerrado; se abre Líneas N43 con ellas.
                if (vista.LineasPedidas is { Count: > 0 } pedidas) _contexto.VerLineasN43?.Invoke(pedidas);
            }
            catch (Exception ex)
            {
                _dialogos.MostrarErrores("No se pueden enseñar los movimientos de PayPal", [ErrorDeExcepcion.Explicar(ex, "PayPal.VistaPreviaFallida",
                    $"He descargado y guardado los movimientos de PayPal ({r.Valor.Texto}), pero no he podido enseñarlos.",
                    "No he podido leer los movimientos guardados de la base de datos (conexión perdida o base de datos ocupada).",
                    "Vuelve a pulsar «Descargar PayPal…»: lo ya guardado no se duplica. Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
            }
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha podido descargar de PayPal", [ErrorDeExcepcion.Explicar(ex, "PayPal.GuardadoFallido",
                "He descargado los movimientos de PayPal, pero no los he podido guardar: no se ha guardado nada de esta descarga.",
                "La base de datos no ha aceptado los cambios (conexión perdida o base de datos ocupada).",
                "Vuelve a pulsar «Descargar PayPal…»: lo ya guardado no se duplica. Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
        }
        finally
        {
            _ocupado = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// Movimientos guardados y la factura de compra que encaja con cada pago de empresa o con saldo. La factura es solo una ayuda: si no se
    /// puede buscar, la columna «Factura que encaja» queda vacía, se dice en la barra de estado y el fallo va al registro de errores.
    /// </summary>
    private async Task<(IReadOnlyList<MovimientoPayPal>, IReadOnlyDictionary<string, FacturaPayPal>)> LeerPayPalAsync()
    {
        var movimientos = await _paypal!.MovimientosAsync(_contexto.Trabajo.IdSociedad);
        IReadOnlyDictionary<string, FacturaPayPal> facturas = new Dictionary<string, FacturaPayPal>();
        if (_paypalContable is not null)
            try
            {
                facturas = await _paypalContable.ConSaldo.FacturasAsync(_contexto.Trabajo.IdSociedad, movimientos);
            }
            catch (Exception ex)
            {
                _contexto.RegistrarError?.Invoke(ex, "PayPal: buscar la factura de compra que encaja con cada pago");
                _contexto.Avisar("PayPal: no he podido buscar la factura de compra de cada pago; la columna «Factura que encaja» queda vacía.");
            }
        return (movimientos, facturas);
    }

    private AccionesPayPalVM? AccionesPayPal() => _paypalContable is null ? null : new AccionesPayPalVM
    {
        Marcar = MarcarPayPalAsync, CrearExtracto = CrearExtractoPayPalAsync, Reasignar = ReasignarPayPalAsync, Leer = LeerPayPalAsync,
        ComprobarCuadre = _paypalContable.Cuadre is null ? null : ComprobarCuadrePayPalAsync,
    };

    /// <summary>
    /// «Comprobar el cuadre con el banco…» (norma43/integracion-con-paypal 2026-12-06 09:05): cada recarga y retirada de PayPal con su línea del
    /// banco y al revés, mismos importes, las dos contabilizadas o ninguna, la cuenta puente compensada y la 572 de PayPal y la cuenta de socios
    /// cuadradas. Solo lee. Devuelve las líneas que se piden ver en Líneas N43.
    /// </summary>
    public async Task<IReadOnlyList<int>?> ComprobarCuadrePayPalAsync()
    {
        if (_paypalContable?.Cuadre is not { } cuadre) return null;
        try
        {
            _contexto.Avisar("Comprobando el cuadre de PayPal con el banco…");
            var r = await cuadre.ComprobarAsync(_contexto.Trabajo.IdSociedad, _contexto.Trabajo.Ejercicio);
            _contexto.Avisar($"PayPal: {Formatos.Plural(r.Completas.Count, "pareja completa", "parejas completas")}, {Formatos.Plural(r.Descuadres.Count, "descolgado o descuadrado", "descolgados o descuadrados")}.");
            var vm = new CuadrePayPalVM(r) { PuedeVerLineas = _contexto.VerLineasN43 is not null };
            _dialogos.VerCuadrePayPal(vm);
            return vm.Pedidas;
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha podido comprobar el cuadre de PayPal", [ErrorDeExcepcion.Explicar(ex, "PayPal.CuadreFallido",
                "No he podido leer los movimientos de PayPal y las líneas del banco para comprobar el cuadre. No se ha cambiado nada.",
                "La base de datos no ha respondido (conexión perdida o base de datos ocupada).",
                "Vuelve a pulsar «Comprobar el cuadre con el banco…». Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
            return null;
        }
    }

    private static readonly OpcionMensaje Entendido = new("Entendido", "Cierra el aviso", Principal: true, Cancelar: true);

    /// <summary>Clic derecho › «Marcar como de empresa» / «Marcar como particular» / «Quitar la marca» (norma43/integracion-con-paypal 2026-12-05 10:58).</summary>
    public async Task<bool> MarcarPayPalAsync(IReadOnlyList<string> ids, string? marca)
    {
        try
        {
            var r = await _paypal!.MarcarAsync(_contexto.Trabajo.IdSociedad, ids, marca, _contexto.Actor);
            if (!r.EsCorrecto)
            {
                _dialogos.MostrarErrores("No se ha podido cambiar la marca", r.Errores, null, Entendido);
                return false;
            }
            _contexto.Avisar(marca is null ? $"PayPal: quitada la marca de {Formatos.Plural(r.Valor, "pago", "pagos")}."
                : $"PayPal: {Formatos.Plural(r.Valor, "pago marcado", "pagos marcados")} como {(marca == ClasificadorPayPal.MarcaEmpresa ? "de empresa" : "particulares")}.");
            return true;
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha podido cambiar la marca", [ErrorDeExcepcion.Explicar(ex, "PayPal.MarcaFallida",
                "No he podido guardar la marca de los pagos de PayPal: no ha cambiado nada.", "La base de datos no ha aceptado el cambio (conexión perdida o base de datos ocupada).",
                "Vuelve a intentarlo. Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
            return false;
        }
    }

    /// <summary>
    /// «Crear el extracto de PayPal…»: enseña lo que haría (líneas, importes, qué espera) y, si se confirma, crea el extracto de la cuenta
    /// PayPal con los movimientos de empresa nuevos. No contabiliza: las líneas quedan en Líneas N43 como tras importar un Norma 43.
    /// </summary>
    public async Task<bool> CrearExtractoPayPalAsync()
    {
        try
        {
            var sim = await _paypalContable!.Extracto.SimularAsync(_contexto.Trabajo.IdSociedad);
            if (!sim.HayCambios)
            {
                _dialogos.Preguntar("Crear el extracto de PayPal", sim.Texto, sim.Pendientes, Entendido);
                return false;
            }
            var elegido = _dialogos.Preguntar("Crear el extracto de PayPal", sim.Texto +
                "\n\nLa cuenta bancaria «PayPal» (con su 572 y su 555 de pendientes) se da de alta si no existe. Las recargas desde el banco y las retiradas al banco van a la cuenta puente de traspasos; " +
                "los pagos toman la cuenta de las palabras clave o quedan sin cuenta, como tras importar un Norma 43. La parte de un pago pagada con saldo de PayPal se compensa con la cuenta de socios " +
                "(se cambia en Parámetros › Integraciones › «PayPal · Conexión»). No se contabiliza nada. Repetirlo solo añade los movimientos nuevos.",
                sim.Pendientes.Count > 0 ? ["Esperan:", .. sim.Pendientes] : null,
                new OpcionMensaje("Cancelar", "No crea nada", Cancelar: true), new OpcionMensaje("Crear el extracto", "Crea el extracto de PayPal con estas líneas", Principal: true));
            if (elegido != 1) return false;
            var r = await _paypalContable.Extracto.CrearAsync(_contexto.Trabajo);
            if (!r.EsCorrecto)
            {
                _dialogos.MostrarErrores("No se ha podido crear el extracto de PayPal", r.Errores, null, Entendido);
                return false;
            }
            _contexto.Avisar($"PayPal: {r.Valor.Texto}");
            _dialogos.Preguntar("Extracto de PayPal creado", r.Valor.Texto + "\n\nSi hay líneas de PayPal en el banco por pasar a traspaso, pulsa «Reasignar líneas de PayPal del banco…».", null, Entendido);
            _ = CargarAsync(_cuenta?.Id);
            return true;
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se ha podido crear el extracto de PayPal", [ErrorDeExcepcion.Explicar(ex, "PayPal.ExtractoFallido",
                "No he podido crear el extracto de PayPal: no se ha guardado nada.", "La base de datos no ha aceptado los cambios (conexión perdida o base de datos ocupada).",
                "Vuelve a pulsar «Crear el extracto de PayPal…». Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
            return false;
        }
    }

    /// <summary>
    /// «Reasignar líneas de PayPal del banco…»: enseña la simulación (qué líneas pasan a traspaso, cuántas cuentas y facturas pasan a PayPal,
    /// qué se queda y por qué) y, si se confirma, reasigna; al terminar dice lo que no se ha podido, con el motivo y qué hacer.
    /// </summary>
    public async Task<bool> ReasignarPayPalAsync()
    {
        try
        {
            var soc = _contexto.Trabajo.IdSociedad;
            var sim = await _paypalContable!.Reasignacion.SimularAsync(soc);
            var detalles = sim.Lineas.Where(l => l.Estado != EstadoReasignacionPayPal.Reasignar && l.Estado != EstadoReasignacionPayPal.YaReasignada)
                .Select(l => $"{l.Fecha:dd/MM/yyyy} · {Formatos.Importe(l.Importe)} · {l.Motivo}").ToList();
            if (sim.AReasignar.Count == 0)
            {
                _dialogos.Preguntar("Reasignar líneas de PayPal del banco", sim.Texto, detalles.Count > 0 ? detalles : null, Entendido);
                return false;
            }
            var elegido = _dialogos.Preguntar("Reasignar líneas de PayPal del banco", sim.Texto +
                "\n\nCada línea deshace su asiento (también el del ERP), pasa a traspaso y se vuelve a contabilizar; su cuenta y sus facturas pasan al pago en PayPal. " +
                "Las líneas de trimestres cerrados que no se pueden tocar se dicen al terminar, con el motivo.",
                detalles.Count > 0 ? ["Se quedan como están:", .. detalles] : null,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true), new OpcionMensaje("Reasignar", "Reasigna las líneas y regenera sus asientos", Principal: true));
            if (elegido != 1) return false;
            _contexto.Avisar("Reasignando las líneas de PayPal del banco…");
            var r = await _paypalContable.Reasignacion.ReasignarAsync(soc, _contexto.Actor);
            _contexto.Avisar($"PayPal: {r.Texto}");
            var fallos = r.NoHechas.Select(x => (x.Key, x.Value, "No reasignada")).Concat(r.SinAsiento.Select(x => (x.Key, x.Value, "Sin asiento")))
                .Select(x => $"{x.Item3} (movimiento {x.Key}): {x.Value.Mensaje} {x.Value.AccionCorrectora}".Trim()).ToList();
            _dialogos.Preguntar("Líneas de PayPal reasignadas", r.Texto, fallos.Count > 0 ? fallos : null, Entendido);
            _ = CargarAsync(_cuenta?.Id);
            return true;
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No se han podido reasignar las líneas de PayPal", [ErrorDeExcepcion.Explicar(ex, "PayPal.ReasignacionFallida",
                "La reasignación se ha cortado: las líneas ya hechas quedan hechas y la que estaba en curso no ha cambiado.",
                "La base de datos no ha aceptado los cambios (conexión perdida o base de datos ocupada).",
                "Vuelve a pulsar «Reasignar líneas de PayPal del banco…»: sigue por donde se quedó. Si sigue fallando, copia el aviso y pásalo a quien te da soporte.")]);
            return true;
        }
    }

    private void AbrirFichero()
    {
        if (_lote?.Datos.RutaOrigen is { } r && File.Exists(r)) _dialogos.AbrirArchivo(r);
    }
}
