using System.Text;
using ProConta.Contabilidad.Diario;

namespace ProConta.Contabilidad.ListaAsientos;

/// <summary>Una columna de la pantalla Asientos: su clave (la de la rejilla), título, ayuda y valor por asiento.</summary>
public sealed record ColumnaAsientos(string Clave, string Titulo, string Ayuda, bool OcultaDeFabrica, Func<AsientoDiario, object?> Valor, bool Derecha = false, bool Mono = false)
{
    public string Texto(AsientoDiario a) => ColumnasDiario.Formatear(Valor(a));
}

/// <summary>Las columnas de la pantalla Asientos (una fila por asiento), en su orden de fábrica; la pantalla y la exportación usan las mismas.</summary>
public static class ColumnasAsientos
{
    public const string Numero = "numero", Fecha = "fecha", Tipo = "tipo", Descripcion = "descripcion", Importe = "importe", Apuntes = "apuntes",
        Grabado = "grabado", Operador = "operador", Marcas = "marcas", Revision = "revision", Modificado = "modificado", Lote = "lote", Ejercicio = "ejercicio";

    public static readonly IReadOnlyList<ColumnaAsientos> Todas =
    [
        new(Numero, "Nº", "Número del asiento (Asientos.IdAsiento)", false, a => a.IdAsiento, Derecha: true),
        new(Fecha, "Fecha", "Fecha contable: decide el periodo y el trimestre de IVA", false, a => a.Fecha, Mono: true),
        new(Tipo, "Tipo", "«Manual» o el módulo que lo generó; los de un proceso, con el nombre del proceso", false, CalculadoraAsientos.Tipo),
        new(Descripcion, "Descripción", "Descripción del asiento", false, a => a.Descripcion),
        new(Importe, "Importe", "Total al Debe del asiento (igual al Haber)", false, a => a.TotalDebe, Derecha: true),
        new(Apuntes, "Ap.", "Número de apuntes del asiento", false, a => a.Apuntes.Count, Derecha: true),
        new(Grabado, "Grabado", "Día y hora del alta del asiento (no cambia nunca)", false, a => a.GrabadoEl is { } g ? g.ToString("dd/MM/yyyy HH:mm", TextoDiario.Es) : "", Mono: true),
        new(Operador, "Por", "Quién grabó el asiento", false, a => a.OperadorCreacion),
        new(Marcas, "Marcas", "✓ revisado · ⚑ para revisar · ✎ corregido a mano · ✍ modificado a mano · 🔒 periodo cerrado · ⚠ fecha contable de un trimestre anterior al de grabación", false, CalculadoraAsientos.Marcas),
        new(Revision, "Revisión", "Estado de la revisión: quién y cuándo", true, CalculadoraAsientos.TextoRevision),
        new(Modificado, "Modificado", "Último cambio del asiento", true, a => a.ModificadoEl is { } m ? m.ToString("dd/MM/yyyy HH:mm", TextoDiario.Es) : "", Mono: true),
        new(Lote, "Lote", "Proceso y ejecución del asiento automático", true, a => CalculadoraAsientos.Lote(a)),
        new(Ejercicio, "Ejercicio", "Ejercicio del asiento", true, a => a.Ejercicio.Ejercicio, Derecha: true),
    ];

    /// <summary>HTML de la lista para el PDF, con el estilo del Diario; con grupos, una fila por grupo con su subtotal.</summary>
    public static string Html(string titulo, string subtitulo, IReadOnlyList<ColumnaAsientos> columnas, IReadOnlyList<GrupoAsientos> grupos)
    {
        static string E(string? t) => ExportacionDiario.E(t);
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"es\"><head><meta charset=\"utf-8\"><title>").Append(E(titulo)).Append("</title><style>")
          .Append(ExportacionDiario.EstiloPdf).Append("</style></head><body>");
        sb.Append("<h1>").Append(E(titulo)).Append("</h1><p>").Append(E(subtitulo)).Append("</p><table><thead><tr>");
        foreach (var c in columnas) sb.Append(c.Derecha ? "<th class=\"n\">" : "<th>").Append(E(c.Titulo)).Append("</th>");
        sb.Append("</tr></thead><tbody>");
        var texto = columnas.FirstOrDefault(c => c.Clave == Descripcion) ?? columnas[0];
        void Resumen(string clase, string t, decimal importe)
        {
            sb.Append("<tr class=\"").Append(clase).Append("\">");
            foreach (var c in columnas)
                sb.Append("<td").Append(c.Derecha ? " class=\"n\"" : "").Append('>')
                  .Append(E(c.Clave == Importe ? ColumnasDiario.Formatear(importe) : c == texto ? t : "")).Append("</td>");
            sb.Append("</tr>");
        }
        var agrupado = grupos.Count > 1 || grupos.Any(g => g.Titulo.Length > 0);
        foreach (var g in grupos)
        {
            if (agrupado) Resumen("g", $"{g.Titulo} · {g.Numero} asiento{(g.Numero == 1 ? "" : "s")}", g.Importe);
            foreach (var a in g.Asientos)
            {
                sb.Append("<tr>");
                foreach (var c in columnas)
                    sb.Append("<td").Append(c.Derecha ? " class=\"n\"" : c.Mono ? " class=\"m\"" : "").Append('>').Append(E(c.Texto(a))).Append("</td>");
                sb.Append("</tr>");
            }
        }
        var n = grupos.Sum(g => g.Numero);
        Resumen("f", $"Total · {n} asiento{(n == 1 ? "" : "s")}", grupos.Sum(g => g.Importe));
        sb.Append("</tbody></table></body></html>");
        return sb.ToString();
    }
}
