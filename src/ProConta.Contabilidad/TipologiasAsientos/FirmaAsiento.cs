using System.Security.Cryptography;
using System.Text;
using ProConta.Contabilidad.Asientos;
using ProConta.Contabilidad.Centimos;
using ProConta.Contabilidad.Diario;

namespace ProConta.Contabilidad.TipologiasAsientos;

/// <summary>
/// Firma de un asiento (contabilidad/asientos/analisis-por-tipologia-de-asientos 2026-12-04 18:05 y 18:12): el lado y la cuenta de cada
/// apunte, contando cada apunte (dos apuntes a la misma cuenta son dos), en orden fijo (Debe antes que Haber y por cuenta) para que el orden
/// de grabación no cambie la forma. Los apuntes de ajuste de redondeo no cuentan.
/// </summary>
public static class FirmaAsiento
{
    /// <summary>Importe máximo de un apunte a una cuenta de redondeo para tomarlo por ajuste (en los asientos sin TipoApunte).</summary>
    public const decimal LimiteRedondeo = 1.00m;

    /// <summary>Cuentas de redondeo cuando la sociedad no tiene ninguna configurada (la que usa el propietario, 2026-12-04 18:11).</summary>
    public static readonly IReadOnlyList<string> CuentasRedondeoPorDefecto = ["6590001", "7590001"];

    /// <summary>
    /// Subcuentas de IVA que fiscalmente son la misma con la nomenclatura antigua (plan de ContaSol y Parámetros de 2026 hasta el
    /// 2026-12-04) y con la de Compras de ProConta (serie de la actividad + x321 inversión del sujeto pasivo, x421 importación;
    /// compras/factura-compra/contabilizacion 2026-11-13 21:30). Decisión 2026-12-05 16:40: con «Efecto fiscal», la cuenta antigua cuenta
    /// como su equivalente; la ficha sigue enseñando la subcuenta real del apunte. Las intracomunitarias (x121 bienes, x221 servicios) y
    /// los tipos nacionales (x021, x010…) ya tienen el mismo código en los dos programas.
    /// </summary>
    public static readonly IReadOnlyList<EquivalenciaCuentaFiscal> EquivalenciasEfectoFiscal =
    [
        // Plan de ContaSol: «H.P.IVA Soportado Inversión Sujeto Pasivo 21% General»; Parámetros de 2026 hasta el 2026-12-04.
        new("4721021", "4720321", "IVA soportado por inversión del sujeto pasivo al 21 % de la actividad General."),
        // Plan de ContaSol: «H.P.IVA Repercutido Inversión Sujeto Pasivo»; Parámetros de 2026 hasta el 2026-12-04.
        new("4771021", "4770321", "IVA autorrepercutido por inversión del sujeto pasivo al 21 % de la actividad General."),
        // Plan de ContaSol: «H.P.IVA Soportado Bienes Importación General».
        new("4724001", "4720421", "IVA soportado en la importación de bienes de la actividad General."),
        // Parámetros de 2026 (CuentaIVAImportacion) antes de la regla x421.
        new("4724021", "4720421", "IVA soportado en la importación de bienes de la actividad General."),
    ];

    private static readonly Dictionary<string, string> Equivalente = EquivalenciasEfectoFiscal.ToDictionary(e => e.Cuenta, e => e.Equivale, StringComparer.Ordinal);

