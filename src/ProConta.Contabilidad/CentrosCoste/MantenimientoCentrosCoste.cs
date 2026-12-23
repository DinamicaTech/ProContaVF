using System.Globalization;
using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.CentrosCoste;

/// <summary>
/// Dónde se usa un centro de coste (todas las tablas que lo guardan por su Id). Los apuntes son de todos los ejercicios; las facturas de venta y las
/// programadas se cuentan una vez aunque tengan varias líneas con el centro.
/// </summary>
public sealed record UsoCentroCoste(
    int Apuntes = 0, int Activos = 0, int ActivosEnUso = 0, int Conceptos = 0, int Subcuentas = 0, int Proveedores = 0,
    int FacturasCompra = 0, int FacturasVenta = 0, int Programadas = 0, int MovimientosBanco = 0, int TextosClave = 0, int ApuntesBorrados = 0)
{
    public static readonly UsoCentroCoste Ninguno = new();

    /// <summary>Lo usa algo: entonces no se puede eliminar, solo dar de baja.</summary>
    public bool Usado => Apuntes + Activos + Conceptos + Subcuentas + Proveedores + FacturasCompra + FacturasVenta + Programadas + MovimientosBanco + TextosClave + ApuntesBorrados > 0;

    /// <summary>Subcuentas, conceptos, proveedores y textos clave de compras que lo proponen (se sustituyen al darlo de baja).</summary>
    public int PorDefecto => Subcuentas + Conceptos + Proveedores + TextosClave;

    public UsoCentroCoste Sumar(UsoCentroCoste o) => new(Apuntes + o.Apuntes, Activos + o.Activos, ActivosEnUso + o.ActivosEnUso, Conceptos + o.Conceptos,
        Subcuentas + o.Subcuentas, Proveedores + o.Proveedores, FacturasCompra + o.FacturasCompra, FacturasVenta + o.FacturasVenta, Programadas + o.Programadas,
        MovimientosBanco + o.MovimientosBanco, TextosClave + o.TextosClave, ApuntesBorrados + o.ApuntesBorrados);
}

/// <summary>
/// Un centro de coste con lo que enseña su mantenimiento: su actividad de IVA propia (null: la hereda), dónde se usa y su descripción (p. ej. el nombre
/// del fondo tal como sale en el bróker, activos/activos-financieros/fecha-compra-y-nombre-del-fondo).
/// </summary>
public sealed record CentroCosteFicha(
    int IdCentroCoste, string IdSociedad, int? IdCentroCostePadre, string Codigo, string Nombre, bool EsImputable, bool EstaActivo, int Nivel,
    string RutaJerarquica, int? IdActividad, UsoCentroCoste Uso, string? Descripcion = null)
{
    public CentroCoste Centro => new(IdCentroCoste, IdSociedad, IdCentroCostePadre, Codigo, Nombre, EsImputable, EstaActivo, Nivel, RutaJerarquica);
}

/// <summary>Una actividad de IVA de la sociedad que se puede dar a un centro (tabla Actividades).</summary>
public sealed record ActividadCentro(int IdActividad, string Codigo, string Nombre, bool Activa)
{
    public string Texto => Nombre.Length > 0 ? Nombre : Codigo;
}

/// <summary>Datos de un centro nuevo.</summary>
public sealed record AltaCentro(string Codigo, string Nombre, int? IdPadre, bool EsImputable = true, int? IdActividad = null, string? Descripcion = null);

/// <summary>Lo que se puede cambiar en la ficha de un centro (el padre se cambia moviéndolo). Descripción vacía o null: el centro se queda sin ella.</summary>
public sealed record CambiosCentro(string Codigo, string Nombre, int? IdActividad, bool EsImputable, string? Descripcion = null);

/// <summary>Resultado de dar de baja: cuántos centros (con sus hijos) y cuántas subcuentas, conceptos, proveedores y textos clave cambian de centro.</summary>
public sealed record BajaCentros(int Centros, int Sustituciones);

