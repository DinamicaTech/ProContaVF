using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using ProConta.Facturacion.Ventas;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>Un tramo de la barra de un indicador: la parte del total que representa (0 a 1) y su color.</summary>
public sealed record TramoBarraVM(double Parte, Brush Color);

/// <summary>
/// Un indicador del mes en la cabecera del calendario, como tarjeta: título (con la marca de color del piso si la tiene), valor con un añadido pequeño,
/// una barra opcional (ocupación, neto frente a comisiones, tasa cobrada frente a pendiente) y el detalle. Con alerta, la tarjeta se pone en rojo.
/// </summary>
public sealed record IndicadorCalendarioVM(string Titulo, string Valor, string Detalle, bool Alerta, string Ayuda, string Sufijo = "", Brush? Marca = null, IReadOnlyList<TramoBarraVM>? Barra = null)
{
    public bool HayMarca => Marca is not null;
    public bool HayBarra => Barra is { Count: > 0 };
    public bool HaySufijo => Sufijo.Length > 0;

    /// <summary>La barra con el hueco que falta hasta el total, para dibujarla en una rejilla de estrellas.</summary>
    public IReadOnlyList<TramoBarraVM> TramosBarra => Barra is null ? [] : [.. Barra, new TramoBarraVM(Math.Max(0, 1 - Barra.Sum(t => t.Parte)), Brushes.Transparent)];
}

/// <summary>Una entrada de la leyenda: su muestra de color y su texto.</summary>
public sealed record LeyendaCalendarioVM(Brush Fondo, Brush Borde, Brush Tinta, string Simbolo, string Texto);

/// <summary>
/// Un día de la cabecera de una semana: su número, si es de otro mes, de fin de semana o es hoy, y sus movimientos como etiquetas: «Cambio» cuando en un mismo
/// piso sale un huésped y entra otro (hay que limpiar entre los dos); si no, «Entra» y «Sale», con su número cuando son varios.
/// </summary>
public sealed record DiaCalendarioVM(DateTime Dia, bool FueraDelMes, bool EsHoy, int Entradas, int Salidas, int Cambios, string Ayuda)
{
    public string Numero => Dia.Day.ToString(Formatos.Cultura);
    public bool EsFinDeSemana => Dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    public string TextoCambio => Cambios == 0 ? "" : Cambios == 1 ? "Cambio" : $"Cambio ×{Cambios}";
    public string TextoEntra => Cambios > 0 || Entradas == 0 ? "" : Entradas == 1 ? "Entra" : $"Entra {Entradas}";
    public string TextoSale => Cambios > 0 || Salidas == 0 ? "" : Salidas == 1 ? "Sale" : $"Sale {Salidas}";
}

/// <summary>Fondo de un día en un carril (otro mes, fin de semana u hoy).</summary>
public sealed record CeldaCalendarioVM(bool FueraDelMes, bool EsHoy, bool EsFinDeSemana);

/// <summary>Algo dibujado en un carril: ocupa medios días de la semana (14 columnas, lunes mañana = 0).</summary>
public abstract class BloqueCalendarioVM : ModeloVista
{
    protected BloqueCalendarioVM(TramoSemana tramo) => Tramo = tramo;

    public TramoSemana Tramo { get; }
    public int Columna => Tramo.MedioDiaInicio;
    public int Columnas => Math.Max(1, Tramo.MediosDias);

    /// <summary>Esquinas: rectas por el lado en que sigue en otra semana.</summary>
    public System.Windows.CornerRadius Esquinas => new(Tramo.CortadaIzquierda ? 0 : 9, Tramo.CortadaDerecha ? 0 : 9, Tramo.CortadaDerecha ? 0 : 9, Tramo.CortadaIzquierda ? 0 : 9);

    /// <summary>Extremos en diagonal (se entra por la tarde y se sale por la mañana), salvo por el lado en que sigue en otra semana.</summary>
    public bool CortadaIzquierda => Tramo.CortadaIzquierda;
    public bool CortadaDerecha => Tramo.CortadaDerecha;
}

/// <summary>Hueco libre entre dos estancias: «3 n libres».</summary>
public sealed class HuecoCalendarioVM(TramoSemana tramo, HuecoLibre hueco) : BloqueCalendarioVM(tramo)
{
    public string Texto => Columnas >= 2 ? (hueco.Noches == 1 ? "1 noche libre" : $"{hueco.Noches} noches libres") : "";
    public string Ayuda => $"Libre del {Formatos.Fecha(hueco.Desde)} al {Formatos.Fecha(hueco.Hasta)}: {Formatos.Plural(hueco.Noches, "noche", "noches")}";
}

/// <summary>Una reserva (o un trozo de ella en una semana) en el carril de su piso.</summary>
public sealed class ReservaCalendarioVM : BloqueCalendarioVM
{
    private readonly CalendarioVentasVM _calendario;
    private bool _seleccionada;

    internal ReservaCalendarioVM(CalendarioVentasVM calendario, TramoSemana tramo, DatosReservaCalendario datos, bool alta) : base(tramo)
    {
        _calendario = calendario;
        Datos = datos;
        Alta = alta;
    }

    internal DatosReservaCalendario Datos { get; }
    public FilaVentaVM Fila => Datos.Fila;
    public CalendarioVentasVM Calendario => _calendario;
    public bool Alta { get; }

