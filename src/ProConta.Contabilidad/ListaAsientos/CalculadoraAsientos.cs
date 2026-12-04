using System.Globalization;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Diario;

namespace ProConta.Contabilidad.ListaAsientos;

/// <summary>Vistas rápidas de la pantalla Asientos (contabilidad/pantalla-de-asientos 2026-12-04 10:57).</summary>
public enum VistaAsientos
{
    // Grabados (por Asientos.FechaHoraCreacion, en hora de Madrid).
    Todos,
    Hoy,
    Ayer,
    EstaSemana,
    EsteMes,
    // Para revisar: solo lo que no está revisado.
    MarcadosParaRevisar,
    Modificados,
    CorregidosAMano,
    FechaEnOtroTrimestre,
    Manuales,
    // Revisión.
    SinRevisar,
    Revisados,
}

/// <summary>Cómo se agrupa la lista, con un subtotal por grupo.</summary>
public enum AgrupacionAsientos { Ninguna, DiaGrabacion, Tipo, Lote }

/// <summary>Filtros de la pantalla Asientos. El tipo es el origen del Diario o, dentro de «Procesos», el proceso concreto.</summary>
public sealed record FiltroAsientos
{
    public VistaAsientos Vista { get; init; } = VistaAsientos.Todos;
    /// <summary>Número de asiento («125» o «#125»), descripción, notas, cuenta, concepto, documento o importe.</summary>
    public string? Texto { get; init; }
    /// <summary>Tipo de <see cref="CalculadoraAsientos.Tipo"/> («Manual», «Ventas», «Procesos»…) o un proceso («Liquidación de IVA»).</summary>
    public string? Tipo { get; init; }
    public string? Operador { get; init; }
    public DateTime? FechaDesde { get; init; }
    public DateTime? FechaHasta { get; init; }
    public DateTime? GrabadoDesde { get; init; }
    public DateTime? GrabadoHasta { get; init; }
    /// <summary>Solo los asientos de este ejercicio (IdSociedadEjercicio); null: los dos cargados.</summary>
    public int? IdSociedadEjercicio { get; init; }
}

/// <summary>Un grupo de la lista con su subtotal.</summary>
public sealed record GrupoAsientos(string Clave, string Titulo, IReadOnlyList<AsientoDiario> Asientos)
{
    public int Numero => Asientos.Count;
    public decimal Importe => Asientos.Sum(a => a.TotalDebe);
}

/// <summary>Recuento e importe de los asientos de un tipo (resumen de una selección múltiple).</summary>
public sealed record ResumenTipo(string Tipo, int Asientos, decimal Importe);

/// <summary>Cálculos de la pantalla Asientos sin BD: vistas, filtros, recuentos, grupos y la lectura de cada asiento.</summary>
public static class CalculadoraAsientos
{
    /// <summary>Procesos por su motor y código (y, si el código no dice más, solo por el motor).</summary>
    private static readonly Dictionary<(string Motor, string? Codigo), string> Procesos = new()
    {
        [("contabilidad/procesos/amortizacion-de-activos", null)] = "Amortización de activos",
        [("contabilidad/procesos/liquidacion-iva", "LIQUIDACION_IVA")] = "Liquidación de IVA",
        [("contabilidad/procesos/liquidacion-iva", "REGULARIZACION_PRORRATA")] = "Regularización de la prorrata",
        [("contabilidad/procesos/liquidacion-iva", "REGULARIZACION_BIENES_INVERSION")] = "Bienes de inversión",
        [("contabilidad/procesos/liquidacion-iva", "VENTA_BIEN_INVERSION")] = "Bienes de inversión",
        [("contabilidad/procesos/liquidacion-iva", null)] = "Liquidación de IVA",
        [("contabilidad/procesos/cierre-ejercicio", null)] = "Cierre del ejercicio",
        [("contabilidad/procesos/facturas-pendientes-recibir", null)] = "Facturas pendientes de recibir",
        [("contabilidad/procesos/centimos-residuales", null)] = "Céntimos residuales",
        [("contabilidad/procesos/aplicacion-resultado", "DIVIDENDOS")] = "Reparto de dividendos",
        [("contabilidad/procesos/aplicacion-resultado", null)] = "Aplicación del resultado",
        [("contabilidad/procesos/impuesto-sociedades", null)] = "Impuesto sobre Sociedades",
        [("activos/baja", null)] = "Baja de activos",
    };

