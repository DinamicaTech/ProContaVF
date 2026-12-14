using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ProConta.Contabilidad.Certificados;

/// <summary>
/// Los seis documentos anuales para terceros (contabilidad/modelos-tributarios/certificados), con el número que se guarda en
/// CertificadosTerceros.Tipo (esquema 120).
/// </summary>
public enum TipoCertificado : byte
{
    /// <summary>Retenciones del trabajo: claves A a E del 190 (empleados y administradores).</summary>
    Trabajo = 1,
    /// <summary>Retenciones de profesionales: claves F, G y H del 190.</summary>
    Profesionales = 2,
    /// <summary>Retenciones sobre dividendos: el registro del 193 de cada socio.</summary>
    Dividendos = 3,
    /// <summary>Retenciones sobre alquileres que paga la sociedad: el registro del 180 de cada arrendador.</summary>
    Alquileres = 4,
    /// <summary>Relación de las facturas de alquiler con retención emitidas a cada inquilino (lo facturado, con la retención de cada una); no es un certificado.</summary>
    Inquilinos = 5,
    /// <summary>Operaciones con terceros: el registro del 347, para que el tercero lo contraste antes de presentarlo.</summary>
    Operaciones347 = 6,
}

/// <summary>Estado de un documento en la pantalla Certificados.</summary>
public enum EstadoCertificado
{
    SinGenerar,
    Borrador,
    Definitivo,
    /// <summary>Generado, pero los importes de hoy no son los del documento guardado.</summary>
    Desactualizado,
}

/// <summary>Lo fijo de cada tipo: nombres, el modelo del que sale, las columnas de la tabla y los textos de ayuda.</summary>
/// <param name="Modelo">El modelo anual del que salen los importes; null en la relación de inquilinos, que sale de las facturas de venta.</param>
/// <param name="ColumnaRetencion">Cabecera de la columna de retención; null en el 347, que no tiene.</param>
public sealed record DefinicionCertificado(TipoCertificado Tipo, string Nombre, string Descripcion, string? Modelo, string Documento, string Titulo, string ColumnaImporte,
    string? ColumnaRetencion, string Origen, string Prefijo)
{
    public static IReadOnlyList<DefinicionCertificado> Todas { get; } =
    [
        new(TipoCertificado.Trabajo, "Retenciones del trabajo", "Empleados y administradores", "190", "Certificado de retenciones e ingresos a cuenta",
            "Certificado de retenciones e ingresos a cuenta del IRPF", "Retribución íntegra", "Retención",
            "Las percepciones del modelo 190 de este perceptor (claves A a E): sus nóminas contabilizadas del año.", "Certificado retenciones trabajo"),
        new(TipoCertificado.Profesionales, "Retenciones a profesionales", "Facturas de compra con retención", "190", "Certificado de retenciones a profesionales",
            "Certificado de retenciones a profesionales", "Base de retención", "Retención",
            "Las percepciones del modelo 190 de este perceptor (claves F a H): sus facturas de compra con retención del año.", "Certificado retenciones profesional"),
        new(TipoCertificado.Dividendos, "Retenciones de dividendos", "Socios", "193", "Certificado de retenciones sobre dividendos",
            "Certificado de retenciones sobre dividendos", "Dividendo íntegro", "Retención",
            "El registro del modelo 193 de este socio: los repartos de dividendos del año.", "Certificado retenciones dividendos"),
        new(TipoCertificado.Alquileres, "Retenciones de alquileres", "Arrendadores a los que la sociedad paga alquiler", "180", "Certificado de retenciones sobre arrendamientos",
            "Certificado de retenciones sobre arrendamientos", "Base de retención", "Retención",
            "El registro del modelo 180 de este arrendador: sus facturas de alquiler recibidas en el año.", "Certificado retenciones alquiler"),
        new(TipoCertificado.Inquilinos, "Alquileres facturados a inquilinos", "Relación de facturas con lo retenido; no es un certificado", null, "Relación de facturas de alquiler",
            "Relación de facturas de alquiler", "Base facturada", "Retenido en factura",
            "Las facturas de venta validadas con retención emitidas a este inquilino con fecha del año, de las actividades marcadas en Catálogos › Actividades (IVA) " +
            "(lo facturado, no lo cobrado); las que no llevan retención no entran.", "Relacion facturas alquiler"),
        new(TipoCertificado.Operaciones347, "Operaciones con terceros", "Clientes y proveedores de más de 3.005,06 €, para contrastar", "347", "Operaciones con terceros (347)",
            "Operaciones con terceros (modelo 347)", "Importe anual", null,
            "El registro del modelo 347 de este tercero: sus facturas del año por trimestre, IVA incluido.", "Operaciones 347"),
    ];

    public static DefinicionCertificado De(TipoCertificado tipo) => Todas.First(d => d.Tipo == tipo);

    /// <summary>Lo que dice el pie de la tabla bajo el total del tipo.</summary>
    public string NotaTotal => Modelo is null ? "Suma de las facturas con retención del año" : $"Debe coincidir con el modelo {Modelo}";
}

