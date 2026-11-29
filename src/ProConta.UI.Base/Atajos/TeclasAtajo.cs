using System.Globalization;
using System.Windows.Input;

namespace ProConta.UI.Base.Atajos;

/// <summary>Una combinación de teclas: la tecla y sus modificadores (Ctrl, Alt, Mayús, Windows).</summary>
public readonly record struct Combinacion(Key Tecla, ModifierKeys Modificadores)
{
    /// <summary>Texto español canónico («Ctrl+Mayús+F4»), o null si la tecla no tiene nombre en el catálogo.</summary>
    public string? Texto => TeclasAtajo.Texto(Tecla, Modificadores);
}

/// <summary>
/// Texto de las teclas en español (plataforma/atajos-de-teclado): «Ctrl+Mayús+F4», «Alt+↑», «Intro», «Supr», «RePág».
/// Convierte entre ese texto, las teclas de WPF (<see cref="Key"/> y <see cref="ModifierKeys"/>) y <see cref="KeyGesture"/>.
/// El texto canónico pone los modificadores en el orden Ctrl, Alt, Mayús (Win delante si lo hay) y después la tecla.
/// </summary>
public static class TeclasAtajo
{
    private static readonly (Key Tecla, string Nombre)[] Nombres =
    [
        (Key.Enter, "Intro"), (Key.Delete, "Supr"), (Key.Escape, "Esc"), (Key.Back, "Retroceso"), (Key.Tab, "Tab"), (Key.Space, "Espacio"),
        (Key.Left, "←"), (Key.Right, "→"), (Key.Up, "↑"), (Key.Down, "↓"), (Key.PageUp, "RePág"), (Key.PageDown, "AvPág"),
        (Key.Home, "Inicio"), (Key.End, "Fin"), (Key.Insert, "Insert"), (Key.Pause, "Pausa"), (Key.PrintScreen, "Impr"), (Key.Apps, "Menú"),
        (Key.Oem3, "Ñ"), (Key.OemComma, ","), (Key.OemPeriod, "."), (Key.OemMinus, "-"),
    ];

    /// <summary>Otras formas de escribir una tecla (en inglés o sin tilde) que se aceptan al leer un texto.</summary>
    private static readonly Dictionary<string, Key> Alias = new(StringComparer.OrdinalIgnoreCase)
    {
        ["enter"] = Key.Enter, ["return"] = Key.Enter, ["del"] = Key.Delete, ["delete"] = Key.Delete, ["suprimir"] = Key.Delete,
        ["escape"] = Key.Escape, ["backspace"] = Key.Back, ["space"] = Key.Space, ["left"] = Key.Left, ["right"] = Key.Right,
        ["up"] = Key.Up, ["down"] = Key.Down, ["repag"] = Key.PageUp, ["pgup"] = Key.PageUp, ["pageup"] = Key.PageUp,
        ["avpag"] = Key.PageDown, ["pgdn"] = Key.PageDown, ["pagedown"] = Key.PageDown, ["home"] = Key.Home, ["end"] = Key.End,
        ["ins"] = Key.Insert, ["pause"] = Key.Pause, ["printscreen"] = Key.PrintScreen, ["menu"] = Key.Apps,
    };

    /// <summary>Texto canónico de una combinación, o null si la tecla no tiene nombre (un modificador suelto, una tecla rara).</summary>
    public static string? Texto(Key tecla, ModifierKeys modificadores)
    {
        var nombre = NombreTecla(tecla);
        if (nombre is null) return null;
        var partes = new List<string>(4);
        if (modificadores.HasFlag(ModifierKeys.Windows)) partes.Add("Win");
        if (modificadores.HasFlag(ModifierKeys.Control)) partes.Add("Ctrl");
        if (modificadores.HasFlag(ModifierKeys.Alt)) partes.Add("Alt");
        if (modificadores.HasFlag(ModifierKeys.Shift)) partes.Add("Mayús");
        partes.Add(nombre);
        return string.Join("+", partes);
    }

