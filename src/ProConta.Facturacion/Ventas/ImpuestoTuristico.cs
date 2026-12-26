using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;
using ProConta.Nucleo.Seguridad;
using ProConta.Seguridad.Permisos;

namespace ProConta.Facturacion.Ventas;

/// <summary>Tarifa del impuesto turístico de un municipio y tipo de establecimiento, vigente desde una fecha hasta la siguiente.</summary>
public sealed record TarifaImpuestoTuristico(int IdTarifa, string Municipio, string TipoEstablecimiento, DateTime Desde, decimal TarifaGeneral, decimal RecargoMunicipal, string? Fuente)
{
    public decimal Total => TarifaGeneral + RecargoMunicipal;
}

/// <summary>Tarifas, tope de noches y edad exenta (Parámetros y tablas › Impuesto turístico).</summary>
public sealed record ParametrosImpuestoTuristico(IReadOnlyList<TarifaImpuestoTuristico> Tarifas, int TopeNoches = 7, int EdadExenta = 17)
{
    /// <summary>¿Tiene tarifas el municipio? (sin mayúsculas ni acentos).</summary>
    public bool TieneTarifas(string? municipio) => municipio is not null && Tarifas.Any(t => ImpuestoTuristico.MismoMunicipio(t.Municipio, municipio));

    /// <summary>La tarifa vigente un día en un municipio: la de «desde» más reciente que no pase de ese día.</summary>
    public TarifaImpuestoTuristico? Vigente(string? municipio, DateTime dia) =>
        municipio is null ? null
        : Tarifas.Where(t => ImpuestoTuristico.MismoMunicipio(t.Municipio, municipio) && t.Desde.Date <= dia.Date).MaxBy(t => t.Desde);
}

/// <summary>
/// Semestre del impuesto turístico: de abril a septiembre (se declara del 1 al 20 de octubre) o de octubre a marzo (del 1 al 20 de abril).
/// Se identifica por su primer día.
/// </summary>
public readonly record struct SemestreTuristico(DateTime Inicio)
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>El semestre al que pertenece un día (el de entrada de una reserva).</summary>
    public static SemestreTuristico De(DateTime dia)
    {
        var d = dia.Date;
        return d.Month is >= 4 and <= 9 ? new(new DateTime(d.Year, 4, 1))
            : d.Month >= 10 ? new(new DateTime(d.Year, 10, 1))
            : new(new DateTime(d.Year - 1, 10, 1));
    }

    public DateTime Fin => Inicio.AddMonths(6).AddDays(-1);

    /// <summary>Primer día del plazo del modelo 950 (el 1 de abril o de octubre siguiente).</summary>
    public DateTime PlazoDesde => Inicio.AddMonths(6);

    /// <summary>Último día del plazo (el 20).</summary>
    public DateTime PlazoHasta => PlazoDesde.AddDays(19);

    public SemestreTuristico Anterior => new(Inicio.AddMonths(-6));

    public SemestreTuristico Siguiente => new(Inicio.AddMonths(6));

    public bool Contiene(DateTime dia) => dia.Date >= Inicio && dia.Date <= Fin;

    /// <summary>«Oct 2026 – mar 2027».</summary>
    public string Texto
    {
        get
        {
            var t = $"{Mes(Inicio)} {Inicio.Year} – {Mes(Fin)} {Fin.Year}";
            return char.ToUpper(t[0], Es) + t[1..];
        }
    }

    /// <summary>«octubre 2026 a marzo 2027».</summary>
    public string TextoLargo => $"{Inicio.ToString("MMMM yyyy", Es)} a {Fin.ToString("MMMM yyyy", Es)}";

    /// <summary>«Plazo del 1 al 20 de abril de 2027».</summary>
    public string TextoPlazo => $"Plazo del 1 al 20 de {PlazoDesde.ToString("MMMM 'de' yyyy", Es)}";

    private static string Mes(DateTime d) => d.ToString("MMM", Es).TrimEnd('.');

    public override string ToString() => Texto;
}

