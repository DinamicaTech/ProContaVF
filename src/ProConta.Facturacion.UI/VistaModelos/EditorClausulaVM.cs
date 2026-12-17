using ProConta.Facturacion.Contratos;
using ProConta.UI.Base.Modelos;

namespace ProConta.Facturacion.UI.VistaModelos;

/// <summary>
/// Editor de una cláusula (propietario 2026-12-10 10:12 y 10:17): nombre, sección, texto con «Insertar campo», clase (fija, opcional con su
/// valor por defecto o automática con su condición) y vista previa con los datos del contrato abierto. Sirve para las cláusulas del tipo
/// (cambio permanente) y para las propias del contrato, que pueden guardarse también en el tipo.
/// </summary>
public sealed class EditorClausulaVM : ModeloVista
{
    private readonly Func<string, IReadOnlyList<IReadOnlyList<SegmentoContrato>>> _previa;
    private string _nombre;
    private string _texto;
    private BloqueContrato? _seccion;
    private OpcionContrato _clase;
    private bool _marcada;
    private OpcionContrato? _condicion;
    private bool _tambienEnTipo;
    private string _error = "";

    internal EditorClausulaVM(string titulo, string nombreTipo, bool esPropia, IReadOnlyList<BloqueContrato> secciones, BloqueContrato? seccion,
        ClausulaBiblioteca? clausula, string? nombre, string? texto, Func<string, IReadOnlyList<IReadOnlyList<SegmentoContrato>>> previa, bool puedeQuitar)
    {
        Titulo = titulo;
        NombreTipo = nombreTipo;
        EsPropia = esPropia;
        Original = clausula;
        Secciones = secciones;
        _seccion = seccion ?? secciones.FirstOrDefault(s => !s.EsEspecial) ?? secciones.FirstOrDefault();
        _previa = previa;
        _nombre = clausula?.Nombre ?? nombre ?? "";
        _texto = clausula?.Texto ?? texto ?? "";
        Clases = [new("Fija: sale siempre", ClasesClausula.Fija), new("Opcional: casilla en cada contrato", ClasesClausula.Opcional),
                  new("Automática: sale según un dato del contrato", ClasesClausula.Automatica)];
        _clase = Clases.FirstOrDefault(c => c.Valor == clausula?.Clase) ?? Clases[0];
        _marcada = clausula?.MarcadaPorDefecto ?? true;
        Condiciones = CamposContrato.Condiciones.Select(c => new OpcionContrato(c.Texto, c.Condicion)).ToList();
        _condicion = Condiciones.FirstOrDefault(c => string.Equals(c.Valor, clausula?.Condicion, StringComparison.OrdinalIgnoreCase))
            ?? (clausula?.Condicion is { Length: > 0 } otra ? new OpcionContrato(ComposicionContrato.ExplicarCondicion(otra), otra) : null);
        if (_condicion is not null && !Condiciones.Contains(_condicion)) Condiciones = [.. Condiciones, _condicion];
        PuedeQuitar = puedeQuitar;
    }

    public string Titulo { get; }
    public string NombreTipo { get; }
    public bool EsPropia { get; }
    public bool EsDelTipo => !EsPropia;
    public ClausulaBiblioteca? Original { get; }
    public bool PuedeQuitar { get; }
    /// <summary>Lo pide el botón «Quitar del tipo»: la ficha la quita al cerrar.</summary>
    public bool Quitar { get; set; }

    public IReadOnlyList<BloqueContrato> Secciones { get; }
    public IReadOnlyList<OpcionContrato> Clases { get; }
    public IReadOnlyList<OpcionContrato> Condiciones { get; private set; }
    public IReadOnlyList<CampoContrato> Campos => CamposContrato.Todos;

    public string Nombre { get => _nombre; set { if (Fijar(ref _nombre, value ?? "")) Error = ""; } }
    public string Texto { get => _texto; set { if (Fijar(ref _texto, value ?? "")) { Error = ""; Avisar(nameof(Previa), nameof(TextoRepeticion)); } } }
    public BloqueContrato? Seccion { get => _seccion; set => Fijar(ref _seccion, value); }
    public OpcionContrato Clase { get => _clase; set { if (value is not null && Fijar(ref _clase, value)) Avisar(nameof(EsOpcional), nameof(EsAutomatica)); } }
    public bool EsOpcional => _clase.Valor == ClasesClausula.Opcional;
    public bool EsAutomatica => _clase.Valor == ClasesClausula.Automatica;
    public bool MarcadaPorDefecto { get => _marcada; set => Fijar(ref _marcada, value); }
    public OpcionContrato? Condicion { get => _condicion; set { if (Fijar(ref _condicion, value)) Error = ""; } }
    public bool TambienEnTipo { get => _tambienEnTipo; set => Fijar(ref _tambienEnTipo, value); }
    public string Error { get => _error; set { if (Fijar(ref _error, value ?? "")) Avisar(nameof(HayError)); } }
    public bool HayError => _error.Length > 0;

    /// <summary>Qué cambia al guardar, dicho en la propia pantalla.</summary>
    public string Aviso => EsPropia
        ? "Esta cláusula es solo de este contrato y se guarda al guardar el contrato. Marca «Guardar también en el tipo» para añadirla además al tipo «" + NombreTipo + "». " +
          "Si pegas un contrato con párrafos numerados, al aceptar te propongo repartirlo en secciones."
        : "Al guardar, la cláusula cambia en el tipo «" + NombreTipo + "» para siempre: los contratos ya generados no cambian (guardan su texto) y los que están en borrador la recogen.";

    public string TextoRepeticion => CamposContrato.Repeticion(_texto) switch
    {
        CamposContrato.Firmante => "Tiene campos de firmante: sale una vez por cada firmante.",
        CamposContrato.Avalista => "Tiene campos de avalista: sale una vez por cada avalista (sin avalistas, no sale).",
        _ => "",
    };

    /// <summary>El texto con los datos del contrato abierto.</summary>
    public IReadOnlyList<IReadOnlyList<SegmentoContrato>> Previa
    {
        get
        {
            try { return _previa(_texto); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { return [[new SegmentoContrato("No puedo enseñar la vista previa con los datos de este contrato: revisa los datos de la ficha (fechas, importes, partes) y vuelve a abrir la cláusula; el texto de la cláusula se guarda igual.")]]; }
        }
    }

    /// <summary>La cláusula tal como queda (la del tipo; en una propia, para «Guardar también en el tipo»).</summary>
    internal ClausulaBiblioteca Resultado() => new(Original?.Id ?? 0, Original?.Codigo ?? "", _seccion?.Id ?? 0, _clase.Valor, _nombre.Trim(), _texto.Trim(),
        EsAutomatica ? _condicion?.Valor : null, !EsOpcional || _marcada, Original?.Orden ?? 0);

    /// <summary>Comprueba antes de cerrar; si algo falla, lo deja en <see cref="Error"/> y devuelve false.</summary>
    public bool Validar()
    {
        var errores = new List<string>();
        if (_seccion is null) errores.Add("Elige la sección donde sale.");
        var r = Resultado();
        foreach (var e in ServicioContratos.Validar(EsPropia && !TambienEnTipo ? r with { Nombre = r.Nombre.Length == 0 ? "propia" : r.Nombre, Clase = ClasesClausula.Fija } : r))
            errores.Add(e.Mensaje + (e.AccionCorrectora is { } a ? " " + a : ""));
        Error = string.Join(" ", errores);
        return errores.Count == 0;
    }
}
