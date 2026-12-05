using System.Globalization;
using System.Windows.Input;
using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.TipologiasAsientos;
using ProConta.Contabilidad.UI.Asientos;
using ProConta.Contabilidad.UI.Diario;
using ProConta.UI.Base.Comandos;
using ProConta.UI.Base.Controles;
using ProConta.UI.Base.Formato;
using ProConta.UI.Base.Modelos;
using ProConta.UI.Base.Tablas;

namespace ProConta.Contabilidad.UI.TipologiasAsientos;

/// <summary>Un apunte de una firma como etiqueta («D 6···»), en rojo si no coincide con la forma con que se compara.</summary>
public sealed record ChipFirmaVM(ApunteFirma Apunte, bool Diferente)
{
    public string Texto => Apunte.ToString();
    public bool Debe => Apunte.Lado == 'D';
    public string Ayuda => (Apunte.Lado switch { 'D' => "Al Debe, cuenta ", FirmaAsiento.SinLado => "Al Debe o al Haber, cuenta ", 'H' => "Al Haber, cuenta ", _ => "" }) + Apunte.Cuenta + (Diferente ? " · no coincide con la otra forma" : "");

    public static IReadOnlyList<ChipFirmaVM> De(IReadOnlyList<ApunteFirma> firma, IReadOnlyList<ApunteFirma>? otra = null)
    {
        var dif = otra is null ? null : FirmaAsiento.Diferentes(firma, otra);
        return firma.Select((a, i) => new ChipFirmaVM(a, dif?[i] ?? false)).ToList();
    }
}

/// <summary>Una vista de la izquierda (revisión u origen) con su recuento.</summary>
public sealed class VistaTipologiaVM(string clave, string texto, string ayuda, ICommand elegir) : ModeloVista
{
    private int _recuento;
    private bool _elegida;
    public string Clave { get; } = clave;
    public string Texto { get; } = texto;
    public string Ayuda { get; } = ayuda;
    public ICommand Elegir { get; } = elegir;
    public int Recuento { get => _recuento; set => Fijar(ref _recuento, value); }
    public bool Elegida { get => _elegida; set => Fijar(ref _elegida, value); }
}

/// <summary>Una fila de la lista: una forma o la cabecera de un origen («Compras · 10 formas · 412 asientos»).</summary>
public sealed class FilaFormaVM
{
    private FilaFormaVM(FormaAsiento? forma, string? grupo) { Forma = forma; Grupo = grupo; }
    public static FilaFormaVM De(FormaAsiento f) => new(f, null);
    public static FilaFormaVM DeGrupo(string texto) => new(null, texto);

    public FormaAsiento? Forma { get; }
    public string? Grupo { get; }
    public bool EsGrupo => Grupo is not null;

    public string Tipologia => Forma?.Tipologia ?? Grupo!;
    public string? Letra => Forma?.Letra is { } l ? $"forma {l}" : null;
    public string AyudaLetra => Forma is { } f && f.VariasFormas
        ? $"Esta tipología ha dado {f.Hermanas.Count} formas distintas en {TextoTipologias.Programa(f.Programa)}: la A es la más frecuente" : "";
    public string Programa => Forma is { } f ? TextoTipologias.Programa(f.Programa) : "";
    public bool EsProConta => Forma?.Programa == ProgramaAsiento.ProConta;
    public bool Distinta => Forma?.DistintaDeContraste == true;
    public string AyudaPrograma => Forma is not { } f ? ""
        : (f.Programa == ProgramaAsiento.ProConta ? "Asientos grabados por ProContaVF" : "Asientos importados de ContaSol")
          + (f.DistintaDeContraste ? $" · ≠ {Otro(f)} generaba otras formas para esta tipología" : "");
    public IReadOnlyList<ChipFirmaVM> Firma => Forma is { } f ? ChipFirmaVM.De(f.Firma) : [];
    public string TextoFirma => Forma?.TextoFirma ?? "";
    public string Apuntes => Forma is { } f ? Formatos.Recuento(f.NumeroApuntes) : "";
    public string Asientos => Forma is { } f ? Formatos.Recuento(f.NumeroAsientos) : "";
    public string Ultimo => Forma is { } f ? Formatos.Fecha(f.Ultimo) : "";
    public string Revision => Forma is { } f ? TextoTipologias.Estado(f.Estado) : "";
    public EstadoForma Estado => Forma?.Estado ?? EstadoForma.SinRevisar;
    public string AyudaRevision => Forma is { } f ? TipologiasAsientosVM.TextoRevision(f) : "";

    // Orden por columnas (clic en el título): por valor.
    public int ApuntesOrden => Forma?.NumeroApuntes ?? 0;
    public int AsientosOrden => Forma?.NumeroAsientos ?? 0;
    public DateTime UltimoOrden => Forma?.Ultimo ?? DateTime.MinValue;

    internal static string Otro(FormaAsiento f) => f.Programa == ProgramaAsiento.ProConta ? "ContaSol" : "ProConta";
}

/// <summary>Un apunte del asiento de muestra: su apunte de la firma, la subcuenta, el nombre, el concepto y los importes.</summary>
public sealed record LineaMuestraVM(ApunteDiario Apunte, string FirmaApunte, bool Diferente, bool NoCuenta)
{
    public string Subcuenta => Apunte.Cuenta;
    public string Nombre => Apunte.NombreCuenta;
    public string Concepto => Apunte.Concepto;
    public string Debe => Apunte.Debe == 0m ? "" : Formatos.Numero(Apunte.Debe);
    public string Haber => Apunte.Haber == 0m ? "" : Formatos.Numero(Apunte.Haber);
    public string Ayuda => NoCuenta ? "Ajuste de redondeo: no cuenta en la firma"
        : Diferente ? "Este apunte no está en la forma A de la tipología" : $"Apunte {Apunte.Orden}";
}

