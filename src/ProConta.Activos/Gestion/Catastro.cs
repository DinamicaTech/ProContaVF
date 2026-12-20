using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ProConta.Contabilidad.Modelos;
using ProConta.Nucleo.Resultados;

namespace ProConta.Activos.Gestion;

/// <summary>Lo que dice el Catastro de un inmueble: su dirección como la guarda el programa y la superficie construida.</summary>
/// <param name="Referencia">Referencia catastral de 20 caracteres.</param>
/// <param name="Descripcion">La dirección tal como la escribe el Catastro («CL ARTUR COSTA 53 Es:1 Pl:02 Pt:01 08850 GAVA (BARCELONA)»).</param>
public sealed record InmuebleCatastro(string Referencia, DomicilioInmueble Direccion, decimal? SuperficieConstruida, string? Uso, string Descripcion);

/// <summary>Consulta de los datos no protegidos de un inmueble por su referencia catastral.</summary>
public interface IConsultaCatastro
{
    Task<Resultado<InmuebleCatastro>> ConsultarAsync(string referencia, CancellationToken cancelacion = default);
}

/// <summary>
/// Servicio libre de la Sede Electrónica del Catastro (activos/ficha-de-activo 2026-12-10 19:42): «Consulta_DNPRC» del callejero, en JSON, sin registro
/// ni clave (documento «Webservices_Libres.pdf» del Catastro). Solo se envía la referencia catastral.
/// </summary>
public sealed class ConsultaCatastro(HttpClient http) : IConsultaCatastro
{
    public const string Direccion = "https://ovc.catastro.meh.es/OVCServWeb/OVCWcfCallejero/COVCCallejero.svc/json/Consulta_DNPRC?RefCat=";

