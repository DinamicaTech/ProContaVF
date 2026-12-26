using ProConta.Contabilidad.Cuentas;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Terceros.Roles;

/// <summary>Roles de una identidad, con sus IDs funcionales (null si no tiene ese rol).</summary>
public sealed record RolesTercero(int IdTercero, int? IdCliente, int? IdProveedor, IReadOnlyList<int> IdsContacto)
{
    public bool EsCliente => IdCliente is not null;
    public bool EsProveedor => IdProveedor is not null;
    public bool EsContacto => IdsContacto.Count > 0;
}

/// <summary>Rol Cliente en la ficha (tabla Clientes).</summary>
public sealed class RolCliente
{
    public int? IdCliente { get; internal set; }
    public bool Activo { get; set; } = true;
    public string? Notas { get; set; }
    /// <summary>IBAN del cliente para los recibos domiciliados, sin espacios (facturacion/factura-venta 2026-11-13 12:13).</summary>
    public string? Iban { get; set; }

    /// <summary>
    /// Titular de la cuenta cuando no es el propio cliente (Clientes.IdTerceroTitularIban, terceros/roles 2026-12-26): los mandatos SEPA y
    /// los recibos van a su nombre. Null, el titular es el cliente.
    /// </summary>
    public int? IdTerceroTitularIban { get; set; }

    /// <summary>Nombre del titular para mostrarlo en la ficha (se lee con el rol; no se guarda).</summary>
    public string? NombreTitularIban { get; set; }
    internal RolCliente Clonar() => (RolCliente)MemberwiseClone();
}

/// <summary>
/// Periodicidad de las facturas de un proveedor (Proveedores.PeriodicidadFacturas, compras/facturas-recurrentes-pendientes 2026-11-23 18:55).
/// Sin valor (null) es «Automática»: Compras la deduce de sus facturas.
/// </summary>
public enum PeriodicidadFacturas : byte
{
    /// <summary>No se controla: el proveedor nunca sale en Facturas recurrentes pendientes.</summary>
    NoControlar = 0,
    Mensual = 1,
    Bimestral = 2,
    Trimestral = 3,
}

/// <summary>Rol Proveedor en la ficha (tabla Proveedores).</summary>
public sealed class RolProveedor
{
    public int? IdProveedor { get; internal set; }
    public bool Activo { get; set; } = true;
    public string? Notas { get; set; }

    /// <summary>«Facturas periódicas» de la ficha: null, automática; vale igual para todas las sociedades.</summary>
    public PeriodicidadFacturas? PeriodicidadFacturas { get; set; }
    internal RolProveedor Clonar() => (RolProveedor)MemberwiseClone();
}

/// <summary>Rol Contacto (persona de contacto) en la ficha (tabla Contactos).</summary>
public sealed class RolContacto
{
    public int? IdContacto { get; internal set; }
    public bool Activo { get; set; } = true;
    public string? Cargo { get; set; }
    public string? Departamento { get; set; }
    public string? Notas { get; set; }
    internal RolContacto Clonar() => (RolContacto)MemberwiseClone();
}

/// <summary>
/// Rol Empleado en la sociedad de trabajo (tablas Empleados y EmpleadosSociedad, nominas 2026-11-13): código del trabajador en la
/// gestoría y, en <see cref="CuentasRolesFicha.Empleado"/>, su cuenta 465. Desactivarlo lo deja «de baja» en la sociedad (sus nóminas
/// se conservan y se le sigue reconociendo por el código, para finiquitos y atrasos).
/// </summary>
public sealed class RolEmpleado(string idSociedad)
{
    public string IdSociedad { get; } = idSociedad;
    public int? IdEmpleado { get; internal set; }
    public bool Activo { get; set; } = true;
    public string? CodigoTrabajador { get; set; }
    /// <summary>Es administrador de la sociedad (contabilidad/procesos/aplicacion-resultado 2026-11-17): sale en el acta del reparto de dividendos.</summary>
    public bool Administrador { get; set; }
    /// <summary>Cargo del administrador; vacío, «Administrador único».</summary>
    public string? CargoAdministrador { get; set; }
    /// <summary>Datos de la persona para el acta (tabla Empleados, comunes a todas las sociedades).</summary>
    public string? Nacionalidad { get; set; }
    public string? Profesion { get; set; }
    /// <summary>Estado civil y régimen económico, como sale en el acta (por ejemplo «casado en régimen de separación de bienes»).</summary>
    public string? EstadoCivil { get; set; }
    internal RolEmpleado Clonar() => (RolEmpleado)MemberwiseClone();
}

