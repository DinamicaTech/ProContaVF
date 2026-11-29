namespace ProConta.UI.Base.Atajos;

/// <summary>Gravedad del resultado de validar una tecla.</summary>
public enum NivelValidacion
{
    /// <summary>Se puede usar.</summary>
    Correcta,
    /// <summary>Choca con otra operativa: hay que resolverlo antes de guardar.</summary>
    Choque,
    /// <summary>No se puede asignar (reservada, de edición o una letra sola).</summary>
    NoValida
}

/// <summary>Resultado de validar la tecla de una operativa: el nivel, el mensaje para el operador y las operativas con las que choca.</summary>
public sealed record ValidacionTecla(NivelValidacion Nivel, string Mensaje, IReadOnlyList<Operativa> Conflictos)
{
    public bool EsCorrecta => Nivel == NivelValidacion.Correcta;
}

/// <summary>Estado de una operativa en la pantalla de atajos.</summary>
public enum EstadoAtajo
{
    PorDefecto,
    Cambiada,
    SinTecla,
    Choque,
    Fija
}

/// <summary>
/// Regla de las teclas (plataforma/atajos-de-teclado 2026-11-29 10:30, funciones basicCheck, clash, validate y proposals de la maqueta):
/// <list type="bullet">
/// <item>No se asignan teclas reservadas por Windows o por Escritorio remoto, ni las de edición y movimiento, ni una letra o cifra sin Ctrl ni Alt.</item>
/// <item>Hay choque si una tecla está en dos operativas del mismo ámbito, o en una global, común o de tablas y a la vez en otra de cualquier
/// ámbito. Dos pantallas distintas sí pueden repetirla. Las de campo solo chocan entre sí. Las fijas no chocan con nada.</item>
/// </list>
/// </summary>
public static class ReglaAtajos
{
    /// <summary>Teclas que usa Windows o Escritorio remoto, con quién las usa.</summary>
    public static IReadOnlyDictionary<string, string> Reservadas { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Alt+Tab"] = "Windows para cambiar de programa", ["Alt+Mayús+Tab"] = "Windows para cambiar de programa", ["Alt+F4"] = "Windows para cerrar la ventana",
        ["Alt+Esc"] = "Windows para cambiar de programa", ["Ctrl+Esc"] = "Windows para abrir el menú Inicio", ["Ctrl+Alt+Supr"] = "Windows para abrir la pantalla de seguridad",
        ["Ctrl+Mayús+Esc"] = "Windows para abrir el Administrador de tareas", ["Alt+Espacio"] = "Windows para abrir el menú de la ventana",
        ["Alt+RePág"] = "Escritorio remoto para cambiar de programa", ["Alt+AvPág"] = "Escritorio remoto para cambiar de programa",
        ["Alt+Inicio"] = "Escritorio remoto para abrir el menú Inicio", ["Ctrl+Alt+Fin"] = "Escritorio remoto para enviar Ctrl+Alt+Supr",
        ["Ctrl+Alt+Pausa"] = "Escritorio remoto para cambiar a pantalla completa", ["F10"] = "Windows para activar la barra de menús", ["Impr"] = "Windows para hacer una captura",
    };

    /// <summary>Teclas de edición y de movimiento en los campos y las tablas.</summary>
    public static IReadOnlySet<string> Edicion { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+Y", "Ctrl+A", "Tab", "Mayús+Tab", "Esc", "Mayús+F10", "←", "→", "↑", "↓", "Inicio", "Fin", "RePág", "AvPág",
        "Ctrl+←", "Ctrl+→", "Ctrl+Inicio", "Ctrl+Fin", "Retroceso", "Ctrl+Retroceso", "Ctrl+Supr", "Mayús+←", "Mayús+→", "Mayús+↑", "Mayús+↓", "Mayús+Inicio",
        "Mayús+Fin", "Ctrl+Insert", "Mayús+Insert", "Mayús+Supr", "Espacio", "Mayús+Espacio", "Ctrl+Espacio",
    };

    private static bool EsGeneral(string ambito) => ambito is "global" or "comun" or "tabla";

    /// <summary>Si dos ámbitos chocan cuando sus operativas tienen la misma tecla.</summary>
    public static bool Chocan(string ambitoA, string ambitoB)
    {
        if (ambitoA == "fija" || ambitoB == "fija") return false;
        if (ambitoA == ambitoB) return true;
        if (ambitoA == "campo" || ambitoB == "campo") return false;
        return EsGeneral(ambitoA) || EsGeneral(ambitoB);
    }

    /// <summary>Por qué no se puede asignar una tecla (reservada, de edición, letra sola, Windows), o null si se puede.</summary>
    public static string? MotivoNoValida(string? tecla)
    {
        if (string.IsNullOrEmpty(tecla)) return null;
        if (tecla.StartsWith("Win+", StringComparison.Ordinal)) return "La tecla Windows la usa Windows: no llegaría a ProContaVF.";
        if (Reservadas.TryGetValue(tecla, out var quien)) return $"{tecla} la usa {quien}: no llegaría a ProContaVF.";
        if (Edicion.Contains(tecla)) return $"{tecla} es una tecla de edición o de movimiento: dejaría de funcionar en los campos y las tablas.";
        var partes = tecla.Split('+');
        var baseTecla = partes[^1];
        var conCtrlAlt = partes.Contains("Ctrl") || partes.Contains("Alt");
        if (!conCtrlAlt && baseTecla.Length == 1) return $"{tecla} escribiría en los campos. Usa Ctrl o Alt con la letra, o una tecla de función (F2…F12).";
        if (TeclasAtajo.Leer(tecla) is null) return $"«{tecla}» no es una tecla que ProContaVF sepa leer.";
        return null;
    }

