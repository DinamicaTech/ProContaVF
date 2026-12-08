using System.Collections.ObjectModel;
using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Norma43.Asignacion;
using ProConta.Norma43.Conciliacion;
using ProConta.Norma43.Lineas;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;
using System.Windows.Input;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;

namespace ProConta.Norma43.UI.VistaModelos;

/// <summary>Lo que la pantalla de palabras clave necesita de fuera: la empresa y el ejercicio de trabajo, el operador y cómo abrir Líneas N43.</summary>
public sealed record ContextoPalabrasClaveN43(ContextoSociedadEjercicio Trabajo, Actor Actor, Action<string> Avisar)
{
    /// <summary>Abre Líneas N43 con estas líneas seleccionadas.</summary>
    public Func<IReadOnlyList<int>, Task>? VerLineas { get; init; }
}

/// <summary>Vistas rápidas de la pantalla de palabras clave.</summary>
public enum VistaPalabrasN43 { Todas, VariabilidadAlta, SeSolapan, SinUsar, SinCuenta, Revisadas, Desactivadas }

/// <summary>Una vista rápida con su número de palabras clave.</summary>
public sealed class OpcionVistaPalabrasN43(VistaPalabrasN43 vista, string titulo, string ayuda) : ModeloVista
{
    private int _numero;
    private bool _activa;
    public VistaPalabrasN43 Vista { get; } = vista;
    public string Titulo { get; } = titulo;
    public string Ayuda { get; } = ayuda;
    public int Numero { get => _numero; set => Fijar(ref _numero, value); }
    public bool Activa { get => _activa; set => Fijar(ref _activa, value); }
}

/// <summary>Una palabra clave en la lista de la pantalla de mantenimiento.</summary>
public sealed class FilaPalabraClaveN43VM(ResumenPalabraN43 datos) : ModeloVista
{
    public ResumenPalabraN43 Datos { get; } = datos;
    public int Id => Datos.Id;
    public string Palabra => Datos.PalabraClave2 is { Length: > 0 } p2 ? $"{Datos.PalabraClave}  y  {p2}" : Datos.PalabraClave;
    public string Banco => Datos.Entidad ?? "cualquiera";
    public string Movimientos => TextoSentido(Datos.Sentido);
    public string Cuenta => Datos.Cuenta is { } c ? $"{c} · {Datos.NombreCuenta}"
        : Datos.EsRemesa ? "Remesa (sin cuenta)" : Datos.EsDevolucion ? "Recibo devuelto (sin cuenta)" : "Sin cuenta";
    public int Asignadas => Datos.Asignadas.Count;
    public int SinCuenta => Datos.Encaje.SinCuenta.Count;
    public int OtraCuenta => Datos.Encaje.ConOtra.Count;
    public int? Variabilidad => Datos.Variabilidad.Porcentaje;
    public string TextoVariabilidad => Variabilidad is int v ? $"{v} %" : "—";
    public bool VariabilidadAlta => Variabilidad >= VariabilidadN43.Umbral;
    public bool SeSolapa => Datos.Activa && Datos.SeSolapaCon.Count > 0;
    public DateTime? UltimoUso => Datos.UltimoUso;
    public string TextoUltimoUso => UltimoUso is { } f ? f.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
    public bool Activa => Datos.Activa;
    public bool TieneCuenta => Datos.IdIdentidadContable is not null;
    /// <summary>Activa y dada por buena por el operador: sus avisos no cuentan como incidencia (mantenimiento 2026-12-08).</summary>
    public bool Revisada => Datos.Activa && Datos.Revisada;
    public string? TextoRevisada => Datos.RevisadaEl is { } f
        ? $"Revisada{(Datos.RevisadaPor is { Length: > 0 } p ? $" por {p}" : "")} el {f.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : null;

