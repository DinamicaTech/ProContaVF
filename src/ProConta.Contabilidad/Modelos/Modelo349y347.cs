using System.Globalization;
using System.Text.RegularExpressions;
using ProConta.Contabilidad.Iva;

namespace ProConta.Contabilidad.Modelos;

/// <summary>Un operador intracomunitario del 349: país y número de su NIF comunitario, nombre, clave de operación y base del periodo.</summary>
public sealed record Operador349(string Pais, string Numero, string Nombre, char Clave, decimal Base);

/// <summary>El 349 de un trimestre: los operadores (uno por NIF y clave), el cuadre con el 303 y lo que impide presentarlo o conviene revisar.</summary>
public sealed record Declaracion349(int Ejercicio, int Trimestre, Declarante303 Declarante, IReadOnlyList<Operador349> Operadores, IReadOnlyList<string> Errores,
    IReadOnlyList<string> Avisos)
{
    public string Periodo => $"{Trimestre}T";
    public decimal Total => Operadores.Sum(o => o.Base);
    public bool Valida => Errores.Count == 0;
}

/// <summary>
/// Modelo 349, declaración recapitulativa de operaciones intracomunitarias (contabilidad/modelos-tributarios/modelo-349), sin BD, desde las
/// líneas de IVA del trimestre: adquisiciones intracomunitarias de bienes (clave A) y de servicios (I), entregas intracomunitarias
/// exentas (E5, clave E) y prestaciones de servicios a empresarios de la UE no sujetas por localización (N2, clave S). Un registro por
/// operador y clave con la suma de sus bases. Cuadra con el 303 del trimestre: A + I = casilla 10, E = 59. Sin registros de
/// rectificaciones: un operador con la suma negativa (abonos de un periodo anterior) no se genera y se explica cómo hacerlo en la Sede.
/// </summary>
public static class Modelo349
{
    public const string Modelo = "349";

    /// <summary>Códigos de país de la UE del NIF comunitario (Grecia es EL; XI, Irlanda del Norte para bienes).</summary>
    public static readonly IReadOnlySet<string> PaisesUe = new HashSet<string>(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "ES", "FI", "FR", "HR", "HU", "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI",
    };

    /// <param name="esBien">Si una adquisición intracomunitaria es de bienes (si no, de servicios).</param>
    /// <param name="pais">País del tercero cuando su NIF no lleva el prefijo (del libro de IVA).</param>
    public static Declaracion349 Calcular(IReadOnlyList<LineaIva> lineas, Resultado303 r303, int ejercicio, int trimestre, Declarante303 declarante, Func<LineaIva, bool> esBien,
        Func<LineaIva, string?> pais)
    {
        var errores = new List<string>();
        var avisos = new List<string>();
        var del = lineas.Where(l => l.Trimestre == trimestre).ToList();
        var partes = new List<(string Pais, string Numero, string Nombre, char Clave, decimal Base)>();
        void Anadir(LineaIva l, char clave)
        {
            var (p, n) = NifComunitario(l.Nif, pais(l));
            if (p is null || p == "ES" || !PaisesUe.Contains(p))
            {
                errores.Add($"{l.Tercero} ({l.Nif}) no tiene un NIF comunitario con país de la UE: corrige su NIF o su país en la ficha del tercero (factura {l.Factura}).");
                return;
            }
            partes.Add((p, n, l.Tercero, clave, l.Base));
        }
        foreach (var l in del.Where(Calculo303.EsIntracomunitaria)) Anadir(l, esBien(l) ? 'A' : 'I');
        foreach (var l in del.Where(l => Calculo303.EsRepercutido(l) && l.ClaveOperacion == "E5")) Anadir(l, 'E');
        foreach (var l in del.Where(l => Calculo303.EsRepercutido(l) && l.ClaveOperacion == "N2" && NifComunitario(l.Nif, pais(l)).Pais is { } p && PaisesUe.Contains(p) && p != "ES"))
            Anadir(l, 'S');
        var operadores = partes.GroupBy(x => (x.Pais, x.Numero, x.Clave))
            .Select(g => new Operador349(g.Key.Pais, g.Key.Numero, g.First().Nombre, g.Key.Clave, g.Sum(x => x.Base)))
            .OrderBy(o => o.Clave).ThenBy(o => o.Pais).ThenBy(o => o.Numero, StringComparer.Ordinal).ToList();
        foreach (var o in operadores.Where(o => o.Base < 0m))
            errores.Add($"{o.Nombre} ({o.Pais}{o.Numero}, clave {o.Clave}) suma {Euros(o.Base)} en el {trimestre}T: los abonos de operaciones de otro periodo van como rectificación, " +
                "que el programa aún no genera. Preséntalo desde la Sede o espera a que la suma sea positiva.");
        // Cuadre con el 303 del trimestre.
        var intra = r303.Linea(Calculo303.ClaveIntracomunitarias).En(trimestre).Base;
        var ai = operadores.Where(o => o.Clave is 'A' or 'I').Sum(o => o.Base);
        if (ai != intra) avisos.Add($"Las adquisiciones intracomunitarias del 349 ({Euros(ai)}) no son la casilla 10 del 303 del {trimestre}T ({Euros(intra)}): revisa las líneas sin NIF comunitario.");
        var entregas = r303.Linea(Calculo303.ClaveEntregasIntracomunitarias).En(trimestre).Base;
        var e = operadores.Where(o => o.Clave == 'E').Sum(o => o.Base);
        if (e != entregas) avisos.Add($"Las entregas intracomunitarias del 349 ({Euros(e)}) no son la casilla 59 del 303 del {trimestre}T ({Euros(entregas)}).");
        if (string.IsNullOrWhiteSpace(declarante.Nif)) errores.Add("La sociedad no tiene NIF: escríbelo en Configuración › Parámetros y tablas › Empresas.");
        return new Declaracion349(ejercicio, trimestre, declarante, operadores, errores, avisos);
    }

