using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ProConta.Contabilidad.Modelos;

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
    /// <summary>
    /// Certificado de alquiler para el empadronamiento de cada arrendatario de un contrato vigente en el año (facturacion/contratos/certificado-empadronamiento):
    /// sin modelo, siempre definitivo y con la fecha del día; solo se genera cuando lo pide el arrendatario. Clave: el número del contrato.
    /// </summary>
    Empadronamiento = 7,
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
        new(TipoCertificado.Empadronamiento, "Empadronamiento", "Arrendatarios de los contratos de alquiler vigentes; se genera cuando lo piden", null,
            "Certificado de empadronamiento", "Certificado de alquiler para el empadronamiento", "Renta mensual", null,
            "Los datos del contrato de alquiler (Ventas › Contratos): la sociedad y quien firma por ella, el inmueble, los arrendatarios y las fechas del contrato. " +
            "Lleva a todos los arrendatarios del contrato y la fecha del día.", "Certificado empadronamiento"),
    ];

    public static DefinicionCertificado De(TipoCertificado tipo) => Todas.First(d => d.Tipo == tipo);

    /// <summary>Lo que dice el pie de la tabla bajo el total del tipo.</summary>
    public string NotaTotal => Tipo == TipoCertificado.Empadronamiento ? "Suma de las rentas mensuales de los contratos"
        : Modelo is null ? "Suma de las facturas con retención del año" : $"Debe coincidir con el modelo {Modelo}";
}

/// <summary>Una línea del cuadro del documento: el concepto, su importe y su retención (null en el 347).</summary>
/// <summary>Lo que le pasa al NIF de un tercero de un certificado (certificados, propietario 2026-12-16 18:20).</summary>
public enum ProblemaNif : byte
{
    Ninguno,
    /// <summary>Sin la letra de control (un DNI de 8 cifras o un NIE de 7).</summary>
    Incompleto,
    /// <summary>Con la forma de un NIF español, pero la letra o el dígito de control no corresponden.</summary>
    Incorrecto,
    Sin,
}

public sealed record LineaCertificado(string Concepto, decimal Importe, decimal? Retencion);

