using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ProConta.Nucleo.Tests;

/// <summary>
/// Vigila la regla de proyecto «Mensajes de error» (global-rules; usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida)
/// sobre el código fuente de src\: no puede aparecer un <c>new Error(…)</c> nuevo sin «qué hacer» (AccionCorrectora) ni un sitio
/// nuevo que enseñe el texto técnico de una excepción (<c>.Message</c>). Lo que ya había está en la lista base
/// <c>mensajes-error-pendientes.txt</c> (por fichero, cuántos de cada), que solo puede encoger: si un fichero tiene menos de los que
/// dice la lista, la prueba también falla para que se actualice. Las revisiones por áreas la van vaciando.
/// </summary>
[Trait("Area", "Nucleo")]
public sealed partial class MensajesErrorTests
{
    /// <summary>Con esta variable a 1, la prueba reescribe la lista base y el inventario por áreas en vez de comparar.</summary>
    public const string VariableRegenerar = "PROCONTA_REGENERAR_PENDIENTES";

    /// <summary>Marca que, escrita en la misma línea, declara que ese <c>.Message</c> no se enseña al operador como mensaje.</summary>
    public const string MarcaTextoTecnico = "texto técnico:";

    private const string ListaBase = "tests/ProConta.Nucleo.Tests/mensajes-error-pendientes.txt";
    private const string Inventario = "sources/usabilidad/mensajes-de-error-inventario.md";

    public sealed record Recuento(int SinAccion, int TextoTecnico);

    [Fact]
    public void Ningun_error_nuevo_sin_que_hacer_ni_texto_tecnico_y_la_lista_base_solo_encoge()
    {
        var raiz = RaizRepositorio();
        var actual = Contar(raiz);
        if (Environment.GetEnvironmentVariable(VariableRegenerar) == "1")
        {
            EscribirListaBase(raiz, actual);
            EscribirInventario(raiz, actual);
            return;
        }
        var lista = LeerListaBase(raiz);
        var nuevos = new List<string>();
        var arreglados = new List<string>();
        foreach (var fichero in actual.Keys.Union(lista.Keys).Order(StringComparer.Ordinal))
        {
            var a = actual.GetValueOrDefault(fichero) ?? new Recuento(0, 0);
            var b = lista.GetValueOrDefault(fichero) ?? new Recuento(0, 0);
            if (a.SinAccion > b.SinAccion) nuevos.Add($"{fichero}: {a.SinAccion - b.SinAccion} «new Error(…)» sin AccionCorrectora");
            if (a.TextoTecnico > b.TextoTecnico) nuevos.Add($"{fichero}: {a.TextoTecnico - b.TextoTecnico} sitio(s) que enseñan «.Message»");
            if (a.SinAccion < b.SinAccion || a.TextoTecnico < b.TextoTecnico) arreglados.Add($"{fichero}: ahora {a.SinAccion} sin «qué hacer» y {a.TextoTecnico} con texto técnico");
        }
        Assert.True(nuevos.Count == 0,
            "Hay errores nuevos que dejan al operador sin salida (regla «Mensajes de error» de global-rules). Da a cada Error su " +
            "AccionCorrectora, y no enseñes ex.Message como mensaje: traduce el error (o, si ese .Message va a un detalle técnico o al " +
            $"registro, escribe en la misma línea el comentario «// {MarcaTextoTecnico} <motivo>»):\n" + string.Join("\n", nuevos));
        Assert.True(arreglados.Count == 0,
            $"Bien: hay pendientes arreglados. La lista base {ListaBase} solo puede encoger: regénerala con {VariableRegenerar}=1 " +
            "(dotnet test --filter MensajesErrorTests) y súbela con el cambio:\n" + string.Join("\n", arreglados));
    }

    [Fact]
    public void Reconoce_la_accion_correctora_posicional_y_con_nombre()
    {
        const string codigo = """
            var a = new Error("A", "Mensaje, con coma", null, "Causa", "Haz esto.");
            var b = new Error("B", $"Mensaje {Formato(x, "y")}", AccionCorrectora: "Haz esto.");
            var c = new Error("C", "Sin acción", "Registro", "Causa");
            var d = new Error("D", "Acción nula", null, null, null, "detalle");
            var e = new Error("E", "Acción vacía", null, null, "");
            // var f = new Error("F", "En un comentario no cuenta");
            var g = "new Error(\"G\") en un texto tampoco";
            var h = new ProConta.Nucleo.Resultados.Error("H", @"Verbatim ""con comillas"", y coma");
            var i = new ErrorDatos("I", "Otro tipo no cuenta");
            """;
        Assert.Equal(4, ContarSinAccion(codigo));
    }