    /// <summary>Nombre del proceso que grabó un asiento de «Procesos», o null si no es de un proceso.</summary>
    public static string? Proceso(AsientoDiario a) =>
        a.Origen != OrigenesDiario.Procesos || string.IsNullOrWhiteSpace(a.MotorPropietario) ? null : NombreProceso(a.MotorPropietario, a.CodigoProceso);

    /// <summary>Nombre del proceso por el motor y el código de su lote.</summary>
    public static string NombreProceso(string motorPropietario, string? codigoProceso)
    {
        var motor = motorPropietario.Trim();
        var codigo = codigoProceso?.Trim();
        if (codigo is not null && Procesos.TryGetValue((motor, codigo), out var nombre)) return nombre;
        if (Procesos.TryGetValue((motor, null), out nombre)) return nombre;
        // Un proceso nuevo sin nombre aquí: su motor, legible.
        var ultimo = motor.Split('/')[^1].Replace('-', ' ');
        return ultimo.Length == 0 ? "Otro proceso" : char.ToUpper(ultimo[0], CultureInfo.InvariantCulture) + ultimo[1..];
    }

    /// <summary>Tipo de la columna «Tipo»: el origen del Diario o, si es de un proceso, el nombre del proceso.</summary>
    public static string Tipo(AsientoDiario a) => Proceso(a) ?? a.Origen;