/// <summary>Una de las formas de la tipología en la comparación A/B, con los apuntes distintos marcados.</summary>
public sealed record FormaComparadaVM(string Titulo, IReadOnlyList<ChipFirmaVM> Firma, bool Elegida);

/// <summary>
/// Pantalla Contabilidad › Tipologías de asientos (contabilidad/asientos/analisis-por-tipologia-de-asientos, maqueta v3): una fila por forma
/// de asiento (programa + tipología + firma) del periodo, vistas con su recuento, el asiento de muestra debajo con el porqué de su tipología,
/// el contraste con el otro programa y la comparación de las formas de una tipología; la marca de revisión se guarda por forma.
/// </summary>
public sealed class TipologiasAsientosVM : ModeloVista
{
    private const string VistaPrefijo = "v:";
    private const string OrigenPrefijo = "o:";

    private readonly ContextoDiario _ctx;
    private readonly IFuenteTipologias _fuente;
    private readonly IDialogosDiario _dialogos;
    private readonly Func<DateTimeOffset> _ahora;

    private DatosDiario _datos = DatosDiario.Vacio;
    private DatosOrigenTipologias _origen = DatosOrigenTipologias.Vacio;
    private IReadOnlyList<AsientoClasificado> _clasificados = [];
    private IReadOnlyList<RevisionForma> _revisiones = [];
    private IReadOnlyList<FormaAsiento> _formas = [];
    private IReadOnlyList<FormaAsiento> _visibles = [];
    private IReadOnlyList<FilaFormaVM> _filas = [];
    private FilaFormaVM? _fila;
    private string? _claveElegida;
    private int _muestra;
    private bool _comparando, _contrastando;
    private bool _cargando, _iniciada;
    private string? _error;

    private string _periodo = "";
    private NivelComparacion _nivel = NivelComparacion.EfectoFiscal;
    private GeneradoPor _generado = GeneradoPor.Ambos;
    private string _texto = "";
    private string _vista = VistaPrefijo + VistaTipologias.Todas;

    public TipologiasAsientosVM(ContextoDiario contexto, IFuenteTipologias fuente, IDialogosDiario dialogos, Func<DateTimeOffset>? ahora = null)
    {
        _ctx = contexto;
        _fuente = fuente;
        _dialogos = dialogos;
        _ahora = ahora ?? (() => DateTimeOffset.Now);
        var elegir = new ComandoDelegado(p => { if (p is string clave) Vista = clave; });
        VistasRevision =
        [
            new(VistaPrefijo + VistaTipologias.Todas, "Todas las formas", "Todas las formas de asiento del periodo", elegir),
            new(VistaPrefijo + VistaTipologias.SinRevisar, "Sin revisar", "Formas que nadie ha marcado como revisadas: sin marca, marcadas para revisar o nuevas", elegir),
            new(VistaPrefijo + VistaTipologias.VariasFormas, "Con varias formas", "Tipologías que han dado asientos distintos en el mismo programa: lo más sospechoso", elegir),
            new(VistaPrefijo + VistaTipologias.DistintasDeContraste, "Distintas de ContaSol", "Tipologías en las que ProConta genera una forma que ContaSol no tenía, o al revés", elegir),
            new(VistaPrefijo + VistaTipologias.Revisadas, "Revisadas", "Formas ya marcadas como revisadas", elegir),
        ];
        VistasOrigen = OrigenesTipologia.Todos.Select(o => new VistaTipologiaVM(OrigenPrefijo + o, o, $"Solo las formas de asientos de {o.ToLower(CultureInfo.CurrentCulture)}", elegir)).ToList();

        RecalcularCommand = new ComandoDelegado(() => _ = CargarAsync());
        ExportarCommand = new ComandoDelegado(() => _ = ExportarAsync(), () => _visibles.Count > 0);
        QuitarFiltrosCommand = new ComandoDelegado(QuitarFiltros);
        AnteriorCommand = new ComandoDelegado(() => MoverMuestra(-1), () => _muestra > 0);
        SiguienteCommand = new ComandoDelegado(() => MoverMuestra(1), () => Elegida is { } f && _muestra < f.NumeroAsientos - 1);
        CompararCommand = new ComandoDelegado(() => { Comparando = !Comparando; }, () => Elegida?.VariasFormas == true);
        ContrastarCommand = new ComandoDelegado(() => { Contrastando = !Contrastando; }, () => Elegida?.Contraste.Count > 0);

        AccionRevisada = new("Marcar la forma como revisada", "Da por buenos los asientos de esta forma y los que se graben después con la misma forma", () => _ = MarcarAsync(MarcaForma.Revisada));
        AccionParaRevisar = new("Marcar la forma para revisar…", "Deja la forma pendiente con una nota de qué hay que mirar; quita el revisado", () => _ = MarcarAsync(MarcaForma.ParaRevisar));
        AccionQuitarMarca = new("Quitar la marca de revisión", "Vuelve la forma a «Sin revisar» (o «Forma nueva» si su tipología ya se revisó antes de que apareciera)", () => _ = MarcarAsync(MarcaForma.Ninguna));
        AccionOtraMuestra = new("Ver otro asiento de muestra", "Enseña el siguiente asiento de la misma forma (◀ ▶ debajo)", () => MoverMuestra(1));
        AccionComparar = new("Comparar con las otras formas de la tipología", "Pone debajo las formas de esta tipología con los apuntes que no coinciden en rojo", () => Comparando = true);
        AccionContrastar = new("Contrastar con ContaSol", "Pone debajo el asiento de muestra del otro programa para la misma tipología", () => Contrastando = true);
        AccionVerAsientos = new("Ver los asientos en la pantalla Asientos", "Abre la pantalla Asientos con solo los asientos de esta forma", VerAsientos);
        AccionVerMuestra = new("Ver el asiento de muestra", "Abre el asiento de muestra en la pantalla de asiento (doble clic)", VerMuestra);
        AccionCopiarFirma = new("Copiar la firma", "Copia al portapapeles la tipología y su firma («D 6··· · D 4720 · H 4100»)", CopiarFirma);
        ActualizarAcciones();
    }