    /// <summary>Desactivada, Revisada, Se solapa, Revisar (variabilidad alta), Sin usar o Activa.</summary>
    public string Estado => !Datos.Activa ? "Desactivada" : Revisada ? "Revisada" : SeSolapa ? "Se solapa" : VariabilidadAlta ? "Revisar" : Asignadas == 0 ? "Sin usar" : "Activa";

    public string AyudaEstado => Estado switch
    {
        "Desactivada" => "No asigna nada nuevo; las líneas que asignó conservan su cuenta",
        "Revisada" => $"{TextoRevisada}: sus avisos no salen como incidencia hasta que la corrijas o le quites la marca",
        "Se solapa" => $"Encaja con las mismas líneas que {string.Join(", ", Datos.SeSolapaCon)}, con otra cuenta: el motor deja esas {Datos.LineasAmbiguas} línea(s) sin asignar",
        "Revisar" => $"Variabilidad {Variabilidad} %: las líneas que asignó se parecen poco entre sí; puede ser demasiado genérica",
        "Sin usar" => "Aún no ha asignado ninguna línea",
        _ => "Las líneas que asignó son homogéneas",
    };

    public static string TextoSentido(string? sentido) => ReglasPalabrasClave.SentidoDeLinea(sentido) switch
    {
        "D" => "Cargos",
        "H" => "Abonos",
        _ => "Cargos y abonos",
    };
}

/// <summary>
/// Parámetros y tablas › Cobros y pagos › Palabras clave bancarias (norma43/asignacion-cuentas/mantenimiento): todas las palabras clave de la
/// empresa con lo que hacen con las líneas importadas, vistas rápidas para encontrar las demasiado genéricas, las que se solapan o las que no
/// se usan, una ficha con los conceptos agrupados, y corregir, aplicar, desactivar y borrar desde el clic derecho.
/// </summary>
public sealed class PalabrasClaveBancariasVM : ModeloVista
{
    private readonly ServicioLineasN43 _servicio;
    private readonly AsignadorCuentasN43 _asignador;
    private readonly ServicioConciliacionN43 _conciliacion;
    private readonly ConsultaLineasN43 _consulta;
    private readonly IDialogosLineasN43 _dialogos;
    private ContextoPalabrasClaveN43 _contexto;
    private List<FilaPalabraClaveN43VM> _todas = [];
    private IReadOnlyList<FilaPalabraClaveN43VM> _seleccion = [];
    private VistaPalabrasN43 _vista = VistaPalabrasN43.Todas;
    private string _buscar = "";
    private string _banco = BancoTodos;
    private bool _ocupado;
    private bool _soloLectura;

    public const string BancoTodos = "Todos";
    public const string BancoCualquiera = "Cualquiera";