/// <summary>Una línea del cuadro del documento: el concepto, su importe y su retención (null en el 347).</summary>
public sealed record LineaCertificado(string Concepto, decimal Importe, decimal? Retencion);

/// <summary>Una factura de la relación de un inquilino: lo facturado de las actividades marcadas, con la retención que lleva.</summary>
public sealed record FacturaInquilino(int IdFactura, string Numero, DateTime Fecha, string Concepto, decimal Base, decimal Iva, decimal Retencion)
{
    public decimal Total => Base + Iva - Retencion;
}

/// <summary>
/// Un documento calculado con los importes de hoy: el tipo, el tercero (por su NIF y, si está en la ficha, su IdTercero), el detalle que
/// se ve en la lista, el total y las líneas del cuadro. <paramref name="Clave"/> separa los documentos de un mismo NIF y tipo (la clave A/B
/// del 347); vacía en los demás.
/// </summary>
public sealed record Certificado(TipoCertificado Tipo, string Nif, string Clave, string Nombre, int? IdTercero, string Detalle, decimal Importe, decimal? Retencion,
    IReadOnlyList<LineaCertificado> Lineas, IReadOnlyList<FacturaInquilino> Facturas)
{
    public DefinicionCertificado Definicion => DefinicionCertificado.De(Tipo);

    /// <summary>
    /// Huella de los importes (SHA-256 de las líneas y de las facturas): si la de hoy no es la guardada al generarlo, el documento está
    /// desactualizado.
    /// </summary>
    public string Huella
    {
        get
        {
            var sb = new StringBuilder();
            sb.Append(CultureInfo.InvariantCulture, $"{(byte)Tipo}|{Nif}|{Clave}|{Importe:0.00}|{Retencion:0.00}\n");
            foreach (var l in Lineas) sb.Append(CultureInfo.InvariantCulture, $"L|{l.Concepto}|{l.Importe:0.00}|{l.Retencion:0.00}\n");
            foreach (var f in Facturas) sb.Append(CultureInfo.InvariantCulture, $"F|{f.Numero}|{f.Fecha:yyyyMMdd}|{f.Base:0.00}|{f.Iva:0.00}|{f.Retencion:0.00}\n");
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
        }
    }
}

/// <summary>Datos del tercero para la cabecera del documento.</summary>
public sealed record DestinatarioCertificado(string Nombre, string Nif, string? Direccion, string? Poblacion);

/// <summary>Datos de la sociedad que expide el documento y de quien firma (el administrador de la ficha de la sociedad).</summary>
public sealed record EmisorCertificado(string Nombre, string Cif, string? Direccion, string? Poblacion, string? Administrador, string? NifAdministrador);

