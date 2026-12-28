namespace ProConta.Facturacion.Ventas;

/// <summary>Estado de una venta por facturar (facturacion/reservas 2026-11-14 11:45). Se deduce de sus datos, no se guarda.</summary>
public enum EstadoVenta
{
    Pendiente,
    EnBorrador,
    Facturada,
    Anulada
}

/// <summary>De dónde viene una venta.</summary>
public static class FuenteVenta
{
    public const string Manual = "MANUAL";
    public const string Avaibook = "AVAIBOOK";
    public const string Erp = "ERP";
}

/// <summary>
/// Venta registrada antes de facturarla (facturacion/reservas): una reserva de un piso turístico, un servicio… Se factura
/// después con «Facturar ventas…»: el concepto, el IVA y el cliente salen de la regla de venta de su origen y activo, salvo los
/// que la venta lleve propios.
/// </summary>
public sealed class VentaPorFacturar
{
    public int IdVentaPorFacturar { get; internal set; }
    public string IdSociedad { get; set; } = "";
    public int IdOrigenVenta { get; set; }
    public int? IdCliente { get; set; }
    public int? IdActivo { get; set; }
    public int? IdConcepto { get; set; }
    public DateTime FechaReferencia { get; set; }
    public DateTime? FechaFin { get; set; }
    public decimal Cantidad { get; set; } = 1m;
    public decimal Importe { get; set; }
    public decimal? Comision { get; set; }
    public decimal? TipoIva { get; set; }
    public string? CausaExencion { get; set; }
    public string? Descripcion { get; set; }
    public string? Referencia { get; set; }
    public string? Titular { get; set; }

    /// <summary>Email del huésped que da Avaibook (dato personal): sirve para reconocer al huésped que repite al darlo de alta como cliente.</summary>
    public string? EmailTitular { get; set; }

    /// <summary>Teléfono del huésped que da Avaibook (dato personal), que pasa a su ficha de cliente.</summary>
    public string? TelefonoTitular { get; set; }

    /// <summary>
    /// Móvil de WhatsApp del huésped («+34…»; integraciones/whatsapp E5): la importación de Avaibook lo rellena desde su teléfono si está vacío,
    /// y el operador lo puede cambiar o quitar; con él, el enlace de la tasa y el código de acceso salen también por WhatsApp.
    /// </summary>
    public string? MovilWhatsApp { get; set; }

    /// <summary>El móvil de WhatsApp lo ha puesto o quitado el operador: la importación de Avaibook ya no lo toca.</summary>
    public bool MovilWhatsAppManual { get; set; }

    /// <summary>
    /// Personas de la reserva que pagan el impuesto turístico antes de restar los menores (adultos más niños, sin bebés); null: sin dato, la
    /// reserva no entra en el cálculo (facturacion/reservas/impuesto-turistico).
    /// </summary>
    public int? Personas { get; set; }

    /// <summary>Último número de huéspedes que dio el API de Avaibook: si cambia y las personas se corrigieron a mano, incidencia.</summary>
    public int? PersonasAvaibook { get; set; }

    /// <summary>De dónde salen las personas (<see cref="OrigenOcupacion"/>): Avaibook, el Excel de reservas o a mano.</summary>
    public string? OrigenPersonas { get; set; }

    /// <summary>Menores de la edad exenta; null: sin revisar (cuenta como ninguno).</summary>
    public int? Menores { get; set; }

    /// <summary>De dónde salen los menores (<see cref="OrigenOcupacion"/>): a mano, por edad, por registro o por «Niños».</summary>
    public string? OrigenMenores { get; set; }

    /// <summary>Bebés (menos de 2 años) que confirmó el huésped en la web (confirmar-personas): no cuentan en <see cref="Personas"/>; null, sin dato.</summary>
    public int? Bebes { get; set; }

    /// <summary>Mascotas que confirmó el huésped en la web (confirmar-personas); null, sin dato.</summary>
    public int? Mascotas { get; set; }

    /// <summary>El huésped pidió cuna para el bebé (confirmar-personas).</summary>
    public bool Cuna { get; set; }

    /// <summary>Cuándo confirmó el huésped las personas en la web (confirmar-personas); null, no las ha confirmado.</summary>
    public DateTime? PersonasConfirmadas { get; set; }

    /// <summary>Cuándo se le envió el enlace para confirmar las personas (confirmar-personas); null, nunca.</summary>
    public DateTime? EnlacePersonasEnviado { get; set; }

    /// <summary>Estancia entera exenta del impuesto turístico.</summary>
    public bool EstanciaExenta { get; set; }

