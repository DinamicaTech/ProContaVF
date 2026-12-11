using System.IO;
using System.Windows.Input;
using ProConta.Compras.Recurrentes;
using ProConta.Norma43.FacturasPendientes;
using ProConta.Nucleo.Auditoria;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Compras.UI.VistaModelos;

/// <summary>
/// Lo que necesita Facturas pendientes además de los servicios de compras: el servicio de los cargos del banco (norma43) y cómo abrir lo de otras pantallas
/// (Líneas N43 con unas líneas, su «Buscar por importe…», el asiento de la línea y el Mayor de una subcuenta). Lo monta la ventana principal.
/// </summary>
public sealed record AccesosPendientesBanco(
    ServicioFacturasPendientesBanco Servicio,
    Func<IReadOnlyList<int>, Task>? VerLineas = null,
    Func<IReadOnlyList<int>, Task>? BuscarPorImporte = null,
    Func<int, Task>? VerAsiento = null,
    Action<string>? AbrirMayor = null);

/// <summary>Una pista del detalle, con sus puntos con signo.</summary>
public sealed record PistaPendienteVM(PistaFacturaBanco Pista)
{
    public string Puntos => Pista.Puntos switch { > 0 => "+" + Pista.Puntos, < 0 => "−" + (-Pista.Puntos), _ => "·" };
    public string Texto => Pista.Texto;
    public bool Suma => Pista.Puntos > 0;
    public bool Resta => Pista.Puntos < 0;
}

/// <summary>Una vista del carril izquierdo: nombre, número de filas e importe.</summary>
public sealed class VistaPendientesBancoVM(string clave, string nombre, string ayuda, Func<FilaPendienteVM, bool> incluye) : ModeloVista
{
    private string _recuento = "";
    private string _importe = "";

    public string Clave { get; } = clave;
    public string Nombre { get; } = nombre;
    public string Ayuda { get; } = ayuda;
    internal Func<FilaPendienteVM, bool> Incluye { get; } = incluye;
    public string Recuento { get => _recuento; set => Fijar(ref _recuento, value); }
    public string Importe { get => _importe; set => Fijar(ref _importe, value); }
}

/// <summary>
/// Compras › Facturas pendientes (compras/facturas-pendientes-desde-banco; 2026-12-11 absorbe compras/facturas-recurrentes-pendientes): facturas de
/// compra que faltan, de dos orígenes. Cargos N43 sin contabilizar, aparcados en la 555 o pagados a un proveedor sin casar con ninguna de sus
/// facturas que probablemente esperan una factura, clasificados por puntos con sus pistas; y periodos de proveedores recurrentes sin factura
/// registrada ni cargo del banco que los cubra (el periodo que ya tiene su cargo va en la fila del cargo, como «recurrente»). Solo para revisar y
/// reclamar: no genera asientos. Guarda las reglas y marcas de «No necesita factura…», los descartes de «No llegará» y enlaza la factura encontrada.
/// </summary>
public sealed class PendientesBancoVM : ModeloVista, IPestanaTrabajo
{
    public const string TodosBancos = "Todos los bancos";
    public const string TodosTipos = "Todos los tipos";
    public const string TodaSituacion = "Todas las situaciones";
    public const string SinContabilizar = "Sin contabilizar";
    public const string EnLa555 = "En la 555";
    public const string EnProveedor = "En un proveedor sin casar";
    public const string SinCargo = "Sin cargo en el banco";
    public const string VistaRecurrentes = "recurrentes";

    private readonly ModuloCompras _modulo;
    private readonly AccesosPendientesBanco _accesos;
    private object? _vista;
    private IReadOnlyList<FacturaPendienteBanco> _datos = [];
    private IReadOnlyList<FilaPendienteVM> _todas = [];
    private IReadOnlyList<FilaPendienteVM> _filas = [];
    private FilaPendienteVM? _seleccionada;
    private VistaPendientesBancoVM _vistaActiva;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private bool _ocupado;
    private bool _marcando;
    private string _texto = "";
    private string _banco = TodosBancos;
    private string _tipo = TodosTipos;
    private string _contable = TodaSituacion;
    private string _ejercicio = "";
    private DateTime? _desde;
    private DateTime? _hasta;
    private IReadOnlyList<string> _bancos = [TodosBancos];
    private IReadOnlyList<string> _tipos = [TodosTipos];