/// <summary>
/// Mantenimiento de los centros de coste de una sociedad (contabilidad/centros-coste/mantenimiento 2026-11-30 10:16): además de listar, comprobar y dar de
/// alta (<see cref="ICatalogoCentrosCoste"/>), modificar, mover con recodificación, dar de baja con sus hijos, reactivar y eliminar los que nunca se han usado.
/// Cada operación va en una transacción y, si falla, explica por qué y cómo arreglarlo.
/// </summary>
public interface IMantenimientoCentrosCoste : ICatalogoCentrosCoste
{
    /// <summary>Los centros de la sociedad en orden de árbol, con su actividad propia y dónde se usan.</summary>
    Task<IReadOnlyList<CentroCosteFicha>> ListarFichasAsync(string idSociedad);

    /// <summary>Las actividades de IVA de la sociedad (también las inactivas, que no se ofrecen para elegir).</summary>
    Task<IReadOnlyList<ActividadCentro>> ActividadesAsync(string idSociedad);

    Task<bool> PuedeAsync();

    Task<Resultado<CentroCoste>> CrearAsync(string idSociedad, AltaCentro alta);

    Task<Resultado> ModificarAsync(string idSociedad, int idCentroCoste, CambiosCentro cambios);

    /// <summary>Mueve los centros (con su rama) bajo <paramref name="idNuevoPadre"/> (null: a la raíz); ver <see cref="ArbolCentrosCoste.PlanificarMovimiento"/>.</summary>
    Task<Resultado<PlanMovimiento>> MoverAsync(string idSociedad, IReadOnlyList<int> ids, int? idNuevoPadre, bool recodificar);

    /// <summary>
    /// Da de baja los centros con todos sus hijos. No se deja si un activo en uso lleva alguno. Las subcuentas, conceptos y proveedores que proponían
    /// alguno de ellos pasan a proponer <paramref name="idSustituto"/> (null: ninguno).
    /// </summary>
    Task<Resultado<BajaCentros>> DarDeBajaAsync(string idSociedad, IReadOnlyList<int> ids, int? idSustituto);

    /// <summary>Reactiva los centros y sus padres de baja; devuelve cuántos centros se han reactivado.</summary>
    Task<Resultado<int>> ReactivarAsync(string idSociedad, IReadOnlyList<int> ids);

    /// <summary>Borra del todo un centro sin hijos que nunca se ha usado.</summary>
    Task<Resultado> EliminarAsync(string idSociedad, int idCentroCoste);
}

/// <summary>Mantenimiento de centros de coste sobre la BD Access. <paramref name="puede"/>: permiso «Ver y modificar los centros de coste».</summary>
public sealed class MantenimientoCentrosCosteAccess(IBaseDatos bd, Func<Task<bool>>? puede = null) : IMantenimientoCentrosCoste
{
    private readonly CatalogoCentrosCosteAccess _catalogo = new(bd);

    // ---------- ICatalogoCentrosCoste ----------
    public Task<IReadOnlyList<CentroCoste>> ListarAsync(string idSociedad) => _catalogo.ListarAsync(idSociedad);
    public Task<CentroCoste?> ObtenerAsync(int idCentroCoste) => _catalogo.ObtenerAsync(idCentroCoste);
    public Task<Resultado> ComprobarImputableAsync(string idSociedad, int idCentroCoste) => _catalogo.ComprobarImputableAsync(idSociedad, idCentroCoste);
    public Task<Resultado<CentroCoste>> AltaAsync(string idSociedad, string codigo, string nombre, int? idPadre = null, bool esImputable = true) =>
        CrearAsync(idSociedad, new AltaCentro(codigo, nombre, idPadre, esImputable));

    public async Task<bool> PuedeAsync() => puede is null || await puede();

    private static readonly Error SinPermiso = new("CentrosCoste.SinPermiso", "No tienes permiso para modificar los centros de coste.", null,
        "La acción «Ver y modificar los centros de coste» de Grupos y permisos no la tiene ninguno de tus grupos.",
        "Pídeselo a quien administra los permisos (Configuración › Grupos y permisos).");