    /// <summary>Reserva corta (menos de un día y medio en esta semana): solo el nombre y la marca de la tasa.</summary>
    public bool Corta => Tramo.MediosDias < 3;
    public bool Larga => !Corta;
    public string Inicial => Datos.Inicial;
    public Brush ColorOrigen => Datos.ColorOrigen.Fuerte;
    public string Huesped => Corta && Tramo.CortadaIzquierda ? "" : Corta ? Datos.Huesped.Split(' ')[0] : Datos.Huesped;
    public string Dato => _calendario.Mostrar switch
    {
        CalendarioVentasVM.MostrarNeto => Importe0(Datos.Neto),
        CalendarioVentasVM.MostrarPersonas => Datos.Fila.Datos.Personas is int pe ? $"{pe} pers." : "—",
        _ => Importe0(Datos.Fila.Importe),
    };
    /// <summary>Segunda línea: plataforma, noches y personas (y el estado con un solo piso).</summary>
    public string Subtitulo => string.Join(" · ", new[]
    {
        Datos.Origen,
        Formatos.Plural(Datos.Noches, "noche", "noches"),
        _calendario.Mostrar != CalendarioVentasVM.MostrarPersonas && Datos.Fila.Datos.Personas is int pe ? $"{pe} pers." : null,
        Alta ? CalendarioReservas.TextoEstado(Datos.Estado).ToLower(Formatos.Cultura) : null,
    }.Where(t => !string.IsNullOrWhiteSpace(t)));
    /// <summary>La segunda línea solo cabe a partir de dos días y medio en la semana.</summary>
    public bool VerSubtitulo => Tramo.MediosDias >= 5;
    public bool Anulada => Datos.Estado == EstadoReserva.Anulada;
    public double Opacidad => Anulada ? 0.5 : Datos.Estado == EstadoReserva.Finalizada && _calendario.ColorSegun != CalendarioVentasVM.ColorEstado ? 0.72 : 1;
    public string SimboloTasa => ColoresCalendario.SimboloTasa(Datos.Tasa);
    public bool HayTasa => Datos.Tasa != ClaseTasa.SinTasa;
    public Brush FondoTasa => ColoresCalendario.Tasa(Datos.Tasa).Fuerte;
    public Brush TintaTasa => Datos.Tasa == ClaseTasa.Pendiente ? ColoresCalendario.Tinta : Brushes.White;
    public string AyudaTasa => Datos.AyudaTasa;

    private ParColores Colores => _calendario.ColorSegun switch
    {
        CalendarioVentasVM.ColorOrigen => Datos.ColorOrigen,
        CalendarioVentasVM.ColorTasa => ColoresCalendario.Tasa(Datos.Tasa),
        _ => ColoresCalendario.Estado(Datos.Estado),
    };
    public Brush Fondo => _calendario.ColorSegun == CalendarioVentasVM.ColorEstado ? Colores.Fondo : Colores.Suave;
    public Brush Borde => Colores.Borde;
    public Brush Tinta => _calendario.ColorSegun == CalendarioVentasVM.ColorEstado ? Colores.Tinta : Colores.TintaSuave;

    public string Ayuda => $"{Datos.Huesped} · {Datos.Origen} · {Formatos.Fecha(Datos.Entrada)} → {Formatos.Fecha(Datos.Salida)} ({Formatos.Plural(Datos.Noches, "noche", "noches")}) · " +
                           $"{Formatos.Importe(Datos.Fila.Importe)} · {CalendarioReservas.TextoEstado(Datos.Estado)} · {CalendarioReservas.TextoTasa(Datos.Tasa)}. " +
                           "Clic: ver el detalle; doble clic: abrir su ficha; clic derecho: acciones.";

    public bool Seleccionada { get => _seleccionada; internal set => Fijar(ref _seleccionada, value); }

    internal void AvisarAspecto() => Avisar(nameof(Dato), nameof(Subtitulo), nameof(Fondo), nameof(Borde), nameof(Tinta), nameof(Opacidad));

    private static string Importe0(decimal d) => Math.Round(d, 0, MidpointRounding.AwayFromZero).ToString("N0", Formatos.Cultura) + " €";
}

/// <summary>Un piso en una semana: su nombre y su color, cuántas reservas tiene esa semana, el fondo de sus días y lo que tiene dibujado.</summary>
public sealed record CarrilCalendarioVM(string Piso, bool Alto, IReadOnlyList<CeldaCalendarioVM> Celdas, IReadOnlyList<BloqueCalendarioVM> Bloques, Brush Color, int Reservas)
{
    public double Altura => Alto ? 62 : 48;
    public string TextoReservas => Reservas == 0 ? "libre" : Formatos.Plural(Reservas, "reserva", "reservas");
}

/// <summary>Una semana del mes: sus siete días y un carril por piso.</summary>
public sealed record SemanaCalendarioVM(IReadOnlyList<DiaCalendarioVM> Dias, IReadOnlyList<CarrilCalendarioVM> Carriles);

/// <summary>Lo que el calendario necesita de una venta, calculado una vez por dibujo.</summary>
internal sealed record DatosReservaCalendario(FilaVentaVM Fila, string Huesped, string Origen, string Inicial, ParColores ColorOrigen, DateTime Entrada, DateTime Salida, int Noches,
    EstadoReserva Estado, ClaseTasa Tasa, decimal? ImporteTasa, string AyudaTasa, string TextoPersonas)
{
    public decimal Neto => Fila.Importe - (Fila.Datos.Comision ?? 0m);
}

/// <summary>Colores de una familia: fuerte (marca), fondo y tinta para «Estado», y suave para «Origen» o «Tasa».</summary>
internal sealed record ParColores(Brush Fuerte, Brush Fondo, Brush Borde, Brush Tinta, Brush Suave, Brush TintaSuave);

