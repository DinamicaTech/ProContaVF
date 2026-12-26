using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ProConta.Facturacion.Ventas;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Una opción de un desplegable de la pestaña: una cerradura o todas (Id null).</summary>
public sealed record OpcionCerraduraVM(string? Id, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>La tarjeta de una cerradura vinculada: estado, conexión, puerta, batería, teclado, última actividad, ajustes y firmware.</summary>
public sealed class TarjetaCerraduraVM : ModeloVista
{
    private bool _seleccionada;

    internal TarjetaCerraduraVM(CerradurasVentasVM padre, CerraduraGuardada c, string piso, Brush color, int autorizaciones)
    {
        Padre = padre;
        Datos = c;
        Piso = piso;
        Color = color;
        Autorizaciones = autorizaciones;
    }

    public CerradurasVentasVM Padre { get; }
    public CerraduraGuardada Datos { get; }
    public string Nombre => Datos.Nombre;
    public string Piso { get; }
    public Brush Color { get; }
    public int Autorizaciones { get; }
    public string AyudaNombre => $"Cerradura «{Datos.Nombre}» de Nuki, vinculada al piso {Piso}: sus reservas reciben el código en ella";

    public bool SinLeer => Datos.FechaEstado is null;
    public string TextoEstado => ServicioCerradurasNuki.TextoEstado(Datos.Estado);
    public bool Abierta => ServicioCerradurasNuki.EstaAbierta(Datos.Estado);
    public string AyudaEstado => SinLeer ? "Aún no se ha leído de Nuki" : Abierta
        ? "La cerradura estaba abierta en la última lectura. El programa no abre ni cierra a distancia: ciérrala con la aplicación de Nuki o en el piso"
        : $"Cómo estaba la cerradura en la última lectura ({Formatos.Fecha(Datos.FechaEstado!.Value)} a las {Datos.FechaEstado:HH:mm})";
    public bool EnLinea => Datos.EnLinea;
    public string TextoConexion => SinLeer ? "Sin leer" : Datos.EnLinea ? "En línea" : "Sin conexión";
    public string AyudaConexion => SinLeer ? "Aún no se ha leído de Nuki"
        : Datos.EnLinea ? "Conectada a internet (wifi o Bridge): los cambios de códigos le llegan enseguida"
        : $"Sin conexión con Nuki{(Datos.SinConexionDesde is DateTime d ? $" desde el {Formatos.Fecha(d)} a las {d:HH:mm}" : "")}: los cambios de códigos no le llegan hasta que vuelva. Mira la wifi del piso o el Bridge";
    public string Puerta => ServicioCerradurasNuki.TextoPuerta(Datos.Puerta);
    public double AnchoBateria => Datos.Bateria is int b ? Math.Max(2, 28.0 * b / 100) : 0;
    public bool BateriaBaja => Datos.BateriaCritica || Datos.Bateria is < ServicioCerradurasNuki.BateriaBaja;
    public string TextoBateria => Datos.Bateria is int b ? $"{b} %{(BateriaBaja ? " · cámbiala pronto" : "")}" : Datos.BateriaCritica ? "Crítica · cámbiala pronto" : "Sin dato";
    public string AyudaBateria => BateriaBaja ? $"Batería por debajo del {ServicioCerradurasNuki.BateriaBaja} % o crítica según Nuki: cámbiala o cárgala pronto (Inicio también lo avisa)"
        : "Carga de la batería de la cerradura en la última lectura";
    public bool TecladoBajo => Datos.TecladoBateriaCritica;
    public string TextoTeclado => !Datos.Teclado ? "Sin Keypad emparejado" : Datos.TecladoBateriaCritica ? "Pilas bajas: cámbialas" : "Pilas bien";
    public string AyudaTeclado => !Datos.Teclado ? "La cerradura no tiene el teclado emparejado: no admite códigos. Emparéjalo desde la aplicación de Nuki"
        : Datos.TecladoBateriaCritica ? "Nuki dice que las pilas del teclado están a punto de acabarse: sin ellas los huéspedes no pueden marcar su código" : "Las pilas del teclado están bien según Nuki";
    public string UltimaActividad => Datos.UltimaActividad ?? "—";
    public string Ajustes => string.Join(" · ", new[] { Datos.Ajustes, Datos.Firmware is { } f ? $"firmware {f}" : null }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } t ? t : "—";
    public string TextoAutorizaciones => $"{Autorizaciones} de {ServicioNuki.MaximoAutorizaciones} autorizaciones";

    public bool Seleccionada { get => _seleccionada; set => Fijar(ref _seleccionada, value); }
}

/// <summary>Una fila de la tabla de códigos: un código (autorización) de una cerradura con su reserva, su vigencia y su estado.</summary>
public sealed class FilaCodigoNukiVM : ModeloVista
{
    private bool _ver;

    internal FilaCodigoNukiVM(CodigoCerradura c, Brush color)
    {
        Datos = c;
        Color = color;
        VerCodigoCommand = new ComandoDelegado(() => { _ver = !_ver; Avisar(nameof(Codigo), nameof(TextoVer), nameof(AyudaVer)); }, () => Oculto);
    }

    public CodigoCerradura Datos { get; }
    private AutorizacionNuki A => Datos.Autorizacion;
    public Brush Color { get; }
    public string Cerradura => Datos.Cerradura.Nombre;
    public string Nombre => A.Nombre?.Trim() ?? "—";
    public string Tipo => ServicioCerradurasNuki.TextoTipo(A.Tipo);
    public bool TieneCodigo => !string.IsNullOrWhiteSpace(A.Codigo);

    /// <summary>Los códigos que no son de una reserva (limpieza, propietario…) salen tapados hasta pulsar «ver».</summary>
    public bool Oculto => TieneCodigo && Datos.Reserva is null;
    public string Codigo => !TieneCodigo ? "" : Oculto && !_ver ? "••• •••" : A.Codigo!.Length == 6 ? $"{A.Codigo[..3]} {A.Codigo[3..]}" : A.Codigo!;
    public string TextoVer => _ver ? "tapar" : "ver";
    public string AyudaVer => _ver ? "Vuelve a tapar el código" : "Enseña el código, que no es de ninguna reserva";
    public string AyudaCodigo => !TieneCodigo ? "Esta autorización no es un código del teclado" : Datos.Reserva is null
        ? "Código que no es de ninguna reserva: sale tapado; pulsa «ver» para verlo o «Copiar el código» en el menú" : "Código de la reserva, el que se envía al huésped";
    public string Desde => Fecha(A.DesdeUtc) ?? "—";
    public string Hasta => A.HastaUtc is null ? "sin fin" : Fecha(A.HastaUtc)!;
    public string AyudaVigencia => string.Join(" · ", new[]
    {
        A.DiasSemana is ClienteNukiHttp.TodosLosDias or 0 ? "todos los días" : A.DiasSemana == ServicioCerradurasNuki.LunesAViernes ? "de lunes a viernes" : "algunos días de la semana",
        A.DesdeMinutos == 0 && A.HastaMinutos == 0 ? "a cualquier hora" : $"de {A.DesdeMinutos / 60:00}:{A.DesdeMinutos % 60:00} a {A.HastaMinutos / 60:00}:{A.HastaMinutos % 60:00}",
        "hora de Madrid",
    });
    public string Reserva => Datos.Reserva is { } v ? ServicioCerradurasNuki.NombreReserva(v) : "sin reserva";
    public bool SinReserva => Datos.Reserva is null;
    public bool Activa => A.Activa;
    public string TextoEstado => Datos.Estado switch
    {
        EstadoCodigoNuki.EnCurso => "En curso",
        EstadoCodigoNuki.Futuro => "Futuro",
        EstadoCodigoNuki.Permanente => "Permanente",
        _ => "Caducado",
    } + (A.Activa ? "" : " · desactivado");
    public string AyudaEstado => (Datos.Estado switch
    {
        EstadoCodigoNuki.EnCurso => "Vale ahora mismo.",
        EstadoCodigoNuki.Futuro => "Aún no vale: empieza en su fecha «desde».",
        EstadoCodigoNuki.Permanente => "Vale sin fecha de fin.",
        _ => "Ya no vale: su fecha «hasta» ha pasado. Sigue ocupando sitio en la cerradura hasta que se borra («Borrar caducados»).",
    }) + (A.Activa ? "" : " Está desactivado: sigue en Nuki pero no abre.");
    public Brush FondoEstado => !A.Activa || Datos.Estado is EstadoCodigoNuki.Caducado or EstadoCodigoNuki.Permanente ? PincelesNuki.GrisSuave
        : Datos.Estado == EstadoCodigoNuki.EnCurso ? FilaPlanningVM.Colores.VerdeSuave : FilaPlanningVM.Colores.AzulSuave;
    public Brush TintaEstado => !A.Activa || Datos.Estado is EstadoCodigoNuki.Caducado or EstadoCodigoNuki.Permanente ? PincelesNuki.Gris
        : Datos.Estado == EstadoCodigoNuki.EnCurso ? FilaPlanningVM.Colores.Verde : FilaPlanningVM.Colores.Azul;
    public bool Caducado => Datos.Estado == EstadoCodigoNuki.Caducado;
    public string UltimoUso => A.UltimoUsoUtc is DateTime u ? ServicioNuki.AMadrid(u).ToString("dd/MM/yyyy HH:mm", Formatos.Cultura) : "—";

    public ICommand VerCodigoCommand { get; }

    private static string? Fecha(DateTime? utc) => utc is DateTime d ? ServicioNuki.AMadrid(d).ToString("dd/MM/yyyy HH:mm", Formatos.Cultura) : null;
}

/// <summary>Una fila del registro de accesos: cuándo, en qué cerradura, qué, cómo, quién y de qué reserva; «llegada» en el primer uso del código del huésped.</summary>
public sealed class FilaRegistroNukiVM
{
    internal FilaRegistroNukiVM(AccesoCerradura a, Brush color)
    {
        Datos = a;
        Color = color;
    }

    public AccesoCerradura Datos { get; }
    public Brush Color { get; }
    public string Fecha => ServicioNuki.AMadrid(Datos.Registro.FechaUtc).ToString("dd/MM/yyyy HH:mm", Formatos.Cultura);
    public string Cerradura => Datos.Cerradura.Nombre;
    public string Accion => ServicioCerradurasNuki.TextoAccion(Datos.Registro.Accion) + (ServicioCerradurasNuki.TextoResultado(Datos.Registro.Resultado) is { Length: > 0 } t ? $" ({t})" : "");
    public string Como => ServicioCerradurasNuki.TextoDisparador(Datos.Registro.Disparador);
    public string Quien => Datos.Registro.Nombre is { Length: > 0 } n ? n : Datos.Autorizacion?.Nombre?.Trim() ?? "—";
    public string Reserva => Datos.Reserva is { } v ? ServicioCerradurasNuki.NombreReserva(v) : "";
    public bool Llegada => Datos.Llegada;
    public bool EsTeclado => Datos.Registro.Disparador == 255;
    public bool EsHuesped => Datos.Reserva is not null;
    public bool Fallido => !ServicioCerradurasNuki.EsUso(Datos.Registro) && Datos.Registro.Resultado != 0;
}

internal static class PincelesNuki
{
    private static Brush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static readonly Brush Gris = B("#646A78");
    public static readonly Brush GrisSuave = B("#EEF0F3");
    public static readonly IReadOnlyList<Brush> Cerraduras = [B("#1D5C8C"), B("#D9622B"), B("#1E6B45"), B("#5B3F86"), B("#8A4410")];
}

/// <summary>
/// Pestaña «Cerraduras» de Ventas por facturar (integraciones/nuki/gestion-cerraduras, maqueta v2): una tarjeta por cerradura vinculada con su estado y su
/// batería, la tabla de códigos de acceso (con su reserva, vigencia, estado y último uso; menú contextual con copiar, ver la reserva, cambiar fechas, activar o
/// desactivar, enviar al huésped y borrar) y el registro de accesos, con la marca «llegada» en el primer uso del código de cada reserva. En la cabecera,
/// «Actualizar de Nuki», «Nuevo código…» y «Borrar caducados». Se lee de Nuki al abrir la pestaña (si hace más de 30 s de la última lectura) y con «Actualizar
/// de Nuki»; nunca abre ni cierra a distancia.
/// </summary>
public sealed class CerradurasVentasVM : ModeloVista
{
    private readonly ListadoVentasVM _listado;
    private readonly DispatcherTimer? _reloj;
    private PanelCerradurasNuki? _panel;
    private DateTime? _ultimaLectura;
    private bool _leyendo;
    private string _textoLeyendo = "";
    private string? _error;
    private string _filtroCodigos = "vig";
    private string _filtroRegistro = "";
    private OpcionCerraduraVM _cerraduraCodigos = Todas;
    private OpcionCerraduraVM _cerraduraRegistro = Todas;
    private FilaCodigoNukiVM? _seleccionado;
    private TarjetaCerraduraVM? _tarjeta;

    private static readonly OpcionCerraduraVM Todas = new(null, "Todas las cerraduras");

    internal CerradurasVentasVM(ListadoVentasVM listado)
    {
        _listado = listado;
        ActualizarCommand = new ComandoDelegado(() => _ = LeerAsync(forzar: true), () => PuedeLeer && SegundosParaLeer == 0);
        NuevoCodigoCommand = new ComandoDelegado(() => _ = NuevoCodigoAsync(), () => PuedeCambiar && Tarjetas.Any(t => t.Datos.Teclado));
        BorrarCaducadosCommand = new ComandoDelegado(() => _ = BorrarCaducadosAsync(), () => PuedeCambiar && _panel is not null && ServicioCerradurasNuki.Caducados(_panel).Count > 0);
        VerCodigosCommand = new ComandoDelegado(p => VerCodigos(p as TarjetaCerraduraVM ?? _tarjeta), p => (p as TarjetaCerraduraVM ?? _tarjeta) is not null);
        VerRegistroCommand = new ComandoDelegado(p => VerRegistro(p as TarjetaCerraduraVM ?? _tarjeta), p => (p as TarjetaCerraduraVM ?? _tarjeta) is not null);
        DesvincularCommand = new ComandoDelegado(p => _ = DesvincularAsync(p as TarjetaCerraduraVM ?? _tarjeta), p => _listado.PuedeEditarVentas && !_leyendo && (p as TarjetaCerraduraVM ?? _tarjeta) is not null);
        CopiarCodigoCommand = new ComandoDelegado(CopiarCodigo, () => _seleccionado is { TieneCodigo: true });
        VerReservaCommand = new ComandoDelegado(VerReserva, () => _seleccionado?.Datos.Reserva is { } v && _listado.Todas.Any(f => f.Id == v.IdVentaPorFacturar));
        CambiarFechasCommand = new ComandoDelegado(() => _ = CambiarFechasAsync(), () => PuedeCambiar && _seleccionado is not null);
        ActivarCommand = new ComandoDelegado(() => _ = ActivarAsync(), () => PuedeCambiar && _seleccionado is not null);
        EnviarCodigoCommand = new ComandoDelegado(EnviarCodigo, () => _seleccionado?.Datos.Reserva is not null && _listado.HayNuki);
        BorrarCodigoCommand = new ComandoDelegado(() => _ = BorrarCodigoAsync(), () => PuedeCambiar && _seleccionado is not null);
        if (System.Windows.Application.Current is not null)
        {
            // El «leído hace…» y el botón «Actualizar de Nuki» (que espera 30 s entre lecturas) se ponen al día solos.
            _reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _reloj.Tick += (_, _) =>
            {
                Avisar(nameof(TextoLeido), nameof(AyudaActualizar));
                CommandManager.InvalidateRequerySuggested();
            };
        }
    }

    private ServicioCerradurasNuki? Servicio => _listado.Modulo.Nuki?.Cerraduras;
    private bool PuedeLeer => Servicio is not null && !_leyendo;
    private bool PuedeCambiar => PuedeLeer && _listado.PuedeEditarVentas && _panel is not null;

    /// <summary>Segundos que faltan para poder volver a leer de Nuki (la API pide no sondear más de una vez cada 30 s).</summary>
    private int SegundosParaLeer => _ultimaLectura is DateTime u ? Math.Max(0, ServicioCerradurasNuki.SegundosEntreLecturas - (int)(DateTime.Now - u).TotalSeconds) : 0;

    // ---------- comandos ----------

    public ICommand ActualizarCommand { get; }
    public ICommand NuevoCodigoCommand { get; }
    public ICommand BorrarCaducadosCommand { get; }
    public ICommand VerCodigosCommand { get; }
    public ICommand VerRegistroCommand { get; }
    public ICommand DesvincularCommand { get; }
    public ICommand CopiarCodigoCommand { get; }
    public ICommand VerReservaCommand { get; }
    public ICommand CambiarFechasCommand { get; }
    public ICommand ActivarCommand { get; }
    public ICommand EnviarCodigoCommand { get; }
    public ICommand BorrarCodigoCommand { get; }

    // ---------- ayudas (también en gris: dicen por qué no se puede) ----------

    private string? MotivoNoCambiar => Servicio is null ? "Este equipo no puede hablar con Nuki."
        : _leyendo ? "Espera a que acabe de leer de Nuki."
        : !_listado.PuedeEditarVentas ? "No tienes permiso para editar ventas, que es el que pide cambiar los códigos de Nuki."
        : _panel is null ? "Aún no se ha podido leer de Nuki: pulsa «Actualizar de Nuki»." : null;

    public string AyudaActualizar => Servicio is null ? "Este equipo no puede hablar con Nuki."
        : _leyendo ? "Leyendo de Nuki…"
        : SegundosParaLeer > 0 ? $"Se acaba de leer: Nuki pide no preguntar más de una vez cada {ServicioCerradurasNuki.SegundosEntreLecturas} s. Podrás volver a leer en {SegundosParaLeer} s."
        : "Lee de Nuki el estado, la batería, los códigos y los últimos accesos de cada cerradura, lo guarda para los avisos de Inicio y apunta la hora de llegada de las reservas que ya han usado su código";

    public string AyudaNuevoCodigo => MotivoNoCambiar ?? (Tarjetas.Any(t => t.Datos.Teclado)
        ? "Crea un código que no es de ninguna reserva (limpieza, mantenimiento, propietario…), en una cerradura o en todas"
        : "Ninguna cerradura vinculada tiene el Keypad emparejado: empareja el teclado desde la aplicación de Nuki.");

    public string AyudaBorrarCaducados => MotivoNoCambiar ?? (_panel is { } p && ServicioCerradurasNuki.Caducados(p) is { Count: > 0 } c
        ? $"Borra en Nuki los {c.Count} códigos del teclado caducados (de reserva o no) tras enseñarlos y pedir confirmación; los de reserva se quedan anotados en ella. Cada cerradura guarda como mucho {ServicioNuki.MaximoAutorizaciones}"
        : "No hay códigos del teclado caducados en las cerraduras.");

    public string AyudaCopiar => _seleccionado is null ? "Selecciona un código." : !_seleccionado.TieneCodigo ? "Esta autorización no es un código del teclado: no hay nada que copiar."
        : "Copia el código para pegarlo donde haga falta";

    public string AyudaVerReserva => _seleccionado is null ? "Selecciona un código." : _seleccionado.Datos.Reserva is null ? "No es de ninguna reserva."
        : _listado.Todas.Any(f => f.Id == _seleccionado.Datos.Reserva.IdVentaPorFacturar) ? "Abre la reserva en la pestaña «Planning»" : "La reserva no está entre las ventas leídas: pulsa «Actualizar» en el listado.";

    public string AyudaCambiarFechas => MotivoNoCambiar ?? (_seleccionado is null ? "Selecciona un código."
        : _seleccionado.Datos.Reserva is not null ? "Cambia en Nuki desde cuándo y hasta cuándo vale. Ojo: al reimportar de Avaibook el programa lo vuelve a poner con las fechas de la reserva"
        : "Cambia en Nuki desde cuándo y hasta cuándo vale");

    public string TextoActivar => _seleccionado is { Activa: false } ? "Activar" : "Desactivar";

    public string AyudaActivar => MotivoNoCambiar ?? (_seleccionado is null ? "Selecciona un código."
        : _seleccionado.Activa ? "Lo deja en Nuki pero sin que abra (por ejemplo, mientras no se paga); se vuelve a activar con «Activar»" : "Vuelve a dejar que abra");

    public string AyudaEnviar => _seleccionado is null ? "Selecciona un código." : _seleccionado.Datos.Reserva is null ? "No es de ninguna reserva: no hay huésped a quien enviarlo."
        : "Lo manda al huésped por el chat de Avaibook, como desde el Planning: enseña antes el mensaje y pide confirmación";

    public string AyudaBorrar => MotivoNoCambiar ?? (_seleccionado is null ? "Selecciona un código."
        : _seleccionado.Datos.Reserva is not null ? "Lo borra de la cerradura (deja de abrir); el código se queda anotado en la reserva y el programa ya no lo pone al día"
        : "Lo borra de la cerradura: deja de abrir");

    // ---------- contenido ----------

    public ObservableCollection<TarjetaCerraduraVM> Tarjetas { get; } = [];
    public ObservableCollection<FilaCodigoNukiVM> Codigos { get; } = [];
    public ObservableCollection<FilaRegistroNukiVM> Registro { get; } = [];
    public ObservableCollection<OpcionCerraduraVM> OpcionesCerradura { get; } = [Todas];

    public bool HayNuki => Servicio is not null;
    public bool Leyendo => _leyendo;
    public string? Error => _error;
    public string? Avisos => _panel is { Avisos.Count: > 0 } p ? string.Join(" ", p.Avisos) : null;
    public string? AvisoVacio => _panel is null || _leyendo ? null : Tarjetas.Count == 0
        ? "No hay ninguna cerradura vinculada a un piso. Pulsa «Probar la conexión» en Parámetros y tablas › Integraciones › «Nuki · Conexión» y elige el piso de cada cerradura en «Nuki · Cerraduras»."
        : null;

    public string TextoLeido
    {
        get
        {
            if (_leyendo) return _textoLeyendo;
            var leido = _panel?.Leido ?? Tarjetas.Select(t => t.Datos.FechaEstado).Where(f => f is not null).DefaultIfEmpty().Max();
            if (leido is not DateTime d) return "Estado de Nuki sin leer";
            var hace = DateTime.Now - d;
            var cuando = hace.TotalSeconds < 60 ? "hace unos segundos" : hace.TotalMinutes < 60 ? $"hace {(int)hace.TotalMinutes} min"
                : hace.TotalHours < 24 ? $"hace {(int)hace.TotalHours} h" : $"el {Formatos.Fecha(d)} a las {d:HH:mm}";
            return (_panel is null ? "Último estado guardado, leído " : "Estado de Nuki leído ") + cuando;
        }
    }

    public string TextoContadores => _panel is null ? "" : string.Join(" · ", Tarjetas.Select(t => $"{t.Autorizaciones} de {ServicioNuki.MaximoAutorizaciones} en {t.Nombre}"));

    public bool FiltroVigentes { get => _filtroCodigos == "vig"; set { if (value) FijarFiltroCodigos("vig"); } }
    public bool FiltroCaducados { get => _filtroCodigos == "cad"; set { if (value) FijarFiltroCodigos("cad"); } }
    public bool FiltroTodos { get => _filtroCodigos == ""; set { if (value) FijarFiltroCodigos(""); } }
    public bool RegistroTodo { get => _filtroRegistro == ""; set { if (value) FijarFiltroRegistro(""); } }
    public bool RegistroTeclado { get => _filtroRegistro == "kp"; set { if (value) FijarFiltroRegistro("kp"); } }
    public bool RegistroHuespedes { get => _filtroRegistro == "hu"; set { if (value) FijarFiltroRegistro("hu"); } }

    public OpcionCerraduraVM CerraduraCodigos { get => _cerraduraCodigos; set { if (value is not null && Fijar(ref _cerraduraCodigos, value)) DibujarCodigos(); } }
    public OpcionCerraduraVM CerraduraRegistro { get => _cerraduraRegistro; set { if (value is not null && Fijar(ref _cerraduraRegistro, value)) DibujarRegistro(); } }

    public FilaCodigoNukiVM? Seleccionado
    {
        get => _seleccionado;
        set
        {
            if (!Fijar(ref _seleccionado, value)) return;
            Avisar(nameof(TextoActivar), nameof(AyudaActivar), nameof(AyudaCopiar), nameof(AyudaVerReserva), nameof(AyudaCambiarFechas), nameof(AyudaEnviar), nameof(AyudaBorrar));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public TarjetaCerraduraVM? Tarjeta
    {
        get => _tarjeta;
        set
        {
            if (ReferenceEquals(_tarjeta, value)) return;
            if (_tarjeta is not null) _tarjeta.Seleccionada = false;
            _tarjeta = value;
            if (_tarjeta is not null) _tarjeta.Seleccionada = true;
            Avisar();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void FijarFiltroCodigos(string f)
    {
        if (_filtroCodigos == f) return;
        _filtroCodigos = f;
        Avisar(nameof(FiltroVigentes), nameof(FiltroCaducados), nameof(FiltroTodos));
        DibujarCodigos();
    }

    private void FijarFiltroRegistro(string f)
    {
        if (_filtroRegistro == f) return;
        _filtroRegistro = f;
        Avisar(nameof(RegistroTodo), nameof(RegistroTeclado), nameof(RegistroHuespedes));
        DibujarRegistro();
    }

    // ---------- lectura ----------

    /// <summary>Al pasar a la pestaña: lee de Nuki si hace más de 30 s de la última lectura (o nunca se ha leído); si no, deja lo que hay.</summary>
    internal void AlMostrar()
    {
        _reloj?.Start();
        if (Servicio is null || _leyendo) return;
        if (SegundosParaLeer == 0) _ = LeerAsync(forzar: false);
    }

    /// <summary>Al dejar la pestaña (o cerrar la pantalla): para el reloj del «leído hace…».</summary>
    internal void AlOcultar() => _reloj?.Stop();

    private Brush ColorDe(string idSmartlock)
    {
        var i = OpcionesCerradura.Skip(1).ToList().FindIndex(o => o.Id == idSmartlock);
        return PincelesNuki.Cerraduras[Math.Max(0, i) % PincelesNuki.Cerraduras.Count];
    }

    /// <summary>Lee de Nuki todo lo de la pestaña. Si no puede, enseña el último estado guardado y dice por qué no ha podido leer.</summary>
    internal async Task LeerAsync(bool forzar, bool trasCambio = false)
    {
        if (Servicio is not { } servicio || _leyendo) return;
        if (!forzar && !trasCambio && SegundosParaLeer > 0) return;
        Leer(true, trasCambio ? "Esperando a que Nuki aplique el cambio…" : "Leyendo de Nuki…");
        try
        {
            using var tiempo = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var r = trasCambio ? await servicio.LeerTrasCambioAsync(_listado.IdSociedad, tiempo.Token) : await servicio.LeerPanelAsync(_listado.IdSociedad, tiempo.Token);
            _ultimaLectura = DateTime.Now;
            if (r.EsCorrecto)
            {
                _error = null;
                Mostrar(r.Valor);
                if (r.Valor.Llegadas.Count > 0)
                {
                    _listado.AvisarEstado("Nuki: " + string.Join(", ", r.Valor.Llegadas.Select(l => $"hora de llegada {l.Hora} apuntada en {l.Reserva}")) + " (desde el primer uso de su código).");
                    await _listado.CargarAsync();
                }
            }
            else
            {
                _error = "No he podido leer de Nuki: " + string.Join(" ", r.Errores.Select(e => string.Join(" ", new[] { e.Mensaje, e.Causa, e.AccionCorrectora }.Where(t => !string.IsNullOrWhiteSpace(t)))));
                await MostrarGuardadoAsync(servicio);
            }
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or OperationCanceledException or System.Net.Http.HttpRequestException)
        {
            _ultimaLectura = DateTime.Now;
            _error = ex is OperationCanceledException ? "Nuki no ha respondido a tiempo. Comprueba la conexión a internet y pulsa «Actualizar de Nuki» dentro de un momento."
                : "No he podido leer de Nuki: " + (ex is ProConta.Datos.Persistencia.ExcepcionDatos d ? d.Error.TextoOperador() : ex.Message) + " Vuelve a intentarlo con «Actualizar de Nuki».";
            try { await MostrarGuardadoAsync(servicio); } catch (ProConta.Datos.Persistencia.ExcepcionDatos) { }
        }
        finally
        {
            Leer(false, "");
        }
    }

    private void Leer(bool leyendo, string texto)
    {
        _leyendo = leyendo;
        _textoLeyendo = texto;
        Avisar(nameof(Leyendo), nameof(TextoLeido), nameof(Error), nameof(AyudaActualizar), nameof(AyudaNuevoCodigo), nameof(AyudaBorrarCaducados), nameof(AvisoVacio));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Sin poder leer de Nuki: las tarjetas con el último estado guardado (sin códigos ni registro).</summary>
    private async Task MostrarGuardadoAsync(ServicioCerradurasNuki servicio)
    {
        var guardadas = (await servicio.GuardadasAsync(_listado.IdSociedad)).Where(c => c.Vinculada).ToList();
        _panel = null;
        Componer(guardadas, null);
    }

    private void Mostrar(PanelCerradurasNuki panel)
    {
        _panel = panel;
        Componer(panel.Cerraduras, panel);
    }

    private void Componer(IReadOnlyList<CerraduraGuardada> cerraduras, PanelCerradurasNuki? panel)
    {
        var idElegida = _seleccionado?.Datos.Autorizacion.Id;
        var idTarjeta = _tarjeta?.Datos.IdSmartlock;
        OpcionesCerradura.Clear();
        OpcionesCerradura.Add(Todas);
        foreach (var c in cerraduras) OpcionesCerradura.Add(new OpcionCerraduraVM(c.IdSmartlock, c.Nombre));
        _cerraduraCodigos = OpcionesCerradura.FirstOrDefault(o => o.Id == _cerraduraCodigos.Id) ?? Todas;
        _cerraduraRegistro = OpcionesCerradura.FirstOrDefault(o => o.Id == _cerraduraRegistro.Id) ?? Todas;
        var pisos = _listado.ActivosVenta.ToDictionary(a => a.IdActivo, a => a.Nombre);
        Tarjetas.Clear();
        foreach (var c in cerraduras)
            Tarjetas.Add(new TarjetaCerraduraVM(this, c, c.IdActivo is int a ? pisos.GetValueOrDefault(a, $"Activo {a}") : "sin piso", ColorDe(c.IdSmartlock), panel?.Autorizaciones(c) ?? 0));
        _tarjeta = null;
        Tarjeta = Tarjetas.FirstOrDefault(t => t.Datos.IdSmartlock == idTarjeta);
        DibujarCodigos(idElegida);
        DibujarRegistro();
        Avisar(nameof(CerraduraCodigos), nameof(CerraduraRegistro), nameof(TextoLeido), nameof(TextoContadores), nameof(Avisos), nameof(Error), nameof(AvisoVacio),
            nameof(AyudaNuevoCodigo), nameof(AyudaBorrarCaducados));
        CommandManager.InvalidateRequerySuggested();
    }

    private void DibujarCodigos(string? idElegida = null)
    {
        idElegida ??= _seleccionado?.Datos.Autorizacion.Id;
        Codigos.Clear();
        if (_panel is { } p)
            foreach (var c in p.Codigos.Where(c => _cerraduraCodigos.Id is not { } id || c.Cerradura.IdSmartlock == id)
                         .Where(c => _filtroCodigos == "vig" ? c.Estado != EstadoCodigoNuki.Caducado : _filtroCodigos != "cad" || c.Estado == EstadoCodigoNuki.Caducado))
                Codigos.Add(new FilaCodigoNukiVM(c, ColorDe(c.Cerradura.IdSmartlock)));
        Seleccionado = Codigos.FirstOrDefault(c => c.Datos.Autorizacion.Id == idElegida);
    }

    private void DibujarRegistro()
    {
        Registro.Clear();
        if (_panel is not { } p) return;
        foreach (var a in p.Registro.Where(a => _cerraduraRegistro.Id is not { } id || a.Cerradura.IdSmartlock == id))
        {
            var f = new FilaRegistroNukiVM(a, ColorDe(a.Cerradura.IdSmartlock));
            if (_filtroRegistro == "kp" && !f.EsTeclado || _filtroRegistro == "hu" && !f.EsHuesped) continue;
            Registro.Add(f);
        }
    }

    // ---------- tarjetas ----------

    private void VerCodigos(TarjetaCerraduraVM? t)
    {
        if (t is null) return;
        Tarjeta = t;
        CerraduraCodigos = OpcionesCerradura.FirstOrDefault(o => o.Id == t.Datos.IdSmartlock) ?? Todas;
        IrA?.Invoke("codigos");
    }

    private void VerRegistro(TarjetaCerraduraVM? t)
    {
        if (t is null) return;
        Tarjeta = t;
        CerraduraRegistro = OpcionesCerradura.FirstOrDefault(o => o.Id == t.Datos.IdSmartlock) ?? Todas;
        IrA?.Invoke("registro");
    }

    /// <summary>La vista lleva la pestaña a la tabla de códigos o al registro («codigos», «registro»).</summary>
    internal Action<string>? IrA { get; set; }

    private async Task DesvincularAsync(TarjetaCerraduraVM? t)
    {
        if (t is null || Servicio is not { } servicio) return;
        if (_listado.Modulo.Dialogos.Preguntar($"Desvincular «{t.Nombre}» del piso",
                $"La cerradura deja de estar vinculada a {t.Piso}: sus reservas ya no recibirán el código en ella y sale de esta pestaña. No cambia nada en Nuki ni borra ningún código. " +
                "Se vuelve a vincular en Parámetros y tablas › Integraciones › «Nuki · Cerraduras».", null,
                new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true), new OpcionMensaje("Desvincular", "Quita el piso de la cerradura", Principal: true)) != 1) return;
        try
        {
            var r = await servicio.DesvincularAsync(_listado.IdSociedad, t.Datos.IdCerraduraNuki);
            if (!r.EsCorrecto) { Errores("No se ha desvinculado la cerradura", r.Errores); return; }
            _listado.AvisarEstado($"«{t.Nombre}» ya no está vinculada a {t.Piso}.");
            await _listado.CargarAsync();
            if (_panel is { } p) Mostrar(p with { Cerraduras = p.Cerraduras.Where(c => c.IdCerraduraNuki != t.Datos.IdCerraduraNuki).ToList(),
                Codigos = p.Codigos.Where(c => c.Cerradura.IdCerraduraNuki != t.Datos.IdCerraduraNuki).ToList(), Registro = p.Registro.Where(a => a.Cerradura.IdCerraduraNuki != t.Datos.IdCerraduraNuki).ToList() });
        }
        catch (ProConta.Datos.Persistencia.ExcepcionDatos ex)
        {
            Errores("No se ha desvinculado la cerradura", [ex.Error]);
        }
    }

    // ---------- acciones de un código ----------

    private void CopiarCodigo()
    {
        if (_seleccionado?.Datos.Autorizacion.Codigo is not { Length: > 0 } codigo) return;
        _listado.AvisarEstado(_listado.Modulo.Dialogos.CopiarTexto(codigo) ? $"Copiado el código de «{_seleccionado.Nombre}»." : "No he podido copiar: otro programa está usando el portapapeles. Vuelve a intentarlo.");
    }

    private void VerReserva()
    {
        if (_seleccionado?.Datos.Reserva is { } v) _listado.Planning.MostrarReserva(v.IdVentaPorFacturar);
    }

    private void EnviarCodigo()
    {
        if (_seleccionado?.Datos.Reserva is not { } v) return;
        var fila = _listado.Todas.FirstOrDefault(f => f.Id == v.IdVentaPorFacturar);
        if (fila is null)
        {
            _listado.AvisarEstado("La reserva no está entre las ventas leídas: pulsa «Actualizar» en el listado y vuelve a intentarlo.");
            return;
        }
        // El mismo envío que el menú del Planning: elige la reserva, enseña el mensaje y pide confirmación (y la selección vuelve a vacía).
        _listado.SeleccionarDesdeCalendario(fila);
        if (_listado.EnviarCodigoAccesoCommand.CanExecute(null)) _listado.EnviarCodigoAccesoCommand.Execute(null);
        else _listado.AvisarEstado(_listado.AyudaEnviarCodigoAcceso);
        _listado.SeleccionarDesdeCalendario(null);
    }

    private async Task CambiarFechasAsync()
    {
        if (_seleccionado is not { } f || Servicio is not { } servicio) return;
        var a = f.Datos.Autorizacion;
        var desde = a.DesdeUtc is DateTime d ? ServicioNuki.AMadrid(d) : DateTime.Today;
        DateTime? hasta = a.HastaUtc is DateTime h ? ServicioNuki.AMadrid(h) : null;
        var explicacion = $"Desde cuándo y hasta cuándo vale «{f.Nombre}» en «{f.Cerradura}», en hora de Madrid." +
                          (f.Datos.Reserva is not null ? " Ojo: es el código de una reserva; al reimportar de Avaibook el programa lo vuelve a poner con las fechas de la reserva." : " Deja «Hasta» vacío para que valga sin fin.");
        var fechas = _listado.Modulo.Dialogos.PedirFechasCodigoNuki($"Cambiar fechas · {f.Nombre}", explicacion, desde, hasta, f.Datos.Reserva is null);
        if (fechas is not { } x) return;
        await HacerAsync("No se han cambiado las fechas", () => servicio.CambiarFechasAsync(_listado.IdSociedad, f.Datos.Cerradura.IdSmartlock, a.Id, x.Desde, x.Hasta),
            $"Fechas de «{f.Nombre}» cambiadas en Nuki: del {x.Desde:dd/MM/yyyy HH:mm} {(x.Hasta is DateTime xh ? $"al {xh:dd/MM/yyyy HH:mm}" : "sin fin")}.");
    }

    private async Task ActivarAsync()
    {
        if (_seleccionado is not { } f || Servicio is not { } servicio) return;
        var activar = !f.Activa;
        await HacerAsync(activar ? "No se ha activado el código" : "No se ha desactivado el código",
            () => servicio.ActivarAsync(_listado.IdSociedad, f.Datos.Cerradura.IdSmartlock, f.Datos.Autorizacion.Id, activar),
            activar ? $"«{f.Nombre}» vuelve a abrir en «{f.Cerradura}»." : $"«{f.Nombre}» desactivado en «{f.Cerradura}»: sigue en Nuki pero no abre.");
    }

    private async Task BorrarCodigoAsync()
    {
        if (_seleccionado is not { } f || Servicio is not { } servicio) return;
        var v = f.Datos.Reserva;
        var aviso = v is null ? "" : f.Datos.Estado is EstadoCodigoNuki.EnCurso or EstadoCodigoNuki.Futuro
            ? $" Es el código de {ServicioCerradurasNuki.NombreReserva(v)} y la estancia aún no ha acabado: el huésped no podrá entrar con él. El código se queda anotado en la reserva."
            : $" Es el código de {ServicioCerradurasNuki.NombreReserva(v)}: se queda anotado en la reserva como histórico.";
        if (_listado.Modulo.Dialogos.Preguntar($"Borrar «{f.Nombre}» en Nuki", $"Se borra de la cerradura «{f.Cerradura}» y deja de abrir. No se puede deshacer.{aviso}", null,
                new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true), new OpcionMensaje("Borrar en Nuki", "Lo quita de la cerradura", Principal: true)) != 1) return;
        await HacerAsync("No se ha borrado el código", () => servicio.BorrarAsync(_listado.IdSociedad, f.Datos.Cerradura.IdSmartlock, f.Datos.Autorizacion.Id, v?.IdVentaPorFacturar),
            $"«{f.Nombre}» borrado de «{f.Cerradura}».", recargarVentas: v is not null);
    }

    private async Task NuevoCodigoAsync()
    {
        if (Servicio is not { } servicio || _panel is not { } p) return;
        var conTeclado = Tarjetas.Where(t => t.Datos.Teclado).Select(t => (t.Datos.IdSmartlock, t.Nombre)).ToList();
        IEnumerable<string?> Existentes(IReadOnlyList<string> cerraduras) => p.Codigos.Where(c => cerraduras.Contains(c.Cerradura.IdSmartlock)).Select(c => c.Autorizacion.Codigo);
        var todas = conTeclado.Select(c => c.IdSmartlock).ToList();
        var peticion = _listado.Modulo.Dialogos.PedirCodigoNuki(conTeclado, servicio.CodigoAlAzar(Existentes(todas)), cerraduras => servicio.CodigoAlAzar(Existentes(cerraduras)),
            c => ServicioCerradurasNuki.ValidarCodigoLibre(c, DateTime.Today).Concat(Existentes(c.Cerraduras).Contains(c.Codigo)
                ? [new Error(ServicioCerradurasNuki.CodigoCampo + "Codigo", $"El código {c.Codigo} ya está en esa cerradura.", null, null, "Pulsa «Otro al azar» o escribe otro.")] : []).ToList(), DateTime.Today);
        if (peticion is null) return;
        Leer(true, "Creando el código en Nuki…");

        try
        {
            var r = await servicio.CrearCodigoLibreAsync(_listado.IdSociedad, peticion);
            if (!r.EsCorrecto) { Errores("No se ha creado el código", r.Errores); return; }
            _listado.AvisarEstado($"Código «{peticion.Nombre}» creado en {string.Join(" y ", r.Valor)}: Nuki lo enseña en unos segundos.");
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or System.Net.Http.HttpRequestException)
        {
            Errores("No se ha creado el código", [ErrorExcepcion(ex, "Mira en la aplicación de Nuki si el código se ha creado antes de volver a intentarlo.")]);
            return;
        }
        finally
        {
            Leer(false, "");
        }
        await LeerAsync(forzar: true, trasCambio: true);
    }

    private async Task BorrarCaducadosAsync()
    {
        if (Servicio is not { } servicio || _panel is not { } p) return;
        var lista = ServicioCerradurasNuki.Caducados(p);
        if (lista.Count == 0) { _listado.AvisarEstado("No hay códigos del teclado caducados."); return; }
        var detalles = lista.Select(c => $"{c.Autorizacion.Nombre?.Trim() ?? "—"} · {c.Cerradura.Nombre} · caducó el {(c.Autorizacion.HastaUtc is DateTime h ? ServicioNuki.AMadrid(h).ToString("dd/MM/yyyy HH:mm", Formatos.Cultura) : "—")}" +
                                         (c.Reserva is { } v ? $" · {ServicioCerradurasNuki.NombreReserva(v)}" : " · sin reserva")).ToList();
        if (_listado.Modulo.Dialogos.Preguntar("Borrar los códigos caducados",
                $"Se borran en Nuki estos {lista.Count} códigos del teclado, que ya no abren pero ocupan sitio en la cerradura (caben {ServicioNuki.MaximoAutorizaciones}). " +
                "Los de reserva se quedan anotados en ella como histórico. No se puede deshacer:", detalles,
                new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true), new OpcionMensaje($"Borrar {lista.Count}", "Los quita de las cerraduras", Principal: true)) != 1) return;
        Leer(true, $"Borrando {lista.Count} códigos caducados en Nuki…");
        try
        {
            var (borrados, fallos) = await servicio.BorrarCaducadosAsync(_listado.IdSociedad, lista);
            if (fallos.Count > 0)
                _listado.Modulo.Dialogos.MostrarErrores("No se han borrado todos los caducados",
                    [new Error("Nuki.CaducadosSinBorrar", $"He borrado {borrados} de {lista.Count}; estos no se han podido borrar:", null, string.Join(" · ", fallos), "Vuelve a pulsar «Borrar caducados» dentro de un momento.")], null,
                    new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
            else _listado.AvisarEstado($"Borrados en Nuki {Formatos.Plural(borrados, "código caducado", "códigos caducados")}.");
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or System.Net.Http.HttpRequestException)
        {
            Errores("No se han borrado los caducados", [ErrorExcepcion(ex, "Vuelve a pulsar «Borrar caducados»: los ya borrados no se repiten.")]);
        }
        finally
        {
            Leer(false, "");
        }
        if (lista.Any(c => c.Reserva is not null)) await _listado.CargarAsync();
        await LeerAsync(forzar: true, trasCambio: true);
    }

    /// <summary>Hace un cambio en Nuki; si sale bien, lo dice y vuelve a leer la pestaña unos segundos después (la API es asíncrona).</summary>
    private async Task HacerAsync(string tituloError, Func<Task<Resultado>> cambio, string hecho, bool recargarVentas = false)
    {
        Leer(true, "Cambiando en Nuki…");
        try
        {
            var r = await cambio();
            if (!r.EsCorrecto) { Errores(tituloError, r.Errores); return; }
            _listado.AvisarEstado(hecho);
        }
        catch (Exception ex) when (ex is ProConta.Datos.Persistencia.ExcepcionDatos or InvalidOperationException or System.Net.Http.HttpRequestException)
        {
            Errores(tituloError, [ErrorExcepcion(ex, "Mira en la aplicación de Nuki cómo ha quedado el código antes de volver a intentarlo.")]);
            return;
        }
        finally
        {
            Leer(false, "");
        }
        if (recargarVentas) await _listado.CargarAsync();
        await LeerAsync(forzar: true, trasCambio: true);
    }

    private static Error ErrorExcepcion(Exception ex, string queHacer) => ProConta.Datos.Persistencia.ErrorDeExcepcion.Explicar(ex, "Nuki.CambioFallido",
        "No he podido terminar el cambio en Nuki.", "Nuki no ha contestado o no he podido guardar en la base de datos.", queHacer);

    private void Errores(string titulo, IReadOnlyList<Error> errores) =>
        _listado.Modulo.Dialogos.MostrarErrores(titulo, errores, null, new OpcionMensaje("Entendido", "No se ha cambiado nada más", Principal: true, Cancelar: true));
}
