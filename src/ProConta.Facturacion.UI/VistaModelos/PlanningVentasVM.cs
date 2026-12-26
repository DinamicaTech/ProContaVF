using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.Ventas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Una pastilla de «Por hacer».</summary>
public sealed record TareaPlanningVM(string Texto, Brush Fondo, Brush Tinta);

/// <summary>
/// Una fila del planning: una reserva, con lo que se escribe en la celda (código, hora de llegada, notas) y las marcas (código enviado, enlace enviado, tasa
/// cobrada), o un hueco libre entre dos estancias. Lo escrito se guarda al salir de la celda; si no se puede guardar, vuelve a lo que había y lo dice.
/// </summary>
public sealed class FilaPlanningVM : ModeloVista
{
    private readonly PlanningVentasVM? _planning;
    private readonly DateTime _hoy;
    private ClaseTasa _tasa;
    private decimal? _importeTasa;
    private bool _guardando;

    internal FilaPlanningVM(PlanningVentasVM planning, FilaVentaVM fila, DateTime hoy)
    {
        _planning = planning;
        Fila = fila;
        _hoy = hoy;
        Recalcular();
    }

    /// <summary>Hueco libre entre dos estancias.</summary>
    internal FilaPlanningVM(HuecoLibre hueco)
    {
        Hueco = hueco;
        _hoy = DateTime.Today;
    }

    public FilaVentaVM? Fila { get; }
    public HuecoLibre? Hueco { get; }
    public bool EsHueco => Hueco is not null;
    public bool EsReserva => !EsHueco;
    private VentaPorFacturar? V => Fila?.Datos;

    internal DateTime Entrada => Hueco?.Desde ?? CalendarioReservas.Entrada(V!);
    internal DateTime Salida => Hueco?.Hasta ?? CalendarioReservas.Salida(V!);

    public EstadoReserva Estado => V is null ? EstadoReserva.Futura : CalendarioReservas.Estado(V, _hoy);
    public bool EnCurso => Estado == EstadoReserva.EnCurso;
    public bool Finalizada => Estado == EstadoReserva.Finalizada;
    public bool Anulada => Estado == EstadoReserva.Anulada;

    public string Inicial { get; private set; } = "";
    public Brush? ColorOrigen { get; private set; }
    public string Origen => Fila?.Origen ?? "";
    public string Fechas => $"{Entrada:d/M} – {Salida:d/M}";
    public string AyudaFechas => EsHueco ? $"Libre del {Formatos.Fecha(Entrada)} al {Formatos.Fecha(Salida)}"
        : $"{CalendarioReservas.TextoEstado(Estado)}: del {Formatos.Fecha(Entrada)} al {Formatos.Fecha(Salida)}";
    public int Noches => (Salida - Entrada).Days;
    public string TextoHueco => EsHueco ? $"libre · {Formatos.Plural(Noches, "noche", "noches")}" : "";
    public string Huesped => V is null ? "" : string.IsNullOrWhiteSpace(V.Titular) ? V.Rotulo : V.Titular.Trim();
    public string Personas => V?.Personas is not int p ? (V is null ? "" : "—") : V.Menores is int m and > 0 ? $"{p} ({Formatos.Plural(m, "menor", "menores")})" : p.ToString(Formatos.Cultura);
    public string AyudaPersonas => V?.Personas is null ? "Sin personas: complétalas en la ficha o con «Importar ficheros de Avaibook…»; sin ellas no se calcula la tasa"
        : "Personas alojadas (adultos más niños, sin bebés) y, entre paréntesis, las menores de 17 años, que no pagan la tasa";
    public string Telefono => V?.TelefonoTitular?.Trim() ?? "";

    /// <summary>Con permiso para editar ventas y la reserva no anulada se escribe en las celdas.</summary>
    public bool Editable => EsReserva && !Anulada && _planning?.Listado.PuedeEditarVentas == true;
    public bool NotasEditables => EsReserva && _planning?.Listado.PuedeEditarVentas == true;
    public bool SoloLectura => !Editable;
    public bool NotasSoloLectura => !NotasEditables;
    public PlanningVentasVM? Planning => _planning;

    // ---------- código de acceso ----------

    public string Codigo
    {
        get => V?.CodigoAcceso ?? "";
        set
        {
            if (V is null || (value ?? "").Trim() == (V.CodigoAcceso ?? "")) return;
            _ = GuardarAsync(v => _planning!.Ventas.GuardarCodigoAccesoAsync(v.IdVentaPorFacturar, value), nameof(Codigo), nameof(CodigoEnviado), nameof(PuedeMarcarCodigo));
        }
    }