    // ---------- lo que abre fuera de la pantalla (lo conecta el módulo) ----------

    /// <summary>Abre la pantalla Asientos con solo estos asientos y la etiqueta del filtro.</summary>
    public Action<IReadOnlyCollection<int>, string>? VerAsientosEnPantalla { get; set; }
    /// <summary>Abre un asiento en la pantalla de asiento.</summary>
    public Action<AsientoDiario>? AbrirAsiento { get; set; }
    public EnlacesOrigenAsiento? Enlaces { get; set; }
    public Action<string>? AbrirFichero { get; set; }

    public ICommand RecalcularCommand { get; }
    public ICommand ExportarCommand { get; }
    public ICommand QuitarFiltrosCommand { get; }
    public ICommand AnteriorCommand { get; }
    public ICommand SiguienteCommand { get; }
    public ICommand CompararCommand { get; }
    public ICommand ContrastarCommand { get; }

    // ---------- carga ----------

    public async Task IniciarAsync()
    {
        if (_iniciada) return;
        _iniciada = true;
        await CargarAsync();
    }

    /// <summary>Lee los asientos del ejercicio de trabajo y del anterior, sus documentos y las marcas, y vuelve a clasificar.</summary>
    public async Task CargarAsync()
    {
        _cargando = true;
        _error = null;
        AvisarEstado();
        try
        {
            var ejercicios = await _ctx.Fuente.EjerciciosAsync(_ctx.Trabajo.IdSociedad);
            var trabajo = ejercicios.FirstOrDefault(e => e.IdSociedadEjercicio == _ctx.Trabajo.IdSociedadEjercicio)
                          ?? new EjercicioDiario(_ctx.Trabajo.IdSociedadEjercicio, _ctx.Trabajo.Ejercicio, false, null);
            var anterior = ejercicios.FirstOrDefault(e => e.Ejercicio == trabajo.Ejercicio - 1);
            IReadOnlyList<EjercicioDiario> cargar = anterior is null ? [trabajo] : [anterior, trabajo];
            _datos = await _ctx.Fuente.CargarAsync(_ctx.Trabajo.IdSociedad, cargar);
            _origen = await _fuente.DocumentosAsync(_ctx.Trabajo.IdSociedad, cargar.Select(e => e.IdSociedadEjercicio).ToList());
            _revisiones = await _fuente.RevisionesAsync(_ctx.Trabajo.IdSociedad);
            _clasificados = CalculadoraFormas.Clasificar(_datos.Asientos, _origen.Documentos);
            if (Enlaces is { } enlaces) await enlaces.ActualizarAsync();
        }
        catch (Exception ex)
        {
            _error = FallosLectura.Leer(ex, "leer los asientos y sus documentos de origen", "«Recalcular» (F5)");
            _datos = DatosDiario.Vacio;
            _clasificados = [];
        }
        finally { _cargando = false; }
        PonerPeriodos();
        Agrupar();
    }

    private EjercicioDiario? Trabajo => _datos.Ejercicios.FirstOrDefault(e => e.IdSociedadEjercicio == _ctx.Trabajo.IdSociedadEjercicio) ?? _datos.Ejercicios.LastOrDefault();

    public string Subtitulo => "Un asiento de muestra por cada forma distinta de asiento, para revisar pocos y dar por buenos todos los de su forma";

    // ---------- periodo, nivel, programa y búsqueda ----------

    public IReadOnlyList<OpcionDiario<string>> Periodos { get; private set; } = [];

    private void PonerPeriodos()
    {
        var lista = new List<OpcionDiario<string>>();
        if (Trabajo is { } t)
        {
            lista.Add(new($"{t.Ejercicio}", $"Todo el ejercicio {t.Ejercicio}", "Todos los asientos del ejercicio de trabajo"));
            for (var q = 1; q <= 4; q++) lista.Add(new($"{t.Ejercicio}T{q}", $"{q}T {t.Ejercicio}", $"Asientos con fecha contable del {q}.º trimestre"));
            foreach (var e in _datos.Ejercicios.Where(e => e.Ejercicio != t.Ejercicio).OrderByDescending(e => e.Ejercicio))
                lista.Add(new($"{e.Ejercicio}", $"Ejercicio {e.Ejercicio}", "Todos los asientos del ejercicio anterior"));
        }
        Periodos = lista;
        if (lista.All(p => p.Valor != _periodo)) _periodo = lista.FirstOrDefault()?.Valor ?? "";
        Avisar(nameof(Periodos), nameof(Periodo));
    }

    public OpcionDiario<string>? Periodo
    {
        get => Periodos.FirstOrDefault(p => p.Valor == _periodo);
        set { if (value is not null && value.Valor != _periodo) { _periodo = value.Valor; Avisar(); Agrupar(); } }
    }

