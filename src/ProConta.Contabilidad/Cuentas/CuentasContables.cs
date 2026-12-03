using ProConta.Datos.Persistencia;
using ProConta.Nucleo.Contexto;
using ProConta.Nucleo.Resultados;

namespace ProConta.Contabilidad.Cuentas;

/// <summary>Naturaleza del saldo (columna Naturaleza): 0 sin definir, 1 deudora, 2 acreedora.</summary>
public enum Naturaleza : byte
{
    SinDefinir = 0,
    Deudora = 1,
    Acreedora = 2
}

/// <summary>
/// Cuenta de un ejercicio (tabla CuentasContables) ligada a su identidad permanente
/// (IdentidadesContables). Un mismo código en ejercicios distintos son cuentas distintas.
/// </summary>
public sealed record CuentaContable(
    int IdCuentaContable,
    int IdIdentidadContable,
    int IdSociedadEjercicio,
    int? IdCuentaPadre,
    string Codigo,
    string Nombre,
    bool EstaActiva,
    bool EstaBloqueada,
    bool EsImputable,
    int? IdCentroCostePredeterminado,
    decimal SaldoInicial,
    decimal SaldoActual,
    int NumeroApuntes,
    string? Descripcion = null);

/// <summary>Datos para dar de alta una cuenta nueva (con identidad nueva).</summary>
public sealed record AltaCuenta(string Codigo, string Nombre, int? IdCuentaPadre = null, int? IdTipoCuentaContable = null,
    Naturaleza Naturaleza = Naturaleza.SinDefinir, bool EsImputable = true, int? IdCentroCostePredeterminado = null, string? Descripcion = null);

/// <summary>
/// Contrato del ente CuentaContable: resolver por ejercicio y código exacto, comprobar que una cuenta
/// admite apuntes, alta con reserva histórica de código, y reconstruir la caché de saldos.
/// </summary>
public interface ICatalogoCuentas
{
    Task<CuentaContable?> ObtenerAsync(int idCuentaContable);

    /// <summary>Cuenta del ejercicio con ese código exacto, o error explicado si no existe.</summary>
    Task<Resultado<CuentaContable>> ResolverAsync(ContextoSociedadEjercicio contexto, string codigo);

    /// <summary>Cuentas del ejercicio, opcionalmente por prefijo de código.</summary>
    Task<IReadOnlyList<CuentaContable>> ListarAsync(ContextoSociedadEjercicio contexto, string? prefijo = null);

    Task<Resultado<CuentaContable>> AltaAsync(ContextoSociedadEjercicio contexto, AltaCuenta alta);