    /// <summary>
    /// La cuenta de un apunte al nivel de comparación. «Efecto fiscal» (2026-12-05 11:30): las cuentas fiscales del trimestre
    /// (<see cref="ReglasAsiento.EsCuentaFiscalTrimestre"/>) por subcuenta completa, porque ahí van la actividad y el tipo de operación
    /// (4720021 nacional ≠ 4720121 intracomunitario), con las de la nomenclatura antigua pasadas a su equivalente actual
    /// (<see cref="EquivalenciasEfectoFiscal"/>), y el resto solo por su grupo («6···», «4···»). Los demás niveles: 4 cifras, 3 cifras o
    /// 4 cifras con los grupos 2, 6 y 7 por grupo. En «Efecto fiscal» (2026-12-05 17:15), además: en el IVA repercutido (477) la cifra de la
    /// actividad no cuenta («477·021»: la actividad la lleva el libro y la casilla del 303 es la misma), en el soportado (472) sí, porque
    /// decide la deducción; y las retenciones de dividendos de los socios (<paramref name="retencionesSocios"/>) son una sola cuenta.
    /// </summary>
    public static string Cuenta(string cuenta, NivelComparacion nivel, IReadOnlySet<string>? retencionesSocios = null)
    {
        var c = (cuenta ?? "").Trim();
        if (c.Length == 0) return "?";
        return nivel switch
        {
            NivelComparacion.EfectoFiscal => CuentaFiscal(c, retencionesSocios),
            NivelComparacion.TresCifras => c.Length <= 3 ? c : c[..3],
            NivelComparacion.CuatroCifrasConGrupos when c[0] is '2' or '6' or '7' => c[0] + "···",
            _ => c.Length <= 4 ? c : c[..4],
        };
    }

    /// <summary>
    /// Apuntes que no cuentan en la firma: los de tipo AjusteRedondeo y, en los demás, los de una cuenta de redondeo de hasta 1,00 € si el
    /// asiento tiene al menos otros dos apuntes. En los asientos de Céntimos residuales nunca se quitan: allí son el apunte principal.
    /// </summary>
    public static IReadOnlyList<ApunteDiario> ApuntesQueCuentan(AsientoDiario a, IReadOnlySet<string> cuentasRedondeo)
    {
        if (string.Equals(a.MotorPropietario?.Trim(), ServicioCentimos.Motor, StringComparison.Ordinal)) return a.Apuntes;
        var quedan = a.Apuntes.Where(l => !EsAjusteRedondeo(l, cuentasRedondeo)).ToList();
        return quedan.Count >= 2 ? quedan : a.Apuntes;
    }

    /// <summary>True si el apunte es un ajuste de redondeo (por su tipo o por su cuenta e importe).</summary>
    public static bool EsAjusteRedondeo(ApunteDiario l, IReadOnlySet<string> cuentasRedondeo) =>
        l.TipoApunte == (byte)TipoApunte.AjusteRedondeo
        || (cuentasRedondeo.Contains(l.Cuenta.Trim()) && Math.Abs(l.Debe - l.Haber) <= LimiteRedondeo);

    /// <summary>Lado y cuenta de un apunte al nivel de comparación.</summary>
    public static ApunteFirma De(ApunteDiario l, NivelComparacion nivel, IReadOnlySet<string>? retencionesSocios = null) =>
        new(l.Debe != 0m ? 'D' : 'H', Cuenta(l.Cuenta, nivel, retencionesSocios));

    /// <summary>Lado que se pone cuando el Debe y el Haber no cuentan (regla R2).</summary>
    public const char SinLado = '±';

    /// <summary>
    /// Firma del asiento en su orden fijo. En «Efecto fiscal» (2026-12-05 17:15): los apuntes iguales (mismo lado y misma cuenta comparada)
    /// cuentan una vez (R1), y en Bancos, si el asiento no toca ninguna cuenta fiscal, el Debe y el Haber no cuentan (R2). Con
    /// <paramref name="origen"/> null no se aplica R2.
    /// </summary>
    public static IReadOnlyList<ApunteFirma> De(AsientoDiario a, NivelComparacion nivel, IReadOnlySet<string> cuentasRedondeo,
        IReadOnlySet<string>? retencionesSocios = null, string? origen = null)
    {
        var lista = PorApunte(ApuntesQueCuentan(a, cuentasRedondeo), nivel, retencionesSocios, origen);
        return Ordenar(nivel == NivelComparacion.EfectoFiscal ? lista.Distinct() : lista);
    }