    /// <summary>¿Es del periodo elegido? «2026» todo el ejercicio, «2026T3» el trimestre.</summary>
    private bool EnPeriodo(AsientoDiario a)
    {
        if (_periodo.Length == 0) return true;
        var partes = _periodo.Split('T');
        if (a.Ejercicio.Ejercicio.ToString(CultureInfo.InvariantCulture) != partes[0]) return false;
        return partes.Length < 2 || (a.Fecha.Month - 1) / 3 + 1 == int.Parse(partes[1], CultureInfo.InvariantCulture);
    }

    public static IReadOnlyList<OpcionDiario<NivelComparacion>> Niveles { get; } =
    [
        new(NivelComparacion.EfectoFiscal, TextoTipologias.Nivel(NivelComparacion.EfectoFiscal),
            "Las cuentas fiscales del trimestre (IVA, retenciones, sueldos) por subcuenta completa y el resto solo por su grupo («6···», «4···»): un gasto a la 622 y otro a la 629 con el mismo IVA son la misma forma; el IVA nacional y el intracomunitario, no. Las marcas de revisada puestas con otro nivel no valen con este"),
        new(NivelComparacion.CuatroCifrasConGrupos, TextoTipologias.Nivel(NivelComparacion.CuatroCifrasConGrupos),
            "Cada apunte por su cuenta de 4 cifras, salvo gastos (6), ingresos (7) e inversión (2), que cuentan por su grupo («6···»): dos compras de gastos distintos son la misma forma"),
        new(NivelComparacion.CuatroCifras, TextoTipologias.Nivel(NivelComparacion.CuatroCifras), "Cada apunte por su cuenta de 4 cifras: una compra a la 6280 y otra a la 6290 son formas distintas"),
        new(NivelComparacion.TresCifras, TextoTipologias.Nivel(NivelComparacion.TresCifras), "Cada apunte por su cuenta de 3 cifras: agrupa más (4720 y 4721 son la misma)"),
    ];

    public OpcionDiario<NivelComparacion> Nivel
    {
        get => Niveles.First(n => n.Valor == _nivel);
        set { if (value is not null && value.Valor != _nivel) { _nivel = value.Valor; Avisar(); Agrupar(); } }
    }

    public static IReadOnlyList<OpcionDiario<GeneradoPor>> Generados { get; } =
    [
        new(GeneradoPor.Ambos, "ProConta y ContaSol", "Los asientos grabados por ProContaVF y los importados de ContaSol"),
        new(GeneradoPor.SoloProConta, "Solo ProConta", "Solo los asientos grabados por ProContaVF"),
        new(GeneradoPor.SoloContaSol, "Solo ContaSol", "Solo los asientos importados de ContaSol"),
    ];

    public OpcionDiario<GeneradoPor> Generado
    {
        get => Generados.First(g => g.Valor == _generado);
        set { if (value is not null && value.Valor != _generado) { _generado = value.Valor; Avisar(); Filtrar(); } }
    }

    public string TextoFiltro { get => _texto; set { if (Fijar(ref _texto, value ?? "")) Filtrar(); } }

    public IReadOnlyList<VistaTipologiaVM> VistasRevision { get; }
    public IReadOnlyList<VistaTipologiaVM> VistasOrigen { get; }

    public string Vista { get => _vista; set { if (Fijar(ref _vista, value ?? VistaPrefijo + VistaTipologias.Todas)) Filtrar(); } }

    public bool HayFiltros => _texto.Trim().Length > 0 || _vista != VistaPrefijo + VistaTipologias.Todas || _generado != GeneradoPor.Ambos;

    private void QuitarFiltros()
    {
        _texto = "";
        _vista = VistaPrefijo + VistaTipologias.Todas;
        _generado = GeneradoPor.Ambos;
        Avisar(nameof(TextoFiltro), nameof(Vista), nameof(Generado));
        Filtrar();
    }

    // ---------- formas, recuentos y lista ----------

    private void Agrupar()
    {
        _formas = CalculadoraFormas.Agrupar(_clasificados, _nivel, _origen.CuentasRedondeo, _revisiones, EnPeriodo, _origen.RetencionesSocios);
        Filtrar();
    }

    private void Filtrar()
    {
        var vista = _vista.StartsWith(VistaPrefijo, StringComparison.Ordinal) && Enum.TryParse<VistaTipologias>(_vista[VistaPrefijo.Length..], out var v) ? v : VistaTipologias.Todas;
        var origen = _vista.StartsWith(OrigenPrefijo, StringComparison.Ordinal) ? _vista[OrigenPrefijo.Length..] : null;
        _visibles = CalculadoraFormas.Filtrar(_formas, _generado, vista, origen, _texto);
        var r = CalculadoraFormas.Recuentos(_formas, _generado);
        Recuentos = r;
        foreach (var x in VistasRevision)
        {
            x.Recuento = Enum.TryParse<VistaTipologias>(x.Clave[VistaPrefijo.Length..], out var vv) ? r.Vistas[vv] : 0;
            x.Elegida = x.Clave == _vista;
        }
        foreach (var x in VistasOrigen)
        {
            x.Recuento = r.Origenes.GetValueOrDefault(x.Clave[OrigenPrefijo.Length..]);
            x.Elegida = x.Clave == _vista;
        }

        var filas = new List<FilaFormaVM>();
        foreach (var g in _visibles.GroupBy(f => f.Origen))
        {
            filas.Add(FilaFormaVM.DeGrupo($"{g.Key} · {Formatos.Plural(g.Count(), "forma", "formas")} · {Formatos.Plural(g.Sum(f => f.NumeroAsientos), "asiento", "asientos")}"));
            filas.AddRange(g.Select(FilaFormaVM.De));
        }
        _filas = filas;
        var elegida = _claveElegida is { } c ? filas.FirstOrDefault(f => f.Forma?.Clave == c) : null;
        _fila = elegida ?? filas.FirstOrDefault(f => !f.EsGrupo);
        if (_fila?.Forma?.Clave != _claveElegida) { _muestra = 0; _comparando = false; _contrastando = false; }
        _claveElegida = _fila?.Forma?.Clave;
        Avisar(nameof(Filas), nameof(FilaSeleccionada), nameof(HayFiltros), nameof(Pie), nameof(KpiAsientos), nameof(KpiFormas), nameof(KpiRevisadas),
            nameof(KpiVarias), nameof(KpiDistintas), nameof(KpiNuevas), nameof(HayVarias), nameof(HayDistintas), nameof(HayNuevas));
        AvisarEstado();
        AvisarDetalle();
    }

