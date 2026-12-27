using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using ProConta.Inicio.Bloques;
using ProConta.Inicio.Salud;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Graficos;
using ProConta.UI.Base.Modelos;

namespace ProConta.Inicio.UI;

/// <summary>Fila de la tabla de ocupación por alojamiento.</summary>
public sealed record FilaOcupacionVM(string Alojamiento, string Noches, string Ocupacion, string Comparado, string Variacion, Tono Tono, string Ayuda,
    decimal? Porcentaje, decimal? PorcentajeComparado, bool Total = false);

/// <summary>Un chat del bloque «WhatsApp sin leer»: quién, extracto, hace cuánto e insignia; al pulsarlo abre la conversación.</summary>
public sealed record FilaWhatsAppInicioVM(string Nombre, string Iniciales, string Extracto, string Hace, string Insignia, bool SinAsignar, string Ayuda, ICommand Abrir);

/// <summary>Una reserva del bloque «Mensajes de Avaibook»: huésped, piso y fechas, extracto, hace cuánto e insignia; al pulsarla abre sus mensajes.</summary>
public sealed record FilaAvaibookInicioVM(string Nombre, string Reserva, string Extracto, string Hace, string Insignia, string Ayuda, ICommand Abrir);

/// <summary>Una fecha de la agenda.</summary>
public sealed record EntradaAgendaVM(string Dia, string Texto, string? Importe, string Ayuda, bool PuedeAbrir, ICommand? Abrir, DateTime Fecha, decimal? ImporteValor)
{
    public bool HayImporte => Importe is not null;

    /// <summary>La tarea, si la entrada es una (docs/tareas.md): tiene su menú contextual y enseña su estado y a qué está vinculada.</summary>
    public ProConta.Tareas.Tarea? Tarea { get; init; }
    public string? EstadoTarea { get; init; }
    public bool Vencida { get; init; }
    public string? Vinculo => Tarea?.Vinculo?.Nombre;
}

