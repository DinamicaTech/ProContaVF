using System.Text.RegularExpressions;
using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Pruebas.Access;

namespace ProConta.Contabilidad.Tests;

/// <summary>
/// Guardián de la project rule «Campos de subcuenta» (2026-12-03 07:49): recorre el esquema de la BD de pruebas (la maestra con todas las migraciones)
/// y falla si una columna que puede guardar una subcuenta no está ni en la propagación del plan de cuentas ni en sus excluidas con motivo
/// (<see cref="MantenimientoPlanCuentasAccess"/>). Así, una tabla nueva con una subcuenta no se queda fuera al cambiar el código o fusionar.
/// </summary>
[Trait("Categoria", "Access")]
[Trait("Area", "Contabilidad")]
public sealed partial class PropagacionSubcuentasTests
{
    private static readonly string[] TablasDeCuentas = ["IdentidadesContables", "CuentasContables"];

    /// <summary>Columnas de texto cuyo nombre sugiere una subcuenta (ConceptoGasto y FormulaCuenta incluidas).</summary>
    [GeneratedRegex("Cuenta|Subcuenta|Gasto", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NombreDeSubcuenta();

    private static bool EsTexto(ColumnaFisica c) =>
        c.Tipo.StartsWith("TEXT", StringComparison.OrdinalIgnoreCase) || c.Tipo.StartsWith("LONGTEXT", StringComparison.OrdinalIgnoreCase) ||
        c.Tipo.StartsWith("MEMO", StringComparison.OrdinalIgnoreCase) || c.Tipo.StartsWith("VARCHAR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Columnas candidatas: con relación a IdentidadesContables o CuentasContables, IdIdentidad*/IdCuenta*, o de texto con Cuenta, Subcuenta o Gasto en el nombre.</summary>
    internal static IReadOnlyList<(string Tabla, string Columna, string Por)> Candidatas(EsquemaFisico esquema)
    {
        var r = new List<(string, string, string)>();
        foreach (var t in esquema.Tablas.Where(t => !t.EsVinculada && !t.Nombre.StartsWith("MSys", StringComparison.OrdinalIgnoreCase) && !t.Nombre.StartsWith('~')))
        {
            var conRelacion = t.Relaciones.Where(rel => TablasDeCuentas.Contains(rel.TablaReferenciada, StringComparer.OrdinalIgnoreCase))
                .SelectMany(rel => rel.Columnas).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in t.Columnas)
            {
                string? por = conRelacion.Contains(c.Nombre) ? "tiene una relación con IdentidadesContables o CuentasContables"
                    : c.Nombre.StartsWith("IdIdentidad", StringComparison.OrdinalIgnoreCase) || c.Nombre.StartsWith("IdCuenta", StringComparison.OrdinalIgnoreCase)
                        ? "se llama IdIdentidad… o IdCuenta…"
                    : EsTexto(c) && NombreDeSubcuenta().IsMatch(c.Nombre) ? "es de texto y su nombre lleva Cuenta, Subcuenta o Gasto"
                    : null;
                if (por is not null) r.Add((t.Nombre, c.Nombre, por));
            }
        }
        return r;
    }

    private static HashSet<(string, string)> Clasificadas() =>
        MantenimientoPlanCuentasAccess.ColumnasPropagadas()
            .Concat(MantenimientoPlanCuentasAccess.Excluidas.Select(e => (e.Tabla, e.Columna)))
            .Select(c => (c.Tabla.ToUpperInvariant(), c.Columna.ToUpperInvariant())).ToHashSet();

    [Fact]
    public async Task TodaColumnaQuePuedeGuardarUnaSubcuentaEstaEnLaPropagacionOEnLasExcluidas()
    {
        using var copia = BdPruebas.Nueva();
        var esquema = await copia.Bd().EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        var clasificadas = Clasificadas();
        var sinClasificar = Candidatas(esquema).Where(c => !clasificadas.Contains((c.Tabla.ToUpperInvariant(), c.Columna.ToUpperInvariant()))).ToList();
        Assert.True(sinClasificar.Count == 0,
            "Columnas que pueden guardar una subcuenta y no están en la propagación del plan de cuentas (project rule «Campos de subcuenta»):" + Environment.NewLine +
            string.Join(Environment.NewLine, sinClasificar.Select(c => $"  {c.Tabla}.{c.Columna} ({c.Por})")) + Environment.NewLine +
            "Añade cada una a una lista de propagación de MantenimientoPlanCuentasAccess (CodigoPorEjercicio, CodigoPorSociedad, PorIdentidad, " +
            "PorCuentaDeEjercicio, CodigoEnFormulas o PropagacionAparte), para que cambiar el código o fusionar la actualice, " +
            "o a MantenimientoPlanCuentasAccess.Excluidas con el motivo por el que no se cambia.");
    }

    [Fact]
    public async Task LasListasSoloNombranColumnasQueExisten()
    {
        using var copia = BdPruebas.Nueva();
        var esquema = await copia.Bd().EjecutarAsync(s => Task.FromResult(s.LeerEsquema()));
        var inexistentes = MantenimientoPlanCuentasAccess.ColumnasPropagadas()
            .Concat(MantenimientoPlanCuentasAccess.Excluidas.Select(e => (e.Tabla, e.Columna)))
            .Where(c => !esquema.ExisteColumna(c.Item1, c.Item2)).ToList();
        Assert.True(inexistentes.Count == 0, "Columnas de las listas del plan de cuentas que no existen en el esquema: " +
            string.Join(", ", inexistentes.Select(c => $"{c.Item1}.{c.Item2}")));
    }

    [Fact]
    public void CadaExcluidaTieneSuMotivoYNoEstaTambienEnLaPropagacion()
    {
        var propagadas = MantenimientoPlanCuentasAccess.ColumnasPropagadas().ToHashSet();
        Assert.All(MantenimientoPlanCuentasAccess.Excluidas, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Motivo), $"{e.Tabla}.{e.Columna} no dice por qué no se cambia");
            Assert.DoesNotContain((e.Tabla, e.Columna), propagadas);
        });
    }
}
