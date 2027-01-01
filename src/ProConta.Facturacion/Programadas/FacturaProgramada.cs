using System.Globalization;
using ProConta.Facturacion.Facturas;

namespace ProConta.Facturacion.Programadas;

/// <summary>
/// Cadencia de una programada (RF-PRO-01): cada 1, 2, 3, 4, 6 o 12 meses, o una sola vez. El código es el texto que se
/// guarda en FacturasProgramadas.Periodicidad.
/// </summary>
public sealed record Periodicidad(string Codigo, string Texto, int Meses)
{
    public static readonly Periodicidad Mensual = new("MENSUAL", "Mensual", 1);
    public static readonly Periodicidad Bimestral = new("BIMESTRAL", "Bimestral (cada 2 meses)", 2);
    public static readonly Periodicidad Trimestral = new("TRIMESTRAL", "Trimestral (cada 3 meses)", 3);
    public static readonly Periodicidad Cuatrimestral = new("CUATRIMESTRAL", "Cuatrimestral (cada 4 meses)", 4);
    public static readonly Periodicidad Semestral = new("SEMESTRAL", "Semestral (cada 6 meses)", 6);
    public static readonly Periodicidad Anual = new("ANUAL", "Anual", 12);
    public static readonly Periodicidad Puntual = new("PUNTUAL", "Una sola vez", 0);

    public static IReadOnlyList<Periodicidad> Todas { get; } = [Mensual, Bimestral, Trimestral, Cuatrimestral, Semestral, Anual, Puntual];

    public bool EsPuntual => Meses == 0;