    public string? MotivoExencion { get; set; }

    /// <summary>Código de la reserva en la web de Avaibook (columna Id de sus informes), si se ha cruzado con un Excel.</summary>
    public string? IdAvaibook { get; set; }

    /// <summary>Id de la reserva en el API de Avaibook (el que pide su API de mensajes); lo pone la importación de Avaibook.</summary>
    public string? IdApiAvaibook { get; set; }

    /// <summary>Cuándo se envió al huésped el enlace de cobro de la tasa por el API de mensajes de Avaibook (enlace-para-el-huesped); null, nunca.</summary>
    public DateTime? EnlaceTasaEnviado { get; set; }

    /// <summary>Lo que pagó el huésped en la web de huéspedes por la tasa turística, IVA incluido; null, no ha pagado en la web. No se factura ni se contabiliza.</summary>
    public decimal? TasaCobrada { get; set; }

    /// <summary>Fecha y hora del cobro de la tasa en la web (la del movimiento de PayPal).</summary>
    public DateTime? TasaFechaCobro { get; set; }

    /// <summary>Id de la transacción de PayPal del cobro de la tasa en la web.</summary>
    public string? TasaTransaccion { get; set; }

    /// <summary>
    /// La tasa se cobró en metálico, marcada a mano en el planning (planilla-de-reservas/planning): <see cref="TasaCobrada"/> y <see cref="TasaFechaCobro"/>
    /// son las de ese cobro y no hay transacción de PayPal. No se factura ni se contabiliza.
    /// </summary>
    public bool TasaEnMetalico { get; set; }

    /// <summary>Código de la cerradura del piso para esta estancia (solo cifras); lo escribe el operador en el planning. Ninguna importación lo pisa.</summary>
    public string? CodigoAcceso { get; set; }

    /// <summary>Cuándo se le envió al huésped el código de acceso; null, nunca. Si el código cambia, vuelve a null.</summary>
    public DateTime? CodigoAccesoEnviado { get; set; }

    /// <summary>Id de la autorización de Nuki con el código de esta estancia (integraciones/nuki); null, el código se apuntó a mano o ya se borró en Nuki.</summary>
    public string? IdAutorizacionNuki { get; set; }

    /// <summary>Hora a la que el huésped dice que llega, «HH:mm»; null si no la ha dicho. Ninguna importación la pisa.</summary>
    public string? HoraLlegada { get; set; }

    /// <summary>La tasa está cobrada: en la web o en metálico.</summary>
    public bool TasaPagada => TasaCobrada is decimal c && c > 0m;

    /// <summary>La tasa se pagó en la web de huéspedes (no en metálico).</summary>
    public bool TasaPagadaEnWeb => TasaPagada && !TasaEnMetalico;
    public bool Anulada { get; set; }
    public string? MotivoAnulacion { get; set; }
    public bool FacturadaFuera { get; set; }
    public int? IdFactura { get; internal set; }
    public string Fuente { get; set; } = FuenteVenta.Manual;
    public string? IdExterno { get; set; }
    public string? Huella { get; set; }
    public string? Incidencia { get; set; }
    public string? Notas { get; set; }
    public DateTime FechaAlta { get; internal set; }
    public string? OperadorAlta { get; internal set; }
    public DateTime? FechaModificacion { get; internal set; }
    public int Version { get; internal set; }

    /// <summary>Estado de la factura enlazada (null si no tiene); lo rellena el repositorio.</summary>
    public Facturas.EstadoFactura? EstadoFacturaEnlazada { get; internal set; }

    /// <summary>Número (o rótulo del borrador) de la factura enlazada; lo rellena el repositorio.</summary>
    public string? RotuloFactura { get; internal set; }

    public bool EsNueva => IdVentaPorFacturar == 0;

    public EstadoVenta Estado =>
        Anulada ? EstadoVenta.Anulada
        : FacturadaFuera ? EstadoVenta.Facturada
        : IdFactura is null ? EstadoVenta.Pendiente
        : EstadoFacturaEnlazada == Facturas.EstadoFactura.Borrador ? EstadoVenta.EnBorrador
        : EstadoVenta.Facturada;

    /// <summary>Solo una venta pendiente se puede editar, anular o facturar.</summary>
    public bool EsEditable => Estado == EstadoVenta.Pendiente;

    public string Rotulo => EsNueva ? "Venta nueva" : $"Venta {IdVentaPorFacturar}";

    public static string RotuloDe(int id) => $"Venta {id}";

    public VentaPorFacturar Clonar() => (VentaPorFacturar)MemberwiseClone();

