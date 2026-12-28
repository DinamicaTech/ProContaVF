using ProConta.Compras.Mantenimiento;
using ProConta.Compras.Proveedores;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Compras.Tests;

/// <summary>Titular y NIF del sujeto de un certificado.</summary>
[Trait("Area", "Compras")]
public sealed class SujetoCertificadoTests
{
    [Theory]
    [InlineData("CN=B12345674 EMISOR FICTICIO (R: 12345678Z), OID.2.5.4.97=VATES-B12345674, O=EMISOR FICTICIO SL, C=ES", "B12345674 EMISOR FICTICIO (R: 12345678Z)", "B12345674")]
    [InlineData("CN=\"APELLIDO NOMBRE - 12345678Z\", SERIALNUMBER=IDCES-12345678Z, C=ES", "APELLIDO NOMBRE - 12345678Z", "12345678Z")]
    [InlineData("O=Solo Organizacion, C=ES", "Solo Organizacion", null)]
    public void Saca_el_titular_y_el_nif(string sujeto, string titular, string? nif)
    {
        Assert.Equal(titular, AlmacenCertificados.Titular(sujeto));
        Assert.Equal(nif, AlmacenCertificados.NifDe(sujeto));
    }
}

/// <summary>Elegir el certificado de la empresa y probarlo, contra una copia de pruebas (sin almacén de Windows ni AEAT).</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Compras")]
public sealed class CertificadoEmpresaAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly ContextoMantenimiento _c = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"));

    public void Dispose() => _copia.Dispose();

    [Fact]
    public async Task Se_elige_en_la_ficha_de_cada_empresa_se_guarda_la_huella_y_se_prueba_con_su_nif()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética", Documentos.NifSociedad);
        var instalados = new[] { new CertificadoEquipo("AA11", "EMISOR", "B12345674", new DateTime(2030, 1, 1)) };
        string? consultado = null, sociedad = null;
        var complemento = new ComplementoCertificadoEmpresa(bd, "ident", certificados: () => instalados, consultar:
            (s, nif, _) => { sociedad = s; consultado = nif; return Task.FromResult(new ResultadoNifAeat(true, true, "SOCIEDAD SINTETICA", null)); });

        // La ficha de la empresa T01 (aunque la de trabajo fuera otra) lleva sus campos arriba, en el grupo pedido.
        var r = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([r], _c);
        Assert.Null(r["Huella"]);
        Assert.All(complemento.Campos, c => Assert.Equal("ident", c.Grupo));
        Assert.Equal(2, complemento.Campos[0].Opciones!.Count);

        r["Huella"] = "AA11";
        Assert.True((await complemento.GuardarAsync("T01", r, _c)).EsCorrecto);
        var leida = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([leida], _c);
        Assert.Equal("AA11", leida["Huella"]);
        Assert.Equal("AA11", leida["HuellaGuardada"]);
        Assert.Equal("PRUEBAS", leida["Entorno"]);

        // El entorno de VeriFactu no se cambia al guardar la ficha (facturacion/verifactu/paso-a-produccion 2026-12-04): es de solo lectura.
        Assert.True(complemento.Campos.Single(x => x.Clave == "Entorno").SoloLectura);
        leida["Entorno"] = "PRODUCCION";
        Assert.True((await complemento.GuardarAsync("T01", leida, _c)).EsCorrecto);
        var conEntorno = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([conEntorno], _c);
        Assert.Equal("PRUEBAS", conEntorno["Entorno"]);
        Assert.Equal("AA11", conEntorno["HuellaGuardada"]);

        // En otro equipo sin ese certificado, la huella guardada sigue y se avisa.
        var otro = new ComplementoCertificadoEmpresa(bd, "ident", certificados: () => []);
        var enOtro = new RegistroMantenimiento("T01");
        await otro.CompletarAsync([enOtro], _c);
        Assert.Equal("AA11", enOtro["Huella"]);
        Assert.Contains(otro.Campos[0].Opciones!, o => o.Texto.Contains("No instalado"));

        var prueba = await complemento.EjecutarAsync("probaraeat", leida, _c);
        Assert.True(prueba.EsCorrecto);
        Assert.Contains("SOCIEDAD SINTETICA", prueba.Valor!.Mensaje);
        Assert.Equal(Documentos.NifSociedad, consultado);
        Assert.Equal("T01", sociedad);
    }

    [Fact]
    public async Task Una_empresa_sin_certificado_no_crea_fila_al_guardar()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética", Documentos.NifSociedad);
        var complemento = new ComplementoCertificadoEmpresa(bd, "ident", certificados: () => []);
        var antes = await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM VeriFactuConfiguracion"));
        Assert.True((await complemento.GuardarAsync("T01", new RegistroMantenimiento("T01"), _c)).EsCorrecto);
        Assert.Equal(Convert.ToInt32(antes), Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM VeriFactuConfiguracion"))));
    }

    [Fact]
    public async Task Marcar_la_firma_con_el_mismo_certificado_no_crea_otra_fila()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética", Documentos.NifSociedad);
        var complemento = new ComplementoCertificadoEmpresa(bd, "ident", certificados: () => [new CertificadoEquipo("AA11", "EMISOR", "B12345674", new DateTime(2030, 1, 1))]);
        var r = new RegistroMantenimiento("T01") { ["Huella"] = "AA11" };
        Assert.True((await complemento.GuardarAsync("T01", r, _c)).EsCorrecto);

        // La ficha guardada se vuelve a abrir, se marca la casilla y se guarda: antes intentaba insertar otra vez la fila de la empresa.
        var leida = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([leida], _c);
        Assert.Equal(false, leida["FirmarCertificados"]);
        leida["FirmarCertificados"] = true;
        Assert.True((await complemento.GuardarAsync("T01", leida, _c)).EsCorrecto);
        var marcada = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([marcada], _c);
        Assert.Equal(true, marcada["FirmarCertificados"]);
        Assert.Equal("AA11", marcada["HuellaGuardada"]);
        Assert.Equal(1, Convert.ToInt32(await bd.EjecutarAsync(s => s.EscalarAsync("SELECT COUNT(*) FROM VeriFactuConfiguracion WHERE IdSociedad = 'T01'"))));

        marcada["FirmarCertificados"] = false;
        Assert.True((await complemento.GuardarAsync("T01", marcada, _c)).EsCorrecto);
        var desmarcada = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([desmarcada], _c);
        Assert.Equal(false, desmarcada["FirmarCertificados"]);
    }

    /// <summary>Configuración general completa para VeriFactu (carpeta e identificación del sistema), con datos sintéticos.</summary>
    private static Task ConfiguracionVeriFactuAsync(ProConta.Datos.Persistencia.IBaseDatos bd, bool completa = true) =>
        bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, VeriFactuActivo) VALUES (?, ?)", (byte)1, false);
            await s.EjecutarAsync("UPDATE Configuracion SET RutaDatosVeriFactu = ?, SistemaInformaticoNombreRazon = ?, SistemaInformaticoNIF = ?, " +
                "SistemaInformaticoNombre = ?, SistemaId = ?, SistemaInformaticoVersion = ?, SistemaInformaticoNumeroInstalacion = ?",
                @"C:\VeriFactu", "Productor sintético SL", "B12345674", "ProContaVF", "PV", "1.0", completa ? "PRUEBAS-01" : null);
            return 0;
        });

    [Fact]
    public async Task Pasar_a_produccion_es_de_administrador_comprueba_todo_y_nombra_la_empresa()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética", Documentos.NifSociedad);
        await ConfiguracionVeriFactuAsync(bd, completa: false);
        var instalados = new[] { new CertificadoEquipo("AA11", "EMISOR", "B12345674", new DateTime(2030, 1, 1)) };
        var admin = false;
        var complemento = new ComplementoCertificadoEmpresa(bd, "ident", certificados: () => instalados,
            consultar: (_, _, _) => Task.FromResult(new ResultadoNifAeat(true, true, "SOCIEDAD SINTETICA", null)), puedeProduccion: () => Task.FromResult(admin));
        var r = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([r], _c);
        r["Huella"] = "AA11";
        Assert.True((await complemento.GuardarAsync("T01", r, _c)).EsCorrecto);

        // Sin ser administrador no se propone ni se ejecuta.
        Assert.Equal("VeriFactu.SoloAdministradores", (await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c)).Error!.Codigo);
        Assert.Equal("VeriFactu.SoloAdministradores", (await complemento.EjecutarAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c)).Error!.Codigo);

        // Administrador, pero falta el número de instalación: se dice qué falta y dónde.
        admin = true;
        var incompleta = await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c);
        Assert.Equal("VeriFactu.ConfiguracionIncompleta", incompleta.Error!.Codigo);
        Assert.Contains("número de instalación", incompleta.Error.Mensaje);
        Assert.Equal("VeriFactu.ConfiguracionIncompleta", (await complemento.EjecutarAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c)).Error!.Codigo);

        // Completa: la confirmación nombra la empresa y su NIF y dice qué responde la AEAT; al ejecutar queda en Producción.
        await ConfiguracionVeriFactuAsync(bd);
        var propuesta = await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c);
        Assert.True(propuesta.EsCorrecto, propuesta.Error?.ToString());
        Assert.Contains("Sociedad sintética", propuesta.Valor!.Mensaje);
        Assert.Contains(Documentos.NifSociedad, propuesta.Valor.Mensaje);
        Assert.Contains(propuesta.Valor.Detalle!, d => d.Contains("SOCIEDAD SINTETICA"));
        Assert.True((await complemento.EjecutarAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c)).EsCorrecto);
        var leida = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([leida], _c);
        Assert.Equal("PRODUCCION", leida["Entorno"]);
        Assert.True((await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionProduccion, leida, _c)).Valor!.NadaQueHacer);

        // Sin envíos en Producción puede volver a Pruebas.
        Assert.False((await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionPruebas, leida, _c)).Valor!.NadaQueHacer);
        Assert.True((await complemento.EjecutarAsync(ComplementoCertificadoEmpresa.AccionPruebas, leida, _c)).EsCorrecto);
        await complemento.CompletarAsync([leida], _c);
        Assert.Equal("PRUEBAS", leida["Entorno"]);
    }

    [Fact]
    public async Task No_vuelve_a_pruebas_si_ya_envio_algo_en_produccion_ni_pasa_si_la_aeat_no_responde()
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Sociedad sintética", Documentos.NifSociedad);
        await DatosSinteticos.EjercicioAsync(bd, 9001, "T01", 2026);
        await ConfiguracionVeriFactuAsync(bd);
        var instalados = new[] { new CertificadoEquipo("AA11", "EMISOR", "B12345674", new DateTime(2030, 1, 1)) };
        var complemento = new ComplementoCertificadoEmpresa(bd, "ident", certificados: () => instalados,
            consultar: (_, _, _) => Task.FromResult(ResultadoNifAeat.SinConsultar("No he podido conectar con la AEAT.")), puedeProduccion: () => Task.FromResult(true));
        var r = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([r], _c);
        r["Huella"] = "AA11";
        Assert.True((await complemento.GuardarAsync("T01", r, _c)).EsCorrecto);
        Assert.Equal("VeriFactu.CertificadoSinAeat", (await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionProduccion, r, _c)).Error!.Codigo);

        // En Producción con un envío ya hecho: no vuelve.
        await bd.EjecutarAsync(async x =>
        {
            await x.EjecutarAsync("UPDATE VeriFactuConfiguracion SET Entorno = ? WHERE IdSociedad = ?", "PRODUCCION", "T01");
            if (Convert.ToInt32(await x.EscalarAsync("SELECT COUNT(*) FROM TiposFactura WHERE TipoFactura = ?", "F1")) == 0)
                await x.EjecutarAsync("INSERT INTO TiposFactura (TipoFactura, Descripcion, EsRectificativa) VALUES (?, ?, ?)", "F1", "Factura", false);
            if (Convert.ToInt32(await x.EscalarAsync("SELECT COUNT(*) FROM EstadosFactura WHERE IdEstado = ?", (byte)0)) == 0)
                await x.EjecutarAsync("INSERT INTO EstadosFactura (IdEstado, Nombre, EsModificable, EsTerminal) VALUES (?, ?, ?, ?)", (byte)0, "Pendiente de validar", false, false);
            await x.EjecutarAsync("INSERT INTO SeriesFacturacion (IdSociedadEjercicio, Descripcion, RangoDesde, RangoHasta, Prefijo, EsRectificativa, EsPredeterminada) VALUES (?, ?, ?, ?, ?, ?, ?)",
                9001, "Serie sintética", 1, 99999, "S2026", false, true);
            var idSerie = await x.UltimoIdAsync();
            await x.EjecutarAsync("INSERT INTO Facturas (IdSociedadEjercicio, IdSerie, Descripcion, EstadoFactura, TipoFactura, FechaCreacion) VALUES (?, ?, ?, ?, ?, ?)", 9001, idSerie, "Sintética", (byte)0, "F1", DateTime.Now);
            var idFactura = await x.UltimoIdAsync();
            return await x.EjecutarAsync("INSERT INTO VeriFactuEnvios (IdFactura, TipoRegistro, NumeroIntento, Entorno) VALUES (?, ?, ?, ?)", idFactura, "ALTA", (short)1, "PRODUCCION");
        });
        var vuelta = await complemento.ProponerAsync(ComplementoCertificadoEmpresa.AccionPruebas, r, _c);
        Assert.Equal("VeriFactu.ConEnviosProduccion", vuelta.Error!.Codigo);
        Assert.Contains("1 envío", vuelta.Error.Mensaje);
        Assert.Equal("VeriFactu.ConEnviosProduccion", (await complemento.EjecutarAsync(ComplementoCertificadoEmpresa.AccionPruebas, r, _c)).Error!.Codigo);
    }
}
