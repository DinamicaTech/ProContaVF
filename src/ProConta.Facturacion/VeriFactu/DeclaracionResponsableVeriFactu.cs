using System.Globalization;
using System.Net;
using System.Text;
using ProConta.Datos.Persistencia;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>
/// Datos de la declaración responsable del sistema informático de facturación (art. 13 del Real Decreto 1007/2023 y art. 15 de la
/// Orden HAC/1177/2024), con los apartados del modelo de ejemplo de la AEAT (facturacion/verifactu/paso-a-produccion 2026-12-04).
/// </summary>
public sealed record DatosDeclaracionResponsable(
    string NombreSistema,
    string IdSistema,
    string Version,
    string VersionBiblioteca,
    bool SoloVeriFactu,
    bool MultiOt,
    string Productor,
    string NifProductor,
    string Direccion,
    string? Telefono,
    string? Email,
    string Lugar,
    DateTime Fecha);

/// <summary>
/// Genera la declaración responsable a partir de Configuración general (identificación del sistema informático) y de la empresa cuyo NIF
/// es el del productor (dirección, teléfono y correo): no hacen falta campos nuevos. ProContaVF solo funciona como VERI*FACTU (no hay modo
/// «No VERI*FACTU» con firma de los registros), así que la declaración no se genera si la configuración dice lo contrario.
/// </summary>
public sealed class ServicioDeclaracionResponsable(IBaseDatos bd, IReloj? reloj = null)
{
    private const string RutaGeneral = "Parámetros y tablas › Configuración general";
    private const string Titulo = "Declaración responsable de VeriFactu";

