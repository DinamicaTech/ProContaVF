using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;

namespace ProConta.Activos.Gestion;

/// <summary>Saldo, saldo medio y rentabilidad de las cuentas corrientes (activos/cuentas-corrientes 2026-11-28 21:50).</summary>
public sealed partial class ServicioActivos
{
    /// <summary>Los indicadores de saldo de una cuenta corriente en el ejercicio de trabajo; null si no es una cuenta corriente o no tiene la subcuenta del banco.</summary>
    public async Task<SaldoCuentaCorriente?> SaldoCuentaCorrienteAsync(ContextoSociedadEjercicio ctx, int idActivo)
    {
        var r = await _bd.EjecutarAsync(async s =>
        {
            await CategoriasAsync(s);
            var activos = await s.ConsultarAsync(SelectActivos + "WHERE a.IdActivo = ? AND a.IdSociedad = ?", LeerActivo, idActivo, ctx.IdSociedad);
            var enlaces = await EnlacesAsync(s, ctx.IdSociedad, idActivo);
            var (_, codigoDe) = await CuentasEjercicioAsync(s, ctx.IdSociedadEjercicio);
            return await SaldosCuentasCorrientesAsync(s, ctx, activos, enlaces, codigoDe);
        });
        return r.GetValueOrDefault(idActivo);
    }

    /// <summary>
    /// Por cada cuenta corriente propia de la lista, los indicadores de su subcuenta del banco (las del rol «Valor del bien»; con varias, se suman y se
    /// enseña la primera). Las que no tienen esa subcuenta en el ejercicio no salen.
    /// </summary>
    private static async Task<Dictionary<int, SaldoCuentaCorriente>> SaldosCuentasCorrientesAsync(ISesionDatos s, ContextoSociedadEjercicio ctx,
        IReadOnlyList<FilaActivo> activos, IReadOnlyList<EnlaceSubcuenta> enlaces, IReadOnlyDictionary<int, string> codigoDe)
    {
        var r = new Dictionary<int, SaldoCuentaCorriente>();
        foreach (var a in activos.Where(a => !a.Ajeno && TiposActivoPgc.EsCuentaCorriente(a.CodigoTipo)))
        {
            var cuentas = enlaces.Where(e => e.IdActivo == a.Id && e.Rol == RolesSubcuentaActivo.Activo)
                .Select(e => codigoDe.GetValueOrDefault(e.IdIdentidad)).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (cuentas.Count == 0) continue;
            var movimientos = new List<(DateTime, decimal)>();
            foreach (var cuenta in cuentas)
                movimientos.AddRange(await s.ConsultarAsync(
                    "SELECT a.FechaContable, p.ImporteDebe, p.ImporteHaber FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento " +
                    $"WHERE a.IdSociedadEjercicio = ? AND a.EstadoAsiento = 1 AND a.TipoAsiento <> {TipoRegularizacion} AND a.TipoAsiento <> {TipoCierre} AND p.CuentaContable = ?",
                    f => (f.Fecha("FechaContable"), (f.DecimalNulo("ImporteDebe") ?? 0m) - (f.DecimalNulo("ImporteHaber") ?? 0m)), ctx.IdSociedadEjercicio, cuenta));
            r[a.Id] = SaldoCuentaCorriente.Calcular(cuentas[0], ctx.Ejercicio, movimientos, a.Compra, DateTime.Today);
        }
        return r;
    }
}