/// <summary>
/// Colores del calendario: los de la maqueta v2 (finalizada en gris apagado, en curso en verde y futura en azul claro; propietario 2026-12-26 13:40) con los ajustes
/// de la v3 (planilla-de-reservas/afinar-calendario): reservas sin borde y fondos algo más limpios.
/// </summary>
internal static class ColoresCalendario
{
    private static Brush B(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static readonly Brush Tinta = B("#16213A");

    private static ParColores P(string fuerte, string fondo, string borde, string tinta, string suave, string tintaSuave) =>
        new(B(fuerte), B(fondo), B(borde), B(tinta), B(suave), B(tintaSuave));

    private static readonly ParColores Finalizada = P("#A9AEB9", "#F2F3F5", "#F2F3F5", "#8B909C", "#F2F3F5", "#8B909C");
    private static readonly ParColores EnCurso = P("#1E6B45", "#1E6B45", "#1E6B45", "#FFFFFF", "#E2F0E8", "#1E6B45");
    private static readonly ParColores Futura = P("#1D5C8C", "#E6EFF9", "#E6EFF9", "#17406A", "#E3ECF6", "#17466B");

    public static ParColores Estado(EstadoReserva e) => e switch
    {
        EstadoReserva.Finalizada => Finalizada,
        EstadoReserva.EnCurso => EnCurso,
        _ => Futura,
    };

    private static readonly ParColores TasaCobrada = P("#1E6B45", "#E2F0E8", "#BFDCCB", "#1E6B45", "#E2F0E8", "#1E6B45");
    private static readonly ParColores TasaEnviada = P("#1D5C8C", "#E3ECF6", "#B5CCE6", "#17466B", "#E3ECF6", "#17466B");
    private static readonly ParColores TasaPendiente = P("#F4A259", "#FFEBD6", "#F2CFA5", "#8A4410", "#FFEBD6", "#8A4410");
    private static readonly ParColores TasaDeuda = P("#B42318", "#FDF1EF", "#F0C4BE", "#B42318", "#FDF1EF", "#B42318");
    private static readonly ParColores TasaExenta = P("#A9AEB9", "#EEF0F3", "#D5D9E0", "#3B4252", "#EEF0F3", "#3B4252");

    /// <summary>Colores de los pisos (marca del carril y barra de ocupación), por su orden.</summary>
    private static readonly Brush[] Pisos = [B("#2F6F8F"), B("#B8792A"), B("#6A4A9A"), B("#2C8A57"), B("#C4443C"), B("#646A78")];
    public static Brush Piso(int orden) => Pisos[Math.Abs(orden) % Pisos.Length];
    public static readonly Brush Neto = B("#22314F");
    public static readonly Brush Comision = B("#C9CED8");

    public static ParColores Tasa(ClaseTasa c) => c switch
    {
        ClaseTasa.Cobrada => TasaCobrada,
        ClaseTasa.EnlaceEnviado => TasaEnviada,
        ClaseTasa.Pendiente => TasaPendiente,
        ClaseTasa.SinCobrarTrasSalida => TasaDeuda,
        _ => TasaExenta,
    };

    public static string SimboloTasa(ClaseTasa c) => c switch
    {
        ClaseTasa.Cobrada => "✓",
        ClaseTasa.EnlaceEnviado => "✉",
        ClaseTasa.Pendiente => "€",
        ClaseTasa.SinCobrarTrasSalida => "!",
        ClaseTasa.Exenta => "–",
        _ => "",
    };

    private static readonly ParColores[] Origenes =
    [
        P("#C4443C", "#FBE9E7", "#EDC2BD", "#8C2B24", "#FBE9E7", "#8C2B24"), // Airbnb
        P("#1D4F91", "#E3ECF6", "#B5CCE6", "#17407A", "#E3ECF6", "#17407A"), // Booking
        P("#5B3F86", "#ECE6F3", "#D3C6E4", "#5B3F86", "#ECE6F3", "#5B3F86"), // Vrbo
        P("#1E6B45", "#E2F0E8", "#BFDCCB", "#1E6B45", "#E2F0E8", "#1E6B45"), // Directa
        P("#8A4410", "#FFEBD6", "#F2CFA5", "#8A4410", "#FFEBD6", "#8A4410"),
        P("#2F6F8F", "#E1EEF3", "#B9D5E0", "#1F4E66", "#E1EEF3", "#1F4E66"),
        P("#646A78", "#EEF0F3", "#D5D9E0", "#3B4252", "#EEF0F3", "#3B4252"),
    ];

    /// <summary>Color de un origen: los de la maqueta para Airbnb, Booking, Vrbo y la directa; los demás, por su orden.</summary>
    public static ParColores Origen(OrigenVenta? o, int orden)
    {
        var n = (o?.Nombre ?? "").ToLowerInvariant();
        if (n.Contains("airbnb")) return Origenes[0];
        if (n.Contains("booking")) return Origenes[1];
        if (n.Contains("vrbo") || n.Contains("homeaway")) return Origenes[2];
        if (o?.EsDirecta == true || n.Contains("direct")) return Origenes[3];
        return Origenes[4 + (orden % 3)];
    }
}

/// <summary>
/// Pestaña «Calendario» de Ventas por facturar (facturacion/reservas/planilla-de-reservas, entrega 1): un mes de lunes a domingo con un carril por piso y cada
/// reserva de la tarde de su entrada a la mañana de su salida, con su plataforma, su huésped, el dato elegido y la marca de la tasa; los indicadores del mes;
/// el detalle de la reserva elegida a la derecha y, con el botón derecho, las mismas acciones que el listado. Trabaja con las ventas que ya ha leído el listado
/// (todas las de la sociedad, de cualquier ejercicio), así que no hace consultas propias a la base de datos.
/// </summary>
public sealed class CalendarioVentasVM : ModeloVista
{
    public const string ColorEstado = "Estado";
    public const string ColorOrigen = "Origen";
    public const string ColorTasa = "Tasa";
    public const string MostrarImporte = "Importe";
    public const string MostrarNeto = "Neto";
    public const string MostrarPersonas = "Personas";

    private readonly ListadoVentasVM _listado;
    private readonly Func<DateTime> _hoy;
    private DateTime _mes;
    private OpcionVenta _filtroPiso = new(null, "Todos los pisos");
    private OpcionVenta _filtroOrigen = new(null, "Todos los orígenes");
    private bool _huecos = true, _anuladas;
    private string _colorSegun = ColorEstado, _mostrar = MostrarImporte;
    private ReservaCalendarioVM? _seleccionada;
    private int? _idSeleccionada;
    private List<ReservaCalendarioVM> _bloques = [];
    private bool _rellenando;

    internal CalendarioVentasVM(ListadoVentasVM listado, int ejercicio, Func<DateTime>? hoy = null)
    {
        _listado = listado;
        _hoy = hoy ?? (() => DateTime.Today);
        var h = _hoy();
        // Respeta el ejercicio de trabajo: abre en el mes de hoy si es de ese ejercicio y, si no, en su enero.
        _mes = h.Year == ejercicio ? new DateTime(h.Year, h.Month, 1) : new DateTime(ejercicio, 1, 1);
        MesAnteriorCommand = new ComandoDelegado(() => Mes = _mes.AddMonths(-1));
        MesSiguienteCommand = new ComandoDelegado(() => Mes = _mes.AddMonths(1));
        HoyCommand = new ComandoDelegado(() => { var d = _hoy(); Mes = new DateTime(d.Year, d.Month, 1); }, () => _mes != new DateTime(_hoy().Year, _hoy().Month, 1));
        SeleccionarCommand = new ComandoDelegado(p => Seleccionar(p as ReservaCalendarioVM));
        AbrirCommand = new ComandoDelegado(p => Abrir(p as ReservaCalendarioVM), p => (p as ReservaCalendarioVM ?? _seleccionada) is not null);
        VerEnPlanningCommand = new ComandoDelegado(() => { if (_seleccionada is { } r) _listado.Planning.MostrarReserva(r.Fila.Id); }, () => _seleccionada is not null);
        listado.Cargado += Dibujar;
    }

