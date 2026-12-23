using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ProConta.Datos.Persistencia;
using ProConta.Documentos;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Dividendos;

/// <summary>Un socio en la lista de asistentes de la junta ordinaria: NIF, nombre y grado de participación.</summary>
public sealed record SocioJunta(string Nombre, string? Nif, decimal Participacion, string? CargoJunta);

/// <summary>
/// Las cuentas anuales formuladas que aprueba la junta (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria 2026-12-23 Q2 a): el PDF
/// del que salen el número de hojas y la huella SHA-256 (en base64, como la de la legalización) y la fecha en que se guardó, que se propone como
/// fecha de formulación.
/// </summary>
/// <param name="Ruta">Fichero del PDF.</param>
/// <param name="Titulo">Título del documento en el gestor, o el nombre del fichero si se ha elegido a mano.</param>
/// <param name="Hojas">Páginas del PDF (null si no se ha podido leer).</param>
/// <param name="Huella">SHA-256 del PDF en base64.</param>
/// <param name="Fecha">Fecha del documento en el gestor (null si se ha elegido a mano).</param>
/// <param name="Borrador">El PDF se generó con errores del Registro («borrador con errores»).</param>
public sealed record CuentasFormuladas(string Ruta, string Titulo, int? Hojas, string Huella, DateTime? Fecha, bool Borrador = false);

/// <summary>Lo que pide el diálogo del acta: fecha y hora de la junta, fecha de formulación y las cuentas formuladas (null: sin hojas ni huella).</summary>
public sealed record PeticionActaJunta(DateTime Fecha, string Hora, DateTime Formulacion, CuentasFormuladas? Cuentas);

/// <summary>Una línea de la base de reparto o de la distribución del resultado en el acta.</summary>
public sealed record LineaReparto(string Concepto, decimal Importe);

/// <summary>Todo lo que lleva el acta de la junta general ordinaria (cuentas anuales, gestión del administrador y aplicación del resultado).</summary>
public sealed record DatosActaJunta(string Sociedad, string Cif, string? Municipio, string? Provincia, DateTime Fecha, string Hora, int EjercicioCuentas, DateTime Formulacion,
    CuentasFormuladas? Cuentas, AplicacionGuardada Aplicacion, IReadOnlyList<SocioJunta> Socios, AdministradorActa? Administrador, string Presidente, string Secretario,
    IReadOnlyList<string> Avisos)
{
    public string CargoAdministrador => Administrador?.Cargo is { Length: > 0 } c ? c : "Administrador único";
}

/// <summary>Estado del acta de la junta ordinaria del ejercicio de trabajo: su documento, el fichero vigente y su fecha.</summary>
public sealed record ActaJunta(EstadoActa Estado, int? IdDocumento, string? RutaVigente, DateTime? Fecha)
{
    public static ActaJunta Ninguna { get; } = new(EstadoActa.SinGenerar, null, null, null);

    public string Texto => Estado switch { EstadoActa.Firmada => "Firmada", EstadoActa.PendienteFirma => "Pendiente de firma", _ => "Sin generar" };
}

/// <summary>
/// Acta de la Junta General Ordinaria y Universal de Socios que aprueba las cuentas anuales, la gestión del administrador y la aplicación del
/// resultado (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria), con el texto del acta que la sociedad usaba hasta ahora: lista de
/// asistentes (socios con NIF y grado de participación y el administrador), presidente y secretario, orden del día, los tres acuerdos (las cuentas
/// formuladas con su fecha, sus hojas y su huella, y la base de reparto y la distribución de la aplicación grabada), y las firmas. Se genera en
/// HTML y la interfaz lo pasa a PDF con el motor de informes, como el acta de dividendos.
/// </summary>
public static class ActaJuntaOrdinaria
{
    /// <summary>Origen del documento en el gestor: identifica el acta de la junta ordinaria de cada ejercicio de trabajo.</summary>
    public const string Origen = "JUNTA_ORDINARIA";

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>Nombre del fichero: «ActaJuntaOrdinaria&lt;sociedad&gt;&lt;aaaammdd&gt;.pdf», como el del acta de dividendos.</summary>
    public static string NombreFichero(string sociedad, DateTime fecha) =>
        "ActaJuntaOrdinaria" + ActaDividendos.NombreFichero(sociedad, fecha)["ActaDividendos".Length..];

    /// <summary>Título del documento: «Acta de la junta general ordinaria 30-06-2026 · cuentas 2025».</summary>
    public static string Titulo(DateTime fecha, int ejercicioCuentas) =>
        $"Acta de la junta general ordinaria {fecha:dd-MM-yyyy} · cuentas {ejercicioCuentas.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Huella SHA-256 en base64, como la que el acta cita de las cuentas formuladas.</summary>
    public static string HuellaBase64(byte[] contenido) => Convert.ToBase64String(SHA256.HashData(contenido));

    /// <summary>Fecha propuesta para la junta: la de la aplicación grabada, que es la de la junta que la aprueba.</summary>
    public static DateTime FechaPropuesta(AplicacionGuardada aplicacion) => aplicacion.Fecha.Date;

