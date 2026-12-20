using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Identificacion;

namespace ProConta.Compras.Facturas;

/// <summary>
/// Validaciones de la factura de compra que avisan sin bloquear (compras/factura-compra, «Derived from contabilidad» del
/// 2026-11-15 21:10, a partir de las incidencias tratadas con la gestoría): V1 tipo de operación frente al país del NIF del
/// proveedor, V2 factura sin retención de un proveedor que suele llevarla y V3 abono sin la factura que rectifica. Sin BD: la
/// ficha las pide con la factura y las demás facturas del ejercicio.
/// </summary>
public static class ValidacionesCompra
{
    /// <summary>Prefijos de país de los NIF-IVA de la Unión Europea (EL es Grecia; XI, Irlanda del Norte para bienes).</summary>
    public static readonly IReadOnlySet<string> PaisesUe = new HashSet<string>(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "EL", "ES", "FI", "FR", "HR", "HU", "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK", "XI",
    };

    /// <summary>Mínimo de facturas anteriores del proveedor para deducir que suele llevar retención (V2).</summary>
    public const int MinimoAnteriores = 3;

    /// <summary>
    /// País del NIF: «ES» si es un NIF español válido (con o sin el prefijo ES), el prefijo de dos letras si lo lleva (un NIF
    /// español empieza como mucho por una letra seguida de cifras), o null si no se puede saber.
    /// </summary>
    public static string? PaisNif(string? nif)
    {
        var t = new string((nif ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (t.Length == 0) return null;
        if (Nif.EsValido(t)) return "ES";
        if (t.Length > 2 && char.IsAsciiLetter(t[0]) && char.IsAsciiLetter(t[1])) return t[..2];
        return null;
    }

    public static bool EsUe(string pais) => PaisesUe.Contains(pais);

    /// <summary>Las facturas de compra del ejercicio, como las lista Compras › Facturas recibidas (para la salud de Inicio).</summary>
    public static Task<IReadOnlyList<FilaFacturaCompra>> ListarAsync(IBaseDatos bd, ContextoSociedadEjercicio ctx, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(s => RepositorioFacturasCompra.ListarAsync(s, ctx), cancelacion);

    /// <summary>Las facturas de compra de la empresa de todos los ejercicios, para buscar duplicadas (como la pantalla de Compras).</summary>
    public static Task<IReadOnlyList<FacturaParaDuplicados>> ParaDuplicadosAsync(IBaseDatos bd, string idSociedad, CancellationToken cancelacion = default) =>
        bd.EjecutarAsync(s => RepositorioFacturasCompra.ParaDuplicadosAsync(s, idSociedad), cancelacion);

    /// <summary>
    /// Grupos de posibles duplicadas con el criterio de la pantalla de Compras (<see cref="DuplicadasDeCada"/>: mismo proveedor y número, de este
    /// ejercicio o de otro, o mismo total ±0,02 en la misma fecha; sin las marcadas como duplicadas ni las revisadas como correctas): cada grupo
    /// reúne las facturas del ejercicio enlazadas entre sí y las de otros ejercicios con las que se parecen, ordenadas por fecha
    /// (compras/factura-compra/aviso-duplicadas-mismo-criterio).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<FacturaParaDuplicados>> GruposDuplicadas(IReadOnlyList<FacturaParaDuplicados> delEjercicio, IEnumerable<FacturaParaDuplicados> otrosEjercicios)
    {
        var mias = delEjercicio.Select(f => f.IdRegistro).ToHashSet();
        var todas = otrosEjercicios.Where(o => !mias.Contains(o.IdRegistro)).Concat(delEjercicio).ToList();
        var porId = todas.GroupBy(f => f.IdRegistro).ToDictionary(g => g.Key, g => g.First());
        var padre = new Dictionary<int, int>();
        int Raiz(int x) { while (padre.TryGetValue(x, out var p) && p != x) x = p; return x; }
        void Unir(int a, int b) { padre.TryAdd(a, a); padre.TryAdd(b, b); var (ra, rb) = (Raiz(a), Raiz(b)); if (ra != rb) padre[ra] = rb; }
        foreach (var (id, dups) in DuplicadasDeCada(delEjercicio, todas))
            foreach (var d in dups) Unir(id, d.Otra.IdRegistro);
        return padre.Keys.GroupBy(Raiz)
            .Select(g => (IReadOnlyList<FacturaParaDuplicados>)g.Select(id => porId[id]).OrderBy(f => f.Fecha).ThenBy(f => f.IdRegistro).ToList())
            .OrderBy(g => g[0].Fecha).ThenBy(g => g[0].IdRegistro).ToList();
    }

    /// <summary>
    /// Los avisos V1 a V3 de una factura, con las demás facturas del ejercicio (las del mismo proveedor se eligen aquí). V1 compara el tipo con la
    /// zona fiscal del proveedor (<paramref name="zona"/>); sin zona, la operación con el país de su NIF.
    /// </summary>
    public static IReadOnlyList<string> Avisos(FacturaCompra f, IEnumerable<FilaFacturaCompra> otras, ZonaFiscal? zona = null)
    {
        var l = new List<string>();
        if ((zona is { } z ? AvisoTipo(f.TipoFactura, z) : AvisoOperacion(f.Operacion, f.NifProveedor)) is { } v1) l.Add(v1);
        var delProveedor = otras.Where(o => o.IdRegistro != f.IdRegistro && MismoProveedor(f.IdProveedor, f.NifProveedor, o)).ToList();
        if (AvisoRetencion(f, delProveedor) is { } v2) l.Add(v2);
        if (AvisoAbono(f) is { } v3) l.Add(v3);
        return l;
    }

    /// <summary>
    /// V1 (compras/factura-compra/tipo-de-operacion 2026-12-09): el tipo de factura no es de los de la zona fiscal del proveedor. Null si lo es.
    /// </summary>
    public static string? AvisoTipo(TipoFacturaCompra tipo, ZonaFiscal zona)
    {
        var deZona = TiposFacturaCompra.DeZona(zona);
        if (deZona.Contains(tipo)) return null;
        return $"El proveedor es de {ZonasFiscales.Texto(zona)} y la factura está como «{TiposFacturaCompra.Texto(tipo)}», que no es de su zona " +
               $"(sus tipos son {string.Join(", ", deZona.Select(t => $"«{TiposFacturaCompra.Texto(t)}»"))}): cambia el tipo o, si la zona está mal, corrígela en la ficha del proveedor.";
    }

    /// <summary>V1 sin zona fiscal: el tipo de operación no cuadra con el país del NIF del proveedor. Null si cuadra o si el país no se sabe.</summary>
    public static string? AvisoOperacion(OperacionCompra operacion, string? nif)
    {
        if (PaisNif(nif) is not { } pais) return null;
        var espanol = pais == "ES";
        var ue = !espanol && EsUe(pais);
        return operacion switch
        {
            OperacionCompra.Nacional when ue =>
                $"El NIF del proveedor es de otro país de la UE ({pais}) y la operación está como nacional: si es una adquisición intracomunitaria, cambia el tipo de operación.",
            OperacionCompra.Nacional when !espanol =>
                $"El NIF del proveedor es de fuera de la UE ({pais}) y la operación está como nacional: revisa si es una importación o una inversión del sujeto pasivo.",
            OperacionCompra.Intracomunitaria when espanol =>
                "La operación está como intracomunitaria, pero el NIF del proveedor es español: si es una compra en España, cambia el tipo de operación a nacional.",
            OperacionCompra.Intracomunitaria when !ue =>
                $"La operación está como intracomunitaria, pero el NIF del proveedor es de fuera de la UE ({pais}): revisa si es una importación.",
            OperacionCompra.Importacion when espanol || ue =>
                $"La operación está como importación, pero el NIF del proveedor es {(espanol ? "español" : $"de la UE ({pais})")}: una importación viene de fuera de la UE; revisa el tipo de operación.",
            _ => null,
        };
    }

    /// <summary>
    /// V2: la factura no lleva retención y el proveedor la llevó en la mayoría de sus facturas anteriores (al menos
    /// <see cref="MinimoAnteriores"/>, sin abonos ni duplicadas). Null si no aplica.
    /// </summary>
    public static string? AvisoRetencion(FacturaCompra f, IReadOnlyList<FilaFacturaCompra> delProveedor)
    {
        if ((f.ImporteRetencion ?? 0m) != 0m || (f.PorcentajeRetencion ?? 0m) != 0m) return null;
        if (f.ImporteTotal is not { } total || total <= 0) return null;
        var anteriores = delProveedor.Where(o => !o.Duplicada && o.ImporteTotal is > 0 && (f.Fecha is null || o.Fecha is null || o.Fecha <= f.Fecha)).ToList();
        if (anteriores.Count < MinimoAnteriores) return null;
        var con = anteriores.Count(o => o.TieneRetencion);
        if (con * 2 <= anteriores.Count) return null;
        return $"Esta factura no lleva retención, pero {con} de las {anteriores.Count} facturas anteriores de este proveedor sí la llevan: " +
               "si el proveedor es un profesional o un arrendador, marca la retención; si esta factura no la lleva, déjala así.";
    }

    /// <summary>V3: un abono (total negativo) sin la factura que rectifica enlazada. Null si no aplica.</summary>
    public static string? AvisoAbono(FacturaCompra f) =>
        f.ImporteTotal is < 0 && f.IdRegistroFacturaRectificada is null
            ? "Es un abono (total negativo) y no tiene enlazada la factura que rectifica: elígela en «Rectifica a la factura» para poder seguirla. Si la original es de otro ejercicio, anótalo en las notas."
            : null;

    /// <summary>Mismo proveedor: por su Id si las dos lo tienen; si no, por el NIF sin separadores ni prefijo ES.</summary>
    public static bool MismoProveedor(int? idProveedor, string? nif, FilaFacturaCompra o)
    {
        if (idProveedor is { } id && o.IdProveedor is { } otro) return id == otro;
        return ComparadorNif.Mismo(nif, o.Nif);
    }

    private static string Compacto(string? t) => new((t ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>
    /// S10, posibles compras duplicadas: facturas del mismo proveedor con el mismo total, fechas a menos de
    /// <paramref name="dias"/> días y número distinto (sin las marcadas como duplicadas). Solo informa: dos facturas parecidas
    /// pueden ser correctas. Devuelve cada grupo ordenado por fecha.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<FilaFacturaCompra>> PosiblesDuplicadas(IEnumerable<FilaFacturaCompra> facturas, int dias = 7)
    {
        static string Clave(FilaFacturaCompra f) => f.IdProveedor is { } id ? "P" + id.ToString(CultureInfo.InvariantCulture) : "N" + Compacto(f.Nif);
        var grupos = new List<IReadOnlyList<FilaFacturaCompra>>();
        foreach (var g in facturas.Where(f => !f.Duplicada && f.ImporteTotal is { } t && t != 0 && f.Fecha is not null && (f.IdProveedor is not null || Compacto(f.Nif).Length > 0))
                     .GroupBy(f => (Clave(f), f.ImporteTotal!.Value)))
        {
            var orden = g.OrderBy(f => f.Fecha).ThenBy(f => f.IdRegistro).ToList();
            var usados = new HashSet<int>();
            for (var i = 0; i < orden.Count; i++)
            {
                if (usados.Contains(orden[i].IdRegistro)) continue;
                var grupo = new List<FilaFacturaCompra> { orden[i] };
                for (var j = i + 1; j < orden.Count; j++)
                {
                    if ((orden[j].Fecha!.Value - grupo[^1].Fecha!.Value).TotalDays >= dias) break;
                    if (!usados.Contains(orden[j].IdRegistro) && grupo.All(x => Compacto(x.NumeroFactura) != Compacto(orden[j].NumeroFactura))) grupo.Add(orden[j]);
                }
                if (grupo.Count < 2) continue;
                // Todas revisadas como correctas: ya no es un aviso (compras/factura-compra 2026-12-16).
                if (grupo.All(x => x.DuplicadaRevisada)) continue;
                foreach (var x in grupo) usados.Add(x.IdRegistro);
                grupos.Add(grupo);
            }
        }
        return grupos.OrderBy(g => g[0].Fecha).ToList();
    }
    // ---------- facturas duplicadas (compras/factura-compra 2026-12-12) ----------

    /// <summary>Margen de importe para «mismo total» en las posibles duplicadas por fecha y total (como el ERP).</summary>
    public const decimal ToleranciaDuplicada = 0.02m;

    /// <summary>
    /// Posibles duplicadas de una factura (propietario 2026-12-12): con el mismo proveedor (<see cref="MismoProveedor"/>) y, entre las
    /// demás facturas de la empresa de todos los ejercicios (sin las marcadas como duplicadas),
    /// <list type="bullet">
    /// <item>mismo número, sin mirar importe ni fecha (el número se compara sin espacios, guiones ni barras y en mayúsculas):
    /// del mismo ejercicio, <see cref="TipoDuplicada.MismoNumero"/>; de otro, <see cref="TipoDuplicada.MismoNumeroOtroEjercicio"/>
    /// (ninguna bloquea: al exportar se pide confirmación, propietario 2026-12-12 11:28);</item>
    /// <item>número distinto, misma fecha y el mismo total (±<see cref="ToleranciaDuplicada"/>): <see cref="TipoDuplicada.MismaFechaYTotal"/>.</item>
    /// </list>
    /// Las de mismo número van primero.
    /// </summary>
    public static IReadOnlyList<PosibleDuplicada> Duplicadas(FacturaParaDuplicados f, IEnumerable<FacturaParaDuplicados> otras)
    {
        if (f.Duplicada) return [];
        var numero = Compacto(f.NumeroFactura);
        var nif = Compacto(f.Nif);
        if (f.IdProveedor is null && nif.Length == 0) return [];
        var l = new List<PosibleDuplicada>();
        foreach (var o in otras)
        {
            if (o.IdRegistro == f.IdRegistro || o.Duplicada) continue;
            // Las dos revisadas como correctas («Es correcta. Suprimir aviso», compras/factura-compra 2026-12-16): ya no se avisan entre ellas.
            if (f.Revisada && o.Revisada) continue;
            if (!(f.IdProveedor is { } a && o.IdProveedor is { } b ? a == b : nif.Length > 0 && nif == Compacto(o.Nif))) continue;
            var otroNumero = Compacto(o.NumeroFactura);
            if (numero.Length > 0 && numero == otroNumero)
                l.Add(new(o.Ejercicio == f.Ejercicio ? TipoDuplicada.MismoNumero : TipoDuplicada.MismoNumeroOtroEjercicio, o));
            else if (f.Fecha is { } fa && o.Fecha is { } fb && fa.Date == fb.Date && f.ImporteTotal is { } ta && ta != 0m && o.ImporteTotal is { } tb
                     && Math.Abs(ta - tb) <= ToleranciaDuplicada)
                l.Add(new(TipoDuplicada.MismaFechaYTotal, o));
        }
        return l.OrderBy(d => d.Tipo).ThenBy(d => d.Otra.Fecha).ThenBy(d => d.Otra.IdRegistro).ToList();
    }

    /// <summary>Las posibles duplicadas de la factura de la ficha (con lo que tenga escrito ahora).</summary>
    public static IReadOnlyList<PosibleDuplicada> Duplicadas(FacturaCompra f, IEnumerable<FacturaParaDuplicados> otras) =>
        Duplicadas(FacturaParaDuplicados.De(f), otras);

    /// <summary>
    /// Las posibles duplicadas de cada factura de <paramref name="facturas"/> (la lista de la pantalla) frente a
    /// <paramref name="todas"/> (las de la empresa de todos los ejercicios): solo las que tienen alguna.
    /// </summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<PosibleDuplicada>> DuplicadasDeCada(IEnumerable<FacturaParaDuplicados> facturas, IReadOnlyList<FacturaParaDuplicados> todas)
    {
        // Por proveedor y por NIF, para no comparar cada factura con todas.
        var porProveedor = todas.Where(o => o.IdProveedor is not null).ToLookup(o => o.IdProveedor!.Value);
        var porNif = todas.Where(o => Compacto(o.Nif).Length > 0).ToLookup(o => Compacto(o.Nif));
        var r = new Dictionary<int, IReadOnlyList<PosibleDuplicada>>();
        foreach (var f in facturas)
        {
            var nif = Compacto(f.Nif);
            var candidatas = (f.IdProveedor is int id ? porProveedor[id] : Enumerable.Empty<FacturaParaDuplicados>())
                .Concat(nif.Length > 0 ? porNif[nif] : Enumerable.Empty<FacturaParaDuplicados>()).Distinct();
            var d = Duplicadas(f, candidatas);
            if (d.Count > 0) r[f.IdRegistro] = d;
        }
        return r;
    }

    /// <summary>Texto del aviso de una posible duplicada, para la ficha y la lista.</summary>
    public static string TextoDuplicada(PosibleDuplicada d) => "Posible duplicada: " + d.Tipo switch
    {
        TipoDuplicada.MismoNumero => $"{DescribirDuplicada(d)} Si el número está mal leído, corrígelo; si es la misma factura, elimina una de las dos. Al contabilizar te pediré confirmación.",
        TipoDuplicada.MismoNumeroOtroEjercicio => $"{DescribirDuplicada(d)} Si reinicia la numeración cada año puede ser correcta: al contabilizar te pediré confirmación.",
        _ => $"{DescribirDuplicada(d)} Lo habitual es que sea la misma: al contabilizar te pediré confirmación.",
    };

    /// <summary>Qué otra factura del proveedor se parece y en qué (frase que empieza por «Este proveedor ya tiene…»).</summary>
    public static string DescribirDuplicada(PosibleDuplicada d)
    {
        var o = d.Otra;
        var cual = $"la factura {(o.NumeroFactura.Length > 0 ? o.NumeroFactura : "sin número")}" +
                   (o.Fecha is { } f ? $" del {f.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : "") +
                   (o.ImporteTotal is { } t ? $" de {t.ToString("#,##0.00", CultureInfo.GetCultureInfo("es-ES"))} €" : "") +
                   $" ({(o.Contabilizada ? "contabilizada" : "sin contabilizar")}, registro {o.IdRegistro.ToString(CultureInfo.InvariantCulture)})";
        return d.Tipo switch
        {
            TipoDuplicada.MismoNumero => $"Este proveedor ya tiene {cual} con el mismo número en este ejercicio.",
            TipoDuplicada.MismoNumeroOtroEjercicio => $"Este proveedor ya tiene en el ejercicio {o.Ejercicio.ToString(CultureInfo.InvariantCulture)} {cual} con el mismo número.",
            _ => $"Este proveedor ya tiene {cual} con la misma fecha y el mismo total, con otro número.",
        };
    }

    /// <summary>
    /// S10, mismo número: grupos de facturas del ejercicio del mismo proveedor con el mismo número (sin las marcadas como duplicadas),
    /// ordenados por fecha.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<FilaFacturaCompra>> MismoNumero(IEnumerable<FilaFacturaCompra> facturas)
    {
        static string Clave(FilaFacturaCompra f) => f.IdProveedor is { } id ? "P" + id.ToString(CultureInfo.InvariantCulture) : "N" + Compacto(f.Nif);
        return facturas.Where(f => !f.Duplicada && Compacto(f.NumeroFactura).Length > 0 && (f.IdProveedor is not null || Compacto(f.Nif).Length > 0))
            .GroupBy(f => (Clave(f), Compacto(f.NumeroFactura)))
            .Where(g => g.Count() > 1 && !g.All(f => f.DuplicadaRevisada))
            .Select(g => (IReadOnlyList<FilaFacturaCompra>)g.OrderBy(f => f.Fecha).ThenBy(f => f.IdRegistro).ToList())
            .OrderBy(g => g[0].Fecha).ToList();
    }
}

/// <summary>Por qué una factura de compra puede estar duplicada (compras/factura-compra 2026-12-12).</summary>
public enum TipoDuplicada
{
    /// <summary>Mismo proveedor y número en el mismo ejercicio: se contabiliza con confirmación (la pregunta lo dice más claro).</summary>
    MismoNumero,
    /// <summary>Mismo proveedor y número en otro ejercicio: se contabiliza con confirmación.</summary>
    MismoNumeroOtroEjercicio,
    /// <summary>Mismo proveedor, fecha y total con otro número: se contabiliza con confirmación.</summary>
    MismaFechaYTotal,
}

/// <summary>Una posible duplicada: la otra factura y el motivo. Ninguna impide contabilizar: se confirma al exportar.</summary>
public sealed record PosibleDuplicada(TipoDuplicada Tipo, FacturaParaDuplicados Otra);

/// <summary>Lo que hace falta de una factura de compra para buscar sus duplicadas, de cualquier ejercicio de la empresa.</summary>
public sealed record FacturaParaDuplicados(int IdRegistro, int? IdProveedor, string? Nif, string NumeroFactura, DateTime? Fecha, decimal? ImporteTotal,
    int Ejercicio, bool Contabilizada = false, bool Duplicada = false, bool Revisada = false)
{
    public static FacturaParaDuplicados De(FacturaCompra f) =>
        new(f.IdRegistro, f.IdProveedor, f.NifProveedor, f.NumeroFactura, f.Fecha, f.ImporteTotal, f.Ejercicio.Ejercicio, f.Contabilizada, f.Duplicada, f.DuplicadaRevisada);

    public static FacturaParaDuplicados De(FilaFacturaCompra f, int ejercicio) =>
        new(f.IdRegistro, f.IdProveedor, f.Nif, f.NumeroFactura, f.Fecha, f.ImporteTotal, ejercicio, f.Contabilizada, f.Duplicada, f.DuplicadaRevisada);
}