/// <summary>
/// Rol Socio en la sociedad de trabajo (tablas Socios y SociosSociedad, contabilidad/procesos/aplicacion-resultado 2026-11-16 17:55): su % de
/// participación vigente (sin fechas: los cambios quedan en el historial de la ficha) y, en <see cref="CuentasRolesFicha.Dividendos"/> y
/// <see cref="CuentasRolesFicha.RetencionDividendos"/>, sus subcuentas 526 y 4751. Quitarlo deja la fila de la sociedad inactiva.
/// </summary>
public sealed class RolSocio(string idSociedad)
{
    public string IdSociedad { get; } = idSociedad;
    public int? IdSocio { get; internal set; }
    public bool Activo { get; set; } = true;
    /// <summary>Participación en el capital, en porcentaje (50 = 50 %); null sin indicar.</summary>
    public decimal? Participacion { get; set; }
    /// <summary>Número de participaciones sociales (para el acta del reparto de dividendos).</summary>
    public int? Participaciones { get; set; }
    /// <summary>Numeración de sus participaciones, en texto (por ejemplo «Del 951 al 1.950, ambos inclusive»).</summary>
    public string? NumeracionParticipaciones { get; set; }
    /// <summary>Cargo en la junta: <see cref="CargosJunta.Presidente"/>, <see cref="CargosJunta.Secretario"/> o null.</summary>
    public string? CargoJunta { get; set; }
    internal RolSocio Clonar() => (RolSocio)MemberwiseClone();
}

/// <summary>Cargos de un socio en la junta general (columna SociosSociedad.CargoJunta).</summary>
public static class CargosJunta
{
    public const string Presidente = "PRESIDENTE";
    public const string Secretario = "SECRETARIO";

    /// <summary>El valor guardado normalizado (PRESIDENTE, SECRETARIO o null).</summary>
    public static string? Normalizar(string? cargo) => (cargo ?? "").Trim().ToUpperInvariant() switch
    {
        Presidente => Presidente,
        Secretario => Secretario,
        _ => null,
    };
}

/// <summary>
/// Roles de la ficha. Null en un rol significa que el tercero nunca lo ha tenido y guardar no lo toca; para darlo
/// se crea con Activo = true y para quitarlo se pone Activo = false (la fila se conserva).
/// </summary>
public sealed class RolesFicha
{
    public RolCliente? Cliente { get; set; }
    public RolProveedor? Proveedor { get; set; }
    public RolContacto? Contacto { get; set; }
    /// <summary>Rol Empleado en la sociedad de trabajo; lo carga la ficha con las cuentas de la sociedad (null: nunca lo ha tenido allí).</summary>
    public RolEmpleado? Empleado { get; set; }
    /// <summary>Rol Socio en la sociedad de trabajo; lo carga la ficha (null: nunca lo ha tenido allí).</summary>
    public RolSocio? Socio { get; set; }

    public bool EsCliente => Cliente is { Activo: true };
    public bool EsProveedor => Proveedor is { Activo: true };
    public bool EsContacto => Contacto is { Activo: true };
    public bool EsEmpleado => Empleado is { Activo: true };
    public bool EsSocio => Socio is { Activo: true };

    internal void CopiarDe(RolesFicha otro)
    {
        Cliente = otro.Cliente?.Clonar();
        Proveedor = otro.Proveedor?.Clonar();
        Contacto = otro.Contacto?.Clonar();
        Empleado = otro.Empleado?.Clonar();
        Socio = otro.Socio?.Clonar();
    }
}

/// <summary>
/// Cuenta de un rol (terceros/roles 2026-11-01 09:52): el cliente tiene la suya y la de retención (2026-11-01 16:18);
/// el proveedor, la de proveedor y la de acreedor.
/// </summary>
public enum ClaseCuentaRol
{
    Cliente,
    Proveedor,
    Acreedor,
    Retencion,
    /// <summary>Cuenta 465 del empleado (remuneraciones pendientes), en EmpleadosSociedad.</summary>
    Empleado,
    /// <summary>Subcuenta 526 del socio (dividendo activo a pagar), en SociosSociedad.</summary>
    Dividendos,
    /// <summary>Subcuenta 4751 del socio (retención de dividendos), en SociosSociedad.</summary>
    RetencionDividendos
}

