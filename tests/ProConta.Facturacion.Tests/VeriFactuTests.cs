using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Facturacion.Facturas;
using ProConta.Facturacion.VeriFactu;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Organizacion.Sociedades;
using ProConta.Pruebas.Access;
using ProConta.Terceros;
using ProConta.Terceros.Roles;
using Xunit.Abstractions;

namespace ProConta.Facturacion.Tests;

/// <summary>Traducción de la factura al registro de alta y clasificación de las respuestas (facturacion/verifactu), sin red ni BD.</summary>
[Trait("Area", "Facturacion")]
public sealed class VeriFactuTests
{
    private static LineaFacturaVenta Linea(decimal precio, decimal iva = 21m, decimal descuento = 0m, bool suplido = false, string? exencion = null)
    {
        var l = new LineaFacturaVenta { Nombre = "Línea", PrecioUnitario = precio, TipoIva = iva, DescuentoPorcentaje = descuento, EsSuplido = suplido, CausaExencion = exencion };
        l.Recalcular();
        return l;
    }

    private static FacturaVenta Numerada(params LineaFacturaVenta[] lineas)
    {
        var f = new FacturaVenta { Descripcion = "Alquiler del local\r\nmarzo", TipoRetencion = 19m, FechaFactura = new DateTime(2027, 1, 4), NumeroFactura = "F2027/0001" };
        f.NifEmisor = "b12345674";
        f.NombreEmisor = "Sociedad sintética SL";
        f.Cliente = new InstantaneaCliente("B87654323", "Inquilina", "Inquilina Sintética SL", "ES", null, "Calle Mayor 1", "08001", "Barcelona", null, null);
        foreach (var l in lineas) f.AnadirLinea(l);
        return f;
    }

    [Fact]
    public void El_desglose_agrupa_por_tipo_deja_fuera_suplidos_y_retencion_y_las_exentas_van_a_cero()
    {
        var f = Numerada(Linea(1000m), Linea(500m), Linea(100m, 10m, 10m), Linea(50m, suplido: true), Linea(200m, exencion: "E1"));
        var r = TraductorVeriFactu.Traducir(f);

        Assert.Equal("B12345674", r.NifEmisor);
        Assert.Equal("F2027/0001", r.NumeroFactura);
        Assert.Equal("F1", r.TipoFactura);
        Assert.Null(r.TipoRectificativa);
        Assert.Equal("Alquiler del local marzo", r.DescripcionOperacion);
        Assert.Equal(3, r.Desglose.Count);
        var d21 = r.Desglose[0];
        Assert.Equal((21m, 1500m, 315m, "S1"), (d21.TipoImpositivo, d21.BaseImponible, d21.Cuota, d21.CalificacionOperacion));
        Assert.Equal((10m, 90m, 9m), (r.Desglose[1].TipoImpositivo, r.Desglose[1].BaseImponible, r.Desglose[1].Cuota));
        var exenta = r.Desglose[2];
        Assert.Equal(("E1", "", 0m, 200m, 0m), (exenta.CausaExencion, exenta.CalificacionOperacion, exenta.TipoImpositivo, exenta.BaseImponible, exenta.Cuota));
        // La retención (19 %) y el suplido no cuentan: total = bases + cuotas.
        Assert.Equal(324m, r.CuotaTotal);
        Assert.Equal(1500m + 315m + 90m + 9m + 200m, r.ImporteTotal);
        Assert.Equal(new DestinatarioVeriFactu("Inquilina Sintética SL", "B87654323", null, null), r.Destinatario);
    }

    [Fact]
    public void Una_rectificativa_lleva_la_original_y_es_por_diferencias_si_no_se_dice()
    {
        var original = Numerada(Linea(1000m));
        var f = Numerada(Linea(-1000m));
        f.NumeroFactura = "R2027/0001";
        f.TipoFactura = "R4";
        var r = TraductorVeriFactu.Traducir(f, original);
        Assert.Equal("I", r.TipoRectificativa);
        var rect = Assert.Single(r.Rectificadas);
        Assert.Equal(("F2027/0001", new DateTime(2027, 1, 4)), (rect.NumeroFactura, rect.FechaExpedicion));
        Assert.Equal(-1210m, r.ImporteTotal);
    }

    [Fact]
    public void Un_cliente_extranjero_va_con_su_pais_y_un_borrador_no_se_traduce()
    {
        var f = Numerada(Linea(100m));
        f.Cliente = new InstantaneaCliente("FR12345678901", "Client", "Client SARL", "FR", null, null, null, null, null, null);
        var d = TraductorVeriFactu.Traducir(f).Destinatario!;
        Assert.Equal(("FR", "02"), (d.Pais, d.TipoIdentificacion));
        Assert.Throws<InvalidOperationException>(() => TraductorVeriFactu.Traducir(new FacturaVenta { Descripcion = "Borrador" }));
    }

    [Fact]
    public void Un_cliente_espanol_con_tipo_otro_va_como_nif_y_sin_letra_no_se_puede_comunicar()
    {
        var f = Numerada(Linea(100m));
        f.Cliente = new InstantaneaCliente("43423282", "Clienta", "Clienta Sintética", null, 6, null, null, null, null, null);
        var d = TraductorVeriFactu.Traducir(f).Destinatario!;
        Assert.Equal((null, null), (d.Pais, d.TipoIdentificacion));
        Assert.Contains("no es un NIF español válido", TraductorVeriFactu.ProblemaDestinatario(f.Cliente));
        Assert.Null(TraductorVeriFactu.ProblemaDestinatario(f.Cliente with { Nif = "B87654323" }));
        Assert.Null(TraductorVeriFactu.ProblemaDestinatario(f.Cliente with { Pais = "FR", Nif = "FR12345678901" }));
        Assert.Null(TraductorVeriFactu.ProblemaDestinatario(f.Cliente with { TipoIdentificacion = 3 }));
    }

    [Fact]
    public void La_fecha_de_operacion_solo_viaja_si_es_anterior_a_la_de_expedicion()
    {
        var f = Numerada(Linea(100m));
        f.FechaOperacion = new DateTime(2026, 12, 31);
        Assert.Equal(new DateTime(2026, 12, 31), TraductorVeriFactu.Traducir(f).FechaOperacion);
        f.FechaOperacion = new DateTime(2027, 2, 1);
        Assert.Null(TraductorVeriFactu.Traducir(f).FechaOperacion);
    }

    private const string Soap = """
        <env:Envelope xmlns:env="http://schemas.xmlsoap.org/soap/envelope/"><env:Body>
        <tikR:RespuestaRegFactuSistemaFacturacion xmlns:tikR="urn:r" xmlns:tik="urn:t">
        <tikR:EstadoEnvio>{0}</tikR:EstadoEnvio>
        <tikR:RespuestaLinea><tikR:EstadoRegistro>{1}</tikR:EstadoRegistro>{2}</tikR:RespuestaLinea>
        </tikR:RespuestaRegFactuSistemaFacturacion></env:Body></env:Envelope>
        """;

    private static RespuestaAeatVeriFactu Recibida(string envio, string registro, string resto = "") =>
        new() { RespuestaCompleta = string.Format(System.Globalization.CultureInfo.InvariantCulture, Soap, envio, registro, resto), EstadoEnvioBiblioteca = envio };

