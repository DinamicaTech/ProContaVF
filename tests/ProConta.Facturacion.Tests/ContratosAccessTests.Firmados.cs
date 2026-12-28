using ProConta.Facturacion.Contratos;

namespace ProConta.Facturacion.Tests;

/// <summary>
/// Contratos ya firmados fuera del programa (facturacion/contratos/generacion/generar-contratos-a-partir-de-pdf): se guardan sin crear programada,
/// se enlazan con la que ya existía y el PDF firmado queda en Documentos como su documento, con el contrato «Firmado».
/// </summary>
public sealed partial class ContratosAccessTests
{
    private string PdfFalso(string nombre = "firmado.pdf")
    {
        Directory.CreateDirectory(_carpeta);
        var ruta = Path.Combine(_carpeta, "entrada-" + nombre);
        File.WriteAllBytes(ruta, "%PDF-1.4\n% contrato firmado sintético\n%%EOF\n"u8.ToArray());
        return ruta;
    }

    [Fact]
    public async Task Un_contrato_vigente_se_enlaza_con_su_programada_sin_crear_otra()
    {
        await PrepararAsync();
        var servicio = Servicio();
        // La programada «de antes»: la crea un primer contrato y se le quita el enlace, como las que vienen del ERP.
        var a = await servicio.GuardarAsync(await NuevoAsync(servicio), _actor, _ctx);
        Assert.True(a.EsCorrecto, a.Error?.ToString());
        var idp = a.Valor.Contrato.IdFacturaProgramada!.Value;
        await Bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE ContratosAlquiler SET IdFacturaProgramada = NULL WHERE IdContratoAlquiler = ?", a.Valor.Contrato.Id));
        var programadas = await Contar("SELECT COUNT(*) FROM FacturasProgramadas");
        var facturas = await Contar("SELECT COUNT(*) FROM Facturas");

        var nuevo = await NuevoAsync(servicio);
        nuevo.CrearProgramada = false;
        nuevo.FechaInicio = new DateTime(2023, 7, 11);
        var b = await servicio.GuardarAsync(nuevo, _actor, _ctx);
        Assert.True(b.EsCorrecto, b.Error?.ToString());
        Assert.Null(b.Valor.Contrato.IdFacturaProgramada);
        Assert.Equal(programadas, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));
        Assert.Equal(facturas, await Contar("SELECT COUNT(*) FROM Facturas"));

        var elegibles = await servicio.ProgramadasElegiblesAsync(b.Valor.Contrato);
        Assert.Equal(idp, elegibles[0].Id);
        Assert.Contains(_idActivo, elegibles[0].Activos);
        var e = await servicio.EnlazarProgramadaAsync(b.Valor.Contrato.Id, idp, b.Valor.Contrato.Version, _actor);
        Assert.True(e.EsCorrecto, e.Error?.ToString());
        Assert.Equal(idp, (await servicio.CargarAsync(b.Valor.Contrato.Id))!.IdFacturaProgramada);
        Assert.Equal(programadas, await Contar("SELECT COUNT(*) FROM FacturasProgramadas"));

        // Una programada es de un solo contrato.
        var otra = (await servicio.CargarAsync(a.Valor.Contrato.Id))!;
        var repetida = await servicio.EnlazarProgramadaAsync(otra.Id, idp, otra.Version, _actor);
        Assert.False(repetida.EsCorrecto);
        Assert.Equal("Contratos.ProgramadaEnlazada", repetida.Error!.Codigo);
        // Con una versión vieja no se pisa el cambio de otro.
        var vieja = await servicio.EnlazarProgramadaAsync(b.Valor.Contrato.Id, idp, b.Valor.Contrato.Version, _actor);
        Assert.False(vieja.EsCorrecto);
    }

    [Fact]
    public async Task El_pdf_firmado_queda_en_documentos_y_el_contrato_firmado()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var nuevo = await NuevoAsync(servicio);
        nuevo.CrearProgramada = false;
        var g = await servicio.GuardarAsync(nuevo, _actor, _ctx);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        var id = g.Valor.Contrato.Id;

        var r = await servicio.AdjuntarFirmadoAsync(id, PdfFalso(), _actor);
        Assert.True(r.EsCorrecto, r.Error?.ToString());
        Assert.True(File.Exists(r.Valor));
        Assert.StartsWith(_carpeta, r.Valor, StringComparison.OrdinalIgnoreCase);
        var c = (await servicio.CargarAsync(id))!;
        Assert.Equal(EstadosContrato.Firmado, c.Estado);
        Assert.NotNull(c.IdDocumento);

        var documentos = new ProConta.Documentos.ServicioDocumentos(Bd, _actor.Nombre, _reloj);
        foreach (var v in new ProConta.Documentos.Vinculo[] { new(ProConta.Documentos.TiposEntidad.Contrato, id, null, ""), new(ProConta.Documentos.TiposEntidad.Tercero, _idInquilino, null, ""),
                     new(ProConta.Documentos.TiposEntidad.Tercero, _idAvalista, null, ""), new(ProConta.Documentos.TiposEntidad.Activo, _idActivo, null, "") })
            Assert.Contains(await documentos.DeAsync("T01", v), d => d.IdDocumento == c.IdDocumento);
        Assert.Contains((await servicio.ListarAsync("T01")), x => x.Id == id && x.TextoEstado == "Firmado");

        // Generar después el documento del programa no le quita el «Firmado» ni cambia su documento.
        var gen = await servicio.GenerarAsync(id, FormatoContrato.Word, _actor, _ctx);
        Assert.True(gen.EsCorrecto, gen.Error?.ToString());
        var despues = (await servicio.CargarAsync(id))!;
        Assert.Equal(EstadosContrato.Firmado, despues.Estado);
        Assert.Equal(c.IdDocumento, despues.IdDocumento);

        // Adjuntarlo otra vez es una versión nueva del mismo documento.
        var otra = await servicio.AdjuntarFirmadoAsync(id, PdfFalso("segundo.pdf"), _actor);
        Assert.True(otra.EsCorrecto, otra.Error?.ToString());
        Assert.Equal(c.IdDocumento, (await servicio.CargarAsync(id))!.IdDocumento);
    }

    [Fact]
    public async Task Solo_se_adjunta_un_pdf_que_existe()
    {
        await PrepararAsync();
        var servicio = Servicio();
        var g = await servicio.GuardarAsync(await NuevoAsync(servicio), _actor, _ctx);
        Assert.True(g.EsCorrecto, g.Error?.ToString());
        var noExiste = await servicio.AdjuntarFirmadoAsync(g.Valor.Contrato.Id, Path.Combine(_carpeta, "no-existe.pdf"), _actor);
        Assert.Equal("Contratos.FirmadoNoEncontrado", noExiste.Error!.Codigo);
        var texto = Path.Combine(_carpeta, "contrato.pdf");
        Directory.CreateDirectory(_carpeta);
        File.WriteAllText(texto, "esto no es un PDF");
        var noPdf = await servicio.AdjuntarFirmadoAsync(g.Valor.Contrato.Id, texto, _actor);
        Assert.Equal("Contratos.FirmadoNoPdf", noPdf.Error!.Codigo);
        Assert.NotEqual(EstadosContrato.Firmado, (await servicio.CargarAsync(g.Valor.Contrato.Id))!.Estado);
    }
}
