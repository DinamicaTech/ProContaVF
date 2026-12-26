using System.Globalization;
using ProConta.Nucleo.Identificacion;
using ProConta.Nucleo.Resultados;
using ProConta.Terceros.Roles;

namespace ProConta.Facturacion.RemesasSepa;

/// <summary>Estados de una remesa (RemesasSEPA.Estado) y de un recibo (RecibosSEPA.Estado).</summary>
public static class EstadosRemesaSepa
{
    public const string Borrador = "BORRADOR";
    public const string Generada = "GENERADA";
    public const string Enviada = "ENVIADA";
    public const string Cargada = "CARGADA";

    public const string ReciboPendiente = "PENDIENTE";
    public const string ReciboCobrado = "COBRADO";
    public const string ReciboDevuelto = "DEVUELTO";

    /// <summary>Texto para el operador del estado de la remesa.</summary>
    public static string Texto(string estado) => estado switch
    {
        Borrador => "Borrador",
        Generada => "Generada, sin enviar",
        Enviada => "Enviada al banco",
        Cargada => "Cargada (casada con N43)",
        _ => estado,
    };

    /// <summary>Texto para el operador del estado del recibo.</summary>
    public static string TextoRecibo(string estado) => estado switch
    {
        ReciboPendiente => "Pendiente del cargo",
        ReciboCobrado => "Cobrado",
        ReciboDevuelto => "Devuelto",
        _ => estado,
    };
}

/// <summary>
/// Factura de venta SEPA pendiente de cobro que puede ir en una remesa, tal como la lee el servicio.
/// </summary>
/// <param name="DiaDePago">Día del mes en que se carga (Facturas.DiaDePago); null si no lo tiene.</param>
/// <param name="IbanCliente">IBAN actual del cliente (ficha), sin espacios.</param>
/// <param name="Intento">Intento de cobro que sería este recibo: 1 si la factura nunca se cobró, el siguiente si se devolvió.</param>
/// <param name="EnOtraRemesa">Número de la remesa generada o enviada en que ya está con un recibo pendiente; null si no está en ninguna.</param>
/// <param name="IdTercero">Tercero del cliente, para abrir su ficha.</param>
/// <param name="MarcaCobrada">Si está marcada a mano como ya cobrada, cuándo y quién («el 12/12/2026 por Ronald»); null si no.</param>
/// <param name="Devolucion">Si su último recibo de una remesa se devolvió: motivo, IBAN al que se giró y decisión; null si no.</param>
/// <param name="Titular">Nombre del titular de la cuenta del cliente (Clientes.IdTerceroTitularIban); null si el titular es el propio cliente.</param>
public sealed record FacturaSepa(int IdFactura, string Numero, DateTime Fecha, decimal Importe, int? DiaDePago, int IdCliente, string Cliente, string? Subcuenta,
    string? IbanCliente, int Intento, string? EnOtraRemesa = null, int IdTercero = 0, string? MarcaCobrada = null, DevolucionAnterior? Devolucion = null, string? Titular = null)
{
    public bool Reintento => Intento > 1;
}

/// <summary>Último recibo devuelto de una factura: con qué motivo, a qué IBAN se giró y qué se ha decidido hacer.</summary>
public sealed record DevolucionAnterior(string? Motivo, string Iban, string? Decision)
{
    public MotivoDevolucionSepa? DatosMotivo => MotivosDevolucionSepa.Buscar(Motivo);
    /// <summary>Viene marcada para la próxima remesa: decidido reintentar o, sin decidir, el motivo se suele cobrar al reintentar (o no hay motivo).</summary>
    public bool Proponer => Decision == DecisionesDevolucionSepa.Reintentar || (Decision is null && (DatosMotivo?.Reintentable ?? true));
}

/// <summary>Factura propuesta en «Nueva remesa»: su día de cargo, su mandato y, si no se puede girar, por qué y cómo se arregla.</summary>
/// <param name="Bloqueo">Por qué no se puede girar; null si se puede.</param>
/// <param name="Arreglo">Qué hacer para poder girarla (acompaña a <paramref name="Bloqueo"/>).</param>
/// <param name="Aviso">Algo que el operador debe saber aunque se pueda girar (IBAN cambiado, fecha de firma estimada).</param>
/// <param name="Marcada">Si viene marcada para la remesa.</param>
public sealed record CandidataSepa(FacturaSepa Factura, DateTime Vencimiento, MandatoSepaGuardado? Mandato, string? Bloqueo, string? Arreglo, string? Aviso, bool Marcada)
{
    public bool Girable => Bloqueo is null;
    /// <summary>El IBAN del cliente ha cambiado desde el mandato: el recibo irá con la marca de modificación.</summary>
    public bool IbanCambiado => Mandato is not null && Factura.IbanCliente is { Length: > 0 } i && !string.Equals(i, Mandato.Iban, StringComparison.OrdinalIgnoreCase);
    /// <summary>IBAN con que se carga el recibo: el actual del cliente.</summary>
    public string Iban => Factura.IbanCliente is { Length: > 0 } i ? i : Mandato?.Iban ?? "";
}

