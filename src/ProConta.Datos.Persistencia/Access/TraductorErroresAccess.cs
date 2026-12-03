using System.Data.OleDb;
using System.Text.RegularExpressions;
using ProConta.Nucleo.Resultados;

namespace ProConta.Datos.Persistencia.Access;

/// <summary>
/// Traduce los errores de ACE a excepciones explícitas que dicen, con palabras del operador, qué dato falla, por qué y qué hacer
/// (datos/persistencia; usabilidad/mensajes-de-error-que-no-lleven-a-callejon-sin-salida). Lo que no sabe traducir sale como
/// «Datos.Fallo», con el texto de Access en la causa, y se avisa a <see cref="ErroresDatosSinTraducir"/> para que quede en el
/// registro de errores con su SQL. Los códigos se comprobaron provocándolos contra una accdb (ErroresAccessTraducidosTests).
/// </summary>
internal static partial class TraductorErroresAccess
{
    private static readonly HashSet<int> _tablaAusente = [3078, 3011, 3265];
    private static readonly HashSet<int> _unicidad = [3022];
    private static readonly HashSet<int> _integridad = [3200, 3201];
    private static readonly HashSet<int> _bloqueo = [3006, 3008, 3704, 3356, 3009, 3045, 3050, 3051, 3186, 3187, 3188, 3197, 3218, 3260, 3734];
    private static readonly HashSet<int> _noDisponible = [3024, 3043, 3044, 3049];
    private static readonly HashSet<int> _obligatorio = [3314];
    private static readonly HashSet<int> _cadenaVacia = [3315];
    private static readonly HashSet<int> _demasiadoLargo = [3163];
    private static readonly HashSet<int> _reglaValidacion = [3316, 3317];
    private static readonly HashSet<int> _tipoNoValido = [3421, 3464];
    private static readonly HashSet<int> _desbordamiento = [3072, 3349];

    /// <param name="parametros">Valores de la consulta, para averiguar qué texto no cabe (ACE no lo dice).</param>
    /// <param name="esquema">Estructura de la BD, para saber cuánto cabe en cada campo; null si no se puede leer.</param>
    public static ExcepcionDatos Traducir(OleDbException ex, string ruta, string? sql, IReadOnlyList<object?>? parametros = null, Func<EsquemaFisico?>? esquema = null)
    {
        var traducida = Traducir(CodigoAccess(ex), ex.Message, ex, ruta, sql, parametros, esquema);
        if (traducida.Error.Codigo == CodigoSinTraducir) ErroresDatosSinTraducir.Avisar(traducida);
        return traducida;
    }

    /// <summary>Código del error que no se sabe traducir.</summary>
    public const string CodigoSinTraducir = "Datos.Fallo";