    public RecuentosTipologias Recuentos { get; private set; } = new(0, 0, 0, 0, 0, 0, new Dictionary<VistaTipologias, int>(), new Dictionary<string, int>());
    public string KpiAsientos => Formatos.Recuento(Recuentos.Asientos);
    public string KpiFormas => Formatos.Recuento(Recuentos.Formas);
    public string KpiRevisadas => Formatos.Recuento(Recuentos.Revisadas);
    public string KpiVarias => Formatos.Recuento(Recuentos.TipologiasConVariasFormas);
    public string KpiDistintas => Formatos.Recuento(Recuentos.TipologiasDistintas);
    public string KpiNuevas => Formatos.Recuento(Recuentos.FormasNuevas);
    public bool HayVarias => Recuentos.TipologiasConVariasFormas > 0;
    public bool HayDistintas => Recuentos.TipologiasDistintas > 0;
    public bool HayNuevas => Recuentos.FormasNuevas > 0;

    public IReadOnlyList<FilaFormaVM> Filas => _filas;
    /// <summary>Formas de la lista, en su orden (sin las cabeceras de origen).</summary>
    public IReadOnlyList<FormaAsiento> Formas => _visibles;

    public string Pie => $"Mostradas {Formatos.Plural(_visibles.Count, "forma", "formas")} de {Formatos.Recuento(Recuentos.Formas)} · "
        + "dos asientos son de la misma forma si los genera el mismo programa y tienen la misma tipología y los mismos apuntes (lado y cuenta al nivel de «Comparar»); "
        + "los apuntes de ajuste de redondeo no cuentan";

    public EstadoVista Estado => _cargando && _filas.Count == 0 ? EstadoVista.Cargando : _error is not null ? EstadoVista.Error : _filas.Count == 0 ? EstadoVista.Vacio : EstadoVista.Contenido;
    public string TituloEstado => Estado switch
    {
        EstadoVista.Cargando => "Clasificando los asientos…",
        EstadoVista.Error => "No he podido clasificar los asientos",
        _ => _formas.Count == 0 ? "No hay asientos en el periodo" : "No hay formas con estos filtros",
    };
    public string? MensajeEstado => Estado switch
    {
        EstadoVista.Error => _error,
        EstadoVista.Vacio when _formas.Count == 0 => "Elige otro periodo arriba.",
        EstadoVista.Vacio => "Quita la búsqueda o elige «Todas las formas».",
        _ => null,
    };
    public string? TextoAccionEstado => Estado == EstadoVista.Vacio && _formas.Count > 0 ? "Quitar los filtros" : null;
    private void AvisarEstado() => Avisar(nameof(Estado), nameof(TituloEstado), nameof(MensajeEstado), nameof(TextoAccionEstado));

    // ---------- forma elegida y asiento de muestra ----------

    /// <summary>La fila elegida; las cabeceras de origen no se eligen.</summary>
    public FilaFormaVM? FilaSeleccionada
    {
        get => _fila;
        set
        {
            if (value is null || value.EsGrupo || ReferenceEquals(value, _fila)) return;
            _fila = value;
            _claveElegida = value.Forma!.Clave;
            _muestra = 0;
            _comparando = false;
            _contrastando = false;
            AvisarDetalle();
        }
    }

    public FormaAsiento? Elegida => _fila?.Forma;
    private AsientoClasificado? Muestra => Elegida is { } f ? f.Asientos[Math.Clamp(_muestra, 0, f.NumeroAsientos - 1)] : null;

    private void MoverMuestra(int paso)
    {
        if (Elegida is not { } f) return;
        _muestra = (_muestra + paso + f.NumeroAsientos) % f.NumeroAsientos;
        AvisarDetalle();
    }

    public bool Comparando { get => _comparando; set { if (Fijar(ref _comparando, value && Elegida?.VariasFormas == true)) AvisarDetalle(); } }
    public bool Contrastando { get => _contrastando; set { if (Fijar(ref _contrastando, value && Elegida?.Contraste.Count > 0)) AvisarDetalle(); } }

    private void AvisarDetalle()
    {
        ActualizarAcciones();
        Avisar(nameof(Elegida), nameof(HayElegida), nameof(TituloForma), nameof(LetraForma), nameof(ProgramaForma), nameof(EsProContaForma), nameof(EstadoForma), nameof(TextoEstadoForma),
            nameof(TextoMuestra), nameof(DatosMuestra), nameof(OrigenMuestra), nameof(ApuntesMuestra), nameof(TotalDebe), nameof(TotalHaber), nameof(Rasgos), nameof(TextoContraste),
            nameof(ChipsContraste), nameof(HayChipsContraste), nameof(TextoBotonContraste), nameof(HayContraste), nameof(MuestraContraste), nameof(TituloContraste), nameof(DatosContraste),
            nameof(ApuntesContraste), nameof(TotalDebeContraste), nameof(TotalHaberContraste), nameof(TextoVarias), nameof(HayVariasElegida), nameof(TextoBotonComparar),
            nameof(Comparacion), nameof(Comparando), nameof(Contrastando), nameof(TextoNueva), nameof(HayNueva), nameof(TextoMarca), nameof(TextoAyudaMarca), nameof(TextoVerAsientos));
        CommandManager.InvalidateRequerySuggested();
    }