    /// <summary>Separa el NIF comunitario en país (2 letras) y número; si el NIF no lleva prefijo de la UE se usa el país del tercero.</summary>
    public static (string? Pais, string Numero) NifComunitario(string? nif, string? pais)
    {
        var n = RegistroInformativo.NormalizarNif(nif);
        if (n.Length > 2 && char.IsAsciiLetter(n[0]) && char.IsAsciiLetter(n[1]) && PaisesUe.Contains(n[..2])) return (n[..2], n[2..]);
        var p = (pais ?? "").Trim().ToUpperInvariant();
        if (p == "GR") p = "EL";
        return (p.Length == 2 ? p : null, n);
    }

    /// <summary>Registros del fichero: el tipo 1 del declarante y un tipo 2 por operador (diseño de la Orden del 349, sources/aeat/DR349.pdf).</summary>
    public static (string Tipo1, IReadOnlyList<string> Tipo2) Registros(Declaracion349 d, ContactoInformativa contacto, string numero, string? anterior = null, bool sustitutiva = false)
    {
        var validos = d.Operadores.Where(o => o.Base >= 0m).ToList();
        var t1 = Tipo1Informativa.Base(Modelo, d.Ejercicio, d.Declarante, contacto, numero, anterior, sustitutiva)
            .Texto(136, d.Periodo)
            .Num(138, 146, validos.Count).Importe(147, 161, validos.Sum(o => o.Base))
            .Num(162, 170, 0).Importe(171, 185, 0m)
            .Texto(186, " ");
        var t2 = validos.Select(o => new RegistroInformativo()
            .Texto(1, "2").Texto(2, Modelo).Num(5, 8, d.Ejercicio).Nif(9, d.Declarante.Nif)
            .An(76, 77, o.Pais).An(78, 92, o.Numero).An(93, 132, o.Nombre).Texto(133, o.Clave.ToString())
            .Importe(134, 146, o.Base).ToString()).ToList();
        return (t1.ToString(), t2);
    }

    private static string Euros(decimal v) => v.ToString("#,##0.00", CultureInfo.GetCultureInfo("es-ES")) + " €";
}

