using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>Entorno de la AEAT al que va una empresa (VeriFactuConfiguracion.Entorno).</summary>
public enum EntornoVeriFactu { Pruebas, Produccion }

/// <summary>Los cinco resultados de un intento (facturacion/verifactu 2026-11-01 16:20), con su código en VeriFactuRespuestas.ResultCode.</summary>
public enum EstadoEnvioVeriFactu { Aceptado, AceptadoDuplicado, Rechazado, ErrorPrevioEnvio, ComunicacionDudosa }

public static class TextosVeriFactu
{
    public static string Codigo(EstadoEnvioVeriFactu e) => e switch
    {
        EstadoEnvioVeriFactu.Aceptado => "ACEPTADO",
        EstadoEnvioVeriFactu.AceptadoDuplicado => "ACEPTADO_DUPLICADO",
        EstadoEnvioVeriFactu.Rechazado => "RECHAZADO",
        EstadoEnvioVeriFactu.ErrorPrevioEnvio => "ERROR_PREVIO_ENVIO",
        _ => "COMUNICACION_DUDOSA",
    };

    public static EstadoEnvioVeriFactu? DeCodigo(string? codigo) => codigo?.Trim().ToUpperInvariant() switch
    {
        "ACEPTADO" => EstadoEnvioVeriFactu.Aceptado,
        "ACEPTADO_DUPLICADO" => EstadoEnvioVeriFactu.AceptadoDuplicado,
        "RECHAZADO" => EstadoEnvioVeriFactu.Rechazado,
        "ERROR_PREVIO_ENVIO" or "ERROR" => EstadoEnvioVeriFactu.ErrorPrevioEnvio,
        // Un intento que se quedó en PENDIENTE (el programa se cerró a mitad) se trata como dudoso: se reenvía el mismo registro.
        "COMUNICACION_DUDOSA" or "PENDIENTE" => EstadoEnvioVeriFactu.ComunicacionDudosa,
        _ => null,
    };

    /// <summary>
    /// Estado técnico del intento en VeriFactuEnvios.EstadoEnvio, con los valores que admite la regla de validación de la BD
    /// (facturacion/verifactu 2026-11-30 11:05): RESPONDIDO si la AEAT contestó (aceptada, duplicado o rechazo), ERROR si no salió nada,
    /// ENVIANDO si se transmitió sin respuesta clara. PENDIENTE es el intento recién registrado. El resultado va en VeriFactuRespuestas.ResultCode.
    /// </summary>
    public static string EstadoEnvio(EstadoEnvioVeriFactu e) => e switch
    {
        EstadoEnvioVeriFactu.ErrorPrevioEnvio => "ERROR",
        EstadoEnvioVeriFactu.ComunicacionDudosa => "ENVIANDO",
        _ => "RESPONDIDO",
    };

    /// <summary>Resultado de un intento guardado a partir de su estado técnico y su ResultCode; null si no se puede saber.</summary>
    public static EstadoEnvioVeriFactu? Resultado(string? estadoEnvio, string? resultCode) => estadoEnvio?.Trim().ToUpperInvariant() switch
    {
        "ERROR" => EstadoEnvioVeriFactu.ErrorPrevioEnvio,
        // Registrado y sin respuesta guardada (el programa se cerró a mitad) o transmitido sin respuesta clara: se reenvía el mismo registro.
        "PENDIENTE" or "GENERADO" or "ENVIANDO" => EstadoEnvioVeriFactu.ComunicacionDudosa,
        // Respondido con un código que no se entiende: se trata como dudoso, y el reenvío lo aclara (la AEAT contesta duplicado o lo acepta).
        "RESPONDIDO" => DeCodigo(resultCode) ?? EstadoEnvioVeriFactu.ComunicacionDudosa,
        _ => DeCodigo(estadoEnvio),
    };