    public ListadoVentasVM Listado => _listado;

    // ---------- mes ----------

    public DateTime Mes
    {
        get => _mes;
        set
        {
            if (!Fijar(ref _mes, new DateTime(value.Year, value.Month, 1))) return;
            Avisar(nameof(TituloMes));
            Dibujar();
        }
    }

    public string TituloMes
    {
        get
        {
            var t = _mes.ToString("MMMM yyyy", Formatos.Cultura);
            return char.ToUpper(t[0], Formatos.Cultura) + t[1..];
        }
    }

    public ICommand MesAnteriorCommand { get; }
    public ICommand MesSiguienteCommand { get; }
    public ICommand HoyCommand { get; }
    public ICommand SeleccionarCommand { get; }
    public ICommand AbrirCommand { get; }
    public ICommand VerEnPlanningCommand { get; }

    // ---------- filtros ----------

    public ObservableCollection<OpcionVenta> OpcionesPiso { get; } = [];
    public ObservableCollection<OpcionVenta> OpcionesOrigen { get; } = [];
    // Mientras se rellenan las listas, la lista desplegable propone valores de paso que no son una elección del operador: se ignoran.
    public OpcionVenta FiltroPiso { get => _filtroPiso; set { if (!_rellenando && value is not null && Fijar(ref _filtroPiso, value)) Dibujar(); } }
    public OpcionVenta FiltroOrigen { get => _filtroOrigen; set { if (!_rellenando && value is not null && Fijar(ref _filtroOrigen, value)) Dibujar(); } }
    public bool HuecosLibres { get => _huecos; set { if (Fijar(ref _huecos, value)) Dibujar(); } }
    public bool VerAnuladas { get => _anuladas; set { if (Fijar(ref _anuladas, value)) Dibujar(); } }

    public string ColorSegun
    {
        get => _colorSegun;
        private set
        {
            if (!Fijar(ref _colorSegun, value)) return;
            Avisar(nameof(ColorPorEstado), nameof(ColorPorOrigen), nameof(ColorPorTasa), nameof(Leyenda));
            foreach (var b in _bloques) b.AvisarAspecto();
        }
    }

    public bool ColorPorEstado { get => _colorSegun == ColorEstado; set { if (value) ColorSegun = ColorEstado; } }
    public bool ColorPorOrigen { get => _colorSegun == ColorOrigen; set { if (value) ColorSegun = ColorOrigen; } }
    public bool ColorPorTasa { get => _colorSegun == ColorTasa; set { if (value) ColorSegun = ColorTasa; } }

    public string Mostrar
    {
        get => _mostrar;
        private set
        {
            if (!Fijar(ref _mostrar, value)) return;
            Avisar(nameof(MostrarElImporte), nameof(MostrarElNeto), nameof(MostrarLasPersonas));
            foreach (var b in _bloques) b.AvisarAspecto();
        }
    }

    public bool MostrarElImporte { get => _mostrar == MostrarImporte; set { if (value) Mostrar = MostrarImporte; } }
    public bool MostrarElNeto { get => _mostrar == MostrarNeto; set { if (value) Mostrar = MostrarNeto; } }
    public bool MostrarLasPersonas { get => _mostrar == MostrarPersonas; set { if (value) Mostrar = MostrarPersonas; } }

    // ---------- contenido ----------

    public ObservableCollection<SemanaCalendarioVM> Semanas { get; } = [];
    public ObservableCollection<IndicadorCalendarioVM> Indicadores { get; } = [];
    public IReadOnlyList<string> DiasSemana { get; } = ["lun", "mar", "mié", "jue", "vie", "sáb", "dom"];

    /// <summary>Mientras el listado lee, o si no ha podido leer, el calendario lo dice en lugar de dibujar un mes vacío.</summary>
    public bool Listo => _listado.Estado is ProConta.UI.Base.Controles.EstadoVista.Contenido or ProConta.UI.Base.Controles.EstadoVista.Vacio;
    public string TextoEspera => _listado.Estado == ProConta.UI.Base.Controles.EstadoVista.Error ? $"{_listado.TituloEstado}. {_listado.MensajeEstado}" : "Leyendo ventas por facturar…";

    /// <summary>Aviso bajo los indicadores cuando el mes no tiene ninguna reserva con los filtros puestos.</summary>
    public string? AvisoMes { get; private set; }

    public IReadOnlyList<LeyendaCalendarioVM> Leyenda
    {
        get
        {
            ParColores e(EstadoReserva x) => ColoresCalendario.Estado(x);
            var l = new List<LeyendaCalendarioVM>();
            switch (_colorSegun)
            {
                case ColorOrigen:
                    var origenes = _listado.Origenes;
                    for (var i = 0; i < origenes.Count; i++)
                        if (origenes[i].Activo) { var c = ColoresCalendario.Origen(origenes[i], i); l.Add(new(c.Suave, c.Borde, c.TintaSuave, "", origenes[i].Nombre)); }
                    break;
                case ColorTasa:
                    foreach (var t in new[] { ClaseTasa.Cobrada, ClaseTasa.EnlaceEnviado, ClaseTasa.Pendiente, ClaseTasa.SinCobrarTrasSalida, ClaseTasa.Exenta })
                    { var c = ColoresCalendario.Tasa(t); l.Add(new(c.Suave, c.Borde, c.TintaSuave, "", CalendarioReservas.TextoTasa(t).Split(',')[0])); }
                    break;
                default:
                    foreach (var x in new[] { EstadoReserva.Finalizada, EstadoReserva.EnCurso, EstadoReserva.Futura })
                        l.Add(new(e(x).Fondo, e(x).Borde, e(x).Tinta, "", CalendarioReservas.TextoEstado(x)));
                    break;
            }
            return l;
        }
    }

