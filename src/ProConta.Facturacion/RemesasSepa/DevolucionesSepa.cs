using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace ProConta.Facturacion.RemesasSepa;

/// <summary>Motivo de devolución de un recibo SEPA (código ISO 20022 que da el banco), con lo que conviene hacer.</summary>
/// <param name="Reintentable">Se suele cobrar al volver a girarlo: viene marcado para la próxima remesa.</param>
/// <param name="CuentaNueva">El problema es la cuenta del cliente: no se vuelve a girar al mismo IBAN.</param>
public sealed record MotivoDevolucionSepa(string Codigo, string Texto, string Consejo, bool Reintentable, bool CuentaNueva = false)
{
    public string TextoCompleto => $"{Codigo} · {Texto}";
}

/// <summary>
/// Motivos de devolución y rechazo de los adeudos SEPA Core (anexo de códigos de la guía AEB, ISO 20022), con el consejo de la maqueta
/// aprobada (facturacion/remesas-sepa 2026-12-11).
/// </summary>
public static class MotivosDevolucionSepa
{
    public static IReadOnlyList<MotivoDevolucionSepa> Todos { get; } =
    [
        new("AM04", "Fondos insuficientes", "Se suele cobrar al reintentar: márcalo para la próxima remesa.", true),
        new("MS03", "Motivo no indicado por el banco", "Consulta con el cliente; se puede reintentar una vez.", true),
        new("MS02", "Rechazado por el cliente", "Habla con el cliente antes de reintentar; si no lo acepta, cóbralo por otra vía.", false),
        new("MD06", "Reembolso pedido por el cliente (8 semanas)", "El cliente pidió el reembolso a su banco: no lo reintentes sin hablar con él.", false),
        new("MD01", "Sin mandato o mandato no válido", "Revisa el mandato del cliente (fecha de firma y referencia) antes de volver a girarlo.", false),
        new("MD02", "Faltan datos del mandato o no son correctos", "Revisa la referencia y la fecha de firma del mandato del cliente antes de volver a girarlo.", false),
        new("AC04", "Cuenta cancelada", "No lo reintentes con el mismo IBAN: pide al cliente la cuenta nueva y cámbiala en su ficha.", false, true),
        new("AC01", "IBAN incorrecto", "Comprueba el IBAN con el cliente y corrígelo en su ficha antes de volver a girarlo.", false, true),
        new("AC06", "Cuenta bloqueada", "Pide al cliente otra cuenta o cóbralo por otra vía.", false, true),
        new("AG01", "Operación no permitida en esa cuenta", "La cuenta no admite adeudos (p. ej. cuenta de ahorro): pide al cliente otra cuenta.", false, true),
        new("MD07", "Cliente fallecido", "No lo vuelvas a girar: cóbralo por otra vía (herederos).", false),
        new("AM05", "Recibo duplicado", "Comprueba si el cliente ya lo pagó con otro recibo antes de reintentar.", false),
        new("AG02", "Código de operación no válido", "Error del fichero: revisa la remesa con el banco antes de reintentar.", true),
        new("FF01", "Formato del fichero no válido", "Error del fichero: revisa la remesa con el banco antes de reintentar.", true),
        new("BE05", "Acreedor no reconocido", "Revisa el identificador de acreedor de la empresa con el banco.", false),
        new("RC01", "Código del banco (BIC) incorrecto", "Comprueba el IBAN del cliente.", false, true),
        new("RR01", "Faltan datos del cliente (normativa)", "Completa los datos del cliente y consúltalo con el banco.", false),
        new("RR02", "Falta el nombre o la dirección del cliente", "Completa el nombre y la dirección del cliente.", false),
        new("RR03", "Falta el nombre o la dirección del acreedor", "Completa los datos de la empresa y consúltalo con el banco.", false),
        new("RR04", "Motivo legal o normativo", "Consulta con el banco.", false),
        new("SL01", "Servicio específico del banco del cliente", "El cliente tiene bloqueados los adeudos de la empresa en su banco: habla con él.", false),
        new("CNOR", "El banco del acreedor no está en el sistema", "Consulta con tu banco.", true),
        new("DNOR", "El banco del cliente no está en el sistema", "Pide al cliente otra cuenta o cóbralo por otra vía.", false, true),
        new("FOCR", "Cancelado a petición del acreedor", "Lo anulaste tú: cóbralo como corresponda.", false),
    ];