/// <summary>
/// Un declarado del 347: NIF, nombre, provincia (2 cifras del código postal), clave (A compras, B ventas) e importe de cada trimestre (IVA
/// incluido). <paramref name="Pais"/>: el código ISO del país de un no residente sin establecimiento permanente (provincia 99 y sin NIF
/// español en el fichero); null en los residentes.
/// </summary>
/// <param name="Facturas">Las facturas (o asientos del libro de IVA) que suma el tercero con esa clave, para el detalle de su documento de
/// contraste (contabilidad/modelos-tributarios/certificados); con un local alquilado, las del registro del local y las del resto juntas, en los dos.
/// No van en el fichero.</param>
public sealed record Declarado347(string Nif, string Nombre, string Provincia, char Clave, IReadOnlyList<decimal> Trimestres, bool InversionSujetoPasivo,
    bool ArrendamientoLocal = false, string? Pais = null, IReadOnlyList<Factura347>? Facturas = null)
{
    public decimal Total => Trimestres.Sum();
}

/// <summary>
/// Una factura de un declarado del 347: el asiento del libro de IVA, su número de factura (null si el libro no lo tiene), la fecha, el trimestre
/// en el que cuenta, la base, la cuota y el importe que suma al 347 (IVA incluido; la base en la inversión del sujeto pasivo y en los servicios de
/// fuera de la UE).
/// </summary>
public sealed record Factura347(int IdAsiento, string? Factura, DateTime Fecha, int Trimestre, decimal Base, decimal Cuota, decimal Importe)
{
    /// <summary>Lo que identifica el documento: su número de factura o, sin él, «Asiento nº …».</summary>
    public string Documento => string.IsNullOrWhiteSpace(Factura) ? $"Asiento nº {IdAsiento}" : Factura.Trim();

    /// <summary>Las líneas de IVA agrupadas por asiento, factura y trimestre, con el importe de cada línea según <paramref name="importe"/>.</summary>
    public static IReadOnlyList<Factura347> De(IEnumerable<LineaIva> lineas, Func<LineaIva, decimal> importe) =>
        [.. lineas.GroupBy(l => (l.IdAsiento, Factura: l.Factura?.Trim(), l.Trimestre))
            .Select(g => new Factura347(g.Key.IdAsiento, g.Key.Factura, g.Min(l => l.Fecha), g.Key.Trimestre, g.Sum(l => l.Base), g.Sum(l => l.Cuota), g.Sum(importe)))
            .OrderBy(f => f.Trimestre).ThenBy(f => f.Fecha).ThenBy(f => f.IdAsiento)];
}

/// <summary>Un local de negocio alquilado a un arrendatario en el año (registro de inmueble del 347): el inmueble y lo facturado por trimestres, IVA incluido.</summary>
public sealed record Arrendamiento347(string Nif, string Nombre, Inmueble180 Inmueble, IReadOnlyList<decimal> Trimestres)
{
    public decimal Total => Trimestres.Sum();

    /// <summary>Situación del 347 (1 normal, 2 País Vasco o Navarra, 3 sin referencia catastral, 4 extranjero) desde la del 180 (1 a 4).</summary>
    public int Situacion347 => Inmueble.Situacion switch { 2 or 3 => 2, 4 => 3, _ => 1 };
}

/// <param name="NifIncompletos">Terceros que pasan de 3.005,06 € con un NIF español sin la letra de control (un DNI de 8 cifras o un NIE de X, Y o Z y 7
/// cifras): no van en <paramref name="Declarados"/> y cada uno es un error que impide presentar hasta corregirlo (modelo-347, propietario 2026-12-15 20:16).</param>
public sealed record Declaracion347(int Ejercicio, Declarante303 Declarante, IReadOnlyList<Declarado347> Declarados, IReadOnlyList<string> Errores, IReadOnlyList<string> Avisos,
    IReadOnlyList<Arrendamiento347>? Inmuebles = null, IReadOnlyList<Declarado347>? NifIncompletos = null, IReadOnlyList<Declarado347>? NifNoValidos = null)
{
    public decimal Total => Declarados.Sum(x => x.Total);
    public bool Valida => Errores.Count == 0;
}