    public bool HayElegida => Elegida is not null;
    public string TituloForma => Elegida?.Tipologia ?? "";
    public string? LetraForma => Elegida?.Letra is { } l ? $"forma {l}" : null;
    public string ProgramaForma => Elegida is { } f ? TextoTipologias.Programa(f.Programa) : "";
    public bool EsProContaForma => Elegida?.Programa == ProgramaAsiento.ProConta;
    public EstadoForma EstadoForma => Elegida?.Estado ?? EstadoForma.SinRevisar;
    public string TextoEstadoForma => Elegida is { } f ? TextoTipologias.Estado(f.Estado) : "";
    public string TextoMuestra => Elegida is { } f ? $"Muestra {Formatos.Recuento(_muestra + 1)} de {Formatos.Recuento(f.NumeroAsientos)}" : "";
    public string DatosMuestra => Muestra is { } m ? DatosDe(m.Asiento) : "";
    public string OrigenMuestra => Elegida is { } f ? $"Origen: {f.Origen}" + (Muestra?.Asiento.Referencia is { } r ? $" · {r}" : "") : "";
    public string TextoVerAsientos => Elegida is { } f ? $"Ver los {Formatos.Recuento(f.NumeroAsientos)} asientos de esta forma" : "";

    private static string DatosDe(AsientoDiario a) => $"Asiento nº {a.IdAsiento} · {Formatos.Fecha(a.Fecha)} · {a.Descripcion}";

    /// <summary>Forma con que se comparan los apuntes de la muestra: la A de su tipología si la elegida es otra.</summary>
    private FormaAsiento? Referencia => Elegida is { VariasFormas: true } f && !ReferenceEquals(f.Hermanas[0], f) ? f.Hermanas[0] : null;

    public IReadOnlyList<LineaMuestraVM> ApuntesMuestra => Muestra is { } m ? Lineas(m.Asiento, Referencia?.Firma) : [];
    public string TotalDebe => Muestra is { } m ? Formatos.Numero(m.Asiento.TotalDebe) : "";
    public string TotalHaber => Muestra is { } m ? Formatos.Numero(m.Asiento.TotalHaber) : "";

    private IReadOnlyList<LineaMuestraVM> Lineas(AsientoDiario a, IReadOnlyList<ApunteFirma>? otra)
    {
        var cuentan = FirmaAsiento.ApuntesQueCuentan(a, _origen.CuentasRedondeo).ToHashSet();
        var firma = FirmaAsiento.PorApunte(a.Apuntes, _nivel, _origen.RetencionesSocios, Muestra?.Tipologia.Origen);
        var dif = otra is null ? null : FirmaAsiento.Diferentes(firma, otra, sinRepetir: _nivel == NivelComparacion.EfectoFiscal);
        return a.Apuntes.Select((l, i) => new LineaMuestraVM(l, firma[i].ToString(), cuentan.Contains(l) && (dif?[i] ?? false), !cuentan.Contains(l))).ToList();
    }

    public IReadOnlyList<string> Rasgos => Muestra?.Tipologia.Rasgos ?? [];

    // Contraste con el otro programa.
    private string OtroPrograma => Elegida is { } f ? FilaFormaVM.Otro(f) : "ContaSol";
    public bool HayContraste => Elegida?.Contraste.Count > 0;
    public string TextoContraste => Elegida is not { } f ? ""
        : f.Contraste.Count == 0 ? $"{OtroPrograma} no tiene asientos de esta tipología en el periodo."
        : f.IgualEnContraste is { } igual ? $"{OtroPrograma} generaba la misma forma ({Formatos.Plural(igual.NumeroAsientos, "asiento", "asientos")})."
        : $"{OtroPrograma} generaba otra forma para esta tipología; los apuntes en rojo son los que no coinciden:";
    public IReadOnlyList<IReadOnlyList<ChipFirmaVM>> ChipsContraste => Elegida is { } f && f.IgualEnContraste is null
        ? f.Contraste.Take(3).Select(c => ChipFirmaVM.De(c.Firma, f.Firma)).ToList() : [];
    public bool HayChipsContraste => ChipsContraste.Count > 0;
    public string TextoBotonContraste => $"{(Contrastando ? "Ocultar" : "Ver")} el asiento de muestra de {OtroPrograma}";

    private FormaAsiento? FormaContraste => Elegida is { } f ? f.IgualEnContraste ?? f.Contraste.FirstOrDefault() : null;
    public bool MuestraContraste => Contrastando && FormaContraste is not null;
    public string TituloContraste => FormaContraste is { } c ? $"Asiento de muestra de {TextoTipologias.Programa(c.Programa)} para la misma tipología · {Formatos.Plural(c.NumeroAsientos, "asiento", "asientos")}" : "";
    public string DatosContraste => FormaContraste is { } c ? DatosDe(c.Asientos[0].Asiento) : "";
    public IReadOnlyList<LineaMuestraVM> ApuntesContraste => MuestraContraste && FormaContraste is { } c && Elegida is { } f ? Lineas(c.Asientos[0].Asiento, f.Firma) : [];
    public string TotalDebeContraste => FormaContraste is { } c ? Formatos.Numero(c.Asientos[0].Asiento.TotalDebe) : "";
    public string TotalHaberContraste => FormaContraste is { } c ? Formatos.Numero(c.Asientos[0].Asiento.TotalHaber) : "";