    internal static ExcepcionDatos Traducir(int? codigo, string textoAce, Exception interna, string ruta, string? sql,
        IReadOnlyList<object?>? parametros = null, Func<EsquemaFisico?>? esquema = null)
    {
        var detalle = $"ACE {codigo?.ToString() ?? "?"}: {textoAce}" + (sql is null ? "" : $" | SQL: {sql}");
        var mensaje = textoAce.ToLowerInvariant();
        var tablaSql = TablaDeSql(sql);
        var verbo = EsLectura(sql) ? "leer" : "guardar";

        if (Es(codigo, _tablaAusente) || mensaje.Contains("no puede encontrar la tabla") || mensaje.Contains("cannot find the input table"))
            return new TablaAusenteException(new Error("Datos.TablaAusente",
                "Falta una tabla o consulta que necesito en la base de datos.", ruta,
                "La estructura de la BD no es la que espera esta versión del programa: " + textoAce,
                "Ejecuta el ActualizadorEsquema sobre esta BD o comprueba que la ubicación de datos apunta a la BD correcta.", detalle), interna);

        if (Es(codigo, _unicidad) || mensaje.Contains("duplicados") || mensaje.Contains("duplicate values"))
            return new UnicidadException(new Error("Datos.Duplicado",
                "No puedo guardar el registro porque ya existe otro con los mismos datos únicos.", tablaSql,
                "Un índice único de la BD impide el duplicado.",
                "Revisa el código o identificador que has escrito; si es un número automático, vuelve a intentarlo.", detalle), interna);

        if (Es(codigo, _integridad) || mensaje.Contains("registro relacionado") || mensaje.Contains("related record"))
            return new IntegridadReferencialException(new Error("Datos.Integridad",
                "No puedo hacer el cambio porque rompería la relación con otros registros.", tablaSql,
                codigo == 3200 ? "Hay registros que dependen de este." : "Falta el registro relacionado.",
                "Revisa los registros relacionados antes de repetir la operación.", detalle), interna);

        if (Es(codigo, _bloqueo) || mensaje.Contains("bloquead") || mensaje.Contains("locked") || mensaje.Contains("en uso"))
            return new BloqueoException(new Error("Datos.Bloqueo",
                "La base de datos o el registro está ocupado por otra sesión.", ruta,
                "Otro usuario lo está usando en este momento.",
                "Espera unos segundos y vuelve a intentarlo; si persiste, comprueba qué sesión lo tiene abierto.", detalle), interna);

        if (Es(codigo, _noDisponible))
            return new BaseDatosNoDisponibleException(new Error("Datos.BDNoDisponible",
                "No puedo abrir la base de datos.", ruta,
                textoAce,
                "Comprueba la ubicación de datos en la configuración y que tienes permiso sobre la carpeta.", detalle), interna);

        if (Es(codigo, _obligatorio) || mensaje.Contains("escriba un valor en el campo") || mensaje.Contains("you must enter a value"))
        {
            var (tabla, campo) = TablaCampo(textoAce, tablaSql);
            var nombre = Nombre(campo, tabla);
            return new DatoRechazadoException(new Error("Datos.Obligatorio",
                $"No puedo {verbo} porque falta un dato obligatorio: {nombre}.", Afectado(tabla, campo),
                "La base de datos exige ese dato y ha llegado vacío.",
                campo is null
                    ? "Rellena los datos obligatorios de la ficha y vuelve a guardar."
                    : $"Rellena «{NombresLegibles.Campo(campo)}» y vuelve a guardar. Si la pantalla no te deja escribirlo, copia el detalle técnico y envíalo a quien te da soporte: el programa debería pedírtelo antes.",
                detalle), interna);
        }

        if (Es(codigo, _cadenaVacia) || mensaje.Contains("cadena de longitud cero") || mensaje.Contains("zero-length string"))
        {
            var (tabla, campo) = TablaCampo(textoAce, tablaSql);
            var nombre = Nombre(campo, tabla);
            return new DatoRechazadoException(new Error("Datos.TextoVacio",
                $"No puedo {verbo} porque el dato {nombre} está vacío y la base de datos no lo admite vacío.", Afectado(tabla, campo),
                "Ese campo no admite un texto vacío (sin ningún carácter).",
                campo is null
                    ? "Escribe los datos que faltan y vuelve a guardar."
                    : $"Escribe un valor en «{NombresLegibles.Campo(campo)}» y vuelve a guardar. Si es un dato que no se conoce todavía, copia el detalle técnico y envíalo a quien te da soporte para que el programa lo deje en blanco.",
                detalle), interna);
        }

        if (Es(codigo, _demasiadoLargo) || mensaje.Contains("demasiado pequeño para aceptar") || mensaje.Contains("field is too small"))
        {
            if (TextoQueNoCabe(sql, parametros, esquema) is { } largo)
                return new DatoRechazadoException(new Error("Datos.DemasiadoLargo",
                    $"No puedo {verbo} porque el texto de {Nombre(largo.Campo, largo.Tabla)} es demasiado largo: tiene {largo.Escritos} caracteres y caben {largo.Caben}.",
                    Afectado(largo.Tabla, largo.Campo),
                    $"Ese campo de la base de datos admite como mucho {largo.Caben} caracteres.",
                    $"Acorta «{NombresLegibles.Campo(largo.Campo)}» a {largo.Caben} caracteres como mucho y vuelve a guardar.", detalle), interna);
            return new DatoRechazadoException(new Error("Datos.DemasiadoLargo",
                $"No puedo {verbo} porque uno de los textos es más largo de lo que admite la base de datos" + (tablaSql is null ? "." : $" en {tablaSql}."),
                tablaSql,
                "Cada campo de texto tiene un máximo de caracteres y alguno lo supera.",
                "Acorta los textos más largos (descripciones, notas, nombres, direcciones) y vuelve a guardar.", detalle), interna);
        }

        if (Es(codigo, _reglaValidacion) || mensaje.Contains("regla de validación") || mensaje.Contains("validation rule"))
        {
            var (tabla, campo) = TablaCampo(textoAce, tablaSql);
            var regla = ReglaValidacion().Match(textoAce) is { Success: true } m ? m.Groups[1].Value : null;
            var sujeto = campo is null ? $"uno de los datos{(tabla is null ? "" : $" de {tabla}")}" : $"el valor de {Nombre(campo, tabla)}";
            return new DatoRechazadoException(new Error("Datos.ReglaValidacion",
                $"No puedo {verbo} porque {sujeto} no cumple la regla que exige la base de datos.", Afectado(tabla, campo),
                regla is null ? $"La base de datos ha respondido: «{textoAce}»." : $"La regla que debe cumplir es {regla}.",
                campo is null
                    ? "Corrige los datos para que cumplan la regla y vuelve a guardar."
                    : $"Corrige «{NombresLegibles.Campo(campo)}» para que cumpla la regla y vuelve a guardar.", detalle), interna);
        }

        if (Es(codigo, _tipoNoValido) || mensaje.Contains("no coinciden los tipos de datos") || mensaje.Contains("data type mismatch"))
            return new DatoRechazadoException(new Error("Datos.TipoNoValido",
                $"No puedo {verbo} porque un dato{(tablaSql is null ? "" : $" de {tablaSql}")} no es del tipo que espera la base de datos (por ejemplo, un texto donde va un número o una fecha).",
                tablaSql,
                "La base de datos no ha podido convertir uno de los valores al tipo de su campo.",
                "Revisa que las fechas, importes y números tienen un valor válido y vuelve a intentarlo; si están bien, copia el detalle técnico y envíalo a quien te da soporte.", detalle), interna);

        if (Es(codigo, _desbordamiento) || mensaje == "desbordamiento" || mensaje == "overflow" || mensaje.Contains("numeric field overflow"))
            return new DatoRechazadoException(new Error("Datos.Desbordamiento",
                $"No puedo {verbo} porque un número es demasiado grande para el campo donde se guarda{(tablaSql is null ? "" : $" en {tablaSql}")}.",
                tablaSql,
                "Cada campo numérico tiene un valor máximo y alguno de los números lo supera.",
                "Revisa las cantidades, importes y números que has escrito (quizá sobra algún cero) y vuelve a guardar.", detalle), interna);

        return new ExcepcionDatos(new Error(CodigoSinTraducir,
            "La base de datos ha devuelto un error que no sé explicar.", tablaSql ?? ruta,
            $"Access ha respondido: «{textoAce}».",
            "Vuelve a intentarlo. He guardado el detalle, con la consulta, en el registro de errores (Configuración › Registro de errores); si se repite, envíalo a quien te da soporte.",
            detalle), interna);
    }