/// <summary>
/// Cuentas de los roles de la ficha en una sociedad, como identidades contables (null: sin cuenta). La cuenta vale
/// para todos los ejercicios de la sociedad: en cada uno se usa la cuenta de esa identidad.
/// </summary>
public sealed class CuentasRolesFicha(string idSociedad)
{
    public string IdSociedad { get; } = idSociedad;
    public int? Cliente { get; set; }
    public int? Proveedor { get; set; }
    public int? Acreedor { get; set; }
    public int? Retencion { get; set; }
    public int? Empleado { get; set; }
    public int? Dividendos { get; set; }
    public int? RetencionDividendos { get; set; }

    /// <summary>
    /// Forma de pago por defecto del cliente en la sociedad (CuentasClientesSociedad.IdFormaPagoDefecto de la fila CLIENTE, terceros/roles
    /// 2026-12-02 08:47): solo cambia a mano en la ficha; facturación la propone antes que la de la última factura y la del ejercicio.
    /// </summary>
    public byte? FormaPagoCliente { get; set; }

    /// <summary>Día de pago por defecto del cliente en la sociedad (1 a 31; CuentasClientesSociedad.DiaPagoDefecto de la fila CLIENTE).</summary>
    public byte? DiaPagoCliente { get; set; }

    public int? De(ClaseCuentaRol clase) => clase switch
    {
        ClaseCuentaRol.Cliente => Cliente,
        ClaseCuentaRol.Proveedor => Proveedor,
        ClaseCuentaRol.Retencion => Retencion,
        ClaseCuentaRol.Empleado => Empleado,
        ClaseCuentaRol.Dividendos => Dividendos,
        ClaseCuentaRol.RetencionDividendos => RetencionDividendos,
        _ => Acreedor
    };

    public void Fijar(ClaseCuentaRol clase, int? identidad)
    {
        switch (clase)
        {
            case ClaseCuentaRol.Cliente: Cliente = identidad; break;
            case ClaseCuentaRol.Proveedor: Proveedor = identidad; break;
            case ClaseCuentaRol.Retencion: Retencion = identidad; break;
            case ClaseCuentaRol.Empleado: Empleado = identidad; break;
            case ClaseCuentaRol.Dividendos: Dividendos = identidad; break;
            case ClaseCuentaRol.RetencionDividendos: RetencionDividendos = identidad; break;
            default: Acreedor = identidad; break;
        }
    }

    internal CuentasRolesFicha Clonar() => (CuentasRolesFicha)MemberwiseClone();
}

/// <summary>
/// Cuenta de un rol resuelta en el ejercicio de trabajo: la de su identidad en ese ejercicio o, si aún no existe,
/// la última conocida (para decir «La cuenta 4300012 aún no existe en el ejercicio 2027» y ofrecer crearla).
/// </summary>
public sealed record CuentaRol(ClaseCuentaRol Clase, int IdIdentidadContable, CuentaContable? EnEjercicio, CuentaContable? Ultima)
{
    public bool ExisteEnEjercicio => EnEjercicio is not null;
    public string Codigo => EnEjercicio?.Codigo ?? Ultima?.Codigo ?? "";
    public string Nombre => EnEjercicio?.Nombre ?? Ultima?.Nombre ?? "";
}

/// <summary>Cuentas de los roles de un tercero en la sociedad y el ejercicio de trabajo.</summary>
public sealed record CuentasRolesTercero(CuentaRol? Cliente, CuentaRol? Proveedor, CuentaRol? Acreedor, CuentaRol? Retencion = null, CuentaRol? Empleado = null,
    CuentaRol? Dividendos = null, CuentaRol? RetencionDividendos = null)
{
    public CuentaRol? De(ClaseCuentaRol clase) => clase switch
    {
        ClaseCuentaRol.Cliente => Cliente,
        ClaseCuentaRol.Proveedor => Proveedor,
        ClaseCuentaRol.Retencion => Retencion,
        ClaseCuentaRol.Empleado => Empleado,
        ClaseCuentaRol.Dividendos => Dividendos,
        ClaseCuentaRol.RetencionDividendos => RetencionDividendos,
        _ => Acreedor
    };
}

