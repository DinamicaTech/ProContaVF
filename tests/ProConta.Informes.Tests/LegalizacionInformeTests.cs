using ProConta.Contabilidad.Diario;
using ProConta.Contabilidad.Legalizacion;
using ProConta.Informes;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace ProConta.Informes.Tests;

/// <summary>
/// PDF de la legalización (contabilidad/procesos/legalizacion-libros) sin WebView2: el HTML del Diario lleva la portada, las páginas con
/// «Suma anterior», «Suma y sigue» y el total del ejercicio; al unir los PDF, cada página lleva su folio.
/// </summary>
[Trait("Area", "Informes")]
public sealed class LegalizacionInformeTests
{
    private static readonly EjercicioDiario E = new(1, 2025, true, 4);

    private static LibroDiario Libro(int asientos)
    {
        var lista = new List<AsientoDiario>();
        var id = 0;
        for (var i = 1; i <= asientos; i++)
            lista.Add(new AsientoDiario { IdAsiento = i * 10, Ejercicio = E, Fecha = new DateTime(2025, 1, 1).AddDays(i), Descripcion = $"Asiento <{i}>" }.Con(
                new ApunteDiario { IdApunte = ++id, Orden = 1, Cuenta = "6290001", Debe = 10m, NombreCuenta = "Gastos & otros" },
                new ApunteDiario { IdApunte = ++id, Orden = 2, Cuenta = "5720001", Haber = 10m, NombreCuenta = "Banco" }));
        return LegalizacionLibros.Diario("Sociedad Sintética SL", "B00000000", 2025, lista);
    }

    [Fact]
    public void El_HTML_del_Diario_tiene_portada_suma_y_sigue_y_el_total_del_ejercicio()
    {
        var libro = Libro(40);  // 80 apuntes: 3 páginas de 34
        var html = InformeLegalizacion.HtmlDiario(libro, new DateTime(2026, 1, 15, 10, 0, 0));

        Assert.Contains("LIBRO DIARIO", html);
        Assert.Contains("Página 1 de 3", html);
        Assert.Contains("Página 3 de 3", html);
        Assert.Equal(2, CuantasVeces(html, ">Suma y sigue<"));
        Assert.Equal(2, CuantasVeces(html, ">Suma anterior<"));
        Assert.Contains("Total del ejercicio 2025", html);
        Assert.Contains("400,00", html);
        // Los textos de la BD van escapados.
        Assert.Contains("Asiento &lt;1&gt;", html);
        Assert.Contains("Gastos &amp; otros", html);
        Assert.DoesNotContain("<1>", html);
    }

    [Fact]
    public void Al_unir_los_PDF_cada_pagina_lleva_el_libro_y_su_folio()
    {
        var (pdf, paginas) = InformeLegalizacion.Foliar([Pdf(2), Pdf(1)], "Sociedad Sintética SL · NIF B00000000 · Libro Diario 2025");

        Assert.Equal(3, paginas);
        using var doc = PdfDocument.Open(pdf);
        Assert.Equal(3, doc.NumberOfPages);
        for (var n = 1; n <= 3; n++)
        {
            var texto = doc.GetPage(n).Text;
            Assert.Contains($"Folio {n} de 3", texto);
            Assert.Contains("Libro Diario 2025", texto);
            Assert.Contains("Sintética", texto);
        }
        Assert.Equal(3, InformeLegalizacion.ContarPaginas(pdf));
    }

    [Fact]
    public void El_libro_de_actas_lleva_portada_con_indice_y_las_paginas_de_cada_acta_foliadas()
    {
        var libro = LibroActasReglas.Libro(2026,
        [
            new ActaDocumento(2, "Acta de la junta ordinaria", new DateTime(2026, 7, 30), false, "b.pdf", true, true),
            new ActaDocumento(1, "Acta del reparto <dividendos>", new DateTime(2026, 4, 30), false, "a.pdf", true, true),
        ]);
        var ficheros = new Dictionary<string, byte[]> { ["a.pdf"] = Pdf(3), ["b.pdf"] = Pdf(2) };
        string? portada = null;
        var f = InformeLegalizacion.Actas("Sociedad Sintética SL", "B00000000", libro, new DateTime(2027, 2, 1, 9, 0, 0),
            (html, _) => { portada = html; return Pdf(1); }, ruta => ficheros[ruta]);

        Assert.Equal("ACTASCON_001.pdf", f.Nombre);
        Assert.Equal(6, f.Paginas);  // portada + 3 + 2
        Assert.NotNull(portada);
        Assert.Contains("LIBRO DE ACTAS DE LA JUNTA GENERAL", portada);
        Assert.Contains("fecha de apertura 01/01/2026 y fecha de cierre 31/12/2026", portada);
        Assert.Contains("Acta del reparto &lt;dividendos&gt;", portada);
        // El reparto (30/04) va primero y empieza en el folio 2; la junta ordinaria (30/07), en el 5.
        Assert.True(portada!.IndexOf("30/04/2026", StringComparison.Ordinal) < portada.IndexOf("30/07/2026", StringComparison.Ordinal));
        Assert.Contains("<td class=\"n\">3</td><td class=\"n\">2</td>", portada);
        Assert.Contains("<td class=\"n\">2</td><td class=\"n\">5</td>", portada);
        using var doc = PdfDocument.Open(f.Contenido);
        Assert.Contains("Folio 6 de 6", doc.GetPage(6).Text);
        Assert.Contains("Libro de actas de la Junta General 2026", doc.GetPage(1).Text);
        Assert.Equal(44, f.HuellaBase64.Length);
    }

    [Fact]
    public void Sin_actas_o_con_un_fichero_que_no_es_PDF_explica_que_pasa()
    {
        var vacio = LibroActasReglas.Libro(2026, []);
        var e1 = Assert.Throws<InvalidOperationException>(() => InformeLegalizacion.Actas("S", "B", vacio, DateTime.Now, (_, _) => Pdf(1), _ => []));
        Assert.Contains("no se legalizan libros en blanco", e1.Message);

        var roto = LibroActasReglas.Libro(2026, [new ActaDocumento(1, "Acta rota", new DateTime(2026, 5, 1), false, "x.pdf", true, true)]);
        var e2 = Assert.Throws<InvalidOperationException>(() => InformeLegalizacion.Actas("S", "B", roto, DateTime.Now, (_, _) => Pdf(1), _ => "no es un pdf"u8.ToArray()));
        Assert.Contains("Acta rota", e2.Message);
        Assert.Contains("Datos maestros › Documentos", e2.Message);
    }

    private static byte[] Pdf(int paginas)
    {
        using var b = new PdfDocumentBuilder();
        var f = b.AddStandard14Font(Standard14Font.Helvetica);
        for (var i = 0; i < paginas; i++) b.AddPage(PageSize.A4).AddText($"Contenido {i}", 12, new PdfPoint(50, 700), f);
        return b.Build();
    }

    private static int CuantasVeces(string texto, string buscado)
    {
        var n = 0;
        for (var i = texto.IndexOf(buscado, StringComparison.Ordinal); i >= 0; i = texto.IndexOf(buscado, i + 1, StringComparison.Ordinal)) n++;
        return n;
    }
}