/// <summary>
/// Bloques «Ocupación turística» y «Agenda» de Inicio (pantalla-de-inicio, fase 4). Se cargan aparte de los indicadores; un fallo
/// en uno se queda en su bloque con la causa, sin tapar el resto de la pantalla.
/// </summary>
public sealed class BloquesFase4VM : ModeloVista
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private static readonly string[] Meses = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];
    private static readonly string[] MesesLargos = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];
    private static readonly string[] DiasSemana = ["dom", "lun", "mar", "mié", "jue", "vie", "sáb"];

    private readonly ServicioBloques _servicio;
    private readonly ContextoInicio _ctx;
    private readonly AccionesInicio _acciones;
    private int _carga;

    public BloquesFase4VM(ServicioBloques servicio, ContextoInicio contexto, AccionesInicio acciones)
    {
        _servicio = servicio;
        _ctx = contexto;
        _acciones = acciones;
    }

    // ------------------------------------------------------------ ocupación

    private bool _hayOcupacion;
    /// <summary>La sociedad tiene reservas: sin ninguna, el bloque no aparece.</summary>
    public bool HayOcupacion { get => _hayOcupacion; private set => Fijar(ref _hayOcupacion, value); }

    private DatosGrafico? _datosOcupacion;
    public DatosGrafico? DatosOcupacion { get => _datosOcupacion; private set => Fijar(ref _datosOcupacion, value); }
    public ObservableCollection<ElementoLeyenda> LeyendaOcupacion { get; } = [];
    public ObservableCollection<FilaOcupacionVM> FilasOcupacion { get; } = [];
    private string _textoOcupacion = "";
    public string TextoOcupacion { get => _textoOcupacion; private set => Fijar(ref _textoOcupacion, value); }
    private string? _notaOcupacion;
    public string? NotaOcupacion { get => _notaOcupacion; private set => Fijar(ref _notaOcupacion, value); }
    private string? _errorOcupacion;
    public string? ErrorOcupacion { get => _errorOcupacion; private set => Fijar(ref _errorOcupacion, value); }
    private string _cabeceraComparado = "Comparado";
    public string CabeceraComparado { get => _cabeceraComparado; private set => Fijar(ref _cabeceraComparado, value); }
    public PanelOcupacion? Ocupacion { get; private set; }

    // ------------------------------------------------------------ agenda

    public ObservableCollection<EntradaAgendaVM> Agenda { get; } = [];
    private string? _sinAgenda;
    public string? SinAgenda { get => _sinAgenda; private set => Fijar(ref _sinAgenda, value); }
    private string _textoAgenda = $"próximos {CalculoAgenda.Dias} días";
    public string TextoAgenda { get => _textoAgenda; private set => Fijar(ref _textoAgenda, value); }
    private bool _cargandoAgenda = true;
    public bool CargandoAgenda { get => _cargandoAgenda; private set => Fijar(ref _cargandoAgenda, value); }

    // ------------------------------------------------------------ certificado de la empresa

    private EstadoCertificado? _certificado;
    /// <summary>Etiqueta fija de la cabecera con el certificado de la empresa y su caducidad (contabilidad/modelos-tributarios/presentacion/aviso-certificado).</summary>
    public EstadoCertificado? Certificado { get => _certificado; private set { if (Fijar(ref _certificado, value)) Avisar(nameof(HayCertificado)); } }
    public bool HayCertificado => Certificado is not null;

    /// <summary>Abre Configuración › Parámetros y tablas › Empresas › «Certificado digital».</summary>
    public ICommand AbrirCertificadoCommand => _abrirCertificado ??= new ComandoDelegado(() => _acciones.AbrirParametros?.Invoke("sociedades"), () => _acciones.AbrirParametros is not null);
    private ICommand? _abrirCertificado;

    // ------------------------------------------------------------ revisiones de renta IPC/IRAV

    private ResumenRevisionesInicio? _revisiones;
    /// <summary>Tarjeta «Revisiones de renta IPC/IRAV» (facturacion/contratos 2026-12-04 19:12): solo si hay alguna por avisar.</summary>
    public ResumenRevisionesInicio? Revisiones
    {
        get => _revisiones;
        private set { if (Fijar(ref _revisiones, value)) Avisar(nameof(HayRevisiones), nameof(TituloRevisiones), nameof(NotaRevisiones)); }
    }
    public bool HayRevisiones => Revisiones is { PorAvisar: > 0 };
    public string TituloRevisiones => Revisiones is null ? "" : $"{Revisiones.PorAvisar} por avisar";
    public string? NotaRevisiones => Revisiones is { FueraDePlazo: > 0 } r ? $"{r.FueraDePlazo} con el plazo de aviso pasado: avísalas igualmente o aplázalas un mes." : null;

    /// <summary>Abre Facturación › Revisiones IPC/IRAV.</summary>
    public ICommand AbrirRevisionesCommand => _abrirRevisiones ??= new ComandoDelegado(() => _acciones.AbrirRevisionesRenta?.Invoke(), () => _acciones.AbrirRevisionesRenta is not null);
    private ICommand? _abrirRevisiones;

    /// <summary>Vuelve a leer la tarjeta de revisiones (al cambiar una revisión en otra pantalla).</summary>
    public async Task RevisionesAsync()
    {
        if (_acciones.LeerRevisionesRenta is null) return;
        try
        {
            Revisiones = await _acciones.LeerRevisionesRenta();
        }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException)
        {
            // La tarjeta es un aviso: si falla, Inicio sigue y se lee en el próximo «Actualizar».
            Revisiones = null;
        }
    }

    // ------------------------------------------------------------ WhatsApp sin leer

    /// <summary>Chats con mensajes sin leer (integraciones/whatsapp E4): bloque propio, no un aviso de salud, porque un mensaje recibido pide
    /// contestar en minutos y un aviso contable puede esperar días.</summary>
    public ObservableCollection<FilaWhatsAppInicioVM> ChatsWhatsApp { get; } = [];
    private bool _hayWhatsApp;
    public bool HayWhatsApp { get => _hayWhatsApp; private set => Fijar(ref _hayWhatsApp, value); }
    private string _tituloWhatsApp = "";
    public string TituloWhatsApp { get => _tituloWhatsApp; private set => Fijar(ref _tituloWhatsApp, value); }
    private string? _masWhatsApp;
    /// <summary>«… y 3 chats más» cuando hay más de los que caben.</summary>
    public string? MasWhatsApp { get => _masWhatsApp; private set => Fijar(ref _masWhatsApp, value); }

    /// <summary>Abre Correo › WhatsApp con el filtro «No leídos».</summary>
    public ICommand AbrirWhatsAppCommand => _abrirWhatsApp ??= new ComandoDelegado(() => _acciones.AbrirWhatsApp?.Invoke(), () => _acciones.AbrirWhatsApp is not null);
    private ICommand? _abrirWhatsApp;

    /// <summary>Máximo de chats que enseña el bloque; el resto se ve en la pantalla de WhatsApp.</summary>
    public const int MaxChatsWhatsApp = 6;

    /// <summary>Vuelve a leer los chats sin leer (al abrir Inicio, con «Actualizar» y tras cada recogida del intermediario).</summary>
    public async Task WhatsAppAsync(DateTime? ahora = null)
    {
        if (_acciones.LeerWhatsAppSinLeer is null) return;
        IReadOnlyList<ChatWhatsAppInicio>? chats;
        try { chats = await _acciones.LeerWhatsAppSinLeer(); }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException) { chats = null; }
        AplicarWhatsApp(chats ?? [], ahora ?? DateTime.Now);
    }

    internal void AplicarWhatsApp(IReadOnlyList<ChatWhatsAppInicio> chats, DateTime ahora)
    {
        ChatsWhatsApp.Clear();
        foreach (var c in chats.OrderByDescending(c => c.Fecha).Take(MaxChatsWhatsApp))
        {
            var movil = c.Movil;
            ChatsWhatsApp.Add(new FilaWhatsAppInicioVM(c.Nombre, Iniciales(c.Nombre), c.Extracto, Hace(c.Fecha, ahora), c.NoVistos > 99 ? "99+" : c.NoVistos.ToString(Es),
                c.SinAsignar, $"{c.Nombre}: {c.NoVistos} sin leer, el último {c.Fecha.ToString("dd/MM/yyyy HH:mm", Es)}." +
                (c.SinAsignar ? " El móvil no está asignado a ningún tercero ni reserva." : "") + " Pulsa para abrir la conversación.",
                new ComandoDelegado(() => _acciones.AbrirChatWhatsApp?.Invoke(movil), () => _acciones.AbrirChatWhatsApp is not null)));
        }
        var mensajes = chats.Sum(c => c.NoVistos);
        TituloWhatsApp = chats.Count == 0 ? "" : $"{mensajes} {(mensajes == 1 ? "mensaje" : "mensajes")} en {chats.Count} {(chats.Count == 1 ? "chat" : "chats")}";
        MasWhatsApp = chats.Count > MaxChatsWhatsApp ? $"… y {chats.Count - MaxChatsWhatsApp} {(chats.Count - MaxChatsWhatsApp == 1 ? "chat más" : "chats más")} en la pantalla de WhatsApp." : null;
        HayWhatsApp = chats.Count > 0;
    }

    /// <summary>«ahora», «hace 5 min», «hace 3 h», «ayer 18:20» o la fecha.</summary>
    internal static string Hace(DateTime fecha, DateTime ahora)
    {
        var d = ahora - fecha;
        if (d < TimeSpan.FromMinutes(1)) return "ahora";
        if (d < TimeSpan.FromHours(1)) return $"hace {(int)d.TotalMinutes} min";
        if (fecha.Date == ahora.Date) return $"hace {(int)d.TotalHours} h";
        if (fecha.Date == ahora.Date.AddDays(-1)) return $"ayer {fecha.ToString("HH:mm", Es)}";
        return fecha.ToString("dd/MM HH:mm", Es);
    }

    internal static string Iniciales(string nombre)
    {
        if (nombre.StartsWith('+')) return "#";
        var partes = nombre.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries).Where(p => char.IsLetter(p[0])).Take(2).ToList();
        return partes.Count == 0 ? "?" : string.Concat(partes.Select(p => char.ToUpper(p[0], Es)));
    }

    // ------------------------------------------------------------ Mensajes de Avaibook

    /// <summary>Reservas con mensajes del huésped sin ver en Avaibook (integraciones/whatsapp E5), las de mensaje más reciente primero.</summary>
    public ObservableCollection<FilaAvaibookInicioVM> MensajesAvaibook { get; } = [];
    private bool _hayAvaibook;
    public bool HayAvaibook { get => _hayAvaibook; private set => Fijar(ref _hayAvaibook, value); }
    private string _tituloAvaibook = "";
    public string TituloAvaibook { get => _tituloAvaibook; private set => Fijar(ref _tituloAvaibook, value); }
    private string? _masAvaibook;
    public string? MasAvaibook { get => _masAvaibook; private set => Fijar(ref _masAvaibook, value); }

    /// <summary>Máximo de reservas que enseña el bloque.</summary>
    public const int MaxReservasAvaibook = 6;

    /// <summary>Vuelve a leer lo guardado (al abrir Inicio, con «Actualizar», tras cada lectura de Avaibook y al ver los mensajes de una reserva).</summary>
    public async Task AvaibookAsync(DateTime? ahora = null)
    {
        if (_acciones.LeerMensajesAvaibook is null) return;
        IReadOnlyList<MensajeAvaibookInicio>? mensajes;
        try { mensajes = await _acciones.LeerMensajesAvaibook(); }
        catch (Exception ex) when (ex is Datos.Persistencia.ExcepcionDatos or InvalidOperationException) { mensajes = null; }
        AplicarAvaibook(mensajes ?? [], ahora ?? DateTime.Now);
    }

    internal void AplicarAvaibook(IReadOnlyList<MensajeAvaibookInicio> reservas, DateTime ahora)
    {
        MensajesAvaibook.Clear();
        foreach (var r in reservas.OrderByDescending(r => r.Fecha).Take(MaxReservasAvaibook))
        {
            var id = r.IdReserva;
            var fechas = r.Entrada.ToString("dd/MM", Es) + (r.Salida is DateTime s ? $"–{s.ToString("dd/MM", Es)}" : "");
            var reserva = string.IsNullOrWhiteSpace(r.Piso) ? fechas : $"{r.Piso} · {fechas}";
            MensajesAvaibook.Add(new FilaAvaibookInicioVM(r.Huesped, reserva, r.Extracto, Hace(r.Fecha, ahora), r.NoVistos > 99 ? "99+" : r.NoVistos.ToString(Es),
                $"{r.Huesped} ({reserva}): {r.NoVistos} sin ver, el último {r.Fecha.ToString("dd/MM/yyyy HH:mm", Es)}. Pulsa para abrir los mensajes de la reserva.",
                new ComandoDelegado(() => _acciones.AbrirMensajesReserva?.Invoke(id), () => _acciones.AbrirMensajesReserva is not null)));
        }
        var mensajes = reservas.Sum(r => r.NoVistos);
        TituloAvaibook = reservas.Count == 0 ? "" : $"{mensajes} {(mensajes == 1 ? "mensaje" : "mensajes")} en {reservas.Count} {(reservas.Count == 1 ? "reserva" : "reservas")}";
        MasAvaibook = reservas.Count > MaxReservasAvaibook ? $"… y {reservas.Count - MaxReservasAvaibook} {(reservas.Count - MaxReservasAvaibook == 1 ? "reserva más" : "reservas más")}." : null;
        HayAvaibook = reservas.Count > 0;
    }

    // ------------------------------------------------------------ carga

    /// <summary>Carga los dos bloques (al abrir Inicio y con «Actualizar», que antes olvida lo leído).</summary>
    public async Task CargarAsync(int? comparado, bool releer = false)
    {
        var mia = ++_carga;
        if (releer) _servicio.Olvidar();
        var ocupacion = OcupacionAsync(comparado, mia);
        var certificado = CertificadoAsync(mia);
        await RevisionesAsync();
        await WhatsAppAsync();
        await AvaibookAsync();
        await AgendaAsync(mia);
        await ocupacion;
        await certificado;
    }

    /// <summary>Vuelve a leer solo la agenda (al marcar el impuesto turístico como presentado en su pantalla).</summary>
    public Task AgendaAsync() => AgendaAsync(_carga);

    /// <summary>Cambia el ejercicio comparado de la ocupación (no vuelve a leer la BD).</summary>
    public Task CompararAsync(int? comparado) => OcupacionAsync(comparado, _carga);

    private async Task OcupacionAsync(int? comparado, int mia)
    {
        try
        {
            var p = await Task.Run(() => _servicio.OcupacionAsync(_ctx.IdSociedad, _ctx.Ejercicio, comparado));
            if (mia != _carga) return;
            ErrorOcupacion = null;
            Aplicar(p);
        }
        catch (Exception ex) when (mia == _carga)
        {
            HayOcupacion = true;
            DatosOcupacion = null;
            FilasOcupacion.Clear();
            ErrorOcupacion = Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido calcular la ocupación; el resto de Inicio no se ve afectado.", "Puede que la base de datos no esté disponible en este momento (red o disco) o que otro programa la tenga bloqueada.",
                "Pulsa «Actualizar» para reintentarlo.");
        }
    }

    private async Task AgendaAsync(int mia)
    {
        CargandoAgenda = true;
        try
        {
            var entradas = await Task.Run(() => _servicio.AgendaAsync(_ctx.IdSociedad));
            if (mia != _carga) return;
            AplicarAgenda(entradas);
        }
        catch (Exception ex) when (mia == _carga)
        {
            Agenda.Clear();
            SinAgenda = Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer la agenda.", "Puede que la base de datos no esté disponible en este momento (red o disco) o que otro programa la tenga bloqueada.", "Pulsa «Actualizar» para reintentarlo.");
        }
        finally
        {
            if (mia == _carga) CargandoAgenda = false;
        }
    }

    private async Task CertificadoAsync(int mia)
    {
        try
        {
            var e = await Task.Run(() => _servicio.CertificadoAsync(_ctx.IdSociedad));
            if (mia == _carga) Certificado = e;
        }
        catch (Exception ex) when (mia == _carga)
        {
            Certificado = new EstadoCertificado(SemaforoCertificado.Gris, "Certificado: no se ha podido leer",
                Datos.Persistencia.ErrorDeExcepcion.Texto(ex, "No he podido leer el certificado de la empresa.",
                    "Puede que la base de datos no esté disponible en este momento o que el certificado guardado no se pueda abrir.",
                    "Pulsa «Actualizar» para reintentarlo, o haz clic para abrir Configuración › Parámetros y tablas › Empresas › «Certificado digital»."), null);
        }
    }

    private static string Pct(decimal? v) => v is decimal x ? x.ToString("0.0", Es) + " %" : "—";

    internal void Aplicar(PanelOcupacion? p)
    {
        Ocupacion = p;
        HayOcupacion = p is not null;
        FilasOcupacion.Clear();
        LeyendaOcupacion.Clear();
        if (p is null)
        {
            DatosOcupacion = null;
            return;
        }
        var anio = p.Actual.Ejercicio.ToString(Es);
        var corteMes = p.Corte.Month;
        var actual = Enumerable.Range(1, 12).Select(m => m <= p.UltimoMes ? p.Actual.Porcentaje(m) : null).ToList();
        var series = new List<SerieGrafico>();
        if (p.Comparado is { } c)
        {
            series.Add(new SerieGrafico(c.Ejercicio.ToString(Es), PaletaGraficos.Serie2, Enumerable.Range(1, 12).Select(c.Porcentaje).ToList()));
            LeyendaOcupacion.Add(new ElementoLeyenda(c.Ejercicio.ToString(Es), PaletaGraficos.Serie2));
        }
        series.Add(new SerieGrafico(anio, PaletaGraficos.Serie1, actual));
        LeyendaOcupacion.Insert(0, new ElementoLeyenda(anio, PaletaGraficos.Serie1));
        DatosOcupacion = new DatosGrafico(Meses, series, i =>
        {
            var m = i + 1;
            var filas = new List<FilaTooltip>
            {
                new(anio, actual[i] is decimal a ? $"{Pct(a)} ({p.Actual.Ocupadas[i]} de {p.Actual.Disponibles[i]} noches)" : "—", PaletaGraficos.Serie1),
            };
            if (p.Comparado is { } cc)
                filas.Add(new FilaTooltip(cc.Ejercicio.ToString(Es), cc.Porcentaje(m) is decimal b ? $"{Pct(b)} ({cc.Ocupadas[i]} de {cc.Disponibles[i]} noches)" : "—", PaletaGraficos.Serie2));
            var titulo = MesesLargos[i] + (p.Corte.Year == p.Actual.Ejercicio && m == corteMes ? " (con las reservas ya hechas hasta fin de mes)"
                : p.Corte.Year == p.Actual.Ejercicio && m > corteMes ? " (reservas ya hechas)" : "");
            return new ContenidoTooltip(titulo, filas);
        }, Minimo: 0, Maximo: 100, Descripcion: "Ocupación turística por mes");

        CabeceraComparado = p.Comparado is { } cmp ? cmp.Ejercicio.ToString(Es) : "Comparado";
        var hasta = $"{p.Corte:dd/MM}";
        foreach (var a in p.Alojamientos.Append(p.Total))
        {
            var total = ReferenceEquals(a, p.Total);
            var sinPiso = a.Nombre == CalculoOcupacion.SinAlojamiento;
            var dif = a.Porcentaje is decimal x && a.PorcentajeComparado is decimal y ? x - y : (decimal?)null;
            FilasOcupacion.Add(new FilaOcupacionVM(a.Nombre, a.Ocupadas.ToString("#,##0", Es), sinPiso ? "—" : Pct(a.Porcentaje),
                p.Comparado is null ? "—" : sinPiso ? (a.OcupadasComparado ?? 0).ToString("#,##0", Es) + " noches" : Pct(a.PorcentajeComparado),
                dif is decimal d ? (d >= 0 ? "▲ " : "▼ ") + Math.Abs(d).ToString("0.0", Es) + " p." : "", dif is null or 0 ? Tono.Neutro : dif > 0 ? Tono.Bueno : Tono.Malo,
                sinPiso
                    ? $"Noches de reservas sin piso asignado (las del ERP, donde el piso es texto libre en las notas): suman al total, pero no se pueden repartir por alojamiento. Del 1/1 al {hasta}."
                    : total
                        ? $"Todas las noches ocupadas del 1/1 al {hasta} entre las noches disponibles de los {p.Alojados} alojamientos" + (p.Comparado is null ? "." : ", frente al mismo periodo del comparado.")
                        : $"{a.Nombre}: {a.Ocupadas} noches ocupadas de {a.Disponibles} disponibles del 1/1 al {hasta}" + (a.PorcentajeComparado is decimal pc ? $"; {Pct(pc)} en el comparado a la misma fecha."
                            : p.Comparado is null ? "." : ". El comparado tiene reservas sin piso asignado, así que no se puede dar su ocupación por piso (sí la del total)."),
                a.Porcentaje, a.PorcentajeComparado, total));
        }
        TextoOcupacion = $"noches ocupadas / disponibles, del 1/1 al {hasta} y por mes";
        var sinAloj = p.Alojamientos.FirstOrDefault(a => a.Nombre == CalculoOcupacion.SinAlojamiento);
        NotaOcupacion = sinAloj is null ? null
            : "Las reservas del ERP no tienen piso asignado (está en sus notas): cuentan en el total y en el gráfico, pero no en la ocupación de cada piso, que sale más baja; " +
              "si el comparado las tiene, su ocupación por piso no se da.";
    }

    internal void AplicarAgenda(IReadOnlyList<EntradaAgenda> entradas)
    {
        Agenda.Clear();
        foreach (var e in entradas)
        {
            if (e.Tarea is { } t) { Agenda.Add(EntradaTarea(e, t)); continue; }
            var accion = Accion(e.Destino);
            var dia = $"{DiasSemana[(int)e.Fecha.DayOfWeek]} {e.Fecha:dd/MM}";
            Agenda.Add(new EntradaAgendaVM(dia, e.Texto, e.Importe is decimal i ? CalendarioFiscal.Imp(i) : null,
                $"{e.Fecha:dd/MM/yyyy}: {e.Detalle} " + (accion is null ? $"La pantalla ({e.Destino.Nombre}) aún no existe en ProContaVF." : $"Doble clic: abre {e.Destino.Nombre}."),
                accion is not null, accion is null ? null : new ComandoDelegado(accion), e.Fecha, e.Importe));
        }
        var programadas = entradas.Where(e => e.Tipo == TipoAgenda.Programadas).Sum(e => e.Importe ?? 0);
        SinAgenda = entradas.Count == 0 ? $"Nada en los próximos {CalculoAgenda.Dias} días." : null;
        TextoAgenda = $"próximos {CalculoAgenda.Dias} días" + (programadas != 0 ? $" · programadas {CalendarioFiscal.Imp(programadas)}" : "") +
            Agenda.Count(e => e.Vencida) switch { 0 => "", 1 => " · 1 tarea vencida", var n => $" · {n} tareas vencidas" };
    }

    private EntradaAgendaVM EntradaTarea(EntradaAgenda e, ProConta.Tareas.Tarea t)
    {
        var hoy = _servicio.Hoy;
        var vencida = t.Estado(hoy) == ProConta.Tareas.EstadoTarea.Vencida;
        var abrir = _acciones.AbrirTarea;
        return new EntradaAgendaVM($"{DiasSemana[(int)e.Fecha.DayOfWeek]} {e.Fecha:dd/MM}" + (e.Fecha.Year != hoy.Year ? $"/{e.Fecha:yy}" : ""), e.Texto, null,
            $"{e.Fecha:dd/MM/yyyy}: {e.Detalle} Doble clic: abre la tarea. Clic derecho: marcarla como hecha o aplazarla.",
            abrir is not null, abrir is null ? null : new ComandoDelegado(() => abrir(t)), e.Fecha, null)
        {
            Tarea = t, Vencida = vencida, EstadoTarea = (vencida ? "✕ " : "! ") + ProConta.Tareas.ReglasTareas.TextoEstado(t, hoy),
        };
    }

    /// <summary>Menú contextual de una tarea de la agenda; null si no hay tareas en el programa.</summary>
    internal System.Windows.Controls.ContextMenu? MenuTarea(ProConta.Tareas.Tarea t) => _acciones.MenuTarea?.Invoke(t);

    private Action? Accion(DestinoSalud d) => d.Pantalla switch
    {
        PantallaSalud.Programadas => _acciones.AbrirProgramadas,
        PantallaSalud.ModelosTributarios => _acciones.AbrirModelosTributarios is { } m ? () => m(d.Modelo, d.Periodo) : null,
        PantallaSalud.VentasPorFacturar => _acciones.AbrirVentas,
        PantallaSalud.Ejercicios => _acciones.AbrirParametros is { } p ? () => p("ejercicios") : null,
        PantallaSalud.ImpuestoTuristico => _acciones.AbrirImpuestoTuristico is { } it ? () => it(d.Periodo) : null,
        _ => null,
    };
}
