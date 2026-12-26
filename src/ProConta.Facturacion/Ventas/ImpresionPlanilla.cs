using System.Net;
using System.Text;

namespace ProConta.Facturacion.Ventas;

/// <summary>Una fila de la planilla impresa, con los textos ya formados (lo que se ve en el planning).</summary>
public sealed record FilaPlanillaImpresa(string Fechas, string Noches, string Huesped, string Personas, string Telefono, string Codigo, bool CodigoEnviado,
    string Tasa, bool EnlaceEnviado, string Cobrada, string Llegada, string Notas, bool EnCurso, bool Finalizada, bool Anulada, bool EsHueco = false);

/// <summary>Un bloque de la planilla impresa: un piso con sus filas.</summary>
public sealed record PisoPlanillaImpreso(string Piso, string Resumen, IReadOnlyList<FilaPlanillaImpresa> Filas);

/// <summary>
/// «Imprimir planilla…» del planning de reservas (facturacion/reservas/planilla-de-reservas/planning): el HTML de una hoja A4 apaisada con un bloque por
/// piso, como la hoja que se rellenaba a mano, con las columnas del planning y un hueco para escribir. Lleva el nombre y el teléfono del huésped (datos
/// personales): es para imprimir o colgar, no se guarda en ninguna parte del programa.
/// </summary>
public static class ImpresionPlanilla
{
    public static string Html(string titulo, string subtitulo, IReadOnlyList<PisoPlanillaImpreso> pisos)
    {
        static string E(string? t) => WebUtility.HtmlEncode(t ?? "");
        var h = new StringBuilder();
        h.Append("<!DOCTYPE html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>").Append(E(titulo)).Append("</title><style>")
            .Append("@page{size:A4 landscape;margin:10mm}")
            .Append("body{font:9.5pt 'Segoe UI',Arial,sans-serif;color:#16213A;margin:0}")
            .Append("h1{font-size:14pt;margin:0 0 2px}p.sub{margin:0 0 8px;color:#5B6273;font-size:9pt}")
            .Append("h2{font-size:11pt;margin:10px 0 3px;text-transform:uppercase;letter-spacing:.04em}h2 span{font-weight:400;text-transform:none;color:#5B6273;font-size:9pt;margin-left:8px}")
            .Append("table{border-collapse:collapse;width:100%;page-break-inside:auto}tr{page-break-inside:avoid}")
            .Append("th{font-size:7.5pt;text-transform:uppercase;color:#5B6273;text-align:left;border-bottom:1.2px solid #16213A;padding:3px 4px}")
            .Append("td{border-bottom:.6px solid #C9CED8;padding:3px 4px;vertical-align:top}td.n{text-align:right}td.c{text-align:center}")
            .Append("td.cod{font-family:Consolas,monospace;min-width:52px}td.nota{width:24%}")
            .Append("tr.fin td{color:#8B909C}tr.cur td:first-child{border-left:3px solid #1E6B45}tr.anul td{text-decoration:line-through;color:#8B909C}")
            .Append("tr.hueco td{color:#8B909C;font-style:italic;background:#F4F5F7}")
            .Append("</style></head><body>");
        h.Append("<h1>").Append(E(titulo)).Append("</h1><p class=\"sub\">").Append(E(subtitulo)).Append("</p>");
        foreach (var p in pisos)
        {
            h.Append("<h2>").Append(E(p.Piso)).Append("<span>").Append(E(p.Resumen)).Append("</span></h2>");
            h.Append("<table><thead><tr><th>Fechas</th><th>Noches</th><th>Huésped</th><th>Personas</th><th>Teléfono</th><th>Código</th><th>Enviado</th>")
                .Append("<th>Tasa</th><th>Enlace</th><th>Cobrada</th><th>Llegada</th><th>Notas</th></tr></thead><tbody>");
            if (p.Filas.Count == 0) h.Append("<tr><td colspan=\"12\">Sin reservas con estos filtros.</td></tr>");
            foreach (var f in p.Filas)
            {
                if (f.EsHueco)
                {
                    h.Append("<tr class=\"hueco\"><td>").Append(E(f.Fechas)).Append("</td><td class=\"n\">").Append(E(f.Noches)).Append("</td><td colspan=\"10\">libre</td></tr>");
                    continue;
                }
                var clase = f.Anulada ? "anul" : f.EnCurso ? "cur" : f.Finalizada ? "fin" : "";
                h.Append("<tr class=\"").Append(clase).Append("\"><td>").Append(E(f.Fechas)).Append("</td><td class=\"n\">").Append(E(f.Noches)).Append("</td><td>")
                    .Append(E(f.Huesped)).Append("</td><td>").Append(E(f.Personas)).Append("</td><td>").Append(E(f.Telefono)).Append("</td><td class=\"cod\">")
                    .Append(E(f.Codigo)).Append("</td><td class=\"c\">").Append(f.CodigoEnviado ? "✓" : "").Append("</td><td class=\"n\">").Append(E(f.Tasa))
                    .Append("</td><td class=\"c\">").Append(f.EnlaceEnviado ? "✓" : "").Append("</td><td>").Append(E(f.Cobrada)).Append("</td><td>").Append(E(f.Llegada))
                    .Append("</td><td class=\"nota\">").Append(E(f.Notas)).Append("</td></tr>");
            }
            h.Append("</tbody></table>");
        }
        h.Append("</body></html>");
        return h.ToString();
    }
}