    /// <summary>Cuenta de una identidad en el ejercicio del contexto, o null si la identidad aún no tiene cuenta en él.</summary>
    Task<CuentaContable?> CuentaDeIdentidadAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable);

    /// <summary>Cuenta de la identidad en su ejercicio más reciente (para proponer código y nombre), o null si no tiene ninguna.</summary>
    Task<CuentaContable?> UltimaCuentaDeIdentidadAsync(int idIdentidadContable);

    /// <summary>
    /// Alta en el ejercicio del contexto de la cuenta de una identidad que ya existe en otro ejercicio de la sociedad,
    /// por defecto con el código y el nombre de su ejercicio más reciente. Respeta la reserva histórica de códigos: el
    /// código puede ser el reservado para esa identidad o uno libre (que queda reservado), nunca el de otra identidad.
    /// </summary>
    Task<Resultado<CuentaContable>> AltaEnEjercicioAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, string? codigo = null, string? nombre = null);

    /// <summary>
    /// Siguiente código libre de subcuenta de <paramref name="cuenta"/> (tres cifras) en el ejercicio, sin usar los
    /// reservados de la sociedad (<see cref="BuscadorCuentas.SiguienteCodigo"/>). Null si no queda ninguno.
    /// </summary>
    Task<string?> SiguienteSubcuentaAsync(ContextoSociedadEjercicio contexto, string cuenta);

    /// <summary>
    /// Alta de una subcuenta imputable con ese código y nombre, colgada de la cuenta existente del ejercicio cuyo código es
    /// el prefijo más largo del suyo (p. ej. 6590000 de la 659). La usan las cuentas configuradas en parámetros que aún no
    /// existen, al usarlas por primera vez (propietario 2026-11-07 11:59).
    /// </summary>
    Task<Resultado<CuentaContable>> AltaSubcuentaAsync(ContextoSociedadEjercicio contexto, string codigo, string nombre) =>
        Task.FromResult(Resultado<CuentaContable>.Fallo(new Error("Cuentas.NoDisponible", "Este catálogo no da de alta subcuentas.", $"Cuenta {codigo}", null,
            "Es un fallo del programa, no de tus datos: copia este aviso y pásalo a quien te da soporte.")));

    /// <summary>
    /// Como <see cref="AltaSubcuentaAsync(ContextoSociedadEjercicio, string, string)"/>, pero si el código ya se usó en otro ejercicio de la
    /// sociedad (está reservado para una cuenta), trae al ejercicio esa misma cuenta con su nombre en lugar de fallar: un código reservado
    /// es siempre la misma cuenta. Lo usa «Auto» de Parámetros › Ejercicios (plataforma/mantenimiento 2026-11-18).
    /// </summary>
    Task<Resultado<CuentaContable>> AltaOTraerSubcuentaAsync(ContextoSociedadEjercicio contexto, string codigo, string nombre) =>
        AltaSubcuentaAsync(contexto, codigo, nombre);

    /// <summary>
    /// Cambia el código de una cuenta (en todos los ejercicios de su identidad) a <paramref name="nuevoCodigo"/>, solo si
    /// no tiene ningún apunte en ninguno: así una 410 que pasa a 400 antes de su primer asiento no deja una subcuenta sin
    /// usar (propietario 2026-11-07 11:59). Mueve la reserva del código y cuelga la cuenta de su nuevo padre.
    /// </summary>
    Task<Resultado<CuentaContable>> CambiarCodigoSinApuntesAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, string nuevoCodigo) =>
        Task.FromResult(Resultado<CuentaContable>.Fallo(new Error("Cuentas.NoDisponible", "Este catálogo no cambia códigos.", $"Cuenta {nuevoCodigo}", null,
            "Es un fallo del programa, no de tus datos: copia este aviso y pásalo a quien te da soporte.")));

    /// <summary>
    /// Alta de una subcuenta con todos sus datos (nombre, descripción, centro de coste predeterminado…) colgada, si
    /// <see cref="AltaCuenta.IdCuentaPadre"/> es null, de la cuenta del ejercicio cuyo código es el prefijo más largo del suyo
    /// (subcuentas generadas por plantilla de activos, activos 2026-11-12 11:45).
    /// </summary>
    Task<Resultado<CuentaContable>> AltaSubcuentaAsync(ContextoSociedadEjercicio contexto, AltaCuenta alta) =>
        Task.FromResult(Resultado<CuentaContable>.Fallo(new Error("Cuentas.NoDisponible", "Este catálogo no da de alta subcuentas.", $"Cuenta {alta.Codigo}", null,
            "Es un fallo del programa, no de tus datos: copia este aviso y pásalo a quien te da soporte.")));

    /// <summary>Cambia el nombre de una cuenta de un ejercicio (no toca las de otros ejercicios de su identidad).</summary>
    Task<Resultado> CambiarNombreAsync(int idCuentaContable, string nombre) =>
        Task.FromResult(Resultado.Fallo(new Error("Cuentas.NoDisponible", "Este catálogo no cambia nombres.", $"Cuenta {idCuentaContable}", null,
            "Es un fallo del programa, no de tus datos: copia este aviso y pásalo a quien te da soporte.")));

    /// <summary>
    /// Borra una cuenta que nunca ha tenido apuntes (cuenta-contable 2026-11-12 11:45): sus cuentas en todos los ejercicios,
    /// la reserva de su código y su identidad, solo si ninguna tiene apuntes ni saldo inicial. <paramref name="liberarUsos"/>
    /// corre dentro de la misma transacción antes de borrar, para que el área que la usa quite su referencia (p. ej. la
    /// subcuenta de un activo); si otra tabla sigue usando la identidad, no se borra nada y se explica.
    /// </summary>
    Task<Resultado> EliminarSinApuntesAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, Func<ISesionDatos, Task>? liberarUsos = null) =>
        Task.FromResult(Resultado.Fallo(new Error("Cuentas.NoDisponible", "Este catálogo no borra cuentas.", $"Identidad {idIdentidadContable}", null,
            "Es un fallo del programa, no de tus datos: copia este aviso y pásalo a quien te da soporte.")));

    /// <summary>
    /// Borra una subcuenta sin movimientos desde <paramref name="desde"/> (la de un rol que se quita, terceros/roles 2026-11-16):
    /// falla si tiene apuntes con fecha contable desde ese día o saldo inicial en un ejercicio de ese año o posterior. Si nunca
    /// ha tenido apuntes ni saldo inicial se borra del todo (todos sus ejercicios, la reserva del código y la identidad); si
    /// tiene apuntes más antiguos, solo se borran sus cuentas de los ejercicios donde está vacía y se conserva la identidad
    /// con su historia. <paramref name="liberarUsos"/> corre dentro de la transacción antes de borrar, con true si el borrado
    /// es completo, para que el área que la usa quite su referencia.
    /// </summary>
    Task<Resultado<BorradoCuenta>> EliminarSinMovimientosDesdeAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, DateTime desde,
        Func<ISesionDatos, bool, Task>? liberarUsos = null) =>
        Task.FromResult(Resultado<BorradoCuenta>.Fallo(new Error("Cuentas.NoDisponible", "Este catálogo no borra cuentas.", $"Identidad {idIdentidadContable}", null,
            "Es un fallo del programa, no de tus datos: copia este aviso y pásalo a quien te da soporte.")));
}

/// <summary>Resultado de <see cref="ICatalogoCuentas.EliminarSinMovimientosDesdeAsync"/>: qué cuenta y en qué ejercicios se ha borrado.</summary>
/// <param name="Completo">True si se ha borrado en todos sus ejercicios, con su identidad y la reserva de su código.</param>
/// <param name="Ejercicios">Años de los ejercicios en que se ha borrado (vacío si no había ninguno sin apuntes).</param>
public sealed record BorradoCuenta(string Codigo, string Nombre, bool Completo, IReadOnlyList<int> Ejercicios);

