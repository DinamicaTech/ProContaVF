using System.Globalization;
using System.Net;
using System.Text;

namespace ProConta.Facturacion.Contratos;

/// <summary>
/// Lo que lleva el certificado de alquiler para el empadronamiento (facturacion/contratos/certificado-empadronamiento): la sociedad arrendadora y
/// quien firma por ella, el inmueble, los arrendatarios y las fechas del contrato.
/// </summary>
public sealed record DatosCertificadoEmpadronamiento(SociedadContrato Sociedad, ActivoContrato Activo, IReadOnlyList<TerceroContrato> Arrendatarios,
    DateTime? FechaContrato, DateTime? FechaInicio, DateTime? FechaVencimiento, string Lugar, DateTime Fecha, string Referencia);

/// <summary>Certificado de alquiler para el empadronamiento en HTML de una página (A4), para convertir a PDF con el motor de informes.</summary>
public static class CertificadoEmpadronamiento
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Datos que faltan para que el certificado sirva en el ayuntamiento (vacío si está completo).</summary>
    public static IReadOnlyList<string> Faltan(DatosCertificadoEmpadronamiento d)
    {
        var f = new List<string>();
        if (string.IsNullOrWhiteSpace(d.Sociedad.Nif)) f.Add("el NIF de la sociedad");
        if (d.Sociedad.Firmante is null) f.Add("quién firma por la sociedad (un empleado marcado como administrador)");
        if (string.IsNullOrWhiteSpace(d.Activo.Direccion)) f.Add("la dirección del inmueble");
        if (string.IsNullOrWhiteSpace(d.Activo.Municipio)) f.Add("el municipio del inmueble");
        foreach (var a in d.Arrendatarios.Where(a => string.IsNullOrWhiteSpace(a.Nif))) f.Add($"el NIF o NIE de {a.Nombre}");
        if (d.FechaInicio is null && d.FechaContrato is null) f.Add("la fecha de inicio del contrato");
        return f;
    }

    public static string Html(DatosCertificadoEmpadronamiento d)
    {
        static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        static string F(DateTime? f) => f is { } x ? x.ToString("d 'de' MMMM 'de' yyyy", Es) : "";
        var s = d.Sociedad;
        var a = d.Activo;
        var varios = d.Arrendatarios.Count > 1;
        var personas = string.Join(varios ? "; " : "", d.Arrendatarios.Select(t => $"<b>{H(t.Nombre)}</b>" + (string.IsNullOrWhiteSpace(t.Nif) ? "" : $", con NIF/NIE <b>{H(t.Nif)}</b>")));
        var direccion = string.Join(", ", new[] { a.Direccion, a.Poblacion ?? a.Municipio }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var firmante = s.Firmante is { } fi
            ? $"<b>{H(fi.Nombre)}</b>{(string.IsNullOrWhiteSpace(fi.Nif) ? "" : $", con NIF <b>{H(fi.Nif)}</b>")}, en nombre y representación de <b>{H(s.Nombre)}</b>"
            : $"<b>{H(s.Nombre)}</b>";
        var cif = string.IsNullOrWhiteSpace(s.Nif) ? "" : $", con NIF <b>{H(s.Nif)}</b>";
        var domicilio = string.IsNullOrWhiteSpace(s.Domicilio) ? "" : $" y domicilio en {H(s.Domicilio)}";
        var catastro = string.IsNullOrWhiteSpace(a.ReferenciaCatastral) ? "" : $", con referencia catastral <b>{H(a.ReferenciaCatastral)}</b>";
        var desde = d.FechaInicio ?? d.FechaContrato;
        var contrato = $"en virtud del contrato de arrendamiento {H(d.Referencia)}" +
                       (d.FechaContrato is { } fc ? $" firmado el {F(fc)}" : "") +
                       (desde is { } fd ? $", con efectos desde el {F(fd)}" : "") +
                       (d.FechaVencimiento is { } fv ? $" y vigente hasta el {F(fv)}, sin perjuicio de sus prórrogas" : "");

        var sb = new StringBuilder();
        sb.Append("""
            <!DOCTYPE html><html lang="es"><head><meta charset="utf-8"><title>Certificado de alquiler para el empadronamiento</title><style>
            body{font-family:"Segoe UI",Arial,sans-serif;font-size:11pt;color:#111;margin:0}
            .cab{font-size:9pt;color:#555;margin-bottom:12mm}
            h1{font-size:15pt;text-align:center;margin:0 0 12mm;letter-spacing:.5px}
            p{text-align:justify;line-height:1.6;margin:0 0 5mm}
            .certifica{text-align:center;font-weight:bold;letter-spacing:2px;margin:8mm 0}
            .firma{margin-top:14mm;width:110mm}
            .recuadro{height:30mm;border-bottom:1px solid #555;margin-top:2mm}
            .pie{font-size:8.5pt;color:#555;margin-top:2mm}
            </style></head><body>
            """);
        sb.Append($"<div class=\"cab\">{H(s.Nombre)}{(string.IsNullOrWhiteSpace(s.Nif) ? "" : " · " + H(s.Nif))}{(string.IsNullOrWhiteSpace(s.Domicilio) ? "" : " · " + H(s.Domicilio))}</div>");
        sb.Append("<h1>CERTIFICADO DE ALQUILER<br/>PARA EL EMPADRONAMIENTO</h1>");
        sb.Append($"<p>{firmante}{cif}{domicilio}, en su condición de propietaria y arrendadora de la vivienda situada en <b>{H(direccion)}</b>{catastro},</p>");
        sb.Append("<p class=\"certifica\">CERTIFICA</p>");
        sb.Append($"<p>Que {personas} {(varios ? "residen" : "reside")} en dicha vivienda en calidad de {(varios ? "arrendatarios" : (d.Arrendatarios.FirstOrDefault()?.EsEmpresa == true ? "arrendataria" : "arrendatario"))}, " +
                  $"{contrato}, y que la propiedad autoriza su inscripción en el Padrón Municipal de Habitantes del Ayuntamiento de <b>{H(a.Municipio)}</b> en ese domicilio.</p>");
        sb.Append($"<p>Y para que así conste y surta efectos ante el Ayuntamiento, se expide el presente certificado en {H(d.Lugar)}, a {F(d.Fecha)}.</p>");
        sb.Append($"<div class=\"firma\">Firma:<div class=\"recuadro\"></div><div class=\"pie\">{(s.Firmante is { } f2 ? H(f2.Nombre) + " · " : "")}{H(s.Nombre)}</div></div>");
        return sb.Append("</body></html>").ToString();
    }
}