/// <summary>Cómo está la fecha de cargo elegida: si no vale, por qué; si vale con prisa, el aviso.</summary>
public sealed record PlazoCargo(Error? Error, string Texto)
{
    public bool Valida => Error is null;
}

/// <summary>
/// Reglas de las remesas SEPA (facturacion/remesas-sepa), sin BD: día de cargo de cada factura, qué facturas se pueden girar y por
/// qué no, plazo de la fecha de cargo con el calendario TARGET, número de la remesa e identificadores del fichero.
/// </summary>
public static class ReglasRemesasSepa
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>
    /// Deudor del recibo (RecibosSEPA.NombreDeudor, Dbtr/Nm del fichero): el titular de la cuenta del cliente si su ficha lo indica
    /// (terceros/roles 2026-12-26); si no, el cliente tal como sale en la factura. Hasta 70 caracteres, como el fichero.
    /// </summary>
    public static string NombreDeudor(FacturaSepa f)
    {
        var nombre = (f.Titular ?? "").Trim() is { Length: > 0 } t ? t : f.Cliente.Trim();
        return nombre.Length > 70 ? nombre[..70] : nombre;
    }

    /// <summary>Longitud máxima de los identificadores del fichero (MsgId, PmtInfId, EndToEndId).</summary>
    public const int LongitudIdentificador = 35;

    /// <summary>
    /// Día de cargo de la factura: el primer día con su día de pago desde la fecha de la factura (el último día del mes si ese mes es
    /// más corto); la propia fecha si no tiene día de pago.
    /// </summary>
    public static DateTime Vencimiento(DateTime fechaFactura, int? diaDePago)
    {
        var f = fechaFactura.Date;
        if (diaDePago is not int d || d < 1 || d > 31) return f;
        DateTime EnMes(DateTime mes) => new(mes.Year, mes.Month, Math.Min(d, DateTime.DaysInMonth(mes.Year, mes.Month)));
        var v = EnMes(f);
        return v >= f ? v : EnMes(f.AddMonths(1));
    }

    /// <summary>Día hábil del sistema de pagos europeo (TARGET): ni fin de semana, ni 1 de enero, Viernes Santo, Lunes de Pascua, 1 de mayo, 25 y 26 de diciembre.</summary>
    public static bool EsDiaHabil(DateTime fecha)
    {
        var d = fecha.Date;
        if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        if ((d.Month, d.Day) is (1, 1) or (5, 1) or (12, 25) or (12, 26)) return false;
        var pascua = DomingoDePascua(d.Year);
        return d != pascua.AddDays(-2) && d != pascua.AddDays(1);
    }

    /// <summary>Domingo de Pascua (algoritmo gregoriano anónimo).</summary>
    public static DateTime DomingoDePascua(int anio)
    {
        int a = anio % 19, b = anio / 100, c = anio % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3, h = ((19 * a) + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + (2 * e) + (2 * i) - h - k) % 7, m = (a + (11 * h) + (22 * l)) / 451;
        var mes = (h + l - (7 * m) + 114) / 31;
        var dia = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateTime(anio, mes, dia);
    }

    /// <summary>Días hábiles TARGET después de <paramref name="hoy"/> hasta <paramref name="fecha"/> incluida.</summary>
    public static int DiasHabilesHasta(DateTime hoy, DateTime fecha)
    {
        var n = 0;
        for (var d = hoy.Date.AddDays(1); d <= fecha.Date; d = d.AddDays(1))
            if (EsDiaHabil(d)) n++;
        return n;
    }

    /// <summary>Siguiente día hábil TARGET posterior a <paramref name="fecha"/>.</summary>
    public static DateTime SiguienteHabil(DateTime fecha)
    {
        var d = fecha.Date.AddDays(1);
        while (!EsDiaHabil(d)) d = d.AddDays(1);
        return d;
    }

    /// <summary>Fecha de cargo que se propone: el segundo día hábil después de hoy, para que dé tiempo a subirla al banco.</summary>
    public static DateTime FechaCargoPropuesta(DateTime hoy) => SiguienteHabil(SiguienteHabil(hoy));

    /// <summary>
    /// Comprueba la fecha de cargo: tiene que ser día hábil TARGET y el banco tiene que tener la remesa al menos un día hábil antes
    /// (con su hora de corte); con solo un día hábil de margen, avisa de que hay que subirla hoy.
    /// </summary>
    public static PlazoCargo ComprobarFechaCargo(DateTime fechaCargo, DateTime hoy)
    {
        var f = fechaCargo.Date;
        if (!EsDiaHabil(f))
        {
            var siguiente = SiguienteHabil(f);
            var porque = f.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "cae en fin de semana" : "es festivo en el sistema de pagos europeo";
            return new PlazoCargo(new Error("Remesa.DiaNoHabil", $"El {f:dd/MM/yyyy} {porque}: el banco solo carga en días hábiles.", null, null,
                $"Elige otra fecha; el siguiente día hábil es el {siguiente.ToString("dddd d/MM/yyyy", Es)}."), "");
        }
        var n = DiasHabilesHasta(hoy, f);
        if (n < 1)
        {
            var primera = SiguienteHabil(hoy);
            return new PlazoCargo(new Error("Remesa.SinPlazo", "El banco tiene que recibir la remesa al menos un día hábil antes del cargo.", null, null,
                $"La primera fecha posible es el {primera.ToString("dddd d/MM/yyyy", Es)}; súbela hoy antes de la hora de corte de tu banco."), "");
        }
        return new PlazoCargo(null, n == 1
            ? "Solo hay un día hábil hasta el cargo: súbela hoy al banco antes de su hora de corte."
            : $"{n} días hábiles hasta el cargo: hay margen para subirla al banco.");
    }

    /// <summary>
    /// Facturas que se proponen para la remesa: las pendientes con día de cargo hasta <paramref name="hasta"/> (las devueltas, siempre),
    /// con el mandato activo de su cliente, por qué no se puede girar una y qué avisar. Vienen marcadas las que se pueden girar.
    /// Las que ya están en otra remesa generada o enviada sin cargar no salen.
    /// </summary>
    public static IReadOnlyList<CandidataSepa> Proponer(IEnumerable<FacturaSepa> facturas, IReadOnlyDictionary<int, MandatoSepaGuardado> mandatos, DateTime fechaCargo, DateTime? hasta)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        ArgumentNullException.ThrowIfNull(mandatos);
        var r = new List<CandidataSepa>();
        foreach (var f in facturas.Where(f => f.EnOtraRemesa is null).GroupBy(f => f.IdFactura).Select(g => g.First()))
        {
            var venc = Vencimiento(f.Fecha, f.DiaDePago);
            if (!f.Reintento && f.MarcaCobrada is null && hasta is { } h && venc > h.Date) continue;
            mandatos.TryGetValue(f.IdCliente, out var m);
            var (bloqueo, arreglo, aviso) = Evaluar(f, m, fechaCargo);
            r.Add(new CandidataSepa(f, venc, m, bloqueo, arreglo, aviso, bloqueo is null && Proponer(f, m)));
        }
        return r.OrderBy(c => c.Factura.Reintento).ThenBy(c => c.Vencimiento).ThenBy(c => c.Factura.Numero, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Si una factura devuelta viene marcada: decidido reintentar, o sin decidir con un motivo que se suele cobrar al reintentar, o
    /// devuelta por la cuenta y el cliente ya tiene otro IBAN. Las no devueltas, siempre.
    /// </summary>
    private static bool Proponer(FacturaSepa f, MandatoSepaGuardado? m)
    {
        if (f.Devolucion is not { } d || d.Proponer) return true;
        var iban = f.IbanCliente is { Length: > 0 } i ? i : m?.Iban;
        return d.Decision is null && d.DatosMotivo is { CuentaNueva: true } && !string.Equals(Ibanes.Normalizar(d.Iban), Ibanes.Normalizar(iban), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Por qué no se puede girar la factura (y cómo se arregla) o qué avisar.</summary>
    public static (string? Bloqueo, string? Arreglo, string? Aviso) Evaluar(FacturaSepa f, MandatoSepaGuardado? m, DateTime fechaCargo)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (f.MarcaCobrada is { } marca)
            return ($"Marcada como cobrada {marca}.", "Si aún hay que cobrarla, quítale la marca (clic derecho › «Quitar la marca de cobrada»).", null);
        if (m is null)
            return f.IbanCliente is { Length: > 0 }
                ? ("El cliente no tiene mandato SEPA guardado en esta empresa.", "Créalo en su ficha (Roles › Cliente › Mandato SEPA…) o con «Cargar mandatos…».", null)
                : ("El cliente no tiene IBAN ni mandato SEPA.", "Escribe su IBAN en la ficha (Roles › Cliente) y crea su mandato.", null);
        if (m.FechaFirma is null)
            return ($"El mandato {m.Referencia} no tiene fecha de firma.", "Escríbela en el mandato del cliente (Roles › Cliente › Mandato SEPA…).", null);
        if (ReglasMandatosSepa.Caducado(m, fechaCargo))
            return ($"Mandato caducado: sin cargos desde el {(m.FechaUltimoCargo ?? m.FechaFirma):dd/MM/yyyy} (más de {ReglasMandatosSepa.MesesCaducidad} meses).",
                "Dale a firmar un mandato nuevo (botón «Mandato SEPA…» de su ficha) y guarda la fecha de firma.", null);
        var iban = f.IbanCliente is { Length: > 0 } i ? i : m.Iban;
        if (!Ibanes.EsValido(iban))
            return ("El IBAN del cliente no es válido.", "Corrígelo en su ficha (Roles › Cliente).", null);
        if (m.Tipo == ValoresMandatoSepa.Unico && m.FechaUltimoCargo is not null)
            return ($"El mandato {m.Referencia} es de pago único y ya se usó.", "Dale a firmar un mandato periódico.", null);
        if (f.Devolucion is { DatosMotivo: { } motivo } dev)
        {
            if (motivo.Codigo == "MD07")
                return ($"Devuelto con {motivo.Codigo} «{motivo.Texto}».", "No se vuelve a girar: en «Recibos devueltos», márcalo «Cobrar por otra vía».", null);
            if (motivo.CuentaNueva && string.Equals(Ibanes.Normalizar(dev.Iban), Ibanes.Normalizar(iban), StringComparison.OrdinalIgnoreCase))
                return ($"Devuelto con {motivo.Codigo} «{motivo.Texto}»: falta la cuenta nueva del cliente.",
                    "Escribe el IBAN nuevo en su ficha (Roles › Cliente) o, si no lo va a tener, márcalo «Cobrar por otra vía» en «Recibos devueltos».", null);
        }
        string? aviso = null;
        if (!string.Equals(iban, m.Iban, StringComparison.OrdinalIgnoreCase))
            aviso = "IBAN cambiado desde el mandato: irá con la marca de modificación.";
        else if (m.OrigenFechaFirma is ValoresMandatoSepa.Contrato or ValoresMandatoSepa.Factura)
            aviso = $"Fecha de firma estimada ({ValoresMandatoSepa.TextoOrigen(m.OrigenFechaFirma)}).";
        if (f.Reintento)
            aviso = $"Reintento: intento {f.Intento}." +
                (f.Devolucion?.DatosMotivo is { } mot ? $" Devuelto con {mot.Codigo} «{mot.Texto}»." + (f.Devolucion.Proponer ? "" : $" {mot.Consejo}") : "") +
                (aviso is null ? "" : " " + aviso);
        return (null, null, aviso);
    }

    /// <summary>Número de la remesa: REM-año-nnn, el siguiente de la empresa en el año de creación.</summary>
    public static string Numero(int anio, int secuencia) => string.Create(CultureInfo.InvariantCulture, $"REM-{anio}-{secuencia:000}");

    /// <summary>Secuencia del número de remesa (REM-2026-014 → 14) si es del año; null si no.</summary>
    public static int? Secuencia(string numero, int anio)
    {
        var prefijo = string.Create(CultureInfo.InvariantCulture, $"REM-{anio}-");
        return numero.StartsWith(prefijo, StringComparison.Ordinal) && int.TryParse(numero[prefijo.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    /// <summary>Identificador del recibo en el fichero (EndToEndId): empresa, remesa y orden, único en toda la BD y de 35 caracteres como mucho.</summary>
    public static string IdentificadorRecibo(string idSociedad, string numeroRemesa, int orden)
    {
        var id = string.Create(CultureInfo.InvariantCulture, $"{idSociedad.Trim()}-{numeroRemesa}-{orden:0000}");
        return id.Length <= LongitudIdentificador ? id : id[..LongitudIdentificador];
    }

    /// <summary>Total de los importes y texto del resumen («9 recibos · 3.599,30 €»).</summary>
    public static string Resumen(IReadOnlyCollection<decimal> importes)
    {
        ArgumentNullException.ThrowIfNull(importes);
        return $"{importes.Count} recibo{(importes.Count == 1 ? "" : "s")} · {importes.Sum().ToString("N2", Es)} €";
    }
}