    /// <summary>Las plataformas con su raya de color, para la leyenda.</summary>
    public IReadOnlyList<LeyendaCalendarioVM> LeyendaOrigen
    {
        get
        {
            var origenes = _listado.Origenes;
            var l = new List<LeyendaCalendarioVM>();
            for (var i = 0; i < origenes.Count; i++)
                if (origenes[i].Activo) { var c = ColoresCalendario.Origen(origenes[i], i); l.Add(new(c.Fuerte, c.Fuerte, c.Tinta, "", origenes[i].Nombre)); }
            return l;
        }
    }

    /// <summary>Las marcas de la tasa, para la leyenda.</summary>
    public IReadOnlyList<LeyendaCalendarioVM> LeyendaTasa { get; } =
        new[] { ClaseTasa.Cobrada, ClaseTasa.EnlaceEnviado, ClaseTasa.Pendiente, ClaseTasa.SinCobrarTrasSalida, ClaseTasa.Exenta }
            .Select(t => new LeyendaCalendarioVM(ColoresCalendario.Tasa(t).Fuerte, ColoresCalendario.Tasa(t).Fuerte, t == ClaseTasa.Pendiente ? ColoresCalendario.Tinta : Brushes.White,
                ColoresCalendario.SimboloTasa(t), CalendarioReservas.TextoTasa(t).Split(',')[0].Replace("Tasa ", "").Replace(" y el huésped ya se ha ido", " tras la salida"))).ToList();

    // ---------- selección y detalle ----------

    public ReservaCalendarioVM? Seleccionada => _seleccionada;
    public bool HayDetalle => _seleccionada is not null;
    private DatosReservaCalendario? D => _seleccionada?.Datos;
    public string DetalleHuesped => D?.Huesped ?? "";
    public string DetalleEstado => D is null ? "" : CalendarioReservas.TextoEstado(D.Estado);
    /// <summary>La cabecera del panel lleva el color del estado de la reserva, como en el calendario.</summary>
    public Brush? DetalleEstadoFondo => D is null ? null : ColoresCalendario.Estado(D.Estado).Fondo;
    public Brush? DetalleEstadoTinta => D is null ? null : ColoresCalendario.Estado(D.Estado).Tinta;
    public string DetalleCabecera => D is null ? "" : string.Join(" · ", new[] { CalendarioReservas.TextoEstado(D.Estado), DetalleSituacion }.Where(t => !string.IsNullOrWhiteSpace(t)));
    public string DetalleEntradaCorta => D is null ? "" : D.Entrada.ToString("ddd dd/MM", Formatos.Cultura);
    public string DetalleSalidaCorta => D is null ? "" : D.Salida.ToString("ddd dd/MM", Formatos.Cultura);
    public string DetalleNoches => D is null ? "" : Formatos.Plural(D.Noches, "noche", "noches");
    public string DetalleTelefono => string.IsNullOrWhiteSpace(D?.Fila.Datos.TelefonoTitular) ? "—" : D!.Fila.Datos.TelefonoTitular!.Trim();
    public Brush? DetalleTasaMarca => D is null ? null : ColoresCalendario.Tasa(D.Tasa).Fuerte;
    public Brush? DetalleTasaMarcaTinta => D is null ? null : D.Tasa == ClaseTasa.Pendiente ? ColoresCalendario.Tinta : Brushes.White;
    public string DetalleTasaSimbolo => D is null ? "" : ColoresCalendario.SimboloTasa(D.Tasa);
    public string DetalleTasaTitulo => D is null ? "" : CalendarioReservas.TextoTasa(D.Tasa).Split(',')[0];
    public string DetalleSituacion => D is null ? "" : string.Join(" · ", new[] { D.Fila.Activo, D.Origen, D.Fila.Referencia }.Where(t => !string.IsNullOrWhiteSpace(t)));
    public string DetalleEntrada => D is null ? "" : Formatos.Fecha(D.Entrada);
    public string DetalleSalida => D is null ? "" : $"{Formatos.Fecha(D.Salida)} · {Formatos.Plural(D.Noches, "noche", "noches")}";
    public string DetallePersonas => D?.TextoPersonas ?? "";
    public string DetalleImporte => D is null ? "" : Formatos.Importe(D.Fila.Importe);
    public string DetalleComision => D?.Fila.Datos.Comision is decimal c && c != 0m ? $"− {Formatos.Importe(c)}" : "—";
    public string DetalleNeto => D is null ? "" : Formatos.Importe(D.Neto);
    public string DetalleFactura => D is null ? "" : D.Fila.Factura is { Length: > 0 } f ? $"{f} ({D.Fila.Estado.ToLower(Formatos.Cultura)})" : D.Fila.Estado;
    public string DetalleTasa => D is null ? "" : D.Tasa == ClaseTasa.SinTasa ? "—" : D.Fila.Datos.TasaCobrada is decimal c ? Formatos.Importe(c)
        : D.ImporteTasa is decimal t ? Formatos.Importe(t) : D.Tasa == ClaseTasa.Exenta ? "0,00 €" : "sin calcular";
    public string DetalleTasaEstado => D is null ? "" : CalendarioReservas.TextoTasa(D.Tasa);
    public Brush? DetalleTasaFondo => D is null ? null : ColoresCalendario.Tasa(D.Tasa).Suave;
    public Brush? DetalleTasaTinta => D is null ? null : ColoresCalendario.Tasa(D.Tasa).TintaSuave;
    public string DetalleTasaAyuda => D?.AyudaTasa ?? "";
    public string DetalleNotas => D?.Fila.Datos.Notas?.Trim() ?? "";
    public string DetalleIncidencia => D?.Fila.Datos.Incidencia?.Trim() ?? "";

    private void Seleccionar(ReservaCalendarioVM? r)
    {
        _idSeleccionada = r?.Fila.Id;
        MarcarSeleccion();
    }