    public async Task<Resultado<DatosDeclaracionResponsable>> LeerAsync(CancellationToken cancelacion = default)
    {
        var (g, empresa) = await bd.EjecutarAsync(async s =>
        {
            var general = await s.ConsultarPrimeroAsync(
                "SELECT TOP 1 SistemaInformaticoNombreRazon, SistemaInformaticoNIF, SistemaInformaticoNombre, SistemaId, SistemaInformaticoVersion, " +
                "SistemaInformaticoTipoUsoPosibleSoloVerifactu, SistemaInformaticoTipoUsoPosibleMultiOT FROM Configuracion ORDER BY IdConfiguracion",
                f => (Productor: f.Texto("SistemaInformaticoNombreRazon"), Nif: f.Texto("SistemaInformaticoNIF"), Nombre: f.Texto("SistemaInformaticoNombre"),
                    Id: f.Texto("SistemaId"), Version: f.Texto("SistemaInformaticoVersion"), SoloVf: f.Texto("SistemaInformaticoTipoUsoPosibleSoloVerifactu"),
                    MultiOt: f.Texto("SistemaInformaticoTipoUsoPosibleMultiOT")));
            var esquema = s.LeerEsquema();
            string Col(string c) => esquema.ExisteColumna("Sociedades", c) ? c : $"Null AS {c}";
            var nif = general.Nif?.Trim() ?? "";
            var e = nif.Length == 0 ? default : await s.ConsultarPrimeroAsync(
                $"SELECT TOP 1 DireccionFiscal, CodigoPostalFiscal, PoblacionFiscal, {Col("ProvinciaFiscal")}, {Col("Telefono")}, {Col("Email")} FROM Sociedades WHERE UCase(CIF) = ?",
                f => (Direccion: f.Texto("DireccionFiscal"), Cp: f.Texto("CodigoPostalFiscal"), Poblacion: f.Texto("PoblacionFiscal"), Provincia: f.Texto("ProvinciaFiscal"),
                    Telefono: f.Texto("Telefono"), Email: f.Texto("Email"), Encontrada: true), nif.ToUpperInvariant());
            return (general, e);
        }, cancelacion);

        var faltan = new[] { ("nombre o razón social del productor", g.Productor), ("NIF del productor", g.Nif), ("nombre del sistema", g.Nombre),
            ("id del sistema", g.Id), ("versión", g.Version) }.Where(x => string.IsNullOrWhiteSpace(x.Item2)).Select(x => x.Item1).ToList();
        if (faltan.Count > 0)
            return Resultado<DatosDeclaracionResponsable>.Fallo(new Error("Declaracion.SistemaIncompleto",
                $"Falta en la identificación del sistema informático: {string.Join(", ", faltan)}.", RutaGeneral,
                "La declaración responsable lleva esos datos tal como se declaran a la AEAT en cada registro.",
                $"Complétalos en {RutaGeneral}, apartado «Identificación del sistema informático», guarda y vuelve a pulsar «{Titulo}»."));
        if (string.Equals(g.SoloVf?.Trim(), "N", StringComparison.OrdinalIgnoreCase))
            return Resultado<DatosDeclaracionResponsable>.Fallo(new Error("Declaracion.NoSoloVeriFactu",
                "La configuración dice que el programa también funciona en modo «No VERI*FACTU», y ProContaVF solo funciona como VERI*FACTU.", RutaGeneral,
                "El modo «No VERI*FACTU» exige firmar cada registro y llevar un registro de eventos, y el programa no lo hace: no se puede declarar.",
                $"Pon «S · solo VeriFactu» en «Tipo de uso posible solo VeriFactu» ({RutaGeneral}), guarda y vuelve a pulsar «{Titulo}»."));
        if (!empresa.Encontrada || string.IsNullOrWhiteSpace(empresa.Direccion) || string.IsNullOrWhiteSpace(empresa.Poblacion))
            return Resultado<DatosDeclaracionResponsable>.Fallo(new Error("Declaracion.SinDireccion",
                $"No encuentro la dirección postal del productor (NIF {g.Nif!.Trim()}).", RutaGeneral,
                "La dirección se toma de la empresa de Parámetros y tablas › Empresas cuyo NIF es el del productor, y no hay ninguna con ese NIF y con domicilio fiscal.",
                $"Comprueba el «NIF del productor» en {RutaGeneral}, o completa el domicilio fiscal de esa empresa en Parámetros y tablas › Empresas, y vuelve a pulsar «{Titulo}»."));

        var poblacion = empresa.Poblacion!.Trim();
        var direccion = string.Join(", ", new[] { empresa.Direccion!.Trim(), $"{empresa.Cp?.Trim()} {poblacion}".Trim(), empresa.Provincia?.Trim() }
            .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase)) + ", España";
        return Resultado<DatosDeclaracionResponsable>.Correcto(new(g.Nombre!.Trim(), g.Id!.Trim(), g.Version!.Trim(), ClienteAeatBiblioteca.VersionBiblioteca,
            true, !string.Equals(g.MultiOt?.Trim(), "N", StringComparison.OrdinalIgnoreCase), g.Productor!.Trim(), g.Nif!.Trim().ToUpperInvariant(), direccion,
            Nulo(empresa.Telefono), Nulo(empresa.Email), poblacion, (reloj ?? RelojSistema.Instancia).Ahora.Date));
    }

    private static string? Nulo(string? t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();

    /// <summary>Nombre del PDF: uno por versión del programa, para conservar el histórico de declaraciones.</summary>
    public static string NombreFichero(DatosDeclaracionResponsable d)
    {
        var nombre = $"DeclaracionResponsable-{d.NombreSistema}-{d.Version}.pdf";
        foreach (var c in Path.GetInvalidFileNameChars()) nombre = nombre.Replace(c, '_');
        return nombre.Replace(' ', '_');
    }

    /// <summary>La declaración en HTML para imprimirla a PDF (A4), con los apartados a)–l) del modelo de la AEAT y su anexo.</summary>
    public static string Html(DatosDeclaracionResponsable d)
    {
        static string H(string? t) => WebUtility.HtmlEncode(t ?? "");
        var es = CultureInfo.GetCultureInfo("es-ES");
        var fecha = d.Fecha.ToString("d 'de' MMMM 'de' yyyy", es);
        var componentes =
            $"{H(d.NombreSistema)} es un programa de facturación y contabilidad para Windows, desarrollado en .NET, con los datos en una base de datos " +
            "Microsoft Access compartida por los puestos. Emite facturas completas, simplificadas y rectificativas de una o varias empresas, las numera " +
            "por series sin huecos, genera el registro de facturación de cada una con su huella encadenada a la anterior, lo remite a la AEAT al expedir " +
            "la factura y conserva lo enviado y lo recibido. También lleva la contabilidad de las facturas. " +
            $"Para generar, encadenar y remitir los registros usa la biblioteca VeriFactu de Irene Solutions, versión {H(d.VersionBiblioteca)} (licencia AGPL-3.0). " +
            (d.MultiOt ? "Permite llevar varias facturaciones independientes, una por empresa (obligado tributario), y muestra siempre la empresa con la que se trabaja."
                : "Factura para un solo obligado tributario.");
        string Fila(string letra, string titulo, string valor) =>
            $"<tr><td class=\"l\">{letra})</td><td class=\"t\">{titulo}</td><td>{valor}</td></tr>";
        var sb = new StringBuilder();
        sb.Append("""
            <!doctype html><html lang="es"><head><meta charset="utf-8"><title>Declaración responsable del sistema informático de facturación</title>
            <style>
            body{font-family:"Segoe UI",Arial,sans-serif;font-size:10.5pt;color:#1b1b1b;line-height:1.45;margin:0}
            h1{font-size:15pt;margin:0 0 4mm} h2{font-size:11.5pt;margin:7mm 0 2mm;border-bottom:1px solid #999;padding-bottom:1mm}
            p.sub{color:#555;margin:0 0 5mm}
            table{border-collapse:collapse;width:100%} td{vertical-align:top;padding:1.6mm 2mm;border-bottom:1px solid #ddd}
            td.l{width:6mm;font-weight:600} td.t{width:52mm;font-weight:600}
            .firma{margin-top:10mm}
            </style></head><body>
            """);
        sb.Append("<h1>Declaración responsable del sistema informático de facturación</h1>");
        sb.Append($"<p class=\"sub\">Artículo 13 del Reglamento aprobado por el Real Decreto 1007/2023 y artículo 15 de la Orden HAC/1177/2024.</p>");
        sb.Append("<h2>1. Datos del sistema informático y de la entidad productora</h2><table>");
        sb.Append(Fila("a", "Nombre del sistema informático", H(d.NombreSistema)));
        sb.Append(Fila("b", "Código identificador del sistema", H(d.IdSistema)));
        sb.Append(Fila("c", "Identificador completo de la versión", H(d.Version)));
        sb.Append(Fila("d", "Componentes y funcionalidades", componentes));
        sb.Append(Fila("e", "Solo puede funcionar como VERI*FACTU", d.SoloVeriFactu ? "S - Sí" : "N - No"));
        sb.Append(Fila("f", "Permite su uso por varios obligados tributarios, o por un mismo usuario para varios", d.MultiOt ? "S - Sí" : "N - No"));
        sb.Append(Fila("g", "Tipos de firma de los registros de facturación y de evento",
            "No se firman electrónicamente: el sistema solo funciona como VERI*FACTU, y cada registro se remite a la AEAT en el momento de expedir la " +
            "factura mediante una conexión autenticada con certificado electrónico cualificado, con lo que queda firmado. " +
            "Al funcionar solo como VERI*FACTU no lleva registro de eventos."));
        sb.Append(Fila("h", "Razón social de la entidad productora", H(d.Productor)));
        sb.Append(Fila("i", "NIF de la entidad productora", H(d.NifProductor)));
        sb.Append(Fila("j", "Dirección postal completa de contacto", H(d.Direccion)));
        sb.Append(Fila("k", "Declaración",
            $"{H(d.Productor)}, como entidad productora, declara que el sistema informático {H(d.NombreSistema)}, en la versión indicada, cumple lo dispuesto en " +
            "el artículo 29.2.j) de la Ley 58/2003, de 17 de diciembre, General Tributaria, en el Reglamento que establece los requisitos que deben adoptar los " +
            "sistemas y programas informáticos o electrónicos que soporten los procesos de facturación de empresarios y profesionales, aprobado por el Real " +
            "Decreto 1007/2023, de 5 de diciembre, en la Orden HAC/1177/2024, de 17 de octubre, y en las especificaciones publicadas en la sede electrónica " +
            "de la Agencia Estatal de Administración Tributaria que la completan."));
        sb.Append(Fila("l", "Fecha y lugar de suscripción", $"{H(fecha)}, {H(d.Lugar)}"));
        sb.Append("</table>");
        sb.Append("<h2>Anexo</h2><table>");
        var contacto = new[] { d.Telefono is { } t ? $"Teléfono: {H(t)}" : null, d.Email is { } e ? $"Correo electrónico: {H(e)}" : null }.Where(x => x is not null).ToList();
        sb.Append(Fila("2.a", "Otras formas de contacto", contacto.Count > 0 ? string.Join("<br>", contacto) : "La dirección postal del apartado 1.j)."));
        sb.Append(Fila("2.b", "Direcciones de internet", "No tiene: es un programa de uso propio de la entidad productora, que conserva en su domicilio el histórico de declaraciones de cada versión."));
        sb.Append(Fila("2.c", "Cómo se cumplen las especificaciones",
            "Integridad e inalterabilidad: una factura expedida no se modifica ni se borra; se corrige con una factura rectificativa que identifica la rectificada. " +
            "Trazabilidad: cada registro de alta lleva la huella SHA-256 del anterior del mismo obligado, y la cadena se guarda en una carpeta común a todos los puestos, " +
            "con un bloqueo que impide dos envíos a la vez. Conservación y accesibilidad: el XML enviado y la respuesta de la AEAT, con su CSV, se guardan en la base de " +
            "datos junto a la factura. Remisión: el registro se envía a la AEAT al expedir la factura; si la comunicación falla, se reenvía el mismo registro, sin generar " +
            "otro. La factura impresa lleva el código QR y la leyenda «VERI*FACTU» solo cuando la AEAT ha aceptado el registro."));
        sb.Append("</table>");
        sb.Append($"<p class=\"firma\">En {H(d.Lugar)}, a {H(fecha)}.<br><br><br>Firmado: {H(d.Productor)} (NIF {H(d.NifProductor)})</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }
}

/// <summary>
/// Acción «Declaración responsable de VeriFactu…» de Parámetros y tablas › Configuración general, apartado VeriFactu
/// (facturacion/verifactu/paso-a-produccion 2026-12-04): genera el PDF de la versión instalada, lo guarda en la carpeta de datos de
/// VeriFactu (subcarpeta «Declaraciones», uno por versión) y lo abre.
/// </summary>
public static class AccionDeclaracionResponsable
{
    public const string Clave = "declaracion";

    public static void Conectar(ProveedorTablaAccess general, ServicioDeclaracionResponsable servicio, Func<string, byte[]> htmlAPdf, Action<string> abrir)
    {
        general.AccionesExtra = [.. general.AccionesExtra,
            new AccionMantenimiento(Clave, "Declaración responsable…",
                "Genera en PDF la declaración responsable del sistema informático de facturación (RD 1007/2023) con los datos de la identificación del sistema " +
                "y del productor, la guarda en la carpeta de datos de VeriFactu y la abre. Guarda antes los cambios.", Modifica: false)];
        var anterior = general.EjecutarAccion;
        general.EjecutarAccion = async (accion, r, c) =>
        {
            if (accion != Clave)
                return anterior is not null ? await anterior(accion, r, c)
                    : Resultado<ResultadoAccion>.Fallo(ServicioMantenimiento.AccionDesconocida(accion, general.Titulo));
            var datos = await servicio.LeerAsync();
            if (!datos.EsCorrecto) return Resultado<ResultadoAccion>.Fallo(datos.Errores);
            var carpetaDatos = r.Texto("RutaDatosVeriFactu");
            var carpeta = string.IsNullOrWhiteSpace(carpetaDatos) || !Path.IsPathFullyQualified(carpetaDatos.Trim())
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ProContaVF", "Declaraciones")
                : Path.Combine(carpetaDatos.Trim(), "Declaraciones");
            var ruta = Path.Combine(carpeta, ServicioDeclaracionResponsable.NombreFichero(datos.Valor!));
            try
            {
                var pdf = htmlAPdf(ServicioDeclaracionResponsable.Html(datos.Valor!));
                Directory.CreateDirectory(carpeta);
                await File.WriteAllBytesAsync(ruta, pdf);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                return Resultado<ResultadoAccion>.Fallo(ErrorDeExcepcion.Explicar(ex, "Declaracion.NoGuardada", $"No he podido guardar la declaración responsable en {carpeta}.",
                    ex is InvalidOperationException ? "No he podido convertir la declaración a PDF." : "No he podido escribir el fichero en esa carpeta.",
                    "Comprueba que la carpeta de datos de VeriFactu existe y se puede escribir, y que el PDF no está abierto en otro programa; luego vuelve a pulsar la acción.",
                    "Declaración responsable de VeriFactu"));
            }
            abrir(ruta);
            return Resultado<ResultadoAccion>.Correcto(new ResultadoAccion($"Declaración responsable de {datos.Valor!.NombreSistema} {datos.Valor.Version} guardada en {ruta}."));
        };
    }
}