/// <summary>
/// El documento en HTML de una página A4 (contabilidad/modelos-tributarios/certificados; maqueta sources/maquetas/Certificados): los de
/// retenciones con el texto «certifica» y la firma del administrador como texto; la relación de facturas de los inquilinos, sin certificar ni
/// firmar; el 347, con los importes por trimestre y la petición de contrastarlos. Un borrador lleva la marca de agua BORRADOR.
/// </summary>
public static class DocumentoCertificado
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Euros(decimal importe) => importe.ToString("#,##0.00", Es) + " €";

    private static string H(string? texto) => WebUtility.HtmlEncode(texto ?? "");

    /// <summary>Nombre del fichero PDF: el tipo, el ejercicio, el tercero y su NIF (y la clave del 347).</summary>
    public static string NombreFichero(Certificado c, int ejercicio) =>
        $"{c.Definicion.Prefijo} {ejercicio} {c.Nombre} {c.Nif}{(c.Clave.Length > 0 ? " " + c.Clave : "")}.pdf";

    /// <summary>Título del documento en Documentos.</summary>
    public static string Titulo(Certificado c, int ejercicio) => $"{c.Definicion.Documento} {ejercicio} · {c.Nombre}";

    public static string Html(Certificado c, int ejercicio, EmisorCertificado emisor, DestinatarioCertificado tercero, DateTime fecha, bool borrador)
    {
        var d = c.Definicion;
        var sb = new StringBuilder();
        sb.Append("""
            <!DOCTYPE html><html lang="es"><head><meta charset="utf-8"><title>Certificado</title>
            <style type="text/css" media="print">@page { size: 210mm 297mm; margin: 22mm 22mm 20mm 22mm; } body { margin: 0; }</style>
            <style>
            body { font-family: Arial, Helvetica, sans-serif; font-size: 10.5pt; line-height: 1.4; color: #111; }
            .emisor { font-size: 9.5pt; color: #333; margin-bottom: 14pt; } .emisor b { font-size: 11pt; color: #000; }
            h1 { font-size: 14pt; margin: 0 0 2pt 0; } .sub { color: #555; margin: 0 0 14pt 0; }
            table.datos { border-collapse: collapse; margin: 0 0 12pt 0; } table.datos td { padding: 1pt 12pt 1pt 0; vertical-align: top; } table.datos td.e { color: #555; }
            p { text-align: justify; margin: 0 0 9pt 0; }
            table.cuadro { border-collapse: collapse; width: 100%; margin: 6pt 0 12pt 0; font-size: 10pt; }
            table.cuadro th, table.cuadro td { border-bottom: 0.6pt solid #999; padding: 3pt 5pt; text-align: left; }
            table.cuadro th { background: #eef1f5; font-weight: bold; } table.cuadro td.n, table.cuadro th.n { text-align: right; white-space: nowrap; }
            table.cuadro tr.t td { font-weight: bold; border-top: 1pt solid #000; border-bottom: none; }
            .nota { font-size: 9pt; color: #444; margin-top: 8pt; }
            table.facturas { table-layout: fixed; font-size: 8.5pt; } table.facturas th, table.facturas td { padding: 1.5pt 4pt; }
            table.facturas td.c { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
            .firma { margin-top: 28pt; } .firma .linea { margin-top: 34pt; }
            </style></head><body>
            """);
        sb.Append($"<div class=\"emisor\"><b>{H(emisor.Nombre)}</b><br>NIF {H(emisor.Cif)}");
        if (!string.IsNullOrWhiteSpace(emisor.Direccion)) sb.Append($" · {H(emisor.Direccion)}");
        if (!string.IsNullOrWhiteSpace(emisor.Poblacion)) sb.Append($" · {H(emisor.Poblacion)}");
        sb.Append("</div>");
        sb.Append($"<h1>{H(d.Titulo)}</h1><div class=\"sub\">Ejercicio {ejercicio}{(d.Modelo is { } m ? $" · modelo {m}" : "")}</div>");
        sb.Append("<table class=\"datos\">");
        sb.Append($"<tr><td class=\"e\">{(c.Tipo == TipoCertificado.Inquilinos ? "Inquilino" : c.Tipo == TipoCertificado.Operaciones347 ? "Tercero" : c.Tipo == TipoCertificado.Alquileres ? "Arrendador" : "Perceptor")}</td>" +
                  $"<td>{H(tercero.Nombre)}</td></tr>");
        sb.Append($"<tr><td class=\"e\">NIF</td><td>{H(tercero.Nif)}</td></tr>");
        if (!string.IsNullOrWhiteSpace(tercero.Direccion) || !string.IsNullOrWhiteSpace(tercero.Poblacion))
            sb.Append($"<tr><td class=\"e\">Domicilio</td><td>{H(string.Join(", ", new[] { tercero.Direccion, tercero.Poblacion }.Where(x => !string.IsNullOrWhiteSpace(x))))}</td></tr>");
        sb.Append("</table>");

        switch (c.Tipo)
        {
            case TipoCertificado.Inquilinos:
                Relacion(sb, c, ejercicio);
                break;
            case TipoCertificado.Operaciones347:
                Operaciones(sb, c, ejercicio, emisor, fecha);
                break;
            default:
                Retenciones(sb, c, ejercicio, emisor, fecha);
                break;
        }
        if (borrador)
            sb.Append("<div style=\"position:fixed;left:0;top:0;width:100%;height:100%;display:flex;align-items:center;justify-content:center;pointer-events:none;z-index:2147483646\">" +
                      "<div style=\"transform:rotate(-35deg);font:bold 110px Arial,sans-serif;letter-spacing:10px;color:rgba(200,40,40,0.16);white-space:nowrap\">BORRADOR</div></div>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static void Retenciones(StringBuilder sb, Certificado c, int ejercicio, EmisorCertificado emisor, DateTime fecha)
    {
        var d = c.Definicion;
        var quien = string.IsNullOrWhiteSpace(emisor.Administrador) ? $"La sociedad {H(emisor.Nombre)}" : $"{H(emisor.Administrador)}, como administrador de {H(emisor.Nombre)},";
        sb.Append($"<p>{quien} certifica que en el ejercicio {ejercicio} se han satisfecho al {(c.Tipo == TipoCertificado.Alquileres ? "arrendador" : "perceptor")} " +
                  $"las rentas siguientes y se han practicado e ingresado las retenciones que se indican, declaradas en el modelo {d.Modelo}:</p>");
        Cuadro(sb, c, "Concepto");
        sb.Append($"<p>Y para que conste a los efectos oportunos, expide el presente certificado.</p>");
        Firma(sb, emisor, fecha);
    }

    private static void Operaciones(StringBuilder sb, Certificado c, int ejercicio, EmisorCertificado emisor, DateTime fecha)
    {
        var sentido = c.Clave == "B" ? "las ventas y prestaciones que les hemos facturado" : "las compras y servicios que nos han facturado";
        sb.Append($"<p>En la declaración anual de operaciones con terceros (modelo 347) del ejercicio {ejercicio} declararemos con ustedes, por {sentido}, " +
                  "los importes siguientes, IVA incluido:</p>");
        Cuadro(sb, c, "Trimestre");
        sb.Append($"<p>Les rogamos que lo contrasten con sus datos y, si no coincide, nos indiquen su importe por trimestre antes del 15 de febrero de {ejercicio + 1}.</p>");
        Firma(sb, emisor, fecha);
    }

    private static void Relacion(StringBuilder sb, Certificado c, int ejercicio)
    {
        sb.Append($"<p>Relación de las facturas de alquiler emitidas en el ejercicio {ejercicio} que llevan retención, con la retenida en cada una:</p>");
        // Compacta y con el concepto en una línea, para que un inquilino de todo el año (24 facturas o más) quepa en una página.
        sb.Append("<table class=\"cuadro facturas\"><colgroup><col style=\"width:11%\"><col style=\"width:12%\"><col><col style=\"width:13%\"><col style=\"width:11%\"><col style=\"width:12%\"><col style=\"width:13%\"></colgroup>" +
            "<tr><th>Factura</th><th>Fecha</th><th>Concepto</th><th class=\"n\">Base</th><th class=\"n\">IVA</th><th class=\"n\">Retención</th><th class=\"n\">Total</th></tr>");
        foreach (var f in c.Facturas)
            sb.Append($"<tr><td>{H(f.Numero)}</td><td>{f.Fecha:dd/MM/yyyy}</td><td class=\"c\" title=\"{H(f.Concepto)}\">{H(f.Concepto)}</td><td class=\"n\">{Euros(f.Base)}</td><td class=\"n\">{Euros(f.Iva)}</td>" +
                      $"<td class=\"n\">{Euros(f.Retencion)}</td><td class=\"n\">{Euros(f.Total)}</td></tr>");
        sb.Append($"<tr class=\"t\"><td colspan=\"3\">Total ({c.Facturas.Count} {(c.Facturas.Count == 1 ? "factura" : "facturas")})</td>" +
                  $"<td class=\"n\">{Euros(c.Facturas.Sum(f => f.Base))}</td><td class=\"n\">{Euros(c.Facturas.Sum(f => f.Iva))}</td>" +
                  $"<td class=\"n\">{Euros(c.Facturas.Sum(f => f.Retencion))}</td><td class=\"n\">{Euros(c.Facturas.Sum(f => f.Total))}</td></tr></table>");
        sb.Append($"<p>El total retenido en estas facturas es de {Euros(c.Facturas.Sum(f => f.Retencion))}.</p>");
        sb.Append("<div class=\"nota\">Relación informativa de lo facturado; no acredita el pago de los recibos.</div>");
    }

    private static void Cuadro(StringBuilder sb, Certificado c, string primera)
    {
        var d = c.Definicion;
        var conRetencion = d.ColumnaRetencion is not null;
        sb.Append($"<table class=\"cuadro\"><tr><th>{H(primera)}</th><th class=\"n\">{H(d.ColumnaImporte)}</th>{(conRetencion ? $"<th class=\"n\">{H(d.ColumnaRetencion)}</th>" : "")}</tr>");
        foreach (var l in c.Lineas)
            sb.Append($"<tr><td>{H(l.Concepto)}</td><td class=\"n\">{Euros(l.Importe)}</td>{(conRetencion ? $"<td class=\"n\">{Euros(l.Retencion ?? 0m)}</td>" : "")}</tr>");
        sb.Append($"<tr class=\"t\"><td>Total</td><td class=\"n\">{Euros(c.Importe)}</td>{(conRetencion ? $"<td class=\"n\">{Euros(c.Retencion ?? 0m)}</td>" : "")}</tr></table>");
    }

    private static void Firma(StringBuilder sb, EmisorCertificado emisor, DateTime fecha)
    {
        var lugar = string.IsNullOrWhiteSpace(emisor.Poblacion) ? "" : $"En {H(emisor.Poblacion)}, a ";
        var cuando = fecha.ToString("d 'de' MMMM 'de' yyyy", Es);
        sb.Append($"<div class=\"firma\">{(lugar.Length > 0 ? lugar + H(cuando) : H(char.ToUpper(cuando[0], Es) + cuando[1..]))}.<br>Por {H(emisor.Nombre)}");
        sb.Append($"<div class=\"linea\">{H(emisor.Administrador ?? "")}{(string.IsNullOrWhiteSpace(emisor.Administrador) ? "" : "<br>Administrador")}</div></div>");
    }
}