    /// <summary>La de ese código; mensual si el código no se conoce (o falta).</summary>
    public static Periodicidad De(string? codigo) =>
        Todas.FirstOrDefault(p => string.Equals(p.Codigo, codigo?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Mensual;

    public override string ToString() => Texto;
}

/// <summary>Qué se crea en cada vencimiento: un borrador sin número o una factura validada (numerada y contabilizada).</summary>
public enum AlGenerar
{
    Borrador,
    Validar
}

/// <summary>
/// Fechas de una programada (RF-PRO-02). Un día de 1 a 28 es fijo; 29, 30 y 31 son la posición desde el final del mes
/// (31 el último día, 30 el penúltimo y 29 el antepenúltimo): 31 ene → 28 feb → 31 mar; 29 ene → 26 feb → 29 mar.
/// Cada fecha se calcula desde la primera (nunca desde la anterior), para que un febrero no arrastre el día a los
/// meses siguientes.
/// </summary>
public static class CalendarioProgramacion
{
    /// <summary>El día <paramref name="dia"/> (1 a 31) del mes de <paramref name="mes"/> según el ancla.</summary>
    public static DateTime Anclar(DateTime mes, int dia)
    {
        if (dia is < 1 or > 31) throw new ArgumentOutOfRangeException(nameof(dia), dia, "El día de emisión va de 1 a 31.");
        var ultimo = DateTime.DaysInMonth(mes.Year, mes.Month);
        var d = dia <= 28 ? dia : ultimo - (31 - dia);
        return new DateTime(mes.Year, mes.Month, d);
    }

    /// <summary>
    /// <paramref name="origen"/> desplazada <paramref name="meses"/> meses con el ancla de su propio día (31/01 + 1 mes
    /// = 28/02; + 2 meses = 31/03).
    /// </summary>
    public static DateTime Desplazar(DateTime origen, int meses) => Anclar(origen.AddDays(1 - origen.Day).AddMonths(meses), origen.Day);

    /// <summary>
    /// Extremo de un periodo desplazado <paramref name="meses"/> meses: como <see cref="Desplazar"/>, pero si el origen es
    /// el último día de su mes, el resultado es el último día del mes de destino (30/11 → 31/12; 28/02 → 31/03), para
    /// que un periodo de mes completo siga siéndolo (facturacion/programadas 2026-12-21 11:10).
    /// </summary>
    public static DateTime DesplazarPeriodo(DateTime origen, int meses)
    {
        if (origen.Day != DateTime.DaysInMonth(origen.Year, origen.Month)) return Desplazar(origen, meses);
        var mes = origen.AddDays(1 - origen.Day).AddMonths(meses);
        return new DateTime(mes.Year, mes.Month, DateTime.DaysInMonth(mes.Year, mes.Month));
    }

    /// <summary>
    /// Primera emisión: el día de emisión en el mes de la fecha de inicio o, si ya ha pasado, en el siguiente. Sin día
    /// de emisión, la propia fecha de inicio.
    /// </summary>
    public static DateTime PrimeraEmision(DateTime inicio, int? diaEmision)
    {
        if (diaEmision is not int dia) return inicio.Date;
        var enMes = Anclar(inicio, dia);
        return enMes >= inicio.Date ? enMes : Anclar(inicio.AddDays(1 - inicio.Day).AddMonths(1), dia);
    }

    /// <summary>
    /// Emisión número <paramref name="indice"/> (0 = la primera): la primera desplazada <c>indice × meses</c> con el ancla
    /// del día de emisión (o del día de la primera, si no hay).
    /// </summary>
    public static DateTime Emision(DateTime inicio, int? diaEmision, Periodicidad periodicidad, int indice)
    {
        var primera = PrimeraEmision(inicio, diaEmision);
        if (indice == 0 || periodicidad.EsPuntual) return primera;
        return Anclar(primera.AddDays(1 - primera.Day).AddMonths(indice * periodicidad.Meses), diaEmision ?? primera.Day);
    }
}

/// <summary>
/// Marcadores del texto de una programada que cada factura sustituye por su periodo, como hacía el ERP:
/// %FECHAINICIO% y %FECHAFIN% pasan a «01/08/2026» y «31/08/2026» (sin periodo, quedan vacíos).
/// </summary>
public static class MarcadoresPeriodo
{
    public const string Inicio = "%FECHAINICIO%";
    public const string Fin = "%FECHAFIN%";

    public static string Sustituir(string? texto, DateTime? desde, DateTime? hasta)
    {
        if (string.IsNullOrEmpty(texto)) return texto ?? "";
        return texto
            .Replace(Inicio, desde?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace(Fin, hasta?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Línea de una programada: la de una factura (se copia tal cual a cada factura generada).</summary>
/// <remarks>LineasFacturasProgramadas no tiene fecha ni importes calculados: se recalculan desde cantidad y precio.</remarks>
public static class LineasProgramada
{
    public static LineaFacturaVenta Copiar(LineaFacturaVenta l)
    {
        var c = l.Copiar();
        c.Fecha = null;
        c.Recalcular();
        return c;
    }

    /// <summary>
    /// Línea de plantilla a partir de una línea de factura. La plantilla solo guarda cantidad, precio y descuentos: si con
    /// ellos no sale el total de la factura (las facturas del ERP guardan en esos campos valores que no son descuentos),
    /// la línea se fija desde su total, con la base y la cuota correctas y sin descuentos.
    /// </summary>
    public static LineaFacturaVenta DesdeLineaFactura(LineaFacturaVenta l)
    {
        var total = l.ImporteTotal.Valor;
        var c = Copiar(l);
        if (c.ImporteTotal.Valor != total) c.FijarTotal(total);
        return c;
    }
}

/// <summary>
/// Ente FacturaProgramada (facturacion/programadas): una plantilla sin número (cliente, condiciones y líneas, como una
/// factura) más su programación. Cada vencimiento crea una factura de la sociedad con el periodo de ese vencimiento.
/// <see cref="Plantilla"/> reutiliza el ente FacturaVenta para que el editor, el cálculo y las reglas sean los mismos;
/// sus FechaInicioValidez y FechaFinValidez son el periodo de la primera factura.
/// </summary>
public sealed class FacturaProgramada
{
    public int IdFacturaProgramada { get; internal set; }

    /// <summary>Ejercicio en que se creó; da la sociedad. Las facturas van al ejercicio de su fecha de emisión.</summary>
    public int IdSociedadEjercicio { get; internal set; }
    public int? IdContrato { get; internal set; }
    public FacturaVenta Plantilla { get; internal set; } = new();

    public Periodicidad Periodicidad { get; set; } = Periodicidad.Mensual;
    public DateTime? FechaInicio { get; set; }
    public byte? DiaEmision { get; set; }

    /// <summary>Final por fecha: después de ella no se emite ninguna factura (null = sin fecha final).</summary>
    public DateTime? FechaFin { get; set; }

    /// <summary>Final por número de facturas (null = sin límite). Una puntual es siempre una.</summary>
    public int? NumeroRepeticiones { get; set; }

    /// <summary>Facturas ya generadas: es el índice del próximo vencimiento.</summary>
    public int FacturasGeneradas { get; internal set; }
    public DateTime? ProximaFechaEmision { get; internal set; }
    public DateTime? FechaUltimaGeneracion { get; internal set; }
    public bool Activa { get; set; }
    public AlGenerar AlGenerar { get; set; } = AlGenerar.Borrador;
    public bool EnviarPorEmail { get; set; }

    /// <summary>Índice de la revisión anual de la renta: «IPC», «IRAV» o null, sin revisión (facturacion/contratos 2026-12-04 19:12).</summary>
    public string? IndiceRevision { get; set; }

    /// <summary>Día 1 del mes de la próxima revisión anual (null, sin revisión). Al aplicarla o aplazarla un año pasa al año siguiente.</summary>
    public DateTime? FechaProximaRevision { get; set; }

    /// <summary>Cómo se avisa al inquilino de la revisión: «CORREO» o «MANO».</summary>
    public string AvisoRevision { get; set; } = Revision.FormasAviso.Correo;
    public DateTime FechaAlta { get; internal set; }
    public string? OperadorAlta { get; internal set; }
    public string? Historial { get; internal set; }
    public int Version { get; internal set; }

    public bool EsNueva => IdFacturaProgramada == 0;

    /// <summary>
    /// Programada nueva sin guardar con esta plantilla (la casilla «Periódica» de una factura nueva): mensual, desde
    /// <paramref name="hoy"/>, emisión el día 1 y activa; el periodo de la primera factura se propone con
    /// <see cref="ServicioProgramadas.ProponerPeriodo"/>.
    /// </summary>
    public static FacturaProgramada DesdePlantilla(FacturaVenta plantilla, DateTime hoy)
    {
        var p = new FacturaProgramada
        {
            IdSociedadEjercicio = plantilla.IdSociedadEjercicio,
            Plantilla = plantilla,
            FechaInicio = hoy.Date,
            DiaEmision = 1,
            Activa = true,
            FechaAlta = hoy
        };
        ServicioProgramadas.ProponerPeriodo(p);
        return p;
    }

    /// <summary>Sustituye la plantilla por otra (el editor trabaja sobre su propia copia).</summary>
    public void CambiarPlantilla(FacturaVenta plantilla) => Plantilla = plantilla;

    /// <summary>Código visible: «P-0041» (o «Programada nueva»).</summary>
    public string Rotulo => RotuloDe(IdFacturaProgramada);

    public static string RotuloDe(int id) => id > 0 ? $"P-{id:0000}" : "Programada nueva";

    /// <summary>Repeticiones efectivas: 1 en una puntual; si no, las indicadas.</summary>
    public int? Limite => Periodicidad.EsPuntual ? 1 : NumeroRepeticiones;

    /// <summary>Fecha del vencimiento <paramref name="indice"/> (0 = la primera factura), o null si falta el inicio.</summary>
    public DateTime? Emision(int indice) =>
        FechaInicio is { } inicio ? CalendarioProgramacion.Emision(inicio, DiaEmision, Periodicidad, indice) : null;

    /// <summary>Periodo facturado del vencimiento <paramref name="indice"/>: el primero desplazado <c>indice × meses</c>.</summary>
    public (DateTime? Desde, DateTime? Hasta) Periodo(int indice)
    {
        var meses = indice * Periodicidad.Meses;
        return (Plantilla.FechaInicioValidez is { } d ? CalendarioProgramacion.DesplazarPeriodo(d, meses) : null,
            Plantilla.FechaFinValidez is { } h ? CalendarioProgramacion.DesplazarPeriodo(h, meses) : null);
    }

    /// <summary>
    /// Si el vencimiento <paramref name="indice"/> todavía existe: no ha alcanzado el número de repeticiones ni pasa de
    /// la fecha final.
    /// </summary>
    public bool ExisteVencimiento(int indice) =>
        Emision(indice) is { } e && (Limite is not int l || indice < l) && (FechaFin is not { } fin || e <= fin.Date);

    /// <summary>Finalizada: ya no le queda ningún vencimiento.</summary>
    public bool Finalizada => FechaInicio is not null && !ExisteVencimiento(FacturasGeneradas);

    /// <summary>La próxima fecha de emisión según la programación (null si está finalizada o le falta el inicio).</summary>
    public DateTime? ProximaCalculada => ExisteVencimiento(FacturasGeneradas) ? Emision(FacturasGeneradas) : null;

    /// <summary>Activa, Pausada (inactiva con vencimientos pendientes) o Finalizada.</summary>
    public string TextoEstado => Finalizada ? "Finalizada" : Activa ? "Activa" : "Pausada";

    /// <summary>Las próximas <paramref name="cuantas"/> fechas de emisión, para comprobar el ancla en pantalla.</summary>
    public IReadOnlyList<DateTime> ProximasEmisiones(int cuantas)
    {
        var r = new List<DateTime>();
        for (var i = FacturasGeneradas; r.Count < cuantas && ExisteVencimiento(i); i++) r.Add(Emision(i)!.Value);
        return r;
    }

    /// <summary>
    /// Las próximas <paramref name="cuantas"/> emisiones, cada una con el periodo que facturará (facturacion/programadas
    /// 2026-12-21 10:50): la fecha de emisión y el periodo son cosas distintas (la de enero puede facturar diciembre).
    /// </summary>
    public IReadOnlyList<VencimientoProgramada> ProximosVencimientos(int cuantas)
    {
        var r = new List<VencimientoProgramada>();
        for (var i = FacturasGeneradas; r.Count < cuantas && ExisteVencimiento(i); i++)
        {
            var (desde, hasta) = Periodo(i);
            r.Add(new VencimientoProgramada(Emision(i)!.Value, desde, hasta));
        }
        return r;
    }

    /// <summary>Periodo de la próxima factura (null en los dos si está finalizada, le falta el inicio o no lleva periodo).</summary>
    public (DateTime? Desde, DateTime? Hasta) PeriodoProximo => ProximaCalculada is null ? (null, null) : Periodo(FacturasGeneradas);

    /// <summary>
    /// Mueve la próxima emisión a <paramref name="nueva"/> y las siguientes al mismo día (facturacion/programadas 2026-12-26 10:50):
    /// el día de emisión pasa a ser el de <paramref name="nueva"/> (del 29 en adelante, contado desde el final del mes, para que
    /// la próxima caiga justo en esa fecha) y la fecha de inicio, el día de la primera emisión de ese calendario, de modo que el
    /// vencimiento número <see cref="FacturasGeneradas"/> sea <paramref name="nueva"/>. El periodo que factura cada emisión, las
    /// facturas ya generadas y la fecha final no cambian. Antes hay que comprobarlo con <see cref="ReglasProgramada.ProblemaProximaEmision"/>.
    /// </summary>
    public void FijarProximaEmision(DateTime nueva)
    {
        nueva = nueva.Date;
        var ultimo = DateTime.DaysInMonth(nueva.Year, nueva.Month);
        var dia = (byte)(nueva.Day <= 28 ? nueva.Day : 31 - (ultimo - nueva.Day));
        var meses = Periodicidad.EsPuntual ? 0 : FacturasGeneradas * Periodicidad.Meses;
        DiaEmision = dia;
        FechaInicio = CalendarioProgramacion.Anclar(nueva.AddDays(1 - nueva.Day).AddMonths(-meses), dia);
    }

    /// <summary>
    /// Si se puede deshacer la generación de la factura del vencimiento <paramref name="vencimiento"/>: tiene que ser la última que ha
    /// generado (<paramref name="ultimoGenerado"/>, el mayor vencimiento de sus facturas) y el último vencimiento que lleva contado. Si se
    /// movió la próxima emisión después de generarla, su fecha ya no es la del calendario y basta con que sea la última.
    /// </summary>
    public bool EsUltimaGeneracion(DateTime vencimiento, DateTime? ultimoGenerado)
    {
        if (FacturasGeneradas <= 0 || (ultimoGenerado is { } u && u.Date > vencimiento.Date)) return false;
        for (var i = FacturasGeneradas - 2; i >= 0 && Emision(i) is { } e && e >= vencimiento.Date; i--)
            if (e == vencimiento.Date) return false; // después contó otro vencimiento, aunque su factura ya no exista
        return true;
    }

    internal void Anotar(DateTime ahora, string operador, string accion)
    {
        var linea = $"{ahora:dd/MM/yyyy HH:mm} · {operador} · {accion}";
        Historial = string.IsNullOrEmpty(Historial) ? linea : Historial + Environment.NewLine + linea;
    }

    public IReadOnlyList<string> LineasHistorial =>
        (Historial ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    public FacturaProgramada Clonar()
    {
        var c = (FacturaProgramada)MemberwiseClone();
        c.Plantilla = Plantilla.Clonar();
        return c;
    }
}

/// <summary>Reglas sin BD de la programada.</summary>
public static class ReglasProgramada
{
    /// <summary>
    /// Lo que impide que una programada esté activa (y por tanto genere facturas): los datos de la factura que exige la
    /// validación (cliente, descripción, líneas con nombre y cuenta…) y la programación (inicio, día de emisión, final).
    /// Una programada pausada se puede guardar incompleta.
    /// </summary>
    public static IReadOnlyList<Incidencia> ValidarParaActivar(FacturaProgramada p)
    {
        var r = new List<Incidencia>();
        var plantilla = p.Plantilla.Clonar();
        plantilla.Estado = EstadoFactura.Borrador;
        r.AddRange(ReglasFactura.ValidarParaEmision(plantilla, null).Where(i => !i.EsAviso && i.Codigo != "Facturas.NoEsBorrador"));
        r.AddRange(ValidarLineas(p));
        r.AddRange(ValidarProgramacion(p));
        return r;
    }

    /// <summary>
    /// Descuentos que no se pueden calcular con sentido: un descuento fijo negativo o un descuento sobre un precio negativo.
    /// Así vienen las líneas del ERP que usan esos campos para otra cosa; con ellos las facturas saldrían con importes
    /// equivocados, así que la programada no se activa ni genera hasta corregirlos.
    /// </summary>
    private static IEnumerable<Incidencia> ValidarLineas(FacturaProgramada p)
    {
        foreach (var l in p.Plantilla.Lineas)
            if (l.DescuentoImporte < 0m || (l.PrecioUnitario < 0m && (l.DescuentoPorcentaje != 0m || l.DescuentoImporte != 0m)))
                yield return new("Programadas.DescuentoNoValido",
                    $"La línea {l.NumeroLinea} tiene descuentos que no se pueden calcular (Dto. % {l.DescuentoPorcentaje.ToString("0.##", CultureInfo.CurrentCulture)}, Dto. € {l.DescuentoImporte.ToString("0.##", CultureInfo.CurrentCulture)}) y su importe saldría mal. Escribe el total correcto en la línea o corrige el precio y quita los descuentos.",
                    $"Linea{l.NumeroLinea}.DescuentoImporte");
    }

    /// <summary>Coherencia de la programación (también en una pausada: lo que se guarda tiene que tener sentido).</summary>
    public static IReadOnlyList<Incidencia> ValidarProgramacion(FacturaProgramada p)
    {
        var r = new List<Incidencia>();
        if (p.FechaInicio is null)
            r.Add(new("Programadas.SinInicio", "Falta la fecha de inicio: desde ella se emite la primera factura.", "FechaInicio"));
        if (p.DiaEmision is byte d && d is < 1 or > 31)
            r.Add(new("Programadas.DiaEmision", $"El día de emisión va de 1 a 31 y es {d}. Del 29 al 31 cuentan desde el final del mes (31 = último día).", "DiaEmision"));
        if (p.NumeroRepeticiones is int n && n < 1)
            r.Add(new("Programadas.Repeticiones", "El número de facturas debe ser al menos 1. Déjalo vacío si no tiene final.", "NumeroRepeticiones"));
        if (p.NumeroRepeticiones is int nr && nr < p.FacturasGeneradas)
            r.Add(new("Programadas.RepeticionesGeneradas", $"Ya se han generado {p.FacturasGeneradas} facturas: el número de facturas no puede ser menor.", "NumeroRepeticiones"));
        if (p.FechaFin is { } fin && p.FechaInicio is { } ini && fin.Date < ini.Date)
            r.Add(new("Programadas.FinAntesDeInicio", $"La fecha final ({fin:dd/MM/yyyy}) es anterior a la de inicio ({ini:dd/MM/yyyy}).", "FechaFin"));
        if (p.FechaInicio is not null && p.Emision(0) is { } primera && p.FechaFin is { } f && primera > f.Date)
            r.Add(new("Programadas.SinVencimientos", $"Con esta fecha final no se emitiría ninguna factura: la primera sería el {primera:dd/MM/yyyy}.", "FechaFin"));
        return r;
    }

    /// <summary>
    /// Por qué no se puede mover la próxima emisión de <paramref name="p"/> a <paramref name="nueva"/> (null si se puede):
    /// le falta el inicio, ya está finalizada, la fecha no es posterior a la última emisión generada
    /// (<paramref name="ultimaGenerada"/>, el vencimiento de su última factura) o pasa de su fecha final.
    /// </summary>
    public static string? ProblemaProximaEmision(FacturaProgramada p, DateTime nueva, DateTime? ultimaGenerada)
    {
        nueva = nueva.Date;
        if (p.FechaInicio is null) return "Le falta la fecha de inicio. Ábrela y complétala.";
        if (p.ProximaCalculada is null) return "Está finalizada: ya no le quedan emisiones.";
        var ultima = ultimaGenerada?.Date;
        if (p.FacturasGeneradas > 0 && p.Emision(p.FacturasGeneradas - 1) is { } calculada && (ultima is null || calculada > ultima)) ultima = calculada;
        if (ultima is { } u && nueva <= u)
            return $"Su última emisión generada fue el {u.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}: la próxima tiene que ser posterior.";
        if (p.FechaFin is { } fin && nueva > fin.Date)
            return $"Su última fecha de emisión es el {fin.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} y la próxima no puede ser posterior. Si quieres, abre la programada y cambia antes su fecha final.";
        return null;
    }

    /// <summary>
    /// Periodo para pantallas: «01/12/2026 – 31/12/2026», con «…» en el extremo que falte, o «» si no lleva periodo.
    /// </summary>
    public static string TextoPeriodo(DateTime? desde, DateTime? hasta) =>
        desde is null && hasta is null ? ""
        : $"{(desde is { } d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "…")} – {(hasta is { } h ? h.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "…")}";

    /// <summary>Texto del final para listados: «Sin final», «12 facturas», «Hasta 31/12/2027».</summary>
    public static string TextoFinal(FacturaProgramada p) =>
        p.Periodicidad.EsPuntual ? "Una sola factura"
        : p.NumeroRepeticiones is int n ? $"{n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? "factura" : "facturas")}"
        : p.FechaFin is { } f ? $"Hasta {f:dd/MM/yyyy}"
        : "Sin final";
}

/// <summary>
/// Lo que ha pasado con la programada de una factura que se elimina: si ha retrocedido y, si no, el vencimiento posterior que lo impide.
/// </summary>
public sealed record GeneracionDeshecha(string Programada, bool Retrocede, DateTime Vencimiento, DateTime? Proxima)
{
    public string Texto => Retrocede
        ? Proxima is { } p
            ? $"{Programada} vuelve a tener pendiente esa factura: su próxima emisión es el {p.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}."
            : $"{Programada} ya no cuenta esa factura como generada, pero sigue finalizada: no emitirá otra por ella."
        : $"{Programada} no retrocede, porque ya ha generado vencimientos posteriores al {Vencimiento.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}. Si necesitas otra vez esa factura, hazla a mano (por ejemplo, duplicando otra del mismo cliente).";
}

/// <summary>Borrador eliminado y, si venía de una programada, lo que ha pasado con ella.</summary>
public sealed record BorradorEliminado(GeneracionDeshecha? Programada);

/// <summary>Un vencimiento de una programada: su fecha de emisión y el periodo que factura (sin periodo, null).</summary>
public sealed record VencimientoProgramada(DateTime Emision, DateTime? Desde, DateTime? Hasta);
