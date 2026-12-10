namespace ProConta.Facturacion.Contratos;

/// <summary>Clase de una cláusula de la biblioteca (ClausulasContrato.Clase).</summary>
public static class ClasesClausula
{
    /// <summary>Sale siempre en los contratos de sus tipos.</summary>
    public const string Fija = "FIJA";
    /// <summary>Casilla por contrato, con su valor por defecto.</summary>
    public const string Opcional = "OPCIONAL";
    /// <summary>Sale sola si se cumple su condición (con «PorCadaAvalista», una vez por avalista).</summary>
    public const string Automatica = "AUTOMATICA";
}

/// <summary>Papel de un tercero en el contrato (ContratosAlquilerPersonas.Papel).</summary>
public static class PapelesContrato
{
    public const string Arrendatario = "ARRENDATARIO";
    public const string Avalista = "AVALISTA";
}

/// <summary>Estado del contrato: borrador hasta que se genera su documento sin datos pendientes.</summary>
public static class EstadosContrato
{
    public const string Borrador = "BORRADOR";
    public const string Generado = "GENERADO";
}

/// <summary>Índice de revisión de la renta (el mismo que usará la factura programada).</summary>
public static class IndicesContrato
{
    public const string Irav = "IRAV";
    public const string Ipc = "IPC";
    /// <summary>Sin revisión: se guarda vacío.</summary>
    public const string Ninguno = "";
}

/// <summary>Clase de forma de pago para las cláusulas: recibo domiciliado (SEPA) o transferencia.</summary>
public static class ClasesFormaPago
{
    public const string Recibo = "RECIBO";
    public const string Transferencia = "TRANSFERENCIA";
}

/// <summary>Formato del documento generado.</summary>
public enum FormatoContrato
{
    Pdf,
    Word,
    PdfYWord,
}

/// <summary>
/// Conceptos de gasto que se reparten entre arrendatario y arrendador (cláusula de gastos). El código es el que se guarda en
/// ContratosAlquiler.ConceptosArrendatario y TiposContrato.ConceptosArrendatario; el texto es como sale en el documento.
/// </summary>
public sealed record ConceptoGasto(string Codigo, string Texto)
{
    public static IReadOnlyList<ConceptoGasto> Todos { get; } =
    [
        new("IBI", "el IBI"),
        new("Comunidad", "la comunidad"),
        new("Tasa de basuras", "la tasa de basuras"),
        new("Suministros", "los suministros"),
    ];

    /// <summary>Los códigos guardados en un texto separado por «;», en el orden del catálogo.</summary>
    public static IReadOnlyList<string> Leer(string? texto)
    {
        var codigos = (texto ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return Todos.Where(c => codigos.Contains(c.Codigo, StringComparer.OrdinalIgnoreCase)).Select(c => c.Codigo).ToList();
    }

    public static string Escribir(IEnumerable<string> codigos) => string.Join(";", Todos.Where(c => codigos.Contains(c.Codigo, StringComparer.OrdinalIgnoreCase)).Select(c => c.Codigo));
}

/// <summary>Tipo de contrato (TiposContrato) con sus valores por defecto.</summary>
public sealed record TipoContrato(
    int Id, string Codigo, string Nombre, string Titulo, string ElInmueble, string UsoManifiestan, IReadOnlyList<string> TiposActivo,
    int DuracionAnios, int MesesObligado, int DiasPreaviso, int DiasAvisoNoProrroga, string ClaseFormaPago, string Indice,
    bool ConIva, decimal PorcentajeIva, decimal PorcentajeRetencion, int FianzaMensualidades, int GarantiaMensualidades,
    IReadOnlyList<string> ConceptosArrendatario, int Orden)
{
    public override string ToString() => Nombre;
}

/// <summary>
/// Sección de un tipo de contrato (BloquesContrato). Las normales salen con su ordinal («Primera. Objeto») si tienen alguna cláusula; las
/// especiales (Título, Reunidos, Manifiestan) van delante y sin numerar.
/// </summary>
public sealed record BloqueContrato(int Id, int IdTipo, string Codigo, string Titulo, int Orden, string? Especial = null)
{
    public bool EsEspecial => !string.IsNullOrEmpty(Especial);
    /// <summary>Orden en el documento: las especiales primero (en su orden fijo), después las demás por su orden.</summary>
    public (int, int) Posicion => EsEspecial ? (0, SeccionesEspeciales.Indice(Especial!)) : (1, Orden);
}

/// <summary>
/// Las tres secciones con que empieza todo tipo de contrato (propietario 2026-12-10 10:12): sus cláusulas no se numeran y van siempre delante,
/// en este orden (BloquesContrato.Especial).
/// </summary>
public static class SeccionesEspeciales
{
    public const string Titulo = "TITULO";
    public const string Reunidos = "REUNIDOS";
    public const string Manifiestan = "MANIFIESTAN";
    public static IReadOnlyList<string> Todas { get; } = [Titulo, Reunidos, Manifiestan];
    public static int Indice(string especial) => Math.Max(0, Todas.ToList().IndexOf(especial.ToUpperInvariant()));
    public static string Nombre(string especial) => especial switch { Titulo => "Título", Reunidos => "Reunidos", Manifiestan => "Manifiestan", _ => especial };
}

/// <summary>Cláusula de un tipo de contrato (ClausulasContrato), dentro de una de sus secciones.</summary>
public sealed record ClausulaBiblioteca(
    int Id, string Codigo, int IdBloque, string Clase, string Nombre, string Texto, string? Condicion, bool MarcadaPorDefecto, int Orden)
{
    public bool EsFija => Clase == ClasesClausula.Fija;
    public bool EsOpcional => Clase == ClasesClausula.Opcional;
    public bool EsAutomatica => Clase == ClasesClausula.Automatica;
    /// <summary>Por quién se repite: una vez por firmante, por avalista o null (sale una vez). Lo deciden sus campos (CamposContrato).</summary>
    public string? RepiteCada => CamposContrato.Repeticion(Texto, Condicion);
}

/// <summary>Los tipos de contrato con sus secciones y sus cláusulas activas.</summary>
public sealed record BibliotecaContratos(IReadOnlyList<TipoContrato> Tipos, IReadOnlyList<BloqueContrato> Bloques, IReadOnlyList<ClausulaBiblioteca> Clausulas)
{
    public TipoContrato? Tipo(int id) => Tipos.FirstOrDefault(t => t.Id == id);
    public TipoContrato? Tipo(string codigo) => Tipos.FirstOrDefault(t => string.Equals(t.Codigo, codigo, StringComparison.OrdinalIgnoreCase));