    internal PendientesBancoVM(ModuloCompras modulo, AccesosPendientesBanco accesos)
    {
        _modulo = modulo;
        _accesos = accesos;
        Vistas =
        [
            new("reclamar", "Pendientes de reclamar", "Falta factura y probables, del banco y de los proveedores recurrentes: lo que conviene pedir al proveedor",
                f => f.Situacion is SituacionFacturaBanco.FaltaFactura or SituacionFacturaBanco.Probable),
            new("falta", "Falta factura", $"Cargos con confianza de {ClasificadorFacturasBanco.UmbralFalta} o más y periodos recurrentes sin factura: casi seguro que falta",
                f => f.Situacion == SituacionFacturaBanco.FaltaFactura),
            new("probable", "Probable", $"Confianza de {ClasificadorFacturasBanco.UmbralProbable} a {ClasificadorFacturasBanco.UmbralFalta - 1}: revisa las pistas", f => f.Situacion == SituacionFacturaBanco.Probable),
            new("encontrada", "Factura encontrada sin enlazar",
                "Hay una factura de compra del mismo importe sin enlazar (enlázala desde el menú contextual) o, en un pago a un proveedor, facturas suyas sin pagar que lo cubren (ponle el número en su Mayor)",
                f => f.Situacion == SituacionFacturaBanco.FacturaEncontrada),
            new(VistaRecurrentes, "Recurrentes",
                "Facturas de proveedores mensuales, bimestrales o trimestrales que deberían haber llegado y no están registradas: con su cargo del banco, si lo hay, o solas",
                f => f.Recurrente is { Descartada: false }),
            new("no", "No necesita factura", "Impuestos, Seguridad Social, nóminas, comisiones, traspasos, lo que marcaste y los periodos recurrentes que no llegarán",
                f => f.Situacion == SituacionFacturaBanco.NoNecesita),
            new("todas", "Todas", "Todos los cargos sin contabilizar, en la 555 o pagados a un proveedor sin casar, y todos los periodos recurrentes", _ => true),
        ];
        _vistaActiva = Vistas[0];
        var trabajo = _modulo.Servicios.Trabajo.Ejercicio;
        Ejercicios = [EtiquetaEjercicio(trabajo), EtiquetaEjercicio(trabajo - 1), $"{trabajo - 1} y {trabajo}"];
        _ejercicio = Ejercicios[0];
        RefrescarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !_ocupado);
        ReglasCommand = new ComandoDelegado(() => _ = ReglasAsync(), () => !_ocupado);
        CopiarDatosCommand = new ComandoDelegado(p => CopiarDatos(p), p => Elegidas(p).Count > 0);
        EnlazarCommand = new ComandoDelegado(p => _ = EnlazarAsync(p), p => !_ocupado && UnicaBanco(p)?.Datos.Encontrada is not null);
        BuscarPorImporteCommand = new ComandoDelegado(p => _ = Llamar(_accesos.BuscarPorImporte, DelBanco(p).Select(f => f.IdLinea).ToList()),
            p => _accesos.BuscarPorImporte is not null && DelBanco(p).Count > 0);
        AbrirFichaCommand = new ComandoDelegado(p => { if (Unica(p)?.IdTercero is int t) _modulo.AbrirFichaTercero(t); }, p => Unica(p)?.IdTercero is not null);
        AbrirPdfCommand = new ComandoDelegado(p => _ = AbrirPdfAsync(p), p => Unica(p)?.IdRegistroUltima is not null);
        VerFacturaCommand = new ComandoDelegado(p => { if (Unica(p)?.IdRegistroUltima is int id) _modulo.AbrirFactura(id); }, p => Unica(p)?.IdRegistroUltima is not null);
        AltaProveedorCommand = new ComandoDelegado(p => _ = AltaProveedorAsync(p), p => !_ocupado && _modulo.Servicios.AltaProveedor is not null && UnicaBanco(p) is { Datos.Tercero: null });
        VerLineaCommand = new ComandoDelegado(p => _ = Llamar(_accesos.VerLineas, DelBanco(p).Select(f => f.IdLinea).ToList()), p => _accesos.VerLineas is not null && DelBanco(p).Count > 0);
        VerAsientoCommand = new ComandoDelegado(p => { if (UnicaBanco(p)?.Datos.Linea.IdAsiento is int id && _accesos.VerAsiento is { } ver) _ = ver(id); },
            p => _accesos.VerAsiento is not null && UnicaBanco(p)?.Datos.SituacionContable is SituacionContableBanco.En555 or SituacionContableBanco.EnProveedor);
        AbrirMayorCommand = new ComandoDelegado(p => { if (UnicaBanco(p)?.Datos.Pago is { } pago) _accesos.AbrirMayor?.Invoke(pago.Subcuenta); },
            p => _accesos.AbrirMayor is not null && UnicaBanco(p)?.Datos.Pago is not null);
        NoNecesitaCommand = new ComandoDelegado(p => _ = NoNecesitaAsync(p), p => !_ocupado && DelBanco(p).Any(f => f.Situacion != SituacionFacturaBanco.NoNecesita || f.Datos.Marca is null && f.Datos.Regla is null));
        VolverAEsperarCommand = new ComandoDelegado(p => _ = VolverAEsperarAsync(p), p => !_ocupado && DelBanco(p).Any(f => f.Datos.Marca is { NecesitaFactura: false } || f.Datos.Regla is not null && f.Datos.Marca is null));
        NoLlegaraCommand = new ComandoDelegado(p => _ = DescartarAsync(p), p => !_ocupado && _modulo.Servicios.Recurrentes is not null && Recurrentes(p).Any(f => !f.Datos.Descartada));
        VolverAEsperarlaCommand = new ComandoDelegado(p => _ = DeshacerDescarteAsync(p), p => !_ocupado && _modulo.Servicios.Recurrentes is not null && Recurrentes(p).Any(f => f.Datos.Descartada));
        CopiarSeleccionadaCommand = new ComandoDelegado(() => CopiarDatos(_seleccionada), () => _seleccionada is not null);
    }

    // ---------- pestaña ----------
    public string Titulo => "Facturas pendientes";
    public string Ayuda => $"Facturas de compra que faltan de {_modulo.Servicios.RazonSocial}: desde los cargos del banco y de los proveedores recurrentes";
    public string Icono => "scan";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new Vistas.VistaPendientesBanco { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.Cerrada(this);

    // ---------- comandos ----------
    public ICommand RefrescarCommand { get; }
    public ICommand ReglasCommand { get; }
    public ICommand CopiarDatosCommand { get; }
    public ICommand EnlazarCommand { get; }
    public ICommand BuscarPorImporteCommand { get; }
    public ICommand AbrirFichaCommand { get; }
    public ICommand AbrirPdfCommand { get; }
    public ICommand VerFacturaCommand { get; }
    public ICommand AltaProveedorCommand { get; }
    public ICommand VerLineaCommand { get; }
    public ICommand VerAsientoCommand { get; }
    public ICommand AbrirMayorCommand { get; }
    public ICommand NoNecesitaCommand { get; }
    public ICommand VolverAEsperarCommand { get; }
    public ICommand NoLlegaraCommand { get; }
    public ICommand VolverAEsperarlaCommand { get; }
    public ICommand CopiarSeleccionadaCommand { get; }

    // ---------- estado ----------
    public string Subtitulo => $"{_modulo.Servicios.RazonSocial} · cargos del banco de {_modulo.Servicios.Trabajo.Ejercicio - 1} y {_modulo.Servicios.Trabajo.Ejercicio} y proveedores recurrentes";
    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public bool Ocupado { get => _ocupado; private set { if (Fijar(ref _ocupado, value)) CommandManager.InvalidateRequerySuggested(); } }

    // ---------- vistas y filtros ----------
    public IReadOnlyList<VistaPendientesBancoVM> Vistas { get; }
    public VistaPendientesBancoVM VistaActiva { get => _vistaActiva; set { if (value is not null && Fijar(ref _vistaActiva, value)) Filtrar(); } }

    /// <summary>Pone la vista del carril por su clave (Inicio y la ficha del proveedor abren «Recurrentes»).</summary>
    public void IrAVista(string clave)
    {
        if (Vistas.FirstOrDefault(v => v.Clave == clave) is { } v) VistaActiva = v;
    }

    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public IReadOnlyList<string> Bancos { get => _bancos; private set { _bancos = value; Avisar(nameof(Bancos)); } }
    public string Banco { get => _banco; set { if (Fijar(ref _banco, value ?? TodosBancos)) Filtrar(); } }
    public IReadOnlyList<string> Tipos { get => _tipos; private set { _tipos = value; Avisar(nameof(Tipos)); } }
    public string Tipo { get => _tipo; set { if (Fijar(ref _tipo, value ?? TodosTipos)) Filtrar(); } }
    public IReadOnlyList<string> Contables { get; } = [TodaSituacion, SinContabilizar, EnLa555, EnProveedor, SinCargo];

    /// <summary>
    /// Ejercicio de lo que se ve (2026-12-11): el de trabajo (por defecto), el anterior o los dos. Solo filtra lo que se enseña: la lista
    /// se calcula siempre con los dos años, para que un pago de enero pueda casar con una factura de diciembre.
    /// </summary>
    public IReadOnlyList<string> Ejercicios { get; }
    public string Ejercicio { get => _ejercicio; set { if (Fijar(ref _ejercicio, value ?? Ejercicios[0])) Filtrar(); } }

    private static string EtiquetaEjercicio(int anio) => anio.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string Contable { get => _contable; set { if (Fijar(ref _contable, value ?? TodaSituacion)) Filtrar(); } }
    public DateTime? Desde { get => _desde; set { if (Fijar(ref _desde, value)) { _desdeTexto = value is { } d ? Formatos.Fecha(d) : ""; Avisar(nameof(DesdeTexto), nameof(ErrorFechas)); Filtrar(); } } }
    public DateTime? Hasta { get => _hasta; set { if (Fijar(ref _hasta, value)) { _hastaTexto = value is { } h ? Formatos.Fecha(h) : ""; Avisar(nameof(HastaTexto), nameof(ErrorFechas)); Filtrar(); } } }

    /// <summary>Fecha «desde» escrita (dd/mm/aaaa); vacía, sin límite. Una fecha mal escrita no filtra y lo avisa <see cref="ErrorFechas"/>.</summary>
    public string DesdeTexto
    {
        get => _desdeTexto;
        set { if (!Fijar(ref _desdeTexto, value ?? "")) return; var f = LeerFecha(_desdeTexto); if (f.Valida && _desde != f.Fecha) { _desde = f.Fecha; Filtrar(); } Avisar(nameof(ErrorFechas)); }
    }

    public string HastaTexto
    {
        get => _hastaTexto;
        set { if (!Fijar(ref _hastaTexto, value ?? "")) return; var f = LeerFecha(_hastaTexto); if (f.Valida && _hasta != f.Fecha) { _hasta = f.Fecha; Filtrar(); } Avisar(nameof(ErrorFechas)); }
    }

    public string? ErrorFechas => !LeerFecha(_desdeTexto).Valida || !LeerFecha(_hastaTexto).Valida ? "Escribe la fecha como dd/mm/aaaa" : null;

    private string _desdeTexto = "";
    private string _hastaTexto = "";

    internal static (bool Valida, DateTime? Fecha) LeerFecha(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return (true, null);
        return DateTime.TryParseExact(texto.Trim(), ["dd/MM/yyyy", "d/M/yyyy", "d/M/yy", "dd/MM/yy", "d-M-yyyy", "ddMMyyyy"], Formatos.Cultura,
            System.Globalization.DateTimeStyles.None, out var f) ? (true, f.Date) : (false, null);
    }

    // ---------- filas ----------
    public IReadOnlyList<FilaPendienteVM> Filas { get => _filas; private set { _filas = value; Avisar(nameof(Filas)); } }
    public IReadOnlyList<FilaPendienteVM> Marcadas => _filas.Where(f => f.Marcado).ToList();

    public FilaPendienteVM? Seleccionada
    {
        get => _seleccionada;
        set { if (Fijar(ref _seleccionada, value)) { AvisarDetalle(); CommandManager.InvalidateRequerySuggested(); } }
    }

    public string Recuento => Formatos.Plural(_filas.Count, "fila", "filas") + " · " + Formatos.Importe(_filas.Sum(f => f.ImporteOrden))
        + (Marcadas.Count > 0 ? $" · {Formatos.Plural(Marcadas.Count, "seleccionada", "seleccionadas")}" : "");

    // ---------- detalle ----------
    private FacturaPendienteBanco? DelBancoSeleccionada => (_seleccionada as FilaPendienteBancoVM)?.Datos;
    public bool HayDetalle => _seleccionada is not null;
    public bool DetalleEsBanco => _seleccionada is FilaPendienteBancoVM;
    public string DetalleTitulo => _seleccionada is { } f ? $"{f.Emisor} · {f.Importe}" : "";
    public string DetalleSituacion => _seleccionada is { } f ? f.SituacionTexto + (f.Confianza >= 0 ? $" · confianza {f.Confianza} de 100" : "") : "";
    public string DetalleTexto => DelBancoSeleccionada?.Movimiento.Texto ?? "";
    public IReadOnlyList<string> DetalleResaltado => DelBancoSeleccionada is { } d
        ? d.Clasificacion.Pistas.Select(p => p.Resaltar).Concat([d.Lectura.NifAcreedor, d.Lectura.NumeroFactura, d.Lectura.Referencia])
            .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        : [];
    public IReadOnlyList<PistaPendienteVM> DetallePistas => DelBancoSeleccionada?.Clasificacion.Pistas.Select(p => new PistaPendienteVM(p)).ToList() ?? [];
    public string DetalleProveedor => _seleccionada switch
    {
        FilaRecurrenteVM r => r.Tercero,
        FilaPendienteBancoVM { Datos: var d } when d.Tercero is { } t =>
            t.Tercero.Nombre + (t.Tercero.Nif is { Length: > 0 } nif ? $" ({nif})" : "") + (t.PorNif ? " · por el NIF" : t.NombreExacto ? " · por el nombre exacto" : " · por el nombre"),
        FilaPendienteBancoVM { Datos: var d } => $"Ningún proveedor ni acreedor coincide: el banco dice «{d.Lectura.Emisor}»" + (d.Lectura.NifAcreedor is { } n ? $" (NIF {n})" : "") + "."
            + (d.Situacion == SituacionFacturaBanco.NoNecesita ? "" : " Clic derecho › «Dar de alta el proveedor…»."),
        _ => "",
    };
    public string DetalleUltima => _seleccionada?.TextoUltima is { } u ? "Última factura: " + u
        : _seleccionada is FilaPendienteBancoVM { Datos.Tercero: not null } ? "Sin facturas de compra registradas" : "";
    public string DetalleCorreo => DelBancoSeleccionada?.Tercero?.Tercero.Email is { Length: > 0 } e ? "Correo: " + e : "";
    public bool DetalleRecurrente => _seleccionada?.Recurrente is not null;
    public string DetalleRecurrenteTexto => _seleccionada?.Recurrente is { } r
        ? FilaPendienteVM.ExplicarRecurrente(r) + (_seleccionada is FilaPendienteBancoVM ? " Este cargo del banco es su pago: no la persigas dos veces." : " No hay ningún cargo del banco que la cubra.")
        : "";
    public string DetalleEncontrada => DelBancoSeleccionada?.Encontrada is { } enc
        ? $"Factura del mismo importe sin enlazar: {enc.Numero} del {Formatos.Fecha(enc.Fecha)}{(enc.Proveedor is { } p ? ", de " + p : "")}. Clic derecho › «Enlazar con la factura encontrada»." : "";
    public string DetalleRegla => DelBancoSeleccionada is not { } d ? ""
        : d.Marca is { } m ? $"Marcada {(m.NecesitaFactura ? "«sí espera factura»" : $"«no necesita factura» ({m.Motivo})")} por {m.Operador} el {m.FechaHora:dd/MM/yyyy HH:mm}"
        : d.Regla is { } r ? $"Regla aprendida: {r.Descripcion} → {r.Motivo} ({r.Operador}, {r.FechaHora:dd/MM/yyyy})" : "";
    public string DetalleDatos => _seleccionada?.DatosParaPedir ?? "";

    private void AvisarDetalle() => Avisar(nameof(HayDetalle), nameof(DetalleEsBanco), nameof(DetalleTitulo), nameof(DetalleSituacion), nameof(DetalleTexto), nameof(DetalleResaltado),
        nameof(DetallePistas), nameof(DetalleProveedor), nameof(DetalleUltima), nameof(DetalleCorreo), nameof(DetalleRecurrente), nameof(DetalleRecurrenteTexto),
        nameof(DetalleEncontrada), nameof(DetalleRegla), nameof(DetalleDatos));

    // ---------- carga ----------
    public async Task CargarAsync()
    {
        if (Ocupado) return;
        try
        {
            if (_todas.Count == 0) Estado = EstadoVista.Cargando;
            Ocupado = true;
            var trabajo = _modulo.Servicios.Trabajo;
            _datos = await _accesos.Servicio.ListarAsync(trabajo.IdSociedad, trabajo.Ejercicio);
            var recurrentes = await RecurrentesAsync(trabajo.IdSociedad);
            var (porLinea, sueltas) = CruceRecurrentesBanco.Cruzar(_datos, recurrentes);
            var marcadas = _todas.Where(f => f.Marcado).Select(f => f.Clave).ToHashSet();
            _todas =
            [
                .. _datos.Select(d => new FilaPendienteBancoVM(d, porLinea.GetValueOrDefault(d.Linea.Id), AlMarcar)),
                .. sueltas.Select(r => new FilaRecurrenteVM(r, AlMarcar)),
            ];
            foreach (var f in _todas) f.Marcado = marcadas.Contains(f.Clave);
            Bancos = [TodosBancos, .. _datos.Select(d => d.Linea.NombreBanco).Where(b => b.Length > 0).Distinct().Order(StringComparer.CurrentCulture)];
            Tipos = [TodosTipos, .. _datos.Select(d => d.Lectura.Tipo).Distinct().Order(StringComparer.CurrentCulture)];
            if (!Bancos.Contains(_banco)) { _banco = TodosBancos; Avisar(nameof(Banco)); }
            if (!Tipos.Contains(_tipo)) { _tipo = TodosTipos; Avisar(nameof(Tipo)); }
            Filtrar();
            Avisar(nameof(Subtitulo));
        }
        catch (Exception ex)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer los movimientos del banco ni las facturas de compra.",
                "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) para volver a intentarlo; si se repite, avisa a quien te da soporte.");
        }
        finally { Ocupado = false; }
    }

    /// <summary>Periodos recurrentes sin factura, también los descartados (compras/facturas-recurrentes-pendientes). Sin el servicio, ninguno.</summary>
    private async Task<IReadOnlyList<FacturaRecurrentePendiente>> RecurrentesAsync(string idSociedad)
    {
        if (_modulo.Servicios.Recurrentes is not { } recurrentes) return [];
        try { return await recurrentes.PendientesAsync(idSociedad, mostrarDescartadas: true); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return []; }
    }

    /// <summary>Aplica la vista y los filtros, recalcula los recuentos del carril y conserva la selección.</summary>
    internal void Filtrar()
    {
        var actual = _seleccionada?.Clave;
        var filtradas = _todas.Where(PasaFiltros).ToList();
        foreach (var v in Vistas)
        {
            var de = filtradas.Where(v.Incluye).ToList();
            v.Recuento = Formatos.Recuento(de.Count);
            v.Importe = Formatos.Importe(de.Sum(f => f.ImporteOrden));
        }
        Filas = filtradas.Where(_vistaActiva.Incluye).OrderByDescending(f => f.FechaOrden).ThenByDescending(f => f.ImporteOrden).ToList();
        Seleccionada = _filas.FirstOrDefault(f => f.Clave == actual) ?? _filas.FirstOrDefault();
        AvisarDetalle();
        Estado = _filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _filas.Count > 0 ? ""
            : _todas.Count == 0 ? "No falta ninguna factura: ni cargos del banco que la esperen ni proveedores recurrentes sin su última factura."
            : $"Nada en «{_vistaActiva.Nombre}» con estos filtros. Prueba la vista «Todas» o quita filtros.";
        AlMarcar();
    }

    private bool PasaFiltros(FilaPendienteVM f)
    {
        if (_ejercicio != Ejercicios[2] && EtiquetaEjercicio(f.Ejercicio) != _ejercicio) return false;
        if (_banco != TodosBancos && !string.Equals(f.Banco, _banco, StringComparison.Ordinal)) return false;
        if (_tipo != TodosTipos && !string.Equals(f.Tipo, _tipo, StringComparison.Ordinal)) return false;
        var contable = (f as FilaPendienteBancoVM)?.Datos.SituacionContable;
        if (_contable == SinContabilizar && contable != SituacionContableBanco.SinContabilizar
            || _contable == EnLa555 && contable != SituacionContableBanco.En555
            || _contable == EnProveedor && contable != SituacionContableBanco.EnProveedor
            || _contable == SinCargo && f is not FilaRecurrenteVM) return false;
        if (_desde is { } desde && f.FechaOrden < desde.Date) return false;
        if (_hasta is { } hasta && f.FechaOrden > hasta.Date) return false;
        var t = _texto.Trim();
        if (t.Length == 0) return true;
        return Contiene((f as FilaPendienteBancoVM)?.Datos.Movimiento.Texto, t) || Contiene(f.Emisor, t) || Contiene(f.Tercero, t)
            || Contiene(f.Importe, t) || Contiene(f.ImporteOrden.ToString(Formatos.Cultura), t);
    }

    private static bool Contiene(string? texto, string buscado) =>
        texto is not null && Formatos.Cultura.CompareInfo.IndexOf(texto, buscado, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    private void AlMarcar()
    {
        if (_marcando) return;
        Avisar(nameof(Recuento));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Clic derecho en una fila sin marcar: se queda marcada solo ella.</summary>
    public void MarcarSolo(FilaPendienteVM fila)
    {
        if (fila.Marcado) return;
        _marcando = true;
        foreach (var f in _filas) f.Marcado = ReferenceEquals(f, fila);
        _marcando = false;
        AlMarcar();
    }

    /// <summary>Las filas sobre las que actúa un comando: la del parámetro, las marcadas o la del detalle.</summary>
    private IReadOnlyList<FilaPendienteVM> Elegidas(object? p) =>
        p is FilaPendienteVM f ? [f] : Marcadas is { Count: > 0 } m ? m : _seleccionada is { } s ? [s] : [];

    private FilaPendienteVM? Unica(object? p) => Elegidas(p) is { Count: 1 } e ? e[0] : null;

    /// <summary>De las elegidas, los cargos del banco (las acciones de la línea N43 no valen para un periodo recurrente).</summary>
    private IReadOnlyList<FilaPendienteBancoVM> DelBanco(object? p) => Elegidas(p).OfType<FilaPendienteBancoVM>().ToList();

    private FilaPendienteBancoVM? UnicaBanco(object? p) => Unica(p) as FilaPendienteBancoVM;

    /// <summary>De las elegidas, los periodos recurrentes sin cargo («No llegará» y «Volver a esperarla»).</summary>
    private IReadOnlyList<FilaRecurrenteVM> Recurrentes(object? p) => Elegidas(p).OfType<FilaRecurrenteVM>().ToList();

    private Actor Operador => _modulo.Servicios.Operador ?? new Actor(Environment.UserName);

    // ---------- acciones ----------
    private void CopiarDatos(object? p)
    {
        var filas = Elegidas(p);
        if (filas.Count == 0) return;
        var texto = string.Join(Environment.NewLine + Environment.NewLine, filas.Select(f => f.DatosParaPedir));
        if (_modulo.Dialogos.Copiar(texto))
            _modulo.Avisar($"Copiados los datos para pedir {Formatos.Plural(filas.Count, "factura", "facturas")}: pégalos en el correo al proveedor.");
        else
            _modulo.Dialogos.MostrarErrores("No he podido copiar", [new Nucleo.Resultados.Error("FacturasBanco.CopiarFallo",
                "No he podido copiar los datos al portapapeles.", null, "Otro programa lo tenía ocupado en ese momento.", "Vuelve a intentarlo dentro de un momento.")]);
    }

    private async Task DescartarAsync(object? p)
    {
        var filas = Recurrentes(p).Where(f => !f.Datos.Descartada).ToList();
        if (filas.Count == 0 || _modulo.Servicios.Recurrentes is not { } servicio) return;
        Ocupado = true;
        try
        {
            var n = await servicio.DescartarAsync(_modulo.Servicios.Trabajo.IdSociedad, filas.Select(f => (f.Datos.IdProveedor, f.Datos.Periodo)).ToList(), Operador);
            _modulo.Avisar($"{Formatos.Plural(n, "periodo descartado", "periodos descartados")}: pasan a «No necesita factura» y dejan de contar en Inicio. «Volver a esperarla» lo deshace.");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido descartarlas", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Recurrentes.DescartarFallo",
                "No he podido descartar los periodos seleccionados: siguen como pendientes.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task DeshacerDescarteAsync(object? p)
    {
        var filas = Recurrentes(p).Where(f => f.Datos.Descartada).ToList();
        if (filas.Count == 0 || _modulo.Servicios.Recurrentes is not { } servicio) return;
        Ocupado = true;
        try
        {
            var n = await servicio.DeshacerDescarteAsync(_modulo.Servicios.Trabajo.IdSociedad, filas.Select(f => (f.Datos.IdProveedor, f.Datos.Periodo)).ToList());
            _modulo.Avisar($"{Formatos.Plural(n, "periodo vuelve", "periodos vuelven")} a esperarse como pendiente.");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido deshacer el descarte", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Recurrentes.DeshacerFallo",
                "No he podido deshacer el descarte de los periodos seleccionados: siguen descartados.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task Llamar(Func<IReadOnlyList<int>, Task>? accion, IReadOnlyList<int> ids)
    {
        if (accion is null || ids.Count == 0) return;
        try { await accion(ids); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido abrir Líneas N43", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.AbrirLineasFallo",
                "No he podido abrir las líneas en Líneas N43.", "No he podido comunicarme con la base de datos o ha fallado algo inesperado.",
                "Ábrela desde Bancos › Líneas N43 buscando por el importe; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
    }

    private async Task EnlazarAsync(object? p)
    {
        if (UnicaBanco(p) is not { Datos.Encontrada: { } enc } fila) return;
        var opcion = _modulo.Dialogos.Preguntar("Enlazar con la factura encontrada",
            $"¿Enlazo el cargo de {fila.Importe} del {fila.Fecha} ({fila.Emisor}) con la factura {enc.Numero} del {Formatos.Fecha(enc.Fecha)}{(enc.Proveedor is { } pv ? " de " + pv : "")}?",
            ["Es el mismo enlace que «Buscar por importe» en Líneas N43: la línea sale de esta lista y, si está contabilizada por ProContaVF, se actualizan los textos de su asiento.",
             fila.Datos.Pago is { } pago
                 ? $"Después repaso la numeración de la {pago.Subcuenta}: si el pago no lleva otro número, toma el de esta factura."
                 : "No cambia la cuenta de la línea: si sigue en la 555, ponle la del proveedor en Líneas N43."],
            new OpcionMensaje("Enlazar", "Enlaza la factura con la línea N43", Principal: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (opcion != 0) return;
        Ocupado = true;
        try
        {
            var r = await _accesos.Servicio.EnlazarAsync(_modulo.Servicios.Trabajo.IdSociedad, fila.IdLinea, enc.IdRegistro, Operador,
                fila.Datos.Pago, _modulo.Servicios.Trabajo.Ejercicio);
            if (r.Rechazadas.Count > 0) _modulo.Dialogos.MostrarErrores("No he podido enlazar la factura", r.Rechazadas.Values.ToList());
            else _modulo.Avisar($"Factura {enc.Numero} enlazada con el cargo de {fila.Importe} del {fila.Fecha}." + (r.Avisos.Count > 0 ? " " + string.Join(" ", r.Avisos) : ""));
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido enlazar la factura", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.EnlazarFallo",
                "No he podido enlazar la factura con la línea N43: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task AbrirPdfAsync(object? p)
    {
        if (Unica(p) is not { IdRegistroUltima: int idRegistro } fila) return;
        string? ruta = null;
        if (_modulo.Servicios.Recurrentes is { } recurrentes)
        {
            try { ruta = await recurrentes.RutaPdfAsync(_modulo.Servicios.Trabajo.IdSociedad, idRegistro); }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }
        if (ruta is { Length: > 0 } && File.Exists(ruta))
        {
            _modulo.Dialogos.Abrir(ruta);
            return;
        }
        var opcion = _modulo.Dialogos.Preguntar("No encuentro el PDF",
            $"La última factura de {fila.Tercero}{(fila.TextoUltima is { } u ? $" ({u})" : "")} no tiene PDF guardado o no está en su carpeta: se ha movido o borrado.",
            ["En Facturas de compra puedes ver la factura y, con clic derecho, sustituir o localizar su PDF."],
            new OpcionMensaje("Ver en Facturas de compra", "Abre Facturas de compra con esa factura a la vista", Principal: true),
            new OpcionMensaje("Cerrar", "Cierra el aviso"));
        if (opcion == 0) _modulo.AbrirFactura(idRegistro);
    }

    private async Task AltaProveedorAsync(object? p)
    {
        if (UnicaBanco(p) is not { Datos.Tercero: null } fila || _modulo.Servicios.AltaProveedor is not { } alta) return;
        var lectura = fila.Datos.Lectura;
        var nif = lectura.NifAcreedor ?? lectura.Nifs.FirstOrDefault() ?? "";
        var razon = lectura.EmisorUtil ? (lectura.Emisor.StartsWith("PayPal → ", StringComparison.Ordinal) ? lectura.Emisor["PayPal → ".Length..] : lectura.Emisor) : "";
        string? creado = null;
        var guardado = _modulo.Dialogos.PedirDatosProveedor(new ProConta.Compras.Proveedores.DatosAltaProveedor(nif, razon),
            $"Datos leídos del banco ({fila.Banco}, {fila.Fecha}): compruébalos con la factura o el registro mercantil.", null, async datos =>
            {
                var r = await alta.AltaAsync(_modulo.Servicios.Trabajo, datos);
                if (!r.EsCorrecto) return r.Error!.Mensaje + (r.Error.AccionCorrectora is { } a ? " " + a : "");
                creado = $"{r.Valor.Nombre} ({r.Valor.Cuenta})";
                return null;
            });
        if (!guardado) return;
        _modulo.Avisar($"Proveedor {creado} dado de alta: la línea ya lo reconoce.");
        await CargarAsync();
    }

    private async Task NoNecesitaAsync(object? p)
    {
        var filas = DelBanco(p);
        if (filas.Count == 0) return;
        var patrones = filas.Select(f => f.Datos.PatronRegla).Distinct().ToList();
        var patron = patrones.Count == 1 ? patrones[0] : null;
        var emisor = patron is { } pt ? (pt.Tipo == TipoPatronEmisor.Nif ? $"NIF del acreedor {pt.Patron}" : $"el texto «{pt.Patron}»") : null;
        var motivo = filas.Select(f => f.Datos.Clasificacion.Motivo).FirstOrDefault(m => m is not null) ?? ClasificadorFacturasBanco.Motivos[^1];
        var respuesta = _modulo.Dialogos.PedirNoNecesitaFactura(filas.Count, emisor, ClasificadorFacturasBanco.Motivos, motivo);
        if (respuesta is not { } r) return;
        Ocupado = true;
        try
        {
            if (r.TodoElEmisor && patron is { } regla)
            {
                var g = await _accesos.Servicio.GuardarReglaAsync(_modulo.Servicios.Trabajo.IdSociedad, regla.Tipo, regla.Patron, r.Motivo, Operador);
                if (!g.EsCorrecto) { _modulo.Dialogos.MostrarErrores("No he podido guardar la regla", [g.Error!]); return; }
                // La marca de «sí espera» de estas líneas se quita para que mande la regla.
                await _accesos.Servicio.QuitarMarcaAsync(filas.Select(f => f.IdLinea).ToList());
                _modulo.Avisar($"Regla guardada: lo de {emisor} no necesita factura ({r.Motivo}). Se revisa o quita en «Reglas aprendidas…».");
            }
            else
            {
                var n = await _accesos.Servicio.MarcarAsync(filas.Select(f => f.IdLinea).ToList(), false, r.Motivo, Operador);
                _modulo.Avisar($"{Formatos.Plural(n, "línea marcada", "líneas marcadas")} «No necesita factura» ({r.Motivo}). «Volver a esperar factura» lo deshace.");
            }
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido guardarlo", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.MarcarFallo",
                "No he podido guardar que no necesitan factura: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task VolverAEsperarAsync(object? p)
    {
        var filas = DelBanco(p).Where(f => f.Datos.Marca is { NecesitaFactura: false } || f.Datos.Regla is not null && f.Datos.Marca is null).ToList();
        if (filas.Count == 0) return;
        Ocupado = true;
        try
        {
            var n = await _accesos.Servicio.VolverAEsperarAsync(filas.Select(f => f.Datos).ToList(), Operador);
            _modulo.Avisar($"{Formatos.Plural(n, "línea vuelve", "líneas vuelven")} a esperar factura." +
                (filas.Any(f => f.Datos.Regla is not null) ? " La regla del emisor sigue para las demás líneas: se quita en «Reglas aprendidas…»." : ""));
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido deshacerlo", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.VolverFallo",
                "No he podido quitar la marca de «No necesita factura»: no ha cambiado nada.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Pulsa Refrescar (F5) y vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
        }
        finally { Ocupado = false; }
        await CargarAsync();
    }

    private async Task ReglasAsync()
    {
        var idSociedad = _modulo.Servicios.Trabajo.IdSociedad;
        IReadOnlyList<ReglaEmisorSinFactura> reglas;
        try { reglas = await _accesos.Servicio.ReglasAsync(idSociedad); }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No he podido leer las reglas", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "FacturasBanco.ReglasFallo",
                "No he podido leer las reglas aprendidas.", "No he podido comunicarme con la base de datos (la red o el servidor no responden) o ha fallado algo inesperado.",
                "Vuelve a intentarlo; si se repite, pulsa «Copiar» en el aviso y pásaselo a quien te da soporte.")]);
            return;
        }
        var quitadas = 0;
        _modulo.Dialogos.MostrarReglasEmisores(reglas, async regla =>
        {
            try
            {
                await _accesos.Servicio.QuitarReglaAsync(idSociedad, regla.Id);
                quitadas++;
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return "No he podido quitar la regla: " + ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "", "", "Vuelve a intentarlo.");
            }
        });
        if (quitadas > 0)
        {
            _modulo.Avisar($"{Formatos.Plural(quitadas, "regla quitada", "reglas quitadas")}: sus líneas vuelven a la clasificación por pistas.");
            await CargarAsync();
        }
    }
}
