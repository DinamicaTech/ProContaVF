using System.Collections.ObjectModel;
using System.Windows.Input;
using ProConta.Inicio.CierreMensual;
using ProConta.Nucleo.Resultados;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Contenedor;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Modelos;

namespace ProConta.Inicio.UI.CierreMensual;

/// <summary>Icono y texto de un estado: nunca solo con color.</summary>
internal static class TextosCierre
{
    public static string Icono(EstadoPunto e) => e switch
    {
        EstadoPunto.Hecho => "✓",
        EstadoPunto.Falta => "✕",
        EstadoPunto.DadoPorBueno => "✓ⁿ",
        EstadoPunto.EnCurso => "…",
        _ => "·",
    };

    public static string Texto(EstadoPunto e) => e switch
    {
        EstadoPunto.Hecho => "Hecho",
        EstadoPunto.Falta => "Falta",
        EstadoPunto.DadoPorBueno => "Dado por bueno",
        EstadoPunto.EnCurso => "En curso",
        _ => "No toca",
    };
}

/// <summary>Cabecera de un mes en la rejilla: nombre corto y la pastilla con su estado.</summary>
public sealed class MesCierreVM(MesCierre mes, PantallaCierreMensualVM pantalla) : ModeloVista
{
    private bool _elegido;

    public MesCierre Mes { get; } = mes;
    public int Numero => Mes.Mes;
    public string Corto => MesCierre.Capital(Mes.Nombre[..3]);
    public string Nombre => MesCierre.Capital(Mes.Nombre);
    public EstadoMes Estado => Mes.Estado;
    public string TextoEstado => Mes.TextoEstado;
    public string Ayuda => $"{Nombre} de {Mes.Ejercicio}: {TextoEstado.ToLowerInvariant()}" + (Mes.Revision is { } r ? $". Revisado el {r.FechaRevision:dd/MM/yyyy HH:mm}{(string.IsNullOrWhiteSpace(r.Operador) ? "" : $" por {r.Operador}")}" : "") +
        ". Pulsa para ver su lista.";
    public bool Elegido { get => _elegido; set => Fijar(ref _elegido, value); }
    public ICommand ElegirCommand { get; } = new ComandoDelegado(() => pantalla.Elegir(mes.Mes));
}

/// <summary>Una celda de la rejilla: un punto en un mes.</summary>
public sealed class CeldaCierreVM(PuntoMes punto, MesCierre mes, PantallaCierreMensualVM pantalla)
{
    public EstadoPunto Estado => punto.Estado;
    public string Icono => TextosCierre.Icono(punto.Estado);
    public string Ayuda => $"{punto.Definicion.Titulo} · {mes.Nombre}: {TextosCierre.Texto(punto.Estado).ToLowerInvariant()}. {punto.Detalle}" +
        (punto.Nota is { } n ? $" Nota: «{n.Nota}»." : "");
    public ICommand ElegirCommand { get; } = new ComandoDelegado(() => pantalla.Elegir(mes.Mes, punto.Definicion.Punto));
}

/// <summary>Fila de la rejilla: un punto con sus 12 celdas, y el grupo si es el primero de su grupo.</summary>
public sealed class FilaCierreVM(DefinicionPunto definicion, string? grupo, IReadOnlyList<CeldaCierreVM> celdas)
{
    public string Titulo => definicion.Titulo;
    public string? Grupo => grupo;
    public bool PrimeraDelGrupo => grupo is not null;
    public string Ayuda => $"{definicion.QueMira} Se resuelve en {definicion.Destino.Nombre}.";
    public IReadOnlyList<CeldaCierreVM> Celdas => celdas;
}

/// <summary>Un punto de la lista del mes elegido.</summary>
public sealed class PuntoCierreVM(PuntoMes punto, string? grupo, bool puedeAbrir)
{
    public PuntoMes Punto { get; } = punto;
    public string? Grupo => grupo;
    public bool PrimeraDelGrupo => grupo is not null;
    public EstadoPunto Estado => Punto.Estado;
    public string Icono => TextosCierre.Icono(Punto.Estado);
    public string TextoEstado => TextosCierre.Texto(Punto.Estado);
    public string Titulo => Punto.Definicion.Titulo;
    public string Detalle => Punto.Detalle;
    public bool TieneNota => Punto.Nota is not null;
    public string TextoNota => Punto.Nota is { } n ? $"Dado por bueno por {(string.IsNullOrWhiteSpace(n.Operador) ? "un operador" : n.Operador)} el {n.FechaHora:dd/MM/yyyy}: «{n.Nota}»" : "";
    public string Pantalla => Punto.Pantalla.Nombre;
    public string AyudaAbrir => puedeAbrir ? $"Abre {Punto.Pantalla.Nombre}" : $"{Punto.Pantalla.Nombre} no se puede abrir desde aquí";
    public string Ayuda => $"{Punto.Definicion.QueMira} Doble clic o Intro: abre {Punto.Pantalla.Nombre}. Botón derecho: más opciones.";
}