    public PalabrasClaveBancariasVM(ServicioLineasN43 servicio, AsignadorCuentasN43 asignador, ServicioConciliacionN43 conciliacion, ConsultaLineasN43 consulta,
        IDialogosLineasN43 dialogos, ContextoPalabrasClaveN43 contexto)
    {
        _servicio = servicio;
        _asignador = asignador;
        _conciliacion = conciliacion;
        _consulta = consulta;
        _dialogos = dialogos;
        _contexto = contexto;
        Vistas =
        [
            new(VistaPalabrasN43.Todas, "Todas", "Todas las palabras clave activas"),
            new(VistaPalabrasN43.VariabilidadAlta, "Variabilidad alta",
                $"Las líneas que asignaron se parecen poco entre sí (variabilidad ≥ {VariabilidadN43.Umbral} %): puede ser una palabra demasiado genérica"),
            new(VistaPalabrasN43.SeSolapan, "Se solapan con otra", "Encajan con las mismas líneas que otra palabra clave con otra cuenta: el motor deja esas líneas sin asignar"),
            new(VistaPalabrasN43.SinUsar, "Sin usar", "Activas que todavía no han asignado ninguna línea"),
            new(VistaPalabrasN43.SinCuenta, "Sin cuenta", "Remesas y recibos devueltos: no ponen cuenta, marcan la línea para explotarla o conciliarla"),
            new(VistaPalabrasN43.Revisadas, "Revisadas", "Dadas por buenas: sus avisos (variabilidad, solape, sin usar) no salen como incidencia hasta que las corrijas"),
            new(VistaPalabrasN43.Desactivadas, "Desactivadas", "Ya no asignan nada; las líneas que asignaron conservan su cuenta"),
        ];
        Vistas[0].Activa = true;
        VerAsignadasCommand = new ComandoDelegado(() => _ = VerAsignadasAsync(), () => NoVerAsignadas is null && !Ocupado);
        VerEncajesCommand = new ComandoDelegado(() => _ = VerEncajesAsync(), () => NoVerEncajes is null && !Ocupado);
        CorregirCommand = new ComandoDelegado(() => _ = CorregirAsync(), () => NoCorregir is null && !Ocupado);
        AplicarPendientesCommand = new ComandoDelegado(() => _ = AplicarPendientesAsync(), () => NoAplicarPendientes is null && !Ocupado);
        ActivarCommand = new ComandoDelegado(() => _ = ActivarAsync(), () => NoActivar is null && !Ocupado);
        RevisarCommand = new ComandoDelegado(() => _ = RevisarAsync(), () => NoRevisar is null && !Ocupado);
        BorrarCommand = new ComandoDelegado(() => _ = BorrarAsync(), () => NoBorrar is null && !Ocupado);
        AplicarTodasPendientesCommand = new ComandoDelegado(() => _ = AplicarTodasPendientesAsync(), () => NoAplicarTodasPendientes is null && !Ocupado);
        ActualizarCommand = new ComandoDelegado(() => _ = CargarAsync(), () => !Ocupado);
        ElegirVistaCommand = new ComandoDelegado(o => { if (o is OpcionVistaPalabrasN43 v) ElegirVista(v.Vista); });
    }

    public ICommand VerAsignadasCommand { get; }
    public ICommand VerEncajesCommand { get; }
    public ICommand CorregirCommand { get; }
    public ICommand AplicarPendientesCommand { get; }
    public ICommand ActivarCommand { get; }
    public ICommand BorrarCommand { get; }
    public ICommand RevisarCommand { get; }
    public ICommand AplicarTodasPendientesCommand { get; }
    public ICommand ActualizarCommand { get; }
    public ICommand ElegirVistaCommand { get; }

    // Ayudas del clic derecho y de los botones: por qué no se puede o qué hace.
    public string AyudaVerAsignadas => NoVerAsignadas ?? "Abre Líneas N43 con las líneas que asignó esta palabra clave seleccionadas";
    public string AyudaVerEncajes => NoVerEncajes ?? "Todas las líneas cuyo concepto contiene la palabra clave, tengan la cuenta que tengan";
    public string AyudaCorregir => NoCorregir ?? "Texto, alcance o cuenta; mientras escribes dice a cuántas líneas afectaría";
    public string AyudaAplicarPendientes => NoAplicarPendientes ?? "Pone su cuenta a las líneas sin cuenta en que gana esta palabra; antes enseña la lista";
    public string AyudaActivar => NoActivar ?? (TextoActivar == "Desactivar"
        ? "Desactivada no asigna nada nuevo; las líneas que asignó conservan su cuenta" : "Vuelve a asignar cuenta a las líneas en que encaje");
    public string AyudaRevisar => NoRevisar ?? (TextoRevisar == "Marcar como revisada"
        ? "La das por buena: sus avisos (variabilidad alta, solape, sin usar) dejan de salir como incidencia; corregirla quita la marca"
        : "Sus avisos vuelven a salir como incidencia");
    public string AyudaBorrar => NoBorrar ?? "La borra definitivamente";
    public string AyudaAplicarTodasPendientes => NoAplicarTodasPendientes
        ?? "Busca palabra clave para todas las líneas sin cuenta o en la 555 de la empresa; antes enseña la lista con «Cancelar»";