    [Fact]
    public void Clasifica_los_cinco_resultados()
    {
        Assert.Equal(EstadoEnvioVeriFactu.ErrorPrevioEnvio, ClasificadorVeriFactu.Clasificar(new() { FalloPrevio = true, DescripcionError = "Sin certificado" }).Estado);
        var dudosa = ClasificadorVeriFactu.Clasificar(new() { FalloComunicacion = true, DescripcionError = "Timeout" });
        Assert.Equal(EstadoEnvioVeriFactu.ComunicacionDudosa, dudosa.Estado);
        Assert.Contains("mismo registro", dudosa.Mensaje);

        Assert.Equal(EstadoEnvioVeriFactu.Aceptado, ClasificadorVeriFactu.Clasificar(Recibida("Correcto", "Correcto")).Estado);
        var conErrores = ClasificadorVeriFactu.Clasificar(Recibida("ParcialmenteCorrecto", "AceptadoConErrores",
            "<tikR:CodigoErrorRegistro>2000</tikR:CodigoErrorRegistro><tikR:DescripcionErrorRegistro>Dato dudoso</tikR:DescripcionErrorRegistro>"));
        Assert.True(conErrores.Aceptado);
        Assert.Contains("Dato dudoso (código 2000)", conErrores.Mensaje);

        var duplicado = ClasificadorVeriFactu.Clasificar(Recibida("Incorrecto", "Incorrecto",
            "<tikR:CodigoErrorRegistro>3000</tikR:CodigoErrorRegistro><tik:RegistroDuplicado><tik:EstadoRegistroDuplicado>Correcta</tik:EstadoRegistroDuplicado></tik:RegistroDuplicado>"));
        Assert.Equal((EstadoEnvioVeriFactu.AceptadoDuplicado, true, "Correcta"), (duplicado.Estado, duplicado.EsDuplicado, duplicado.EstadoDuplicado));

        var anulada = ClasificadorVeriFactu.Clasificar(Recibida("Incorrecto", "Incorrecto",
            "<tik:RegistroDuplicado><tik:EstadoRegistroDuplicado>Anulada</tik:EstadoRegistroDuplicado></tik:RegistroDuplicado>"));
        Assert.Equal(EstadoEnvioVeriFactu.Rechazado, anulada.Estado);
        Assert.True(anulada.EsDuplicado);

        var rechazo = ClasificadorVeriFactu.Clasificar(Recibida("Incorrecto", "Incorrecto",
            "<tikR:CodigoErrorRegistro>1100</tikR:CodigoErrorRegistro><tikR:DescripcionErrorRegistro>Valor o tipo incorrecto del campo NIF.</tikR:DescripcionErrorRegistro>"));
        Assert.Equal(EstadoEnvioVeriFactu.Rechazado, rechazo.Estado);
        Assert.Equal("Rechazada por la AEAT: Valor o tipo incorrecto del campo NIF. (código 1100).", rechazo.Mensaje);
    }

    [Fact]
    public void Un_soap_fault_es_un_rechazo_con_su_motivo()
    {
        var r = ClasificadorVeriFactu.Clasificar(new()
        {
            RespuestaCompleta = "<s:Envelope xmlns:s=\"urn:s\"><s:Body><s:Fault><faultcode>env:Client</faultcode><faultstring>Codigo[4102].El XML no cumple el esquema.</faultstring></s:Fault></s:Body></s:Envelope>",
        });
        Assert.Equal(EstadoEnvioVeriFactu.Rechazado, r.Estado);
        Assert.Contains("El XML no cumple el esquema", r.Mensaje);
    }

    [Theory]
    [InlineData("PENDIENTE", EstadoEnvioVeriFactu.ComunicacionDudosa)]
    [InlineData("comunicacion_dudosa", EstadoEnvioVeriFactu.ComunicacionDudosa)]
    [InlineData("ERROR", EstadoEnvioVeriFactu.ErrorPrevioEnvio)]
    [InlineData("ACEPTADO_DUPLICADO", EstadoEnvioVeriFactu.AceptadoDuplicado)]
    public void Un_intento_a_medias_cuenta_como_dudoso(string codigo, EstadoEnvioVeriFactu estado) =>
        Assert.Equal(estado, TextosVeriFactu.DeCodigo(codigo));

    /// <summary>VeriFactuEnvios.EstadoEnvio solo admite PENDIENTE, GENERADO, ENVIANDO, RESPONDIDO y ERROR (regla de la BD): el resultado va en ResultCode.</summary>
    [Theory]
    [InlineData(EstadoEnvioVeriFactu.Aceptado, "RESPONDIDO")]
    [InlineData(EstadoEnvioVeriFactu.AceptadoDuplicado, "RESPONDIDO")]
    [InlineData(EstadoEnvioVeriFactu.Rechazado, "RESPONDIDO")]
    [InlineData(EstadoEnvioVeriFactu.ErrorPrevioEnvio, "ERROR")]
    [InlineData(EstadoEnvioVeriFactu.ComunicacionDudosa, "ENVIANDO")]
    public void El_resultado_se_guarda_y_se_vuelve_a_leer(EstadoEnvioVeriFactu resultado, string estadoEnvio)
    {
        Assert.Equal(estadoEnvio, TextosVeriFactu.EstadoEnvio(resultado));
        Assert.Equal(resultado, TextosVeriFactu.Resultado(estadoEnvio, TextosVeriFactu.Codigo(resultado)));
        Assert.Equal(EstadoEnvioVeriFactu.ComunicacionDudosa, TextosVeriFactu.Resultado("PENDIENTE", null));
        Assert.Equal(EstadoEnvioVeriFactu.ComunicacionDudosa, TextosVeriFactu.Resultado("RESPONDIDO", "¿?"));
        Assert.Null(TextosVeriFactu.EstadoRegistroBd("ParcialmenteCorrecto"));
        Assert.Equal("Anulada", TextosVeriFactu.EstadoDuplicadoBd("ANULADA"));
    }
}

/// <summary>AEAT simulada: devuelve las respuestas encoladas (aceptada si no queda ninguna) y anota cada llamada.</summary>
[Trait("Area", "Facturacion")]
internal sealed class AeatSimulada : IClienteAeatVeriFactu
{
    public Queue<RespuestaAeatVeriFactu> Respuestas { get; } = new();
    public List<(string Tipo, RegistroAltaVeriFactu Registro, string? Xml)> Llamadas { get; } = [];

    public static RespuestaAeatVeriFactu Aceptada(string csv) =>
        new() { EstadoEnvioBiblioteca = "Correcto", Csv = csv, XmlSolicitud = $"<alta csv=\"{csv}\"/>", Huella = new string('A', 64), UrlValidacion = "https://prewww2.aeat.es/qr", TiempoEsperaMs = 5 };

    public RespuestaAeatVeriFactu EnviarAlta(RegistroAltaVeriFactu registro, ConfiguracionEnvioVeriFactu configuracion)
    {
        Llamadas.Add(("ALTA", registro, null));
        return Respuestas.Count > 0 ? Respuestas.Dequeue() : Aceptada("CSV" + Llamadas.Count);
    }

    public RespuestaAeatVeriFactu Reenviar(RegistroAltaVeriFactu registro, string? xmlOriginal, ConfiguracionEnvioVeriFactu configuracion)
    {
        Llamadas.Add(("REENVIO", registro, xmlOriginal));
        return Respuestas.Count > 0 ? Respuestas.Dequeue() : Aceptada("CSV" + Llamadas.Count);
    }

    /// <summary>Respuestas encoladas de la consulta de registros propios; si no queda ninguna, la AEAT no tiene la factura.</summary>
    public Queue<RespuestaConsultaVeriFactu> Consultas { get; } = new();
    public List<ConsultaFacturaVeriFactu> Consultadas { get; } = [];

    public RespuestaConsultaVeriFactu Consultar(ConsultaFacturaVeriFactu consulta, ConfiguracionEnvioVeriFactu configuracion)
    {
        Consultadas.Add(consulta);
        return Consultas.Count > 0 ? Consultas.Dequeue() : new RespuestaConsultaVeriFactu(SituacionConsultaVeriFactu.NoEncontrada);
    }
}