    /// <summary>Estado del registro tal como lo admite VeriFactuRespuestas.EstadoRegistro (Correcto, AceptadoConErrores, Incorrecto); si no, null.</summary>
    public static string? EstadoRegistroBd(string? estado) =>
        new[] { "Correcto", "AceptadoConErrores", "Incorrecto" }.FirstOrDefault(v => string.Equals(v, estado?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Estado del registro duplicado tal como lo admite VeriFactuRespuestas.EstadoRegistroDuplicado (Correcta, AceptadaConErrores, Anulada); si no, null.</summary>
    public static string? EstadoDuplicadoBd(string? estado) =>
        new[] { "Correcta", "AceptadaConErrores", "Anulada" }.FirstOrDefault(v => string.Equals(v, estado?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Codigo(EntornoVeriFactu e) => e == EntornoVeriFactu.Produccion ? "PRODUCCION" : "PRUEBAS";

    public static EntornoVeriFactu Entorno(string? codigo) =>
        string.Equals(codigo?.Trim(), "PRODUCCION", StringComparison.OrdinalIgnoreCase) ? EntornoVeriFactu.Produccion : EntornoVeriFactu.Pruebas;

    public static bool EsAceptado(EstadoEnvioVeriFactu e) => e is EstadoEnvioVeriFactu.Aceptado or EstadoEnvioVeriFactu.AceptadoDuplicado;
}

/// <summary>Identificación del sistema informático que se declara en cada registro (Configuración general › Identificación del sistema).</summary>
public sealed record SistemaInformaticoVeriFactu(string NifProductor, string NombreProductor, string Nombre, string Id, string Version,
    string NumeroInstalacion, string SoloVeriFactu, string MultiOt, string IndicadorMultiplesOt);

/// <summary>Lo que necesita un intento: entorno, certificado ya cargado, carpeta de trabajo de la biblioteca e identificación del sistema.</summary>
public sealed record ConfiguracionEnvioVeriFactu(
    string IdSociedad,
    EntornoVeriFactu Entorno,
    X509Certificate2 Certificado,
    string CarpetaDatos,
    SistemaInformaticoVeriFactu Sistema,
    string AlgoritmoHuella = "01",
    string CodificacionHuella = "UTF-8",
    bool OmitirValidacionNif = false,
    bool OmitirValidacionVies = false,
    bool Log = false);

/// <summary>
/// Respuesta de un intento tal como la deja el adaptador: lo transmitido (XML con huella y encadenamiento), lo recibido y, si falló antes
/// de transmitir o durante la transmisión, el error. La clasificación la hace <see cref="ClasificadorVeriFactu"/>, sin red.
/// </summary>
public sealed record RespuestaAeatVeriFactu
{
    public string? Endpoint { get; init; }
    public string? XmlSolicitud { get; init; }
    public string? RespuestaCompleta { get; init; }
    public string? EstadoEnvioBiblioteca { get; init; }
    public string? Csv { get; init; }
    public string? CodigoError { get; init; }
    public string? DescripcionError { get; init; }
    public string? Huella { get; init; }
    public string? HuellaAnterior { get; init; }
    public string? FechaHoraHuso { get; init; }
    public string? UrlValidacion { get; init; }
    /// <summary>Falló antes de transmitir (configuración, validación, cadena): no ha salido nada.</summary>
    public bool FalloPrevio { get; init; }
    /// <summary>Falló al transmitir o al leer la respuesta: puede que la AEAT lo tenga.</summary>
    public bool FalloComunicacion { get; init; }
    public long TiempoEsperaMs { get; init; }
}

/// <summary>Frontera con la AEAT (facturacion/verifactu): la biblioteca real o, en las pruebas, una AEAT simulada. Nunca se llama dentro de una transacción.</summary>
public interface IClienteAeatVeriFactu
{
    /// <summary>Alta nueva: incorpora el registro a la cadena del emisor y lo envía.</summary>
    RespuestaAeatVeriFactu EnviarAlta(RegistroAltaVeriFactu registro, ConfiguracionEnvioVeriFactu configuracion);

    /// <summary>
    /// Reenvío técnico tras una comunicación dudosa: el mismo registro (misma huella, encadenamiento y fecha de generación), nunca un alta
    /// nueva. <paramref name="xmlOriginal"/> es el XML guardado en VeriFactuEnvios, por si falta en la carpeta de la biblioteca.
    /// </summary>
    RespuestaAeatVeriFactu Reenviar(RegistroAltaVeriFactu registro, string? xmlOriginal, ConfiguracionEnvioVeriFactu configuracion);

    /// <summary>
    /// Consulta de registros propios (solo lectura): busca en la AEAT la factura por NIF del emisor y número, en el periodo de imputación
    /// (año y mes de la fecha de operación comunicada o, si no, de la de expedición). No toca la cadena de huellas.
    /// </summary>
    RespuestaConsultaVeriFactu Consultar(ConsultaFacturaVeriFactu consulta, ConfiguracionEnvioVeriFactu configuracion);
}

/// <summary>Qué factura se busca en la AEAT antes de volver a borrador una pendiente (facturacion/verifactu/recuperacion-rectificativas).</summary>
public sealed record ConsultaFacturaVeriFactu(string NifEmisor, string NombreEmisor, string NumeroFactura, DateTime FechaExpedicion, DateTime FechaPeriodo);

/// <summary>Lo que dice la AEAT de una factura: la tiene (con su estado), no la tiene, o no se ha podido saber.</summary>
public enum SituacionConsultaVeriFactu { Encontrada, NoEncontrada, NoDisponible }

public sealed record RespuestaConsultaVeriFactu(SituacionConsultaVeriFactu Situacion, string? EstadoRegistro = null, string? Detalle = null)
{
    /// <summary>La AEAT la tiene aceptada (Correcto o AceptadoConErrores): la factura es válida y no puede volver a borrador.</summary>
    public bool Aceptada => Situacion == SituacionConsultaVeriFactu.Encontrada && ClasificadorVeriFactu.EsAceptado(EstadoRegistro);
}

/// <summary>Resultado clasificado de un intento, con lo que se guarda en VeriFactuRespuestas.</summary>
public sealed record ResultadoIntentoVeriFactu(EstadoEnvioVeriFactu Estado, string? EstadoRegistro, bool EsDuplicado, string? EstadoDuplicado, string Mensaje)
{
    public bool Aceptado => TextosVeriFactu.EsAceptado(Estado);
}

/// <summary>Clasificación de una respuesta en los cinco resultados (facturacion/verifactu, «Ciclo de un intento», paso 4). Sin red.</summary>
public static class ClasificadorVeriFactu
{
    public static ResultadoIntentoVeriFactu Clasificar(RespuestaAeatVeriFactu r)
    {
        if (r.FalloPrevio)
            return new(EstadoEnvioVeriFactu.ErrorPrevioEnvio, null, false, null, r.DescripcionError ?? "No se ha podido preparar el envío.");
        if (r.FalloComunicacion)
            return new(EstadoEnvioVeriFactu.ComunicacionDudosa, null, false, null,
                "No hay respuesta clara de la AEAT: la conexión se ha cortado o ha tardado demasiado. Puede que la haya recibido: al reintentar se reenvía el mismo registro, sin crear otro.");
        var (estado, duplicado, estadoDuplicado, codigo, descripcion) = Analizar(r.RespuestaCompleta);
        estado ??= r.EstadoEnvioBiblioteca;
        codigo ??= r.CodigoError;
        descripcion ??= r.DescripcionError;
        if (EsAceptado(estado))
            return new(EstadoEnvioVeriFactu.Aceptado, estado, false, null,
                string.Equals(estado, "AceptadoConErrores", StringComparison.OrdinalIgnoreCase)
                    ? $"Aceptada por la AEAT con errores que hay que subsanar: {Error(codigo, descripcion)}"
                    : "Aceptada por la AEAT.");
        if (duplicado && EsDuplicadoAceptado(estadoDuplicado))
            return new(EstadoEnvioVeriFactu.AceptadoDuplicado, estado, true, estadoDuplicado,
                $"La AEAT ya tenía este registro ({estadoDuplicado}): queda aceptada sin crear otra alta.");
        if (duplicado)
            return new(EstadoEnvioVeriFactu.Rechazado, estado, true, estadoDuplicado,
                $"La AEAT ya tiene un registro de esta factura en estado «{estadoDuplicado ?? "desconocido"}»: no se puede dar por aceptada. Revisa la factura en el portal de la AEAT.");
        return new(EstadoEnvioVeriFactu.Rechazado, estado, false, null, $"Rechazada por la AEAT: {Error(codigo, descripcion)}");
    }

    private static string Error(string? codigo, string? descripcion) =>
        (codigo, descripcion) switch
        {
            ({ Length: > 0 } c, { Length: > 0 } d) => $"{d} (código {c}).",
            (_, { Length: > 0 } d) => d.TrimEnd('.') + ".",
            ({ Length: > 0 } c, _) => $"código {c}.",
            _ => "sin motivo.",
        };

    public static bool EsAceptado(string? estado) =>
        string.Equals(estado, "Correcto", StringComparison.OrdinalIgnoreCase) || string.Equals(estado, "AceptadoConErrores", StringComparison.OrdinalIgnoreCase);

    /// <summary>Un duplicado solo es éxito si el registro previo está Correcta o AceptadaConErrores; Anulada o desconocido, no.</summary>
    public static bool EsDuplicadoAceptado(string? estado) =>
        string.Equals(estado, "Correcta", StringComparison.OrdinalIgnoreCase) || string.Equals(estado, "AceptadaConErrores", StringComparison.OrdinalIgnoreCase);

    /// <summary>Lee de la respuesta SOAP la situación del registro, el duplicado y el error, sin depender de los prefijos de espacio de nombres.</summary>
    public static (string? Estado, bool Duplicado, string? EstadoDuplicado, string? Codigo, string? Descripcion) Analizar(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return (null, false, null, null, null);
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException) { return (null, false, null, null, null); }
        var linea = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "RespuestaLinea");
        if (linea is null)
        {
            // Un SOAP Fault (error de esquema, certificado…) no lleva RespuestaLinea.
            var fault = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "faultstring")?.Value.Trim();
            var global = Valor(doc.Root, "EstadoEnvio");
            return (global == "Correcto" ? null : global, false, null, Valor(doc.Root, "faultcode"), fault);
        }
        var dup = linea.Descendants().FirstOrDefault(e => e.Name.LocalName == "RegistroDuplicado");
        return (Valor(linea, "EstadoRegistro"), dup is not null, dup is null ? null : Valor(dup, "EstadoRegistroDuplicado"),
            Valor(linea, "CodigoErrorRegistro"), Valor(linea, "DescripcionErrorRegistro"));
    }

    private static string? Valor(XElement? origen, string nombre) =>
        origen?.Descendants().FirstOrDefault(e => e.Name.LocalName == nombre)?.Value.Trim() is { Length: > 0 } v ? v : null;
}