/// <summary>
/// Modelo 347, declaración anual de operaciones con terceras personas (contabilidad/modelos-tributarios/modelo-347), sin BD, desde las
/// líneas de IVA del año: por tercero (NIF español) y clave (A adquisiciones, B entregas), la suma de las facturas IVA incluido (en la
/// inversión del sujeto pasivo, la base y la marca), por trimestres, de los que pasan de 3.005,06 € en el año. Fuera: lo que va al 349
/// (intracomunitarias), las importaciones, los terceros sin NIF español (exportaciones, no establecidos), las facturas con retención (van
/// en el 190 o el 180) y los registros marcados en el libro como «no incluir en el 347».
/// <para>Servicios de fuera de la UE (contabilidad/modelos-tributarios/compras-en-modelos, propietario 2026-12-08 16:29 y 16:33): los
/// proveedores con zona fiscal «Fuera de la UE» por las compras en las que se autorrepercute el IVA (no las importaciones de bienes, que no
/// van), por la base y con la marca de inversión del sujeto pasivo, si pasan de 3.005,06 € en el año; van con provincia 99, el código ISO
/// de su país y sin NIF español. De ellos no se mira la marca «no incluir en el 347» del libro (las compras grabadas antes de los tipos de
/// factura la tienen solo por no ser nacionales); solo se quedan fuera las que llevan retención.</para>
/// </summary>
public static class Modelo347
{
    public const string Modelo = "347";
    public const decimal Umbral = 3005.06m;

    /// <summary>Provincia de los no residentes sin establecimiento permanente (diseño del 347, posiciones 77-78).</summary>
    public const string ProvinciaExtranjero = "99";