/// <summary>
/// Roles opcionales Cliente, Proveedor y Contacto (RF-TER-03), con IDs propios que conservan las referencias; dar de
/// alta un rol que ya existe es idempotente. Las cuentas son por rol y sociedad con la identidad contable (RF-TER-04,
/// terceros/roles 2026-11-01 09:52): en cada ejercicio se usa la cuenta de esa identidad. El Contacto no tiene cuenta.
/// </summary>
public sealed class ServicioRoles(IBaseDatos bd, ICatalogoCuentas cuentas)
{
    public Task<RolesTercero> ObtenerAsync(int idTercero) =>
        bd.EjecutarAsync(async s => new RolesTercero(
            idTercero,
            await s.ConsultarPrimeroAsync("SELECT IdCliente FROM Clientes WHERE IdTercero = ?", f => (int?)f.Entero("IdCliente"), idTercero),
            await s.ConsultarPrimeroAsync("SELECT IdProveedor FROM Proveedores WHERE IdTercero = ?", f => (int?)f.Entero("IdProveedor"), idTercero),
            await s.ConsultarAsync("SELECT IdContacto FROM Contactos WHERE IdTercero = ? ORDER BY IdContacto", f => f.Entero("IdContacto"), idTercero)));

    /// <summary>
    /// Da al tercero el rol Cliente si no lo tiene y devuelve su IdCliente; si estaba inactivo, lo reactiva.
    /// IdCliente no es autonumérico (conserva los números del ERP): el nuevo es el siguiente libre.
    /// </summary>
    public Task<Resultado<int>> AsegurarClienteAsync(int idTercero) => AsegurarAsync(idTercero, (s, id) => AsegurarClienteAsync(s, id));

    /// <summary>Da al tercero el rol Proveedor si no lo tiene y devuelve su IdProveedor; si estaba inactivo, lo reactiva.</summary>
    public Task<Resultado<int>> AsegurarProveedorAsync(int idTercero) => AsegurarAsync(idTercero, (s, id) => AsegurarProveedorAsync(s, id));

    /// <summary>Da al tercero el rol Contacto (persona de contacto) si no lo tiene y devuelve su IdContacto.</summary>
    public Task<Resultado<int>> AsegurarContactoAsync(int idTercero, string? cargo = null, string? departamento = null) =>
        AsegurarAsync(idTercero, (s, id) => AsegurarContactoAsync(s, id, cargo, departamento));

    internal static Task<int> AsegurarClienteAsync(ISesionDatos s, int idTercero) =>
        AsegurarEnSesionAsync(s, idTercero, "Clientes", "IdCliente", async () =>
        {
            var id = await s.SiguienteNumeroAsync("Clientes", "IdCliente");
            await s.EjecutarAsync("INSERT INTO Clientes (IdCliente, IdTercero, Activo, FechaAlta) VALUES (?, ?, ?, ?)", id, idTercero, true, DateTime.Today);
            return id;
        });

    internal static Task<int> AsegurarProveedorAsync(ISesionDatos s, int idTercero) =>
        AsegurarEnSesionAsync(s, idTercero, "Proveedores", "IdProveedor", () => Insertar(s, "INSERT INTO Proveedores (IdTercero, Activo) VALUES (?, ?)", idTercero, true));

    internal static Task<int> AsegurarContactoAsync(ISesionDatos s, int idTercero, string? cargo = null, string? departamento = null) =>
        AsegurarEnSesionAsync(s, idTercero, "Contactos", "IdContacto", () => Insertar(s, "INSERT INTO Contactos (IdTercero, Cargo, Departamento, Activo) VALUES (?, ?, ?, ?)",
            idTercero, cargo, departamento, true));

    private static async Task<int> Insertar(ISesionDatos s, string sql, params object?[] valores)
    {
        await s.EjecutarAsync(sql, valores);
        return await s.UltimoIdAsync();
    }

    private static async Task<int> AsegurarEnSesionAsync(ISesionDatos s, int idTercero, string tabla, string clave, Func<Task<int>> insertar)
    {
        var existente = await s.ConsultarPrimeroAsync($"SELECT {clave} FROM {tabla} WHERE IdTercero = ? ORDER BY {clave}", f => (int?)f.Entero(clave), idTercero);
        if (existente is int id)
        {
            await s.EjecutarAsync($"UPDATE {tabla} SET Activo = True WHERE {clave} = ?", id);
            return id;
        }
        return await insertar();
    }