    /// <summary>Las secciones de un tipo en el orden del documento.</summary>
    public IReadOnlyList<BloqueContrato> Secciones(int idTipo) => Bloques.Where(b => b.IdTipo == idTipo).OrderBy(b => b.Posicion).ToList();

    /// <summary>Las cláusulas de una sección, en su orden.</summary>
    public IReadOnlyList<ClausulaBiblioteca> De(int idBloque) => Clausulas.Where(c => c.IdBloque == idBloque).OrderBy(c => c.Orden).ToList();
}

/// <summary>Arrendatario o avalista del contrato. Un arrendatario empresa firma por medio de su representante.</summary>
public sealed record PersonaContrato(string Papel, int IdTercero, int? IdTerceroRepresentante = null);

/// <summary>Cláusula escrita solo para este contrato, dentro de un bloque; sale después de las de la biblioteca del bloque.</summary>
public sealed record ClausulaPropia(int IdBloque, string Nombre, string Texto);

/// <summary>Contrato de alquiler (ContratosAlquiler y sus tablas hijas). Mutable: lo edita la ficha.</summary>
public sealed class ContratoAlquiler
{
    public int Id { get; internal set; }
    public string IdSociedad { get; set; } = "";
    public int IdTipoContrato { get; set; }
    public int? IdActivo { get; set; }
    public string Estado { get; internal set; } = EstadosContrato.Borrador;
    public string? LugarFirma { get; set; }
    public DateTime? FechaFirma { get; set; }
    public DateTime? FechaInicio { get; set; }
    public int? DuracionAnios { get; set; }
    public int? MesesObligado { get; set; }
    public int? DiasPreaviso { get; set; }
    public int? DiasAvisoNoProrroga { get; set; }
    public decimal? Renta { get; set; }
    public byte? FormaDePago { get; set; }
    public string Indice { get; set; } = IndicesContrato.Ninguno;
    public bool ConIva { get; set; }
    public decimal PorcentajeIva { get; set; }
    public decimal PorcentajeRetencion { get; set; }
    public List<string> ConceptosArrendatario { get; set; } = [];
    public int FianzaMensualidades { get; set; }
    public int GarantiaMensualidades { get; set; }
    public string? Actividad { get; set; }
    public int? Ocupantes { get; set; }
    public string? Juzgado { get; set; }
    public bool CrearProgramada { get; set; } = true;
    public int? IdFacturaProgramada { get; internal set; }
    public string? DocumentoGenerado { get; internal set; }
    public DateTime? FechaGeneracion { get; internal set; }
    public string? OperadorGeneracion { get; internal set; }
    public bool GeneradoComoBorrador { get; internal set; }
    public int? IdDocumento { get; internal set; }
    public string? Notas { get; set; }
    public DateTime? FechaAlta { get; internal set; }
    public string? OperadorAlta { get; internal set; }
    public int Version { get; internal set; }

    public List<PersonaContrato> Personas { get; set; } = [];
    /// <summary>Casillas de las cláusulas opcionales (Id de la cláusula → marcada). La que no está aquí toma su valor por defecto.</summary>
    public Dictionary<int, bool> Marcadas { get; set; } = [];
    public List<ClausulaPropia> Propias { get; set; } = [];