    public async Task<Resultado<InmuebleCatastro>> ConsultarAsync(string referencia, CancellationToken cancelacion = default)
    {
        var rc = Limpiar(referencia);
        if (rc.Length is not (14 or 20) || !rc.All(char.IsAsciiLetterOrDigit))
            return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.ReferenciaMal", $"La referencia catastral «{referencia?.Trim()}» no tiene la forma de una referencia.", null,
                "Una referencia catastral tiene 20 letras y cifras (14 si es de la parcela entera).", "Cópiala del recibo del IBI o de la Sede del Catastro y vuelve a pedirlo."));
        try
        {
            using var corto = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
            corto.CancelAfter(TimeSpan.FromSeconds(15));
            using var resp = await http.GetAsync(Direccion + Uri.EscapeDataString(rc), corto.Token);
            var bytes = await resp.Content.ReadAsByteArrayAsync(corto.Token);
            if (!resp.IsSuccessStatusCode)
                return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.Http", $"El Catastro no responde bien ahora (HTTP {(int)resp.StatusCode}).", null, null,
                    "Vuelve a intentarlo en unos minutos; mientras, la dirección se puede escribir a mano."));
            return Interpretar(Encoding.UTF8.GetString(bytes), rc);
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.TiempoAgotado", "El Catastro no ha contestado a tiempo.", null, "La Sede del Catastro va lenta o no está disponible.",
                "Vuelve a intentarlo en unos minutos; mientras, la dirección se puede escribir a mano."));
        }
        catch (HttpRequestException ex)
        {
            return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.SinConexion", "No he podido conectar con el Catastro.", null,
                "No hay conexión a Internet o la Sede del Catastro no está disponible.", "Comprueba la conexión y vuelve a intentarlo; mientras, la dirección se puede escribir a mano.", ex.Message)); // texto técnico: va al DetalleTecnico del error
        }
    }

    private static string Limpiar(string? referencia) => string.Concat((referencia ?? "").Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();

    /// <summary>La respuesta del Catastro: un inmueble, varios (la referencia es de una parcela) o un error del propio Catastro.</summary>
    internal static Resultado<InmuebleCatastro> Interpretar(string json, string referencia)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement.GetProperty("consulta_dnprcResult");
            if (r.TryGetProperty("lerr", out var lerr) && Lista(lerr, "err").FirstOrDefault() is { ValueKind: JsonValueKind.Object } err)
            {
                var cod = Texto(err, "cod");
                var des = Texto(err, "des");
                return cod is "5" or "9"
                    ? Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.NoEncontrada", $"El Catastro no tiene ningún inmueble con la referencia {referencia}.", null, des,
                        "Revisa la referencia en el recibo del IBI."))
                    : Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.Error", $"El Catastro no acepta la referencia {referencia}: {Capital(des)}.", null, null,
                        "Revisa la referencia en el recibo del IBI: los dos últimos caracteres son de control y tienen que cuadrar con el resto.", $"Error {cod} del Catastro"));
            }
            if (r.TryGetProperty("lrcdnp", out var varios))
            {
                var lista = Lista(varios, "rcdnp").Select(x => $"{Referencia(x)} · {Descripcion(x)}").ToList();
                return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.Varios",
                    $"La referencia {referencia} es de una parcela con {lista.Count} inmuebles: hace falta la del inmueble, de 20 caracteres.", null, null,
                    "Copia la de este inmueble en «Referencia catastral» y vuelve a pedirlo: " + string.Join("; ", lista.Take(40)) + (lista.Count > 40 ? "…" : "")));
            }
            if (!r.TryGetProperty("bico", out var bico) || !bico.TryGetProperty("bi", out var bi))
                return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.SinDatos", $"El Catastro no ha devuelto datos de la referencia {referencia}.", null, null,
                    "Vuelve a intentarlo más tarde; mientras, la dirección se puede escribir a mano."));
            return Resultado<InmuebleCatastro>.Correcto(Leer(bi));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return Resultado<InmuebleCatastro>.Fallo(new Error("Catastro.Respuesta", "No entiendo la respuesta del Catastro.", null, "Puede que el Catastro haya cambiado su servicio.",
                "Escribe la dirección a mano y avisa para revisarlo.", ex.Message)); // texto técnico: va al DetalleTecnico del error
        }
    }

    private static InmuebleCatastro Leer(JsonElement bi)
    {
        var dt = Hijo(bi, "dt");
        var loine = Hijo(dt, "loine");
        var prov = Cifras(Texto(loine, "cp"), 2);
        var mun = Cifras(Texto(loine, "cm"), 3);
        var codigoMunicipio = prov is null || mun is null ? null : prov + mun;
        var municipio = TablasDomicilios.MunicipioDe(codigoMunicipio) is { } m ? MunicipioInmueble.Nombre(m) : Texto(dt, "nm");
        var lourb = Hijo(Hijo(Hijo(dt, "locs"), "lous"), "lourb");
        var dir = Hijo(lourb, "dir");
        var loint = Hijo(lourb, "loint");
        var numero = Texto(dir, "pnp");
        var km = Texto(dir, "km");
        string? tipoNumeracion = null;
        if (!string.IsNullOrEmpty(km) && km != "0") { tipoNumeracion = "KM."; numero = km; }
        else if (!string.IsNullOrEmpty(numero) && numero != "0") tipoNumeracion = "NUM";
        else if (!string.IsNullOrEmpty(Texto(dir, "nv"))) { tipoNumeracion = "S/N"; numero = null; }
        else numero = null;
        // «Es:T Pl:OD Pt:OS» es cómo marca el Catastro el edificio entero, no una escalera, planta o puerta.
        static string? Interior(string? v) => v is null or "" or "T" or "OD" or "OS" ? null : v;
        var paraje = Texto(Hijo(Hijo(dt, "locs"), "lorus"), "npa");
        var direccion = new DomicilioInmueble(
            TipoVia: TipoVia(Texto(dir, "tv")), NombreVia: Texto(dir, "nv"), TipoNumeracion: tipoNumeracion, NumeroCasa: numero,
            Bloque: Interior(Texto(loint, "bq")), Escalera: Interior(Texto(loint, "es")), Planta: Interior(Texto(loint, "pt")), Puerta: Interior(Texto(loint, "pu")),
            Complemento: string.IsNullOrEmpty(paraje) ? null : paraje,
            Municipio: municipio, CodigoMunicipio: codigoMunicipio, CodigoProvincia: prov, CodigoPostal: Cifras(Texto(lourb, "dp"), 5)).Normalizada();
        var debi = Hijo(bi, "debi");
        decimal? superficie = decimal.TryParse(Texto(debi, "sfc"), NumberStyles.Number, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : null;
        return new InmuebleCatastro(Referencia(bi), direccion, superficie, Texto(debi, "luso"), Texto(bi, "ldt") ?? "");
    }

    /// <summary>
    /// Tipo de vía del Catastro (anexo II de su documento: CL, AV, PZ…) al código del INE de la lista de la AEAT, por el nombre; si no tiene equivalente,
    /// el código del Catastro tal cual, para elegirlo en el desplegable.
    /// </summary>
    internal static string? TipoVia(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return null;
        var c = codigo.Trim().ToUpperInvariant();
        if (TiposViaCatastro.TryGetValue(c, out var nombre)
            && CodigosDireccion.Codigo(CodigosDireccion.TiposVia, nombre) is { } ine && CodigosDireccion.TiposVia.Any(t => t.Codigo == ine))
            return ine;
        return c;
    }

    /// <summary>Anexo II «Tipos de vía» del documento de servicios libres del Catastro, con el primer nombre de cada código.</summary>
    private static readonly Dictionary<string, string> TiposViaCatastro = new(StringComparer.Ordinal)
    {
        ["AC"] = "ACCESO", ["AG"] = "AGREGADO", ["AL"] = "ALDEA", ["AN"] = "ANDADOR", ["AR"] = "AREA", ["AU"] = "AUTOPISTA", ["AV"] = "AVENIDA", ["AY"] = "ARROYO",
        ["BJ"] = "BAJADA", ["BL"] = "BLOQUE", ["BO"] = "BARRIO", ["BQ"] = "BARRANQUIL", ["BR"] = "BARRANCO", ["CA"] = "CAÑADA", ["CG"] = "COLEGIO", ["CH"] = "CHALET",
        ["CI"] = "CINTURON", ["CJ"] = "CALLEJON", ["CL"] = "CALLE", ["CM"] = "CAMINO", ["CN"] = "COLONIA", ["CO"] = "CONCEJO", ["CP"] = "CAMPO", ["CR"] = "CARRETERA",
        ["CS"] = "CASERIO", ["CT"] = "CUESTA", ["CU"] = "CONJUNTO", ["CY"] = "CALEYA", ["CZ"] = "CALLIZO", ["DE"] = "DETRAS", ["DP"] = "DIPUTACION", ["DS"] = "DISEMINADOS",
        ["ED"] = "EDIFICIOS", ["EM"] = "EXTRAMUROS", ["EN"] = "ENTRADA", ["EP"] = "ESPALDA", ["ER"] = "EXTRARRADIO", ["ES"] = "ESCALINATA", ["EX"] = "EXPLANADA",
        ["FC"] = "FERROCARRIL", ["FN"] = "FINCA", ["GL"] = "GLORIETA", ["GR"] = "GRUPO", ["GV"] = "GRAN VIA", ["HT"] = "HUERTA", ["JR"] = "JARDINES", ["LA"] = "LAGO",
        ["LD"] = "LADERA", ["LG"] = "LUGAR", ["MA"] = "MALECON", ["MC"] = "MERCADO", ["ML"] = "MUELLE", ["MN"] = "MUNICIPIO", ["MS"] = "MASIAS", ["MT"] = "MONTE",
        ["MZ"] = "MANZANA", ["PB"] = "POBLADO", ["PC"] = "PLACETA", ["PD"] = "PARTIDA", ["PI"] = "PARTICULAR", ["PJ"] = "PASAJE", ["PL"] = "POLIGONO", ["PM"] = "PARAMO",
        ["PQ"] = "PARQUE", ["PR"] = "PROLONGACION", ["PS"] = "PASEO", ["PT"] = "PUENTE", ["PU"] = "PASADIZO", ["PZ"] = "PLAZA", ["QT"] = "QUINTA", ["RA"] = "RACONADA",
        ["RB"] = "RAMBLA", ["RC"] = "RINCON", ["RD"] = "RONDA", ["RM"] = "RAMAL", ["RP"] = "RAMPA", ["RR"] = "RIERA", ["RU"] = "RUA", ["SA"] = "SALIDA", ["SC"] = "SECTOR",
        ["SD"] = "SENDA", ["SL"] = "SOLAR", ["SN"] = "SALON", ["SU"] = "SUBIDA", ["TN"] = "TERRENOS", ["TO"] = "TORRENTE", ["TR"] = "TRAVESIA", ["UR"] = "URBANIZACION",
        ["VA"] = "VALLE", ["VD"] = "VIADUCTO", ["VI"] = "VIA", ["VL"] = "VIAL", ["VR"] = "VEREDA",
    };

    private static string Referencia(JsonElement x)
    {
        var rc = Hijo(Hijo(x, "idbi"), "rc");
        if (rc.ValueKind != JsonValueKind.Object) rc = Hijo(x, "rc");
        return string.Concat(new[] { "pc1", "pc2", "car", "cc1", "cc2" }.Select(k => Texto(rc, k) ?? ""));
    }

    /// <summary>La dirección de un inmueble de la lista de una parcela, como la escribe el Catastro.</summary>
    private static string Descripcion(JsonElement x)
    {
        var lourb = Hijo(Hijo(Hijo(Hijo(x, "dt"), "locs"), "lous"), "lourb");
        var dir = Hijo(lourb, "dir");
        var loint = Hijo(lourb, "loint");
        var partes = new[] { Texto(dir, "tv"), Texto(dir, "nv"), Texto(dir, "pnp"), Pre("Es:", Texto(loint, "es")), Pre("Pl:", Texto(loint, "pt")), Pre("Pt:", Texto(loint, "pu")) };
        return string.Join(" ", partes.Where(p => !string.IsNullOrEmpty(p)));
        static string? Pre(string p, string? v) => string.IsNullOrEmpty(v) ? null : p + v;
    }

    private static JsonElement Hijo(JsonElement e, string nombre) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var h) ? h : default;

    private static string? Texto(JsonElement e, string nombre)
    {
        var h = Hijo(e, nombre);
        var t = h.ValueKind switch { JsonValueKind.String => h.GetString(), JsonValueKind.Number => h.GetRawText(), _ => null };
        return string.IsNullOrWhiteSpace(t) ? null : t.Trim();
    }

    /// <summary>Un elemento que el JSON del Catastro da como lista o, si solo hay uno, como objeto (con o sin un nombre intermedio).</summary>
    private static IEnumerable<JsonElement> Lista(JsonElement e, string nombre)
    {
        var x = e.ValueKind == JsonValueKind.Object && e.TryGetProperty(nombre, out var h) ? h : e;
        if (x.ValueKind == JsonValueKind.Array) return x.EnumerateArray().ToList();
        return x.ValueKind == JsonValueKind.Object ? [x] : [];
    }

    private static string? Cifras(string? t, int ancho) =>
        t is null || !t.All(char.IsAsciiDigit) || t.Length > ancho ? null : t.PadLeft(ancho, '0');

    private static string Capital(string? t) => string.IsNullOrEmpty(t) ? "sin explicación" : char.ToLower(t[0], CultureInfo.GetCultureInfo("es-ES")) + t[1..].ToLower(CultureInfo.GetCultureInfo("es-ES"));
}

