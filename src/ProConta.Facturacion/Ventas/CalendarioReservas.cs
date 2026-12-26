namespace ProConta.Facturacion.Ventas;

/// <summary>Estado de una reserva en el calendario (facturacion/reservas/planilla-de-reservas): por sus fechas respecto a hoy, o anulada.</summary>
public enum EstadoReserva
{
    /// <summary>La salida es anterior a hoy.</summary>
    Finalizada,

    /// <summary>Ha entrado y aún no ha salido (el día de salida cuenta como en curso).</summary>
    EnCurso,

    /// <summary>La entrada es posterior a hoy.</summary>
    Futura,

    Anulada
}

/// <summary>
/// Cómo está la tasa turística de una reserva (planilla-de-reservas 2026-12-26 13:45), con lo que la venta ya guarda: cobrada en la web, enlace enviado sin
/// pagar, pendiente sin enviar, sin cobrar con el huésped ya fuera o estancia exenta. <see cref="SinTasa"/>: el piso no tiene tarifa (no hay tasa que cobrar).
/// </summary>
public enum ClaseTasa
{
    SinTasa,
    Cobrada,
    EnlaceEnviado,
    Pendiente,
    SinCobrarTrasSalida,
    Exenta
}

/// <summary>
/// Un trozo de una reserva (o de un hueco libre) dentro de una semana del calendario. <see cref="Desde"/> y <see cref="Hasta"/> son días desde el lunes, en
/// medios días (0 a 7): la reserva empieza la tarde de su entrada (+0,5) y acaba la mañana de su salida (+0,5), para que el día de cambio de huésped se vean
/// las dos. Cortada a la izquierda o a la derecha cuando sigue en la semana anterior o en la siguiente.
/// </summary>
public sealed record TramoSemana(DateTime Lunes, decimal Desde, decimal Hasta, bool CortadaIzquierda, bool CortadaDerecha)
{
    /// <summary>Columna de inicio en una rejilla de 14 medios días (lunes mañana = 0).</summary>
    public int MedioDiaInicio => (int)(Desde * 2);

    /// <summary>Medios días que ocupa.</summary>
    public int MediosDias => (int)((Hasta - Desde) * 2);
}

/// <summary>Días sin reserva entre dos estancias de un piso: de la salida de una a la entrada de la siguiente.</summary>
public sealed record HuecoLibre(int? IdActivo, DateTime Desde, DateTime Hasta)
{
    public int Noches => (Hasta - Desde).Days;
}

/// <summary>Ocupación de un piso en un mes: noches ocupadas de las del mes.</summary>
public sealed record OcupacionMes(int? IdActivo, int NochesOcupadas, int NochesMes)
{
    public int NochesLibres => NochesMes - NochesOcupadas;