    /// <summary>Nombre español de la tecla sin modificadores, o null si no tiene.</summary>
    public static string? NombreTecla(Key tecla)
    {
        if (tecla == Key.Return) tecla = Key.Enter;
        if (tecla == Key.Prior) tecla = Key.PageUp;
        if (tecla == Key.Next) tecla = Key.PageDown;
        if (tecla == Key.Snapshot) tecla = Key.PrintScreen;
        if (tecla is >= Key.F1 and <= Key.F24) return "F" + (tecla - Key.F1 + 1).ToString(CultureInfo.InvariantCulture);
        if (tecla is >= Key.A and <= Key.Z) return ((char)('A' + (tecla - Key.A))).ToString();
        if (tecla is >= Key.D0 and <= Key.D9) return ((char)('0' + (tecla - Key.D0))).ToString();
        if (tecla is >= Key.NumPad0 and <= Key.NumPad9) return ((char)('0' + (tecla - Key.NumPad0))).ToString();
        foreach (var (k, n) in Nombres) if (k == tecla) return n;
        return null;
    }

    /// <summary>Lee un texto («ctrl+mayus+f4», «Alt+Up», «Supr») y devuelve la combinación, o null si no se entiende.</summary>
    public static Combinacion? Leer(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        // «Ctrl++» no se usa; el «+» es siempre el separador.
        var partes = t.Split('+').Select(p => p.Trim()).ToList();
        if (partes.Count == 0 || partes.Any(p => p.Length == 0)) return null;
        var mods = ModifierKeys.None;
        Key? tecla = null;
        foreach (var p in partes)
        {
            switch (Plano(p))
            {
                case "ctrl" or "control": mods |= ModifierKeys.Control; continue;
                case "alt": mods |= ModifierKeys.Alt; continue;
                case "mayus" or "shift": mods |= ModifierKeys.Shift; continue;
                case "win" or "windows": mods |= ModifierKeys.Windows; continue;
            }
            if (tecla is not null) return null; // dos teclas sin modificador: no es una combinación
            tecla = TeclaDe(p);
            if (tecla is null) return null;
        }
        return tecla is null ? null : new Combinacion(tecla.Value, mods);
    }

    /// <summary>Texto canónico de un texto escrito de cualquier forma aceptada; vacío si está vacío; null si no se entiende.</summary>
    public static string? Normalizar(string? texto) => string.IsNullOrWhiteSpace(texto) ? "" : Leer(texto)?.Texto;

    /// <summary>
    /// <see cref="KeyGesture"/> de WPF para un texto, o null si está vacío, no se entiende o WPF no lo admite como gesto
    /// (por ejemplo una letra sin Ctrl ni Alt).
    /// </summary>
    public static KeyGesture? Gesto(string? texto)
    {
        if (Leer(texto) is not { } c) return null;
        try { return new KeyGesture(c.Tecla, c.Modificadores, c.Texto ?? ""); }
        catch (NotSupportedException) { return null; }
    }

    /// <summary>Texto canónico de un <see cref="KeyGesture"/> de WPF.</summary>
    public static string? Texto(KeyGesture? gesto) => gesto is null ? null : Texto(gesto.Key, gesto.Modifiers);

    /// <summary>
    /// La combinación de una pulsación: la tecla real aunque venga con Alt (Key.System) o de un editor de idioma, con los modificadores
    /// pulsados. Null si solo se ha pulsado un modificador.
    /// </summary>
    public static Combinacion? DeEvento(KeyEventArgs e, ModifierKeys? modificadores = null)
    {
        var k = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key
        };
        if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None) return null;
        return new Combinacion(k, modificadores ?? Keyboard.Modifiers);
    }

    private static Key? TeclaDe(string p)
    {
        if (p.Length == 1)
        {
            var ch = char.ToUpperInvariant(p[0]);
            if (ch is >= 'A' and <= 'Z') return Key.A + (ch - 'A');
            if (ch is >= '0' and <= '9') return Key.D0 + (ch - '0');
        }
        if (p.Length is 2 or 3 && (p[0] is 'F' or 'f') && int.TryParse(p.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 24)
            return Key.F1 + (n - 1);
        foreach (var (k, nombre) in Nombres)
            if (string.Equals(Plano(nombre), Plano(p), StringComparison.Ordinal) || string.Equals(nombre, p, StringComparison.OrdinalIgnoreCase)) return k;
        return Alias.TryGetValue(Plano(p), out var a) ? a : null;
    }

    /// <summary>Minúsculas sin tildes, para comparar lo que escribe el operador.</summary>
    private static string Plano(string s)
    {
        var d = s.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Normalize(System.Text.NormalizationForm.FormC);
    }
}
