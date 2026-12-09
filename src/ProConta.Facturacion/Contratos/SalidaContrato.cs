using System.Net;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Ovml = DocumentFormat.OpenXml.Vml.Office;
using V = DocumentFormat.OpenXml.Vml;

namespace ProConta.Facturacion.Contratos;

/// <summary>
/// El documento compuesto en HTML (para el PDF, con el motor de WebView2) y en Word (.docx con OpenXML, para retocarlo a mano antes de firmar).
/// Con datos pendientes los dos llevan la marca «BORRADOR».
/// </summary>
public static class SalidaContrato
{
    public const string MarcaBorrador = "BORRADOR";

    // ---------- HTML ----------

    public static string Html(DocumentoContrato doc)
    {
        var h = new StringBuilder();
        h.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>").Append(Esc(doc.Titulo)).Append("</title><style>");
        h.Append("body{font-family:'Times New Roman',Georgia,serif;font-size:11.5pt;line-height:1.45;color:#000;margin:0}");
        h.Append("h1{font-size:15pt;text-align:center;text-transform:uppercase;margin:0 0 4pt}");
        h.Append(".sub{text-align:center;margin:0 0 14pt}");
        h.Append("h2{font-size:12pt;text-transform:uppercase;margin:14pt 0 6pt;page-break-after:avoid}");
        h.Append("h3{font-size:11.5pt;margin:12pt 0 4pt;page-break-after:avoid}");
        h.Append("p{margin:0 0 6pt;text-align:justify}");
        h.Append(".n{font-weight:bold;margin-right:4pt}");
        h.Append(".falta{background:#fde68a}");
        h.Append(".firmas{display:flex;flex-wrap:wrap;gap:24pt;margin-top:36pt;page-break-inside:avoid}");
        h.Append(".firmas div{flex:1 1 40%;min-width:40%;padding-top:60pt;border-bottom:0}");
        h.Append(".firmas b{display:block}");
        if (doc.EsBorrador)
            h.Append(".marca{position:fixed;top:40%;left:0;right:0;text-align:center;font:bold 96pt Arial,sans-serif;color:rgba(200,0,0,.13);transform:rotate(-35deg);z-index:-1}");
        h.Append("</style></head><body>");
        if (doc.EsBorrador) h.Append("<div class=\"marca\">").Append(MarcaBorrador).Append("</div>");
        var dentroDeClausulas = false;
        foreach (var p in doc.Parrafos)
        {
            var texto = Segmentos(p.Segmentos);
            switch (p.Tipo)
            {
                case TipoParrafo.Titulo: h.Append("<h1>").Append(texto).Append("</h1>"); break;
                case TipoParrafo.Subtitulo: h.Append("<p class=\"sub\">").Append(texto).Append("</p>"); break;
                case TipoParrafo.Seccion:
                    var principal = !dentroDeClausulas;
                    if (p.TextoPlano == "Cláusulas") dentroDeClausulas = true;
                    h.Append(principal ? "<h2>" : "<h3>").Append(texto).Append(principal ? "</h2>" : "</h3>");
                    break;
                case TipoParrafo.Clausula: h.Append("<p><span class=\"n\">").Append(Esc(p.Numero ?? "")).Append("</span>").Append(texto).Append("</p>"); break;
                default: h.Append("<p>").Append(texto).Append("</p>"); break;
            }
        }
        h.Append("<div class=\"firmas\">");
        foreach (var f in doc.Firmas)
            h.Append("<div><b>").Append(Esc(f.Papel)).Append("</b>").Append(string.Join("<br>", f.Lineas.Where(l => l.Length > 0).Select(Esc))).Append("</div>");
        h.Append("</div></body></html>");
        return h.ToString();
    }

    private static string Segmentos(IEnumerable<SegmentoContrato> segmentos)
    {
        var sb = new StringBuilder();
        foreach (var s in segmentos)
        {
            var t = Esc(s.Texto);
            if (s.Falta is not null) t = "<span class=\"falta\">[" + t + "]</span>";
            if (s.Negrita) t = "<b>" + t + "</b>";
            sb.Append(t);
        }
        return sb.ToString();
    }

    private static string Esc(string s) => WebUtility.HtmlEncode(s);

    // ---------- Word ----------

