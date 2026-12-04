using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml.Serialization;
using VeriFactu.Business;
using VeriFactu.Business.Operations;
using VeriFactu.Common.Exceptions;
using VeriFactu.Config;
using VeriFactu.Xml.Factu;
using VeriFactu.Xml.Factu.Alta;
using VeriFactu.Xml.Factu.Consulta;
using VeriFactu.Xml.Factu.Consulta.Respuesta;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>
/// Adaptador sobre la biblioteca VeriFactu de Irene Solutions (paquete NuGet `VeriFactu` 1.0.69, AGPL-3.0; facturacion/verifactu
/// 2026-11-30 10:26). Es la única clase que conoce la biblioteca: traduce el registro propio, fija la configuración global de la
/// biblioteca para cada intento y devuelve lo transmitido y lo recibido sin clasificarlo.
/// <para>La configuración de la biblioteca es global y estática: cada intento la fija entera y quien llama garantiza un solo envío a
/// la vez (<see cref="BloqueoEnvioVeriFactu"/>, también entre procesos).</para>
/// </summary>
public sealed class ClienteAeatBiblioteca : IClienteAeatVeriFactu
{
    private static readonly object Cerrojo = new();

    /// <summary>Versión de la biblioteca VeriFactu que lleva el programa (va en la declaración responsable como componente de terceros).</summary>
    public static string VersionBiblioteca =>
        typeof(InvoiceEntry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] is { Length: > 0 } v
            ? v
            : typeof(InvoiceEntry).Assembly.GetName().Version?.ToString() ?? "desconocida";
    private static string? _carpetaFijada;

    public RespuestaAeatVeriFactu EnviarAlta(RegistroAltaVeriFactu registro, ConfiguracionEnvioVeriFactu configuracion) =>
        Intento(configuracion, () => new InvoiceEntry(Factura(registro)), null);

    public RespuestaAeatVeriFactu Reenviar(RegistroAltaVeriFactu registro, string? xmlOriginal, ConfiguracionEnvioVeriFactu configuracion) =>
        Intento(configuracion, () => new InvoiceRetrySend(Factura(registro)), xmlOriginal);

