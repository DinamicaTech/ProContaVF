using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProConta.Datos.Persistencia;

namespace ProConta.Datos.Esquema.Migraciones;

/// <summary>
/// Catálogo inicial de plantillas de asiento (contabilidad/plantillas-asiento 2026-11-12 11:15, «Catálogo inicial»): las seis plantillas
/// de usuario que sustituyen a las opciones de frmModificarAsiento y la plantilla de sistema «Nómina», sin líneas. Está en el fichero
/// incrustado Semillas/PlantillasAsiento.json, el mismo que leen las pruebas de contabilidad para comprobar cada plantilla sin BD.
/// </summary>
public static class SemillaPlantillasAsiento
{
    private static readonly Lazy<string> _texto = new(() =>
    {
        using var flujo = typeof(SemillaPlantillasAsiento).Assembly.GetManifestResourceStream("ProConta.Datos.Esquema.Semillas.PlantillasAsiento.json")
            ?? throw new InvalidOperationException("Falta la semilla incrustada Semillas/PlantillasAsiento.json en ProConta.Datos.Esquema.");
        using var lector = new StreamReader(flujo, Encoding.UTF8);
        return lector.ReadToEnd().Replace("\r\n", "\n");
    });

    /// <summary>El JSON del catálogo inicial.</summary>
    public static string Json => _texto.Value;