    private static bool Es(int? codigo, HashSet<int> codigos) => codigo is int c && codigos.Contains(c);

    private static string Nombre(string? campo, string? tabla) =>
        campo is null ? (tabla is null ? "(no lo dice la base de datos)" : $"de {tabla}") : $"«{NombresLegibles.Campo(campo)}»" + (tabla is null ? "" : $" ({tabla})");

    private static string? Afectado(string? tabla, string? campo) =>
        (tabla, campo) switch
        {
            (null, null) => null,
            (_, null) => $"Tabla {tabla}",
            (null, _) => $"Campo {campo}",
            _ => $"Tabla {tabla}, campo {campo}",
        };

    /// <summary>«... el campo 'Facturas.Descripcion' ...» → (Facturas, Descripcion). Solo la tabla si el texto no nombra campo.</summary>
    internal static (string? Tabla, string? Campo) TablaCampo(string textoAce, string? tablaSql)
    {
        foreach (Match m in EntreComillas().Matches(textoAce))
        {
            var v = m.Groups[1].Value;
            var punto = v.LastIndexOf('.');
            if (punto > 0 && punto < v.Length - 1 && Identificador().IsMatch(v[..punto]) && Identificador().IsMatch(v[(punto + 1)..]))
                return (v[..punto], v[(punto + 1)..]);
        }
        // Regla de validación de la tabla: «... establecida para 'Facturas'».
        if (ParaTabla().Match(textoAce) is { Success: true } t) return (t.Groups[1].Value, null);
        return (tablaSql, null);
    }

