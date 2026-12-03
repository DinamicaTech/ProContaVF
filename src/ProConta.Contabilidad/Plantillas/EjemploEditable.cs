using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ProConta.Contabilidad.Plantillas;

/// <summary>Un apunte del asiento de origen del ejemplo.</summary>
public sealed class ApunteEjemplo
{
    public string Cuenta { get; set; } = "";
    public decimal Debe { get; set; }
    public decimal Haber { get; set; }
    public string? Concepto { get; set; }
    public string? Documento { get; set; }
    public int? Centro { get; set; }

    public ApunteEjemplo Copia() => (ApunteEjemplo)MemberwiseClone();
}

/// <summary>
/// El ejemplo de una plantilla (columna PlantillasAsiento.Ejemplo, en JSON) en una forma que se puede editar en el mantenimiento
/// (contabilidad/plantillas-asiento/mantenimiento 2026-12-02 08:44, punto 5): el asiento de origen con el apunte elegido, o la subcuenta con su
/// saldo, los nombres ficticios de las cuentas y los valores de los datos de entrada. Lo que no se edita aquí (registros de un proceso, últimas
/// cuentas usadas, marcas del asiento) se conserva tal cual al volver a escribir el JSON. Todo es ficticio y no se graba en la contabilidad.
/// </summary>
public sealed class EjemploEditable
{
    private static readonly JsonSerializerOptions _escritura = new() { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly JsonObject _raiz;

    private EjemploEditable(JsonObject raiz, string? error)
    {
        _raiz = raiz;
        ErrorLectura = error;
        Cuentas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Datos = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (raiz["cuentas"] is JsonObject cuentas)
            foreach (var (k, v) in cuentas) Cuentas[k] = Texto(v) ?? "";
        if (raiz["datos"] is JsonObject datos)
            foreach (var (k, v) in datos) Datos[k] = Texto(v);
        Ejercicio = Entero(raiz["ejercicio"]) ?? DateTime.Today.Year;
        TrimestreActivo = Entero(raiz["trimestreActivo"]);
        CuentaCuadres = Texto(raiz["cuentaCuadres"]);
        CuentaTesoreria = Texto(raiz["cuentaTesoreria"]);
        if (raiz["asiento"] is JsonObject a)
        {
            TieneAsiento = true;
            FechaAsiento = Texto(a["fecha"]) is { } f && DateTime.TryParseExact(f, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            DescripcionAsiento = Texto(a["descripcion"]) ?? "";
            if (a["apuntes"] is JsonArray apuntes)
                foreach (var x in apuntes.OfType<JsonObject>())
                    Apuntes.Add(new ApunteEjemplo
                    {
                        Cuenta = Texto(x["cuenta"]) ?? "",
                        Debe = Decimal(x["debe"]),
                        Haber = Decimal(x["haber"]),
                        Concepto = Texto(x["concepto"]),
                        Documento = Texto(x["documento"]),
                        Centro = Entero(x["centro"]),
                    });
            ApunteOrigen = Entero(raiz["apunte"]) ?? 1;
        }
        if (raiz["subcuenta"] is JsonObject s)
        {
            TieneSubcuenta = true;
            Subcuenta = Texto(s["cuenta"]) ?? "";
            Saldo = Decimal(s["saldo"]);
            SaldoApertura = Decimal(s["saldoApertura"]);
            if (Texto(s["nombre"]) is { Length: > 0 } nombre && !Cuentas.ContainsKey(Subcuenta)) Cuentas[Subcuenta] = nombre;
        }
    }

    /// <summary>Lee el JSON del ejemplo; vacío, un ejemplo vacío; mal escrito, un ejemplo vacío con <see cref="ErrorLectura"/>.</summary>
    public static EjemploEditable Leer(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new EjemploEditable(new JsonObject(), null);
        try
        {
            return JsonNode.Parse(json) is JsonObject o ? new EjemploEditable(o, null) : new EjemploEditable(new JsonObject(), "El ejemplo no es un objeto JSON.");
        }
        catch (JsonException ex)
        {
            return new EjemploEditable(new JsonObject(), ex.LineNumber is long linea ? $"está mal escrito hacia la línea {linea + 1}" : "está mal escrito");
        }
    }

    /// <summary>Por qué no se ha podido leer el JSON guardado (se edita como si estuviera vacío).</summary>
    public string? ErrorLectura { get; }

    public int Ejercicio { get; set; }
    public int? TrimestreActivo { get; set; }
    public string? CuentaCuadres { get; set; }
    public string? CuentaTesoreria { get; set; }

    /// <summary>Nombres ficticios de las cuentas, por código.</summary>
    public Dictionary<string, string> Cuentas { get; }

    /// <summary>Valores de los datos de entrada, por nombre.</summary>
    public Dictionary<string, string?> Datos { get; }

    // ---------- asiento de origen (plantillas de asiento o de apunte) ----------
    public bool TieneAsiento { get; set; }
    public DateTime? FechaAsiento { get; set; }
    public string DescripcionAsiento { get; set; } = "";
    public List<ApunteEjemplo> Apuntes { get; } = [];
    /// <summary>Número (desde 1) del apunte que se tendría seleccionado en el Mayor.</summary>
    public int ApunteOrigen { get; set; } = 1;

    // ---------- subcuenta (plantillas de subcuenta) ----------
    public bool TieneSubcuenta { get; set; }
    public string Subcuenta { get; set; } = "";
    public decimal Saldo { get; set; }
    public decimal SaldoApertura { get; set; }

    public string? NombreCuenta(string? codigo) => codigo is not null && Cuentas.TryGetValue(codigo.Trim(), out var n) ? n : null;

    public void PonerNombreCuenta(string? codigo, string? nombre)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return;
        if (string.IsNullOrWhiteSpace(nombre)) Cuentas.Remove(codigo.Trim());
        else Cuentas[codigo.Trim()] = nombre.Trim();
    }

    /// <summary>Deja el ejemplo con lo que necesita su origen: un asiento de ejemplo para asiento y apunte, una subcuenta para subcuenta.</summary>
    public void PrepararPara(OrigenPlantilla origen)
    {
        if (origen is OrigenPlantilla.Asiento or OrigenPlantilla.Apunte && (!TieneAsiento || Apuntes.Count == 0))
        {
            TieneAsiento = true;
            FechaAsiento ??= new DateTime(Ejercicio, 5, 6);
            if (DescripcionAsiento.Length == 0) DescripcionAsiento = "Factura de un proveedor (ejemplo)";
            Apuntes.Clear();
            Apuntes.Add(new ApunteEjemplo { Cuenta = "6280001", Debe = 100m, Concepto = "Suministros (ejemplo)", Documento = "F-77" });
            Apuntes.Add(new ApunteEjemplo { Cuenta = "4720021", Debe = 21m, Concepto = "Suministros (ejemplo)", Documento = "F-77" });
            Apuntes.Add(new ApunteEjemplo { Cuenta = "4000001", Haber = 121m, Concepto = "Suministros (ejemplo)", Documento = "F-77" });
            ApunteOrigen = 3;
            foreach (var (c, n) in new[] { ("6280001", "Suministros"), ("4720021", "H.P. IVA soportado 21 %"), ("4000001", "Proveedor Ejemplo, S.L.") })
                Cuentas.TryAdd(c, n);
        }
        if (origen == OrigenPlantilla.Subcuenta && (!TieneSubcuenta || Subcuenta.Length == 0))
        {
            TieneSubcuenta = true;
            Subcuenta = "4300001";
            Saldo = 500m;
            SaldoApertura = 0m;
            Cuentas.TryAdd("4300001", "Cliente Ejemplo A");
        }
        CuentaCuadres ??= "1130000";
        CuentaTesoreria ??= "5700000";
        Cuentas.TryAdd(CuentaCuadres, "Reservas voluntarias (cuadres)");
        Cuentas.TryAdd(CuentaTesoreria, "Caja");
    }

    /// <summary>Copia un asiento real como asiento de ejemplo (para retocarlo): su fecha, descripción, apuntes y el nombre de sus cuentas.</summary>
    public void CopiarAsiento(DateTime fecha, string descripcion, IEnumerable<ApunteEjemplo> apuntes, IReadOnlyDictionary<string, string> nombres, int apunteOrigen)
    {
        TieneAsiento = true;
        FechaAsiento = fecha.Date;
        DescripcionAsiento = descripcion;
        Apuntes.Clear();
        Apuntes.AddRange(apuntes.Select(a => a.Copia()));
        ApunteOrigen = Math.Clamp(apunteOrigen, 1, Math.Max(1, Apuntes.Count));
        foreach (var (c, n) in nombres) Cuentas[c] = n;
    }

    /// <summary>Cambia el nombre de un dato en sus valores (al renombrar el dato).</summary>
    public void RenombrarDato(string viejo, string nuevo)
    {
        if (string.Equals(viejo, nuevo, StringComparison.Ordinal) || !Datos.TryGetValue(viejo, out var v)) return;
        Datos.Remove(viejo);
        Datos[nuevo] = v;
    }

    /// <summary>El JSON del ejemplo con lo editado, conservando lo que no se edita aquí.</summary>
    public string Json(OrigenPlantilla origen, IEnumerable<string> datosDeclarados)
    {
        var r = (JsonObject)_raiz.DeepClone();
        r["ejercicio"] = Ejercicio;
        Poner(r, "trimestreActivo", TrimestreActivo is int t ? JsonValue.Create(t) : null);
        Poner(r, "cuentaCuadres", string.IsNullOrWhiteSpace(CuentaCuadres) ? null : JsonValue.Create(CuentaCuadres.Trim()));
        Poner(r, "cuentaTesoreria", string.IsNullOrWhiteSpace(CuentaTesoreria) ? null : JsonValue.Create(CuentaTesoreria.Trim()));
        var cuentas = new JsonObject();
        foreach (var (c, n) in Cuentas.Where(k => k.Key.Trim().Length > 0).OrderBy(k => k.Key, StringComparer.Ordinal)) cuentas[c.Trim()] = n;
        Poner(r, "cuentas", cuentas.Count > 0 ? cuentas : null);

        if (origen is OrigenPlantilla.Asiento or OrigenPlantilla.Apunte && TieneAsiento)
        {
            var a = r["asiento"] as JsonObject ?? new JsonObject();
            r["asiento"] = a;
            Poner(a, "fecha", FechaAsiento is { } f ? JsonValue.Create(f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null);
            a["descripcion"] = DescripcionAsiento;
            var lista = new JsonArray();
            foreach (var x in Apuntes)
            {
                var o = new JsonObject { ["cuenta"] = x.Cuenta.Trim() };
                if (x.Debe != 0m) o["debe"] = x.Debe;
                if (x.Haber != 0m) o["haber"] = x.Haber;
                if (!string.IsNullOrWhiteSpace(x.Concepto)) o["concepto"] = x.Concepto;
                if (!string.IsNullOrWhiteSpace(x.Documento)) o["documento"] = x.Documento;
                if (x.Centro is int c) o["centro"] = c;
                lista.Add(o);
            }
            a["apuntes"] = lista;
            r["apunte"] = Math.Clamp(ApunteOrigen, 1, Math.Max(1, Apuntes.Count));
        }
        else if (origen != OrigenPlantilla.Proceso)
        {
            r.Remove("asiento");
            r.Remove("apunte");
        }

        if (origen == OrigenPlantilla.Subcuenta && TieneSubcuenta)
            r["subcuenta"] = new JsonObject { ["cuenta"] = Subcuenta.Trim(), ["saldo"] = Saldo, ["saldoApertura"] = SaldoApertura };
        else if (origen != OrigenPlantilla.Proceso)
            r.Remove("subcuenta");

        var declarados = datosDeclarados.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var datos = new JsonObject();
        foreach (var (k, v) in Datos.Where(d => declarados.Contains(d.Key) && !string.IsNullOrWhiteSpace(d.Value))) datos[k] = v!.Trim();
        Poner(r, "datos", datos.Count > 0 ? datos : null);
        return r.ToJsonString(_escritura);
    }

    private static void Poner(JsonObject o, string clave, JsonNode? valor)
    {
        if (valor is null) o.Remove(clave);
        else o[clave] = valor;
    }

    private static string? Texto(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => n.ToJsonString(),
    };

    private static int? Entero(JsonNode? n) =>
        n is JsonValue v && (v.TryGetValue<int>(out var i) || (v.TryGetValue<string>(out var s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i))) ? i : null;

    private static decimal Decimal(JsonNode? n) =>
        n is JsonValue v && (v.TryGetValue<decimal>(out var d) || (v.TryGetValue<string>(out var s) && decimal.TryParse(s.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out d))) ? d : 0m;

    /// <summary>JSON normalizado (sin espacios ni saltos), para comparar dos ejemplos sin que cuente cómo se escribieron.</summary>
    public static string Normalizar(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try { return JsonNode.Parse(json)?.ToJsonString(_escritura) ?? ""; }
        catch (JsonException) { return json.Trim(); }
    }
}