/// <summary>Un dato que el Catastro dice distinto de lo que hay: qué hay, qué dice el Catastro y si se propone cambiarlo (solo los que están vacíos).</summary>
public sealed record CambioCatastro(string Campo, string Rotulo, string Actual, string Catastro, bool Marcado);

/// <summary>Comparación entre la dirección guardada y la del Catastro, y su aplicación a lo que el operador acepta.</summary>
public static class ComparacionCatastro
{
    public const string Municipio = "Municipio";
    public const string Superficie = "SuperficieConstruida";

    private static readonly (string Campo, string Rotulo, Func<DomicilioInmueble, string?> Leer)[] Campos =
    [
        ("TipoVia", "Tipo de vía", d => d.TipoVia), ("NombreVia", "Nombre de la vía", d => d.NombreVia), ("TipoNumeracion", "Numeración", d => d.TipoNumeracion),
        ("NumeroCasa", "Número", d => d.NumeroCasa), ("Bloque", "Bloque", d => d.Bloque), ("Escalera", "Escalera", d => d.Escalera), ("Planta", "Planta", d => d.Planta),
        ("Puerta", "Puerta", d => d.Puerta), ("Complemento", "Complemento", d => d.Complemento), ("CodigoPostal", "Código postal", d => d.CodigoPostal),
        ("CodigoProvincia", "Provincia", d => d.CodigoProvincia),
    ];

