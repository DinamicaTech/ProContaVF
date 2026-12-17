using ProConta.Datos.Persistencia;

namespace ProConta.Contabilidad.Cuentas;

/// <summary>Subcuenta de un rol con la descripción vacía en algún ejercicio, y el nombre comercial de su tercero que le corresponde.</summary>
public sealed record SubcuentaSinDescripcion(int IdIdentidadContable, string Codigo, string NombreComercial);

/// <summary>
/// Subcuentas de cliente (430), proveedor (400), acreedor (410) y empleado (465) con la descripción vacía aunque su tercero tiene nombre
/// comercial (contabilidad/cuenta-contable/buscar-por-nombre-comercial 2026-12-17). Pasa si se importa ContaSol después de la migración que
/// puso el nombre comercial, porque el importador escribe la descripción que trae ContaSol, también vacía. No impide nada: Inicio lo avisa
/// en la salud y su botón las rellena; el importador de ContaSol también las rellena al acabar cada ejercicio. Nunca pisa una descripción
/// escrita.
/// </summary>
public static class SubcuentasSinDescripcion
{
    /// <summary>Las subcuentas afectadas de la sociedad (de todas, si es null), una por identidad contable, ordenadas por código.</summary>
    public static async Task<IReadOnlyList<SubcuentaSinDescripcion>> ListarAsync(ISesionDatos s, string? idSociedad = null)
    {
        var esquema = s.LeerEsquema();
        if (!esquema.ExisteTabla("CuentasClientesSociedad") || !esquema.ExisteTabla("CuentasProveedoresSociedad") || !esquema.ExisteTabla("EmpleadosSociedad")
            || !esquema.ExisteColumna("Terceros", "NombreComercial"))
            return [];
        var sociedad = idSociedad is null ? "" : " AND c.IdSociedadEjercicio IN (SELECT IdSociedadEjercicio FROM SociedadesEjercicios WHERE IdSociedad = ?)";
        var condicion = " AND t.NombreComercial IS NOT NULL AND Trim(t.NombreComercial) <> '' AND (c.Descripcion IS NULL OR Trim(c.Descripcion) = '')" + sociedad;
        var r = new Dictionary<int, SubcuentaSinDescripcion>();
        foreach (var sql in new[]
                 {
                     "SELECT x.IdIdentidadContable, c.Codigo, t.NombreComercial FROM ((CuentasClientesSociedad AS x INNER JOIN Clientes AS r ON x.IdCliente = r.IdCliente) " +
                     "INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero) INNER JOIN CuentasContables AS c ON c.IdIdentidadContable = x.IdIdentidadContable " +
                     "WHERE x.Clase = 'CLIENTE'" + condicion,
                     "SELECT x.IdIdentidadContable, c.Codigo, t.NombreComercial FROM ((CuentasProveedoresSociedad AS x INNER JOIN Proveedores AS r ON x.IdProveedor = r.IdProveedor) " +
                     "INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero) INNER JOIN CuentasContables AS c ON c.IdIdentidadContable = x.IdIdentidadContable " +
                     "WHERE x.Clase IN ('PROVEEDOR', 'ACREEDOR')" + condicion,
                     "SELECT x.IdIdentidadContable, c.Codigo, t.NombreComercial FROM ((EmpleadosSociedad AS x INNER JOIN Empleados AS r ON x.IdEmpleado = r.IdEmpleado) " +
                     "INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero) INNER JOIN CuentasContables AS c ON c.IdIdentidadContable = x.IdIdentidadContable " +
                     "WHERE x.IdIdentidadContable IS NOT NULL" + condicion,
                 })
        {
            object?[] parametros = idSociedad is null ? [] : [idSociedad];
            foreach (var f in await s.ConsultarAsync(sql, f => new SubcuentaSinDescripcion(f.Entero("IdIdentidadContable"), (f.Texto("Codigo") ?? "").Trim(),
                         Recortar(f.Texto("NombreComercial"))), parametros))
                r.TryAdd(f.IdIdentidadContable, f);
        }
        return r.Values.OrderBy(x => x.Codigo, StringComparer.Ordinal).ToList();
    }

    /// <summary>Pone el nombre comercial en la descripción vacía de las subcuentas afectadas de la sociedad; devuelve cuántas subcuentas ha rellenado.</summary>
    public static Task<int> CompletarAsync(IBaseDatos bd, string? idSociedad = null, CancellationToken c = default) =>
        bd.EnTransaccionAsync(s => CompletarAsync(s, idSociedad), c);

    /// <summary>Igual que <see cref="CompletarAsync(IBaseDatos, string?, CancellationToken)"/>, en una sesión ya abierta.</summary>
    public static async Task<int> CompletarAsync(ISesionDatos s, string? idSociedad = null)
    {
        var pendientes = await ListarAsync(s, idSociedad);
        foreach (var p in pendientes)
            await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = ? WHERE IdIdentidadContable = ? AND (Descripcion IS NULL OR Trim(Descripcion) = '')",
                p.NombreComercial, p.IdIdentidadContable);
        return pendientes.Count;
    }

    private static string Recortar(string? texto)
    {
        var t = (texto ?? "").Trim();
        return t.Length <= ReglasCuenta.LongitudMaximaDescripcion ? t : t[..ReglasCuenta.LongitudMaximaDescripcion];
    }
}