/// <summary>Validar con VeriFactu activado contra una copia de pruebas y una AEAT simulada: nada sale a la red.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class VeriFactuAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly ContextoSociedadEjercicio _ctx = new("T01", 9001, 2026);
    private readonly RelojFijo _reloj = new(new DateTime(2026, 3, 10, 10, 0, 0));
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();
    private readonly AeatSimulada _aeat = new();
    private readonly X509Certificate2 _certificado = Certificado();
    private bool _conCertificado = true;
    private int _idCliente;

    public void Dispose()
    {
        _certificado.Dispose();
        _copia.Dispose();
        try { Directory.Delete(_carpeta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static X509Certificate2 Certificado()
    {
        using var rsa = RSA.Create(2048);
        var peticion = new CertificateRequest("CN=EMISOR FICTICIO, O=Sociedad sintética SL, C=ES", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return peticion.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
    }

    private IBaseDatos Bd => _copia.Bd();
    private CatalogoCuentasAccess Cuentas => new(Bd);
    private ServicioRoles Roles => new(Bd, Cuentas);

    private ServicioFacturas Servicio()
    {
        var sociedades = new ServicioSociedadesAccess(Bd);
        var contabilizador = new ContabilizadorVentas(Bd, new MotorAsientosAccess(Bd, reloj: _reloj), Cuentas, Roles, sociedades, _reloj);
        var lector = new LectorConfiguracionVeriFactu(Bd, (_, _) => _conCertificado ? _certificado : null);
        return new ServicioFacturas(Bd, sociedades, new RepositorioTercerosAccess(Bd, _reloj), Roles, Cuentas, contabilizador, reloj: _reloj,
            veriFactu: new ServicioVeriFactu(Bd, _aeat, lector, _reloj));
    }

    private async Task<int> Contar(string sql, params object?[] p) => Convert.ToInt32(await Bd.EjecutarAsync(s => s.EscalarAsync(sql, p)));

    private async Task PrepararAsync()
    {
        await DatosSinteticos.SociedadAsync(Bd, "T01", "Sociedad sintética SL");
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ? WHERE IdSociedad = ?", "Calle Sintética 1", "08001", "Barcelona", "T01"));
        await DatosSinteticos.EjercicioAsync(Bd, 9001, "T01", 2026);
        await DatosSinteticos.TiposIvaAsync(Bd, 21m, 10m, 0m);
        await Bd.EjecutarAsync(async s =>
        {
            foreach (var (tipo, descripcion, rect) in new[] { ("F1", "Factura", false), ("R1", "Rectificativa (art. 80.1, 2 y 6)", true), ("R4", "Rectificativa (resto)", true) })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = ?", tipo)) == 0)
                    await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES (?, ?, ?)", tipo, descripcion, rect);
            foreach (var (id, nombre) in new[] { ((byte)0, "Pendiente de validar"), ((byte)1, "Validada"), ((byte)2, "Rectificada"), ((byte)3, "Borrador"), ((byte)4, "Rectificación pendiente") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", id)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", id, nombre, id == 3, id == 2);
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Facturas 2026", 1, 99999, "F2026", false, true);
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Rectificativas 2026", 1, 99999, "R2026", true, false);

            // VeriFactu activado, con carpeta de datos, identificación del sistema y la empresa con certificado.
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, VeriFactuActivo) VALUES (?, ?)", (byte)1, true);
            await s.EjecutarAsync("UPDATE Configuracion SET VeriFactuActivo = ?, RutaDatosVeriFactu = ?, SistemaInformaticoNombreRazon = ?, SistemaInformaticoNIF = ?, " +
                "SistemaInformaticoNombre = ?, SistemaId = ?, SistemaInformaticoVersion = ?, SistemaInformaticoNumeroInstalacion = ?",
                true, _carpeta, "Productor sintético SL", "B12345674", "ProContaVF", "PV", "1.0", "PRUEBAS-01");
            await s.EjecutarAsync("INSERT INTO VeriFactuConfiguracion (IdVeriFactuConfiguracion, IdSociedad, CertificateThumbprint, Entorno) VALUES (?, ?, ?, ?)",
                9001, "T01", _certificado.Thumbprint, "PRODUCCION");
            return 0;
        });
        foreach (var (codigo, nombre) in new[] { ("4300001", "Cliente sintético"), ("7520001", "Ingresos por arrendamientos"), ("4770021", "IVA repercutido 21") })
            Assert.True((await Cuentas.AltaAsync(_ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);

        var t = await new RepositorioTercerosAccess(Bd, _reloj).GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Inquilina Sintética SL", Nif = "B87654323", Direccion = "Calle Mayor 1", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724" }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        _idCliente = (await Roles.AsegurarClienteAsync(t.Valor.IdTercero)).Valor;
        var cuenta = (await Cuentas.ResolverAsync(_ctx, "4300001")).Valor;
        Assert.True((await Roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, _idCliente, "T01", cuenta.IdIdentidadContable)).EsCorrecto);
    }

    private async Task<FacturaVenta> BorradorAsync(ServicioFacturas servicio)
    {
        var f = (await servicio.NuevoBorradorAsync(_ctx)).Valor;
        f.IdCliente = _idCliente;
        f.Descripcion = "Alquiler del local, marzo 2026";
        var l = new LineaFacturaVenta { Nombre = "Renta marzo", PrecioUnitario = 1000m, CuentaContable = "7520001" };
        l.Recalcular();
        f.AnadirLinea(l);
        var r = await servicio.GuardarBorradorAsync(f, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    /// <summary>Los intentos de la factura como «número estado xml», para comparar de un vistazo.</summary>
    private async Task<IReadOnlyList<string>> EnviosAsync(int idFactura) =>
        await Bd.EjecutarAsync(s => s.ConsultarAsync("SELECT e.NumeroIntento, e.EstadoEnvio, r.ResultCode, e.XMLSolicitud FROM VeriFactuEnvios AS e " +
            "LEFT JOIN VeriFactuRespuestas AS r ON r.IdEnvio = e.IdEnvio WHERE e.IdFactura = ? ORDER BY e.NumeroIntento",
            r => $"{r.Entero("NumeroIntento")} {r.Texto("EstadoEnvio")}/{r.Texto("ResultCode")} {r.Texto("XMLSolicitud")}", idFactura));

    [Fact]
    public async Task Aceptada_por_la_AEAT_queda_validada_con_su_asiento_y_el_intento_registrado()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);

        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);

        Assert.True(v.Validada && v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)) + v.VeriFactu?.Resultado.Mensaje);
        Assert.Equal(EstadoFactura.Validada, v.Factura!.Estado);
        Assert.False(v.Factura.SinVeriFactu);
        Assert.NotNull(v.Factura.IdAsientoContable);
        Assert.Equal("CSV1", v.VeriFactu!.Csv);
        var (tipo, registro, _) = Assert.Single(_aeat.Llamadas);
        Assert.Equal("ALTA", tipo);
        Assert.Equal("F20260001", registro.NumeroFactura);
        Assert.Equal(1210m, registro.ImporteTotal);
        Assert.Equal(new DestinatarioVeriFactu("Inquilina Sintética SL", "B87654323", null, null), registro.Destinatario);
        Assert.Equal(["1 RESPONDIDO/ACEPTADO <alta csv=\"CSV1\"/>"], await EnviosAsync(b.IdFactura));
        Assert.Equal("CSV1", await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT r.CSV FROM VeriFactuRespuestas AS r INNER JOIN VeriFactuEnvios AS e ON r.IdEnvio = e.IdEnvio WHERE e.IdFactura = ?", b.IdFactura)));
        Assert.Contains((await servicio.ObtenerAsync(b.IdFactura))!.LineasHistorial, h => h.Contains("Aceptada por la AEAT"));
        // Ya enviada: no se puede modificar ni deshacer su exportación.
        Assert.False(await servicio.SePuedeModificarAsync(v.Factura));
    }

    [Fact]
    public async Task Rechazada_queda_numerada_y_pendiente_sin_asiento_y_el_reintento_es_un_alta_nueva()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(new RespuestaAeatVeriFactu { EstadoEnvioBiblioteca = "Incorrecto", CodigoError = "1100", DescripcionError = "Valor incorrecto.", XmlSolicitud = "<alta n=\"1\"/>" });

        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);

        Assert.True(v.Validada);
        Assert.True(v.PendienteAeat);
        Assert.False(v.Contabilizada);
        Assert.Equal("F20260001", v.Factura!.NumeroFactura);
        Assert.Equal(EstadoFactura.PendienteValidar, v.Factura.Estado);
        Assert.Null(v.Factura.IdAsientoContable);
        Assert.Contains("Valor incorrecto", v.MotivoPendiente);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM Asientos WHERE MotorPropietario = ?", AsientoVenta.MotorPropietario));

        var r = await servicio.EnviarAVeriFactuAsync(b.IdFactura, _actor);

        Assert.True(r.Contabilizada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        Assert.Equal(["ALTA", "ALTA"], _aeat.Llamadas.Select(l => l.Tipo));
        Assert.Equal(["1 RESPONDIDO/RECHAZADO <alta n=\"1\"/>", "2 RESPONDIDO/ACEPTADO <alta csv=\"CSV2\"/>"], await EnviosAsync(b.IdFactura));
        Assert.Equal("F20260001", r.Factura!.NumeroFactura);

        // Aceptada, no se vuelve a enviar.
        var otra = await servicio.EnviarAVeriFactuAsync(b.IdFactura, _actor);
        Assert.False(otra.Validada);
        Assert.Contains(otra.Incidencias, i => i.Codigo == "Facturas.NoPendiente");
        Assert.Equal(2, _aeat.Llamadas.Count);
    }

    [Fact]
    public async Task Tras_una_comunicacion_dudosa_se_reenvia_el_mismo_registro()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(new RespuestaAeatVeriFactu { FalloComunicacion = true, DescripcionError = "Se agotó el tiempo de espera", XmlSolicitud = "<alta huella=\"H1\"/>", Huella = "H1" });

        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
        Assert.True(v.PendienteAeat);
        Assert.Equal(EstadoEnvioVeriFactu.ComunicacionDudosa, v.VeriFactu!.Resultado.Estado);

        _aeat.Respuestas.Enqueue(AeatSimulada.Aceptada("CSV-R") with { XmlSolicitud = null });
        var r = await servicio.EnviarAVeriFactuAsync(b.IdFactura, _actor);

        Assert.True(r.Contabilizada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        Assert.Equal(("REENVIO", "<alta huella=\"H1\"/>"), (_aeat.Llamadas[1].Tipo, _aeat.Llamadas[1].Xml));
        // El reenvío guarda el mismo XML que el intento dudoso.
        Assert.Equal(["1 ENVIANDO/COMUNICACION_DUDOSA <alta huella=\"H1\"/>", "2 RESPONDIDO/ACEPTADO <alta huella=\"H1\"/>"], await EnviosAsync(b.IdFactura));
    }

    [Fact]
    public async Task Una_factura_con_fecha_futura_se_emite_con_la_fecha_de_hoy()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        b.FechaFactura = new DateTime(2026, 4, 1);
        b = (await servicio.GuardarBorradorAsync(b, _actor)).Valor;

        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor, aceptarAvisos: true);

        Assert.True(v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)));
        Assert.Equal(new DateTime(2026, 3, 10), v.Factura!.FechaFactura);
        Assert.Equal(new DateTime(2026, 3, 10), _aeat.Llamadas[0].Registro.FechaExpedicion);
        Assert.Contains(v.Factura.LineasHistorial, h => h.Contains("Fecha de factura cambiada del 01/04/2026"));
    }

    [Fact]
    public async Task Una_pendiente_rechazada_se_reenvia_con_la_ficha_del_cliente_corregida()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(new RespuestaAeatVeriFactu { EstadoEnvioBiblioteca = "Incorrecto", CodigoError = "4109", DescripcionError = "El NIF no está identificado." });
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).PendienteAeat);

        var repo = new RepositorioTercerosAccess(Bd, _reloj);
        var t = (await servicio.TerceroDeClienteAsync(_idCliente))!;
        t.RazonSocial = "Inquilina Corregida SL";
        Assert.True((await repo.GuardarAsync(t, _actor)).EsCorrecto);

        var r = await servicio.EnviarAVeriFactuAsync(b.IdFactura, _actor);
        Assert.True(r.Contabilizada, string.Join(" | ", r.Incidencias.Select(i => i.Mensaje)));
        Assert.Equal("Inquilina Corregida SL", _aeat.Llamadas[1].Registro.Destinatario!.Nombre);
        Assert.Equal("Inquilina Corregida SL", r.Factura!.Cliente.RazonSocial);
    }

    [Fact]
    public async Task Sin_certificado_no_se_numera_y_se_dice_como_resolverlo()
    {
        await PrepararAsync();
        _conCertificado = false;
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);

        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);

        Assert.False(v.Validada);
        var falta = Assert.Single(v.Incidencias, i => i.Codigo == "Facturas.VeriFactuConfiguracion");
        Assert.Contains("no está instalado en este equipo", falta.Mensaje);
        Assert.Null((await servicio.ObtenerAsync(b.IdFactura))!.NumeroFactura);
        Assert.Empty(_aeat.Llamadas);
        Assert.Equal(0, await Contar("SELECT COUNT(*) FROM VeriFactuEnvios"));
    }

    [Fact]
    public async Task Una_empresa_en_pruebas_no_envia_desde_la_bd_real()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE VeriFactuConfiguracion SET Entorno = ? WHERE IdSociedad = ?", "PRUEBAS", "T01"));
        var esquema = await Bd.EjecutarAsync(s => Task.FromResult(s.LeerEsquema().ExisteColumna("Configuracion", "EntornoPruebas")));
        if (esquema) await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET EntornoPruebas = ?", false));

        var estado = await new LectorConfiguracionVeriFactu(Bd, (_, _) => _certificado).ObtenerAsync("T01");
        Assert.False(estado.Completa);
        Assert.Contains(estado.Faltas, f => f.Contains("entorno de pruebas"));

        if (!esquema) return;
        // En la copia de pruebas siempre se envía a Pruebas, con su propia cadena.
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET EntornoPruebas = ?", true));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE VeriFactuConfiguracion SET Entorno = ? WHERE IdSociedad = ?", "PRODUCCION", "T01"));
        var copia = await new LectorConfiguracionVeriFactu(Bd, (_, _) => _certificado).ObtenerAsync("T01");
        Assert.True(copia.Completa, string.Join(" ", copia.Faltas));
        Assert.Equal(EntornoVeriFactu.Pruebas, copia.Configuracion!.Entorno);
        Assert.Equal(Path.Combine(_carpeta, "PRUEBAS"), copia.Configuracion.CarpetaDatos);
    }


    // ---------- entrega 2: volver a borrador, rectificativas y programadas (facturacion/verifactu/recuperacion-rectificativas) ----------

    private static RespuestaAeatVeriFactu Rechazo(string xml = "<alta rechazada/>") =>
        new() { EstadoEnvioBiblioteca = "Incorrecto", CodigoError = "1100", DescripcionError = "Valor incorrecto.", XmlSolicitud = xml };

    private static RespuestaAeatVeriFactu Dudosa(string xml = "<alta dudosa/>") =>
        new() { FalloComunicacion = true, DescripcionError = "Se agotó el tiempo de espera", XmlSolicitud = xml, Huella = "H1" };

    /// <summary>Caso 13 (rechazada): la AEAT no la tiene, vuelve a borrador con su número y su fecha, se corrige y se valida con un alta nueva.</summary>
    [Fact]
    public async Task Una_pendiente_rechazada_vuelve_a_borrador_con_su_numero_y_se_valida_de_nuevo()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(Rechazo());
        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
        Assert.True(v.PendienteAeat);
        var fecha = v.Factura!.FechaFactura;

        var r = await servicio.VolverABorradorAsync(b.IdFactura, _actor);

        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.Equal(DesenlaceVolverABorrador.Borrador, r.Valor.Desenlace);
        var borrador = (await servicio.ObtenerAsync(b.IdFactura))!;
        Assert.Equal(EstadoFactura.Borrador, borrador.Estado);
        Assert.Equal("F20260001", borrador.NumeroFactura);
        Assert.Equal(fecha, borrador.FechaFactura);
        Assert.Contains(borrador.LineasHistorial, h => h.Contains("Vuelve a borrador con su número F20260001") && h.Contains("rechazó"));
        var consulta = Assert.Single(_aeat.Consultadas);
        Assert.Equal("F20260001", consulta.NumeroFactura);
        // No se puede eliminar (dejaría un hueco), ni cambiar su fecha o su serie.
        Assert.Equal("Facturas.NoEsBorrador", (await servicio.EliminarBorradorAsync(b.IdFactura, borrador.Version, _actor)).Error!.Codigo);
        borrador.FechaFactura = new DateTime(2026, 3, 1);
        borrador.Lineas[0].PrecioUnitario = 1100m;
        borrador.Lineas[0].Recalcular();
        var guardado = await servicio.GuardarBorradorAsync(borrador, _actor);
        Assert.True(guardado.EsCorrecto, guardado.Error?.ToString());
        Assert.Equal(fecha, guardado.Valor.FechaFactura);
        Assert.Equal(1331m, guardado.Valor.Totales.ImporteTotal);

        var otra = await servicio.ValidarAsync(b.IdFactura, guardado.Valor.Version, _actor);

        Assert.True(otra.Contabilizada, string.Join(" | ", otra.Incidencias.Select(i => i.Mensaje)) + otra.VeriFactu?.Resultado.Mensaje);
        Assert.Equal("F20260001", otra.Factura!.NumeroFactura);
        Assert.Equal(["ALTA", "ALTA"], _aeat.Llamadas.Select(l => l.Tipo));
        Assert.Equal(1331m, _aeat.Llamadas[1].Registro.ImporteTotal);
        // La serie no ha gastado otro número: la siguiente es la 0002.
        var siguiente = await BorradorAsync(servicio);
        Assert.Equal("F20260002", (await servicio.ValidarAsync(siguiente.IdFactura, siguiente.Version, _actor)).Factura!.NumeroFactura);
        await Invariantes.EnBaseDeDatosAsync(Bd, servicio);
    }

    /// <summary>Caso 13 (no encontrada antes y después de 5 minutos): tras un envío dudoso hay que esperar; luego vuelve y se valida con un alta nueva, no un reenvío.</summary>
    [Fact]
    public async Task Tras_un_envio_dudoso_solo_vuelve_a_borrador_pasados_5_minutos()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(Dudosa());
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).PendienteAeat);

        _reloj.Ahora = _reloj.Ahora.AddMinutes(3);
        var antes = await servicio.VolverABorradorAsync(b.IdFactura, _actor);
        Assert.Equal(DesenlaceVolverABorrador.Esperar, antes.Valor.Desenlace);
        Assert.Contains("10:05", antes.Valor.Mensaje);
        Assert.Equal(EstadoFactura.PendienteValidar, (await servicio.ObtenerAsync(b.IdFactura))!.Estado);

        _reloj.Ahora = _reloj.Ahora.AddMinutes(3);
        var despues = await servicio.VolverABorradorAsync(b.IdFactura, _actor);
        Assert.Equal(DesenlaceVolverABorrador.Borrador, despues.Valor.Desenlace);
        Assert.Equal(2, _aeat.Consultadas.Count);

        var borrador = (await servicio.ObtenerAsync(b.IdFactura))!;
        var v = await servicio.ValidarAsync(b.IdFactura, borrador.Version, _actor);
        Assert.True(v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)) + v.VeriFactu?.Resultado.Mensaje);
        // El intento dudoso es de antes de volver a borrador: no se reenvía su XML, se da un alta nueva.
        Assert.Equal(["ALTA", "ALTA"], _aeat.Llamadas.Select(l => l.Tipo));
        Assert.Equal(["1 ENVIANDO/COMUNICACION_DUDOSA <alta dudosa/>", "2 RESPONDIDO/ACEPTADO <alta csv=\"CSV2\"/>"], await EnviosAsync(b.IdFactura));
    }

    /// <summary>Caso 13 (encontrada) y 12: si la AEAT la tiene aceptada, queda validada con su asiento y no vuelve a borrador ni se reenvía.</summary>
    [Fact]
    public async Task Si_la_AEAT_ya_la_tiene_queda_validada_y_no_vuelve_a_borrador()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(Dudosa());
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).PendienteAeat);
        _aeat.Consultas.Enqueue(new RespuestaConsultaVeriFactu(SituacionConsultaVeriFactu.Encontrada, "Correcto"));

        var r = await servicio.VolverABorradorAsync(b.IdFactura, _actor);

        Assert.Equal(DesenlaceVolverABorrador.Validada, r.Valor.Desenlace);
        var f = (await servicio.ObtenerAsync(b.IdFactura))!;
        Assert.Equal(EstadoFactura.Validada, f.Estado);
        Assert.NotNull(f.IdAsientoContable);
        Assert.Contains(f.LineasHistorial, h => h.Contains("ya la tenía aceptada"));
        Assert.Equal(["1 RESPONDIDO/ACEPTADO <alta dudosa/>"], await EnviosAsync(b.IdFactura));
        // Enviar otra vez no transmite nada.
        Assert.Contains((await servicio.EnviarAVeriFactuAsync(b.IdFactura, _actor)).Incidencias, i => i.Codigo == "Facturas.NoPendiente");
        Assert.Single(_aeat.Llamadas);
    }

    /// <summary>Caso 13 (sin respuesta) y 12 (duplicado de uno anulado): sigue pendiente, sin tocar nada.</summary>
    [Theory]
    [InlineData(SituacionConsultaVeriFactu.NoDisponible, null)]
    [InlineData(SituacionConsultaVeriFactu.Encontrada, "Anulado")]
    public async Task Sin_respuesta_de_la_AEAT_o_con_el_registro_anulado_sigue_pendiente(SituacionConsultaVeriFactu situacion, string? estado)
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(Rechazo());
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).PendienteAeat);
        _aeat.Consultas.Enqueue(new RespuestaConsultaVeriFactu(situacion, estado, "Sin conexión"));

        var r = await servicio.VolverABorradorAsync(b.IdFactura, _actor);

        Assert.Equal(DesenlaceVolverABorrador.SiguePendiente, r.Valor.Desenlace);
        var f = (await servicio.ObtenerAsync(b.IdFactura))!;
        Assert.Equal(EstadoFactura.PendienteValidar, f.Estado);
        Assert.Null(f.IdAsientoContable);
    }

    /// <summary>Si nunca llegó a transmitirse (error previo al envío), la AEAT no puede tenerla: vuelve sin consultar.</summary>
    [Fact]
    public async Task Una_pendiente_que_nunca_salio_vuelve_a_borrador_sin_consultar()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(new RespuestaAeatVeriFactu { FalloPrevio = true, CodigoError = "VALIDACION", DescripcionError = "Falta un dato." });
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).PendienteAeat);

        var r = await servicio.VolverABorradorAsync(b.IdFactura, _actor);

        Assert.Equal(DesenlaceVolverABorrador.Borrador, r.Valor.Desenlace);
        Assert.Empty(_aeat.Consultadas);
    }

    /// <summary>Caso 8: rectificativa R1 con la factura rectificada informada; la original pasa a Rectificada solo con la aceptación.</summary>
    [Fact]
    public async Task Una_rectificativa_R1_se_envia_con_la_original_y_la_deja_rectificada()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        var original = (await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).Factura!;

        var rect = await servicio.CrearRectificativaAsync(original.IdFactura, "Devolución de la fianza mal facturada", _ctx, _actor, "R1");
        Assert.True(rect.EsCorrecto, rect.Error?.ToString());
        Assert.Equal("R1", rect.Valor.TipoFactura);
        // La R5 es solo para rectificar simplificadas: no se acepta y se queda R1.
        rect.Valor.TipoFactura = "R5";
        var guardada = await servicio.GuardarBorradorAsync(rect.Valor, _actor);
        Assert.Equal("R1", guardada.Valor.TipoFactura);
        _aeat.Respuestas.Enqueue(Rechazo());
        var pendiente = await servicio.ValidarAsync(guardada.Valor.IdFactura, guardada.Valor.Version, _actor);
        Assert.True(pendiente.PendienteAeat);
        Assert.Equal(EstadoFactura.RectificacionPendiente, (await servicio.ObtenerAsync(original.IdFactura))!.Estado);

        // Vuelve a borrador: la original sigue pendiente de rectificar y la rectificativa no se puede eliminar.
        Assert.Equal(DesenlaceVolverABorrador.Borrador, (await servicio.VolverABorradorAsync(guardada.Valor.IdFactura, _actor)).Valor.Desenlace);
        Assert.Equal(EstadoFactura.RectificacionPendiente, (await servicio.ObtenerAsync(original.IdFactura))!.Estado);
        var borrador = (await servicio.ObtenerAsync(guardada.Valor.IdFactura))!;
        Assert.False((await servicio.EliminarBorradorAsync(borrador.IdFactura, borrador.Version, _actor)).EsCorrecto);

        var v = await servicio.ValidarAsync(borrador.IdFactura, borrador.Version, _actor);

        Assert.True(v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)) + v.VeriFactu?.Resultado.Mensaje);
        var registro = _aeat.Llamadas[^1].Registro;
        Assert.Equal("R1", registro.TipoFactura);
        Assert.Equal("I", registro.TipoRectificativa);
        var rectificada = Assert.Single(registro.Rectificadas);
        Assert.Equal(("F20260001", original.FechaFactura!.Value.Date), (rectificada.NumeroFactura, rectificada.FechaExpedicion));
        Assert.Equal(-1210m, registro.ImporteTotal);
        Assert.Equal(EstadoFactura.Rectificada, (await servicio.ObtenerAsync(original.IdFactura))!.Estado);
        await Invariantes.EnBaseDeDatosAsync(Bd, servicio);
    }

    /// <summary>Caso 15: programadas en lote con validación; un rechazo no detiene el lote y la pendiente no cuenta como validada (ni sale por correo).</summary>
    [Fact]
    public async Task En_un_lote_de_programadas_un_rechazo_no_detiene_a_las_demas()
    {
        await PrepararAsync();
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET Nombre = ?, CuentaSuplido = ? WHERE IdSociedadEjercicio = ?", "Sociedad sintética SL (2026)", "5550001", 9001));
        var facturas = Servicio();
        var programadas = new ProConta.Facturacion.Programadas.ServicioProgramadas(Bd, new ServicioSociedadesAccess(Bd), facturas, reloj: _reloj);
        var p = (await programadas.NuevaAsync(_ctx)).Valor;
        p.FechaInicio = new DateTime(2026, 1, 1);
        p.DiaEmision = 31;
        p.AlGenerar = ProConta.Facturacion.Programadas.AlGenerar.Validar;
        p.EnviarPorEmail = true;
        p.Plantilla.IdCliente = _idCliente;
        p.Plantilla.Descripcion = "Alquiler mensual del local %FECHAINICIO% - %FECHAFIN%";
        p.Plantilla.FechaInicioValidez = new DateTime(2026, 1, 1);
        p.Plantilla.FechaFinValidez = new DateTime(2026, 1, 31);
        var l = new LineaFacturaVenta { Nombre = "Renta", PrecioUnitario = 1000m, CuentaContable = "7520001" };
        l.Recalcular();
        p.Plantilla.AnadirLinea(l);
        var guardada = await programadas.GuardarAsync(p, _actor);
        Assert.True(guardada.Guardada, string.Join(" | ", guardada.Incidencias.Select(i => i.Mensaje)));
        _aeat.Respuestas.Enqueue(Rechazo());

        var lote = (await programadas.GenerarAsync(_ctx, _reloj.Ahora.Date, [guardada.Programada!.IdFacturaProgramada], _actor)).Valor;

        Assert.Equal(2, lote.Facturas.Count);
        var (rechazada, aceptada) = (lote.Facturas[0], lote.Facturas[1]);
        Assert.False(rechazada.Validada);
        Assert.True(rechazada.PendienteAeat);
        Assert.Equal("F20260001", rechazada.Rotulo);
        Assert.True(aceptada.Validada);
        Assert.False(aceptada.PendienteAeat);
        var incidencia = Assert.Single(lote.Incidencias);
        Assert.Contains("pendiente de validar", incidencia);
        Assert.DoesNotContain("borrador", incidencia);
        Assert.Equal(EstadoFactura.PendienteValidar, (await facturas.ObtenerAsync(rechazada.IdFactura))!.Estado);
        Assert.Equal(EstadoFactura.Validada, (await facturas.ObtenerAsync(aceptada.IdFactura))!.Estado);
    }

    [Fact]
    public async Task El_turno_de_envio_es_de_uno_en_uno()
    {
        var carpeta = Path.Combine(_carpeta, "turno");
        using (var primero = await BloqueoEnvioVeriFactu.TomarAsync(carpeta, TimeSpan.FromSeconds(1)))
        {
            Assert.NotNull(primero);
            Assert.Null(await BloqueoEnvioVeriFactu.TomarAsync(carpeta, TimeSpan.FromMilliseconds(300)));
        }
        using var despues = await BloqueoEnvioVeriFactu.TomarAsync(carpeta, TimeSpan.FromSeconds(1));
        Assert.NotNull(despues);
    }

    // ---------- entrega 3: PDF con QR, marca de pruebas y correo (facturacion/verifactu/pdf-qr) ----------

    /// <summary>Generador de PDF que no genera nada: guarda lo que recibe la plantilla.</summary>
    private sealed class GeneradorEspia : ProConta.Informes.IGeneradorPdfFactura
    {
        public List<(ProConta.Informes.PlantillaFactura Plantilla, ProConta.Informes.DatosFacturaPdf Datos)> Llamadas { get; } = [];

        public byte[] Generar(ProConta.Informes.PlantillaFactura plantilla, ProConta.Informes.DatosFacturaPdf datos, IReadOnlyList<ProConta.Informes.LineaFacturaPdf> lineas,
            IReadOnlyList<ProConta.Informes.ResumenFacturaPdf> resumen)
        {
            Llamadas.Add((plantilla, datos));
            return [0x25, 0x50, 0x44, 0x46];
        }
    }

    private async Task<string> CarpetaDocumentosAsync()
    {
        var raiz = Path.Combine(_carpeta, "documentos");
        Directory.CreateDirectory(raiz);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET RutaDocumentos = ? WHERE IdSociedad = ?", raiz, "T01"));
        return raiz;
    }

    [Fact]
    public async Task Aceptada_su_PDF_lleva_el_QR_del_envio_aceptado_y_regenerarlo_no_lo_cambia()
    {
        await PrepararAsync();
        await CarpetaDocumentosAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
        Assert.True(v.Contabilizada, string.Join(" | ", v.Incidencias.Select(i => i.Mensaje)));
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE VeriFactuEnvios SET Entorno = ? WHERE IdFactura = ?", "PRODUCCION", b.IdFactura));
        var generador = new GeneradorEspia();
        var pdf = new ProConta.Facturacion.Documentos.ServicioPdfFacturas(Bd, servicio, new ServicioSociedadesAccess(Bd), generador, reloj: _reloj);

        var primero = await pdf.ObtenerAsync(b.IdFactura, _actor);
        Assert.True(primero.EsCorrecto, primero.Error?.ToString());
        Assert.False(primero.Valor.EsProforma);
        var huella = await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT Huella FROM VeriFactuEnvios WHERE IdFactura = ?", b.IdFactura));
        Assert.True((await pdf.ObtenerAsync(b.IdFactura, _actor, regenerar: true)).EsCorrecto);

        Assert.Equal(2, generador.Llamadas.Count);
        Assert.All(generador.Llamadas, l =>
        {
            Assert.Equal(ProConta.Informes.PlantillaFactura.Factura, l.Plantilla);
            Assert.Equal("F20260001", l.Datos.Numero);
            Assert.Equal("https://prewww2.aeat.es/qr", l.Datos.QrUrl);
            Assert.Equal("", l.Datos.Aviso);
        });
        // Regenerar no cambia número, huella ni QR, y no reenvía nada.
        Assert.Equal("F20260001", (await servicio.ObtenerAsync(b.IdFactura))!.NumeroFactura);
        Assert.Equal(huella, await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT Huella FROM VeriFactuEnvios WHERE IdFactura = ?", b.IdFactura)));
        Assert.Single(_aeat.Llamadas);
    }

    [Fact]
    public async Task Aceptada_en_el_entorno_de_pruebas_lleva_la_marca_de_pruebas_y_sin_URL_guardada_se_calcula()
    {
        await PrepararAsync();
        await CarpetaDocumentosAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).Contabilizada);
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE VeriFactuEnvios SET Entorno = ?, URLValidacion = NULL WHERE IdFactura = ?", "PRUEBAS", b.IdFactura));
        var generador = new GeneradorEspia();
        var pdf = new ProConta.Facturacion.Documentos.ServicioPdfFacturas(Bd, servicio, new ServicioSociedadesAccess(Bd), generador, reloj: _reloj);

        Assert.True((await pdf.ObtenerAsync(b.IdFactura, _actor)).EsCorrecto);

        var datos = Assert.Single(generador.Llamadas).Datos;
        Assert.Equal(ProConta.Facturacion.Documentos.VeriFactuPdf.AvisoPruebas, datos.Aviso);
        var nif = (string)(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT NifEmisor FROM Facturas WHERE IdFactura = ?", b.IdFactura)))!;
        Assert.Equal($"https://prewww2.aeat.es/wlpl/TIKE-CONT/ValidarQR?nif={nif.Trim()}&numserie=F20260001&fecha=10-03-2026&importe=1210.00", datos.QrUrl);
        var aceptacion = await servicio.AceptacionVeriFactuAsync(b.IdFactura);
        Assert.True(aceptacion!.Pruebas);
        Assert.Equal("CSV1", aceptacion.Csv);
    }

    [Fact]
    public async Task Pendiente_de_la_AEAT_su_PDF_es_temporal_sin_QR_y_no_se_envia_por_correo()
    {
        await PrepararAsync();
        var raiz = await CarpetaDocumentosAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        _aeat.Respuestas.Enqueue(new RespuestaAeatVeriFactu { FalloComunicacion = true, DescripcionError = "Sin conexión", XmlSolicitud = "<alta/>", Huella = "H1", UrlValidacion = "https://prewww2.aeat.es/qr" });
        var v = await servicio.ValidarAsync(b.IdFactura, b.Version, _actor);
        Assert.True(v.PendienteAeat);
        var generador = new GeneradorEspia();
        var pdf = new ProConta.Facturacion.Documentos.ServicioPdfFacturas(Bd, servicio, new ServicioSociedadesAccess(Bd), generador, reloj: _reloj);

        var r = await pdf.ObtenerAsync(b.IdFactura, _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(r.Valor.EsProforma);
        Assert.DoesNotContain(raiz, r.Valor.Ruta);
        Assert.Null(await Bd.EjecutarAsync(s => s.EscalarAsync("SELECT PDFFactura FROM Facturas WHERE IdFactura = ?", b.IdFactura)));
        var datos = Assert.Single(generador.Llamadas).Datos;
        Assert.Equal("F20260001", datos.Numero);
        Assert.Equal("", datos.QrUrl);
        Assert.Equal(ProConta.Facturacion.Documentos.VeriFactuPdf.AvisoPendiente, datos.Aviso);
        try { File.Delete(r.Valor.Ruta); } catch (IOException) { }

        var correo = await new ProConta.Facturacion.Documentos.PreparadorCorreoFacturas(servicio, pdf, null!, new ServicioSociedadesAccess(Bd)).PrepararAsync(b.IdFactura, _actor);
        Assert.False(correo.EsCorrecto);
        var error = Assert.Single(correo.Errores);
        Assert.Equal("Correo.FacturaPendienteAeat", error.Codigo);
        Assert.Contains("Enviar a VeriFactu", error.AccionCorrectora);
        Assert.Single(generador.Llamadas);
    }

    [Fact]
    public async Task En_una_remesa_si_la_rectificativa_queda_pendiente_de_la_AEAT_no_se_emite_la_nueva()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var b = await BorradorAsync(servicio);
        Assert.True((await servicio.ValidarAsync(b.IdFactura, b.Version, _actor)).Contabilizada);
        _aeat.Respuestas.Enqueue(new RespuestaAeatVeriFactu { FalloComunicacion = true, DescripcionError = "Sin conexión", XmlSolicitud = "<rect/>", Huella = "H2" });
        var antes = await Contar("SELECT COUNT(*) FROM Facturas");

        var r = await new AjustesCobroFacturas(servicio, null!).SustituirAsync(b.IdFactura, 1000m, _ctx, _actor);

        Assert.False(r.EsCorrecto);
        var error = Assert.Single(r.Errores);
        Assert.Equal("Ajustes.RectificativaPendienteAeat", error.Codigo);
        Assert.Contains("Enviar pendientes a VeriFactu", error.AccionCorrectora);
        // Solo se ha creado la rectificativa (numerada y pendiente); la original sigue en «Rectificación pendiente».
        Assert.Equal(antes + 1, await Contar("SELECT COUNT(*) FROM Facturas"));
        Assert.Equal(EstadoFactura.RectificacionPendiente, (await servicio.ObtenerAsync(b.IdFactura))!.Estado);
    }
}

