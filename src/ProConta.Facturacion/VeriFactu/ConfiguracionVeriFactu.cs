using System.Globalization;
using ProConta.Contabilidad.Presentacion;
using ProConta.Datos.Persistencia;

namespace ProConta.Facturacion.VeriFactu;

/// <summary>Configuración de VeriFactu de una empresa lista para un intento, o lo que falta para poder enviar (cada falta dice cómo resolverla).</summary>
public sealed record EstadoConfiguracionVeriFactu(ConfiguracionEnvioVeriFactu? Configuracion, IReadOnlyList<string> Faltas)
{
    public bool Completa => Configuracion is not null && Faltas.Count == 0;
}

/// <summary>
/// Lee la configuración de un intento (facturacion/verifactu): la identificación del sistema y la carpeta de datos de Configuración general,
/// y el certificado y el entorno de la empresa (VeriFactuConfiguracion, ficha de Empresas).
/// <list type="bullet">
/// <item>El entorno decide los endpoints; los guardados en VeriFactuConfiguracion no se usan (corrige el punto débil 4).</item>
/// <item>Una BD de pruebas siempre envía al entorno de pruebas; en la BD de producción una empresa en Pruebas no puede enviar: las facturas
/// reales no van al entorno de pruebas de la AEAT (imposible de confundir con producción).</item>
/// <item>La cadena de huellas va en una subcarpeta por entorno (PRUEBAS, PRODUCCION) de la carpeta de datos: las de pruebas y producción no se mezclan.</item>
/// <item>VeriFactuConfiguracion.Activo no se usa: manda el parámetro general «Activar VeriFactu».</item>
/// </list>
/// </summary>
public sealed class LectorConfiguracionVeriFactu(IBaseDatos bd, Func<string?, string?, System.Security.Cryptography.X509Certificates.X509Certificate2?>? buscarCertificado = null)
{
    public async Task<EstadoConfiguracionVeriFactu> ObtenerAsync(string idSociedad, CancellationToken cancelacion = default)
    {
        var faltas = new List<string>();
        var datos = await bd.EjecutarAsync(async s =>
        {
            var esquema = s.LeerEsquema();
            var bdPruebas = esquema.ExisteColumna("Configuracion", "EntornoPruebas")
                && await s.EscalarAsync("SELECT TOP 1 EntornoPruebas FROM Configuracion ORDER BY IdConfiguracion") is bool b && b;
            var general = await s.ConsultarPrimeroAsync(
                "SELECT TOP 1 RutaDatosVeriFactu, SistemaInformaticoNombreRazon, SistemaInformaticoNIF, SistemaInformaticoNombre, SistemaId, SistemaInformaticoVersion, " +
                "SistemaInformaticoNumeroInstalacion, SistemaInformaticoTipoUsoPosibleSoloVerifactu, SistemaInformaticoTipoUsoPosibleMultiOT FROM Configuracion ORDER BY IdConfiguracion",
                f => (Carpeta: f.Texto("RutaDatosVeriFactu"), Productor: f.Texto("SistemaInformaticoNombreRazon"), NifProductor: f.Texto("SistemaInformaticoNIF"),
                    Nombre: f.Texto("SistemaInformaticoNombre"), Id: f.Texto("SistemaId"), Version: f.Texto("SistemaInformaticoVersion"),
                    Instalacion: f.Texto("SistemaInformaticoNumeroInstalacion"), SoloVf: f.Texto("SistemaInformaticoTipoUsoPosibleSoloVerifactu"),
                    MultiOt: f.Texto("SistemaInformaticoTipoUsoPosibleMultiOT")));
            var empresa = await s.ConsultarPrimeroAsync(
                "SELECT v.Entorno, v.CertificateThumbprint, v.CertificateSerial, v.VeriFactuHashAlgorithm, v.VeriFactuHashInputEncoding, v.SkipNifAeatValidation, " +
                "v.SkipViesVatNumberValidation, v.LoggingEnabled, so.Nombre FROM VeriFactuConfiguracion AS v INNER JOIN Sociedades AS so ON v.IdSociedad = so.IdSociedad WHERE v.IdSociedad = ?",
                f => (Entorno: f.Texto("Entorno"), Huella: f.Texto("CertificateThumbprint")?.Replace(" ", "").Trim(), Serie: f.Texto("CertificateSerial")?.Trim(),
                    Algoritmo: f.Texto("VeriFactuHashAlgorithm"), Codificacion: f.Texto("VeriFactuHashInputEncoding"), SinNif: f.Logico("SkipNifAeatValidation"),
                    SinVies: f.Logico("SkipViesVatNumberValidation"), Log: f.Logico("LoggingEnabled"), Nombre: f.Texto("Nombre")), idSociedad);
            var nombre = empresa.Nombre ?? await s.EscalarAsync("SELECT Nombre FROM Sociedades WHERE IdSociedad = ?", idSociedad) as string ?? idSociedad;
            var empresas = Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Sociedades"), CultureInfo.InvariantCulture);
            return (bdPruebas, general, empresa, nombre, empresas);
        }, cancelacion);

        var (bdPruebas, g, e, nombreEmpresa, empresas) = datos;
        const string RutaGeneral = "Configuración › Parámetros y tablas › Configuración general";
        const string RutaEmpresas = "Configuración › Parámetros y tablas › Empresas";
        if (string.IsNullOrWhiteSpace(g.Carpeta))
            faltas.Add($"Falta la carpeta de datos de VeriFactu (donde se guardan la cadena de huellas y los registros). Elígela en {RutaGeneral}, apartado VeriFactu.");
        else if (!Path.IsPathFullyQualified(g.Carpeta))
            faltas.Add($"La carpeta de datos de VeriFactu ({g.Carpeta}) tiene que ser una ruta completa. Corrígela en {RutaGeneral}.");
        var sistema = new SistemaInformaticoVeriFactu(Limpio(g.NifProductor), Limpio(g.Productor), Limpio(g.Nombre), Limpio(g.Id), Limpio(g.Version),
            Limpio(g.Instalacion), Limpio(g.SoloVf, "S"), Limpio(g.MultiOt, "S"), empresas > 1 ? "S" : "N");
        var sinSistema = new[] { ("NIF del productor", sistema.NifProductor), ("nombre del productor", sistema.NombreProductor), ("nombre del sistema", sistema.Nombre),
            ("id del sistema", sistema.Id), ("versión", sistema.Version), ("número de instalación", sistema.NumeroInstalacion) }.Where(x => x.Item2.Length == 0).Select(x => x.Item1).ToList();
        if (sinSistema.Count > 0)
            faltas.Add($"Falta en la identificación del sistema informático: {string.Join(", ", sinSistema)}. Complétalo en {RutaGeneral}, apartado «Identificación del sistema informático».");

        var entorno = bdPruebas ? EntornoVeriFactu.Pruebas : TextosVeriFactu.Entorno(e.Entorno);
        if (!bdPruebas && entorno == EntornoVeriFactu.Pruebas)
            faltas.Add($"La empresa {nombreEmpresa} está en el entorno de pruebas de VeriFactu, y en la BD de producción las facturas reales no pueden ir al entorno de pruebas de la AEAT. " +
                $"Prueba VeriFactu en la copia de pruebas, o pasa la empresa a Producción en {RutaEmpresas} cuando vaya a emitir de verdad.");

        var certificado = string.IsNullOrEmpty(e.Huella) && string.IsNullOrEmpty(e.Serie) ? null : (buscarCertificado ?? CertificadosAeat.Buscar)(e.Huella, e.Serie);
        if (certificado is null)
            faltas.Add(string.IsNullOrEmpty(e.Huella) && string.IsNullOrEmpty(e.Serie)
                ? $"La empresa {nombreEmpresa} no tiene certificado digital. Elígelo en {RutaEmpresas}, «Certificado digital»."
                : $"El certificado de la empresa {nombreEmpresa} no está instalado en este equipo con su clave privada. Instálalo (doble clic en el .pfx) o elige otro en {RutaEmpresas}.");
        else if (certificado.NotAfter < DateTime.Now)
            faltas.Add($"El certificado de la empresa {nombreEmpresa} caducó el {certificado.NotAfter:dd/MM/yyyy}. Instala el nuevo y elígelo en {RutaEmpresas}.");

        if (faltas.Count > 0 || certificado is null) return new(null, faltas);
        var carpeta = Path.Combine(g.Carpeta!.Trim(), TextosVeriFactu.Codigo(entorno));
        return new(new ConfiguracionEnvioVeriFactu(idSociedad, entorno, certificado, carpeta, sistema,
            Limpio(e.Algoritmo, "01"), Limpio(e.Codificacion, "UTF-8"), e.SinNif, e.SinVies, e.Log), faltas);
    }

    private static string Limpio(string? valor, string porDefecto = "") => string.IsNullOrWhiteSpace(valor) ? porDefecto : valor.Trim();
}