    private Task<Resultado<int>> AsegurarAsync(int idTercero, Func<ISesionDatos, int, Task<int>> asegurar) =>
        bd.EnTransaccionAsync(async s =>
        {
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM Terceros WHERE IdTercero = ?", idTercero)) == 0)
                return Resultado<int>.Fallo(new Error("Roles.SinTercero", "El tercero no existe.", $"Tercero {idTercero}",
                    "No se puede dar un rol a un tercero que no existe.", "Guarda primero la ficha del tercero."));
            return Resultado<int>.Correcto(await asegurar(s, idTercero));
        });

    // ---------- cuentas por sociedad ----------

    /// <summary>Identidades contables de las cuentas de los roles del tercero en la sociedad (para la ficha).</summary>
    public Task<CuentasRolesFicha> IdentidadesAsync(int idTercero, string idSociedad) =>
        bd.EjecutarAsync(s => IdentidadesAsync(s, idTercero, idSociedad));

    internal static async Task<CuentasRolesFicha> IdentidadesAsync(ISesionDatos s, int idTercero, string idSociedad)
    {
        var r = new CuentasRolesFicha(idSociedad);
        foreach (var clase in new[] { ClaseCuentaRol.Cliente, ClaseCuentaRol.Retencion })
            r.Fijar(clase, await s.ConsultarPrimeroAsync(
                "SELECT ccs.IdIdentidadContable FROM CuentasClientesSociedad AS ccs INNER JOIN Clientes AS c ON ccs.IdCliente = c.IdCliente WHERE c.IdTercero = ? AND ccs.IdSociedad = ? AND ccs.Clase = ?",
                f => (int?)f.Entero("IdIdentidadContable"), idTercero, idSociedad, TextoClase(clase)));
        var pago = await PagoClienteAsync(s, idTercero, idSociedad);
        r.FormaPagoCliente = pago.Forma;
        r.DiaPagoCliente = pago.Dia;
        foreach (var (clase, texto) in new[] { (ClaseCuentaRol.Proveedor, "PROVEEDOR"), (ClaseCuentaRol.Acreedor, "ACREEDOR") })
            r.Fijar(clase, await s.ConsultarPrimeroAsync(
                "SELECT cps.IdIdentidadContable FROM CuentasProveedoresSociedad AS cps INNER JOIN Proveedores AS p ON cps.IdProveedor = p.IdProveedor WHERE p.IdTercero = ? AND cps.IdSociedad = ? AND cps.Clase = ?",
                f => (int?)f.Entero("IdIdentidadContable"), idTercero, idSociedad, texto));
        r.Empleado = await s.ConsultarPrimeroAsync(
            "SELECT es.IdIdentidadContable FROM EmpleadosSociedad AS es INNER JOIN Empleados AS e ON es.IdEmpleado = e.IdEmpleado " +
            "WHERE e.IdTercero = ? AND es.IdSociedad = ? AND es.IdIdentidadContable IS NOT NULL", f => (int?)f.Entero("IdIdentidadContable"), idTercero, idSociedad);
        var socio = await s.ConsultarPrimeroAsync(
            "SELECT ss.IdIdentidadDividendos, ss.IdIdentidadRetencion FROM SociosSociedad AS ss INNER JOIN Socios AS so ON ss.IdSocio = so.IdSocio " +
            "WHERE so.IdTercero = ? AND ss.IdSociedad = ?", f => (Dividendos: f.EnteroNulo("IdIdentidadDividendos"), Retencion: f.EnteroNulo("IdIdentidadRetencion")), idTercero, idSociedad);
        r.Dividendos = socio.Dividendos;
        r.RetencionDividendos = socio.Retencion;
        return r;
    }

    /// <summary>Formas de pago que se pueden elegir como forma por defecto del cliente (tabla FormasPago), por descripción.</summary>
    public Task<IReadOnlyList<(byte Id, string Descripcion)>> FormasPagoAsync() =>
        bd.EjecutarAsync(s => s.ConsultarAsync("SELECT Id, Descripcion FROM FormasPago ORDER BY Descripcion",
            f => ((byte)f.Entero("Id"), f.Texto("Descripcion") ?? "")));

