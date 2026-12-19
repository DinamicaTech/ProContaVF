using System.Globalization;
using System.Text;
using ProConta.Informes.Excel;

namespace ProConta.Inicio.Salud;

/// <summary>
/// Controles del informe para la gestoría en la salud de Inicio (pantalla-de-inicio 2026-12-13 14:20, a petición del propietario):
/// ejecuta los mismos controles de la hoja «Controles» (<see cref="ControlesGestoria"/>) sobre el trimestre que propone el informe
/// (el último terminado del ejercicio de trabajo) y saca como aviso cada uno que no está «OK», con su nota. Así las incidencias se
/// ven sin generar el informe, y el informe y la pantalla dicen siempre lo mismo. No repite los que la salud ya revisa igual: libros
/// de IVA frente a las 472 y 477 y amortizaciones.
/// </summary>
public sealed class RevisionControlesGestoria : IRevisionSalud
{
    public const string Prefijo = "gestoria-";
    public string Clave => "controles-gestoria";
    public string Nombre => "Controles del informe para la gestoría";
    public string Nodo => "informes/informe-gestoria";

    /// <summary>Controles que la salud ya revisa con su propia pieza (no se duplican).</summary>
    public static bool YaEnLaSalud(string nombre) =>
        nombre.StartsWith("Libro de IVA repercutido frente a las 477", StringComparison.Ordinal)
        || nombre.StartsWith("Libro de IVA soportado frente a las 472", StringComparison.Ordinal)
        || nombre.StartsWith("Amortizaciones contabilizadas", StringComparison.Ordinal);

    public async Task<HallazgosSalud> RevisarAsync(IFuenteSalud fuente, ContextoSalud ctx, CancellationToken c)
    {
        var trimestre = InformeGestoria.TrimestrePropuesto(ctx.Ejercicio.Ejercicio, ctx.Hoy);
        var controles = await fuente.ControlesGestoriaAsync(ctx, trimestre, c);
        return Evaluar(controles, ctx.Ejercicio.Ejercicio, trimestre);
    }

    /// <summary>
    /// El control del pasivo corriente con saldo deudor, solo con las subcuentas que siguen deudoras al corte de Inicio (hoy en el ejercicio en
    /// curso): las que eran deudoras a fin de trimestre y hoy están cuadradas, normalmente porque su factura entró después, ya no se pueden
    /// corregir en ese trimestre. El informe del trimestre sigue enseñándolas todas (informes/informe-gestoria/pasivo-deudor-en-inicio).
    /// </summary>
    /// <param name="saldosAlCorte">Saldo de cada cuenta al corte, debe menos haber (deudor en positivo).</param>
    public static IReadOnlyList<ControlInforme> PasivoDeudorAlCorte(IReadOnlyList<ControlInforme> controles, IReadOnlyList<ControlesGestoria.SubcuentaDeudora> deudoras,
        IReadOnlyDictionary<string, decimal> saldosAlCorte, DateTime corte, int trimestre)
    {
        var siguen = deudoras.Where(d => d.Codigo.Length > 0 && saldosAlCorte.GetValueOrDefault(d.Codigo) > 0m)
            .Select(d => d with { Saldo = -saldosAlCorte[d.Codigo] })
            .OrderBy(d => d.Saldo).ThenBy(d => d.Subcuenta, StringComparer.Ordinal).ToList();
        if (siguen.Count == deudoras.Count && siguen.Sum(d => d.Saldo) == deudoras.Sum(d => d.Saldo)) return controles;
        var cuadradas = deudoras.Count - siguen.Count;
        var previo = $"A fin del {trimestre}T eran deudoras {deudoras.Count}; al {corte.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} siguen {siguen.Count}" +
                     (cuadradas > 0 ? $" y {cuadradas} ya están cuadradas (normalmente porque su factura entró después del trimestre; el informe del {trimestre}T las enseña todas). " : ". ") +
                     (siguen.Count > 0 ? "Saldos de hoy: " : "");
        return controles.Select(x => x.Nombre == ControlesGestoria.NombrePasivoDeudor ? ControlesGestoria.ControlPasivoDeudor(siguen, previo, conHoja: false) : x).ToList();
    }

    public static HallazgosSalud Evaluar(IReadOnlyList<ControlInforme>? controles, int ejercicio, int trimestre)
    {
        if (controles is null) return HallazgosSalud.Nada;
        var periodo = $"{trimestre}T de {ejercicio}";
        var destino = new DestinoSalud(PantallaSalud.InformeGestoria, $"Informes › Informe para la gestoría ({periodo})",
            Periodo: trimestre.ToString(CultureInfo.InvariantCulture));
        var propios = controles.Where(x => !YaEnLaSalud(x.Nombre)).ToList();
        var fallan = propios.Where(x => x.Estado != EstadoControl.OK).ToList();
        if (fallan.Count == 0)
            return propios.Count == 0 ? HallazgosSalud.Nada
                : HallazgosSalud.Correcta($"Los controles del informe para la gestoría del {periodo} están bien", "informes/informe-gestoria");
        var elementos = fallan.Select(x => new ElementoSalud(Prefijo + ClaveDe(x.Nombre), TipoSalud.Aviso,
                x.Estado == EstadoControl.Revisar ? GravedadSalud.Atencion : GravedadSalud.Aviso,
                x.Nombre, Explicacion(x), null, x.Subcuentas is { Count: > 0 } sub ? destino with { Cuentas = sub } : destino, "informes/informe-gestoria",
                $"Control de la hoja «Controles» del informe para la gestoría del {periodo} (el trimestre que propone el informe: el último terminado), con estado «{x.Estado}».",
                x.Nota + " El aviso desaparece cuando el control queda en «OK».")
            { Cantidad = x.EsImporte ? 1 : (int)Math.Min(int.MaxValue, Math.Abs(x.Valor)), Importe = x.EsImporte ? x.Diferencia ?? x.Valor : null })
            .ToArray();
        return HallazgosSalud.De(elementos);
    }

    private static string Explicacion(ControlInforme x)
    {
        string Cifra(decimal v) => x.EsImporte ? CalendarioFiscal.Imp(v) : v.ToString("#,##0", CultureInfo.GetCultureInfo("es-ES"));
        var partes = new List<string> { $"Valor {Cifra(x.Valor)}" };
        if (x.Referencia is decimal r) partes.Add($"referencia {Cifra(r)}");
        if (x.Diferencia is decimal d && d != 0m) partes.Add($"diferencia {Cifra(d)}");
        return string.Join(", ", partes) + ".";
    }

    /// <summary>Clave estable del control a partir de su nombre (para la tendencia «desde el lunes»).</summary>
    public static string ClaveDe(string nombre)
    {
        var sb = new StringBuilder();
        foreach (var ch in nombre.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }
}