    public static byte[] Word(DocumentoContrato doc)
    {
        using var ms = new MemoryStream();
        using (var w = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = w.AddMainDocumentPart();
            var body = new Body();
            main.Document = new Document(body);
            AnadirEstilos(main);
            var marca = doc.EsBorrador ? AnadirMarca(main) : null;

            var dentroDeClausulas = false;
            foreach (var p in doc.Parrafos)
            {
                switch (p.Tipo)
                {
                    case TipoParrafo.Titulo:
                        body.Append(Parrafo(p.Segmentos, JustificationValues.Center, negrita: true, tamano: 30, mayusculas: true, despues: 80));
                        break;
                    case TipoParrafo.Subtitulo:
                        body.Append(Parrafo(p.Segmentos, JustificationValues.Center, despues: 280));
                        break;
                    case TipoParrafo.Seccion:
                        var principal = !dentroDeClausulas;
                        if (p.TextoPlano == "Cláusulas") dentroDeClausulas = true;
                        body.Append(Parrafo(p.Segmentos, JustificationValues.Left, negrita: true, tamano: principal ? 24 : 23, mayusculas: principal, antes: 240, despues: 120, conSiguiente: true));
                        break;
                    case TipoParrafo.Clausula:
                        body.Append(Parrafo([new SegmentoContrato((p.Numero ?? "") + " ", Negrita: true), .. p.Segmentos], JustificationValues.Both));
                        break;
                    default:
                        body.Append(Parrafo(p.Segmentos, JustificationValues.Both));
                        break;
                }
            }

            // Firmas: una tabla de dos columnas sin bordes, con espacio para firmar encima de cada nombre.
            var tabla = new Table(new TableProperties(new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
                new TableBorders(new TopBorder { Val = BorderValues.None }, new BottomBorder { Val = BorderValues.None }, new LeftBorder { Val = BorderValues.None },
                    new RightBorder { Val = BorderValues.None }, new InsideHorizontalBorder { Val = BorderValues.None }, new InsideVerticalBorder { Val = BorderValues.None })));
            for (var i = 0; i < doc.Firmas.Count; i += 2)
            {
                var fila = new TableRow(new TableRowProperties(new CantSplit()));
                for (var j = i; j < i + 2; j++)
                {
                    var celda = new TableCell(new TableCellProperties(new TableCellWidth { Width = "2500", Type = TableWidthUnitValues.Pct }));
                    if (j < doc.Firmas.Count)
                    {
                        var f = doc.Firmas[j];
                        celda.Append(Parrafo([new SegmentoContrato(f.Papel, Negrita: true)], JustificationValues.Left, antes: 480, despues: 1200));
                        foreach (var l in f.Lineas.Where(l => l.Length > 0)) celda.Append(Parrafo([new SegmentoContrato(l)], JustificationValues.Left, despues: 0));
                    }
                    else celda.Append(new Paragraph());
                    fila.Append(celda);
                }
                tabla.Append(fila);
            }
            body.Append(tabla);
            var seccion = new SectionProperties();
            if (marca is not null) seccion.Append(new HeaderReference { Type = HeaderFooterValues.Default, Id = marca });
            body.Append(seccion);
            seccion.Append(
                new PageSize { Width = 11906, Height = 16838 },
                new PageMargin { Top = 1134, Bottom = 1134, Left = 1247, Right = 1247, Header = 567, Footer = 567, Gutter = 0 });
            main.Document.Save();
        }
        return ms.ToArray();
    }

    private static Paragraph Parrafo(IEnumerable<SegmentoContrato> segmentos, JustificationValues alineacion, bool negrita = false, int? tamano = null,
        bool mayusculas = false, int antes = 0, int despues = 120, bool conSiguiente = false)
    {
        var pp = new ParagraphProperties(new SpacingBetweenLines { Before = antes.ToString(), After = despues.ToString(), Line = "300", LineRule = LineSpacingRuleValues.Auto },
            new Justification { Val = alineacion });
        if (conSiguiente) pp.PrependChild(new KeepNext());
        var p = new Paragraph(pp);
        foreach (var s in segmentos)
        {
            var rp = new RunProperties();
            if (negrita || s.Negrita) rp.Append(new Bold());
            if (mayusculas) rp.Append(new Caps());
            if (tamano is int t) rp.Append(new FontSize { Val = t.ToString() });
            if (s.Falta is not null) rp.Append(new Highlight { Val = HighlightColorValues.Yellow });
            var texto = s.Falta is not null ? "[" + s.Texto + "]" : s.Texto;
            p.Append(new Run(rp, new Text(texto) { Space = SpaceProcessingModeValues.Preserve }));
        }
        return p;
    }

    private static void AnadirEstilos(MainDocumentPart main)
    {
        var estilos = main.AddNewPart<StyleDefinitionsPart>();
        estilos.Styles = new Styles(new DocDefaults(
            new RunPropertiesDefault(new RunPropertiesBaseStyle(
                new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman", ComplexScript = "Times New Roman" },
                new FontSize { Val = "23" }, new Languages { Val = "es-ES" })),
            new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(new SpacingBetweenLines { After = "120" }))));
        estilos.Styles.Save();
    }

    /// <summary>Marca de agua «BORRADOR» en la cabecera (sale en todas las páginas, detrás del texto). Devuelve el id de la cabecera.</summary>
    private static string AnadirMarca(MainDocumentPart main)
    {
        var cabecera = main.AddNewPart<HeaderPart>();
        var tipo = new V.Shapetype(
            new V.Path { AllowTextPath = true, ConnectionPointType = Ovml.ConnectValues.Custom },
            new V.TextPath { On = true, FitShape = true })
        { Id = "_x0000_t136", CoordinateSize = "21600,21600", OptionalNumber = 136, Adjustment = "10800", EdgePath = "m@7,l@8,m@5,21600l@6,21600e" };
        var forma = new V.Shape(
            new V.Fill { Opacity = ".5" },
            new V.TextPath { Style = "font-family:\"Arial\";font-size:1pt;font-weight:bold", String = MarcaBorrador })
        {
            Id = "MarcaBorrador", Type = "#_x0000_t136", FillColor = "#f2b8b8", Stroked = false,
            Style = "position:absolute;margin-left:0;margin-top:0;width:470pt;height:120pt;rotation:315;z-index:-251654144;" +
                    "mso-position-horizontal:center;mso-position-horizontal-relative:margin;mso-position-vertical:center;mso-position-vertical-relative:margin",
        };
        cabecera.Header = new Header(new Paragraph(new Run(new Picture(tipo, forma))));
        cabecera.Header.Save();
        return main.GetIdOfPart(cabecera);
    }
}