    /// <summary>
    /// Copia lo que cambia el planning (código y su envío, hora de llegada, notas, cobro de la tasa y personas) y la versión desde la venta recién guardada,
    /// para que la pantalla siga con la misma fila sin volver a leer todas las ventas (planilla-de-reservas/planning).
    /// </summary>
    public void CopiarPlanningDe(VentaPorFacturar guardada)
    {
        ArgumentNullException.ThrowIfNull(guardada);
        if (guardada.IdVentaPorFacturar != IdVentaPorFacturar) throw new ArgumentException("No es la misma venta.", nameof(guardada));
        CodigoAcceso = guardada.CodigoAcceso;
        CodigoAccesoEnviado = guardada.CodigoAccesoEnviado;
        IdAutorizacionNuki = guardada.IdAutorizacionNuki;
        HoraLlegada = guardada.HoraLlegada;
        Notas = guardada.Notas;
        TasaCobrada = guardada.TasaCobrada;
        TasaFechaCobro = guardada.TasaFechaCobro;
        TasaTransaccion = guardada.TasaTransaccion;
        TasaEnMetalico = guardada.TasaEnMetalico;
        Version = guardada.Version;
    }

    public static string TextoEstado(EstadoVenta e) => e switch
    {
        EstadoVenta.Pendiente => "Pendiente",
        EstadoVenta.EnBorrador => "En borrador",
        EstadoVenta.Facturada => "Facturada",
        _ => "Anulada"
    };
}

/// <summary>
/// De dónde salen las personas y los menores de una venta (facturacion/reservas/impuesto-turistico 2026-12-14 09:45). Orden de fiabilidad de los
/// menores: a mano, por edad (todos los viajeros registrados), por registro (viajeros registrados o «Niños», el mayor) y por «Niños».
/// </summary>
public static class OrigenOcupacion
{
    public const string Avaibook = "AVAIBOOK";
    public const string Excel = "EXCEL";
    public const string Mano = "MANO";

    /// <summary>Lo que declaró el huésped al pagar la tasa en la web de huéspedes (enlace-para-el-huesped).</summary>
    public const string Web = "WEB";
    public const string Edad = "EDAD";
    public const string Registro = "REGISTRO";
    public const string Ninos = "NINOS";

    /// <summary>Rango de fiabilidad de un origen de menores: cuanto mayor, más fiable (sin origen, 0).</summary>
    public static int RangoMenores(string? origen) => origen switch
    {
        Mano => 5,
        Web => 4,
        Edad => 3,
        Registro => 2,
        Ninos => 1,
        _ => 0
    };

    public static string Texto(string? origen) => origen switch
    {
        Avaibook => "del API de Avaibook",
        Excel => "de «Exportar reservas»",
        Mano => "apuntado a mano",
        Web => "declarado por el huésped en la web",
        Edad => "por la edad de los viajeros",
        Registro => "por los viajeros registrados",
        Ninos => "por los «Niños» de la reserva",
        _ => ""
    };
}

