using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Ventas;
using ProConta.Seguridad.Permisos;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Opción de una lista de la ficha (origen, activo, concepto, IVA); Id null es «sin elegir».</summary>
public sealed record OpcionVenta(object? Id, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>Fila del listado de ventas por facturar.</summary>
public sealed class FilaVentaVM(VentaPorFacturar datos, string origen, string cliente, string activo, string concepto, string iva) : ModeloVista
{
    public VentaPorFacturar Datos { get; } = datos;
    public int Id => Datos.IdVentaPorFacturar;
    public DateTime Fecha => Datos.FechaReferencia;
    public string TextoFecha => Formatos.Fecha(Datos.FechaReferencia);
    public string Salida => Datos.FechaFin is DateTime f ? Formatos.Fecha(f) : "";
    public string Origen { get; } = origen;
    public string Cliente { get; } = cliente;
    public string Activo { get; } = activo;
    public string Concepto { get; } = concepto;
    public string Iva { get; } = iva;
    /// <summary>Nombre del huésped o titular (dato personal; facturacion/reservas 2026-11-30 10:11).</summary>
    public string Huesped => Datos.Titular ?? "";
    public string Referencia => Datos.Referencia ?? "";
    public decimal Cantidad => Datos.Cantidad;
    public string TextoCantidad => Texto.Cantidad(Datos.Cantidad);
    public decimal Importe => Datos.Importe;
    public string TextoImporte => Formatos.Importe(Datos.Importe);
    public string TextoComision => Datos.Comision is decimal c ? Formatos.Importe(c) : "";
    public string Estado => VentaPorFacturar.TextoEstado(Datos.Estado);
    public string Factura => Datos.FacturadaFuera ? "ERP" : Datos.RotuloFactura ?? "";
    public string Fuente => Datos.Fuente switch { FuenteVenta.Avaibook => "Avaibook", FuenteVenta.Erp => "ERP", _ => "Manual" };
    public bool TieneIncidencia => !string.IsNullOrWhiteSpace(Datos.Incidencia);

    /// <summary>Personas de la reserva para el impuesto turístico, con los menores exentos si los hay («4 · 1 menor»).</summary>
    /// <remarks>Con lo que confirmó el huésped en la web (confirmar-personas) añade bebés y mascotas: «4 · 1 menor · 1 bebé · 1 mascota».</remarks>
    public string Personas
    {
        get
        {
            if (Datos.Personas is not int p) return "";
            var partes = new List<string> { p.ToString(Formatos.Cultura) };
            if (Datos.Menores is int m and > 0) partes.Add(Formatos.Plural(m, "menor", "menores"));
            if (Datos.Bebes is int b and > 0) partes.Add(Formatos.Plural(b, "bebé", "bebés") + (Datos.Cuna ? " con cuna" : ""));
            if (Datos.Mascotas is int ma and > 0) partes.Add(Formatos.Plural(ma, "mascota", "mascotas"));
            return string.Join(" · ", partes);
        }
    }

    /// <summary>Tasa turística pagada en la web de huéspedes (con IVA) o, si se le mandó el enlace y aún no ha pagado, «enviado» (enlace-para-el-huesped).</summary>
    public decimal? TasaWeb => Datos.TasaCobrada;
    public string TextoTasaWeb => Datos.TasaCobrada is decimal t ? Formatos.Importe(t) : Datos.EnlaceTasaEnviado is not null ? "enviado" : "";

    /// <summary>Venta no anulada sin número de personas: no entra en el impuesto turístico hasta completarla.</summary>
    public bool SinPersonas => !Datos.Anulada && Datos.Personas is null;

    public bool Contiene(string texto) =>
        string.IsNullOrWhiteSpace(texto) || new[] { Origen, Cliente, Activo, Concepto, Datos.Referencia, Datos.Descripcion, Datos.Titular, Datos.Notas, Factura, Id.ToString(Formatos.Cultura) }
            .Any(c => c?.Contains(texto.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);
}

/// <summary>
/// Pantalla «Ventas por facturar» (facturacion/pantallas, derivado de facturacion/reservas 2026-11-14 11:45): listado
/// filtrable de las ventas de la sociedad y, a la derecha, la ficha de la activa, editable mientras está pendiente, con
/// Guardar/Cancelar al pie. El concepto, el IVA y el cliente de cada venta salen de su regla de venta salvo que la ficha
/// ponga otros. Las acciones sobre las ventas seleccionadas van en el menú contextual; las generales («Importar de
/// Avaibook…», «Facturar todo» y «Nueva venta»), en la cabecera (propietario 2026-11-14 17:03).
/// </summary>
public sealed class ListadoVentasVM : ModeloVista, IPestanaTrabajo
{
    /// <summary>Valor del filtro «Pendientes de meses cerrados» (propietario 2026-11-14 19:59).</summary>
    private const string MesesCerrados = "MesesCerrados";

    /// <summary>Valor del filtro «Sin personas» (facturacion/reservas/impuesto-turistico): no entran en el impuesto turístico.</summary>
    private const string SinPersonas = "SinPersonas";

    private readonly ModuloFacturacion _modulo;
    private readonly ServiciosFacturacion _s;
    private readonly ServicioVentas _ventas;
    private List<FilaVentaVM> _todas = [];
    private object? _vista;
    private EstadoVista _estado = EstadoVista.Cargando;
    private string _mensajeEstado = "";
    private FilaVentaVM? _activa;
    private IReadOnlyList<FilaVentaVM> _seleccion = [];
    private string _texto = "";
    private OpcionFiltro _filtroEstado;
    private OpcionVenta _filtroOrigen = new(null, "Todos los orígenes");
    private OpcionVenta _filtroActivo = new(null, "Todos los activos");
    private OpcionVenta _filtroEjercicio;
    private bool _puedeEditar;
    private int _cargas;
    private IReadOnlyDictionary<int, string> _clientes = new Dictionary<int, string>();
    private IReadOnlyList<OrigenVenta> _origenes = [];
    private IReadOnlyList<ReglaVenta> _reglas = [];
    private IReadOnlyDictionary<int, string> _nombresConcepto = new Dictionary<int, string>();
    private IReadOnlyList<ActivoVenta> _activos = [];
    private IReadOnlyList<AlojamientoAvaibook> _alojamientos = [];
    private int _tipoIvaTasa = ServicioWebHuespedes.TipoIvaPorDefecto;
    private EstadoNuki _estadoNuki = new(null, []);
    private bool _creandoCodigo;
    private int _pestana;

    internal ListadoVentasVM(ModuloFacturacion modulo, ServicioVentas ventas)
    {
        _modulo = modulo;
        _s = modulo.Servicios;
        _ventas = ventas;
        OpcionesEstado = [new("Todos los estados", null), new("Pendientes", nameof(EstadoVenta.Pendiente)), new("Pendientes de meses cerrados", MesesCerrados), new("En borrador", nameof(EstadoVenta.EnBorrador)),
            new("Facturadas", nameof(EstadoVenta.Facturada)), new("Anuladas", nameof(EstadoVenta.Anulada)), new("Con incidencia", "Incidencia"), new("Sin personas", SinPersonas)];
        _filtroEstado = OpcionesEstado[1];
        // Por defecto, las ventas con entrada en el ejercicio de trabajo.
        _filtroEjercicio = new OpcionVenta(_s.Trabajo.Ejercicio, _s.Trabajo.Ejercicio.ToString(Formatos.Cultura));
        OpcionesEjercicio.Add(new OpcionVenta(null, "Todos los ejercicios"));
        OpcionesEjercicio.Add(_filtroEjercicio);

        NuevaCommand = new ComandoDelegado(Nueva, () => _puedeEditar);
        GuardarCommand = new ComandoDelegado(() => _ = GuardarFichaAsync(), () => _puedeEditar && FichaCambiada && (FichaEditable || !_principalCambiado));
        CancelarCommand = new ComandoDelegado(CancelarFicha, () => FichaCambiada);
        ElegirClienteCommand = new ComandoDelegado(() => _ = ElegirClienteAsync(), () => FichaEditable);
        QuitarClienteCommand = new ComandoDelegado(() => { _fIdCliente = null; FichaCliente = "El de la regla"; Cambio(); }, () => FichaEditable && _fIdCliente is not null);
        AnularCommand = new ComandoDelegado(() => _ = AnularAsync(true), () => _puedeEditar && AAnular.Count > 0);
        ReactivarCommand = new ComandoDelegado(() => _ = AnularAsync(false), () => _puedeEditar && AReactivar.Count > 0);
        EliminarCommand = new ComandoDelegado(() => _ = EliminarAsync(), () => _puedeEditar && AEliminar.Count > 0);
        FacturarSeleccionadasCommand = new ComandoDelegado(() => _ = FacturarAsync(AFacturar, seleccion: true), () => _puedeEditar && AFacturar.Count > 0);
        FacturarTodoCommand = new ComandoDelegado(() => _ = FacturarAsync(Filas.ToList(), seleccion: false), () => _puedeEditar && Filas.Any(f => f.Datos.Estado == EstadoVenta.Pendiente));
        ImportarCommand = new ComandoDelegado(() => _ = ImportarAsync(), () => _puedeEditar && _modulo.Avaibook is not null);
        ImportarFicherosCommand = new ComandoDelegado(() => _ = ImportarFicherosAsync(), () => _puedeEditar && _modulo.FicherosAvaibook is not null);
        CopiarEnlaceCobroCommand = new ComandoDelegado(() => _ = CopiarEnlaceCobroAsync(), () => _puedeEditar && _modulo.WebHuespedes is not null && Ambito is [{ Datos.Anulada: false }]);
        EnviarEnlaceCobroCommand = new ComandoDelegado(() => _ = EnviarEnlaceCobroAsync(),
            () => _puedeEditar && _modulo.WebHuespedes is { PuedeEnviar: true } && Ambito is [{ Datos.Anulada: false, Datos.IdApiAvaibook: not null }]);
        CopiarEnlacePersonasCommand = new ComandoDelegado(() => _ = CopiarEnlaceCobroAsync(personas: true), () => _puedeEditar && _modulo.WebHuespedes is not null && Ambito is [{ Datos.Anulada: false }]);
        EnviarEnlacePersonasCommand = new ComandoDelegado(() => _ = EnviarEnlaceCobroAsync(personas: true),
            () => _puedeEditar && _modulo.WebHuespedes is { PuedeEnviar: true } && Ambito is [{ Datos.Anulada: false, Datos.IdApiAvaibook: not null }]);
        CrearCodigoAccesoCommand = new ComandoDelegado(() => _ = CrearCodigoAccesoAsync(), () => !_creandoCodigo && MotivoNoCrearCodigo is null);
        EnviarCodigoAccesoCommand = new ComandoDelegado(() => _ = EnviarCodigoAccesoAsync(),
            () => _puedeEditar && _modulo.Nuki is { PuedeEnviar: true } && Ambito is [{ Datos.Anulada: false, Datos.IdApiAvaibook: not null, Datos.CodigoAcceso: { Length: > 0 } }]);
        TasaMetalicoCommand = new ComandoDelegado(() => _ = TasaMetalicoAsync(),
            () => _puedeEditar && Ambito is [{ Datos.Anulada: false, Datos.EstanciaExenta: false } f] && !f.Datos.TasaPagadaEnWeb);
        CopiarTelefonoCommand = new ComandoDelegado(CopiarTelefono, () => Ambito is [{ Datos.TelefonoTitular: { Length: > 0 } }]);
        // integraciones/whatsapp E5: escribir al huésped y su historial conjunto de Avaibook y WhatsApp.
        EnviarWhatsAppCommand = new ComandoDelegado(() => _ = EnviarWhatsAppAsync(), () => _modulo.WhatsApp is not null && _modulo.MensajesAvaibook is not null && Ambito is [{ Datos.Anulada: false }]);
        MensajesReservaCommand = new ComandoDelegado(() => _ = MensajesReservaAsync(), () => _modulo.MensajesAvaibook is not null && Ambito is [_]);
        VerFacturaCommand = new ComandoDelegado(() => { if (Ambito is [{ Datos.IdFactura: int id }]) _modulo.AbrirFactura(id); }, () => Ambito is [{ Datos.IdFactura: not null }]);
        RefrescarCommand = new ComandoDelegado(() => _ = ActualizarAsync());
        LimpiarFiltrosCommand = new ComandoDelegado(LimpiarFiltros, () => HayFiltros);
        VerTodasCommand = new ComandoDelegado(() => FiltroEstado = OpcionesEstado[0], () => _filtroEstado != OpcionesEstado[0]);
        Calendario = new CalendarioVentasVM(this, _s.Trabajo.Ejercicio);
        Planning = new PlanningVentasVM(this, _s.Trabajo.Ejercicio);
        Cerraduras = new CerradurasVentasVM(this);
        Mensajes = new MensajesHuespedesVM(new ContextoMensajesHuespedes(() => _modulo.MensajesHuespedes, () => _puedeEditar, _s.Trabajo.IdSociedad,
            () => _alojamientos.Where(a => a.Activo && a.IdActivo is not null).Select(a => a.IdActivo!.Value).Distinct()
                .Select(id => new PisoMensajeVM(id, _activos.FirstOrDefault(a => a.IdActivo == id)?.Nombre ?? $"Activo {id}")).ToList(),
            _s.Actor.Nombre, AvisarEstado, t => _modulo.Dialogos.CopiarTexto(t), d => _modulo.Dialogos.AbrirWeb(d),
            (titulo, mensaje, pasos) => _modulo.Dialogos.Preguntar(titulo, mensaje, pasos, AvisoErrores.Entendido))
        {
            Confirmar = (titulo, mensaje, accion) => _modulo.Dialogos.Preguntar(titulo, mensaje, null,
                new OpcionMensaje("Cancelar", "Lo deja como está", Cancelar: true), new OpcionMensaje(accion, mensaje, Principal: true)) == 1,
        });
    }

    // ---------- pestañas interiores (planilla-de-reservas, entrega 1) ----------

    /// <summary>Pestaña «Calendario» de la pantalla, con las mismas ventas que el listado.</summary>
    public CalendarioVentasVM Calendario { get; }

    /// <summary>Pestaña «Planning» (planilla-de-reservas/planning, entrega 2), con las mismas ventas que el listado.</summary>
    public PlanningVentasVM Planning { get; }

    /// <summary>Pestaña «Cerraduras» (integraciones/nuki/gestion-cerraduras): las cerraduras Nuki, sus códigos y su registro. Solo se ve con Nuki.</summary>
    public CerradurasVentasVM Cerraduras { get; }

    /// <summary>Pestaña «Mensajes» (facturacion/reservas/mensajes-a-huespedes): los mensajes que recibe el huésped y lo pegado en las plantillas de Avaibook.</summary>
    public MensajesHuespedesVM Mensajes { get; }

    /// <summary>Número de la pestaña «Mensajes».</summary>
    public const int PestanaMensajes = 4;

    /// <summary>Número de la pestaña «Cerraduras».</summary>
    public const int PestanaCerraduras = 3;

    /// <summary>Pestaña interior elegida: 0, «Listado»; 1, «Calendario»; 2, «Planning»; 3, «Cerraduras»; 4, «Mensajes».</summary>
    public int Pestana
    {
        get => _pestana;
        set
        {
            if (!Fijar(ref _pestana, value)) return;
            // En el calendario y el planning las acciones van solo sobre la reserva elegida en ellos (sin ella, sobre ninguna); al volver, la vista devuelve
            // la selección de la tabla. Al abrirlos se pregunta a la web de huéspedes qué tasas se han pagado (propietario 2026-12-26 13:40).
            if (EnCalendario) Calendario.AlMostrar();
            if (EnPlanning) Planning.AlMostrar();
            if (EnCalendario || EnPlanning) _ = ConsultarTasasWebAsync(forzar: false);
            // En «Cerraduras» las acciones de las ventas no van sobre ninguna (sus códigos tienen su propio menú) y se lee el estado de Nuki.
            if (EnCerraduras)
            {
                SeleccionarDesdeCalendario(null);
                Cerraduras.AlMostrar();
            }
            else Cerraduras.AlOcultar();
            if (EnMensajes)
            {
                SeleccionarDesdeCalendario(null);
                _ = Mensajes.AlMostrar();
            }
            else Mensajes.AlOcultar();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    internal bool EnCalendario => _pestana == 1;
    internal bool EnPlanning => _pestana == 2;
    internal bool EnCerraduras => _pestana == PestanaCerraduras;
    internal bool EnMensajes => _pestana == PestanaMensajes;

    /// <summary>En «Calendario» o «Planning»: las acciones del menú contextual van sobre la reserva elegida allí.</summary>
    internal bool EnVistaReservas => EnCalendario || EnPlanning || EnCerraduras || EnMensajes;

    // ---------- tasas pagadas en la web (planilla-de-reservas/planning) ----------

    private DateTime _ultimaConsultaWeb = DateTime.MinValue;
    private bool _consultandoWeb;

    /// <summary>Segundos que deben pasar entre dos consultas a la web al cambiar de pestaña («Actualizar» pregunta siempre).</summary>
    private const int SegundosEntreConsultas = 60;

    /// <summary>
    /// Pregunta a la web de huéspedes qué tasas se han pagado y, si apunta alguna, vuelve a leer las ventas. No estorba: lo que diga (o por qué no ha podido
    /// preguntar) va a la barra de estado. Sin conexión con la web configurada no pregunta.
    /// </summary>
    internal async Task ConsultarTasasWebAsync(bool forzar)
    {
        if (_modulo.WebHuespedes is not { PuedeConsultar: true } web || _consultandoWeb) return;
        if (!forzar && (DateTime.Now - _ultimaConsultaWeb).TotalSeconds < SegundosEntreConsultas) return;
        _consultandoWeb = true;
        _ultimaConsultaWeb = DateTime.Now;
        try
        {
            using var tiempo = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var r = await web.ConsultarPagadasAsync(_s.Trabajo.IdSociedad, tiempo.Token);
            if (!r.EsCorrecto)
            {
                _modulo.Avisar("No he podido preguntar a la web de huéspedes qué tasas están pagadas: " + Errores(r));
                return;
            }
            if (r.Valor.Apuntados > 0 || r.Valor.Avisos.Count > 0)
            {
                if (r.Valor.Texto is { } texto) _modulo.Avisar(texto);
                if (r.Valor.Apuntados > 0) await CargarAsync();
            }
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or OperationCanceledException)
        {
            _modulo.Avisar("No he podido preguntar a la web de huéspedes qué tasas están pagadas: " + (ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : ex is OperationCanceledException ? "no ha respondido a tiempo. Pulsa «Actualizar» para volver a intentarlo." : ex.Message));
        }
        finally
        {
            _consultandoWeb = false;
        }
    }

    /// <summary>«Actualizar» (F5): pregunta a la web qué tasas se han pagado y vuelve a leer las ventas.</summary>
    private async Task ActualizarAsync()
    {
        await ConsultarTasasWebAsync(forzar: true);
        await CargarAsync();
    }

    /// <summary>
    /// Lo que pagará el huésped por la tasa (null si el piso no tiene tarifa o faltan las personas) y si el piso tiene tarifa: el cálculo del informe del
    /// impuesto turístico (cuota más recargo) con el IVA de la conexión de la web de huéspedes, el mismo que cobra la web. Lo usan el calendario y el planning.
    /// </summary>
    internal (decimal? Importe, bool ConTarifa) TasaDe(VentaPorFacturar v, string nombreOrigen)
    {
        if (_parametrosImpuesto is not { } p || v.IdActivo is not int a || !_pisos.TryGetValue(a, out var piso) || !p.TieneTarifas(piso.Municipio)) return (null, false);
        var l = ServicioImpuestoTuristico.Linea(v, piso.Nombre, piso.Municipio!, nombreOrigen, p);
        var conTarifa = l.TarifaTotal > 0m || l.Exenta;
        return (conTarifa && l.Personas is not null ? l.Exenta ? 0m : CalendarioReservas.ConIva(l.Total, _tipoIvaTasa) : null, conTarifa);
    }

    /// <summary>Tras un cambio hecho desde el planning: si la ficha enseña esa venta sin cambios a medias, la vuelve a cargar con lo guardado.</summary>
    internal void RefrescarFicha(int id)
    {
        if (_activa?.Id == id && !FichaCambiada) CargarFicha(_activa.Datos);
    }

    // ---------- lo que usa el planning ----------

    internal ServicioVentas ServicioVentas => _ventas;
    internal ModuloFacturacion Modulo => _modulo;
    internal string IdSociedad => _s.Trabajo.IdSociedad;
    internal bool PuedeEditarVentas => _puedeEditar;
    internal bool PuedeEnviarEnlaces => _modulo.WebHuespedes is { PuedeEnviar: true };
    internal bool HayImpresionPlanilla => _modulo.HtmlAPdfApaisado is not null;
    internal void AvisarEstado(string texto) => _modulo.Avisar(texto);

    internal void MostrarErroresPlanning(IEnumerable<ProConta.Nucleo.Resultados.Error> errores) =>
        _modulo.Dialogos.MostrarErrores("No se ha guardado el cambio", [.. errores], "La celda vuelve a lo que había guardado.",
            new OpcionMensaje("Entendido", "No se ha cambiado nada", Principal: true, Cancelar: true));

    /// <summary>Convierte la planilla en PDF apaisado, la deja en la carpeta temporal y la abre con el visor de PDF del equipo para imprimirla.</summary>
    internal async Task ImprimirPlanillaAsync(string html)
    {
        if (_modulo.HtmlAPdfApaisado is not { } convertir) return;
        try
        {
            var pdf = await Task.Run(() => convertir(html));
            var ruta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Planilla de reservas {DateTime.Now:yyyy-MM-dd HHmmss}.pdf");
            await System.IO.File.WriteAllBytesAsync(ruta, pdf);
            _modulo.Dialogos.AbrirArchivo(ruta);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _modulo.Dialogos.MostrarErrores("No he podido imprimir la planilla", [ErrorDeExcepcion.Explicar(ex, "Ventas.PlanillaNoImpresa",
                "No he podido preparar el PDF de la planilla.", "No se ha podido convertir la planilla en PDF o guardarlo en la carpeta temporal de Windows.",
                "Vuelve a pulsar «Imprimir planilla…». Si sigue, cierra los PDF de planillas anteriores y copia el aviso para quien te da soporte.")],
                null, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        }
    }

    /// <summary>Se lanza al acabar cada lectura de las ventas, para que el calendario se vuelva a dibujar.</summary>
    internal event Action? Cargado;

    /// <summary>Todas las ventas leídas, sin los filtros del listado (el calendario tiene los suyos y cruza de ejercicio).</summary>
    internal IReadOnlyList<FilaVentaVM> Todas => _todas;
    internal IReadOnlyList<ActivoVenta> ActivosVenta => _activos;
    internal IReadOnlyList<OrigenVenta> Origenes => _origenes;
    internal IReadOnlyList<AlojamientoAvaibook> Alojamientos => _alojamientos;
    internal ParametrosImpuestoTuristico? ParametrosImpuesto => _parametrosImpuesto;
    internal IReadOnlyDictionary<int, (string Nombre, string? Municipio)> Pisos => _pisos;
    internal int TipoIvaTasa => _tipoIvaTasa;

    /// <summary>La reserva elegida en el calendario o el planning pasa a ser la selección sobre la que actúan las acciones del menú contextual.</summary>
    internal void SeleccionarDesdeCalendario(FilaVentaVM? fila) => CambiarSeleccion(fila is null ? [] : [fila]);

    /// <summary>«Abrir» del calendario: vuelve al listado con la venta como activa, quitando los filtros que la escondan, para ver y editar su ficha.</summary>
    internal void MostrarEnListado(int id)
    {
        var fila = _todas.FirstOrDefault(f => f.Id == id);
        if (fila is null) return;
        if (!Cumple(fila))
        {
            _texto = "";
            _filtroEstado = OpcionesEstado[0];
            _filtroOrigen = OpcionesOrigen.FirstOrDefault() ?? _filtroOrigen;
            _filtroActivo = OpcionesActivo.FirstOrDefault() ?? _filtroActivo;
            _filtroEjercicio = OpcionesEjercicio.FirstOrDefault(o => o.Id is int x && x == fila.Fecha.Year) ?? OpcionesEjercicio[0];
            Avisar(nameof(Texto), nameof(FiltroEstado), nameof(FiltroOrigen), nameof(FiltroActivo), nameof(FiltroEjercicio));
            Filtrar();
        }
        Pestana = 0;
        Activa = fila;
    }

    // ---------- pestaña ----------

    public string Titulo => "Avaibook";
    public string Ayuda => $"Avaibook: reservas y ventas por facturar de {_s.RazonSocial}";
    public string Icono => "doc";
    public bool TieneCambios => FichaCambiada;
    public bool GuardadoFallido { get; private set; }
    public object Vista => _vista ??= new Vistas.VistaListadoVentas { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => FichaCambiada ? [$"{FichaTitulo}: cambios sin guardar"] : [];
    public Task<bool> GuardarAsync() => GuardarFichaAsync();
    public void Descartar() => CancelarFicha();
    public void AlCerrar()
    {
        Mensajes.AlOcultar();
        _modulo.VentasCerrado();
    }

    // ---------- estado ----------

    public EstadoVista Estado { get => _estado; private set => Fijar(ref _estado, value); }
    public string TituloEstado => Estado switch
    {
        EstadoVista.Vacio => _todas.Count == 0 ? "Aún no hay ventas por facturar en esta sociedad" : HayFiltros ? "Ninguna venta cumple los filtros" : $"No hay ventas pendientes de facturar en {_s.Trabajo.Ejercicio}",
        EstadoVista.Error => "No he podido leer las ventas por facturar",
        EstadoVista.Cargando => "Leyendo ventas por facturar…",
        _ => ""
    };
    public string MensajeEstado { get => _mensajeEstado; private set => Fijar(ref _mensajeEstado, value); }
    public string? AccionEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => _modulo.Avaibook is not null ? "Importar de Avaibook…" : "Nueva venta",
        EstadoVista.Vacio when !HayFiltros => "Ver todas",
        EstadoVista.Vacio => "Quitar filtros",
        EstadoVista.Error => "Reintentar",
        _ => null
    };
    public ICommand? ComandoEstado => Estado switch
    {
        EstadoVista.Vacio when _todas.Count == 0 => _modulo.Avaibook is not null ? ImportarCommand : NuevaCommand,
        EstadoVista.Vacio when !HayFiltros => VerTodasCommand,
        EstadoVista.Vacio => LimpiarFiltrosCommand,
        EstadoVista.Error => RefrescarCommand,
        _ => null
    };

    // ---------- filtros ----------

    public IReadOnlyList<OpcionFiltro> OpcionesEstado { get; }
    public ObservableCollection<OpcionVenta> OpcionesOrigen { get; } = [];
    public ObservableCollection<OpcionVenta> OpcionesActivo { get; } = [];
    public ObservableCollection<OpcionVenta> OpcionesEjercicio { get; } = [];
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }
    public OpcionFiltro FiltroEstado { get => _filtroEstado; set { if (value is not null && Fijar(ref _filtroEstado, value)) Filtrar(); } }
    public OpcionVenta FiltroOrigen { get => _filtroOrigen; set { if (value is not null && Fijar(ref _filtroOrigen, value)) Filtrar(); } }
    public OpcionVenta FiltroActivo { get => _filtroActivo; set { if (value is not null && Fijar(ref _filtroActivo, value)) Filtrar(); } }

    /// <summary>Ejercicio de la fecha de entrada (year(fecha de entrada) = ejercicio); null, todos.</summary>
    public OpcionVenta FiltroEjercicio { get => _filtroEjercicio; set { if (value is not null && Fijar(ref _filtroEjercicio, value)) Filtrar(); } }

    private bool EjercicioPorDefecto => _filtroEjercicio.Id is int e && e == _s.Trabajo.Ejercicio;

    public bool HayFiltros => _texto.Length > 0 || _filtroEstado != OpcionesEstado[1] || _filtroOrigen.Id is not null || _filtroActivo.Id is not null || !EjercicioPorDefecto;

    private void LimpiarFiltros()
    {
        _texto = "";
        _filtroEstado = OpcionesEstado[1];
        _filtroOrigen = OpcionesOrigen.FirstOrDefault() ?? _filtroOrigen;
        _filtroActivo = OpcionesActivo.FirstOrDefault() ?? _filtroActivo;
        _filtroEjercicio = OpcionesEjercicio.FirstOrDefault(o => o.Id is int e && e == _s.Trabajo.Ejercicio) ?? _filtroEjercicio;
        Avisar(nameof(Texto), nameof(FiltroEstado), nameof(FiltroOrigen), nameof(FiltroActivo), nameof(FiltroEjercicio));
        Filtrar();
    }

    /// <summary>
    /// Filtros de lo que cuenta el aviso de Inicio «Facturar las ventas pendientes antes del…» (pantalla-de-inicio 2026-12-13):
    /// ventas pendientes de todos los ejercicios, sin texto, origen ni activo. Si aún no hay ventas cargadas, la carga los respeta.
    /// </summary>
    internal void MostrarPendientesDeTodosLosEjercicios()
    {
        _texto = "";
        _filtroEstado = OpcionesEstado[1];
        _filtroOrigen = OpcionesOrigen.FirstOrDefault() ?? _filtroOrigen;
        _filtroActivo = OpcionesActivo.FirstOrDefault() ?? _filtroActivo;
        _filtroEjercicio = OpcionesEjercicio[0];
        Avisar(nameof(Texto), nameof(FiltroEstado), nameof(FiltroOrigen), nameof(FiltroActivo), nameof(FiltroEjercicio));
        if (_todas.Count > 0) Filtrar();
    }

    /// <summary>
    /// Ventas sin número de personas de todos los ejercicios (el aviso del informe del impuesto turístico y el de salud de Inicio), para
    /// completarlas a mano o con «Importar ficheros de Avaibook…».
    /// </summary>
    internal void MostrarSinPersonas()
    {
        _texto = "";
        _filtroEstado = OpcionesEstado.First(o => o.Valor == SinPersonas);
        _filtroOrigen = OpcionesOrigen.FirstOrDefault() ?? _filtroOrigen;
        _filtroActivo = OpcionesActivo.FirstOrDefault() ?? _filtroActivo;
        _filtroEjercicio = OpcionesEjercicio[0];
        Avisar(nameof(Texto), nameof(FiltroEstado), nameof(FiltroOrigen), nameof(FiltroActivo), nameof(FiltroEjercicio));
        if (_todas.Count > 0) Filtrar();
    }

    private bool Cumple(FilaVentaVM f) =>
        f.Contiene(_texto)
        && (_filtroEstado.Valor switch
        {
            null => true,
            "Incidencia" => f.TieneIncidencia,
            SinPersonas => f.SinPersonas,
            // Pendientes con entrada anterior al mes en curso: lo que «Facturar todo» puede facturar sin tocar el mes abierto.
            MesesCerrados => f.Datos.Estado == EstadoVenta.Pendiente && f.Fecha < new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1),
            var e => f.Datos.Estado.ToString() == e
        })
        && (_filtroOrigen.Id is not int o || f.Datos.IdOrigenVenta == o)
        && (_filtroActivo.Id is not int p || f.Datos.IdActivo == p)
        && (_filtroEjercicio.Id is not int e2 || f.Fecha.Year == e2);

    private void Filtrar()
    {
        var id = _activa?.Id;
        Filas.Clear();
        foreach (var f in _todas.Where(Cumple)) Filas.Add(f);
        if (!FichaCambiada) Activa = Filas.FirstOrDefault(f => f.Id == id) ?? Filas.FirstOrDefault();
        Estado = Filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
        MensajeEstado = _todas.Count == 0
            ? "Importa las reservas de Avaibook o da de alta una venta con «Nueva venta»."
            : HayFiltros ? "Cambia o quita los filtros para ver más ventas." : "Las demás ya están facturadas, en borrador o anuladas.";
        Avisar(nameof(HayFiltros), nameof(Pie), nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado), nameof(TextoFacturarTodo), nameof(AyudaCrearCodigoAcceso), nameof(AyudaEnviarCodigoAcceso));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- filas, activa y selección ----------

    public ObservableCollection<FilaVentaVM> Filas { get; } = [];

    public FilaVentaVM? Activa
    {
        get => _activa;
        set
        {
            if (ReferenceEquals(_activa, value)) return;
            if (FichaCambiada && !ConfirmarDescartar()) { Avisar(); return; }
            _activa = value;
            Avisar();
            Avisar(nameof(AyudaEnviarEnlaceCobro), nameof(AyudaEnviarEnlacePersonas), nameof(AyudaCrearCodigoAcceso), nameof(AyudaEnviarCodigoAcceso));
            CargarFicha(value?.Datos);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public void CambiarSeleccion(IReadOnlyList<FilaVentaVM> seleccion)
    {
        _seleccion = seleccion;
        Avisar(nameof(Pie), nameof(TextoAnular), nameof(TextoReactivar), nameof(TextoEliminar), nameof(TextoFacturarSeleccionadas), nameof(AyudaEnviarEnlaceCobro), nameof(AyudaEnviarEnlacePersonas),
            nameof(TextoTasaMetalico), nameof(AyudaTasaMetalico), nameof(AyudaCrearCodigoAcceso), nameof(AyudaEnviarCodigoAcceso));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- código de acceso con Nuki (integraciones/nuki) ----------

    /// <summary>Si se ofrecen las acciones del código de acceso (la aplicación da el servicio de Nuki).</summary>
    public bool HayNuki => _modulo.Nuki is not null;

    /// <summary>Por qué «Crear el código de acceso» sale en gris (qué pasa y qué hacer); null si se puede.</summary>
    private string? MotivoNoCrearCodigo => Ambito switch
    {
        _ when _modulo.Nuki is null => "Este equipo no puede hablar con Nuki.",
        _ when !_puedeEditar => "No tienes permiso para editar ventas, que es el que pide crear el código.",
        [] => "Selecciona una reserva.",
        [var f] => ServicioNuki.MotivoNoCrear(f.Datos, DateTime.Today, _estadoNuki.Conexion, _estadoNuki.Cerraduras) is { } e
            ? string.Join(" ", new[] { e.Mensaje, e.AccionCorrectora }.Where(t => !string.IsNullOrWhiteSpace(t))) : null,
        _ => "El código se crea de una en una: selecciona solo una reserva.",
    };

    /// <summary>Tooltip de «Crear el código de acceso»: qué hace o, si sale en gris, por qué y qué hacer.</summary>
    public string AyudaCrearCodigoAcceso => _creandoCodigo ? "Creando el código en Nuki…"
        : MotivoNoCrearCodigo ?? $"Crea en la cerradura del piso un código de 6 cifras que vale de las {ServicioNuki.Hora(_estadoNuki.Conexion?.HoraDesde ?? ServicioNuki.HoraDesdePorDefecto)} " +
          $"del día de llegada a las {ServicioNuki.Hora(_estadoNuki.Conexion?.HoraHasta ?? ServicioNuki.HoraHastaPorDefecto)} del de salida, y lo apunta en la reserva. Tarda unos segundos.";

    /// <summary>Tooltip de «Enviar el código de acceso al huésped…».</summary>
    public string AyudaEnviarCodigoAcceso => Ambito switch
    {
        _ when !_puedeEditar => "No tienes permiso para editar ventas, que es el que pide el envío.",
        _ when _modulo.Nuki is not { PuedeEnviar: true } => "Este equipo no puede enviar mensajes por Avaibook. Copia el código y pégalo en el chat de la reserva.",
        [] => "Selecciona una reserva.",
        [{ Datos.Anulada: true }] => "La venta está anulada: no hay código que enviar.",
        [{ Datos.CodigoAcceso: null or "" }] => "Esta reserva aún no tiene código: créalo con «Crear el código de acceso» o escríbelo en la columna «Código» del planning.",
        [{ Datos.IdApiAvaibook: null }] => "Esta reserva no viene del API de Avaibook, que pide el envío: pulsa «Importar de Avaibook…» y vuelve a intentarlo, " +
            "o copia el código y pégalo en el chat de la reserva.",
        [_] => "Enseña el mensaje con el código de acceso y, si lo confirmas, lo deja en el chat de la reserva por Avaibook y lo marca como enviado.",
        _ => "Se envía de una en una: selecciona solo una reserva.",
    };

    public ICommand CrearCodigoAccesoCommand { get; }
    public ICommand EnviarCodigoAccesoCommand { get; }

    /// <summary>
    /// «Crear el código de acceso»: lo crea en Nuki válido solo durante la estancia y lo apunta en la reserva. Si Nuki falla, dice por qué y que el código se
    /// puede seguir escribiendo a mano en la columna «Código» del planning.
    /// </summary>
    private async Task CrearCodigoAccesoAsync()
    {
        if (_modulo.Nuki is not { } nuki || Ambito is not [var f]) return;
        _creandoCodigo = true;
        Avisar(nameof(AyudaCrearCodigoAcceso));
        CommandManager.InvalidateRequerySuggested();
        _modulo.Avisar($"Creando en Nuki el código de acceso de {f.Datos.Rotulo}… (tarda unos segundos)");
        try
        {
            var r = await nuki.CrearCodigoAsync(f.Id);
            if (!r.EsCorrecto)
            {
                _modulo.Avisar($"No se ha creado el código de acceso de {f.Datos.Rotulo}.");
                _modulo.Dialogos.MostrarErrores("No se ha creado el código de acceso", r.Errores,
                    "Mientras, puedes crear el código en la aplicación de Nuki y escribirlo a mano en la columna «Código» del planning.",
                    new OpcionMensaje("Entendido", "No se ha creado ningún código", Principal: true, Cancelar: true));
                return;
            }
            var c = r.Valor;
            await CargarAsync(f.Id);
            _modulo.Avisar($"Código {c.Codigo} creado en la cerradura «{c.Cerradura}» para {c.Rotulo}: vale del {c.Desde:dd/MM HH:mm} al {c.Hasta:dd/MM HH:mm}." +
                           (c.Aviso is { } a ? " " + a : ""));
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or OperationCanceledException)
        {
            _modulo.Dialogos.MostrarErrores("No se ha creado el código de acceso", [ErrorDeExcepcion.Explicar(ex, "Nuki.CreacionFallida",
                $"No he podido terminar de crear el código de acceso de {f.Datos.Rotulo}.", "No he podido leer o guardar en la base de datos, o Nuki no ha contestado a tiempo.",
                "Mira en la aplicación de Nuki si el código se ha creado antes de volver a intentarlo; si está, escríbelo a mano en la columna «Código» del planning.")], null,
                new OpcionMensaje("Entendido", "Lo revisaré en Nuki", Principal: true, Cancelar: true));
        }
        finally
        {
            _creandoCodigo = false;
            Avisar(nameof(AyudaCrearCodigoAcceso));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>
    /// «Enviar el código de acceso al huésped…»: enseña el mensaje y, si se confirma, lo deja en la conversación de la reserva por el API de Avaibook y marca
    /// el código como enviado. Sale fuera del programa y no se puede deshacer, así que siempre pregunta; si ya se envió, lo dice antes.
    /// </summary>
    private async Task EnviarCodigoAccesoAsync()
    {
        if (_modulo.Nuki is not { } nuki || Ambito is not [var f]) return;
        try
        {
            var previo = await nuki.MensajeAsync(f.Id);
            if (!previo.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores("No se puede preparar el mensaje con el código", previo.Errores, null,
                    new OpcionMensaje("Entendido", "No se ha enviado nada", Principal: true, Cancelar: true));
                return;
            }
            var m = previo.Valor;
            var antes = m.EnviadoAntes is DateTime d ? $"Ya se le envió el {Formatos.Fecha(d)} a las {d:HH:mm}. " : "";
            if (_modulo.Dialogos.Preguntar($"Enviar el código de acceso a {m.Titular?.Trim() ?? m.Rotulo}",
                    antes + $"Este mensaje irá {Destinos(f)} y no se puede deshacer:", [m.Mensaje],
                    new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true), new OpcionMensaje("Enviar", "Lo deja en el chat de la reserva", Principal: true)) != 1) return;
            var r = await nuki.EnviarAsync(f.Id, operador: _s.Actor.Nombre);
            if (!r.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores("No se ha enviado el código de acceso", r.Errores, null,
                    new OpcionMensaje("Entendido", "El huésped no ha recibido nada", Principal: true, Cancelar: true));
                return;
            }
            await CargarAsync(f.Id);
            _modulo.Avisar($"Código de acceso de {f.Datos.Rotulo}, marcado como enviado. {r.Valor.Canales ?? "Enviado por Avaibook."}");
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or OperationCanceledException)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido enviar el código de acceso", [ErrorDeExcepcion.Explicar(ex, "Nuki.EnvioFallido",
                $"No he podido terminar el envío del código de acceso de {f.Datos.Rotulo}.", "No he podido leer o guardar en la base de datos (conexión perdida o base de datos ocupada).",
                "Mira el chat de la reserva en Avaibook antes de volver a enviarlo, por si ya ha llegado.")], null,
                new OpcionMensaje("Entendido", "Lo revisaré en Avaibook", Principal: true, Cancelar: true));
        }
    }

    /// <summary>
    /// Tooltip de «Enviar enlace de cobro al huésped…» (enlace-para-el-huesped, entrega 3): qué hace o, si sale en gris, por qué y qué hacer.
    /// </summary>
    public string AyudaEnviarEnlaceCobro => Ambito switch
    {
        _ when !_puedeEditar => "No tienes permiso para editar ventas, que es el que pide el envío.",
        _ when _modulo.WebHuespedes is not { PuedeEnviar: true } => "Este equipo no puede enviar mensajes por Avaibook. Usa «Copiar enlace de cobro» y pégalo en el chat de la reserva.",
        [] => "Selecciona una reserva.",
        [{ Datos.Anulada: true }] => "La venta está anulada: no hay tasa que cobrar.",
        [{ Datos.IdApiAvaibook: null }] => "Esta reserva no tiene el id de su reserva en el API de Avaibook, que pide el envío: pulsa «Importar de Avaibook…» y vuelve a intentarlo. " +
            "Si no viene del API (alta manual), usa «Copiar enlace de cobro» y pégalo en el chat de la reserva.",
        [_] => "Enseña el mensaje con el enlace de cobro de la tasa turística y, si lo confirmas, lo deja en el chat de la reserva por Avaibook.",
        _ => "Se envía de una en una: selecciona solo una reserva.",
    };

    /// <summary>Tooltip de «Enviar enlace para confirmar las personas…» (confirmar-personas): qué hace o, si sale en gris, por qué y qué hacer.</summary>
    public string AyudaEnviarEnlacePersonas => Ambito switch
    {
        _ when !_puedeEditar => "No tienes permiso para editar ventas, que es el que pide el envío.",
        _ when _modulo.WebHuespedes is not { PuedeEnviar: true } => "Este equipo no puede enviar mensajes por Avaibook. Usa «Copiar enlace para confirmar las personas» y pégalo en el chat de la reserva.",
        [] => "Selecciona una reserva.",
        [{ Datos.Anulada: true }] => "La venta está anulada.",
        [{ Datos.IdApiAvaibook: null }] => "Esta reserva no tiene el id de su reserva en el API de Avaibook, que pide el envío: pulsa «Importar de Avaibook…» y vuelve a intentarlo. " +
            "Si no viene del API (alta manual), usa «Copiar enlace para confirmar las personas» y pégalo en el chat de la reserva.",
        [_] => "Enseña el mensaje con el enlace para que el huésped confirme adultos, niños, bebés y mascotas y, si lo confirmas, lo deja en el chat de la reserva por Avaibook.",
        _ => "Se envía de una en una: selecciona solo una reserva.",
    };

    private IReadOnlyList<FilaVentaVM> Ambito => _seleccion.Count > 0 || EnVistaReservas ? _seleccion : _activa is null ? [] : [_activa];
    private List<FilaVentaVM> AAnular => Ambito.Where(f => f.Datos.Estado == EstadoVenta.Pendiente).ToList();
    private List<FilaVentaVM> AReactivar => Ambito.Where(f => f.Datos.Estado == EstadoVenta.Anulada).ToList();
    private List<FilaVentaVM> AEliminar => Ambito.Where(f => f.Datos.Fuente == FuenteVenta.Manual && f.Datos.Estado is EstadoVenta.Pendiente or EstadoVenta.Anulada).ToList();
    private List<FilaVentaVM> AFacturar => Ambito.Where(f => f.Datos.Estado == EstadoVenta.Pendiente).ToList();

    private static string ConCuenta(string texto, int n) => n > 1 ? $"{texto} ({n})" : texto;
    public string TextoAnular => ConCuenta("Anular", AAnular.Count);

    /// <summary>«Marcar la tasa como cobrada en metálico…» o, si ya lo está, «Quitar el cobro en metálico» (planilla-de-reservas/planning).</summary>
    public string TextoTasaMetalico => Ambito is [{ Datos.TasaEnMetalico: true }] ? "Quitar el cobro en metálico" : "Marcar la tasa como cobrada en metálico…";

    public string AyudaTasaMetalico => Ambito switch
    {
        [] => "Selecciona una reserva.",
        [{ Datos.Anulada: true }] => "La venta está anulada: no hay tasa que cobrar.",
        [{ Datos.EstanciaExenta: true }] => "Estancia exenta: no hay tasa que cobrar.",
        [{ Datos.TasaPagadaEnWeb: true }] => "Ya está pagada en la web de huéspedes.",
        [{ Datos.TasaEnMetalico: true }] => "Quita la marca de tasa cobrada en metálico (por ejemplo, si la pusiste por error).",
        [_] => "Apunta que el huésped ha pagado la tasa turística en metálico, sin factura ni asiento; cuenta en el informe del impuesto turístico.",
        _ => "Se marca de una en una: selecciona solo una reserva.",
    };
    public string TextoReactivar => ConCuenta("Reactivar", AReactivar.Count);
    public string TextoEliminar => ConCuenta("Eliminar", AEliminar.Count);
    public string TextoFacturarSeleccionadas => ConCuenta("Facturar las seleccionadas…", AFacturar.Count);

    /// <summary>«Facturar todo (27)»: las pendientes de la lista filtrada.</summary>
    public string TextoFacturarTodo => Filas.Count(f => f.Datos.Estado == EstadoVenta.Pendiente) is var n and > 0 ? $"Facturar todo ({n})" : "Facturar todo";

    public string Pie
    {
        get
        {
            var texto = Filas.Count == _todas.Count ? Formatos.Plural(Filas.Count, "venta", "ventas") : $"{Formatos.Plural(Filas.Count, "venta", "ventas")} de {Formatos.Recuento(_todas.Count)}";
            texto += $" · {Formatos.Importe(Filas.Sum(f => f.Importe))}";
            if (_seleccion.Count > 1) texto += $" · {_seleccion.Count} seleccionadas · {Formatos.Importe(_seleccion.Sum(f => f.Importe))}";
            var pendientes = _todas.Where(f => f.Datos.Estado == EstadoVenta.Pendiente).ToList();
            return pendientes.Count > 0 ? $"{texto} · {Formatos.Plural(pendientes.Count, "pendiente", "pendientes")} de facturar ({Formatos.Importe(pendientes.Sum(f => f.Importe))})" : texto;
        }
    }

    // ---------- ficha ----------

    private VentaPorFacturar? _ficha;
    private bool _fichaCambiada;
    private OpcionVenta? _fOrigen, _fActivo, _fConcepto, _fIva;
    private int? _fIdCliente;
    private string _fCliente = "", _fFecha = "", _fSalida = "", _fCantidad = "", _fImporte = "", _fComision = "", _fReferencia = "", _fTitular = "", _fDescripcion = "", _fNotas = "";
    private string? _fError;
    private bool _cargandoFicha;
    private bool _principalCambiado, _ocupacionCambiada;
    private string _fPersonas = "", _fMenores = "", _fMotivoExencion = "";
    private bool _fExenta;
    private ParametrosImpuestoTuristico? _parametrosImpuesto;
    private IReadOnlyDictionary<int, (string Nombre, string? Municipio)> _pisos = new Dictionary<int, (string Nombre, string? Municipio)>();

    public ObservableCollection<OpcionVenta> FichaOrigenes { get; } = [];
    public ObservableCollection<OpcionVenta> FichaActivos { get; } = [];
    public ObservableCollection<OpcionVenta> FichaConceptos { get; } = [];
    /// <summary>IVA propio de la venta: null es «el de la regla»; «E1»…«E6», exenta; «S:10», sujeta al 10 %.</summary>
    public ObservableCollection<OpcionVenta> FichaIvas { get; } = [];

    private static string? ClaveIva(VentaPorFacturar v) =>
        !string.IsNullOrWhiteSpace(v.CausaExencion) ? v.CausaExencion.Trim() : v.TipoIva is decimal t ? "S:" + t.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) : null;

    public bool HayFicha => _ficha is not null;
    public bool FichaEditable => _ficha is not null && (_ficha.EsNueva || _ficha.EsEditable) && _puedeEditar;
    public bool FichaSoloLectura => !FichaEditable;

    /// <summary>Personas, menores y exención se editan en cualquier estado (no cambian lo facturado), con permiso para editar ventas.</summary>
    public bool FichaOcupacionEditable => _ficha is not null && _puedeEditar;

    /// <summary>Se ve el pie con Guardar y Cancelar.</summary>
    public bool FichaGuardable => FichaEditable || FichaOcupacionEditable;
    public bool FichaCambiada { get => _fichaCambiada; private set { if (Fijar(ref _fichaCambiada, value)) { Avisar(nameof(TieneCambios)); CommandManager.InvalidateRequerySuggested(); } } }
    public string FichaTitulo => _ficha is null ? "" : _ficha.EsNueva ? "Venta nueva" : _ficha.Rotulo;
    public string FichaEstado => _ficha is null ? "" : _ficha.EsNueva ? "Nueva" : VentaPorFacturar.TextoEstado(_ficha.Estado);
    public string? FichaAviso => _ficha is null ? null
        : !string.IsNullOrWhiteSpace(_ficha.Incidencia) ? _ficha.Incidencia
        : _ficha.Estado == EstadoVenta.EnBorrador ? $"Está en el borrador {_ficha.RotuloFactura}. Para cambiarla, borra el borrador (la venta vuelve a pendiente) o corrige la línea en el borrador."
        : _ficha.Estado == EstadoVenta.Facturada ? (_ficha.FacturadaFuera ? "Facturada en el ERP: no se vuelve a facturar." : $"Facturada en {_ficha.RotuloFactura}. Para corregirla, rectifica la factura.")
        : _ficha.Estado == EstadoVenta.Anulada ? $"Anulada: {_ficha.MotivoAnulacion}. «Reactivar» la devuelve a pendiente."
        : _ficha.Fuente == FuenteVenta.Avaibook && !_ficha.EsNueva ? "Viene de Avaibook: si cambias algo aquí, la próxima importación lo vuelve a poner como en Avaibook mientras siga pendiente."
        : null;
    public string? FichaError { get => _fError; private set => Fijar(ref _fError, value); }
    public string FichaFuente => _ficha is null ? "" : _ficha.Fuente switch
    {
        FuenteVenta.Avaibook => $"Avaibook ({_ficha.IdExterno})",
        FuenteVenta.Erp => $"ERP (reserva {_ficha.IdExterno})",
        _ => _ficha.EsNueva ? "Alta manual" : $"Alta manual de {_ficha.OperadorAlta} el {Formatos.Fecha(_ficha.FechaAlta)}"
    };

    public OpcionVenta? FichaOrigen { get => _fOrigen; set { if (Fijar(ref _fOrigen, value)) { Avisar(nameof(FichaClienteOrigen), nameof(FichaRegla)); Cambio(); } } }
    public string FichaCliente { get => _fCliente; private set => Fijar(ref _fCliente, value); }
    private ReglaVenta? ReglaFicha => _fOrigen?.Id is int o ? ReglaVenta.Para(_reglas, o, _fActivo?.Id as int?) : null;
    public string FichaClienteOrigen => _fOrigen?.Id is not int ? ""
        : ReglaFicha is { FacturaAlHuesped: true, IdCliente: int h } ? $"Sin cliente propio se factura a nombre del huésped, que se da de alta como cliente al facturar con la cuenta 430 de {_clientes.GetValueOrDefault(h, $"cliente {h}")} (su regla de venta factura a cada huésped)."
        : ReglaFicha?.IdCliente is int c ? $"Sin cliente propio se factura a {_clientes.GetValueOrDefault(c, $"cliente {c}")}, el de su regla de venta."
        : "Su regla de venta no tiene cliente: elige uno aquí o ponlo en Parámetros y tablas › Reglas de venta.";

    /// <summary>Lo que la regla de venta del origen y activo de la ficha pondrá al facturar.</summary>
    public string FichaRegla
    {
        get
        {
            if (_fOrigen?.Id is not int) return "";
            if (ReglaFicha is not { } r) return "No hay regla de venta para este origen y activo: créala en Parámetros y tablas › Reglas de venta, o elige aquí concepto, IVA y cliente.";
            var concepto = r.IdConcepto is int c ? _nombresConcepto.GetValueOrDefault(c, $"concepto {c}") : "sin concepto";
            var iva = r.CausaExencion is not null ? $"exenta {r.CausaExencion}" : r.TipoIva is decimal t ? $"IVA {VistaModelos.Texto.Porcentaje(t)} %" : "IVA del concepto";
            return $"Regla de venta{(r.IdActivo is null ? " (general del origen)" : "")}: {concepto} · {iva}.";
        }
    }

    public OpcionVenta? FichaActivo { get => _fActivo; set { if (Fijar(ref _fActivo, value)) { Avisar(nameof(FichaClienteOrigen), nameof(FichaRegla)); Cambio(); } } }
    public OpcionVenta? FichaConcepto { get => _fConcepto; set { if (Fijar(ref _fConcepto, value)) Cambio(); } }
    public OpcionVenta? FichaIva { get => _fIva; set { if (Fijar(ref _fIva, value)) Cambio(); } }
    public string FichaFecha { get => _fFecha; set { if (Fijar(ref _fFecha, value ?? "")) Cambio(); } }
    public string FichaSalida { get => _fSalida; set { if (Fijar(ref _fSalida, value ?? "")) Cambio(); } }
    public string FichaCantidad { get => _fCantidad; set { if (Fijar(ref _fCantidad, value ?? "")) Cambio(); } }
    public string FichaImporte { get => _fImporte; set { if (Fijar(ref _fImporte, value ?? "")) Cambio(); } }
    public string FichaComision { get => _fComision; set { if (Fijar(ref _fComision, value ?? "")) Cambio(); } }
    public string FichaReferencia { get => _fReferencia; set { if (Fijar(ref _fReferencia, value ?? "")) Cambio(); } }
    public string FichaTitular { get => _fTitular; set { if (Fijar(ref _fTitular, value ?? "")) Cambio(); } }
    public string FichaDescripcion { get => _fDescripcion; set { if (Fijar(ref _fDescripcion, value ?? "")) Cambio(); } }
    public string FichaNotas { get => _fNotas; set { if (Fijar(ref _fNotas, value ?? "")) Cambio(); } }

    // WhatsApp del huésped (integraciones/whatsapp E5): se guarda aparte, en cualquier estado, y desde entonces la importación ya no lo toca.
    private string _fWhatsApp = "";
    private bool _whatsAppCambiado;
    public string FichaWhatsApp { get => _fWhatsApp; set { if (Fijar(ref _fWhatsApp, value ?? "")) CambioWhatsApp(); } }

    /// <summary>De dónde sale el WhatsApp de la reserva y para qué sirve.</summary>
    public string AyudaWhatsApp => _ficha is null ? "" : _ficha.MovilWhatsApp is null
        ? (_ficha.MovilWhatsAppManual ? "Sin WhatsApp: lo quitaste a mano y la importación de Avaibook ya no lo rellena." : "Sin WhatsApp: se rellena solo con el teléfono que da Avaibook, o escríbelo con su prefijo.")
        : (_ficha.MovilWhatsAppManual ? "Puesto a mano." : "Sale del teléfono que da Avaibook; si lo cambias, la importación ya no lo toca.") +
          " El enlace de la tasa y el código de acceso le llegan también por WhatsApp.";

    private void CambioWhatsApp()
    {
        if (_cargandoFicha) return;
        _whatsAppCambiado = true;
        FichaCambiada = true;
        FichaError = null;
    }

    public string FichaPersonas { get => _fPersonas; set { if (Fijar(ref _fPersonas, value ?? "")) CambioOcupacion(); } }
    public string FichaMenores { get => _fMenores; set { if (Fijar(ref _fMenores, value ?? "")) CambioOcupacion(); } }
    public bool FichaExenta { get => _fExenta; set { if (Fijar(ref _fExenta, value)) CambioOcupacion(); } }
    public string FichaMotivoExencion { get => _fMotivoExencion; set { if (Fijar(ref _fMotivoExencion, value ?? "")) CambioOcupacion(); } }

    /// <summary>De dónde salen las personas y los menores guardados («del API de Avaibook · menores por la edad de los viajeros»).</summary>
    public string FichaOrigenOcupacion
    {
        get
        {
            if (_ficha is null) return "";
            var partes = new List<string>();
            if (_ficha.OrigenPersonas is string op) partes.Add("Personas " + OrigenOcupacion.Texto(op));
            if (_ficha.OrigenMenores is string om) partes.Add("menores " + OrigenOcupacion.Texto(om));
            if (_ficha.IdAvaibook is string id) partes.Add($"reserva {id} en la web de Avaibook");
            if (_ficha.PersonasConfirmadas is DateTime conf)
                partes.Add($"confirmadas por el huésped el {Formatos.Fecha(conf)} a las {conf:HH:mm}" +
                    (_ficha.Bebes is int b and > 0 ? $", {Formatos.Plural(b, "bebé", "bebés")}{(_ficha.Cuna ? " con cuna" : " sin cuna")} (no cuentan en las personas)" : ", sin bebés") +
                    (_ficha.Mascotas is int m and > 0 ? $", {Formatos.Plural(m, "mascota", "mascotas")}" : ", sin mascotas"));
            else if (_ficha.EnlacePersonasEnviado is DateTime env) partes.Add($"enlace para confirmar las personas enviado el {Formatos.Fecha(env)}, sin respuesta");
            if (partes.Count == 0) return _ficha.Personas is null ? "Sin personas: no entra en el impuesto turístico hasta completarlas aquí o con «Importar ficheros de Avaibook…»." : "";
            var t = string.Join(" · ", partes);
            return char.ToUpper(t[0], Formatos.Cultura) + t[1..] + ".";
        }
    }

    /// <summary>
    /// El cálculo del impuesto turístico de la venta con lo escrito en la ficha: «Impuesto turístico: 4 personas sujetas × 5 noches × 3,50 € (1,75
    /// tarifa + 1,75 recargo de Castelldefels) = 70,00 € · semestre oct 2026 – mar 2027». Vacío si su piso no está en un municipio con tarifa.
    /// </summary>
    public string FichaCalculoImpuesto
    {
        get
        {
            if (_ficha is null || _parametrosImpuesto is not { } p || _fActivo?.Id is not int idActivo || !_pisos.TryGetValue(idActivo, out var piso) || !p.TieneTarifas(piso.Municipio)) return "";
            if (!VistaModelos.Texto.LeerFecha(_fFecha, out var entrada) || entrada is null) return "";
            VistaModelos.Texto.LeerFecha(_fSalida, out var salida);
            var v = _ficha.Clonar();
            v.FechaReferencia = entrada.Value;
            v.FechaFin = salida;
            v.Personas = int.TryParse(_fPersonas.Trim(), System.Globalization.NumberStyles.None, Formatos.Cultura, out var pe) ? pe : null;
            v.Menores = int.TryParse(_fMenores.Trim(), System.Globalization.NumberStyles.None, Formatos.Cultura, out var me) ? me : null;
            v.EstanciaExenta = _fExenta;
            v.MotivoExencion = _fMotivoExencion;
            var l = ServicioImpuestoTuristico.Linea(v, piso.Nombre, piso.Municipio!, "", p);
            var semestre = SemestreTuristico.De(l.Entrada).Texto.ToLower(Formatos.Cultura);
            if (l.Anulada) return $"Impuesto turístico: anulada, no cuenta · semestre {semestre}";
            if (l.Personas is null) return $"Impuesto turístico: sin personas, no entra en el cálculo · semestre {semestre}";
            if (l.Exenta) return $"Impuesto turístico: estancia exenta, 0,00 € · semestre {semestre}";
            if (l.TarifaTotal == 0m) return $"Impuesto turístico: no hay tarifa de {l.Municipio} el {Formatos.Fecha(l.Entrada)} · semestre {semestre}";
            var sujetas = l.Personas.Value - l.Menores;
            var tarifa = l.RecargoMunicipal == 0m ? $"{Formatos.Importe(l.TarifaGeneral)}"
                : $"{Formatos.Importe(l.TarifaTotal)} ({Formatos.Importe(l.TarifaGeneral)} tarifa + {Formatos.Importe(l.RecargoMunicipal)} recargo de {l.Municipio})";
            return $"Impuesto turístico: {Formatos.Plural(sujetas, "persona sujeta", "personas sujetas")} × {Formatos.Plural(l.NochesGravadas, "noche", "noches")} × {tarifa} = {Formatos.Importe(l.Total)} · semestre {semestre}";
        }
    }

    private void Cambio()
    {
        if (_cargandoFicha) return;
        _principalCambiado = true;
        FichaCambiada = true;
        FichaError = null;
        Avisar(nameof(FichaCalculoImpuesto));
    }

    private void CambioOcupacion()
    {
        if (_cargandoFicha) return;
        _ocupacionCambiada = true;
        FichaCambiada = true;
        FichaError = null;
        Avisar(nameof(FichaCalculoImpuesto));
    }

    private static OpcionVenta? Buscar(IEnumerable<OpcionVenta> opciones, object? id) => opciones.FirstOrDefault(o => Equals(o.Id, id)) ?? opciones.FirstOrDefault();

    private void CargarFicha(VentaPorFacturar? v)
    {
        _cargandoFicha = true;
        _ficha = v?.Clonar();
        if (v is not null)
        {
            _fOrigen = Buscar(FichaOrigenes, v.IdOrigenVenta == 0 ? null : v.IdOrigenVenta);
            _fActivo = Buscar(FichaActivos, v.IdActivo);
            _fConcepto = Buscar(FichaConceptos, v.IdConcepto);
            // Un IVA propio que no está entre los tipos habituales se añade para no perderlo.
            if (ClaveIva(v) is string clave && !FichaIvas.Any(o => Equals(o.Id, clave)))
                FichaIvas.Add(new OpcionVenta(clave, $"Sujeta al {VistaModelos.Texto.Porcentaje(v.TipoIva ?? 0m)} %"));
            _fIva = Buscar(FichaIvas, ClaveIva(v));
            _fIdCliente = v.IdCliente;
            _fCliente = v.IdCliente is int c ? _clientes.GetValueOrDefault(c, $"Cliente {c}") : "El de la regla";
            _fFecha = Formatos.Fecha(v.FechaReferencia);
            _fSalida = v.FechaFin is DateTime f ? Formatos.Fecha(f) : "";
            _fCantidad = VistaModelos.Texto.Cantidad(v.Cantidad);
            _fImporte = v.Importe == 0m && v.EsNueva ? "" : VistaModelos.Texto.Precio(v.Importe);
            _fComision = v.Comision is decimal com ? VistaModelos.Texto.Precio(com) : "";
            _fReferencia = v.Referencia ?? "";
            _fTitular = v.Titular ?? "";
            _fDescripcion = v.Descripcion ?? "";
            _fNotas = v.Notas ?? "";
            _fWhatsApp = v.MovilWhatsApp ?? "";
            _fPersonas = v.Personas?.ToString(Formatos.Cultura) ?? "";
            _fMenores = v.Menores?.ToString(Formatos.Cultura) ?? "";
            _fExenta = v.EstanciaExenta;
            _fMotivoExencion = v.MotivoExencion ?? "";
        }
        _fError = null;
        _cargandoFicha = false;
        _principalCambiado = v is not null && v.EsNueva;
        _ocupacionCambiada = false;
        _whatsAppCambiado = false;
        FichaCambiada = v is not null && v.EsNueva;
        Avisar(nameof(HayFicha), nameof(FichaEditable), nameof(FichaSoloLectura), nameof(FichaTitulo), nameof(FichaEstado), nameof(FichaAviso), nameof(FichaError), nameof(FichaFuente),
            nameof(FichaOrigen), nameof(FichaCliente), nameof(FichaClienteOrigen), nameof(FichaRegla), nameof(FichaActivo), nameof(FichaConcepto), nameof(FichaIva), nameof(FichaFecha), nameof(FichaSalida),
            nameof(FichaCantidad), nameof(FichaImporte), nameof(FichaComision), nameof(FichaReferencia), nameof(FichaTitular), nameof(FichaDescripcion), nameof(FichaNotas), nameof(FichaWhatsApp), nameof(AyudaWhatsApp),
            nameof(FichaOcupacionEditable), nameof(FichaGuardable), nameof(FichaPersonas), nameof(FichaMenores), nameof(FichaExenta), nameof(FichaMotivoExencion),
            nameof(FichaOrigenOcupacion), nameof(FichaCalculoImpuesto));
    }

    private bool ConfirmarDescartar() =>
        _modulo.Dialogos.Preguntar("Cambios sin guardar", $"{FichaTitulo} tiene cambios sin guardar.", null,
            new OpcionMensaje("Seguir editando", "Vuelve a la ficha", Cancelar: true), new OpcionMensaje("Descartar", "Pierde los cambios", Peligro: true)) == 1;

    private void Nueva()
    {
        if (FichaCambiada && !ConfirmarDescartar()) return;
        Pestana = 0;
        var origen = _filtroOrigen.Id is int o ? _origenes.FirstOrDefault(x => x.IdOrigenVenta == o) : _origenes.FirstOrDefault(x => x.Activo && x.EsDirecta) ?? _origenes.FirstOrDefault(x => x.Activo);
        _activa = null;
        Avisar(nameof(Activa));
        FichaCambiada = false;
        CargarFicha(_ventas.Nueva(_s.Trabajo.IdSociedad, origen));
        CommandManager.InvalidateRequerySuggested();
    }

    private void CancelarFicha()
    {
        if (_ficha is { EsNueva: true }) { FichaCambiada = false; CargarFicha(null); Activa = Filas.FirstOrDefault(); return; }
        FichaCambiada = false;
        CargarFicha(_activa?.Datos);
    }

    private async Task ElegirClienteAsync()
    {
        if (await _modulo.Dialogos.ElegirClienteAsync() is not { } c) return;
        _fIdCliente = c.IdCliente;
        FichaCliente = c.Nombre;
        Cambio();
    }

    /// <summary>Lee la ficha a la venta; si algún número o fecha no se entiende, lo dice y devuelve null.</summary>
    private VentaPorFacturar? LeerFicha()
    {
        if (_ficha is null) return null;
        var v = _ficha.Clonar();
        if (!VistaModelos.Texto.LeerFecha(_fFecha, out var fecha) || fecha is null) { FichaError = "Escribe la fecha de entrada como día/mes/año (por ejemplo 1/3/2027)."; return null; }
        if (!VistaModelos.Texto.LeerFecha(_fSalida, out var salida)) { FichaError = "Escribe la fecha de salida como día/mes/año, por ejemplo 1/3/2027, o déjala vacía."; return null; }
        if (!VistaModelos.Texto.LeerNumero(_fCantidad, out var cantidad)) { FichaError = "Escribe la cantidad (noches) como un número."; return null; }
        if (!VistaModelos.Texto.LeerNumero(_fImporte, out var importe)) { FichaError = "Escribe el importe que se factura (lo que paga el huésped)."; return null; }
        decimal? comision = null;
        if (!string.IsNullOrWhiteSpace(_fComision))
        {
            if (!VistaModelos.Texto.LeerNumero(_fComision, out var c)) { FichaError = "Escribe la comisión como un importe (o déjala vacía)."; return null; }
            comision = c;
        }
        v.IdOrigenVenta = _fOrigen?.Id as int? ?? 0;
        v.IdCliente = _fIdCliente;
        v.IdActivo = _fActivo?.Id as int?;
        v.IdConcepto = _fConcepto?.Id as int?;
        var iva = _fIva?.Id as string;
        v.CausaExencion = iva is not null && !iva.StartsWith("S:", StringComparison.Ordinal) ? iva : null;
        v.TipoIva = iva is not null && iva.StartsWith("S:", StringComparison.Ordinal) ? decimal.Parse(iva[2..], System.Globalization.CultureInfo.InvariantCulture) : null;
        v.FechaReferencia = fecha.Value;
        v.FechaFin = salida;
        v.Cantidad = cantidad;
        v.Importe = Math.Round(importe, 2, MidpointRounding.AwayFromZero);
        v.Comision = comision is decimal x ? Math.Round(x, 2, MidpointRounding.AwayFromZero) : null;
        v.Referencia = _fReferencia.Trim();
        v.Titular = _fTitular.Trim();
        v.Descripcion = _fDescripcion.Trim();
        v.Notas = _fNotas;
        return v;
    }

    private async Task<bool> GuardarFichaAsync()
    {
        if (!FichaCambiada) return true;
        if (_principalCambiado && !FichaEditable || !FichaGuardable) { GuardadoFallido = true; return false; }
        // Personas y menores: números enteros o vacío (sin dato).
        if (!LeerEntero(_fPersonas, out var personas)) { FichaError = "Escribe las personas como un número (adultos más niños, sin bebés) o deja el campo vacío."; GuardadoFallido = true; return false; }
        if (!LeerEntero(_fMenores, out var menores)) { FichaError = "Escribe los menores de 17 años como un número o deja el campo vacío."; GuardadoFallido = true; return false; }
        if (_fExenta && string.IsNullOrWhiteSpace(_fMotivoExencion)) { FichaError = "Escribe el motivo de la exención de la estancia (por ejemplo, motivos de salud), para justificarla."; GuardadoFallido = true; return false; }
        int id;
        if (_principalCambiado)
        {
            var v = LeerFicha();
            if (v is null) { GuardadoFallido = true; return false; }
            var r = await _ventas.GuardarAsync(v, _s.Actor);
            if (!r.Guardada)
            {
                FichaError = string.Join(" ", r.Incidencias.Select(i => i.Mensaje));
                GuardadoFallido = true;
                return false;
            }
            id = r.Venta!.IdVentaPorFacturar;
        }
        else id = _ficha!.IdVentaPorFacturar;
        if (_ocupacionCambiada)
        {
            var o = await _ventas.GuardarOcupacionAsync(id, personas, menores, _fExenta, _fMotivoExencion, _s.Actor);
            if (!o.EsCorrecto)
            {
                FichaError = Errores(o);
                GuardadoFallido = true;
                // La venta nueva ya está guardada: se recarga para no darla de alta dos veces.
                if (_principalCambiado) { _principalCambiado = false; await CargarAsync(id); }
                return false;
            }
        }
        if (_whatsAppCambiado)
        {
            var w = await _ventas.GuardarMovilWhatsAppAsync(id, _fWhatsApp);
            if (!w.EsCorrecto)
            {
                FichaError = Errores(w);
                GuardadoFallido = true;
                if (_principalCambiado || _ocupacionCambiada) { _principalCambiado = _ocupacionCambiada = false; await CargarAsync(id); }
                return false;
            }
        }
        GuardadoFallido = false;
        FichaCambiada = false;
        _modulo.Avisar($"{VentaPorFacturar.RotuloDe(id)} guardada.");
        await CargarAsync(id);
        return true;
    }

    private static bool LeerEntero(string texto, out int? valor)
    {
        valor = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!int.TryParse(texto.Trim(), System.Globalization.NumberStyles.None, Formatos.Cultura, out var n)) return false;
        valor = n;
        return true;
    }

    // ---------- carga ----------

    public async Task CargarAsync(int? idActiva = null)
    {
        var carga = ++_cargas;
        if (_todas.Count == 0) Estado = EstadoVista.Cargando;
        try
        {
            _puedeEditar = await _s.Facturas.PuedeAsync(Acciones.FacturasEditar);
            var sociedad = _s.Trabajo.IdSociedad;
            _origenes = await _ventas.OrigenesAsync(sociedad);
            var activos = await _ventas.ActivosAsync(sociedad);
            var conceptos = await _s.Conceptos.ListarAsync(_s.Trabajo);
            var reglas = await _ventas.ReglasAsync(sociedad);
            var tiposIva = await _s.Apoyo.TiposIvaAsync();
            _clientes = await _ventas.NombresClientesAsync();
            var ventas = await _ventas.ListarAsync(sociedad);
            // Para el calendario: los alojamientos de Avaibook en uso dan sus carriles y la conexión de la web, el IVA de la tasa (planilla-de-reservas).
            var alojamientos = await _ventas.AlojamientosAsync(sociedad);
            var tipoIvaTasa = _modulo.WebHuespedes is { } webHuespedes ? (await webHuespedes.ConexionAsync(sociedad))?.TipoIva ?? ServicioWebHuespedes.TipoIvaPorDefecto : ServicioWebHuespedes.TipoIvaPorDefecto;
            if (_modulo.ImpuestoTuristico is { } impuesto)
            {
                _parametrosImpuesto = await impuesto.ParametrosAsync();
                _pisos = await impuesto.PisosAsync(sociedad);
            }
            // La conexión y las cerraduras de Nuki, para saber sin preguntarle si se puede crear el código de una reserva (integraciones/nuki).
            var estadoNuki = _modulo.Nuki is { } nukiEstado ? await nukiEstado.EstadoAsync(sociedad) : new EstadoNuki(null, []);
            if (carga != _cargas) return;
            _estadoNuki = estadoNuki;

            _reglas = reglas;
            _activos = activos;
            _alojamientos = alojamientos;
            _tipoIvaTasa = tipoIvaTasa;
            _nombresConcepto = conceptos.ToDictionary(x => x.IdConcepto, x => x.Nombre);
            var nombresOrigen = _origenes.ToDictionary(o => o.IdOrigenVenta, o => o.Nombre);
            var nombresActivo = activos.ToDictionary(a => a.IdActivo, a => a.Nombre);
            // Cada fila enseña lo que se facturará: lo propio de la venta o lo de su regla (las ya facturadas en el ERP, solo lo suyo).
            _todas = ventas.Select(v =>
            {
                var res = AgrupadorVentas.Resolver(v, v.FacturadaFuera ? [] : reglas);
                return new FilaVentaVM(v, nombresOrigen.GetValueOrDefault(v.IdOrigenVenta, $"Origen {v.IdOrigenVenta}"),
                    res.IdCliente is int c ? _clientes.GetValueOrDefault(c, $"Cliente {c}") : v.FacturadaFuera ? "" : "Sin cliente",
                    v.IdActivo is int a ? nombresActivo.GetValueOrDefault(a, $"Activo {a}") : "",
                    res.IdConcepto is int k ? _nombresConcepto.GetValueOrDefault(k, $"Concepto {k}") : v.FacturadaFuera ? "" : "Sin concepto",
                    v.FacturadaFuera ? "" : res.TextoIva);
            }).ToList();

            Rellenar(OpcionesOrigen, [new OpcionVenta(null, "Todos los orígenes"), .. _origenes.Select(o => new OpcionVenta(o.IdOrigenVenta, o.Nombre))]);
            Rellenar(OpcionesActivo, [new OpcionVenta(null, "Todos los activos"), .. activos.Where(a => ventas.Any(v => v.IdActivo == a.IdActivo)).Select(a => new OpcionVenta(a.IdActivo, a.Nombre))]);
            _filtroOrigen = OpcionesOrigen.FirstOrDefault(o => Equals(o.Id, _filtroOrigen.Id)) ?? OpcionesOrigen[0];
            _filtroActivo = OpcionesActivo.FirstOrDefault(o => Equals(o.Id, _filtroActivo.Id)) ?? OpcionesActivo[0];
            var ejercicios = ventas.Select(v => v.FechaReferencia.Year).Append(_s.Trabajo.Ejercicio).Distinct().OrderByDescending(x => x).ToList();
            var elegido = _filtroEjercicio.Id as int?;
            Rellenar(OpcionesEjercicio, [new OpcionVenta(null, "Todos los ejercicios"), .. ejercicios.Select(x => new OpcionVenta(x, x.ToString(Formatos.Cultura)))]);
            _filtroEjercicio = OpcionesEjercicio.FirstOrDefault(o => Equals(o.Id, elegido)) ?? OpcionesEjercicio.First(o => o.Id is int x && x == _s.Trabajo.Ejercicio);
            Avisar(nameof(FiltroOrigen), nameof(FiltroActivo), nameof(FiltroEjercicio));
            Rellenar(FichaOrigenes, [new OpcionVenta(null, "Elige el origen"), .. _origenes.Where(o => o.Activo).Select(o => new OpcionVenta(o.IdOrigenVenta, o.Nombre))]);
            Rellenar(FichaActivos, [new OpcionVenta(null, "Sin activo"), .. activos.Select(a => new OpcionVenta(a.IdActivo, a.Nombre))]);
            Rellenar(FichaIvas, [new OpcionVenta(null, "El de la regla"), new("E1", "E1 · Exenta art. 20 (alquiler sin servicios de hostelería)"), new("E2", "E2 · Exenta art. 21"),
                new("E3", "E3 · Exenta art. 22"), new("E4", "E4 · Exenta arts. 23 y 24"), new("E5", "E5 · Exenta art. 25"), new("E6", "E6 · Exenta por otros"),
                .. tiposIva.Where(t => t > 0m).OrderBy(t => t).Select(t => new OpcionVenta("S:" + t.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), $"Sujeta al {VistaModelos.Texto.Porcentaje(t)} %"))]);
            Rellenar(FichaConceptos, [new OpcionVenta(null, "El de la regla"), .. conceptos.Where(x => x.Activo).Select(x => new OpcionVenta(x.IdConcepto, x.CuentaVenta is null ? x.Nombre : $"{x.Nombre} ({x.CuentaVenta})"))]);

            var activa = idActiva ?? _activa?.Id;
            var conservada = _todas.FirstOrDefault(f => f.Id == activa);
            if (idActiva is not null && conservada is not null && !Cumple(conservada))
            {
                _filtroEstado = OpcionesEstado[0];
                _filtroEjercicio = OpcionesEjercicio.FirstOrDefault(o => o.Id is int x && x == conservada.Fecha.Year) ?? OpcionesEjercicio[0];
                Avisar(nameof(FiltroEstado), nameof(FiltroEjercicio));
            }
            FichaCambiada = false;
            _activa = null;
            Filas.Clear();
            Activa = conservada;
            Filtrar();
            Cargado?.Invoke();
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            Estado = EstadoVista.Error;
            MensajeEstado = ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador()
                : ProConta.Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer las ventas por facturar.", "Ha fallado algo inesperado al leerlas.", "Pulsa «Reintentar»; si se repite, avisa a quien te da soporte.");
            Avisar(nameof(TituloEstado), nameof(AccionEstado), nameof(ComandoEstado));
            Cargado?.Invoke();
        }
    }

    private static void Rellenar(ObservableCollection<OpcionVenta> destino, IEnumerable<OpcionVenta> opciones)
    {
        destino.Clear();
        foreach (var o in opciones) destino.Add(o);
    }

    // ---------- acciones ----------

    public ICommand NuevaCommand { get; }
    public ICommand GuardarCommand { get; }
    public ICommand CancelarCommand { get; }
    public ICommand ElegirClienteCommand { get; }
    public ICommand QuitarClienteCommand { get; }
    public ICommand AnularCommand { get; }
    public ICommand ReactivarCommand { get; }
    public ICommand EliminarCommand { get; }
    public ICommand FacturarTodoCommand { get; }
    public ICommand FacturarSeleccionadasCommand { get; }
    public ICommand ImportarCommand { get; }
    public ICommand ImportarFicherosCommand { get; }
    public ICommand VerFacturaCommand { get; }
    public ICommand CopiarEnlaceCobroCommand { get; }
    public ICommand TasaMetalicoCommand { get; }
    public ICommand CopiarTelefonoCommand { get; }
    public ICommand EnviarWhatsAppCommand { get; }
    public ICommand MensajesReservaCommand { get; }
    public bool HayWhatsApp => _modulo.WhatsApp is not null;
    public bool HayMensajesReserva => _modulo.MensajesAvaibook is not null;
    public ICommand EnviarEnlaceCobroCommand { get; }
    public ICommand CopiarEnlacePersonasCommand { get; }
    public ICommand EnviarEnlacePersonasCommand { get; }

    /// <summary>Si se ofrecen las acciones del enlace de cobro de la tasa turística (la aplicación da el servicio de la web de huéspedes).</summary>
    public bool HayWebHuespedes => _modulo.WebHuespedes is not null;
    public ICommand VerTodasCommand { get; }
    public ICommand RefrescarCommand { get; }
    public ICommand LimpiarFiltrosCommand { get; }

    private static string Errores(ProConta.Nucleo.Resultados.Resultado r) =>
        string.Join(" ", r.Errores.Select(e => e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : "")));

    /// <summary>
    /// «Copiar enlace de cobro» (enlace-para-el-huesped) o, con <paramref name="personas"/>, «Copiar enlace para confirmar las personas» (confirmar-personas):
    /// firma el enlace de la venta y lo copia, para pegarlo en el chat de la reserva.
    /// </summary>
    private async Task CopiarEnlaceCobroAsync(bool personas = false)
    {
        if (_modulo.WebHuespedes is not { } web || Ambito is not [var f]) return;
        var que = personas ? "el enlace para confirmar las personas" : "el enlace de cobro";
        var titulo = $"No se puede preparar {que}";
        try
        {
            var r = personas ? await web.EnlacePersonasAsync(f.Id) : await web.EnlaceAsync(f.Id);
            if (!r.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores(titulo, r.Errores, null,
                    new OpcionMensaje("Entendido", "No se ha copiado nada", Principal: true, Cancelar: true));
                return;
            }
            var pagada = r.Valor.Cobrado is decimal c
                ? personas ? " Ojo: ya pagó la tasa en la web, así que el enlace no deja cambiar las personas." : $" Ojo: ya pagó {Formatos.Importe(c)} € en la web, y el enlace lo dirá."
                : "";
            if (r.Valor.AvisoCorto is { } motivo) pagada += $" Va el enlace largo porque no he podido acortarlo: {motivo}";
            if (_modulo.Dialogos.CopiarTexto(r.Valor.Url))
                _modulo.Avisar($"Copiado {que}{(personas ? "" : " de la tasa")} de {f.Datos.Rotulo}: pégalo en el chat de la reserva.{pagada}");
            else _modulo.Avisar($"No he podido usar el portapapeles: otro programa lo tiene ocupado. Vuelve a pulsar «{(personas ? "Copiar enlace para confirmar las personas" : "Copiar enlace de cobro")}».");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores(titulo, [ErrorDeExcepcion.Explicar(ex, "WebHuespedes.EnlaceFallido",
                $"No he podido preparar {que} de {f.Datos.Rotulo}.", "No he podido leer la venta o la conexión de la base de datos (conexión perdida o base de datos ocupada).",
                "Vuelve a intentarlo. Si sigue, copia el aviso y pásalo a quien te da soporte.")], null,
                new OpcionMensaje("Entendido", "No se ha copiado nada", Principal: true, Cancelar: true));
        }
    }

    /// <summary>
    /// «Enviar enlace de cobro al huésped…» (enlace-para-el-huesped): enseña el mensaje y, si se confirma, lo deja en la conversación de la reserva por el
    /// API de Avaibook. Sale fuera del programa y no se puede deshacer, así que siempre pregunta; si ya se envió o ya pagó, lo dice antes.
    /// </summary>
    /// <summary>Por dónde irá el mensaje al huésped: el chat de Avaibook y, con WhatsApp activo y móvil en la ficha, también WhatsApp (integraciones/whatsapp E5).</summary>
    private string Destinos(FilaVentaVM f) => _modulo.WhatsApp is not null && f.Datos.MovilWhatsApp is { Length: > 0 } movil
        ? $"al chat de la reserva en Avaibook y por WhatsApp a {movil} (con la plantilla en {(movil.StartsWith("+34", StringComparison.Ordinal) ? "español" : "inglés")})"
        : "al chat de la reserva en Avaibook";

    private async Task EnviarEnlaceCobroAsync(bool personas = false)
    {
        if (_modulo.WebHuespedes is not { } web || Ambito is not [var f]) return;
        var que = personas ? "el enlace para confirmar las personas" : "el enlace de cobro";
        try
        {
            var previo = personas ? await web.EnlacePersonasAsync(f.Id) : await web.EnlaceAsync(f.Id);
            if (!previo.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores($"No se puede preparar {que}", previo.Errores, null,
                    new OpcionMensaje("Entendido", "No se ha enviado nada", Principal: true, Cancelar: true));
                return;
            }
            var e = previo.Valor;
            var avisos = new List<string>();
            if (e.Cobrado is decimal c) avisos.Add(personas ? "Ya pagó la tasa en la web: el enlace no le dejará cambiar las personas." : $"Ya pagó {Formatos.Importe(c)} € en la web.");
            if (personas && f.Datos.PersonasConfirmadas is DateTime conf) avisos.Add($"Ya las confirmó el {Formatos.Fecha(conf)} a las {conf:HH:mm}.");
            if (e.EnviadoAntes is DateTime antes) avisos.Add($"Ya se le envió el {Formatos.Fecha(antes)} a las {antes:HH:mm}.");
            if (e.AvisoCorto is { } motivo) avisos.Add($"Irá el enlace largo porque no he podido acortarlo: {motivo}");
            // El de personas va solo por Avaibook: no hay plantilla de WhatsApp aprobada para él.
            var destino = personas ? "al chat de la reserva en Avaibook" : Destinos(f);
            if (_modulo.Dialogos.Preguntar($"Enviar {que} a {f.Datos.Titular?.Trim() ?? f.Datos.Rotulo}",
                    (avisos.Count > 0 ? string.Join(" ", avisos) + " " : "") + $"Este mensaje irá {destino} y no se puede deshacer:",
                    [e.Mensaje],
                    new OpcionMensaje("Cancelar", "No envía nada", Cancelar: true), new OpcionMensaje("Enviar", "Lo deja en el chat de la reserva", Principal: true)) != 1) return;
            var r = personas ? await web.EnviarPersonasAsync(f.Id, _s.Actor) : await web.EnviarAsync(f.Id, _s.Actor);
            if (!r.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores($"No se ha enviado {que}", r.Errores, null,
                    new OpcionMensaje("Entendido", "El huésped no ha recibido nada", Principal: true, Cancelar: true));
                return;
            }
            await CargarAsync();
            _modulo.Avisar($"{(personas ? "Enlace para confirmar las personas" : "Enlace de cobro de la tasa")} de {f.Datos.Rotulo}. {r.Valor.Canales ?? "Enviado por Avaibook."}");
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores($"No se ha podido enviar {que}", [ErrorDeExcepcion.Explicar(ex, "WebHuespedes.EnvioFallido",
                $"No he podido terminar el envío de {que} de {f.Datos.Rotulo}.", "No he podido leer o guardar en la base de datos (conexión perdida o base de datos ocupada).",
                "Mira el chat de la reserva en Avaibook antes de volver a enviarlo, por si ya ha llegado.")], null,
                new OpcionMensaje("Entendido", "Lo revisaré en Avaibook", Principal: true, Cancelar: true));
        }
    }

    /// <summary>
    /// «Marcar la tasa como cobrada en metálico…» (planilla-de-reservas/planning; propietario 2026-12-26 13:40: a mano, sin factura ni asiento): pide lo
    /// cobrado, con la tasa calculada escrita, y el día. Si ya está marcada, «Quitar el cobro en metálico» pide confirmación y la quita.
    /// </summary>
    internal async Task TasaMetalicoAsync()
    {
        if (Ambito is not [var f]) return;
        var v = f.Datos;
        try
        {
            ProConta.Nucleo.Resultados.Resultado<VentaPorFacturar> r;
            if (v.TasaEnMetalico)
            {
                if (_modulo.Dialogos.Preguntar($"Quitar el cobro en metálico de {v.Titular?.Trim() ?? v.Rotulo}",
                        $"La tasa quedará otra vez sin cobrar (estaba apuntada en metálico: {Formatos.Importe(v.TasaCobrada ?? 0m)}).", null,
                        new OpcionMensaje("Cancelar", "La deja como cobrada", Cancelar: true), new OpcionMensaje("Quitar", "La deja sin cobrar", Principal: true)) != 1) return;
                r = await _ventas.QuitarTasaEnMetalicoAsync(f.Id);
            }
            else
            {
                var (propuesta, _) = TasaDe(v, f.Origen);
                var cobro = _modulo.Dialogos.PedirCobroMetalico($"Tasa cobrada en metálico · {v.Titular?.Trim() ?? v.Rotulo}",
                    propuesta is decimal p ? $"El programa calcula {Formatos.Importe(p)} de tasa turística con su IVA para esta estancia. Cambia el importe si cobraste otra cosa."
                        : "El programa no puede calcular la tasa de esta estancia (faltan las personas o el piso no tiene tarifa): escribe lo que cobraste.",
                    propuesta is > 0m ? propuesta : null, DateTime.Today);
                if (cobro is not { } c) return;
                r = await _ventas.MarcarTasaEnMetalicoAsync(f.Id, c.Importe, c.Fecha);
            }
            if (!r.EsCorrecto)
            {
                _modulo.Dialogos.MostrarErrores("No se ha cambiado el cobro de la tasa", r.Errores, null, new OpcionMensaje("Entendido", "No se ha cambiado nada", Principal: true, Cancelar: true));
                return;
            }
            _modulo.Avisar(r.Valor.TasaEnMetalico ? $"Tasa de {v.Rotulo} apuntada como cobrada en metálico: {Formatos.Importe(r.Valor.TasaCobrada ?? 0m)}." : $"Quitado el cobro en metálico de {v.Rotulo}.");
            await CargarAsync(f.Id);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            _modulo.Dialogos.MostrarErrores("No se ha cambiado el cobro de la tasa", [ErrorDeExcepcion.Explicar(ex, "Ventas.TasaMetalicoFallida", $"No he podido guardar el cobro de la tasa de {v.Rotulo}.",
                "No he podido guardar en la base de datos (conexión perdida o base de datos ocupada).", "Vuelve a intentarlo. Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
        }
    }

    private async Task EnviarWhatsAppAsync()
    {
        if (Ambito is not [var f]) return;
        if (FichaCambiada && !await GuardarFichaAsync()) return;
        if (await _modulo.EnviarWhatsAppReservaAsync(f.Id)) await CargarAsync(f.Id);
    }

    private async Task MensajesReservaAsync()
    {
        if (Ambito is not [var f]) return;
        if (FichaCambiada && !await GuardarFichaAsync()) return;
        await _modulo.AbrirMensajesReservaAsync(f.Id);
    }

    private void CopiarTelefono()
    {
        if (Ambito is not [{ Datos.TelefonoTitular: { Length: > 0 } tel } f]) return;
        if (_modulo.Dialogos.CopiarTexto(tel.Trim())) _modulo.Avisar($"Copiado el teléfono del huésped de {f.Datos.Rotulo}.");
        else _modulo.Avisar("No he podido usar el portapapeles: otro programa lo tiene ocupado. Vuelve a intentarlo.");
    }

    private async Task AnularAsync(bool anular)
    {
        var filas = anular ? AAnular : AReactivar;
        if (filas.Count == 0) return;
        if (anular && _modulo.Dialogos.Preguntar(filas.Count == 1 ? $"Anular {filas[0].Datos.Rotulo}" : $"Anular {filas.Count} ventas",
                "Las ventas anuladas no se facturan. Se pueden reactivar después.", filas.Count == 1 ? null : filas.Select(f => $"{f.Datos.Rotulo} · {f.TextoFecha} · {f.TextoImporte}").ToList(),
                new OpcionMensaje("Cancelar", "No anula nada", Cancelar: true), new OpcionMensaje("Anular", "Las deja fuera de la facturación", Peligro: true)) != 1) return;
        var hechas = new List<string>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = anular ? await _ventas.AnularAsync(f.Id, f.Datos.Version, null, _s.Actor) : await _ventas.ReactivarAsync(f.Id, f.Datos.Version, _s.Actor);
            if (r.EsCorrecto) hechas.Add(f.Datos.Rotulo);
            else problemas.Add($"{f.Datos.Rotulo}: {Errores(r)}");
        }
        await CargarAsync();
        var verbo = anular ? (hechas.Count == 1 ? "anulada" : "anuladas") : (hechas.Count == 1 ? "reactivada" : "reactivadas");
        Informar(hechas.Count == 1 ? $"{hechas[0]} {verbo}." : $"{hechas.Count} ventas {verbo}.", anular ? "No se ha anulado" : "No se ha reactivado", hechas, problemas);
    }

    private async Task EliminarAsync()
    {
        var filas = AEliminar;
        if (filas.Count == 0) return;
        if (_modulo.Dialogos.Preguntar(filas.Count == 1 ? $"Eliminar {filas[0].Datos.Rotulo}" : $"Eliminar {filas.Count} ventas",
                "Se borran las ventas manuales seleccionadas que no están facturadas. Las importadas no se borran (se anulan).", null,
                new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true), new OpcionMensaje("Eliminar", "Borra las ventas", Peligro: true)) != 1) return;
        var hechas = new List<string>();
        var problemas = new List<string>();
        foreach (var f in filas)
        {
            var r = await _ventas.EliminarAsync(f.Id, f.Datos.Version);
            if (r.EsCorrecto) hechas.Add(f.Datos.Rotulo);
            else problemas.Add($"{f.Datos.Rotulo}: {Errores(r)}");
        }
        await CargarAsync();
        Informar(hechas.Count == 1 ? $"{hechas[0]} eliminada." : $"{hechas.Count} ventas eliminadas.", "No se ha eliminado", hechas, problemas);
    }

    /// <summary>
    /// «Facturar todo» (y «Facturar las seleccionadas»): enseña las facturas que saldrán según las reglas de venta, pide una
    /// confirmación, las crea y resume lo creado y lo que no se ha podido facturar.
    /// </summary>
    private async Task FacturarAsync(IReadOnlyList<FilaVentaVM> filas, bool seleccion)
    {
        if (FichaCambiada && !await GuardarFichaAsync()) return;
        var ids = filas.Where(f => f.Datos.Estado == EstadoVenta.Pendiente).Select(f => f.Id).ToHashSet();
        if (ids.Count == 0)
        {
            Aviso("No hay nada que facturar", seleccion ? "Ninguna de las ventas seleccionadas está pendiente." : "En la lista no hay ventas pendientes. Cambia los filtros (estado, ejercicio, origen o activo) si esperabas alguna.", null);
            return;
        }
        try
        {
            var grupos = await _ventas.PrevisualizarAsync(_s.Trabajo.IdSociedad, ids, actor: _s.Actor);
            if (grupos.Any(g => !g.Facturable) && grupos.All(g => !g.Facturable) && _modulo.AbrirParametros is { } abrir)
            {
                // Nada se puede facturar todavía: lo normal es que falten las reglas de venta; se ofrece ir a ponerlas.
                if (_modulo.Dialogos.Preguntar("Aún no se puede facturar", "Ninguna de estas ventas se puede facturar todavía. Revisa lo siguiente:",
                        grupos.Select(g => $"{g.Ventas[0].Rotulo} ({g.Origen} · {g.Activo}): {g.Problema}").Distinct().ToList(),
                        new OpcionMensaje("Cerrar", "Cierra el aviso", Cancelar: true),
                        new OpcionMensaje("Abrir Reglas de venta", "Abre Parámetros y tablas › Reglas de venta para poner el concepto, el IVA y el cliente", Principal: true)) == 1)
                    abrir("reglasventa");
                return;
            }
            if (!_modulo.Dialogos.ConfirmarFacturacionVentas(seleccion ? "Facturar las ventas seleccionadas" : "Facturar todo", grupos)) return;
            var r = await _ventas.FacturarAsync(_s.Trabajo.IdSociedad, _s.Actor, ids);
            if (!r.EsCorrecto) { Aviso("No se han creado las facturas", Errores(r), null); return; }
            await CargarAsync();
            _modulo.FacturaCambiada();
            var res = r.Valor;
            var validadas = res.Facturas.Count(f => f.Validada);
            var pendientes = res.Facturas.Count(f => f.PendienteAeat);
            var borradores = res.Facturas.Count - validadas - pendientes;
            var titulo = res.Facturas.Count == 0 ? "No se ha creado ninguna factura" : Formatos.Plural(res.Facturas.Count, "factura creada", "facturas creadas");
            var lineas = res.Facturas.Select(f => $"{f.Rotulo} · {f.Descripcion} · {f.Cliente} · {Formatos.Plural(f.Ventas, "venta", "ventas")} · {Formatos.Importe(f.Total)}").ToList();
            if (res.Facturas.Count == 0)
            {
                Aviso(titulo, "No se ha podido facturar ninguna venta. Revisa lo siguiente:", res.Incidencias.Select(i => "⚠ " + i).ToList());
                return;
            }
            // Como en el lote de programadas (facturacion/pantallas 2026-11-15): el resumen lleva a las facturas creadas.
            var explicacion = $"Total {Formatos.Importe(res.Facturas.Sum(f => f.Total))}. " +
                              (borradores == 0 && pendientes == 0 ? "Todas han quedado validadas y contabilizadas." : borradores == 0 ? ""
                                  : $"{Formatos.Plural(borradores, "ha quedado como borrador", "han quedado como borradores")}: revísalas y valídalas desde Facturas.") +
                              (pendientes == 0 ? "" : $" {Formatos.Plural(pendientes, "ha quedado numerada y pendiente de la AEAT", "han quedado numeradas y pendientes de la AEAT")}: reinténtalo con «Enviar pendientes a VeriFactu» en Facturas.") +
                              (res.SinIncidencias ? "" : " Lo demás necesita revisión; lo creado ya está guardado.");
            if (_modulo.Dialogos.Preguntar(titulo, explicacion, [.. lineas, .. res.Incidencias.Select(i => "⚠ " + i)],
                    new OpcionMensaje("Cerrar", "Cierra el resumen y se queda en Avaibook", Cancelar: true),
                    new OpcionMensaje("Ver las facturas creadas", "Abre Facturas con solo estas facturas, para revisarlas, validarlas o enviarlas", Principal: true)) == 1)
                _modulo.VerFacturasCreadas($"Creadas desde Avaibook: {Formatos.Plural(res.Facturas.Count, "factura", "facturas")}", res.Facturas.Select(f => f.IdFactura).ToHashSet());
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido facturar", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Ventas.FacturacionFallida", "Ha fallado la facturación de ventas.",
                "Ha fallado algo inesperado a mitad del proceso; lo que ya se hubiera creado está guardado.",
                "Actualiza la lista de Ventas › Avaibook y vuelve a «Facturar todo» con las que sigan pendientes; si se repite, pulsa «Copiar» y avisa a quien te da soporte.")]);
        }
    }

    /// <summary>
    /// «Importar de Avaibook…»: elige las fechas de entrada e importa. Si todo ha entrado y se puede facturar, basta un aviso;
    /// si queda algo por hacer (vincular un alojamiento, crear una regla de venta), lo dice y ofrece abrir esa pantalla.
    /// </summary>
    private async Task ImportarAsync()
    {
        if (_modulo.Avaibook is not { } importador) return;
        if (FichaCambiada && !await GuardarFichaAsync()) return;
        var conexion = await importador.ConexionAsync(_s.Trabajo.IdSociedad);
        if (conexion is null || !conexion.Activa || string.IsNullOrWhiteSpace(conexion.Token))
        {
            if (_modulo.Dialogos.Preguntar("Falta la conexión con Avaibook", "Para importar, guarda antes el token de Avaibook (la clave «owner» de app.avaibook.com › API) en Parámetros y tablas › Integraciones › Avaibook · Conexión.", null,
                    new OpcionMensaje("Cerrar", "Cierra el aviso", Cancelar: true),
                    new OpcionMensaje("Abrir la conexión", "Abre Parámetros y tablas › Integraciones › Avaibook · Conexión", Principal: true)) == 1)
                _modulo.AbrirParametros?.Invoke("conexionavaibook");
            return;
        }
        var hoy = DateTime.Today;
        var desde = conexion.UltimaImportacion is DateTime u ? new DateTime(u.Year, u.Month, 1).AddMonths(-2) : conexion.ImportarDesde ?? new DateTime(hoy.Year, 1, 1);
        if (conexion.ImportarDesde is DateTime minimo && desde < minimo) desde = minimo;
        var fechas = _modulo.Dialogos.ElegirFechasImportacion(desde, hoy.AddMonths(12));
        if (fechas is not { } f) return;
        try
        {
            var r = await importador.ImportarAsync(_s.Trabajo.IdSociedad, _s.Actor, f.Desde, f.Hasta);
            if (!r.EsCorrecto) { Aviso("No se ha importado", Errores(r), null); return; }
            var res = r.Valor;
            // Los códigos de Nuki se ponen al día con lo importado (anuladas, fechas cambiadas, caducados); lo que pase va en la información (integraciones/nuki).
            if (_modulo.Nuki is { } nuki) res = await nuki.TrasImportarAsync(_s.Trabajo.IdSociedad, res);
            await CargarAsync();
            var (queHacer, destino) = PasoSiguiente(res);
            if (queHacer is null && res.Incidencias.Count == 0) { _modulo.Avisar(res.Resumen + (res.Informacion.Count > 0 ? " " + string.Join(" ", res.Informacion) : "")); return; }
            var detalles = new List<string>();
            if (res.OrigenesNuevos.Count > 0)
                detalles.Add($"{(res.OrigenesNuevos.Count == 1 ? "Origen nuevo" : "Orígenes nuevos")}: {string.Join(", ", res.OrigenesNuevos)}. Lo he dado de alta y sus reservas han entrado como pendientes.");
            detalles.AddRange(res.SinRegla.Select(t => "Falta regla de venta · " + t));
            detalles.AddRange(res.Incidencias);
            detalles.AddRange(res.Informacion);
            var mensaje = res.Resumen + (queHacer is null ? " Revisa lo siguiente:" : " Qué te queda por hacer: " + queHacer);
            if (destino is { } d && _modulo.AbrirParametros is { } abrir)
            {
                if (_modulo.Dialogos.Preguntar("Importación de Avaibook", mensaje, detalles,
                        new OpcionMensaje("Cerrar", "Cierra el aviso; lo importado ya está guardado", Cancelar: true),
                        new OpcionMensaje(d.Boton, d.Ayuda, Principal: true)) == 1)
                    abrir(d.Clave);
                return;
            }
            Aviso("Importación de Avaibook", mensaje, detalles);
        }
        catch (Exception ex)
        {
            _modulo.Dialogos.MostrarErrores("No se ha podido importar", [ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Avaibook.ImportacionFallida", "Ha fallado la importación de Avaibook.",
                ex is System.Net.Http.HttpRequestException or TaskCanceledException ? "No hay conexión con Avaibook o no ha contestado a tiempo." : "Ha fallado algo inesperado a mitad de la importación.",
                "Vuelve a intentarlo: lo importado ya está guardado y no se duplica. Si se repite, pulsa «Copiar» y avisa a quien te da soporte.")]);
        }
    }

    /// <summary>
    /// «Importar ficheros de Avaibook…» (facturacion/reservas/impuesto-turistico): el diálogo propone los informes más recientes de la carpeta de
    /// Descargas, enseña lo que cambiaría y, con «Aplicar», guarda las personas, los menores y el documento del titular.
    /// </summary>
    private async Task ImportarFicherosAsync()
    {
        if (_modulo.FicherosAvaibook is not { } importador) return;
        if (FichaCambiada && !await GuardarFichaAsync()) return;
        var sociedad = _s.Trabajo.IdSociedad;
        var web = await importador.WebReservasAsync(sociedad);
        var aplicado = _modulo.Dialogos.ImportarFicherosAvaibook(web,
            f => importador.AnalizarAsync(sociedad, f, _s.Actor), f => importador.AplicarAsync(sociedad, f, _s.Actor));
        if (aplicado is null) return;
        await CargarAsync();
        _modulo.Avisar($"Ficheros de Avaibook aplicados: {Formatos.Plural(aplicado.Cambios.Count, "venta actualizada", "ventas actualizadas")}" +
                       (aplicado.DocumentoTitular > 0 ? $" y {Formatos.Plural(aplicado.DocumentoTitular, "ficha de huésped completada", "fichas de huésped completadas")}." : "."));
    }

    /// <summary>Lo primero que queda por hacer tras importar y la pantalla donde se hace (nada, si todo está listo para facturar).</summary>
    internal static (string? QueHacer, (string Clave, string Boton, string Ayuda)? Destino) PasoSiguiente(ResultadoImportacionAvaibook r)
    {
        if (r.FaltanAlojamientos)
            return ($"vincula {(r.AlojamientosSinActivo == 1 ? "el alojamiento" : "los alojamientos")} de Avaibook con su activo relacionado y vuelve a importar.",
                ("alojamientosavaibook", "Abrir Alojamientos", "Abre Parámetros y tablas › Integraciones › Avaibook · Alojamientos"));
        if (r.FaltanReglas)
            return ("crea su regla de venta (concepto, IVA y cliente) para poder facturarlas; no hace falta volver a importar.",
                ("reglasventa", "Abrir Reglas de venta", "Abre Parámetros y tablas › Reglas de venta para poner el concepto, el IVA y el cliente"));
        return (null, null);
    }

    private void Informar(string aviso, string tituloFallo, IReadOnlyList<string> hechas, IReadOnlyList<string> problemas)
    {
        if (problemas.Count == 0) { _modulo.Avisar(aviso); return; }
        Aviso(hechas.Count == 0 ? tituloFallo : aviso, hechas.Count == 0 ? "Revisa lo siguiente:" : $"Hechas: {string.Join(", ", hechas)}. Las demás necesitan revisión:", problemas);
    }

    private void Aviso(string titulo, string mensaje, IReadOnlyList<string>? detalles) =>
        _modulo.Dialogos.Preguntar(titulo, mensaje, detalles, new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
}