    private static readonly Dictionary<string, MotivoDevolucionSepa> PorCodigo = Todos.ToDictionary(m => m.Codigo, StringComparer.OrdinalIgnoreCase);

    /// <summary>El motivo del código; uno genérico si el banco da un código que no está en la lista; null sin código.</summary>
    public static MotivoDevolucionSepa? Buscar(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null
            : PorCodigo.TryGetValue(codigo.Trim(), out var m) ? m
            : new MotivoDevolucionSepa(codigo.Trim().ToUpperInvariant(), "Motivo sin descripción", "Consulta con el banco qué significa este código antes de reintentar.", false);
}

/// <summary>Qué se hace con un recibo devuelto (RecibosSEPA.Decision).</summary>
public static class DecisionesDevolucionSepa
{
    public const string Reintentar = "REINTENTAR";
    public const string OtraVia = "OTRAVIA";

    public static string Texto(string? decision) => decision switch
    {
        Reintentar => "Reintentar en la próxima remesa",
        OtraVia => "Cobrar por otra vía",
        _ => "Por decidir",
    };
}

/// <summary>Por dónde se supo la devolución (RecibosSEPA.OrigenDevolucion).</summary>
public static class OrigenesDevolucionSepa
{
    public const string Fichero = "FICHERO";
    public const string Manual = "MANUAL";
    public const string N43 = "N43";

    public static string Texto(string? origen) => origen switch
    {
        Fichero => "Fichero del banco",
        Manual => "A mano",
        N43 => "Línea N43",
        _ => "—",
    };
}

/// <summary>Una devolución leída del fichero del banco: identificador del recibo, importe, fecha y motivo.</summary>
public sealed record DevolucionLeida(string Identificador, decimal? Importe, DateTime? Fecha, string? Motivo);

/// <summary>Lo leído del fichero de devoluciones: qué es y sus devoluciones; o por qué no se ha podido leer.</summary>
public sealed record FicheroDevolucionesLeido(string Descripcion, IReadOnlyList<DevolucionLeida> Devoluciones, string? Error)
{
    public bool Leido => Error is null;
}

/// <summary>
/// Lector del fichero de devoluciones y rechazos de adeudos que da la banca electrónica: el informe de estado ISO 20022
/// (pain.002, cualquier versión; también admite camt.054 y pacs.004 con los mismos campos). Se busca cada operación con su
/// identificador de recibo (OrgnlEndToEndId, el EndToEndId que ProContaVF puso al generar la remesa), el motivo (StsRsnInf/Rsn/Cd o
/// RtrRsnInf/Rsn/Cd), el importe original y la fecha. No depende del espacio de nombres: lee los elementos por su nombre.
/// </summary>
public static class FicheroDevolucionesSepa
{
    public static FicheroDevolucionesLeido Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        XDocument doc;
        try
        {
            using var ms = new MemoryStream(contenido);
            doc = XDocument.Load(XmlReader.Create(ms, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }));
        }
        catch (XmlException ex)
        {
            return new FicheroDevolucionesLeido("", [], $"No es un fichero XML válido (línea {ex.LineNumber}). Comprueba que es el fichero de devoluciones (pain.002 o camt.054) que descarga el banco y vuelve a elegirlo.");
        }
        var raiz = doc.Root?.Elements().FirstOrDefault();
        var tipo = raiz?.Name.LocalName ?? "";
        var ns = doc.Root?.Name.NamespaceName ?? "";
        var version = ns.Contains("pain.002", StringComparison.OrdinalIgnoreCase) || ns.Contains("camt.", StringComparison.OrdinalIgnoreCase) || ns.Contains("pacs.", StringComparison.OrdinalIgnoreCase)
            ? ns[(ns.LastIndexOf(':') + 1)..] : tipo;
        var creado = Fecha(Primero(doc.Root, "GrpHdr")?.Elements().FirstOrDefault(e => e.Name.LocalName == "CreDtTm")?.Value);