    /// <param name="excluir">Líneas que no van: con retención o marcadas «no incluir en el 347» en el libro de IVA.</param>
    /// <param name="codigoPostal">Código postal del tercero por su NIF (la provincia son sus dos primeras cifras).</param>
    /// <param name="arrendamientos">Locales de negocio alquilados en el año, por arrendatario e inmueble: su parte de las ventas va en un registro aparte con la marca
    /// de arrendamiento de local de negocio y cada uno en un registro de inmueble.</param>
    /// <param name="paisFueraUe">De un NIF, si es de un proveedor con zona fiscal «Fuera de la UE»: el código ISO de su país ("" si no se
    /// sabe); null si no lo es.</param>
    /// <param name="conRetencion">Líneas de facturas de compra con retención (no van, tampoco las de fuera de la UE).</param>
    /// <param name="nifExtranjero">De un NIF normalizado, si es el de un tercero extranjero por su ficha (país que no es España o identificación que no es
    /// española): con 8 cifras no se toma por un DNI sin letra.</param>
    /// <param name="simplificada">Líneas de facturas simplificadas (F2): sin NIF del destinatario no van en el 347 y no son un error.</param>
    public static Declaracion347 Calcular(IReadOnlyList<LineaIva> lineas, int ejercicio, Declarante303 declarante, Func<LineaIva, bool> excluir, Func<string, string?> codigoPostal,
        IReadOnlyList<Arrendamiento347>? arrendamientos = null, Func<string?, string?>? paisFueraUe = null, Func<LineaIva, bool>? conRetencion = null,
        Func<string, bool>? nifExtranjero = null, Func<LineaIva, bool>? simplificada = null)
    {
        var errores = new List<string>();
        var avisos = new List<string>();
        var delAno = lineas.Where(l => l.Trimestre is >= 1 and <= 4).ToList();
        bool EsFueraUe(LineaIva l) => paisFueraUe is not null && Calculo303.EsSoportado(l) && paisFueraUe(l.Nif) is not null;
        // Las importaciones de bienes (con DUA o sin IVA, sin autorrepercutir) no van; lo demás de estos proveedores son servicios.
        var fueraUe = delAno.Where(l => EsFueraUe(l) && !Calculo303.EsImportacion(l) && !(conRetencion?.Invoke(l) ?? false)).ToList();
        var validas = delAno.Where(l => !EsFueraUe(l) && !Calculo303.EsIntracomunitaria(l) && !Calculo303.EsImportacion(l) && !excluir(l)).ToList();
        // Un DNI o un NIE sin la letra de control es español: no es un extranjero, es un NIF que corregir (propietario 2026-12-15 20:16).
        bool SinLetra(LineaIva l) => !EsNifEspanol(l.Nif) && NifSinLetra(l.Nif) is not null && !(nifExtranjero?.Invoke(Nif(l.Nif)) ?? false);
        var nifIncompletos = new List<Declarado347>();
        foreach (var g in validas.Where(SinLetra).GroupBy(l => (Nif: Nif(l.Nif), Clave: Calculo303.EsSoportado(l) ? 'A' : 'B')))
        {
            var t = Enumerable.Range(1, 4).Select(q => g.Where(l => l.Trimestre == q).Sum(Importe)).ToList();
            if (Math.Abs(t.Sum()) <= Umbral) continue;
            nifIncompletos.Add(new Declarado347(g.Key.Nif, g.First().Tercero, "00", g.Key.Clave, t, g.Any(l => l.Isp), Facturas: Factura347.De(g, Importe)));
            errores.Add($"{g.First().Tercero} ({g.Key.Nif}) pasa de 3.005,06 € y su NIF no lleva la letra de control (sería {NifSinLetra(g.Key.Nif)}): " +
                "corrígelo en su ficha de Terceros y en sus facturas, y vuelve a calcular.");
        }
        // Sin NIF o con un NIF de forma española que no es válido (letra o dígito de control que no corresponde) y que su ficha no da por extranjero:
        // no se puede declarar, es un NIF que corregir (certificados, propietario 2026-12-16 18:20). Sin NIF, se agrupa por el nombre.
        bool NoValido(LineaIva l) => !Nucleo.Identificacion.Nif.EsValido(Nif(l.Nif)) && !SinLetra(l)
            && (string.IsNullOrWhiteSpace(l.Nif) ? !(simplificada?.Invoke(l) ?? false) : FormaEspanola(Nif(l.Nif)))
            && !(nifExtranjero?.Invoke(Nif(l.Nif)) ?? false);
        var nifNoValidos = new List<Declarado347>();
        foreach (var g in validas.Where(NoValido).GroupBy(l => (Nif: Nif(l.Nif), Nombre: string.IsNullOrWhiteSpace(l.Nif) ? l.Tercero.Trim().ToUpperInvariant() : "",
                     Clave: Calculo303.EsSoportado(l) ? 'A' : 'B')))
        {
            var t = Enumerable.Range(1, 4).Select(q => g.Where(l => l.Trimestre == q).Sum(Importe)).ToList();
            if (Math.Abs(t.Sum()) <= Umbral) continue;
            nifNoValidos.Add(new Declarado347(g.Key.Nif, g.First().Tercero, "00", g.Key.Clave, t, g.Any(l => l.Isp), Facturas: Factura347.De(g, Importe)));
            errores.Add(g.Key.Nif.Length == 0
                ? $"{g.First().Tercero} pasa de 3.005,06 € y sus facturas no llevan NIF: ponlo en su ficha de Terceros y en sus facturas, y vuelve a calcular."
                : $"{g.First().Tercero} ({g.Key.Nif}) pasa de 3.005,06 € y su NIF no es correcto (la letra o el dígito de control no corresponden): " +
                  "corrígelo en su ficha de Terceros y en sus facturas, y vuelve a calcular.");
        }
        var extranjeros = validas.Where(l => !EsNifEspanol(l.Nif) && !SinLetra(l) && !NoValido(l)).Select(l => l.Tercero).Distinct().ToList();
        if (extranjeros.Count > 0)
            avisos.Add($"No van en el 347 {extranjeros.Count} tercero{(extranjeros.Count == 1 ? "" : "s")} sin NIF español ({string.Join(", ", extranjeros.Take(5))}{(extranjeros.Count > 5 ? "…" : "")}): " +
                "si alguno es español, corrige su NIF en la ficha del tercero.");
        var declarados = new List<Declarado347>();
        foreach (var g in validas.Where(l => EsNifEspanol(l.Nif) && !NoValido(l)).GroupBy(l => (Nif: Nif(l.Nif), Clave: Calculo303.EsSoportado(l) ? 'A' : 'B')))
        {
            var t = Enumerable.Range(1, 4).Select(q => g.Where(l => l.Trimestre == q).Sum(Importe)).ToList();
            if (Math.Abs(t.Sum()) <= Umbral) continue;
            var cp = codigoPostal(g.Key.Nif);
            var provincia = cp is { Length: >= 2 } && cp[..2].All(char.IsAsciiDigit) && int.Parse(cp[..2], CultureInfo.InvariantCulture) is >= 1 and <= 52 ? cp[..2] : null;
            if (provincia is null) errores.Add($"{g.First().Tercero} ({g.Key.Nif}) no tiene código postal en su ficha: el 347 pide su provincia. Escríbelo en Terceros.");
            var locales = g.Key.Clave == 'B' ? (arrendamientos ?? []).Where(a => Nif(a.Nif) == g.Key.Nif).ToList() : [];
            var facturas = Factura347.De(g, Importe);
            if (locales.Count == 0)
            {
                declarados.Add(new Declarado347(g.Key.Nif, g.First().Tercero, provincia ?? "00", g.Key.Clave, t, g.Any(l => l.Isp), Facturas: facturas));
                continue;
            }
            // El arrendamiento de locales de negocio va en un registro aparte, con su marca (diseño del 347, posición 100).
            // La parte del local nunca pasa de lo declarado del tercero en el trimestre: los dos registros suman su total (modelo-347, propietario 2026-12-16 17:07).
            var facturadoLocal = Enumerable.Range(0, 4).Select(q => locales.Sum(a => a.Trimestres[q])).ToList();
            var deLocal = Enumerable.Range(0, 4).Select(q => Math.Min(facturadoLocal[q], Math.Max(t[q], 0m))).ToList();
            if (facturadoLocal.Sum() != deLocal.Sum())
                avisos.Add($"{g.First().Tercero} ({g.Key.Nif}): lo facturado por el local ({facturadoLocal.Sum():N2} €) pasa de sus ventas en el libro de IVA ({t.Sum():N2} €); " +
                    "el registro del local se queda en lo del libro. Revisa sus facturas del local.");
            if (deLocal.All(x => x == 0m))
            {
                declarados.Add(new Declarado347(g.Key.Nif, g.First().Tercero, provincia ?? "00", g.Key.Clave, t, g.Any(l => l.Isp), Facturas: facturas));
                continue;
            }
            var resto = Enumerable.Range(0, 4).Select(q => t[q] - deLocal[q]).ToList();
            declarados.Add(new Declarado347(g.Key.Nif, g.First().Tercero, provincia ?? "00", 'B', deLocal, false, ArrendamientoLocal: true, Facturas: facturas));
            if (resto.Any(x => x != 0m)) declarados.Add(new Declarado347(g.Key.Nif, g.First().Tercero, provincia ?? "00", 'B', resto, g.Any(l => l.Isp), Facturas: facturas));
        }
        // Servicios de fuera de la UE: por la base (el IVA lo autorrepercute la sociedad) y con la marca de inversión del sujeto pasivo.
        foreach (var g in fueraUe.GroupBy(l => RegistroInformativo.NormalizarNif(l.Nif)))
        {
            var t = Enumerable.Range(1, 4).Select(q => g.Where(l => l.Trimestre == q).Sum(l => l.Base)).ToList();
            if (Math.Abs(t.Sum()) <= Umbral) continue;
            var pais = paisFueraUe!(g.First().Nif) ?? "";
            if (pais.Length != 2)
                errores.Add($"{g.First().Tercero} ({g.Key}) es un proveedor de fuera de la UE y el 347 pide el código de su país, que no se sabe por su ficha ni por su NIF: " +
                    "elige el país de su domicilio en Terceros.");
            declarados.Add(new Declarado347(g.Key, g.First().Tercero, ProvinciaExtranjero, 'A', t, true, Pais: pais.Length == 2 ? pais : "  ", Facturas: Factura347.De(g, l => l.Base)));
        }
        var inmuebles = (arrendamientos ?? []).Where(a => declarados.Any(d => d.ArrendamientoLocal && d.Nif == Nif(a.Nif))).ToList();
        foreach (var a in inmuebles.Where(a => a.Inmueble.Falta().Count > 0).DistinctBy(a => a.Inmueble.Activo))
            errores.Add($"Al local {a.Inmueble.Activo}, alquilado a {a.Nombre}, le falta {string.Join(", ", a.Inmueble.Falta())} para el registro de inmuebles del 347: complétalo en " +
                "Activos › Inmuebles para los modelos (180 y 347).");
        if (string.IsNullOrWhiteSpace(declarante.Nif)) errores.Add("La sociedad no tiene NIF: escríbelo en Configuración › Parámetros y tablas › Empresas.");
        return new Declaracion347(ejercicio, declarante, [.. declarados.OrderBy(d => d.Clave).ThenBy(d => d.Nif, StringComparer.Ordinal).ThenBy(d => d.ArrendamientoLocal)], errores, avisos,
            inmuebles, nifIncompletos, nifNoValidos);
    }