    /// <summary>
    /// Los datos en los que el Catastro dice algo distinto de lo que hay. Se marcan los que están vacíos; los que ya tienen algo se enseñan sin marcar.
    /// El municipio va junto (código y nombre); la superficie construida solo si se pasa <paramref name="superficieActual"/> (la ficha del activo).
    /// </summary>
    public static IReadOnlyList<CambioCatastro> Comparar(DomicilioInmueble actual, InmuebleCatastro catastro, string? superficieActual = null, bool conSuperficie = false)
    {
        var nuevo = catastro.Direccion;
        var cambios = new List<CambioCatastro>();
        foreach (var (campo, rotulo, leer) in Campos)
        {
            var a = leer(actual)?.Trim() ?? "";
            var c = leer(nuevo)?.Trim() ?? "";
            if (c.Length == 0 || string.Equals(a, c, StringComparison.OrdinalIgnoreCase)) continue;
            cambios.Add(new CambioCatastro(campo, rotulo, Mostrar(campo, a), Mostrar(campo, c), a.Length == 0));
        }
        var muActual = actual.CodigoMunicipio?.Trim() ?? "";
        if (!string.IsNullOrEmpty(nuevo.CodigoMunicipio) && muActual != nuevo.CodigoMunicipio)
            cambios.Add(new CambioCatastro(Municipio, "Municipio", string.Join(" · ", new[] { muActual, actual.Municipio?.Trim() }.Where(x => !string.IsNullOrEmpty(x))),
                $"{nuevo.CodigoMunicipio} · {nuevo.Municipio}", muActual.Length == 0));
        if (conSuperficie && catastro.SuperficieConstruida is { } s)
        {
            var texto = s.ToString("N2", CultureInfo.GetCultureInfo("es-ES"));
            var a = superficieActual?.Trim() ?? "";
            var igual = decimal.TryParse(a, NumberStyles.Number, CultureInfo.GetCultureInfo("es-ES"), out var v) && v == s;
            if (!igual) cambios.Add(new CambioCatastro(Superficie, "Superficie construida (m²)", a, texto, a.Length == 0));
        }
        return cambios;
    }