    /// <summary>Forma y día de pago por defecto del cliente del tercero en la sociedad (fila CLIENTE de CuentasClientesSociedad).</summary>
    internal static async Task<(byte? Forma, byte? Dia)> PagoClienteAsync(ISesionDatos s, int idTercero, string idSociedad) =>
        await s.ConsultarPrimeroAsync(
            "SELECT ccs.IdFormaPagoDefecto, ccs.DiaPagoDefecto FROM CuentasClientesSociedad AS ccs INNER JOIN Clientes AS c ON ccs.IdCliente = c.IdCliente " +
            "WHERE c.IdTercero = ? AND ccs.IdSociedad = ? AND ccs.Clase = ?",
            f => (Forma: f.EnteroNulo("IdFormaPagoDefecto") is int fp ? (byte?)fp : null, Dia: f.EnteroNulo("DiaPagoDefecto") is int d ? (byte?)d : null),
            idTercero, idSociedad, TextoClase(ClaseCuentaRol.Cliente));

    /// <summary>El rol Socio del tercero en la sociedad (null si nunca lo ha tenido allí).</summary>
    public Task<RolSocio?> SocioAsync(int idTercero, string idSociedad) => bd.EjecutarAsync(s => SocioAsync(s, idTercero, idSociedad));

    internal static Task<RolSocio?> SocioAsync(ISesionDatos s, int idTercero, string idSociedad) => s.ConsultarPrimeroAsync(
        "SELECT so.IdSocio, ss.Activo, ss.Participacion, ss.Participaciones, ss.NumeracionParticipaciones, ss.CargoJunta FROM Socios AS so INNER JOIN SociosSociedad AS ss ON so.IdSocio = ss.IdSocio " +
        "WHERE so.IdTercero = ? AND ss.IdSociedad = ?",
        f => (RolSocio?)new RolSocio(idSociedad)
        {
            IdSocio = f.Entero("IdSocio"), Activo = f.Logico("Activo"), Participacion = f.DecimalNulo("Participacion"), Participaciones = f.EnteroNulo("Participaciones"),
            NumeracionParticipaciones = f.Texto("NumeracionParticipaciones"), CargoJunta = CargosJunta.Normalizar(f.Texto("CargoJunta")),
        },
        idTercero, idSociedad);

    /// <summary>El rol Empleado del tercero en la sociedad (null si nunca lo ha tenido allí).</summary>
    public Task<RolEmpleado?> EmpleadoAsync(int idTercero, string idSociedad) => bd.EjecutarAsync(s => EmpleadoAsync(s, idTercero, idSociedad));

    internal static Task<RolEmpleado?> EmpleadoAsync(ISesionDatos s, int idTercero, string idSociedad) => s.ConsultarPrimeroAsync(
        "SELECT e.IdEmpleado, es.Activo, es.CodigoTrabajador, es.Administrador, es.CargoAdministrador, e.Nacionalidad, e.Profesion, e.EstadoCivil " +
        "FROM Empleados AS e INNER JOIN EmpleadosSociedad AS es ON e.IdEmpleado = es.IdEmpleado WHERE e.IdTercero = ? AND es.IdSociedad = ?",
        f => (RolEmpleado?)new RolEmpleado(idSociedad)
        {
            IdEmpleado = f.Entero("IdEmpleado"), Activo = f.Logico("Activo"), CodigoTrabajador = f.Texto("CodigoTrabajador"), Administrador = f.Logico("Administrador"),
            CargoAdministrador = f.Texto("CargoAdministrador"), Nacionalidad = f.Texto("Nacionalidad"), Profesion = f.Texto("Profesion"), EstadoCivil = f.Texto("EstadoCivil"),
        },
        idTercero, idSociedad);

    /// <summary>Cuentas de los roles del tercero resueltas en el ejercicio de trabajo.</summary>
    public async Task<CuentasRolesTercero> CuentasAsync(int idTercero, ContextoSociedadEjercicio contexto)
    {
        var ids = await IdentidadesAsync(idTercero, contexto.IdSociedad);
        return new CuentasRolesTercero(
            ids.Cliente is int c ? await ResolverAsync(ClaseCuentaRol.Cliente, c, contexto) : null,
            ids.Proveedor is int p ? await ResolverAsync(ClaseCuentaRol.Proveedor, p, contexto) : null,
            ids.Acreedor is int a ? await ResolverAsync(ClaseCuentaRol.Acreedor, a, contexto) : null,
            ids.Retencion is int r ? await ResolverAsync(ClaseCuentaRol.Retencion, r, contexto) : null,
            ids.Empleado is int e ? await ResolverAsync(ClaseCuentaRol.Empleado, e, contexto) : null,
            ids.Dividendos is int d ? await ResolverAsync(ClaseCuentaRol.Dividendos, d, contexto) : null,
            ids.RetencionDividendos is int rd ? await ResolverAsync(ClaseCuentaRol.RetencionDividendos, rd, contexto) : null);
    }