    // Varias formas de la tipología.
    public bool HayVariasElegida => Elegida?.VariasFormas == true;
    public string TextoVarias => Elegida is { VariasFormas: true } f ? $"Esta tipología ha dado {f.Hermanas.Count} formas distintas en {TextoTipologias.Programa(f.Programa)}." : "";
    public string TextoBotonComparar => Comparando ? "Ocultar la comparación" : "Compararlas";
    public IReadOnlyList<FormaComparadaVM> Comparacion => Comparando && Elegida is { VariasFormas: true } f
        ? f.Hermanas.Select((h, i) => new FormaComparadaVM($"Forma {h.Letra} · {Formatos.Plural(h.NumeroAsientos, "asiento", "asientos")}",
            ChipFirmaVM.De(h.Firma, i == 0 ? f.Hermanas[1].Firma : f.Hermanas[0].Firma), ReferenceEquals(h, f))).ToList()
        : [];

    public bool HayNueva => Elegida?.Estado == EstadoForma.Nueva;
    public string TextoNueva => Elegida is { Estado: EstadoForma.Nueva } f
        ? $"Forma nueva: no existía cuando se revisó esta tipología ({Cuando(f.RevisionTipologia!)}). Puede ser un error." : "";
    public string TextoMarca => Elegida is { } f ? TextoRevision(f) : "";
    public string TextoAyudaMarca => Elegida is { } f
        ? $"Marcar esta forma como revisada da por buenos sus {Formatos.Plural(f.NumeroAsientos, "asiento", "asientos")} y los que se graben después con la misma forma. Si aparece una forma distinta, sale como «Forma nueva»."
        : "";

    private static string Cuando(RevisionForma r) => $"el {r.Cuando.ToString("dd/MM/yyyy HH:mm", Formatos.Cultura)} por {r.Operador}";

    /// <summary>Texto del estado de revisión de una forma, con quién y cuándo.</summary>
    public static string TextoRevision(FormaAsiento f) => f.Estado switch
    {
        EstadoForma.Revisada when f.Revision is { } r => $"Marcada como revisada {Cuando(r)}" + (r.Nota is { Length: > 0 } n ? $": «{n}»" : ""),
        EstadoForma.ParaRevisar when f.Revision is { } r => $"Marcada para revisar {Cuando(r)}" + (r.Nota is { Length: > 0 } n ? $": «{n}»" : ""),
        EstadoForma.Nueva when f.RevisionTipologia is { } r => $"Apareció después de revisar la tipología ({Cuando(r)}): puede ser un error",
        _ => "Nadie ha revisado aún esta forma",
    };

    // ---------- menú contextual ----------

    public AccionDiarioVM AccionRevisada { get; }
    public AccionDiarioVM AccionParaRevisar { get; }
    public AccionDiarioVM AccionQuitarMarca { get; }
    public AccionDiarioVM AccionOtraMuestra { get; }
    public AccionDiarioVM AccionComparar { get; }
    public AccionDiarioVM AccionContrastar { get; }
    public AccionDiarioVM AccionVerAsientos { get; }
    public AccionDiarioVM AccionVerMuestra { get; }
    public OpcionesOrigenVM Origen { get; } = new();
    public AccionDiarioVM AccionCopiarFirma { get; }

    public string TituloMenu => Elegida is { } f ? $"{f.Tipologia}{(f.Letra is { } l ? $" · forma {l}" : "")} · {TextoTipologias.Programa(f.Programa)}" : "Nada seleccionado";

    private void ActualizarAcciones()
    {
        var f = Elegida;
        var nada = f is null ? "Elige una forma de la lista" : null;
        AccionRevisada.Poner("Marcar la forma como revisada", nada ?? (f!.Estado == EstadoForma.Revisada ? "Ya está marcada como revisada" : null));
        AccionParaRevisar.Poner("Marcar la forma para revisar…", nada);
        AccionQuitarMarca.Poner("Quitar la marca de revisión", nada ?? (f!.Revision is null ? "No tiene ninguna marca puesta" : null));
        AccionOtraMuestra.Poner("Ver otro asiento de muestra", nada ?? (f!.NumeroAsientos < 2 ? "Esta forma solo tiene un asiento" : null));
        AccionComparar.Poner("Comparar con las otras formas de la tipología", nada ?? (!f!.VariasFormas ? $"Su tipología solo tiene esta forma en {TextoTipologias.Programa(f.Programa)}" : null));
        AccionContrastar.Poner($"Contrastar con {OtroPrograma}", nada ?? (f!.Contraste.Count == 0 ? $"{OtroPrograma} no tiene asientos de esta tipología en el periodo" : null));
        AccionVerAsientos.Poner(f is null ? "Ver los asientos en la pantalla Asientos" : $"Ver los {Formatos.Recuento(f.NumeroAsientos)} asientos en la pantalla Asientos",
            nada ?? (VerAsientosEnPantalla is null ? "No disponible aquí" : null));
        AccionVerMuestra.Poner(Muestra is { } m ? $"Ver el asiento de muestra ({m.Asiento.IdAsiento})" : "Ver el asiento de muestra", nada ?? (AbrirAsiento is null ? "No disponible aquí" : null));
        Origen.Poner(Enlaces, Muestra?.Asiento.IdAsiento);
        AccionCopiarFirma.Poner("Copiar la firma", nada);
        Avisar(nameof(TituloMenu));
    }

