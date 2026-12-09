using ProConta.Nucleo.Auditoria;
using ProConta.Nucleo.Identificacion;
using ProConta.Pruebas.Access;

namespace ProConta.Terceros.Tests;

/// <summary>Zona fiscal del tercero (terceros/tercero/zona-fiscal 2026-12-08): se propone al guardar sin ella, se respeta la elegida y queda en el historial.</summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Terceros")]
public sealed class ZonaFiscalAccessTests : IDisposable
{
    private readonly BdPruebas _copia = BdPruebas.Nueva();
    private readonly Actor _actor = new("operador.prueba");

    public void Dispose() => _copia.Dispose();

    private RepositorioTercerosAccess Repo => new(_copia.Bd());

    private async Task<Tercero> GuardarAsync(Tercero t)
    {
        var r = await Repo.GuardarAsync(t.Clonar(), _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        return r.Valor;
    }

    [Fact]
    public async Task SinZonaSeGuardaLaQueProponenElNifYElCodigoPostal()
    {
        // NIF sintéticos, no de personas ni empresas reales.
        var canarias = await GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Canaria inventada SL", Nif = "B12345674", CodigoPostal = "35001" });
        Assert.Equal(ZonaFiscal.Canarias, canarias.ZonaFiscal);
        var ue = await GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Irish invented Ltd", Nif = "IE1234567X", TipoIdentificacion = "VAT" });
        Assert.Equal(ZonaFiscal.UnionEuropea, ue.ZonaFiscal);
        var sinDatos = await GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Sin datos inventada" });
        Assert.Null(sinDatos.ZonaFiscal);
    }

    [Fact]
    public async Task LaElegidaSeRespetaYElCambioQuedaEnElHistorial()
    {
        var t = await GuardarAsync(new Tercero { TipoPersona = TipoPersona.Juridica, RazonSocial = "Elegida inventada SL", Nif = "B12345674", ZonaFiscal = ZonaFiscal.FueraUe });
        Assert.Equal(ZonaFiscal.FueraUe, t.ZonaFiscal);
        t.ZonaFiscal = ZonaFiscal.Peninsula;
        t = await GuardarAsync(t);
        Assert.Equal(ZonaFiscal.Peninsula, (await Repo.ObtenerAsync(t.IdTercero))!.ZonaFiscal);
        var cambio = Assert.Single((await Repo.HistorialAsync(t.IdTercero)).Where(m => m.Campo == "ZonaFiscal"));
        Assert.Equal("Fuera de la UE", cambio.ValorAntiguo);
        Assert.Equal("Península y Baleares", cambio.ValorNuevo);
    }
}