/// <summary>Una reserva del informe con su cálculo. <see cref="Suma"/> es falso en las anuladas y en las que no tienen personas.</summary>
public sealed record LineaImpuestoTuristico(
    int IdVentaPorFacturar,
    string Rotulo,
    string Origen,
    string? Huesped,
    int? IdActivo,
    string Piso,
    string Municipio,
    DateTime Entrada,
    DateTime Salida,
    int Noches,
    int NochesGravadas,
    int? Personas,
    int Menores,
    bool Exenta,
    int Estancias,
    int EstanciasExentas,
    decimal TarifaGeneral,
    decimal RecargoMunicipal,
    decimal Cuota,
    decimal Recargo,
    bool Anulada,
    IReadOnlyList<string> Observaciones,
    decimal? Cobrado = null,
    bool CobradoEnMetalico = false)
{
    public decimal Total => Cuota + Recargo;

    /// <summary>Reserva con tasa que el huésped aún no ha pagado, ni en la web ni en metálico (enlace-para-el-huesped, planilla-de-reservas/planning).</summary>
    public bool PendienteDeCobro => Suma && Total > 0m && Cobrado is null;

    public decimal TarifaTotal => TarifaGeneral + RecargoMunicipal;

    public bool SinPersonas => !Anulada && Personas is null;

    public bool Suma => !Anulada && Personas is not null;
}

/// <summary>Las reservas de un piso con sus totales: una fila de las cifras para el modelo 950.</summary>
public sealed record PisoImpuestoTuristico(int? IdActivo, string Piso, string Municipio, IReadOnlyList<LineaImpuestoTuristico> Lineas)
{
    public int Estancias => Lineas.Where(l => l.Suma).Sum(l => l.Estancias);
    public int EstanciasExentas => Lineas.Where(l => l.Suma).Sum(l => l.EstanciasExentas);
    public decimal Cuota => Lineas.Where(l => l.Suma).Sum(l => l.Cuota);
    public decimal Recargo => Lineas.Where(l => l.Suma).Sum(l => l.Recargo);
    public decimal Total => Cuota + Recargo;

    /// <summary>Tarifas que se han aplicado en el piso («ET4 · 1,75 + 1,75»; varias separadas por «/» si cambian dentro del semestre).</summary>
    public string TextoTarifa
    {
        get
        {
            var tarifas = Lineas.Where(l => l.Suma && l.Estancias > 0).Select(l => (l.TarifaGeneral, l.RecargoMunicipal)).Distinct().OrderBy(t => t.TarifaGeneral).ThenBy(t => t.RecargoMunicipal).ToList();
            if (tarifas.Count == 0) return "ET4";
            return "ET4 · " + string.Join(" / ", tarifas.Select(t => t.RecargoMunicipal == 0 ? ImpuestoTuristico.Euros(t.TarifaGeneral) : $"{ImpuestoTuristico.Euros(t.TarifaGeneral)} + {ImpuestoTuristico.Euros(t.RecargoMunicipal)}"));
        }
    }
}

/// <summary>Una fila de las cifras para copiar en el modelo 950.</summary>
public sealed record CifraModelo950(string Piso, string Municipio, decimal TarifaGeneral, decimal RecargoMunicipal, int Estancias, int EstanciasExentas, decimal Cuota, decimal Recargo)
{
    public decimal Total => Cuota + Recargo;

    /// <summary>«ET4 · 1,75 + 1,75».</summary>
    public string TextoTarifa => "ET4 · " + (RecargoMunicipal == 0m ? ImpuestoTuristico.Euros(TarifaGeneral) : $"{ImpuestoTuristico.Euros(TarifaGeneral)} + {ImpuestoTuristico.Euros(RecargoMunicipal)}");
}