    /// <summary>Pone (o quita) la marca de la forma elegida y vuelve a calcular los estados.</summary>
    public async Task MarcarAsync(MarcaForma marca)
    {
        if (Elegida is not { } f) return;
        string? nota = null;
        if (marca == MarcaForma.ParaRevisar)
        {
            if (_dialogos.PedirTexto($"Marcar para revisar «{f.Tipologia}»{(f.Letra is { } l ? $" (forma {l})" : "")}",
                    "La forma queda en «Sin revisar» con esta nota hasta que alguien la marque como revisada o quite la marca. La nota es opcional.",
                    "Nota (qué hay que mirar)", f.Revision?.Nota, FuenteTipologiasAccess.LongitudNota, pideMotivo: false, valorObligatorio: false) is not { } r) return;
            nota = r.Valor;
        }
        try
        {
            await _fuente.MarcarAsync(_ctx.Trabajo.IdSociedad, [FormaMarcable.De(f)], marca, _ctx.Actor.ToString(), _ahora().LocalDateTime, nota);
            _revisiones = await _fuente.RevisionesAsync(_ctx.Trabajo.IdSociedad);
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido guardar la marca de la forma",
                [FallosLectura.Grabar(ex, "Tipologias.Marcar", $"«{f.Tipologia}»: no he podido guardar la marca de revisión.", "Vuelve a marcarla en un momento; si se repite, pulsa «Recalcular».")]);
            return;
        }
        _ctx.Avisar(marca switch
        {
            MarcaForma.Revisada => $"Forma marcada como revisada: sus {Formatos.Plural(f.NumeroAsientos, "asiento queda", "asientos quedan")} revisados",
            MarcaForma.ParaRevisar => "Forma marcada para revisar",
            _ => "Marca de revisión quitada",
        });
        Agrupar();
    }

    private void VerAsientos()
    {
        if (Elegida is not { } f || VerAsientosEnPantalla is null) return;
        VerAsientosEnPantalla(f.Asientos.Select(a => a.Asiento.IdAsiento).ToList(), $"Forma: {f.Tipologia}{(f.Letra is { } l ? $" ({l})" : "")}");
    }

    public void VerMuestra()
    {
        if (Muestra is { } m) AbrirAsiento?.Invoke(m.Asiento);
    }

    private void CopiarFirma()
    {
        if (Elegida is not { } f) return;
        _dialogos.Copiar($"{f.Tipologia}\t{TextoTipologias.Programa(f.Programa)}\t{f.TextoFirma}");
        _ctx.Avisar("Firma copiada");
    }

    // ---------- exportar ----------

    public async Task ExportarAsync()
    {
        if (_visibles.Count == 0) return;
        var ahora = DateTime.Now;
        var nombre = string.Concat($"Tipologias de asientos {_ctx.RazonSocial} {ahora:yyyyMMdd-HHmm}".Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        if (_dialogos.PedirRuta("Exportar las formas de asiento a Excel", nombre + ".xlsx", "Libro de Excel (*.xlsx)|*.xlsx") is not { } ruta) return;
        var columnas = new List<ColumnaExportable>
        {
            new("Origen", o => ((FormaAsiento)o).Origen),
            new("Tipología", o => ((FormaAsiento)o).Tipologia),
            new("Forma", o => ((FormaAsiento)o).Letra ?? ""),
            new("Generado por", o => TextoTipologias.Programa(((FormaAsiento)o).Programa)),
            new($"Firma ({TextoTipologias.Nivel(_nivel)})", o => ((FormaAsiento)o).TextoFirma),
            new("Apuntes", o => ((FormaAsiento)o).NumeroApuntes),
            new("Asientos", o => ((FormaAsiento)o).NumeroAsientos),
            new("Último", o => ((FormaAsiento)o).Ultimo),
            new("Revisión", o => TextoTipologias.Estado(((FormaAsiento)o).Estado)),
            new("Detalle de la revisión", o => TextoRevision((FormaAsiento)o)),
            new("Distinta del otro programa", o => ((FormaAsiento)o).DistintaDeContraste ? "Sí" : ""),
            new("Asiento de muestra", o => ((FormaAsiento)o).Asientos[0].Asiento.IdAsiento),
            new("Por qué es de esta tipología", o => string.Join(" · ", ((FormaAsiento)o).TipologiaMuestra.Rasgos)),
        };
        var subtitulo = $"{Periodo?.Texto} · {TextoTipologias.Nivel(_nivel)} · {Generado.Texto} · generado el {ahora:dd/MM/yyyy HH:mm}";
        try
        {
            await Task.Run(() => ExportadorExcel.Exportar(ruta, columnas, _visibles, "Formas", $"Tipologías de asientos · {_ctx.RazonSocial} · {subtitulo}"));
        }
        catch (Exception ex)
        {
            _dialogos.MostrarErrores("No he podido generar el fichero",
                [FallosLectura.ErrorFichero(ex, "Tipologias.Exportar", "No he podido exportar las formas de asiento.", "vuelve a exportar, o elige otra carpeta", ruta)]);
            return;
        }
        _ctx.Avisar($"Formas exportadas a {System.IO.Path.GetFileName(ruta)} ({Formatos.Plural(_visibles.Count, "forma", "formas")})");
        AbrirFichero?.Invoke(ruta);
    }

    /// <summary>Aviso que da la vista (p. ej. la tabla al exportar con F11).</summary>
    public void AvisarDesdeLaVista(string texto) => _ctx.Avisar(texto);
}