    public bool PuedeMarcarCodigo => Editable && !string.IsNullOrWhiteSpace(V?.CodigoAcceso);

    public bool CodigoEnviado
    {
        get => V?.CodigoAccesoEnviado is not null;
        set
        {
            if (V is null || value == CodigoEnviado) return;
            _ = GuardarAsync(v => _planning!.Ventas.MarcarCodigoEnviadoAsync(v.IdVentaPorFacturar, value), nameof(CodigoEnviado));
        }
    }

    public string AyudaCodigoEnviado => V?.CodigoAccesoEnviado is DateTime d ? $"Código enviado al huésped el {Formatos.Fecha(d)} a las {d:HH:mm}; clic para quitar la marca"
        : string.IsNullOrWhiteSpace(V?.CodigoAcceso) ? "Apunta antes el código" : "Marca cuando hayas enviado el código al huésped";

    // ---------- tasa ----------

    public ClaseTasa Tasa => _tasa;
    public string TextoTasa => EsHueco ? "" : _tasa switch
    {
        ClaseTasa.SinTasa => "—",
        ClaseTasa.Exenta => "exenta",
        ClaseTasa.Cobrada => Formatos.Importe(V!.TasaCobrada ?? 0m),
        _ => _importeTasa is decimal t ? Formatos.Importe(t) : "sin personas",
    };
    public string AyudaTasa => V is null ? "" : CalendarioVentasVM.AyudaTasa(V, _tasa, _importeTasa) + " Tasa con su IVA: adultos × noches (máximo 7) × tarifa.";
    public bool TasaExenta => _tasa == ClaseTasa.Exenta;

    /// <summary>El enlace de cobro ya se ha enviado (o la tasa ya está pagada en la web, que es lo mismo para el planning).</summary>
    public bool EnlaceEnviado
    {
        get => V?.EnlaceTasaEnviado is not null || V?.TasaPagadaEnWeb == true;
        set
        {
            if (V is null || value == EnlaceEnviado) return;
            // Marcar la casilla es «Enviar enlace de cobro al huésped…», que lo enseña y pide confirmación; la marca la pone el programa al enviarlo.
            if (value) _planning!.EnviarEnlace(this);
            Repintar(nameof(EnlaceEnviado));
        }
    }

    public bool PuedeEnviarEnlace => Editable && !EnlaceEnviado && _tasa is ClaseTasa.Pendiente or ClaseTasa.SinCobrarTrasSalida && _planning!.Listado.PuedeEnviarEnlaces
        && !string.IsNullOrWhiteSpace(V?.IdApiAvaibook);
    public string AyudaEnlace => V?.TasaPagadaEnWeb == true ? "Pagada en la web de huéspedes"
        : V?.EnlaceTasaEnviado is DateTime d ? $"Enlace de cobro enviado al huésped el {Formatos.Fecha(d)} a las {d:HH:mm} (lo marca el programa al enviarlo)"
        : _tasa is ClaseTasa.Exenta or ClaseTasa.SinTasa ? "Sin tasa que cobrar"
        : string.IsNullOrWhiteSpace(V?.IdApiAvaibook) ? "Enlace sin enviar. Esta reserva no viene del API de Avaibook: usa «Copiar enlace de cobro» del menú y pégalo en el chat"
        : "Enlace de cobro sin enviar: clic para enviarlo por Avaibook (enseña el mensaje y pide confirmación)";

    /// <summary>La tasa está cobrada (en la web o en metálico); marcarla es «cobrada en metálico».</summary>
    public bool Cobrada
    {
        get => V?.TasaPagada == true;
        set
        {
            if (V is null || value == Cobrada) return;
            _planning!.CambiarMetalico(this);
            Repintar(nameof(Cobrada));
        }
    }