    /// <summary>La cuenta de una identidad en el ejercicio de trabajo o, si aún no existe, la última conocida.</summary>
    public async Task<CuentaRol> ResolverAsync(ClaseCuentaRol clase, int idIdentidadContable, ContextoSociedadEjercicio contexto)
    {
        var enEjercicio = await cuentas.CuentaDeIdentidadAsync(contexto, idIdentidadContable);
        return new CuentaRol(clase, idIdentidadContable, enEjercicio, enEjercicio ?? await cuentas.UltimaCuentaDeIdentidadAsync(idIdentidadContable));
    }

    /// <summary>
    /// Cuenta del ejercicio con ese código para asignarla a un rol. Si el código no existe en el ejercicio, el error lo
    /// explica (la ficha ofrece crearla con el nombre del tercero).
    /// </summary>
    public async Task<Resultado<CuentaRol>> BuscarPorCodigoAsync(ClaseCuentaRol clase, string codigo, ContextoSociedadEjercicio contexto)
    {
        var cuenta = await cuentas.ResolverAsync(contexto, codigo);
        if (!cuenta.EsCorrecto)
            return Resultado<CuentaRol>.Fallo(cuenta.Error! with
            {
                Mensaje = $"La cuenta {codigo.Trim()} no existe en el ejercicio {contexto.Ejercicio}.",
                AccionCorrectora = "Revisa el código o crea la cuenta con el nombre del tercero."
            });
        return Resultado<CuentaRol>.Correcto(new CuentaRol(clase, cuenta.Valor.IdIdentidadContable, cuenta.Valor, cuenta.Valor));
    }

    /// <summary>Asigna (o quita, con null) la cuenta de un rol en una sociedad, fuera de la ficha.</summary>
    public Task<Resultado> AsignarCuentaAsync(ClaseCuentaRol clase, int idRol, string idSociedad, int? idIdentidadContable) =>
        bd.EnTransaccionAsync(async s =>
        {
            var error = await AsignarCuentaAsync(s, clase, idRol, idSociedad, idIdentidadContable);
            return error is null ? Resultado.Correcto() : Resultado.Fallo(error);
        });