    private void MarcarSeleccion()
    {
        _seleccionada = null;
        foreach (var b in _bloques)
        {
            b.Seleccionada = b.Fila.Id == _idSeleccionada;
            if (b.Seleccionada) _seleccionada ??= b;
        }
        if (_seleccionada is null) _idSeleccionada = null;
        if (_listado.EnCalendario) _listado.SeleccionarDesdeCalendario(_seleccionada?.Fila);
        Avisar(nameof(Seleccionada), nameof(HayDetalle), nameof(DetalleHuesped), nameof(DetalleEstado), nameof(DetalleEstadoFondo), nameof(DetalleEstadoTinta), nameof(DetalleSituacion),
            nameof(DetalleEntrada), nameof(DetalleSalida), nameof(DetallePersonas), nameof(DetalleImporte), nameof(DetalleComision), nameof(DetalleNeto), nameof(DetalleFactura),
            nameof(DetalleTasa), nameof(DetalleTasaEstado), nameof(DetalleTasaFondo), nameof(DetalleTasaTinta), nameof(DetalleTasaAyuda), nameof(DetalleNotas), nameof(DetalleIncidencia),
            nameof(DetalleCabecera), nameof(DetalleEntradaCorta), nameof(DetalleSalidaCorta), nameof(DetalleNoches), nameof(DetalleTelefono), nameof(DetalleTasaMarca),
            nameof(DetalleTasaMarcaTinta), nameof(DetalleTasaSimbolo), nameof(DetalleTasaTitulo));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Al pasar a la pestaña: las acciones vuelven a actuar sobre la reserva elegida en el calendario.</summary>
    internal void AlMostrar()
    {
        if (Semanas.Count == 0) Dibujar();
        _listado.SeleccionarDesdeCalendario(_seleccionada?.Fila);
    }

    /// <summary>«Ver en el calendario» desde el planning: abre la pestaña en el mes de la entrada con la reserva elegida, quitando los filtros que la esconden.</summary>
    internal void MostrarReserva(int id)
    {
        if (_listado.Todas.FirstOrDefault(f => f.Id == id) is not { } fila) return;
        _idSeleccionada = id;
        var entrada = CalendarioReservas.Entrada(fila.Datos);
        _mes = new DateTime(entrada.Year, entrada.Month, 1);
        if (_filtroPiso.Id is int p && p != fila.Datos.IdActivo) _filtroPiso = OpcionesPiso.FirstOrDefault(o => o.Id is null) ?? _filtroPiso;
        if (_filtroOrigen.Id is int o2 && o2 != fila.Datos.IdOrigenVenta) _filtroOrigen = OpcionesOrigen.FirstOrDefault(o => o.Id is null) ?? _filtroOrigen;
        if (fila.Datos.Anulada) _anuladas = true;
        Avisar(nameof(TituloMes), nameof(FiltroPiso), nameof(FiltroOrigen), nameof(VerAnuladas));
        _listado.Pestana = 1;
        Dibujar();
    }

    private void Abrir(ReservaCalendarioVM? r)
    {
        r ??= _seleccionada;
        if (r is not null) _listado.MostrarEnListado(r.Fila.Id);
    }

    // ---------- dibujo ----------

    /// <summary>Las ventas que son estancias: las de Avaibook y las que tienen fecha de salida.</summary>
    private static bool EsReserva(FilaVentaVM f) => f.Datos.Fuente == FuenteVenta.Avaibook || f.Datos.FechaFin is not null;

    private DatosReservaCalendario Preparar(FilaVentaVM f, DateTime hoy, IReadOnlyDictionary<int, (OrigenVenta O, int Orden)> origenes)
    {
        var v = f.Datos;
        var origen = origenes.TryGetValue(v.IdOrigenVenta, out var o) ? o.O : null;
        var colorOrigen = ColoresCalendario.Origen(origen, o.Orden);
        var nombreOrigen = origen?.Nombre ?? f.Origen;
        // La tasa con el cálculo del informe del impuesto turístico (cuota más recargo) y el IVA de la web de huéspedes.
        var (importeTasa, conTarifa) = _listado.TasaDe(v, nombreOrigen);
        var clase = CalendarioReservas.Tasa(v, importeTasa, conTarifa, hoy);
        var ayudaTasa = AyudaTasa(v, clase, importeTasa);
        var personas = v.Personas is not int pe ? "sin personas" : v.Menores is int m and > 0 ? $"{pe} ({Formatos.Plural(m, "menor", "menores")})" : Formatos.Plural(pe, "persona", "personas");
        var huesped = string.IsNullOrWhiteSpace(v.Titular) ? v.Rotulo : v.Titular.Trim();
        return new DatosReservaCalendario(f, huesped, nombreOrigen, string.IsNullOrEmpty(nombreOrigen) ? "?" : nombreOrigen[..1].ToUpper(Formatos.Cultura), colorOrigen,
            CalendarioReservas.Entrada(v), CalendarioReservas.Salida(v), CalendarioReservas.Noches(v), CalendarioReservas.Estado(v, hoy), clase, importeTasa, ayudaTasa, personas);
    }

    /// <summary>El texto de ayuda de la tasa de una reserva: su estado, cómo y cuándo se cobró o cuánto falta (lo usa también el planning).</summary>
    internal static string AyudaTasa(VentaPorFacturar v, ClaseTasa clase, decimal? importeTasa) =>
        CalendarioReservas.TextoTasa(clase) + clase switch
        {
            ClaseTasa.Cobrada when v.TasaEnMetalico => $" en metálico{(v.TasaFechaCobro is DateTime fm ? $" el {Formatos.Fecha(fm)}" : "")}: {Formatos.Importe(v.TasaCobrada ?? 0m)}",
            ClaseTasa.Cobrada when v.TasaFechaCobro is DateTime fc => $" en la web el {Formatos.Fecha(fc)}: {Formatos.Importe(v.TasaCobrada ?? 0m)}",
            ClaseTasa.Cobrada => $" en la web: {Formatos.Importe(v.TasaCobrada ?? 0m)}",
            ClaseTasa.EnlaceEnviado or ClaseTasa.SinCobrarTrasSalida when v.EnlaceTasaEnviado is DateTime e =>
                $" (enlace enviado el {Formatos.Fecha(e)})" + (importeTasa is decimal t1 ? $" · {Formatos.Importe(t1)}" : ""),
            ClaseTasa.EnlaceEnviado or ClaseTasa.Pendiente or ClaseTasa.SinCobrarTrasSalida => importeTasa is decimal t2 ? $" · {Formatos.Importe(t2)}"
                : v.Personas is null ? " · faltan las personas para calcularla" : "",
            ClaseTasa.Exenta when v.EstanciaExenta && !string.IsNullOrWhiteSpace(v.MotivoExencion) => $": {v.MotivoExencion.Trim()}",
            ClaseTasa.Exenta when !v.EstanciaExenta => " (nadie paga: todos menores)",
            _ => "",
        } + (clase == ClaseTasa.Cobrada ? "." : ". Lo pagado en la web se sabe al abrir esta pestaña o al pulsar «Actualizar».");

    /// <summary>Vuelve a dibujar el mes con las ventas del listado y los filtros del calendario, conservando la reserva elegida.</summary>
    private void Dibujar()
    {
        Avisar(nameof(Listo), nameof(TextoEspera));
        var hoy = _hoy().Date;
        var origenes = _listado.Origenes.Select((o, i) => (o, i)).ToDictionary(x => x.o.IdOrigenVenta, x => (O: x.o, Orden: x.i));
        var nombresActivo = _listado.ActivosVenta.ToDictionary(a => a.IdActivo, a => a.Nombre);
        var reservas = _listado.Todas.Where(EsReserva).ToList();

        // Pisos: los activos de las reservas y los de los alojamientos de Avaibook en uso.
        var idsPiso = reservas.Select(r => r.Datos.IdActivo).Concat(_listado.Alojamientos.Where(a => a.Activo && a.IdActivo is not null).Select(a => a.IdActivo)).Distinct().ToList();
        string NombrePiso(int? id) => id is int a ? nombresActivo.GetValueOrDefault(a, $"Activo {a}") : "Sin piso";
        RellenarOpciones(OpcionesPiso, [new OpcionVenta(null, "Todos los pisos"), .. idsPiso.Where(i => i is not null).OrderBy(NombrePiso).Select(i => new OpcionVenta(i, NombrePiso(i)))], ref _filtroPiso, nameof(FiltroPiso));
        RellenarOpciones(OpcionesOrigen, [new OpcionVenta(null, "Todos los orígenes"), .. _listado.Origenes.Where(o => reservas.Any(r => r.Datos.IdOrigenVenta == o.IdOrigenVenta)).Select(o => new OpcionVenta(o.IdOrigenVenta, o.Nombre))],
            ref _filtroOrigen, nameof(FiltroOrigen));

        var semanas = CalendarioReservas.Semanas(_mes.Year, _mes.Month);
        var primerDia = semanas[0];
        var ultimoDia = semanas[^1].AddDays(6);
        var inicioMes = _mes;
        var finMes = _mes.AddMonths(1).AddDays(-1);
        var visibles = reservas
            .Where(r => (_filtroPiso.Id is not int fp || r.Datos.IdActivo == fp) && (_filtroOrigen.Id is not int fo || r.Datos.IdOrigenVenta == fo))
            .Where(r => CalendarioReservas.Toca(r.Datos, primerDia, ultimoDia))
            .Select(r => Preparar(r, hoy, origenes))
            .ToList();
        var activas = visibles.Where(r => r.Estado != EstadoReserva.Anulada).ToList();
        var dibujadas = _anuladas ? visibles : activas;

        // Carriles: con un piso elegido, solo ese; si no, los de los alojamientos en uso y los que tienen reservas en estas semanas.
        List<int?> carriles = _filtroPiso.Id is int elegido ? [elegido]
            : idsPiso.Where(i => i is not null && (_listado.Alojamientos.Any(a => a.Activo && a.IdActivo == i) || dibujadas.Any(r => r.Fila.Datos.IdActivo == i)))
                .OrderBy(NombrePiso).ToList();
        if (_filtroPiso.Id is null && dibujadas.Any(r => r.Fila.Datos.IdActivo is null)) carriles.Add(null);
        var alto = carriles.Count == 1;
        // Color de cada piso por su orden entre todos los pisos, para que no cambie al filtrar.
        var ordenPisos = idsPiso.Where(i => i is not null).OrderBy(NombrePiso).ToList();
        Brush ColorPiso(int? id) => id is null ? ColoresCalendario.Piso(5) : ColoresCalendario.Piso(ordenPisos.IndexOf(id));

        var bloques = new List<ReservaCalendarioVM>();
        Semanas.Clear();
        foreach (var lunes in semanas)
        {
            var semana = new[] { lunes };
            var dias = Enumerable.Range(0, 7).Select(k =>
            {
                var d = lunes.AddDays(k);
                var delDia = activas.Where(r => carriles.Contains(r.Fila.Datos.IdActivo)).ToList();
                var (entradas, salidas) = CalendarioReservas.Movimientos(delDia.Select(r => r.Fila.Datos), d);
                // Cambio de huésped: en un mismo piso sale uno y entra otro el mismo día.
                var cambios = carriles.Count(p =>
                {
                    var (e, s) = CalendarioReservas.Movimientos(delDia.Where(r => r.Fila.Datos.IdActivo == p).Select(r => r.Fila.Datos), d);
                    return e > 0 && s > 0;
                });
                string Nombres(Func<DatosReservaCalendario, DateTime> fecha) =>
                    string.Join(", ", delDia.Where(r => fecha(r) == d).Select(r => $"{r.Huesped} ({NombrePiso(r.Fila.Datos.IdActivo)})"));
                var ayuda = entradas == 0 && salidas == 0 ? "sin entradas ni salidas"
                    : string.Join(" · ", new[] { salidas > 0 ? $"sale {Nombres(r => r.Salida)}" : null, entradas > 0 ? $"entra {Nombres(r => r.Entrada)}" : null }.Where(x => x is not null))
                      + (cambios > 0 ? " · cambio de huésped: hay que limpiar entre los dos" : "");
                return new DiaCalendarioVM(d, d < inicioMes || d > finMes, d == hoy, entradas, salidas, cambios, $"{Formatos.Fecha(d)}: {ayuda}");
            }).ToList();
            var celdas = dias.Select(d => new CeldaCalendarioVM(d.FueraDelMes, d.EsHoy, d.EsFinDeSemana)).ToList();
            var filas = new List<CarrilCalendarioVM>();
            foreach (var piso in carriles)
            {
                var delPiso = dibujadas.Where(r => r.Fila.Datos.IdActivo == piso).OrderBy(r => r.Entrada).ToList();
                var dibujo = new List<BloqueCalendarioVM>();
                if (_huecos)
                    foreach (var h in CalendarioReservas.Huecos(reservas.Where(r => r.Datos.IdActivo == piso).Select(r => r.Datos)))
                        foreach (var t in CalendarioReservas.Tramos(h.Desde, h.Hasta, semana))
                            dibujo.Add(new HuecoCalendarioVM(t, h));
                foreach (var r in delPiso)
                    foreach (var t in CalendarioReservas.Tramos(r.Entrada, r.Salida, semana))
                    {
                        var b = new ReservaCalendarioVM(this, t, r, alto);
                        dibujo.Add(b);
                        bloques.Add(b);
                    }
                filas.Add(new CarrilCalendarioVM(NombrePiso(piso), alto, celdas, dibujo, ColorPiso(piso),
                    delPiso.Count(r => r.Estado != EstadoReserva.Anulada && r.Entrada <= lunes.AddDays(6) && r.Salida > lunes)));
            }
            Semanas.Add(new SemanaCalendarioVM(dias, filas));
        }
        _bloques = bloques;

        // Indicadores del mes, como tarjetas con barra.
        Indicadores.Clear();
        foreach (var piso in carriles)
        {
            var o = CalendarioReservas.Ocupacion(piso, activas.Where(r => r.Fila.Datos.IdActivo == piso).Select(r => r.Fila.Datos), _mes.Year, _mes.Month);
            Indicadores.Add(new IndicadorCalendarioVM($"Ocupación · {NombrePiso(piso)}", $"{o.Porcentaje} %", $"{o.NochesOcupadas} de {o.NochesMes} noches · {o.NochesLibres} libres", false,
                "Noches con reserva no anulada de las noches del mes, en este piso", Marca: ColorPiso(piso),
                Barra: [new TramoBarraVM(o.NochesMes == 0 ? 0 : (double)o.NochesOcupadas / o.NochesMes, ColorPiso(piso))]));
        }
        var delMes = activas.Where(r => r.Entrada >= inicioMes && r.Entrada <= finMes).ToList();
        var importe = delMes.Sum(r => r.Fila.Importe);
        var neto = delMes.Sum(r => r.Neto);
        double Parte(decimal a, decimal total) => total <= 0m ? 0 : (double)(Math.Max(0m, a) / total);
        Indicadores.Add(new IndicadorCalendarioVM("Ingresos del mes", Importe0(importe),
            $"{Importe0(neto)} netos · {Importe0(importe - neto)} de comisiones", false,
            "Reservas no anuladas que entran este mes: lo que paga el huésped y lo que queda tras la comisión de la plataforma",
            Sufijo: Formatos.Plural(delMes.Count, "reserva", "reservas"),
            Barra: [new TramoBarraVM(Parte(neto, importe), ColoresCalendario.Neto), new TramoBarraVM(Parte(importe - neto, importe), ColoresCalendario.Comision)]));
        var tasaCobrada = delMes.Sum(r => r.Fila.Datos.TasaCobrada ?? 0m);
        var porCobrar = delMes.Where(r => r.Tasa is ClaseTasa.Pendiente or ClaseTasa.EnlaceEnviado or ClaseTasa.SinCobrarTrasSalida).ToList();
        var tasaPendiente = porCobrar.Sum(r => r.ImporteTasa ?? 0m);
        var sinCalcular = porCobrar.Count(r => r.ImporteTasa is null);
        Indicadores.Add(new IndicadorCalendarioVM("Tasa turística del mes", Formatos.Importe(tasaCobrada + tasaPendiente),
            $"{Formatos.Importe(tasaCobrada)} cobrada · {Formatos.Importe(tasaPendiente)} por cobrar" + (sinCalcular > 0 ? $" ({sinCalcular} sin personas)" : ""), false,
            "Tasa de las reservas con entrada en el mes: la cobrada (en la web o en metálico) y la que falta, con su IVA",
            Barra: [new TramoBarraVM(Parte(tasaCobrada, tasaCobrada + tasaPendiente), ColoresCalendario.Tasa(ClaseTasa.Cobrada).Fuerte),
                    new TramoBarraVM(Parte(tasaPendiente, tasaCobrada + tasaPendiente), ColoresCalendario.Tasa(ClaseTasa.Pendiente).Fuerte)]));
        var deuda = delMes.Where(r => r.Tasa == ClaseTasa.SinCobrarTrasSalida).ToList();
        var nombresDeuda = deuda.Select(r => r.Huesped.Split(' ')[0]).Distinct().ToList();
        Indicadores.Add(new IndicadorCalendarioVM("Tasa sin cobrar tras la salida", deuda.Count == 0 ? "0" : Formatos.Importe(deuda.Sum(r => r.ImporteTasa ?? 0m)),
            deuda.Count == 0 ? "todo cobrado" : $"{Formatos.Plural(nombresDeuda.Count, "huésped", "huéspedes")}: {string.Join(", ", nombresDeuda)}",
            deuda.Count > 0, "Reservas con entrada en el mes cuyo huésped ya se ha ido sin pagar la tasa turística"));
        if (alto && delMes.Sum(r => r.Noches) is var noches and > 0)
            Indicadores.Add(new IndicadorCalendarioVM("Precio medio por noche", Formatos.Importe(Math.Round(importe / noches, 2, MidpointRounding.AwayFromZero)),
                "de las reservas del mes", false, "Importe de las reservas con entrada en el mes entre sus noches"));

        AvisoMes = carriles.Count == 0 ? "No hay pisos con reservas: importa las reservas de Avaibook o vincula sus alojamientos con su activo en Parámetros y tablas › Integraciones › Avaibook · Alojamientos."
            : dibujadas.Count == 0 ? "Este mes no tiene reservas con los filtros puestos." : null;
        Avisar(nameof(AvisoMes), nameof(Leyenda), nameof(LeyendaOrigen));
        MarcarSeleccion();
    }

    private static string Importe0(decimal d) => Math.Round(d, 0, MidpointRounding.AwayFromZero).ToString("N0", Formatos.Cultura) + " €";

    private void RellenarOpciones(ObservableCollection<OpcionVenta> destino, IReadOnlyList<OpcionVenta> opciones, ref OpcionVenta elegida, string propiedad)
    {
        var id = elegida.Id;
        if (destino.Select(o => (o.Id, o.Texto)).SequenceEqual(opciones.Select(o => (o.Id, o.Texto)))) return;
        _rellenando = true;
        try
        {
            destino.Clear();
            foreach (var o in opciones) destino.Add(o);
        }
        finally
        {
            _rellenando = false;
        }
        elegida = destino.FirstOrDefault(o => Equals(o.Id, id)) ?? destino[0];
        Avisar(propiedad);
    }
}
