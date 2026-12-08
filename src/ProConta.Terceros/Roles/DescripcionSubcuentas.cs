using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;

namespace ProConta.Terceros.Roles;

/// <summary>
/// Nombre comercial del tercero en la descripción de las subcuentas de sus roles (contabilidad/cuenta-contable/buscar-por-nombre-comercial
/// 2026-12-07): el buscador de subcuentas ya busca en la descripción, así que un proveedor se encuentra por su nombre comercial aunque la
/// razón social no se parezca. Vale para las cuentas de cliente (430), proveedor (400), acreedor (410) y empleado (465); no para la de
/// retención ni las del socio. La descripción no sale en apuntes ni libros. Nunca se pisa una descripción escrita a mano: solo se rellena
/// la vacía y se cambia la que coincide con el nombre comercial anterior.
/// </summary>
public static class DescripcionSubcuentas
{
    /// <summary>¿Lleva la subcuenta de esa clase el nombre comercial del tercero en su descripción?</summary>
    public static bool Aplica(ClaseCuentaRol clase) =>
        clase is ClaseCuentaRol.Cliente or ClaseCuentaRol.Proveedor or ClaseCuentaRol.Acreedor or ClaseCuentaRol.Empleado;

    /// <summary>El nombre comercial limpio y recortado a lo que admite la descripción, o null si no tiene.</summary>
    public static string? Texto(string? nombreComercial)
    {
        var t = (nombreComercial ?? "").Trim();
        if (t.Length == 0) return null;
        return t.Length <= ReglasCuenta.LongitudMaximaDescripcion ? t : t[..ReglasCuenta.LongitudMaximaDescripcion];
    }

    /// <summary>
    /// Tras asignar una subcuenta a un rol: si el tercero tiene nombre comercial, lo pone como descripción de la subcuenta en los
    /// ejercicios donde la tiene vacía.
    /// </summary>
    internal static async Task CompletarAsync(ISesionDatos s, ClaseCuentaRol clase, int idRol, int idIdentidadContable)
    {
        if (!Aplica(clase)) return;
        var sql = clase switch
        {
            ClaseCuentaRol.Cliente => "SELECT t.NombreComercial FROM Clientes AS r INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero WHERE r.IdCliente = ?",
            ClaseCuentaRol.Empleado => "SELECT t.NombreComercial FROM Empleados AS r INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero WHERE r.IdEmpleado = ?",
            _ => "SELECT t.NombreComercial FROM Proveedores AS r INNER JOIN Terceros AS t ON r.IdTercero = t.IdTercero WHERE r.IdProveedor = ?",
        };
        if (Texto(await s.ConsultarPrimeroAsync(sql, f => f.Texto("NombreComercial"), idRol)) is not { } texto) return;
        await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = ? WHERE IdIdentidadContable = ? AND (Descripcion IS NULL OR Trim(Descripcion) = '')",
            texto, idIdentidadContable);
    }

    /// <summary>
    /// Al guardar la ficha con otro nombre comercial: en las subcuentas de sus roles, la descripción vacía o igual al nombre comercial
    /// anterior pasa a ser el nuevo (o se vacía si se ha quitado). Las descripciones distintas, escritas a mano, se quedan como están.
    /// </summary>
    internal static async Task ActualizarTerceroAsync(ISesionDatos s, int idTercero, string? anterior, string? nuevo)
    {
        var antes = Texto(anterior);
        var ahora = Texto(nuevo);
        if (string.Equals(antes, ahora, StringComparison.Ordinal)) return;
        foreach (var identidad in await IdentidadesAsync(s, idTercero))
        {
            if (ahora is not null)
            {
                if (antes is null)
                    await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = ? WHERE IdIdentidadContable = ? AND (Descripcion IS NULL OR Trim(Descripcion) = '')",
                        ahora, identidad);
                else
                    await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = ? WHERE IdIdentidadContable = ? AND (Descripcion IS NULL OR Trim(Descripcion) = '' OR Trim(Descripcion) = ?)",
                        ahora, identidad, antes);
            }
            else
                await s.EjecutarAsync("UPDATE CuentasContables SET Descripcion = NULL WHERE IdIdentidadContable = ? AND Trim(Descripcion) = ?", identidad, antes);
        }
    }

    /// <summary>Identidades contables de las cuentas de cliente, proveedor, acreedor y empleado del tercero, en todas las sociedades.</summary>
    private static async Task<IReadOnlyList<int>> IdentidadesAsync(ISesionDatos s, int idTercero)
    {
        var r = new HashSet<int>();
        foreach (var sql in new[]
                 {
                     "SELECT x.IdIdentidadContable FROM CuentasClientesSociedad AS x INNER JOIN Clientes AS r ON x.IdCliente = r.IdCliente WHERE r.IdTercero = ? AND x.Clase = 'CLIENTE'",
                     "SELECT x.IdIdentidadContable FROM CuentasProveedoresSociedad AS x INNER JOIN Proveedores AS r ON x.IdProveedor = r.IdProveedor WHERE r.IdTercero = ? AND x.Clase IN ('PROVEEDOR', 'ACREEDOR')",
                     "SELECT x.IdIdentidadContable FROM EmpleadosSociedad AS x INNER JOIN Empleados AS r ON x.IdEmpleado = r.IdEmpleado WHERE r.IdTercero = ? AND x.IdIdentidadContable IS NOT NULL",
                 })
            foreach (var id in await s.ConsultarAsync(sql, f => f.Entero("IdIdentidadContable"), idTercero))
                r.Add(id);
        return r.ToList();
    }
}
