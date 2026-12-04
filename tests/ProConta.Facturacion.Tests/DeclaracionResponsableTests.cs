using ProConta.Facturacion.VeriFactu;
using ProConta.Mantenimiento;
using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Contexto;
using ProConta.Pruebas.Access;

namespace ProConta.Facturacion.Tests;

/// <summary>Declaración responsable del sistema informático (facturacion/verifactu/paso-a-produccion), contra una copia de pruebas.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Facturacion")]
public sealed class DeclaracionResponsableTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly string _carpeta = BdPruebas.CarpetaTemporal();
    private readonly RelojFijo _reloj = new(new DateTime(2026, 12, 4, 12, 0, 0));
    private readonly ContextoMantenimiento _c = new(new ContextoSociedadEjercicio("T01", 9001, 2026), "Sociedad sintética", new Actor("Pruebas"));

    public void Dispose()
    {
        _copia.Dispose();
        try { Directory.Delete(_carpeta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task PrepararAsync(string soloVf = "S", bool conDireccion = true)
    {
        var bd = _copia.Bd();
        await DatosSinteticos.SociedadAsync(bd, "T01", "Productor sintético SL", "B12345674");
        if (conDireccion)
            await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE Sociedades SET DireccionFiscal = ?, CodigoPostalFiscal = ?, PoblacionFiscal = ? WHERE IdSociedad = ?",
                "Calle Sintética 1", "08001", "Barcelona", "T01"));
        await bd.EjecutarAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Configuracion")) == 0)
                await s.EjecutarAsync("INSERT INTO Configuracion (IdConfiguracion, VeriFactuActivo) VALUES (?, ?)", (byte)1, false);
            await s.EjecutarAsync("UPDATE Configuracion SET RutaDatosVeriFactu = ?, SistemaInformaticoNombreRazon = ?, SistemaInformaticoNIF = ?, SistemaInformaticoNombre = ?, " +
                "SistemaId = ?, SistemaInformaticoVersion = ?, SistemaInformaticoNumeroInstalacion = ?, SistemaInformaticoTipoUsoPosibleSoloVerifactu = ?, SistemaInformaticoTipoUsoPosibleMultiOT = ?",
                _carpeta, "Productor sintético SL", "b12345674", "ProContaVF", "PV", "2.3.1", "PRUEBAS-01", soloVf, "S");
            return 0;
        });
    }

    [Fact]
    public async Task Lleva_los_apartados_del_modelo_de_la_AEAT_con_los_datos_del_sistema_y_del_productor()
    {
        await PrepararAsync();
        var r = await new ServicioDeclaracionResponsable(_copia.Bd(), _reloj).LeerAsync();
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var d = r.Valor!;
        Assert.Equal(("ProContaVF", "PV", "2.3.1", "B12345674", "Barcelona"), (d.NombreSistema, d.IdSistema, d.Version, d.NifProductor, d.Lugar));
        Assert.Contains("Calle Sintética 1", d.Direccion);
        Assert.True(d.SoloVeriFactu && d.MultiOt);

        // Los datos van codificados en HTML (é → &#233;): se compara con el texto que se verá.
        var html = System.Net.WebUtility.HtmlDecode(ServicioDeclaracionResponsable.Html(d));
        foreach (var texto in new[] { "Declaración responsable del sistema informático de facturación", "ProContaVF", "2.3.1", "B12345674", "Productor sintético SL",
            "S - Sí", "Real Decreto 1007/2023", "Orden HAC/1177/2024", "4 de diciembre de 2026", "Irene Solutions", d.VersionBiblioteca })
            Assert.Contains(texto, html);
        foreach (var letra in new[] { "a)", "b)", "c)", "d)", "e)", "f)", "g)", "h)", "i)", "j)", "k)", "l)" })
            Assert.Contains($">{letra}<", html);
        Assert.Equal("DeclaracionResponsable-ProContaVF-2.3.1.pdf", ServicioDeclaracionResponsable.NombreFichero(d));
    }

    [Fact]
    public async Task No_se_genera_si_el_sistema_no_es_solo_VeriFactu_o_falta_la_direccion_del_productor()
    {
        await PrepararAsync(soloVf: "N");
        Assert.Equal("Declaracion.NoSoloVeriFactu", (await new ServicioDeclaracionResponsable(_copia.Bd(), _reloj).LeerAsync()).Error!.Codigo);

        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET SistemaInformaticoTipoUsoPosibleSoloVerifactu = ?, SistemaInformaticoNIF = ?", "S", "A00000000"));
        var sinDireccion = await new ServicioDeclaracionResponsable(_copia.Bd(), _reloj).LeerAsync();
        Assert.Equal("Declaracion.SinDireccion", sinDireccion.Error!.Codigo);
        Assert.Contains("A00000000", sinDireccion.Error.Mensaje);

        await _copia.Bd().EjecutarAsync(s => s.EjecutarAsync("UPDATE Configuracion SET SistemaInformaticoVersion = Null"));
        Assert.Equal("Declaracion.SistemaIncompleto", (await new ServicioDeclaracionResponsable(_copia.Bd(), _reloj).LeerAsync()).Error!.Codigo);
    }

    [Fact]
    public async Task La_accion_de_Configuracion_general_guarda_el_pdf_en_la_carpeta_de_VeriFactu_y_lo_abre()
    {
        await PrepararAsync();
        var general = new ProveedorConfiguracionGeneral(_copia.Bd());
        string? abierto = null, htmlRecibido = null;
        AccionDeclaracionResponsable.Conectar(general, new ServicioDeclaracionResponsable(_copia.Bd(), _reloj),
            html => { htmlRecibido = html; return [0x25, 0x50, 0x44, 0x46]; }, ruta => abierto = ruta);
        Assert.Contains(general.Acciones, a => a.Clave == AccionDeclaracionResponsable.Clave && !a.Modifica);
        Assert.Contains(AccionDeclaracionResponsable.Clave, general.Grupos.Single(g => g.Clave == "vf").Acciones);

        var registro = (await general.ListarAsync(_c)).Single();
        var r = await general.EjecutarAsync(AccionDeclaracionResponsable.Clave, registro, _c);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        var esperado = Path.Combine(_carpeta, "Declaraciones", "DeclaracionResponsable-ProContaVF-2.3.1.pdf");
        Assert.Equal(esperado, abierto);
        Assert.True(File.Exists(esperado));
        Assert.Contains("ProContaVF", htmlRecibido);
        Assert.Contains(esperado, r.Valor!.Mensaje);
    }
}
