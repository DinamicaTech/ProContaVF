using ProConta.Correo;
using ProConta.Facturacion.Documentos;
using ProConta.Nucleo.Resultados;

namespace ProConta.Facturacion.Tests;

/// <summary>Un solo correo para varias facturas que van a los mismos emails (facturacion/pantallas 2026-12-02 19:34), sin BD.</summary>
[Trait("Area", "Facturacion")]
public sealed class CorreoConjuntoTests
{
    private static CorreoFacturaPreparado Preparado(int id, string numero, decimal importe, params string[] para) => new(
        new MensajeNuevo
        {
            IdSociedadEjercicio = 1, TipoCorreo = TiposCorreo.Factura, TipoOrigen = "Factura", IdOrigen = id, ReferenciaOrigen = $"{numero} · Cliente sintético",
            Destinatarios = para.Select(p => new Destinatario(TipoDestinatario.Para, p)).ToList(),
            Asunto = $"Factura {numero}", CuerpoHtml = "<p>Una factura.</p>",
            Adjuntos = [new AdjuntoNuevo($"{numero}.pdf", [1, 2, 3])],
        },
        null, new FacturaEnCorreo(id, numero, new DateTime(2026, 12, 1), importe, "Empresa sintética"));

    [Fact]
    public void Todas_al_mismo_email_salen_en_un_correo_con_todos_los_pdf()
    {
        var m = PreparadorCorreoFacturas.Conjunto([
            Preparado(1, "2026/0101", 100m, "a@example.invalid"),
            Preparado(2, "2026/0102", 50.5m, "A@example.invalid ")])!;
        Assert.Equal("Facturas 2026/0101, 2026/0102 de Empresa sintética", m.Asunto);
        Assert.Equal(2, m.Adjuntos.Count);
        Assert.Equal(1, m.IdOrigen);
        Assert.Equal(2, Assert.Single(m.OrigenesAdicionales).Id);
        Assert.Contains("2026/0102 del 01/12/2026, por un importe de 50,50 €", m.CuerpoHtml);
        Assert.Contains("Total: 150,50 €", m.CuerpoHtml);
    }

    [Fact]
    public void Con_emails_distintos_o_sin_email_se_envian_una_a_una()
    {
        Assert.Null(PreparadorCorreoFacturas.Conjunto([Preparado(1, "2026/0101", 1m, "a@example.invalid"), Preparado(2, "2026/0102", 1m, "b@example.invalid")]));
        Assert.Null(PreparadorCorreoFacturas.Conjunto([Preparado(1, "2026/0101", 1m, "a@example.invalid"), Preparado(2, "2026/0102", 1m, "a@example.invalid", "b@example.invalid")]));
        Assert.Null(PreparadorCorreoFacturas.Conjunto([Preparado(1, "2026/0101", 1m, "a@example.invalid"), Preparado(2, "2026/0102", 1m)]));
        var sinEmail = Preparado(2, "2026/0102", 1m, "a@example.invalid") with { AvisoDestinatarios = new Error("Contactos.SinEmail", "Sin email.") };
        Assert.Null(PreparadorCorreoFacturas.Conjunto([Preparado(1, "2026/0101", 1m, "a@example.invalid"), sinEmail]));
        Assert.Null(PreparadorCorreoFacturas.Conjunto([Preparado(1, "2026/0101", 1m, "a@example.invalid")]));
    }
}