    // ---------- lectura ----------
    public Task<IReadOnlyList<CentroCosteFicha>> ListarFichasAsync(string idSociedad) => bd.EjecutarAsync(async s =>
    {
        var filas = await LeerAsync(s, idSociedad);
        var usos = await UsosAsync(s, idSociedad);
        return (IReadOnlyList<CentroCosteFicha>)filas.Select(f => f with { Uso = usos.GetValueOrDefault(f.IdCentroCoste, UsoCentroCoste.Ninguno) }).ToList();
    });

    public Task<IReadOnlyList<ActividadCentro>> ActividadesAsync(string idSociedad) => bd.EjecutarAsync(s => s.ConsultarAsync(
        "SELECT IdActividad, Codigo, Nombre, Activa FROM Actividades WHERE IdSociedad = ? ORDER BY Nombre",
        f => new ActividadCentro(f.Entero("IdActividad"), (f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim(), !f.EsNulo("Activa") && f.Logico("Activa")),
        idSociedad));

    private static Task<IReadOnlyList<CentroCosteFicha>> LeerAsync(ISesionDatos s, string idSociedad) => s.ConsultarAsync(
        "SELECT IdCentroCoste, IdSociedad, IdCentroCostePadre, Codigo, Nombre, EsImputable, EstaActivo, Nivel, RutaJerarquica, IdActividad, Descripcion FROM CentrosCoste " +
        "WHERE IdSociedad = ? ORDER BY RutaOrden",
        f => new CentroCosteFicha(f.Entero("IdCentroCoste"), (f.Texto("IdSociedad") ?? "").Trim(), f.EnteroNulo("IdCentroCostePadre"), (f.Texto("Codigo") ?? "").Trim(),
            (f.Texto("Nombre") ?? "").Trim(), f.Logico("EsImputable"), f.Logico("EstaActivo"), f.Entero("Nivel"), f.Texto("RutaJerarquica") ?? "", f.EnteroNulo("IdActividad"),
            UsoCentroCoste.Ninguno, Descripcion(f.Texto("Descripcion"))),
        idSociedad);

    private const string DeLaSociedad = "IN (SELECT IdCentroCoste FROM CentrosCoste WHERE IdSociedad = ?)";

    /// <summary>Cuántas filas de cada tabla llevan cada centro de la sociedad.</summary>
    internal static async Task<IReadOnlyDictionary<int, UsoCentroCoste>> UsosAsync(ISesionDatos s, string idSociedad)
    {
        async Task<IReadOnlyDictionary<int, int>> Contar(string tabla, string columna, string? filtro = null) =>
            (await s.ConsultarAsync($"SELECT {columna} AS Id, COUNT(*) AS N FROM {tabla} WHERE {columna} {DeLaSociedad}{(filtro is null ? "" : " AND " + filtro)} GROUP BY {columna}",
                f => (Id: f.Entero("Id"), N: f.Entero("N")), idSociedad)).ToDictionary(x => x.Id, x => x.N);
        async Task<IReadOnlyDictionary<int, int>> ContarDistintos(string tabla, string documento) =>
            (await s.ConsultarAsync($"SELECT Id, COUNT(*) AS N FROM (SELECT DISTINCT IdCentroCoste AS Id, {documento} FROM {tabla} WHERE IdCentroCoste {DeLaSociedad}) GROUP BY Id",
                f => (Id: f.Entero("Id"), N: f.Entero("N")), idSociedad)).ToDictionary(x => x.Id, x => x.N);

        var apuntes = await Contar("Apuntes", "IdCentroCoste");
        var activos = await Contar("Activos", "IdCentroCoste");
        var enUso = await Contar("Activos", "IdCentroCoste", "FechaBaja IS NULL AND EsAjeno = False");
        var conceptos = await Contar("Conceptos", "IdCentroCoste");
        var subcuentas = await Contar("CuentasContables", "IdCentroCostePredeterminado");
        var proveedores = await Contar("CuentasProveedoresSociedad", "IdCentroCosteDefecto");
        var compras = await Contar("FacturasCompra", "IdCentroCoste");
        var ventas = await ContarDistintos("LineasFactura", "IdFactura");
        var programadas = await ContarDistintos("LineasFacturasProgramadas", "IdFacturaProgramada");
        var banco = await Contar("ImputacionesLineaExtractoBancario", "IdCentroCoste");
        var textos = await Contar("TextosClaveCompra", "IdCentroCoste");
        var borrados = await Contar("ApuntesBorrados", "IdCentroCoste");
        var ids = new[] { apuntes, activos, conceptos, subcuentas, proveedores, compras, ventas, programadas, banco, textos, borrados }.SelectMany(d => d.Keys).ToHashSet();
        return ids.ToDictionary(id => id, id => new UsoCentroCoste(apuntes.GetValueOrDefault(id), activos.GetValueOrDefault(id), enUso.GetValueOrDefault(id),
            conceptos.GetValueOrDefault(id), subcuentas.GetValueOrDefault(id), proveedores.GetValueOrDefault(id), compras.GetValueOrDefault(id), ventas.GetValueOrDefault(id),
            programadas.GetValueOrDefault(id), banco.GetValueOrDefault(id), textos.GetValueOrDefault(id), borrados.GetValueOrDefault(id)));
    }

    /// <summary>La descripción sin espacios de sobra; null si queda vacía.</summary>
    private static string? Descripcion(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    // ---------- alta y modificación ----------
    public async Task<Resultado<CentroCoste>> CrearAsync(string idSociedad, AltaCentro alta)
    {
        if (!await PuedeAsync()) return Resultado<CentroCoste>.Fallo(SinPermiso);
        return await bd.EnTransaccionAsync(async s =>
        {
            if (alta.IdActividad is int act && await ComprobarActividadAsync(s, idSociedad, act) is { } errorActividad)
                return Resultado<CentroCoste>.Fallo(errorActividad);
            if (alta.IdPadre is int idPadre && await s.ConsultarPrimeroAsync("SELECT EstaActivo FROM CentrosCoste WHERE IdCentroCoste = ? AND IdSociedad = ?",
                    f => (bool?)f.Logico("EstaActivo"), idPadre, idSociedad) is false)
                return Resultado<CentroCoste>.Fallo(new Error("CentrosCoste.PadreDeBaja", "El centro padre está de baja.", $"Centro {alta.Codigo}",
                    "Un centro de baja no puede recibir centros nuevos.", "Reactiva antes el padre (clic derecho › Reactivar) o elige otro."));
            var r = await CatalogoCentrosCosteAccess.AltaAsync(s, idSociedad, alta.Codigo, alta.Nombre, alta.IdPadre, alta.EsImputable);
            if (r.EsCorrecto && alta.IdActividad is int idActividad)
                await s.EjecutarAsync("UPDATE CentrosCoste SET IdActividad = ? WHERE IdCentroCoste = ?", idActividad, r.Valor.IdCentroCoste);
            if (r.EsCorrecto && Descripcion(alta.Descripcion) is { } descripcion)
                await s.EjecutarAsync("UPDATE CentrosCoste SET Descripcion = ? WHERE IdCentroCoste = ?", descripcion, r.Valor.IdCentroCoste);
            return r;
        });
    }

    public async Task<Resultado> ModificarAsync(string idSociedad, int idCentroCoste, CambiosCentro cambios)
    {
        if (!await PuedeAsync()) return Resultado.Fallo(SinPermiso);
        return await bd.EnTransaccionAsync(async s =>
        {
            var centros = await LeerAsync(s, idSociedad);
            if (centros.FirstOrDefault(c => c.IdCentroCoste == idCentroCoste) is not { } centro)
                return Resultado.Fallo(NoExiste(idCentroCoste));
            var cod = (cambios.Codigo ?? "").Trim();
            var nom = (cambios.Nombre ?? "").Trim();
            if (CatalogoCentrosCosteAccess.ValidarDatos(cod, nom) is { } invalido) return Resultado.Fallo(invalido);
            if (centros.FirstOrDefault(c => c.IdCentroCoste != idCentroCoste && string.Equals(c.Codigo, cod, StringComparison.OrdinalIgnoreCase)) is { } otro)
                return Resultado.Fallo(CodigoRepetido(cod, otro.Nombre, ArbolCentrosCoste.SiguienteLibre(centros.Select(c => c.Codigo),
                    centros.FirstOrDefault(c => c.IdCentroCoste == centro.IdCentroCostePadre)?.Codigo)));
            if (cambios.IdActividad is int act && act != centro.IdActividad && await ComprobarActividadAsync(s, idSociedad, act) is { } errorActividad)
                return Resultado.Fallo(errorActividad);
            await s.EjecutarAsync("UPDATE CentrosCoste SET Nombre = ?, EsImputable = ?, IdActividad = ?, Descripcion = ? WHERE IdCentroCoste = ?",
                nom, cambios.EsImputable, cambios.IdActividad, Descripcion(cambios.Descripcion), idCentroCoste);
            if (!string.Equals(cod, centro.Codigo, StringComparison.Ordinal))
                await ReordenarAsync(s, idSociedad, new Dictionary<int, (int?, string)> { [idCentroCoste] = (centro.IdCentroCostePadre, cod) });
            return Resultado.Correcto();
        });
    }

    // ---------- mover ----------
    public async Task<Resultado<PlanMovimiento>> MoverAsync(string idSociedad, IReadOnlyList<int> ids, int? idNuevoPadre, bool recodificar)
    {
        if (!await PuedeAsync()) return Resultado<PlanMovimiento>.Fallo(SinPermiso);
        return await bd.EnTransaccionAsync(async s =>
        {
            var centros = await LeerAsync(s, idSociedad);
            var plan = ArbolCentrosCoste.PlanificarMovimiento(centros, ids, idNuevoPadre, recodificar);
            if (!plan.EsCorrecto) return plan;
            var porId = centros.ToDictionary(c => c.IdCentroCoste);
            var cambios = plan.Valor.Centros.ToDictionary(c => c.Id,
                c => (plan.Valor.Movidos.Contains(c.Id) ? idNuevoPadre : porId[c.Id].IdCentroCostePadre, c.CodigoDespues));
            await ReordenarAsync(s, idSociedad, cambios);
            return plan;
        });
    }

    // ---------- baja, reactivar y eliminar ----------
    public async Task<Resultado<BajaCentros>> DarDeBajaAsync(string idSociedad, IReadOnlyList<int> ids, int? idSustituto)
    {
        if (!await PuedeAsync()) return Resultado<BajaCentros>.Fallo(SinPermiso);
        return await bd.EnTransaccionAsync(async s =>
        {
            var centros = await LeerAsync(s, idSociedad);
            var nodos = Nodos(centros);
            var porId = centros.ToDictionary(c => c.IdCentroCoste);
            var conjunto = ids.Where(porId.ContainsKey).SelectMany(id => ArbolCentrosCoste.Descendientes(nodos, id).Prepend(id)).ToHashSet();
            if (conjunto.Count == 0) return Resultado<BajaCentros>.Fallo(NoExiste(ids.FirstOrDefault()));
            var lista = Lista(conjunto);
            var activos = await s.ConsultarAsync(
                $"SELECT a.Codigo, a.Nombre, a.IdCentroCoste FROM Activos AS a WHERE a.IdCentroCoste IN ({lista}) AND a.FechaBaja IS NULL AND a.EsAjeno = False ORDER BY a.Codigo",
                f => $"{(f.Texto("Codigo") ?? "").Trim()} {(f.Texto("Nombre") ?? "").Trim()} (centro {porId[f.Entero("IdCentroCoste")].Codigo})");
            if (activos.Count > 0)
                return Resultado<BajaCentros>.Fallo(new Error("CentrosCoste.ConActivos",
                    activos.Count == 1 ? $"No puedo dar de baja el centro: lo lleva el activo en uso {activos[0]}." : $"No puedo dar de baja los centros: los llevan {activos.Count} activos en uso: {string.Join(", ", activos)}.",
                    null, "Un activo en uso necesita su centro de coste para sus ingresos y gastos.",
                    "Cambia antes el centro del activo en su ficha o dalo de baja; «Ver sus activos» los abre filtrados por el centro."));
            if (idSustituto is int sus)
            {
                if (!porId.TryGetValue(sus, out var sustituto) || conjunto.Contains(sus) || !sustituto.EstaActivo || !sustituto.EsImputable)
                    return Resultado<BajaCentros>.Fallo(new Error("CentrosCoste.SustitutoNoValido", "El centro elegido para sustituirlo no vale.", null,
                        "Tiene que ser un centro activo e imputable de la sociedad que no se dé de baja ahora.", "Elige otro centro o «Dejarlo vacío»."));
            }
            var sustituciones = 0;
            sustituciones += await s.EjecutarAsync($"UPDATE CuentasContables SET IdCentroCostePredeterminado = ? WHERE IdCentroCostePredeterminado IN ({lista})", idSustituto);
            sustituciones += await s.EjecutarAsync($"UPDATE Conceptos SET IdCentroCoste = ? WHERE IdCentroCoste IN ({lista})", idSustituto);
            sustituciones += await s.EjecutarAsync($"UPDATE CuentasProveedoresSociedad SET IdCentroCosteDefecto = ? WHERE IdCentroCosteDefecto IN ({lista})", idSustituto);
            // Textos clave de compras (contabilidad/centros-coste/mantenimiento 2026-11-30 18:04): igual que los demás. Con «Dejarlo vacío», uno que
            // solo asignaba el centro se queda sin asignar nada: sigue en su lista para completarlo o eliminarlo.
            sustituciones += await s.EjecutarAsync($"UPDATE TextosClaveCompra SET IdCentroCoste = ? WHERE IdCentroCoste IN ({lista})", idSustituto);
            var bajas = await s.EjecutarAsync($"UPDATE CentrosCoste SET EstaActivo = False WHERE IdCentroCoste IN ({lista}) AND EstaActivo = True");
            return Resultado<BajaCentros>.Correcto(new BajaCentros(bajas, sustituciones));
        });
    }

    public async Task<Resultado<int>> ReactivarAsync(string idSociedad, IReadOnlyList<int> ids)
    {
        if (!await PuedeAsync()) return Resultado<int>.Fallo(SinPermiso);
        return await bd.EnTransaccionAsync(async s =>
        {
            var centros = await LeerAsync(s, idSociedad);
            var nodos = Nodos(centros);
            var existentes = centros.Select(c => c.IdCentroCoste).ToHashSet();
            var conjunto = ids.Where(existentes.Contains).SelectMany(id => ArbolCentrosCoste.Padres(nodos, id).Prepend(id)).ToHashSet();
            if (conjunto.Count == 0) return Resultado<int>.Fallo(NoExiste(ids.FirstOrDefault()));
            return Resultado<int>.Correcto(await s.EjecutarAsync($"UPDATE CentrosCoste SET EstaActivo = True WHERE IdCentroCoste IN ({Lista(conjunto)}) AND EstaActivo = False"));
        });
    }

    public async Task<Resultado> EliminarAsync(string idSociedad, int idCentroCoste)
    {
        if (!await PuedeAsync()) return Resultado.Fallo(SinPermiso);
        return await bd.EnTransaccionAsync(async s =>
        {
            var centros = await LeerAsync(s, idSociedad);
            if (centros.FirstOrDefault(c => c.IdCentroCoste == idCentroCoste) is not { } centro) return Resultado.Fallo(NoExiste(idCentroCoste));
            var hijos = centros.Count(c => c.IdCentroCostePadre == idCentroCoste);
            if (hijos > 0)
                return Resultado.Fallo(new Error("CentrosCoste.ConHijos", $"No puedo eliminar {ArbolCentrosCoste.Texto(centro)}: tiene {hijos} centro{(hijos == 1 ? "" : "s")} hijo{(hijos == 1 ? "" : "s")}.",
                    null, "Solo se elimina un centro sin hijos.", "Mueve o elimina antes sus hijos, o dalo de baja con ellos (clic derecho › Dar de baja…)."));
            var uso = (await UsosAsync(s, idSociedad)).GetValueOrDefault(idCentroCoste, UsoCentroCoste.Ninguno);
            if (uso.Usado)
                return Resultado.Fallo(new Error("CentrosCoste.Usado", $"No puedo eliminar {ArbolCentrosCoste.Texto(centro)}: ya se ha usado ({DescribirUso(uso)}).",
                    null, "Lo ya grabado guarda el centro: borrarlo lo dejaría sin centro.", "Dalo de baja (clic derecho › Dar de baja…): deja de ofrecerse y lo grabado lo conserva."));
            await s.EjecutarAsync("UPDATE CentrosCoste SET IdCentroCosteRaiz = NULL WHERE IdCentroCoste = ?", idCentroCoste);
            await s.EjecutarAsync("DELETE FROM CentrosCoste WHERE IdCentroCoste = ?", idCentroCoste);
            await ReordenarAsync(s, idSociedad);
            return Resultado.Correcto();
        });
    }

    /// <summary>«12 apuntes, 1 activo, 2 conceptos…»: lo que usa el centro, para los avisos.</summary>
    public static string DescribirUso(UsoCentroCoste u)
    {
        var partes = new List<string>();
        void Poner(int n, string uno, string varios) { if (n > 0) partes.Add(n == 1 ? $"1 {uno}" : $"{n.ToString("N0", CultureInfo.GetCultureInfo("es-ES"))} {varios}"); }
        Poner(u.Apuntes, "apunte", "apuntes");
        Poner(u.Activos, "activo", "activos");
        Poner(u.FacturasCompra, "factura de compra", "facturas de compra");
        Poner(u.FacturasVenta, "factura de venta", "facturas de venta");
        Poner(u.Programadas, "factura programada", "facturas programadas");
        Poner(u.Conceptos, "concepto", "conceptos");
        Poner(u.Subcuentas, "subcuenta", "subcuentas");
        Poner(u.Proveedores, "proveedor", "proveedores");
        Poner(u.MovimientosBanco, "movimiento del banco", "movimientos del banco");
        Poner(u.TextosClave, "texto clave de compras", "textos clave de compras");
        Poner(u.ApuntesBorrados, "apunte borrado", "apuntes borrados");
        return partes.Count == 0 ? "nada" : string.Join(", ", partes);
    }

    // ---------- árbol ----------
    /// <summary>
    /// Vuelve a calcular ruta, nivel, orden entre hermanos (por código), ruta de orden y raíz de todos los centros de la sociedad, con los
    /// <paramref name="cambios"/> de padre y código aplicados, y guarda lo que cambia. Los códigos y rutas que cambian pasan antes por un valor
    /// provisional, para que los índices únicos no choquen a mitad (por ejemplo, al intercambiar dos códigos).
    /// </summary>
    internal static async Task ReordenarAsync(ISesionDatos s, string idSociedad, IReadOnlyDictionary<int, (int? Padre, string Codigo)>? cambios = null)
    {
        var filas = await s.ConsultarAsync(
            "SELECT IdCentroCoste, IdCentroCostePadre, Codigo, RutaJerarquica, Nivel, RutaOrden, Orden, IdCentroCosteRaiz FROM CentrosCoste WHERE IdSociedad = ?",
            f => new PosicionCentro(f.Entero("IdCentroCoste"), f.EnteroNulo("IdCentroCostePadre"), (f.Texto("Codigo") ?? "").Trim(), f.Texto("RutaJerarquica") ?? "",
                f.Entero("Nivel"), f.Texto("RutaOrden") ?? "", Convert.ToInt16(f.Valor("Orden"), CultureInfo.InvariantCulture), f.EnteroNulo("IdCentroCosteRaiz") ?? 0),
            idSociedad);
        var nodos = filas.Select(f => cambios is not null && cambios.TryGetValue(f.Id, out var c) ? new NodoCentro(f.Id, c.Padre, c.Codigo) : new NodoCentro(f.Id, f.IdPadre, f.Codigo));
        var nuevas = ArbolCentrosCoste.Calcular(nodos);
        var antes = filas.ToDictionary(f => f.Id);
        var cambian = nuevas.Values.Where(n => antes[n.Id] != n).ToList();
        var renombran = cambian.Where(n => n.Codigo != antes[n.Id].Codigo || n.RutaJerarquica != antes[n.Id].RutaJerarquica).ToList();
        foreach (var n in renombran)
            await s.EjecutarAsync("UPDATE CentrosCoste SET Codigo = ?, RutaJerarquica = ? WHERE IdCentroCoste = ?", $"~{n.Id}", $"~{n.Id}", n.Id);
        foreach (var n in cambian)
            await s.EjecutarAsync(
                "UPDATE CentrosCoste SET IdCentroCostePadre = ?, Codigo = ?, RutaJerarquica = ?, Nivel = ?, RutaOrden = ?, Orden = ?, IdCentroCosteRaiz = ? WHERE IdCentroCoste = ?",
                n.IdPadre, n.Codigo, n.RutaJerarquica, (byte)Math.Min(n.Nivel, 255), n.RutaOrden, n.Orden, n.IdRaiz, n.Id);
    }

    private static List<NodoCentro> Nodos(IEnumerable<CentroCosteFicha> centros) =>
        centros.Select(c => new NodoCentro(c.IdCentroCoste, c.IdCentroCostePadre, c.Codigo)).ToList();

    private static string Lista(IEnumerable<int> ids) => string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture)));

    private static async Task<Error?> ComprobarActividadAsync(ISesionDatos s, string idSociedad, int idActividad) =>
        await s.ConsultarPrimeroAsync("SELECT Activa FROM Actividades WHERE IdActividad = ? AND IdSociedad = ?", f => (bool?)(!f.EsNulo("Activa") && f.Logico("Activa")), idActividad, idSociedad) switch
        {
            true => null,
            false => new Error("CentrosCoste.ActividadInactiva", "La actividad de IVA elegida está inactiva.", null, "Una actividad inactiva no se puede dar a un centro.",
                "Elige otra actividad o «Heredar», o reactívala en Parámetros y tablas › Actividades."),
            _ => new Error("CentrosCoste.ActividadNoValida", "La actividad de IVA elegida no es de esta sociedad.", null, "Cada sociedad tiene sus actividades.",
                "Elige una actividad de la lista o «Heredar»."),
        };

    private static Error NoExiste(int id) => new("CentrosCoste.NoExiste", "El centro de coste ya no existe en esta sociedad.", $"Centro de coste {id}",
        "Puede que otro operador lo haya eliminado o movido a otra sociedad.", "Pulsa Actualizar para volver a leer el árbol.");

    internal static Error CodigoRepetido(string codigo, string nombreOtro, string libre) => new("CentrosCoste.Repetido",
        $"El código {codigo} ya lo tiene el centro {nombreOtro}.", $"Centro {codigo}",
        "El código de un centro no se repite en la sociedad, para que en el Mayor, el Diario y Activos no signifique dos centros.",
        $"Elige otro código; el siguiente libre con el prefijo de su padre es {libre}.");
}