/// <summary>Informe del impuesto turístico de un semestre.</summary>
public sealed record InformeImpuestoTuristico(SemestreTuristico Semestre, IReadOnlyList<PisoImpuestoTuristico> Pisos, ParametrosImpuestoTuristico Parametros,
    DateTime? FechaPresentacion, decimal? ImportePresentado)
{
    public IEnumerable<LineaImpuestoTuristico> Lineas => Pisos.SelectMany(p => p.Lineas);
    public int Reservas => Lineas.Count();
    public int FueraDelCalculo => Lineas.Count(l => !l.Suma);
    public int SinPersonas => Lineas.Count(l => l.SinPersonas);
    public int Estancias => Pisos.Sum(p => p.Estancias);
    public int EstanciasExentas => Pisos.Sum(p => p.EstanciasExentas);
    public decimal Cuota => Pisos.Sum(p => p.Cuota);
    public decimal Recargo => Pisos.Sum(p => p.Recargo);
    public decimal Total => Cuota + Recargo;
    public bool Presentado => FechaPresentacion is not null;

    /// <summary>
    /// Lo cobrado de la tasa, IVA incluido: en la web de huéspedes (enlace-para-el-huesped) y en metálico, marcado a mano en el planning
    /// (planilla-de-reservas/planning). No se factura ni se contabiliza.
    /// </summary>
    public decimal Cobrado => Lineas.Where(l => !l.Anulada).Sum(l => l.Cobrado ?? 0m);

    /// <summary>Lo cobrado en la web de huéspedes.</summary>
    public decimal CobradoWeb => Lineas.Where(l => !l.Anulada && !l.CobradoEnMetalico).Sum(l => l.Cobrado ?? 0m);

    /// <summary>Lo cobrado en metálico.</summary>
    public decimal CobradoMetalico => Lineas.Where(l => !l.Anulada && l.CobradoEnMetalico).Sum(l => l.Cobrado ?? 0m);

    /// <summary>Reservas que han pagado la tasa, en la web o en metálico.</summary>
    public int ReservasCobradas => Lineas.Count(l => !l.Anulada && l.Cobrado is not null);

    /// <summary>Reservas que la han pagado en metálico.</summary>
    public int ReservasCobradasMetalico => Lineas.Count(l => !l.Anulada && l.Cobrado is not null && l.CobradoEnMetalico);

    /// <summary>Reservas con tasa que no la han pagado ni en la web ni en metálico.</summary>
    public int ReservasPendientesCobro => Lineas.Count(l => l.PendienteDeCobro);

    /// <summary>Tasa (sin IVA) de las reservas que no la han pagado.</summary>
    public decimal PendienteCobro => Lineas.Where(l => l.PendienteDeCobro).Sum(l => l.Total);

    /// <summary>
    /// Cifras para el modelo 950: una fila por piso (establecimiento) y tarifa, con las estancias sujetas, las exentas por menores, la cuota y el recargo.
    /// </summary>
    public IReadOnlyList<CifraModelo950> Cifras950 =>
        Pisos.SelectMany(p => p.Lineas.Where(l => l.Suma && (l.Estancias > 0 || l.EstanciasExentas > 0) && l.TarifaTotal > 0m)
                .GroupBy(l => (l.TarifaGeneral, l.RecargoMunicipal))
                .OrderBy(g => g.Min(l => l.Entrada))
                .Select(g => new CifraModelo950(p.Piso, p.Municipio, g.Key.TarifaGeneral, g.Key.RecargoMunicipal, g.Sum(l => l.Estancias), g.Sum(l => l.EstanciasExentas),
                    g.Sum(l => l.Cuota), g.Sum(l => l.Recargo))))
            .ToList();

    /// <summary>Municipios con recargo en el semestre (para el rótulo «Recargo de Castelldefels»).</summary>
    public string MunicipiosConRecargo => string.Join(", ", Lineas.Where(l => l.Suma && l.Recargo != 0).Select(l => l.Municipio).Distinct());
}

/// <summary>Estado del semestre para la agenda de Inicio.</summary>
public sealed record AvisoImpuestoTuristico(SemestreTuristico Semestre, decimal Total, DateTime PlazoHasta, int SinPersonas);

/// <summary>
/// Impuesto sobre las estancias en establecimientos turísticos de Cataluña (facturacion/reservas/impuesto-turistico): cálculo del semestre desde las
/// ventas por facturar de los pisos de municipios con tarifa, y semestres marcados como presentados.
/// <para>
/// Cálculo de cada reserva no anulada con personas: estancias = (personas − menores) × noches con el tope (7); la cuota y el recargo son las
/// estancias por la tarifa general y por el recargo municipal vigentes el día de entrada, redondeados cada uno a céntimos (al alza desde medio
/// céntimo); los totales del piso y del semestre son la suma de las reservas. Una estancia exenta suma 0. Cada reserva entra entera en el
/// semestre de su día de entrada. Todas las plataformas cuentan.
/// </para>
/// </summary>
public sealed class ServicioImpuestoTuristico
{
    private readonly IBaseDatos _bd;
    private readonly IAutorizadorAcciones _autorizador;
    private readonly IReloj _reloj;

    public ServicioImpuestoTuristico(IBaseDatos bd, IAutorizadorAcciones? autorizador = null, IReloj? reloj = null)
    {
        _bd = bd;
        _autorizador = autorizador ?? AutorizadorTodo.Instancia;
        _reloj = reloj ?? RelojSistema.Instancia;
    }