    /// <summary>
    /// Código ISO alfa-2 del país de un no residente para el 347: el de su ficha (Terceros.Pais guarda el código numérico ISO 3166, como
    /// 840, o el alfabético de 2 o 3 letras) o, sin él, el prefijo de su NIF; "" si no se sabe.
    /// </summary>
    public static string PaisIso(string? pais, string? nif)
    {
        var p = (pais ?? "").Trim().ToUpperInvariant();
        if (p.Length == 2 && p.All(char.IsAsciiLetterUpper) && p != "ES") return p;
        if (p.Length > 0 && (p.All(char.IsAsciiDigit) ? _paisesNumericos.TryGetValue(p.PadLeft(3, '0'), out var n) : _paisesAlfa3.TryGetValue(p, out n))) return n;
        var x = RegistroInformativo.NormalizarNif(nif);
        return x.Length > 2 && char.IsAsciiLetter(x[0]) && char.IsAsciiLetter(x[1]) && x[..2] != "ES" ? x[..2] : "";
    }

    // Países de fuera de la UE más habituales: código numérico y alfa-3 → alfa-2 (Orden EHA/3496/2011, anexo II).
    private static readonly (string Num, string A3, string A2)[] _paises =
    [
        ("826", "GBR", "GB"), ("756", "CHE", "CH"), ("578", "NOR", "NO"), ("352", "ISL", "IS"), ("438", "LIE", "LI"), ("020", "AND", "AD"), ("492", "MCO", "MC"),
        ("674", "SMR", "SM"), ("840", "USA", "US"), ("124", "CAN", "CA"), ("484", "MEX", "MX"), ("032", "ARG", "AR"), ("076", "BRA", "BR"), ("152", "CHL", "CL"),
        ("170", "COL", "CO"), ("604", "PER", "PE"), ("858", "URY", "UY"), ("156", "CHN", "CN"), ("344", "HKG", "HK"), ("392", "JPN", "JP"), ("410", "KOR", "KR"),
        ("356", "IND", "IN"), ("702", "SGP", "SG"), ("036", "AUS", "AU"), ("554", "NZL", "NZ"), ("376", "ISR", "IL"), ("792", "TUR", "TR"), ("784", "ARE", "AE"),
        ("504", "MAR", "MA"), ("804", "UKR", "UA"), ("643", "RUS", "RU"), ("710", "ZAF", "ZA"), ("158", "TWN", "TW"), ("682", "SAU", "SA"), ("634", "QAT", "QA"),
    ];
    private static readonly Dictionary<string, string> _paisesNumericos = _paises.ToDictionary(x => x.Num, x => x.A2, StringComparer.Ordinal);
    private static readonly Dictionary<string, string> _paisesAlfa3 = _paises.ToDictionary(x => x.A3, x => x.A2, StringComparer.Ordinal);