    public bool PuedeMarcarCobrada => Editable && !V!.TasaPagadaEnWeb && _tasa is not (ClaseTasa.Exenta or ClaseTasa.SinTasa);
    public bool CobradaEnWeb => V?.TasaPagadaEnWeb == true;
    public string PastillaCobro => EsHueco ? "" : V!.TasaPagadaEnWeb ? "web" : V.TasaEnMetalico ? "metálico" : _tasa == ClaseTasa.SinCobrarTrasSalida ? "sin cobrar" : "";
    public Brush? FondoPastillaCobro => PastillaCobro switch { "web" => Colores.AzulSuave, "metálico" => Colores.VerdeSuave, "sin cobrar" => Colores.RojoSuave, _ => null };
    public Brush? TintaPastillaCobro => PastillaCobro switch { "web" => Colores.Azul, "metálico" => Colores.Verde, "sin cobrar" => Colores.Rojo, _ => null };
    public string AyudaCobrada => V is null ? "" : V.TasaPagadaEnWeb ? "Cobrada en la web (PayPal): la marca el programa"
        : V.TasaEnMetalico ? $"Cobrada en metálico{(V.TasaFechaCobro is DateTime f ? $" el {Formatos.Fecha(f)}" : "")}: clic para quitar la marca"
        : _tasa is ClaseTasa.Exenta or ClaseTasa.SinTasa ? "Sin tasa que cobrar" : "Marca cuando la cobres en metálico (pide el importe y el día)";

    // ---------- llegada y notas ----------

    public string Hora
    {
        get => V?.HoraLlegada ?? "";
        set
        {
            if (V is null || (value ?? "").Trim() == (V.HoraLlegada ?? "")) return;
            _ = GuardarAsync(v => _planning!.Ventas.GuardarHoraLlegadaAsync(v.IdVentaPorFacturar, value), nameof(Hora));
        }
    }

    public string Notas
    {
        get => V?.Notas?.Trim() ?? "";
        set
        {
            if (V is null || (value ?? "").Trim() == (V.Notas?.Trim() ?? "")) return;
            _ = GuardarAsync(v => _planning!.Ventas.GuardarNotasAsync(v.IdVentaPorFacturar, value), nameof(Notas));
        }
    }

    // ---------- por hacer ----------

    public IReadOnlyList<TareaPlanningVM> Tareas { get; private set; } = [];
    internal IReadOnlyList<TareaReserva> TareasReserva { get; private set; } = [];
    public string TextoTareas => string.Join(" · ", TareasReserva.Select(t => t.Texto));

    /// <summary>Calcula la tasa y lo que queda por hacer con los datos de la venta.</summary>
    internal void Recalcular()
    {
        if (V is null || _planning is null) return;
        var origen = _planning.Listado.Origenes.Select((o, i) => (o, i)).FirstOrDefault(x => x.o.IdOrigenVenta == V.IdOrigenVenta);
        var color = ColoresCalendario.Origen(origen.o, origen.i);
        ColorOrigen = color.Fuerte;
        Inicial = string.IsNullOrEmpty(Origen) ? "?" : Origen[..1].ToUpper(Formatos.Cultura);
        (_importeTasa, var conTarifa) = _planning.Listado.TasaDe(V, Origen);
        _tasa = CalendarioReservas.Tasa(V, _importeTasa, conTarifa, _hoy);
        TareasReserva = PlanningReservas.PorHacer(V, _tasa, _hoy);
        Tareas = TareasReserva.Select(t => t.Nivel switch
        {
            NivelTareaReserva.Alerta => new TareaPlanningVM(t.Texto, Colores.RojoSuave, Colores.Rojo),
            NivelTareaReserva.EnCurso => new TareaPlanningVM(t.Texto, Colores.AzulSuave, Colores.Azul),
            _ => new TareaPlanningVM(t.Texto, Colores.AmbarSuave, Colores.Ambar),
        }).ToList();
    }