    [Fact]
    public void Reconoce_el_texto_tecnico_y_su_marca()
    {
        const string codigo = """
            Aviso($"No he podido: {ex.Message}");
            Aviso("No he podido: " + error.Message);
            var detalle = ex.Message;
            Registrar(ex.Message); // texto técnico: va al registro
            MessageBox.Show("Hola");
            // Aviso(ex.Message) en un comentario no cuenta
            """;
        Assert.Equal(2, ContarTextoTecnico(codigo));
    }

    // ---------- recuento ----------

    /// <summary>Recuento de cada fichero de src\ que tiene algún pendiente, por ruta relativa con «/».</summary>
    public static SortedDictionary<string, Recuento> Contar(string raiz)
    {
        var resultado = new SortedDictionary<string, Recuento>(StringComparer.Ordinal);
        var src = Path.Combine(raiz, "src");
        foreach (var fichero in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var relativa = Path.GetRelativePath(raiz, fichero).Replace('\\', '/');
            if (relativa.Split('/').Any(p => p is "bin" or "obj")) continue;
            var texto = File.ReadAllText(fichero);
            var r = new Recuento(ContarSinAccion(texto), ContarTextoTecnico(texto));
            if (r.SinAccion + r.TextoTecnico > 0) resultado[relativa] = r;
        }
        return resultado;
    }

    /// <summary><c>new Error(…)</c> (también cualificado) cuyo quinto argumento o <c>AccionCorrectora:</c> falta, es null o es "".</summary>
    public static int ContarSinAccion(string texto)
    {
        var codigo = Enmascarar(texto, cadenas: true);
        var n = 0;
        foreach (Match m in NuevoError().Matches(codigo))
        {
            var abre = m.Index + m.Length - 1;
            var argumentos = Argumentos(codigo, abre);
            if (argumentos is null) continue;
            string? accion = null;
            var posicionales = 0;
            var conNombre = false;
            foreach (var a in argumentos)
            {
                var nombre = ArgumentoConNombre().Match(a);
                if (nombre.Success)
                {
                    conNombre = true;
                    if (nombre.Groups[1].Value == "AccionCorrectora") accion = a[nombre.Length..].Trim();
                    continue;
                }
                if (conNombre) continue;
                if (posicionales == 4) accion = a.Trim();
                posicionales++;
            }
            if (accion is null or "null" or "\"\"" or "") n++;
        }
        return n;
    }

    /// <summary>Líneas de código (sin comentarios) que leen <c>.Message</c> de una excepción, salvo las que van a un detalle, al registro o llevan la marca.</summary>
    public static int ContarTextoTecnico(string texto)
    {
        var sinComentarios = Enmascarar(texto, cadenas: false);
        var lineasOriginales = texto.Split('\n');
        var lineas = sinComentarios.Split('\n');
        var n = 0;
        for (var i = 0; i < lineas.Length; i++)
        {
            var cuantos = Mensaje().Matches(lineas[i]).Count;
            if (cuantos == 0) continue;
            var original = lineasOriginales[i];
            if (original.Contains(MarcaTextoTecnico, StringComparison.OrdinalIgnoreCase)) continue;
            if (Excluida().IsMatch(lineas[i])) continue;
            n += cuantos;
        }
        return n;
    }

    /// <summary>Argumentos de primer nivel de la llamada cuyo paréntesis abre en <paramref name="abre"/>; null si no cierra.</summary>
    private static List<string>? Argumentos(string codigo, int abre)
    {
        var nivel = 0;
        var inicio = abre + 1;
        var argumentos = new List<string>();
        for (var i = abre + 1; i < codigo.Length; i++)
        {
            switch (codigo[i])
            {
                case '(' or '[' or '{': nivel++; break;
                case ')' or ']' or '}':
                    if (nivel == 0)
                    {
                        var ultimo = codigo[inicio..i];
                        if (ultimo.Trim().Length > 0 || argumentos.Count > 0) argumentos.Add(ultimo);
                        return argumentos;
                    }
                    nivel--;
                    break;
                case ',' when nivel == 0:
                    argumentos.Add(codigo[inicio..i]);
                    inicio = i + 1;
                    break;
            }
        }
        return null;
    }