    /// <summary>Lado y cuenta de cada apunte, en su orden, con la regla R2 de «Efecto fiscal» (sin quitar repetidos).</summary>
    public static IReadOnlyList<ApunteFirma> PorApunte(IReadOnlyList<ApunteDiario> apuntes, NivelComparacion nivel, IReadOnlySet<string>? retencionesSocios, string? origen)
    {
        var sinLado = nivel == NivelComparacion.EfectoFiscal && origen == OrigenesTipologia.Bancos
            && !apuntes.Any(l => ReglasAsiento.EsCuentaFiscalTrimestre(l.Cuenta));
        return apuntes.Select(l => De(l, nivel, retencionesSocios)).Select(f => sinLado ? f with { Lado = SinLado } : f).ToList();
    }

    /// <summary>Firma de las tipologías de una sola forma (<see cref="Tipologia.UnaForma"/>): todos sus asientos son la misma forma.</summary>
    public static IReadOnlyList<ApunteFirma> FirmaUnica { get; } = [new('·', "una sola forma")];

    private static string CuentaFiscal(string c, IReadOnlySet<string>? retencionesSocios)
    {
        if (!ReglasAsiento.EsCuentaFiscalTrimestre(c)) return c[0] + "···";
        if (retencionesSocios?.Contains(c) == true) return "4751 socios";
        c = Equivalente.GetValueOrDefault(c, c);
        return c.Length == 7 && c.StartsWith("477", StringComparison.Ordinal) ? "477·" + c[4..] : c;
    }

    /// <summary>Orden fijo de la firma: Debe antes que Haber y, en cada lado, por cuenta.</summary>
    public static IReadOnlyList<ApunteFirma> Ordenar(IEnumerable<ApunteFirma> apuntes) =>
        apuntes.OrderBy(x => x.Lado == 'D' ? 0 : 1).ThenBy(x => x.Cuenta, StringComparer.Ordinal).ToList();

    /// <summary>Texto de la firma: «D 6··· · D 4720 · H 4100».</summary>
    public static string Texto(IReadOnlyList<ApunteFirma> firma) => string.Join(" · ", firma.Select(f => f.ToString()));

    /// <summary>
    /// Apuntes de <paramref name="firma"/> que no tiene <paramref name="otra"/>, contando repetidos: con dos «H 7···» frente a uno, el segundo
    /// sale. Devuelve un indicador por posición de <paramref name="firma"/>.
    /// </summary>
    public static IReadOnlyList<bool> Diferentes(IReadOnlyList<ApunteFirma> firma, IReadOnlyList<ApunteFirma> otra, bool sinRepetir = false)
    {
        if (sinRepetir) return firma.Select(f => !otra.Contains(f)).ToList();
        var quedan = otra.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var r = new List<bool>(firma.Count);
        foreach (var f in firma)
        {
            if (quedan.TryGetValue(f, out var n) && n > 0) { quedan[f] = n - 1; r.Add(false); }
            else r.Add(true);
        }
        return r;
    }
}

/// <summary>Clave de una forma: programa, tipología, nivel de comparación y firma (lo que se guarda con su revisión).</summary>
public static class ClaveForma
{
    /// <summary>Texto completo de la clave, legible.</summary>
    public static string Texto(ProgramaAsiento programa, string tipologia, NivelComparacion nivel, string firma) =>
        $"{TextoTipologias.Programa(programa)}|{tipologia}|{TextoTipologias.CodigoNivel(nivel)}|{firma}";

    /// <summary>Huella SHA-256 en hexadecimal (64 caracteres) de la clave: cabe en un índice único aunque la firma sea larga.</summary>
    public static string De(ProgramaAsiento programa, string tipologia, NivelComparacion nivel, string firma) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Texto(programa, tipologia, nivel, firma))));
}

/// <summary>Una subcuenta de IVA de la nomenclatura antigua y la actual que fiscalmente es la misma, con su significado.</summary>
public sealed record EquivalenciaCuentaFiscal(string Cuenta, string Equivale, string Significado);