public static class ReglasCuenta
{
    public const int LongitudMaximaCodigo = 30;
    public const int LongitudMaximaNombre = 150;

    /// <summary>Descripción de la cuenta (NEXMAE en el ERP), opcional.</summary>
    public const int LongitudMaximaDescripcion = 255;

    /// <summary>Una cuenta inexistente, inactiva, bloqueada o no imputable no recibe apuntes nuevos (RF-CUE-01).</summary>
    public static Resultado AdmiteApuntes(CuentaContable cuenta)
    {
        string? causa = !cuenta.EstaActiva ? "está inactiva" : cuenta.EstaBloqueada ? "está bloqueada" : !cuenta.EsImputable ? "no es imputable (es una cuenta de agrupación)" : null;
        return causa is null
            ? Resultado.Correcto()
            : Resultado.Fallo(new Error("Cuentas.NoAdmiteApuntes", $"La cuenta {cuenta.Codigo} {cuenta.Nombre} no admite apuntes.",
                $"Cuenta {cuenta.Codigo}", $"La cuenta {causa}.",
                cuenta.EsImputable ? "Usa otra cuenta o pide que la activen o desbloqueen." : "Usa una subcuenta imputable de esta cuenta."));
    }
}

public sealed class CatalogoCuentasAccess(IBaseDatos bd) : ICatalogoCuentas
{
    private const string Columnas =
        "IdCuentaContable, IdIdentidadContable, IdSociedadEjercicio, IdCuentaPadre, Codigo, Nombre, EstaActiva, EstaBloqueada, EsImputable, IdCentroCostePredeterminado, SaldoInicial, SaldoActual, NumeroApuntes, Descripcion";

    public Task<CuentaContable?> ObtenerAsync(int idCuentaContable) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM CuentasContables WHERE IdCuentaContable = ?", Mapear, idCuentaContable));