        // Operaciones: TxInfAndSts (pain.002), TxInf (pacs.004), NtryDtls/TxDtls (camt.054).
        var operaciones = doc.Descendants().Where(e => e.Name.LocalName is "TxInfAndSts" or "TxInf" or "TxDtls").ToList();
        var r = new List<DevolucionLeida>();
        foreach (var op in operaciones)
        {
            var id = Texto(op, "OrgnlEndToEndId") ?? Texto(Primero(op, "Refs"), "EndToEndId");
            if (string.IsNullOrWhiteSpace(id)) continue;
            if (op.Name.LocalName == "TxDtls" && Primero(op, "RtrInf") is null) continue;   // camt.054: solo los apuntes de devolución
            var estado = Texto(op, "TxSts");
            if (estado is { Length: > 0 } && estado is not ("RJCT" or "RTRN")) continue;   // aceptadas o pendientes: no son devoluciones
            var motivo = Codigo(op, "StsRsnInf") ?? Codigo(op, "RtrRsnInf") ?? Codigo(op, "RtrInf")
                ?? Codigo(op.Parent?.Elements().FirstOrDefault(x => x.Name.LocalName == "StsRsnInf"), null);
            var importe = Importe(Primero(Primero(op, "OrgnlTxRef"), "Amt")) ?? Importe(Primero(op, "OrgnlIntrBkSttlmAmt")) ?? Importe(Primero(op, "Amt"))
                ?? Importe(Primero(op, "RtrdIntrBkSttlmAmt"));
            var fecha = Fecha(Texto(op, "AccptncDtTm")) ?? Fecha(Texto(op, "IntrBkSttlmDt")) ?? Fecha(Texto(Primero(op, "OrgnlTxRef"), "ReqdColltnDt")) ?? creado;
            r.Add(new DevolucionLeida(id.Trim(), importe, fecha, motivo));
        }
        var descripcion = $"{(tipo.Length > 0 ? tipo : "XML")} {version}".Trim();
        if (r.Count == 0)
        {
            var global = Texto(doc.Root, "GrpSts") ?? Texto(doc.Root, "PmtInfSts");
            return new FicheroDevolucionesLeido(descripcion, [], global is "RJCT"
                ? "El banco ha rechazado la remesa entera (no trae los recibos uno a uno): búscala en «Remesas», vuélvela a borrador y corrige lo que diga el banco."
                : "El fichero no trae ninguna devolución de recibos (operaciones rechazadas o devueltas con su identificador).");
        }
        return new FicheroDevolucionesLeido(descripcion, r, null);
    }

    private static XElement? Primero(XElement? e, string nombre) => e?.Descendants().FirstOrDefault(x => x.Name.LocalName == nombre);

    private static string? Texto(XElement? e, string nombre) => Primero(e, nombre)?.Value.Trim() is { Length: > 0 } t ? t : null;

    /// <summary>Código del motivo dentro de <paramref name="nombre"/> (Rsn/Cd); con <paramref name="nombre"/> null, dentro del propio elemento.</summary>
    private static string? Codigo(XElement? e, string? nombre)
    {
        var info = nombre is null ? e : Primero(e, nombre);
        var cd = Primero(Primero(info, "Rsn"), "Cd")?.Value.Trim();
        return cd is { Length: > 0 } ? cd.ToUpperInvariant() : null;
    }

    private static decimal? Importe(XElement? e)
    {
        if (e is null) return null;
        var valor = e.HasElements ? e.Elements().FirstOrDefault(x => x.Name.LocalName is "InstdAmt" or "Amt")?.Value : e.Value;
        return decimal.TryParse(valor?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static DateTime? Fecha(string? texto) =>
        texto is { Length: >= 10 } && DateTime.TryParseExact(texto[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f.Date : null;
}