    /// <summary>Guarda un cambio de la celda; si falla, lo dice y la celda vuelve a lo guardado.</summary>
    private async Task GuardarAsync(Func<VentaPorFacturar, Task<ProConta.Nucleo.Resultados.Resultado<VentaPorFacturar>>> guardar, params string[] propiedades)
    {
        if (V is null || _planning is null || _guardando) { Repintar(propiedades); return; }
        _guardando = true;
        try
        {
            var r = await guardar(V);
            if (r.EsCorrecto)
            {
                V.CopiarPlanningDe(r.Valor);
                _planning.Guardada(this);
            }
            else _planning.MostrarErrores(r.Errores);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            _planning.MostrarErrores([ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Ventas.PlanningFallido", $"No he podido guardar el cambio de {V.Rotulo}.",
                "No he podido guardar en la base de datos (conexión perdida o base de datos ocupada).", "Vuelve a escribirlo. Si sigue, copia el aviso y pásalo a quien te da soporte.")]);
        }
        finally
        {
            _guardando = false;
            Recalcular();
            Repintar([.. propiedades, nameof(Codigo), nameof(CodigoEnviado), nameof(AyudaCodigoEnviado), nameof(PuedeMarcarCodigo), nameof(Hora), nameof(Notas),
                nameof(Tareas), nameof(TextoTareas)]);
        }
    }

    /// <summary>Vuelve a leer las propiedades después de que la casilla o la celda haya terminado de cambiar (si no, la pantalla se queda con lo escrito).</summary>
    private void Repintar(params string[] propiedades) =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() => Avisar(propiedades));

    internal static class Colores
    {
        private static Brush B(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static readonly Brush Ambar = B("#8A4410");
        public static readonly Brush AmbarSuave = B("#FFEBD6");
        public static readonly Brush Azul = B("#17466B");
        public static readonly Brush AzulSuave = B("#E3ECF6");
        public static readonly Brush Rojo = B("#B42318");
        public static readonly Brush RojoSuave = B("#FDF1EF");
        public static readonly Brush Verde = B("#1E6B45");
        public static readonly Brush VerdeSuave = B("#E2F0E8");
    }
}

/// <summary>Un piso del planning: su nombre, cuántas reservas y cosas por hacer tiene y sus filas.</summary>
public sealed record PisoPlanningVM(string Piso, Brush Color, string Resumen, IReadOnlyList<FilaPlanningVM> Filas)
{
    public string Titulo => Piso.ToUpper(Formatos.Cultura);
    public bool Vacio => Filas.Count == 0;
}

/// <summary>
/// Pestaña «Planning» de Ventas por facturar (facturacion/reservas/planilla-de-reservas/planning, entrega 2; maqueta v2): la hoja que se rellenaba a mano,
/// un bloque por piso con una fila por reserva (fechas, noches, huésped, personas, teléfono, código de acceso y si se ha enviado, tasa, enlace enviado,
/// cobrada, hora de llegada, notas y lo que queda por hacer) y los huecos libres. Comparte con el calendario los filtros de piso, origen, huecos y anuladas,
/// y con el listado las ventas leídas y las acciones del menú contextual. El código, la hora y las notas se escriben en la propia celda.
/// </summary>
public sealed class PlanningVentasVM : ModeloVista
{
    private readonly ListadoVentasVM _listado;
    private readonly Func<DateTime> _hoy;
    private readonly int _ejercicio;
    private RangoPlanning _rango = RangoPlanning.PorAtender;
    private bool _soloConTareas;
    private FilaPlanningVM? _seleccionada;
    private int? _idSeleccionada;

    internal PlanningVentasVM(ListadoVentasVM listado, int ejercicio, Func<DateTime>? hoy = null)
    {
        _listado = listado;
        _ejercicio = ejercicio;
        _hoy = hoy ?? (() => DateTime.Today);
        AbrirCommand = new ComandoDelegado(p => Abrir(p as FilaPlanningVM), p => (p as FilaPlanningVM ?? _seleccionada) is { EsReserva: true });
        VerEnCalendarioCommand = new ComandoDelegado(() => { if (_seleccionada?.Fila is { } f) _listado.Calendario.MostrarReserva(f.Id); }, () => _seleccionada is { EsReserva: true });
        ImprimirCommand = new ComandoDelegado(() => _ = ImprimirAsync(), () => _listado.HayImpresionPlanilla && Pisos.Any(p => !p.Vacio));
        listado.Cargado += Dibujar;
        // Los filtros de piso, origen, huecos y anuladas son los del calendario (maqueta v2: las dos vistas los comparten).
        listado.Calendario.PropertyChanged += FiltroCalendarioCambiado;
    }

    public ListadoVentasVM Listado => _listado;
    public CalendarioVentasVM Filtros => _listado.Calendario;
    internal ServicioVentas Ventas => _listado.ServicioVentas;

    public ICommand AbrirCommand { get; }
    public ICommand VerEnCalendarioCommand { get; }
    public ICommand ImprimirCommand { get; }

    // ---------- filtros ----------

