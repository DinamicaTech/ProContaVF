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

        // El entorno de VeriFactu se guarda junto al certificado (facturacion/verifactu 2026-11-30 10:26).
        leida["Entorno"] = "PRODUCCION";
        Assert.True((await complemento.GuardarAsync("T01", leida, _c)).EsCorrecto);
        var conEntorno = new RegistroMantenimiento("T01");
        await complemento.CompletarAsync([conEntorno], _c);
        Assert.Equal("PRODUCCION", conEntorno["Entorno"]);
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
}