/// <summary>
/// Una línea del detalle del documento (propietario 2026-12-14 09:43): una nómina, una factura, un reparto de dividendos o un asiento del libro
/// de IVA, con el trimestre en el que cuenta en el modelo trimestral (0 si no tiene fecha). <paramref name="Grupo"/> separa las tablas de un
/// perceptor con varias claves del 190 («Clave A · …»); vacío en los demás. <paramref name="Importe"/> es la columna principal (retribución
/// dineraria, base, dividendo íntegro o importe del 347), <paramref name="Base"/> e <paramref name="Iva"/> solo los lleva el 347.
/// </summary>
public sealed record DetalleCertificado(string Grupo, DateTime? Fecha, int Trimestre, string Documento, decimal Importe, decimal? Retencion,
    decimal? Porcentaje = null, decimal Especie = 0m, decimal IngresoCuenta = 0m, decimal? Base = null, decimal? Iva = null);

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
/// <param name="Documentos">El detalle por documento (nómina, factura, reparto o asiento) con el que se hacen los subtotales trimestrales; vacío en la
/// relación de inquilinos, que lleva sus <paramref name="Facturas"/>.</param>
public sealed record Certificado(TipoCertificado Tipo, string Nif, string Clave, string Nombre, int? IdTercero, string Detalle, decimal Importe, decimal? Retencion,
    IReadOnlyList<LineaCertificado> Lineas, IReadOnlyList<FacturaInquilino> Facturas, IReadOnlyList<DetalleCertificado>? Documentos = null)
{
    /// <summary>El detalle por documento (nunca null).</summary>
    public IReadOnlyList<DetalleCertificado> DetalleDocumentos => Documentos ?? [];

    /// <summary>
    /// Lo que le pasa al NIF del tercero (certificados, propietario 2026-12-15 20:16 y 2026-12-16 18:20): sin NIF, sin la letra de control o
    /// incorrecto. Sale en la lista con su aviso y se genera y se envía como los demás, para contrastar los importes; en el 347, con la nota
    /// de que no irá en el modelo hasta corregirlo (<see cref="Nota347"/>).
    /// </summary>
    public ProblemaNif ProblemaNif { get; init; }

    /// <summary>Del 347, el tercero no tiene código postal en su ficha: el modelo no se puede presentar sin su provincia.</summary>
    public bool SinCodigoPostal { get; init; }

    public bool NifIncompleto => ProblemaNif == ProblemaNif.Incompleto;

    /// <summary>Si tiene algo que corregir antes de presentar su modelo.</summary>
    public bool ConErrores => ProblemaNif != ProblemaNif.Ninguno || SinCodigoPostal;

    /// <summary>Los avisos de la fila, el más grave primero: el texto corto de la lista y qué corregir.</summary>
    public IReadOnlyList<(string Corto, string Ayuda)> Avisos
    {
        get
        {
            var r = new List<(string, string)>();
            switch (ProblemaNif)
            {
                case ProblemaNif.Sin:
                    r.Add(("Sin NIF", "No tiene NIF: ponlo en su ficha de Terceros (clic derecho › Abrir la ficha del tercero) y en sus facturas."));
                    break;
                case ProblemaNif.Incorrecto:
                    r.Add(("NIF incorrecto", $"El NIF {Nif} no es correcto (la letra o el dígito de control no corresponden): corrígelo en su ficha de Terceros y en sus facturas."));
                    break;
                case ProblemaNif.Incompleto:
                    r.Add(("NIF incompleto", $"El NIF {Nif} no lleva la letra de control" + (Modelo347.NifSinLetra(Nif) is { } c ? $" (sería {c})" : "") +
                        ": corrígelo en su ficha de Terceros; al salir del campo se añade la letra."));
                    break;
            }
            if (SinCodigoPostal)
                r.Add(("Falta el código postal", "Su ficha no tiene código postal y el 347 pide su provincia: escríbelo en su ficha de Terceros."));
            return r;
        }
    }

    /// <summary>De un NIF, lo que le pasa: vacío, sin la letra, con la forma de uno español pero mal; uno extranjero (otra forma) no se marca.</summary>
    public static ProblemaNif ProblemaDe(string? nif)
    {
        var n = Modelo347.Nif(nif);
        if (n.Length == 0) return ProblemaNif.Sin;
        if (Nucleo.Identificacion.Nif.EsValido(n)) return ProblemaNif.Ninguno;
        if (Modelo347.NifSinLetra(n) is not null) return ProblemaNif.Incompleto;
        return Modelo347.FormaEspanola(n) ? ProblemaNif.Incorrecto : ProblemaNif.Ninguno;
    }

    /// <summary>La nota del documento y del envío del 347 de un tercero cuyo NIF impide declararlo; null si no la lleva.</summary>
    public string? Nota347 => Tipo != TipoCertificado.Operaciones347 ? null : ProblemaNif switch
    {
        ProblemaNif.Incompleto => $"El NIF {Nif} no lleva la letra de control: estas operaciones no irán en el modelo 347 hasta que se corrija" +
            (Modelo347.NifSinLetra(Nif) is { } completo ? $" (con la letra sería {completo})." : "."),
        ProblemaNif.Incorrecto => $"El NIF {Nif} no es correcto: estas operaciones no irán en el modelo 347 hasta que se corrija.",
        ProblemaNif.Sin => "Sin NIF: estas operaciones no irán en el modelo 347 hasta que se ponga el NIF del tercero.",
        _ => null,
    };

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
            foreach (var x in DetalleDocumentos)
                sb.Append(CultureInfo.InvariantCulture, $"D|{x.Grupo}|{x.Fecha:yyyyMMdd}|{x.Trimestre}|{x.Documento}|{x.Importe:0.00}|{x.Retencion:0.00}|{x.Especie:0.00}|{x.IngresoCuenta:0.00}|{x.Base:0.00}|{x.Iva:0.00}\n");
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
            table.facturas { table-layout: fixed; font-size: 8.5pt; } table.facturas th, table.facturas td { padding: 1.5pt 4pt; line-height: 1.2; }
            table.facturas td.c { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
            table.cuadro thead { display: table-header-group; } table.cuadro tr { page-break-inside: avoid; }
            table.cuadro tr.s td { font-weight: bold; background: #f6f7f9; border-bottom: 0.6pt solid #666; }
            h2 { font-size: 10.5pt; margin: 10pt 0 2pt 0; }
            .firma { margin-top: 28pt; page-break-inside: avoid; } .firma .linea { margin-top: 88pt; }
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
        if (c.Nota347 is { } nota) sb.Append($"<div class=\"nota\"><b>{WebUtility.HtmlEncode(nota)}</b></div>");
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
        if (c.Tipo == TipoCertificado.Dividendos && c.DetalleDocumentos.Count > 0)
            // Cada reparto ya es una línea: el cuadro es el detalle, con subtotales solo si hubo repartos en más de un trimestre.
            Detalle(sb, c, c.DetalleDocumentos.Select(x => x.Trimestre).Distinct().Count() > 1);
        else
        {
            Cuadro(sb, c, "Concepto");
            if (c.DetalleDocumentos.Count > 0)
            {
                sb.Append($"<p>Detalle por {(c.Tipo == TipoCertificado.Trabajo ? "nómina" : "factura")}, con el total de cada trimestre (el declarado en el modelo {(c.Tipo == TipoCertificado.Alquileres ? "115" : "111")} de ese trimestre):</p>");
                Detalle(sb, c, true);
            }
        }
        sb.Append($"<p>Y para que conste a los efectos oportunos, expide el presente certificado.</p>");
        Firma(sb, emisor, fecha);
    }

    private static void Operaciones(StringBuilder sb, Certificado c, int ejercicio, EmisorCertificado emisor, DateTime fecha)
    {
        var sentido = c.Clave == "B" ? "las ventas y prestaciones que les hemos facturado" : "las compras y servicios que nos han facturado";
        sb.Append($"<p>En la declaración anual de operaciones con terceros (modelo 347) del ejercicio {ejercicio} declararemos con ustedes, por {sentido}, " +
                  $"los importes siguientes, IVA incluido{(c.DetalleDocumentos.Count > 0 ? ", factura a factura y con el total de cada trimestre" : "")}:</p>");
        if (c.DetalleDocumentos.Count > 0) Detalle(sb, c, true);
        else Cuadro(sb, c, "Trimestre");
        sb.Append($"<p>Les rogamos que lo contrasten con sus datos y, si no coincide, nos indiquen su importe por trimestre antes del 15 de febrero de {ejercicio + 1}.</p>");
        Firma(sb, emisor, fecha);
    }

    private static void Relacion(StringBuilder sb, Certificado c, int ejercicio)
    {
        sb.Append($"<p>Relación de las facturas de alquiler emitidas en el ejercicio {ejercicio} que llevan retención, con la retenida en cada una y el total de cada trimestre:</p>");
        // Compacta y con el concepto en una línea; si no cabe en una página, la cabecera se repite en la siguiente.
        Tabla(sb, "cuadro facturas", c.Facturas, f => Trimestre(f.Fecha), true, "factura", "facturas",
        [
            new("Factura", f => H(f.Numero), null, "11%"),
            new("Fecha", f => $"{f.Fecha:dd/MM/yyyy}", null, "12%"),
            new("Concepto", f => H(f.Concepto), null, null, Recortar: true),
            new("Base", null, l => l.Sum(f => f.Base), "13%"),
            new("IVA", null, l => l.Sum(f => f.Iva), "11%"),
            new("Retención", null, l => l.Sum(f => f.Retencion), "12%"),
            new("Total", null, l => l.Sum(f => f.Total), "13%"),
        ]);
        sb.Append($"<p>El total retenido en estas facturas es de {Euros(c.Facturas.Sum(f => f.Retencion))}.</p>");
        sb.Append("<div class=\"nota\">Relación informativa de lo facturado; no acredita el pago de los recibos.</div>");
    }

    /// <summary>Trimestre natural de una fecha (1 a 4).</summary>
    public static int Trimestre(DateTime fecha) => (fecha.Month + 2) / 3;

    private static string NombreTrimestre(int t) => t switch { 1 => "1.er trimestre", 2 => "2.º trimestre", 3 => "3.er trimestre", 4 => "4.º trimestre", _ => "Sin fecha" };

    /// <summary>
    /// Una columna de una tabla de detalle: el texto de cada fila o, en las de importe, la suma de un grupo de filas (la de una fila es la suma de
    /// ella sola). <paramref name="Numero"/>: alineada a la derecha (las de importe lo están siempre); una numérica sin suma (el %) sale en blanco en
    /// los subtotales.
    /// </summary>
    private sealed record Columna<T>(string Titulo, Func<T, string>? Texto, Func<IReadOnlyList<T>, decimal>? Suma, string? Ancho = null, bool Recortar = false, bool Numero = false)
    {
        public bool Derecha => Numero || Suma is not null;
    }

    /// <summary>
    /// Tabla con una fila por documento, en el orden dado, con un subtotal tras cada trimestre con movimiento (si <paramref name="subtotales"/> y todos
    /// tienen fecha) y el total. La cabecera va en thead para que se repita si la tabla pasa de página.
    /// </summary>
    private static void Tabla<T>(StringBuilder sb, string clase, IReadOnlyList<T> filas, Func<T, int> trimestre, bool subtotales, string uno, string varios,
        IReadOnlyList<Columna<T>> columnas)
    {
        var etiquetas = columnas.TakeWhile(x => !x.Derecha).Count();
        sb.Append($"<table class=\"{clase}\">");
        if (columnas.Any(x => x.Ancho is not null))
            sb.Append("<colgroup>" + string.Concat(columnas.Select(x => x.Ancho is { } a ? $"<col style=\"width:{a}\">" : "<col>")) + "</colgroup>");
        sb.Append("<thead><tr>" + string.Concat(columnas.Select(x => !x.Derecha ? $"<th>{H(x.Titulo)}</th>" : $"<th class=\"n\">{H(x.Titulo)}</th>")) + "</tr></thead><tbody>");
        string Importes(IReadOnlyList<T> grupo) => string.Concat(columnas.Skip(etiquetas).Select(x => $"<td class=\"n\">{(x.Suma is { } s ? Euros(s(grupo)) : "")}</td>"));
        string Cuantos(int n) => $"{n} {(n == 1 ? uno : varios)}";
        var porTrimestre = subtotales && filas.All(f => trimestre(f) is >= 1 and <= 4);
        var bloques = porTrimestre ? filas.GroupBy(trimestre).OrderBy(g => g.Key).Select(g => (Trimestre: g.Key, Filas: g.ToList())).ToList() : [(0, filas.ToList())];
        foreach (var (t, lista) in bloques)
        {
            foreach (var f in lista)
                sb.Append("<tr>" + string.Concat(columnas.Select(x => x.Texto is null ? $"<td class=\"n\">{Euros(x.Suma!([f]))}</td>"
                    : x.Derecha ? $"<td class=\"n\">{x.Texto(f)}</td>"
                    : x.Recortar ? $"<td class=\"c\">{x.Texto!(f)}</td>" : $"<td>{x.Texto!(f)}</td>")) + "</tr>");
            if (porTrimestre)
                sb.Append($"<tr class=\"s\"><td colspan=\"{etiquetas}\">Total {NombreTrimestre(t)} ({Cuantos(lista.Count)})</td>{Importes(lista)}</tr>");
        }
        sb.Append($"<tr class=\"t\"><td colspan=\"{etiquetas}\">Total del año ({Cuantos(filas.Count)})</td>{Importes(filas)}</tr></tbody></table>");
    }

    /// <summary>El detalle por documento de un tipo, con una tabla por grupo (clave del 190) si hay más de uno.</summary>
    private static void Detalle(StringBuilder sb, Certificado c, bool subtotales)
    {
        var grupos = c.DetalleDocumentos.GroupBy(x => x.Grupo).ToList();
        foreach (var g in grupos)
        {
            if (grupos.Count > 1) sb.Append($"<h2>{H(g.Key)}</h2>");
            var filas = g.OrderBy(x => x.Trimestre).ThenBy(x => x.Fecha).ToList();
            static string Fecha(DetalleCertificado x) => x.Fecha is DateTime f ? $"{f:dd/MM/yyyy}" : "";
            static string Pct(DetalleCertificado x) => x.Porcentaje is decimal p ? p.ToString("0.##", Es) + " %" : "";
            List<Columna<DetalleCertificado>> columnas = c.Tipo switch
            {
                TipoCertificado.Trabajo =>
                [
                    new("Fecha", Fecha, null, "13%"), new("Nómina", x => H(x.Documento), null),
                    new("Retribución dineraria", null, l => l.Sum(x => x.Importe), "19%"), new("Retención", null, l => l.Sum(x => x.Retencion ?? 0m), "14%"),
                    .. filas.Any(x => x.Especie != 0m || x.IngresoCuenta != 0m)
                        ? new Columna<DetalleCertificado>[] { new("En especie", null, l => l.Sum(x => x.Especie), "14%"), new("Ingreso a cuenta", null, l => l.Sum(x => x.IngresoCuenta), "16%") }
                        : [],
                ],
                TipoCertificado.Operaciones347 =>
                [
                    new("Fecha", Fecha, null, "14%"), new("Factura", x => H(x.Documento), null),
                    new("Base", null, l => l.Sum(x => x.Base ?? 0m), "18%"), new("IVA", null, l => l.Sum(x => x.Iva ?? 0m), "16%"), new("Importe 347", null, l => l.Sum(x => x.Importe), "18%"),
                ],
                _ =>
                [
                    new("Fecha", Fecha, null, "14%"), new(c.Tipo == TipoCertificado.Dividendos ? "Reparto" : "Factura", x => H(x.Documento), null),
                    new(c.Definicion.ColumnaImporte, null, l => l.Sum(x => x.Importe), "20%"), new("%", Pct, null, "9%", Numero: true),
                    new(c.Definicion.ColumnaRetencion ?? "Retención", null, l => l.Sum(x => x.Retencion ?? 0m), "17%"),
                ],
            };
            var (uno, varios) = c.Tipo switch
            {
                TipoCertificado.Trabajo => ("nómina", "nóminas"),
                TipoCertificado.Dividendos => ("reparto", "repartos"),
                _ => ("factura", "facturas"),
            };
            Tabla(sb, "cuadro facturas", filas, x => x.Trimestre, subtotales, uno, varios, columnas);
        }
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
