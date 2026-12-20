using System.Globalization;
using ProConta.Datos.Persistencia;

namespace ProConta.Informes.MayorWeb;

/// <summary>Apunte del mayor web: la subcuenta, el Debe y el Haber, su concepto y su documento.</summary>
public sealed record ApunteWeb(string Cuenta, decimal Debe, decimal Haber, string Concepto, string? Documento);

/// <summary>Asiento contabilizado del mayor web: su número (IdAsiento), fecha, tipo (0 ordinario, 1 apertura, 2 regularización, 3 cierre, 4 rectificación) y apuntes.</summary>
public sealed record AsientoWeb(int Numero, DateTime Fecha, byte Tipo, string Descripcion, IReadOnlyList<ApunteWeb> Apuntes);

/// <summary>Un ejercicio del mayor web con todos sus asientos contabilizados, por fecha y número.</summary>
public sealed record EjercicioWeb(int Anio, IReadOnlyList<AsientoWeb> Asientos);

/// <summary>
/// Lo que lleva cifrado la página del mayor interactivo (informes/mayor-interactivo): la empresa, cuándo se generó, el nombre de cada cuenta
/// (subcuentas, cuentas de 3 cifras y grupos) y los asientos de cada ejercicio.
/// </summary>
public sealed record ContabilidadWeb(string Empresa, DateTime Generado, IReadOnlyDictionary<string, string> Nombres, IReadOnlyList<EjercicioWeb> Ejercicios);

/// <summary>
/// Lee de la BD los asientos contabilizados (EstadoAsiento = 1, como el Mayor y sumas y saldos) del ejercicio de trabajo y del anterior, con
/// todos los tipos (la página decide si suma la regularización y el cierre), y los nombres del plan de cuentas.
/// </summary>
public sealed class LectorContabilidadWeb(IBaseDatos bd)
{
    /// <summary>Tipos de asiento que la página suma solo con «Incluir regularización y cierre».</summary>
    public const byte TipoRegularizacion = 2, TipoCierre = 3;

    public async Task<ContabilidadWeb> LeerAsync(string idSociedad, int ejercicio, string empresa, DateTime generado, CancellationToken cancelacion = default) =>
        await bd.EjecutarAsync(async s =>
        {
            var ejercicios = (await s.ConsultarAsync(
                    "SELECT IdSociedadEjercicio, Ejercicio FROM SociedadesEjercicios WHERE IdSociedad = ? AND (Ejercicio = ? OR Ejercicio = ?)",
                    f => (Id: f.Entero("IdSociedadEjercicio"), Anio: f.Entero("Ejercicio")), idSociedad, ejercicio, ejercicio - 1))
                .OrderBy(e => e.Anio).ToList();
            var resultado = new List<EjercicioWeb>();
            foreach (var (id, anio) in ejercicios)
            {
                var apuntes = (await s.ConsultarAsync(
                        "SELECT p.IdAsiento, p.Orden, p.CuentaContable, p.ImporteDebe, p.ImporteHaber, p.Descripcion, p.NumeroDocumento " +
                        "FROM Apuntes AS p INNER JOIN Asientos AS a ON p.IdAsiento = a.IdAsiento WHERE a.IdSociedadEjercicio = ? AND a.EstadoAsiento = 1",
                        f => (Asiento: f.Entero("IdAsiento"), Orden: Convert.ToInt32(f.Valor("Orden") ?? 0, CultureInfo.InvariantCulture),
                            Apunte: new ApunteWeb((f.Texto("CuentaContable") ?? "").Trim(), f.DecimalNulo("ImporteDebe") ?? 0m, f.DecimalNulo("ImporteHaber") ?? 0m,
                                (f.Texto("Descripcion") ?? "").Trim(), f.Texto("NumeroDocumento")?.Trim() is { Length: > 0 } d ? d : null)), id))
                    .GroupBy(x => x.Asiento).ToDictionary(g => g.Key, g => (IReadOnlyList<ApunteWeb>)g.OrderBy(x => x.Orden).Select(x => x.Apunte).ToList());
                var asientos = await s.ConsultarAsync(
                    "SELECT IdAsiento, FechaContable, TipoAsiento, Descripcion FROM Asientos WHERE IdSociedadEjercicio = ? AND EstadoAsiento = 1",
                    f => new AsientoWeb(f.Entero("IdAsiento"), f.Fecha("FechaContable").Date, Convert.ToByte(f.Valor("TipoAsiento") ?? 0, CultureInfo.InvariantCulture),
                        (f.Texto("Descripcion") ?? "").Trim(), []), id);
                resultado.Add(new EjercicioWeb(anio, asientos
                    .Select(a => a with { Apuntes = apuntes.TryGetValue(a.Numero, out var l) ? l : [] })
                    .Where(a => a.Apuntes.Count > 0)
                    .OrderBy(a => a.Fecha).ThenBy(a => a.Numero).ToList()));
            }

            // Nombres: los del ejercicio de trabajo mandan sobre los del anterior; las cuentas de hasta 4 cifras que falten, del ejercicio más reciente que las tenga.
            var nombres = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (id, _) in ejercicios.OrderByDescending(e => e.Anio))
                foreach (var (codigo, nombre) in await s.ConsultarAsync("SELECT Codigo, Nombre FROM CuentasContables WHERE IdSociedadEjercicio = ?",
                             f => ((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), id))
                    if (codigo.Length > 0 && nombre.Length > 0) nombres.TryAdd(codigo, nombre);
            foreach (var (codigo, nombre) in await s.ConsultarAsync(
                         "SELECT cc.Codigo, cc.Nombre FROM CuentasContables AS cc INNER JOIN SociedadesEjercicios AS se ON cc.IdSociedadEjercicio = se.IdSociedadEjercicio " +
                         "WHERE se.IdSociedad = ? AND Len(cc.Codigo) <= 4 ORDER BY se.Ejercicio DESC",
                         f => ((f.Texto("Codigo") ?? "").Trim(), (f.Texto("Nombre") ?? "").Trim()), idSociedad))
                if (codigo.Length > 0 && nombre.Length > 0) nombres.TryAdd(codigo, nombre);
            return new ContabilidadWeb(empresa, generado, nombres, resultado);
        }, cancelacion);
}