/// <summary>
/// Envío real al entorno de PRUEBAS de la AEAT (facturacion/verifactu, entrega 1), con la biblioteca de verdad y una BD sintética nueva.
/// Solo corre en el equipo del propietario y a propósito: sin PROCONTA_VERIFACTU_HUELLA no hace nada. Variables:
/// PROCONTA_VERIFACTU_HUELLA (huella del certificado instalado), PROCONTA_VERIFACTU_NIF y PROCONTA_VERIFACTU_EMISOR (NIF y razón social del
/// titular), PROCONTA_VERIFACTU_CARPETA (carpeta de datos; la cadena de pruebas va en su subcarpeta PRUEBAS) y, opcionales,
/// PROCONTA_VERIFACTU_CLIENTE_NIF y PROCONTA_VERIFACTU_CLIENTE (cliente; por defecto, el propio emisor). Nunca envía a producción.
/// </summary>
[Trait("Categoria", "AeatPruebas")]
[Trait("Area", "Facturacion")]
public sealed class VeriFactuAeatPruebasTests(ITestOutputHelper salida) : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");
    private readonly RelojFijo _reloj = new(DateTime.Now);

    public void Dispose() => _copia.Dispose();

    private static string? Variable(string nombre) => Environment.GetEnvironmentVariable(nombre) is { Length: > 0 } v ? v.Trim() : null;

    [Fact]
    public async Task Envia_al_entorno_de_pruebas_de_la_AEAT_y_queda_aceptada()
    {
        if (Variable("PROCONTA_VERIFACTU_HUELLA") is not { } huella) return;
        var nif = Variable("PROCONTA_VERIFACTU_NIF") ?? throw new InvalidOperationException("Falta PROCONTA_VERIFACTU_NIF.");
        var emisor = Variable("PROCONTA_VERIFACTU_EMISOR") ?? throw new InvalidOperationException("Falta PROCONTA_VERIFACTU_EMISOR.");
        var carpeta = Variable("PROCONTA_VERIFACTU_CARPETA") ?? throw new InvalidOperationException("Falta PROCONTA_VERIFACTU_CARPETA.");
        var bd = _copia.Bd();
        var ejercicio = _reloj.Ahora.Year;
        var ctx = new ContextoSociedadEjercicio("T01", 9001, ejercicio);
        var cuentas = new CatalogoCuentasAccess(bd);
        var roles = new ServicioRoles(bd, cuentas);

        await DatosSinteticos.SociedadAsync(bd, "T01", emisor, nif);
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ? WHERE IdSociedad = ?", "Calle de pruebas 1", "08001", "Barcelona", "T01"));
        await DatosSinteticos.EjercicioAsync(bd, 9001, "T01", ejercicio);
        await DatosSinteticos.TiposIvaAsync(bd, 21m, 10m, 0m);
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE SociedadesEjercicios SET CuentaSuplido = ? WHERE IdSociedadEjercicio = ?", "5550001", 9001));
        // Serie única por ejecución: la AEAT de pruebas guarda todo lo recibido y un número repetido sería un duplicado.
        var serie = "VF" + _reloj.Ahora.ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        await bd.EjecutarAsync(async s =>
        {
            foreach (var (tipo, descripcion, rect) in new[] { ("F1", "Factura", false), ("R1", "Rectificativa (art. 80.1, 2 y 6)", true), ("R4", "Rectificativa (resto)", true) })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = ?", tipo)) == 0)
                    await s.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES (?, ?, ?)", tipo, descripcion, rect);
            foreach (var (id, nombre) in new[] { ((byte)0, "Pendiente de validar"), ((byte)1, "Validada"), ((byte)2, "Rectificada"), ((byte)3, "Borrador"), ((byte)4, "Rectificación pendiente") })
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", id)) == 0)
                    await s.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", id, nombre, id == 3, id == 2);
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Pruebas VeriFactu", 1, 99999, serie, false, true);
            await s.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Rectificativas de pruebas", 1, 99999, "R" + serie, true, false);
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, VeriFactuActivo) VALUES (?, ?)", (byte)1, true);
            await s.EjecutarAsync("UPDATE Configuracion SET VeriFactuActivo = ?, RutaDatosVeriFactu = ?, SistemaInformaticoNombreRazon = ?, SistemaInformaticoNIF = ?, " +
                "SistemaInformaticoNombre = ?, SistemaId = ?, SistemaInformaticoVersion = ?, SistemaInformaticoNumeroInstalacion = ?",
                true, carpeta, emisor, nif, "ProContaVF", "PV", "1.0", "PRUEBAS-AEAT-01");
            if (s.LeerEsquema().ExisteColumna("Configuracion", "EntornoPruebas"))
                await s.EjecutarAsync("UPDATE Configuracion SET EntornoPruebas = ?", true);
            await s.EjecutarAsync("INSERT INTO VeriFactuConfiguracion (IdVeriFactuConfiguracion, IdSociedad, CertificateThumbprint, Entorno) VALUES (?, ?, ?, ?)",
                9001, "T01", huella, "PRUEBAS");
            return 0;
        });

        // Nunca a producción: la configuración tiene que salir completa y en Pruebas antes de enviar nada.
        var estado = await new LectorConfiguracionVeriFactu(bd).ObtenerAsync("T01");
        Assert.True(estado.Completa, string.Join(" ", estado.Faltas));
        Assert.Equal(EntornoVeriFactu.Pruebas, estado.Configuracion!.Entorno);

        foreach (var (codigo, nombre) in new[] { ("4300001", "Cliente de pruebas"), ("7520001", "Ingresos"), ("4770021", "IVA 21"), ("4770010", "IVA 10"), ("5550001", "Suplidos") })
            Assert.True((await cuentas.AltaAsync(ctx, new AltaCuenta(codigo, nombre))).EsCorrecto);
        var t = await new RepositorioTercerosAccess(bd, _reloj).GuardarAsync(new Tercero
        {
            TipoPersona = TipoPersona.Juridica, RazonSocial = Variable("PROCONTA_VERIFACTU_CLIENTE") ?? emisor, Nif = Variable("PROCONTA_VERIFACTU_CLIENTE_NIF") ?? nif,
            Direccion = "Calle de pruebas 2", CodigoPostal = "08001", Poblacion = "Barcelona", Pais = "724",
        }, _actor);
        Assert.True(t.EsCorrecto, t.Error?.ToString());
        var idCliente = (await roles.AsegurarClienteAsync(t.Valor.IdTercero)).Valor;
        Assert.True((await roles.AsignarCuentaAsync(ClaseCuentaRol.Cliente, idCliente, "T01", (await cuentas.ResolverAsync(ctx, "4300001")).Valor.IdIdentidadContable)).EsCorrecto);

        var sociedades = new ServicioSociedadesAccess(bd);
        var servicio = new ServicioFacturas(bd, sociedades, new RepositorioTercerosAccess(bd, _reloj), roles, cuentas,
            new ContabilizadorVentas(bd, new MotorAsientosAccess(bd, reloj: _reloj), cuentas, roles, sociedades, _reloj), reloj: _reloj,
            veriFactu: new ServicioVeriFactu(bd, new ClienteAeatBiblioteca(), reloj: _reloj));
        var aceptadas = new List<FacturaVenta>();

        // Caso 1: un tipo de IVA. Caso 2-3: dos tipos y un suplido (fuera del registro).
        var lineas = new[]
        {
            new[] { (1000m, 21m, false) },
            new[] { (500m, 21m, false), (200m, 10m, false), (50m, 0m, true) },
        };
        foreach (var caso in lineas)
        {
            var f = (await servicio.NuevoBorradorAsync(ctx)).Valor;
            f.IdCliente = idCliente;
            f.Descripcion = "Prueba de VeriFactu en el entorno de pruebas de la AEAT";
            foreach (var (precio, iva, suplido) in caso)
            {
                var l = new LineaFacturaVenta { Nombre = suplido ? "Suplido" : "Servicio", PrecioUnitario = precio, TipoIva = iva, EsSuplido = suplido, CuentaContable = "7520001" };
                l.Recalcular();
                f.AnadirLinea(l);
            }
            var b = await servicio.GuardarBorradorAsync(f, _actor);
            Assert.True(b.EsCorrecto, b.Error?.ToString());
            var v = await servicio.ValidarAsync(b.Valor.IdFactura, b.Valor.Version, _actor);
            var envio = v.VeriFactu;
            salida.WriteLine($"{v.Factura?.NumeroFactura}: {envio?.Resultado.Estado} · CSV {envio?.Csv} · huella {envio?.Huella} · {envio?.UrlValidacion} · {envio?.Resultado.Mensaje} {string.Join(" ", v.Incidencias.Select(i => i.Mensaje))}");
            Assert.True(v.Contabilizada, $"{envio?.Resultado.Mensaje} {string.Join(" ", v.Incidencias.Select(i => i.Mensaje))}");
            Assert.False(string.IsNullOrEmpty(envio!.Csv));
            aceptadas.Add(v.Factura!);
        }

        // Entrega 2 (facturacion/verifactu/recuperacion-rectificativas). Consulta de registros propios: la AEAT tiene la primera aceptada.
        var consulta = await new ServicioVeriFactu(bd, new ClienteAeatBiblioteca(), reloj: _reloj).ConsultarAsync(aceptadas[0], null);
        salida.WriteLine($"Consulta de {aceptadas[0].NumeroFactura}: {consulta.Situacion} {consulta.EstadoRegistro} {consulta.Detalle}");
        Assert.True(consulta.Aceptada, $"{consulta.Situacion} {consulta.EstadoRegistro} {consulta.Detalle}");

        // Caso 8 con R1: rectificativa de la primera, con la factura rectificada informada.
        var rect = await servicio.CrearRectificativaAsync(aceptadas[0].IdFactura, "Prueba de rectificativa R1 en el entorno de pruebas", ctx, _actor, "R1");
        Assert.True(rect.EsCorrecto, rect.Error?.ToString());
        var vr = await servicio.ValidarAsync(rect.Valor.IdFactura, rect.Valor.Version, _actor, aceptarAvisos: true);
        salida.WriteLine($"{vr.Factura?.NumeroFactura} (R1 de {aceptadas[0].NumeroFactura}): {vr.VeriFactu?.Resultado.Estado} · CSV {vr.VeriFactu?.Csv} · {vr.VeriFactu?.Resultado.Mensaje} {string.Join(" ", vr.Incidencias.Select(i => i.Mensaje))}");
        Assert.True(vr.Contabilizada, $"{vr.VeriFactu?.Resultado.Mensaje} {string.Join(" ", vr.Incidencias.Select(i => i.Mensaje))}");

        // Rectificativa (R4) de una factura emitida sin VeriFactu: la AEAT no tiene la original, pero se informa igual.
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET VeriFactuActivo = ?", false));
        var sin = (await servicio.NuevoBorradorAsync(ctx)).Valor;
        sin.IdCliente = idCliente;
        sin.Descripcion = "Factura emitida sin VeriFactu para rectificarla con VeriFactu";
        var ls = new LineaFacturaVenta { Nombre = "Servicio", PrecioUnitario = 100m, TipoIva = 21m, CuentaContable = "7520001" };
        ls.Recalcular();
        sin.AnadirLinea(ls);
        var bs = (await servicio.GuardarBorradorAsync(sin, _actor)).Valor;
        var vs = await servicio.ValidarAsync(bs.IdFactura, bs.Version, _actor);
        Assert.True(vs.Contabilizada && vs.Factura!.SinVeriFactu, string.Join(" ", vs.Incidencias.Select(i => i.Mensaje)));
        await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET VeriFactuActivo = ?", true));
        var rs = (await servicio.CrearRectificativaAsync(bs.IdFactura, "Prueba de rectificativa de una factura sin VeriFactu", ctx, _actor)).Valor;
        var vrs = await servicio.ValidarAsync(rs.IdFactura, rs.Version, _actor, aceptarAvisos: true);
        salida.WriteLine($"{vrs.Factura?.NumeroFactura} (R4 de {vs.Factura.NumeroFactura}, sin VeriFactu): {vrs.VeriFactu?.Resultado.Estado} · CSV {vrs.VeriFactu?.Csv} · {vrs.VeriFactu?.Resultado.Mensaje} {string.Join(" ", vrs.Incidencias.Select(i => i.Mensaje))}");
        Assert.True(vrs.Contabilizada, $"{vrs.VeriFactu?.Resultado.Mensaje} {string.Join(" ", vrs.Incidencias.Select(i => i.Mensaje))}");
        salida.WriteLine($"Cadena de pruebas en {estado.Configuracion.CarpetaDatos}");
    }
}
