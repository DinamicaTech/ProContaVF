namespace ProConta.Facturacion.Programadas.Revision;

/// <summary>
/// Revisión anual de la renta de una programada (RevisionesRenta, facturacion/contratos 2026-12-04 19:12): una por programada y
/// fecha de revisión (la anualidad). La fecha de efecto empieza siendo la de revisión y se mueve al aplazar un mes.
/// </summary>
public sealed class RevisionRenta
{
    public int IdRevisionRenta { get; init; }
    public int IdFacturaProgramada { get; init; }
    /// <summary>Anualidad que revisa (la FechaProximaRevision de la programada al prepararla): clave junto con la programada.</summary>
    public DateTime FechaRevision { get; init; }
    /// <summary>Desde cuándo vale la renta nueva: la primera factura con periodo desde esta fecha la lleva.</summary>
    public DateTime FechaEfecto { get; set; }
    public string Indice { get; set; } = IndicesRevision.Ipc;
    /// <summary>Mes del índice publicado que se usa (día 1); null si el porcentaje se ha escrito a mano.</summary>
    public DateTime? MesIndice { get; set; }
    /// <summary>Variación en tanto por cien; null mientras no se conoce el índice.</summary>
    public decimal? Porcentaje { get; set; }
    /// <summary>El operador ha cambiado el porcentaje: al llegar un índice nuevo no se sustituye.</summary>
    public bool PorcentajeManual { get; set; }
    public string Estado { get; set; } = EstadosRevision.PorAvisar;
    public string FormaAviso { get; set; } = FormasAviso.Correo;
    public DateTime? FechaAviso { get; set; }
    public string? MedioAviso { get; set; }
    public int? IdMensajeCorreo { get; set; }
    public int? IdFacturaAplicada { get; set; }
    public DateTime? FechaAplicacion { get; set; }
    public string? Historial { get; set; }
    public DateTime FechaAlta { get; init; }
    public string? Operador { get; set; }
    public int Version { get; set; }

    /// <summary>Líneas guardadas: la marca «Revisa» de esta revisión y los precios antes y después.</summary>
    public List<LineaRevisionGuardada> Lineas { get; } = [];

    public bool Pendiente => EstadosRevision.Pendiente(Estado);

    public void Anotar(DateTime ahora, string operador, string texto)
    {
        var linea = $"{ahora:dd/MM/yyyy HH:mm} {operador}: {texto}";
        Historial = string.IsNullOrEmpty(Historial) ? linea : Historial + Environment.NewLine + linea;
    }

    public IReadOnlyList<string> LineasHistorial => (Historial ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    public string TextoEstado => Estado switch
    {
        EstadosRevision.PorAvisar => "Por avisar",
        EstadosRevision.Avisada => "Avisada",
        EstadosRevision.Aplicada => "Aplicada",
        EstadosRevision.Aplazada => "Aplazada",
        _ => Estado,
    };
}

/// <summary>Línea guardada de una revisión (RevisionesRentaLineas), por el número de línea de la programada.</summary>
public sealed record LineaRevisionGuardada(int NumeroLinea, string Concepto, bool Revisa, decimal PrecioAnterior, decimal PrecioNuevo);

/// <summary>Una revisión con lo que la pantalla enseña de su programada: cliente, inmueble, rentas y plazos.</summary>
public sealed record FilaRevision(RevisionRenta Revision, string RotuloProgramada, string Cliente, string Inmueble, bool ProgramadaActiva,
    IReadOnlyList<LineaRevision> Lineas, decimal RentaActual, decimal RentaNueva, DateTime AvisarAntesDel, bool FueraDePlazo,
    FacturaProgramada? Programada = null, string? FacturaAplicada = null)
{
    /// <summary>Estado para la lista: «Aviso fuera de plazo» si está por avisar con el plazo legal pasado.</summary>
    public string TextoEstado => FueraDePlazo ? "Aviso fuera de plazo" : Revision.TextoEstado;

    /// <summary>
    /// En qué factura entra la renta nueva: la primera de la programada cuyo periodo empieza en la fecha de efecto o después; si ya
    /// está aplicada, en cuál se aplicó.
    /// </summary>
    public string TextoSeAplica
    {
        get
        {
            var r = Revision;
            if (r.Estado == EstadosRevision.Aplicada) return $"Aplicada en {FacturaAplicada ?? "la factura del " + (r.FechaAplicacion?.ToString("dd/MM/yyyy") ?? "")}.";
            if (r.Estado == EstadosRevision.Aplazada) return $"Aplazada un año: la revisión del {r.FechaRevision:dd/MM/yyyy} no se aplica.";
            if (Programada is not { } p) return "";
            for (var i = p.FacturasGeneradas; i < p.FacturasGeneradas + 60 && p.ExisteVencimiento(i); i++)
            {
                var desde = p.Periodo(i).Desde ?? p.Emision(i);
                if (desde is DateTime d && d.Date >= r.FechaEfecto)
                    return $"La factura del periodo desde el {d:dd/MM/yyyy} (emisión el {p.Emision(i):dd/MM/yyyy}); se aplica sola, sin hacer nada más.";
            }
            return "Ninguna de las próximas facturas de la programada empieza en la fecha de efecto o después.";
        }
    }

    public int IdRevisionRenta => Revision.IdRevisionRenta;
    public int IdFacturaProgramada => Revision.IdFacturaProgramada;
}

/// <summary>Últimos índices guardados y el resultado de la última consulta al INE.</summary>
public sealed record EstadoIndices(DatoIndice? Ipc, DatoIndice? Irav, DateTime? UltimaConsulta, string? Error)
{
    public DatoIndice? De(string indice) => indice == IndicesRevision.Irav ? Irav : Ipc;
}

/// <summary>Resultado de una acción sobre revisiones: cuántas ha cambiado, las facturas ya emitidas con el precio nuevo y lo que no ha podido hacer.</summary>
public sealed record ResultadoRevisiones(int Cambiadas, IReadOnlyList<string> FacturasConPrecioNuevo, IReadOnlyList<string> Incidencias, IReadOnlyList<int> YaAvisadas)
{
    public static ResultadoRevisiones Vacio { get; } = new(0, [], [], []);
}

/// <summary>Resumen para Inicio: cuántas quedan por avisar, cuántas fuera de plazo y el primer «avisar antes del».</summary>
public sealed record ResumenRevisiones(int PorAvisar, int FueraDePlazo, DateTime? PrimerPlazo, int ParaTramitar);