    /// <summary>Hoy en Madrid (los días de las vistas «Hoy», «Ayer» y «Esta semana» son de calendario español).</summary>
    public static DateTime HoyEnMadrid(DateTimeOffset ahora)
    {
        TimeZoneInfo zona;
        try { zona = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid"); }
        catch (TimeZoneNotFoundException) { zona = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"); }
        return TimeZoneInfo.ConvertTime(ahora, zona).Date;
    }

    /// <summary>La fecha contable es de un trimestre anterior al día en que se grabó (se grabó tarde).</summary>
    public static bool FechaEnOtroTrimestre(AsientoDiario a) =>
        a.GrabadoEl is { } g && (a.Fecha.Year < g.Year || (a.Fecha.Year == g.Year && (a.Fecha.Month - 1) / 3 < (g.Month - 1) / 3));

    /// <summary>Si el asiento entra en una vista rápida, con <paramref name="hoy"/> en hora de Madrid.</summary>
    public static bool EnVista(AsientoDiario a, VistaAsientos vista, DateTime hoy)
    {
        var grabado = a.GrabadoEl?.Date;
        var revisado = RevisionAsiento.CuentaComoRevisado(a.Revision);
        // Lunes de esta semana.
        var lunes = hoy.AddDays(-(((int)hoy.DayOfWeek + 6) % 7));
        return vista switch
        {
            VistaAsientos.Hoy => grabado == hoy,
            VistaAsientos.Ayer => grabado == hoy.AddDays(-1),
            VistaAsientos.EstaSemana => grabado >= lunes && grabado <= hoy,
            VistaAsientos.EsteMes => grabado is { } g && g.Year == hoy.Year && g.Month == hoy.Month,
            VistaAsientos.MarcadosParaRevisar => a.Revision == EstadoRevision.ParaRevisar,
            VistaAsientos.Modificados => !revisado && a.ModificadoAMano,
            VistaAsientos.CorregidosAMano => !revisado && a.CorregidoAMano,
            VistaAsientos.FechaEnOtroTrimestre => !revisado && FechaEnOtroTrimestre(a),
            VistaAsientos.Manuales => !revisado && !a.EsAutomatico,
            VistaAsientos.SinRevisar => !revisado,
            VistaAsientos.Revisados => a.Revision == EstadoRevision.Revisado,
            _ => true,
        };
    }

    /// <summary>Si el asiento cumple los filtros (sin la vista rápida).</summary>
    public static bool CumpleFiltros(AsientoDiario a, FiltroAsientos f)
    {
        if (f.IdSociedadEjercicio is { } ej && a.Ejercicio.IdSociedadEjercicio != ej) return false;
        if (f.FechaDesde is { } fd && a.Fecha.Date < fd.Date) return false;
        if (f.FechaHasta is { } fh && a.Fecha.Date > fh.Date) return false;
        if (f.GrabadoDesde is { } gd && (a.GrabadoEl is not { } g1 || g1.Date < gd.Date)) return false;
        if (f.GrabadoHasta is { } gh && (a.GrabadoEl is not { } g2 || g2.Date > gh.Date)) return false;
        if (!string.IsNullOrWhiteSpace(f.Operador) && !string.Equals(a.OperadorCreacion?.Trim(), f.Operador.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(f.Tipo) && a.Origen != f.Tipo && Proceso(a) != f.Tipo) return false;
        return string.IsNullOrWhiteSpace(f.Texto) || CoincideTexto(a, f.Texto.Trim());
    }

    /// <summary>«#125» es solo el asiento 125; «125» a secas, el asiento 125 y los que lo lleven en su texto o importe.</summary>
    public static bool CoincideTexto(AsientoDiario a, string q)
    {
        var numero = a.IdAsiento.ToString(CultureInfo.InvariantCulture);
        if (q[0] == '#') return string.Equals(numero, q[1..].Trim(), StringComparison.Ordinal);
        if (FiltroDiario.EsNumeroAsiento(q) && string.Equals(numero, q.TrimStart('0'), StringComparison.Ordinal)) return true;
        var partes = new List<string?> { a.Descripcion, a.Notas, a.NotaParaRevisar, Tipo(a), a.ClaveEjecucion,
            a.TotalDebe.ToString("#,##0.00", TextoDiario.Es), a.TotalDebe.ToString("0.00", TextoDiario.Es) };
        foreach (var l in a.Apuntes)
            partes.AddRange([l.ConceptoPropio, l.Documento, l.Cuenta, l.NombreCuenta, l.Importe.ToString("#,##0.00", TextoDiario.Es), l.Importe.ToString("0.00", TextoDiario.Es)]);
        var donde = TextoDiario.Plano(string.Join(" ", partes));
        return TextoDiario.Plano(q).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(donde.Contains);
    }

    /// <summary>Los asientos de la vista y los filtros, del último grabado al primero.</summary>
    public static IReadOnlyList<AsientoDiario> Filtrar(IEnumerable<AsientoDiario> asientos, FiltroAsientos filtro, DateTime hoy) =>
        asientos.Where(a => CumpleFiltros(a, filtro) && EnVista(a, filtro.Vista, hoy))
            .OrderByDescending(a => a.GrabadoEl ?? DateTime.MinValue).ThenByDescending(a => a.IdAsiento).ToList();

    /// <summary>Recuento de cada vista rápida con los demás filtros puestos.</summary>
    public static IReadOnlyDictionary<VistaAsientos, int> Recuentos(IEnumerable<AsientoDiario> asientos, FiltroAsientos filtro, DateTime hoy)
    {
        var filtrados = asientos.Where(a => CumpleFiltros(a, filtro)).ToList();
        return Enum.GetValues<VistaAsientos>().ToDictionary(v => v, v => filtrados.Count(a => EnVista(a, v, hoy)));
    }

    /// <summary>Grupos con su subtotal, en el orden de la lista (el primer asiento de cada grupo decide su sitio).</summary>
    public static IReadOnlyList<GrupoAsientos> Agrupar(IReadOnlyList<AsientoDiario> asientos, AgrupacionAsientos agrupacion)
    {
        if (agrupacion == AgrupacionAsientos.Ninguna) return [new GrupoAsientos("", "", asientos)];
        return asientos.GroupBy(a => ClaveGrupo(a, agrupacion))
            .Select(g => new GrupoAsientos(g.Key, TituloGrupo(g.First(), agrupacion), g.ToList()))
            .ToList();
    }

    private static string ClaveGrupo(AsientoDiario a, AgrupacionAsientos agrupacion) => agrupacion switch
    {
        AgrupacionAsientos.DiaGrabacion => a.GrabadoEl?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
        AgrupacionAsientos.Tipo => Tipo(a),
        AgrupacionAsientos.Lote => Lote(a) ?? $"#{a.IdAsiento.ToString(CultureInfo.InvariantCulture)}",
        _ => "",
    };

    private static string TituloGrupo(AsientoDiario a, AgrupacionAsientos agrupacion) => agrupacion switch
    {
        AgrupacionAsientos.DiaGrabacion => a.GrabadoEl is { } g ? g.ToString("dddd, d 'de' MMMM 'de' yyyy", TextoDiario.Es) : "Sin fecha de grabación",
        AgrupacionAsientos.Tipo => Tipo(a),
        AgrupacionAsientos.Lote => Lote(a) is { } l ? $"{Tipo(a)} · {l}" : "Sin lote (manual)",
        _ => "",
    };

    /// <summary>Lote de un automático: su motor, proceso y la ejecución (la parte de la clave antes del primer punto); null en un manual.</summary>
    public static string? Lote(AsientoDiario a)
    {
        if (!a.EsAutomatico) return null;
        var ejecucion = a.ClaveEjecucion?.Trim() is { Length: > 0 } c ? c.Split('.')[0] : "";
        return string.Join(" · ", new[] { a.CodigoProceso?.Trim(), ejecucion }.Where(t => !string.IsNullOrEmpty(t)));
    }

    /// <summary>Los demás asientos del mismo lote (mismo motor, proceso y ejecución).</summary>
    public static bool MismoLote(AsientoDiario a, AsientoDiario b) =>
        a.EsAutomatico && b.EsAutomatico && a.Ejercicio.IdSociedadEjercicio == b.Ejercicio.IdSociedadEjercicio
        && string.Equals(a.MotorPropietario, b.MotorPropietario, StringComparison.Ordinal) && Lote(a) == Lote(b);

    /// <summary>Resumen por tipo de una selección de varios asientos.</summary>
    public static IReadOnlyList<ResumenTipo> ResumenPorTipo(IEnumerable<AsientoDiario> asientos) =>
        asientos.GroupBy(Tipo).Select(g => new ResumenTipo(g.Key, g.Count(), g.Sum(a => a.TotalDebe)))
            .OrderByDescending(r => r.Asientos).ThenBy(r => r.Tipo, StringComparer.CurrentCulture).ToList();

    /// <summary>Tipos de la lista desplegable: los orígenes y, tras «Procesos», los procesos que hay en los datos.</summary>
    public static IReadOnlyList<string> Tipos(IEnumerable<AsientoDiario> asientos)
    {
        var procesos = asientos.Select(Proceso).OfType<string>().Distinct().OrderBy(p => p, StringComparer.CurrentCulture).ToList();
        var lista = new List<string>();
        foreach (var o in OrigenesDiario.Todos)
        {
            lista.Add(o);
            if (o == OrigenesDiario.Procesos) lista.AddRange(procesos);
        }
        return lista;
    }

    /// <summary>Marcas que se ven en la columna «Marcas».</summary>
    public static string Marcas(AsientoDiario a)
    {
        var m = new List<string>();
        switch (a.Revision)
        {
            case EstadoRevision.Revisado: m.Add("✓"); break;
            case EstadoRevision.ParaRevisar: m.Add("⚑"); break;
        }
        if (a.CorregidoAMano) m.Add("✎");
        else if (a.ModificadoAMano) m.Add("✍");
        if (a.BloqueoPeriodo is not null) m.Add("🔒");
        if (FechaEnOtroTrimestre(a)) m.Add("⚠");
        return string.Join(" ", m);
    }

    /// <summary>Texto de la revisión para la ficha.</summary>
    public static string TextoRevision(AsientoDiario a) => a.Revision switch
    {
        EstadoRevision.Revisado => $"Revisado por {a.RevisadoPor}" + (a.RevisadoEl is { } r ? $" el {r.ToString("dd/MM/yyyy HH:mm", TextoDiario.Es)}" : ""),
        EstadoRevision.ParaRevisar => $"Para revisar, marcado por {a.ParaRevisarPor}" + (a.ParaRevisarEl is { } p ? $" el {p.ToString("dd/MM/yyyy HH:mm", TextoDiario.Es)}" : "")
            + (a.NotaParaRevisar is { } n ? $": {n}" : ""),
        EstadoRevision.RevisadoDeEntrada => "Revisado de entrada: automático sin tocar",
        _ => a.EsAutomatico ? (a.CorregidoAMano ? "Sin revisar: corregido a mano" : "Sin revisar: modificado a mano") : "Sin revisar",
    };
}