    public DateTime Hoy => _reloj.Ahora.Date;

    public Task<bool> PuedeAsync() => _autorizador.PuedeAsync(Acciones.ImpuestoTuristico);

    public Task<ParametrosImpuestoTuristico> ParametrosAsync() => _bd.EjecutarAsync(ParametrosAsync);

    internal static async Task<ParametrosImpuestoTuristico> ParametrosAsync(ISesionDatos s)
    {
        var tarifas = await s.ConsultarAsync(
            "SELECT IdImpuestoTuristicoTarifa, Municipio, TipoEstablecimiento, Desde, TarifaGeneral, RecargoMunicipal, Fuente FROM ImpuestoTuristicoTarifas ORDER BY Municipio, Desde",
            f => new TarifaImpuestoTuristico(f.Entero("IdImpuestoTuristicoTarifa"), (f.Texto("Municipio") ?? "").Trim(), (f.Texto("TipoEstablecimiento") ?? "ET4").Trim(),
                f.Fecha("Desde"), f.Decimal("TarifaGeneral"), f.Decimal("RecargoMunicipal"), f.Texto("Fuente")));
        var config = await s.ConsultarPrimeroAsync("SELECT ImpuestoTuristicoTopeNoches, ImpuestoTuristicoEdadExenta FROM Configuracion WHERE IdConfiguracion = 1",
            f => (Tope: f.EnteroNulo("ImpuestoTuristicoTopeNoches"), Edad: f.EnteroNulo("ImpuestoTuristicoEdadExenta")));
        return new ParametrosImpuestoTuristico(tarifas, config.Tope is > 0 ? config.Tope.Value : 7, config.Edad is > 0 ? config.Edad.Value : 17);
    }

    /// <summary>Informe del semestre para la sociedad.</summary>
    public async Task<Resultado<InformeImpuestoTuristico>> InformeAsync(string idSociedad, SemestreTuristico semestre)
    {
        if (!await PuedeAsync())
            return Resultado<InformeImpuestoTuristico>.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para ver el impuesto turístico.", null, null, "Pídeselo a quien administra los permisos."));
        return Resultado<InformeImpuestoTuristico>.Correcto(await _bd.EjecutarAsync(s => InformeAsync(s, idSociedad, semestre)));
    }

    internal static async Task<InformeImpuestoTuristico> InformeAsync(ISesionDatos s, string idSociedad, SemestreTuristico semestre)
    {
        var parametros = await ParametrosAsync(s);
        var ventas = await RepositorioVentas.ListarAsync(s, idSociedad, semestre.Inicio, semestre.Fin);
        var pisos = await PisosAsync(s, idSociedad);
        var origenes = (await RepositorioVentas.OrigenesAsync(s, idSociedad)).ToDictionary(o => o.IdOrigenVenta, o => o.Nombre);
        var presentado = await s.ConsultarPrimeroAsync("SELECT FechaPresentacion, Importe FROM ImpuestoTuristicoSemestres WHERE IdSociedad = ? AND Inicio = ?",
            f => (Fecha: (DateTime?)f.Fecha("FechaPresentacion"), Importe: f.DecimalNulo("Importe")), idSociedad, semestre.Inicio);
        return Calcular(semestre, ventas, pisos, origenes, parametros, presentado.Fecha, presentado.Importe);
    }

    /// <summary>Activos de la sociedad con su nombre y el municipio de su dirección.</summary>
    public Task<IReadOnlyDictionary<int, (string Nombre, string? Municipio)>> PisosAsync(string idSociedad) => _bd.EjecutarAsync(s => PisosAsync(s, idSociedad));

    /// <summary>Activos de la sociedad con su nombre y el municipio de su dirección.</summary>
    internal static async Task<IReadOnlyDictionary<int, (string Nombre, string? Municipio)>> PisosAsync(ISesionDatos s, string idSociedad)
    {
        var filas = await s.ConsultarAsync(
            "SELECT a.IdActivo, a.Nombre, a.Codigo, i.Municipio FROM Activos AS a LEFT JOIN ActivosInmuebles AS i ON a.IdActivo = i.IdActivo WHERE a.IdSociedad = ?",
            f => (Id: f.Entero("IdActivo"), Nombre: (f.Texto("Nombre") ?? f.Texto("Codigo") ?? $"Activo {f.Entero("IdActivo")}").Trim(), Municipio: f.Texto("Municipio")?.Trim()), idSociedad);
        return filas.ToDictionary(f => f.Id, f => (f.Nombre, f.Municipio));
    }