/// <summary>Origen de ventas de una sociedad y con qué textos se reconoce al importar.</summary>
public sealed record OrigenVenta(int IdOrigenVenta, string IdSociedad, string Codigo, string Nombre, string? TextosImportacion, bool EsDirecta, bool Activo)
{
    /// <summary>Textos de importación, sin espacios sobrantes.</summary>
    public IReadOnlyList<string> Textos =>
        (TextosImportacion ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>¿Reconoce este origen el texto con que llega una venta importada (sin distinguir mayúsculas)?</summary>
    public bool Reconoce(string? texto) =>
        !string.IsNullOrWhiteSpace(texto) &&
        (Textos.Any(t => string.Equals(t, texto.Trim(), StringComparison.OrdinalIgnoreCase)) || string.Equals(Codigo, texto.Trim(), StringComparison.OrdinalIgnoreCase)
         || string.Equals(Nombre, texto.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>Alojamiento de Avaibook y el activo relacionado de sus reservas.</summary>
public sealed record AlojamientoAvaibook(int IdAlojamientoAvaibook, string IdSociedad, string IdExterno, string? Nombre, int? IdActivo, bool Activo);

/// <summary>
/// Regla de venta (facturacion/reservas 2026-11-14 14:20): concepto, IVA y cliente que se aplican al facturar las ventas de
/// un origen y un activo relacionado. Sin activo, vale para todos los activos del origen que no tengan regla propia.
/// </summary>
public sealed record ReglaVenta(int IdReglaVenta, string IdSociedad, int IdOrigenVenta, int? IdActivo, int? IdConcepto, string? CausaExencion, decimal? TipoIva, int? IdCliente, bool Activa,
    string Agrupar = AgrupacionVentas.Mensual, bool SepararPorActivo = true, string AlFacturar = ReglaVenta.Borrador,
    bool FacturaAlHuesped = false, int? IdAcreedor = null)
{
    public const string Borrador = "BORRADOR";
    public const string Validar = "VALIDAR";

    /// <summary>«Facturar todo» valida y contabiliza las facturas de esta regla en vez de dejarlas en borrador.</summary>
    public bool ValidaAlFacturar => string.Equals(AlFacturar, Validar, StringComparison.OrdinalIgnoreCase);

    /// <summary>La regla que corresponde a un origen y un activo: la del activo o, si no hay, la general del origen.</summary>
    public static ReglaVenta? Para(IEnumerable<ReglaVenta> reglas, int idOrigen, int? idActivo)
    {
        ReglaVenta? general = null;
        foreach (var r in reglas)
        {
            if (!r.Activa || r.IdOrigenVenta != idOrigen) continue;
            if (r.IdActivo is int a && a == idActivo) return r;
            if (r.IdActivo is null) general ??= r;
        }
        return general;
    }
}

/// <summary>Periodo de una factura de ventas: sus fechas y cómo se nombra en la descripción.</summary>
public sealed record PeriodoVentas(DateTime Desde, DateTime Hasta, string Texto);

/// <summary>
/// Cada cuánto se agrupan las ventas de una regla en una factura (facturacion/reservas 2026-11-14 17:15), por la fecha de
/// referencia de la venta: semanas de lunes a domingo, quincenas del 1 al 15 y del 16 al fin de mes, meses, trimestres y
/// años naturales. Sin agrupar, cada venta va en su factura con el periodo de la propia venta.
/// </summary>
public static class AgrupacionVentas
{
    public const string No = "NO";
    public const string Semanal = "SEMANAL";
    public const string Quincenal = "QUINCENAL";
    public const string Mensual = "MENSUAL";
    public const string Trimestral = "TRIMESTRAL";
    public const string Anual = "ANUAL";

    public static readonly IReadOnlyList<(string Codigo, string Texto)> Todas =
        [(No, "No agrupar (una factura por venta)"), (Semanal, "Semanales"), (Quincenal, "Quincenales"), (Mensual, "Mensuales"), (Trimestral, "Trimestrales"), (Anual, "Anuales")];

    private static readonly System.Globalization.CultureInfo Es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");

    public static string Normalizar(string? codigo) =>
        Todas.FirstOrDefault(t => string.Equals(t.Codigo, codigo?.Trim(), StringComparison.OrdinalIgnoreCase)).Codigo ?? Mensual;

    /// <summary>Periodo al que pertenece una venta según la agrupación.</summary>
    public static PeriodoVentas Periodo(string? agrupar, DateTime fecha, DateTime? fechaFin = null)
    {
        var d = fecha.Date;
        switch (Normalizar(agrupar))
        {
            case No:
                var fin = fechaFin is DateTime f && f.Date > d ? f.Date : d;
                return new(d, fin, fin > d ? $"{d:dd/MM/yyyy} – {fin:dd/MM/yyyy}" : d.ToString("dd/MM/yyyy", Es));
            case Semanal:
                var lunes = d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
                return new(lunes, lunes.AddDays(6), $"semana del {lunes:dd/MM/yyyy} al {lunes.AddDays(6):dd/MM/yyyy}");
            case Quincenal:
                var mes = new DateTime(d.Year, d.Month, 1);
                return d.Day <= 15
                    ? new(mes, mes.AddDays(14), $"1.ª quincena de {mes.ToString("MMMM yyyy", Es)}")
                    : new(mes.AddDays(15), mes.AddMonths(1).AddDays(-1), $"2.ª quincena de {mes.ToString("MMMM yyyy", Es)}");
            case Trimestral:
                var t = (d.Month - 1) / 3;
                var inicio = new DateTime(d.Year, t * 3 + 1, 1);
                return new(inicio, inicio.AddMonths(3).AddDays(-1), $"{t + 1}.º trimestre de {d.Year}");
            case Anual:
                return new(new DateTime(d.Year, 1, 1), new DateTime(d.Year, 12, 31), $"año {d.Year}");
            default:
                var m = new DateTime(d.Year, d.Month, 1);
                return new(m, m.AddMonths(1).AddDays(-1), m.ToString("MMMM yyyy", Es));
        }
    }
}