    /// <summary>Importe de una línea para el 347: IVA incluido; con inversión del sujeto pasivo, solo la base.</summary>
    public static decimal Importe(LineaIva l) => l.Isp ? l.Base : l.Base + l.Cuota;

    public static string Nif(string? nif)
    {
        var n = RegistroInformativo.NormalizarNif(nif);
        return n.StartsWith("ES", StringComparison.Ordinal) && n.Length == 11 ? n[2..] : n;
    }

    /// <summary>De un DNI de 8 cifras o un NIE de X, Y o Z y 7 cifras (sin la letra de control), el NIF con la letra; null si no es eso.</summary>
    /// <summary>
    /// Si un NIF normalizado tiene la forma de uno español (DNI, NIE o de entidad: 9 caracteres con el control al final), sea o no correcto su control:
    /// uno así que no valida es un NIF español mal escrito, no uno extranjero.
    /// </summary>
    public static bool FormaEspanola(string? nif) => nif is { Length: 9 } n
        && (Regex.IsMatch(n, "^[0-9XYZKLM][0-9]{7}[A-Z]$") || Regex.IsMatch(n, "^[ABCDEFGHJNPQRSUVW][0-9]{7}[0-9A-J]$"));

    public static string? NifSinLetra(string? nif) => Nucleo.Identificacion.Nif.CompletarLetra(Nif(nif));