    /// <summary>Identidad asignada a un rol en una sociedad, o null.</summary>
    internal static Task<int?> IdentidadAsignadaAsync(ISesionDatos s, ClaseCuentaRol clase, int idRol, string idSociedad) =>
        EsDeSocio(clase)
            ? s.ConsultarPrimeroAsync($"SELECT {ColumnaSocio(clase)} FROM SociosSociedad WHERE IdSocio = ? AND IdSociedad = ? AND {ColumnaSocio(clase)} IS NOT NULL",
                f => (int?)f.Entero(ColumnaSocio(clase)), idRol, idSociedad)
        : clase == ClaseCuentaRol.Empleado
            ? s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM EmpleadosSociedad WHERE IdEmpleado = ? AND IdSociedad = ? AND IdIdentidadContable IS NOT NULL",
                f => (int?)f.Entero("IdIdentidadContable"), idRol, idSociedad)
        : EsDeCliente(clase)
            ? s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM CuentasClientesSociedad WHERE IdCliente = ? AND IdSociedad = ? AND Clase = ?",
                f => (int?)f.Entero("IdIdentidadContable"), idRol, idSociedad, TextoClase(clase))
            : s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM CuentasProveedoresSociedad WHERE IdProveedor = ? AND IdSociedad = ? AND Clase = ?",
                f => (int?)f.Entero("IdIdentidadContable"), idRol, idSociedad, TextoClase(clase));

    /// <summary>Escribe la cuenta de un rol en la sesión; devuelve un error si la identidad no es de esa sociedad.</summary>
    internal static async Task<Error?> AsignarCuentaAsync(ISesionDatos s, ClaseCuentaRol clase, int idRol, string idSociedad, int? idIdentidadContable)
    {
        if (idIdentidadContable is int identidad)
        {
            var sociedad = await s.ConsultarPrimeroAsync("SELECT IdSociedad FROM IdentidadesContables WHERE IdIdentidadContable = ?", f => f.Texto("IdSociedad"), identidad);
            if (sociedad is null || !string.Equals(sociedad.Trim(), idSociedad.Trim(), StringComparison.OrdinalIgnoreCase))
                return new Error("Roles.CuentaDeOtraSociedad", $"La {Describir(clase)} no es de la sociedad de trabajo.", $"Identidad contable {identidad}",
                    "Las cuentas de los roles son de cada sociedad.", "Elige una cuenta de la sociedad de trabajo.");
        }
        if (EsDeSocio(clase))
        {
            await s.EjecutarAsync($"UPDATE SociosSociedad SET {ColumnaSocio(clase)} = ? WHERE IdSocio = ? AND IdSociedad = ?", idIdentidadContable, idRol, idSociedad);
            return null;
        }
        if (clase == ClaseCuentaRol.Empleado)
        {
            await s.EjecutarAsync("UPDATE EmpleadosSociedad SET IdIdentidadContable = ? WHERE IdEmpleado = ? AND IdSociedad = ?", idIdentidadContable, idRol, idSociedad);
            if (idIdentidadContable is int id465) await DescripcionSubcuentas.CompletarAsync(s, clase, idRol, id465);
            return null;
        }
        var (tabla, clave, filtro, valores) = EsDeCliente(clase)
            ? ("CuentasClientesSociedad", "IdCliente", "IdCliente = ? AND IdSociedad = ? AND Clase = ?", new object?[] { idRol, idSociedad, TextoClase(clase) })
            : ("CuentasProveedoresSociedad", "IdProveedor", "IdProveedor = ? AND IdSociedad = ? AND Clase = ?", new object?[] { idRol, idSociedad, TextoClase(clase) });
        if (idIdentidadContable is null)
        {
            await s.EjecutarAsync($"DELETE FROM {tabla} WHERE {filtro}", valores);
            return null;
        }
        if (await s.EjecutarAsync($"UPDATE {tabla} SET IdIdentidadContable = ? WHERE {filtro}", [idIdentidadContable, .. valores]) == 0)
            await s.EjecutarAsync($"INSERT INTO {tabla} ({clave}, IdSociedad, Clase, IdIdentidadContable) VALUES (?, ?, ?, ?)", idRol, idSociedad, TextoClase(clase), idIdentidadContable);
        await DescripcionSubcuentas.CompletarAsync(s, clase, idRol, idIdentidadContable.Value);
        return null;
    }

    /// <summary>La cuenta de cliente y la de retención son del rol Cliente; las otras, del rol Proveedor.</summary>
    public static bool EsDeCliente(ClaseCuentaRol clase) => clase is ClaseCuentaRol.Cliente or ClaseCuentaRol.Retencion;

    /// <summary>La 526 y la 4751 son del rol Socio (SociosSociedad).</summary>
    public static bool EsDeSocio(ClaseCuentaRol clase) => clase is ClaseCuentaRol.Dividendos or ClaseCuentaRol.RetencionDividendos;

    internal static string ColumnaSocio(ClaseCuentaRol clase) => clase == ClaseCuentaRol.Dividendos ? "IdIdentidadDividendos" : "IdIdentidadRetencion";

    internal static string TextoClase(ClaseCuentaRol clase) => clase switch
    {
        ClaseCuentaRol.Proveedor => "PROVEEDOR",
        ClaseCuentaRol.Acreedor => "ACREEDOR",
        ClaseCuentaRol.Retencion => "RETENCION",
        _ => "CLIENTE"
    };

    /// <summary>Texto para el operador: «cuenta de cliente», «cuenta de proveedor», «cuenta de acreedor».</summary>
    public static string Describir(ClaseCuentaRol clase) => clase switch
    {
        ClaseCuentaRol.Cliente => "cuenta de cliente",
        ClaseCuentaRol.Proveedor => "cuenta de proveedor",
        ClaseCuentaRol.Retencion => "cuenta de retención",
        ClaseCuentaRol.Empleado => "cuenta 465 del empleado",
        ClaseCuentaRol.Dividendos => "subcuenta 526 de dividendos del socio",
        ClaseCuentaRol.RetencionDividendos => "subcuenta 4751 de retención de dividendos del socio",
        _ => "cuenta de acreedor"
    };
}