    /// <summary>Fecha de formulación propuesta: la del PDF de las cuentas en el gestor o, sin él, el 31/03 del ejercicio de trabajo (fin del plazo, art. 253 LSC).</summary>
    public static DateTime FormulacionPropuesta(CuentasFormuladas? cuentas, int ejercicioTrabajo) =>
        cuentas?.Fecha?.Date is DateTime f && f.Year == ejercicioTrabajo ? f : new DateTime(ejercicioTrabajo, 3, 31);

    /// <summary>
    /// Base de reparto: el resultado del ejercicio («Pérdidas y ganancias», negativo si es pérdida). Distribución: con pérdida, todo a resultados
    /// negativos de ejercicios anteriores; con beneficio, la compensación de pérdidas, la reserva legal, los dividendos (brutos) y las voluntarias de
    /// la aplicación grabada, sin las líneas a cero. La distribución suma siempre la base.
    /// </summary>
    public static (IReadOnlyList<LineaReparto> Base, IReadOnlyList<LineaReparto> Distribucion) Reparto(AplicacionGuardada a)
    {
        ArgumentNullException.ThrowIfNull(a);
        IReadOnlyList<LineaReparto> base_ = [new("Pérdidas y ganancias", a.Resultado)];
        if (a.Resultado < 0m) return (base_, [new("A resultados negativos de ejercicios anteriores", a.Resultado)]);
        var d = new List<LineaReparto>();
        if (a.Compensacion != 0m) d.Add(new("A compensación de resultados negativos de ejercicios anteriores", a.Compensacion));
        if (a.ReservaLegal != 0m) d.Add(new("A reserva legal", a.ReservaLegal));
        if (a.Dividendos != 0m) d.Add(new("A dividendos", a.Dividendos));
        if (a.Voluntarias != 0m || d.Count == 0) d.Add(new("A reservas voluntarias", a.Voluntarias));
        return (base_, d);
    }

