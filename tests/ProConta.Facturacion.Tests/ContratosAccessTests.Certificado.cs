using ProConta.Facturacion.Contratos;

namespace ProConta.Facturacion.Tests;

public sealed partial class ContratosAccessTests
{
    /// <summary>
    /// Certificado de empadronamiento (facturacion/contratos/certificado-empadronamiento, tipo 7 de Contabilidad › Certificados): salen los
    /// arrendatarios de los contratos vigentes en el ejercicio (no los avalistas ni los que empiezan después), la vista previa se hace aunque
    /// falten datos y generar dice qué falta.
    /// </summary>
    [Fact]
    public async Task Certificado_de_empadronamiento_lista_los_arrendatarios_vigentes_y_dice_lo_que_falta()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var vigente = await NuevoAsync(servicio);
        vigente.CrearProgramada = false;
        vigente.FechaInicio = new DateTime(2026, 2, 1);
        var r = await servicio.GuardarAsync(vigente, _actor, _ctx);
        Assert.True(r.EsCorrecto, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        var id = r.Valor.Contrato.Id;
        var futuro = await NuevoAsync(servicio);
        futuro.CrearProgramada = false;
        Assert.True((await servicio.GuardarAsync(futuro, _actor, _ctx)).EsCorrecto);

        var lista = await new FuenteEmpadronamientoContratos(servicio).ArrendatariosAsync(_ctx);
        var a = Assert.Single(lista);
        Assert.Equal((id, _idInquilino, "11111111H", 780m), (a.IdContrato, a.IdTercero, a.Nif, a.Renta));
        Assert.Equal(ContratoAlquiler.RotuloDe(id), a.Contrato);

        var html = System.Net.WebUtility.HtmlDecode(await servicio.HtmlCertificadoEmpadronamientoAsync(id, _ctx));
        Assert.Contains("11111111H", html);
        Assert.Contains("1 de febrero de 2026", html);

        servicio.HtmlAPdf = h => System.Text.Encoding.UTF8.GetBytes("%PDF-1.4 sintetico\n" + h);
        var g = await servicio.GenerarCertificadoEmpadronamientoAsync(id, _actor, _ctx);
        Assert.False(g.EsCorrecto);
        Assert.Equal("Contratos.CertificadoIncompleto", g.Errores[0].Codigo);
        Assert.Contains("quién firma por la sociedad", g.Errores[0].Mensaje);
    }
}