    /// <summary>
    /// Copia del código con los comentarios en blanco y, con <paramref name="cadenas"/>, también el contenido de las cadenas y los
    /// caracteres (se quedan sus comillas), conservando la longitud y los saltos de línea.
    /// </summary>
    public static string Enmascarar(string s, bool cadenas)
    {
        var b = s.ToCharArray();
        void Blanco(int desde, int hasta)
        {
            for (var k = Math.Max(0, desde); k <= Math.Min(hasta, b.Length - 1); k++)
                if (b[k] is not ('\n' or '\r')) b[k] = ' ';
        }
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                var fin = s.IndexOf('\n', i);
                if (fin < 0) fin = s.Length;
                Blanco(i, fin - 1);
                i = fin;
            }
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                var fin = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                fin = fin < 0 ? s.Length : fin + 2;
                Blanco(i, fin - 1);
                i = fin;
            }
            else if (c == '\'')
            {
                var fin = SaltarCaracter(s, i);
                if (cadenas) Blanco(i + 1, fin - 1);
                i = fin + 1;
            }
            else if (c == '"')
            {
                var fin = SaltarCadena(s, i);
                if (cadenas) Blanco(i + 1, fin - 1);
                i = fin + 1;
            }
            else i++;
        }
        return new string(b);
    }

    private static int SaltarCaracter(string s, int i)
    {
        for (var j = i + 1; j < s.Length; j++)
        {
            if (s[j] == '\\') j++;
            else if (s[j] == '\'' || s[j] == '\n') return j;
        }
        return s.Length - 1;
    }

    /// <summary>Índice de la comilla que cierra la cadena que empieza en <paramref name="i"/> (normal, verbatim, interpolada o raw).</summary>
    private static int SaltarCadena(string s, int i)
    {
        var verbatim = false;
        var interpolada = false;
        for (var k = i - 1; k >= 0 && s[k] is '@' or '$'; k--)
        {
            if (s[k] == '@') verbatim = true;
            else interpolada = true;
        }
        var comillas = 0;
        while (i + comillas < s.Length && s[i + comillas] == '"') comillas++;
        if (comillas >= 3)
        {
            var cierre = s.IndexOf(new string('"', comillas), i + comillas, StringComparison.Ordinal);
            return cierre < 0 ? s.Length - 1 : cierre + comillas - 1;
        }
        for (var j = i + 1; j < s.Length; j++)
        {
            var c = s[j];
            if (verbatim && c == '"')
            {
                if (j + 1 < s.Length && s[j + 1] == '"') { j++; continue; }
                return j;
            }
            if (!verbatim && c == '\\') { j++; continue; }
            if (!verbatim && c == '"') return j;
            if (!verbatim && c == '\n') return j;
            if (interpolada && c == '{')
            {
                if (j + 1 < s.Length && s[j + 1] == '{') { j++; continue; }
                j = SaltarHueco(s, j);
            }
        }
        return s.Length - 1;
    }

    /// <summary>Índice de la llave que cierra el hueco de una cadena interpolada.</summary>
    private static int SaltarHueco(string s, int abre)
    {
        var nivel = 0;
        for (var j = abre + 1; j < s.Length; j++)
        {
            switch (s[j])
            {
                case '{': nivel++; break;
                case '}':
                    if (nivel == 0) return j;
                    nivel--;
                    break;
                case '"': j = SaltarCadena(s, j); break;
                case '\'': j = SaltarCaracter(s, j); break;
            }
        }
        return s.Length - 1;
    }

    // ---------- lista base e inventario ----------

    private static SortedDictionary<string, Recuento> LeerListaBase(string raiz)
    {
        var lista = new SortedDictionary<string, Recuento>(StringComparer.Ordinal);
        var ruta = Path.Combine(raiz, ListaBase);
        if (!File.Exists(ruta)) return lista;
        foreach (var linea in File.ReadAllLines(ruta))
        {
            if (linea.Length == 0 || linea.StartsWith('#')) continue;
            var p = linea.Split('\t');
            lista[p[0]] = new Recuento(int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture));
        }
        return lista;
    }

    private static void EscribirListaBase(string raiz, SortedDictionary<string, Recuento> actual)
    {
        var sb = new StringBuilder();
        sb.Append("# Pendientes de la regla «Mensajes de error» (global-rules), por fichero: ruta, «new Error(…)» sin AccionCorrectora y sitios que\n");
        sb.Append("# enseñan «.Message». La vigila MensajesErrorTests: solo puede encoger. Se regenera con ").Append(VariableRegenerar).Append("=1.\n");
        foreach (var (f, r) in actual) sb.Append(f).Append('\t').Append(r.SinAccion).Append('\t').Append(r.TextoTecnico).Append('\n');
        File.WriteAllText(Path.Combine(raiz, ListaBase), sb.ToString(), new UTF8Encoding(false));
    }

    /// <summary>Módulo de un fichero: su proyecto de src («src/ProConta.Facturacion.UI/…» → «Facturacion.UI»).</summary>
    public static string Modulo(string relativa)
    {
        var proyecto = relativa.Split('/')[1];
        return proyecto.StartsWith("ProConta.", StringComparison.Ordinal) ? proyecto["ProConta.".Length..] : proyecto;
    }

    private static void EscribirInventario(string raiz, SortedDictionary<string, Recuento> actual)
    {
        var porModulo = actual.GroupBy(kv => Modulo(kv.Key))
            .Select(g => (Modulo: g.Key, Ficheros: g.Count(), SinAccion: g.Sum(x => x.Value.SinAccion), TextoTecnico: g.Sum(x => x.Value.TextoTecnico)))
            .OrderByDescending(x => x.SinAccion + x.TextoTecnico).ThenBy(x => x.Modulo, StringComparer.Ordinal).ToList();
        var sb = new StringBuilder();
        sb.Append("# Inventario de mensajes de error pendientes, por área\n\n");
        sb.Append("Lo genera la prueba `MensajesErrorTests` (tests/ProConta.Nucleo.Tests) con `").Append(VariableRegenerar).Append("=1`, junto con su lista base\n");
        sb.Append("`").Append(ListaBase).Append("`. Sirve para repartir la revisión por áreas en hilos aparte\n");
        sb.Append("(usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida). Cada número es un pendiente de la regla «Mensajes de error»:\n\n");
        sb.Append("- **Sin «qué hacer»**: `new Error(…)` sin AccionCorrectora (o con null o \"\").\n");
        sb.Append("- **Texto técnico**: líneas que usan el `.Message` de una excepción fuera de un detalle o del registro; muchas lo enseñan al operador.\n\n");
        sb.Append("| Módulo | Ficheros | Sin «qué hacer» | Texto técnico |\n|---|---:|---:|---:|\n");
        foreach (var m in porModulo) sb.Append($"| {m.Modulo} | {m.Ficheros} | {m.SinAccion} | {m.TextoTecnico} |\n");
        sb.Append($"| **Total** | {porModulo.Sum(m => m.Ficheros)} | {porModulo.Sum(m => m.SinAccion)} | {porModulo.Sum(m => m.TextoTecnico)} |\n");
        var ruta = Path.Combine(raiz, Inventario);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        File.WriteAllText(ruta, sb.ToString(), new UTF8Encoding(false));
    }

    private static string RaizRepositorio()
    {
        for (var carpeta = new DirectoryInfo(AppContext.BaseDirectory); carpeta is not null; carpeta = carpeta.Parent)
            if (File.Exists(Path.Combine(carpeta.FullName, "ProContaVF.slnx"))) return carpeta.FullName;
        throw new InvalidOperationException("No encuentro ProContaVF.slnx subiendo desde " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"\bnew\s+(?:[A-Za-z_][\w.]*\.)?Error\s*\(")]
    private static partial Regex NuevoError();

    [GeneratedRegex(@"^\s*([A-Za-z_]\w*)\s*:(?!:)")]
    private static partial Regex ArgumentoConNombre();

    [GeneratedRegex(@"\.Message\b(?!s)")]
    private static partial Regex Mensaje();

    /// <summary>Líneas donde el texto técnico va a un detalle copiable, al registro, a la consola de errores o a una traza.</summary>
    [GeneratedRegex(@"[Dd]etalle|DetalleTecnico|Registr|Console\.Error|Debug\.|Trace\.|_log\b|Logger|LogError|LogWarning", RegexOptions.None)]
    private static partial Regex Excluida();
}