    public bool RangoPorAtender { get => _rango == RangoPlanning.PorAtender; set { if (value) Rango = RangoPlanning.PorAtender; } }
    public bool RangoMes { get => _rango == RangoPlanning.MesEnCurso; set { if (value) Rango = RangoPlanning.MesEnCurso; } }
    public bool RangoEjercicio { get => _rango == RangoPlanning.Ejercicio; set { if (value) Rango = RangoPlanning.Ejercicio; } }
    public string TextoRangoMes { get { var t = _hoy().ToString("MMMM", Formatos.Cultura); return char.ToUpper(t[0], Formatos.Cultura) + t[1..]; } }
    public string TextoRangoEjercicio => $"Todas de {_ejercicio}";

    private RangoPlanning Rango
    {
        get => _rango;
        set
        {
            if (_rango == value) return;
            _rango = value;
            Avisar(nameof(RangoPorAtender), nameof(RangoMes), nameof(RangoEjercicio));
            Dibujar();
        }
    }

    public bool SoloConTareas { get => _soloConTareas; set { if (Fijar(ref _soloConTareas, value)) Dibujar(); } }

    private void FiltroCalendarioCambiado(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CalendarioVentasVM.FiltroPiso) or nameof(CalendarioVentasVM.FiltroOrigen) or nameof(CalendarioVentasVM.HuecosLibres) or nameof(CalendarioVentasVM.VerAnuladas)
            && _listado.EnPlanning)
            Dibujar();
    }

    // ---------- contenido ----------

    public ObservableCollection<PisoPlanningVM> Pisos { get; } = [];
    public string TextoHoy { get; private set; } = "";
    public string TextoManana { get; private set; } = "";
    public string? AvisoVacio { get; private set; }
    public bool Listo => _listado.Estado is ProConta.UI.Base.Controles.EstadoVista.Contenido or ProConta.UI.Base.Controles.EstadoVista.Vacio;
    public string TextoEspera => _listado.Estado == ProConta.UI.Base.Controles.EstadoVista.Error ? $"{_listado.TituloEstado}. {_listado.MensajeEstado}" : "Leyendo ventas por facturar…";

    public FilaPlanningVM? Seleccionada
    {
        get => _seleccionada;
        set
        {
            if (ReferenceEquals(_seleccionada, value)) return;
            _seleccionada = value is { EsReserva: true } ? value : null;
            _idSeleccionada = _seleccionada?.Fila?.Id;
            Avisar();
            if (_listado.EnPlanning) _listado.SeleccionarDesdeCalendario(_seleccionada?.Fila);
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Al pasar a la pestaña: dibuja si hace falta y las acciones vuelven a actuar sobre la reserva elegida aquí.</summary>
    internal void AlMostrar()
    {
        if (Pisos.Count == 0) Dibujar();
        _listado.SeleccionarDesdeCalendario(_seleccionada?.Fila);
    }

    /// <summary>«Ver en el planning» desde el calendario: abre la pestaña con la reserva elegida, quitando lo que la esconda.</summary>
    internal void MostrarReserva(int id)
    {
        _idSeleccionada = id;
        if (_listado.Todas.FirstOrDefault(f => f.Id == id) is { } fila && !PlanningReservas.EnRango(fila.Datos, _rango, true, _hoy(), _ejercicio)) _rango = RangoPlanning.Ejercicio;
        _soloConTareas = false;
        Avisar(nameof(RangoPorAtender), nameof(RangoMes), nameof(RangoEjercicio), nameof(SoloConTareas));
        _listado.Pestana = 2;
        Dibujar();
    }

    /// <summary>Las ventas que son estancias: las de Avaibook y las que tienen fecha de salida (como el calendario).</summary>
    private static bool EsReserva(FilaVentaVM f) => f.Datos.Fuente == FuenteVenta.Avaibook || f.Datos.FechaFin is not null;

    /// <summary>Vuelve a dibujar los bloques con las ventas del listado y los filtros, conservando la reserva elegida.</summary>
    internal void Dibujar()
    {
        Avisar(nameof(Listo), nameof(TextoEspera));
        var hoy = _hoy().Date;
        var f = Filtros;
        var nombres = _listado.ActivosVenta.ToDictionary(a => a.IdActivo, a => a.Nombre);
        string NombrePiso(int? id) => id is int a ? nombres.GetValueOrDefault(a, $"Activo {a}") : "Sin piso";
        var reservas = _listado.Todas.Where(EsReserva).ToList();
        var filas = reservas
            .Where(r => (f.FiltroPiso.Id is not int fp || r.Datos.IdActivo == fp) && (f.FiltroOrigen.Id is not int fo || r.Datos.IdOrigenVenta == fo))
            .Where(r => f.VerAnuladas || !r.Datos.Anulada)
            .Select(r => new FilaPlanningVM(this, r, hoy))
            .Where(r => PlanningReservas.EnRango(r.Fila!.Datos, _rango, r.TareasReserva.Count > 0, hoy, _ejercicio))
            .Where(r => !_soloConTareas || r.TareasReserva.Count > 0)
            .ToList();

        // Pisos: con uno elegido, solo ese; si no, los de los alojamientos de Avaibook en uso y los que tienen filas.
        var idsPiso = reservas.Select(r => r.Datos.IdActivo).Concat(_listado.Alojamientos.Where(a => a.Activo && a.IdActivo is not null).Select(a => a.IdActivo)).Distinct().ToList();
        List<int?> pisos = f.FiltroPiso.Id is int elegido ? [elegido]
            : idsPiso.Where(i => i is not null && (_listado.Alojamientos.Any(a => a.Activo && a.IdActivo == i) || filas.Any(r => r.Fila!.Datos.IdActivo == i))).OrderBy(NombrePiso).ToList();
        if (f.FiltroPiso.Id is null && filas.Any(r => r.Fila!.Datos.IdActivo is null)) pisos.Add(null);

        var origenes = _listado.Origenes;
        Pisos.Clear();
        _seleccionada = null;
        for (var k = 0; k < pisos.Count; k++)
        {
            var piso = pisos[k];
            var delPiso = filas.Where(r => r.Fila!.Datos.IdActivo == piso).OrderBy(r => r.Entrada).ThenBy(r => r.Salida).ToList();
            var tareas = delPiso.Sum(r => r.TareasReserva.Count);
            var lista = new List<FilaPlanningVM>(delPiso);
            // Huecos libres entre las estancias que se ven (cuentan todas las reservas del piso, aunque haya filtro de origen).
            if (f.HuecosLibres && !_soloConTareas && delPiso.Count > 0)
            {
                var desde = delPiso.Min(r => r.Entrada);
                var hasta = delPiso.Max(r => r.Salida);
                lista.AddRange(CalendarioReservas.Huecos(reservas.Where(r => r.Datos.IdActivo == piso).Select(r => r.Datos))
                    .Where(h => h.Desde >= desde && h.Hasta <= hasta).Select(h => new FilaPlanningVM(h)));
            }
            lista = lista.OrderBy(r => r.Entrada).ThenBy(r => r.EsReserva).ThenBy(r => r.Salida).ToList();
            var color = ColoresCalendario.Estado(EstadoReserva.EnCurso).Fuerte;
            Pisos.Add(new PisoPlanningVM(NombrePiso(piso), color,
                $"{Formatos.Plural(delPiso.Count, "reserva", "reservas")} · {(tareas == 0 ? "nada por hacer" : Formatos.Plural(tareas, "cosa por hacer", "cosas por hacer"))}", lista));
        }
        _seleccionada = filas.FirstOrDefault(r => r.Fila!.Id == _idSeleccionada);
        if (_seleccionada is null) _idSeleccionada = null;

        // Franja de hoy y mañana: salidas y entradas de todas las reservas no anuladas de los pisos que se ven.
        var activas = reservas.Where(r => !r.Datos.Anulada && (f.FiltroPiso.Id is not int fp2 || r.Datos.IdActivo == fp2)).ToList();
        string Movimientos(DateTime dia)
        {
            var partes = activas.Where(r => CalendarioReservas.Salida(r.Datos) == dia).Select(r => $"↑ sale {Nombre(r)} ({NombrePiso(r.Datos.IdActivo)})")
                .Concat(activas.Where(r => CalendarioReservas.Entrada(r.Datos) == dia)
                    .Select(r => $"↓ entra {Nombre(r)} ({NombrePiso(r.Datos.IdActivo)}{(string.IsNullOrWhiteSpace(r.Datos.HoraLlegada) ? "" : $", {r.Datos.HoraLlegada} h")})"))
                .ToList();
            return partes.Count == 0 ? "sin entradas ni salidas" : string.Join(" · ", partes);
        }
        static string Nombre(FilaVentaVM r) => string.IsNullOrWhiteSpace(r.Datos.Titular) ? r.Datos.Rotulo : r.Datos.Titular.Trim();
        TextoHoy = $"Hoy, {hoy.ToString("ddd d/M", Formatos.Cultura)}: {Movimientos(hoy)}";
        TextoManana = $"Mañana, {hoy.AddDays(1).ToString("ddd d/M", Formatos.Cultura)}: {Movimientos(hoy.AddDays(1))}";
        AvisoVacio = pisos.Count == 0 ? "No hay pisos con reservas: importa las reservas de Avaibook o vincula sus alojamientos con su activo en Parámetros y tablas › Integraciones › Avaibook · Alojamientos."
            : filas.Count == 0 ? (_rango == RangoPlanning.PorAtender ? "No hay reservas por atender con estos filtros: todas las pasadas están al día." : "No hay reservas con estos filtros.") : null;
        Avisar(nameof(TextoHoy), nameof(TextoManana), nameof(AvisoVacio), nameof(Seleccionada), nameof(TextoRangoMes));
        if (_listado.EnPlanning) _listado.SeleccionarDesdeCalendario(_seleccionada?.Fila);
        CommandManager.InvalidateRequerySuggested();
    }

    // ---------- acciones ----------

    private void Abrir(FilaPlanningVM? f)
    {
        f ??= _seleccionada;
        if (f?.Fila is { } fila) _listado.MostrarEnListado(fila.Id);
    }

    /// <summary>La casilla «Enlace»: elige la fila y lanza «Enviar enlace de cobro al huésped…» del listado, que pide confirmación.</summary>
    internal void EnviarEnlace(FilaPlanningVM f)
    {
        Seleccionada = f;
        if (_listado.EnviarEnlaceCobroCommand.CanExecute(null)) _listado.EnviarEnlaceCobroCommand.Execute(null);
        else _listado.AvisarEstado(_listado.AyudaEnviarEnlaceCobro);
    }

    /// <summary>La casilla «Cobrada»: elige la fila y marca o quita el cobro en metálico.</summary>
    internal void CambiarMetalico(FilaPlanningVM f)
    {
        Seleccionada = f;
        if (_listado.TasaMetalicoCommand.CanExecute(null)) _listado.TasaMetalicoCommand.Execute(null);
        else _listado.AvisarEstado(_listado.AyudaTasaMetalico);
    }

    /// <summary>Tras guardar algo escrito en una fila: la ficha del listado se pone al día y el calendario, si se ve la hora o las notas, también.</summary>
    internal void Guardada(FilaPlanningVM f)
    {
        if (f.Fila is { } fila) _listado.RefrescarFicha(fila.Id);
        var piso = Pisos.FirstOrDefault(p => p.Filas.Contains(f));
        if (piso is null) return;
        var i = Pisos.IndexOf(piso);
        var reservas = piso.Filas.Where(x => x.EsReserva).ToList();
        var tareas = reservas.Sum(x => x.TareasReserva.Count);
        Pisos[i] = piso with { Resumen = $"{Formatos.Plural(reservas.Count, "reserva", "reservas")} · {(tareas == 0 ? "nada por hacer" : Formatos.Plural(tareas, "cosa por hacer", "cosas por hacer"))}" };
    }

    internal void MostrarErrores(IEnumerable<ProConta.Nucleo.Resultados.Error> errores) =>
        _listado.MostrarErroresPlanning(errores);

    /// <summary>«Imprimir planilla…»: un PDF A4 apaisado con un bloque por piso, con lo que se ve ahora, que se abre con el visor de PDF para imprimirlo.</summary>
    private async Task ImprimirAsync()
    {
        var pisos = Pisos.Select(p => new PisoPlanillaImpreso(p.Piso, p.Resumen, p.Filas.Select(f => new FilaPlanillaImpresa(f.Fechas, f.Noches.ToString(Formatos.Cultura),
            f.Huesped, f.Personas, f.Telefono, f.Codigo, f.CodigoEnviado, f.TextoTasa, f.EnlaceEnviado, f.PastillaCobro, f.Hora, f.Notas, f.EnCurso, f.Finalizada, f.Anulada, f.EsHueco)).ToList())).ToList();
        var rango = _rango switch { RangoPlanning.PorAtender => "por atender", RangoPlanning.MesEnCurso => $"de {TextoRangoMes.ToLower(Formatos.Cultura)}", _ => $"de {_ejercicio}" };
        var html = ImpresionPlanilla.Html("Planilla de reservas", $"Reservas {rango}{(_soloConTareas ? " con algo por hacer" : "")} · impresa el {Formatos.Fecha(DateTime.Now)} a las {DateTime.Now:HH:mm}", pisos);
        await _listado.ImprimirPlanillaAsync(html);
    }
}