    /// <summary>La vista WPF (la pone quien la crea; el VM no depende de WPF).</summary>
    public object? Vista { get; set; }

    public ContextoPalabrasClaveN43 Contexto { get => _contexto; set => _contexto = value; }

    public IReadOnlyList<OpcionVistaPalabrasN43> Vistas { get; }
    public ObservableCollection<FilaPalabraClaveN43VM> Filas { get; } = [];
    public ObservableCollection<string> Bancos { get; } = [BancoTodos, BancoCualquiera];

    public string Buscar { get => _buscar; set { if (Fijar(ref _buscar, value ?? "")) Filtrar(); } }
    public string Banco { get => _banco; set { if (Fijar(ref _banco, value ?? BancoTodos)) Filtrar(); } }
    public bool Ocupado { get => _ocupado; private set => Fijar(ref _ocupado, value); }

    /// <summary>Sin permiso de edición: se consulta, pero no se corrige, aplica, desactiva ni borra.</summary>
    public bool SoloLectura { get => _soloLectura; set { if (Fijar(ref _soloLectura, value)) AvisarAcciones(); } }

    public VistaPalabrasN43 VistaActiva => _vista;

    public string Pie => $"Palabras clave {Filas.Count} · Líneas asignadas {Filas.Sum(f => f.Asignadas):N0} · Sin cuenta que encajan {Filas.Sum(f => f.SinCuenta):N0}"
                         + (_seleccion.Count > 1 ? $" · Seleccionadas {_seleccion.Count}" : "");

    // ---------- selección y ficha ----------

    public IReadOnlyList<FilaPalabraClaveN43VM> Seleccion => _seleccion;

    /// <summary>La palabra de la ficha: la única seleccionada.</summary>
    public FilaPalabraClaveN43VM? Ficha => _seleccion is [var una] ? una : null;
    public bool HayFicha => Ficha is not null;
    public string TextoSinFicha => _seleccion.Count > 1
        ? $"{_seleccion.Count} palabras clave seleccionadas: clic derecho para marcarlas como revisadas, desactivarlas, activarlas o borrarlas juntas."
        : "Elige una palabra clave para ver qué líneas ha asignado y cuánto se parecen.";

    public IReadOnlyList<GrupoConceptoN43> GruposFicha => Ficha?.Datos.Variabilidad.Grupos.Take(12).ToList() ?? [];
    public string? MasGruposFicha => Ficha?.Datos.Variabilidad.Grupos is { Count: > 12 } g
        ? $"… y {g.Count - 12} conceptos más ({g.Skip(12).Sum(x => x.Lineas)} líneas)" : null;

    /// <summary>Avisos de la ficha: variabilidad alta, solapes, líneas con otra cuenta y las palabras sin cuenta.</summary>
    public IReadOnlyList<string> AvisosFicha
    {
        get
        {
            if (Ficha is not { } f) return [];
            var r = new List<string>();
            var d = f.Datos;
            if (f.VariabilidadAlta)
            {
                var fuera = d.Variabilidad.Grupos.Where(g => g.SeSale).Sum(g => g.Lineas);
                r.Add($"Variabilidad {f.Variabilidad} %. Las {f.Asignadas} líneas que asignó tienen conceptos muy distintos ({fuera} se salen del patrón, en ámbar). " +
                      $"Puede que «{d.PalabraClave}» sea demasiado genérica: añade una segunda palabra o crea palabras más concretas para esos conceptos y desactiva esta.");
            }
            if (f.SeSolapa)
                r.Add($"Encaja con las mismas líneas que {string.Join(", ", d.SeSolapaCon)}, que pone otra cuenta. El motor deja esas líneas sin asignar " +
                      $"({d.LineasAmbiguas} ahora). Corrige o desactiva una de las dos.");
            if (f.OtraCuenta > 0)
                r.Add($"El texto encaja también con {Formatos.Plural(f.OtraCuenta, "línea", "líneas")} que ya tienen otra cuenta (puesta a mano, por otra palabra clave o por el ERP). " +
                      "No se tocan; míralas por si la regla es demasiado amplia.");
            if (!f.TieneCuenta)
                r.Add(d.EsRemesa ? "Remesa: no pone cuenta. La línea se explota en un recibo por factura («Explotar remesa…»)."
                    : d.EsDevolucion ? "Recibo devuelto: no pone cuenta. La línea se concilia con sus facturas devueltas."
                    : "No tiene cuenta: no asigna nada. Corrígela y elige su cuenta.");
            return r;
        }
    }

