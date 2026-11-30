using System.Globalization;

namespace ProConta.Contabilidad.CentrosCoste;

/// <summary>Un centro del árbol tal como lo necesita el cálculo de rutas: Id, padre y código.</summary>
public sealed record NodoCentro(int Id, int? IdPadre, string Codigo);

/// <summary>Datos calculados de un centro a partir de su sitio en el árbol (los que se guardan en CentrosCoste).</summary>
public sealed record PosicionCentro(int Id, int? IdPadre, string Codigo, string RutaJerarquica, int Nivel, string RutaOrden, short Orden, int IdRaiz);

/// <summary>Un centro que cambia al moverlo: su código y su ruta, antes y después.</summary>
public sealed record CentroMovido(int Id, string Nombre, string CodigoAntes, string CodigoDespues, string RutaAntes, string RutaDespues)
{
    public bool CambiaCodigo => !string.Equals(CodigoAntes, CodigoDespues, StringComparison.Ordinal);
}

/// <summary>Lo que hará «Mover a otro padre»: el padre nuevo y, por centro de la rama, su código y su ruta nuevos.</summary>
public sealed record PlanMovimiento(int? IdNuevoPadre, IReadOnlyList<int> Movidos, IReadOnlyList<CentroMovido> Centros, IReadOnlyDictionary<int, string> CodigosNuevos);

/// <summary>
/// Reglas puras del árbol de centros de coste de una sociedad (contabilidad/centros-coste/mantenimiento 2026-11-30 10:16): los hermanos se ordenan
/// solos por código (orden natural: 2 antes que 10), la ruta es «CÓDIGO/CÓDIGO…», el código propuesto es el siguiente libre con el prefijo del padre
/// y al mover se puede recodificar la rama con el prefijo del nuevo padre. No toca la BD: la usan el catálogo y la pantalla (vista previa).
/// </summary>
public static class ArbolCentrosCoste
{
    /// <summary>Compara códigos en orden natural: los tramos de cifras por su valor («2» antes que «10»), el resto sin distinguir mayúsculas.</summary>
    public static readonly IComparer<string> OrdenCodigos = Comparer<string>.Create(CompararCodigos);