    /// <summary>El cálculo del informe, sin base de datos (lo usan las pruebas). Solo entran las ventas de pisos de municipios con tarifa.</summary>
    public static InformeImpuestoTuristico Calcular(SemestreTuristico semestre, IEnumerable<VentaPorFacturar> ventas, IReadOnlyDictionary<int, (string Nombre, string? Municipio)> pisos,
        IReadOnlyDictionary<int, string> origenes, ParametrosImpuestoTuristico parametros, DateTime? fechaPresentacion = null, decimal? importePresentado = null)
    {
        var lineas = new List<LineaImpuestoTuristico>();
        foreach (var v in ventas)
        {
            if (!semestre.Contiene(v.FechaReferencia)) continue;
            if (v.IdActivo is not int idActivo || !pisos.TryGetValue(idActivo, out var piso) || !parametros.TieneTarifas(piso.Municipio)) continue;
            lineas.Add(Linea(v, piso.Nombre, MunicipioBonito(piso.Municipio!, parametros), origenes.GetValueOrDefault(v.IdOrigenVenta) ?? "", parametros));
        }
        var porPiso = lineas.GroupBy(l => (l.IdActivo, l.Piso, l.Municipio))
            .Select(g => new PisoImpuestoTuristico(g.Key.IdActivo, g.Key.Piso, g.Key.Municipio, g.OrderBy(l => l.Entrada).ThenBy(l => l.IdVentaPorFacturar).ToList()))
            .OrderBy(p => p.Piso, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new InformeImpuestoTuristico(semestre, porPiso, parametros, fechaPresentacion, importePresentado);
    }

    /// <summary>El cálculo de una reserva.</summary>
    public static LineaImpuestoTuristico Linea(VentaPorFacturar v, string piso, string municipio, string origen, ParametrosImpuestoTuristico parametros)
    {
        var entrada = v.FechaReferencia.Date;
        var salida = v.FechaFin is DateTime f && f.Date > entrada ? f.Date : entrada.AddDays(Math.Max(1, (int)Math.Round(v.Cantidad)));
        var noches = (salida - entrada).Days;
        var gravadas = Math.Min(noches, parametros.TopeNoches);
        var observaciones = new List<string>();
        var tarifa = parametros.Vigente(municipio, entrada);
        var menores = v.Personas is int p ? Math.Clamp(v.Menores ?? 0, 0, p) : v.Menores ?? 0;
        int estancias = 0, exentasMenores = 0;
        decimal cuota = 0m, recargo = 0m;
        if (v.Anulada) observaciones.Add("Anulada");
        else if (v.Personas is null) observaciones.Add("Faltan las personas");
        else if (v.EstanciaExenta) observaciones.Add(string.IsNullOrWhiteSpace(v.MotivoExencion) ? "Estancia exenta" : $"Estancia exenta: {v.MotivoExencion.Trim()}");
        else if (tarifa is null) observaciones.Add("Sin tarifa ese día");
        else
        {
            estancias = (v.Personas.Value - menores) * gravadas;
            exentasMenores = menores * gravadas;
            cuota = Math.Round(estancias * tarifa.TarifaGeneral, 2, MidpointRounding.AwayFromZero);
            recargo = Math.Round(estancias * tarifa.RecargoMunicipal, 2, MidpointRounding.AwayFromZero);
        }
        if (!v.Anulada && noches > parametros.TopeNoches) observaciones.Add($"Tope de {parametros.TopeNoches} noches");
        if (!v.Anulada && !SemestreTuristico.De(entrada).Contiene(salida.AddDays(-1))) observaciones.Add("Sale en el semestre siguiente: cuenta entera aquí");
        return new LineaImpuestoTuristico(v.IdVentaPorFacturar, v.Rotulo, origen, v.Titular?.Trim(), v.IdActivo, piso, municipio, entrada, salida, noches, gravadas,
            v.Personas, menores, v.EstanciaExenta, estancias, exentasMenores, tarifa?.TarifaGeneral ?? 0m, tarifa?.RecargoMunicipal ?? 0m, cuota, recargo, v.Anulada, observaciones,
            v.TasaCobrada, v.TasaEnMetalico && v.TasaCobrada is not null);
    }

    /// <summary>Marca el semestre como presentado (con la fecha de presentación y el total del informe) o, con null, lo desmarca.</summary>
    public async Task<Resultado> MarcarPresentadoAsync(string idSociedad, SemestreTuristico semestre, DateTime? fechaPresentacion, decimal? importe, Actor actor)
    {
        if (!await PuedeAsync())
            return Resultado.Fallo(new Error("Seguridad.SinPermiso", "No tienes permiso para marcar el impuesto turístico como presentado.", null, null, "Pídeselo a quien administra los permisos."));
        if (fechaPresentacion is DateTime f && (f.Date < semestre.Inicio || f.Date > Hoy))
            return Resultado.Fallo(new Error("ImpuestoTuristico.FechaNoValida", "La fecha de presentación no puede ser anterior al semestre ni posterior a hoy.", semestre.Texto, null,
                "Escribe el día en que presentaste el modelo 950 en la web de la Agència Tributària de Catalunya."));
        await _bd.EnTransaccionAsync(async s =>
        {
            await s.EjecutarAsync("DELETE FROM ImpuestoTuristicoSemestres WHERE IdSociedad = ? AND Inicio = ?", idSociedad, semestre.Inicio);
            if (fechaPresentacion is DateTime fp)
                await s.EjecutarAsync("INSERT INTO ImpuestoTuristicoSemestres (IdSociedad, Inicio, FechaPresentacion, Importe, Operador, FechaAnotacion) VALUES (?, ?, ?, ?, ?, ?)",
                    idSociedad, semestre.Inicio, fp.Date, importe, actor.Nombre.Length <= 30 ? actor.Nombre : actor.Nombre[..30], _reloj.Ahora);
            return 0;
        });
        return Resultado.Correcto();
    }

    /// <summary>
    /// Aviso de agenda de Inicio: el semestre cuyo plazo empieza dentro de 15 días o está abierto, si no está presentado y su total no es 0.
    /// Null si no toca avisar (o sin permiso).
    /// </summary>
    public async Task<AvisoImpuestoTuristico?> AvisoAsync(string idSociedad)
    {
        if (!await PuedeAsync()) return null;
        var hoy = Hoy;
        var semestre = SemestreTuristico.De(hoy).Anterior;
        if (hoy > semestre.PlazoHasta) semestre = semestre.Siguiente;
        if (hoy < semestre.PlazoDesde.AddDays(-15) || hoy > semestre.PlazoHasta) return null;
        var informe = await _bd.EjecutarAsync(s => InformeAsync(s, idSociedad, semestre));
        if (informe.Presentado || informe.Total == 0m) return null;
        return new AvisoImpuestoTuristico(semestre, informe.Total, semestre.PlazoHasta, informe.SinPersonas);
    }

    /// <summary>Reservas del semestre en curso (las de entrada hasta hoy y las futuras del semestre) sin número de personas, para el aviso de salud.</summary>
    public async Task<(SemestreTuristico Semestre, int SinPersonas)> SinPersonasAsync(string idSociedad)
    {
        var semestre = SemestreTuristico.De(Hoy);
        var informe = await _bd.EjecutarAsync(s => InformeAsync(s, idSociedad, semestre));
        return (semestre, informe.SinPersonas);
    }

    internal static bool MismoMunicipio(string? a, string? b) => string.Equals(SinAcentos(a), SinAcentos(b), StringComparison.Ordinal);

    internal static string MunicipioBonito(string municipio, ParametrosImpuestoTuristico p) =>
        p.Tarifas.FirstOrDefault(t => MismoMunicipio(t.Municipio, municipio))?.Municipio ?? municipio;

    private static string SinAcentos(string? texto) =>
        new string((texto ?? "").Trim().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant();

    internal static string Euros(decimal d) => d.ToString("N2", CultureInfo.GetCultureInfo("es-ES"));
}

/// <summary>Atajos para las clases del impuesto turístico.</summary>
internal static class ImpuestoTuristico
{
    public static bool MismoMunicipio(string? a, string? b) => ServicioImpuestoTuristico.MismoMunicipio(a, b);
    public static string Euros(decimal d) => ServicioImpuestoTuristico.Euros(d);
}
