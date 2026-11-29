using System.Globalization;
using ProConta.Contabilidad.Asientos;

namespace ProConta.Contabilidad.Mayor;

/// <summary>Qué subcuenta de las filas del Mayor se cambia: la de la cuenta del Mayor o la de la contrapartida.</summary>
public enum LadoCambioSubcuenta { Mayor, Contrapartida }

/// <summary>
/// Un lado del paso previo de «Cambiar la subcuenta…» (contabilidad/mayor 2026-11-28 20:30): el texto con la primera subcuenta y
/// «y N más», la explicación, si se puede elegir y los apuntes que cambiaría.
/// </summary>
public sealed record OpcionLadoSubcuenta(LadoCambioSubcuenta Lado, string Texto, string Detalle, bool Activa, IReadOnlyList<int> IdsApunte, int FilasQueNoCambian);

/// <summary>Calcula los dos lados del paso previo de «Cambiar la subcuenta…» del Mayor a partir de las filas seleccionadas.</summary>
public static class LadosCambioSubcuenta
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-ES");

    public const string MotivoBancoAutomatico = "Hay apuntes de banco (572) de asientos automáticos: su cuenta y su importe los fija el movimiento del banco y no se cambian a mano.";

    public static IReadOnlyList<OpcionLadoSubcuenta> De(IReadOnlyList<FilaMayor> filas) => [Mayor(filas), Contrapartida(filas)];

    private static OpcionLadoSubcuenta Mayor(IReadOnlyList<FilaMayor> filas)
    {
        var ids = filas.SelectMany(f => f.IdsApunte).Distinct().ToList();
        var texto = Resumen(filas.Select(f => (f.Cuenta, f.NombreCuenta)), "la del Mayor");
        if (filas.Any(f => f.EsAutomatico && ReglasAsiento.EsCuentaBanco(f.Cuenta)))
            return new(LadoCambioSubcuenta.Mayor, texto, MotivoBancoAutomatico, false, [], filas.Count);
        return new(LadoCambioSubcuenta.Mayor, texto, $"Cambia {Plural(ids.Count, "apunte", "apuntes")} de la cuenta que estás viendo en el Mayor.", ids.Count > 0, ids, 0);
    }

    private static OpcionLadoSubcuenta Contrapartida(IReadOnlyList<FilaMayor> filas)
    {
        var con = filas.Where(f => f.IdsApunteContrapartida.Count > 0).ToList();
        var sin = filas.Count - con.Count;
        if (con.Count == 0)
            return new(LadoCambioSubcuenta.Contrapartida, "La contrapartida",
                (filas.Count == 1 ? "Esta fila no tiene" : "Ninguna fila tiene") + " una contrapartida única (el asiento lleva varias cuentas al otro lado): ábrela con «Ver asiento» y cambia la línea que quieras desde el Diario.",
                false, [], filas.Count);
        var texto = Resumen(con.Select(f => (f.Contrapartida, f.NombreContrapartida)), "la contrapartida");
        if (con.Any(f => f.EsAutomatico && ReglasAsiento.EsCuentaBanco(f.Contrapartida)))
            return new(LadoCambioSubcuenta.Contrapartida, texto, MotivoBancoAutomatico, false, [], filas.Count);
        var ids = con.SelectMany(f => f.IdsApunteContrapartida).Distinct().ToList();
        var detalle = $"Cambia la línea de la contrapartida en {Plural(con.Count, "fila", "filas")} ({Plural(ids.Count, "apunte", "apuntes")}).";
        if (sin > 0) detalle += $" {Plural(sin, "fila tiene", "filas tienen")} varias cuentas al otro lado y no se {(sin == 1 ? "cambia" : "cambian")}.";
        if (con.Select(f => f.Contrapartida).Distinct().Count() > 1) detalle += " Todas pasan a la misma subcuenta nueva.";
        return new(LadoCambioSubcuenta.Contrapartida, texto, detalle, true, ids, sin);
    }

    /// <summary>La primera subcuenta con su nombre y, si hay más distintas, «y N más».</summary>
    private static string Resumen(IEnumerable<(string Codigo, string Nombre)> cuentas, string papel)
    {
        var distintas = cuentas.DistinctBy(c => c.Codigo.Trim()).ToList();
        if (distintas.Count == 0) return papel;
        var primera = distintas[0].Nombre.Length > 0 ? $"{distintas[0].Codigo.Trim()} {distintas[0].Nombre}" : distintas[0].Codigo.Trim();
        return distintas.Count > 1 ? $"{primera} y {distintas.Count - 1} más · {papel}" : $"{primera} · {papel}";
    }

    private static string Plural(int n, string uno, string varios) => $"{n.ToString("#,##0", Cultura)} {(n == 1 ? uno : varios)}";
}