    /// <summary>Porcentaje redondeado a entero (al alza desde ,5).</summary>
    public int Porcentaje => NochesMes == 0 ? 0 : (int)Math.Round(NochesOcupadas * 100m / NochesMes, 0, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Cálculos de la pestaña «Calendario» de Ventas por facturar sin pantalla (facturacion/reservas/planilla-de-reservas, entrega 1): las semanas del mes, los
/// tramos de cada reserva por semana, los huecos libres, el estado de la reserva, la clase de su tasa y la ocupación. «Hoy» se pasa siempre, para probarlo.
/// </summary>
public static class CalendarioReservas
{
    /// <summary>Primer día del mes.</summary>
    public static DateTime InicioMes(int anio, int mes) => new(anio, mes, 1);

    /// <summary>Lunes de la semana de un día.</summary>
    public static DateTime Lunes(DateTime dia) => dia.Date.AddDays(-(((int)dia.DayOfWeek + 6) % 7));

    /// <summary>Los lunes de las semanas que enseña el mes: de la semana de su día 1 a la de su último día.</summary>
    public static IReadOnlyList<DateTime> Semanas(int anio, int mes)
    {
        var inicio = InicioMes(anio, mes);
        var ultimo = inicio.AddMonths(1).AddDays(-1);
        var semanas = new List<DateTime>();
        for (var l = Lunes(inicio); l <= ultimo; l = l.AddDays(7)) semanas.Add(l);
        return semanas;
    }

    /// <summary>Día de entrada de una venta.</summary>
    public static DateTime Entrada(VentaPorFacturar v) => v.FechaReferencia.Date;

    /// <summary>Día de salida: la fecha de salida o, sin ella, la entrada más sus noches (al menos una), como el informe del impuesto turístico.</summary>
    public static DateTime Salida(VentaPorFacturar v)
    {
        var entrada = Entrada(v);
        return v.FechaFin is DateTime f && f.Date > entrada ? f.Date : entrada.AddDays(Math.Max(1, (int)Math.Round(v.Cantidad)));
    }

    public static int Noches(VentaPorFacturar v) => (Salida(v) - Entrada(v)).Days;

    /// <summary>¿Toca la estancia algún día del rango [desde, hasta] (la noche o la mañana de salida)?</summary>
    public static bool Toca(VentaPorFacturar v, DateTime desde, DateTime hasta) => Entrada(v) <= hasta.Date && Salida(v) >= desde.Date;

    public static EstadoReserva Estado(VentaPorFacturar v, DateTime hoy) =>
        v.Anulada ? EstadoReserva.Anulada
        : Salida(v) < hoy.Date ? EstadoReserva.Finalizada
        : Entrada(v) <= hoy.Date ? EstadoReserva.EnCurso
        : EstadoReserva.Futura;

    public static string TextoEstado(EstadoReserva e) => e switch
    {
        EstadoReserva.Finalizada => "Finalizada",
        EstadoReserva.EnCurso => "En curso",
        EstadoReserva.Futura => "Futura",
        _ => "Anulada"
    };

    /// <summary>
    /// Clase de la tasa. <paramref name="importeTasa"/> es lo que pagaría el huésped (null: el piso no tiene tarifa o faltan las personas). Orden: exenta
    /// (estancia exenta, o sin nadie que pague); cobrada (pagó en la web); sin tarifa; sin cobrar con la salida ya pasada; enlace enviado; pendiente.
    /// </summary>
    public static ClaseTasa Tasa(VentaPorFacturar v, decimal? importeTasa, bool pisoConTarifa, DateTime hoy)
    {
        if (v.EstanciaExenta) return ClaseTasa.Exenta;
        if (v.TasaCobrada is decimal c && c > 0m) return ClaseTasa.Cobrada;
        if (!pisoConTarifa) return ClaseTasa.SinTasa;
        if (importeTasa is 0m) return ClaseTasa.Exenta;
        if (Salida(v) < hoy.Date) return ClaseTasa.SinCobrarTrasSalida;
        return v.EnlaceTasaEnviado is not null ? ClaseTasa.EnlaceEnviado : ClaseTasa.Pendiente;
    }

    public static string TextoTasa(ClaseTasa c) => c switch
    {
        ClaseTasa.Cobrada => "Tasa cobrada",
        ClaseTasa.EnlaceEnviado => "Enlace enviado, sin pagar",
        ClaseTasa.Pendiente => "Tasa pendiente, enlace sin enviar",
        ClaseTasa.SinCobrarTrasSalida => "Tasa sin cobrar y el huésped ya se ha ido",
        ClaseTasa.Exenta => "Estancia exenta",
        _ => "Sin tasa turística (el piso no tiene tarifa)"
    };

    /// <summary>Lo que se le pide por la tasa sin datos de la web: el total del informe del impuesto (cuota más recargo) más su IVA, redondeado a céntimos como la web.</summary>
    public static decimal ConIva(decimal totalSinIva, int tipoIva) => totalSinIva + Math.Round(totalSinIva * tipoIva / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Trozos de un intervalo de días [desde, hasta) en las semanas dadas, con medio día de desfase (de la tarde de <paramref name="desde"/> a la mañana de
    /// <paramref name="hasta"/>). Las semanas donde no cae no tienen trozo.
    /// </summary>
    public static IReadOnlyList<TramoSemana> Tramos(DateTime desde, DateTime hasta, IReadOnlyList<DateTime> semanas)
    {
        var tramos = new List<TramoSemana>();
        foreach (var lunes in semanas)
        {
            var a = (desde.Date - lunes).Days + 0.5m;
            var b = (hasta.Date - lunes).Days + 0.5m;
            if (b <= 0m || a >= 7m) continue;
            tramos.Add(new TramoSemana(lunes, Math.Max(0m, a), Math.Min(7m, b), a < 0m, b > 7m));
        }
        return tramos;
    }

    /// <summary>Tramos de una reserva.</summary>
    public static IReadOnlyList<TramoSemana> Tramos(VentaPorFacturar v, IReadOnlyList<DateTime> semanas) => Tramos(Entrada(v), Salida(v), semanas);

    /// <summary>Huecos libres de un piso: días sin reserva entre dos estancias seguidas no anuladas (no antes de la primera ni después de la última).</summary>
    public static IReadOnlyList<HuecoLibre> Huecos(IEnumerable<VentaPorFacturar> ventasDelPiso)
    {
        var huecos = new List<HuecoLibre>();
        DateTime? finAnterior = null;
        foreach (var v in ventasDelPiso.Where(v => !v.Anulada).OrderBy(Entrada).ThenBy(Salida))
        {
            if (finAnterior is DateTime fin && Entrada(v) > fin) huecos.Add(new HuecoLibre(v.IdActivo, fin, Entrada(v)));
            if (finAnterior is null || Salida(v) > finAnterior) finAnterior = Salida(v);
        }
        return huecos;
    }

    /// <summary>Noches de una estancia que caen en el mes (la noche de cada día de la entrada a la víspera de la salida).</summary>
    public static int NochesEnMes(VentaPorFacturar v, int anio, int mes)
    {
        var inicio = InicioMes(anio, mes);
        var fin = inicio.AddMonths(1);
        var desde = Entrada(v) > inicio ? Entrada(v) : inicio;
        var hasta = Salida(v) < fin ? Salida(v) : fin;
        return Math.Max(0, (hasta - desde).Days);
    }

    /// <summary>Ocupación de un piso en el mes con sus reservas no anuladas; las noches solapadas (reserva doble) cuentan una vez.</summary>
    public static OcupacionMes Ocupacion(int? idActivo, IEnumerable<VentaPorFacturar> ventasDelPiso, int anio, int mes)
    {
        var inicio = InicioMes(anio, mes);
        var diasMes = DateTime.DaysInMonth(anio, mes);
        var ocupadas = new HashSet<DateTime>();
        foreach (var v in ventasDelPiso.Where(v => !v.Anulada))
            for (var d = Entrada(v); d < Salida(v); d = d.AddDays(1))
                if (d >= inicio && d < inicio.AddDays(diasMes)) ocupadas.Add(d);
        return new OcupacionMes(idActivo, ocupadas.Count, diasMes);
    }

    /// <summary>Entradas y salidas de un día (reservas no anuladas).</summary>
    public static (int Entradas, int Salidas) Movimientos(IEnumerable<VentaPorFacturar> ventas, DateTime dia)
    {
        int e = 0, s = 0;
        foreach (var v in ventas)
        {
            if (v.Anulada) continue;
            if (Entrada(v) == dia.Date) e++;
            if (Salida(v) == dia.Date) s++;
        }
        return (e, s);
    }
}
