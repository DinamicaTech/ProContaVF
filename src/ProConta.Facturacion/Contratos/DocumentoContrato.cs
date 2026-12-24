namespace ProConta.Facturacion.Contratos;

/// <summary>Dónde vive un dato que le falta al contrato: allí se completa y queda para los contratos siguientes.</summary>
public enum OrigenDato
{
    Contrato,
    Activo,
    Tercero,
    Sociedad,
}

/// <summary>
/// Dato que el documento necesita y no está. <see cref="Campo"/> identifica el campo donde se completa (la propiedad del contrato, el campo del
/// activo o del tercero); <see cref="IdEntidad"/> es el activo o el tercero.
/// </summary>
public sealed record DatoQueFalta(string Etiqueta, OrigenDato Origen, string Campo, int? IdEntidad = null)
{
    public string Donde => Origen switch
    {
        OrigenDato.Activo => "Se completa en la ficha del activo",
        OrigenDato.Tercero => "Se completa en la ficha del tercero",
        OrigenDato.Sociedad => "Se completa en los datos de la sociedad",
        _ => "Dato de este contrato",
    };
}

/// <summary>Trozo de un párrafo: texto fijo, un dato (resaltable) o el hueco de un dato que falta.</summary>
public sealed record SegmentoContrato(string Texto, bool EsDato = false, DatoQueFalta? Falta = null, bool Negrita = false);

public enum TipoParrafo
{
    /// <summary>Título del contrato.</summary>
    Titulo,
    /// <summary>Dirección del inmueble bajo el título.</summary>
    Subtitulo,
    /// <summary>Encabezado de sección: Reunidos, Manifiestan, Cláusulas o el de un bloque («Primera. Objeto y destino»).</summary>
    Seccion,
    /// <summary>Párrafo normal.</summary>
    Normal,
    /// <summary>Cláusula numerada «n.m.».</summary>
    Clausula,
}

/// <summary>Párrafo del documento. Una cláusula lleva su número («2.1.») y si es propia del contrato.</summary>
public sealed record ParrafoContrato(TipoParrafo Tipo, IReadOnlyList<SegmentoContrato> Segmentos, string? Numero = null, bool Propia = false)
{
    public string TextoPlano => (Numero is null ? "" : Numero + " ") + string.Concat(Segmentos.Select(s => s.Texto));
}

/// <summary>Hueco de firma: el papel («La parte arrendadora») y los nombres debajo.</summary>
public sealed record FirmaContrato(string Papel, IReadOnlyList<string> Lineas);

/// <summary>
/// Documento compuesto: lo que se ve en la vista previa, lo que sale en PDF y Word y lo que el contrato guarda como texto generado (en JSON),
/// para que un cambio posterior en la biblioteca no cambie un contrato ya generado.
/// </summary>
public sealed record DocumentoContrato(
    string Titulo, IReadOnlyList<ParrafoContrato> Parrafos, IReadOnlyList<FirmaContrato> Firmas, IReadOnlyList<DatoQueFalta> Faltan,
    int Bloques, int Clausulas, int Propias, int Avalistas)
{
    /// <summary>Con datos pendientes el documento sale con la marca «BORRADOR».</summary>
    public bool EsBorrador => Faltan.Count > 0;

    /// <summary>Resumen para la cabecera de la vista previa: «9 bloques · 38 cláusulas · 1 propia · 1 avalista».</summary>
    public string Resumen =>
        $"{Bloques} bloques · {Clausulas} cláusulas · {Propias} {(Propias == 1 ? "propia" : "propias")}" + (Avalistas > 0 ? $" · {Avalistas} {(Avalistas == 1 ? "avalista" : "avalistas")}" : "");

    /// <summary>Todo el texto, un párrafo por línea (pruebas y búsquedas).</summary>
    public string TextoPlano => string.Join(Environment.NewLine, Parrafos.Select(p => p.TextoPlano));

    private static readonly System.Text.Json.JsonSerializerOptions Opciones = new() { WriteIndented = false };

    public string ComoJson() => System.Text.Json.JsonSerializer.Serialize(this, Opciones);

    public static DocumentoContrato? DesdeJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return System.Text.Json.JsonSerializer.Deserialize<DocumentoContrato>(json, Opciones); }
        catch (System.Text.Json.JsonException) { return null; }
    }
}

/// <summary>Firmante: nombre y documento de identidad.</summary>
public sealed record PersonaFirma(int IdTercero, string Nombre, string? Nif);

/// <summary>La sociedad arrendadora, con el empleado administrador que firma (null si no hay ninguno marcado).</summary>
public sealed record SociedadContrato(string Nombre, string? Nif, string? Domicilio, string? Telefono, string? Email, string? Iban, PersonaFirma? Firmante);

/// <summary>El inmueble del contrato, desde el activo.</summary>
public sealed record ActivoContrato(
    int Id, string Nombre, string? Direccion, string? Poblacion, string? Municipio, string? ReferenciaCatastral, decimal? SuperficieUtil, decimal? SuperficieConstruida,
    string? CedulaHabitabilidad, string? CertificadoEnergetico, string? LetraConsumo, string? LetraEmisiones);

/// <summary>Un tercero del contrato (arrendatario, avalista o representante), desde su ficha.</summary>
public sealed record TerceroContrato(int Id, string Nombre, string? Nif, bool EsEmpresa, string? Domicilio, string? Telefono, string? Email, string? Iban, string? Movil = null);

/// <summary>Todo lo que el documento toma de fuera del contrato.</summary>
public sealed record DatosContrato(
    TipoContrato Tipo, SociedadContrato Sociedad, ActivoContrato? Activo, IReadOnlyDictionary<int, TerceroContrato> Terceros, string? ClaseFormaPago,
    ContratoAlquiler? Origen = null)
{
    // Origen: en un acuerdo de baja, el contrato que termina (sus fechas salen en «Exponen»).
    public TerceroContrato? Tercero(int? id) => id is int i && Terceros.TryGetValue(i, out var t) ? t : null;
}