    /// <summary>Operativas no fijas que tienen <paramref name="tecla"/> en <paramref name="asignacion"/> y chocan con <paramref name="id"/>.</summary>
    public static IReadOnlyList<Operativa> Conflictos(IReadOnlyList<Operativa> operativas, string id, string? tecla, IReadOnlyDictionary<string, string> asignacion)
    {
        if (string.IsNullOrEmpty(tecla)) return [];
        var o = operativas.FirstOrDefault(x => x.Id == id);
        if (o is null) return [];
        return operativas.Where(x => x.Id != id && !x.EsFija && Tecla(asignacion, x) == tecla && Chocan(o.ClaveAmbito, x.ClaveAmbito)).ToList();
    }

    /// <summary>Valida la tecla de una operativa contra la asignación del resto (la de la pantalla, aún sin guardar).</summary>
    public static ValidacionTecla Validar(IReadOnlyList<Operativa> operativas, string id, string? tecla, IReadOnlyDictionary<string, string> asignacion)
    {
        if (MotivoNoValida(tecla) is { } motivo) return new(NivelValidacion.NoValida, motivo, []);
        if (string.IsNullOrEmpty(tecla)) return new(NivelValidacion.Correcta, "Sin tecla: se ejecuta solo desde su menú o botón.", []);
        var conflictos = Conflictos(operativas, id, tecla, asignacion);
        if (conflictos.Count > 0)
            return new(NivelValidacion.Choque, string.Join(" ", conflictos.Select(c => $"Ya la usa «{c.Texto}» ({c.NombreAmbito}).")), conflictos);
        var otras = operativas.Where(x => x.Id != id && !x.EsFija && Tecla(asignacion, x) == tecla).ToList();
        return new(NivelValidacion.Correcta, otras.Count > 0
            ? $"Libre en este ámbito. También la usa{(otras.Count > 1 ? "n" : "")} {string.Join(", ", otras.Select(r => $"«{r.Texto}» en {r.NombreAmbito}"))}, que no choca porque es otra pantalla."
            : "Libre: ninguna otra operativa la usa.", []);
    }

    /// <summary>Hasta <paramref name="cuantas"/> teclas libres parecidas a <paramref name="tecla"/> para la operativa <paramref name="id"/>.</summary>
    public static IReadOnlyList<string> Propuestas(IReadOnlyList<Operativa> operativas, string id, string tecla, IReadOnlyDictionary<string, string> asignacion, int cuantas = 2)
    {
        var baseTecla = tecla.Split('+')[^1];
        var candidatas = new List<string> { "Ctrl+Mayús+" + baseTecla, "Ctrl+Alt+" + baseTecla, "Alt+Mayús+" + baseTecla, "Ctrl+" + baseTecla, "Alt+" + baseTecla, "Mayús+" + baseTecla };
        candidatas.RemoveAll(k => k == tecla);
        foreach (var f in new[] { "F2", "F3", "F6", "F7", "F8", "F9", "F12" }) candidatas.AddRange([f, "Mayús+" + f, "Ctrl+" + f]);
        return candidatas.Distinct().Select(TeclasAtajo.Normalizar).OfType<string>().Where(k => k.Length > 0)
            .Where(k => MotivoNoValida(k) is null && Conflictos(operativas, id, k, asignacion).Count == 0).Take(cuantas).ToList();
    }

    /// <summary>Estado de una operativa con la asignación dada: fija, choque (o no válida), cambiada, sin tecla o por defecto.</summary>
    public static EstadoAtajo Estado(IReadOnlyList<Operativa> operativas, Operativa o, IReadOnlyDictionary<string, string> asignacion)
    {
        if (o.EsFija) return EstadoAtajo.Fija;
        var t = Tecla(asignacion, o);
        if (!Validar(operativas, o.Id, t, asignacion).EsCorrecta) return EstadoAtajo.Choque;
        if (t.Length == 0) return t != o.TeclaPorDefecto ? EstadoAtajo.Cambiada : EstadoAtajo.SinTecla;
        return t != o.TeclaPorDefecto ? EstadoAtajo.Cambiada : EstadoAtajo.PorDefecto;
    }

    /// <summary>Operativas con choque o tecla no válida en la asignación dada (no se puede guardar mientras haya alguna).</summary>
    public static IReadOnlyList<Operativa> Choques(IReadOnlyList<Operativa> operativas, IReadOnlyDictionary<string, string> asignacion) =>
        operativas.Where(o => Estado(operativas, o, asignacion) == EstadoAtajo.Choque).ToList();

    private static string Tecla(IReadOnlyDictionary<string, string> asignacion, Operativa o) =>
        asignacion.TryGetValue(o.Id, out var t) ? t : o.TeclaPorDefecto;
}