    public bool EsNuevo => Id == 0;
    public IEnumerable<PersonaContrato> Arrendatarios => Personas.Where(p => p.Papel == PapelesContrato.Arrendatario);
    public IEnumerable<PersonaContrato> Avalistas => Personas.Where(p => p.Papel == PapelesContrato.Avalista);

    /// <summary>Inicio más la duración en años (lo calcula el programa); null si falta alguno de los dos.</summary>
    public DateTime? FechaVencimiento => FechaInicio is { } i && DuracionAnios is int a && a > 0 ? i.Date.AddYears(a) : null;

    /// <summary>Fianza legal en euros: renta × mensualidades.</summary>
    /// <summary>Si la primera cuota se prorratea: el contrato no empieza el día 1 (propietario 2026-12-10 10:12).</summary>
    public bool PrimeraCuotaProrrateada => FechaInicio is { Day: > 1 };

    /// <summary>Días que cubre la primera cuota: desde el inicio hasta el último día de ese mes, ambos incluidos.</summary>
    public int? DiasPrimeraCuota => FechaInicio is { } i ? DateTime.DaysInMonth(i.Year, i.Month) - i.Day + 1 : null;

    /// <summary>Último día del periodo de la primera cuota (fin del mes de inicio).</summary>
    public DateTime? FinPrimeraCuota => FechaInicio is { } i ? new DateTime(i.Year, i.Month, DateTime.DaysInMonth(i.Year, i.Month)) : null;

    /// <summary>
    /// Primera cuota sin IVA: la renta entera si empieza el día 1; si no, renta × días de la primera cuota / días del mes, redondeada al céntimo
    /// con el medio céntimo hacia arriba (AwayFromZero), como el resto de importes del programa.
    /// </summary>
    public decimal? PrimeraCuota => Renta is decimal r && FechaInicio is { } i
        ? (i.Day == 1 ? r : Math.Round(r * DiasPrimeraCuota!.Value / DateTime.DaysInMonth(i.Year, i.Month), 2, MidpointRounding.AwayFromZero))
        : null;

    public decimal Fianza => Math.Round((Renta ?? 0m) * FianzaMensualidades, 2, MidpointRounding.AwayFromZero);
    public decimal Garantia => Math.Round((Renta ?? 0m) * GarantiaMensualidades, 2, MidpointRounding.AwayFromZero);

    /// <summary>Primera revisión de la renta: el día 1 del mes en que se cumple el primer año desde el inicio.</summary>
    public DateTime? FechaPrimeraRevision => string.IsNullOrEmpty(Indice) || FechaInicio is not { } i ? null : new DateTime(i.Year + 1, i.Month, 1);

    public string Rotulo => RotuloDe(Id);
    public static string RotuloDe(int id) => id > 0 ? $"C-{id:0000}" : "Contrato nuevo";

    /// <summary>Si la cláusula opcional sale en este contrato (su casilla o, si no se ha tocado, su valor por defecto).</summary>
    public bool EstaMarcada(ClausulaBiblioteca c) => Marcadas.TryGetValue(c.Id, out var m) ? m : c.MarcadaPorDefecto;

    /// <summary>Aplica los valores por defecto del tipo (al elegir el tipo en un contrato nuevo).</summary>
    public void AplicarTipo(TipoContrato t, byte? formaPago)
    {
        IdTipoContrato = t.Id;
        DuracionAnios = t.DuracionAnios;
        MesesObligado = t.MesesObligado;
        DiasPreaviso = t.DiasPreaviso;
        DiasAvisoNoProrroga = t.DiasAvisoNoProrroga;
        Indice = t.Indice;
        ConIva = t.ConIva;
        PorcentajeIva = t.ConIva ? t.PorcentajeIva : 0m;
        PorcentajeRetencion = t.ConIva ? t.PorcentajeRetencion : 0m;
        FianzaMensualidades = t.FianzaMensualidades;
        GarantiaMensualidades = t.GarantiaMensualidades;
        ConceptosArrendatario = [.. t.ConceptosArrendatario];
        FormaDePago = formaPago;
        Marcadas.Clear();
    }

    public ContratoAlquiler Clonar()
    {
        var c = (ContratoAlquiler)MemberwiseClone();
        c.ConceptosArrendatario = [.. ConceptosArrendatario];
        c.Personas = [.. Personas];
        c.Marcadas = new(Marcadas);
        c.Propias = [.. Propias];
        return c;
    }
}

/// <summary>Fila del listado de contratos.</summary>
public sealed record ResumenContrato(
    int Id, string Tipo, string Arrendatarios, string Activo, DateTime? FechaInicio, DateTime? FechaVencimiento, decimal? Renta, string Estado,
    int? IdFacturaProgramada, DateTime? FechaGeneracion, bool GeneradoComoBorrador)
{
    public string Rotulo => ContratoAlquiler.RotuloDe(Id);
    public string TextoEstado => Estado == EstadosContrato.Generado ? (GeneradoComoBorrador ? "Generado (borrador)" : "Generado") : "Borrador";
    public string Programada => IdFacturaProgramada is int p ? Programadas.FacturaProgramada.RotuloDe(p) : "";
}