    public RespuestaConsultaVeriFactu Consultar(ConsultaFacturaVeriFactu consulta, ConfiguracionEnvioVeriFactu configuracion)
    {
        lock (Cerrojo)
        {
            try
            {
                Configurar(configuracion);
                var query = new InvoiceQuery(consulta.NifEmisor, consulta.NombreEmisor);
                ClavePaginacion? pagina = null;
                // Tope de páginas por si la AEAT repite la clave: un mes de una empresa pequeña cabe en muy pocas.
                for (var vuelta = 0; vuelta < 100; vuelta++)
                {
                    var respuesta = query.GetSales(consulta.FechaPeriodo.Year.ToString(CultureInfo.InvariantCulture),
                        consulta.FechaPeriodo.Month.ToString("00", CultureInfo.InvariantCulture), pagina, configuracion.Certificado);
                    if (respuesta is null)
                        return new(SituacionConsultaVeriFactu.NoDisponible, Detalle: "La AEAT ha devuelto una respuesta vacía.");
                    var registro = respuesta.RegistroRespuestaConsultaFactuSistemaFacturacion?.FirstOrDefault(r =>
                        string.Equals(r?.IDFactura?.IDEmisorFactura?.Trim(), consulta.NifEmisor.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(r?.IDFactura?.NumSerieFactura?.Trim(), consulta.NumeroFactura.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (registro is not null)
                        return new(SituacionConsultaVeriFactu.Encontrada, registro.EstadoRegistro?.EstadoReg,
                            registro.EstadoRegistro?.DescripcionErrorRegistro);
                    if (!string.Equals(respuesta.IndicadorPaginacion, "S", StringComparison.OrdinalIgnoreCase)) break;
                    pagina = respuesta.ClavePaginacion;
                    if (pagina is null)
                        return new(SituacionConsultaVeriFactu.NoDisponible, Detalle: "La AEAT indica que hay más resultados, pero no da la clave para pedirlos.");
                }
                return new(SituacionConsultaVeriFactu.NoEncontrada, Detalle: $"La AEAT no tiene la factura {consulta.NumeroFactura} en {consulta.FechaPeriodo:MM/yyyy}.");
            }
            catch (Exception ex)
            {
                // Certificado, red o respuesta ilegible: no se sabe si la tiene, así que la factura no puede volver a borrador.
                return new(SituacionConsultaVeriFactu.NoDisponible, Detalle: (ex.InnerException ?? ex).Message);
            }
        }
    }

    private static RespuestaAeatVeriFactu Intento(ConfiguracionEnvioVeriFactu c, Func<InvoiceEntry> crear, string? xmlOriginal)
    {
        lock (Cerrojo)
        {
            var endpoint = c.Entorno == EntornoVeriFactu.Produccion ? global::VeriFactu.VeriFactuEndPointPrefixes.Prod : global::VeriFactu.VeriFactuEndPointPrefixes.Test;
            InvoiceEntry? entrada = null;
            var reloj = Stopwatch.StartNew();
            try
            {
                Configurar(c);
                entrada = crear();
                if (entrada is InvoiceRetrySend reenvio) RestaurarXmlOriginal(reenvio, xmlOriginal);
                var errores = entrada.GetBusErrors();
                if (errores.Count > 0)
                    return new RespuestaAeatVeriFactu { Endpoint = endpoint, FalloPrevio = true, CodigoError = "VALIDACION",
                        DescripcionError = "La factura no cumple las reglas de VeriFactu: " + string.Join(" ", errores) };
                entrada.Save(c.Certificado);
                return Respuesta(entrada, endpoint, reloj.ElapsedMilliseconds);
            }
            catch (SendException ex)
            {
                // Falló al transmitir o al leer la respuesta: la AEAT puede tenerlo. La biblioteca ya ha deshecho el eslabón; el reenvío
                // técnico lo recupera del XML guardado.
                return Respuesta(entrada, endpoint, reloj.ElapsedMilliseconds) with
                {
                    FalloComunicacion = true, CodigoError = ex.InnerException?.GetType().Name ?? ex.GetType().Name,
                    DescripcionError = (ex.InnerException ?? ex).Message, RespuestaCompleta = entrada?.Response ?? ex.ToString(), // texto técnico: se guarda en VeriFactuRespuestas como respuesta de la AEAT
                };
            }
            catch (Exception ex)
            {
                // Configuración, certificado, cadena o XML: no ha salido nada hacia la AEAT.
                return new RespuestaAeatVeriFactu
                {
                    Endpoint = endpoint, FalloPrevio = true, CodigoError = (ex.InnerException ?? ex).GetType().Name,
                    DescripcionError = (ex.InnerException ?? ex).Message, RespuestaCompleta = ex.ToString(), TiempoEsperaMs = reloj.ElapsedMilliseconds, // texto técnico: se guarda en VeriFactuRespuestas como respuesta de la AEAT
                };
            }
        }
    }

    private static RespuestaAeatVeriFactu Respuesta(InvoiceEntry? e, string endpoint, long ms)
    {
        var alta = e?.Registro as RegistroAlta;
        string? url = null;
        try { url = alta?.GetUrlValidate(); } catch (Exception) { /* sin URL: el QR se pide después */ }
        return new RespuestaAeatVeriFactu
        {
            Endpoint = endpoint,
            XmlSolicitud = e?.Xml is { Length: > 0 } x ? Encoding.UTF8.GetString(x) : null,
            RespuestaCompleta = e?.Response,
            EstadoEnvioBiblioteca = e?.Status,
            Csv = e?.CSV,
            CodigoError = e?.ErrorCode,
            DescripcionError = e?.ErrorDescription,
            Huella = alta?.Huella,
            HuellaAnterior = alta?.Encadenamiento?.RegistroAnterior?.Huella,
            FechaHoraHuso = alta?.FechaHoraHusoGenRegistro,
            UrlValidacion = url,
            TiempoEsperaMs = ms,
        };
    }

    /// <summary>
    /// Fija la configuración global de la biblioteca. La carpeta de trabajo (cadena de huellas, registros y log) solo se puede fijar una vez
    /// por proceso, antes de que la biblioteca arranque: si cambia, hay que reiniciar el programa.
    /// </summary>
    private static void Configurar(ConfiguracionEnvioVeriFactu c)
    {
        var carpeta = Path.GetFullPath(c.CarpetaDatos).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (_carpetaFijada is null)
        {
            Directory.CreateDirectory(carpeta);
            global::VeriFactu.VeriFactuEnvironment.Path = carpeta;
            _carpetaFijada = carpeta;
        }
        else if (!string.Equals(_carpetaFijada, carpeta, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"La carpeta de datos de VeriFactu ha cambiado de {_carpetaFijada} a {carpeta}. Cierra y vuelve a abrir ProContaVF para usar la nueva.");

        var s = Settings.Current;
        s.IsNotVerifactu = null;
        s.VeriFactuEndPointPrefix = c.Entorno == EntornoVeriFactu.Produccion ? global::VeriFactu.VeriFactuEndPointPrefixes.Prod : global::VeriFactu.VeriFactuEndPointPrefixes.Test;
        s.VeriFactuEndPointValidatePrefix = c.Entorno == EntornoVeriFactu.Produccion ? global::VeriFactu.VeriFactuEndPointPrefixes.ProdValidate : global::VeriFactu.VeriFactuEndPointPrefixes.TestValidate;
        s.VeriFactuHashAlgorithm = EnumXml<TipoHuella>(c.AlgoritmoHuella);
        s.VeriFactuHashInputEncoding = c.CodificacionHuella;
        s.SkipNifAeatValidation = c.OmitirValidacionNif;
        s.SkipViesVatNumberValidation = c.OmitirValidacionVies;
        s.LoggingEnabled = c.Log;
        // El certificado lo carga ProContaVF (almacén del equipo o del usuario) y se entrega en cada envío; las rutas a .pfx no se usan.
        s.CertificatePath = "";
        s.CertificatePassword = "";
        s.CertificateSerial = "";
        s.CertificateThumbprint = c.Certificado.Thumbprint;
        global::VeriFactu.Net.Wsd.Certificate = c.Certificado;
        s.SistemaInformatico = new SistemaInformatico
        {
            NIF = c.Sistema.NifProductor,
            NombreRazon = c.Sistema.NombreProductor,
            NombreSistemaInformatico = c.Sistema.Nombre,
            IdSistemaInformatico = c.Sistema.Id,
            Version = c.Sistema.Version,
            NumeroInstalacion = c.Sistema.NumeroInstalacion,
            TipoUsoPosibleSoloVerifactu = c.Sistema.SoloVeriFactu,
            TipoUsoPosibleMultiOT = c.Sistema.MultiOt,
            IndicadorMultiplesOT = c.Sistema.IndicadorMultiplesOt,
        };
    }

    /// <summary>Si el XML original del registro falta en la carpeta de la biblioteca, lo repone desde la BD (corrige el punto débil 2).</summary>
    private static void RestaurarXmlOriginal(InvoiceRetrySend reenvio, string? xmlOriginal)
    {
        var ruta = reenvio.OriginalInvoiceFilePath;
        if (string.IsNullOrEmpty(ruta) || File.Exists(ruta) || string.IsNullOrWhiteSpace(xmlOriginal)) return;
        var carpeta = Path.GetDirectoryName(ruta)!;
        if (Directory.Exists(carpeta) && Directory.GetFiles(carpeta, Path.GetFileNameWithoutExtension(ruta) + ".ERR*.xml").Length > 0) return;
        Directory.CreateDirectory(carpeta);
        File.WriteAllText(ruta, xmlOriginal, new UTF8Encoding(false));
    }

    /// <summary>Traduce el registro propio a la factura de la biblioteca, con el importe total y la cuota total ya calculados.</summary>
    internal static Invoice Factura(RegistroAltaVeriFactu r)
    {
        var f = new Invoice(r.NumeroFactura, r.FechaExpedicion, r.NifEmisor)
        {
            SellerName = r.NombreEmisor,
            Text = r.DescripcionOperacion,
            InvoiceType = EnumXml<TipoFactura>(r.TipoFactura),
            TaxItems = r.Desglose.Select(Impuesto).ToList(),
        };
        if (r.FechaOperacion is { } fo) f.OperationDate = fo;
        if (r.TipoRectificativa is { } tr) f.RectificationType = EnumXml<TipoRectificativa>(tr);
        if (r.Destinatario is { } d)
        {
            f.BuyerID = d.Identificacion;
            f.BuyerName = d.Nombre;
            if (d.TipoIdentificacion is { } t)
            {
                f.BuyerCountryID = d.Pais ?? "ES";
                f.BuyerIDType = EnumXml<IDType>(t);
            }
        }
        if (r.Rectificadas.Count > 0)
            f.RectificationItems = r.Rectificadas.Select(x => new RectificationItem { InvoiceID = x.NumeroFactura, InvoiceDate = x.FechaExpedicion }).ToList();
        // Importes: los calcula ProContaVF (suplidos y retención fuera); la biblioteca no los recalcula a su manera.
        var alta = f.GetRegistroAlta();
        alta.ImporteTotal = Texto(r.ImporteTotal);
        alta.CuotaTotal = Texto(r.CuotaTotal);
        return new Invoice(alta);
    }

    private static TaxItem Impuesto(DetalleDesgloseVeriFactu d) => new()
    {
        TaxClass = TaxClass.TaxOutput,
        Tax = EnumXml<global::VeriFactu.Xml.Factu.Impuesto>(d.Impuesto),
        TaxScheme = EnumXml<ClaveRegimen>(d.ClaveRegimen),
        TaxType = string.IsNullOrEmpty(d.CalificacionOperacion) ? default : EnumXml<CalificacionOperacion>(d.CalificacionOperacion),
        TaxException = d.CausaExencion is { } e ? EnumXml<CausaExencion>(e) : CausaExencion.NA,
        TaxBase = d.BaseImponible,
        TaxRate = d.TipoImpositivo,
        TaxAmount = d.Cuota,
        TaxRateSurcharge = d.TipoRecargo,
        TaxAmountSurcharge = d.CuotaRecargo,
    };

    private static string Texto(decimal importe) => importe.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>Valor de un enumerado de la biblioteca por su código de la AEAT ([XmlEnum]), o por su nombre si no lo lleva.</summary>
    internal static T EnumXml<T>(string codigo) where T : struct, Enum
    {
        foreach (var campo in typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var xml = campo.GetCustomAttribute<XmlEnumAttribute>()?.Name ?? campo.Name;
            if (string.Equals(xml, codigo, StringComparison.OrdinalIgnoreCase) || string.Equals(campo.Name, codigo, StringComparison.OrdinalIgnoreCase))
                return (T)campo.GetValue(null)!;
        }
        throw new InvalidOperationException($"El código «{codigo}» no es un valor válido de {typeof(T).Name} para la AEAT.");
    }
}