    /// <summary>NIF español: 9 caracteres (con o sin el prefijo ES), con letra o cifra de control.</summary>
    public static bool EsNifEspanol(string? nif)
    {
        var n = Nif(nif);
        return n.Length == 9 && (char.IsAsciiDigit(n[0]) || "ABCDEFGHJKLMNPQRSUVWXYZ".Contains(n[0])) && n.Skip(1).Take(7).All(char.IsAsciiDigit);
    }

    public static (string Tipo1, IReadOnlyList<string> Tipo2) Registros(Declaracion347 d, ContactoInformativa contacto, string numero, string? anterior = null, bool sustitutiva = false)
    {
        var t1 = Tipo1Informativa.Base(Modelo, d.Ejercicio, d.Declarante, contacto, numero, anterior, sustitutiva)
            .Num(136, 144, d.Declarados.Count).ImporteConSigno(145, 160, d.Total)
            .Num(161, 169, (d.Inmuebles ?? []).Count).ImporteConSigno(170, 185, (d.Inmuebles ?? []).Sum(a => a.Total));
        var t2 = d.Declarados.Select(x =>
        {
            var r = new RegistroInformativo()
                .Texto(1, "2").Texto(2, Modelo).Num(5, 8, d.Ejercicio).Nif(9, d.Declarante.Nif).An(36, 75, x.Nombre)
                .Texto(76, "D").Texto(77, x.Provincia).An(79, 80, x.Pais ?? "").Texto(82, x.Clave.ToString()).ImporteConSigno(83, 98, x.Total).Texto(100, x.ArrendamientoLocal ? "X" : " ")
                .Importe(101, 115, 0m).ImporteConSigno(116, 131, 0m).Num(132, 135, 0);
            // NIF del declarado: solo los asignados en España; el no residente va sin él, con provincia 99 y su país (diseño del 347).
            if (x.Pais is null) r.Nif(18, x.Nif);
            for (var q = 0; q < 4; q++) r.ImporteConSigno(136 + 32 * q, 151 + 32 * q, x.Trimestres[q]).ImporteConSigno(152 + 32 * q, 167 + 32 * q, 0m);
            r.An(264, 280, "").Texto(282, x.InversionSujetoPasivo ? "X" : " ").ImporteConSigno(284, 299, 0m).Num(300, 305, 0);
            return r.ToString();
        }).ToList();
        // Registros de inmueble (tipo de hoja «I»): un local alquilado por arrendatario, con lo facturado en el año.
        t2.AddRange((d.Inmuebles ?? []).Select(a =>
        {
            var r = new RegistroInformativo()
                .Texto(1, "2").Texto(2, Modelo).Num(5, 8, d.Ejercicio).Nif(9, d.Declarante.Nif).Nif(18, a.Nif).An(36, 75, a.Nombre).Texto(76, "I")
                .ImporteConSigno(99, 114, a.Total).Num(115, 115, a.Situacion347).An(116, 140, a.Inmueble.ReferenciaCatastral);
            a.Inmueble.Direccion.Escribir(r, 141);
            return r.ToString();
        }));
        return (t1.ToString(), t2);
    }
}