    public async Task<Resultado<CuentaContable>> ResolverAsync(ContextoSociedadEjercicio contexto, string codigo)
    {
        var texto = (codigo ?? "").Trim();
        var cuenta = await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            $"SELECT {Columnas} FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", Mapear, contexto.IdSociedadEjercicio, texto));
        return cuenta is not null
            ? Resultado<CuentaContable>.Correcto(cuenta)
            : Resultado<CuentaContable>.Fallo(new Error("Cuentas.NoExiste", $"No existe la cuenta {texto} en el ejercicio {contexto.Ejercicio}.",
                $"Cuenta {texto}", "No hay ninguna cuenta con ese código exacto en este ejercicio.",
                "Revisa el código o da de alta la cuenta en este ejercicio."));
    }

    public Task<IReadOnlyList<CuentaContable>> ListarAsync(ContextoSociedadEjercicio contexto, string? prefijo = null) =>
        bd.EjecutarAsync(s => string.IsNullOrWhiteSpace(prefijo)
            ? s.ConsultarAsync($"SELECT {Columnas} FROM CuentasContables WHERE IdSociedadEjercicio = ? ORDER BY Codigo", Mapear, contexto.IdSociedadEjercicio)
            : s.ConsultarAsync($"SELECT {Columnas} FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo LIKE ? ORDER BY Codigo", Mapear,
                contexto.IdSociedadEjercicio, prefijo.Trim().Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%"));

    public Task<Resultado<CuentaContable>> AltaAsync(ContextoSociedadEjercicio contexto, AltaCuenta alta) =>
        bd.EnTransaccionAsync(async s =>
        {
            var codigo = (alta.Codigo ?? "").Trim();
            var nombre = (alta.Nombre ?? "").Trim();
            var descripcion = string.IsNullOrWhiteSpace(alta.Descripcion) ? null : alta.Descripcion.Trim();
            var registro = $"Cuenta {codigo}";
            if (codigo.Length == 0 || codigo.Length > ReglasCuenta.LongitudMaximaCodigo || !codigo.All(char.IsAsciiDigit))
                return Fallo("Cuentas.CodigoNoValido", $"El código de cuenta «{codigo}» no es válido.", registro,
                    $"Debe tener solo cifras, entre 1 y {ReglasCuenta.LongitudMaximaCodigo}.", "Escribe el código con cifras, por ejemplo 4300001.");
            if (nombre.Length == 0 || nombre.Length > ReglasCuenta.LongitudMaximaNombre)
                return Fallo("Cuentas.NombreNoValido", "Falta el nombre de la cuenta o es demasiado largo.", registro,
                    $"Debe tener entre 1 y {ReglasCuenta.LongitudMaximaNombre} caracteres.", "Escribe el nombre de la cuenta.");
            if (descripcion is { Length: > ReglasCuenta.LongitudMaximaDescripcion })
                return Fallo("Cuentas.DescripcionNoValida", "La descripción de la cuenta es demasiado larga.", registro,
                    $"Puede tener hasta {ReglasCuenta.LongitudMaximaDescripcion} caracteres.", "Acorta la descripción.");

            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", contexto.IdSociedadEjercicio, codigo)) > 0)
                return Fallo("Cuentas.Repetida", $"La cuenta {codigo} ya existe en el ejercicio {contexto.Ejercicio}.", registro,
                    "El código es único dentro de cada ejercicio.", "Usa la cuenta que ya existe o elige otro código.");
            var reservada = await s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ?",
                f => (int?)f.Entero("IdIdentidadContable"), contexto.IdSociedad, codigo);
            if (reservada is not null)
                return Fallo("Cuentas.CodigoReservado", $"El código {codigo} ya se usó en otro ejercicio para otra cuenta de esta sociedad.", registro,
                    "Los códigos usados se reservan para no confundir cuentas distintas en el histórico.",
                    "Si es la misma cuenta, cópiala desde el ejercicio en que existe; si es otra, elige otro código.");

            if (alta.IdCuentaPadre is int padre)
            {
                var ejercicioPadre = await s.EscalarAsync("SELECT IdSociedadEjercicio FROM CuentasContables WHERE IdCuentaContable = ?", padre);
                if (ejercicioPadre is null || Convert.ToInt32(ejercicioPadre) != contexto.IdSociedadEjercicio)
                    return Fallo("Cuentas.PadreNoValido", "La cuenta padre no existe en este ejercicio.", registro,
                        "La jerarquía de cuentas es de cada ejercicio.", "Elige una cuenta padre del mismo ejercicio.");
            }

            var hoy = DateTime.Today;
            await s.EjecutarAsync("INSERT INTO IdentidadesContables (IdSociedad, IdTipoCuentaContable, Naturaleza, FechaAlta) VALUES (?, ?, ?, ?)",
                contexto.IdSociedad, alta.IdTipoCuentaContable, (byte)alta.Naturaleza, hoy);
            var identidad = await s.UltimoIdAsync();
            await s.EjecutarAsync(
                "INSERT INTO CuentasContables (IdIdentidadContable, IdSociedadEjercicio, IdCuentaPadre, Codigo, Nombre, EstaActiva, EstaBloqueada, EsImputable, IdCentroCostePredeterminado, SaldoInicial, SaldoActual, NumeroApuntes, Descripcion) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                identidad, contexto.IdSociedadEjercicio, alta.IdCuentaPadre, codigo, nombre, true, false, alta.EsImputable, alta.IdCentroCostePredeterminado, 0m, 0m, 0, descripcion);
            var id = await s.UltimoIdAsync();
            await s.EjecutarAsync("INSERT INTO CodigosContablesReservados (IdSociedad, Codigo, IdIdentidadContable, FechaPrimeraAsignacion) VALUES (?, ?, ?, ?)",
                contexto.IdSociedad, codigo, identidad, hoy);
            return Resultado<CuentaContable>.Correcto(new CuentaContable(id, identidad, contexto.IdSociedadEjercicio, alta.IdCuentaPadre, codigo, nombre,
                true, false, alta.EsImputable, alta.IdCentroCostePredeterminado, 0m, 0m, 0, descripcion));
        });

    public Task<string?> SiguienteSubcuentaAsync(ContextoSociedadEjercicio contexto, string cuenta) =>
        bd.EjecutarAsync(async s =>
        {
            var prefijo = (cuenta ?? "").Trim();
            if (prefijo.Length == 0 || !prefijo.All(char.IsAsciiDigit)) return null;
            var like = prefijo + "%";
            var enEjercicio = await s.ConsultarAsync("SELECT Codigo FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo LIKE ?",
                f => f.Texto("Codigo") ?? "", contexto.IdSociedadEjercicio, like);
            var reservados = await s.ConsultarAsync("SELECT Codigo FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo LIKE ?",
                f => f.Texto("Codigo") ?? "", contexto.IdSociedad, like);
            return BuscadorCuentas.SiguienteCodigo(prefijo, enEjercicio.Concat(reservados).Select(c => c.Trim()));
        });

    /// <summary>Cuenta del ejercicio cuyo código es el prefijo más largo de <paramref name="codigo"/> (su padre natural).</summary>
    private static async Task<int?> PadrePorPrefijoAsync(ISesionDatos s, int idSociedadEjercicio, string codigo)
    {
        for (var n = codigo.Length - 1; n >= 1; n--)
        {
            var id = await s.EscalarAsync("SELECT TOP 1 IdCuentaContable FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", idSociedadEjercicio, codigo[..n]);
            if (id is not null and not DBNull) return Convert.ToInt32(id, System.Globalization.CultureInfo.InvariantCulture);
        }
        return null;
    }

    public async Task<Resultado<CuentaContable>> AltaSubcuentaAsync(ContextoSociedadEjercicio contexto, string codigo, string nombre)
    {
        var limpio = (codigo ?? "").Trim();
        var padre = limpio.Length == 0 ? null : await bd.EjecutarAsync(s => PadrePorPrefijoAsync(s, contexto.IdSociedadEjercicio, limpio));
        return await AltaAsync(contexto, new AltaCuenta(limpio, nombre, padre));
    }

    public async Task<Resultado<CuentaContable>> AltaOTraerSubcuentaAsync(ContextoSociedadEjercicio contexto, string codigo, string nombre)
    {
        var limpio = (codigo ?? "").Trim();
        var reservada = limpio.Length == 0 ? null : await bd.EjecutarAsync(s => s.ConsultarPrimeroAsync(
            "SELECT IdIdentidadContable FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ?", f => (int?)f.Entero("IdIdentidadContable"), contexto.IdSociedad, limpio));
        if (reservada is not int identidad) return await AltaSubcuentaAsync(contexto, limpio, nombre);
        var traida = await AltaEnEjercicioAsync(contexto, identidad, limpio);
        if (!traida.EsCorrecto) return traida;
        // Colgada de su cuenta padre del ejercicio, como las que se dan de alta (AltaEnEjercicioAsync la deja sin padre).
        var padre = await bd.EjecutarAsync(s => PadrePorPrefijoAsync(s, contexto.IdSociedadEjercicio, limpio));
        if (padre is int idPadre)
        {
            await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasContables SET IdCuentaPadre = ? WHERE IdCuentaContable = ?", idPadre, traida.Valor.IdCuentaContable));
            return Resultado<CuentaContable>.Correcto(traida.Valor with { IdCuentaPadre = idPadre });
        }
        return traida;
    }

    public async Task<Resultado<CuentaContable>> AltaSubcuentaAsync(ContextoSociedadEjercicio contexto, AltaCuenta alta)
    {
        var limpio = (alta.Codigo ?? "").Trim();
        var padre = alta.IdCuentaPadre ?? (limpio.Length == 0 ? null : await bd.EjecutarAsync(s => PadrePorPrefijoAsync(s, contexto.IdSociedadEjercicio, limpio)));
        return await AltaAsync(contexto, alta with { Codigo = limpio, IdCuentaPadre = padre });
    }

    public async Task<Resultado> CambiarNombreAsync(int idCuentaContable, string nombre)
    {
        var limpio = (nombre ?? "").Trim();
        if (limpio.Length == 0 || limpio.Length > ReglasCuenta.LongitudMaximaNombre)
            return Resultado.Fallo(new Error("Cuentas.NombreNoValido", "Falta el nombre de la cuenta o es demasiado largo.", $"Cuenta {idCuentaContable}",
                $"Debe tener entre 1 y {ReglasCuenta.LongitudMaximaNombre} caracteres.", "Escribe un nombre más corto."));
        var filas = await bd.EjecutarAsync(s => s.EjecutarAsync("UPDATE CuentasContables SET Nombre = ? WHERE IdCuentaContable = ?", limpio, idCuentaContable));
        return filas > 0 ? Resultado.Correcto()
            : Resultado.Fallo(new Error("Cuentas.NoExiste", "La cuenta que hay que renombrar no existe.", $"Cuenta {idCuentaContable}",
                "Otra persona la ha borrado o cambiado mientras la editabas.", "Pulsa Actualizar (F5) en el Plan de cuentas y vuelve a buscarla."));
    }

    public async Task<Resultado> EliminarSinApuntesAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, Func<ISesionDatos, Task>? liberarUsos = null)
    {
        try
        {
            return await bd.EnTransaccionAsync(async s =>
            {
                var cuentas = await s.ConsultarAsync("SELECT IdCuentaContable, IdSociedadEjercicio, Codigo, SaldoInicial FROM CuentasContables WHERE IdIdentidadContable = ?",
                    f => (Id: f.Entero("IdCuentaContable"), Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: f.Texto("Codigo")?.Trim() ?? "", Inicial: f.Decimal("SaldoInicial")),
                    idIdentidadContable);
                var codigo = cuentas.Select(c => c.Codigo).FirstOrDefault() ?? "";
                var registro = $"Cuenta {codigo}";
                foreach (var c in cuentas)
                {
                    var apuntes = Convert.ToInt32(await s.EscalarAsync(
                        "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?",
                        c.Ejercicio, c.Codigo), System.Globalization.CultureInfo.InvariantCulture);
                    if (apuntes > 0 || c.Inicial != 0m)
                        return Resultado.Fallo(new Error("Cuentas.ConApuntes", $"La cuenta {c.Codigo} tiene apuntes y no se borra.", registro,
                            "Solo se borran las cuentas que nunca han tenido apuntes ni saldo inicial.", "Déjala como está: sus apuntes la necesitan."));
                }
                if (liberarUsos is not null) await liberarUsos(s);
                await s.EjecutarAsync("DELETE FROM CuentasContables WHERE IdIdentidadContable = ?", idIdentidadContable);
                await s.EjecutarAsync("DELETE FROM CodigosContablesReservados WHERE IdSociedad = ? AND IdIdentidadContable = ?", contexto.IdSociedad, idIdentidadContable);
                await s.EjecutarAsync("DELETE FROM IdentidadesContables WHERE IdIdentidadContable = ?", idIdentidadContable);
                return Resultado.Correcto();
            });
        }
        catch (IntegridadReferencialException e)
        {
            return Resultado.Fallo(new Error("Cuentas.EnUso", "La cuenta no se borra porque la usa otro registro (un tercero, un parámetro, otra cuenta…).",
                $"Identidad {idIdentidadContable}", e.Error.Mensaje, "Quita antes ese uso o deja la cuenta como está."));
        }
    }

    public async Task<Resultado<BorradoCuenta>> EliminarSinMovimientosDesdeAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, DateTime desde,
        Func<ISesionDatos, bool, Task>? liberarUsos = null)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            return await bd.EnTransaccionAsync(async s =>
            {
                var cuentas = await s.ConsultarAsync(
                    "SELECT c.IdCuentaContable, c.IdSociedadEjercicio, c.Codigo, c.Nombre, c.SaldoInicial, se.Ejercicio FROM CuentasContables AS c " +
                    "INNER JOIN SociedadesEjercicios AS se ON c.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE c.IdIdentidadContable = ? ORDER BY se.Ejercicio DESC",
                    f => (Id: f.Entero("IdCuentaContable"), Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: f.Texto("Codigo")?.Trim() ?? "", Nombre: f.Texto("Nombre")?.Trim() ?? "",
                        Inicial: f.Decimal("SaldoInicial"), Anio: int.TryParse(f.Texto("Ejercicio"), System.Globalization.NumberStyles.Integer, inv, out var anio) ? anio : 0),
                    idIdentidadContable);
                if (cuentas.Count == 0)
                    return Resultado<BorradoCuenta>.Fallo(new Error("Cuentas.NoExiste", "La cuenta que hay que borrar no existe.", $"Identidad {idIdentidadContable}",
                        "Otra persona la ha borrado mientras la tenías en pantalla.", "Pulsa Actualizar (F5) en el Plan de cuentas: si ya no aparece, no hay nada que borrar."));
                var codigo = cuentas[0].Codigo;
                var nombre = cuentas[0].Nombre;
                var registro = $"Cuenta {codigo}";
                var vacias = new List<(int Id, int Anio)>();
                foreach (var c in cuentas)
                {
                    var apuntes = Convert.ToInt32(await s.EscalarAsync(
                        "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?",
                        c.Ejercicio, c.Codigo), inv);
                    var recientes = apuntes == 0 ? 0 : Convert.ToInt32(await s.EscalarAsync(
                        "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ? AND a.FechaContable >= ?",
                        c.Ejercicio, c.Codigo, desde.Date), inv);
                    if (recientes > 0 || (c.Inicial != 0m && c.Anio >= desde.Year))
                        return Resultado<BorradoCuenta>.Fallo(new Error("Cuentas.ConMovimientosRecientes",
                            $"La cuenta {c.Codigo} tiene movimientos desde el {desde:dd/MM/yyyy} y no se borra.", registro,
                            recientes > 0 ? $"Tiene {recientes} apuntes en el ejercicio {c.Anio}." : $"Tiene saldo inicial en el ejercicio {c.Anio}.",
                            "Se conserva para no perder su historia; queda sin usar mientras el rol esté quitado."));
                    if (apuntes == 0 && c.Inicial == 0m) vacias.Add((c.Id, c.Anio));
                }
                var completo = vacias.Count == cuentas.Count;
                if (vacias.Count == 0) return Resultado<BorradoCuenta>.Correcto(new BorradoCuenta(codigo, nombre, false, []));
                if (liberarUsos is not null) await liberarUsos(s, completo);
                foreach (var (id, _) in vacias) await s.EjecutarAsync("DELETE FROM CuentasContables WHERE IdCuentaContable = ?", id);
                if (completo)
                {
                    await s.EjecutarAsync("DELETE FROM CodigosContablesReservados WHERE IdSociedad = ? AND IdIdentidadContable = ?", contexto.IdSociedad, idIdentidadContable);
                    await s.EjecutarAsync("DELETE FROM IdentidadesContables WHERE IdIdentidadContable = ?", idIdentidadContable);
                }
                return Resultado<BorradoCuenta>.Correcto(new BorradoCuenta(codigo, nombre, completo, vacias.Select(v => v.Anio).OrderBy(a => a).ToList()));
            });
        }
        catch (IntegridadReferencialException e)
        {
            return Resultado<BorradoCuenta>.Fallo(new Error("Cuentas.EnUso", "La cuenta no se borra porque la usa otro registro (un parámetro, una factura, otra cuenta…).",
                $"Identidad {idIdentidadContable}", e.Error.Mensaje, "Se conserva; si sobra, bórrala desde el plan de cuentas cuando quites ese uso."));
        }
    }

    public Task<Resultado<CuentaContable>> CambiarCodigoSinApuntesAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, string nuevoCodigo) =>
        bd.EnTransaccionAsync(async s =>
        {
            var codigo = (nuevoCodigo ?? "").Trim();
            var registro = $"Cuenta {codigo}";
            Resultado<CuentaContable> Fallo(string c, string m, string? causa = null, string? accion = null) => Resultado<CuentaContable>.Fallo(new Error(c, m, registro, causa, accion));
            if (codigo.Length == 0 || codigo.Length > ReglasCuenta.LongitudMaximaCodigo || !codigo.All(char.IsAsciiDigit))
                return Fallo("Cuentas.CodigoNoValido", $"El código de cuenta «{codigo}» no es válido.");
            var cuentas = await s.ConsultarAsync("SELECT IdCuentaContable, IdSociedadEjercicio, Codigo FROM CuentasContables WHERE IdIdentidadContable = ?",
                f => (Id: f.Entero("IdCuentaContable"), Ejercicio: f.Entero("IdSociedadEjercicio"), Codigo: f.Texto("Codigo")?.Trim() ?? ""), idIdentidadContable);
            if (cuentas.Count == 0) return Fallo("Cuentas.NoExiste", "La cuenta que hay que cambiar no existe.");
            foreach (var c in cuentas)
            {
                var apuntes = Convert.ToInt32(await s.EscalarAsync(
                    "SELECT COUNT(*) FROM Apuntes AS ap INNER JOIN Asientos AS a ON ap.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND ap.CuentaContable = ?",
                    c.Ejercicio, c.Codigo), System.Globalization.CultureInfo.InvariantCulture);
                if (apuntes > 0)
                    return Fallo("Cuentas.ConApuntes", $"La cuenta {c.Codigo} ya tiene apuntes y no se le cambia el código.", "El código forma parte de sus apuntes.",
                        "Crea una cuenta nueva con el código que quieres.");
                if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", c.Ejercicio, codigo),
                        System.Globalization.CultureInfo.InvariantCulture) > 0)
                    return Fallo("Cuentas.Repetida", $"La cuenta {codigo} ya existe.", "El código es único dentro de cada ejercicio.", "Elige otro código.");
            }
            var reservada = await s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ?",
                f => (int?)f.Entero("IdIdentidadContable"), contexto.IdSociedad, codigo);
            if (reservada is int otra && otra != idIdentidadContable)
                return Fallo("Cuentas.CodigoReservado", $"El código {codigo} ya se usó para otra cuenta de esta sociedad.", null, "Elige otro código.");
            foreach (var c in cuentas)
            {
                var padre = await PadrePorPrefijoAsync(s, c.Ejercicio, codigo);
                await s.EjecutarAsync("UPDATE CuentasContables SET Codigo = ?, IdCuentaPadre = ? WHERE IdCuentaContable = ?", codigo, padre, c.Id);
                await s.EjecutarAsync("DELETE FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ? AND IdIdentidadContable = ?", contexto.IdSociedad, c.Codigo, idIdentidadContable);
            }
            if (reservada is null)
                await s.EjecutarAsync("INSERT INTO CodigosContablesReservados (IdSociedad, Codigo, IdIdentidadContable, FechaPrimeraAsignacion) VALUES (?, ?, ?, ?)",
                    contexto.IdSociedad, codigo, idIdentidadContable, DateTime.Today);
            var actual = await s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ?",
                Mapear, contexto.IdSociedadEjercicio, idIdentidadContable);
            return actual is null ? Fallo("Cuentas.NoExiste", "La cuenta no existe en este ejercicio.") : Resultado<CuentaContable>.Correcto(actual);
        });

    public Task<CuentaContable?> CuentaDeIdentidadAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable) =>
        bd.EjecutarAsync(s => s.ConsultarPrimeroAsync($"SELECT {Columnas} FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ? ORDER BY IdCuentaContable",
            Mapear, contexto.IdSociedadEjercicio, idIdentidadContable));

    public Task<CuentaContable?> UltimaCuentaDeIdentidadAsync(int idIdentidadContable) =>
        bd.EjecutarAsync(s => UltimaAsync(s, idIdentidadContable));

    private static Task<CuentaContable?> UltimaAsync(ISesionDatos s, int idIdentidadContable) =>
        s.ConsultarPrimeroAsync(
            "SELECT c.IdCuentaContable, c.IdIdentidadContable, c.IdSociedadEjercicio, c.IdCuentaPadre, c.Codigo, c.Nombre, c.EstaActiva, c.EstaBloqueada, c.EsImputable, " +
            "c.IdCentroCostePredeterminado, c.SaldoInicial, c.SaldoActual, c.NumeroApuntes, c.Descripcion FROM CuentasContables AS c INNER JOIN SociedadesEjercicios AS se " +
            "ON c.IdSociedadEjercicio = se.IdSociedadEjercicio WHERE c.IdIdentidadContable = ? ORDER BY se.Ejercicio DESC, c.IdCuentaContable DESC",
            Mapear, idIdentidadContable);

    public Task<Resultado<CuentaContable>> AltaEnEjercicioAsync(ContextoSociedadEjercicio contexto, int idIdentidadContable, string? codigo = null, string? nombre = null) =>
        bd.EnTransaccionAsync(async s =>
        {
            var sociedad = await s.ConsultarPrimeroAsync("SELECT IdSociedad FROM IdentidadesContables WHERE IdIdentidadContable = ?", f => f.Texto("IdSociedad"), idIdentidadContable);
            var ultima = await UltimaAsync(s, idIdentidadContable);
            var cod = (codigo ?? ultima?.Codigo ?? "").Trim();
            var nom = (nombre ?? ultima?.Nombre ?? "").Trim();
            var registro = $"Cuenta {cod}";
            if (sociedad is null || !string.Equals(sociedad.Trim(), contexto.IdSociedad.Trim(), StringComparison.OrdinalIgnoreCase))
                return Fallo("Cuentas.IdentidadDeOtraSociedad", "Esa cuenta no es de la sociedad de trabajo.", registro,
                    "Cada sociedad tiene sus propias cuentas.", "Elige una cuenta de esta sociedad o da de alta una nueva.");
            if (await s.ConsultarPrimeroAsync("SELECT Codigo FROM CuentasContables WHERE IdSociedadEjercicio = ? AND IdIdentidadContable = ?",
                    f => f.Texto("Codigo"), contexto.IdSociedadEjercicio, idIdentidadContable) is { } existente)
                return Fallo("Cuentas.YaExisteEnEjercicio", $"La cuenta ya existe en el ejercicio {contexto.Ejercicio} con el código {existente}.", registro,
                    "Una identidad solo tiene una cuenta en cada ejercicio.", $"Usa la cuenta {existente}.");
            if (cod.Length == 0 || cod.Length > ReglasCuenta.LongitudMaximaCodigo || !cod.All(char.IsAsciiDigit))
                return Fallo("Cuentas.CodigoNoValido", $"El código de cuenta «{cod}» no es válido.", registro,
                    $"Debe tener solo cifras, entre 1 y {ReglasCuenta.LongitudMaximaCodigo}.", "Escribe el código con cifras, por ejemplo 4300001.");
            if (nom.Length == 0 || nom.Length > ReglasCuenta.LongitudMaximaNombre)
                return Fallo("Cuentas.NombreNoValido", "Falta el nombre de la cuenta o es demasiado largo.", registro,
                    $"Debe tener entre 1 y {ReglasCuenta.LongitudMaximaNombre} caracteres.", "Escribe el nombre de la cuenta.");
            if (Convert.ToInt32(await s.EscalarAsync("SELECT COUNT(*) FROM CuentasContables WHERE IdSociedadEjercicio = ? AND Codigo = ?", contexto.IdSociedadEjercicio, cod)) > 0)
                return Fallo("Cuentas.Repetida", $"El código {cod} ya lo usa otra cuenta en el ejercicio {contexto.Ejercicio}.", registro,
                    "El código es único dentro de cada ejercicio.", "Elige otro código para esta cuenta.");
            var reservada = await s.ConsultarPrimeroAsync("SELECT IdIdentidadContable FROM CodigosContablesReservados WHERE IdSociedad = ? AND Codigo = ?",
                f => (int?)f.Entero("IdIdentidadContable"), contexto.IdSociedad, cod);
            if (reservada is int otra && otra != idIdentidadContable)
                return Fallo("Cuentas.CodigoReservado", $"El código {cod} ya se usó en otro ejercicio para otra cuenta de esta sociedad.", registro,
                    "Los códigos usados se reservan para no confundir cuentas distintas en el histórico.", "Elige otro código para esta cuenta.");

            await s.EjecutarAsync(
                "INSERT INTO CuentasContables (IdIdentidadContable, IdSociedadEjercicio, IdCuentaPadre, Codigo, Nombre, EstaActiva, EstaBloqueada, EsImputable, IdCentroCostePredeterminado, SaldoInicial, SaldoActual, NumeroApuntes, Descripcion) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                idIdentidadContable, contexto.IdSociedadEjercicio, null, cod, nom, true, false, ultima?.EsImputable ?? true, ultima?.IdCentroCostePredeterminado, 0m, 0m, 0, ultima?.Descripcion);
            var id = await s.UltimoIdAsync();
            if (reservada is null)
                await s.EjecutarAsync("INSERT INTO CodigosContablesReservados (IdSociedad, Codigo, IdIdentidadContable, FechaPrimeraAsignacion) VALUES (?, ?, ?, ?)",
                    contexto.IdSociedad, cod, idIdentidadContable, DateTime.Today);
            return Resultado<CuentaContable>.Correcto(new CuentaContable(id, idIdentidadContable, contexto.IdSociedadEjercicio, null, cod, nom,
                true, false, ultima?.EsImputable ?? true, ultima?.IdCentroCostePredeterminado, 0m, 0m, 0, ultima?.Descripcion));
        });

    private static Resultado<CuentaContable> Fallo(string codigo, string mensaje, string registro, string causa, string accion) =>
        Resultado<CuentaContable>.Fallo(new Error(codigo, mensaje, registro, causa, accion));

    public static CuentaContable Mapear(IFilaDatos f) => new(
        f.Entero("IdCuentaContable"), f.Entero("IdIdentidadContable"), f.Entero("IdSociedadEjercicio"), f.EnteroNulo("IdCuentaPadre"),
        f.Texto("Codigo") ?? "", f.Texto("Nombre") ?? "", f.Logico("EstaActiva"), f.Logico("EstaBloqueada"), f.Logico("EsImputable"),
        f.EnteroNulo("IdCentroCostePredeterminado"), f.Decimal("SaldoInicial"), f.Decimal("SaldoActual"), f.Entero("NumeroApuntes"), f.Texto("Descripcion"));
}