    /// <summary>SHA-256 de la semilla: entra en la firma del paso.</summary>
    public static string Huella => "semilla " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Json)))[..16];

    /// <summary>Nombres de las plantillas del catálogo, en orden.</summary>
    public static IReadOnlyList<string> Nombres
    {
        get
        {
            using var doc = JsonDocument.Parse(Json);
            return doc.RootElement.EnumerateArray().Select(e => e.GetProperty("nombre").GetString()!).ToList();
        }
    }

    /// <summary>El paso está hecho si existen todas las plantillas comunes (sin sociedad) del catálogo, por nombre.</summary>
    public static async Task<bool> CompletaAsync(ISesionDatos s, EsquemaFisico e)
    {
        if (e.Tabla("PlantillasAsiento") is null) return false;
        foreach (var nombre in Nombres)
            if (await IdAsync(s, nombre) is null) return false;
        return true;
    }

    /// <summary>Da de alta las plantillas del catálogo que falten (las que ya estén, aunque se hayan cambiado, no se tocan).</summary>
    public static async Task CargarAsync(ISesionDatos s)
    {
        using var doc = JsonDocument.Parse(Json);
        foreach (var p in doc.RootElement.EnumerateArray())
        {
            var nombre = p.GetProperty("nombre").GetString()!;
            if (await IdAsync(s, nombre) is not null) continue;
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsiento (Nombre, Descripcion, Tipo, IdSociedad, Origen, ClaveProceso, ReglaFecha, AgruparPorCuenta, Activa, MotivoPropuesto, Ejemplo, Orden) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                nombre, Texto(p, "descripcion"), Texto(p, "tipo") ?? "USUARIO", DBNull.Value, Texto(p, "origen") ?? "NINGUNO", Texto(p, "claveProceso"),
                Texto(p, "reglaFecha") ?? "TRIMESTRE_ACTIVO", Logico(p, "agruparPorCuenta", false), Logico(p, "activa", true), Texto(p, "motivoPropuesto"),
                p.TryGetProperty("ejemplo", out var ej) ? ej.GetRawText() : null, (short)(p.TryGetProperty("orden", out var o) ? o.GetInt32() : 0));
            var id = Convert.ToInt32(await s.UltimoIdAsync(), CultureInfo.InvariantCulture);
            var orden = 0;
            foreach (var d in p.GetProperty("datos").EnumerateArray())
                await s.EjecutarAsync(
                    "INSERT INTO PlantillasAsientoDatos (IdPlantillaAsiento, Orden, Nombre, Etiqueta, Tipo, ValorPropuesto, FiltroCuenta, Ayuda, Obligatorio) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    id, (short)++orden, Texto(d, "nombre"), Texto(d, "etiqueta") ?? Texto(d, "nombre"), Texto(d, "tipo") ?? "IMPORTE", Texto(d, "valorPropuesto"),
                    Texto(d, "filtroCuenta"), Texto(d, "ayuda"), Logico(d, "obligatorio", true));
            foreach (var l in p.GetProperty("lineas").EnumerateArray())
                await s.EjecutarAsync(
                    "INSERT INTO PlantillasAsientoLineas (IdPlantillaAsiento, NumeroAsiento, Orden, PorCadaApunte, FormulaCuenta, Lado, FormulaImporte, FormulaConcepto, FormulaCentro, Condicion) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    id, (short)l.GetProperty("asiento").GetInt32(), (short)l.GetProperty("orden").GetInt32(), Logico(l, "porCadaApunte", false), Texto(l, "cuenta"),
                    Texto(l, "lado"), Texto(l, "importe"), Texto(l, "concepto"), Texto(l, "centro"), Texto(l, "condicion"));
        }
    }

    // ---------- catálogo en vigor (versión 44 del esquema) ----------

    private static readonly Lazy<string> _catalogo = new(() =>
    {
        using var flujo = typeof(SemillaPlantillasAsiento).Assembly.GetManifestResourceStream("ProConta.Datos.Esquema.Semillas.PlantillasAsientoCatalogo.json")
            ?? throw new InvalidOperationException("Falta la semilla incrustada Semillas/PlantillasAsientoCatalogo.json en ProConta.Datos.Esquema.");
        using var lector = new StreamReader(flujo, Encoding.UTF8);
        return lector.ReadToEnd().Replace("\r\n", "\n");
    });

    /// <summary>
    /// El catálogo en vigor (contabilidad/plantillas-asiento 2026-11-12 20:11): las seis correcciones con su clase y su origen (Asiento, Apunte o
    /// Subcuenta), la guía «Pasar un cliente de cobro dudoso a incobrable» y la plantilla de sistema «Nómina». Lo deja así la migración de la
    /// versión 44 y lo leen las pruebas. La semilla de la versión 43 (<see cref="Json"/>) no cambia.
    /// </summary>
    public static string JsonCatalogo => _catalogo.Value;

    public static string HuellaCatalogo => "semilla " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonCatalogo)))[..16];

    /// <summary>Hecho si existe la columna Clase y cada plantilla del catálogo está con su clase, su origen y su descripción.</summary>
    public static async Task<bool> CatalogoAlDiaAsync(ISesionDatos s, EsquemaFisico e)
    {
        if (!e.ExisteColumna("PlantillasAsiento", "Clase")) return false;
        using var doc = JsonDocument.Parse(JsonCatalogo);
        foreach (var p in doc.RootElement.EnumerateArray())
        {
            var fila = await s.ConsultarPrimeroAsync("SELECT TOP 1 Clase, Origen, Descripcion FROM PlantillasAsiento WHERE Nombre = ? AND IdSociedad IS NULL",
                f => (Clase: f.Texto("Clase"), Origen: f.Texto("Origen"), Descripcion: f.Texto("Descripcion")), p.GetProperty("nombre").GetString()!);
            if (fila.Clase != Texto(p, "clase") || fila.Origen != Texto(p, "origen") || fila.Descripcion != Texto(p, "descripcion")) return false;
        }
        return true;
    }

    /// <summary>
    /// Deja las plantillas comunes del catálogo como en <see cref="JsonCatalogo"/>: las que existen (por nombre) toman su cabecera, sus datos y
    /// sus líneas; las que faltan se dan de alta. Las plantillas de una empresa y las que no son del catálogo no se tocan.
    /// </summary>
    public static async Task ActualizarCatalogoAsync(ISesionDatos s)
    {
        using var doc = JsonDocument.Parse(JsonCatalogo);
        foreach (var p in doc.RootElement.EnumerateArray())
        {
            var nombre = p.GetProperty("nombre").GetString()!;
            var ejemplo = p.TryGetProperty("ejemplo", out var ej) ? ej.GetRawText() : null;
            var orden = (short)(p.TryGetProperty("orden", out var o) ? o.GetInt32() : 0);
            int id;
            if (await IdAsync(s, nombre) is int existente)
            {
                // Una plantilla de sistema cambiada por el administrador no la pisa el catálogo (mantenimiento 2026-12-04 19:31).
                if (s.LeerEsquema().ExisteColumna("PlantillasAsiento", "CambiadaAMano")
                    && await s.EscalarAsync("SELECT CambiadaAMano FROM PlantillasAsiento WHERE IdPlantillaAsiento = ?", existente) is true) continue;
                id = existente;
                await s.EjecutarAsync(
                    "UPDATE PlantillasAsiento SET Descripcion = ?, Tipo = ?, Clase = ?, Origen = ?, ClaveProceso = ?, ReglaFecha = ?, AgruparPorCuenta = ?, MotivoPropuesto = ?, Ejemplo = ?, Orden = ? " +
                    "WHERE IdPlantillaAsiento = ?",
                    Texto(p, "descripcion"), Texto(p, "tipo") ?? "USUARIO", Texto(p, "clase") ?? "CORRECCION", Texto(p, "origen") ?? "NINGUNO", Texto(p, "claveProceso"),
                    Texto(p, "reglaFecha") ?? "TRIMESTRE_ACTIVO", Logico(p, "agruparPorCuenta", false), Texto(p, "motivoPropuesto"), ejemplo, orden, id);
                await s.EjecutarAsync("DELETE FROM PlantillasAsientoDatos WHERE IdPlantillaAsiento = ?", id);
                await s.EjecutarAsync("DELETE FROM PlantillasAsientoLineas WHERE IdPlantillaAsiento = ?", id);
            }
            else
            {
                await s.EjecutarAsync(
                    "INSERT INTO PlantillasAsiento (Nombre, Descripcion, Tipo, Clase, IdSociedad, Origen, ClaveProceso, ReglaFecha, AgruparPorCuenta, Activa, MotivoPropuesto, Ejemplo, Orden) " +
                    "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                    nombre, Texto(p, "descripcion"), Texto(p, "tipo") ?? "USUARIO", Texto(p, "clase") ?? "CORRECCION", DBNull.Value, Texto(p, "origen") ?? "NINGUNO",
                    Texto(p, "claveProceso"), Texto(p, "reglaFecha") ?? "TRIMESTRE_ACTIVO", Logico(p, "agruparPorCuenta", false), Logico(p, "activa", true),
                    Texto(p, "motivoPropuesto"), ejemplo, orden);
                id = Convert.ToInt32(await s.UltimoIdAsync(), CultureInfo.InvariantCulture);
            }
            await InsertarDatosYLineasAsync(s, id, p);
        }
    }

    // ---------- claves de serie (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44) ----------

    /// <summary>Clave de serie y nombre de cada plantilla del catálogo en vigor, en su orden.</summary>
    public static IReadOnlyList<(string Clave, string Nombre)> ClavesSerie
    {
        get
        {
            using var doc = JsonDocument.Parse(JsonCatalogo);
            return doc.RootElement.EnumerateArray().Select(e => (Texto(e, "claveSerie")!, e.GetProperty("nombre").GetString()!)).ToList();
        }
    }

    /// <summary>
    /// Hecho si existe la columna ClaveSerie y alguna plantilla ya tiene su clave. No exige que estén todas: el propietario puede eliminar una
    /// plantilla de serie que no haya usado, y eso no deja la migración a medias.
    /// </summary>
    public static async Task<bool> ClavesSerieAsignadasAsync(ISesionDatos s, EsquemaFisico e) =>
        e.ExisteColumna("PlantillasAsiento", "ClaveSerie")
        && Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM PlantillasAsiento WHERE ClaveSerie IS NOT NULL"), CultureInfo.InvariantCulture) > 0;

    /// <summary>
    /// Pone su clave de serie a las plantillas comunes del catálogo que ya están en la BD (por su nombre, como las dejó la versión 44) y da de
    /// alta las de serie que falten. Nunca cambia el contenido de una que exista.
    /// </summary>
    public static async Task AsignarClavesSerieAsync(ISesionDatos s)
    {
        foreach (var (clave, nombre) in ClavesSerie)
        {
            if (await IdPorClaveAsync(s, clave) is not null) continue;
            if (await IdAsync(s, nombre) is int id)
                await s.EjecutarAsync("UPDATE PlantillasAsiento SET ClaveSerie = ? WHERE IdPlantillaAsiento = ?", clave, id);
        }
        await AnadirSerieQueFaltenAsync(s);
    }

    /// <summary>
    /// Siembra de plantillas de serie desde la versión 93: da de alta las del catálogo cuya clave de serie no está en la BD, con su clave, y no
    /// toca ninguna que ya exista aunque el propietario la haya cambiado. Devuelve cuántas ha añadido. Una migración futura que traiga una
    /// plantilla de serie nueva la añade al catálogo con su clave y llama a este método.
    /// </summary>
    public static async Task<int> AnadirSerieQueFaltenAsync(ISesionDatos s)
    {
        using var doc = JsonDocument.Parse(JsonCatalogo);
        var anadidas = 0;
        foreach (var p in doc.RootElement.EnumerateArray())
        {
            if (Texto(p, "claveSerie") is not { } clave || await IdPorClaveAsync(s, clave) is not null) continue;
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsiento (Nombre, Descripcion, Tipo, Clase, IdSociedad, Origen, ClaveProceso, ReglaFecha, AgruparPorCuenta, Activa, MotivoPropuesto, Ejemplo, Orden, ClaveSerie) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                p.GetProperty("nombre").GetString()!, Texto(p, "descripcion"), Texto(p, "tipo") ?? "USUARIO", Texto(p, "clase") ?? "CORRECCION", DBNull.Value,
                Texto(p, "origen") ?? "NINGUNO", Texto(p, "claveProceso"), Texto(p, "reglaFecha") ?? "TRIMESTRE_ACTIVO", Logico(p, "agruparPorCuenta", false),
                Logico(p, "activa", true), Texto(p, "motivoPropuesto"), p.TryGetProperty("ejemplo", out var ej) ? ej.GetRawText() : null,
                (short)(p.TryGetProperty("orden", out var o) ? o.GetInt32() : 0), clave);
            await InsertarDatosYLineasAsync(s, Convert.ToInt32(await s.UltimoIdAsync(), CultureInfo.InvariantCulture), p);
            anadidas++;
        }
        return anadidas;
    }

    private static async Task<int?> IdPorClaveAsync(ISesionDatos s, string clave) =>
        await s.EscalarAsync("SELECT TOP 1 IdPlantillaAsiento FROM PlantillasAsiento WHERE ClaveSerie = ?", clave) is { } v and not DBNull
            ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;

    private static async Task InsertarDatosYLineasAsync(ISesionDatos s, int id, JsonElement p)
    {
        var orden = 0;
        foreach (var d in p.GetProperty("datos").EnumerateArray())
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsientoDatos (IdPlantillaAsiento, Orden, Nombre, Etiqueta, Tipo, ValorPropuesto, FiltroCuenta, Ayuda, Obligatorio) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)",
                id, (short)++orden, Texto(d, "nombre"), Texto(d, "etiqueta") ?? Texto(d, "nombre"), Texto(d, "tipo") ?? "IMPORTE", Texto(d, "valorPropuesto"),
                Texto(d, "filtroCuenta"), Texto(d, "ayuda"), Logico(d, "obligatorio", true));
        foreach (var l in p.GetProperty("lineas").EnumerateArray())
            await s.EjecutarAsync(
                "INSERT INTO PlantillasAsientoLineas (IdPlantillaAsiento, NumeroAsiento, Orden, PorCadaApunte, FormulaCuenta, Lado, FormulaImporte, FormulaConcepto, FormulaCentro, Condicion) " +
                "VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                id, (short)l.GetProperty("asiento").GetInt32(), (short)l.GetProperty("orden").GetInt32(), Logico(l, "porCadaApunte", false), Texto(l, "cuenta"),
                Texto(l, "lado"), Texto(l, "importe"), Texto(l, "concepto"), Texto(l, "centro"), Texto(l, "condicion"));
    }

    private static async Task<int?> IdAsync(ISesionDatos s, string nombre) =>
        await s.EscalarAsync("SELECT TOP 1 IdPlantillaAsiento FROM PlantillasAsiento WHERE Nombre = ? AND IdSociedad IS NULL", nombre) is { } v and not DBNull
            ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;

    private static string? Texto(JsonElement e, string nombre) =>
        e.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Logico(JsonElement e, string nombre, bool porDefecto) =>
        e.TryGetProperty(nombre, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : porDefecto;
}