    public static int CompararCodigos(string? a, string? b)
    {
        a ??= ""; b ??= "";
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int fi = i, fj = j;
                while (fi < a.Length && char.IsDigit(a[fi])) fi++;
                while (fj < b.Length && char.IsDigit(b[fj])) fj++;
                var na = a[i..fi].TrimStart('0');
                var nb = b[j..fj].TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                var c = string.CompareOrdinal(na, nb);
                if (c != 0) return c;
                // Mismo valor: el que tiene menos ceros delante va antes («1» antes que «01»).
                if (fi - i != fj - j) return (fi - i).CompareTo(fj - j);
                i = fi; j = fj;
                continue;
            }
            if (char.IsDigit(a[i]) != char.IsDigit(b[j])) return char.IsDigit(a[i]) ? -1 : 1;
            var d = string.Compare(a[i].ToString(), b[j].ToString(), CultureInfo.GetCultureInfo("es-ES"), CompareOptions.IgnoreCase);
            if (d != 0) return d;
            i++; j++;
        }
        var resto = (a.Length - i).CompareTo(b.Length - j);
        return resto != 0 ? resto : string.CompareOrdinal(a, b);
    }

    /// <summary>
    /// Calcula ruta, nivel, orden entre hermanos (por código), ruta de orden y raíz de todos los centros. Un centro cuyo padre no está en la lista
    /// cuenta como raíz; un ciclo en los datos se corta en 20 niveles.
    /// </summary>
    public static IReadOnlyDictionary<int, PosicionCentro> Calcular(IEnumerable<NodoCentro> nodos)
    {
        var lista = nodos.ToList();
        var porId = lista.ToDictionary(n => n.Id);
        var hijos = lista.GroupBy(n => n.IdPadre is int p && porId.ContainsKey(p) ? p : (int?)null)
            .ToDictionary(g => g.Key ?? 0, g => g.OrderBy(n => n.Codigo, OrdenCodigos).ThenBy(n => n.Id).ToList());
        var r = new Dictionary<int, PosicionCentro>();
        void Recorrer(int? padre, PosicionCentro? p, int nivel)
        {
            if (nivel > 20 || !hijos.TryGetValue(padre ?? 0, out var lista)) return;
            for (var i = 0; i < lista.Count; i++)
            {
                var n = lista[i];
                if (r.ContainsKey(n.Id)) continue;
                var orden = (i + 1).ToString("D4", CultureInfo.InvariantCulture);
                var pos = new PosicionCentro(n.Id, p?.Id, n.Codigo,
                    p is null ? n.Codigo : p.RutaJerarquica + CatalogoCentrosCosteAccess.SeparadorRuta + n.Codigo,
                    nivel, p is null ? orden : p.RutaOrden + "/" + orden, (short)(i + 1), p?.IdRaiz ?? n.Id);
                r[n.Id] = pos;
                Recorrer(n.Id, pos, nivel + 1);
            }
        }
        Recorrer(null, null, 1);
        return r;
    }

    /// <summary>Ids de los descendientes de <paramref name="id"/> (sin él), en cualquier orden.</summary>
    public static IReadOnlyList<int> Descendientes(IEnumerable<NodoCentro> nodos, int id)
    {
        var hijos = nodos.Where(n => n.IdPadre is not null).ToLookup(n => n.IdPadre!.Value, n => n.Id);
        var r = new List<int>();
        var pendientes = new Stack<int>(hijos[id]);
        var vistos = new HashSet<int> { id };
        while (pendientes.Count > 0)
        {
            var h = pendientes.Pop();
            if (!vistos.Add(h)) continue;
            r.Add(h);
            foreach (var n in hijos[h]) pendientes.Push(n);
        }
        return r;
    }

    /// <summary>Ids de los padres de <paramref name="id"/>, del más cercano a la raíz.</summary>
    public static IReadOnlyList<int> Padres(IEnumerable<NodoCentro> nodos, int id)
    {
        var porId = nodos.ToDictionary(n => n.Id);
        var r = new List<int>();
        for (var actual = porId.GetValueOrDefault(id)?.IdPadre; actual is int p && porId.ContainsKey(p) && !r.Contains(p) && r.Count < 20; actual = porId[p].IdPadre)
            r.Add(p);
        return r;
    }

    /// <summary>
    /// Siguiente código libre con el prefijo del padre: prefijo + 1, + 2… (en la raíz, 1, 2, 3…), saltando los <paramref name="usados"/>.
    /// </summary>
    public static string SiguienteLibre(IEnumerable<string> usados, string? prefijo)
    {
        var ocupados = usados.Select(u => u.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var basePrefijo = (prefijo ?? "").Trim();
        for (var i = 1; i < 100000; i++)
        {
            var codigo = basePrefijo + i.ToString(CultureInfo.InvariantCulture);
            if (!ocupados.Contains(codigo)) return codigo;
        }
        return basePrefijo + Guid.NewGuid().ToString("N")[..6];
    }

    /// <summary>
    /// Plan de «Mover a otro padre»: los centros elegidos (sin los que ya van dentro de otro elegido) pasan bajo <paramref name="idNuevoPadre"/>
    /// (null: a la raíz) con toda su rama. Con <paramref name="recodificar"/>, cada uno toma el siguiente código libre con el prefijo del nuevo padre
    /// (43 → 51) y sus descendientes cambian el prefijo igual (431 → 511); el que no empieza por el código de su centro movido conserva el suyo.
    /// Falla si el nuevo padre está dentro de la rama, no existe o el resultado repite un código de la sociedad.
    /// </summary>
    public static Nucleo.Resultados.Resultado<PlanMovimiento> PlanificarMovimiento(IReadOnlyList<CentroCosteFicha> centros, IEnumerable<int> ids, int? idNuevoPadre, bool recodificar)
    {
        var nodos = centros.Select(c => new NodoCentro(c.IdCentroCoste, c.IdCentroCostePadre, c.Codigo)).ToList();
        var porId = centros.ToDictionary(c => c.IdCentroCoste);
        var elegidos = ids.Distinct().Where(porId.ContainsKey).ToList();
        if (elegidos.Count == 0)
            return Fallo("CentrosCoste.NadaQueMover", "No hay ningún centro que mover.", "Ninguno de los centros elegidos existe ya en esta sociedad.",
                "Pulsa Actualizar para volver a leer el árbol y elige otra vez los centros.");
        // Un centro elegido que está dentro de otro elegido ya se mueve con él.
        var movidos = elegidos.Where(id => !Padres(nodos, id).Any(elegidos.Contains)).OrderBy(id => porId[id].Codigo, OrdenCodigos).ToList();
        var rama = movidos.SelectMany(id => Descendientes(nodos, id).Prepend(id)).ToHashSet();
        CentroCosteFicha? padre = null;
        if (idNuevoPadre is int idPadre)
        {
            if (!porId.TryGetValue(idPadre, out padre))
                return Fallo("CentrosCoste.PadreNoValido", "El centro padre elegido no existe en esta sociedad.", "Puede que otro operador lo haya eliminado.",
                    "Pulsa Actualizar y elige otro padre.");
            if (rama.Contains(idPadre))
                return Fallo("CentrosCoste.PadreEnLaRama", $"No puedo colgar {Texto(porId[movidos[0]])} de {Texto(padre)}: es él mismo o uno de sus hijos.",
                    "Un centro no puede quedar dentro de su propia rama.", "Elige un padre que no sea el centro ni ninguno de sus hijos, o «Ninguno» para dejarlo como raíz.");
            if (!padre.EstaActivo)
                return Fallo("CentrosCoste.PadreDeBaja", $"El centro {Texto(padre)} está de baja.", "Un centro de baja no puede recibir centros nuevos.",
                    $"Reactiva antes {Texto(padre)} (clic derecho › Reactivar) o elige otro padre.");
        }
        var codigos = new Dictionary<int, string>();
        if (recodificar)
        {
            var usados = centros.Where(c => !rama.Contains(c.IdCentroCoste)).Select(c => c.Codigo).ToList();
            foreach (var id in movidos)
            {
                var c = porId[id];
                var nuevo = SiguienteLibre(usados, padre?.Codigo);
                usados.Add(nuevo);
                codigos[id] = nuevo;
                foreach (var d in Descendientes(nodos, id))
                {
                    var actual = porId[d].Codigo;
                    var cod = actual.StartsWith(c.Codigo, StringComparison.OrdinalIgnoreCase) && actual.Length > c.Codigo.Length ? nuevo + actual[c.Codigo.Length..] : actual;
                    codigos[d] = cod;
                }
            }
            foreach (var id in rama) if (!codigos.ContainsKey(id)) codigos[id] = porId[id].Codigo;
            var largos = codigos.Where(k => k.Value.Length > 30).Select(k => porId[k.Key]).ToList();
            if (largos.Count > 0)
                return Fallo("CentrosCoste.CodigoLargo", $"Al recodificar, el código de {Texto(largos[0])} pasaría de 30 caracteres.", "El código de un centro tiene como mucho 30 caracteres.",
                    "Mueve el centro sin recodificar y cambia después su código en la ficha.");
            var repetido = centros.Select(c => (Centro: c, Codigo: codigos.GetValueOrDefault(c.IdCentroCoste, c.Codigo)))
                .GroupBy(x => x.Codigo, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (repetido is not null)
            {
                var otro = repetido.Select(x => x.Centro).FirstOrDefault(c => !rama.Contains(c.IdCentroCoste)) ?? repetido.First().Centro;
                return Fallo("CentrosCoste.RecodificacionRepetida", $"Al recodificar, el código {repetido.Key} quedaría repetido: ya lo tiene {Texto(otro)}.",
                    "El código de un centro no se repite en la sociedad.",
                    "Desmarca «Recodificar» y mueve el centro con sus códigos de ahora, o cambia antes el código del centro que choca.");
            }
        }
        // Simulación: el árbol con el padre y los códigos nuevos, para la ruta de después.
        var simulados = nodos.Select(n => n with
        {
            IdPadre = movidos.Contains(n.Id) ? idNuevoPadre : n.IdPadre,
            Codigo = codigos.GetValueOrDefault(n.Id, n.Codigo),
        }).ToList();
        var despues = Calcular(simulados);
        var orden = Calcular(nodos);
        var lista = rama.OrderBy(id => despues.TryGetValue(id, out var p) ? p.RutaOrden : "", StringComparer.Ordinal)
            .Select(id => new CentroMovido(id, porId[id].Nombre, porId[id].Codigo, codigos.GetValueOrDefault(id, porId[id].Codigo),
                orden.TryGetValue(id, out var a) ? a.RutaJerarquica : porId[id].RutaJerarquica, despues.TryGetValue(id, out var d) ? d.RutaJerarquica : ""))
            .ToList();
        return Nucleo.Resultados.Resultado<PlanMovimiento>.Correcto(new PlanMovimiento(idNuevoPadre, movidos, lista, codigos));
    }

    internal static string Texto(CentroCosteFicha c) => $"{c.Codigo} · {c.Nombre}";

    private static Nucleo.Resultados.Resultado<PlanMovimiento> Fallo(string codigo, string mensaje, string causa, string accion) =>
        Nucleo.Resultados.Resultado<PlanMovimiento>.Fallo(new Nucleo.Resultados.Error(codigo, mensaje, null, causa, accion));
}