    /// <summary>
    /// Avisos de las fechas y de las cuentas, sin impedir generarla: junta anterior a la formulación, formulación fuera de los tres meses
    /// (art. 253 LSC), junta en otro día que la aplicación grabada, cuentas sin PDF o en borrador y PDF que no se ha podido leer.
    /// </summary>
    public static IReadOnlyList<string> AvisosFechas(PeticionActaJunta p, AplicacionGuardada a, int ejercicioCuentas)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(a);
        var avisos = new List<string>();
        var limite = new DateTime(ejercicioCuentas + 1, 3, 31);
        if (p.Fecha.Date < p.Formulacion.Date)
            avisos.Add($"La junta ({F(p.Fecha)}) es anterior a la formulación de las cuentas ({F(p.Formulacion)}): la junta solo puede aprobar cuentas ya formuladas. Revisa las dos fechas.");
        if (p.Formulacion.Date <= new DateTime(ejercicioCuentas, 12, 31))
            avisos.Add($"La fecha de formulación ({F(p.Formulacion)}) no es posterior al cierre del ejercicio {ejercicioCuentas}: las cuentas se formulan después del 31/12.");
        else if (p.Formulacion.Date > limite)
            avisos.Add($"Las cuentas se formulan como tarde el {F(limite)} (tres meses tras el cierre, art. 253 de la Ley de Sociedades de Capital) y la fecha de formulación es el {F(p.Formulacion)}.");
        if (p.Fecha.Date != a.Fecha.Date)
            avisos.Add($"La aplicación del resultado está grabada con fecha {F(a.Fecha)}, la de la junta que la aprueba, y el acta es del {F(p.Fecha)}. " +
                "Si la junta es otro día, repite la aplicación con esa fecha para que coincidan.");
        if (p.Cuentas is null)
            avisos.Add($"No hay PDF de las cuentas anuales de {ejercicioCuentas}: el acta sale sin el número de hojas ni la huella. Genéralo en Fin de ejercicio › Cuentas anuales › «Generar PDF…», o elige el PDF en este diálogo.");
        else
        {
            if (p.Cuentas.Borrador) avisos.Add($"El PDF de las cuentas ({p.Cuentas.Titulo}) se generó como borrador con errores: corrígelos y vuelve a generarlo antes de la junta.");
            if (p.Cuentas.Hojas is null) avisos.Add($"No he podido contar las páginas de {Path.GetFileName(p.Cuentas.Ruta)}: el acta sale sin el número de hojas.");
        }
        return avisos;
    }

    private static string F(DateTime d) => d.ToString("dd/MM/yyyy", Es);
    private static string N(decimal v) => v.ToString("#,##0.00", Es);
    private static string H(string? s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
    private static string M(string? s) => H((s ?? "").Trim().ToUpper(Es));
    private static string FechaLarga(DateTime d) => d.ToString("d 'de' MMMM 'de' yyyy", Es);

    public static string Html(DatosActaJunta d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var sb = new StringBuilder();
        var cargo = d.CargoAdministrador;
        var anio = d.EjercicioCuentas.ToString(CultureInfo.InvariantCulture);
        sb.Append("""
            <!DOCTYPE html><html lang="es"><head><meta charset="utf-8"><title>Acta de la junta general ordinaria</title>
            <style type="text/css" media="print">@page { size: 210mm 297mm; margin: 22mm 22mm 20mm 22mm; } body { margin: 0; }</style>
            <style>
            body { font-family: "Times New Roman", Times, serif; font-size: 11.5pt; line-height: 1.45; color: #000; }
            h1 { font-size: 13pt; text-align: center; margin: 0; } h2 { font-size: 12pt; text-align: center; margin: 2pt 0 0 0; }
            .cif { text-align: center; margin: 2pt 0 18pt 0; } p { text-align: justify; margin: 0 0 9pt 0; }
            .titulo { text-align: center; font-weight: bold; text-decoration: underline; margin: 14pt 0 8pt 0; }
            .seccion { font-weight: bold; margin: 12pt 0 6pt 0; }
            table.socios { border-collapse: collapse; margin: 0 0 10pt 0; width: 100%; } table.socios th { text-align: left; border-bottom: 0.6pt solid #000; padding: 2pt 8pt 2pt 0; }
            table.socios td { padding: 2pt 8pt 2pt 0; } table.socios .n { text-align: right; white-space: nowrap; }
            table.reparto { border-collapse: collapse; width: 70%; margin: 6pt auto 12pt auto; }
            table.reparto th { text-align: left; border-bottom: 0.6pt solid #000; padding: 3pt 5pt; } table.reparto th.n, table.reparto td.n { text-align: right; white-space: nowrap; }
            table.reparto td { padding: 2pt 5pt; } table.reparto tr.t td { font-weight: bold; border-top: 0.6pt solid #000; }
            .punto { font-weight: bold; margin: 10pt 0 4pt 0; }
            .huella { font-family: Consolas, "Courier New", monospace; font-size: 10pt; word-break: break-all; }
            table.firmas { width: 100%; margin-top: 36pt; } table.firmas td { width: 50%; text-align: center; vertical-align: top; padding-top: 40pt; }
            </style></head><body>
            """);
        sb.Append($"<h1>ACTA DE JUNTA GENERAL ORDINARIA Y UNIVERSAL DE SOCIOS DE LA SOCIEDAD</h1><h2>{M(d.Sociedad)}</h2><div class=\"cif\">(CIF.: {H(FormatoCif(d.Cif))})</div>");
        var lugar = string.IsNullOrWhiteSpace(d.Municipio) ? "" : $"En {M(d.Municipio)}" + (string.IsNullOrWhiteSpace(d.Provincia) ? "" : $" ({H(d.Provincia!.Trim())})") + ", a";
        sb.Append($"<p>{(lugar.Length > 0 ? lugar : "A")} las {H(ActaDividendos.Hora(d.Hora))} horas del día {H(FechaLarga(d.Fecha))}, se reúnen en el domicilio social los socios propietarios del " +
            $"íntegro capital social de la Compañía mercantil {M(d.Sociedad)}, y, al amparo de lo previsto en el artículo 178 de la Ley de Sociedades de Capital, acuerdan por unanimidad " +
            "constituirse en Junta General Ordinaria de Socios con carácter universal, con la asistencia de todos los que seguidamente se detallan y firman la siguiente:</p>");
        sb.Append("<div class=\"titulo\">LISTA DE ASISTENTES</div><div class=\"seccion\">A) SOCIOS:</div>");
        sb.Append("<table class=\"socios\"><tr><th>NIF</th><th>APELLIDOS Y NOMBRE / RAZÓN SOCIAL</th><th class=\"n\">GRADO PARTICIPACIÓN</th></tr>");
        foreach (var s in d.Socios)
            sb.Append($"<tr><td>{H(s.Nif?.Trim())}</td><td>{M(s.Nombre)}</td><td class=\"n\">{H(s.Participacion.ToString("0.000", Es))}</td></tr>");
        sb.Append("</table>");
        sb.Append($"<div class=\"seccion\">B) {M(cargo)}:</div>");
        sb.Append(d.Administrador is { } adm
            ? $"<p>{M(adm.Nombre)}, {H(cargo)}.</p>"
            : "<p>[Falta el administrador: márcalo en la ficha de su tercero, Roles › Empleado › «Administrador de la sociedad»]</p>");
        sb.Append($"<p>Actúan como Presidente {M(d.Presidente)} y como Secretario {M(d.Secretario)}, quienes, presentes en este acto, aceptan el cargo para el que han sido propuestos " +
            "y tratar los asuntos señalados en el siguiente:</p>");
        sb.Append("<div class=\"titulo\">ORDEN DEL DÍA</div>");
        sb.Append($"<p><b>Primero.-</b> Examen y aprobación, en su caso, de las Cuentas Anuales (Balance, Cuenta de Pérdidas y Ganancias y Memoria) correspondientes al ejercicio {anio} " +
            "y Propuesta de aplicación del resultado.</p>");
        sb.Append($"<p><b>Segundo.-</b> Aprobación de la gestión realizada por el {H(cargo.ToLower(Es))} de la sociedad.</p>");
        sb.Append("<p><b>Tercero.-</b> Delegación de facultades.</p>");
        sb.Append("<p>El Presidente declara válidamente constituida la presente Junta General y Universal de socios al concurrir el 100% del capital social y la totalidad de los socios, " +
            $"todos ellos con derecho a voto. Asimismo asiste a la presente reunión el {H(cargo.ToLower(Es))} de la sociedad.</p>");
        sb.Append("<p>Abierta la sesión por el Presidente, se procede a la deliberación de los asuntos señalados en el Orden del Día tras lo cual se toman por unanimidad los siguientes:</p>");
        sb.Append("<div class=\"titulo\">ACUERDOS</div>");
        sb.Append($"<div class=\"punto\">PRIMERO.- Examen y aprobación, en su caso, de las Cuentas Anuales (Balance, Cuenta de Pérdidas y Ganancias y Memoria) correspondientes al ejercicio {anio}, " +
            "y Propuesta de aplicación del resultado.</div>");
        var formulacion = H(FechaLarga(d.Formulacion));
        sb.Append("<p>Previa una detallada deliberación, se aprueban por unanimidad las Cuentas Anuales (Balance, Cuenta de Pérdidas y Ganancias y Memoria) de la Sociedad correspondientes " +
            $"al ejercicio social cerrado el 31 de diciembre de {anio}, formuladas por el {H(cargo.ToLower(Es))} de la compañía en fecha {formulacion}.</p>");
        var hojas = d.Cuentas?.Hojas is int n ? $", extendidas en {n.ToString(CultureInfo.InvariantCulture)} {(n == 1 ? "hoja" : "hojas")}," : "";
        sb.Append($"<p>Las referidas cuentas han sido formuladas y firmadas por el {H(cargo.ToLower(Es))} de la sociedad en fecha {formulacion}{hojas} cuyos ejemplares se adjuntan en soporte digital" +
            (d.Cuentas is { Huella.Length: > 0 } c ? $" con la huella digital (SHA-256) <span class=\"huella\">{H(c.Huella)}</span>." : ".") + "</p>");
        sb.Append("<p>La sociedad puede formular las cuentas de forma abreviada y no está obligada a someter sus cuentas a verificación de auditor ni a elaborar el Informe de Gestión de " +
            "conformidad con los artículos 257, 258, y del 261 al 263 de la Ley de Sociedades de Capital.</p>");
        sb.Append("<p>En base a las Cuentas Anuales formuladas, se aprueba la propuesta de aplicación del resultado de la Sociedad en el ejercicio de referencia, conforme a lo siguiente:</p>");
        var (base_, distribucion) = Reparto(d.Aplicacion);
        Tabla(sb, "BASE DE REPARTO", anio, base_, "Total");
        Tabla(sb, "DISTRIBUCIÓN", anio, distribucion, "Total distribuido");
        sb.Append($"<div class=\"punto\">SEGUNDO.- Aprobación de la gestión realizada por el {H(cargo.ToLower(Es))} de la sociedad.</div>");
        sb.Append($"<p>Se aprueba por unanimidad la gestión realizada por el {H(cargo.ToLower(Es))} de la sociedad, a quien se le agradece la labor desarrollada.</p>");
        sb.Append("<div class=\"punto\">TERCERO.- Delegación de facultades para la elevación a público de los acuerdos adoptados.</div>");
        sb.Append($"<p>Se acuerda por unanimidad facultar al {H(cargo.ToLower(Es))} de la Sociedad para que, si fuese menester, en nombre y representación de la Sociedad, pueda otorgar " +
            "cuantos documentos públicos o privados, incluso de subsanación y rectificación en sus términos más amplios, sean necesarios para elevar a público los acuerdos adoptados, " +
            "quedando habilitado para realizar cuantas gestiones fueran necesarias para la validez de los presentes acuerdos y su inscripción, total o parcial, cuando proceda, en los " +
            "registros públicos correspondientes.</p>");
        sb.Append("<p>Y no habiendo más asuntos que tratar, se levanta la sesión en el día de la fecha, y de ella la presente Acta que, leída, es aprobada por unanimidad, y firmada " +
            "por el Secretario con el Visto Bueno del Sr. Presidente de la Junta.</p>");
        sb.Append($"<table class=\"firmas\"><tr><td>Vº Bº EL PRESIDENTE<br><br><br><br>{M(d.Presidente)}</td><td>EL SECRETARIO<br><br><br><br>{M(d.Secretario)}</td></tr></table>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static void Tabla(StringBuilder sb, string titulo, string anio, IReadOnlyList<LineaReparto> lineas, string total)
    {
        sb.Append($"<table class=\"reparto\"><tr><th>{H(titulo)}</th><th class=\"n\">{H(anio)}</th></tr>");
        foreach (var l in lineas) sb.Append($"<tr><td>{H(l.Concepto)}</td><td class=\"n\">{H(N(l.Importe))}</td></tr>");
        sb.Append($"<tr class=\"t\"><td>{H(total)}</td><td class=\"n\">{H(N(lineas.Sum(l => l.Importe)))}</td></tr></table>");
    }

    /// <summary>«B62344502» → «B-62344502», como en el acta de dividendos.</summary>
    private static string FormatoCif(string cif)
    {
        var c = (cif ?? "").Trim().ToUpperInvariant();
        return c.Length == 9 && char.IsLetter(c[0]) && c[1] != '-' ? $"{c[0]}-{c[1..]}" : c;
    }
}

/// <summary>
/// Lee y guarda el acta de la junta ordinaria del ejercicio de trabajo (contabilidad/procesos/aplicacion-resultado/acta-junta-ordinaria): las
/// cuentas formuladas del ejercicio anterior en el gestor documental, la aplicación grabada (sin ella no hay acta, Q3 a), la empresa con su
/// domicilio fiscal, los socios con su NIF y su cargo en la junta y el administrador. Guarda el PDF en «&lt;año de la junta&gt;\Actas» como Acta
/// (origen <see cref="ActaJuntaOrdinaria.Origen"/>) con la fecha de la junta, vinculado a los dos ejercicios y a la empresa, para que entre en el
/// libro de actas; generarla otra vez es una versión nueva del mismo documento.
/// </summary>
/// <param name="contarPaginas">Cuenta las páginas de un PDF (null si no se puede leer).</param>
public sealed class ServicioActaJunta(IBaseDatos bd, ServicioAplicacionResultado aplicacion, Func<byte[], int?> contarPaginas)
{
    private const string TipoActa = "ACTA";

    /// <summary>
    /// Las cuentas anuales del ejercicio anterior en el gestor documental: el PDF más reciente de «Cuentas anuales &lt;año&gt;» (el de «Generar PDF…»
    /// de Cuentas anuales, no los ficheros para D2 ni los libros de legalización) cuyo fichero está en disco; null si no hay.
    /// </summary>
    public async Task<CuentasFormuladas?> CuentasAsync(ContextoSociedadEjercicio ctx)
    {
        var anio = ctx.Ejercicio - 1;
        var titulo = $"Cuentas anuales {anio.ToString(CultureInfo.InvariantCulture)}";
        var documentos = new ServicioDocumentos(bd, "");
        var candidatas = (await documentos.ListarAsync(ctx.IdSociedad, EstadosDocumento.Archivado))
            .Where(d => string.Equals(d.Tipo, "INFORME_CONTABLE", StringComparison.OrdinalIgnoreCase) && d.Vigente is not null
                        && (d.Titulo.Trim().Equals(titulo, StringComparison.OrdinalIgnoreCase) || d.Titulo.Trim().StartsWith(titulo + " (", StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(d => d.Vigente!.FechaAlta).ThenByDescending(d => d.IdDocumento);
        foreach (var d in candidatas)
        {
            var ruta = Completa(d.Vigente!.RutaCompleta);
            if (!File.Exists(ruta)) continue;
            var c = await DeFicheroAsync(ruta, d.Titulo.Trim());
            if (c is not null) return c with { Fecha = d.FechaDocumento ?? d.Vigente.FechaAlta.Date, Borrador = d.Titulo.Contains("borrador", StringComparison.OrdinalIgnoreCase) };
        }
        return null;
    }

    /// <summary>Las cuentas formuladas a partir de un PDF elegido a mano (las que hizo la gestoría, por ejemplo); null si no se puede leer.</summary>
    public async Task<CuentasFormuladas?> DeFicheroAsync(string ruta, string? titulo = null)
    {
        byte[] contenido;
        try { contenido = await File.ReadAllBytesAsync(ruta); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        int? hojas;
        try { hojas = contarPaginas(contenido); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { hojas = null; }
        return new CuentasFormuladas(ruta, titulo ?? Path.GetFileName(ruta), hojas, ActaJuntaOrdinaria.HuellaBase64(contenido), null);
    }

    /// <summary>
    /// Por qué no se puede generar el acta con la aplicación como está (Q3 a): sin grabar o desactualizada; null si se puede. El acta copia sus
    /// importes, así que el acta y la contabilidad dicen siempre lo mismo.
    /// </summary>
    public static Error? Bloqueo(SituacionAplicacion situacion, int ejercicioTrabajo)
    {
        ArgumentNullException.ThrowIfNull(situacion);
        var anio = ejercicioTrabajo - 1;
        var registro = $"Acta de la junta ordinaria de {ejercicioTrabajo} (cuentas {anio})";
        if (situacion.Guardada is null)
            return new Error("ActaJunta.SinAplicacion", $"La aplicación del resultado de {anio} aún no está grabada.", registro,
                "El acta copia la base de reparto y la distribución del asiento de la aplicación, así que tiene que estar confirmada antes.",
                "Revisa la propuesta en la pantalla Aplicación del resultado, pon la fecha de la junta y pulsa «Confirmar la aplicación»; después vuelve a generar el acta.");
        if (situacion.Estado == EstadoAplicacion.Desactualizada)
            return new Error("ActaJunta.AplicacionDesactualizada", $"La aplicación del resultado de {anio} está desactualizada.", registro,
                $"El acta diría unos importes que ya no son los de la contabilidad: {situacion.Motivo}",
                "Pulsa «Repetir la aplicación» con su motivo en la pantalla Aplicación del resultado y vuelve a generar el acta.");
        return null;
    }

    /// <summary>
    /// Datos del acta. Falla, con qué hacer, si la aplicación del resultado del ejercicio anterior no está grabada o hay que repetirla (el acta
    /// copia sus importes, Q3 a) o si la fecha de la junta no cae en el ejercicio de trabajo. Avisa de lo que falta en las fichas y de las fechas.
    /// </summary>
    public async Task<Resultado<DatosActaJunta>> DatosAsync(ContextoSociedadEjercicio ctx, PeticionActaJunta p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var anio = ctx.Ejercicio - 1;
        var registro = $"Acta de la junta ordinaria de {ctx.Ejercicio} (cuentas {anio})";
        var situacion = await aplicacion.SituacionAsync(ctx);
        if (Bloqueo(situacion, ctx.Ejercicio) is { } bloqueo) return Resultado<DatosActaJunta>.Fallo(bloqueo);
        var g = situacion.Guardada!;
        if (p.Fecha.Year != ctx.Ejercicio)
            return Resultado<DatosActaJunta>.Fallo(new Error("ActaJunta.Fecha", $"La fecha de la junta ({p.Fecha:dd/MM/yyyy}) no es de {ctx.Ejercicio}.", registro,
                $"La junta que aprueba las cuentas de {anio} se celebra en {ctx.Ejercicio}, el ejercicio en que se aplica el resultado.", $"Escribe una fecha de {ctx.Ejercicio}."));

        return Resultado<DatosActaJunta>.Correcto(await bd.EjecutarAsync(async s =>
        {
            var avisos = new List<string>(ActaJuntaOrdinaria.AvisosFechas(p, g, anio));
            var esquema = s.LeerEsquema();
            var conDomicilio = esquema.ExisteColumna("Sociedades", "PoblacionFiscal");
            var conProvincia = esquema.ExisteColumna("Sociedades", "ProvinciaFiscal");
            var soc = await s.ConsultarPrimeroAsync(
                $"SELECT Nombre, CIF{(conDomicilio ? ", PoblacionFiscal" : "")}{(conProvincia ? ", ProvinciaFiscal" : "")} FROM Sociedades WHERE IdSociedad = ?",
                f => (Nombre: (f.Texto("Nombre") ?? "").Trim(), Cif: (f.Texto("CIF") ?? "").Trim(), Poblacion: conDomicilio ? f.Texto("PoblacionFiscal")?.Trim() : null,
                    Provincia: conProvincia ? f.Texto("ProvinciaFiscal")?.Trim() : null), ctx.IdSociedad);
            if (string.IsNullOrWhiteSpace(soc.Poblacion))
                avisos.Add("Falta la población del domicilio fiscal de la empresa (Parámetros y tablas › Empresas): el acta sale sin el lugar de la junta.");

            var socios = await s.ConsultarAsync(
                "SELECT t.Nombre, t.NIF, ss.Participacion, ss.CargoJunta " +
                "FROM (SociosSociedad AS ss INNER JOIN Socios AS so ON ss.IdSocio = so.IdSocio) INNER JOIN Terceros AS t ON so.IdTercero = t.IdTercero " +
                "WHERE ss.IdSociedad = ? AND ss.Activo = True ORDER BY t.Nombre",
                f => new SocioJunta((f.Texto("Nombre") ?? "").Trim(), f.Texto("NIF")?.Trim(), f.DecimalNulo("Participacion") ?? 0m, f.Texto("CargoJunta")?.Trim().ToUpperInvariant()),
                ctx.IdSociedad);
            if (socios.Count == 0) avisos.Add("La empresa no tiene socios activos: da el rol Socio a sus terceros (ficha › Roles › Socio) con su % de participación.");
            foreach (var x in socios.Where(x => string.IsNullOrWhiteSpace(x.Nif))) avisos.Add($"{x.Nombre} no tiene NIF en su ficha: la lista de asistentes sale sin él.");
            var suma = socios.Sum(x => x.Participacion);
            if (socios.Count > 0 && suma != 100m)
                avisos.Add($"Los % de participación de los socios suman {suma.ToString("0.###", CultureInfo.GetCultureInfo("es-ES"))} y no 100: la junta universal es la del 100 % del capital. Revísalos en la ficha de cada socio.");

            var admin = await s.ConsultarPrimeroAsync(
                "SELECT t.Nombre, t.NIF, t.Direccion, t.Poblacion, es.CargoAdministrador, em.Nacionalidad, em.Profesion, em.EstadoCivil " +
                "FROM (EmpleadosSociedad AS es INNER JOIN Empleados AS em ON es.IdEmpleado = em.IdEmpleado) INNER JOIN Terceros AS t ON em.IdTercero = t.IdTercero " +
                "WHERE es.IdSociedad = ? AND es.Activo = True AND es.Administrador = True ORDER BY t.Nombre",
                f => new AdministradorActa((f.Texto("Nombre") ?? "").Trim(), string.IsNullOrWhiteSpace(f.Texto("CargoAdministrador")) ? "Administrador único" : f.Texto("CargoAdministrador")!.Trim(),
                    f.Texto("Nacionalidad"), f.Texto("Profesion"), f.Texto("EstadoCivil"), f.Texto("Direccion"), f.Texto("Poblacion"), f.Texto("NIF")), ctx.IdSociedad);
            if (admin is null) avisos.Add("No hay administrador: marca «Administrador de la sociedad» en la ficha de su tercero (Roles › Empleado).");

            // Presidente y secretario, como en el acta de dividendos: los socios con ese cargo; si falta, preside el administrador y es secretario otro socio.
            var presidente = socios.FirstOrDefault(x => x.CargoJunta == "PRESIDENTE")?.Nombre;
            var secretario = socios.FirstOrDefault(x => x.CargoJunta == "SECRETARIO")?.Nombre;
            if (presidente is null)
            {
                presidente = admin?.Nombre ?? socios.FirstOrDefault()?.Nombre ?? "";
                avisos.Add($"Ningún socio es presidente de la junta: preside {presidente}. Elígelo en la ficha del socio (Roles › Socio › Cargo en la junta).");
            }
            if (secretario is null)
            {
                var pr = presidente;
                secretario = socios.FirstOrDefault(x => !string.Equals(x.Nombre, pr, StringComparison.OrdinalIgnoreCase))?.Nombre ?? "";
                avisos.Add($"Ningún socio es secretario de la junta: actúa {secretario}. Elígelo en la ficha del socio (Roles › Socio › Cargo en la junta).");
            }
            return new DatosActaJunta(soc.Nombre, soc.Cif, soc.Poblacion, soc.Provincia, p.Fecha.Date, string.IsNullOrWhiteSpace(p.Hora) ? "11:00" : p.Hora.Trim(), anio,
                p.Formulacion.Date, p.Cuentas, g, socios, admin, presidente, secretario, avisos);
        }));
    }

    /// <summary>
    /// El acta de la junta ordinaria del ejercicio de trabajo: el documento de tipo Acta con origen <see cref="ActaJuntaOrdinaria.Origen"/> y ese
    /// ejercicio (el más reciente si hubiera varios). Firmada si su última versión tiene el motivo «Firmada».
    /// </summary>
    public async Task<ActaJunta> ActaAsync(ContextoSociedadEjercicio ctx)
    {
        var documentos = new ServicioDocumentos(bd, "");
        var doc = (await documentos.ListarAsync(ctx.IdSociedad, EstadosDocumento.Archivado))
            .Where(d => string.Equals(d.Tipo, TipoActa, StringComparison.OrdinalIgnoreCase) && string.Equals(d.Origen, ActaJuntaOrdinaria.Origen, StringComparison.OrdinalIgnoreCase)
                        && d.Ejercicio == ctx.Ejercicio)
            .OrderByDescending(d => d.IdDocumento).FirstOrDefault();
        if (doc is null) return ActaJunta.Ninguna;
        var vigente = (await documentos.VersionesAsync(doc.IdDocumento)).FirstOrDefault();
        var firmada = string.Equals(vigente?.Motivo?.Trim(), ServicioDocumentos.MotivoFirmada, StringComparison.OrdinalIgnoreCase);
        return new ActaJunta(firmada ? EstadoActa.Firmada : EstadoActa.PendienteFirma, doc.IdDocumento, vigente is null ? null : Completa(vigente.RutaCompleta), doc.FechaDocumento);
    }

    /// <summary>
    /// Guarda el PDF del acta por el gestor documental en «&lt;año de la junta&gt;\Actas\ActaJuntaOrdinaria&lt;empresa&gt;&lt;aaaammdd&gt;.pdf» como Acta con la
    /// fecha de la junta, vinculada al ejercicio de trabajo, al de las cuentas y a la empresa; si el ejercicio ya tiene acta de la junta ordinaria,
    /// es una versión nueva suya (y su fecha pasa a la nueva). Devuelve la ruta del fichero guardado.
    /// </summary>
    public async Task<Resultado<string>> GuardarAsync(ContextoSociedadEjercicio ctx, DatosActaJunta d, byte[] pdf, string operador)
    {
        ArgumentNullException.ThrowIfNull(d);
        var previa = (await ActaAsync(ctx)).IdDocumento;
        var documentos = new ServicioDocumentos(bd, operador);
        var r = await documentos.GuardarAsync(await SolicitudAsync(ctx, d.Fecha, d.Sociedad, Path.Combine(d.Fecha.Year.ToString(CultureInfo.InvariantCulture), "Actas"),
            ActaJuntaOrdinaria.NombreFichero(d.Sociedad, d.Fecha), "Acta generada", previa), pdf);
        return r.EsCorrecto ? Resultado<string>.Correcto(r.Valor.RutaCompleta) : Resultado<string>.Fallo(r.Errores);
    }

    /// <summary>
    /// «Adjuntar el acta firmada…»: el PDF escaneado se guarda como versión nueva del acta de la junta ordinaria del ejercicio, con el motivo
    /// «Firmada» y la misma fecha de junta, para que entre firmada en el libro de actas. Hace falta haberla generado antes; un acta hecha fuera
    /// del programa se sube con «Añadir acta…» de Legalización de libros.
    /// </summary>
    public async Task<Resultado<string>> AdjuntarFirmadaAsync(ContextoSociedadEjercicio ctx, string rutaPdf, string operador)
    {
        var registro = $"Acta de la junta ordinaria de {ctx.Ejercicio}";
        var acta = await ActaAsync(ctx);
        if (acta.IdDocumento is not int doc || acta.Fecha is not DateTime fecha)
            return Resultado<string>.Fallo(new Error("ActaJunta.SinActa", $"Aún no hay acta de la junta ordinaria de {ctx.Ejercicio} generada por el programa.", registro,
                "La copia firmada se guarda como versión del acta generada.",
                "Pulsa antes «Generar el acta…». Si el acta se hizo fuera del programa, súbela con «Añadir acta…» en Fin de ejercicio › Legalización de libros."));
        if (!File.Exists(rutaPdf))
            return Resultado<string>.Fallo(new Error("ActaJunta.SinFichero", $"No encuentro el fichero {rutaPdf}.", registro, "Se ha movido o borrado después de elegirlo, o la carpeta no está disponible.",
                "Vuelve a pulsar «Adjuntar el acta firmada…» y elige el PDF otra vez."));
        byte[] contenido;
        try { contenido = await File.ReadAllBytesAsync(rutaPdf); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Resultado<string>.Fallo(new Error("ActaJunta.NoLeido", $"No he podido leer {Path.GetFileName(rutaPdf)}.", registro,
                ex is UnauthorizedAccessException ? "No tienes permiso para leer ese fichero." : "Está abierto en otro programa o la carpeta no está disponible.",
                "Ciérralo en el otro programa (o cópialo a tu equipo) y vuelve a adjuntarlo."));
        }
        var documentos = new ServicioDocumentos(bd, operador);
        var vigente = (await documentos.VersionesAsync(doc)).FirstOrDefault();
        if (vigente is not null && vigente.Huella == RutasDocumentos.Huella(contenido))
            return Resultado<string>.Fallo(new Error("ActaJunta.MismaVersion", "Ese PDF es igual que la versión vigente del acta.", registro,
                "La copia firmada es el PDF escaneado (o firmado digitalmente) después de firmarla, distinto del generado.", "Elige el PDF con las firmas."));
        var sociedad = (await bd.EjecutarAsync(s => s.EscalarAsync("SELECT Nombre FROM Sociedades WHERE IdSociedad = ?", ctx.IdSociedad)) as string ?? ctx.IdSociedad).Trim();
        var carpeta = vigente is null ? Path.Combine(fecha.Year.ToString(CultureInfo.InvariantCulture), "Actas") : Path.GetDirectoryName(Completa(vigente.RutaCompleta))!;
        var nombre = Path.GetFileNameWithoutExtension(ActaJuntaOrdinaria.NombreFichero(sociedad, fecha)) + " firmada" + Path.GetExtension(rutaPdf).ToLowerInvariant();
        var r = await documentos.GuardarAsync(await SolicitudAsync(ctx, fecha, sociedad, carpeta, nombre, ServicioDocumentos.MotivoFirmada, doc), contenido);
        if (!r.EsCorrecto) return Resultado<string>.Fallo(r.Errores);
        if (r.Valor.YaExistia)
            return Resultado<string>.Fallo(new Error("ActaJunta.YaGuardada", "Ese PDF ya está guardado en el gestor documental.", registro,
                "Su contenido es el de otro documento o versión que ya existe.", "Elige el PDF con las firmas, o búscalo en Datos maestros › Documentos."));
        return Resultado<string>.Correcto(r.Valor.RutaCompleta);
    }

    private async Task<SolicitudDocumento> SolicitudAsync(ContextoSociedadEjercicio ctx, DateTime fecha, string sociedad, string carpeta, string nombre, string motivo, int? nuevaVersionDe)
    {
        var anio = ctx.Ejercicio - 1;
        var idCuentas = await bd.EjecutarAsync(s => ConsultaSocios.EjercicioAsync(s, ctx.IdSociedad, anio));
        var vinculos = new List<Vinculo>
        {
            new(TiposEntidad.Ejercicio, ctx.IdSociedadEjercicio, null, $"Ejercicio {ctx.Ejercicio.ToString(CultureInfo.InvariantCulture)}"),
        };
        if (idCuentas is int id) vinculos.Add(new(TiposEntidad.Ejercicio, id, null, $"Ejercicio {anio.ToString(CultureInfo.InvariantCulture)}"));
        vinculos.Add(ServicioDocumentos.Empresa(ctx.IdSociedad, sociedad));
        return new SolicitudDocumento(ctx.IdSociedad, TipoActa, ActaJuntaOrdinaria.Titulo(fecha, anio), carpeta, nombre, fecha.Date, ctx.Ejercicio, ActaJuntaOrdinaria.Origen,
            vinculos, NuevaVersionDe: nuevaVersionDe, Motivo: motivo, VersionSiMismoNombre: nuevaVersionDe is null);
    }

    /// <summary>Sin carpeta de documentos en la empresa, el gestor devuelve la ruta relativa: los productores guardan junto a la BD.</summary>
    private string Completa(string ruta) => Path.IsPathFullyQualified(ruta) ? ruta
        : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(bd.Ruta)) ?? Path.GetTempPath(), ruta);
}