/// <summary>
/// Pantalla Contabilidad › Cierre mensual (contabilidad/procesos/cierre-mensual, maqueta v1 aprobada el 2026-12-26 10:46): rejilla de los 12 meses por
/// los 14 puntos y la lista del mes elegido. Cada punto abre la pantalla que lo resuelve; se puede dar por bueno con una nota; el mes se marca como
/// revisado cuando ha terminado y no le falta nada. «Revisado» es informativo y no bloquea nada.
/// </summary>
public sealed class PantallaCierreMensualVM : ModeloVista, IPestanaTrabajo
{
    private readonly ModuloCierreMensual _modulo;
    private object? _vista;
    private ListaCierreMensual? _lista;
    private int _mes;
    private PuntoCierreVM? _punto;
    private bool _cargando;
    private string? _error;

    internal PantallaCierreMensualVM(ModuloCierreMensual modulo)
    {
        _modulo = modulo;
        _mes = Math.Clamp(DateTime.Today.Year == Ctx.Ejercicio ? DateTime.Today.Month - 1 : 12, 1, 12);
        ActualizarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !_cargando);
        AbrirCommand = new ComandoDelegado(p => Abrir(p as PuntoCierreVM ?? _punto), p => (p as PuntoCierreVM ?? _punto) is { } x && _modulo.Accion(x.Punto) is not null);
        DarPorBuenoCommand = new ComandoDelegado(p => _ = DarPorBuenoAsync(p as PuntoCierreVM ?? _punto),
            p => !_cargando && (p as PuntoCierreVM ?? _punto) is { Estado: EstadoPunto.Falta });
        QuitarDadoPorBuenoCommand = new ComandoDelegado(p => _ = QuitarDadoPorBuenoAsync(p as PuntoCierreVM ?? _punto),
            p => !_cargando && (p as PuntoCierreVM ?? _punto) is { TieneNota: true });
        MarcarCommand = new ComandoDelegado(() => _ = MarcarAsync(), () => !_cargando && MesElegido?.NoSePuedeMarcar is null && MesElegido?.Revision is null);
        VolverAMarcarCommand = new ComandoDelegado(() => _ = MarcarAsync(), () => !_cargando && MesElegido is { Estado: EstadoMes.CambiadoTrasRevisar, NoSePuedeMarcar: null });
        QuitarMarcaCommand = new ComandoDelegado(() => _ = QuitarMarcaAsync(), () => !_cargando && MesElegido?.Revision is not null);
        VerEnDiarioCommand = new ComandoDelegado(() => _ = VerEnDiarioAsync(), () => MesElegido?.Cambios.Any(c => c.Cambio != CambioAsiento.Borrado) == true && Ctx.VerEnDiario is not null);
    }

    private ContextoCierreMensual Ctx => _modulo.Contexto;

    // ---------- pestaña ----------
    public string Titulo => "Cierre mensual";
    public string Ayuda => $"Lista de comprobación de cada mes de {Ctx.Ejercicio} de {Ctx.RazonSocial}";
    public string Icono => "check";
    public bool TieneCambios => false;
    public bool GuardadoFallido => false;
    public object Vista => _vista ??= new VistaCierreMensual { DataContext = this };
    public IReadOnlyList<string> DescribirCambios() => [];
    public Task<bool> GuardarAsync() => Task.FromResult(true);
    public void Descartar() { }
    public void AlCerrar() => _modulo.PantallaCerrada();

    // ---------- datos ----------
    public string Subtitulo => $"{Ctx.RazonSocial} · ejercicio {Ctx.Ejercicio}";
    public ObservableCollection<MesCierreVM> Meses { get; } = [];
    public ObservableCollection<FilaCierreVM> Filas { get; } = [];
    public ObservableCollection<PuntoCierreVM> Puntos { get; } = [];
    public bool Cargando { get => _cargando; private set { if (Fijar(ref _cargando, value)) Avisar(nameof(TextoCarga)); } }
    public string TextoCarga => _cargando ? "Revisando los 12 meses…" : "";
    public string? Error { get => _error; private set { if (Fijar(ref _error, value)) Avisar(nameof(HayError)); } }
    public bool HayError => _error is not null;
    public string Resumen => _lista?.Resumen ?? "";

    public MesCierre? MesElegido => _lista?.Meses[_mes - 1];
    public string TituloMes => MesElegido is { } m ? $"{MesCierre.Capital(m.Nombre)} de {m.Ejercicio}" : "";
    public string EstadoMesElegido => MesElegido?.TextoEstado ?? "";
    public EstadoMes? Estado => MesElegido?.Estado;

    public PuntoCierreVM? PuntoElegido { get => _punto; set => Fijar(ref _punto, value); }

    // ---------- pie ----------
    public bool VerMarcar => MesElegido is { Revision: null };
    public bool VerQuitarMarca => MesElegido?.Revision is not null;
    public bool VerVolverAMarcar => MesElegido is { Estado: EstadoMes.CambiadoTrasRevisar };
    public bool HayCambios => MesElegido is { Estado: EstadoMes.CambiadoTrasRevisar };
    public string TextoMarcar => MesElegido is { } m ? $"Marcar {m.Nombre} como revisado" : "Marcar como revisado";
    public string AyudaMarcar => MesElegido is { } m
        ? m.NoSePuedeMarcar ?? $"Guarda que has revisado {m.Nombre}, con tu nombre y la fecha de hoy"
        : "";
    public string TextoPie => MesElegido switch
    {
        null => "",
        { Estado: EstadoMes.Revisado } m => $"Mes revisado el {m.Revision!.FechaRevision:dd/MM/yyyy}{Por(m.Revision.Operador)}. Si se graba, modifica o borra un asiento con fecha de este mes, aquí se señala como «Cambiado tras revisar».",
        { Estado: EstadoMes.CambiadoTrasRevisar } m => $"Ha cambiado después de revisarlo ({m.Revision!.FechaRevision:dd/MM/yyyy}{Por(m.Revision.Operador)}). Mira el cambio y vuelve a marcar el mes.",
        { Terminado: false } m => $"{MesCierre.Capital(m.Nombre)} todavía no ha terminado: se puede marcar como revisado a partir del día 1 del mes siguiente.",
        { } m when m.Puntos.Count(p => p.Pendiente) is var n and > 0 => $"Quedan {n} {(n == 1 ? "punto" : "puntos")} por resolver o dar por buenos con una nota (botón derecho sobre el punto).",
        _ => "No falta nada: ya puedes marcar el mes como revisado.",
    };
    public IReadOnlyList<string> Cambios => MesElegido?.Cambios.Select(c => c.Texto).ToList() ?? [];

    private static string Por(string? operador) => string.IsNullOrWhiteSpace(operador) ? "" : $" por {operador}";

    // ---------- comandos ----------
    public ICommand ActualizarCommand { get; }
    public ICommand AbrirCommand { get; }
    public ICommand DarPorBuenoCommand { get; }
    public ICommand QuitarDadoPorBuenoCommand { get; }
    public ICommand MarcarCommand { get; }
    public ICommand VolverAMarcarCommand { get; }
    public ICommand QuitarMarcaCommand { get; }
    public ICommand VerEnDiarioCommand { get; }

    /// <summary>Vuelve a calcular la lista de los 12 meses; conserva el mes y el punto elegidos.</summary>
    public async Task CargarAsync()
    {
        if (Cargando) return;
        Cargando = true;
        CommandManager.InvalidateRequerySuggested();
        try
        {
            _lista = await Ctx.Servicio.ListaAsync(Ctx.IdSociedad, Ctx.Ejercicio);
            Error = null;
            Pintar(_punto?.Punto.Definicion.Punto);
        }
        catch (Exception ex)
        {
            Error = "No he podido revisar los meses: " + ex.Message.TrimEnd('.') + ". Pulsa «Actualizar» para intentarlo de nuevo; si sigue fallando, mira Configuración › Registro de errores.";
        }
        finally
        {
            Cargando = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    internal void Elegir(int mes, PuntoCierre? punto = null)
    {
        _mes = mes;
        foreach (var m in Meses) m.Elegido = m.Numero == mes;
        PintarMes(punto ?? _punto?.Punto.Definicion.Punto);
    }

    private void Pintar(PuntoCierre? punto)
    {
        if (_lista is null) return;
        Meses.Clear();
        foreach (var m in _lista.Meses) Meses.Add(new MesCierreVM(m, this) { Elegido = m.Mes == _mes });
        Filas.Clear();
        GrupoCierre? anterior = null;
        foreach (var def in CatalogoPuntosCierre.Todos)
        {
            var grupo = anterior == def.Grupo ? null : CatalogoPuntosCierre.Texto(def.Grupo);
            anterior = def.Grupo;
            Filas.Add(new FilaCierreVM(def, grupo, _lista.Meses.Select(m => new CeldaCierreVM(m.Puntos[(int)def.Punto], m, this)).ToList()));
        }
        Avisar(nameof(Resumen));
        PintarMes(punto);
    }

    private void PintarMes(PuntoCierre? punto)
    {
        Puntos.Clear();
        if (MesElegido is { } mes)
        {
            GrupoCierre? anterior = null;
            foreach (var p in mes.Puntos)
            {
                var grupo = anterior == p.Definicion.Grupo ? null : CatalogoPuntosCierre.Texto(p.Definicion.Grupo);
                anterior = p.Definicion.Grupo;
                Puntos.Add(new PuntoCierreVM(p, grupo, _modulo.Accion(p) is not null));
            }
        }
        PuntoElegido = Puntos.FirstOrDefault(p => p.Punto.Definicion.Punto == punto) ?? Puntos.FirstOrDefault(p => p.Estado == EstadoPunto.Falta) ?? Puntos.FirstOrDefault();
        Avisar(nameof(MesElegido), nameof(TituloMes), nameof(EstadoMesElegido), nameof(Estado), nameof(VerMarcar), nameof(VerQuitarMarca), nameof(VerVolverAMarcar),
            nameof(HayCambios), nameof(TextoMarcar), nameof(AyudaMarcar), nameof(TextoPie), nameof(Cambios));
        CommandManager.InvalidateRequerySuggested();
    }

    private void Abrir(PuntoCierreVM? p)
    {
        if (p is null) return;
        if (_modulo.Accion(p.Punto) is { } accion) accion();
        else Ctx.Avisar($"{p.Pantalla} no se puede abrir desde el cierre mensual.");
    }

    private async Task DarPorBuenoAsync(PuntoCierreVM? p)
    {
        if (p is null || MesElegido is not { } mes) return;
        var nota = _modulo.Dialogos.PedirNota($"Dar por bueno · {p.Titulo}",
            $"{MesCierre.Capital(mes.Nombre)} de {mes.Ejercicio}. Falta: {p.Detalle}");
        if (nota is null) return;
        await Hacer("No he guardado la nota", () => Ctx.Servicio.DarPorBuenoAsync(Ctx.IdSociedad, Ctx.Ejercicio, mes.Mes, p.Punto.Definicion.Punto, nota, Ctx.Actor),
            $"«{p.Titulo}» dado por bueno en {mes.Nombre}");
    }

    private async Task QuitarDadoPorBuenoAsync(PuntoCierreVM? p)
    {
        if (p is null || MesElegido is not { } mes) return;
        await Hacer("No he quitado el «dado por bueno»", () => Ctx.Servicio.QuitarDadoPorBuenoAsync(Ctx.IdSociedad, Ctx.Ejercicio, mes.Mes, p.Punto.Definicion.Punto),
            $"«{p.Titulo}» vuelve a contar en {mes.Nombre}");
    }

    private async Task MarcarAsync()
    {
        if (MesElegido is not { } mes) return;
        await Hacer($"No he marcado {mes.Nombre} como revisado", () => Ctx.Servicio.MarcarRevisadoAsync(Ctx.IdSociedad, Ctx.Ejercicio, mes.Mes, Ctx.Actor),
            $"{MesCierre.Capital(mes.Nombre)} marcado como revisado");
    }

    private async Task QuitarMarcaAsync()
    {
        if (MesElegido is not { } mes) return;
        var r = _modulo.Dialogos.Preguntar($"Quitar la marca de revisado de {mes.Nombre}",
            $"{MesCierre.Capital(mes.Nombre)} volverá a estar pendiente de revisar. Las notas de los puntos dados por buenos se conservan.", null,
            new OpcionMensaje("Quitar la marca", $"Deja {mes.Nombre} pendiente de revisar", Principal: true),
            new OpcionMensaje("Cancelar", "No cambia nada", Cancelar: true));
        if (r != 0) return;
        await Hacer("No he quitado la marca de revisado", () => Ctx.Servicio.QuitarMarcaAsync(Ctx.IdSociedad, Ctx.Ejercicio, mes.Mes), $"{MesCierre.Capital(mes.Nombre)} vuelve a estar pendiente de revisar");
    }

    private async Task VerEnDiarioAsync()
    {
        if (MesElegido is not { } mes || Ctx.VerEnDiario is not { } ver) return;
        var ids = mes.Cambios.Where(c => c.Cambio != CambioAsiento.Borrado).Select(c => c.IdAsiento).Distinct().ToList();
        if (ids.Count > 0) await ver(ids);
    }

    private async Task Hacer(string titulo, Func<Task<Resultado>> accion, string hecho)
    {
        var r = await accion();
        if (!r.EsCorrecto)
        {
            _modulo.Dialogos.MostrarErrores(titulo, r.Errores);
            return;
        }
        Ctx.Avisar(hecho);
        await CargarAsync();
    }
}