    public bool SinAvisosFicha => HayFicha && AvisosFicha.Count == 0;

    /// <summary>La palabra de la ficha está revisada: sus avisos se enseñan en gris, con quién y cuándo la revisó.</summary>
    public bool AvisosRevisados => Ficha?.Revisada == true;
    public string? TextoRevisadaFicha => Ficha is { Revisada: true } f ? f.TextoRevisada + ". Sus avisos no cuentan como incidencia hasta que la corrijas." : null;

    public void CambiarSeleccion(IEnumerable<FilaPalabraClaveN43VM> seleccion)
    {
        _seleccion = seleccion.ToList();
        Avisar(nameof(Seleccion), nameof(Ficha), nameof(HayFicha), nameof(TextoSinFicha), nameof(GruposFicha), nameof(MasGruposFicha), nameof(AvisosFicha),
            nameof(SinAvisosFicha), nameof(AvisosRevisados), nameof(TextoRevisadaFicha), nameof(Pie));
        AvisarAcciones();
    }

    // ---------- lectura y filtros ----------

    public async Task CargarAsync()
    {
        Ocupado = true;
        try
        {
            var ids = _seleccion.Select(f => f.Id).ToHashSet();
            var lista = await _servicio.ResumenPalabrasAsync(_contexto.Trabajo.IdSociedad);
            _todas = lista.Select(p => new FilaPalabraClaveN43VM(p)).ToList();
            var bancos = _todas.Select(f => f.Datos.Entidad).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();
            foreach (var b in Bancos.Skip(2).Where(b => !bancos.Contains(b)).ToList()) Bancos.Remove(b);
            foreach (var b in bancos.Where(b => !Bancos.Contains(b))) Bancos.Add(b);
            foreach (var v in Vistas) v.Numero = _todas.Count(f => EnVista(f, v.Vista));
            Filtrar();
            CambiarSeleccion(Filas.Where(f => ids.Contains(f.Id)));
            Releida?.Invoke(ids);
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>La lista se ha vuelto a leer: la vista recupera la selección de estas palabras.</summary>
    public event Action<IReadOnlySet<int>>? Releida;

    public void ElegirVista(VistaPalabrasN43 vista)
    {
        _vista = vista;
        foreach (var v in Vistas) v.Activa = v.Vista == vista;
        Filtrar();
        CambiarSeleccion([]);
    }

    private static bool EnVista(FilaPalabraClaveN43VM f, VistaPalabrasN43 v) => v switch
    {
        VistaPalabrasN43.Todas => f.Activa,
        VistaPalabrasN43.VariabilidadAlta => f.Activa && f.VariabilidadAlta && !f.Revisada,
        VistaPalabrasN43.SeSolapan => f.SeSolapa && !f.Revisada,
        VistaPalabrasN43.SinUsar => f.Activa && f.Asignadas == 0 && !f.Revisada,
        VistaPalabrasN43.Revisadas => f.Revisada,
        VistaPalabrasN43.SinCuenta => f.Activa && !f.TieneCuenta,
        VistaPalabrasN43.Desactivadas => !f.Activa,
        _ => true,
    };

    private void Filtrar()
    {
        var q = _buscar.Trim();
        var visibles = _todas.Where(f => EnVista(f, _vista)
                && (q.Length == 0 || $"{f.Palabra} {f.Cuenta}".Contains(q, StringComparison.OrdinalIgnoreCase))
                && (_banco == BancoTodos || (_banco == BancoCualquiera ? f.Datos.Entidad is null : f.Datos.Entidad == _banco)))
            .OrderByDescending(f => f.Variabilidad ?? -1).ThenBy(f => f.Palabra, StringComparer.Ordinal).ToList();
        Filas.Clear();
        foreach (var f in visibles) Filas.Add(f);
        Avisar(nameof(Pie), nameof(SinFilas));
    }

    public bool SinFilas => Filas.Count == 0;

    // ---------- acciones (texto del motivo si no se puede; null si se puede) ----------

    private string? SinPermiso => _soloLectura ? "Solo consulta: no tienes permiso para cambiar los parámetros." : null;

    public string? NoVerAsignadas => Ficha is not { } f ? "Selecciona una sola palabra clave."
        : f.Asignadas == 0 ? "Aún no ha asignado ninguna línea." : _contexto.VerLineas is null ? "Líneas N43 no está disponible desde aquí." : null;

    public string? NoVerEncajes => Ficha is not { } f ? "Selecciona una sola palabra clave." : f.Datos.Encaje.Total == 0 ? "Ahora no encaja con ninguna línea importada." : null;

    public string? NoCorregir => SinPermiso ?? (Ficha is null ? "Selecciona una sola palabra clave." : null);

    public string? NoAplicarPendientes => SinPermiso ?? (_seleccion.Count == 0 ? "Selecciona una o varias palabras clave."
        : !_seleccion.Any(f => f.Activa && f.TieneCuenta && f.SinCuenta > 0) ? "Ninguna línea sin cuenta encaja con las palabras seleccionadas (activas y con cuenta)." : null);

    /// <summary>«Desactivar» si todas las seleccionadas están activas; si no, «Activar».</summary>
    public string TextoActivar => _seleccion.Count > 0 && _seleccion.All(f => f.Activa) ? "Desactivar" : "Activar";

    public string? NoActivar => SinPermiso ?? (_seleccion.Count == 0 ? "Selecciona una o varias palabras clave." : null);

    public string? NoBorrar => SinPermiso ?? (_seleccion.Count == 0 ? "Selecciona una o varias palabras clave."
        : _seleccion.Any(f => f.Asignadas > 0) ? "Ya asignó líneas: desactívala en lugar de borrarla, para conservar el rastro de qué cuenta puso." : null);

    public string? NoAplicarTodasPendientes => SinPermiso;

    /// <summary>«Quitar la marca de revisada» si todas las seleccionadas lo están; si no, «Marcar como revisada».</summary>
    public string TextoRevisar => _seleccion.Count > 0 && _seleccion.All(f => f.Revisada) ? "Quitar la marca de revisada" : "Marcar como revisada";

    public string? NoRevisar => SinPermiso ?? (_seleccion.Count == 0 ? "Selecciona una o varias palabras clave."
        : _seleccion.Any(f => !f.Activa) ? "Hay palabras desactivadas: no salen como incidencia, no hace falta revisarlas." : null);

    private void AvisarAcciones() => Avisar(nameof(NoVerAsignadas), nameof(NoVerEncajes), nameof(NoCorregir), nameof(NoAplicarPendientes), nameof(TextoActivar),
        nameof(NoActivar), nameof(NoBorrar), nameof(NoAplicarTodasPendientes), nameof(TextoRevisar), nameof(NoRevisar), nameof(AyudaRevisar), nameof(AyudaVerAsignadas), nameof(AyudaVerEncajes), nameof(AyudaCorregir),
        nameof(AyudaAplicarPendientes), nameof(AyudaActivar), nameof(AyudaBorrar), nameof(AyudaAplicarTodasPendientes));

    private AplicacionPalabrasN43 Aplicacion => new(_servicio, _asignador, _conciliacion, _consulta, _dialogos, _contexto.Trabajo, _contexto.Actor, _contexto.Avisar);

    private async Task Ejecutar(Func<Task> accion, string queHacia)
    {
        try
        {
            Ocupado = true;
            await accion();
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores($"No se ha podido {queHacia}", [ErrorDeExcepcion.Explicar(ex, "PalabrasClave.AccionFallida",
                $"No he podido {queHacia}: no se ha cambiado nada que no se haya confirmado.",
                "La base de datos no ha aceptado el cambio (conexión perdida, base de datos ocupada u otra persona cambiando las mismas palabras clave).",
                "Vuelve a intentarlo; si se repite, cierra y abre la pantalla.")], null,
                new OpcionMensaje("Entendido", "Cierra el aviso", Principal: true, Cancelar: true));
        }
        finally
        {
            Ocupado = false;
        }
    }

    public Task VerAsignadasAsync() => Ejecutar(async () =>
    {
        if (NoVerAsignadas is not null || Ficha is not { } f) return;
        await _contexto.VerLineas!(f.Datos.Asignadas);
    }, "abrir las líneas");

    public Task VerEncajesAsync() => Ejecutar(async () =>
    {
        if (NoVerEncajes is not null || Ficha is not { } f) return;
        await VerEncajesAsync(f.Datos.Encaje, f.Datos.Texto);
    }, "enseñar las líneas en que encaja");

    internal async Task VerEncajesAsync(EncajePalabraN43 e, string texto)
    {
        var lineas = (await _consulta.LineasAsync(_contexto.Trabajo.IdSociedad, null, e.Todas)).ToDictionary(l => l.Id);
        string Grupo(int id) => e.SinCuenta.Contains(id) ? "La tomaría al aplicarla" : e.ConEsta.Contains(id) ? "Ya con esta cuenta" : "Otra cuenta: no cambia";
        var filas = e.Todas.Where(lineas.ContainsKey).Select(id => FilaRevisionN43.De(lineas[id], quePasara: Grupo(id))).ToList();
        _dialogos.RevisarLineas(new RevisionLineasN43VM($"Líneas en que encaja {texto}", e.Texto +
            " Si muchas tienen otra cuenta, la palabra clave puede ser demasiado genérica: añade una segunda palabra o limítala al banco o al sentido.", filas, null));
    }

    public Task CorregirAsync() => Ejecutar(async () =>
    {
        if (NoCorregir is not null || Ficha is not { } f) return;
        var vm = new CorregirPalabraN43VM(_servicio, _dialogos, _contexto.Trabajo, f.Datos, Bancos.Skip(2).ToList(), this);
        await vm.CargarAsync();
        if (!_dialogos.CorregirPalabra(vm) || !vm.Guardada) return;
        _contexto.Avisar(vm.Mensaje ?? "Palabra clave corregida.");
        await CargarAsync();
        await PreguntarAplicarAsync(vm);
    }, "corregir la palabra clave");

    /// <summary>
    /// Tras corregir, la misma pregunta que en Líneas N43 (norma43/asignacion-cuentas/guardar-y-aplicar), sin «A esta línea» porque no se
    /// corrige desde ninguna: a todas las pendientes, a todas sus líneas si ha cambiado la cuenta, o ahora no.
    /// </summary>
    private async Task PreguntarAplicarAsync(CorregirPalabraN43VM vm)
    {
        var opciones = new List<(OpcionMensaje Opcion, Func<Task> Accion)>
        {
            (new OpcionMensaje("A todas las pendientes", "Busca palabra clave para todas las líneas sin cuenta o en la 555; antes te enseño la lista", Principal: true),
                async () => await Aplicacion.AplicarAPendientesAsync()),
        };
        if (vm.CuentaCambiada is { } c)
            opciones.Add((new OpcionMensaje($"Aplicar a todas ({c.Texto})",
                $"Pone la {c.CuentaConNombre} a todas las líneas que asignó esta palabra clave, con el criterio de «Asignar cuenta…»; antes te enseño la lista"),
                async () => await Aplicacion.AplicarATodasAsync(c)));
        opciones.Add((new OpcionMensaje("Ahora no", "Podrás hacerlo después con «Aplicar a las pendientes…» o desde Líneas N43", Cancelar: true), () => Task.CompletedTask));
        var i = _dialogos.Preguntar("Aplicar la palabra clave",
            "Has corregido la palabra clave. Las líneas no cambian hasta que la apliques: ¿a cuáles?", null, [.. opciones.Select(o => o.Opcion)]);
        if (i < 0 || i >= opciones.Count || i == opciones.Count - 1) return;
        await opciones[i].Accion();
        await CargarAsync();
    }

    public Task AplicarPendientesAsync() => Ejecutar(async () =>
    {
        if (NoAplicarPendientes is not null) return;
        var ids = await Aplicacion.AplicarAPendientesAsync(_seleccion.Select(f => f.Id).ToList());
        if (ids.Count > 0) await CargarAsync();
    }, "aplicar las palabras clave");

    public Task AplicarTodasPendientesAsync() => Ejecutar(async () =>
    {
        if (NoAplicarTodasPendientes is not null) return;
        var ids = await Aplicacion.AplicarAPendientesAsync();
        if (ids.Count > 0) await CargarAsync();
    }, "aplicar las palabras clave");

    public Task ActivarAsync() => Ejecutar(async () =>
    {
        if (NoActivar is not null) return;
        var activar = !_seleccion.All(f => f.Activa);
        var r = await _servicio.ActivarPalabrasAsync(_contexto.Trabajo.IdSociedad, _seleccion.Select(f => f.Id).ToList(), activar);
        if (!r.EsCorrecto) { MostrarFallo("No se ha cambiado la palabra clave", r.Errores); return; }
        _contexto.Avisar(r.Valor);
        await CargarAsync();
    }, "activar o desactivar las palabras clave");

    public Task RevisarAsync() => Ejecutar(async () =>
    {
        if (NoRevisar is not null) return;
        var marcar = !_seleccion.All(f => f.Revisada);
        var r = await _servicio.MarcarRevisadasAsync(_contexto.Trabajo.IdSociedad, _seleccion.Select(f => f.Id).ToList(), marcar, _contexto.Actor);
        if (!r.EsCorrecto) { MostrarFallo("No se ha cambiado la palabra clave", r.Errores); return; }
        _contexto.Avisar(r.Valor);
        await CargarAsync();
    }, "marcar la palabra clave como revisada");

    public Task BorrarAsync() => Ejecutar(async () =>
    {
        if (NoBorrar is not null) return;
        var sel = _seleccion.ToList();
        var que = sel.Count == 1 ? sel[0].Datos.Texto : $"{sel.Count} palabras clave";
        var i = _dialogos.Preguntar("Borrar la palabra clave",
            $"¿Borro {que}? No ha asignado ninguna línea, así que no se pierde ningún rastro.", null,
            new OpcionMensaje("Cancelar", "No borra nada", Cancelar: true), new OpcionMensaje("Borrar", "La borra definitivamente", Peligro: true));
        if (i != 1) return;
        var textos = new List<string>();
        foreach (var f in sel)
        {
            var r = await _servicio.BorrarPalabraAsync(_contexto.Trabajo.IdSociedad, f.Id);
            if (!r.EsCorrecto) { MostrarFallo("No se ha borrado la palabra clave", r.Errores); break; }
            textos.Add(r.Valor);
        }
        if (textos.Count > 0) _contexto.Avisar(textos.Count == 1 ? textos[0] : $"{textos.Count} palabras clave borradas.");
        await CargarAsync();
    }, "borrar la palabra clave");

    private void MostrarFallo(string titulo, IReadOnlyList<Error> errores) =>
        _dialogos.MostrarErrores(titulo, errores, null, new OpcionMensaje("Entendido", "Cierra el aviso; no se ha cambiado nada", Principal: true, Cancelar: true));
}