    /// <summary>La dirección con los datos del Catastro que se han aceptado; lo demás, como estaba.</summary>
    public static DomicilioInmueble Aplicar(DomicilioInmueble actual, InmuebleCatastro catastro, IEnumerable<string> aceptados)
    {
        var n = catastro.Direccion;
        var d = actual;
        foreach (var campo in aceptados)
            d = campo switch
            {
                "TipoVia" => d with { TipoVia = n.TipoVia }, "NombreVia" => d with { NombreVia = n.NombreVia }, "TipoNumeracion" => d with { TipoNumeracion = n.TipoNumeracion },
                "NumeroCasa" => d with { NumeroCasa = n.NumeroCasa }, "Bloque" => d with { Bloque = n.Bloque }, "Escalera" => d with { Escalera = n.Escalera },
                "Planta" => d with { Planta = n.Planta }, "Puerta" => d with { Puerta = n.Puerta }, "Complemento" => d with { Complemento = n.Complemento },
                "CodigoPostal" => d with { CodigoPostal = n.CodigoPostal }, "CodigoProvincia" => d with { CodigoProvincia = n.CodigoProvincia },
                Municipio => d with { CodigoMunicipio = n.CodigoMunicipio, Municipio = n.Municipio, CodigoProvincia = n.CodigoProvincia ?? d.CodigoProvincia },
                _ => d,
            };
        return d;
    }

    /// <summary>Cómo se enseña un dato: los códigos de tipo de vía, numeración y provincia con su nombre.</summary>
    private static string Mostrar(string campo, string valor) => valor.Length == 0 ? "" : campo switch
    {
        "TipoVia" => CodigosDireccion.Texto(CodigosDireccion.TiposVia, valor),
        "TipoNumeracion" => CodigosDireccion.Texto(CodigosDireccion.TiposNumeracion, valor),
        "CodigoProvincia" => TablasDomicilios.Provincia(valor) is { } p ? $"{valor} · {p}" : valor,
        _ => valor,
    };
}
