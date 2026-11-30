using System.Text.RegularExpressions;

namespace ProConta.Nucleo.Tests;

/// <summary>
/// Cada clase de prueba lleva el rasgo «Area» de su módulo, para que «probar.cmd area» y «probar.cmd cambios» la encuentren
/// (global-rules, regla «Pruebas»). Se comprueba sobre el código fuente de tests\, así que avisa también de las pruebas nuevas.
/// </summary>
[Trait("Area", "Nucleo")]
public sealed partial class AreasPruebasTests
{
    [Fact]
    public void CadaClaseDePruebaLlevaElAreaDeSuProyecto()
    {
        var carpetaTests = Path.Combine(RaizRepositorio(), "tests");
        var errores = new List<string>();
        foreach (var fichero in Directory.EnumerateFiles(carpetaTests, "*.cs", SearchOption.AllDirectories))
        {
            var relativa = Path.GetRelativePath(carpetaTests, fichero);
            if (relativa.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) continue;
            var texto = File.ReadAllText(fichero);
            if (!Prueba().IsMatch(texto)) continue;
            var area = AreaDelProyecto(relativa.Split(Path.DirectorySeparatorChar)[0]);
            // Clases de primer nivel: sin sangría con namespace de fichero, con 4 espacios con namespace de bloque.
            var sangria = NamespaceDeFichero().IsMatch(texto) ? "" : "    ";
            var clases = Regex.Matches(texto, $@"^{sangria}(public|internal)\s+((sealed|static|partial|abstract)\s+)*class\s", RegexOptions.Multiline);
            var marcadas = Regex.Matches(texto, $@"^\s*\[Trait\(""Area"", ""{area}""\)\]\s*\r?\n(\s*\[[^\r\n]*\]\s*\r?\n)*\s*(public|internal)\b[^\r\n]*\bclass\s", RegexOptions.Multiline);
            if (marcadas.Count < clases.Count)
                errores.Add($"{relativa}: falta [Trait(\"Area\", \"{area}\")] encima de alguna de sus {clases.Count} clases.");
        }
        Assert.True(errores.Count == 0,
            "Estas pruebas no llevan su área y «probar.cmd area/cambios» no las ejecutaría. Añade el atributo encima de la clase:\n" + string.Join("\n", errores));
    }

    /// <summary>ProConta.Compras.UI.Tests → Compras; ProConta.Plataforma.Configuracion.Tests → Configuracion; ProConta.UI.Base.Tests → UIBase.</summary>
    public static string AreaDelProyecto(string proyecto)
    {
        var nombre = proyecto["ProConta.".Length..^".Tests".Length];
        if (nombre.EndsWith(".UI", StringComparison.Ordinal)) nombre = nombre[..^".UI".Length];
        return nombre switch
        {
            "Plataforma.Configuracion" => "Configuracion",
            "UI.Base" => "UIBase",
            _ => nombre
        };
    }

    private static string RaizRepositorio()
    {
        for (var carpeta = new DirectoryInfo(AppContext.BaseDirectory); carpeta is not null; carpeta = carpeta.Parent)
            if (File.Exists(Path.Combine(carpeta.FullName, "ProContaVF.slnx"))) return carpeta.FullName;
        throw new InvalidOperationException("No encuentro ProContaVF.slnx subiendo desde " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"\[(Fact|Theory)\b")]
    private static partial Regex Prueba();

    [GeneratedRegex(@"^namespace [\w.]+;", RegexOptions.Multiline)]
    private static partial Regex NamespaceDeFichero();
}