    private static bool EsLectura(string? sql) => sql is not null && sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase);

    /// <summary>Tabla que escribe o lee una SQL (INSERT INTO T, UPDATE T, DELETE FROM T, SELECT … FROM T).</summary>
    internal static string? TablaDeSql(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql)) return null;
        var m = TablaSql().Match(sql);
        return m.Success ? m.Groups[1].Value : null;
    }

    internal sealed record TextoLargo(string Tabla, string Campo, int Escritos, int Caben);

    /// <summary>
    /// El texto que no cabe: une cada «?» de un INSERT o del SET de un UPDATE con su columna y compara el largo del valor con el
    /// que admite el campo. Null si no se puede averiguar.
    /// </summary>
    internal static TextoLargo? TextoQueNoCabe(string? sql, IReadOnlyList<object?>? parametros, Func<EsquemaFisico?>? esquema)
    {
        if (sql is null || parametros is null || esquema is null) return null;
        var (tabla, columnas) = ColumnasDeParametros(sql);
        if (tabla is null) return null;
        EsquemaFisico? e;
        try { e = esquema(); }
        catch (Exception ex) when (ex is OleDbException or InvalidOperationException) { return null; }
        var t = e?.Tabla(tabla);
        if (t is null) return null;
        for (var i = 0; i < Math.Min(columnas.Count, parametros.Count); i++)
        {
            if (columnas[i] is not { } c || parametros[i] is not string s) continue;
            var col = t.Columna(c);
            if (col?.Longitud is int max && max > 0 && col.Tipo.StartsWith("TEXT", StringComparison.OrdinalIgnoreCase) && s.Length > max)
                return new TextoLargo(t.Nombre, col.Nombre, s.Length, max);
        }
        return null;
    }

    /// <summary>
    /// Columna de cada «?» de la SQL, por orden: en un INSERT, la de su posición en la lista de valores; en un UPDATE, la del
    /// «columna = ?» del SET. Los «?» de otras partes (WHERE, expresiones) quedan en null.
    /// </summary>
    internal static (string? Tabla, IReadOnlyList<string?> Columnas) ColumnasDeParametros(string sql)
    {
        var columnas = new List<string?>();
        var insert = InsertSql().Match(sql);
        if (insert.Success)
        {
            var nombres = PartirComas(insert.Groups[2].Value).Select(n => n.Trim().Trim('[', ']')).ToList();
            var valores = PartirComas(insert.Groups[3].Value);
            for (var i = 0; i < valores.Count; i++)
            {
                var n = Interrogaciones(valores[i]);
                for (var k = 0; k < n; k++) columnas.Add(n == 1 && valores[i].Trim() == "?" && i < nombres.Count ? nombres[i] : null);
            }
            return (insert.Groups[1].Value, columnas);
        }
        var update = UpdateSql().Match(sql);
        if (update.Success)
        {
            foreach (var asignacion in PartirComas(update.Groups[2].Value))
            {
                var igual = asignacion.IndexOf('=');
                var valor = igual < 0 ? asignacion : asignacion[(igual + 1)..];
                var n = Interrogaciones(valor);
                for (var k = 0; k < n; k++) columnas.Add(n == 1 && valor.Trim() == "?" && igual > 0 ? asignacion[..igual].Trim().Trim('[', ']') : null);
            }
            return (update.Groups[1].Value, columnas);
        }
        return (TablaDeSql(sql), columnas);
    }

    private static int Interrogaciones(string texto)
    {
        var n = 0;
        var comillas = false;
        foreach (var c in texto)
        {
            if (c == '\'') comillas = !comillas;
            else if (c == '?' && !comillas) n++;
        }
        return n;
    }

    /// <summary>Parte por las comas que no están dentro de paréntesis ni de comillas.</summary>
    private static List<string> PartirComas(string texto)
    {
        var partes = new List<string>();
        var nivel = 0;
        var comillas = false;
        var inicio = 0;
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (c == '\'') comillas = !comillas;
            else if (comillas) continue;
            else if (c == '(') nivel++;
            else if (c == ')') nivel--;
            else if (c == ',' && nivel == 0)
            {
                partes.Add(texto[inicio..i]);
                inicio = i + 1;
            }
        }
        partes.Add(texto[inicio..]);
        return partes;
    }

    /// <summary>ACE devuelve el número de error de Access en SQLState; si no, se usa NativeError.</summary>
    internal static int? CodigoAccess(OleDbException ex)
    {
        foreach (OleDbError error in ex.Errors)
        {
            if (int.TryParse(error.SQLState, out var codigo) && codigo > 0) return codigo;
            if (error.NativeError > 0 && error.NativeError < 100000) return error.NativeError;
        }
        return null;
    }

    [GeneratedRegex(@"'([^']+)'")]
    private static partial Regex EntreComillas();

    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{N}_ ]*$")]
    private static partial Regex Identificador();

    [GeneratedRegex(@"(?:establecida para|set for) '([^'.]+)'", RegexOptions.IgnoreCase)]
    private static partial Regex ParaTabla();

    [GeneratedRegex(@"(?:regla de validación|validation rule) '(.+?)' (?:establecida para|set for)", RegexOptions.IgnoreCase)]
    private static partial Regex ReglaValidacion();

    [GeneratedRegex(@"^\s*(?:INSERT\s+INTO|UPDATE|DELETE\s+FROM|DELETE\s+\*?\s*FROM|SELECT\b.*?\bFROM)\s+\[?([\p{L}\p{N}_]+)\]?", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TablaSql();

    [GeneratedRegex(@"^\s*INSERT\s+INTO\s+\[?([\p{L}\p{N}_]+)\]?\s*\((.*?)\)\s*VALUES\s*\((.*)\)\s*;?\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex InsertSql();

    [GeneratedRegex(@"^\s*UPDATE\s+\[?([\p{L}\p{N}_]+)\]?\s+SET\s+(.*?)(?:\s+WHERE\s+.*)?$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex UpdateSql();
}

/// <summary>
/// Punto de enganche de los errores de la BD que el traductor no sabe explicar («Datos.Fallo»): la App y el conector se
/// suscriben al arrancar y los guardan en el registro de errores con su SQL (plataforma/registro-errores). Los errores que sí
/// se traducen no llegan aquí. Un suscriptor que falla no interrumpe nada.
/// </summary>
public static class ErroresDatosSinTraducir
{
    public static event Action<ExcepcionDatos>? Ocurrido;

    internal static void Avisar(ExcepcionDatos error)
    {
        var suscriptores = Ocurrido;
        if (suscriptores is null) return;
        foreach (var s in suscriptores.GetInvocationList().Cast<Action<ExcepcionDatos>>())
        {
            try { s(error); }
            catch (Exception) { /* Registrar nunca debe tapar el error original. */ }
        }
    }
}
